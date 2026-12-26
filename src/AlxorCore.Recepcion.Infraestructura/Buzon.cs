using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Recepcion.Aplicacion;
using AlxorCore.Recepcion.Dominio;
using MailKit;
using MailKit.Net.Imap;
using MailKit.Search;
using MailKit.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace AlxorCore.Recepcion.Infraestructura;

/// <summary>
/// La configuración del buzón que se hacía en el fichero del servidor, para una sola empresa. Al arrancar se pasa a la de esa empresa, que se cambia desde la
/// aplicación. La contraseña no está aquí: solo su referencia (<see cref="SecretoRef"/>) al almacén de secretos.
/// </summary>
public sealed class OpcionesBuzon
{
    public const string Seccion = "BuzonProveedores";

    /// <summary>Si el buzón está activo (por defecto no, para no arrancar procesos sin configurar).</summary>
    public bool Activo { get; set; }

    /// <summary>Empresa a la que se asignan las facturas del buzón.</summary>
    public Guid? EmpresaId { get; set; }

    public string? Host { get; set; }

    public int Puerto { get; set; } = 993;

    public bool UsarSsl { get; set; } = true;

    public string? Usuario { get; set; }

    /// <summary>Clave (referencia) del secreto con la contraseña, en el almacén de secretos.</summary>
    public string? SecretoRef { get; set; }

    /// <summary>Cada cuántos segundos se revisa el buzón.</summary>
    public int IntervaloSegundos { get; set; } = 300;

    public bool Configurado => Activo && EmpresaId is not null && !string.IsNullOrWhiteSpace(Host) && !string.IsNullOrWhiteSpace(Usuario);
}

/// <summary>Las credenciales que se dejaron en la configuración del servidor o en una variable de entorno.</summary>
public interface IAlmacenSecretos
{
    string? Obtener(string referencia);
}

/// <summary>
/// Almacén de secretos respaldado por la configuración/entorno. Las credenciales viven en la
/// sección <c>Secretos</c> de la configuración o en una variable de entorno, nunca en la BD.
/// </summary>
internal sealed class AlmacenSecretosConfiguracion : IAlmacenSecretos
{
    private readonly IConfiguration _configuracion;

    public AlmacenSecretosConfiguracion(IConfiguration configuracion) => _configuracion = configuracion;

    public string? Obtener(string referencia)
    {
        if (string.IsNullOrWhiteSpace(referencia))
        {
            return null;
        }

        return _configuracion[$"Secretos:{referencia}"] ?? Environment.GetEnvironmentVariable(referencia);
    }
}

/// <summary>Lee el correo por IMAP con MailKit.</summary>
internal sealed class LectorCorreoImap : ILectorCorreo
{
    /// <summary>Los que se leen en cada revisión: con muchos atrasados, el resto espera a la siguiente.</summary>
    private const int MaximoPorRevision = 200;

    private static readonly TimeSpan Espera = TimeSpan.FromSeconds(30);

    private readonly ILogger<LectorCorreoImap> _log;

    public LectorCorreoImap(ILogger<LectorCorreoImap> log) => _log = log;

    public Task<Resultado<int>> ProbarAsync(ConexionBuzon conexion, CancellationToken ct = default) => EnCarpetaAsync(conexion, async (cliente, carpeta, c) =>
    {
        await carpeta.OpenAsync(FolderAccess.ReadWrite, c).ConfigureAwait(false);
        await ProcesadosAsync(cliente, conexion, c).ConfigureAwait(false);
        return carpeta.Count;
    }, ct);

    public Task<Resultado<LecturaBuzon>> LeerAsync(ConexionBuzon conexion, long? validez, long? ultimo, Func<CorreoEntrante, CancellationToken, Task> tratar, CancellationToken ct = default) =>
        EnCarpetaAsync(conexion, async (cliente, carpeta, c) =>
        {
            await carpeta.OpenAsync(FolderAccess.ReadWrite, c).ConfigureAwait(false);
            var procesados = await ProcesadosAsync(cliente, conexion, c).ConfigureAwait(false);
            var alAbrir = carpeta.UidNext is { } siguiente ? siguiente.Id - 1 : 0L;
            var sigue = validez == carpeta.UidValidity && ultimo is not null;
            // «A partir del siguiente» devuelve siempre el último correo aunque no haya ninguno nuevo.
            var pendientes = sigue
                ? (await carpeta.SearchAsync(SearchQuery.Uids(new UniqueIdRange(new UniqueId((uint)ultimo!.Value + 1), UniqueId.MaxValue)), c).ConfigureAwait(false)).Where(u => u.Id > ultimo).ToList()
                : [.. await carpeta.SearchAsync(SearchQuery.NotSeen, c).ConfigureAwait(false)];
            pendientes.Sort();
            var hasta = pendientes.Take(MaximoPorRevision).ToList();
            foreach (var uid in hasta)
            {
                var mensaje = await carpeta.GetMessageAsync(uid, c).ConfigureAwait(false);
                await tratar(new CorreoEntrante(mensaje.From.Mailboxes.FirstOrDefault()?.Address ?? mensaje.From.ToString(), mensaje.Subject ?? string.Empty, mensaje.Date, AdjuntosDeCorreo.De(mensaje), carpeta.UidValidity, uid.Id), c)
                    .ConfigureAwait(false);
                await carpeta.AddFlagsAsync(uid, MessageFlags.Seen, silent: true, c).ConfigureAwait(false);
                if (procesados is not null)
                {
                    await carpeta.MoveToAsync(uid, procesados, c).ConfigureAwait(false);
                }
            }

            // Si quedan correos para otra vez, la siguiente empieza en ellos.
            return new LecturaBuzon(carpeta.UidValidity, pendientes.Count > hasta.Count ? hasta[^1].Id : Math.Max(alAbrir, hasta.Count > 0 ? hasta[^1].Id : 0));
        }, ct);

    private async Task<Resultado<T>> EnCarpetaAsync<T>(ConexionBuzon conexion, Func<ImapClient, IMailFolder, CancellationToken, Task<T>> accion, CancellationToken ct)
    {
        using var cliente = new ImapClient { Timeout = (int)Espera.TotalMilliseconds, ServerCertificateValidationCallback = (_, _, cadena, errores) => EsDeConfianza(cadena, errores) };
        try
        {
            await cliente.ConnectAsync(conexion.Servidor, conexion.Puerto, conexion.Seguridad == SeguridadBuzon.Ssl ? SecureSocketOptions.SslOnConnect : SecureSocketOptions.StartTls, ct).ConfigureAwait(false);
            await cliente.AuthenticateAsync(conexion.Usuario, conexion.Clave, ct).ConfigureAwait(false);
            var carpeta = string.Equals(conexion.Carpeta, BuzonCorreo.Entrada, StringComparison.OrdinalIgnoreCase) ? cliente.Inbox : await cliente.GetFolderAsync(conexion.Carpeta, ct).ConfigureAwait(false);
            var hecho = await accion(cliente, carpeta, ct).ConfigureAwait(false);
            await cliente.DisconnectAsync(quit: true, ct).ConfigureAwait(false);
            return Resultado.Ok(hecho);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex) when (Explicacion(ex, conexion) is not null)
        {
            _log.LogWarning(ex, "No se ha podido leer el buzón de facturas.");
            return Resultado.Fallo<T>(Error.Conflicto("buzon.conexion", Explicacion(ex, conexion)!));
        }
    }

    /// <summary>
    /// ¿Se admite el certificado del servidor? Si no se puede consultar si está revocado (un servidor sin salida a internet, una autoridad que no publica sus revocaciones), vale;
    /// revocado, caducado, de otro nombre o de una autoridad desconocida, no.
    /// </summary>
    public static bool EsDeConfianza(X509Chain? cadena, SslPolicyErrors errores) =>
        errores == SslPolicyErrors.None
        || (errores == SslPolicyErrors.RemoteCertificateChainErrors && cadena is { ChainStatus.Length: > 0 }
            && cadena.ChainStatus.All(e => e.Status is X509ChainStatusFlags.NoError or X509ChainStatusFlags.RevocationStatusUnknown or X509ChainStatusFlags.OfflineRevocation));

    private static async Task<IMailFolder?> ProcesadosAsync(ImapClient cliente, ConexionBuzon conexion, CancellationToken ct) =>
        conexion.CarpetaProcesados is null ? null : await cliente.GetFolderAsync(conexion.CarpetaProcesados, ct).ConfigureAwait(false);

    private static string? Explicacion(Exception ex, ConexionBuzon c) => ex switch
    {
        AuthenticationException or ServiceNotAuthenticatedException => "El servidor ha rechazado el usuario o la contraseña. Algunos proveedores (Gmail, por ejemplo) exigen una contraseña de aplicación.",
        SslHandshakeException => $"No se ha podido establecer la conexión cifrada con {c.Servidor}: comprueba la seguridad, el puerto y el certificado del servidor.",
        FolderNotFoundException f => $"La carpeta «{f.FolderName}» no existe en el buzón.",
        SocketException or IOException or OperationCanceledException or TimeoutException => $"El servidor {c.Servidor} no responde en el puerto {c.Puerto}.",
        ImapCommandException or ImapProtocolException or ServiceNotConnectedException => $"El servidor {c.Servidor} ha interrumpido la lectura: {ex.Message}",
        NotSupportedException => $"El servidor {c.Servidor} no admite la seguridad indicada.",
        _ => null,
    };
}
