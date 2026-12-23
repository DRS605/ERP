using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;

namespace AlxorCore.Inventario.Infraestructura;

/// <summary>Lo que hay para entregar de muchos artículos, con lo que tiene reservado cada documento.</summary>
internal sealed class ConsultaStockParaEntregar : IStockParaEntregar
{
    private readonly StockPorLotes _stock;
    private readonly IConsultaProductos _productos;
    private readonly IRepositorioAlmacenes _almacenes;

    public ConsultaStockParaEntregar(StockPorLotes stock, IConsultaProductos productos, IRepositorioAlmacenes almacenes)
    {
        _stock = stock;
        _productos = productos;
        _almacenes = almacenes;
    }

    public async Task<StockParaEntregar> ObtenerAsync(Guid empresaId, IReadOnlyCollection<Guid> productoIds, string origenTipo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productoIds);
        var fichas = await _productos.ObtenerVariosAsync(productoIds, ct).ConfigureAwait(false);
        var stock = await _stock.ObtenerVariosAsync(empresaId, fichas.Keys.ToList(), ct).ConfigureAwait(false);
        var porDefecto = await _almacenes.ObtenerPorDefectoAsync(empresaId, ct).ConfigureAwait(false);

        // Como al hacer un albarán: sale del almacén lo que lleva control de stock y lo que alguna vez ha entrado en él.
        var salen = stock.Where(s => fichas[s.Key].ControlarStock || s.Value.Huecos.Count > 0).ToList();
        var almacenes = new Dictionary<Guid, string>();
        foreach (var (id, nombre) in salen.SelectMany(s => s.Value.Almacenes))
        {
            almacenes[id] = nombre;
        }

        return new StockParaEntregar(salen.ToDictionary(s => s.Key, s => De(s.Value, origenTipo)), almacenes, porDefecto?.Id);
    }

    private static StockDeArticulo De(StockArticulo s, string origenTipo) => new(
        s.Almacenes.Keys.Select(a => (Almacen: a, Hay: s.DisponibleEn(a))).Where(x => x.Hay > 0m).ToDictionary(x => x.Almacen, x => x.Hay),
        s.Reservas.Where(r => r.OrigenId is not null && string.Equals(r.OrigenTipo, origenTipo, StringComparison.OrdinalIgnoreCase))
            .Select(r => (r.OrigenId, r.AlmacenId, Hay: r.Cantidad - s.SinCubrir.GetValueOrDefault(r.Id))).Where(r => r.Hay > 0m)
            .GroupBy(r => (r.OrigenId!.Value, r.AlmacenId)).ToDictionary(g => g.Key, g => ReglaReparto.Redondear(g.Sum(r => r.Hay))));
}
