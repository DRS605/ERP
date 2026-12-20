namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Consulta el <b>riesgo</b> de un tercero. Lo implementa Tesorería (que conoce los saldos) y lo consumen
/// Facturación y Gastos para compararlo con el límite del tercero al confirmar, emitir o registrar.
/// </summary>
public interface IConsultaRiesgo
{
    /// <summary>Suma pendiente de cobro de las facturas del cliente y de su cartera inicial (sin el documento en curso).</summary>
    Task<decimal> RiesgoVivoClienteAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default);

    /// <summary>Suma pendiente de pago de los gastos del proveedor (sin el documento en curso).</summary>
    Task<decimal> RiesgoVivoProveedorAsync(Guid empresaId, Guid proveedorId, CancellationToken ct = default);

    /// <summary>
    /// Riesgo del cliente que se compara con su límite: lo pendiente de cobro (facturas y cartera inicial)
    /// y, según decida la empresa, lo servido sin facturar y lo pedido sin servir, todo con IVA. Sin el
    /// pedido <paramref name="excluirPedidoId"/>, que es el que se está confirmando o facturando.
    /// </summary>
    Task<decimal> RiesgoClienteAsync(Guid empresaId, Guid clienteId, Guid? excluirPedidoId = null, CancellationToken ct = default) =>
        RiesgoVivoClienteAsync(empresaId, clienteId, ct);
}
