using AlxorCore.Catalogo.Dominio;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Encuentra el artículo de cada fila de un fichero de precios: por la referencia del proveedor, el código de barras y el código propio, en ese orden.</summary>
internal sealed class BuscadorArticulos
{
    private readonly ILookup<string, Guid> _porReferencia;
    private readonly Dictionary<string, (Producto Articulo, string? Unidad)> _porBarras = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Producto> _porCodigo = new(StringComparer.OrdinalIgnoreCase);

    /// <param name="referencias">Las del proveedor y a qué artículo son. Sin proveedor, ninguna.</param>
    public BuscadorArticulos(Dictionary<Guid, Producto> articulos, IEnumerable<(string Referencia, Guid ProductoId)> referencias)
    {
        Articulos = articulos;
        _porReferencia = referencias.ToLookup(r => r.Referencia, r => r.ProductoId, StringComparer.OrdinalIgnoreCase);
        foreach (var p in articulos.Values)
        {
            if (p.Referencia is not null)
            {
                _porCodigo[p.Referencia] = p;
            }

            foreach (var c in p.CodigosBarras)
            {
                _porBarras[c.Clave] = (p, c.Unidad);
            }
        }
    }

    public Dictionary<Guid, Producto> Articulos { get; }

    /// <summary>Lee los artículos que pueden salir en unas filas y los <paramref name="conocidos"/> (los que ya se le compran o ya están en la tarifa).</summary>
    public static async Task<BuscadorArticulos> AbrirAsync(IRepositorioProductos productos, IReadOnlyList<FilaTarifa> filas, IReadOnlyCollection<Guid> conocidos,
        IEnumerable<(string Referencia, Guid ProductoId)> referencias, CancellationToken ct)
    {
        var claves = filas.SelectMany(f => CodigosBarras.Claves(f.CodigoBarras)).Distinct().ToList();
        var codigos = filas.Where(f => !string.IsNullOrWhiteSpace(f.Codigo)).Select(f => f.Codigo!.Trim().ToUpperInvariant()).Distinct().ToList();
        var encontrados = await productos.PorCodigosAsync(codigos, claves, ct).ConfigureAwait(false);
        var suyos = await productos.PorVariosIdsAsync(conocidos, ct).ConfigureAwait(false);
        return new BuscadorArticulos(suyos.Concat(encontrados).DistinctBy(p => p.Id).ToDictionary(p => p.Id), referencias);
    }

    /// <summary>El código con el que viene una fila: el primero que traiga.</summary>
    public static string? CodigoDe(FilaTarifa f) => new[] { f.Referencia, f.CodigoBarras, f.Codigo }.FirstOrDefault(c => !string.IsNullOrWhiteSpace(c))?.Trim();

    /// <summary>El artículo, la unidad de su código de barras (la caja) si es por la que se ha encontrado, o por qué no se sabe cuál es.</summary>
    public (Producto? Articulo, string? Unidad, string? Motivo) Buscar(FilaTarifa f)
    {
        var barras = CodigosBarras.Claves(f.CodigoBarras).Select(c => _porBarras.TryGetValue(c, out var x) ? x : default).FirstOrDefault(x => x.Articulo is not null);
        var referidos = string.IsNullOrWhiteSpace(f.Referencia) ? [] : _porReferencia[f.Referencia.Trim()].ToList();
        if (referidos.Count == 1)
        {
            return (Articulos[referidos[0]], null, null);
        }

        if (barras.Articulo is not null && (referidos.Count == 0 || referidos.Contains(barras.Articulo.Id)))
        {
            return (barras.Articulo, barras.Unidad, null);
        }

        if (referidos.Count > 1)
        {
            return (null, null, $"Varios artículos tienen la referencia {f.Referencia!.Trim()}: {string.Join(", ", referidos.Take(3).Select(id => Articulos[id].Nombre))}.");
        }

        var codigo = f.Codigo?.Trim();
        return codigo is { Length: > 0 } && _porCodigo.TryGetValue(codigo, out var propio) ? (propio, null, null)
            : CodigoDe(f) is null ? (null, null, "La fila no tiene ningún código.") : (null, null, null);
    }
}
