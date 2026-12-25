using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Quién está haciendo algo, y quiénes lo pueden hacer.</summary>
public interface IUsuariosDeEmpresa
{
    /// <summary>Quien hace la petición. Si la hace el programa solo, sin identificador.</summary>
    Task<Autor> ActualAsync(CancellationToken ct = default);

    /// <summary>Los usuarios que pueden entrar en la empresa, por su nombre.</summary>
    Task<IReadOnlyList<Autor>> ActivosAsync(Guid empresaId, CancellationToken ct = default);
}
