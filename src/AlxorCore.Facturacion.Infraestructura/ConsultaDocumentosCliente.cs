using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>Implementación del puerto <see cref="IConsultaDocumentosCliente"/> para el portal de cliente.</summary>
internal sealed class ConsultaDocumentosCliente : IConsultaDocumentosCliente
{
    private readonly FacturacionDbContext _contexto;
    private readonly IConsultaClientes _clientes;
    private readonly TotalesDeVenta _totales;
    private readonly IReloj _reloj;

    /// <summary>El cliente no ve los borradores ni las versiones que se cambiaron por otra.</summary>
    private static readonly EstadoPresupuesto[] LosQueVe = [EstadoPresupuesto.Enviado, EstadoPresupuesto.Aceptado, EstadoPresupuesto.Rechazado];

    public ConsultaDocumentosCliente(FacturacionDbContext contexto, IConsultaClientes clientes, TotalesDeVenta totales, IReloj reloj)
    {
        _reloj = reloj;
        _contexto = contexto;
        _clientes = clientes;
        _totales = totales;
    }

    public async Task<IReadOnlyList<FacturaClienteDto>> FacturasAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default)
    {
        // De los tickets que se le han cambiado por una factura, ve la factura.
        var facturas = await _contexto.Facturas.AsNoTracking()
            .Where(f => f.EmpresaId == empresaId && f.ClienteId == clienteId && f.CanjeadaEnId == null)
            .OrderByDescending(f => f.FechaEmision).ThenByDescending(f => f.Numero)
            .ToListAsync(ct).ConfigureAwait(false);
        return facturas.Select(f => new FacturaClienteDto(f.Id, f.NumeroCompleto, f.FechaEmision, f.FechaVencimiento, f.Total, f.Estado.ToString(), f.Divisa, f.TotalDivisa)).ToList();
    }

    public async Task<IReadOnlyList<DocumentoClienteDto>> PedidosAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default)
    {
        var pedidos = await _contexto.PedidosVenta.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && p.ClienteId == clienteId)
            .OrderByDescending(p => p.Fecha).ThenByDescending(p => p.Numero)
            .ToListAsync(ct).ConfigureAwait(false);
        return pedidos.Select(p => new DocumentoClienteDto(p.Id, "Pedido", p.NumeroCompleto, p.Fecha, p.Total, p.Estado.ToString(), p.Divisa)).ToList();
    }

    public async Task<IReadOnlyList<DocumentoClienteDto>> PresupuestosAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default)
    {
        var presupuestos = await _contexto.Presupuestos.AsNoTracking()
            .Where(p => p.EmpresaId == empresaId && p.ClienteId == clienteId && LosQueVe.Contains(p.Estado))
            .OrderByDescending(p => p.Fecha).ThenByDescending(p => p.NumeroCompleto)
            .AsSplitQuery().ToListAsync(ct).ConfigureAwait(false);
        var hoy = _reloj.Hoy;
        return presupuestos.Select(p => new DocumentoClienteDto(p.Id, "Presupuesto", p.NumeroCompleto, p.Fecha, p.Total,
            p.Estado == EstadoPresupuesto.Enviado ? p.Caducado(hoy) ? "Caducado" : "Pendiente" : p.Estado.ToString(), p.Divisa)).ToList();
    }

    public async Task<IReadOnlyList<DocumentoClienteDto>> AlbaranesAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default)
    {
        var albaranes = await _contexto.AlbaranesVenta.AsNoTracking()
            .Where(a => a.EmpresaId == empresaId && a.ClienteId == clienteId && a.Estado != EstadoAlbaranVenta.Anulado)
            .OrderByDescending(a => a.Fecha).ThenByDescending(a => a.Numero)
            .ToListAsync(ct).ConfigureAwait(false);

        // El importe solo se enseña a quien recibe sus albaranes con precios.
        var valorados = (await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false))?.AlbaranValorado == true;
        var documentos = new List<DocumentoClienteDto>();
        foreach (var a in albaranes)
        {
            var total = valorados ? (await _totales.CalcularAsync(empresaId, AlbaranVentaDto.Desde(a), ct).ConfigureAwait(false)).Total : 0m;
            documentos.Add(new DocumentoClienteDto(a.Id, "Albarán", a.NumeroCompleto, a.Fecha, total, a.Estado switch
            {
                EstadoAlbaranVenta.Facturado => "Facturado",
                EstadoAlbaranVenta.Devuelto => "Devuelto",
                _ => "Entregado",
            }, a.Divisa));
        }

        return documentos;
    }

    public Task<bool> FacturaEsDelClienteAsync(Guid empresaId, Guid facturaId, Guid clienteId, CancellationToken ct = default) =>
        _contexto.Facturas.AsNoTracking().AnyAsync(f => f.EmpresaId == empresaId && f.Id == facturaId && f.ClienteId == clienteId, ct);

    public Task<bool> PedidoEsDelClienteAsync(Guid empresaId, Guid pedidoId, Guid clienteId, CancellationToken ct = default) =>
        _contexto.PedidosVenta.AsNoTracking().AnyAsync(p => p.EmpresaId == empresaId && p.Id == pedidoId && p.ClienteId == clienteId, ct);

    public Task<bool> PresupuestoEsDelClienteAsync(Guid empresaId, Guid presupuestoId, Guid clienteId, CancellationToken ct = default) =>
        _contexto.Presupuestos.AsNoTracking().AnyAsync(p => p.EmpresaId == empresaId && p.Id == presupuestoId && p.ClienteId == clienteId && LosQueVe.Contains(p.Estado), ct);

    public Task<bool> AlbaranEsDelClienteAsync(Guid empresaId, Guid albaranId, Guid clienteId, CancellationToken ct = default) =>
        _contexto.AlbaranesVenta.AsNoTracking().AnyAsync(a => a.EmpresaId == empresaId && a.Id == albaranId && a.ClienteId == clienteId, ct);
}
