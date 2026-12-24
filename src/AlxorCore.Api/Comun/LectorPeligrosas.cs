using System.Text.RegularExpressions;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Api.Comun;

/// <summary>
/// Lee la lista de mercancías peligrosas del ADR (la Tabla A de su capítulo 3.2) de un Excel o un CSV, o una lista propia. En la Tabla A
/// reconoce las columnas por el número que llevan debajo del título: (1), (2), (3a)…; en las demás, por su nombre.
/// </summary>
public static partial class LectorPeligrosas
{
    public const int MaximoFilas = 30_000;

    private const int FilasDeMembrete = 30;

    private static readonly string[] Onu = ["n onu", "no onu", "num onu", "numero onu", "onu", "n un", "numero un", "un", "un no", "un number"];
    private static readonly string[] Designacion = ["nombre y descripcion", "designacion oficial de transporte", "designacion oficial", "designacion", "denominacion", "nombre", "descripcion", "materia", "name and description", "proper shipping name"];
    private static readonly string[] Clase = ["clase", "clase de peligro", "class"];
    private static readonly string[] Codigo = ["codigo de clasificacion", "codigo clasificacion", "clasificacion", "classification code"];
    private static readonly string[] Grupo = ["grupo de embalaje", "grupo embalaje", "g e", "ge", "packing group", "pg"];
    private static readonly string[] Etiquetas = ["etiquetas", "etiqueta", "labels"];
    private static readonly string[] Disposiciones = ["disposiciones especiales", "disposicion especial", "special provisions"];
    private static readonly string[] Limitadas = ["cantidades limitadas", "cantidad limitada", "lq", "limited quantities"];
    private static readonly string[] Categoria = ["categoria de transporte", "categoria transporte", "categoria", "transport category", "categoria de transporte codigo de restriccion en tuneles", "transport category tunnel restriction code"];
    private static readonly string[] Tunel = ["codigo de restriccion en tuneles", "restriccion en tuneles", "codigo de tunel", "codigo tunel", "codigo de tuneles", "tuneles", "tunel", "tunnel restriction code"];
    private static readonly string[] Peligro = ["n de identificacion de peligro", "numero de identificacion de peligro", "numero de peligro", "n peligro", "numero peligro", "codigo de peligro", "hazard identification no", "hazard identification number"];

    private sealed record Columnas(int Onu, int Designacion, int Clase, int Codigo, int Grupo, int Etiquetas, int Disposiciones, int Limitadas, int Categoria, int Tunel, int Peligro, int Primera);

    /// <exception cref="InvalidDataException">No es un Excel ni un texto, o no están las columnas del número ONU, la designación y la clase.</exception>
    public static FicheroPeligrosas Leer(byte[] contenido)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        if (contenido is [0xD0, 0xCF, 0x11, 0xE0, ..] or [0x25, 0x50, 0x44, 0x46, ..])
        {
            throw new InvalidDataException("Guárdalo como libro de Excel (.xlsx) o como CSV.");
        }

        var filas = (LectorFichero.EsExcel(contenido) ? LectorExcel.Filas(contenido) : LectorCsv.Filas(LectorFichero.Texto(contenido))).Where(f => f.Celdas.Any(c => c.Trim().Length > 0)).ToList();
        if (filas.Count > MaximoFilas)
        {
            throw new InvalidDataException($"Tiene más de {MaximoFilas} filas.");
        }

        if (Buscar(filas) is not { } c)
        {
            throw new InvalidDataException("No se encuentran las columnas: se requieren, al menos, el número ONU, la designación y la clase.");
        }

        var leidas = new List<FilaPeligrosa>();
        var noTransportables = 0;
        foreach (var (numero, celdas) in filas.Skip(c.Primera))
        {
            if (MercanciaPeligrosa.LimpiarOnu(Celda(celdas, c.Onu)) is not { } onu)
            {
                continue;
            }

            // «TRANSPORTE PROHIBIDO», «NO SOMETIDO AL ADR»: ocupan el sitio de la clase y de las demás columnas.
            var clase = Celda(celdas, c.Clase);
            if ((clase is null || !char.IsAsciiDigit(clase[0])) && celdas.Any(x => NoSeTransporta().IsMatch(TextoPlano.SinAcentos(x))))
            {
                noTransportables++;
                continue;
            }

            // La columna 15 lleva las dos cosas: «2 (D/E)», con la categoría arriba y los túneles entre paréntesis.
            var categoria = Celda(celdas, c.Categoria);
            var tunel = c.Tunel >= 0 && c.Tunel != c.Categoria ? Celda(celdas, c.Tunel) : categoria is not null && EntreParentesis().Match(categoria) is { Success: true } p ? p.Groups[1].Value : null;
            leidas.Add(new FilaPeligrosa(numero, new DatosMercanciaPeligrosa(onu, Celda(celdas, c.Designacion), clase, Celda(celdas, c.Codigo), MercanciaPeligrosa.LeerGrupo(Celda(celdas, c.Grupo)),
                SinSigno(Celda(celdas, c.Etiquetas)), categoria is not null && PrimeraCifra().Match(categoria) is { Success: true } m ? m.Groups[1].Value[0] - '0' : null,
                MercanciaPeligrosa.LeerTunel(tunel), Limitada(Celda(celdas, c.Limitadas)), Celda(celdas, c.Disposiciones), SinSigno(Celda(celdas, c.Peligro)))));
        }

        return leidas.Count == 0 ? throw new InvalidDataException("El fichero no contiene ningún número ONU con su clase.") : new FicheroPeligrosas(leidas, noTransportables);
    }

    private static Columnas? Buscar(List<(int Numero, IReadOnlyList<string> Celdas)> filas)
    {
        // Un número de cada columna debajo de los títulos: es la Tabla A.
        for (var i = 0; i < Math.Min(filas.Count, FilasDeMembrete); i++)
        {
            var numeros = filas[i].Celdas.Select(c => new string(c.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant()).ToList();
            int De(string numero) => numeros.IndexOf(numero);
            if (De("1") >= 0 && De("2") >= 0 && De("3a") >= 0)
            {
                return new Columnas(De("1"), De("2"), De("3a"), De("3b"), De("4"), De("5"), De("6"), De("7a"), De("15"), -1, De("20"), i + 1);
            }
        }

        for (var i = 0; i < Math.Min(filas.Count, FilasDeMembrete); i++)
        {
            var titulos = filas[i].Celdas.Select(c => Signos().Replace(TextoPlano.SinAcentos(c.ToLowerInvariant()), " ").Trim()).ToList();
            int Cual(string[] nombres) => nombres.Select(n => titulos.IndexOf(n)).FirstOrDefault(x => x >= 0, -1);
            if (Cual(Onu) is var onu and >= 0 && Cual(Designacion) is var designacion and >= 0 && Cual(Clase) is var clase and >= 0)
            {
                return new Columnas(onu, designacion, clase, Cual(Codigo), Cual(Grupo), Cual(Etiquetas), Cual(Disposiciones), Cual(Limitadas), Cual(Categoria), Cual(Tunel), Cual(Peligro), i + 1);
            }
        }

        return null;
    }

    // «5 L», «500 ml», «1 kg» o «0». Lo demás («véase la DE 251») no es una cantidad.
    private static string? Limitada(string? texto) => texto is not null && Cantidad().Match(texto) is { Success: true } m ? string.Join(' ', m.Value.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)) : null;

    private static string? SinSigno(string? texto) => texto is null || texto.All(c => !char.IsLetterOrDigit(c)) ? null : texto;

    private static string? Celda(IReadOnlyList<string> celdas, int i) => i >= 0 && i < celdas.Count && celdas[i].Trim() is { Length: > 0 } v ? v : null;

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex Signos();

    [GeneratedRegex(@"prohibid|no (esta |estan )?(sometid|sujet)|exent", RegexOptions.IgnoreCase)]
    private static partial Regex NoSeTransporta();

    [GeneratedRegex(@"\(([^)]*)\)")]
    private static partial Regex EntreParentesis();

    [GeneratedRegex(@"^\s*([0-4])(?!\d)")]
    private static partial Regex PrimeraCifra();

    [GeneratedRegex(@"^\s*(0|\d+([.,]\d+)?\s*(ml|l|g|kg))(?![a-z0-9])", RegexOptions.IgnoreCase)]
    private static partial Regex Cantidad();
}
