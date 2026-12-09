using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Seguridad;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Organizacion.Aplicacion.CasosDeUso;

/// <summary>
/// Caso de uso: seleccionar la empresa activa. Verifica que el usuario tiene una membresía activa
/// en esa empresa y emite un nuevo token con el alcance de la empresa (empresa, rol y permisos),
/// que el resto de módulos usarán para autorizar y aislar los datos.
/// </summary>
public sealed class SeleccionarEmpresa
{
    private readonly IRepositorioMembresias _membresias;
    private readonly IRepositorioEmpresas _empresas;
    private readonly IProveedorTokens _tokens;
    private readonly ResolverRol _resolverRol;

    public SeleccionarEmpresa(IRepositorioMembresias membresias, IRepositorioEmpresas empresas, IProveedorTokens tokens, ResolverRol resolverRol)
    {
        _membresias = membresias;
        _empresas = empresas;
        _tokens = tokens;
        _resolverRol = resolverRol;
    }

    public async Task<Resultado<ResultadoSeleccionEmpresa>> EjecutarAsync(
        IdentidadUsuario usuario,
        Guid empresaId,
        bool dobleFactorActivo = true,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(usuario);

        var membresia = await _membresias.ObtenerAsync(usuario.Id, empresaId, ct).ConfigureAwait(false);
        if (membresia is null || !membresia.EstaActiva)
        {
            return Resultado.Fallo<ResultadoSeleccionEmpresa>(
                Error.Prohibido("empresa.sin_acceso", "No tienes acceso a esa empresa."));
        }

        var empresa = await _empresas.ObtenerPorIdAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<ResultadoSeleccionEmpresa>(
                Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        // Política de cumplimiento: si la empresa exige 2FA, el usuario debe tenerlo activo para entrar.
        if (empresa.ExigirDobleFactor && !dobleFactorActivo)
        {
            return Resultado.Fallo<ResultadoSeleccionEmpresa>(
                Error.Prohibido("empresa.exige_2fa", "Esta empresa exige la verificación en dos pasos. Actívala en tu perfil antes de entrar."));
        }

        var rol = await _resolverRol.EjecutarAsync(empresaId, membresia.RolCodigo, ct).ConfigureAwait(false);
        if (rol.EsFallo)
        {
            return Resultado.Fallo<ResultadoSeleccionEmpresa>(rol.Error);
        }

        var permisos = rol.Valor.Permisos.ToList();
        var alcance = new AlcanceEmpresa(empresaId, empresa.GrupoId, rol.Valor.Codigo, permisos);
        var token = _tokens.GenerarToken(usuario, alcance);

        return Resultado.Ok(new ResultadoSeleccionEmpresa(
            token.Token,
            token.ExpiraEn,
            empresaId,
            rol.Valor.Codigo,
            permisos));
    }
}
