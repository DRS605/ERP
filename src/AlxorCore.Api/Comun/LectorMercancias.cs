using System.Text.RegularExpressions;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Api.Comun;

/// <summary>
/// Lee la nomenclatura combinada de un Excel o un CSV: el fichero de la Agencia Tributaria («Estructura NC»), el de Eurostat o una lista
/// propia. Reconoce las columnas por su nombre o por lo que llevan. Las partidas y subpartidas no son códigos que se declaren, pero dan
/// sentido a los que cuelgan de ellas («- Los demás»): cada código se queda con su descripción entera.
/// </summary>
public static partial class LectorMercancias
{
    public const int MaximoFilas = 60_000;

    private const int FilasDeMembrete = 30;

    private static readonly string[] NombresCodigo = ["cn code", "codigo nc", "codigo nc8", "nc8", "nc", "codigo taric", "taric", "codigo de mercancia", "codigo mercancia", "codigo intrastat", "intrastat",
        "nomenclatura combinada", "nomenclatura", "codigo", "partida", "cn", "code"];

    private static readonly string[] NombresDescripcion = ["name es", "descripcion", "designacion de la mercancia", "designacion de las mercancias", "designacion", "denominacion", "texto", "nombre", "mercancia", "name en",
        "description", "name"];

    private static readonly string[] NombresUnidad = ["su", "unidad suplementaria", "unidades suplementarias", "ud suplementaria", "uds suplementarias", "u suplementaria", "suplementaria", "unidad suplem", "us", "unidad",
        "supplementary unit", "supp unit"];

    /// <exception cref="InvalidDataException">No es un Excel ni un texto, o no se encuentra ningún código.</exception>
    public static FicheroMercancias Leer(byte[] contenido)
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

        var (codigo, descripcion, unidad, primera) = Columnas(filas);
        if (codigo < 0)
        {
            throw new InvalidDataException("No se encuentra ninguna columna con códigos de 8 o 10 cifras.");
        }

        var datos = filas.Skip(primera).ToList();
        // Sin partidas ni guiones no hay árbol: cada descripción ya está entera.
        var conArbol = descripcion >= 0 && datos.Exists(f => Celda(f.Celdas, descripcion) is { } d && Guiones(d).Nivel > 0);
        var rama = new List<(int Nivel, string Texto)>();
        var codigos = new List<FilaMercancia>();
        foreach (var (numero, celdas) in datos)
        {
            var texto = descripcion >= 0 ? Celda(celdas, descripcion) : null;
            var nc = Codigo(Celda(celdas, codigo));
            if (conArbol && texto is not null)
            {
                var (nivel, propio) = Guiones(texto);
                rama.RemoveAll(r => r.Nivel >= nivel);
                // Las secciones y los capítulos («01», «I») agrupan demasiado para describir una mercancía.
                if (nivel > 0 || !EsCapitulo(Celda(celdas, codigo), propio))
                {
                    rama.Add((nivel, propio));
                }
                else
                {
                    rama.Clear();
                }

                texto = Entera(rama);
            }

            if (nc is not null)
            {
                codigos.Add(new FilaMercancia(numero, nc, string.IsNullOrWhiteSpace(texto) ? null : texto, unidad >= 0 ? Celda(celdas, unidad) : null));
            }
        }

        return codigos.Count == 0 ? throw new InvalidDataException("El fichero no contiene ningún código de 8 o 10 cifras.") : new FicheroMercancias(codigos, descripcion >= 0, unidad >= 0);
    }

    private static (int Codigo, int Descripcion, int Unidad, int Primera) Columnas(List<(int Numero, IReadOnlyList<string> Celdas)> filas)
    {
        for (var i = 0; i < Math.Min(filas.Count, FilasDeMembrete); i++)
        {
            var titulos = filas[i].Celdas.Select(c => Signos().Replace(TextoPlano.SinAcentos(c.ToLowerInvariant()), " ").Trim()).ToList();
            int Cual(string[] nombres) => nombres.Select(n => titulos.IndexOf(n)).FirstOrDefault(x => x >= 0, -1);
            if (Cual(NombresCodigo) is var codigo and >= 0 && filas.Skip(i + 1).Any(f => Codigo(Celda(f.Celdas, codigo)) is not null))
            {
                return (codigo, Cual(NombresDescripcion), Cual(NombresUnidad), i + 1);
            }
        }

        // Sin títulos: los códigos están donde más haya, la descripción es lo más largo y la unidad, donde todo lo escrito son unidades.
        var ancho = filas.Count == 0 ? 0 : filas.Max(f => f.Celdas.Count);
        var columnas = Enumerable.Range(0, ancho).Select(c => (Indice: c, Valores: filas.Select(f => Celda(f.Celdas, c)).OfType<string>().ToList())).ToList();
        var deCodigo = columnas.Select(c => (c.Indice, Cuantos: c.Valores.Count(v => Codigo(v) is not null))).Where(c => c.Cuantos > 0).OrderByDescending(c => c.Cuantos).Select(c => c.Indice).FirstOrDefault(-1);
        var resto = columnas.Where(c => c.Indice != deCodigo && c.Valores.Count > 0).ToList();
        var deUnidad = resto.Where(c => c.Valores.All(EsUnidad) && c.Valores.Exists(v => v != "-")).Select(c => c.Indice).FirstOrDefault(-1);
        var deTexto = resto.Where(c => c.Indice != deUnidad && c.Valores.Average(v => v.Length) >= 8 && !c.Valores.TrueForAll(v => v.All(x => char.IsAsciiDigit(x) || x == ' ')))
            .OrderByDescending(c => c.Valores.Average(v => v.Length)).Select(c => c.Indice).FirstOrDefault(-1);
        return (deCodigo, deTexto, deUnidad, 0);
    }

    private static bool EsUnidad(string valor)
    {
        _ = UnidadesSuplementarias.Buscar(valor, out var reconocida);
        return reconocida;
    }

    private static string? Codigo(string? texto) => CodigoMercancia.DeHojaDeCalculo(texto) is { } codigo && CodigoMercancia.EsValido(codigo) ? codigo : null;

    // «-- Reproductores de raza pura» está dos niveles por debajo de su partida.
    private static (int Nivel, string Texto) Guiones(string descripcion)
    {
        var nivel = 0;
        var i = 0;
        for (; i < descripcion.Length && (descripcion[i] is '-' or '–' or '—' || char.IsWhiteSpace(descripcion[i])); i++)
        {
            nivel += char.IsWhiteSpace(descripcion[i]) ? 0 : 1;
        }

        return (nivel, string.Join(' ', descripcion[i..].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).TrimEnd(':', ' '));
    }

    private static bool EsCapitulo(string? codigo, string texto) =>
        codigo is { Length: <= 2 } || (codigo is not null && Romano().IsMatch(codigo)) || Rotulo().IsMatch(TextoPlano.SinAcentos(texto));

    // Con el sitio justo, se conserva lo más concreto.
    private static string Entera(List<(int Nivel, string Texto)> rama)
    {
        var partes = rama.Where(r => r.Texto.Length > 0).Select(r => r.Texto).ToList();
        while (partes.Count > 1 && partes.Sum(p => p.Length + 3) > CodigoMercancia.LongitudMaximaDescripcion)
        {
            partes.RemoveAt(0);
        }

        var entera = string.Join(" › ", partes);
        return entera.Length > CodigoMercancia.LongitudMaximaDescripcion ? entera[..(CodigoMercancia.LongitudMaximaDescripcion - 1)] + "…" : entera;
    }

    private static string? Celda(IReadOnlyList<string> celdas, int i) => i >= 0 && i < celdas.Count && celdas[i].Trim() is { Length: > 0 } v ? v : null;

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex Signos();

    [GeneratedRegex(@"^[IVXL]+$")]
    private static partial Regex Romano();

    [GeneratedRegex(@"^(seccion|capitulo)\b", RegexOptions.IgnoreCase)]
    private static partial Regex Rotulo();
}
