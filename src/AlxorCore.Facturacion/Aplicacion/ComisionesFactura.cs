using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Congela al emitir la comisión de cada línea de una factura: la regla del comercial que toca a su cliente y a la
/// familia del artículo (o a una familia superior). Así, cambiar después las comisiones del comercial no cambia lo
/// que ya se vendió.
/// </summary>
internal static class ComisionesFactura
{
    /// <summary>Profundidad máxima que se sube por el árbol de familias (también corta un ciclo mal guardado).</summary>
    private const int ProfundidadMaxima = 20;

    public static async Task FijarAsync(Factura factura, Comercial? comercial, IConsultaProductos productos, IConsultaFamilias? familias, CancellationToken ct)
    {
        if (comercial is null || factura.ComercialId is null)
        {
            factura.FijarComisiones(_ => null);
            return;
        }

        var cadenas = new Dictionary<Guid, IReadOnlyList<Guid>>();
        foreach (var productoId in factura.Lineas.Where(l => l.ProductoId is not null).Select(l => l.ProductoId!.Value).Distinct())
        {
            cadenas[productoId] = await FamiliasDeAsync(productoId, productos, familias, ct).ConfigureAwait(false);
        }

        factura.FijarComisiones(l =>
            comercial.ComisionPara(factura.ClienteId, l.ProductoId is { } p && cadenas.TryGetValue(p, out var cadena) ? cadena : []).Porcentaje);
    }

    /// <summary>
    /// Rectificativa: cada línea conserva el % con el que se vendió el artículo en la factura original; una línea nueva
    /// toma la regla del comercial de la original. Sin comercial en la original, no hay comisión.
    /// </summary>
    public static async Task FijarComoAsync(Factura rectificativa, Factura original, Comercial? comercial, IConsultaProductos productos, IConsultaFamilias? familias,
        CancellationToken ct)
    {
        if (original.ComercialId is null)
        {
            rectificativa.FijarComisiones(_ => null);
            return;
        }

        var deOriginal = original.Lineas
            .Where(l => l.ProductoId is not null && l.PorcentajeComision is not null)
            .GroupBy(l => l.ProductoId!.Value)
            .ToDictionary(g => g.Key, g => g.First().PorcentajeComision!.Value);
        var general = original.Lineas.FirstOrDefault(l => l.ProductoId is null && l.PorcentajeComision is not null)?.PorcentajeComision;

        var cadenas = new Dictionary<Guid, IReadOnlyList<Guid>>();
        if (comercial is not null)
        {
            foreach (var productoId in rectificativa.Lineas.Where(l => l.ProductoId is { } p && !deOriginal.ContainsKey(p)).Select(l => l.ProductoId!.Value).Distinct())
            {
                cadenas[productoId] = await FamiliasDeAsync(productoId, productos, familias, ct).ConfigureAwait(false);
            }
        }

        rectificativa.FijarComisiones(l =>
        {
            if (l.ProductoId is { } p && deOriginal.TryGetValue(p, out var pct))
            {
                return pct;
            }

            if (l.ProductoId is null && general is not null)
            {
                return general;
            }

            return comercial?.ComisionPara(original.ClienteId, l.ProductoId is { } q && cadenas.TryGetValue(q, out var cadena) ? cadena : []).Porcentaje;
        });
    }

    /// <summary>Familia del artículo seguida de sus familias superiores (vacía si no tiene familia).</summary>
    internal static async Task<IReadOnlyList<Guid>> FamiliasDeAsync(Guid productoId, IConsultaProductos productos, IConsultaFamilias? familias, CancellationToken ct)
    {
        var producto = await productos.ObtenerAsync(productoId, ct).ConfigureAwait(false);
        if (producto?.FamiliaId is not { } familiaId)
        {
            return [];
        }

        var cadena = new List<Guid> { familiaId };
        if (familias is null)
        {
            return cadena;
        }

        var actual = familiaId;
        for (var i = 0; i < ProfundidadMaxima; i++)
        {
            var padre = (await familias.ObtenerAsync(actual, ct).ConfigureAwait(false))?.PadreId;
            if (padre is not { } p || cadena.Contains(p))
            {
                break;
            }

            cadena.Add(p);
            actual = p;
        }

        return cadena;
    }
}
