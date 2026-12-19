using System.Globalization;
using System.Net.Http;
using System.Text;
using AlxorCore.Integraciones.Aplicacion;

namespace AlxorCore.Integraciones.Infraestructura;

/// <summary>
/// Adaptador que entrega un webhook por HTTP POST. Envía el cuerpo JSON con las cabeceras de firma
/// (HMAC-SHA256 en hex), evento y entrega de <see cref="CabecerasWebhook"/>, para que el receptor
/// verifique la autenticidad. Un código 2xx se considera entrega correcta; cualquier otro, un fallo
/// reintentable.
/// </summary>
internal sealed class ClienteHttpWebhook : IClienteHttpWebhook
{
    private readonly IHttpClientFactory _fabrica;

    public ClienteHttpWebhook(IHttpClientFactory fabrica) => _fabrica = fabrica;

    public async Task<ResultadoEnvioWebhook> EnviarAsync(string url, string evento, Guid entregaId, string firma, string payload, CancellationToken ct = default)
    {
        var cliente = _fabrica.CreateClient("webhooks");
        using var contenido = new StringContent(payload, Encoding.UTF8, "application/json");
        using var peticion = new HttpRequestMessage(HttpMethod.Post, url) { Content = contenido };
        foreach (var (nombre, valor) in CabecerasWebhook.Para(evento, entregaId, firma))
        {
            peticion.Headers.TryAddWithoutValidation(nombre, valor);
        }

        using var respuesta = await cliente.SendAsync(peticion, ct).ConfigureAwait(false);
        var codigo = (int)respuesta.StatusCode;
        return new ResultadoEnvioWebhook(respuesta.IsSuccessStatusCode, codigo, respuesta.ReasonPhrase ?? codigo.ToString(CultureInfo.InvariantCulture));
    }
}

/// <summary>
/// Cabeceras de un webhook. Las de Core Evolution (<c>X-CoreEvolution-*</c>) son las documentadas;
/// las antiguas (<c>X-Alxor-*</c>) se siguen enviando con el mismo valor para que los receptores ya
/// integrados no dejen de verificar la firma.
/// </summary>
public static class CabecerasWebhook
{
    public const string Firma = "X-CoreEvolution-Firma";
    public const string Evento = "X-CoreEvolution-Evento";
    public const string Entrega = "X-CoreEvolution-Entrega";

    public const string FirmaAntigua = "X-Alxor-Firma";
    public const string EventoAntiguo = "X-Alxor-Evento";
    public const string EntregaAntigua = "X-Alxor-Entrega";

    public static IReadOnlyList<(string Nombre, string Valor)> Para(string evento, Guid entregaId, string firma)
    {
        var entrega = entregaId.ToString("N");
        return
        [
            (Firma, firma), (Evento, evento), (Entrega, entrega),
            (FirmaAntigua, firma), (EventoAntiguo, evento), (EntregaAntigua, entrega),
        ];
    }
}
