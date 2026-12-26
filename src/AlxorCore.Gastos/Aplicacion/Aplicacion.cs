using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Gastos.Aplicacion;

/// <summary>Un vencimiento (plazo de pago) de un gasto.</summary>
/// <param name="Importe">En euros.</param>
public sealed record VencimientoGastoDto(int Numero, DateOnly Fecha, decimal Importe)
{
    /// <summary>En la moneda de la factura. Null = en euros.</summary>
    public decimal? ImporteDivisa { get; init; }
}

/// <summary>Un vencimiento de un gasto con lo que queda por pagar de él.</summary>
public sealed record VencimientoGastoPendiente(int Numero, DateOnly Fecha, decimal Importe, decimal Pendiente);

/// <summary>
/// Vista de un gasto. <paramref name="FormaPagoId"/>, <paramref name="FechaVencimiento"/> y
/// <paramref name="Vencimientos"/> dicen cómo y cuándo se paga: la forma de pago, la fecha del último plazo y
/// los plazos (uno solo si es al contado).
/// </summary>
public sealed record GastoDto(
    Guid Id, Guid? ProveedorId, string? ProveedorTexto, string Concepto, DateOnly Fecha,
    decimal BaseImponible, string CodigoIva, decimal PorcentajeIva, decimal CuotaIva,
    decimal PorcentajeIrpf, decimal RetencionIrpf, decimal Total, string Estado, string? AvisoRiesgo = null,
    Guid? ActividadNegocioId = null, Guid? CentroCosteId = null,
    string? NumeroFacturaProveedor = null, string? ProveedorNif = null, string? ClaveRetencion = null,
    Guid? FormaPagoId = null, DateOnly? FechaVencimiento = null, IReadOnlyList<VencimientoGastoDto>? Vencimientos = null,
    string? DocumentoExpedido = null, string? LugarOperacion = null, DateOnly? FirmadoEn = null,
    IReadOnlyList<ImporteCentroDto>? CentrosCoste = null)
{
    /// <summary>Su número de registro en la empresa.</summary>
    public string? NumeroCompleto { get; init; }

    /// <summary>Con el que está en la contabilidad: cambia al rehacer su asiento.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid ContableId { get; init; }

    /// <summary>La de expedición de la factura del proveedor. Null = la de registro.</summary>
    public DateOnly? FechaFactura { get; init; }

    /// <summary>La de la entrega o del servicio, si no es la de expedición.</summary>
    public DateOnly? FechaOperacion { get; init; }

    /// <summary>Las líneas. Vacías si se ha leído en un listado.</summary>
    public IReadOnlyList<LineaGastoDto> Lineas { get; init; } = [];

    /// <summary>Lo que suma cada impuesto.</summary>
    public IReadOnlyList<DesgloseGasto> Desglose { get; init; } = [];

    /// <summary>La que liquida la empresa en las adquisiciones intracomunitarias y en la inversión del sujeto pasivo.</summary>
    public decimal CuotaAutoliquidada { get; init; }

    public decimal CuotaRecargo { get; init; }

    /// <summary>Los impuestos que no se deducen: son más gasto.</summary>
    public decimal NoDeducible { get; init; }

    public decimal Suplidos { get; init; }

    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>Las unidades de esa moneda por un euro.</summary>
    public decimal Cambio { get; init; } = 1m;

    public bool CambioPactado { get; init; }

    /// <summary>Sus impuestos son IGIC y no IVA.</summary>
    public bool Igic { get; init; }

    /// <summary>Lo que cobra el proveedor, en la moneda de la factura.</summary>
    public decimal? TotalDivisa { get; init; }

    /// <summary>El total en la moneda de la factura, solo si no es el euro: la que se paga en su moneda.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public decimal? TotalEnOtraMoneda => DivisasConocidas.EsEuro(Divisa) ? null : TotalDivisa;

    public string? NotasInternas { get; init; }

    public string? RegistradoPor { get; init; }

    public DateTimeOffset? CreadoEn { get; init; }

    /// <summary>Por qué se anuló o se rechazó.</summary>
    public string? MotivoAnulacion { get; init; }

    public string? AnuladoPor { get; init; }

    public DateTimeOffset? AnuladoEn { get; init; }

    /// <summary>Lo que rectifica, si es una rectificativa del proveedor: sus importes son lo que cambia. Null = es una factura.</summary>
    public RectificacionCompra? Rectificacion { get; init; }

    /// <summary>Si es una declaración de importación, sus datos: el desglose es el IVA que liquida la aduana y las líneas, los aranceles. Null = es una factura.</summary>
    public DatosDua? Dua { get; init; }

    /// <summary>Es de un proveedor de fuera del territorio del impuesto: el IVA de su mercancía se liquida con un DUA.</summary>
    public bool Importacion { get; init; }

    /// <summary>El total que lleva escrito, en su moneda. En una rectificativa por sustitución no es lo que cambia (<see cref="TotalDivisa"/>).</summary>
    public decimal? TotalDocumento { get; init; }

    /// <summary>Lo que cuesta: la base y los impuestos que no se deducen.</summary>
    public decimal Coste => BaseImponible + NoDeducible;

    /// <summary>El desglose, que en un gasto de una sola base es ella.</summary>
    public IReadOnlyList<DesgloseGasto> PorImpuesto() => Desglose.Count > 0 ? Desglose
        : [new DesgloseGasto(CodigoIva, PorcentajeIva, 0m, OperacionDe(CodigoIva), 100m, BaseImponible, CuotaIva, 0m, CuotaIva)];

    private static OperacionCompra OperacionDe(string codigo) => codigo.ToUpperInvariant() switch
    {
        "INTRA" => OperacionCompra.Intracomunitaria,
        "ISP" => OperacionCompra.InversionSujetoPasivo,
        "IVA0" => OperacionCompra.Exenta,
        Impuesto.CodigoNoSujeto => OperacionCompra.NoSujeta,
        ['R', 'E', 'A', 'G', 'P', ..] => OperacionCompra.Agricultura,
        _ => OperacionCompra.Interior,
    };

    public static GastoDto Desde(Gasto g) => new(
        g.Id, g.ProveedorId, g.ProveedorTexto, g.Concepto, g.Fecha, g.BaseImponible, g.CodigoIva, g.PorcentajeIva, g.CuotaIva,
        g.PorcentajeIrpf, g.RetencionIrpf, g.Total, g.Estado.ToString(), ActividadNegocioId: g.ActividadNegocioId, CentroCosteId: g.CentroCosteId,
        NumeroFacturaProveedor: g.NumeroFacturaProveedor, ProveedorNif: g.ProveedorNif, ClaveRetencion: g.ClaveRetencion,
        FormaPagoId: g.FormaPagoId, FechaVencimiento: g.FechaVencimiento,
        Vencimientos: g.Vencimientos.OrderBy(v => v.Numero).Select(v => new VencimientoGastoDto(v.Numero, v.Fecha, v.Importe) { ImporteDivisa = v.ImporteDivisa }).ToList(),
        DocumentoExpedido: g.DocumentoExpedido?.ToString(), LugarOperacion: g.LugarOperacion, FirmadoEn: g.FirmadoEn,
        CentrosCoste: RepartoCentros.Partes(g.CentroCosteId, g.RepartoCentros, g.BaseImponible + g.NoDeducible))
    {
        NumeroCompleto = g.Numero == 0 ? null : g.NumeroCompleto, ContableId = g.ContableId, FechaFactura = g.FechaFactura, FechaOperacion = g.FechaOperacion,
        Lineas = g.Lineas.Select(LineaGastoDto.Desde).ToList(), Desglose = g.Desglose, CuotaAutoliquidada = g.CuotaAutoliquidada, CuotaRecargo = g.CuotaRecargo, NoDeducible = g.NoDeducible,
        Suplidos = g.Suplidos, Divisa = g.Divisa, Cambio = g.Moneda.PorEuro, CambioPactado = g.CambioPactado, TotalDivisa = g.TotalDivisa, NotasInternas = g.NotasInternas, Igic = g.Igic,
        RegistradoPor = g.RegistradoPor, CreadoEn = g.CreadoEn, MotivoAnulacion = g.MotivoAnulacion, AnuladoPor = g.AnuladoPor, AnuladoEn = g.AnuladoEn, Rectificacion = g.Rectificacion,
        TotalDocumento = g.TotalDocumentoDivisa, Dua = g.Dua, Importacion = g.Importacion,
    };

    /// <summary>Sus vencimientos. Sin plazos guardados, uno con todo.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public IReadOnlyList<VencimientoGastoDto> Plazos =>
        Vencimientos is { Count: > 0 } vs ? vs : [new VencimientoGastoDto(1, FechaVencimiento ?? Fecha, Total) { ImporteDivisa = TotalDivisa }];

    /// <summary>
    /// Plazos del gasto con lo que queda por pagar de cada uno: lo ya <paramref name="pagado"/> salda el plazo al que se apuntó y, si no se apuntó a
    /// ninguno, los que vencen antes. Un gasto sin plazos guardados vence entero en su fecha de vencimiento (o en la del gasto).
    /// </summary>
    /// <param name="enDivisa">Lo pagado y lo que queda van en la moneda de la factura.</param>
    public IReadOnlyList<VencimientoGastoPendiente> PendientePorVencimiento(decimal pagado, bool enDivisa = false, PagadoPorPlazo? asignado = null)
    {
        var plazos = enDivisa ? Plazos.Select(v => v with { Importe = v.ImporteDivisa ?? v.Importe }).ToList() : Plazos;
        var importes = plazos.ToDictionary(v => v.Numero, v => v.Importe);
        return RepartoPlazos.Pendiente(plazos.Select(v => new PlazoPendiente(v.Numero, v.Fecha, v.Importe)), pagado, enDivisa ? asignado?.EnDivisa : asignado?.Euros)
            .Select(p => new VencimientoGastoPendiente(p.Numero, p.Fecha, importes[p.Numero], importes[p.Numero] < 0m ? Math.Min(0m, p.Importe) : Math.Max(0m, p.Importe))).ToList();
    }

    /// <summary>
    /// Referencia del gasto en la contabilidad: «Fra. {nº del proveedor} · {concepto}» si tiene factura («Recibo …» o
    /// «Autofra. …» si el documento lo expidió la empresa); si no, el concepto.
    /// </summary>
    public static string Referencia(string? numeroFacturaProveedor, string concepto, DocumentoExpedido? documento = null, bool rectificativa = false) =>
        string.IsNullOrWhiteSpace(numeroFacturaProveedor) ? concepto
        : rectificativa ? $"Rectif. {numeroFacturaProveedor} · {concepto}"
        : documento switch
        {
            Dominio.DocumentoExpedido.ReciboCompensacion => $"Recibo {numeroFacturaProveedor} · {concepto}",
            Dominio.DocumentoExpedido.Autofactura => $"Autofra. {numeroFacturaProveedor} · {concepto}",
            _ => $"Fra. {numeroFacturaProveedor} · {concepto}",
        };
}

/// <summary>Repositorio de gastos (escritura).</summary>
public interface IRepositorioGastos
{
    Task<Gasto?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    void Agregar(Gasto gasto);

    /// <summary>Borra el gasto (solo permitido por el caso de uso cuando no tiene efectos vivos).</summary>
    void Eliminar(Gasto gasto);

    /// <summary>El número que le toca al siguiente recibo o autofactura de la serie. Queda reservado hasta que se guarda, y si no se guarda lo lleva otro.</summary>
    Task<int> SiguienteNumeroAsync(Guid empresaId, DocumentoExpedido documento, NumeracionSerie serie, CancellationToken ct = default);

    /// <summary>El número de registro que le toca a la siguiente factura de la serie, reservado hasta que se guarda.</summary>
    Task<int> SiguienteRegistroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default);

    /// <summary>Si hay alguna registrada después en la misma serie y año.</summary>
    Task<bool> HayPosterioresAsync(Gasto gasto, CancellationToken ct = default);

    /// <summary>La factura que ya está registrada con ese número del mismo proveedor (por su ficha o por su NIF) y del mismo año. Null si no hay ninguna.</summary>
    /// <param name="excepto">La propia factura, si se está cambiando.</param>
    Task<FacturaRepetida?> RepetidaAsync(Guid empresaId, Guid? proveedorId, string? nif, string numero, int anio, Guid? excepto, CancellationToken ct = default);

    /// <summary>Las rectificativas de esas facturas, también las anuladas, por orden de fecha.</summary>
    Task<IReadOnlyList<RectificativaDeFactura>> RectificativasDeAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<RectificativaDeFactura>>([]);

    /// <summary>La declaración de importación sin anular que tiene ese número; si hay varias, porque se rectificó, la primera.</summary>
    /// <param name="admitida">Solo la que se admitió ese día.</param>
    Task<Gasto?> DuaConNumeroAsync(Guid empresaId, string numero, DateOnly? admitida, Guid? excepto, CancellationToken ct = default) => Task.FromResult<Gasto?>(null);

    /// <summary>Las facturas de su acreedor que liquidan algo de ese documento. Sin las anuladas.</summary>
    Task<IReadOnlyList<FacturaQueLiquida>> LiquidanAsync(Guid empresaId, Guid documentoId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<FacturaQueLiquida>>([]);
}

/// <summary>Una factura de compra ya registrada con el mismo número.</summary>
public sealed record FacturaRepetida(Guid Id, string NumeroCompleto, DateOnly Fecha, decimal Total);

/// <summary>
/// Filtros de búsqueda de gastos en servidor (todos opcionales). <paramref name="Texto"/> busca en el
/// concepto, en el nombre del proveedor, en el nº de su factura y en su NIF. <paramref name="Documento"/> deja los que
/// llevan un documento expedido por la empresa («ReciboCompensacion», «Autofactura» o «Expedido» para cualquiera de los
/// dos) y <paramref name="SinFirmar"/>, los de esos que aún no constan firmados.
/// </summary>
public sealed record FiltroGastos(
    string? Texto = null,
    string? Estado = null,
    DateOnly? Desde = null,
    DateOnly? Hasta = null,
    decimal? ImporteMin = null,
    decimal? ImporteMax = null,
    Guid? ProveedorId = null,
    string? Documento = null,
    bool? SinFirmar = null);

/// <summary>Suma (base imponible) de gastos imputados a un centro de coste (null = sin centro) en un periodo.</summary>
public sealed record TotalCentroGasto(Guid? CentroCosteId, decimal Base);

/// <summary>Consultas de lectura de gastos (las usan la API, Tesorería e Informes).</summary>
public interface IConsultaGastos
{
    Task<GastoDto?> ObtenerAsync(Guid gastoId, CancellationToken ct = default);

    Task<IReadOnlyList<GastoDto>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Búsqueda paginada y filtrada de gastos (el filtrado ocurre en la base de datos).</summary>
    Task<PaginaResultado<GastoDto>> BuscarAsync(Guid empresaId, FiltroGastos filtro, Paginacion paginacion, CancellationToken ct = default);

    /// <summary>Suma de gastos computables (registrados) por centro de coste en un periodo, para el informe analítico.</summary>
    Task<IReadOnlyList<TotalCentroGasto>> TotalesPorCentroAsync(Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default);

    /// <summary>Las rectificativas de unas facturas, también las anuladas y las pendientes de aprobación, de la primera a la última.</summary>
    Task<IReadOnlyList<RectificativaDeFactura>> RectificativasDeAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<RectificativaDeFactura>>([]);
}

/// <summary>Las fechas de unas facturas recibidas, sin leerlas enteras.</summary>
public interface IConsultaFechasGasto
{
    /// <summary>La fecha de cada una; no salen las que no existen ni las anuladas.</summary>
    Task<IReadOnlyDictionary<Guid, DateOnly>> FechasAsync(Guid empresaId, IReadOnlyCollection<Guid> gastoIds, CancellationToken ct = default);
}

/// <summary>
/// Criterio único de qué gasto computa en impuestos (303, 390, 347, 349, 111/190, SII), libros de IVA
/// e informes: solo el <b>registrado</b>. Un gasto anulado no existe a efectos fiscales y uno pendiente
/// de aprobación todavía no se ha aceptado (ni se contabiliza ni se paga). Centralizado para que todos
/// los consumidores apliquen exactamente el mismo filtro, igual que <c>EstadosVentaFactura</c> en ventas.
/// </summary>
public static class EstadosGasto
{
    public static bool Computa(string estado) =>
        string.Equals(estado, nameof(EstadoGasto.Registrado), StringComparison.OrdinalIgnoreCase);
}

/// <summary>Unidad de trabajo del módulo Gastos.</summary>
public interface IUnidadDeTrabajoGastos : IUnidadDeTrabajo;

/// <summary>Datos para registrar un gasto.</summary>
public sealed record RegistrarGastoComando(
    string Concepto,
    decimal BaseImponible,
    Guid? ProveedorId = null,
    string? ProveedorTexto = null,
    string? CodigoIva = null,
    decimal? PorcentajeIrpf = null,
    DateOnly? Fecha = null,
    Guid? FormaPagoId = null,
    Guid? ActividadNegocioId = null,
    Guid? CentroCosteId = null,
    string? NumeroFacturaProveedor = null,
    string? ProveedorNif = null,
    string? ClaveRetencion = null,
    string? LugarOperacion = null)
{
    /// <summary>Las líneas de la factura. Null = una sola con el concepto, la base y el IVA indicados.</summary>
    public IReadOnlyList<LineaFacturaCompraComando>? Lineas { get; init; }

    /// <summary>La serie de su número de registro. Null = la del proveedor, la del centro o la general.</summary>
    public string? Serie { get; init; }

    /// <summary>La de expedición de la factura del proveedor. Null = la de registro (<paramref name="Fecha"/>).</summary>
    public DateOnly? FechaFactura { get; init; }

    public DateOnly? FechaOperacion { get; init; }

    /// <summary>Null = la del proveedor si la factura trae líneas; en euros, si solo se indica su base.</summary>
    public string? Divisa { get; init; }

    /// <summary>Las unidades por un euro, si se han acordado. Null = el cambio de la fecha de la factura.</summary>
    public decimal? Cambio { get; init; }

    /// <summary>Las cuotas que trae escritas la factura, si difieren en unos céntimos de las calculadas.</summary>
    public IReadOnlyList<CuotaIndicada>? Cuotas { get; init; }

    /// <summary>El total que trae escrito la factura, en su moneda. Si se indica, ha de coincidir con el calculado.</summary>
    public decimal? TotalFactura { get; init; }

    /// <summary>Los plazos de pago. Null = los de la forma de pago y las condiciones del proveedor.</summary>
    public IReadOnlyList<VencimientoFacturaCompraComando>? Vencimientos { get; init; }

    public string? NotasInternas { get; init; }

    /// <summary>Lo que rectifica, si es una rectificativa del proveedor. Al corregirla, null = lo que ya decía.</summary>
    public RectificacionCompraComando? Rectifica { get; init; }

    /// <summary>Si es una declaración de importación, sus datos. Al corregirla, null = los que ya tenía.</summary>
    public DuaComando? Dua { get; init; }

    /// <summary>La de los pedidos de los que viene, si no se indica otra. Null = la del proveedor. La pone el módulo de Compras.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? FormaPagoHabitual { get; init; }
}

/// <summary>
/// Qué documento expide la propia empresa por una compra: al agricultor del REAGP, el recibo de compensación (no
/// factura); al proveedor con acuerdo de autofacturación vigente en la fecha, la autofactura. A los demás no se les
/// expide nada: la factura la hace el proveedor.
/// </summary>
public static class DocumentosDeCompra
{
    /// <summary>El documento que expide la empresa por una compra del <paramref name="proveedor"/> en <paramref name="fecha"/> (null = ninguno).</summary>
    public static DocumentoExpedido? Para(ProveedorDto? proveedor, DateOnly fecha) =>
        proveedor is null ? null
        : proveedor.RegimenIva == RegimenIvaProveedor.Agricultura ? DocumentoExpedido.ReciboCompensacion
        : proveedor.AutofacturacionDesde is { } desde && desde <= fecha ? DocumentoExpedido.Autofactura
        : null;

    /// <summary>Tipo de documento de la serie que numera el documento.</summary>
    public static AlxorCore.Organizacion.Dominio.TipoDocumento Serie(DocumentoExpedido documento, bool rectificativa = false) =>
        documento == DocumentoExpedido.ReciboCompensacion
            ? AlxorCore.Organizacion.Dominio.TipoDocumento.ReciboCompensacion
            : rectificativa ? AlxorCore.Organizacion.Dominio.TipoDocumento.AutofacturaRectificativa
            : AlxorCore.Organizacion.Dominio.TipoDocumento.Autofactura;

    /// <summary>
    /// Lo que el documento necesita para expedirse: que no se indique el nº de una factura del proveedor (el número lo
    /// pone la serie) y el NIF y el domicilio del titular, que figuran en él.
    /// </summary>
    public static Error? Validar(DocumentoExpedido documento, ProveedorDto proveedor, string? numeroIndicado, string? nif)
    {
        ArgumentNullException.ThrowIfNull(proveedor);
        var nombre = Gasto.Nombre(documento);
        if (!string.IsNullOrWhiteSpace(numeroIndicado))
        {
            return Error.Validacion("gasto.numero_documento_expedido", documento == DocumentoExpedido.ReciboCompensacion
                ? $"«{proveedor.Nombre}» está en el régimen especial de la agricultura (REAGP) y no factura: la empresa le expide el recibo de compensación con su serie al registrar la compra. Deja vacío el nº de factura."
                : $"Con «{proveedor.Nombre}» hay acuerdo de autofacturación: la empresa expide su factura con la serie de autofacturas al registrar la compra. Deja vacío el nº de factura.");
        }

        if (string.IsNullOrWhiteSpace(nif))
        {
            return Error.Validacion("gasto.documento_sin_nif", $"Para expedir {nombre} a «{proveedor.Nombre}» se requiere su NIF: complétalo en su ficha.");
        }

        if (string.IsNullOrWhiteSpace(proveedor.Calle) || string.IsNullOrWhiteSpace(proveedor.Poblacion))
        {
            return Error.Validacion("gasto.documento_sin_domicilio",
                $"Para expedir {nombre} a «{proveedor.Nombre}» se requiere su domicilio (calle y población): complétalo en su ficha.");
        }

        return null;
    }
}

/// <summary>
/// Caso de uso: registrar un gasto. Si se indica un proveedor de la ficha, se copian su nombre, su NIF y
/// su clave de retención, y lo que el comando deja sin indicar lo pone la ficha: el IVA (el de la clase de
/// su régimen de IVA o su IVA por defecto) y la retención de IRPF. Lo indicado en el comando prevalece.
/// </summary>
public sealed class RegistrarGasto
{
    private readonly PreparacionFacturaCompra _preparacion;
    private readonly IRepositorioGastos _gastos;
    private readonly IUnidadDeTrabajoGastos _unidadDeTrabajo;
    private readonly EncolarSalidaGastos _encolarSalida;
    private readonly DespacharSalidaGastos _despacharSalida;
    private readonly IPagosAutomaticos _pagos;
    private readonly IConsultaRiesgo _riesgo;
    private readonly IConsultaEmpresas _empresas;
    private readonly IFlujoAprobaciones _aprobaciones;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IControlBloqueoDocumentos _periodos;
    private readonly IResolverSerie _series;
    private readonly ImputacionCentros _centros;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IAbonosDeProveedor? _abonos;
    private readonly IReloj _reloj;

    /// <summary>Código de tipo de documento usado en las reglas de aprobación de gastos.</summary>
    public const string TipoDocumentoAprobacion = "Gasto";

    /// <summary>Lo que miran las reglas de aprobación.</summary>
    internal static DocumentoPorAprobar PorAprobar(Gasto gasto) => new(TipoDocumentoAprobacion, gasto.Total, gasto.CentroCosteId);

    /// <summary>Cómo reconoce la factura quien la ha de aprobar.</summary>
    internal static string ReferenciaDe(Gasto gasto) => $"{gasto.NumeroCompleto} · {gasto.ProveedorTexto ?? gasto.Concepto}";

    public RegistrarGasto(
        PreparacionFacturaCompra preparacion,
        IRepositorioGastos gastos,
        IUnidadDeTrabajoGastos unidadDeTrabajo,
        EncolarSalidaGastos encolarSalida,
        DespacharSalidaGastos despacharSalida,
        IPagosAutomaticos pagos,
        IConsultaRiesgo riesgo,
        IConsultaEmpresas empresas,
        IFlujoAprobaciones aprobaciones,
        ControlBloqueosTercero bloqueos,
        IControlBloqueoDocumentos periodos,
        IResolverSerie series,
        ImputacionCentros centros,
        IUsuariosDeEmpresa usuarios,
        IReloj reloj,
        IAbonosDeProveedor? abonos = null)
    {
        _abonos = abonos;
        _preparacion = preparacion;
        _gastos = gastos;
        _unidadDeTrabajo = unidadDeTrabajo;
        _encolarSalida = encolarSalida;
        _despacharSalida = despacharSalida;
        _pagos = pagos;
        _riesgo = riesgo;
        _empresas = empresas;
        _aprobaciones = aprobaciones;
        _bloqueos = bloqueos;
        _periodos = periodos;
        _series = series;
        _centros = centros;
        _usuarios = usuarios;
        _reloj = reloj;
    }

    /// <summary>Un mismo concepto no se puede liquidar en dos facturas a la vez.</summary>
    internal static Task BloquearConceptosAsync(IUnidadDeTrabajoGastos unidad, Guid empresaId, RegistrarGastoComando comando, CancellationToken ct) =>
        comando.Lineas?.Any(l => l.Liquida is { Count: > 0 }) == true ? unidad.BloquearAsync(Turnos.De("conceptos_acreedor", empresaId), ct) : Task.CompletedTask;

    public async Task<Resultado<GastoDto>> EjecutarAsync(Guid empresaId, RegistrarGastoComando comando, CancellationToken ct = default)
        => await EjecutarAsync(empresaId, comando, Guid.Empty, [], ct).ConfigureAwait(false);

    public async Task<Resultado<GastoDto>> EjecutarAsync(Guid empresaId, RegistrarGastoComando comando, Guid solicitanteUsuarioId, CancellationToken ct = default)
        => await EjecutarAsync(empresaId, comando, solicitanteUsuarioId, [], ct).ConfigureAwait(false);

    /// <summary>
    /// Registra un gasto. Si <paramref name="solicitanteUsuarioId"/> no es vacío (alta iniciada por un
    /// usuario) y el importe supera el umbral de aprobación configurado, el gasto queda <b>pendiente
    /// de aprobación</b> (sin contabilizar ni pagar) y se abre una solicitud; en otro caso se registra
    /// normalmente. Los gastos generados por otros flujos (recepción, contabilización) pasan
    /// <c>Guid.Empty</c> y no pasan por el control de aprobación.
    /// </summary>
    /// <param name="vienen">Los pedidos o albaranes que se facturan, que dicen la moneda si no se indica otra.</param>
    public async Task<Resultado<GastoDto>> EjecutarAsync(Guid empresaId, RegistrarGastoComando comando, Guid solicitanteUsuarioId, IReadOnlyCollection<IDocumentoConMoneda> vienen,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        // El centro que elige quien registra el gasto ha de existir y estar activo; el del pedido que se factura ya se comprobó.
        if (solicitanteUsuarioId != Guid.Empty)
        {
            foreach (var centro in (comando.Lineas ?? []).Select(l => l.CentroCosteId).Append(comando.CentroCosteId).Distinct())
            {
                if (await _centros.ComprobarAsync(empresaId, centro, ct: ct).ConfigureAwait(false) is { } centroNoValido)
                {
                    return Resultado.Fallo<GastoDto>(centroNoValido);
                }
            }
        }

        await BloquearConceptosAsync(_unidadDeTrabajo, empresaId, comando, ct).ConfigureAwait(false);
        var resuelta = await _preparacion.PrepararAsync(empresaId, comando, vienen: vienen, ct: ct).ConfigureAwait(false);
        if (resuelta.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(resuelta.Error);
        }

        var preparada = resuelta.Valor;
        var (ficha, formaPago) = (preparada.Ficha, preparada.FormaPago);
        if (await _periodos.NoAdmiteAsync(empresaId, AlxorCore.Organizacion.Dominio.TipoDocumento.FacturaCompra, preparada.Datos.Fecha, "gasto", ct).ConfigureAwait(false) is { } cerrado)
        {
            return Resultado.Fallo<GastoDto>(cerrado);
        }

        var gasto = Gasto.RegistrarFactura(empresaId, preparada.Datos, _reloj);
        if (gasto.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(gasto.Error);
        }

        // Todo al centro indicado o, sin él, cada línea al suyo o al de su artículo.
        var centros = await CentrosAsync(_centros, empresaId, comando.CentroCosteId, gasto.Valor, ct).ConfigureAwait(false);
        if (PreparacionFacturaCompra.Completar(gasto.Valor, preparada, comando, centros) is { EsFallo: true } noVale)
        {
            return Resultado.Fallo<GastoDto>(noVale.Error);
        }

        if (PreparacionFacturaCompra.NoCuadra(gasto.Valor, comando.TotalFactura) is { } noCuadra)
        {
            return Resultado.Fallo<GastoDto>(noCuadra);
        }

        gasto.Valor.EstablecerAutor((await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Nombre);

        // Control de riesgo del proveedor (antes de guardar). Configurable por empresa: avisar o bloquear.
        string? avisoRiesgo = null;
        if (ficha is { LimiteRiesgo: { } limite })
        {
            var riesgoVivo = await _riesgo.RiesgoVivoProveedorAsync(empresaId, ficha.Id, ct).ConfigureAwait(false);
            var total = gasto.Valor.Total;
            if (total > 0m && riesgoVivo + total > limite)
            {
                var emp = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
                if ((emp?.ControlRiesgo ?? ControlRiesgo.Aviso) == ControlRiesgo.Bloqueo)
                {
                    return Resultado.Fallo<GastoDto>(Error.Conflicto("riesgo.superado",
                        $"El proveedor supera su límite de riesgo ({limite:F2} €): riesgo vivo {riesgoVivo:F2} € + este gasto {total:F2} €."));
                }

                avisoRiesgo = $"El proveedor supera su límite de riesgo ({limite:F2} €). Riesgo tras este gasto: {riesgoVivo + total:F2} €.";
            }
        }

        // Bandeja de salida (outbox): la contabilización del gasto se encola en la MISMA transacción que
        // el gasto, garantizando atomicidad (ni gasto sin contabilizar, ni al revés).
        var g = gasto.Valor;

        // Los números son lo último: quedan reservados hasta que se guarda.
        if (await RepetidaAsync(_gastos, _unidadDeTrabajo, g, ct).ConfigureAwait(false) is { } repetida)
        {
            return Resultado.Fallo<GastoDto>(repetida);
        }

        var serie = await _series.ParaAsync(empresaId, AlxorCore.Organizacion.Dominio.TipoDocumento.FacturaCompra, g.Fecha.Year, comando.Serie, ficha?.Id, comando.CentroCosteId, ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(serie.Error);
        }

        if (preparada.Expedir is { } expedir)
        {
            var expedido = await ExpedirAsync(empresaId, g, expedir, ficha!, preparada.ProveedorNif, comando.LugarOperacion, comando.CentroCosteId, ct).ConfigureAwait(false);
            if (expedido.EsFallo)
            {
                return Resultado.Fallo<GastoDto>(expedido.Error);
            }
        }

        g.Numerar(serie.Valor.Prefijo, await _gastos.SiguienteRegistroAsync(empresaId, serie.Valor, ct).ConfigureAwait(false));

        // Control de aprobación por umbral (solo en altas iniciadas por un usuario). Si el importe
        // supera el umbral configurado, el gasto queda PENDIENTE: no se contabiliza ni se paga hasta
        // que un aprobador lo valide, y se abre una solicitud de aprobación.
        if (solicitanteUsuarioId != Guid.Empty
            && await _aprobaciones.RequiereAprobacionAsync(empresaId, PorAprobar(g), ct).ConfigureAwait(false))
        {
            g.MarcarPendienteAprobacion(_reloj);
            _gastos.Agregar(g);
            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
            await _aprobaciones.AbrirSolicitudAsync(empresaId, PorAprobar(g), g.Id, ReferenciaDe(g), solicitanteUsuarioId, ct).ConfigureAwait(false);
            return Resultado.Ok(GastoDto.Desde(g) with { AvisoRiesgo = "Gasto pendiente de aprobación: supera el umbral configurado." });
        }

        _encolarSalida.Contabilizacion(empresaId, DocumentoContable(g, ficha?.Tipo, preparada.Condiciones?.CuentaGasto));

        _gastos.Agregar(g);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despacharSalida.EjecutarAsync(ct: ct).ConfigureAwait(false);

        // Lo que abona el proveedor se descuenta de lo que se le debe de las facturas que rectifica.
        if (_abonos is not null && g is { Rectificacion: { } rectificacion, TotalDivisa: < 0m })
        {
            var descontado = await _abonos.DescontarAsync(empresaId, g.Id, await PartesAsync(rectificacion, ct).ConfigureAwait(false), ct)
                .ConfigureAwait(false);
            var queda = -g.TotalDivisa - descontado;
            return Resultado.Ok(GastoDto.Desde(g) with
            {
                AvisoRiesgo = (descontado, queda) switch
                {
                    ( > 0m, 0m) => $"Se han descontado {g.Moneda.Formatear(descontado)} del importe pendiente de pago.",
                    ( > 0m, _) => $"Se han descontado {g.Moneda.Formatear(descontado)} del importe pendiente de pago. Los otros {g.Moneda.Formatear(queda)} quedan a favor de la empresa.",
                    _ => $"Saldo de {g.Moneda.Formatear(queda)} a favor de la empresa: compénsalo con otra factura del proveedor o registra su reembolso.",
                },
            });
        }

        // Forma de pago «ya pagada»: registra el pago total en el acto (no genera vencimiento abierto). Si el
        // proveedor tiene los pagos bloqueados, el gasto queda pendiente de pago y se dice por qué.
        if (formaPago?.RegistrarPagoAutomatico == true && g.Total > 0m)
        {
            if (ficha is not null && await _bloqueos.ProveedorAsync(ficha, ProcesoBloqueado.Pagos, g.Fecha, ct).ConfigureAwait(false) is { } vetoPago)
            {
                avisoRiesgo = string.Join(" ", new[] { avisoRiesgo, $"No se ha registrado el pago al contado: {vetoPago.Mensaje}" }.Where(t => !string.IsNullOrEmpty(t)));
            }
            else
            {
                await _pagos.RegistrarPagoTotalAsync(empresaId, g.Id, g.Total, g.Fecha, MetodoPagoAutomatico(formaPago), ct).ConfigureAwait(false);
            }
        }

        return Resultado.Ok(GastoDto.Desde(g) with { AvisoRiesgo = avisoRiesgo });
    }

    /// <summary>
    /// Lo que Contabilidad necesita del gasto: sus importes, el reparto por artículos (con lo que ya se reconoció al
    /// recibir) y la cuenta de gasto del proveedor en la empresa, para lo que no tenga cuenta propia.
    /// </summary>
    internal static DocumentoContabilizable DocumentoContable(Gasto g, string? tipoTercero, string? cuentaGasto)
    {
        var deducible = g.Desglose.Sum(d => d.CuotaDeducible);
        return new DocumentoContabilizable(
            SentidoContable.Compra, OrigenesContabilizacion.Gasto, g.ContableId, g.Dua is not null ? g.Concepto : GastoDto.Referencia(g.NumeroFacturaProveedor, g.Concepto, g.DocumentoExpedido, g.Rectificacion is not null), g.ProveedorId, g.ProveedorTexto ?? g.Concepto,
            g.Fecha, g.BaseImponible, g.CodigoIva, deducible, g.PorcentajeIrpf, g.RetencionIrpf, g.Dua is null ? g.Total : 0m, TipoTercero: tipoTercero,
            CuentaResultado: cuentaGasto, Lineas: g.RepartoContable, CuotaIgic: g.Igic ? deducible : 0m)
        {
            CuotaAutoliquidada = g.CuotaAutoliquidada,
            Suplidos = g.Dua is { } dua ? [dua.PagoContable(g.ProveedorTexto)] : [.. g.Lineas.Where(l => l.Suplido).Select(l => new SuplidoContabilizable(l.Cuenta, l.Descripcion, l.Base)),
                .. (g.Rectificacion?.Sustituido?.Suplidos ?? []).Select(s => s with { Importe = -s.Importe })],
        };
    }

    /// <summary>Los centros de coste de la factura, con lo que cuesta de verdad: los impuestos que no se deducen incluidos.</summary>
    internal static Task<CentrosDeDocumento> CentrosAsync(ImputacionCentros centros, Guid empresaId, Guid? indicado, Gasto gasto, CancellationToken ct) =>
        centros.ResolverAsync(empresaId, indicado, gasto.RepartoContable.Select(l => l with { Base = l.Base + l.CuotaNoDeducible }).ToList(), gasto.BaseImponible + gasto.NoDeducible, ct);

    /// <summary>Si la factura del proveedor ya está registrada, por qué no se puede volver a registrar. Espera a que se guarden las que se estén registrando a la vez.</summary>
    internal static async Task<Error?> RepetidaAsync(IRepositorioGastos gastos, IUnidadDeTrabajoGastos unidad, Gasto g, CancellationToken ct)
    {
        if (g is { Dua: not null, NumeroFacturaProveedor: { } mrn })
        {
            // La declaración rectificada conserva su número: solo cambia la fecha en que se admite.
            await unidad.BloquearAsync(Turnos.De("factura_compra", g.EmpresaId), ct).ConfigureAwait(false);
            return await gastos.DuaConNumeroAsync(g.EmpresaId, mrn, g.Dua.Clase == ClaseDua.Rectificacion ? g.FechaFactura : null, g.Id, ct).ConfigureAwait(false) is not { } igual || (g.Dua.Clase != ClaseDua.Rectificacion && igual.Dua!.Clase == ClaseDua.Rectificacion) ? null
                : Error.Conflicto("gasto.factura_duplicada", g.Dua.Clase == ClaseDua.Rectificacion
                    ? $"El DUA {mrn} admitido el {igual.FechaFactura:dd/MM/yyyy} ya está registrado: {igual.NumeroCompleto}. Su rectificación tiene otra fecha de admisión."
                    : $"El DUA {mrn} ya está registrado: {igual.NumeroCompleto}, del {igual.Fecha:dd/MM/yyyy}.");
        }

        if (g.DocumentoExpedido is not null || g.NumeroFacturaProveedor is not { Length: > 0 } numero || (g.ProveedorId is null && g.ProveedorNif is null))
        {
            return null;
        }

        await unidad.BloquearAsync(Turnos.De("factura_compra", g.EmpresaId), ct).ConfigureAwait(false);
        return await gastos.RepetidaAsync(g.EmpresaId, g.ProveedorId, g.ProveedorNif, numero, g.FechaFactura.Year, g.Id, ct).ConfigureAwait(false) is not { } otra ? null
            : Error.Conflicto("gasto.factura_duplicada", $"La factura {numero} de «{g.ProveedorTexto}» ya está registrada: {otra.NumeroCompleto}, del {otra.Fecha:dd/MM/yyyy}, por {Redondeo.Formatear(otra.Total)} €.");
    }

    /// <summary>
    /// Expide el recibo de compensación o la autofactura del gasto con el siguiente número de su serie (la del
    /// proveedor, la del centro o la general de la empresa) en el año de la fecha del gasto. El lugar de la
    /// operación, si no se indica, es la población del proveedor.
    /// </summary>
    // De cada factura rectificada, lo que se abona de ella. Lo que no quepa se descuenta de las que ella misma rectificaba: su saldo puede estar en la primera.
    private async Task<IReadOnlyList<ParteDeAbono>> PartesAsync(RectificacionCompra rectificacion, CancellationToken ct)
    {
        var partes = rectificacion.Facturas.Where(f => f.FacturaId is not null).Select(f => new ParteDeAbono(f.FacturaId!.Value, -f.CambiaTotal)).ToList();
        for (var i = 0; i < partes.Count && i < RectificacionCompra.MaximoFacturas; i++)
        {
            foreach (var anterior in (await _gastos.ObtenerPorIdAsync(partes[i].FacturaId, ct).ConfigureAwait(false))?.Rectificacion?.Facturas ?? [])
            {
                if (anterior.FacturaId is { } id && !partes.Exists(p => p.FacturaId == id))
                {
                    partes.Add(new ParteDeAbono(id, 0m));
                }
            }
        }

        return partes;
    }

    private async Task<Resultado> ExpedirAsync(Guid empresaId, Gasto gasto, DocumentoExpedido documento, ProveedorDto proveedor, string? nif, string? lugar,
        Guid? centroId, CancellationToken ct)
    {
        var serie = await _series.ParaAsync(empresaId, DocumentosDeCompra.Serie(documento, gasto.Rectificacion is not null), gasto.Fecha.Year, terceroId: proveedor.Id, centroId: centroId, ct: ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return Resultado.Fallo(serie.Error);
        }

        var numero = await _gastos.SiguienteNumeroAsync(empresaId, documento, serie.Valor, ct).ConfigureAwait(false);
        return gasto.ExpedirDocumento(documento, serie.Valor.Prefijo, numero, nif, string.IsNullOrWhiteSpace(lugar) ? proveedor.Poblacion : lugar);
    }

    /// <summary>
    /// Plazos de pago de un gasto: los de la forma de pago y las condiciones del proveedor en la empresa
    /// (<see cref="PlazosPago.Resolver"/>, igual que al facturar). Una forma «ya pagada» vence al contado: el
    /// pago se registra en el acto.
    /// </summary>
    internal static PlazosPago PlazosDelGasto(FormaPagoDto? formaPago, CondicionesTerceroEnEmpresa? condiciones) =>
        formaPago?.RegistrarPagoAutomatico == true ? PlazosPago.Contado : PlazosPago.Resolver(formaPago, condiciones);

    /// <summary>
    /// La forma de pago que vale para un gasto: una solo de cobros no se puede indicar (error si se eligió a mano) y,
    /// si viene de la ficha o de las condiciones del proveedor, se ignora.
    /// </summary>
    internal static Resultado<FormaPagoDto?> FormaDePago(FormaPagoDto? formaPago, bool indicada)
    {
        if (formaPago is null || MediosPago.ValeParaPagos(formaPago.Uso))
        {
            return Resultado.Ok(formaPago);
        }

        return indicada
            ? Resultado.Fallo<FormaPagoDto?>(Error.Validacion("forma_pago.uso_incompatible", $"La forma de pago «{formaPago.Nombre}» es solo para cobros a clientes; selecciona una de pago."))
            : Resultado.Ok<FormaPagoDto?>(null);
    }

    /// <summary>Método del pago automático de una forma «ya pagada»: su medio (efectivo, tarjeta…) o «Contado».</summary>
    internal static string MetodoPagoAutomatico(FormaPagoDto? forma) =>
        forma is null || forma.Medio == MedioPago.NoIndicado ? "Contado" : MediosPago.Etiqueta(forma.Medio);

    /// <summary>NIF del proveedor de la ficha: el fiscal o, si no tiene, el NIF-IVA (proveedor extranjero).</summary>
    internal static string? NifDeFicha(ProveedorDto proveedor) =>
        !string.IsNullOrWhiteSpace(proveedor.NifFiscal) ? proveedor.NifFiscal
        : !string.IsNullOrWhiteSpace(proveedor.NifIva) ? proveedor.NifIva
        : null;
}

/// <summary>Caso de uso: listar los gastos de la empresa activa.</summary>
public sealed class ListarGastos
{
    private readonly IConsultaGastos _consulta;

    public ListarGastos(IConsultaGastos consulta) => _consulta = consulta;

    public Task<IReadOnlyList<GastoDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default) =>
        _consulta.ListarAsync(empresaId, ct);
}

/// <summary>Caso de uso: buscar gastos con filtros y paginación (en servidor).</summary>
public sealed class BuscarGastos
{
    private readonly IConsultaGastos _consulta;

    public BuscarGastos(IConsultaGastos consulta) => _consulta = consulta;

    public Task<PaginaResultado<GastoDto>> EjecutarAsync(Guid empresaId, FiltroGastos filtro, Paginacion paginacion, CancellationToken ct = default) =>
        _consulta.BuscarAsync(empresaId, filtro, paginacion, ct);
}

/// <summary>Caso de uso: obtener un gasto.</summary>
public sealed class ObtenerGasto
{
    private readonly IConsultaGastos _consulta;
    private readonly ImputacionCentros? _centros;
    private readonly AlxorCore.Nucleo.Multiempresa.IContextoEmpresa? _contexto;

    public ObtenerGasto(IConsultaGastos consulta, ImputacionCentros? centros = null, AlxorCore.Nucleo.Multiempresa.IContextoEmpresa? contexto = null)
    {
        _consulta = consulta;
        _centros = centros;
        _contexto = contexto;
    }

    public async Task<Resultado<GastoDto>> EjecutarAsync(Guid gastoId, CancellationToken ct = default)
    {
        var gasto = await _consulta.ObtenerAsync(gastoId, ct).ConfigureAwait(false);
        if (gasto is null)
        {
            return Resultado.Fallo<GastoDto>(Error.NoEncontrado("gasto.no_encontrado", "El gasto no existe."));
        }

        return Resultado.Ok(_centros is not null && _contexto?.EmpresaId is { } empresaId
            ? gasto with { CentrosCoste = await _centros.ConNombresAsync(empresaId, gasto.CentrosCoste, ct).ConfigureAwait(false) }
            : gasto);
    }
}

/// <summary>
/// Aplica al gasto la resolución de su solicitud de aprobación. Al aprobar, el gasto pasa a
/// registrado y se contabiliza (lo que no se hizo al crearlo pendiente); al rechazar, queda anulado.
/// Es idempotente: si el gasto ya no está pendiente, no hace nada. Lo invoca el módulo Aprobaciones
/// a través del puerto <see cref="IAplicadorResolucionAprobacion"/>.
/// </summary>
public sealed class AplicadorResolucionGastos : IAplicadorResolucionAprobacion
{
    private readonly IRepositorioGastos _gastos;
    private readonly IUnidadDeTrabajoGastos _unidadDeTrabajo;
    private readonly EncolarSalidaGastos _encolarSalida;
    private readonly DespacharSalidaGastos _despacharSalida;
    private readonly IConsultaProveedores _proveedores;
    private readonly IReloj _reloj;
    private readonly ICondicionesTerceros? _condiciones;
    private readonly IEnumerable<IOrigenGasto> _origenes;

    public AplicadorResolucionGastos(
        IRepositorioGastos gastos,
        IUnidadDeTrabajoGastos unidadDeTrabajo,
        EncolarSalidaGastos encolarSalida,
        DespacharSalidaGastos despacharSalida,
        IConsultaProveedores proveedores,
        IReloj reloj,
        ICondicionesTerceros? condiciones = null,
        IEnumerable<IOrigenGasto>? origenes = null)
    {
        _origenes = origenes ?? [];
        _gastos = gastos;
        _unidadDeTrabajo = unidadDeTrabajo;
        _encolarSalida = encolarSalida;
        _despacharSalida = despacharSalida;
        _proveedores = proveedores;
        _reloj = reloj;
        _condiciones = condiciones;
    }

    public async Task<Resultado> AplicarAsync(Guid empresaId, string tipoDocumento, Guid documentoId, bool aprobada, CancellationToken ct = default)
    {
        if (!string.Equals(tipoDocumento, RegistrarGasto.TipoDocumentoAprobacion, StringComparison.OrdinalIgnoreCase) || documentoId == Guid.Empty)
        {
            return Resultado.Ok();
        }

        var gasto = await _gastos.ObtenerPorIdAsync(documentoId, ct).ConfigureAwait(false);
        if (gasto is null || gasto.Estado != EstadoGasto.PendienteAprobacion)
        {
            return Resultado.Ok();
        }

        if (!aprobada)
        {
            gasto.RechazarAprobacion(_reloj);
            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
            await AnularGasto.LiberarAsync(_origenes, empresaId, gasto.Id, ct).ConfigureAwait(false);
            return Resultado.Ok();
        }

        var r = gasto.Aprobar(_reloj);
        if (r.EsFallo)
        {
            return r;
        }

        // Ahora sí es efectivo: se contabiliza (en la misma transacción que el cambio de estado), con el reparto por
        // artículos que se guardó al registrarlo y la cuenta de gasto de las condiciones del proveedor si la fijan.
        string? tipoTercero = null;
        string? cuentaGasto = null;
        if (gasto.ProveedorId is { } pid)
        {
            var proveedor = await _proveedores.ObtenerAsync(pid, ct).ConfigureAwait(false);
            tipoTercero = proveedor?.Tipo;
            cuentaGasto = _condiciones is null ? null : (await _condiciones.ProveedorAsync(empresaId, pid, ct).ConfigureAwait(false))?.CuentaGasto;
        }

        _encolarSalida.Contabilizacion(empresaId, RegistrarGasto.DocumentoContable(gasto, tipoTercero, cuentaGasto));

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despacharSalida.EjecutarAsync(ct: ct).ConfigureAwait(false);
        await AnularGasto.ConfirmarAsync(_origenes, empresaId, gasto.Id, ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>
/// Datos no contables de un gasto. La API los recibe como actualización parcial: lo que no llega en el
/// cuerpo conserva su valor actual.
/// </summary>
public sealed record ModificarGastoComando(
    string Concepto, DateOnly Fecha, Guid? ProveedorId = null, string? ProveedorTexto = null,
    string? NumeroFacturaProveedor = null, string? ProveedorNif = null, string? ClaveRetencion = null,
    Guid? FormaPagoId = null, string? LugarOperacion = null);

/// <summary>
/// Caso de uso: <b>anular</b> un gasto. Bloquea si el gasto ya tiene pagos registrados (hay que
/// reversarlos antes). Marca el gasto como anulado y revierte su contabilización (contrasiento si ya
/// estaba contabilizado) a través del puerto <see cref="IReversionContable"/>. Idempotente.
/// </summary>
public sealed class AnularGasto
{
    private readonly IRepositorioGastos _gastos;
    private readonly IUnidadDeTrabajoGastos _unidad;
    private readonly IReversionContable _reversion;
    private readonly IConsultaPagosDocumento _pagos;
    private readonly IEnumerable<IOrigenGasto> _origenes;
    private readonly IControlBloqueoDocumentos _periodos;
    private readonly IFlujoAprobaciones _aprobaciones;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IAbonosDeProveedor? _abonos;
    private readonly IReloj _reloj;

    /// <summary>Tipo de documento de origen usado al contabilizar un gasto (para revertirlo).</summary>
    public const string TipoDocumentoContable = "Gasto";

    public AnularGasto(IRepositorioGastos gastos, IUnidadDeTrabajoGastos unidad, IReversionContable reversion, IConsultaPagosDocumento pagos,
        IEnumerable<IOrigenGasto> origenes, IControlBloqueoDocumentos periodos, IFlujoAprobaciones aprobaciones, IUsuariosDeEmpresa usuarios, IReloj reloj,
        IAbonosDeProveedor? abonos = null)
    {
        _abonos = abonos;
        _aprobaciones = aprobaciones;
        _usuarios = usuarios;
        _gastos = gastos;
        _unidad = unidad;
        _reversion = reversion;
        _pagos = pagos;
        _origenes = origenes;
        _periodos = periodos;
        _reloj = reloj;
    }

    public Task<Resultado<GastoDto>> EjecutarAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default) => EjecutarAsync(empresaId, gastoId, null, ct);

    public async Task<Resultado<GastoDto>> EjecutarAsync(Guid empresaId, Guid gastoId, string? motivo, CancellationToken ct = default)
    {
        var gasto = await _gastos.ObtenerPorIdAsync(gastoId, ct).ConfigureAwait(false);
        if (gasto is null || gasto.EmpresaId != empresaId)
        {
            return Resultado.Fallo<GastoDto>(CorregirGasto.NoExiste);
        }

        if (gasto.Estado == EstadoGasto.Anulado)
        {
            return Resultado.Ok(GastoDto.Desde(gasto)); // idempotente
        }

        if ((await RectificacionDeFacturaCompra.RectificadaAsync(_gastos, gasto, "anula antes la rectificativa", ct).ConfigureAwait(false)
                ?? await PreparacionDua.LiquidadaAsync(_gastos, gasto, "anula antes esa factura", ct).ConfigureAwait(false)
                ?? await PeriodoCerradoAsync(_periodos, gasto, "ábrelo para anularla", ct).ConfigureAwait(false)) is { } impide)
        {
            return Resultado.Fallo<GastoDto>(impide);
        }

        if (await _pagos.RemesaPendienteGastoAsync(empresaId, gastoId, ct).ConfigureAwait(false) is { } remesa)
        {
            return Resultado.Fallo<GastoDto>(CorregirGasto.EnRemesa(gasto, remesa, "para anularla, debe quitarse de la remesa"));
        }

        // Lo que se descontó de un abono vuelve a deberse; un reembolso, en cambio, es dinero que ya entró.
        var deshecho = _abonos is null || gasto is not { Estado: EstadoGasto.Registrado, Rectificacion: not null, TotalDivisa: < 0m } || await _abonos.DeshacerAsync(empresaId, gastoId, ct).ConfigureAwait(false);
        if (!deshecho || await _pagos.TotalPagadoGastoAsync(empresaId, gastoId, ct).ConfigureAwait(false) != 0m)
        {
            return Resultado.Fallo<GastoDto>(Error.Conflicto("gasto.con_pagos", gasto.Total < 0m
                ? "La rectificativa tiene reembolsos registrados: deshazlos antes de anularla."
                : "El gasto tiene pagos registrados. Revierte los pagos antes de anularlo."));
        }

        var estabaPendiente = gasto.Estado == EstadoGasto.PendienteAprobacion;
        if (gasto.Anular(_reloj, motivo, (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Nombre) is { EsFallo: true } noVale)
        {
            return Resultado.Fallo<GastoDto>(noVale.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (estabaPendiente)
        {
            await _aprobaciones.AnularSolicitudAsync(empresaId, RegistrarGasto.TipoDocumentoAprobacion, gastoId, ct).ConfigureAwait(false);
        }

        // Revierte la contabilización (si la hubo): contrasiento o cancelación del pendiente.
        await _reversion.RevertirAsync(empresaId, TipoDocumentoContable, gasto.ContableId, ct).ConfigureAwait(false);

        await LiberarAsync(_origenes, empresaId, gastoId, ct).ConfigureAwait(false);
        return Resultado.Ok(GastoDto.Desde(gasto));
    }

    /// <summary>Los documentos que facturaba (albaranes y pedidos de compra, liquidaciones de comisiones) vuelven a tener pendiente lo que facturó.</summary>
    internal static async Task LiberarAsync(IEnumerable<IOrigenGasto> origenes, Guid empresaId, Guid gastoId, CancellationToken ct)
    {
        foreach (var origen in origenes)
        {
            await origen.LiberarGastoAsync(empresaId, gastoId, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Los documentos que facturaba saben que ya es definitiva: se ha aprobado.</summary>
    internal static async Task ConfirmarAsync(IEnumerable<IOrigenGasto> origenes, Guid empresaId, Guid gastoId, CancellationToken ct)
    {
        foreach (var origen in origenes)
        {
            await origen.ConfirmarGastoAsync(empresaId, gastoId, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Si la factura es de un periodo cerrado, por qué no se puede tocar.</summary>
    internal static Task<Error?> PeriodoCerradoAsync(IControlBloqueoDocumentos periodos, Gasto gasto, string queHacer, CancellationToken ct) =>
        periodos.NoDejaTocarAsync(gasto.EmpresaId, AlxorCore.Organizacion.Dominio.TipoDocumento.FacturaCompra, gasto.Fecha, "gasto", $"La factura de compra {gasto.NumeroCompleto}", queHacer, ct);
}

/// <summary>
/// Caso de uso: <b>eliminar</b> un gasto. Solo se borra un gasto ya anulado o pendiente de aprobación
/// (nunca uno registrado: anúlalo antes para dejar la contabilidad cuadrada) y sin pagos.
/// </summary>
public sealed class EliminarGasto
{
    private readonly IRepositorioGastos _gastos;
    private readonly IUnidadDeTrabajoGastos _unidad;
    private readonly IConsultaPagosDocumento _pagos;
    private readonly IEnumerable<IOrigenGasto> _origenes;
    private readonly IFlujoAprobaciones _aprobaciones;

    public EliminarGasto(IRepositorioGastos gastos, IUnidadDeTrabajoGastos unidad, IConsultaPagosDocumento pagos, IEnumerable<IOrigenGasto> origenes, IFlujoAprobaciones aprobaciones)
    {
        _origenes = origenes;
        _aprobaciones = aprobaciones;
        _gastos = gastos;
        _unidad = unidad;
        _pagos = pagos;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default)
    {
        var gasto = await _gastos.ObtenerPorIdAsync(gastoId, ct).ConfigureAwait(false);
        if (gasto is null || gasto.EmpresaId != empresaId)
        {
            return Resultado.Fallo(CorregirGasto.NoExiste);
        }

        if (gasto.Estado == EstadoGasto.Registrado)
        {
            return Resultado.Fallo(Error.Conflicto("gasto.eliminar_registrado",
                "No se elimina un gasto registrado: anúlalo primero (así se revierte su contabilización)."));
        }

        // Su número es de una serie nuestra: si se borrara, faltaría.
        if (gasto.DocumentoExpedido is { } expedido)
        {
            return Resultado.Fallo(Error.Conflicto("gasto.con_documento_expedido",
                $"Con este gasto se expidió {Gasto.Nombre(expedido)} {gasto.NumeroFacturaProveedor}: queda anulado, pero no se elimina, para conservar la numeración."));
        }

        var pagado = await _pagos.TotalPagadoGastoAsync(empresaId, gastoId, ct).ConfigureAwait(false);
        if (pagado != 0m)
        {
            return Resultado.Fallo(Error.Conflicto("gasto.con_pagos", "El gasto tiene pagos registrados."));
        }

        if (await _gastos.HayPosterioresAsync(gasto, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo(Error.Conflicto("gasto.numero_intermedio", $"Hay facturas registradas después de {gasto.NumeroCompleto}: queda anulada, pero no se elimina, para conservar la numeración del registro."));
        }

        _gastos.Eliminar(gasto);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);

        // Lo que facturaba uno anulado ya quedó pendiente al anularlo.
        if (gasto.Estado == EstadoGasto.PendienteAprobacion)
        {
            await _aprobaciones.AnularSolicitudAsync(empresaId, RegistrarGasto.TipoDocumentoAprobacion, gastoId, ct).ConfigureAwait(false);
            await AnularGasto.LiberarAsync(_origenes, empresaId, gastoId, ct).ConfigureAwait(false);
        }

        return Resultado.Ok();
    }
}

/// <summary>
/// Caso de uso: modificar los datos no contables de un gasto (concepto, fecha, proveedor, forma de pago).
/// Si cambia la fecha, el proveedor o la forma de pago, los vencimientos se vuelven a calcular; al pasarlo a
/// otro proveedor sin elegir otra forma de pago, se toma la de ese proveedor.
/// </summary>
public sealed class ModificarGasto
{
    private readonly IRepositorioGastos _gastos;
    private readonly IConsultaProveedores _proveedores;
    private readonly IUnidadDeTrabajoGastos _unidad;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IConsultaFormasPago _formasPago;
    private readonly ICondicionesTerceros? _condiciones;
    private readonly IControlBloqueoDocumentos _periodos;
    private readonly IReloj _reloj;

    public ModificarGasto(
        IRepositorioGastos gastos, IConsultaProveedores proveedores, IUnidadDeTrabajoGastos unidad, ControlBloqueosTercero bloqueos,
        IConsultaFormasPago formasPago, IControlBloqueoDocumentos periodos, IReloj reloj, ICondicionesTerceros? condiciones = null)
    {
        _periodos = periodos;
        _formasPago = formasPago;
        _condiciones = condiciones;
        _bloqueos = bloqueos;
        _gastos = gastos;
        _proveedores = proveedores;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<GastoDto>> EjecutarAsync(Guid empresaId, Guid gastoId, ModificarGastoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var gasto = await _gastos.ObtenerPorIdAsync(gastoId, ct).ConfigureAwait(false);
        if (gasto is null)
        {
            return Resultado.Fallo<GastoDto>(Error.NoEncontrado("gasto.no_encontrado", "El gasto no existe."));
        }

        var proveedorTexto = comando.ProveedorTexto;
        var proveedorNif = comando.ProveedorNif;
        var fechaAnterior = gasto.Fecha;
        var proveedorAnterior = gasto.ProveedorId;
        var formaAnterior = gasto.FormaPagoId;
        var (numeroAnterior, nifAnterior) = (gasto.NumeroFacturaProveedor, gasto.ProveedorNif);
        ProveedorDto? ficha = null;
        if (comando.ProveedorId is { } provId)
        {
            var proveedor = await _proveedores.ObtenerAsync(provId, ct).ConfigureAwait(false);
            if (proveedor is null)
            {
                return Resultado.Fallo<GastoDto>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
            }

            // Pasar el gasto a otro proveedor es como registrarle una factura: ni de baja ni bloqueado.
            if (provId != gasto.ProveedorId)
            {
                if (!proveedor.Activo)
                {
                    return Resultado.Fallo<GastoDto>(TerceroDeBaja.Proveedor(proveedor.Nombre));
                }

                if (await _bloqueos.ProveedorAsync(proveedor, ProcesoBloqueado.FacturasCompra, comando.Fecha, ct).ConfigureAwait(false) is { } bloqueo)
                {
                    return Resultado.Fallo<GastoDto>(bloqueo);
                }
            }

            proveedorTexto = proveedor.Nombre;
            proveedorNif = RegistrarGasto.NifDeFicha(proveedor) ?? proveedorNif;
            ficha = proveedor;
        }

        // Forma de pago: la del comando; si el gasto pasa a otro proveedor y no se ha elegido otra, la de ese
        // proveedor (sus condiciones en la empresa o su habitual).
        var cambiaProveedor = comando.ProveedorId != proveedorAnterior;
        var condiciones = comando.ProveedorId is { } provCond && _condiciones is not null
            ? await _condiciones.ProveedorAsync(empresaId, provCond, ct).ConfigureAwait(false)
            : null;
        var formaPagoId = cambiaProveedor && comando.FormaPagoId == formaAnterior
            ? condiciones?.FormaPagoId ?? ficha?.FormaPagoDefectoId
            : comando.FormaPagoId;
        FormaPagoDto? formaPago = formaPagoId is { } fpid
            ? await _formasPago.ObtenerAsync(fpid, ct).ConfigureAwait(false)
            : null;
        if (comando.FormaPagoId != formaAnterior && comando.FormaPagoId is not null && formaPago is null)
        {
            return Resultado.Fallo<GastoDto>(Error.NoEncontrado("forma_pago.no_encontrada", "La forma de pago no existe."));
        }

        var usoFormaPago = RegistrarGasto.FormaDePago(formaPago, comando.FormaPagoId is not null && comando.FormaPagoId != formaAnterior);
        if (usoFormaPago.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(usoFormaPago.Error);
        }

        formaPago = usoFormaPago.Valor ?? (formaPago is not null && formaPago.Id == formaAnterior ? formaPago : null);

        // Pasar a un proveedor (o a una fecha) en que la empresa expide el recibo de compensación o la autofactura es
        // expedir ese documento: se registra la compra de nuevo, no se reconvierte este gasto.
        if (gasto.DocumentoExpedido is null && (cambiaProveedor || comando.Fecha != fechaAnterior)
            && DocumentosDeCompra.Para(ficha, comando.Fecha) is { } requerido)
        {
            return Resultado.Fallo<GastoDto>(Error.Conflicto("gasto.requiere_documento",
                $"A «{ficha!.Nombre}» la empresa le expide {Gasto.Nombre(requerido)} con su serie: anula este gasto y registra la compra de nuevo a su nombre."));
        }

        // En un periodo cerrado se puede completar lo que no lo cambia; pasar una factura a él o sacarla de él, no.
        if ((comando.Fecha != fechaAnterior || cambiaProveedor)
            && (await AnularGasto.PeriodoCerradoAsync(_periodos, gasto, "su fecha y su proveedor no se pueden modificar", ct).ConfigureAwait(false)
                ?? await _periodos.NoAdmiteAsync(empresaId, AlxorCore.Organizacion.Dominio.TipoDocumento.FacturaCompra, comando.Fecha, "gasto", ct).ConfigureAwait(false)) is { } cerrado)
        {
            return Resultado.Fallo<GastoDto>(cerrado);
        }

        var r = gasto.Modificar(comando.Concepto, comando.Fecha, comando.ProveedorId, proveedorTexto, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(r.Error);
        }

        // Los vencimientos se rehacen solo si cambia algo de lo que dependen: editar el concepto no mueve los plazos.
        if (gasto.Fecha != fechaAnterior || cambiaProveedor || formaPago?.Id != formaAnterior)
        {
            var plazos = RegistrarGasto.PlazosDelGasto(formaPago, condiciones);
            gasto.GenerarVencimientos(formaPago?.Id, plazos.GeneraVencimiento, plazos.DiasPrimerPlazo, plazos.NumeroPlazos, plazos.DiasEntrePlazos, plazos.DiasPago, plazos.FinDeMes, plazos.Tramos);
        }

        var factura = gasto.EstablecerFacturaProveedor(comando.NumeroFacturaProveedor, proveedorNif);
        if (factura.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(factura.Error);
        }

        var clave = gasto.EstablecerClaveRetencion(comando.ClaveRetencion);
        if (clave.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(clave.Error);
        }

        var lugar = gasto.EstablecerLugarOperacion(comando.LugarOperacion);
        if (lugar.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(lugar.Error);
        }

        // Las que se registraron en varios gastos, uno por IVA, tienen el mismo número: solo se mira al cambiarlo.
        if ((gasto.NumeroFacturaProveedor != numeroAnterior || gasto.ProveedorNif != nifAnterior || cambiaProveedor)
            && await RegistrarGasto.RepetidaAsync(_gastos, _unidad, gasto, ct).ConfigureAwait(false) is { } repetida)
        {
            return Resultado.Fallo<GastoDto>(repetida);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(GastoDto.Desde(gasto));
    }
}

/// <summary>
/// Caso de uso: dejar constancia de que el titular firmó el recibo de compensación (o el proveedor aceptó la
/// autofactura), o quitarla si se anotó por error. Sin fecha, la de hoy.
/// </summary>
public sealed class FirmaDocumentoGasto
{
    private readonly IRepositorioGastos _gastos;
    private readonly IUnidadDeTrabajoGastos _unidad;
    private readonly IReloj _reloj;

    public FirmaDocumentoGasto(IRepositorioGastos gastos, IUnidadDeTrabajoGastos unidad, IReloj reloj)
    {
        _gastos = gastos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<GastoDto>> FirmarAsync(Guid empresaId, Guid gastoId, DateOnly? fecha, CancellationToken ct = default)
    {
        var gasto = await _gastos.ObtenerPorIdAsync(gastoId, ct).ConfigureAwait(false);
        if (gasto is null || gasto.EmpresaId != empresaId)
        {
            return Resultado.Fallo<GastoDto>(Error.NoEncontrado("gasto.no_encontrado", "El gasto no existe."));
        }

        var r = gasto.MarcarFirmado(fecha ?? _reloj.Hoy, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(GastoDto.Desde(gasto));
    }

    public async Task<Resultado<GastoDto>> QuitarAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default)
    {
        var gasto = await _gastos.ObtenerPorIdAsync(gastoId, ct).ConfigureAwait(false);
        if (gasto is null || gasto.EmpresaId != empresaId)
        {
            return Resultado.Fallo<GastoDto>(Error.NoEncontrado("gasto.no_encontrado", "El gasto no existe."));
        }

        var r = gasto.QuitarFirma(_reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<GastoDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(GastoDto.Desde(gasto));
    }
}
