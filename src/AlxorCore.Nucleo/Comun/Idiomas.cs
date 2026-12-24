using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Comun;

/// <param name="Codigo">El de la ISO 639-1, en minúsculas.</param>
/// <param name="Nombre">En español, para elegirlo.</param>
public sealed record Idioma(string Codigo, string Nombre);

/// <summary>Los idiomas en los que se imprimen y se envían los documentos. En las fichas, sin idioma es en español.</summary>
public static class Idiomas
{
    public const string Espanol = "es";

    /// <summary>El orden es el de las columnas de las tablas de textos.</summary>
    public static readonly IReadOnlyList<Idioma> Disponibles =
    [
        new(Espanol, "Español"), new("en", "Inglés"), new("fr", "Francés"), new("de", "Alemán"), new("it", "Italiano"), new("pt", "Portugués"),
    ];

    /// <summary>Los que se traducen: todos menos el español, en el que está escrito todo.</summary>
    public static readonly IReadOnlyList<Idioma> Traducibles = Disponibles.Skip(1).ToList();

    /// <summary>El idioma que se elige en una ficha o al imprimir: null si es el español o no se dice ninguno.</summary>
    public static Resultado<string?> Leer(string? idioma)
    {
        var texto = idioma?.Trim();
        if (string.IsNullOrEmpty(texto))
        {
            return Resultado.Ok<string?>(null);
        }

        var elegido = Disponibles.FirstOrDefault(d => string.Equals(d.Codigo, texto, StringComparison.OrdinalIgnoreCase) || string.Equals(d.Nombre, texto, StringComparison.OrdinalIgnoreCase));
        return elegido is null
            ? Resultado.Fallo<string?>(Error.Validacion("idioma.desconocido", $"El idioma «{texto}» no está entre los de los documentos: {string.Join(", ", Disponibles.Select(d => $"{d.Nombre.ToLowerInvariant()} ({d.Codigo})"))}."))
            : Resultado.Ok(elegido.Codigo == Espanol ? null : elegido.Codigo);
    }

    /// <summary>En qué idioma se imprime un documento: en el que se pide o, si no se dice, en el suyo. Null = en español.</summary>
    public static Resultado<string?> Elegir(string? pedido, string? suyo) => string.IsNullOrWhiteSpace(pedido) ? Resultado.Ok(suyo) : Leer(pedido);

    /// <summary>Su sitio en las tablas de textos: 0, el español.</summary>
    public static int Posicion(string? idioma)
    {
        for (var i = 1; i < Disponibles.Count; i++)
        {
            if (string.Equals(Disponibles[i].Codigo, idioma, StringComparison.OrdinalIgnoreCase))
            {
                return i;
            }
        }

        return 0;
    }
}

/// <summary>El nombre de un maestro (un artículo, una forma de pago, un cargo) en los otros idiomas de los documentos, por código de idioma.</summary>
public static class Traducciones
{
    public static readonly IReadOnlyDictionary<string, string> Ninguna = new Dictionary<string, string>();

    /// <summary>Las que llegan de la pantalla: sin las vacías y con los códigos en minúsculas.</summary>
    public static Resultado<IReadOnlyDictionary<string, string>> Leer(IReadOnlyDictionary<string, string?>? textos, int longitudMaxima)
    {
        var leidas = new SortedDictionary<string, string>(StringComparer.Ordinal);
        foreach (var (codigo, texto) in textos ?? new Dictionary<string, string?>())
        {
            if (string.IsNullOrWhiteSpace(texto))
            {
                continue;
            }

            var idioma = Idiomas.Leer(codigo);
            if (idioma.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyDictionary<string, string>>(idioma.Error);
            }

            if (idioma.Valor is not { } otro)
            {
                return Resultado.Fallo<IReadOnlyDictionary<string, string>>(Error.Validacion("idioma.espanol_no_se_traduce", "El nombre en español ya está indicado: indica los de los otros idiomas."));
            }

            var limpio = texto.Trim();
            if (limpio.Length > longitudMaxima)
            {
                return Resultado.Fallo<IReadOnlyDictionary<string, string>>(Error.Validacion("idioma.texto_largo",
                    $"El nombre en {Idiomas.Disponibles[Idiomas.Posicion(otro)].Nombre.ToLowerInvariant()} no puede pasar de {longitudMaxima} caracteres."));
            }

            leidas[otro] = limpio;
        }

        return Resultado.Ok<IReadOnlyDictionary<string, string>>(leidas);
    }
}
