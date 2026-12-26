using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Quién está haciendo algo, y quiénes lo pueden hacer.</summary>
public interface IUsuariosDeEmpresa
{
    /// <summary>Quien hace la petición. Si la hace el programa solo, sin identificador.</summary>
    Task<Autor> ActualAsync(CancellationToken ct = default);

    /// <summary>Los usuarios que pueden entrar en la empresa, por su nombre.</summary>
    Task<IReadOnlyList<Autor>> ActivosAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Los usuarios activos de la empresa que tienen un permiso, por su nombre.</summary>
    Task<IReadOnlyList<Autor>> ConPermisoAsync(Guid empresaId, string permiso, CancellationToken ct = default);

    /// <summary>Cómo se llaman unos usuarios, aunque ya no puedan entrar en la empresa.</summary>
    Task<IReadOnlyDictionary<Guid, string>> NombresAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
}
