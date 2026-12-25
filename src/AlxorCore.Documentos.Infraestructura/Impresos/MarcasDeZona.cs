using System.Globalization;
using System.Text.RegularExpressions;
using AlxorCore.Documentos.Disenos;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura.Impresos;

/// <summary>
/// Dónde queda cada elemento en la página. La vista previa le pone detrás un fondo de un color que no usa nadie más; al leer el dibujo se apuntan las medidas de ese fondo
/// y se quita.
/// </summary>
internal sealed partial class MarcasDeZona
{
    // De #01FE01 en adelante: un verde que no se elige para un impreso.
    private const int Primero = 0x01FE01;

    private readonly List<string> _elementos = [];

    public Color Para(string elemento)
    {
        var puesto = _elementos.IndexOf(elemento);
        if (puesto < 0)
        {
            puesto = _elementos.Count;
            _elementos.Add(elemento);
        }

        return Color.FromHex("#" + (Primero + puesto).ToString("X6", CultureInfo.InvariantCulture));
    }

    /// <summary>El dibujo sin los fondos, y lo que ocupaba cada uno.</summary>
    public (string Svg, IReadOnlyList<ZonaPrevia> Zonas) Leer(string svg)
    {
        var zonas = new List<ZonaPrevia>();
        var limpio = Fondo().Replace(svg, m =>
        {
            var puesto = int.Parse(m.Groups["color"].Value, NumberStyles.HexNumber, CultureInfo.InvariantCulture) - Primero;
            if (puesto < 0 || puesto >= _elementos.Count)
            {
                return m.Value;
            }

            decimal Medida(string cual) => m.Groups[cual] is { Success: true } g ? decimal.Parse(g.Value, NumberStyles.Float, CultureInfo.InvariantCulture) : 0m;
            zonas.Add(new(_elementos[puesto], decimal.Round(Medida("x"), 2), decimal.Round(Medida("y"), 2), decimal.Round(Medida("ancho"), 2), decimal.Round(Medida("alto"), 2)));
            return string.Empty;
        });
        return (limpio, zonas);
    }

    [GeneratedRegex("""\s*<rect fill="#(?<color>01F[0-9A-F]{3})"(?: transform="(?:translate\(|matrix\(1 0 0 1 )(?<x>[-0-9.e]+)(?:[ ,]+(?<y>[-0-9.e]+))?\)")? width="(?<ancho>[-0-9.e]+)" height="(?<alto>[-0-9.e]+)"/>""",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Fondo();
}
