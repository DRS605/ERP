using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>
/// Formato de una hoja A4 de etiquetas adhesivas: columnas y filas, medida de cada etiqueta y márgenes y
/// separaciones de la hoja, en milímetros. <see cref="Codigo"/> es el que se pide en la consulta.
/// </summary>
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
    float SeparacionVertical = 0)
{
    /// <summary>Etiquetas que caben en una hoja.</summary>
    public int PorHoja => Columnas * Filas;

    /// <summary>¿Caben las etiquetas, con sus márgenes y separaciones, en un A4 (210 × 297 mm)?</summary>
    public bool CabeEnA4 =>
        Columnas > 0 && Filas > 0 && Ancho > 0 && Alto > 0 && MargenSuperior >= 0 && MargenIzquierdo >= 0
        && SeparacionHorizontal >= 0 && SeparacionVertical >= 0
        && MargenIzquierdo + (Columnas * Ancho) + ((Columnas - 1) * SeparacionHorizontal) <= 210.01f
        && MargenSuperior + (Filas * Alto) + ((Filas - 1) * SeparacionVertical) <= 297.01f;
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

    /// <summary>El formato con ese código (sin distinguir mayúsculas), o null.</summary>
    public static FormatoEtiquetas? Buscar(string? codigo) =>
        string.IsNullOrWhiteSpace(codigo) ? null : Todos.FirstOrDefault(f => string.Equals(f.Codigo, codigo.Trim(), StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Hojas de etiquetas que imprimir: el formato, la posición de la primera hoja en la que se empieza (1 = arriba
/// a la izquierda, para aprovechar una hoja empezada) y el texto de cada etiqueta, línea a línea; la primera
/// línea va en negrita.
/// </summary>
public sealed record HojasEtiquetasPdf(
    string Titulo,
    FormatoEtiquetas Formato,
    IReadOnlyList<IReadOnlyList<string>> Etiquetas,
    int Posicion = 1,
    string? NombreArchivo = null)
{
    /// <summary>Hojas que ocupan las etiquetas desde la posición inicial.</summary>
    public int Hojas => Etiquetas.Count == 0 ? 0 : (int)Math.Ceiling((Posicion - 1 + Etiquetas.Count) / (double)Formato.PorHoja);
}

/// <summary>Puerto de generación del PDF de hojas de etiquetas.</summary>
public interface IGeneradorPdfEtiquetas
{
    byte[] Generar(HojasEtiquetasPdf hojas);
}

/// <summary>
/// Caso de uso: imprimir etiquetas (de correspondencia de terceros y, más adelante, de otros usos) sobre hojas
/// A4 adhesivas. Valida el formato, la posición inicial y el tope de etiquetas.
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

    /// <summary>Comprueba el título, el formato, la posición inicial, el tope y que ninguna etiqueta va vacía.</summary>
    public static Resultado Validar(HojasEtiquetasPdf? hojas)
    {
        if (hojas is null || string.IsNullOrWhiteSpace(hojas.Titulo))
        {
            return Resultado.Fallo(Error.Validacion("informe.titulo_requerido", "El impreso necesita un título."));
        }

        if (hojas.Formato is null || !hojas.Formato.CabeEnA4)
        {
            return Resultado.Fallo(Error.Validacion("etiquetas.formato_invalido", "El formato de etiquetas no cabe en una hoja A4."));
        }

        if (hojas.Posicion < 1 || hojas.Posicion > hojas.Formato.PorHoja)
        {
            return Resultado.Fallo(Error.Validacion("etiquetas.posicion_invalida",
                $"La primera etiqueta va entre la posición 1 y la {hojas.Formato.PorHoja} de la hoja."));
        }

        var etiquetas = hojas.Etiquetas ?? [];
        if (etiquetas.Count > MaximoEtiquetas)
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
