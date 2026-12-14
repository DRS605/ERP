using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.CasosDeUso;

/// <summary>
/// Vista de informe tal como la ve la interfaz: identidad, nombre, disposición serializada y marcas
/// de si es compartida (plantilla de empresa), predeterminada y si pertenece al usuario actual.
/// </summary>
public sealed record VistaInformeDto(
    Guid Id,
    string Pantalla,
    string Nombre,
    string ConfiguracionJson,
    bool Compartida,
    bool Predeterminada,
    bool Mia,
    DateTimeOffset ActualizadoEn);

/// <summary>
/// Caso de uso de <b>vistas de informe</b> guardadas: listar las visibles para un usuario (sus
/// privadas + las plantillas de empresa), crear, actualizar y eliminar. Compartir (crear/editar/borrar
/// una plantilla de empresa) requiere permiso de administración, que el llamador resuelve.
/// </summary>
public sealed class GestionVistasInforme
{
    private readonly IRepositorioVistasInforme _repositorio;
    private readonly IUnidadDeTrabajoOrganizacion _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public GestionVistasInforme(IRepositorioVistasInforme repositorio, IUnidadDeTrabajoOrganizacion unidadDeTrabajo, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    /// <summary>Vistas visibles para el usuario en una pantalla: las suyas privadas y las plantillas de empresa.</summary>
    public async Task<IReadOnlyList<VistaInformeDto>> ListarAsync(Guid empresaId, Guid usuarioId, string? pantalla, CancellationToken ct = default)
    {
        var clave = (pantalla ?? string.Empty).Trim();
        if (clave.Length == 0)
        {
            return Array.Empty<VistaInformeDto>();
        }

        var vistas = await _repositorio.ListarVisiblesAsync(empresaId, usuarioId, clave, ct).ConfigureAwait(false);
        return vistas
            .OrderByDescending(v => v.EsCompartida) // plantillas de empresa primero
            .ThenBy(v => v.Nombre, StringComparer.CurrentCultureIgnoreCase)
            .Select(v => AMapa(v, usuarioId))
            .ToList();
    }

    /// <summary>Crea una vista: privada del usuario, o plantilla de empresa compartida si <paramref name="compartir"/>.</summary>
    public async Task<Resultado<VistaInformeDto>> CrearAsync(
        Guid grupoId, Guid empresaId, Guid usuarioId, string? pantalla, string? nombre, string? configuracionJson,
        bool compartir, bool predeterminada, bool puedeCompartir, CancellationToken ct = default)
    {
        if (compartir && !puedeCompartir)
        {
            return Resultado.Fallo<VistaInformeDto>(Error.Prohibido("vista.sin_permiso_compartir", "No tienes permiso para publicar plantillas de empresa."));
        }

        var creacion = compartir
            ? VistaInforme.CrearCompartida(grupoId, empresaId, usuarioId, pantalla, nombre, configuracionJson, _reloj)
            : VistaInforme.CrearPrivada(grupoId, empresaId, usuarioId, pantalla, nombre, configuracionJson, predeterminada, _reloj);
        if (creacion.EsFallo)
        {
            return Resultado.Fallo<VistaInformeDto>(creacion.Error);
        }

        var vista = creacion.Valor;
        if (!compartir && predeterminada)
        {
            await QuitarPredeterminadaOtrasAsync(empresaId, usuarioId, vista.Pantalla, null, ct).ConfigureAwait(false);
        }

        _repositorio.Agregar(vista);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(AMapa(vista, usuarioId));
    }

    /// <summary>Actualiza nombre, disposición y marca de predeterminada de una vista.</summary>
    public async Task<Resultado<VistaInformeDto>> ActualizarAsync(
        Guid id, Guid usuarioId, bool puedeCompartir, string? nombre, string? configuracionJson, bool predeterminada, CancellationToken ct = default)
    {
        var vista = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (vista is null)
        {
            return Resultado.Fallo<VistaInformeDto>(Error.NoEncontrado("vista.no_encontrada", "La vista no existe."));
        }

        var permiso = Autorizar(vista, usuarioId, puedeCompartir);
        if (permiso.EsFallo)
        {
            return Resultado.Fallo<VistaInformeDto>(permiso.Error);
        }

        var r = vista.Actualizar(nombre, configuracionJson, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<VistaInformeDto>(r.Error);
        }

        if (!vista.EsCompartida)
        {
            if (predeterminada)
            {
                await QuitarPredeterminadaOtrasAsync(vista.EmpresaId, usuarioId, vista.Pantalla, vista.Id, ct).ConfigureAwait(false);
            }

            vista.MarcarPredeterminada(predeterminada, _reloj);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(AMapa(vista, usuarioId));
    }

    /// <summary>Elimina una vista (propia privada, o plantilla de empresa si se tiene permiso).</summary>
    public async Task<Resultado> EliminarAsync(Guid id, Guid usuarioId, bool puedeCompartir, CancellationToken ct = default)
    {
        var vista = await _repositorio.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (vista is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("vista.no_encontrada", "La vista no existe."));
        }

        var permiso = Autorizar(vista, usuarioId, puedeCompartir);
        if (permiso.EsFallo)
        {
            return permiso;
        }

        _repositorio.Eliminar(vista);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    private static Resultado Autorizar(VistaInforme vista, Guid usuarioId, bool puedeCompartir)
    {
        if (vista.EsCompartida)
        {
            return puedeCompartir
                ? Resultado.Ok()
                : Resultado.Fallo(Error.Prohibido("vista.sin_permiso_compartir", "No tienes permiso para gestionar plantillas de empresa."));
        }

        return vista.UsuarioId == usuarioId
            ? Resultado.Ok()
            : Resultado.Fallo(Error.Prohibido("vista.ajena", "No puedes modificar una vista de otro usuario."));
    }

    private async Task QuitarPredeterminadaOtrasAsync(Guid empresaId, Guid usuarioId, string pantalla, Guid? exceptoId, CancellationToken ct)
    {
        var privadas = await _repositorio.ListarPrivadasAsync(empresaId, usuarioId, pantalla, ct).ConfigureAwait(false);
        foreach (var otra in privadas)
        {
            if (otra.EsPredeterminada && otra.Id != exceptoId)
            {
                otra.MarcarPredeterminada(false, _reloj);
            }
        }
    }

    private static VistaInformeDto AMapa(VistaInforme v, Guid usuarioId) => new(
        v.Id, v.Pantalla, v.Nombre, v.ConfiguracionJson, v.EsCompartida, v.EsPredeterminada, v.UsuarioId == usuarioId, v.ActualizadoEn);
}
