using System.Net;
using System.Net.Mail;
using AlxorCore.Documentos.Aplicacion;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Envío de correo real por SMTP (<see cref="SmtpClient"/> de .NET, sin dependencias externas). Se activa
/// cuando hay configuración <c>Correo:Host</c>; en otro caso se usa el stub. Lee la sección <c>Correo</c>:
/// <c>Host</c>, <c>Puerto</c> (587), <c>Usuario</c>, <c>Clave</c>, <c>Desde</c>, <c>Nombre</c>,
/// <c>Seguridad</c> (<c>starttls</c>/<c>ssl</c> activan TLS; <c>ninguna</c> lo desactiva).
/// </summary>
internal sealed class ServicioCorreoSmtp : IServicioCorreo
{
    private readonly IConfiguration _config;
    private readonly ILogger<ServicioCorreoSmtp> _log;

    public ServicioCorreoSmtp(IConfiguration config, ILogger<ServicioCorreoSmtp> log)
    {
        _config = config;
        _log = log;
    }

    public static bool EstaConfigurado(IConfiguration config) =>
        !string.IsNullOrWhiteSpace(config.GetSection("Correo")["Host"]);

    public async Task EnviarAsync(MensajeCorreo mensaje, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(mensaje);
        var seccion = _config.GetSection("Correo");
        var host = seccion["Host"]!;
        var puerto = int.TryParse(seccion["Puerto"], out var p) ? p : 587;
        var desde = seccion["Desde"] ?? seccion["Usuario"] ?? "no-reply@localhost";
        // Nombre mostrado: el override por empresa (ajuste) tiene prioridad sobre el del servidor.
        var nombre = string.IsNullOrWhiteSpace(mensaje.NombreRemitente) ? (seccion["Nombre"] ?? desde) : mensaje.NombreRemitente!;
        var seguridad = (seccion["Seguridad"] ?? "starttls").ToLowerInvariant();

        using var correo = new MailMessage
        {
            From = new MailAddress(desde, nombre),
            Subject = mensaje.Asunto,
            Body = mensaje.Cuerpo,
        };
        correo.To.Add(mensaje.Para);
        if (!string.IsNullOrWhiteSpace(mensaje.ResponderA))
        {
            correo.ReplyToList.Add(new MailAddress(mensaje.ResponderA!));
        }
        // Sin adjunto (p. ej. un aviso) no se añade attachment: un fichero vacío confundiría al destinatario.
        if (mensaje.Adjunto is { Length: > 0 } && !string.IsNullOrWhiteSpace(mensaje.NombreAdjunto))
        {
            correo.Attachments.Add(new Attachment(new MemoryStream(mensaje.Adjunto), mensaje.NombreAdjunto, "application/pdf"));
        }

        using var cliente = new SmtpClient(host, puerto)
        {
            EnableSsl = seguridad != "ninguna" && seguridad != "none",
            DeliveryMethod = SmtpDeliveryMethod.Network,
        };

        var usuario = seccion["Usuario"];
        if (!string.IsNullOrWhiteSpace(usuario))
        {
            cliente.Credentials = new NetworkCredential(usuario, seccion["Clave"] ?? string.Empty);
        }

        await cliente.SendMailAsync(correo, ct).ConfigureAwait(false);
        _log.LogInformation("Correo enviado a {Para}: {Asunto}.", mensaje.Para, mensaje.Asunto);
    }
}
