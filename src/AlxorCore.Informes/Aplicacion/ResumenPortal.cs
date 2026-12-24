using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Una factura del cliente en el portal, con lo pendiente de cobro y si ya ha vencido sin pagarse.</summary>
/// <param name="Total">En euros, como lo pendiente.</param>
/// <param name="Pendiente">En negativo, lo que tiene a su favor.</param>
/// <param name="TotalDivisa">El total en la moneda de la factura. Null si es el euro.</param>
/// <param name="PendienteDivisa">Lo pendiente en la moneda de la factura.</param>
public sealed record FacturaPortalDto(
    Guid Id, string NumeroCompleto, DateOnly FechaEmision, DateOnly FechaVencimiento,
    decimal Total, decimal Pendiente, string Estado, bool Vencida, string Divisa = DivisasConocidas.Euro, decimal? TotalDivisa = null, decimal? PendienteDivisa = null);

/// <summary>
/// Resumen del portal de un cliente: su estado de cuenta (facturas con lo pendiente y el total pendiente)
/// y sus documentos (pedidos, presupuestos, albaranes).
/// </summary>
public sealed record ResumenPortalDto(
    decimal TotalFacturado, decimal TotalPendiente,
    IReadOnlyList<FacturaPortalDto> Facturas,
    IReadOnlyList<DocumentoClienteDto> Pedidos,
    IReadOnlyList<DocumentoClienteDto> Presupuestos,
    IReadOnlyList<DocumentoClienteDto> Albaranes);

/// <summary>
/// Compone el resumen del portal: cruza las facturas del cliente con lo liquidado en Tesorería para el
/// pendiente de cobro, y añade sus pedidos, presupuestos y albaranes. Las facturas anuladas o rectificadas
/// no cuentan como deuda (pendiente 0).
/// </summary>
public sealed class GenerarResumenPortal
{
    private readonly IConsultaDocumentosCliente _documentos;
    private readonly IConsultaTesoreria _tesoreria;
    private readonly IReloj _reloj;

    public GenerarResumenPortal(IConsultaDocumentosCliente documentos, IConsultaTesoreria tesoreria, IReloj reloj)
    {
        _documentos = documentos;
        _tesoreria = tesoreria;
        _reloj = reloj;
    }

    public async Task<ResumenPortalDto> EjecutarAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default)
    {
        var facturas = await _documentos.FacturasAsync(empresaId, clienteId, ct).ConfigureAwait(false);
        var pedidos = await _documentos.PedidosAsync(empresaId, clienteId, ct).ConfigureAwait(false);
        var presupuestos = await _documentos.PresupuestosAsync(empresaId, clienteId, ct).ConfigureAwait(false);
        var albaranes = await _documentos.AlbaranesAsync(empresaId, clienteId, ct).ConfigureAwait(false);

        var liquidado = facturas.Count > 0
            ? await _tesoreria.LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria.Factura, facturas.Select(f => f.Id).ToList(), ct).ConfigureAwait(false)
            : new Dictionary<Guid, decimal>();
        var enDivisa = facturas.Where(f => f.TotalDivisa is not null).Select(f => f.Id).ToList();
        var liquidadoDivisa = await _tesoreria.LiquidadoDivisaPorDocumentosAsync(TipoDocumentoTesoreria.Factura, enDivisa, ct).ConfigureAwait(false);

        var lineas = facturas.Select(f =>
        {
            var cuenta = EstadosVenta.Cuenta(f.Estado);
            var pendienteDivisa = f.TotalDivisa is not { } total ? (decimal?)null : cuenta ? Redondeo.Dos(total - liquidadoDivisa.GetValueOrDefault(f.Id)) : 0m;
            var pendiente = !cuenta || pendienteDivisa == 0m ? 0m : Redondeo.Dos(f.Total - liquidado.GetValueOrDefault(f.Id, 0m));
            return new FacturaPortalDto(f.Id, f.NumeroCompleto, f.FechaEmision, f.FechaVencimiento, f.Total, pendiente, f.Estado, pendiente > 0m && f.FechaVencimiento < _reloj.Hoy, f.Divisa, f.TotalDivisa, pendienteDivisa);
        }).ToList();

        var totalFacturado = Redondeo.Dos(facturas.Where(f => EstadosVenta.Cuenta(f.Estado)).Sum(f => f.Total));
        var totalPendiente = Redondeo.Dos(lineas.Sum(l => l.Pendiente));

        return new ResumenPortalDto(totalFacturado, totalPendiente, lineas, pedidos, presupuestos, albaranes);
    }
}
