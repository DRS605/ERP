using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.CasosDeUso;

/// <summary>Vista de una membresía (usuario + rol dentro de una empresa).</summary>
public sealed record MembresiaDto(Guid UsuarioId, string RolCodigo, string RolNombre, string Estado);

/// <summary>Caso de uso: listar las membresías de una empresa.</summary>
public sealed class ListarMembresias
{
    private readonly IRepositorioMembresias _membresias;
    private readonly IRepositorioRolesPersonalizados _roles;

    public ListarMembresias(IRepositorioMembresias membresias, IRepositorioRolesPersonalizados roles)
    {
        _membresias = membresias;
        _roles = roles;
    }

    public async Task<IReadOnlyList<MembresiaDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var membresias = await _membresias.ListarPorEmpresaAsync(empresaId, ct).ConfigureAwait(false);
        var aMedida = (await _roles.ListarPorEmpresaAsync(empresaId, ct).ConfigureAwait(false))
            .ToDictionary(r => r.Id.ToString(), r => r.Nombre, StringComparer.Ordinal);
        return membresias
            .Select(m => new MembresiaDto(m.UsuarioId, m.RolCodigo, NombreRol(m.RolCodigo, aMedida), m.Estado.ToString()))
            .ToList();
    }

    private static string NombreRol(string codigo, Dictionary<string, string> aMedida)
    {
        var rol = Rol.PorCodigoRol(codigo);
        if (rol.EsCorrecto)
        {
            return rol.Valor.Nombre;
        }

        return aMedida.TryGetValue(codigo, out var nombre) ? nombre : codigo;
    }
}

/// <summary>Caso de uso: dar de alta (o reactivar) la membresía de un usuario en una empresa con un rol.</summary>
public sealed class AgregarMembresia
{
    private readonly IRepositorioMembresias _membresias;
    private readonly IUnidadDeTrabajoOrganizacion _unidadDeTrabajo;
    private readonly ResolverRol _resolverRol;
    private readonly IReloj _reloj;

    public AgregarMembresia(IRepositorioMembresias membresias, IUnidadDeTrabajoOrganizacion unidadDeTrabajo, ResolverRol resolverRol, IReloj reloj)
    {
        _membresias = membresias;
        _unidadDeTrabajo = unidadDeTrabajo;
        _resolverRol = resolverRol;
        _reloj = reloj;
    }

    public async Task<Resultado<MembresiaDto>> EjecutarAsync(Guid empresaId, Guid usuarioId, string? rolCodigo, CancellationToken ct = default)
    {
        var rol = await _resolverRol.EjecutarAsync(empresaId, rolCodigo, ct).ConfigureAwait(false);
        if (rol.EsFallo)
        {
            return Resultado.Fallo<MembresiaDto>(rol.Error);
        }

        var existente = await _membresias.ObtenerAsync(usuarioId, empresaId, ct).ConfigureAwait(false);
        if (existente is not null)
        {
            if (existente.EstaActiva)
            {
                return Resultado.Fallo<MembresiaDto>(Error.Conflicto("membresia.ya_existe", "El usuario ya es miembro de la empresa."));
            }

            existente.Reactivar();
            existente.CambiarRolCodigo(rol.Valor.Codigo);
            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
            return Resultado.Ok(new MembresiaDto(usuarioId, rol.Valor.Codigo, rol.Valor.Nombre, existente.Estado.ToString()));
        }

        var membresia = Membresia.Crear(usuarioId, empresaId, rol.Valor.Codigo, _reloj);
        _membresias.Agregar(membresia);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new MembresiaDto(usuarioId, rol.Valor.Codigo, rol.Valor.Nombre, membresia.Estado.ToString()));
    }
}

/// <summary>Caso de uso: cambiar el rol de un miembro de la empresa.</summary>
public sealed class CambiarRolMembresia
{
    private readonly IRepositorioMembresias _membresias;
    private readonly IUnidadDeTrabajoOrganizacion _unidadDeTrabajo;
    private readonly ResolverRol _resolverRol;

    public CambiarRolMembresia(IRepositorioMembresias membresias, IUnidadDeTrabajoOrganizacion unidadDeTrabajo, ResolverRol resolverRol)
    {
        _membresias = membresias;
        _unidadDeTrabajo = unidadDeTrabajo;
        _resolverRol = resolverRol;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid usuarioId, string? rolCodigo, CancellationToken ct = default)
    {
        var rol = await _resolverRol.EjecutarAsync(empresaId, rolCodigo, ct).ConfigureAwait(false);
        if (rol.EsFallo)
        {
            return Resultado.Fallo(rol.Error);
        }

        var membresia = await _membresias.ObtenerAsync(usuarioId, empresaId, ct).ConfigureAwait(false);
        if (membresia is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("membresia.no_encontrada", "El usuario no es miembro de la empresa."));
        }

        membresia.CambiarRolCodigo(rol.Valor.Codigo);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>Caso de uso: revocar el acceso de un miembro a la empresa.</summary>
public sealed class RevocarMembresia
{
    private readonly IRepositorioMembresias _membresias;
    private readonly IUnidadDeTrabajoOrganizacion _unidadDeTrabajo;

    public RevocarMembresia(IRepositorioMembresias membresias, IUnidadDeTrabajoOrganizacion unidadDeTrabajo)
    {
        _membresias = membresias;
        _unidadDeTrabajo = unidadDeTrabajo;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid usuarioId, CancellationToken ct = default)
    {
        var membresia = await _membresias.ObtenerAsync(usuarioId, empresaId, ct).ConfigureAwait(false);
        if (membresia is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("membresia.no_encontrada", "El usuario no es miembro de la empresa."));
        }

        membresia.Revocar();
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
