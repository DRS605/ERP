using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Gastos.Infraestructura;

/// <summary>Las declaraciones de importación, con lo pagado en Tesorería y las facturas de los representantes que las liquidan.</summary>
internal sealed class ConsultaDuas : IConsultaDuas
{
    private readonly GastosDbContext _contexto;
    private readonly IConsultaConceptosLiquidados _liquidados;

    public ConsultaDuas(GastosDbContext contexto, IConsultaConceptosLiquidados liquidados) => (_contexto, _liquidados) = (contexto, liquidados);

    private sealed record Pagado(Guid GastoId, decimal Importe);

    private sealed record FilaDua(Guid Id, Guid FacturaId);

    public async Task<ListaDuasDto> ListarAsync(Guid empresaId, FiltroDuas filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var leidas = await _contexto.Gastos.AsNoTracking()
            .Where(g => g.EmpresaId == empresaId && g.Dua != null && (filtro.Desde == null || g.Fecha >= filtro.Desde) && (filtro.Hasta == null || g.Fecha <= filtro.Hasta))
            .OrderByDescending(g => g.Fecha).ThenByDescending(g => g.CreadoEn).ThenBy(g => g.Id)
            .ToListAsync(ct).ConfigureAwait(false);

        // Sus datos están en una columna jsonb: se terminan de filtrar aquí, que de estas hay pocas.
        var texto = filtro.Texto?.Trim();
        var suyos = filtro.ProveedorId is { } p ? await DeProveedorAsync(leidas, p, ct).ConfigureAwait(false) : null;
        var elegidas = leidas.Where(g => (suyos is null || suyos.Contains(g.Id)) && (string.IsNullOrEmpty(texto) || Textos(g).Any(t => t?.Contains(texto, StringComparison.OrdinalIgnoreCase) == true))).ToList();

        var ids = elegidas.Select(g => g.Id).ToArray();
        var pagos = ids.Length == 0 ? [] : (await _contexto.Database.SqlQuery<Pagado>($"""
            SELECT documento_id AS "GastoId", SUM(importe) AS "Importe" FROM tesoreria.movimiento
            WHERE empresa_id = {empresaId} AND tipo_documento = 'Gasto' AND documento_id = ANY({ids}) GROUP BY documento_id
            """).ToListAsync(ct).ConfigureAwait(false)).ToDictionary(x => x.GastoId, x => x.Importe);
        var liquidaciones = (await _liquidados.ListarAsync(empresaId, null, ids, ct).ConfigureAwait(false)).Where(l => l.Concepto.Origen == OrigenConceptoAcreedor.Dua)
            .ToLookup(l => l.Concepto.DocumentoId, l => l.Factura);
        var adjuntos = await _contexto.Adjuntos.AsNoTracking().Where(a => ids.Contains(a.GastoId)).GroupBy(a => a.GastoId).Select(g => new { g.Key, Cuantos = g.Count() })
            .ToDictionaryAsync(g => g.Key, g => g.Cuantos, ct).ConfigureAwait(false);

        var filas = elegidas.Select(g =>
        {
            var (dua, suyas) = (g.Dua!, liquidaciones[g.Id].Distinct().OrderBy(f => f.Numero, StringComparer.Ordinal).ToList());
            return new DuaEnLista(g.Id, g.NumeroCompleto, g.NumeroFacturaProveedor!, dua.Clase, g.Fecha, g.FechaFactura, dua.Aduana, dua.Pago, g.ProveedorId, g.ProveedorTexto, dua.Facturas, dua.ValorEnAduana,
                g.Desglose.Sum(d => d.Base), g.Desglose.Sum(d => d.Cuota + d.Recargo), dua.Diferido, g.BaseImponible, dua.Liquidado, Situacion(g, pagos.GetValueOrDefault(g.Id), suyas.Count > 0), suyas,
                adjuntos.GetValueOrDefault(g.Id));
        }).Where(f => filtro.Situacion is null || f.Situacion == filtro.Situacion).ToList();
        return new ListaDuasDto(filas.Take(FiltroDuas.Maximo).ToList(), filas.Count > FiltroDuas.Maximo);
    }

    private static SituacionDua Situacion(Gasto g, decimal pagado, bool liquidado) =>
        g.Estado == EstadoGasto.Anulado ? SituacionDua.Anulado
        : g.Estado == EstadoGasto.PendienteAprobacion ? SituacionDua.PendienteAprobacion
        : g.Dua!.Liquidado == 0m ? SituacionDua.SinPago
        : g.Dua.Pago == PagoDua.Representante ? liquidado ? SituacionDua.Liquidado : SituacionDua.PorLiquidar
        : g.Total == pagado ? SituacionDua.Pagado : g.Total < pagado ? SituacionDua.AFavor : SituacionDua.PorPagar;

    private static IEnumerable<string?> Textos(Gasto g) =>
        [g.NumeroCompleto, g.NumeroFacturaProveedor, g.Concepto, g.ProveedorTexto, g.Dua!.Aduana, .. g.Dua.Facturas.SelectMany(f => new[] { f.Numero, f.NumeroProveedor, f.Proveedor })];

    private async Task<HashSet<Guid>> DeProveedorAsync(List<Gasto> duas, Guid proveedorId, CancellationToken ct)
    {
        var facturas = duas.SelectMany(g => g.Dua!.Facturas).Select(f => f.FacturaId).Distinct().ToList();
        var suyas = (await _contexto.Gastos.AsNoTracking().Where(g => facturas.Contains(g.Id) && g.ProveedorId == proveedorId).Select(g => g.Id).ToListAsync(ct).ConfigureAwait(false)).ToHashSet();
        return duas.Where(g => g.ProveedorId == proveedorId || g.Dua!.Facturas.Any(f => suyas.Contains(f.FacturaId))).Select(g => g.Id).ToHashSet();
    }

    public async Task<IReadOnlyList<DuaDeFactura>> DeFacturasAsync(Guid empresaId, IReadOnlyCollection<Guid> facturaIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(facturaIds);
        if (facturaIds.Count == 0)
        {
            return [];
        }

        var ids = facturaIds.ToArray();
        var filas = await _contexto.Database.SqlQuery<FilaDua>($"""
            SELECT g.id AS "Id", (f ->> 'facturaId')::uuid AS "FacturaId"
            FROM gastos.gasto g CROSS JOIN LATERAL jsonb_array_elements(g.dua -> 'facturas') f
            WHERE g.empresa_id = {empresaId} AND g.dua IS NOT NULL AND (f ->> 'facturaId')::uuid = ANY({ids})
            """).ToListAsync(ct).ConfigureAwait(false);
        return await LeerAsync(filas, ct).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<DuaDeFactura>> PosterioresAsync(Guid empresaId, Guid duaId, CancellationToken ct = default)
    {
        var id = duaId.ToString();
        return await LeerAsync(await _contexto.Database.SqlQuery<FilaDua>($"""
            SELECT g.id AS "Id", {duaId} AS "FacturaId" FROM gastos.gasto g WHERE g.empresa_id = {empresaId} AND g.dua IS NOT NULL AND g.dua -> 'anterior' ->> 'duaId' = {id}
            """).ToListAsync(ct).ConfigureAwait(false), ct).ConfigureAwait(false);
    }

    private async Task<List<DuaDeFactura>> LeerAsync(List<FilaDua> filas, CancellationToken ct)
    {
        var suyos = filas.Select(f => f.Id).Distinct().ToList();
        var duas = suyos.Count == 0 ? [] : await _contexto.Gastos.AsNoTracking().Where(g => suyos.Contains(g.Id)).ToDictionaryAsync(g => g.Id, ct).ConfigureAwait(false);
        return filas.Select(f => (f.FacturaId, Dua: duas[f.Id])).OrderBy(x => x.Dua.FechaFactura).ThenBy(x => x.Dua.CreadoEn)
            .Select(x => new DuaDeFactura(x.Dua.Id, x.Dua.NumeroCompleto, x.Dua.NumeroFacturaProveedor!, x.Dua.Dua!.Clase, x.Dua.FechaFactura, x.Dua.Estado.ToString(), x.FacturaId)).ToList();
    }

    public async Task<IReadOnlyList<DuaAnticipado>> AnticipadosAsync(Guid empresaId, DateOnly desde, DateOnly hasta, Guid? representanteId, CancellationToken ct = default) =>
        (await _contexto.Gastos.AsNoTracking()
            .Where(g => g.EmpresaId == empresaId && g.Dua != null && g.Estado == EstadoGasto.Registrado && g.ProveedorId != null && (representanteId == null || g.ProveedorId == representanteId)
                && g.FechaFactura >= desde && g.FechaFactura <= hasta)
            .OrderBy(g => g.FechaFactura).ThenBy(g => g.CreadoEn).ToListAsync(ct).ConfigureAwait(false))
        .Where(g => g.Dua is { Pago: PagoDua.Representante } dua && dua.Liquidado != 0m)
        .Select(g => new DuaAnticipado(g.Id, g.NumeroFacturaProveedor!, g.FechaFactura, g.ProveedorId!.Value, g.ProveedorTexto ?? string.Empty,
            string.Join(", ", g.Dua!.Facturas.Select(f => f.Proveedor).OfType<string>().Distinct(StringComparer.Ordinal)), g.Dua.Liquidado)).ToList();
}
