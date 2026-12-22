using AlxorCore.Nucleo.Dominio;

namespace AlxorCore.Inventario.Dominio;

/// <summary>
/// Dónde se guarda un artículo en un almacén si la entrada no lo dice. La regla es de un artículo o de una familia (vale para
/// los suyos y los de sus subfamilias) y puede ser solo para lo que sirve un proveedor.
/// </summary>
public sealed class UbicacionDefecto : RaizAgregadoEmpresa<Guid>
{
    private UbicacionDefecto() : base(Guid.Empty, Guid.Empty) { }

    private UbicacionDefecto(Guid empresaId, Guid? productoId, Guid? familiaId, Guid almacenId, Guid? proveedorId, Guid ubicacionId)
        : base(Guid.NewGuid(), empresaId)
    {
        ProductoId = productoId;
        FamiliaId = familiaId;
        AlmacenId = almacenId;
        ProveedorId = proveedorId;
        UbicacionId = ubicacionId;
    }

    /// <summary>Artículo al que se aplica. Null si es de una familia.</summary>
    public Guid? ProductoId { get; private set; }

    /// <summary>Familia a la que se aplica. Null si es de un artículo.</summary>
    public Guid? FamiliaId { get; private set; }

    public Guid AlmacenId { get; private set; }

    /// <summary>Proveedor al que se aplica. Null = venga de quien venga.</summary>
    public Guid? ProveedorId { get; private set; }

    public Guid UbicacionId { get; private set; }

    public static UbicacionDefecto DeArticulo(Guid empresaId, Guid productoId, Guid almacenId, Guid? proveedorId, Guid ubicacionId) =>
        new(empresaId, productoId, null, almacenId, proveedorId, ubicacionId);

    public static UbicacionDefecto DeFamilia(Guid empresaId, Guid familiaId, Guid almacenId, Guid? proveedorId, Guid ubicacionId) =>
        new(empresaId, null, familiaId, almacenId, proveedorId, ubicacionId);

    public void CambiarUbicacion(Guid ubicacionId) => UbicacionId = ubicacionId;

    /// <summary>
    /// La que manda entre varias del mismo almacén: la del artículo antes que las de sus familias, la familia más cercana antes
    /// que las de arriba y, en cada una, la del proveedor antes que la general.
    /// </summary>
    /// <param name="familias">La familia del artículo y las de encima, de la más cercana a la principal.</param>
    public static UbicacionDefecto? Elegir(IEnumerable<UbicacionDefecto> reglas, Guid productoId, IReadOnlyList<Guid> familias, Guid? proveedorId)
    {
        ArgumentNullException.ThrowIfNull(reglas);
        ArgumentNullException.ThrowIfNull(familias);
        var distancia = new Dictionary<Guid, int>();
        foreach (var f in familias)
        {
            distancia.TryAdd(f, distancia.Count + 1);
        }

        return reglas
            .Where(r => r.ProveedorId is null || r.ProveedorId == proveedorId)
            .Select(r => (Regla: r, Distancia: r.ProductoId == productoId ? 0 : r.FamiliaId is { } f && distancia.TryGetValue(f, out var d) ? d : int.MaxValue))
            .Where(r => r.Distancia < int.MaxValue)
            .OrderBy(r => r.Distancia).ThenBy(r => r.Regla.ProveedorId is null ? 1 : 0)
            .Select(r => r.Regla)
            .FirstOrDefault();
    }
}
