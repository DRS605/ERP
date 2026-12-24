using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Congela al emitir la comisión de cada línea de una factura: la regla del comercial que toca a su cliente y a la
/// familia del artículo (o a una familia superior), la que tenga puesta el artículo o la general. Así, cambiar después las
/// comisiones no cambia lo que ya se vendió.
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

        var articulos = new Dictionary<Guid, DatosComision>();
        foreach (var productoId in factura.Lineas.Where(l => l.ProductoId is not null).Select(l => l.ProductoId!.Value).Distinct())
        {
            articulos[productoId] = await DatosDeAsync(productoId, productos, familias, ct).ConfigureAwait(false);
        }

        // La regla de un cliente es la del que recibe lo vendido, aunque se facture a otro. Los cargos van con lo demás si todo es para el mismo.
        var recibe = factura.Lineas.Select(l => l.EntregadoAId).OfType<Guid>().Distinct().ToList() is [var uno] ? uno : factura.ClienteId;
        factura.FijarComisiones(l =>
        {
            // El cargo o el abono de una línea va con la misma que ella.
            var de = l.CargoDeLineaId is { } suya ? factura.Lineas.First(x => x.Id == suya) : l;
            return Comision(comercial, de.EntregadoAId ?? (de.ProductoId is null ? recibe : factura.ClienteId), de.ProductoId, articulos);
        });
    }

    private static decimal Comision(Comercial comercial, Guid? clienteId, Guid? productoId, Dictionary<Guid, DatosComision> articulos)
    {
        var articulo = productoId is { } p ? articulos.GetValueOrDefault(p) : null;
        return comercial.ComisionPara(clienteId, articulo?.Familias ?? [], articulo?.Propia).Porcentaje;
    }

    /// <summary>
    /// Rectificativa: cada línea conserva el % de la que corrige o, si no se sabe cuál es, el que tuvo su artículo; una línea nueva
    /// toma la regla del comercial. Sin comercial, no hay comisión.
    /// </summary>
    /// <param name="corrige">Las facturas que corrige y las rectificativas que ya les habían añadido líneas.</param>
    public static async Task FijarComoAsync(Factura rectificativa, IReadOnlyList<Factura> corrige, Comercial? comercial, IConsultaProductos productos, IConsultaFamilias? familias,
        CancellationToken ct)
    {
        if (rectificativa.ComercialId is null)
        {
            rectificativa.FijarComisiones(_ => null);
            return;
        }

        var lineas = corrige.SelectMany(f => f.Lineas).ToList();
        var deLinea = lineas.ToDictionary(l => l.Id, l => l.PorcentajeComision);
        var deOriginal = lineas
            .Where(l => l.ProductoId is not null && l.PorcentajeComision is not null)
            .GroupBy(l => l.ProductoId!.Value)
            .ToDictionary(g => g.Key, g => g.First().PorcentajeComision!.Value);
        var general = lineas.Find(l => l.ProductoId is null && l.PorcentajeComision is not null)?.PorcentajeComision;

        var articulos = new Dictionary<Guid, DatosComision>();
        if (comercial is not null)
        {
            foreach (var productoId in rectificativa.Lineas.Where(l => l.ProductoId is { } p && !deOriginal.ContainsKey(p)).Select(l => l.ProductoId!.Value).Distinct())
            {
                articulos[productoId] = await DatosDeAsync(productoId, productos, familias, ct).ConfigureAwait(false);
            }
        }

        rectificativa.FijarComisiones(l =>
        {
            if (l.RectificaLineaId is { } suya && deLinea.TryGetValue(suya, out var exacto))
            {
                return exacto;
            }

            if (l.ProductoId is { } p && deOriginal.TryGetValue(p, out var pct))
            {
                return pct;
            }

            if (l.ProductoId is null && general is not null)
            {
                return general;
            }

            return comercial is null ? null : Comision(comercial, l.EntregadoAId ?? rectificativa.ClienteId, l.ProductoId, articulos);
        });
    }

    /// <summary>Lo que cuenta de un artículo para su comisión.</summary>
    /// <param name="Familias">Su familia seguida de sus familias superiores (vacía si no tiene).</param>
    /// <param name="Propia">La comisión que tiene puesta él o su familia. Null = ninguna.</param>
    internal sealed record DatosComision(IReadOnlyList<Guid> Familias, decimal? Propia);

    internal static async Task<DatosComision> DatosDeAsync(Guid productoId, IConsultaProductos productos, IConsultaFamilias? familias, CancellationToken ct)
    {
        var producto = await productos.ObtenerAsync(productoId, ct).ConfigureAwait(false);
        var propia = producto?.ComisionVenta;
        if (producto?.FamiliaId is not { } familiaId)
        {
            return new DatosComision([], propia);
        }

        var cadena = new List<Guid> { familiaId };
        if (familias is null)
        {
            return new DatosComision(cadena, propia);
        }

        var actual = await familias.ObtenerAsync(familiaId, ct).ConfigureAwait(false);
        propia ??= actual?.Efectivos.ComisionVenta;
        for (var i = 0; i < ProfundidadMaxima && actual?.PadreId is { } padre && !cadena.Contains(padre); i++)
        {
            cadena.Add(padre);
            actual = await familias.ObtenerAsync(padre, ct).ConfigureAwait(false);
        }

        return new DatosComision(cadena, propia);
    }
}
