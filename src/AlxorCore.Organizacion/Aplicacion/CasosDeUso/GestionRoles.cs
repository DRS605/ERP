using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.CasosDeUso;

/// <summary>Permisos efectivos de un rol (predefinido o a medida), resueltos para una empresa.</summary>
public sealed record PermisosRol(string Codigo, string Nombre, IReadOnlyList<string> Permisos);

/// <summary>
/// Resuelve los permisos de un rol por su código, que puede ser uno de los tres predefinidos
/// (propietario, usuario, solo_lectura) o el id de un rol a medida de la empresa.
/// </summary>
public sealed class ResolverRol
{
    private readonly IRepositorioRolesPersonalizados _roles;

    public ResolverRol(IRepositorioRolesPersonalizados roles) => _roles = roles;

    public async Task<Resultado<PermisosRol>> EjecutarAsync(Guid empresaId, string? codigo, CancellationToken ct = default)
    {
        var predefinido = Rol.PorCodigoRol(codigo);
        if (predefinido.EsCorrecto)
        {
            var permisos = Permisos.ConLecturaImplicita(predefinido.Valor.PermisosConcedidos).ToList();
            return Resultado.Ok(new PermisosRol(predefinido.Valor.Codigo, predefinido.Valor.Nombre, permisos));
        }

        if (Guid.TryParse(codigo, out var id))
        {
            var rol = await _roles.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
            if (rol is not null)
            {
                // Lectura implícita: un rol a medida que puede «gestionar» un área puede también leerla.
                return Resultado.Ok(new PermisosRol(rol.Id.ToString(), rol.Nombre, Permisos.ConLecturaImplicita(rol.Permisos).ToList()));
            }
        }

        return Resultado.Fallo<PermisosRol>(Error.Validacion("rol.desconocido", $"El rol «{codigo}» no existe."));
    }
}

/// <summary>Un rol disponible para asignar (predefinido o a medida).</summary>
public sealed record RolDisponibleDto(string Codigo, string Nombre, bool EsSistema, IReadOnlyList<string> Permisos);

/// <summary>Caso de uso: listar los roles asignables de la empresa (predefinidos + a medida).</summary>
public sealed class ListarRoles
{
    private readonly IRepositorioRolesPersonalizados _roles;

    public ListarRoles(IRepositorioRolesPersonalizados roles) => _roles = roles;

    public async Task<IReadOnlyList<RolDisponibleDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var predefinidos = Rol.Todos.Select(r => new RolDisponibleDto(r.Codigo, r.Nombre, true, r.PermisosConcedidos.ToList()));
        var aMedida = (await _roles.ListarPorEmpresaAsync(empresaId, ct).ConfigureAwait(false))
            .OrderBy(r => r.Nombre)
            .Select(r => new RolDisponibleDto(r.Id.ToString(), r.Nombre, false, r.Permisos));
        return predefinidos.Concat(aMedida).ToList();
    }
}

/// <summary>Datos para crear o editar un rol a medida.</summary>
public sealed record DatosRol(string Nombre, IReadOnlyList<string> Permisos);

/// <summary>Caso de uso: crear un rol a medida.</summary>
public sealed class CrearRol
{
    private readonly IRepositorioRolesPersonalizados _roles;
    private readonly IUnidadDeTrabajoOrganizacion _unidad;
    private readonly IReloj _reloj;

    public CrearRol(IRepositorioRolesPersonalizados roles, IUnidadDeTrabajoOrganizacion unidad, IReloj reloj)
    {
        _roles = roles;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<RolDisponibleDto>> EjecutarAsync(Guid empresaId, DatosRol datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var rol = RolPersonalizado.Crear(empresaId, datos.Nombre, datos.Permisos, _reloj);
        if (rol.EsFallo)
        {
            return Resultado.Fallo<RolDisponibleDto>(rol.Error);
        }

        if (await _roles.ExisteNombreAsync(empresaId, rol.Valor.Nombre, null, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<RolDisponibleDto>(Error.Validacion("rol.nombre_duplicado", $"Ya existe un rol «{rol.Valor.Nombre}»."));
        }

        _roles.Agregar(rol.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new RolDisponibleDto(rol.Valor.Id.ToString(), rol.Valor.Nombre, false, rol.Valor.Permisos));
    }
}

/// <summary>Caso de uso: editar un rol a medida.</summary>
public sealed class ActualizarRol
{
    private readonly IRepositorioRolesPersonalizados _roles;
    private readonly IUnidadDeTrabajoOrganizacion _unidad;
    private readonly IReloj _reloj;

    public ActualizarRol(IRepositorioRolesPersonalizados roles, IUnidadDeTrabajoOrganizacion unidad, IReloj reloj)
    {
        _roles = roles;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<RolDisponibleDto>> EjecutarAsync(Guid empresaId, Guid id, DatosRol datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var rol = await _roles.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (rol is null)
        {
            return Resultado.Fallo<RolDisponibleDto>(Error.NoEncontrado("rol.no_encontrado", "No existe ese rol."));
        }

        var nombre = datos.Nombre?.Trim();
        if (!string.IsNullOrWhiteSpace(nombre) && await _roles.ExisteNombreAsync(empresaId, nombre, id, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<RolDisponibleDto>(Error.Validacion("rol.nombre_duplicado", $"Ya existe un rol «{nombre}»."));
        }

        var act = rol.Actualizar(datos.Nombre, datos.Permisos, _reloj);
        if (act.EsFallo)
        {
            return Resultado.Fallo<RolDisponibleDto>(act.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new RolDisponibleDto(rol.Id.ToString(), rol.Nombre, false, rol.Permisos));
    }
}

/// <summary>Caso de uso: eliminar un rol a medida (no se puede si hay miembros con ese rol).</summary>
public sealed class EliminarRol
{
    private readonly IRepositorioRolesPersonalizados _roles;
    private readonly IRepositorioMembresias _membresias;
    private readonly IUnidadDeTrabajoOrganizacion _unidad;

    public EliminarRol(IRepositorioRolesPersonalizados roles, IRepositorioMembresias membresias, IUnidadDeTrabajoOrganizacion unidad)
    {
        _roles = roles;
        _membresias = membresias;
        _unidad = unidad;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var rol = await _roles.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (rol is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("rol.no_encontrado", "No existe ese rol."));
        }

        var miembros = await _membresias.ListarPorEmpresaAsync(empresaId, ct).ConfigureAwait(false);
        if (miembros.Any(m => m.RolCodigo == id.ToString() && m.EstaActiva))
        {
            return Resultado.Fallo(Error.Validacion("rol.en_uso", "No se puede borrar: hay usuarios con este rol. Cámbiales el rol antes."));
        }

        _roles.Eliminar(rol);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
