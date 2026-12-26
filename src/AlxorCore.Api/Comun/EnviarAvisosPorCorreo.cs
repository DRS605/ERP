using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Identidad.Aplicacion.Puertos;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Api.Comun;

/// <summary>Manda por correo los avisos internos de una empresa que están pendientes: aprobaciones por firmar y resueltas, incidencias de los procesos automáticos y mensajes.</summary>
public sealed class EnviarAvisosPorCorreo
{
    /// <summary>Avisos por pasada; los demás salen en la siguiente.</summary>
    private const int PorPasada = 50;

    private readonly IRepositorioAvisos _avisos;
    private readonly IUnidadDeTrabajoOrganizacion _unidad;
    private readonly IConsultaUsuarios _usuarios;
    private readonly IConsultaEmpresas _empresas;
    private readonly IAjustes _ajustes;
    private readonly IServicioCorreo _correo;
    private readonly IReloj _reloj;
    private readonly IConfiguration _configuracion;
    private readonly ILogger<EnviarAvisosPorCorreo> _log;

    public EnviarAvisosPorCorreo(
        IRepositorioAvisos avisos, IUnidadDeTrabajoOrganizacion unidad, IConsultaUsuarios usuarios, IConsultaEmpresas empresas, IAjustes ajustes, IServicioCorreo correo, IReloj reloj,
        IConfiguration configuracion, ILogger<EnviarAvisosPorCorreo> log) =>
        (_avisos, _unidad, _usuarios, _empresas, _ajustes, _correo, _reloj, _configuracion, _log) = (avisos, unidad, usuarios, empresas, ajustes, correo, reloj, configuracion, log);

    /// <summary>Envía los pendientes de la empresa y devuelve cuántos han salido.</summary>
    public async Task<int> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        var pendientes = await _avisos.ConCorreoPendienteAsync(empresaId, _reloj.AhoraUtc, PorPasada, ct).ConfigureAwait(false);
        if (empresa is null || pendientes.Count == 0)
        {
            return 0;
        }

        var personas = (await _usuarios.ListarResumenesAsync(pendientes.SelectMany(a => new[] { a.DeUsuarioId, a.ParaUsuarioId }).Distinct().ToList(), ct).ConfigureAwait(false)).ToDictionary(u => u.Id);
        var remitente = await _ajustes.ObtenerTextoAsync(empresa.GrupoId, empresaId, CatalogoAjustes.CorreoRemitenteNombre, ct).ConfigureAwait(false);
        var direccion = Direccion(await _ajustes.ObtenerTextoAsync(empresa.GrupoId, empresaId, CatalogoAjustes.TransporteDireccionDeca, ct).ConfigureAwait(false));
        var enviados = 0;
        foreach (var aviso in pendientes)
        {
            if (aviso.SigueEnElCorreo(_reloj.AhoraUtc))
            {
                enviados += await EnviarAsync(aviso, personas, empresa.RazonSocial, string.IsNullOrWhiteSpace(remitente) ? empresa.RazonSocial : remitente, direccion, ct).ConfigureAwait(false) ? 1 : 0;
            }

            // Uno a uno: si el programa se para a mitad, los que ya han salido no se repiten.
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return enviados;
    }

    private async Task<bool> EnviarAsync(Aviso aviso, Dictionary<Guid, UsuarioResumen> personas, string empresa, string remitente, string? direccion, CancellationToken ct)
    {
        if (!personas.TryGetValue(aviso.ParaUsuarioId, out var para))
        {
            aviso.CerrarCorreo(EstadoCorreoAviso.Descartado);
            return false;
        }

        // Los de un proceso automático van a nombre de quien los recibe: no los escribe nadie.
        var de = aviso.DeUsuarioId != aviso.ParaUsuarioId && personas.TryGetValue(aviso.DeUsuarioId, out var quien) ? quien.Nombre : null;
        try
        {
            await _correo.EnviarAsync(new MensajeCorreo(para.Email, aviso.Asunto, Cuerpo(aviso, de, empresa, direccion), [], string.Empty, remitente), ct).ConfigureAwait(false);
            aviso.CerrarCorreo(EstadoCorreoAviso.Enviado);
            return true;
        }
#pragma warning disable CA1031 // Un correo que no sale no debe impedir el envío de los demás.
        catch (Exception ex) when (!ct.IsCancellationRequested)
#pragma warning restore CA1031
        {
            aviso.CorreoNoAdmitido(_reloj.AhoraUtc);
            _log.LogWarning(ex, "El aviso {Aviso} no se ha podido enviar por correo (intento {Intento}).", aviso.Id, aviso.CorreoIntentos);
            return false;
        }
    }

    private static string Cuerpo(Aviso aviso, string? de, string empresa, string? direccion)
    {
        string?[] partes =
        [
            aviso.Mensaje,
            direccion is null
                ? aviso.RefTexto
                : string.Join('\n', new[] { aviso.RefTexto, $"{direccion}/app{(aviso.RefRuta is { } ruta && ruta.StartsWith('/') ? ruta : "/avisos")}" }.Where(t => !string.IsNullOrWhiteSpace(t))),
            de is null ? empresa : $"{de}\n{empresa}",
        ];
        return string.Join("\n\n", partes.Where(p => !string.IsNullOrWhiteSpace(p)));
    }

    /// <summary>Dirección con la que se abre el programa: la pública de la empresa o la de la instalación. Null si solo hay una de este mismo equipo.</summary>
    private string? Direccion(string publica)
    {
        var direccion = (string.IsNullOrWhiteSpace(publica) ? _configuracion["Correo:BaseUrl"] : publica)?.Trim().TrimEnd('/');
        return Uri.TryCreate(direccion, UriKind.Absolute, out var uri) && !uri.IsLoopback ? direccion : null;
    }
}
