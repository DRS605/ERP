using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Compras.Aplicacion;

/// <param name="PrecioUnitario">Antes de los descuentos.</param>
public sealed record LineaPedidoDto(Guid Id, Guid? ProductoId, string Descripcion, decimal Cantidad, decimal PrecioUnitario,
    decimal Importe, decimal CantidadRecibida, decimal CantidadFacturada, decimal PendienteRecibir, string? Unidad = null, decimal FactorUnidad = 1m,
    decimal Descuento = 0m, decimal Descuento2 = 0m, string? ReferenciaProveedor = null)
{
    /// <summary>Null solo en los pedidos anteriores a que se guardara: se decide al facturar.</summary>
    public string? CodigoIva { get; init; }

    /// <summary>En el que ha de entrar, si no es el del pedido.</summary>
    public Guid? AlmacenId { get; init; }

    public string? AlmacenNombre { get; init; }

    /// <summary>Cuándo se espera, si no es el día del pedido entero.</summary>
    public DateOnly? FechaPrevista { get; init; }

    /// <summary>La línea de la solicitud de compra que se pide con ella.</summary>
    public Guid? LineaSolicitudId { get; init; }

    /// <summary>La línea de la petición de oferta de la que sale.</summary>
    public Guid? LineaPeticionId { get; init; }

    /// <summary>Lo que ya no se va a recibir.</summary>
    public decimal CantidadAnulada { get; init; }

    public string? MotivoAnulada { get; init; }

    /// <summary>Se ha recibido, facturado o cerrado algo: ya no cambian el artículo, la unidad, el precio ni el IVA.</summary>
    public bool ConMovimiento { get; init; }

    /// <summary>Lo que da el proveedor, sin los conceptos adicionales que entran en el precio.</summary>
    public decimal PrecioSinConceptos { get; init; }

    /// <summary>Lo que cuesta cada unidad, con los descuentos y con los conceptos adicionales que son parte de su coste: con él entra en el almacén.</summary>
    public decimal CosteUnitario { get; init; }

    /// <summary>Los conceptos adicionales que han entrado en su precio o en su coste.</summary>
    public IReadOnlyList<CargoDeLinea> Conceptos { get; init; } = [];

    public static LineaPedidoDto De(LineaPedido l)
    {
        ArgumentNullException.ThrowIfNull(l);
        return new LineaPedidoDto(l.Id, l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.Importe, l.CantidadRecibida, l.CantidadFacturada, l.PendienteRecibir, l.Unidad, l.FactorUnidad,
            l.Descuento, l.Descuento2, l.ReferenciaProveedor)
        {
            CodigoIva = l.CodigoIva,
            AlmacenId = l.AlmacenId,
            AlmacenNombre = l.AlmacenNombre,
            FechaPrevista = l.FechaPrevista,
            LineaSolicitudId = l.LineaSolicitudId,
            LineaPeticionId = l.LineaPeticionId,
            CantidadAnulada = l.CantidadAnulada,
            MotivoAnulada = l.MotivoAnulada,
            ConMovimiento = l.ConMovimiento,
            PrecioSinConceptos = l.PrecioSinConceptos,
            CosteUnitario = Redondeo.PrecioLinea(l.CosteUnitario),
            Conceptos = l.Conceptos,
        };
    }
}

/// <summary>Lo que suma un pedido con un tipo de IVA.</summary>
/// <param name="PorcentajeRecargo">El recargo de equivalencia que añade el proveedor, si la empresa está en ese régimen.</param>
public sealed record IvaDePedidoDto(string CodigoIva, string Nombre, decimal Porcentaje, decimal PorcentajeRecargo, decimal Base, decimal Cuota, decimal Recargo);

/// <summary>Lo que suma un pedido, en su moneda.</summary>
public sealed record TotalesPedidoDto(decimal Base, decimal Iva, decimal Recargo, decimal Total, IReadOnlyList<IvaDePedidoDto> Desglose);

/// <summary>Un pedido de compra. Los importes van en su moneda.</summary>
public sealed record PedidoDto(Guid Id, string Estado, int Ejercicio, int Numero, string NumeroCompleto, Guid? ProveedorId, string ProveedorTexto, DateOnly Fecha,
    decimal Total, bool RecibidoCompleto,
    Guid? AlmacenId, string? AlmacenNombre, string? Incoterm, Guid? TransportistaId, string? TransportistaNombre, PortesCompra Portes,
    Guid? CentroCosteId, string? Observaciones, IReadOnlyList<LineaPedidoDto> Lineas,
    IReadOnlyList<Guid> GastoIds, bool HayQueFacturar)
{
    /// <summary>En qué está: como el estado, pero a medias dice si se ha recibido o facturado una parte.</summary>
    public string Situacion { get; init; } = nameof(EstadoPedido.Borrador);

    public string? Serie { get; init; }

    /// <summary>Queda algo por facturar y no está cancelado.</summary>
    public bool PuedeCambiarse { get; init; }

    /// <summary>Se ha recibido, facturado o cerrado algo: ni su fecha ni su moneda cambian ya.</summary>
    public bool ConMovimiento { get; init; }

    /// <summary>NIF y domicilio del proveedor al hacerle el pedido.</summary>
    public string? ProveedorNif { get; init; }

    public string? ProveedorDomicilio { get; init; }

    public DateOnly? FechaPrevista { get; init; }

    /// <summary>A dónde se ha de llevar, si no es al almacén.</summary>
    public string? DireccionEntrega { get; init; }

    public Guid? CompradorId { get; init; }

    public string? CompradorNombre { get; init; }

    /// <summary>La persona del proveedor a la que se dirige.</summary>
    public string? AtencionDe { get; init; }

    /// <summary>El número de la oferta o del pedido en el proveedor.</summary>
    public string? Referencia { get; init; }

    /// <summary>Null = como diga la ficha del proveedor.</summary>
    public Guid? FormaPagoId { get; init; }

    public string? FormaPagoNombre { get; init; }

    /// <summary>Cómo se le paga si el pedido no lo dice. Solo al consultar uno.</summary>
    public string? FormaPagoProveedor { get; init; }

    /// <summary>El idioma en el que recibe sus documentos. Null = en español. Solo al consultar uno.</summary>
    public string? Idioma { get; init; }

    public string? NotasInternas { get; init; }

    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>Las unidades de su moneda que se dan por un euro.</summary>
    public decimal Cambio { get; init; } = 1m;

    /// <summary>Se ha acordado ese cambio con el proveedor.</summary>
    public bool CambioPactado { get; init; }

    public decimal TotalEnEuros { get; init; }

    /// <summary>Lo que suman las líneas, sin los conceptos adicionales que van aparte.</summary>
    public decimal NetoLineas { get; init; }

    /// <summary>Todos, en el orden en que se aplican.</summary>
    public IReadOnlyList<ConceptoPedidoDto> Conceptos { get; init; } = [];

    /// <summary>Cuándo se le mandó la última vez, por dónde y a quién. Null = no se le ha mandado.</summary>
    public DateTimeOffset? EnviadoEn { get; init; }

    public ViaEnvioPedido? EnviadoPor { get; init; }

    public string? EnviadoA { get; init; }

    /// <summary>Cuándo se le reclamó por última vez lo pendiente de entregar.</summary>
    public DateTimeOffset? ReclamadoEn { get; init; }

    /// <summary>Ha cambiado desde que se le mandó.</summary>
    public bool CambiadoTrasEnviar { get; init; }

    public DateTimeOffset CreadoEn { get; init; }

    /// <summary>Las solicitudes de compra que se piden con él. Solo al consultar uno.</summary>
    public IReadOnlyList<DocumentoDeFacturaDto> Solicitudes { get; init; } = [];

    /// <summary>Las peticiones de oferta que se adjudicaron en él.</summary>
    public IReadOnlyList<DocumentoDeFacturaDto> PeticionesOferta { get; init; } = [];

    /// <summary>Con su IVA y su recargo. Solo al consultar uno.</summary>
    public TotalesPedidoDto? Totales { get; init; }

    public static PedidoDto Desde(PedidoCompra p)
    {
        ArgumentNullException.ThrowIfNull(p);
        return new PedidoDto(p.Id, p.Estado.ToString(), p.Ejercicio, p.Numero, p.NumeroCompleto, p.ProveedorId, p.ProveedorTexto,
            p.Fecha, p.Total, p.RecibidoCompleto,
            p.AlmacenId, p.AlmacenNombre, p.Incoterm, p.TransportistaId, p.TransportistaNombre, p.Portes,
            p.CentroCosteId, p.Observaciones, p.Lineas.Select(LineaPedidoDto.De).ToList(), p.GastoIds,
            (p.Estado is EstadoPedido.Confirmado or EstadoPedido.Recibido) && p.PendienteDeFacturar().Count > 0)
        {
            Situacion = p.Situacion,
            Serie = p.Serie,
            PuedeCambiarse = !p.PuedeCambiarse().EsFallo,
            ConMovimiento = p.ConMovimiento,
            ProveedorNif = p.ProveedorNif,
            ProveedorDomicilio = p.ProveedorDomicilio,
            FechaPrevista = p.FechaPrevista,
            DireccionEntrega = p.DireccionEntrega,
            CompradorId = p.CompradorId,
            CompradorNombre = p.CompradorNombre,
            AtencionDe = p.AtencionDe,
            Referencia = p.Referencia,
            FormaPagoId = p.FormaPagoId,
            FormaPagoNombre = p.FormaPagoNombre,
            NotasInternas = p.NotasInternas,
            Divisa = p.Divisa,
            Cambio = p.Moneda.PorEuro,
            CambioPactado = p.CambioPactado,
            TotalEnEuros = p.TotalEnEuros,
            NetoLineas = p.NetoLineas,
            Conceptos = ConceptoPedidoDto.De(p),
            EnviadoEn = p.EnviadoEn,
            EnviadoPor = p.EnviadoPor,
            EnviadoA = p.EnviadoA,
            ReclamadoEn = p.ReclamadoEn,
            CambiadoTrasEnviar = p.CambiadoTrasEnviar,
            CreadoEn = p.CreadoEn,
        };
    }
}

/// <summary>Un pedido en la lista.</summary>
/// <param name="FechaPrevista">Cuándo se espera lo primero que falta por recibir o, si no falta nada, la del pedido.</param>
/// <param name="Retrasado">Falta mercancía que ya tenía que haber llegado.</param>
/// <param name="Base">Lo que suma, sin IVA y en euros.</param>
/// <param name="PorRecibir">Lo que falta por recibir, sin IVA y en euros.</param>
/// <param name="PorFacturar">Lo recibido que aún no tiene factura, sin IVA y en euros.</param>
/// <param name="BaseDivisa">Lo que suma en su moneda, si no es el euro.</param>
/// <param name="Enviado">No, Si o Cambiado: ha cambiado desde que se le mandó.</param>
public sealed record PedidoCompraResumen(Guid Id, string NumeroCompleto, DateOnly Fecha, DateOnly? FechaPrevista, bool Retrasado, Guid? ProveedorId, string ProveedorNombre, string? Referencia, string Situacion,
    string? CompradorNombre, string? AlmacenNombre, string? FormaPagoNombre, int Lineas, decimal Base, decimal PorRecibir, decimal PorFacturar, string Divisa, decimal? BaseDivisa, EnvioDePedido Enviado,
    bool RecibidoCompleto)
{
    public static PedidoCompraResumen De(PedidoCompra p, DateOnly hoy)
    {
        ArgumentNullException.ThrowIfNull(p);
        var (pendiente, moneda) = (p.Pendiente(), p.Moneda);
        var falta = p.Lineas.Where(p.SeEspera).ToList();
        var prevista = falta.Count > 0 ? falta.Min(p.FechaPrevistaDe) : p.FechaPrevista;
        return new PedidoCompraResumen(p.Id, p.NumeroCompleto, p.Fecha, prevista, falta.Count > 0 && prevista < hoy, p.ProveedorId, p.ProveedorTexto, p.Referencia, p.Situacion, p.CompradorNombre,
            p.AlmacenNombre, p.FormaPagoNombre, p.Lineas.Count, p.TotalEnEuros, moneda.AEuros(Redondeo.Dos(falta.Sum(l => l.ImporteDe(l.PendienteRecibir)))), pendiente.RecibidoSinFacturar,
            p.Divisa, moneda.EsEuro ? null : p.Total, p.EnviadoEn is null ? EnvioDePedido.No : p.CambiadoTrasEnviar ? EnvioDePedido.Cambiado : EnvioDePedido.Si, p.RecibidoCompleto);
    }
}

/// <summary>Si el proveedor tiene el pedido.</summary>
public enum EnvioDePedido
{
    No = 0,
    Si = 1,

    /// <summary>Tiene uno que ya no es este.</summary>
    Cambiado = 2,
}

/// <summary>Los pedidos que se buscan, los últimos primero.</summary>
/// <param name="HayMas">Hay más de los que se enseñan: conviene acotar la búsqueda.</param>
public sealed record ListaPedidosCompra(IReadOnlyList<PedidoCompraResumen> Pedidos, bool HayMas);

/// <summary>Lo que se busca de un pedido en firme.</summary>
public enum PedidosCompraPendientes
{
    /// <summary>Los que tienen algo por recibir.</summary>
    DeRecibir = 1,

    /// <summary>Los que tienen algo recibido sin factura.</summary>
    DeFacturar = 2,

    /// <summary>Los que tienen algo por recibir que ya tenía que haber llegado.</summary>
    Retrasados = 3,

    /// <summary>Los confirmados que no se le han mandado al proveedor, o que han cambiado después.</summary>
    DeEnviar = 4,
}

/// <summary>Qué pedidos se buscan.</summary>
/// <param name="EntregaHasta">Los que se esperan ese día o antes.</param>
/// <param name="Texto">En el número, la referencia, el proveedor, quien lo compra y los artículos.</param>
public sealed record FiltroPedidosCompra(DateOnly? Desde = null, DateOnly? Hasta = null, DateOnly? EntregaHasta = null, Guid? ProveedorId = null, EstadoPedido? Estado = null, PedidosCompraPendientes? Pendientes = null,
    Guid? AlmacenId = null, Guid? CompradorId = null, string? Texto = null)
{
    public const int Maximo = 1000;
}
