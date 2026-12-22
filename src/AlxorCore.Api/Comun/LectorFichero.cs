using System.Text;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Comun;

/// <summary>Lee el fichero de una importación, sea un Excel (.xlsx) o un CSV.</summary>
public static class LectorFichero
{
    /// <summary>Un .xlsx es un ZIP y empieza por «PK».</summary>
    public static bool EsExcel(byte[] contenido)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        return contenido.Length >= 2 && contenido[0] == 0x50 && contenido[1] == 0x4B;
    }

    /// <summary>El texto de un CSV. Excel en español lo guarda en la codificación de Windows, no en UTF-8.</summary>
    public static string Texto(byte[] contenido)
    {
        try
        {
            return new UTF8Encoding(false, true).GetString(contenido).TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(contenido);
        }
    }

    /// <summary>Las filas del fichero (en base64) por el nombre de sus columnas.</summary>
    public static Resultado<IReadOnlyList<LectorCsv.FilaCsv>> Filas(string? base64)
    {
        byte[] contenido;
        try
        {
            contenido = Convert.FromBase64String(base64 ?? string.Empty);
        }
        catch (FormatException)
        {
            return Fallo("importar.base64", "El archivo no es un base64 válido.");
        }

        try
        {
            return Resultado.Ok(EsExcel(contenido) ? LectorExcel.Parsear(contenido) : LectorCsv.Parsear(Texto(contenido)));
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
        {
            return Fallo("importar.archivo_invalido", "No se pudo leer el archivo: " + ex.Message);
        }
    }

    private static Resultado<IReadOnlyList<LectorCsv.FilaCsv>> Fallo(string codigo, string mensaje) =>
        Resultado.Fallo<IReadOnlyList<LectorCsv.FilaCsv>>(Error.Validacion(codigo, mensaje));
}
