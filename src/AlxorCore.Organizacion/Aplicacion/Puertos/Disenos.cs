using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.Puertos;

/// <summary>Un diseño de impreso, sin su contenido.</summary>
public sealed record DisenoResumen(Guid Id, TipoDocumento Documento, string Nombre, bool Correcto, int Version, string? CambiadoPor, DateTimeOffset ActualizadoEn);

/// <summary>Una versión guardada, sin su contenido.</summary>
public sealed record VersionDisenoResumen(int Numero, string? Nota, string? GuardadoPor, DateTimeOffset GuardadoEn);

/// <summary>Una imagen de los impresos, sin su contenido. Las medidas, en píxeles.</summary>
public sealed record ImagenImpresoResumen(Guid Id, string Nombre, string Tipo, int Tamano, int Ancho, int Alto, DateTimeOffset CreadoEn);

/// <summary>Repositorio de los diseños de impresos: sus versiones, a qué se asignan y sus imágenes.</summary>
public interface IRepositorioDisenos
{
    void Agregar(DisenoImpreso diseno);

    void Eliminar(DisenoImpreso diseno);

    Task<DisenoImpreso?> ObtenerAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<DisenoResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Si ya hay otro que se llama así entre los del mismo documento, sin mirar mayúsculas.</summary>
    Task<bool> HayOtroAsync(Guid empresaId, TipoDocumento documento, string nombre, Guid? exceptoId, CancellationToken ct = default);

    void Agregar(VersionDiseno version);

    /// <summary>De la última a la primera.</summary>
    Task<IReadOnlyList<VersionDisenoResumen>> VersionesAsync(Guid disenoId, CancellationToken ct = default);

    Task<VersionDiseno?> VersionAsync(Guid disenoId, int numero, CancellationToken ct = default);

    /// <summary>Borra las anteriores a ese número.</summary>
    Task PodarVersionesAsync(Guid disenoId, int anterioresA, CancellationToken ct = default);

    void Agregar(AsignacionDiseno asignacion);

    void Eliminar(AsignacionDiseno asignacion);

    /// <param name="documento">Null = las de todos.</param>
    Task<IReadOnlyList<AsignacionDiseno>> AsignacionesAsync(Guid empresaId, TipoDocumento? documento = null, CancellationToken ct = default);

    void Agregar(ImagenImpreso imagen);

    void Eliminar(ImagenImpreso imagen);

    Task<ImagenImpreso?> ImagenAsync(Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<ImagenImpresoResumen>> ImagenesAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>El contenido de esas imágenes. Las que ya no existen no vienen.</summary>
    Task<IReadOnlyDictionary<Guid, byte[]>> ContenidosAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>Cómo se llaman los diseños que usan esa imagen.</summary>
    Task<IReadOnlyList<string>> DisenosConImagenAsync(Guid empresaId, Guid imagenId, CancellationToken ct = default);
}
