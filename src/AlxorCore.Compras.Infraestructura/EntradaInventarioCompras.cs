using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Inventario.Aplicacion;

namespace AlxorCore.Compras.Infraestructura;

/// <summary>
/// Adaptador de <see cref="IEntradaInventarioCompras"/> sobre el módulo Inventario: al recibir un
/// albarán, registra la entrada de la mercancía en el almacén indicado (o, si no lo hay, en el almacén
/// por defecto de la empresa para los artículos con control de stock), resolviendo la ubicación por
/// defecto por proveedor+almacén (o, si no hay, la general del almacén).
///
/// La cantidad recibida llega en la <b>unidad del pedido</b> (p. ej. cajas); aquí se convierte a
/// <b>unidades base</b> con el factor que quedó fijado en la línea del pedido, porque el stock
/// siempre se lleva en la unidad base del artículo.
/// </summary>
internal sealed class EntradaInventarioCompras : IEntradaInventarioCompras
{
    private readonly MovimientosInventario _movimientos;
    private readonly UbicacionesPorDefecto _ubicaciones;
    private readonly AlmacenPorDefecto _almacenPorDefecto;
    private readonly IConsultaProductos _productos;

    public EntradaInventarioCompras(MovimientosInventario movimientos, UbicacionesPorDefecto ubicaciones, AlmacenPorDefecto almacenPorDefecto, IConsultaProductos productos)
    {
        _movimientos = movimientos;
        _ubicaciones = ubicaciones;
        _almacenPorDefecto = almacenPorDefecto;
        _productos = productos;
    }

    public async Task<bool> RegistrarEntradaAsync(Guid empresaId, Guid productoId, Guid? almacenIndicado, Guid? proveedorId,
        decimal cantidad, decimal factorUnidad, string? referencia, DateOnly fecha, string? lote, decimal costeUnitarioCompra, CancellationToken ct = default)
    {
        var producto = await _productos.ObtenerAsync(productoId, ct).ConfigureAwait(false);
        if (almacenIndicado is null && producto is not { ControlarStock: true })
        {
            return false;
        }

        var almacenId = almacenIndicado ?? await _almacenPorDefecto.ResolverAsync(empresaId, ct).ConfigureAwait(false);
        var cantidadBase = Math.Round(cantidad * factorUnidad, 3, MidpointRounding.AwayFromZero);
        // El precio del pedido es por su unidad; el coste por unidad base = precio / factor.
        var costeBase = Math.Round(costeUnitarioCompra / factorUnidad, 4, MidpointRounding.AwayFromZero);

        var ubicacionId = await _ubicaciones.ResolverAsync(empresaId, productoId, almacenId, proveedorId, ct).ConfigureAwait(false);
        var entrada = await _movimientos.EntradaAsync(empresaId,
            new MovimientoComando(productoId, almacenId, cantidadBase, ubicacionId, fecha, "Recepción de compra", referencia, string.IsNullOrWhiteSpace(lote) ? null : lote.Trim(), costeBase), ct)
            .ConfigureAwait(false);
        return entrada.EsCorrecto;
    }
}
