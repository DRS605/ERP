using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Inventario.Infraestructura;

internal sealed class RepositorioRecuentos : IRepositorioRecuentos
{
    private readonly InventarioDbContext _ctx;

    public RepositorioRecuentos(InventarioDbContext ctx) => _ctx = ctx;

    public void Agregar(Recuento recuento) => _ctx.Recuentos.Add(recuento);

    public Task<Recuento?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        _ctx.Recuentos.FirstOrDefaultAsync(r => r.EmpresaId == empresaId && r.Id == id, ct);

    public async Task<IReadOnlyList<(CabeceraRecuento Cabecera, SumasRecuento Sumas)>> ListarAsync(Guid empresaId, FiltroRecuentos filtro, int maximo, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var filas = await _ctx.Recuentos.AsNoTracking()
            .Where(r => r.EmpresaId == empresaId && (filtro.AlmacenId == null || r.AlmacenId == filtro.AlmacenId) && (filtro.Estado == null || r.Estado == filtro.Estado)
                && (filtro.Desde == null || r.Fecha >= filtro.Desde) && (filtro.Hasta == null || r.Fecha <= filtro.Hasta))
            .OrderByDescending(r => r.CreadoEn).Take(maximo)
            .Select(r => new
            {
                Cabecera = new CabeceraRecuento(r.Id, r.NumeroCompleto, r.AlmacenId, r.Descripcion, r.Alcance, r.Fecha, r.Estado, r.Ciego, r.AlmacenEnMarcha, r.CreadoPor, r.CreadoEn, r.AplicadoPor, r.AplicadoEn,
                    r.SinContarACero, r.RegularizacionId),
                Lineas = r.Lineas.Count,
                Contadas = r.Lineas.Count(l => l.CantidadContada != null),
                ConDiferencia = r.Lineas.Count(l => l.CantidadContada != null && l.CantidadContada != l.StockTeorico),
                Neta = r.Lineas.Where(l => l.CantidadContada != null).Sum(l => l.CantidadContada!.Value - l.StockTeorico),
                Falta = r.Lineas.Where(l => l.CosteUnitario != null && l.CantidadContada < l.StockTeorico).Sum(l => Math.Round((l.StockTeorico - l.CantidadContada!.Value) * l.CosteUnitario!.Value, 2)),
                Sobra = r.Lineas.Where(l => l.CosteUnitario != null && l.CantidadContada > l.StockTeorico).Sum(l => Math.Round((l.CantidadContada!.Value - l.StockTeorico) * l.CosteUnitario!.Value, 2)),
            }).ToListAsync(ct).ConfigureAwait(false);
        var ids = filas.Select(f => f.Cabecera.RegularizacionId).OfType<Guid>().ToList();
        var regularizaciones = ids.Count == 0
            ? []
            : await _ctx.DocumentosAlmacen.AsNoTracking().Where(d => d.EmpresaId == empresaId && ids.Contains(d.Id)).Select(d => new { d.Id, d.NumeroCompleto, d.Estado }).ToDictionaryAsync(d => d.Id, ct).ConfigureAwait(false);
        return filas.Select(f =>
        {
            var documento = f.Cabecera.RegularizacionId is { } id ? regularizaciones.GetValueOrDefault(id) : null;
            return (f.Cabecera, new SumasRecuento(f.Lineas, f.Contadas, f.ConDiferencia, f.Neta, f.Falta, f.Sobra, documento?.NumeroCompleto, documento?.Estado == EstadoDocumentoAlmacen.Anulado));
        }).ToList();
    }

    public async Task<int> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        await _ctx.BloquearAsync($"recuento:{empresaId:N}:{ejercicio}", ct).ConfigureAwait(false);
        return 1 + (await _ctx.Recuentos.Where(r => r.EmpresaId == empresaId && r.Ejercicio == ejercicio).MaxAsync(r => (int?)r.Numero, ct).ConfigureAwait(false) ?? 0);
    }

    public Task BloquearAsync(Guid id, CancellationToken ct = default) => _ctx.BloquearAsync("recuento:" + id.ToString("N"), ct);

    public async Task<IReadOnlyDictionary<SitioContado, DateTimeOffset>> UltimosConteosAsync(Guid empresaId, Guid almacenId, CancellationToken ct = default)
    {
        // Un recuento anterior a que se anotara línea a línea cuenta el día en que se aplicó.
        var conteos = await _ctx.Recuentos.AsNoTracking().Where(r => r.EmpresaId == empresaId && r.AlmacenId == almacenId && r.Estado == EstadoRecuento.Aplicado)
            .SelectMany(r => r.Lineas.Where(l => l.CantidadContada != null).Select(l => new { l.ProductoId, l.UbicacionId, l.Lote, Cuando = l.ContadoEn ?? r.AplicadoEn ?? r.CreadoEn }))
            .GroupBy(x => new { x.ProductoId, x.UbicacionId, x.Lote }).Select(g => new { g.Key.ProductoId, g.Key.UbicacionId, g.Key.Lote, Cuando = g.Max(x => x.Cuando) })
            .ToListAsync(ct).ConfigureAwait(false);
        return conteos.ToDictionary(c => new SitioContado(c.ProductoId, c.UbicacionId, c.Lote), c => c.Cuando);
    }

    public async Task<(string? Numero, bool Anulada)> RegularizacionAsync(Guid empresaId, Guid documentoId, CancellationToken ct = default)
    {
        var d = await _ctx.DocumentosAlmacen.AsNoTracking().Where(d => d.EmpresaId == empresaId && d.Id == documentoId).Select(d => new { d.NumeroCompleto, d.Estado }).FirstOrDefaultAsync(ct).ConfigureAwait(false);
        return (d?.NumeroCompleto, d?.Estado == EstadoDocumentoAlmacen.Anulado);
    }

    public Task<Guid?> DeRegularizacionAsync(Guid empresaId, Guid documentoId, CancellationToken ct = default) =>
        _ctx.Recuentos.AsNoTracking().Where(r => r.EmpresaId == empresaId && r.RegularizacionId == documentoId).Select(r => (Guid?)r.Id).FirstOrDefaultAsync(ct);
}
