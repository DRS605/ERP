using AlxorCore.Compras.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;

namespace AlxorCore.Compras.Infraestructura;

/// <summary>
/// Implementación de <see cref="IOrigenGasto"/> para las compras: si se anula el gasto con el que se facturaron, lo que
/// facturó vuelve a estar pendiente en el pedido y en los albaranes con los que entró.
/// </summary>
internal sealed class OrigenGastoCompras : IOrigenGasto
{
    private readonly LiberarGastoDeCompras _liberar;

    public OrigenGastoCompras(LiberarGastoDeCompras liberar) => _liberar = liberar;

    public Task LiberarGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default) => _liberar.EjecutarAsync(empresaId, gastoId, ct);
}
