using System.Text.Json;
using AlxorCore.Gastos.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Gastos.Infraestructura;

internal sealed class ConsultaFacturasEnElCoste : IConsultaFacturasEnElCoste
{
    private readonly GastosDbContext _contexto;

    public ConsultaFacturasEnElCoste(GastosDbContext contexto) => _contexto = contexto;

    public async Task<IReadOnlyList<Guid>> DelAlbaranAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default)
    {
        var (liquidado, imputado) = (JsonSerializer.Serialize(new[] { new { documentoId = albaranId } }), JsonSerializer.Serialize(new[] { new { id = albaranId } }));
        return await _contexto.Database.SqlQuery<Guid>($"""
            SELECT DISTINCT g.id AS "Value" FROM gastos.linea_gasto l JOIN gastos.gasto g ON g.id = l.gasto_id
            WHERE g.empresa_id = {empresaId} AND g.estado <> 'Anulado' AND (l.liquida @> {liquidado}::jsonb OR l.imputa_coste->'albaranes' @> {imputado}::jsonb)
            """).ToListAsync(ct).ConfigureAwait(false);
    }
}
