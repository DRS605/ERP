using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Compras.Aplicacion;

public sealed class ListarPedidos
{
    private readonly IRepositorioPedidos _repo;
    private readonly IReloj _reloj;

    public ListarPedidos(IRepositorioPedidos repo, IReloj reloj)
    {
        _repo = repo;
        _reloj = reloj;
    }

    public Task<IReadOnlyList<PedidoDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default) => _repo.ListarAsync(empresaId, ct);

    public Task<ListaPedidosCompra> BuscarAsync(Guid empresaId, FiltroPedidosCompra filtro, CancellationToken ct = default) => _repo.BuscarAsync(empresaId, filtro, _reloj.Hoy, ct);
}

/// <summary>Un pedido de compra con todo lo que hace falta para enseñarlo: sus totales con impuestos y lo habitual en el proveedor.</summary>
public sealed class ObtenerPedido
{
    private readonly IRepositorioPedidos _repo;
    private readonly IvaDePedido _iva;
    private readonly CabecerasDePedido _cabeceras;
    private readonly IRepositorioSolicitudes _solicitudes;
    private readonly IRepositorioPeticionesOferta _peticiones;

    public ObtenerPedido(IRepositorioPedidos repo, IvaDePedido iva, CabecerasDePedido cabeceras, IRepositorioSolicitudes solicitudes, IRepositorioPeticionesOferta peticiones)
    {
        _peticiones = peticiones;
        _solicitudes = solicitudes;
        _repo = repo;
        _iva = iva;
        _cabeceras = cabeceras;
    }

    /// <summary>Null si la empresa no tiene ese pedido.</summary>
    public async Task<PedidoDto?> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _repo.ObtenerDtoAsync(empresaId, id, ct).ConfigureAwait(false) is { } pedido ? await CompletarAsync(empresaId, pedido, ct).ConfigureAwait(false) : null;

    /// <summary>Añade a un pedido recién hecho o cambiado lo que solo se calcula al consultar uno.</summary>
    public async Task<Resultado<PedidoDto>> CompletarAsync(Guid empresaId, Resultado<PedidoDto> pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return pedido.EsFallo ? pedido : Resultado.Ok(await CompletarAsync(empresaId, pedido.Valor, ct).ConfigureAwait(false));
    }

    private async Task<PedidoDto> CompletarAsync(Guid empresaId, PedidoDto pedido, CancellationToken ct)
    {
        var proveedor = await _cabeceras.ProveedorAsync(pedido.ProveedorId, ct).ConfigureAwait(false);
        var pedidas = pedido.Lineas.Select(l => l.LineaSolicitudId).OfType<Guid>().ToList();
        var ofertadas = pedido.Lineas.Select(l => l.LineaPeticionId).OfType<Guid>().ToList();
        return pedido with
        {
            PeticionesOferta = ofertadas.Count == 0 ? []
                : (await _peticiones.DeLineasAsync(empresaId, ofertadas, ct).ConfigureAwait(false)).Select(p => new DocumentoDeFacturaDto(p.Id, p.NumeroCompleto, p.Fecha)).ToList(),
            Solicitudes = pedidas.Count == 0 ? []
                : (await _solicitudes.DeLineasAsync(empresaId, pedidas, ct).ConfigureAwait(false)).Select(s => new DocumentoDeFacturaDto(s.Id, s.NumeroCompleto, s.Fecha)).ToList(),
            Totales = await _iva.TotalesAsync(empresaId, proveedor, pedido.Lineas, pedido.Conceptos, ct).ConfigureAwait(false),
            FormaPagoProveedor = proveedor is null ? null : (await _cabeceras.FormaPagoHabitualAsync(empresaId, proveedor, ct).ConfigureAwait(false)).Nombre,
            Idioma = proveedor?.Idioma,
        };
    }
}
