using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Inventario.Infraestructura;

/// <summary>Implementa <see cref="IStockParaReponer"/>: existencias, reservas, salidas y niveles de cada artículo por almacén.</summary>
internal sealed class ConsultaStockParaReponer : IStockParaReponer, IMovimientosPrevistos
{
    private readonly InventarioDbContext _contexto;
    private readonly IRepositorioAlmacenes _almacenes;
    private readonly IConsultaHuecos _huecos;

    public ConsultaStockParaReponer(InventarioDbContext contexto, IRepositorioAlmacenes almacenes, IConsultaHuecos huecos)
    {
        _contexto = contexto;
        _almacenes = almacenes;
        _huecos = huecos;
    }

    public async Task<StockParaReponer> LeerAsync(Guid empresaId, DateOnly hoy, int diasConsumo, CancellationToken ct = default)
    {
        // Lo de un almacén que no sirve ventas sí cuenta en el suyo: es lo que ese almacén gasta. De las reservas, las de los pedidos no: ya salen en su demanda.
        var hay = (await _huecos.LeerAsync(empresaId, null, ct).ConfigureAwait(false)).SelectMany(s => s.Huecos.Select(h => h.AlmacenId).Union(s.Reservas.Select(r => r.AlmacenId))
            .Select(almacen => (Clave: (s.Articulo.Id, almacen), Fisico: s.FisicoEn(almacen),
                NoServible: ReglaReparto.Fuera(s.Huecos.Where(h => h.AlmacenId == almacen), s.ParaServir with { ConFueraDeVentas = true }).Total,
                Reservado: s.Reservas.Where(r => r.AlmacenId == almacen && !r.EsDePedido).Sum(r => r.Cantidad)))).ToDictionary(x => x.Clave);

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

        var stock = hay.Keys.Union(consumo.Keys).Union(traspasado.Keys)
            .Select(k => (Clave: k, Hay: hay.GetValueOrDefault(k)))
            .Select(x => new StockAlmacen(x.Clave.Item1, x.Clave.Item2, x.Hay.Fisico, x.Hay.NoServible, x.Hay.Reservado, consumo.GetValueOrDefault(x.Clave), traspasado.GetValueOrDefault(x.Clave)))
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

    /// <summary>Lo que viene de otro almacén en un traspaso ya enviado.</summary>
    public async Task<IReadOnlyList<MovimientoPrevisto>> DeArticuloAsync(Guid empresaId, Guid productoId, CancellationToken ct = default)
    {
        var enCamino = await _contexto.DocumentosAlmacen.AsNoTracking()
            .Where(d => d.EmpresaId == empresaId && d.Tipo == TipoDocumentoAlmacen.Traspaso && d.Estado == EstadoDocumentoAlmacen.Enviado && d.Lineas.Any(l => l.ProductoId == productoId))
            .ToListAsync(ct).ConfigureAwait(false);
        var almacenes = await _contexto.Almacenes.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Nombre, ct).ConfigureAwait(false);
        return enCamino.Select(d => new MovimientoPrevisto(ClasePrevision.Traspaso, d.Id, d.NumeroCompleto ?? "", d.Fecha, $"Desde {almacenes.GetValueOrDefault(d.AlmacenId, "otro almacén")}", d.AlmacenDestinoId,
            d.Lineas.Where(l => l.ProductoId == productoId).Sum(l => l.Cantidad - l.Recibida - l.Perdida - l.Devuelta))).Where(m => m.Cantidad > 0m).ToList();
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
}
