using System.Globalization;
using System.Net.Http;
using System.Xml;
using System.Xml.Linq;
using AlxorCore.Divisas.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using Microsoft.Extensions.Configuration;

namespace AlxorCore.Divisas.Infraestructura;

/// <summary>
/// Lee los tipos de cambio de referencia del Banco Central Europeo: un XML público, sin clave ni registro, con las unidades de cada divisa por un euro. No se
/// le manda ningún dato de la empresa. La dirección se puede cambiar en la configuración (<c>Divisas:UrlBce</c>).
/// </summary>
internal sealed class TiposBancoCentralEuropeo : ITiposBancoCentralEuropeo
{
    public const string Cliente = "bce";

    private const string PorDefecto = "https://www.ecb.europa.eu/stats/eurofxref/eurofxref-hist-90d.xml";

    private readonly IHttpClientFactory _fabrica;
    private readonly string _url;

    public TiposBancoCentralEuropeo(IHttpClientFactory fabrica, IConfiguration configuracion)
    {
        _fabrica = fabrica;
        _url = configuracion["Divisas:UrlBce"] is { Length: > 0 } otra ? otra : PorDefecto;
    }

    public async Task<Resultado<IReadOnlyList<CambioPublicado>>> UltimosAsync(CancellationToken ct = default)
    {
        try
        {
            var cliente = _fabrica.CreateClient(Cliente);
            var texto = await cliente.GetStringAsync(new Uri(_url), ct).ConfigureAwait(false);
            return Resultado.Ok(Leer(texto));
        }
        catch (Exception ex) when (ex is HttpRequestException or XmlException or UriFormatException || (ex is OperationCanceledException && !ct.IsCancellationRequested))
        {
            return Resultado.Fallo<IReadOnlyList<CambioPublicado>>(Error.Conflicto("divisa.bce_no_responde",
                "No se han podido importar los tipos de cambio del Banco Central Europeo. Comprueba la conexión a Internet del servidor, inténtalo más tarde o indícalos manualmente."));
        }
    }

    /// <summary>Lee el fichero: un <c>Cube</c> por día y, dentro, uno por divisa. Lo que no se entienda se deja fuera.</summary>
    internal static IReadOnlyList<CambioPublicado> Leer(string xml)
    {
        using var texto = new StringReader(xml);
        using var lector = XmlReader.Create(texto, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
        return XDocument.Load(lector).Descendants().Where(e => e.Name.LocalName == "Cube" && e.Attribute("time") is not null).SelectMany(dia =>
        {
            var hayFecha = DateOnly.TryParseExact(dia.Attribute("time")!.Value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var fecha);
            return !hayFecha ? [] : dia.Elements().Select(c => decimal.TryParse(c.Attribute("rate")?.Value, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var porEuro)
                && c.Attribute("currency")?.Value is { Length: 3 } divisa ? new CambioPublicado(fecha, divisa, porEuro) : null).OfType<CambioPublicado>();
        }).ToList();
    }
}
