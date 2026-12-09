namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Un documento del cliente para el portal (resumen común a pedidos, presupuestos y albaranes).</summary>
public sealed record DocumentoClienteDto(Guid Id, string Tipo, string NumeroCompleto, DateOnly Fecha, decimal Total, string Estado);

/// <summary>Una factura del cliente para el portal (con su vencimiento, para el estado de cuenta).</summary>
public sealed record FacturaClienteDto(Guid Id, string NumeroCompleto, DateOnly FechaEmision, DateOnly FechaVencimiento, decimal Total, string Estado);

/// <summary>
/// Lectura de los documentos de un cliente para el portal self-service. Todo queda acotado por
/// <c>empresaId</c> + <c>clienteId</c>; las comprobaciones de pertenencia protegen la descarga de PDF.
/// </summary>
public interface IConsultaDocumentosCliente
{
    Task<IReadOnlyList<FacturaClienteDto>> FacturasAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default);
    Task<IReadOnlyList<DocumentoClienteDto>> PedidosAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default);
    Task<IReadOnlyList<DocumentoClienteDto>> PresupuestosAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default);
    Task<IReadOnlyList<DocumentoClienteDto>> AlbaranesAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default);

    Task<bool> FacturaEsDelClienteAsync(Guid empresaId, Guid facturaId, Guid clienteId, CancellationToken ct = default);
    Task<bool> PedidoEsDelClienteAsync(Guid empresaId, Guid pedidoId, Guid clienteId, CancellationToken ct = default);
    Task<bool> PresupuestoEsDelClienteAsync(Guid empresaId, Guid presupuestoId, Guid clienteId, CancellationToken ct = default);
    Task<bool> AlbaranEsDelClienteAsync(Guid empresaId, Guid albaranId, Guid clienteId, CancellationToken ct = default);
}
