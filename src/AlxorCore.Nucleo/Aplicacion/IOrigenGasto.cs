namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto para los documentos que generan gastos (p. ej. el pedido de compra al facturarlo). Si el gasto
/// se anula, el documento de origen debe deshacer lo que facturó con él para poder facturarlo de nuevo.
/// Lo implementa cada módulo de origen; Gastos llama a todos al anular.
/// </summary>
public interface IOrigenGasto
{
    /// <summary>El gasto se anuló: el documento que lo generó vuelve a tener pendiente lo que facturó. Sin origen, no hace nada.</summary>
    Task LiberarGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default);

    /// <summary>El gasto, que estaba pendiente de aprobación, se ha aprobado: ya cuenta en el coste de lo que facturó.</summary>
    Task ConfirmarGastoAsync(Guid empresaId, Guid gastoId, CancellationToken ct = default) => Task.CompletedTask;
}
