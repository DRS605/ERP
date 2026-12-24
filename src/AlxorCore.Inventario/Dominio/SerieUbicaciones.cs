using System.Globalization;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Inventario.Dominio;

/// <summary>
/// Qué ubicaciones se dan de alta de una vez. Cada tramo es una lista («A, B, D»), un intervalo de números («1-12», o «01-12» para
/// que lleven ceros) o de letras («A-F»), o varios a la vez («1-4, 7»). El que se deja en blanco no entra en el código.
/// </summary>
/// <param name="Zona">Una sola: no es un intervalo.</param>
public sealed record PatronUbicaciones(string? Zona = null, string? Pasillos = null, string? Estanterias = null, string? Alturas = null, string? Huecos = null, string? Separador = "-");

/// <summary>Las ubicaciones de un <see cref="PatronUbicaciones"/>, en el orden en que se recorren.</summary>
public static class SerieUbicaciones
{
    /// <summary>Las que se pueden dar de alta de una vez.</summary>
    public const int Maximo = 5000;

    private const int MaximoSeparador = 3;

    public static Resultado<IReadOnlyList<DatosUbicacion>> Generar(PatronUbicaciones patron)
    {
        ArgumentNullException.ThrowIfNull(patron);
        var separador = patron.Separador?.Trim() ?? string.Empty;
        if (separador.Length > MaximoSeparador)
        {
            return Fallo($"El separador no puede pasar de {MaximoSeparador} caracteres.");
        }

        var tramos = new List<IReadOnlyList<string?>>();
        foreach (var (texto, que) in new[] { (patron.Pasillos, "los pasillos"), (patron.Estanterias, "las estanterías"), (patron.Alturas, "las alturas"), (patron.Huecos, "los huecos") })
        {
            var valores = Valores(texto, que);
            if (valores.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyList<DatosUbicacion>>(valores.Error);
            }

            tramos.Add(valores.Valor.Count == 0 ? [null] : [.. valores.Valor]);
        }

        if (tramos.TrueForAll(t => t is [null]))
        {
            return Fallo("Indica al menos los pasillos, las estanterías, las alturas o los huecos.");
        }

        var cuantas = tramos.Aggregate(1L, (total, t) => total * t.Count);
        if (cuantas > Maximo)
        {
            return Fallo($"Son {cuantas} ubicaciones y se pueden crear {Maximo} a la vez: créalas por zonas o por pasillos.");
        }

        var zona = Almacen.Texto(patron.Zona);
        var ubicaciones = (from pasillo in tramos[0]
                           from estanteria in tramos[1]
                           from altura in tramos[2]
                           from hueco in tramos[3]
                           select new DatosUbicacion(string.Join(separador, new[] { zona, pasillo, estanteria, altura, hueco }.Where(t => t is not null)))
                           {
                               Zona = zona, Pasillo = pasillo, Estanteria = estanteria, Altura = altura, Hueco = hueco,
                           }).ToList();
        if (ubicaciones.Find(u => u.Codigo!.Length > Ubicacion.LongitudMaximaCodigo) is { } larga)
        {
            return Fallo($"El código «{larga.Codigo}» pasa de {Ubicacion.LongitudMaximaCodigo} caracteres.");
        }

        // Sin separador, «1» y «11» de dos tramos dan el mismo código que «11» y «1».
        return ubicaciones.GroupBy(u => u.Codigo, StringComparer.OrdinalIgnoreCase).FirstOrDefault(g => g.Skip(1).Any()) is { } repetido
            ? Fallo($"El código «{repetido.Key}» está duplicado: indica un separador o elimina el repetido.")
            : Resultado.Ok<IReadOnlyList<DatosUbicacion>>(ubicaciones);
    }

    /// <summary>Los valores de un tramo: «1-3, 5» → 1, 2, 3, 5. Vacío si no dice nada.</summary>
    public static Resultado<IReadOnlyList<string>> Valores(string? texto, string que = "los valores")
    {
        var valores = new List<string>();
        foreach (var parte in (texto ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var extremos = parte.Split('-', StringSplitOptions.TrimEntries);
            if (extremos.Length == 1)
            {
                valores.Add(parte);
                continue;
            }

            if (extremos.Length != 2 || Intervalo(extremos[0], extremos[1]) is not { } intervalo)
            {
                return Resultado.Fallo<IReadOnlyList<string>>(Error.Validacion("ubicacion.serie_invalida",
                    $"«{parte}» no es válido para {que}: indica un intervalo de menor a mayor, de números (1-12) o de letras (A-F), o los valores separados por comas."));
            }

            valores.AddRange(intervalo);
            if (valores.Count > Maximo)
            {
                return Resultado.Fallo<IReadOnlyList<string>>(Error.Validacion("ubicacion.serie_invalida", $"«{parte}» supera el máximo de {Maximo} valores."));
            }
        }

        return Resultado.Ok<IReadOnlyList<string>>(valores);
    }

    private static List<string>? Intervalo(string desde, string hasta)
    {
        if (desde is [>= 'A' and <= 'Z' or >= 'a' and <= 'z'] && hasta is [>= 'A' and <= 'Z' or >= 'a' and <= 'z']
            && char.IsUpper(desde[0]) == char.IsUpper(hasta[0]) && desde[0] <= hasta[0])
        {
            return Enumerable.Range(desde[0], hasta[0] - desde[0] + 1).Select(c => ((char)c).ToString()).ToList();
        }

        if (!int.TryParse(desde, NumberStyles.None, CultureInfo.InvariantCulture, out var a) || !int.TryParse(hasta, NumberStyles.None, CultureInfo.InvariantCulture, out var b)
            || a > b || b - a >= Maximo)
        {
            return null;
        }

        // «01-12» lleva ceros; «1-12», no.
        var cifras = desde.StartsWith('0') && desde.Length > 1 ? desde.Length : 1;
        return Enumerable.Range(a, b - a + 1).Select(n => n.ToString(CultureInfo.InvariantCulture).PadLeft(cifras, '0')).ToList();
    }

    private static Resultado<IReadOnlyList<DatosUbicacion>> Fallo(string mensaje) =>
        Resultado.Fallo<IReadOnlyList<DatosUbicacion>>(Error.Validacion("ubicacion.serie_invalida", mensaje));
}
