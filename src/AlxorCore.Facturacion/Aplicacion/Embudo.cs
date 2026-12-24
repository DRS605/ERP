namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Agregados de las etapas previas del embudo comercial en un periodo: presupuestos, pedidos y albaranes.
/// (La etapa de facturas la añade Informes desde <c>IConsultaFacturas</c>, para no duplicar la regla de
/// «qué cuenta como venta».) Los importes son base imponible, en euros.
/// </summary>
public sealed record EmbudoPreviasDto(
    int Presupuestos, decimal ImportePresupuestos,
    int Pedidos, decimal ImportePedidos,
    int Albaranes, decimal ImporteAlbaranes = 0m);

/// <summary>Puerto de lectura de las etapas previas del embudo comercial (presupuesto → pedido → albarán).</summary>
public interface IConsultaEmbudoVentas
{
    Task<EmbudoPreviasDto> ObtenerAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default);
}
