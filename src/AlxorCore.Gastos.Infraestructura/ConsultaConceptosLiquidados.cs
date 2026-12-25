using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Gastos.Infraestructura;

internal sealed class ConsultaConceptosLiquidados : IConsultaConceptosLiquidados
{
    private readonly GastosDbContext _contexto;

    public ConsultaConceptosLiquidados(GastosDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<LiquidacionDeConcepto>> ListarAsync(Guid empresaId, Guid? acreedorId, IReadOnlyCollection<Guid> documentos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(documentos);
        if (documentos.Count == 0)
        {
            return [];
        }

        // La lista está en una columna jsonb, que no se puede mirar desde LINQ.
        var ids = documentos.Select(d => d.ToString()).ToArray();
        var lineas = _contexto.Set<LineaGasto>().FromSqlInterpolated($"""
            SELECT l.* FROM gastos.linea_gasto l
            WHERE l.liquida <> '[]'::jsonb AND EXISTS (SELECT 1 FROM jsonb_array_elements(l.liquida) c WHERE c->>'documentoId' = ANY({ids}) OR c->'albaranes' ?| {ids})
            """);
        var filas = await _contexto.Gastos.AsNoTracking()
            .Where(g => g.EmpresaId == empresaId && g.Estado != EstadoGasto.Anulado && g.ProveedorId != null && (acreedorId == null || g.ProveedorId == acreedorId))
            .Join(lineas.AsNoTracking(), g => g.Id, l => EF.Property<Guid>(l, "gasto_id"), (g, l) => new { g.Id, g.ProveedorId, g.Serie, g.Ejercicio, g.Numero, l.Liquida })
            .ToListAsync(ct).ConfigureAwait(false);
        return filas.SelectMany(f => f.Liquida.Select(c => new LiquidacionDeConcepto(f.ProveedorId!.Value, c, new FacturaQueLiquida(f.Id, Gasto.NumeroDe(f.Serie, f.Ejercicio, f.Numero))))).ToList();
    }
}
