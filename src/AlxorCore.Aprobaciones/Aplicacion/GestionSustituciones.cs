using AlxorCore.Aprobaciones.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Aprobaciones.Aplicacion;

/// <summary>Datos de una sustitución.</summary>
/// <param name="UsuarioId">El aprobador que se ausenta. Null = quien la registra.</param>
public sealed record SustitucionComando(Guid SustitutoId, DateOnly Desde, DateOnly Hasta, Guid? UsuarioId = null);

/// <summary>Las sustituciones de aprobadores. Cada uno puede registrar la suya, y quien configura las aprobaciones, la de cualquiera.</summary>
public sealed class GestionSustituciones
{
    private readonly IRepositorioSustituciones _sustituciones;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IPermisosUsuario _permisos;
    private readonly IUnidadDeTrabajoAprobaciones _unidad;
    private readonly IReloj _reloj;

    public GestionSustituciones(IRepositorioSustituciones sustituciones, IUsuariosDeEmpresa usuarios, IPermisosUsuario permisos, IUnidadDeTrabajoAprobaciones unidad, IReloj reloj)
    {
        _sustituciones = sustituciones;
        _usuarios = usuarios;
        _permisos = permisos;
        _unidad = unidad;
        _reloj = reloj;
    }

    private bool Configura => _permisos.Tiene(Permisos.AprobacionConfigurar);

    /// <summary>Las vigentes y las que están por empezar.</summary>
    public async Task<IReadOnlyList<SustitucionDto>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await ConNombresAsync(await _sustituciones.DesdeAsync(empresaId, _reloj.Hoy, ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    public async Task<Resultado<SustitucionDto>> CrearAsync(Guid empresaId, SustitucionComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var yo = (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Id ?? Guid.Empty;
        var usuario = comando.UsuarioId is { } u && u != Guid.Empty ? u : yo;
        if (usuario != yo && !Configura)
        {
            return Fallo(Error.Prohibido("aprobacion.sustitucion_ajena", "Solo puedes registrar tu propia sustitución."));
        }

        var con = await _usuarios.ConPermisoAsync(empresaId, Permisos.AprobacionAprobar, ct).ConfigureAwait(false);
        if (con.FirstOrDefault(a => a.Id == comando.SustitutoId) is null && comando.SustitutoId != Guid.Empty)
        {
            return Fallo(Error.Validacion("aprobacion.aprobador_sin_permiso", "El sustituto no tiene permiso para aprobar documentos."));
        }

        await _unidad.BloquearAsync(Turnos.De("sustituciones", empresaId), ct).ConfigureAwait(false);
        var nueva = SustitucionAprobador.Crear(empresaId, usuario, comando.SustitutoId, comando.Desde, comando.Hasta, _reloj);
        if (nueva.EsFallo)
        {
            return Fallo(nueva.Error);
        }

        var otras = await _sustituciones.DesdeAsync(empresaId, _reloj.Hoy, ct).ConfigureAwait(false);
        if (otras.FirstOrDefault(s => s.UsuarioId == usuario && s.Coincide(comando.Desde, comando.Hasta)) is { } otra)
        {
            return Fallo(Error.Conflicto("aprobacion.sustitucion_repetida", $"Ya hay una sustitución de ese aprobador del {otra.Desde:dd/MM/yyyy} al {otra.Hasta:dd/MM/yyyy}."));
        }

        _sustituciones.Agregar(nueva.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok((await ConNombresAsync([nueva.Valor], ct).ConfigureAwait(false))[0]);
    }

    public async Task<Resultado> EliminarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _sustituciones.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } suya)
        {
            return Resultado.Fallo(Error.NoEncontrado("aprobacion.sustitucion_no_encontrada", "La sustitución no existe."));
        }

        if (!Configura && suya.UsuarioId != (await _usuarios.ActualAsync(ct).ConfigureAwait(false)).Id)
        {
            return Resultado.Fallo(Error.Prohibido("aprobacion.sustitucion_ajena", "Solo puedes quitar tu propia sustitución."));
        }

        _sustituciones.Eliminar(suya);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    private async Task<IReadOnlyList<SustitucionDto>> ConNombresAsync(IReadOnlyList<SustitucionAprobador> lista, CancellationToken ct)
    {
        var nombres = await _usuarios.NombresAsync(lista.SelectMany(s => new[] { s.UsuarioId, s.SustitutoId }).ToHashSet(), ct).ConfigureAwait(false);
        var hoy = _reloj.Hoy;
        return lista.OrderBy(s => s.Desde).Select(s => new SustitucionDto(s.Id, s.UsuarioId, nombres.GetValueOrDefault(s.UsuarioId, "Usuario"), s.SustitutoId, nombres.GetValueOrDefault(s.SustitutoId, "Usuario"),
            s.Desde, s.Hasta, s.Vigente(hoy))).ToList();
    }

    private static Resultado<SustitucionDto> Fallo(Error error) => Resultado.Fallo<SustitucionDto>(error);
}
