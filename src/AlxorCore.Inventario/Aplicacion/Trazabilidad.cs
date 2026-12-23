using AlxorCore.Inventario.Dominio;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>Resultado de una consulta de trazabilidad: ficha del lote, existencias actuales e historial.</summary>
public sealed record TrazabilidadDto(string Lote, LoteDetalleDto? Detalle, IReadOnlyList<ExistenciaDto> Existencias, IReadOnlyList<MovimientoDto> Movimientos);

/// <summary>Un paso de la trazabilidad de un lote: algo que se gastó para hacerlo, o algo que se hizo con él.</summary>
/// <param name="Nivel">1, lo que está a un paso; 2, lo que está a dos…</param>
/// <param name="Lote">Null si el artículo no va por lotes: la cadena se corta ahí.</param>
/// <param name="Cantidad">Cuánto se gastó o se hizo.</param>
/// <param name="Origen">De dónde vino ese lote: el proveedor y su albarán.</param>
/// <param name="Documento">La orden de fabricación o la partida.</param>
public sealed record PasoTrazabilidad(int Nivel, Guid ProductoId, string? Referencia, string Articulo, string? Unidad, string? Lote, Guid? LoteId, string? LoteProveedor, string? Origen,
    decimal Cantidad, DateOnly Fecha, string? Motivo, string? Documento);

/// <summary>De dónde viene un lote y qué se ha hecho con él, a través de todas las fabricaciones.</summary>
/// <param name="HechoCon">Lo que se gastó para hacerlo, y lo que se gastó para hacer eso.</param>
/// <param name="UsadoEn">Lo que se ha hecho con él, y con eso.</param>
/// <param name="Movimientos">Los del lote y los de todos los que llevan algo de él.</param>
/// <param name="Existencias">Lo que hay de él y de todos los que llevan algo de él.</param>
/// <param name="Cortada">Hay tantos pasos que no están todos.</param>
public sealed record CadenaDeLote(Lote Lote, ArticuloInventario Articulo, IReadOnlyList<PasoTrazabilidad> HechoCon, IReadOnlyList<PasoTrazabilidad> UsadoEn,
    IReadOnlyList<MovimientoDto> Movimientos, IReadOnlyList<FilaLote> Existencias, bool Cortada);

/// <summary>Trazabilidad por lote o número de serie: dónde está, por dónde ha pasado, de qué se hizo y en qué se ha usado.</summary>
public sealed class TrazabilidadLote
{
    /// <summary>Los pasos que se siguen, por si una fabricación se muerde la cola o hay miles.</summary>
    public const int MaximoPasos = 1000;

    private const int MaximoNiveles = 12;

    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioLotes _lotes;
    private readonly IConsultaArticulosInventario _articulos;

    public TrazabilidadLote(IRepositorioExistencias existencias, IRepositorioMovimientos movimientos, IRepositorioLotes lotes, IConsultaArticulosInventario articulos)
    {
        _existencias = existencias;
        _movimientos = movimientos;
        _lotes = lotes;
        _articulos = articulos;
    }

    public async Task<TrazabilidadDto> ConsultarAsync(Guid empresaId, Guid productoId, string lote, CancellationToken ct = default)
    {
        var existencias = await _existencias.ListarPorLoteAsync(empresaId, productoId, lote, ct).ConfigureAwait(false);
        var movimientos = await _movimientos.ListarPorLoteAsync(empresaId, productoId, lote, ct).ConfigureAwait(false);
        var ficha = await _lotes.ObtenerAsync(empresaId, productoId, lote, ct).ConfigureAwait(false);
        var detalle = ficha is null ? null : LoteDetalleDto.Desde(ficha);
        return new TrazabilidadDto(lote, detalle, existencias, movimientos);
    }

    /// <summary>La cadena completa de un lote, hacia atrás y hacia delante. Null si no existe.</summary>
    public async Task<CadenaDeLote?> CadenaAsync(Guid empresaId, Guid loteId, CancellationToken ct = default)
    {
        if (await _lotes.ObtenerPorIdAsync(empresaId, loteId, ct).ConfigureAwait(false) is not { } lote)
        {
            return null;
        }

        var suyos = await _movimientos.ListarPorLoteAsync(empresaId, lote.ProductoId, lote.Codigo, ct).ConfigureAwait(false);
        var conLlevan = new Dictionary<Guid, MovimientoDto>();
        foreach (var m in suyos)
        {
            conLlevan[m.Id] = m;
        }

        var atras = new List<Paso>();
        var adelante = new List<Paso>();
        var cortada = !await SeguirAsync(empresaId, (lote.ProductoId, lote.Codigo), suyos, haciaAtras: true, atras, null, ct).ConfigureAwait(false);
        cortada |= !await SeguirAsync(empresaId, (lote.ProductoId, lote.Codigo), suyos, haciaAtras: false, adelante, conLlevan, ct).ConfigureAwait(false);

        var todos = atras.Concat(adelante).ToList();
        var articulos = await _articulos.PorIdsAsync(todos.Select(p => p.ProductoId).Append(lote.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false);
        var fichas = await _lotes.PorCodigosAsync(empresaId, todos.Where(p => p.Lote is not null).Select(p => (p.ProductoId, p.Lote!)).Distinct().ToList(), ct).ConfigureAwait(false);
        return new CadenaDeLote(lote, articulos.GetValueOrDefault(lote.ProductoId) ?? new ArticuloInventario(lote.ProductoId, null, "(artículo)", null),
            atras.ConvertAll(Describir), adelante.ConvertAll(Describir), conLlevan.Values.OrderByDescending(m => m.Fecha).ThenByDescending(m => m.CreadoEn).ToList(),
            await _lotes.ConStockAsync(empresaId, adelante.Where(p => p.Lote is not null && fichas.ContainsKey((p.ProductoId, p.Lote))).Select(p => fichas[(p.ProductoId, p.Lote!)].Id).Append(lote.Id).Distinct().ToList(), ct)
                .ConfigureAwait(false), cortada);

        PasoTrazabilidad Describir(Paso p)
        {
            var articulo = articulos.GetValueOrDefault(p.ProductoId);
            var ficha = p.Lote is { } l ? fichas.GetValueOrDefault((p.ProductoId, l)) : null;
            return new PasoTrazabilidad(p.Nivel, p.ProductoId, articulo?.Referencia, articulo?.Nombre ?? "(artículo)", articulo?.Unidad, p.Lote,
                ficha?.Id, ficha?.LoteProveedor, ficha?.Origen, p.Cantidad, p.Fecha, p.Motivo, p.Documento);
        }
    }

    private sealed record Paso(int Nivel, Guid ProductoId, string? Lote, decimal Cantidad, DateOnly Fecha, string? Motivo, string? Documento);

    /// <summary>
    /// Sigue un lote por las operaciones en que entró o salió: hacia atrás, lo que se gastó cuando se hizo; hacia delante, lo que se
    /// hizo cuando se gastó. En profundidad, para que cada cosa quede debajo de la suya.
    /// </summary>
    /// <param name="recogidos">Se le añaden los movimientos de cada lote por el que se pasa.</param>
    /// <returns>false si se ha tenido que cortar.</returns>
    private async Task<bool> SeguirAsync(Guid empresaId, (Guid ProductoId, string Lote) partida, IReadOnlyList<MovimientoDto> suyos, bool haciaAtras, List<Paso> pasos,
        Dictionary<Guid, MovimientoDto>? recogidos, CancellationToken ct)
    {
        var vistos = new HashSet<(Guid, string)> { partida };
        return await BajarAsync(suyos, 1).ConfigureAwait(false);

        async Task<bool> BajarAsync(IReadOnlyList<MovimientoDto> movimientos, int nivel)
        {
            var operaciones = movimientos.Where(m => m.OperacionId is not null && (haciaAtras ? m.Cantidad > 0m : m.Cantidad < 0m)).Select(m => m.OperacionId!.Value).Distinct().ToList();
            if (operaciones.Count == 0)
            {
                return true;
            }

            if (nivel > MaximoNiveles)
            {
                return false;
            }

            var completo = true;
            var delOtroLado = (await _movimientos.ListarPorOperacionesAsync(empresaId, operaciones, ct).ConfigureAwait(false))
                .Where(m => haciaAtras ? m.Cantidad < 0m : m.Cantidad > 0m)
                .GroupBy(m => (m.OperacionId, m.ProductoId, m.Lote))
                .OrderBy(g => g.First().Fecha).ThenBy(g => g.First().CreadoEn);
            foreach (var g in delOtroLado)
            {
                if (pasos.Count >= MaximoPasos)
                {
                    return false;
                }

                var m = g.First();
                pasos.Add(new Paso(nivel, m.ProductoId, m.Lote, ReglaReparto.Redondear(Math.Abs(g.Sum(x => x.Cantidad))), m.Fecha, m.Motivo, m.Referencia));
                if (m.Lote is not { } lote || !vistos.Add((m.ProductoId, lote)))
                {
                    continue;
                }

                var siguientes = await _movimientos.ListarPorLoteAsync(empresaId, m.ProductoId, lote, ct).ConfigureAwait(false);
                if (recogidos is not null)
                {
                    foreach (var s in siguientes)
                    {
                        recogidos[s.Id] = s;
                    }
                }

                completo &= await BajarAsync(siguientes, nivel + 1).ConfigureAwait(false);
            }

            return completo;
        }
    }
}
