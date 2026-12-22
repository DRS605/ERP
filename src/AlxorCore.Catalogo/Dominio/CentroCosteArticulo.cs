using AlxorCore.Nucleo.Dominio;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>
/// Centro de coste al que va por defecto lo que se vende, se compra o se consume de un artículo o de una familia, en <b>una
/// empresa</b>: los artículos son del grupo y los centros, de cada empresa.
/// </summary>
public sealed class CentroCosteArticulo : RaizAgregadoEmpresa<Guid>
{
    private CentroCosteArticulo(Guid id)
        : base(id, Guid.Empty)
    {
    }

    private CentroCosteArticulo(Guid empresaId, Guid? productoId, Guid? familiaId, Guid centroCosteId)
        : base(Guid.NewGuid(), empresaId)
    {
        ProductoId = productoId;
        FamiliaId = familiaId;
        CentroCosteId = centroCosteId;
    }

    /// <summary>Artículo del que es. Null si es de una familia.</summary>
    public Guid? ProductoId { get; private set; }

    /// <summary>Familia de la que es. Null si es de un artículo.</summary>
    public Guid? FamiliaId { get; private set; }

    public Guid CentroCosteId { get; private set; }

    public static CentroCosteArticulo DeArticulo(Guid empresaId, Guid productoId, Guid centroCosteId) => new(empresaId, productoId, null, centroCosteId);

    public static CentroCosteArticulo DeFamilia(Guid empresaId, Guid familiaId, Guid centroCosteId) => new(empresaId, null, familiaId, centroCosteId);

    public void Cambiar(Guid centroCosteId) => CentroCosteId = centroCosteId;
}
