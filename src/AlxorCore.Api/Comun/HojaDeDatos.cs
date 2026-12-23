using System.Globalization;
using System.Text.RegularExpressions;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Api.Comun;

/// <summary>Una columna del fichero, con el primer valor que trae para reconocerla.</summary>
public sealed record ColumnaTarifa(int Indice, string Nombre, string? Ejemplo);

/// <summary>Una hoja de Excel o un CSV con sus columnas: busca la fila de títulos aunque lleve antes un membrete.</summary>
public sealed partial class HojaDeDatos
{
    public const int MaximoFilas = 50_000;

    private const int FilasDeMembrete = 30;

    private HojaDeDatos(IReadOnlyList<(int Numero, IReadOnlyList<string> Celdas)> filas, IReadOnlyList<string> titulos, bool esTexto)
    {
        Filas = filas;
        Titulos = titulos;
        // En un texto con comas decimales, «1.234» son mil doscientos treinta y cuatro; en Excel los números van siempre con punto.
        PuntoDeMillares = esTexto && filas.Any(f => f.Celdas.Any(NumeroEscrito.ConComaDecimal));
        var ancho = Math.Max(titulos.Count, filas.Count == 0 ? 0 : filas.Max(f => f.Celdas.Count));
        Columnas = Enumerable.Range(0, ancho).Select(i => new ColumnaTarifa(i, i < titulos.Count && titulos[i].Trim() is { Length: > 0 } t ? t : $"Columna {Letra(i)}",
                filas.Select(f => Celda(f.Celdas, i)).FirstOrDefault(v => v is not null)))
            .Where(c => c.Ejemplo is not null).ToList();
    }

    /// <summary>Las filas que hay debajo de los títulos, con su número en el fichero.</summary>
    public IReadOnlyList<(int Numero, IReadOnlyList<string> Celdas)> Filas { get; }

    public IReadOnlyList<string> Titulos { get; }

    /// <summary>Las columnas que traen algún dato.</summary>
    public IReadOnlyList<ColumnaTarifa> Columnas { get; }

    /// <summary>Los puntos de sus números separan millares.</summary>
    public bool PuntoDeMillares { get; }

    /// <param name="reconocidas">Cuántas columnas se reconocen si los títulos son esos.</param>
    /// <param name="conRotulos">Las filas con una sola celda son rótulos («PAPELERÍA»), no datos.</param>
    /// <exception cref="InvalidDataException">No es un Excel ni un texto.</exception>
    public static HojaDeDatos Abrir(byte[] contenido, Func<IReadOnlyList<string>, int> reconocidas, bool conRotulos = true)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        ArgumentNullException.ThrowIfNull(reconocidas);
        var esExcel = LectorFichero.EsExcel(contenido);
        if (contenido is [0xD0, 0xCF, 0x11, 0xE0, ..] or [0x25, 0x50, 0x44, 0x46, ..])
        {
            throw new InvalidDataException("Guárdalo como libro de Excel (.xlsx) o como CSV.");
        }

        var todas = (esExcel ? LectorExcel.Filas(contenido) : LectorCsv.Filas(LectorFichero.Texto(contenido))).Where(f => Llenas(f.Celdas) > 0).ToList();
        if (todas.Count > MaximoFilas)
        {
            throw new InvalidDataException($"Tiene más de {MaximoFilas} filas.");
        }

        // La fila de títulos es, de las primeras, en la que se reconocen más columnas; si en ninguna, la primera con más de una celda.
        var titulos = todas.Take(FilasDeMembrete).Select((f, i) => (Indice: i, Cuantas: reconocidas(f.Celdas))).Where(x => x.Cuantas > 1).OrderByDescending(x => x.Cuantas).ThenBy(x => x.Indice)
            .Select(x => x.Indice).FirstOrDefault(Math.Max(0, todas.FindIndex(f => Llenas(f.Celdas) > 1)));
        return new HojaDeDatos(todas.Skip(titulos + 1).Where(f => !conRotulos || Llenas(f.Celdas) > 1).ToList(), todas.Count == 0 ? [] : todas[titulos].Celdas, !esExcel);
    }

    /// <summary>Lo que hay en una celda; null si está vacía o la fila no llega.</summary>
    public static string? Celda(IReadOnlyList<string> celdas, int i)
    {
        ArgumentNullException.ThrowIfNull(celdas);
        return i >= 0 && i < celdas.Count && celdas[i].Trim() is { Length: > 0 } v ? v : null;
    }

    /// <summary>Un código tal como es: Excel guarda algunos largos como 8,41E+12.</summary>
    public static string? Codigo(string? codigo) =>
        codigo is not null && Cientifico().IsMatch(codigo) && decimal.TryParse(codigo, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n.ToString("0", CultureInfo.InvariantCulture) : codigo;

    private static int Llenas(IReadOnlyList<string> celdas) => celdas.Count(c => c.Trim().Length > 0);

    private static string Letra(int i) => i < 26 ? ((char)('A' + i)).ToString() : Letra((i / 26) - 1) + Letra(i % 26);

    [GeneratedRegex(@"^\d(\.\d+)?E\+?\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex Cientifico();
}
