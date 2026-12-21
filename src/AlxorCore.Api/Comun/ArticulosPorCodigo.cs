using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;

namespace AlxorCore.Api.Comun;

/// <summary>
/// Artículos del grupo por el código que traen los ficheros: el de barras (de la unidad o de sus envases, con sus
/// unidades base) o, si ninguno lo tiene, el código del artículo.
/// </summary>
internal sealed class ArticulosPorCodigo
{
    private readonly Dictionary<string, (ProductoDto Producto, decimal Factor)> _porBarras = new(StringComparer.Ordinal);
    private readonly Dictionary<string, ProductoDto> _porCodigo = new(StringComparer.OrdinalIgnoreCase);

    public ArticulosPorCodigo(IEnumerable<ProductoDto> articulos)
    {
        foreach (var p in articulos)
        {
            Agregar(p);
        }
    }

    public void Agregar(ProductoDto p)
    {
        foreach (var c in p.CodigosBarras ?? [])
        {
            foreach (var clave in CodigosBarras.Claves(c.Codigo))
            {
                _porBarras.TryAdd(clave, (p, c.Factor));
            }
        }

        if (!string.IsNullOrWhiteSpace(p.Referencia))
        {
            _porCodigo.TryAdd(p.Referencia.Trim(), p);
        }
    }

    public (ProductoDto Producto, decimal Factor)? Buscar(string codigo)
    {
        foreach (var clave in CodigosBarras.Claves(codigo))
        {
            if (_porBarras.TryGetValue(clave, out var leido))
            {
                return leido;
            }
        }

        return _porCodigo.TryGetValue(codigo.Trim(), out var p) ? (p, 1m) : null;
    }
}
