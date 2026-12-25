using System.Net.Http.Headers;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;

namespace AlxorCore.Facturacion.Infraestructura;

/// <summary>
/// El servicio web de la AEAT que recibe los registros de facturación (SOAP 1.1 con certificado de cliente). Las direcciones son las de «SistemaFacturacion.wsdl».
/// </summary>
internal sealed class ClienteAeat(OpcionesVerifactu opciones) : IServicioAeat
{
    private const string Ruta = "/wlpl/TIKE-CONT/ws/SistemaFacturacion/VerifactuSOAP";

    /// <summary>Con mil registros la AEAT puede tardar en contestar.</summary>
    private static readonly TimeSpan Plazo = TimeSpan.FromSeconds(120);

    public static Uri Direccion(EntornoAeat entorno, bool deSello) => new((entorno, deSello) switch
    {
        (EntornoAeat.Produccion, false) => "https://www1.agenciatributaria.gob.es",
        (EntornoAeat.Produccion, true) => "https://www10.agenciatributaria.gob.es",
        (_, false) => "https://prewww1.aeat.es",
        _ => "https://prewww10.aeat.es",
    } + Ruta);

    public async Task<RespuestaServicio> EnviarAsync(EntornoAeat entorno, byte[] pfx, bool deSello, string mensaje, CancellationToken ct = default)
    {
        var certificados = new X509Certificate2Collection();
        try
        {
            certificados.Import(pfx, null, CertificadoCargado.Almacen);

            // Una conexión por envío: entre dos de la misma empresa pasa al menos un minuto, y cada empresa lleva su certificado.
            using var conexion = new SocketsHttpHandler { AllowAutoRedirect = false };
            conexion.SslOptions = new SslClientAuthenticationOptions { ClientCertificates = [certificados.First(c => c.HasPrivateKey)] };
            conexion.SslOptions.LocalCertificateSelectionCallback = (_, _, suyos, _, _) => suyos.Count > 0 ? suyos[0] : null!;
            using var cliente = new HttpClient(conexion) { Timeout = Plazo };
            using var contenido = new ByteArrayContent(Encoding.UTF8.GetBytes(mensaje));
            contenido.Headers.ContentType = new MediaTypeHeaderValue("text/xml") { CharSet = "utf-8" };
            using var peticion = new HttpRequestMessage(HttpMethod.Post, string.IsNullOrWhiteSpace(opciones.Direccion) ? Direccion(entorno, deSello) : new Uri(opciones.Direccion)) { Content = contenido };
            peticion.Headers.TryAddWithoutValidation("SOAPAction", "\"\"");
            using var respuesta = await cliente.SendAsync(peticion, ct).ConfigureAwait(false);
            return new RespuestaServicio((int)respuesta.StatusCode, await respuesta.Content.ReadAsStringAsync(ct).ConfigureAwait(false));
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new RespuestaServicio(null, null, $"La AEAT no ha contestado en {Plazo.TotalSeconds:0} segundos.");
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or SocketException or CryptographicException)
        {
            return new RespuestaServicio(null, null, $"No se ha podido conectar con la AEAT: {ex.GetBaseException().Message}");
        }
        finally
        {
            foreach (var c in certificados)
            {
                c.Dispose();
            }
        }
    }
}
