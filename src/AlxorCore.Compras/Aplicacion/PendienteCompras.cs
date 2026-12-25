using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>
/// Un pedido de compra abierto con lo que tiene pendiente, sin IVA: lo recibido sin facturar, lo que falta
/// por recibir y lo que falta por facturar. En euros.
/// </summary>
public sealed record PedidoCompraAbiertoDto(
    Guid PedidoId, string NumeroCompleto, DateOnly Fecha, Guid? ProveedorId, string ProveedorNombre, string Estado,
    decimal Total, decimal RecibidoSinFacturar, decimal PendienteRecibir, decimal PendienteFacturar);

/// <summary>Un albarán de compra con mercancía recibida y aún sin facturar: lo que le queda pendiente, sin IVA.</summary>
public sealed record AlbaranCompraPendienteDto(
    Guid AlbaranId, string NumeroCompleto, DateOnly Fecha, string? Referencia, Guid PedidoId, string PedidoNumero, decimal Base);

/// <summary>Lo que hay abierto con un proveedor en las compras: pedidos y albaranes sin facturar, con sus totales.</summary>
public sealed record PendienteComprasDto(
    decimal RecibidoSinFacturar, decimal PendienteRecibir, decimal PendienteFacturar,
    IReadOnlyList<PedidoCompraAbiertoDto> Pedidos, IReadOnlyList<AlbaranCompraPendienteDto> Albaranes);

/// <summary>
/// Consulta lo abierto en las compras de una empresa con un proveedor (o con todos): los pedidos confirmados,
/// en curso o pendientes de aprobación con algo pendiente, y los albaranes con mercancía recibida y aún sin
/// facturar. La factura de compra se registra contra el pedido; lo pendiente de cada línea se atribuye a sus
/// albaranes más recientes.
/// </summary>
public sealed class ConsultarPendienteCompras
{
    private readonly IRepositorioPedidos _pedidos;
    private readonly IRepositorioAlbaranes _albaranes;

    public ConsultarPendienteCompras(IRepositorioPedidos pedidos, IRepositorioAlbaranes albaranes)
    {
        _pedidos = pedidos;
        _albaranes = albaranes;
    }

    public async Task<PendienteComprasDto> EjecutarAsync(Guid empresaId, Guid? proveedorId, CancellationToken ct = default)
    {
        var pedidos = await _pedidos.ListarAbiertosAsync(empresaId, proveedorId, ct).ConfigureAwait(false);
        var abiertos = new List<PedidoCompraAbiertoDto>();
        var albaranes = new List<AlbaranCompraPendienteDto>();
        foreach (var p in pedidos)
        {
            var pendiente = p.Pendiente();
            if (pendiente.EstaVacio)
            {
                continue;
            }

            abiertos.Add(new PedidoCompraAbiertoDto(p.Id, p.NumeroCompleto, p.Fecha, p.ProveedorId, p.ProveedorTexto, NombreEstado(p.Estado),
                p.TotalEnEuros, pendiente.RecibidoSinFacturar, pendiente.PendienteRecibir, pendiente.PendienteFacturar));
            if (pendiente.RecibidoSinFacturar == 0m)
            {
                continue;
            }

            var delPedido = await _albaranes.ListarPorPedidoAsync(empresaId, p.Id, ct).ConfigureAwait(false);
            var porAlbaran = p.PendienteAlbaranes(delPedido.Select(a => new AlbaranReparto(
                a.Id, a.Fecha, a.Numero, a.Lineas.Select(l => new LineaAlbaranReparto(l.LineaPedidoId, l.Cantidad)).ToList())));
            albaranes.AddRange(delPedido
                .Where(a => porAlbaran.ContainsKey(a.Id))
                .Select(a => new AlbaranCompraPendienteDto(a.Id, a.NumeroCompleto, a.Fecha, a.Referencia, p.Id, p.NumeroCompleto, porAlbaran[a.Id])));
        }

        return new PendienteComprasDto(
            Redondeo.Dos(abiertos.Sum(x => x.RecibidoSinFacturar)),
            Redondeo.Dos(abiertos.Sum(x => x.PendienteRecibir)),
            Redondeo.Dos(abiertos.Sum(x => x.PendienteFacturar)),
            abiertos,
            albaranes.OrderBy(a => a.Fecha).ThenBy(a => a.NumeroCompleto, StringComparer.Ordinal).ToList());
    }

    /// <summary>Nombre del estado de un pedido de compra tal como se lee en pantalla.</summary>
    public static string NombreEstado(EstadoPedido estado) => estado switch
    {
        EstadoPedido.Borrador => "Borrador",
        EstadoPedido.Confirmado => "Confirmado",
        EstadoPedido.Recibido => "En curso",
        EstadoPedido.Facturado => "Facturado",
        EstadoPedido.Cancelado => "Cancelado",
        EstadoPedido.PendienteAprobacion => "Pendiente de aprobación",
        _ => estado.ToString(),
    };
}
