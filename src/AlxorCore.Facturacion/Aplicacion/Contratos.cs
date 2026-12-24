using System.Text.Json.Serialization;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Consultas;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Vista de una línea de factura.</summary>
public sealed record LineaFacturaDto(
    string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal PorcentajeDescuento,
    string CodigoIva, decimal PorcentajeIva, decimal Base, decimal CuotaIva,
    decimal CosteUnitario, decimal Margen, decimal PorcentajeRecargo, decimal CuotaRecargo,
    string? UnidadPrecio = null, decimal? PrecioEnUnidadPrecio = null, decimal FactorPrecio = 1m,
    Guid? ProductoId = null, decimal? PorcentajeComision = null, decimal ImporteComision = 0m, KitDeLinea? Kit = null, string? ReferenciaCliente = null,
    IReadOnlyList<PlasticoDeLinea>? Plastico = null, bool EsImpuestoPlastico = false)
{
    /// <summary>Con el que se dice qué línea corrige una rectificativa.</summary>
    public Guid Id { get; init; }

    /// <summary>El precio, la base y las cuotas en la moneda de la factura. Null si es en euros.</summary>
    public decimal? PrecioDivisa { get; init; }

    public decimal? BaseDivisa { get; init; }

    public decimal? CuotaIvaDivisa { get; init; }

    public decimal? CuotaRecargoDivisa { get; init; }

    /// <summary>Los cargos y abonos que lleva dentro de su precio o que solo son coste, por unidad y en la moneda de la factura.</summary>
    public IReadOnlyList<CargoDeLinea> Cargos { get; init; } = [];

    /// <summary>La cuenta que se le puso al cargo del que es la línea. Null = la que digan el artículo o las reglas de contabilización.</summary>
    public string? CuentaContable { get; init; }

    /// <summary>Si es de un cargo, el proveedor al que se lo paga la empresa.</summary>
    public Guid? AcreedorId { get; init; }

    public string? AcreedorNombre { get; init; }

    /// <summary>Es de un cargo que no cuenta para la comisión del comercial.</summary>
    public bool SinComision { get; init; }

    /// <summary>Si es de un cargo, cómo se ha calculado.</summary>
    public CalculoCargo? CalculoCargo { get; init; }

    /// <summary>Si es de un cargo de una sola línea, cuál es la suya.</summary>
    public Guid? CargoDeLineaId { get; init; }

    /// <summary>El albarán con el que se entregó, si la línea viene de uno.</summary>
    public Guid? AlbaranId { get; init; }

    public string? AlbaranNumero { get; init; }

    public DateOnly? AlbaranFecha { get; init; }

    /// <summary>El pedido con el que se pidió, si la línea viene de uno.</summary>
    public Guid? PedidoId { get; init; }

    public string? PedidoNumero { get; init; }

    /// <summary>El presupuesto que se factura sin haber pasado por un pedido ni por un albarán.</summary>
    public Guid? PresupuestoId { get; init; }

    public string? PresupuestoNumero { get; init; }

    /// <summary>El número de pedido del cliente o la referencia del albarán.</summary>
    public string? SuReferencia { get; init; }

    /// <summary>El cliente que lo recibió, si se factura a otro.</summary>
    public Guid? EntregadoAId { get; init; }

    public string? EntregadoANombre { get; init; }

    /// <summary>La factura que corrige, si es de una rectificativa que corrige varias.</summary>
    public string? RectificaNumero { get; init; }

    /// <summary>El ticket del que es, si la factura se hizo a cambio de varios.</summary>
    public TicketCanjeado? Ticket { get; init; }
}

/// <summary>
/// Datos de una línea de venta para el cálculo de márgenes (ingreso y coste), con el cliente y el
/// comercial de su factura para poder agregar el margen por artículo, por cliente o por comercial.
/// </summary>
public sealed record LineaMargenDto(
    Guid? ProductoId, string Descripcion, decimal Cantidad, decimal Ingreso, decimal Coste,
    Guid? ClienteId = null, string ClienteNombre = "",
    Guid? ComercialId = null, string ComercialNombre = "");

/// <summary>Lo que se ha pagado por cuenta del cliente y se le pide en una factura, sin IVA y fuera de la base.</summary>
/// <param name="Importe">En euros, salvo que la factura se vea en su moneda. Negativo solo en una rectificativa que lo baja.</param>
public sealed record SuplidoDto(Guid Id, string Concepto, string? Justificante, decimal Importe)
{
    public decimal? ImporteDivisa { get; init; }

    /// <summary>De puertas adentro: la cuenta en la que está apuntado, si no es la de siempre, y a quién se le pagó.</summary>
    public string? CuentaContable { get; init; }

    public Guid? AcreedorId { get; init; }

    public string? AcreedorNombre { get; init; }

    internal static SuplidoDto De(SuplidoFactura s) => new(s.Id, s.Concepto, s.Justificante, s.Importe)
    {
        ImporteDivisa = s.ImporteDivisa, CuentaContable = s.CuentaContable, AcreedorId = s.AcreedorId, AcreedorNombre = s.AcreedorNombre,
    };
}

/// <summary>Qué corrige una rectificativa, por qué y en cuánto.</summary>
/// <param name="Tipo">La clave con la que se declara: de R1 a R5.</param>
/// <param name="Causa">Null en las anteriores a que se guardara.</param>
/// <param name="Facturas">Las que corrige.</param>
/// <param name="Antes">Lo que sumaban esas facturas.</param>
/// <param name="Importe">Lo que cambia con la rectificativa: negativo si baja.</param>
public sealed record RectificacionDto(string Tipo, CausaRectificacion? Causa, MetodoRectificacion Metodo, IReadOnlyList<FacturaRectificada> Facturas, ImportesFactura Antes, ImportesFactura Importe)
{
    /// <summary>La causa con palabras.</summary>
    public string? CausaNombre => Causa is { } causa ? ReglasRectificacion.Nombre(causa) : null;

    /// <summary>Lo que cambia en la moneda de la factura. Null si es el euro.</summary>
    public ImportesFactura? ImporteDivisa { get; init; }

    /// <summary>No corrige la venta: recupera el IVA de lo que el cliente no paga, o lo vuelve a repercutir.</summary>
    public bool DeImpago { get; init; }

    /// <summary>La rectificativa cuyo IVA vuelve a repercutir. Null si no es de esas.</summary>
    public Guid? VuelveARepercutirId { get; init; }

    /// <summary>De una por impago, cuándo se le comunicó a Hacienda.</summary>
    public ComunicacionAeat? ComunicacionAeat { get; init; }

    internal static RectificacionDto? De(Factura f)
    {
        if (f.TipoFactura != TipoFactura.Rectificativa || f.Rectificadas.Count == 0)
        {
            return null;
        }

        var porDiferencias = f.MetodoRectificacion == MetodoRectificacion.Diferencias;
        var antes = f.Rectificadas.Aggregate(ImportesFactura.Cero, (suma, x) => suma.Mas(x.Importes));
        var antesDivisa = f.Rectificadas.Aggregate(ImportesFactura.Cero, (suma, x) => suma.Mas(x.EnDivisa ?? x.Importes));
        return new RectificacionDto(f.CodigoTipo, f.CausaRectificacion, f.MetodoRectificacion ?? MetodoRectificacion.Sustitucion, f.Rectificadas, antes, porDiferencias ? f.Importes : f.Importes.Menos(antes))
        {
            ImporteDivisa = f.ImportesDivisa is not { } suyo ? null : porDiferencias ? suyo : suyo.Menos(antesDivisa),
            DeImpago = f.EsDeImpago,
            VuelveARepercutirId = f.VuelveARepercutirId,
            ComunicacionAeat = f.ComunicacionAeat,
        };
    }
}

/// <summary>Vista de una factura. Sus importes son en euros, en los que se declara y se contabiliza; los de su moneda, si es otra, van aparte.</summary>
public sealed record FacturaDto(
    Guid Id,
    string NumeroCompleto,
    DateOnly FechaEmision,
    DateOnly FechaOperacion,
    DateOnly FechaVencimiento,
    Guid? ClienteId,
    string ClienteNombre,
    string? ClienteNif,
    string ClienteCalle,
    string ClienteCodigoPostal,
    string ClientePoblacion,
    string ClienteProvincia,
    string ClientePais,
    decimal BaseImponible,
    decimal CuotaIva,
    decimal PorcentajeIrpf,
    decimal RetencionIrpf,
    bool RecargoEquivalencia,
    decimal RecargoTotal,
    decimal Total,
    string Estado,
    string Tipo,
    string? Huella,
    string? HuellaAnterior,
    DateTimeOffset? FechaHoraGenRegistro,
    Guid? RectificaFacturaId,
    string? MotivoRectificacion,
    string? MotivoAnulacion,
    IReadOnlyList<LineaFacturaDto> Lineas,
    string? AvisoRiesgo = null,
    string? MencionFiscal = null,
    Guid? CentroCosteId = null,
    string? Referencia = null,
    string? Observaciones = null,
    Guid? ComercialId = null,
    string? ComercialNombre = null,
    Guid? AlmacenId = null,
    string? AlmacenNombre = null,
    string? DireccionEnvio = null,
    string? Incoterm = null,
    Guid? TransportistaId = null,
    string? TransportistaNombre = null,
    PortesFactura Portes = PortesFactura.NoAplica,
    decimal DescuentoProntoPago = 0m,
    string? RectificaNumero = null,
    DateOnly? RectificaFecha = null,
    string? HuellaAnulacion = null,
    string? HuellaAnteriorAnulacion = null,
    DateTimeOffset? FechaHoraAnulacion = null,
    Guid? FormaPagoId = null,
    string? FormaPagoNombre = null,
    IReadOnlyList<VencimientoFacturaDto>? Vencimientos = null,
    decimal ImporteComision = 0m,
    bool ComisionPorLinea = false,
    IReadOnlyList<AlxorCore.Nucleo.Aplicacion.ImporteCentroDto>? CentrosCoste = null,
    string? MencionPlastico = null,
    DateOnly? FechaDevengo = null)
{
    /// <summary>Lo pagado por cuenta del cliente: está en el total, pero no en la base ni entre las líneas.</summary>
    public IReadOnlyList<SuplidoDto> Suplidos { get; init; } = [];

    public decimal TotalSuplidos => Suplidos.Sum(s => s.Importe);

    /// <summary>El importe total que lleva su registro VeriFactu, y su código QR: con los impuestos, sin quitar la retención y sin los suplidos.</summary>
    public decimal? ImporteRegistrado { get; init; }

    /// <summary>La cuota total que lleva su registro VeriFactu: el IVA y el recargo.</summary>
    public decimal? CuotaRegistrada { get; init; }

    /// <summary>Lo que anota la oficina: ni se imprime ni sale al cliente.</summary>
    public string? NotasInternas { get; init; }

    /// <summary>El periodo que se factura. Null si no es de ninguno en particular.</summary>
    public DateOnly? PeriodoDesde { get; init; }

    public DateOnly? PeriodoHasta { get; init; }

    /// <summary>La factura periódica de la que ha salido.</summary>
    public Guid? FacturaRecurrenteId { get; init; }

    /// <summary>A qué hora se vendió en el mostrador, quién atendió y cómo se pagó. Null si no se ha hecho en él.</summary>
    public VentaMostrador? Mostrador { get; init; }

    /// <summary>Cuándo se le mandó al cliente por última vez, y a qué correos.</summary>
    public DateTimeOffset? EnviadaEn { get; init; }

    public string? EnviadaA { get; init; }

    /// <summary>En qué cuenta de la empresa tiene que ingresar. Null si no paga ingresando en una.</summary>
    public CuentaCobroDto? CuentaCobro { get; init; }

    public DateTimeOffset? CreadaEn { get; init; }

    public string? EstadoEnvioAeat { get; init; }

    public Guid? ActividadNegocioId { get; init; }

    /// <summary>El cliente que ha recibido todo lo entregado, si se factura a otro. Null si es el mismo o si son varios: lo dice cada línea.</summary>
    public string? EntregadoA => Lineas.Where(l => l.AlbaranId is not null || l.PedidoId is not null || l.PresupuestoId is not null).DistinctBy(l => l.EntregadoAId).ToList() is [var uno]
        ? uno.EntregadoANombre : null;

    /// <summary>Lo que suma cada tipo de impuesto, en euros.</summary>
    public IReadOnlyList<LineaCuadroImpuestos> Impuestos => ContenidoLegalFactura.CuadroImpuestos(this);

    /// <summary>La clave con la que se declara: F1, F2 (simplificada) o de R1 a R5.</summary>
    public string? CodigoTipo { get; init; }

    /// <summary>Qué corrige y en cuánto. Null si no es una rectificativa.</summary>
    public RectificacionDto? Rectificacion { get; init; }

    /// <summary>Las rectificativas que la corrigen a ella.</summary>
    public IReadOnlyList<CorreccionDeFactura> Correcciones { get; init; } = [];

    /// <summary>Si es una rectificativa que quita mercancía, si volvió al almacén.</summary>
    public bool? VuelveMercancia { get; init; }

    /// <summary>Se hizo a cambio de tickets: la venta, su IVA y sus cobros siguen siendo los de ellos.</summary>
    public bool EsCanje { get; init; }

    /// <summary>Los tickets a cambio de los que se hizo, y las rectificativas que ya los corregían.</summary>
    public IReadOnlyList<TicketCanjeado> Canjeados { get; init; } = [];

    /// <summary>De un ticket, o de una rectificativa que lo corrige, la factura por la que se cambió.</summary>
    public Guid? CanjeadaEnId { get; init; }

    public string? CanjeadaEnNumero { get; init; }

    /// <summary>La devolución que abona.</summary>
    public Guid? DevolucionVentaId { get; init; }

    public string? DevolucionVentaNumero { get; init; }

    /// <summary>El idioma en el que la recibe el cliente. Null = en español.</summary>
    public string? Idioma { get; init; }

    /// <summary>Los nombres que lleva en ese idioma, como estaban al emitirla.</summary>
    [JsonIgnore]
    public GlosarioDocumento? Glosario { get; init; }

    /// <summary>La moneda en la que se le factura al cliente.</summary>
    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>Las unidades de esa moneda que se dan por un euro.</summary>
    public decimal Cambio { get; init; } = 1m;

    /// <summary>Es un cambio acordado con el cliente. Si no, el del día de la operación.</summary>
    public bool CambioPactado { get; init; }

    /// <summary>Lo que se le factura en su moneda. Null si es el euro.</summary>
    public ImportesFactura? EnDivisa { get; init; }

    /// <summary>Lo que suma cada tipo de impuesto en su moneda. Null si es el euro.</summary>
    public IReadOnlyList<LineaCuadroImpuestos>? ImpuestosDivisa => EnDivisa is null ? null : ContenidoLegalFactura.CuadroImpuestos(EnSuMoneda());

    /// <summary>La misma factura con los importes en la moneda en la que la paga el cliente. Los costes, los márgenes y las comisiones siguen en euros.</summary>
    public FacturaDto EnSuMoneda() => EnDivisa is not { } d ? this : this with
    {
        BaseImponible = d.Base,
        CuotaIva = d.Iva,
        RecargoTotal = d.Recargo,
        RetencionIrpf = d.Retencion,
        Total = d.Total,
        Suplidos = Suplidos.Select(s => s with { Importe = s.ImporteDivisa ?? s.Importe }).ToList(),
        Lineas = Lineas.Select(l => l with
        {
            PrecioUnitario = l.PrecioDivisa ?? l.PrecioUnitario,
            Base = l.BaseDivisa ?? l.Base,
            CuotaIva = l.CuotaIvaDivisa ?? l.CuotaIva,
            CuotaRecargo = l.CuotaRecargoDivisa ?? l.CuotaRecargo,
        }).ToList(),
        Vencimientos = Vencimientos?.Select(v => v with { Importe = v.ImporteDivisa ?? v.Importe }).ToList(),
        Rectificacion = Rectificacion is { ImporteDivisa: { } corregido } r ? r with { Importe = corregido } : Rectificacion,
    };

    public static FacturaDto Desde(Factura f) => new(
        f.Id, f.NumeroCompleto, f.FechaEmision, f.FechaOperacion, f.FechaVencimiento, f.ClienteId, f.ClienteNombre, f.ClienteNif,
        f.ClienteCalle, f.ClienteCodigoPostal, f.ClientePoblacion, f.ClienteProvincia, f.Pais,
        f.BaseImponible, f.CuotaIva, f.PorcentajeIrpf, f.RetencionIrpf, f.RecargoEquivalencia, f.RecargoTotal, f.Total, f.Estado.ToString(), f.TipoFactura.ToString(), f.Huella, f.HuellaAnterior,
        f.GeneracionRegistro,
        f.RectificaFacturaId, f.MotivoRectificacion, f.MotivoAnulacion,
        f.Lineas.Select(l => new LineaFacturaDto(
            l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento, l.CodigoIva, l.PorcentajeIva, l.Base, l.CuotaIva,
            l.CosteUnitario, l.Margen, l.PorcentajeRecargo, l.CuotaRecargo,
            l.UnidadPrecio, l.PrecioEnUnidadPrecio, l.FactorPrecio, l.ProductoId, l.PorcentajeComision, l.ImporteComision, l.Kit, l.ReferenciaCliente,
            l.Plastico.Count == 0 ? null : l.Plastico, l.EsImpuestoPlastico)
        {
            Id = l.Id,
            Cargos = l.Cargos, CuentaContable = l.CuentaContable, AcreedorId = l.AcreedorId, AcreedorNombre = l.AcreedorNombre, SinComision = l.SinComision,
            CalculoCargo = l.CalculoCargo, CargoDeLineaId = l.CargoDeLineaId,
            AlbaranId = l.AlbaranId, AlbaranNumero = l.AlbaranNumero, AlbaranFecha = l.AlbaranFecha, PedidoId = l.PedidoId, PedidoNumero = l.PedidoNumero,
            PresupuestoId = l.PresupuestoId, PresupuestoNumero = l.PresupuestoNumero, SuReferencia = l.SuReferencia,
            EntregadoAId = l.EntregadoAId, EntregadoANombre = l.EntregadoANombre,
            RectificaNumero = f.Rectificadas.Count > 1 ? f.Rectificadas.FirstOrDefault(r => r.Id == l.RectificaFacturaId)?.Numero : null,
            Ticket = f.Canjeados.Count > 1 ? f.Canjeados.FirstOrDefault(t => t.Id == l.CanjeaTicketId) : null,
            PrecioDivisa = l.PrecioDivisa, BaseDivisa = l.BaseDivisa, CuotaIvaDivisa = l.CuotaIvaDivisa, CuotaRecargoDivisa = l.CuotaRecargoDivisa,
        }).ToList(),
        MencionFiscal: f.MencionFiscal, CentroCosteId: f.CentroCosteId, Referencia: f.Referencia, Observaciones: f.Observaciones,
        ComercialId: f.ComercialId, ComercialNombre: f.ComercialNombre,
        AlmacenId: f.AlmacenId, AlmacenNombre: f.AlmacenNombre, DireccionEnvio: f.DireccionEnvio,
        Incoterm: f.Incoterm, TransportistaId: f.TransportistaId, TransportistaNombre: f.TransportistaNombre, Portes: f.Portes,
        DescuentoProntoPago: f.DescuentoProntoPago,
        HuellaAnulacion: f.HuellaAnulacion, HuellaAnteriorAnulacion: f.HuellaAnteriorAnulacion, FechaHoraAnulacion: f.GeneracionAnulacion,
        FormaPagoId: f.FormaPagoId, FormaPagoNombre: f.FormaPagoNombre,
        Vencimientos: f.Vencimientos.OrderBy(v => v.Numero).Select(VencimientoFacturaDto.De).ToList(),
        ImporteComision: f.ImporteComision, ComisionPorLinea: f.ComisionCongelada,
        CentrosCoste: AlxorCore.Nucleo.Aplicacion.RepartoCentros.Partes(f.CentroCosteId, f.RepartoCentros, f.BaseImponible),
        MencionPlastico: f.MencionPlastico,
        FechaDevengo: f.FechaDevengo,
        RectificaNumero: f.Rectificadas.Count > 0 ? f.Rectificadas[0].Numero : null,
        RectificaFecha: f.Rectificadas.Count > 0 ? f.Rectificadas[0].Fecha : null)
    {
        CodigoTipo = f.CodigoTipo,
        Suplidos = f.Suplidos.Select(SuplidoDto.De).ToList(),
        Rectificacion = RectificacionDto.De(f),
        VuelveMercancia = f.VuelveMercancia,
        EsCanje = f.EsCanje,
        Canjeados = f.Canjeados,
        CanjeadaEnId = f.CanjeadaEnId,
        CanjeadaEnNumero = f.CanjeadaEnNumero,
        DevolucionVentaId = f.DevolucionVentaId,
        DevolucionVentaNumero = f.DevolucionVentaNumero,
        ImporteRegistrado = f.ImporteRegistrado,
        CuotaRegistrada = f.CuotaRegistrada,
        NotasInternas = f.NotasInternas,
        PeriodoDesde = f.PeriodoDesde,
        PeriodoHasta = f.PeriodoHasta,
        FacturaRecurrenteId = f.FacturaRecurrenteId,
        Mostrador = f.Mostrador,
        EnviadaEn = f.EnviadaEn,
        EnviadaA = f.EnviadaA,
        CuentaCobro = CuentaCobroDto.De(f.CuentaCobro),
        CreadaEn = f.CreadoEn,
        EstadoEnvioAeat = f.EstadoEnvioAeat,
        ActividadNegocioId = f.ActividadNegocioId,
        Idioma = f.Idioma,
        Glosario = f.Glosario,
        Divisa = f.Divisa,
        Cambio = f.Moneda.PorEuro,
        CambioPactado = f.CambioPactado,
        EnDivisa = f.ImportesDivisa,
    };

    /// <summary>
    /// DTO de una factura <b>retenida por aprobación</b>: todavía no existe la factura (no tiene número
    /// ni sello), solo la solicitud. <paramref name="solicitudId"/> es el id de la solicitud pendiente.
    /// </summary>
    public static FacturaDto Pendiente(Guid solicitudId, string clienteNombre, decimal total, DateOnly fecha) => new(
        solicitudId, "(pendiente de aprobación)", fecha, fecha, fecha, null, clienteNombre, null,
        string.Empty, string.Empty, string.Empty, string.Empty, "ES",
        0m, 0m, 0m, 0m, false, 0m, total, "PendienteAprobacion", "Ordinaria", null, null, null, null, null, null,
        Array.Empty<LineaFacturaDto>(),
        AvisoRiesgo: "Factura pendiente de aprobación: supera el umbral configurado. Se emitirá cuando se apruebe.");
}

/// <summary>
/// Qué facturas siguen vivas: ni anuladas ni sustituidas por una rectificativa. Es el criterio de lo que se cobra y de la lista de facturas. Para sumar las
/// ventas o los impuestos de un periodo está <see cref="EfectoDeFacturas"/>, que deja cada venta en el suyo.
/// </summary>
public static class EstadosVentaFactura
{
    public static bool Cuenta(string estado) =>
        !string.Equals(estado, "Anulada", StringComparison.OrdinalIgnoreCase) &&
        !string.Equals(estado, "Rectificada", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Resumen de factura para listados y libros de IVA. <paramref name="BaseImponible"/> y <paramref name="CuotaIva"/> son las
/// de toda la factura; <paramref name="BaseIgic"/> y <paramref name="CuotaIgic"/>, la parte de sus líneas con IGIC, que no
/// va a los libros ni a los modelos del IVA.
/// </summary>
public sealed record FacturaResumen(
    Guid Id, string NumeroCompleto, DateOnly FechaEmision, DateOnly FechaVencimiento, string ClienteNombre,
    string? ClienteNif, decimal BaseImponible, decimal CuotaIva, decimal RetencionIrpf, decimal Total, string Estado, string Tipo,
    Guid? ClienteId, Guid? ActividadNegocioId = null, Guid? ComercialId = null, decimal ImporteComision = 0m, bool ComisionPorLinea = false,
    decimal BaseIgic = 0m, decimal CuotaIgic = 0m, bool SoloIgic = false)
{
    /// <summary>El país del domicilio del cliente (código ISO): con el NIF, dice cómo se le identifica ante Hacienda.</summary>
    public string? ClientePais { get; init; }

    /// <summary>Cuándo se entregó. En los libros consta si no es la de la factura.</summary>
    public DateOnly FechaOperacion { get; init; } = FechaEmision;

    /// <summary>Cuándo se devenga su impuesto: decide en qué declaración va.</summary>
    public DateOnly FechaDevengo { get; init; } = FechaEmision;

    /// <summary>El número de pedido que dio el cliente o la referencia del albarán, si es de toda la factura.</summary>
    public string? Referencia { get; init; }

    /// <summary>Los pedidos y los albaranes de los que sale.</summary>
    public IReadOnlyList<string> Pedidos { get; init; } = [];

    public IReadOnlyList<string> Albaranes { get; init; } = [];

    /// <summary>La moneda en la que se le ha facturado. Todos los importes de aquí son en euros.</summary>
    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>Lo que ha de pagar el cliente en su moneda. Null si es el euro.</summary>
    public decimal? TotalDivisa { get; init; }

    /// <summary>La factura que corrige, si es una rectificativa.</summary>
    public Guid? RectificaFacturaId { get; init; }

    /// <summary>La factura cuyo lugar ocupa. Null si no corrige a ninguna o si solo lleva lo que cambia.</summary>
    public Guid? SustituyeA { get; init; }

    /// <summary>La clave con la que se declara: F1, F2 (simplificada) o de R1 a R5.</summary>
    public string CodigoTipo { get; init; } = Tipo switch { "Simplificada" => "F2", "Rectificativa" => "R1", _ => "F1" };

    /// <summary>Las facturas que corrige, como estaban entonces.</summary>
    public IReadOnlyList<FacturaRectificada> Rectificadas { get; init; } = [];

    /// <summary>Los tickets a cambio de los que se hizo. Vacío si no es de esas.</summary>
    public IReadOnlyList<TicketCanjeado> Canjeados { get; init; } = [];

    /// <summary>De un ticket, la factura por la que se cambió él o la rectificativa que ocupa su lugar. Null si no se ha cambiado.</summary>
    public FacturaDeCanje? CanjeadaPor { get; init; }

    /// <summary>Lleva o llevaba retención de IRPF.</summary>
    public bool ConRetencion { get; init; } = RetencionIrpf != 0m;

    public bool EsRectificativa => Tipo == "Rectificativa";

    /// <summary>Recupera el IVA de un impago, o lo vuelve a repercutir. Es de los impuestos, no de las ventas.</summary>
    public bool EsDeImpago => CodigoTipo is nameof(TipoRectificativa.R2) or nameof(TipoRectificativa.R3);

    /// <summary>Si es de un impago, la rectificativa cuyo IVA vuelve a repercutir.</summary>
    public Guid? VuelveARepercutirId { get; init; }

    /// <summary>Las reclamaciones de cobro y lo que está garantizado. Null si no se ha anotado nada.</summary>
    public SeguimientoImpago? Impago { get; init; }

    /// <summary>Si es de un impago, cuándo se le comunicó a Hacienda.</summary>
    public ComunicacionAeat? ComunicacionAeat { get; init; }

    /// <summary>Cuándo se le mandó al cliente por última vez.</summary>
    public DateTimeOffset? EnviadaEn { get; init; }

    /// <summary>Lo pagado por cuenta del cliente: está en el total, pero no es de la venta.</summary>
    public decimal Suplidos { get; init; }

    /// <summary>
    /// Lo que vale la operación con sus impuestos, que es lo que se declara: la retención de IRPF no lo baja, porque es solo cómo se paga, y los suplidos no cuentan.
    /// </summary>
    public decimal ImporteConImpuestos => Total + RetencionIrpf - Suplidos;

    /// <summary>Base de las líneas que no llevan IGIC.</summary>
    public decimal BaseSinIgic => BaseImponible - BaseIgic;

    /// <summary>Cuota de IVA, sin el IGIC.</summary>
    public decimal CuotaSinIgic => CuotaIva - CuotaIgic;
}

/// <summary>La factura por la que se cambió un ticket, y a nombre de quién está.</summary>
public sealed record FacturaDeCanje(Guid Id, string Numero, Guid? ClienteId, string ClienteNombre, string? ClienteNif, string ClientePais);

/// <summary>
/// Lo que pone cada factura en las ventas y en los impuestos, en su fecha. Todas las que no están anuladas cuentan: una rectificativa que ocupa el lugar de
/// otra, solo por la diferencia con ella. Así una venta que se corrige en otro mes se queda en el suyo —donde ya se declaró y se contabilizó— y la corrección
/// va en el mes en que se hace. La suma es la misma que la de las que siguen vivas.
/// </summary>
/// <remarks>Si la rectificativa cambia de cliente (nombre o NIF), se le quita entera al de antes y se le pone entera al de ahora.</remarks>
public static class EfectoDeFacturas
{
    /// <summary>Lo que pone cada una en las ventas. Recuperar el IVA de un impago no es vender menos.</summary>
    /// <param name="facturas">Todas las de la empresa, como en <see cref="Calcular"/>.</param>
    public static IReadOnlyList<FacturaResumen> DeVentas(IReadOnlyCollection<FacturaResumen> facturas) => ANombreDeSuFactura(Calcular((facturas ?? []).Where(f => !f.EsDeImpago).ToList()));

    /// <summary>
    /// Los tickets que se han cambiado por una factura, a nombre de quien la tiene: es a quien se le ha vendido, y con quien cuentan sus compras (también en el 347).
    /// En los libros y en las declaraciones del IVA el ticket se queda como se declaró.
    /// </summary>
    public static IReadOnlyList<FacturaResumen> ANombreDeSuFactura(IEnumerable<FacturaResumen> facturas) =>
        (facturas ?? []).Select(f => f.CanjeadaPor is not { } c ? f : f with { ClienteId = c.ClienteId, ClienteNombre = c.ClienteNombre, ClienteNif = c.ClienteNif, ClientePais = c.ClientePais }).ToList();

    /// <summary>Lo que pone cada una en los impuestos.</summary>
    /// <param name="facturas">Todas las de la empresa: hacen falta las corregidas, sean de la fecha que sean.</param>
    public static IReadOnlyList<FacturaResumen> Calcular(IReadOnlyCollection<FacturaResumen> facturas)
    {
        ArgumentNullException.ThrowIfNull(facturas);
        var sustituidas = facturas.Select(f => f.SustituyeA).OfType<Guid>().ToHashSet();
        var antes = facturas.Where(f => sustituidas.Contains(f.Id)).DistinctBy(f => f.Id).ToDictionary(f => f.Id);
        return facturas.Where(f => !string.Equals(f.Estado, "Anulada", StringComparison.OrdinalIgnoreCase))
            .SelectMany(f => f.SustituyeA is not { } id || !antes.TryGetValue(id, out var original) ? [f]
                : MismoCliente(f, original) ? [Diferencia(f, original)]
                : new[] { Quitar(f, original), f })
            .ToList();
    }

    private static bool MismoCliente(FacturaResumen f, FacturaResumen original) =>
        f.ClienteId == original.ClienteId && f.ClienteNif == original.ClienteNif && f.ClienteNombre == original.ClienteNombre;

    /// <summary>Lo que la rectificativa le quita al cliente de la original.</summary>
    private static FacturaResumen Quitar(FacturaResumen f, FacturaResumen original) => Diferencia(f with
    {
        ClienteId = original.ClienteId,
        ClienteNombre = original.ClienteNombre,
        ClienteNif = original.ClienteNif,
        BaseImponible = 0m,
        CuotaIva = 0m,
        RetencionIrpf = 0m,
        Total = 0m,
        Suplidos = 0m,
        TotalDivisa = f.TotalDivisa is null ? null : 0m,
        BaseIgic = 0m,
        CuotaIgic = 0m,
        SoloIgic = original.SoloIgic,
        ConRetencion = original.ConRetencion,
        ImporteComision = 0m,
    }, original);

    private static FacturaResumen Diferencia(FacturaResumen f, FacturaResumen original) => f with
    {
        BaseImponible = f.BaseImponible - original.BaseImponible,
        CuotaIva = f.CuotaIva - original.CuotaIva,
        RetencionIrpf = f.RetencionIrpf - original.RetencionIrpf,
        Total = f.Total - original.Total,
        Suplidos = f.Suplidos - original.Suplidos,
        TotalDivisa = f.TotalDivisa is { } suyo && original.TotalDivisa is { } era ? suyo - era : f.TotalDivisa,
        BaseIgic = f.BaseIgic - original.BaseIgic,
        CuotaIgic = f.CuotaIgic - original.CuotaIgic,
        SoloIgic = f.SoloIgic && original.SoloIgic,
        ConRetencion = f.ConRetencion || original.ConRetencion,
        ImporteComision = f.ImporteComision - original.ImporteComision,
    };
}

/// <summary>
/// Filtros de búsqueda de facturas en servidor. Todos son opcionales (null = no filtra por ese
/// criterio). <paramref name="Texto"/> busca en su número, en el nombre y el NIF del cliente, en la referencia y en los pedidos y albaranes de los que sale.
/// </summary>
public sealed record FiltroFacturas(
    string? Texto = null,
    string? Estado = null,
    DateOnly? Desde = null,
    DateOnly? Hasta = null,
    decimal? ImporteMin = null,
    decimal? ImporteMax = null,
    Guid? ClienteId = null);

/// <summary>Repositorio de facturas (escritura).</summary>
public interface IRepositorioFacturas
{
    Task<Factura?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    void Agregar(Factura factura);

    /// <summary>
    /// Huella del último registro VeriFactu de la empresa (para el encadenamiento), o null si es el primero.
    /// Reserva la cadena de la empresa hasta el siguiente guardado, de modo que dos registros simultáneos no
    /// se encadenen con el mismo anterior: llámalo justo antes de generar el registro y guarda después.
    /// </summary>
    Task<string?> UltimaHuellaAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Las que existen, en cualquier orden.</summary>
    Task<IReadOnlyList<Factura>> ListarPorIdsAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default);

    /// <summary>Las rectificativas por diferencias que corrigen alguna de esas facturas.</summary>
    Task<IReadOnlyList<Factura>> ListarDiferenciasAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default);

    /// <summary>El número que le toca a la siguiente de la serie. Queda reservado hasta que se guarda, y si no se guarda lo lleva otra.</summary>
    Task<long> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default);

    /// <summary>La fecha más reciente de las facturas de una serie en un ejercicio. Null si no hay ninguna.</summary>
    Task<DateOnly?> UltimaFechaAsync(Guid empresaId, string serie, int ejercicio, CancellationToken ct = default);
}

/// <summary>Consultas de lectura de facturas (las usan la API, Tesorería e Informes).</summary>
public interface IConsultaFacturas
{
    Task<FacturaDto?> ObtenerAsync(Guid facturaId, CancellationToken ct = default);

    /// <summary>
    /// Todas, menos las que se hicieron a cambio de tickets: sus ventas, su IVA y sus cobros son los de los tickets, que sí están, y sumarían dos veces.
    /// </summary>
    Task<IReadOnlyList<FacturaResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Las que se hicieron a cambio de tickets, para quien tiene que nombrarlas sin sumarlas.</summary>
    Task<IReadOnlyList<FacturaResumen>> ListarCanjesAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<FacturaResumen>>([]);

    /// <summary>Búsqueda paginada y filtrada de facturas (el filtrado ocurre en la base de datos).</summary>
    Task<PaginaResultado<FacturaResumen>> BuscarAsync(Guid empresaId, FiltroFacturas filtro, Paginacion paginacion, CancellationToken ct = default);

    /// <summary>Líneas de las facturas emitidas en un periodo, para el cálculo de márgenes.</summary>
    Task<IReadOnlyList<LineaMargenDto>> ListarLineasMargenAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default);

    /// <summary>Suma (base imponible) de las facturas emitidas por centro de coste en un periodo (informe analítico).</summary>
    Task<IReadOnlyList<TotalCentroFactura>> TotalesPorCentroAsync(Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default);

    /// <summary>Vencimientos (plazos de cobro) de un conjunto de facturas, para la cartera multiplazo.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<VencimientoFacturaDto>>> VencimientosPorFacturaAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default);
}

/// <summary>La cuenta de la empresa en la que se le pide al cliente que ingrese.</summary>
/// <param name="CuentaId">La cuenta en Tesorería. Null si es la de los datos de la empresa.</param>
public sealed record CuentaCobroDto(Guid? CuentaId, string Iban, string? Banco)
{
    public string IbanFormateado => AlxorCore.Nucleo.Comun.CuentaIban.Formatear(Iban);

    /// <summary>El BIC (SWIFT), que hace falta para pagar desde fuera. Solo viene al imprimir la factura de quien no es de aquí o no paga en euros.</summary>
    public string? Bic { get; init; }

    public static CuentaCobroDto? De(CuentaDeCobro? c) => c is null ? null : new CuentaCobroDto(c.CuentaId, c.Iban, c.Banco);
}

/// <summary>Un vencimiento (plazo de cobro) de una factura: su número de orden, su fecha y su importe en euros.</summary>
/// <param name="ImporteDivisa">Lo que paga el cliente en la moneda de la factura. Null si es el euro.</param>
public sealed record VencimientoFacturaDto(int Numero, DateOnly Fecha, decimal Importe, decimal? ImporteDivisa = null)
{
    public static VencimientoFacturaDto De(VencimientoFactura v)
    {
        ArgumentNullException.ThrowIfNull(v);
        return new VencimientoFacturaDto(v.Numero, v.Fecha, v.Importe, v.ImporteDivisa);
    }
}

/// <summary>Suma (base imponible) de facturas imputadas a un centro de coste (null = sin centro) en un periodo.</summary>
public sealed record TotalCentroFactura(Guid? CentroCosteId, decimal Base);

/// <summary>Un artículo que un cliente suele comprar (aprendido del histórico de facturas), con su último precio.</summary>
public sealed record SugerenciaVentaDto(Guid? ProductoId, string Descripcion, int Veces, decimal UltimoPrecio, DateOnly UltimaFecha);

/// <summary>Sugerencias de venta aprendidas del histórico de facturas emitidas.</summary>
public interface IConsultaSugerenciasVenta
{
    /// <summary>Artículos que este cliente suele comprar, por frecuencia y recencia (con su último precio de venta).</summary>
    Task<IReadOnlyList<SugerenciaVentaDto>> ArticulosFrecuentesDeClienteAsync(Guid empresaId, Guid clienteId, int limite, CancellationToken ct = default);
}

/// <summary>Unidad de trabajo del módulo Facturación.</summary>
public interface IUnidadDeTrabajoFacturacion : IUnidadDeTrabajo;

/// <summary>Repositorio de solicitudes de factura pendientes de aprobación.</summary>
public interface IRepositorioSolicitudFactura
{
    void Agregar(AlxorCore.Facturacion.Dominio.SolicitudFacturaPendiente solicitud);

    Task<AlxorCore.Facturacion.Dominio.SolicitudFacturaPendiente?> ObtenerAsync(Guid id, CancellationToken ct = default);

    /// <summary>Solicitudes pendientes de la empresa (para el panel de facturas pendientes de aprobar).</summary>
    Task<IReadOnlyList<AlxorCore.Facturacion.Dominio.SolicitudFacturaPendiente>> ListarPendientesAsync(Guid empresaId, CancellationToken ct = default);
}
