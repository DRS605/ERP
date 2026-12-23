using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>
/// Formato de una hoja de etiquetas adhesivas: columnas y filas, medida de cada etiqueta y márgenes y
/// separaciones de la hoja, en milímetros. <see cref="Codigo"/> es el que se pide en la consulta.
/// </summary>
/// <param name="AnchoHoja">El de un A4. En un rollo, cada etiqueta es una hoja.</param>
public sealed record FormatoEtiquetas(
    string Codigo,
    string Nombre,
    int Columnas,
    int Filas,
    float Ancho,
    float Alto,
    float MargenSuperior,
    float MargenIzquierdo,
    float SeparacionHorizontal = 0,
    float SeparacionVertical = 0,
    float AnchoHoja = 210,
    float AltoHoja = 297)
{
    /// <summary>Etiquetas que caben en una hoja.</summary>
    public int PorHoja => Columnas * Filas;

    /// <summary>De un rollo para una impresora de etiquetas: sale una por hoja.</summary>
    public bool EsRollo => PorHoja == 1 && Ancho == AnchoHoja && Alto == AltoHoja;

    /// <summary>Lo que se deja en blanco a cada lado de una etiqueta de artículo, en milímetros.</summary>
    public float MargenLados => Math.Clamp(Ancho * 0.04f, 1.2f, 4f);

    /// <summary>Lo que se deja en blanco arriba y abajo de una etiqueta de artículo, en milímetros.</summary>
    public float MargenBordes => Math.Clamp(Alto * 0.05f, 0.8f, 4f);

    /// <summary>¿Cabe ese código de barras de manera que se lea?</summary>
    public bool Admite(CodigoDeBarrasPdf codigo)
    {
        ArgumentNullException.ThrowIfNull(codigo);
        return codigo.AnchoMinimo <= Ancho - (2 * MargenLados);
    }

    /// <summary>¿Caben las etiquetas, con sus márgenes y separaciones, en la hoja?</summary>
    public bool Cabe =>
        Columnas > 0 && Filas > 0 && Ancho > 0 && Alto > 0 && MargenSuperior >= 0 && MargenIzquierdo >= 0
        && SeparacionHorizontal >= 0 && SeparacionVertical >= 0
        && MargenIzquierdo + (Columnas * Ancho) + ((Columnas - 1) * SeparacionHorizontal) <= AnchoHoja + 0.01f
        && MargenSuperior + (Filas * Alto) + ((Filas - 1) * SeparacionVertical) <= AltoHoja + 0.01f;
}

/// <summary>Las hojas de etiquetas A4 más comunes en papelería, por su medida.</summary>
public static class FormatosEtiquetas
{
    public const string Defecto = "70x37";

    public static IReadOnlyList<FormatoEtiquetas> Todos { get; } =
    [
        new("70x37", "70 × 37 mm · 24 por hoja (3 × 8)", 3, 8, 70f, 37f, 0.5f, 0f),
        new("70x42", "70 × 42,3 mm · 21 por hoja (3 × 7)", 3, 7, 70f, 42.3f, 0.45f, 0f),
        new("63x38", "63,5 × 38,1 mm · 21 por hoja (3 × 7)", 3, 7, 63.5f, 38.1f, 15.15f, 7.25f, 2.5f),
        new("105x37", "105 × 37 mm · 16 por hoja (2 × 8)", 2, 8, 105f, 37f, 0.5f, 0f),
        new("99x38", "99,1 × 38,1 mm · 14 por hoja (2 × 7)", 2, 7, 99.1f, 38.1f, 15.15f, 4.65f, 2.5f),
        new("99x67", "99,1 × 67,7 mm · 8 por hoja (2 × 4)", 2, 4, 99.1f, 67.7f, 13.1f, 4.65f, 2.5f),
    ];

    /// <summary>Las de los artículos: además, hojas de etiquetas pequeñas y los rollos más corrientes de las impresoras de etiquetas.</summary>
    public static IReadOnlyList<FormatoEtiquetas> DeArticulo { get; } =
    [
        new("38x21", "38,1 × 21,2 mm · 65 por hoja (5 × 13)", 5, 13, 38.1f, 21.2f, 10.7f, 4.75f, 2.5f),
        new("48x25", "48,5 × 25,4 mm · 44 por hoja (4 × 11)", 4, 11, 48.5f, 25.4f, 8.8f, 8f),
        new("52x29", "52,5 × 29,7 mm · 40 por hoja (4 × 10)", 4, 10, 52.5f, 29.7f, 0f, 0f),
        .. Todos,
        Rollo(50, 25), Rollo(57, 32), Rollo(58, 40), Rollo(100, 50), Rollo(100, 70), Rollo(100, 150),
    ];

    /// <summary>Etiquetas de esa medida en un rollo.</summary>
    public static FormatoEtiquetas Rollo(float ancho, float alto)
    {
        static string Mm(float n) => n.ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);
        return new($"rollo-{Mm(ancho)}x{Mm(alto)}", $"Rollo de {Mm(ancho).Replace('.', ',')} × {Mm(alto).Replace('.', ',')} mm", 1, 1, ancho, alto, 0f, 0f, 0f, 0f, ancho, alto);
    }

    /// <summary>El formato con ese código (sin distinguir mayúsculas), o null.</summary>
    public static FormatoEtiquetas? Buscar(string? codigo) => Buscar(codigo, Todos);

    /// <summary>El de una etiqueta de artículo. «rollo-60x35» es un rollo de esa medida aunque no esté en la lista.</summary>
    public static FormatoEtiquetas? BuscarDeArticulo(string? codigo)
    {
        if (Buscar(codigo, DeArticulo) is { } formato)
        {
            return formato;
        }

        var medidas = codigo?.Trim().ToLowerInvariant() is { } c && c.StartsWith("rollo-", StringComparison.Ordinal) ? c["rollo-".Length..].Split('x') : [];
        return medidas.Length == 2 && Medida(medidas[0]) is { } ancho && Medida(medidas[1]) is { } alto ? Rollo(ancho, alto) : null;
    }

    private static float? Medida(string texto) =>
        float.TryParse(texto, System.Globalization.NumberStyles.AllowDecimalPoint, System.Globalization.CultureInfo.InvariantCulture, out var n) && n is >= 15f and <= 300f ? n : null;

    private static FormatoEtiquetas? Buscar(string? codigo, IReadOnlyList<FormatoEtiquetas> formatos) =>
        string.IsNullOrWhiteSpace(codigo) ? null : formatos.FirstOrDefault(f => string.Equals(f.Codigo, codigo.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Hojas de etiquetas que imprimir: el formato, la posición de la primera hoja en la que se empieza (1 = arriba
/// a la izquierda, para aprovechar una hoja empezada) y el texto de cada etiqueta, línea a línea; la primera
/// línea va en negrita.
/// </summary>
/// <param name="Articulos">En lugar de texto, etiquetas de artículos.</param>
public sealed record HojasEtiquetasPdf(
    string Titulo,
    FormatoEtiquetas Formato,
    IReadOnlyList<IReadOnlyList<string>> Etiquetas,
    int Posicion = 1,
    string? NombreArchivo = null,
    IReadOnlyList<EtiquetaArticuloPdf>? Articulos = null)
{
    /// <summary>Hojas que ocupan las etiquetas desde la posición inicial.</summary>
    public int Hojas => Cuantas == 0 ? 0 : (int)Math.Ceiling((Posicion - 1 + Cuantas) / (double)Formato.PorHoja);

    /// <summary>Etiquetas que salen.</summary>
    public int Cuantas => Articulos?.Count ?? Etiquetas.Count;
}

/// <summary>La etiqueta de un artículo: lo que no lleva, null. El nombre va arriba, el código de barras en medio y el precio grande.</summary>
/// <param name="Unidad">Si es de una caja, cuántas unidades lleva: «Caja de 12».</param>
/// <param name="Precio">Con su moneda: «12,95 €».</param>
/// <param name="Detalle">Debajo del precio: a cuánto sale el kilo o que no lleva el IVA.</param>
/// <param name="Lote">Con su caducidad: «Lote L25 · Cad. 31/03/2027».</param>
public sealed record EtiquetaArticuloPdf(string? Nombre, string? Codigo, CodigoDeBarrasPdf? Barras, string? Unidad = null, string? Precio = null, string? Detalle = null, string? Lote = null, string? Marca = null)
{
    /// <summary>El nombre es el código que hay que leer de lejos (una ubicación): va lo más grande que quepa y no se repite debajo de las barras.</summary>
    public bool Titular { get; init; }
}

/// <summary>Puerto de generación del PDF de hojas de etiquetas.</summary>
public interface IGeneradorPdfEtiquetas
{
    byte[] Generar(HojasEtiquetasPdf hojas);

    /// <summary>La primera etiqueta sola, en PNG.</summary>
    byte[] Muestra(HojasEtiquetasPdf hojas);
}

/// <summary>
/// Caso de uso: imprimir etiquetas (de correspondencia de terceros y de artículos) sobre hojas adhesivas o en
/// rollo. Valida el formato, la posición inicial y el tope de etiquetas.
/// </summary>
public sealed class GenerarPdfEtiquetas
{
    /// <summary>Tope de etiquetas por impreso (red de seguridad frente a peticiones enormes).</summary>
    public const int MaximoEtiquetas = 5_000;

    /// <summary>Copias de cada etiqueta como mucho.</summary>
    public const int MaximoCopias = 10;

    private readonly IGeneradorPdfEtiquetas _generador;
    private readonly IReloj _reloj;

    public GenerarPdfEtiquetas(IGeneradorPdfEtiquetas generador, IReloj reloj)
    {
        _generador = generador;
        _reloj = reloj;
    }

    public Resultado<DocumentoPdf> Ejecutar(HojasEtiquetasPdf hojas)
    {
        var valido = Validar(hojas);
        if (valido.EsFallo)
        {
            return Resultado.Fallo<DocumentoPdf>(valido.Error);
        }

        var nombre = string.IsNullOrWhiteSpace(hojas.NombreArchivo) ? $"{GenerarPdfFicha.Slug(hojas.Titulo)}-{_reloj.Hoy:yyyyMMdd}.pdf" : hojas.NombreArchivo!;
        return Resultado.Ok(new DocumentoPdf(nombre, _generador.Generar(hojas)));
    }

    /// <summary>Cómo queda la primera etiqueta, en PNG. Null si no hay ninguna o no se pueden imprimir.</summary>
    public byte[]? Muestra(HojasEtiquetasPdf hojas) => Validar(hojas).EsCorrecto && hojas.Cuantas > 0 ? _generador.Muestra(hojas) : null;

    /// <summary>Comprueba el título, el formato, la posición inicial, el tope y que ninguna etiqueta va vacía.</summary>
    public static Resultado Validar(HojasEtiquetasPdf? hojas)
    {
        if (hojas is null || string.IsNullOrWhiteSpace(hojas.Titulo))
        {
            return Resultado.Fallo(Error.Validacion("informe.titulo_requerido", "El impreso necesita un título."));
        }

        if (hojas.Formato is null || !hojas.Formato.Cabe)
        {
            return Resultado.Fallo(Error.Validacion("etiquetas.formato_invalido", "Las etiquetas de ese formato no caben en la hoja."));
        }

        if (hojas.Posicion < 1 || hojas.Posicion > hojas.Formato.PorHoja)
        {
            return Resultado.Fallo(Error.Validacion("etiquetas.posicion_invalida",
                $"La primera etiqueta va entre la posición 1 y la {hojas.Formato.PorHoja} de la hoja."));
        }

        var etiquetas = hojas.Etiquetas ?? [];
        if (hojas.Cuantas > MaximoEtiquetas)
        {
            return Resultado.Fallo(Error.Validacion("etiquetas.demasiadas", $"No se pueden imprimir más de {MaximoEtiquetas} etiquetas de una vez; acota el filtro."));
        }

        if (etiquetas.Any(e => e is null || !e.Any(l => !string.IsNullOrWhiteSpace(l))))
        {
            return Resultado.Fallo(Error.Validacion("etiquetas.vacia", "Cada etiqueta necesita al menos una línea de texto."));
        }

        return Resultado.Ok();
    }
}
