using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>El artículo o la familia a los que se limita un concepto adicional por defecto, con su nombre para mostrarlo.</summary>
/// <param name="EsFamilia">Es una familia, con sus subfamilias. Si no, un artículo.</param>
public sealed record DestinoDeConcepto(Guid Id, string Nombre, bool EsFamilia);

/// <summary>Los conceptos adicionales por defecto que se limitan a un artículo o a una familia, de ventas y de compras: los comprueba con el catálogo y dice cuáles son de cada artículo.</summary>
public sealed class ConceptosPorArticulo
{
    private readonly IConsultaProductos _productos;
    private readonly IConsultaFamilias _familias;

    public ConceptosPorArticulo(IConsultaProductos productos, IConsultaFamilias familias)
    {
        _productos = productos;
        _familias = familias;
    }

    /// <summary>Comprueba que existen y que están de alta. Los que ya tenía y no cambian se aceptan como están.</summary>
    public async Task<Error?> ComprobarAsync(ArticulosDeConcepto pedidos, ArticulosDeConcepto? actuales, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedidos);
        if (pedidos == actuales)
        {
            return null;
        }

        if (pedidos.ProductoId is { } productoId)
        {
            var articulo = await _productos.ObtenerAsync(productoId, ct).ConfigureAwait(false);
            return articulo is null ? Error.Validacion("cargo.articulo_no_existe", "El artículo indicado no existe.")
                : articulo.Activo ? null : Error.Validacion("cargo.articulo_de_baja", $"«{articulo.Nombre}» está de baja: selecciona otro artículo.");
        }

        if (pedidos.FamiliaId is { } familiaId)
        {
            var familia = await _familias.ObtenerAsync(familiaId, ct).ConfigureAwait(false);
            return familia is null ? Error.Validacion("cargo.familia_no_existe", "La familia indicada no existe.")
                : familia.Activo ? null : Error.Validacion("cargo.familia_de_baja", $"La familia «{familia.Nombre}» está de baja: selecciona otra.");
        }

        return null;
    }

    /// <summary>A qué se limita cada uno, con su nombre. Null = a nada: es de todo el documento.</summary>
    public async Task<IReadOnlyList<DestinoDeConcepto?>> DestinosAsync(IReadOnlyCollection<ArticulosDeConcepto> cuales, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(cuales);
        var ids = cuales.Select(c => c.ProductoId).OfType<Guid>().Distinct().ToList();
        var articulos = ids.Count == 0 ? new Dictionary<Guid, ProductoDto>() : await _productos.ObtenerVariosAsync(ids, ct).ConfigureAwait(false);
        var familias = cuales.Any(c => c.FamiliaId is not null) ? (await _familias.ListarAsync(ct).ConfigureAwait(false)).ToDictionary(f => f.Id) : [];
        return cuales.Select(c => c.ProductoId is { } p ? new DestinoDeConcepto(p, articulos.GetValueOrDefault(p)?.Nombre ?? string.Empty, false)
            : c.FamiliaId is { } f ? new DestinoDeConcepto(f, familias.GetValueOrDefault(f)?.RutaCompleta ?? string.Empty, true) : null).ToList();
    }

    /// <summary>Los de cada uno de esos artículos, en el orden en que se dan. Los artículos sin ninguno no salen.</summary>
    /// <param name="suyos">A qué artículos se limita cada concepto. Los que no se limitan a ninguno no cuentan.</param>
    public static async Task<IReadOnlyDictionary<Guid, IReadOnlyList<T>>> DeCadaUnoAsync<T>(IConsultaProductos productos, IReadOnlyCollection<T> conceptos, Func<T, ArticulosDeConcepto> suyos, IEnumerable<Guid> articulos,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productos);
        ArgumentNullException.ThrowIfNull(suyos);
        var deLinea = conceptos.Where(c => suyos(c).EsDeLinea).ToList();
        var ids = articulos.Distinct().ToList();
        if (deLinea.Count == 0 || ids.Count == 0)
        {
            return new Dictionary<Guid, IReadOnlyList<T>>();
        }

        var familias = deLinea.Exists(c => suyos(c).FamiliaId is not null) ? await productos.FamiliasAsync(ids, ct).ConfigureAwait(false) : new Dictionary<Guid, IReadOnlyList<Guid>>();
        return ids.Select(id => (Id: id, Conceptos: deLinea.Where(c => suyos(c).Incluye(id, familias.GetValueOrDefault(id) ?? [])).ToList())).Where(a => a.Conceptos.Count > 0)
            .ToDictionary(a => a.Id, a => (IReadOnlyList<T>)a.Conceptos);
    }
}
