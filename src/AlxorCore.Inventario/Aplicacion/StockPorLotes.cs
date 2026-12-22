using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>Las existencias de un artículo, hueco a hueco, con lo que se puede servir de ellas a un cliente hoy.</summary>
public sealed record StockArticulo(ArticuloInventario Articulo, IReadOnlyList<HuecoStock> Huecos, IReadOnlyDictionary<Guid, string> Almacenes, CriterioSalida ParaServir)
{
    public decimal FisicoEn(Guid almacenId) => ReglaReparto.Redondear(Huecos.Where(h => h.AlmacenId == almacenId).Sum(h => h.Cantidad));

    /// <summary>Lo del almacén que no se sirve a un cliente, por caducado o por quedarle poca vida.</summary>
    /// <param name="salvoLote">Un lote que se pide expresamente: ese sí se sirve.</param>
    public decimal NoServibleEn(Guid almacenId, string? salvoLote = null) =>
        ReglaReparto.Fuera(Huecos.Where(h => h.AlmacenId == almacenId && (salvoLote is null || !string.Equals(h.Lote, salvoLote, StringComparison.Ordinal))), ParaServir).Total;
}

/// <summary>Lee las existencias de un artículo con las fechas de sus lotes y las reglas de su ficha.</summary>
public sealed class StockPorLotes
{
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioLotes _lotes;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly IReloj _reloj;

    public StockPorLotes(IRepositorioExistencias existencias, IRepositorioLotes lotes, IConsultaArticulosInventario articulos, IReloj reloj)
    {
        _existencias = existencias;
        _lotes = lotes;
        _articulos = articulos;
        _reloj = reloj;
    }

    public async Task<StockArticulo> ObtenerAsync(Guid empresaId, Guid productoId, CancellationToken ct = default)
    {
        var existencias = await _existencias.ListarPorProductoAsync(empresaId, productoId, ct).ConfigureAwait(false);
        var fechas = existencias.Any(e => e.Lote is not null)
            ? await _lotes.FechasAsync(empresaId, productoId, ct).ConfigureAwait(false)
            : SinFechas;
        var articulo = await _articulos.ObtenerAsync(productoId, ct).ConfigureAwait(false);
        var huecos = existencias.Select(e =>
        {
            var suyas = e.Lote is { } l ? fechas.GetValueOrDefault(l) : null;
            return new HuecoStock(e.AlmacenId, e.UbicacionId, e.UbicacionCodigo, e.Lote, suyas?.Caducidad, e.Cantidad, suyas?.Entrada);
        }).ToList();
        var almacenes = new Dictionary<Guid, string>();
        foreach (var e in existencias)
        {
            almacenes[e.AlmacenId] = e.AlmacenNombre;
        }

        return new StockArticulo(articulo, huecos, almacenes, CriterioSalida.De(articulo.Lotes, QueLotes.ParaServir, _reloj.Hoy));
    }

    internal static readonly IReadOnlyDictionary<string, FechasLote> SinFechas = new Dictionary<string, FechasLote>();
}
