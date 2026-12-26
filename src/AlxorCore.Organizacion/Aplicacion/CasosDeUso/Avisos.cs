using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.CasosDeUso;

/// <summary>Datos para enviar un aviso interno (el remitente se toma del usuario autenticado).</summary>
public sealed record EnviarAvisoComando(
    Guid ParaUsuarioId,
    string Asunto,
    string Mensaje,
    PrioridadAviso Prioridad = PrioridadAviso.Normal,
    string? RefTipo = null,
    string? RefId = null,
    string? RefTexto = null,
    string? RefRuta = null);

/// <summary>Aviso interno tal como lo ve la interfaz (sin resolver nombres; eso lo hace la capa API).</summary>
public sealed record AvisoDto(
    Guid Id,
    Guid DeUsuarioId,
    Guid ParaUsuarioId,
    string Asunto,
    string Mensaje,
    string Prioridad,
    string? RefTipo,
    string? RefId,
    string? RefTexto,
    string? RefRuta,
    Guid? LoteId,
    string? DestinoEtiqueta,
    Guid HiloId,
    bool Leido,
    DateTimeOffset CreadoEn);

/// <summary>Los avisos que recibe un usuario por correo: su elección (null si sigue la de la empresa) y la de la empresa.</summary>
public sealed record PreferenciaAvisos(AvisosPorCorreo? PorCorreo, AvisosPorCorreo DeLaEmpresa);

/// <summary>
/// Caso de uso de <b>avisos internos</b>: enviar un aviso a otro usuario de la empresa (validando que es
/// miembro), listar la bandeja de recibidos y enviados, contar los no leídos y marcarlos como leídos.
/// </summary>
public sealed class GestionAvisos
{
    private const int LimitePorDefecto = 100;

    private readonly IRepositorioAvisos _avisos;
    private readonly IRepositorioMembresias _membresias;
    private readonly IUnidadDeTrabajoOrganizacion _unidadDeTrabajo;
    private readonly IReloj _reloj;
    private readonly IAjustes _ajustes;

    public GestionAvisos(IRepositorioAvisos avisos, IRepositorioMembresias membresias, IUnidadDeTrabajoOrganizacion unidadDeTrabajo, IReloj reloj, IAjustes ajustes)
    {
        _ajustes = ajustes;
        _avisos = avisos;
        _membresias = membresias;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    /// <summary>Envía un aviso del usuario actual a otro usuario de la empresa.</summary>
    public async Task<Resultado<AvisoDto>> EnviarAsync(Guid grupoId, Guid empresaId, Guid deUsuarioId, EnviarAvisoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        var membresia = await _membresias.ObtenerAsync(comando.ParaUsuarioId, empresaId, ct).ConfigureAwait(false);
        if (membresia is null || membresia.Estado != EstadoMembresia.Activa)
        {
            return Resultado.Fallo<AvisoDto>(Error.Validacion("aviso.destinatario_no_miembro", "El destinatario no es un usuario activo de la empresa."));
        }

        var creacion = Aviso.Crear(
            grupoId, empresaId, deUsuarioId, comando.ParaUsuarioId,
            comando.Asunto, comando.Mensaje, comando.Prioridad,
            comando.RefTipo, comando.RefId, comando.RefTexto, comando.RefRuta, _reloj);
        if (creacion.EsFallo)
        {
            return Resultado.Fallo<AvisoDto>(creacion.Error);
        }

        creacion.Valor.EnviarPorCorreo(membresia.AvisosPorCorreo ?? await DeLaEmpresaAsync(grupoId, empresaId, ct).ConfigureAwait(false));
        _avisos.Agregar(creacion.Valor);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(AMapa(creacion.Valor));
    }

    /// <summary>Los avisos que recibe el usuario por correo en la empresa.</summary>
    public async Task<Resultado<PreferenciaAvisos>> PreferenciaAsync(Guid grupoId, Guid empresaId, Guid usuarioId, CancellationToken ct = default)
    {
        var membresia = await _membresias.ObtenerAsync(usuarioId, empresaId, ct).ConfigureAwait(false);
        return membresia is null
            ? Resultado.Fallo<PreferenciaAvisos>(NoEsMiembro)
            : Resultado.Ok(new PreferenciaAvisos(membresia.AvisosPorCorreo, await DeLaEmpresaAsync(grupoId, empresaId, ct).ConfigureAwait(false)));
    }

    /// <summary>Cambia los avisos que recibe el usuario por correo. Null: los que diga la empresa.</summary>
    public async Task<Resultado<PreferenciaAvisos>> CambiarPreferenciaAsync(Guid grupoId, Guid empresaId, Guid usuarioId, AvisosPorCorreo? avisos, CancellationToken ct = default)
    {
        var membresia = await _membresias.ObtenerAsync(usuarioId, empresaId, ct).ConfigureAwait(false);
        if (membresia is null)
        {
            return Resultado.Fallo<PreferenciaAvisos>(NoEsMiembro);
        }

        membresia.RecibirPorCorreo(avisos);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new PreferenciaAvisos(avisos, await DeLaEmpresaAsync(grupoId, empresaId, ct).ConfigureAwait(false)));
    }

    private static Error NoEsMiembro => Error.NoEncontrado("aviso.usuario_no_miembro", "El usuario no pertenece a la empresa.");

    private async Task<AvisosPorCorreo> DeLaEmpresaAsync(Guid grupoId, Guid empresaId, CancellationToken ct) =>
        Enum.TryParse<AvisosPorCorreo>(await _ajustes.ObtenerTextoAsync(grupoId, empresaId, CatalogoAjustes.CorreoAvisos, ct).ConfigureAwait(false), out var avisos) ? avisos : AvisosPorCorreo.Importantes;

    /// <summary>
    /// Envía el mismo aviso a <b>todos los usuarios activos de un rol</b> (p. ej. «Contabilidad»), creando
    /// una copia por destinatario y compartiendo un lote para poder agruparlas en «Enviados». Excluye al
    /// propio remitente. Devuelve a cuántos usuarios se envió.
    /// </summary>
    public async Task<Resultado<int>> EnviarARolAsync(Guid grupoId, Guid empresaId, Guid deUsuarioId, string rolCodigo, string rolNombre, EnviarAvisoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (string.IsNullOrWhiteSpace(rolCodigo))
        {
            return Resultado.Fallo<int>(Error.Validacion("aviso.rol_requerido", "El rol de destino es obligatorio."));
        }

        var miembros = await _membresias.ListarPorEmpresaAsync(empresaId, ct).ConfigureAwait(false);
        var destinatarios = miembros
            .Where(m => m.Estado == EstadoMembresia.Activa && m.RolCodigo == rolCodigo && m.UsuarioId != deUsuarioId)
            .DistinctBy(m => m.UsuarioId)
            .ToList();
        if (destinatarios.Count == 0)
        {
            return Resultado.Fallo<int>(Error.Validacion("aviso.rol_sin_usuarios", "No hay otros usuarios con ese rol a quienes avisar."));
        }

        var etiqueta = string.IsNullOrWhiteSpace(rolNombre) ? rolCodigo : rolNombre.Trim();
        var loteId = Guid.NewGuid();
        var deLaEmpresa = await DeLaEmpresaAsync(grupoId, empresaId, ct).ConfigureAwait(false);
        foreach (var destino in destinatarios)
        {
            var creacion = Aviso.Crear(
                grupoId, empresaId, deUsuarioId, destino.UsuarioId,
                comando.Asunto, comando.Mensaje, comando.Prioridad,
                comando.RefTipo, comando.RefId, comando.RefTexto, comando.RefRuta, _reloj, loteId, etiqueta);
            if (creacion.EsFallo)
            {
                return Resultado.Fallo<int>(creacion.Error);
            }

            creacion.Valor.EnviarPorCorreo(destino.AvisosPorCorreo ?? deLaEmpresa);
            _avisos.Agregar(creacion.Valor);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(destinatarios.Count);
    }

    /// <summary>Bandeja de recibidos del usuario (opcionalmente solo los no leídos).</summary>
    public async Task<IReadOnlyList<AvisoDto>> RecibidosAsync(Guid empresaId, Guid usuarioId, bool soloNoLeidos, CancellationToken ct = default)
    {
        var avisos = await _avisos.RecibidosAsync(empresaId, usuarioId, soloNoLeidos, LimitePorDefecto, ct).ConfigureAwait(false);
        return avisos.Select(AMapa).ToList();
    }

    /// <summary>Bandeja de enviados del usuario.</summary>
    public async Task<IReadOnlyList<AvisoDto>> EnviadosAsync(Guid empresaId, Guid usuarioId, CancellationToken ct = default)
    {
        var avisos = await _avisos.EnviadosAsync(empresaId, usuarioId, LimitePorDefecto, ct).ConfigureAwait(false);
        return avisos.Select(AMapa).ToList();
    }

    /// <summary>Número de avisos sin leer (para el contador de la campana).</summary>
    public Task<int> ContarNoLeidosAsync(Guid empresaId, Guid usuarioId, CancellationToken ct = default) =>
        _avisos.ContarNoLeidosAsync(empresaId, usuarioId, ct);

    /// <summary>Responde a un aviso creando un mensaje en el mismo hilo (el destinatario es el otro participante).</summary>
    public async Task<Resultado<AvisoDto>> ResponderAsync(Guid empresaId, Guid deUsuarioId, Guid avisoId, string? mensaje, PrioridadAviso prioridad, CancellationToken ct = default)
    {
        var original = await _avisos.ObtenerAsync(avisoId, ct).ConfigureAwait(false);
        if (original is null || original.EmpresaId != empresaId)
        {
            return Resultado.Fallo<AvisoDto>(Error.NoEncontrado("aviso.no_encontrado", "El aviso no existe."));
        }

        if (original.DeUsuarioId != deUsuarioId && original.ParaUsuarioId != deUsuarioId)
        {
            return Resultado.Fallo<AvisoDto>(Error.Prohibido("aviso.ajeno", "No participas en esta conversación."));
        }

        var para = original.DeUsuarioId == deUsuarioId ? original.ParaUsuarioId : original.DeUsuarioId;
        var creacion = Aviso.Crear(
            original.GrupoId, empresaId, deUsuarioId, para, original.Asunto, mensaje, prioridad,
            original.RefTipo, original.RefId, original.RefTexto, original.RefRuta, _reloj,
            loteId: null, destinoEtiqueta: null, hiloId: original.HiloId);
        if (creacion.EsFallo)
        {
            return Resultado.Fallo<AvisoDto>(creacion.Error);
        }

        // Al responder, se dan por leídos los mensajes recibidos del hilo.
        var enHilo = await _avisos.PorHiloAsync(empresaId, original.HiloId, deUsuarioId, ct).ConfigureAwait(false);
        foreach (var m in enHilo)
        {
            if (m.ParaUsuarioId == deUsuarioId)
            {
                m.MarcarLeido(_reloj);
            }
        }

        var destinatario = await _membresias.ObtenerAsync(para, empresaId, ct).ConfigureAwait(false);
        if (destinatario is { EstaActiva: true })
        {
            creacion.Valor.EnviarPorCorreo(destinatario.AvisosPorCorreo ?? await DeLaEmpresaAsync(original.GrupoId, empresaId, ct).ConfigureAwait(false));
        }

        _avisos.Agregar(creacion.Valor);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(AMapa(creacion.Valor));
    }

    /// <summary>Devuelve el hilo (conversación) en el que participa el usuario, en orden, y marca como leídos sus recibidos.</summary>
    public async Task<IReadOnlyList<AvisoDto>> HiloAsync(Guid empresaId, Guid usuarioId, Guid hiloId, CancellationToken ct = default)
    {
        var mensajes = await _avisos.PorHiloAsync(empresaId, hiloId, usuarioId, ct).ConfigureAwait(false);
        var cambio = false;
        foreach (var m in mensajes)
        {
            if (m.ParaUsuarioId == usuarioId && !m.Leido)
            {
                m.MarcarLeido(_reloj);
                cambio = true;
            }
        }

        if (cambio)
        {
            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return mensajes.Select(AMapa).ToList();
    }

    /// <summary>Marca un aviso como leído (solo su destinatario).</summary>
    public async Task<Resultado> MarcarLeidoAsync(Guid id, Guid usuarioId, CancellationToken ct = default)
    {
        var aviso = await _avisos.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (aviso is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("aviso.no_encontrado", "El aviso no existe."));
        }

        if (aviso.ParaUsuarioId != usuarioId)
        {
            return Resultado.Fallo(Error.Prohibido("aviso.ajeno", "Solo el destinatario puede marcar el aviso como leído."));
        }

        aviso.MarcarLeido(_reloj);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Marca como leídos todos los avisos no leídos del usuario; devuelve cuántos.</summary>
    public async Task<int> MarcarTodosLeidosAsync(Guid empresaId, Guid usuarioId, CancellationToken ct = default)
    {
        var pendientes = await _avisos.NoLeidosParaMarcarAsync(empresaId, usuarioId, ct).ConfigureAwait(false);
        foreach (var aviso in pendientes)
        {
            aviso.MarcarLeido(_reloj);
        }

        if (pendientes.Count > 0)
        {
            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return pendientes.Count;
    }

    private static AvisoDto AMapa(Aviso a) => new(
        a.Id, a.DeUsuarioId, a.ParaUsuarioId, a.Asunto, a.Mensaje, a.Prioridad.ToString(),
        a.RefTipo, a.RefId, a.RefTexto, a.RefRuta, a.LoteId, a.DestinoEtiqueta, a.HiloId, a.Leido, a.CreadoEn);
}
