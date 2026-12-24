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

/// <summary>
/// Gasto (factura recibida simplificada) de una empresa. El proveedor se guarda como texto libre
/// (en el MVP no hay entidad Proveedor). Calcula el IVA soportado y la retención de IRPF.
/// </summary>
public sealed class Gasto : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaConcepto = 200;
    public const decimal IrpfMaximo = 60m;

    /// <summary>Longitud máxima del nº de la factura del proveedor (la del SII, NumSerieFacturaEmisor).</summary>
    public const int LongitudMaximaNumeroFactura = 60;

    /// <summary>Longitud máxima del NIF del proveedor (NIF español o NIF-IVA extranjero).</summary>
    public const int LongitudMaximaNif = 20;

    /// <summary>Longitud máxima del lugar donde se hizo la operación (la entrega del producto).</summary>
    public const int LongitudMaximaLugar = 120;

    private readonly List<VencimientoGasto> _vencimientos = [];

    private Gasto(Guid id)
        : base(id, Guid.Empty)
    {
        Concepto = null!;
        CodigoIva = null!;
    }

    private Gasto(Guid id, Guid empresaId, Guid? proveedorId, string? proveedorTexto, string concepto, DateOnly fecha, decimal baseImponible, string codigoIva, decimal porcentajeIva, decimal porcentajeIrpf, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        ProveedorId = proveedorId;
        ProveedorTexto = proveedorTexto;
        Concepto = concepto;
        Fecha = fecha;
        FechaVencimiento = fecha;
        BaseImponible = baseImponible;
        CodigoIva = codigoIva;
        PorcentajeIva = porcentajeIva;
        CuotaIva = Redondeo.Dos(baseImponible * porcentajeIva / 100m);
        PorcentajeIrpf = porcentajeIrpf;
        RetencionIrpf = Redondeo.Dos(baseImponible * porcentajeIrpf / 100m);
        Total = Redondeo.Dos(BaseImponible + CuotaIva - RetencionIrpf);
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

    public DateOnly Fecha { get; private set; }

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

    public decimal CuotaIva { get; private set; }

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

    public decimal Total { get; private set; }

    public EstadoGasto Estado { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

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
        ArgumentNullException.ThrowIfNull(reloj);

        if (string.IsNullOrWhiteSpace(concepto))
        {
            return Resultado.Fallo<Gasto>(Error.Validacion("gasto.concepto_vacio", "El concepto es obligatorio."));
        }

        if (concepto.Trim().Length > LongitudMaximaConcepto)
        {
            return Resultado.Fallo<Gasto>(Error.Validacion("gasto.concepto_largo", "El concepto es demasiado largo."));
        }

        if (baseImponible < 0)
        {
            return Resultado.Fallo<Gasto>(Error.Validacion("gasto.base_negativa", "La base no puede ser negativa."));
        }

        if (porcentajeIrpf is < 0 or > IrpfMaximo)
        {
            return Resultado.Fallo<Gasto>(Error.Validacion("gasto.irpf_invalido", "El porcentaje de IRPF no es válido."));
        }

        var gasto = new Gasto(
            Guid.NewGuid(), empresaId, proveedorId, Normalizar(proveedorTexto), concepto.Trim(), fecha, Redondeo.Dos(baseImponible),
            codigoIva, porcentajeIva, porcentajeIrpf, reloj.AhoraUtc);
        gasto.RegistrarEvento(new GastoRegistrado(gasto.Id, empresaId, gasto.Total, reloj.AhoraUtc));
        return Resultado.Ok(gasto);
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
        _vencimientos.Clear();
        var numero = 1;
        foreach (var v in CalendarioVencimientos.CalcularConDiasPago(Total, Fecha, generaVencimiento, diasPrimerPlazo, numeroPlazos, diasEntrePlazos, diasPago, finDeMes, tramos))
        {
            _vencimientos.Add(new VencimientoGasto(EmpresaId, numero++, v.Fecha, v.Importe));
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
    /// Fija el reparto de la base por artículos; sus bases han de sumar la del gasto. Sin líneas, el gasto va entero a una
    /// cuenta.
    /// </summary>
    public Resultado EstablecerReparto(IReadOnlyList<LineaContabilizable>? lineas)
    {
        var reparto = Nucleo.Aplicacion.RepartoContable.Agrupar(lineas ?? []);
        if (reparto.Count > 0 && reparto.Sum(l => l.Base) != BaseImponible)
        {
            return Resultado.Fallo(Error.Validacion("gasto.reparto_descuadrado",
                $"Las líneas suman {reparto.Sum(l => l.Base):0.00} y la base del gasto es {BaseImponible:0.00}: han de coincidir."));
        }

        RepartoContable = reparto;
        return Resultado.Ok();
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

        // El recibo o la autofactura ya expedidos llevan su proveedor y su fecha (y su número es de la serie de ese
        // ejercicio): cambiarlos es expedir otro documento.
        if (DocumentoExpedido is { } expedido && (proveedorId != ProveedorId || fecha != Fecha))
        {
            return Resultado.Fallo(Error.Conflicto("gasto.documento_expedido_fijo",
                $"Este gasto tiene {Nombre(expedido)} {NumeroFacturaProveedor}: su proveedor y su fecha no se pueden modificar. Anúlalo y regístralo de nuevo."));
        }

        Concepto = concepto.Trim();
        Fecha = fecha;
        ProveedorId = proveedorId;
        ProveedorTexto = Normalizar(proveedorTexto);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    public void Anular(IReloj reloj)
    {
        Estado = EstadoGasto.Anulado;
        ActualizadoEn = reloj.AhoraUtc;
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

        Estado = EstadoGasto.Anulado;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private static string? Normalizar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
