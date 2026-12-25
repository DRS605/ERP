using System.Globalization;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>
/// Lo que pone el programa en los documentos de venta, en el idioma del cliente: títulos, rótulos, leyendas, importes, fechas y países. Lo que escribe
/// la empresa (observaciones, nombre de un comercial) sale como esté escrito.
/// </summary>
public sealed class TextosImpreso
{
    // Punto y coma cambiados en inglés; en francés los miles van con un espacio que no se parte.
    private static readonly NumberFormatInfo Coma = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = ".", NumberGroupSizes = [3] };
    private static readonly NumberFormatInfo Punto = new() { NumberDecimalSeparator = ".", NumberGroupSeparator = ",", NumberGroupSizes = [3] };
    private static readonly NumberFormatInfo Espacio = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "\u00a0", NumberGroupSizes = [3] };

    private static readonly Dictionary<string, string[]> Textos = Leer(TablasDeTextos.Impresos);
    private static readonly Dictionary<string, string[]> Menciones = Leer(TablasDeTextos.Menciones);
    private static readonly TextosImpreso[] Todos = Enumerable.Range(0, Idiomas.Disponibles.Count).Select(i => new TextosImpreso(i)).ToArray();

    private readonly int _posicion;
    private readonly NumberFormatInfo _formato;

    private TextosImpreso(int posicion)
    {
        _posicion = posicion;
        Codigo = Idiomas.Disponibles[posicion].Codigo;
        _formato = Codigo switch { "en" => Punto, "fr" => Espacio, _ => Coma };
    }

    public static TextosImpreso Espanol => Todos[0];

    /// <param name="idioma">Null, o uno que no se conoce = en español.</param>
    public static TextosImpreso De(string? idioma) => Todos[Idiomas.Posicion(idioma)];

    /// <summary>«es», «en», «fr», «de», «it» o «pt».</summary>
    public string Codigo { get; }

    public bool EsEspanol => _posicion == 0;

    /// <summary>El texto en este idioma. Se busca por el texto en español, que es el que sale si no está traducido.</summary>
    public string this[string espanol] => Textos.TryGetValue(espanol, out var fila) ? fila[_posicion] : espanol;

    /// <summary>El texto en este idioma. Null si no está en las tablas.</summary>
    public string? Buscar(string espanol) => Textos.TryGetValue(espanol, out var fila) ? fila[_posicion] : null;

    /// <summary>Los textos fijos ya traducidos, por su texto en español y por idioma. Sin los que llevan datos dentro.</summary>
    public static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Traducidos { get; } = Textos.Where(t => !t.Key.Contains("{0}", StringComparison.Ordinal))
        .ToDictionary(t => t.Key, t => (IReadOnlyDictionary<string, string>)Enumerable.Range(1, t.Value.Length - 1).ToDictionary(i => Idiomas.Disponibles[i].Codigo, i => t.Value[i]));

    /// <summary>Con qué se separan los decimales y los miles.</summary>
    public NumberFormatInfo Formato => _formato;

    /// <summary>El texto en este idioma con sus datos en los huecos: Con("Válido hasta el {0}", "03/12/2026").</summary>
    public string Con(string espanol, params object?[] datos) => string.Format(CultureInfo.InvariantCulture, this[espanol], datos);

    /// <summary>
    /// Lo que pone el programa en una línea, en este idioma: el descuento por pronto pago, el impuesto del plástico y en qué se mide un cargo («(por kilo)»).
    /// Lo demás sale como está escrito.
    /// </summary>
    public string DeLinea(string descripcion)
    {
        ArgumentNullException.ThrowIfNull(descripcion);
        if (EsEspanol)
        {
            return descripcion;
        }

        if (descripcion == PlasticoDocumento.DescripcionLineaImpuesto)
        {
            return this[descripcion];
        }

        const string ProntoPago = "Descuento por pronto pago (";
        if (descripcion.StartsWith(ProntoPago, StringComparison.Ordinal) && descripcion.EndsWith("%)", StringComparison.Ordinal)
            && decimal.TryParse(descripcion[ProntoPago.Length..^2].Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var porcentaje))
        {
            return Con("Descuento por pronto pago ({0})", Porcentaje(porcentaje));
        }

        var medida = descripcion.LastIndexOf(" (por ", StringComparison.Ordinal);
        return medida > 0 && Textos.TryGetValue(descripcion[(medida + 1)..], out var en) ? $"{descripcion[..medida]} {en[_posicion]}" : descripcion;
    }

    /// <summary>El nombre de un fichero que recibe el cliente: «pedido-31.pdf», «order-31.pdf».</summary>
    public string Fichero(string espanol, string numero) => $"{Sobrio(TextoPlano.SinAcentos(this[espanol]).ToLowerInvariant())}-{numero.Replace('/', '-')}.pdf";

    private static string Sobrio(string texto) => new([.. texto.Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-')]);

    /// <summary>«1.234,50», o «1,234.50» en inglés.</summary>
    public string Numero(decimal valor) => Redondeo.Dos(valor).ToString("N2", _formato);

    /// <summary>«1.234,50 €», o con el código de su moneda. Null = en euros.</summary>
    public string Importe(decimal valor, string? moneda = null) => $"{Numero(valor)} {(moneda is null || DivisasConocidas.EsEuro(moneda) ? "€" : moneda)}";

    /// <summary>Un precio, con los decimales que tenga: de dos a seis.</summary>
    public string Precio(decimal valor) => Redondeo.PrecioLinea(valor).ToString("#,##0.00####", _formato);

    /// <summary>Una cantidad, con los decimales que tenga, hasta tres.</summary>
    public string Cantidad(decimal valor) => valor.ToString("#,##0.###", _formato);

    /// <summary>«21%», «5,2%».</summary>
    public string Porcentaje(decimal valor) => valor.ToString("0.##", _formato) + "%";

    /// <summary>
    /// «03/12/2026». En inglés, «03 Dec 2026»: con solo números, en Estados Unidos sería el 12 de marzo. En alemán, con puntos.
    /// </summary>
    public string Dia(DateOnly fecha) => fecha.ToString(Codigo switch { "en" => "dd MMM yyyy", "de" => "dd.MM.yyyy", _ => "dd/MM/yyyy" }, CultureInfo.InvariantCulture);

    public string? Dia(DateOnly? fecha) => fecha is { } dia ? Dia(dia) : null;

    /// <summary>Las siglas del impuesto: el IVA es VAT, TVA o USt.; el IGIC, que solo está en Canarias, no se traduce.</summary>
    public string SiglasImpuesto(string siglas) => this[siglas];

    /// <summary>«Dólar estadounidense (USD)»; en otro idioma, su código. Null = en euros, que no hace falta decirlo.</summary>
    public string? Moneda(string divisa) =>
        DivisasConocidas.EsEuro(divisa) ? null : EsEspanol && DivisasConocidas.Buscar(divisa) is { } d ? $"{d.Nombre} ({d.Codigo})" : divisa;

    /// <summary>Un domicilio guardado en un documento, con su país en este idioma.</summary>
    public IReadOnlyList<string> Domicilio(string? escrito) => string.IsNullOrWhiteSpace(escrito) ? [] : DomicilioEnLineas.En(Codigo, escrito.Split('\n'));

    /// <summary>
    /// Las menciones que obliga a poner la ley (exenta, inversión del sujeto pasivo…): siempre en español, que es la que vale para la AEAT, y detrás su
    /// traducción si la empresa no las ha cambiado.
    /// </summary>
    public string? MencionFiscal(string? mencion)
    {
        if (EsEspanol || string.IsNullOrWhiteSpace(mencion))
        {
            return mencion;
        }

        var traducidas = Menciones.Where(m => mencion.Contains(m.Key, StringComparison.Ordinal)).Select(m => m.Value[_posicion]).ToList();
        return traducidas.Count == 0 ? mencion : $"{mencion}\n{string.Join(" ", traducidas)}";
    }

    /// <summary>Las filas de una tabla: el español y los otros cinco idiomas, en el orden de <see cref="Idiomas.Disponibles"/>.</summary>
    internal static Dictionary<string, string[]> Leer(string tabla) =>
        tabla.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(fila => fila.Split(" | ")).ToDictionary(c => c[0], StringComparer.Ordinal);
}
