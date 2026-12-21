using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Un dato de la cabecera de una ficha imprimible: etiqueta y valor ya formateado.</summary>
public sealed record FichaPdfDato(string Etiqueta, string Valor);

/// <summary>Tono con el que se resalta una cifra o un aviso de la ficha.</summary>
public static class TonoFichaPdf
{
    public const string Normal = "normal";
    public const string Bien = "bien";
    public const string Aviso = "aviso";
    public const string Alerta = "alerta";
}

/// <summary>Una cifra destacada de la ficha (p. ej. «Riesgo 12.300,00 €»), con su nota y su tono.</summary>
public sealed record FichaPdfCifra(string Etiqueta, string Valor, string? Nota = null, string Tono = TonoFichaPdf.Normal);

/// <summary>
/// Una sección de la ficha: un título y una tabla (columnas, filas ya formateadas y totales opcionales). Sin
/// filas se imprime <see cref="SinDatos"/>; <see cref="Nota"/> va debajo de la tabla.
/// </summary>
public sealed record FichaPdfSeccion(
    string Titulo,
    IReadOnlyList<InformePdfColumna> Columnas,
    IReadOnlyList<IReadOnlyList<string>> Filas,
    IReadOnlyList<string>? Totales = null,
    string? SinDatos = null,
    string? Nota = null);

/// <summary>Un aviso de la ficha (un bloqueo, un límite superado…), con su tono.</summary>
public sealed record FichaPdfAviso(string Texto, string Tono = TonoFichaPdf.Aviso);

/// <summary>
/// Datos de una <b>ficha imprimible por secciones</b> (A4 vertical), independiente del origen: título y
/// subtítulo, los datos de cabecera en pares etiqueta-valor, las cifras destacadas, los avisos y las
/// secciones con su tabla. La usan la ficha de situación de clientes y proveedores y los listados de terceros.
/// </summary>
public sealed record FichaPdf(
    string Titulo,
    string? Subtitulo,
    IReadOnlyList<FichaPdfDato> Datos,
    IReadOnlyList<FichaPdfCifra> Cifras,
    IReadOnlyList<FichaPdfSeccion> Secciones,
    IReadOnlyList<FichaPdfAviso>? Avisos = null,
    string? NombreArchivo = null);

/// <summary>Puerto de generación del PDF de una ficha por secciones con la plantilla de la empresa.</summary>
public interface IGeneradorPdfFicha
{
    byte[] Generar(FichaPdf datos, EmpresaDto emisor);
}

/// <summary>
/// Caso de uso: generar el PDF de una ficha por secciones con la cabecera y el pie de la empresa activa.
/// Valida la entrada (título, columnas de cada sección y tope de filas) y resuelve el emisor.
/// </summary>
public sealed class GenerarPdfFicha
{
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorPdfFicha _generador;

    public GenerarPdfFicha(IConsultaEmpresas empresas, IGeneradorPdfFicha generador)
    {
        _empresas = empresas;
        _generador = generador;
    }

    public async Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, FichaPdf datos, CancellationToken ct = default)
    {
        if (datos is null || string.IsNullOrWhiteSpace(datos.Titulo))
        {
            return Resultado.Fallo<DocumentoPdf>(Error.Validacion("informe.titulo_requerido", "La ficha necesita un título."));
        }

        if (datos.Secciones.Any(s => s.Columnas is null || s.Columnas.Count == 0))
        {
            return Resultado.Fallo<DocumentoPdf>(Error.Validacion("informe.sin_columnas", "Cada sección de la ficha necesita sus columnas."));
        }

        if (datos.Secciones.Sum(s => s.Filas?.Count ?? 0) > GenerarPdfInforme.MaximoFilas)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.Validacion("informe.demasiadas_filas",
                $"La ficha supera el máximo de {GenerarPdfInforme.MaximoFilas} filas; acota el filtro."));
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var bytes = _generador.Generar(datos, empresa);
        var nombre = string.IsNullOrWhiteSpace(datos.NombreArchivo) ? $"{Slug(datos.Titulo)}-{DateTime.UtcNow:yyyyMMdd}.pdf" : datos.NombreArchivo!;
        return Resultado.Ok(new DocumentoPdf(nombre, bytes));
    }

    /// <summary>
    /// Texto apto para el nombre de un archivo: minúsculas sin acentos, letras y dígitos separados por guiones. Las
    /// vocales acentuadas, la eñe y la ce cedilla se cambian a mano: la aplicación corre en modo de globalización
    /// invariante, sin normalización Unicode.
    /// </summary>
    public static string Slug(string texto)
    {
        var limpio = new string((texto ?? string.Empty).Trim().ToLowerInvariant()
            .Select(SinAcento)
            .Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-').ToArray());
        limpio = string.Join("-", limpio.Split('-', StringSplitOptions.RemoveEmptyEntries));
        return limpio.Length == 0 ? "ficha" : limpio;
    }

    private static char SinAcento(char c) => c switch
    {
        'á' or 'à' or 'ä' or 'â' => 'a',
        'é' or 'è' or 'ë' or 'ê' => 'e',
        'í' or 'ì' or 'ï' or 'î' => 'i',
        'ó' or 'ò' or 'ö' or 'ô' => 'o',
        'ú' or 'ù' or 'ü' or 'û' => 'u',
        'ñ' => 'n',
        'ç' => 'c',
        _ => c,
    };
}
