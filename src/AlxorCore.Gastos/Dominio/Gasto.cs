using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Gastos.Dominio;

/// <summary>Estado de un gasto.</summary>
public enum EstadoGasto
{
    Registrado = 1,
    Anulado = 2,

    /// <summary>Supera el umbral de aprobación: retenido hasta que un aprobador lo valide.</summary>
    PendienteAprobacion = 3,
}

/// <summary>
/// Documento que expide la propia empresa por una compra, en lugar de recibir la factura del proveedor. Lo numera
/// una serie de la empresa y su número es el que identifica la compra en el libro de recibidas y en el SII.
/// </summary>
public enum DocumentoExpedido
{
    /// <summary>
    /// Recibo de compensación del régimen especial de la agricultura, ganadería y pesca (REAGP): el agricultor del
    /// REAGP no factura; la empresa le paga la compensación a tanto alzado y le expide el recibo, que él firma.
    /// </summary>
    ReciboCompensacion = 1,

    /// <summary>Autofactura: factura del proveedor expedida por la empresa (facturación por el destinatario).</summary>
    Autofactura = 2,
}

/// <summary>Se ha registrado un gasto.</summary>
public sealed record GastoRegistrado(Guid GastoId, Guid EmpresaId, decimal Total, DateTimeOffset OcurridoEn) : IEventoDominio;

/// <summary>Los datos de una factura de compra o de un gasto sin factura.</summary>
/// <param name="Fecha">La de registro.</param>
public sealed record DatosFacturaCompra(string? Concepto, DateOnly Fecha, IReadOnlyList<DatosLineaGasto> Lineas)
{
    public Guid? ProveedorId { get; init; }

    public string? ProveedorTexto { get; init; }

    /// <summary>La de expedición. Null = la de registro.</summary>
    public DateOnly? FechaFactura { get; init; }

    /// <summary>La de la entrega o del servicio, si no es la de expedición.</summary>
    public DateOnly? FechaOperacion { get; init; }

    public decimal PorcentajeIrpf { get; init; }

    public MonedaDocumento Moneda { get; init; } = MonedaDocumento.Euro;

    /// <summary>Las cuotas que trae escritas la factura, si difieren en unos céntimos de las calculadas.</summary>
    public IReadOnlyList<CuotaIndicada> Cuotas { get; init; } = [];

    public string? NotasInternas { get; init; }

    /// <summary>Lo que rectifica, si es una factura rectificativa del proveedor.</summary>
    public RectificacionCompra? Rectificacion { get; init; }

    /// <summary>Es una declaración de importación: las líneas son sus aranceles.</summary>
    public DatosDua? Dua { get; init; }

    /// <summary>El IVA a la importación que liquida.</summary>
    public IReadOnlyList<ImpuestoDua> ImpuestosDua { get; init; } = [];

    /// <summary>Es de un proveedor de fuera del territorio del impuesto: el IVA de su mercancía se liquida en la aduana.</summary>
    public bool Importacion { get; init; }

    /// <summary>De las facturas que rectifica, las que están registradas.</summary>
    public IReadOnlyList<Gasto> Rectificadas { get; init; } = [];

    /// <summary>Lo que se autoliquida es IGIC y no IVA: la empresa está en Canarias.</summary>
    public bool Igic { get; init; }
}

/// <summary>Un plazo de pago indicado a mano, en la moneda de la factura.</summary>
public sealed record PlazoDePago(DateOnly Fecha, decimal Importe);

/// <summary>
/// Factura de compra o gasto sin factura de una empresa: el proveedor, las líneas con su impuesto, la retención y los plazos de pago. Los importes de la
/// cabecera están en euros aunque la factura vaya en otra moneda (<see cref="TotalDivisa"/>).
/// </summary>
public sealed class Gasto : RaizAgregadoEmpresa<Guid>, IDocumentoConMoneda
{
    public const int LongitudMaximaConcepto = 200;
    public const decimal IrpfMaximo = 60m;

    /// <summary>Longitud máxima del nº de la factura del proveedor (la del SII, NumSerieFacturaEmisor).</summary>
    public const int LongitudMaximaNumeroFactura = 60;

    /// <summary>Longitud máxima del NIF del proveedor (NIF español o NIF-IVA extranjero).</summary>
    public const int LongitudMaximaNif = 20;

    /// <summary>Longitud máxima del lugar donde se hizo la operación (la entrega del producto).</summary>
    public const int LongitudMaximaLugar = 120;

    public const int LongitudMaximaNotas = 2000;

    public const int LongitudMaximaMotivo = 300;

    public const int MaximoLineas = 500;

    public const int MaximoVencimientos = 60;

    private readonly List<VencimientoGasto> _vencimientos = [];
    private readonly List<LineaGasto> _lineas = [];

    private Gasto(Guid id)
        : base(id, Guid.Empty)
    {
        Concepto = null!;
        CodigoIva = null!;
        Divisa = null!;
        Serie = null!;
    }

    private Gasto(Guid id, Guid empresaId, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Concepto = string.Empty;
        CodigoIva = Impuesto.IvaGeneral.Codigo;
        Divisa = DivisasConocidas.Euro;
        Cambio = 1m;
        Serie = string.Empty;
        ContableId = id;
        Estado = EstadoGasto.Registrado;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Proveedor asociado (opcional; permite gastos rápidos sin proveedor fijo).</summary>
    public Guid? ProveedorId { get; private set; }

    /// <summary>Nombre del proveedor (copia del proveedor asociado, o texto libre).</summary>
    public string? ProveedorTexto { get; private set; }

    /// <summary>
    /// Actividad de negocio del proveedor en el momento de registrar (snapshot). Permite segmentar
    /// las compras/gastos por línea/división de negocio en los informes. Null = sin actividad.
    /// </summary>
    public Guid? ActividadNegocioId { get; private set; }

    /// <summary>Centro de coste al que se imputa el gasto (dimensión analítica). Null = sin centro.</summary>
    public Guid? CentroCosteId { get; private set; }

    /// <summary>
    /// Sin un centro para todo el gasto, lo que va a cada uno según los artículos comprados; suma la base imponible. Vacío
    /// si va entero a <see cref="CentroCosteId"/> o si ningún artículo tenía centro al registrarlo.
    /// </summary>
    public IReadOnlyList<ImporteCentro> RepartoCentros { get; private set; } = [];

    /// <summary>
    /// La base repartida por artículos (la factura de un pedido de compra), para contabilizar cada línea en su cuenta y
    /// regularizar lo ya reconocido con los albaranes. Se guarda con el gasto porque, si espera una aprobación, se
    /// contabiliza después. Vacía en los gastos corrientes.
    /// </summary>
    public IReadOnlyList<LineaContabilizable> RepartoContable { get; private set; } = [];

    public string Concepto { get; private set; }

    /// <summary>La de registro: la del asiento y la del periodo en que se deduce el IVA.</summary>
    public DateOnly Fecha { get; private set; }

    /// <summary>La de expedición de la factura del proveedor. Desde ella se cuentan los plazos de pago.</summary>
    public DateOnly FechaFactura { get; private set; }

    /// <summary>La de la entrega o del servicio, si no es la de expedición.</summary>
    public DateOnly? FechaOperacion { get; private set; }

    /// <summary>La serie de su número de registro. Vacía mientras no se le ha dado.</summary>
    public string Serie { get; private set; }

    public int Ejercicio { get; private set; }

    /// <summary>El número de registro correlativo que le da la empresa, distinto del que trae la factura.</summary>
    public int Numero { get; private set; }

    public string NumeroCompleto => NumeroDe(Serie, Ejercicio, Numero);

    public static string NumeroDe(string serie, int ejercicio, int numero) => numero == 0 ? string.Empty : $"{serie}{ejercicio}/{numero:D5}";

    /// <summary>Las líneas, en su orden. Vacías si se ha leído sin ellas.</summary>
    public IReadOnlyList<LineaGasto> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    /// <summary>Lo que suma cada impuesto.</summary>
    public IReadOnlyList<DesgloseGasto> Desglose { get; private set; } = [];

    public string Divisa { get; private set; }

    /// <summary>Euros por unidad.</summary>
    public decimal Cambio { get; private set; }

    public bool CambioPactado { get; private set; }

    public MonedaDocumento Moneda => new(Divisa, Cambio, CambioPactado);

    /// <summary>Con qué identificador está contabilizada: cambia cada vez que se corrige.</summary>
    public Guid ContableId { get; private set; }

    public string? NotasInternas { get; private set; }

    /// <summary>Quién la registró.</summary>
    public string? RegistradoPor { get; private set; }

    /// <summary>
    /// Forma de pago con la que se paga (la indicada, la de las condiciones del proveedor en la empresa o su
    /// habitual). Null = sin forma de pago: vence según las condiciones del proveedor o al contado.
    /// </summary>
    public Guid? FormaPagoId { get; private set; }

    /// <summary>Fecha del último vencimiento (la del gasto si se paga al contado).</summary>
    public DateOnly FechaVencimiento { get; private set; }

    /// <summary>Vencimientos (plazos de pago) del gasto, por orden. Su suma es el total.</summary>
    public IReadOnlyList<VencimientoGasto> Vencimientos => _vencimientos.AsReadOnly();

    public decimal BaseImponible { get; private set; }

    public string CodigoIva { get; private set; }

    public decimal PorcentajeIva { get; private set; }

    /// <summary>La que cobra el proveedor. La autoliquidada va en <see cref="CuotaAutoliquidada"/>.</summary>
    public decimal CuotaIva { get; private set; }

    /// <summary>La que liquida la empresa en las adquisiciones intracomunitarias y en la inversión del sujeto pasivo.</summary>
    public decimal CuotaAutoliquidada { get; private set; }

    /// <summary>El recargo de equivalencia que cobra el proveedor.</summary>
    public decimal CuotaRecargo { get; private set; }

    /// <summary>Los impuestos que no se deducen: son más gasto.</summary>
    public decimal NoDeducible { get; private set; }

    /// <summary>Sus impuestos son IGIC y no IVA.</summary>
    public bool Igic { get; private set; }

    /// <summary>Lo pagado por el proveedor en nombre de la empresa: está en el total, pero no en la base.</summary>
    public decimal Suplidos { get; private set; }

    public decimal PorcentajeIrpf { get; private set; }

    public decimal RetencionIrpf { get; private set; }

    /// <summary>
    /// Número de la factura tal como la expidió el proveedor (su serie y número). Es el que identifica la
    /// factura en el libro registro de recibidas y en el SII. Null si el gasto no tiene factura (tique).
    /// </summary>
    public string? NumeroFacturaProveedor { get; private set; }

    /// <summary>
    /// NIF del proveedor en el momento del gasto (copia de la ficha, o el tecleado si el proveedor es texto
    /// libre). Puede ser un NIF-IVA extranjero (prefijo de país). Lo usan el libro de recibidas, el SII y
    /// los modelos de retenciones.
    /// </summary>
    public string? ProveedorNif { get; private set; }

    /// <summary>
    /// Clave de retención (<see cref="ClaveRetencion"/>) con la que se declara la retención de este gasto:
    /// decide si va al 111/190 o al 115 y con qué clave y subclave. Null si el gasto no tiene retención.
    /// </summary>
    public string? ClaveRetencion { get; private set; }

    /// <summary>
    /// Documento que expidió la empresa por esta compra (recibo de compensación del REAGP o autofactura); null si la
    /// factura la expide el proveedor. Su número está en <see cref="NumeroFacturaProveedor"/> y no se cambia.
    /// </summary>
    public DocumentoExpedido? DocumentoExpedido { get; private set; }

    /// <summary>La serie del documento que expidió la empresa. Su número entero está en <see cref="NumeroFacturaProveedor"/>.</summary>
    public string? ExpedidoSerie { get; private set; }

    public int? ExpedidoEjercicio { get; private set; }

    public int? ExpedidoNumero { get; private set; }

    /// <summary>Lugar donde se hizo la operación (dónde se entregó el producto), que figura en el recibo o la autofactura.</summary>
    public string? LugarOperacion { get; private set; }

    /// <summary>
    /// Fecha en que el titular firmó el recibo de compensación (o el proveedor aceptó la autofactura); null mientras
    /// no conste. Con el recibo original firmado y la compensación pagada se ejerce su deducción.
    /// </summary>
    public DateOnly? FirmadoEn { get; private set; }

    /// <summary>
    /// Lo que rectifica, si es una factura rectificativa del proveedor. Sus importes son entonces lo que cambia: los de una que sustituye a otra son la diferencia entre las dos,
    /// y así la original sigue con su asiento, sus vencimientos y sus pagos.
    /// </summary>
    public RectificacionCompra? Rectificacion { get; private set; }

    /// <summary>Es una declaración de importación. Null = una factura.</summary>
    public DatosDua? Dua { get; private set; }

    /// <summary>Es la factura de una importación: el IVA de su mercancía se liquida con un DUA.</summary>
    public bool Importacion { get; private set; }

    /// <summary>El total que lleva escrito, en euros. En una rectificativa por sustitución no es lo que cambia (<see cref="Total"/>).</summary>
    public decimal TotalDocumento => Total + (Rectificacion?.Sustituido?.Total ?? 0m);

    /// <summary>El total que lleva escrito, en su moneda.</summary>
    public decimal TotalDocumentoDivisa => TotalDivisa + (Rectificacion?.Sustituido?.TotalDivisa ?? 0m);

    public decimal Total { get; private set; }

    /// <summary>Lo que cobra el proveedor, en la moneda de la factura.</summary>
    public decimal TotalDivisa { get; private set; }

    public EstadoGasto Estado { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>Por qué se anuló o se rechazó. Null si no se indicó o sigue en vigor.</summary>
    public string? MotivoAnulacion { get; private set; }

    public string? AnuladoPor { get; private set; }

    public DateTimeOffset? AnuladoEn { get; private set; }

    public static Resultado<Gasto> Registrar(
        Guid empresaId, Guid? proveedorId, string? proveedorTexto, string? concepto, DateOnly fecha, decimal baseImponible, string? codigoIva, decimal porcentajeIrpf, IReloj reloj)
    {
        var impuesto = Impuesto.PorCodigoImpuesto(string.IsNullOrWhiteSpace(codigoIva) ? Impuesto.IvaGeneral.Codigo : codigoIva);
        if (impuesto.EsFallo)
        {
            return Resultado.Fallo<Gasto>(impuesto.Error);
        }

        return RegistrarConTipo(
            empresaId, proveedorId, proveedorTexto, concepto, fecha, baseImponible,
            impuesto.Valor.Codigo, impuesto.Valor.Porcentaje, porcentajeIrpf, reloj);
    }

    /// <summary>
    /// Registra un gasto con el tipo de IVA <b>ya resuelto</b> (código normalizado + porcentaje). Lo usa la
    /// capa de aplicación para aplicar el catálogo de IVA editable de la empresa; <see cref="Registrar"/> lo
    /// reutiliza resolviendo contra el catálogo estatal fijo.
    /// </summary>
    public static Resultado<Gasto> RegistrarConTipo(
        Guid empresaId, Guid? proveedorId, string? proveedorTexto, string? concepto, DateOnly fecha, decimal baseImponible, string codigoIva, decimal porcentajeIva, decimal porcentajeIrpf, IReloj reloj)
    {
        if (baseImponible < 0)
        {
            return Resultado.Fallo<Gasto>(Error.Validacion("gasto.base_negativa", "La base no puede ser negativa."));
        }

        return RegistrarFactura(empresaId, new DatosFacturaCompra(concepto, fecha,
            [new DatosLineaGasto(string.IsNullOrWhiteSpace(concepto) ? "Gasto" : concepto, 1m, baseImponible, new ImpuestoDeLinea(codigoIva, porcentajeIva))])
        {
            ProveedorId = proveedorId, ProveedorTexto = proveedorTexto, PorcentajeIrpf = porcentajeIrpf,
        }, reloj);
    }

    /// <summary>Registra una factura de compra con sus líneas. Le falta su número de registro (<see cref="Numerar"/>).</summary>
    public static Resultado<Gasto> RegistrarFactura(Guid empresaId, DatosFacturaCompra datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);
        var gasto = new Gasto(Guid.NewGuid(), empresaId, reloj.AhoraUtc);
        if (gasto.Aplicar(datos) is { } noVale)
        {
            return Resultado.Fallo<Gasto>(noVale);
        }

        gasto.PonerVencimientos([new PlazoDePago(gasto.FechaFactura, gasto.TotalDivisa)]);
        gasto.RegistrarEvento(new GastoRegistrado(gasto.Id, empresaId, gasto.Total, reloj.AhoraUtc));
        return Resultado.Ok(gasto);
    }

    /// <summary>
    /// Cambia sus líneas e importes. No, si está anulada. Los plazos de pago se quedan como estaban: hay que rehacerlos si cambia el total. Su número de registro es de
    /// un año, y no puede pasar a otro.
    /// </summary>
    public Resultado Corregir(DatosFacturaCompra datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado == EstadoGasto.Anulado)
        {
            return Resultado.Fallo(Error.Conflicto("gasto.anulado", "La factura está anulada: no se puede modificar."));
        }

        if ((DocumentoFijo(datos.ProveedorId, datos.Fecha) ?? OtroAnio(datos.Fecha) ?? Aplicar(datos)) is { } noVale)
        {
            return Resultado.Fallo(noVale);
        }

        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private Error? OtroAnio(DateOnly fecha) => Numero != 0 && fecha.Year != Ejercicio
        ? Error.Conflicto("gasto.otro_anio", $"El registro {NumeroCompleto} es de {Ejercicio}: para otro año, anúlalo y registra la factura de nuevo.") : null;

    // El recibo o la autofactura ya expedidos llevan su proveedor y su fecha (y su número es de la serie de ese ejercicio): cambiarlos es expedir otro documento.
    private Error? DocumentoFijo(Guid? proveedorId, DateOnly fecha) => DocumentoExpedido is { } expedido && (proveedorId != ProveedorId || fecha != Fecha)
        ? Error.Conflicto("gasto.documento_expedido_fijo", $"Este gasto tiene {Nombre(expedido)} {NumeroFacturaProveedor}: su proveedor y su fecha no se pueden modificar. Anúlalo y regístralo de nuevo.") : null;

    private Error? Aplicar(DatosFacturaCompra d)
    {
        var concepto = Normalizar(d.Concepto);
        if ((concepto is null ? Error.Validacion("gasto.concepto_vacio", "El concepto es obligatorio.")
            : concepto.Length > LongitudMaximaConcepto ? Error.Validacion("gasto.concepto_largo", "El concepto es demasiado largo.")
            : d.PorcentajeIrpf is < 0 or > IrpfMaximo ? Error.Validacion("gasto.irpf_invalido", "El porcentaje de IRPF no es válido.")
            : d.Dua is not null && d.ImpuestosDua.Count == 0 ? Error.Validacion("gasto.dua_sin_impuestos", "Indica la base y el tipo del IVA a la importación. Si está exenta, el tipo del 0 %.")
            : d.Lineas.Count == 0 && d.Dua is null ? Error.Validacion("gasto.sin_lineas", "La factura necesita al menos una línea.")
            : d.Lineas.Count > MaximoLineas ? Error.Validacion("gasto.demasiadas_lineas", $"Una factura admite hasta {MaximoLineas} líneas.")
            : d.NotasInternas?.Trim().Length > LongitudMaximaNotas ? Error.Validacion("gasto.texto_largo", $"Las notas internas admiten hasta {LongitudMaximaNotas} caracteres.")
            : d.FechaFactura > d.Fecha ? Error.Validacion("gasto.fecha_factura", $"La fecha de {(d.Dua is null ? "expedición de la factura" : "admisión de la declaración")} no puede ser posterior a la de registro.")
            : d.Lineas.Select(LineaGasto.NoValida).FirstOrDefault(e => e is not null)) is { } noVale)
        {
            return noVale;
        }

        if ((d.Rectificacion?.NoValida() ?? (Numero != 0 && (d.Rectificacion is null) != (Rectificacion is null)
                ? Error.Conflicto("gasto.clase_fija", "Una factura registrada no puede pasar a rectificativa, ni una rectificativa a factura: es necesario anularla y registrarla de nuevo.") : null)) is { } noRectifica)
        {
            return noRectifica;
        }

        if ((d.Dua?.NoValido() ?? (Numero != 0 && (d.Dua is null) != (Dua is null)
                ? Error.Conflicto("gasto.clase_fija", "Una factura registrada no puede pasar a DUA, ni un DUA a factura: es necesario anularlo y registrarlo de nuevo.") : null)) is { } noEsDua)
        {
            return noEsDua;
        }

        if ((d.Dua is null ? d.Lineas.Where(l => !l.Suplido).Select(l => l.Impuesto.CodigoIva) : d.ImpuestosDua.Select(i => i.CodigoIva)).Select(Impuesto.EsIgic).Distinct().Count() > 1)
        {
            return Error.Validacion("gasto.impuestos_mezclados", "Una factura no puede llevar IVA e IGIC a la vez.");
        }

        var suyas = _lineas.ToDictionary(l => l.Id);
        var siguen = d.Lineas.Select(l => l.Id).OfType<Guid>().ToList();
        if (siguen.Distinct().Count() != siguen.Count || siguen.Exists(id => !suyas.ContainsKey(id)))
        {
            return Error.Validacion("gasto.linea_desconocida", "Una de las líneas no es de esta factura.");
        }

        // Se calcula con unas líneas aparte: si algo no vale, las de la factura se quedan como estaban.
        var nuevas = d.Lineas.Select((l, i) => new LineaGasto(i + 1, l)).ToList();
        var calculados = d.Dua is { } declaracion ? ImportesGasto.DeDua(nuevas, declaracion, d.ImpuestosDua) : ImportesGasto.Calcular(nuevas, d.Moneda, d.PorcentajeIrpf, d.Cuotas);
        if (calculados.EsFallo)
        {
            return calculados.Error;
        }

        // Una factura no puede restar. Un abono sí, y también el que lo sustituye.
        var importes = calculados.Valor;
        var resta = d.Dua?.PuedeRestar ?? (d.Rectificacion is { } r && (!r.Sustituye || d.Rectificadas.Any(f => f.TotalDocumento < 0m)));
        if (!resta && d.Dua is not null && (importes.Base < 0m || importes.Desglose.Any(x => x.Base < 0m)))
        {
            return Error.Validacion("gasto.base_negativa", "Los aranceles y las bases de una declaración de importación no pueden ser negativos.");
        }

        if (!resta && importes.Desglose.FirstOrDefault(x => x.Base < 0m) is { } negativa)
        {
            return d.Rectificacion is not null ? Error.Validacion("gasto.base_negativa", "Una rectificativa por sustitución lleva todas las líneas de la factura, ya corregidas.")
                : importes.Desglose.Count == 1 ? Error.Validacion("gasto.base_negativa", "La base no puede ser negativa.")
                : Error.Validacion("gasto.base_negativa", $"Los descuentos con el IVA {negativa.CodigoIva} superan la base de ese tipo: revisa el IVA de las líneas.");
        }

        _lineas.RemoveAll(l => !siguen.Contains(l.Id));
        for (var i = 0; i < nuevas.Count; i++)
        {
            if (d.Lineas[i].Id is { } sigue)
            {
                suyas[sigue].Cambiar(i + 1, d.Lineas[i]);
                suyas[sigue].EnEuros(nuevas[i].Base, nuevas[i].NoDeducible);
            }
            else
            {
                _lineas.Add(nuevas[i]);
            }
        }

        var principal = importes.Desglose.MaxBy(x => Math.Abs(x.Base));
        var reparto = nuevas.Where(l => !l.Suplido).Select(Contabilizable);
        if (d.Rectificacion is { } rectifica)
        {
            var papel = importes;
            if (rectifica.Sustituye)
            {
                importes = papel.Menos(d.Rectificadas);
                rectifica = rectifica with { Sustituido = new(papel.Total - importes.Total, papel.TotalDivisa - importes.TotalDivisa, papel.Retencion - importes.Retencion, SuplidosDe(d.Rectificadas)) };
            }

            reparto = RepartoDeRectificativa(rectifica, nuevas, d.Rectificadas);
            Rectificacion = rectifica with { Facturas = LoQueCambia(rectifica.Facturas, nuevas, importes, d.Rectificadas) };
        }

        (Concepto, ProveedorId, ProveedorTexto) = (concepto!, d.ProveedorId, Normalizar(d.ProveedorTexto));
        (Fecha, FechaFactura, FechaOperacion) = (d.Fecha, d.FechaFactura ?? d.Fecha, d.FechaOperacion);
        (Divisa, Cambio, CambioPactado) = d.Moneda;
        (CodigoIva, PorcentajeIva) = (principal?.CodigoIva ?? Impuesto.CodigoNoSujeto, principal is null || principal.Autoliquidada ? 0m : principal.PorcentajeIva);
        (BaseImponible, CuotaIva, CuotaAutoliquidada, CuotaRecargo) = (importes.Base, importes.CuotaCobrada, importes.CuotaAutoliquidada, importes.Recargo);
        (PorcentajeIrpf, RetencionIrpf, Suplidos) = (d.PorcentajeIrpf, importes.Retencion, importes.Suplidos);
        (Total, TotalDivisa, Desglose) = (importes.Total, importes.TotalDivisa, importes.Desglose);
        NoDeducible = importes.Desglose.Sum(x => x.NoDeducible);
        Igic = importes.Desglose.Any(x => Impuesto.EsIgic(x.CodigoIva)) || (d.Igic && importes.CuotaAutoliquidada != 0m);
        NotasInternas = Normalizar(d.NotasInternas);
        RepartoContable = Nucleo.Aplicacion.RepartoContable.Agrupar(reparto);
        Dua = d.Dua is null ? null : d.Dua with { Liquidado = importes.Base + importes.CuotaCobrada + importes.Recargo };
        Importacion = d.Importacion;
        return null;
    }

    // Un descuento de toda la factura, sin artículo ni cuenta, rebaja las cuentas de las demás líneas en proporción.
    private static LineaContabilizable Contabilizable(LineaGasto l) =>
        new(l.ProductoId, l.Base, l.BaseReconocida, Descuento: l.Base < 0m && l.ProductoId is null && l.Cuenta is null)
        {
            Cuenta = l.Cuenta, CentroCosteId = l.CentroCosteId, CuotaNoDeducible = l.NoDeducible,
        };

    /// <summary>
    /// A qué cuentas va lo que cambia una rectificativa. Si sustituye a otras, lo suyo menos lo de ellas. Un descuento por volumen de compras que no es de ninguna línea va a la
    /// cuenta de «rappels», salvo que se rectifique una factura sin artículos: entonces, a la de ese gasto.
    /// </summary>
    private static IEnumerable<LineaContabilizable> RepartoDeRectificativa(RectificacionCompra rectifica, IReadOnlyList<LineaGasto> lineas, IReadOnlyList<Gasto> rectificadas)
    {
        if (rectifica.Sustituye)
        {
            // De cada artículo y cuenta, la diferencia: lo que no cambia no es una compra nueva ni una devolución.
            return DelDocumento(lineas).Concat(rectificadas.SelectMany(f => DelDocumento(f._lineas)).Select(l => l with { Base = -l.Base, CuotaNoDeducible = -l.CuotaNoDeducible }))
                .GroupBy(l => l with { Base = 0m, CuotaNoDeducible = 0m }).Select(g => g.Key with { Base = g.Sum(l => l.Base), CuotaNoDeducible = g.Sum(l => l.CuotaNoDeducible) });
        }

        var esRappel = rectifica.Causa == CausaRectificacionCompra.DescuentoPosterior && (rectificadas.Count == 0 || rectificadas.Any(f => f._lineas.Exists(l => l.ProductoId is not null)));
        return lineas.Where(l => !l.Suplido).Select(l => Contabilizable(l) with { Descuento = false, Cuenta = l.Cuenta ?? (esRappel && l.ProductoId is null && l.RectificaLineaId is null ? CuentaRappels : null) });
    }

    /// <summary>«Rappels» por compras (Plan General de Contabilidad).</summary>
    private const string CuentaRappels = "609";

    // Los descuentos de toda la factura ya repartidos entre sus líneas: al restar una factura de otra, cada uno rebaja lo de la suya. Lo que se reconoció con el albarán ya está saldado.
    private static List<LineaContabilizable> DelDocumento(IEnumerable<LineaGasto> lineas)
    {
        var todas = lineas.Where(l => !l.Suplido).OrderBy(l => l.Orden).Select(l => Contabilizable(l) with { BaseReconocida = 0m }).ToList();
        var descuento = todas.Where(l => l.Descuento).Sum(l => l.Base);
        var rebajables = todas.Where(l => !l.Descuento && l.Base > 0m).ToList();
        if (rebajables.Exists(l => l.Cuenta is null))
        {
            rebajables.RemoveAll(l => l.Cuenta is not null);
        }

        if (descuento == 0m || rebajables.Count == 0)
        {
            return todas.ConvertAll(l => l with { Descuento = false });
        }

        var pesos = rebajables.ConvertAll(l => l.Base);
        return [.. todas.Where(l => !l.Descuento).Select(l => rebajables.FindIndex(x => ReferenceEquals(x, l)) is >= 0 and var i ? l with { Base = l.Base + Redondeo.Parte(descuento, pesos, i) } : l)];
    }

    private static List<SuplidoContabilizable> SuplidosDe(IReadOnlyList<Gasto> facturas) =>
        facturas.SelectMany(f => f._lineas.Where(l => l.Suplido).OrderBy(l => l.Orden)).Select(l => new SuplidoContabilizable(l.Cuenta, l.Descripcion, l.Base)).ToList();

    /// <summary>Lo que cambia cada una de las facturas rectificadas: lo de las líneas que dicen de cuál son y, de lo demás, su parte en proporción a lo que sumaba cada una.</summary>
    private static List<FacturaRectificada> LoQueCambia(IReadOnlyList<FacturaRectificada> facturas, IReadOnlyList<LineaGasto> lineas, ImportesGasto importes, IReadOnlyList<Gasto> registradas)
    {
        if (facturas.Count == 0)
        {
            return [];
        }

        var pesos = facturas.Select(f => registradas.Count == 0 ? 1m : Math.Abs(registradas.FirstOrDefault(g => g.Id == f.FacturaId)?.TotalDocumento ?? 0m)).ToList();
        if (pesos.Sum() == 0m)
        {
            pesos = pesos.ConvertAll(_ => 1m);
        }

        var suyo = facturas.Select(f => f.FacturaId is null ? 0m : lineas.Where(l => !l.Suplido && l.RectificaFacturaId == f.FacturaId).Sum(l => l.Base)).ToList();
        var resto = importes.Base - suyo.Sum();
        var bases = suyo.Select((b, i) => b + Redondeo.Parte(resto, pesos, i)).ToList();
        var delTotal = bases.TrueForAll(b => b >= 0m) || bases.TrueForAll(b => b <= 0m) ? bases.ConvertAll(Math.Abs) : pesos;
        if (delTotal.Sum() == 0m)
        {
            delTotal = pesos;
        }

        return facturas.Select((f, i) => f with { Cambia = bases[i], CambiaTotal = Redondeo.Parte(importes.TotalDivisa, delTotal, i) }).ToList();
    }

    /// <summary>Le da su número de registro, una sola vez.</summary>
    public void Numerar(string serie, int numero)
    {
        ArgumentNullException.ThrowIfNull(serie);
        if (Numero == 0)
        {
            (Serie, Ejercicio, Numero) = (serie, Fecha.Year, numero);
        }
    }

    public void EstablecerAutor(string? nombre) => RegistradoPor = Normalizar(nombre) is { } n ? n[..Math.Min(n.Length, 200)] : null;

    public Resultado EstablecerNotas(string? notas)
    {
        if (notas?.Trim().Length > LongitudMaximaNotas)
        {
            return Resultado.Fallo(Error.Validacion("gasto.texto_largo", $"Las notas internas admiten hasta {LongitudMaximaNotas} caracteres."));
        }

        NotasInternas = Normalizar(notas);
        return Resultado.Ok();
    }

    /// <summary>Le da otro identificador contable, para volver a contabilizarla con lo que vale ahora.</summary>
    /// <returns>El que tenía: el asiento que hay que deshacer.</returns>
    public Guid RenovarContable()
    {
        var anterior = ContableId;
        ContableId = Guid.NewGuid();
        return anterior;
    }

    /// <summary>
    /// Fija los datos de la factura del proveedor: su número y el NIF del proveedor. El NIF se guarda en
    /// mayúsculas y sin espacios, guiones ni puntos. Vacío = sin dato.
    /// </summary>
    public Resultado EstablecerFacturaProveedor(string? numeroFactura, string? nif)
    {
        var numero = Normalizar(numeroFactura);
        if (DocumentoExpedido is { } expedido && !string.Equals(numero, NumeroFacturaProveedor, StringComparison.Ordinal))
        {
            return Resultado.Fallo(Error.Conflicto("gasto.numero_documento_expedido",
                $"El nº {NumeroFacturaProveedor} es el {De(expedido)} expedido por la empresa con su serie: no se puede modificar."));
        }

        if (numero is not null && numero.Length > LongitudMaximaNumeroFactura)
        {
            return Resultado.Fallo(Error.Validacion("gasto.numero_factura_largo",
                $"El nº de la factura del proveedor admite hasta {LongitudMaximaNumeroFactura} caracteres."));
        }

        var nifLimpio = NormalizarNif(nif);
        if (nifLimpio is not null && nifLimpio.Length > LongitudMaximaNif)
        {
            return Resultado.Fallo(Error.Validacion("gasto.nif_largo", $"El NIF del proveedor admite hasta {LongitudMaximaNif} caracteres."));
        }

        NumeroFacturaProveedor = numero;
        ProveedorNif = nifLimpio;
        return Resultado.Ok();
    }

    /// <summary>
    /// Deja constancia de que la empresa expide por esta compra un <paramref name="tipo"/> de documento con el
    /// <paramref name="numero"/> que le toca en su serie el año del gasto (y el NIF del proveedor que figura en él). Una sola vez.
    /// </summary>
    public Resultado ExpedirDocumento(DocumentoExpedido tipo, string serie, int numero, string? nif, string? lugarOperacion)
    {
        if (DocumentoExpedido is { } ya)
        {
            return Resultado.Fallo(Error.Conflicto("gasto.documento_ya_expedido", $"Este gasto ya tiene {Nombre(ya)} {NumeroFacturaProveedor}."));
        }

        var lugar = EstablecerLugarOperacion(lugarOperacion);
        if (lugar.EsFallo)
        {
            return lugar;
        }

        DocumentoExpedido = tipo;
        (ExpedidoSerie, ExpedidoEjercicio, ExpedidoNumero) = (serie, Fecha.Year, numero);
        NumeroFacturaProveedor = $"{serie}{Fecha.Year}/{numero:D6}";
        ProveedorNif = NormalizarNif(nif) ?? ProveedorNif;
        return Resultado.Ok();
    }

    /// <summary>Fija el lugar donde se hizo la operación (vacío = sin dato).</summary>
    public Resultado EstablecerLugarOperacion(string? lugar)
    {
        var l = Normalizar(lugar);
        if (l is not null && l.Length > LongitudMaximaLugar)
        {
            return Resultado.Fallo(Error.Validacion("gasto.lugar_largo", $"El lugar de la operación admite hasta {LongitudMaximaLugar} caracteres."));
        }

        LugarOperacion = l;
        return Resultado.Ok();
    }

    /// <summary>
    /// Anota que el titular firmó el recibo de compensación (o que el proveedor aceptó la autofactura) en
    /// <paramref name="fecha"/>: no antes de la fecha del documento ni después de hoy.
    /// </summary>
    public Resultado MarcarFirmado(DateOnly fecha, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (DocumentoExpedido is not { } expedido)
        {
            return Resultado.Fallo(SinDocumento());
        }

        if (Estado == EstadoGasto.Anulado)
        {
            return Resultado.Fallo(Error.Conflicto("gasto.anulado", $"El gasto está anulado: {Nombre(expedido)} {NumeroFacturaProveedor} no tiene efecto."));
        }

        if (fecha < Fecha)
        {
            return Resultado.Fallo(Error.Validacion("gasto.firma_anterior",
                $"La firma no puede ser anterior a la fecha {De(expedido)} ({Fecha:dd/MM/yyyy})."));
        }

        if (fecha > reloj.Hoy)
        {
            return Resultado.Fallo(Error.Validacion("gasto.firma_futura", "La fecha de la firma no puede ser posterior a hoy."));
        }

        FirmadoEn = fecha;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Quita la constancia de la firma (se anotó por error).</summary>
    public Resultado QuitarFirma(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (DocumentoExpedido is null)
        {
            return Resultado.Fallo(SinDocumento());
        }

        FirmadoEn = null;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Cómo se nombra el documento en los mensajes («el recibo de compensación», «la autofactura»).</summary>
    public static string Nombre(DocumentoExpedido documento) => documento switch
    {
        Dominio.DocumentoExpedido.ReciboCompensacion => "el recibo de compensación",
        _ => "la autofactura",
    };

    /// <summary>El documento con «de» delante («del recibo de compensación», «de la autofactura»).</summary>
    public static string De(DocumentoExpedido documento) => documento switch
    {
        Dominio.DocumentoExpedido.ReciboCompensacion => "del recibo de compensación",
        _ => "de la autofactura",
    };

    private static Error SinDocumento() =>
        Error.Conflicto("gasto.sin_documento", "Este gasto no tiene recibo de compensación ni autofactura: la factura la expide el proveedor.");

    /// <summary>
    /// Fija la clave de retención. Sin retención no hay clave; con retención y sin clave indicada se
    /// aplica la de por defecto (G01). Rechaza una clave que no existe.
    /// </summary>
    public Resultado EstablecerClaveRetencion(string? clave)
    {
        var normalizada = Nucleo.Comun.ClaveRetencion.Normalizar(clave);
        if (normalizada.EsFallo)
        {
            return Resultado.Fallo(normalizada.Error);
        }

        ClaveRetencion = PorcentajeIrpf > 0m ? normalizada.Valor ?? Nucleo.Comun.ClaveRetencion.PorDefecto.Codigo : null;
        return Resultado.Ok();
    }

    /// <summary>NIF en mayúsculas, sin espacios, guiones ni puntos (null si queda vacío).</summary>
    public static string? NormalizarNif(string? nif)
    {
        if (string.IsNullOrWhiteSpace(nif))
        {
            return null;
        }

        var limpio = new string(nif.Where(c => !char.IsWhiteSpace(c) && c is not '-' and not '.').ToArray()).ToUpperInvariant();
        return limpio.Length == 0 ? null : limpio;
    }

    /// <summary>
    /// Genera los vencimientos del gasto desde su fecha (reemplaza los que hubiera): un plazo por cada uno de
    /// la forma de pago, a partes iguales (el último absorbe el redondeo), llevados a los días de pago del mes
    /// del proveedor. Al contado, un único vencimiento en la fecha del gasto. Deja <see cref="FechaVencimiento"/>
    /// en la del último plazo.
    /// </summary>
    public void GenerarVencimientos(Guid? formaPagoId, bool generaVencimiento, int diasPrimerPlazo, int numeroPlazos, int diasEntrePlazos, IReadOnlyCollection<int>? diasPago,
        bool finDeMes = false, IReadOnlyList<TramoVencimiento>? tramos = null)
    {
        FormaPagoId = formaPagoId is { } f && f != Guid.Empty ? f : null;
        if (TotalDivisa <= 0m)
        {
            // Lo que abona el proveedor no espera a ningún plazo.
            PonerVencimientos([new PlazoDePago(FechaFactura, TotalDivisa)]);
            return;
        }

        PonerVencimientos(CalendarioVencimientos.CalcularConDiasPago(TotalDivisa, FechaFactura, generaVencimiento, diasPrimerPlazo, numeroPlazos, diasEntrePlazos, diasPago, finDeMes, tramos)
            .Select(v => new PlazoDePago(v.Fecha, v.Importe)).ToList());
    }

    /// <summary>Pone los plazos de pago que se indican: han de sumar el total y ninguno puede vencer antes de la fecha de la factura.</summary>
    public Resultado EstablecerVencimientos(Guid? formaPagoId, IReadOnlyList<PlazoDePago> plazos)
    {
        ArgumentNullException.ThrowIfNull(plazos);
        var suma = plazos.Sum(p => Redondeo.Dos(p.Importe));
        if ((plazos.Count is 0 or > MaximoVencimientos ? Error.Validacion("gasto.vencimientos", $"Indica entre 1 y {MaximoVencimientos} vencimientos.")
            : plazos.Any(p => p.Fecha < FechaFactura) ? Error.Validacion("gasto.vencimiento_anterior", "Un vencimiento no puede ser anterior a la fecha de la factura.")
            : plazos.Count > 1 && plazos.Any(p => p.Importe <= 0m) ? Error.Validacion("gasto.vencimientos", "El importe de cada vencimiento ha de ser mayor que cero.")
            : suma != TotalDivisa ? Error.Validacion("gasto.vencimientos", $"Los vencimientos suman {Moneda.Formatear(suma)} y el total de la factura es {Moneda.Formatear(TotalDivisa)}.")
            : null) is { } noVale)
        {
            return Resultado.Fallo(noVale);
        }

        FormaPagoId = formaPagoId is { } f && f != Guid.Empty ? f : null;
        PonerVencimientos(plazos.OrderBy(p => p.Fecha).Select(p => p with { Importe = Redondeo.Dos(p.Importe) }).ToList());
        return Resultado.Ok();
    }

    // Los céntimos que bailen al pasar cada plazo a euros los lleva el último.
    private void PonerVencimientos(List<PlazoDePago> plazos)
    {
        _vencimientos.Clear();
        var acumulado = 0m;
        for (var i = 0; i < plazos.Count; i++)
        {
            var importe = i == plazos.Count - 1 ? Total - acumulado : Moneda.AEuros(plazos[i].Importe);
            acumulado += importe;
            _vencimientos.Add(new VencimientoGasto(EmpresaId, i + 1, plazos[i].Fecha, importe, Moneda.EsEuro ? null : plazos[i].Importe));
        }

        FechaVencimiento = _vencimientos[^1].Fecha;
    }

    /// <summary>Clasifica el gasto en una actividad de negocio (snapshot del proveedor). Null/vacío = sin actividad.</summary>
    public void EstablecerActividad(Guid? actividadNegocioId) =>
        ActividadNegocioId = actividadNegocioId is { } a && a != Guid.Empty ? a : null;

    /// <summary>Imputa el gasto a un centro de coste (dimensión analítica). Null/vacío = sin centro.</summary>
    public void EstablecerCentroCoste(Guid? centroCosteId) => EstablecerCentros(new(centroCosteId, []));

    /// <summary>Imputa el gasto a un centro de coste o lo reparte entre los de sus artículos.</summary>
    public void EstablecerCentros(CentrosDeDocumento centros)
    {
        ArgumentNullException.ThrowIfNull(centros);
        CentroCosteId = centros.CentroCosteId is { } c && c != Guid.Empty ? c : null;
        RepartoCentros = CentroCosteId is null ? centros.Reparto : [];
    }

    /// <summary>
    /// Modifica los datos <b>no contables</b> del gasto (concepto, fecha, proveedor). Los importes
    /// (base, IVA, IRPF) no se tocan: cambiarlos equivale a anular y volver a registrar, para no
    /// desencajar la contabilización. Solo sobre un gasto registrado.
    /// </summary>
    public Resultado Modificar(string? concepto, DateOnly fecha, Guid? proveedorId, string? proveedorTexto, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoGasto.Registrado)
        {
            return Resultado.Fallo(Error.Conflicto("gasto.no_modificable", "Solo se modifica un gasto registrado. Para cambiar importes, anúlalo y vuelve a registrarlo."));
        }

        if (string.IsNullOrWhiteSpace(concepto))
        {
            return Resultado.Fallo(Error.Validacion("gasto.concepto_vacio", "El concepto es obligatorio."));
        }

        if (concepto.Trim().Length > LongitudMaximaConcepto)
        {
            return Resultado.Fallo(Error.Validacion("gasto.concepto_largo", "El concepto es demasiado largo."));
        }

        if ((DocumentoFijo(proveedorId, fecha) ?? OtroAnio(fecha)) is { } fijo)
        {
            return Resultado.Fallo(fijo);
        }

        Concepto = concepto.Trim();
        if (FechaFactura == Fecha || FechaFactura > fecha)
        {
            FechaFactura = fecha;
        }

        Fecha = fecha;
        ProveedorId = proveedorId;
        ProveedorTexto = Normalizar(proveedorTexto);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    public Resultado Anular(IReloj reloj, string? motivo = null, string? quien = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (motivo?.Trim().Length > LongitudMaximaMotivo)
        {
            return Resultado.Fallo(Error.Validacion("gasto.texto_largo", $"El motivo admite hasta {LongitudMaximaMotivo} caracteres."));
        }

        Estado = EstadoGasto.Anulado;
        (MotivoAnulacion, AnuladoPor) = (Normalizar(motivo), Normalizar(quien) is { } n ? n[..Math.Min(n.Length, Autor.LongitudMaximaNombre)] : null);
        AnuladoEn = ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>
    /// Marca el gasto como <b>pendiente de aprobación</b> (supera el umbral). Mientras esté pendiente
    /// no es efectivo: se retira el evento de alta para que no se contabilice ni dispare webhooks
    /// hasta que lo apruebe un aprobador.
    /// </summary>
    public void MarcarPendienteAprobacion(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoGasto.Registrado)
        {
            return;
        }

        Estado = EstadoGasto.PendienteAprobacion;
        ActualizadoEn = reloj.AhoraUtc;
        LimpiarEventos();
    }

    /// <summary>Aprueba un gasto pendiente: pasa a registrado y vuelve a emitir el evento de alta.</summary>
    public Resultado Aprobar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoGasto.PendienteAprobacion)
        {
            return Resultado.Fallo(Error.Conflicto("gasto.no_pendiente", "El gasto no está pendiente de aprobación."));
        }

        Estado = EstadoGasto.Registrado;
        ActualizadoEn = reloj.AhoraUtc;
        RegistrarEvento(new GastoRegistrado(Id, EmpresaId, Total, reloj.AhoraUtc));
        return Resultado.Ok();
    }

    /// <summary>Rechaza un gasto pendiente: queda anulado y no llega a contabilizarse.</summary>
    public Resultado RechazarAprobacion(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoGasto.PendienteAprobacion)
        {
            return Resultado.Fallo(Error.Conflicto("gasto.no_pendiente", "El gasto no está pendiente de aprobación."));
        }

        return Anular(reloj, "Rechazada en su aprobación.");
    }

    private static string? Normalizar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
