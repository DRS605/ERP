using AlxorCore.Compras.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;

namespace AlxorCore.Compras.Infraestructura;

/// <summary>
/// Implementación de <see cref="IOrigenGasto"/> para el pedido de compra: si se anula el gasto con el que
/// se facturó, lo que facturó vuelve a estar pendiente de facturar en el pedido.
/// </summary>
internal sealed class OrigenGastoCompras : IOrigenGasto
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly IUnidadDeTrabajoCompras _unidad;

    public OrigenGastoCompras(IRepositorioPedidos pedidos, IUnidadDeTrabajoCompras unidad)
    {
        _pedidos = pedidos;
        _unidad = unidad;
    }

    public async Task LiberarGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default)
    {
        var pedidos = await _pedidos.ListarPorGastoAsync(gastoId, ct).ConfigureAwait(false);
        var liberados = pedidos.Where(p => p.EmpresaId == empresaId).Count(p => p.LiberarGasto(gastoId));
        if (liberados > 0)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
    }
}
