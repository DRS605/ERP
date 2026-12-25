using System.Globalization;
using System.Text.RegularExpressions;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>
/// Los textos de una factura periódica que cambian en cada una: «Mantenimiento de {mes}» sale como «Mantenimiento de enero». Van en el idioma de la factura.
/// </summary>
public static partial class TextoPeriodico
{
    public const string Periodo = "periodo";
    public const string Mes = "mes";
    public const string Anio = "año";
    public const string Desde = "desde";
    public const string Hasta = "hasta";
    public const string Numero = "n";
    public const string Total = "total";

    /// <summary>Los que se pueden escribir entre llaves.</summary>
    public static readonly IReadOnlyList<string> Marcas = [Periodo, Mes, Anio, Desde, Hasta, Numero, Total];

    // En el orden de los idiomas: español, inglés, francés, alemán, italiano y portugués.
    private static readonly string[][] Meses =
    [
        ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"],
        ["January", "February", "March", "April", "May", "June", "July", "August", "September", "October", "November", "December"],
        ["janvier", "février", "mars", "avril", "mai", "juin", "juillet", "août", "septembre", "octobre", "novembre", "décembre"],
        ["Januar", "Februar", "März", "April", "Mai", "Juni", "Juli", "August", "September", "Oktober", "November", "Dezember"],
        ["gennaio", "febbraio", "marzo", "aprile", "maggio", "giugno", "luglio", "agosto", "settembre", "ottobre", "novembre", "dicembre"],
        ["janeiro", "fevereiro", "março", "abril", "maio", "junho", "julho", "agosto", "setembro", "outubro", "novembro", "dezembro"],
    ];

    /// <summary>Por qué no vale un texto. Null si vale.</summary>
    /// <param name="factura">El periodo que factura.</param>
    /// <param name="cuantas">Cuántas facturas son en total. Null si no se ha dicho.</param>
    public static Error? Comprobar(string? texto, PeriodoFacturado factura, int? cuantas)
    {
        foreach (Match marca in Marca().Matches(texto ?? string.Empty))
        {
            var nombre = marca.Groups[1].Value.Trim().ToLowerInvariant();
            if (!Marcas.Contains(nombre))
            {
                return Error.Validacion("recurrente.marca_desconocida", $"El valor de «{marca.Value}» no está disponible. Valores admitidos: {string.Join(", ", Marcas.Select(m => $"{{{m}}}"))}.");
            }

            if (nombre is Periodo or Desde or Hasta && factura == PeriodoFacturado.Ninguno)
            {
                return Error.Validacion("recurrente.marca_sin_periodo", $"«{marca.Value}» requiere el periodo facturado.");
            }

            if (nombre == Total && cuantas is null)
            {
                return Error.Validacion("recurrente.marca_sin_total", $"«{marca.Value}» requiere el número de facturas.");
            }
        }

        return null;
    }

    /// <summary>El texto con lo que toca en una factura.</summary>
    /// <param name="idioma">Null = español.</param>
    public static string Rellenar(string texto, CuotaPeriodica cuota, int? cuantas, string? idioma)
    {
        ArgumentNullException.ThrowIfNull(cuota);
        var dia = cuota.Desde ?? cuota.Fecha;
        return Marca().Replace(texto, m => m.Groups[1].Value.Trim().ToLowerInvariant() switch
        {
            Periodo when cuota is { Desde: { } desde, Hasta: { } hasta } => EnPalabras(new Periodo(desde, hasta), idioma),
            Mes => NombreMes(dia.Month, idioma),
            Anio => dia.Year.ToString(CultureInfo.InvariantCulture),
            Desde when cuota.Desde is { } desde => Dia(desde),
            Hasta when cuota.Hasta is { } hasta => Dia(hasta),
            Numero => cuota.Numero.ToString(CultureInfo.InvariantCulture),
            Total when cuantas is { } suyas => suyas.ToString(CultureInfo.InvariantCulture),
            _ => m.Value,
        });
    }

    /// <summary>«enero de 2026», «enero-marzo de 2026», «2026» o, si no son meses enteros, «15/01/2026 – 14/02/2026».</summary>
    public static string EnPalabras(Periodo periodo, string? idioma = null)
    {
        var (desde, hasta) = periodo;
        if (desde.Day != 1 || hasta.AddDays(1).Day != 1)
        {
            return $"{Dia(desde)} – {Dia(hasta)}";
        }

        if (desde.Year != hasta.Year)
        {
            return $"{ConAnio(NombreMes(desde.Month, idioma), desde.Year, idioma)} – {ConAnio(NombreMes(hasta.Month, idioma), hasta.Year, idioma)}";
        }

        return desde.Month == hasta.Month ? ConAnio(NombreMes(desde.Month, idioma), desde.Year, idioma)
            : desde.Month == 1 && hasta.Month == 12 ? desde.Year.ToString(CultureInfo.InvariantCulture)
            : ConAnio($"{NombreMes(desde.Month, idioma)}-{NombreMes(hasta.Month, idioma)}", desde.Year, idioma);
    }

    /// <summary>«diciembre», «December». De 1 a 12.</summary>
    public static string NombreMes(int mes, string? idioma) => Meses[Idiomas.Posicion(idioma)][mes - 1];

    private static string ConAnio(string meses, int anio, string? idioma) =>
        string.Create(CultureInfo.InvariantCulture, $"{meses}{(Idiomas.Posicion(idioma) is 0 or 5 ? " de " : " ")}{anio}");

    private static string Dia(DateOnly dia) => dia.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    [GeneratedRegex(@"\{([^{}]*)\}")]
    private static partial Regex Marca();
}
