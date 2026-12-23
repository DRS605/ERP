using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Nucleo.Tiempo;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Inventario.Infraestructura;

/// <summary>Lee de una vez las existencias, los lotes y las reservas de muchos artículos.</summary>
internal sealed class ConsultaHuecos : IConsultaHuecos
{
    private readonly InventarioDbContext _contexto;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly LugaresStock _lugares;
    private readonly IReloj _reloj;

    public ConsultaHuecos(InventarioDbContext contexto, IConsultaArticulosInventario articulos, LugaresStock lugares, IReloj reloj)
    {
        _contexto = contexto;
        _articulos = articulos;
        _lugares = lugares;
        _reloj = reloj;
    }

    public async Task<IReadOnlyList<StockArticulo>> LeerAsync(Guid empresaId, IReadOnlyCollection<Guid>? productos, CancellationToken ct = default)
    {
        var hoy = _reloj.Hoy;
        var todos = productos is null;
        var ids = productos?.ToList() ?? [];
        var existencias = await _contexto.Existencias.AsNoTracking()
            .Where(e => e.EmpresaId == empresaId && e.Cantidad != 0m && (todos || ids.Contains(e.ProductoId))).ToListAsync(ct).ConfigureAwait(false);
        var reservas = (await RepositorioReservas.Vivas(_contexto, empresaId, hoy).Where(r => todos || ids.Contains(r.ProductoId)).ToListAsync(ct).ConfigureAwait(false)).ToLookup(r => r.ProductoId);
        var lotes = existencias.Any(e => e.Lote is not null)
            ? (await _contexto.Lotes.AsNoTracking().Where(l => l.EmpresaId == empresaId && (todos || ids.Contains(l.ProductoId))
                    && _contexto.Existencias.Any(e => e.EmpresaId == empresaId && e.ProductoId == l.ProductoId && e.Lote == l.Codigo && e.Cantidad != 0m))
                .ToListAsync(ct).ConfigureAwait(false)).ToDictionary(l => (l.ProductoId, l.Codigo), l => RepositorioLotes.FechasDe(l, hoy))
            : [];
        var almacenes = await _contexto.Almacenes.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Nombre, ct).ConfigureAwait(false);
        var lugar = await _lugares.DeAsync(existencias.Select(e => (e.AlmacenId, e.UbicacionId)), ct).ConfigureAwait(false);
        var porArticulo = existencias.ToLookup(e => e.ProductoId);
        var quienes = porArticulo.Select(g => g.Key).Union(reservas.Select(g => g.Key)).ToList();
        var articulos = await _articulos.PorIdsAsync(quienes, ct).ConfigureAwait(false);
        return quienes.Select(id =>
        {
            var articulo = articulos.GetValueOrDefault(id) ?? new ArticuloInventario(id, null, "(artículo)", null);
            var paraServir = CriterioSalida.De(articulo.Lotes, QueLotes.ParaServir, hoy);
            var suyas = reservas[id].OrderBy(r => r.CreadoEn).ToList();
            var (huecos, falta) = ReglaReparto.Apartar(porArticulo[id].Select(e => HuecoStock.En(lugar(e.AlmacenId, e.UbicacionId), e.AlmacenId, e.UbicacionId, e.Lote,
                e.Lote is { } l ? lotes.GetValueOrDefault((id, l)) : null, e.Cantidad)).ToList(), suyas, paraServir);
            return new StockArticulo(articulo, huecos, almacenes, paraServir) { Reservas = suyas, SinCubrir = falta };
        }).ToList();
    }
}
