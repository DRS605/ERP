using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Compras.Aplicacion;

/// <param name="LineaPedidoId">La del pedido con el que se recibió. Null = sin pedido.</param>
/// <param name="Lotes">Con qué lotes o números de serie entró, con su cantidad en la unidad del stock.</param>
public sealed record LineaAlbaranDto(Guid? LineaPedidoId, Guid? ProductoId, string Descripcion, decimal Cantidad, IReadOnlyList<LoteAlbaran> Lotes)
{
    public Guid Id { get; init; }

    public Guid? PedidoId { get; init; }

    public string? PedidoNumero { get; init; }

    /// <summary>Lo que falta por recibir de su línea del pedido, sin contar lo de este albarán. Solo al consultar uno.</summary>
    public decimal? PendientePedido { get; init; }

    /// <summary>El precio de su línea del pedido, si no es el de este albarán. Solo al consultar uno.</summary>
    public decimal? PrecioPedido { get; init; }

    public string? ReferenciaProveedor { get; init; }

    public string? Unidad { get; init; }

    /// <summary>Las unidades de stock que contiene una de las suyas.</summary>
    public decimal FactorUnidad { get; init; } = 1m;

    /// <summary>Antes de los descuentos y en la moneda del albarán, con los conceptos adicionales que entran en él.</summary>
    public decimal PrecioUnitario { get; init; }

    /// <summary>Sin los conceptos adicionales de este albarán que entran en el precio.</summary>
    public decimal PrecioSinConceptos { get; init; }

    public decimal Descuento { get; init; }

    public decimal Descuento2 { get; init; }

    public decimal Importe { get; init; }

    /// <summary>Lo previsto al recibirla: lo que cuesta cada unidad, en la moneda del albarán, con los descuentos y con los conceptos adicionales que son parte de su coste.</summary>
    public decimal CosteUnitario { get; init; }

    /// <summary>Lo que cuesta cada unidad en euros, con lo que han traído las facturas: con él está en el almacén. Null = sin precio.</summary>
    public decimal? CosteEntrada { get; init; }

    /// <summary>Null solo en los anteriores a que se guardara.</summary>
    public string? CodigoIva { get; init; }

    /// <summary>Falta el precio: se indicará cuando se sepa.</summary>
    public bool SinPrecio { get; init; }

    public decimal CantidadFacturada { get; init; }

    public decimal PendienteFacturar { get; init; }

    /// <summary>Lo devuelto al proveedor que no repone: lo que no estaba facturado ya no se espera, y lo demás lo abona.</summary>
    public decimal CantidadDevuelta { get; init; }

    /// <summary>En el que ha entrado, si no es el del albarán.</summary>
    public Guid? AlmacenId { get; init; }

    public string? AlmacenNombre { get; init; }

    /// <summary>De qué país es la mercancía. Null = el que diga la ficha del artículo.</summary>
    public string? PaisOrigen { get; init; }

    /// <summary>Los conceptos adicionales que han entrado en su precio o en su coste. Los heredados son de su pedido.</summary>
    public IReadOnlyList<CargoDeLinea> Conceptos { get; init; } = [];

    public static LineaAlbaranDto De(LineaAlbaran l)
    {
        ArgumentNullException.ThrowIfNull(l);
        return new LineaAlbaranDto(l.LineaPedidoId, l.ProductoId, l.Descripcion, l.Cantidad, l.Lotes)
        {
            Id = l.Id,
            PedidoId = l.PedidoId,
            ReferenciaProveedor = l.ReferenciaProveedor,
            Unidad = l.Unidad,
            FactorUnidad = l.FactorUnidad,
            PrecioUnitario = l.PrecioUnitario,
            PrecioSinConceptos = l.PrecioSinConceptos,
            Descuento = l.Descuento,
            Descuento2 = l.Descuento2,
            Importe = l.Importe,
            CosteUnitario = Redondeo.PrecioLinea(l.CosteUnitario),
            CodigoIva = l.CodigoIva,
            SinPrecio = l.SinValorar,
            CantidadFacturada = l.CantidadFacturada,
            PendienteFacturar = l.PendienteFacturar,
            CantidadDevuelta = l.CantidadDevuelta,
            AlmacenId = l.AlmacenId,
            AlmacenNombre = l.AlmacenNombre,
            PaisOrigen = l.PaisOrigen,
            Conceptos = l.Conceptos,
        };
    }
}

/// <summary>Un pedido del que un albarán trae mercancía.</summary>
public sealed record PedidoDeAlbaranDto(Guid Id, string NumeroCompleto);

/// <summary>Una devolución al proveedor de mercancía de un albarán.</summary>
public sealed record DevolucionDeAlbaranDto(Guid Id, string NumeroCompleto, EstadoDevolucionCompra? Estado);

/// <summary>Un albarán de compra. Los importes van en su moneda.</summary>
/// <param name="PedidoId">El pedido del que trae mercancía, si es uno solo.</param>
/// <param name="Avisos">Al recibirlo: lo que no ha podido entrar en el almacén, y por qué.</param>
public sealed record AlbaranDto(Guid Id, Guid? PedidoId, int Numero, string NumeroCompleto, DateOnly Fecha, string? Referencia,
    Guid? AlmacenId, string? AlmacenNombre, string? Incoterm, Guid? TransportistaId, string? TransportistaNombre, PortesCompra Portes,
    string? Matricula, string? Conductor, DateOnly? FechaSalida, DateOnly? FechaLlegada,
    Guid? CentroCosteId, string? Observaciones, IReadOnlyList<LineaAlbaranDto> Lineas, IReadOnlyList<string>? Avisos = null)
{
    public EstadoAlbaranCompra Estado { get; init; } = EstadoAlbaranCompra.PendienteFacturar;

    public string? Serie { get; init; }

    public Guid? ProveedorId { get; init; }

    public string ProveedorTexto { get; init; } = string.Empty;

    /// <summary>NIF y domicilio del proveedor al recibir la mercancía.</summary>
    public string? ProveedorNif { get; init; }

    public string? ProveedorDomicilio { get; init; }

    /// <summary>Los pedidos de los que trae mercancía. Con su número solo al consultar uno.</summary>
    public IReadOnlyList<PedidoDeAlbaranDto> Pedidos { get; init; } = [];

    /// <summary>Null = como diga la ficha del proveedor.</summary>
    public Guid? FormaPagoId { get; init; }

    public string? FormaPagoNombre { get; init; }

    /// <summary>Cómo se le paga si el albarán no lo dice. Solo al consultar uno.</summary>
    public string? FormaPagoProveedor { get; init; }

    /// <summary>Si la empresa guarda los precios recibidos como los del proveedor cuando no se dice otra cosa. Solo al consultar uno.</summary>
    public bool ActualizarPrecios { get; init; }

    public int? Bultos { get; init; }

    public decimal? PesoKg { get; init; }

    /// <summary>Cómo viaja, si viene de otro país. Null = no se indica.</summary>
    public TransporteInternacional? Internacional { get; init; }

    public string? NotasInternas { get; init; }

    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>Las unidades de su moneda que se dan por un euro.</summary>
    public decimal Cambio { get; init; } = 1m;

    /// <summary>Se ha acordado ese cambio con el proveedor.</summary>
    public bool CambioPactado { get; init; }

    /// <summary>Todos los del albarán, en el orden en que se aplican. Los de sus pedidos se facturan con ellos.</summary>
    public IReadOnlyList<ConceptoPedidoDto> Conceptos { get; init; } = [];

    /// <summary>Lo que suman las líneas, sin los conceptos adicionales que van aparte.</summary>
    public decimal NetoLineas { get; init; }

    /// <summary>Lo que suma sin IVA.</summary>
    public decimal Total { get; init; }

    public decimal TotalEnEuros { get; init; }

    /// <summary>Lo que cada factura de compra suma o resta al coste previsto de sus líneas.</summary>
    public IReadOnlyList<AjusteDeCoste> AjustesDeCoste { get; init; } = [];

    /// <summary>Las facturas de compra que lo llevan.</summary>
    public IReadOnlyList<Guid> GastoIds { get; init; } = [];

    /// <summary>Queda algo por facturar y no está anulado ni cerrado.</summary>
    public bool PuedeCambiarse { get; init; }

    public bool PuedeAnularse { get; init; }

    /// <summary>Está en alguna factura: ni la mercancía, ni su fecha ni su moneda cambian ya.</summary>
    public bool ConFactura { get; init; }

    /// <summary>Lo que se ha devuelto de él al proveedor. Solo al consultar uno.</summary>
    public IReadOnlyList<DevolucionDeAlbaranDto> Devoluciones { get; init; } = [];

    /// <summary>La devolución cuya mercancía repone. Null si no es una reposición.</summary>
    public DevolucionDeAlbaranDto? Repone { get; init; }

    /// <summary>Por qué se anuló o se cerró sin factura, y cuándo.</summary>
    public string? MotivoCierre { get; init; }

    public DateTimeOffset? CerradoEn { get; init; }

    public DateTimeOffset CreadoEn { get; init; }

    /// <summary>Con su IVA y su recargo. Solo al consultar uno.</summary>
    public TotalesPedidoDto? Totales { get; init; }

    public static AlbaranDto Desde(AlbaranCompra a)
    {
        ArgumentNullException.ThrowIfNull(a);
        var pedidos = a.PedidoIds;
        return new AlbaranDto(a.Id, pedidos.Count == 1 ? pedidos[0] : null, a.Numero, a.NumeroCompleto, a.Fecha, a.Referencia, a.AlmacenId, a.AlmacenNombre, a.Incoterm, a.TransportistaId, a.TransportistaNombre, a.Portes,
            a.Matricula, a.Conductor, a.FechaSalida, a.FechaLlegada, a.CentroCosteId, a.Observaciones,
            a.Lineas.Select(l => LineaAlbaranDto.De(l) with { CosteEntrada = a.CosteDeEntrada(l) is { } coste ? Redondeo.PrecioLinea(coste) : null }).ToList())
        {
            Estado = a.Estado,
            Serie = a.Serie,
            ProveedorId = a.ProveedorId,
            ProveedorTexto = a.ProveedorTexto,
            ProveedorNif = a.ProveedorNif,
            ProveedorDomicilio = a.ProveedorDomicilio,
            Pedidos = pedidos.Select(p => new PedidoDeAlbaranDto(p, string.Empty)).ToList(),
            FormaPagoId = a.FormaPagoId,
            FormaPagoNombre = a.FormaPagoNombre,
            Bultos = a.Bultos,
            PesoKg = a.PesoKg,
            Internacional = a.Internacional,
            NotasInternas = a.NotasInternas,
            Divisa = a.Divisa,
            Cambio = a.Moneda.PorEuro,
            CambioPactado = a.CambioPactado,
            Conceptos = ConceptoPedidoDto.De(a),
            NetoLineas = a.NetoLineas,
            Total = a.Total,
            TotalEnEuros = a.Moneda.AEuros(a.Total),
            AjustesDeCoste = a.AjustesDeCoste,
            GastoIds = a.GastoIds,
            PuedeCambiarse = !a.PuedeCambiarse().EsFallo,
            PuedeAnularse = !a.PuedeAnularse().EsFallo,
            ConFactura = a.Facturaciones.Count > 0,
            Repone = a is { DevolucionId: { } devolucion, DevolucionNumero: { } suNumero } ? new DevolucionDeAlbaranDto(devolucion, suNumero, null) : null,
            MotivoCierre = a.MotivoCierre,
            CerradoEn = a.CerradoEn,
            CreadoEn = a.CreadoEn,
        };
    }
}

/// <summary>Un albarán de compra en la lista.</summary>
/// <param name="Referencia">El número del albarán del proveedor.</param>
/// <param name="SinPrecio">Cuántas líneas tiene sin precio.</param>
/// <param name="Base">Lo que suma, sin IVA y en euros.</param>
/// <param name="PorFacturar">Lo que falta por facturar, sin IVA y en euros.</param>
/// <param name="BaseDivisa">Lo que suma en su moneda, si no es el euro.</param>
public sealed record AlbaranCompraResumen(Guid Id, string NumeroCompleto, DateOnly Fecha, string? Referencia, Guid? ProveedorId, string ProveedorNombre, EstadoAlbaranCompra Estado, IReadOnlyList<PedidoDeAlbaranDto> Pedidos,
    string? AlmacenNombre, string? TransportistaNombre, string? FormaPagoNombre, int Lineas, int SinPrecio, decimal Base, decimal PorFacturar, string Divisa, decimal? BaseDivisa)
{
    /// <param name="numeros">El número de cada pedido.</param>
    public static AlbaranCompraResumen De(AlbaranCompra a, IReadOnlyDictionary<Guid, string> numeros)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(numeros);
        return new AlbaranCompraResumen(a.Id, a.NumeroCompleto, a.Fecha, a.Referencia, a.ProveedorId, a.ProveedorTexto, a.Estado,
            a.PedidoIds.Select(p => new PedidoDeAlbaranDto(p, numeros.GetValueOrDefault(p, string.Empty))).ToList(), a.AlmacenNombre, a.TransportistaNombre, a.FormaPagoNombre, a.Lineas.Count, a.Lineas.Count(l => l.SinValorar),
            a.Moneda.AEuros(a.Total), PendienteEnEuros(a), a.Divisa, a.Moneda.EsEuro ? null : a.Total);
    }

    /// <summary>Lo que falta por facturar de un albarán, sin IVA. Nada, si está anulado o cerrado sin factura.</summary>
    internal static decimal PendienteEnEuros(AlbaranCompra a) =>
        a.Estado is EstadoAlbaranCompra.Anulado or EstadoAlbaranCompra.SinFactura or EstadoAlbaranCompra.Facturado or EstadoAlbaranCompra.Devuelto ? 0m : a.Moneda.AEuros(Redondeo.Dos(a.Lineas.Sum(l => l.ImporteDe(l.PendienteFacturar)) + ConceptosPendientes(a)));

    private static decimal ConceptosPendientes(AlbaranCompra a) => a.ConceptosAparte.Where(c => !a.ConceptoFacturado(a.Conceptos[c.Orden - 1].Id)).Sum(c => c.Importe);
}

/// <summary>Los albaranes de compra que se buscan, los últimos primero.</summary>
/// <param name="HayMas">Hay más de los que se enseñan: conviene acotar la búsqueda.</param>
public sealed record ListaAlbaranesCompra(IReadOnlyList<AlbaranCompraResumen> Albaranes, bool HayMas);

/// <summary>Qué albaranes de compra se buscan.</summary>
/// <param name="PorFacturar">Solo los que tienen algo por facturar.</param>
/// <param name="Texto">En el número, el número del proveedor, el proveedor, los artículos y los lotes.</param>
public sealed record FiltroAlbaranesCompra(DateOnly? Desde = null, DateOnly? Hasta = null, Guid? ProveedorId = null, EstadoAlbaranCompra? Estado = null, bool PorFacturar = false, Guid? AlmacenId = null, string? Texto = null)
{
    public const int Maximo = 1000;
}

public interface IRepositorioAlbaranes
{
    void Agregar(AlbaranCompra albaran);

    /// <summary>Con seguimiento. Null si no existe o es de otra empresa.</summary>
    Task<AlbaranCompra?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>Con seguimiento: los de esos pedidos que no están anulados, el más antiguo primero.</summary>
    Task<IReadOnlyList<AlbaranCompra>> DePedidosAsync(Guid empresaId, IReadOnlyCollection<Guid> pedidoIds, CancellationToken ct = default);

    /// <summary>Con seguimiento: a los que pertenecen esas líneas o esos conceptos adicionales.</summary>
    Task<IReadOnlyList<AlbaranCompra>> DeLineasAsync(Guid empresaId, IReadOnlyCollection<Guid> lineaIds, IReadOnlyCollection<Guid> conceptoIds, CancellationToken ct = default);

    /// <summary>Con seguimiento: los que facturó ese gasto.</summary>
    /// <summary>Los que tienen mercancía que se puede devolver, sin seguimiento. Primero los últimos.</summary>
    Task<IReadOnlyList<AlbaranCompra>> PorDevolverAsync(Guid empresaId, FiltroPorDevolver filtro, CancellationToken ct = default);

    Task<IReadOnlyList<AlbaranCompra>> ListarPorGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default);

    /// <summary>Con seguimiento: esos albaranes, los de esos pedidos y los que tienen algún ajuste de coste de esa factura. Sin los anulados.</summary>
    Task<IReadOnlyList<AlbaranCompra>> ParaCosteAsync(Guid empresaId, Guid gastoId, IReadOnlyCollection<Guid> albaranIds, IReadOnlyCollection<Guid> pedidoIds, CancellationToken ct = default);

    /// <summary>Lo recibido de un pedido: cada albarán, solo con sus líneas de ese pedido. Con los anulados.</summary>
    Task<IReadOnlyList<AlbaranDto>> ListarPorPedidoAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default);

    /// <summary>Los que tienen algo por facturar, de un proveedor si se indica, el más antiguo primero.</summary>
    Task<IReadOnlyList<AlbaranCompra>> PendientesAsync(Guid empresaId, Guid? proveedorId, CancellationToken ct = default);

    Task<ListaAlbaranesCompra> BuscarAsync(Guid empresaId, FiltroAlbaranesCompra filtro, CancellationToken ct = default);

    /// <summary>El número de otro albarán del proveedor, sin anular, con el mismo número suyo. Null si no lo hay.</summary>
    Task<string?> OtroConReferenciaAsync(Guid empresaId, Guid proveedorId, string referencia, Guid salvo, CancellationToken ct = default);

    /// <summary>El número que le toca al siguiente de la serie. Queda reservado hasta que se guarda, y si no se guarda lo lleva otro.</summary>
    Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default);
}

/// <summary>Una línea de un albarán de compra: de un pedido, si dice de cuál de sus líneas, o recibida sin pedido.</summary>
/// <param name="ProductoId">En una línea de un pedido es el suyo, igual que la unidad.</param>
/// <param name="PrecioUnitario">Antes de los descuentos y en la moneda del albarán. Null = el que tenía, el del pedido o, sin pedido, el del proveedor para esa cantidad ese día. Cero = sin cargo.</param>
/// <param name="Descuento">En %. Null = como el precio.</param>
public sealed record LineaAlbaranCompraComando(decimal Cantidad, Guid? ProductoId = null, string? Descripcion = null, decimal? PrecioUnitario = null, string? Unidad = null, decimal? Descuento = null, decimal? Descuento2 = null,
    string? ReferenciaProveedor = null, string? CodigoIva = null)
{
    /// <summary>La que ya está en el albarán. Null = se añade.</summary>
    public Guid? Id { get; init; }

    /// <summary>La del pedido que se recibe. Null = sin pedido; si ya estaba en el albarán, la que tenía.</summary>
    public Guid? LineaPedidoId { get; init; }

    /// <summary>Aún no se sabe el precio: se indicará después.</summary>
    public bool SinPrecio { get; init; }

    /// <summary>En el que entra. Null = el del albarán, el de la línea del pedido o el del pedido.</summary>
    public Guid? AlmacenId { get; init; }

    /// <summary>Los lotes o los números de serie. Null = los que tenía.</summary>
    public IReadOnlyList<LoteRecibidoComando>? Lotes { get; init; }

    /// <summary>De qué país es la mercancía (ISO 3166). Null = el que tenía; vacío, el que diga la ficha del artículo.</summary>
    public string? PaisOrigen { get; init; }
}

/// <summary>
/// Un albarán de compra nuevo. Lo que se deja sin decir (null) lo ponen sus pedidos o, si no viene de ninguno, la ficha del proveedor; una cadena vacía o un
/// identificador vacío lo dejan sin ello.
/// </summary>
/// <param name="ProveedorId">Null = el de sus pedidos.</param>
/// <param name="Referencia">El número del albarán del proveedor.</param>
public sealed record CrearAlbaranCompraComando(IReadOnlyList<LineaAlbaranCompraComando>? Lineas, Guid? ProveedorId = null, DateOnly? Fecha = null, string? Referencia = null, Guid? AlmacenId = null, string? Incoterm = null,
    Guid? TransportistaId = null, PortesCompra Portes = PortesCompra.NoAplica, string? Matricula = null, string? Conductor = null, DateOnly? FechaSalida = null, DateOnly? FechaLlegada = null,
    Guid? CentroCosteId = null, string? Observaciones = null)
{
    /// <summary>De quién es, si no tiene ficha ni viene de un pedido.</summary>
    public string? ProveedorTexto { get; init; }

    /// <summary>El prefijo de la serie con la que se numera. Null = la del proveedor, la del centro o la general de la empresa.</summary>
    public string? Serie { get; init; }

    public Guid? FormaPagoId { get; init; }

    public int? Bultos { get; init; }

    public decimal? PesoKg { get; init; }

    /// <summary>Cómo viaja, si viene de otro país.</summary>
    public TransporteInternacional? Internacional { get; init; }

    public string? NotasInternas { get; init; }

    /// <summary>Null = la de sus pedidos o la del proveedor.</summary>
    public string? Divisa { get; init; }

    /// <summary>Las unidades que se dan por un euro. Null = el de sus pedidos o el del día.</summary>
    public decimal? Cambio { get; init; }

    /// <summary>Null = ninguno si viene de un pedido, que ya lleva los suyos; si no, los que la empresa añade siempre a ese proveedor.</summary>
    public IReadOnlyList<ConceptoCompraComando>? Conceptos { get; init; }

    /// <summary>Si los precios que no son los del proveedor pasan a serlo. Null = lo que tenga puesto la empresa en sus ajustes.</summary>
    public bool? ActualizarPrecios { get; init; }
}

/// <summary>Cómo ha de quedar un albarán de compra. La cabecera va entera: lo que falta se quita.</summary>
/// <param name="Lineas">Null = las que tiene.</param>
/// <param name="Fecha">Null = la que tiene.</param>
public sealed record ModificarAlbaranCompraComando(IReadOnlyList<LineaAlbaranCompraComando>? Lineas = null, DateOnly? Fecha = null, string? Referencia = null, Guid? AlmacenId = null, string? Incoterm = null,
    Guid? TransportistaId = null, PortesCompra Portes = PortesCompra.NoAplica, string? Matricula = null, string? Conductor = null, DateOnly? FechaSalida = null, DateOnly? FechaLlegada = null,
    Guid? CentroCosteId = null, string? Observaciones = null)
{
    public Guid? FormaPagoId { get; init; }

    public int? Bultos { get; init; }

    public decimal? PesoKg { get; init; }

    /// <summary>Cómo viaja, si viene de otro país. Null = se quita.</summary>
    public TransporteInternacional? Internacional { get; init; }

    public string? NotasInternas { get; init; }

    /// <summary>Null = la que tiene.</summary>
    public string? Divisa { get; init; }

    /// <summary>Las unidades que se dan por un euro. Null = el que tiene; cero, el del día.</summary>
    public decimal? Cambio { get; init; }

    /// <summary>Null = los que tiene, sin los de las líneas que se quitan.</summary>
    public IReadOnlyList<ConceptoCompraComando>? Conceptos { get; init; }

    public bool? ActualizarPrecios { get; init; }
}

/// <summary>Por qué se anula un albarán o se cierra sin factura.</summary>
public sealed record MotivoAlbaranCompraComando(string? Motivo);
