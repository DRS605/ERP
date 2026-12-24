using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Una línea de un pedido de venta con cantidad pendiente de servir.</summary>
/// <param name="FechaEntrega">Null = sin fecha acordada.</param>
/// <param name="Codigo">El del artículo. Null si la línea no lleva artículo.</param>
/// <param name="Disponible">Existencias que le corresponden de lo pendiente, después de lo que cubre a los pedidos anteriores. Null = no lleva control de existencias.</param>
/// <param name="Importe">Lo pendiente, sin IVA y en euros.</param>
/// <param name="Kilos">Los netos de lo pendiente. Null = la ficha no dice lo que pesa.</param>
public sealed record LineaPorServir(Guid PedidoId, string Pedido, DateOnly Fecha, DateOnly? FechaEntrega, bool Urgente, string? Referencia, Guid ClienteId, string Cliente, Guid PagadorId, string? Destino,
    Guid? ComercialId, string? Comercial, Guid? AlmacenId, string? Almacen, string? Transportista, Guid LineaId, Guid? ProductoId, string? Codigo, string Descripcion, string? Unidad,
    Guid? FamiliaId, string? Familia, decimal Pedida, decimal Servida, decimal Pendiente, decimal? Disponible, decimal Importe, decimal? Kilos)
{
    /// <summary>Lo que no cubren las existencias.</summary>
    public decimal Falta => Disponible is { } hay ? Math.Max(0m, Pendiente - hay) : 0m;
}

/// <summary>
/// La cartera de pedidos: las líneas pendientes de servir de los pedidos confirmados y las existencias que cubren cada una. Se asignan por el mismo orden que al
/// entregar en bloque: primero los urgentes y después por fecha de entrega.
/// </summary>
public sealed class CarteraDePedidos
{
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IStockParaEntregar _stock;
    private readonly IConsultaProductos _productos;

    public CarteraDePedidos(IRepositorioPedidosVenta pedidos, IStockParaEntregar stock, IConsultaProductos productos)
    {
        _pedidos = pedidos;
        _stock = stock;
        _productos = productos;
    }

    public async Task<IReadOnlyList<LineaPorServir>> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var pedidos = PrepararEntregas.PorOrdenDeEntrega((await _pedidos.ListarAbiertosAsync(empresaId, null, PapelCliente.Recibe, ct).ConfigureAwait(false)).Where(p => p.Lineas.Any(l => l.PendienteServir > 0m)));
        var articulos = PrepararEntregas.ArticulosPendientes(pedidos);
        var fichas = await _productos.ObtenerVariosAsync(articulos, ct).ConfigureAwait(false);
        var stock = await _stock.ObtenerAsync(empresaId, articulos, DecidirPedidoVenta.OrigenReserva, ct).ConfigureAwait(false);
        var reparto = new RepartoDeStock(stock, id => fichas.TryGetValue(id, out var a) && (a.Tipo == TipoProducto.Servicio || a.Clase == ClaseArticulo.Servicio));
        return pedidos.SelectMany(p => reparto.Repartir(p, p.AlmacenId, QueSeEntrega.LoQueHay).Lineas.Select(l => De(p, l, l.Linea.ProductoId is { } id ? fichas.GetValueOrDefault(id) : null))).ToList();
    }

    private static LineaPorServir De(PedidoVenta p, LineaRepartida l, ProductoDto? ficha) => new(p.Id, p.NumeroCompleto, p.Fecha, p.FechaEntrega, p.Urgente, p.Referencia, p.ClienteId, p.ClienteNombre, p.PagadorId,
        p.DireccionEnvio, p.ComercialId, p.ComercialNombre, p.AlmacenId, p.AlmacenNombre, p.TransportistaNombre, l.Linea.Id, l.Linea.ProductoId, ficha?.Referencia, l.Linea.Descripcion, ficha?.Unidad,
        ficha?.FamiliaId, ficha?.Familia, l.Linea.CantidadEnPie, l.Linea.CantidadServida, l.Linea.PendienteServir, l.Hay, p.Moneda.AEuros(l.Linea.BaseDe(l.Linea.PendienteServir)),
        l.Linea.Medidas?.Kilos(l.Linea.PendienteServir));
}
