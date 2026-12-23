using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Inventario.Infraestructura;

/// <summary>Implementa <see cref="IStockParaReponer"/>: existencias, reservas, salidas y niveles de cada artículo por almacén.</summary>
internal sealed class ConsultaStockParaReponer : IStockParaReponer
{
    /// <summary>Las reservas que hace un pedido de venta al confirmarse: esa cantidad ya cuenta como demanda del pedido.</summary>
    private const string ReservaDePedido = "PedidoVenta";

    private readonly InventarioDbContext _contexto;
    private readonly IRepositorioAlmacenes _almacenes;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly LugaresStock _lugares;

    public ConsultaStockParaReponer(InventarioDbContext contexto, IRepositorioAlmacenes almacenes, IConsultaArticulosInventario articulos, LugaresStock lugares)
    {
        _lugares = lugares;
        _contexto = contexto;
        _almacenes = almacenes;
        _articulos = articulos;
    }

    public async Task<StockParaReponer> LeerAsync(Guid empresaId, DateOnly hoy, int diasConsumo, CancellationToken ct = default)
    {
        var fisico = await _contexto.Existencias.AsNoTracking().Where(e => e.EmpresaId == empresaId)
            .GroupBy(e => new { e.ProductoId, e.AlmacenId })
            .Select(g => new { g.Key, Cantidad = g.Sum(e => e.Cantidad) })
            .ToDictionaryAsync(x => (x.Key.ProductoId, x.Key.AlmacenId), x => x.Cantidad, ct).ConfigureAwait(false);
        var reservado = await _contexto.Reservas.AsNoTracking()
            .Where(r => r.EmpresaId == empresaId && r.Estado == EstadoReserva.Activa && r.OrigenTipo != ReservaDePedido)
            .GroupBy(r => new { r.ProductoId, r.AlmacenId })
            .Select(g => new { g.Key, Cantidad = g.Sum(r => r.Cantidad) })
            .ToDictionaryAsync(x => (x.Key.ProductoId, x.Key.AlmacenId), x => x.Cantidad, ct).ConfigureAwait(false);
        var noServible = await NoServibleAsync(empresaId, hoy, ct).ConfigureAwait(false);

        var desde = hoy.AddDays(-diasConsumo);
        var salidas = await _contexto.Movimientos.AsNoTracking()
            .Where(m => m.EmpresaId == empresaId && m.Fecha >= desde && m.Fecha <= hoy
                && (m.Tipo == TipoMovimientoInventario.Venta || m.Tipo == TipoMovimientoInventario.DevolucionVenta || m.Tipo == TipoMovimientoInventario.Salida
                    || m.Tipo == TipoMovimientoInventario.Consumo || m.Tipo == TipoMovimientoInventario.TraspasoSalida || m.Tipo == TipoMovimientoInventario.TraspasoEntrada))
            .GroupBy(m => new { m.ProductoId, m.AlmacenId, Traspaso = m.Tipo == TipoMovimientoInventario.TraspasoSalida || m.Tipo == TipoMovimientoInventario.TraspasoEntrada })
            .Select(g => new { g.Key.ProductoId, g.Key.AlmacenId, g.Key.Traspaso, Cantidad = -g.Sum(m => m.Cantidad) })
            .ToListAsync(ct).ConfigureAwait(false);

        // Un cambio de ubicación dentro del almacén sale y entra en él: no suma.
        var consumo = salidas.Where(s => !s.Traspaso).ToDictionary(s => (s.ProductoId, s.AlmacenId), s => Math.Max(0m, s.Cantidad));
        var traspasado = salidas.Where(s => s.Traspaso).ToDictionary(s => (s.ProductoId, s.AlmacenId), s => Math.Max(0m, s.Cantidad));

        var stock = fisico.Keys.Union(reservado.Keys).Union(consumo.Keys).Union(traspasado.Keys)
            .Select(k => new StockAlmacen(k.ProductoId, k.AlmacenId, fisico.GetValueOrDefault(k), noServible.GetValueOrDefault(k), reservado.GetValueOrDefault(k), consumo.GetValueOrDefault(k),
                traspasado.GetValueOrDefault(k)))
            .ToList();
        var niveles = (await _contexto.NivelesStock.AsNoTracking().Where(n => n.EmpresaId == empresaId).ToListAsync(ct).ConfigureAwait(false))
            .GroupBy(n => n.ProductoId).SelectMany(g => NivelStock.Vigentes(g, hoy.Month))
            .Select(n => new NivelVigente(n.ProductoId, n.AlmacenId, n.Minimo, n.Maximo, n.StockSeguridad, n.PuntoPedido, n.PlazoEntregaDias, n.Multiplo, n.AlmacenOrigenId, n.ProveedorId))
            .ToList();
        var almacenes = await _contexto.Almacenes.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Nombre, ct).ConfigureAwait(false);
        return new StockParaReponer(almacenes, (await _almacenes.ObtenerPorDefectoAsync(empresaId, ct).ConfigureAwait(false))?.Id, stock, niveles)
        {
            Traspasos = await TraspasosAsync(empresaId, ct).ConfigureAwait(false),
        };
    }

    private async Task<List<StockEnTraspaso>> TraspasosAsync(Guid empresaId, CancellationToken ct)
    {
        var lineas = await _contexto.DocumentosAlmacen.AsNoTracking()
            .Where(d => d.EmpresaId == empresaId && d.Tipo == TipoDocumentoAlmacen.Traspaso && d.AlmacenDestinoId != null && d.AlmacenDestinoId != d.AlmacenId
                && (d.Estado == EstadoDocumentoAlmacen.Enviado || d.Estado == EstadoDocumentoAlmacen.Borrador))
            .SelectMany(d => d.Lineas, (d, l) => new { l.ProductoId, Destino = d.AlmacenDestinoId!.Value, d.AlmacenTransitoId, Cantidad = l.Cantidad - l.Recibida - l.Perdida - l.Devuelta })
            .ToListAsync(ct).ConfigureAwait(false);
        return lineas.Where(l => l.Cantidad > 0m).GroupBy(l => (l.ProductoId, l.Destino, l.AlmacenTransitoId))
            .Select(g => new StockEnTraspaso(g.Key.ProductoId, g.Key.Destino, g.Key.AlmacenTransitoId, g.Sum(l => l.Cantidad))).ToList();
    }

    /// <summary>
    /// Lo que hay y hoy no se le puede servir a un cliente: en lotes caducados o con poca vida, según las reglas de cada artículo, y en
    /// sitios bloqueados o en cuarentena. Lo de un almacén que no sirve ventas sí cuenta en el suyo: es lo que ese almacén gasta.
    /// </summary>
    private async Task<Dictionary<(Guid ProductoId, Guid AlmacenId), decimal>> NoServibleAsync(Guid empresaId, DateOnly hoy, CancellationToken ct)
    {
        var existencias = await (from e in _contexto.Existencias.AsNoTracking()
                                 join l in _contexto.Lotes.AsNoTracking() on new { e.EmpresaId, e.ProductoId, Codigo = e.Lote! } equals new { l.EmpresaId, l.ProductoId, l.Codigo } into suyo
                                 from l in suyo.DefaultIfEmpty()
                                 where e.EmpresaId == empresaId && e.Cantidad > 0m
                                 select new { e.ProductoId, e.AlmacenId, e.UbicacionId, e.Lote, Caducidad = l == null ? null : l.Caducidad, e.Cantidad }).ToListAsync(ct).ConfigureAwait(false);
        var lugar = await _lugares.DeAsync(existencias.Select(e => (e.AlmacenId, e.UbicacionId)), ct).ConfigureAwait(false);
        var dudosas = existencias.Where(e => e.Caducidad is not null || lugar(e.AlmacenId, e.UbicacionId).Retenido is not null).ToList();
        if (dudosas.Count == 0)
        {
            return [];
        }

        var articulos = await _articulos.PorIdsAsync(dudosas.Select(e => e.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false);
        return dudosas.GroupBy(e => (e.ProductoId, e.AlmacenId)).ToDictionary(g => g.Key, g => ReglaReparto.Fuera(
            g.Select(e => HuecoStock.En(lugar(e.AlmacenId, e.UbicacionId), e.AlmacenId, e.UbicacionId, e.Lote, new FechasLote(e.Caducidad, hoy), e.Cantidad)),
            CriterioSalida.De(articulos.GetValueOrDefault(g.Key.ProductoId)?.Lotes ?? new LotesArticulo(), QueLotes.ParaServir, hoy) with { ConFueraDeVentas = true }).Total);
    }
}
