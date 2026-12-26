using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Compras.Infraestructura;

/// <summary>
/// Adaptador de <see cref="ISalidaInventarioCompras"/> sobre el módulo Inventario. Las cantidades y los costes de las líneas van en la unidad de la compra: aquí se pasan a las del stock.
/// </summary>
internal sealed class SalidaInventarioCompras : ISalidaInventarioCompras
{
    private const string Motivo = "Devolución a proveedor";

    private readonly DevolucionesAProveedor _salidas;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioExistencias _existencias;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly IConsultaProductos _productos;

    public SalidaInventarioCompras(DevolucionesAProveedor salidas, IRepositorioMovimientos movimientos, IRepositorioExistencias existencias, IConsultaArticulosInventario articulos, IConsultaProductos productos) =>
        (_salidas, _movimientos, _existencias, _articulos, _productos) = (salidas, movimientos, existencias, articulos, productos);

    public async Task<Resultado> SacarAsync(DevolucionCompra devolucion, IReadOnlyDictionary<Guid, decimal?> costes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(devolucion);
        ArgumentNullException.ThrowIfNull(costes);
        var salen = new List<SalidaAProveedor>();
        foreach (var l in devolucion.Lineas)
        {
            // De lo que no viene de un albarán, solo sale lo que lleva control de stock o tiene almacén indicado, como al recibirlo.
            if (l.ProductoId is not { } producto || (l.AlbaranId is null && (l.AlmacenId ?? devolucion.AlmacenId) is null && await _productos.ObtenerAsync(producto, ct).ConfigureAwait(false) is not { ControlarStock: true }))
            {
                continue;
            }

            salen.Add(new SalidaAProveedor(l.Id, producto, EnStock(l.Cantidad, l.FactorUnidad), l.Lotes.Select(x => (x.Codigo, x.Cantidad)).ToList(), l.AlmacenId ?? devolucion.AlmacenId,
                l.AlbaranId is { } albaran ? new DocumentoOrigen(OrigenesMovimiento.AlbaranCompra, albaran) : null, Coste(l, costes), Motivo, $"Devolución {devolucion.NumeroCompleto}",
                devolucion.FechaSalida ?? devolucion.Fecha, Documento(devolucion)));
        }

        var hecho = await _salidas.SacarAsync(devolucion.EmpresaId, salen, ct).ConfigureAwait(false);
        return hecho.EsFallo ? Resultado.Fallo(hecho.Error) : Resultado.Ok();
    }

    public async Task DeshacerAsync(DevolucionCompra devolucion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(devolucion);
        await _salidas.DeshacerAsync(devolucion.EmpresaId, Documento(devolucion), ct).ConfigureAwait(false);
    }

    public async Task CorregirCostesAsync(DevolucionCompra devolucion, IReadOnlyDictionary<Guid, decimal?> costes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(devolucion);
        ArgumentNullException.ThrowIfNull(costes);
        await _salidas.CorregirCostesAsync(devolucion.EmpresaId, Documento(devolucion), devolucion.Lineas.Where(l => costes.ContainsKey(l.Id)).ToDictionary(l => l.Id, l => Coste(l, costes)), ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyDictionary<(Guid AlbaranId, Guid ProductoId), ExistenciasPorDevolver>> ExistenciasAsync(Guid empresaId, IReadOnlyCollection<(Guid AlbaranId, Guid ProductoId)> recibido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(recibido);
        var hay = new Dictionary<(Guid, Guid), ExistenciasPorDevolver>();
        var productos = recibido.Select(r => r.ProductoId).Distinct().ToList();
        var articulos = await _articulos.PorIdsAsync(productos, ct).ConfigureAwait(false);
        var existencias = productos.ToDictionary(p => p, _ => (IReadOnlyList<Inventario.Dominio.Existencia>)[]);
        foreach (var producto in productos)
        {
            existencias[producto] = await _existencias.CargarPorProductoAsync(empresaId, producto, null, ct).ConfigureAwait(false);
        }

        foreach (var suyos in recibido.GroupBy(r => r.AlbaranId))
        {
            var entro = await _movimientos.VigentesDelDocumentoAsync(empresaId, new DocumentoOrigen(OrigenesMovimiento.AlbaranCompra, suyos.Key), ct).ConfigureAwait(false);
            foreach (var (albaran, producto) in suyos.Distinct())
            {
                var almacenes = entro.Where(m => m.ProductoId == producto && m.Cantidad > 0m).Select(m => m.AlmacenId).ToHashSet();
                if (almacenes.Count == 0)
                {
                    continue;
                }

                var suyas = existencias[producto].Where(e => almacenes.Contains(e.AlmacenId) && e.Cantidad > 0m).ToList();
                hay[(albaran, producto)] = new ExistenciasPorDevolver(suyas.Sum(e => e.Cantidad), articulos.GetValueOrDefault(producto)?.Unidad,
                    suyas.Where(e => e.Lote is not null).GroupBy(e => e.Lote!, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Sum(e => e.Cantidad), StringComparer.Ordinal));
            }
        }

        return hay;
    }

    private static DocumentoOrigen Documento(DevolucionCompra devolucion) => new(OrigenesMovimiento.DevolucionCompra, devolucion.Id);

    private static decimal? Coste(LineaDevolucionCompra linea, IReadOnlyDictionary<Guid, decimal?> costes) =>
        costes.GetValueOrDefault(linea.Id) is { } coste ? Math.Round(coste / linea.FactorUnidad, 4, MidpointRounding.AwayFromZero) : null;

    private static decimal EnStock(decimal cantidad, decimal factor) => Math.Round(cantidad * factor, 3, MidpointRounding.AwayFromZero);
}
