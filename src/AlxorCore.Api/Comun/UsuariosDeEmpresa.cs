using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Identidad.Aplicacion.Puertos;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;

namespace AlxorCore.Api.Comun;

/// <summary>Quién hace la petición y quiénes pueden entrar en la empresa, con su nombre: los usuarios son de un módulo y las empresas, de otro.</summary>
public sealed class UsuariosDeEmpresa : IUsuariosDeEmpresa
{
    /// <summary>Quien firma lo que hace el programa sin que nadie se lo pida.</summary>
    private const string Programa = "Core Evolution";

    private readonly IContextoEmpresa _contexto;
    private readonly IConsultaUsuarios _usuarios;
    private readonly ListarMembresias _membresias;
    private Autor? _actual;

    public UsuariosDeEmpresa(IContextoEmpresa contexto, IConsultaUsuarios usuarios, ListarMembresias membresias)
    {
        _contexto = contexto;
        _usuarios = usuarios;
        _membresias = membresias;
    }

    public async Task<Autor> ActualAsync(CancellationToken ct = default) =>
        _actual ??= _contexto.UsuarioId is not { } id ? new Autor(null, Programa)
            : await NombresAsync([id], ct).ConfigureAwait(false) is [var suyo, ..] ? suyo : new Autor(id, "Usuario");

    public async Task<IReadOnlyList<Autor>> ActivosAsync(Guid empresaId, CancellationToken ct = default) =>
        await NombresAsync((await _membresias.EjecutarAsync(empresaId, ct).ConfigureAwait(false)).Where(m => m.Estado == "Activa").Select(m => m.UsuarioId).ToList(), ct).ConfigureAwait(false);

    private async Task<IReadOnlyList<Autor>> NombresAsync(IReadOnlyList<Guid> ids, CancellationToken ct) =>
        ids.Count == 0 ? [] : (await _usuarios.ListarResumenesAsync(ids, ct).ConfigureAwait(false)).Select(u => new Autor(u.Id, string.IsNullOrWhiteSpace(u.Nombre) ? u.Email : u.Nombre))
            .OrderBy(a => a.Nombre, StringComparer.Ordinal).ToList();
}
