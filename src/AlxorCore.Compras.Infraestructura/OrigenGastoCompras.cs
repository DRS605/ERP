using AlxorCore.Compras.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;

namespace AlxorCore.Compras.Infraestructura;

/// <summary>
/// Implementación de <see cref="IOrigenGasto"/> para las compras: si se anula el gasto con el que se facturaron, lo que
/// facturó vuelve a estar pendiente en el pedido y en los albaranes con los que entró. Si estaba pendiente y se aprueba, desde entonces cuenta en el coste de la mercancía.
/// </summary>
internal sealed class OrigenGastoCompras : IOrigenGasto
{
    private readonly LiberarGastoDeCompras _liberar;
    private readonly CosteDeAlbaranes _coste;

    public OrigenGastoCompras(LiberarGastoDeCompras liberar, CosteDeAlbaranes coste) => (_liberar, _coste) = (liberar, coste);

    public Task LiberarGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default) => _liberar.EjecutarAsync(empresaId, gastoId, ct);

    public Task ConfirmarGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default) => _coste.AprobadaAsync(empresaId, gastoId, ct);
}
