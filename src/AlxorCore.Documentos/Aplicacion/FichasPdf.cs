using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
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
    string? NombreArchivo = null)
{
    /// <summary>Texto libre al final (las observaciones de un documento).</summary>
    public string? Texto { get; init; }

    /// <summary>Es para un tercero, en este idioma: sin la fecha de impresión, y con la cabecera y el pie traducidos. Null = para la empresa.</summary>
    public string? Idioma { get; init; }

    /// <summary>Quién firma: un recuadro para cada uno al final. Null = no se firma.</summary>
    public IReadOnlyList<string>? Firmas { get; init; }
}

/// <summary>
/// Varias fichas en un mismo impreso (el detalle de un listado de terceros): el título común va en la cabecera
/// de cada página y cada ficha lleva su banda con <see cref="FichaPdf.Titulo"/>. Con <see cref="UnaPorPagina"/>
/// cada ficha empieza en página nueva; si no, van seguidas. Sin fichas se imprime <see cref="SinDatos"/>.
/// </summary>
public sealed record LibroFichasPdf(
    string Titulo,
    string? Subtitulo,
    IReadOnlyList<FichaPdf> Fichas,
    bool UnaPorPagina = false,
    string? NombreArchivo = null,
    string? SinDatos = null);

/// <summary>Puerto de generación del PDF de una ficha por secciones con la plantilla de la empresa.</summary>
public interface IGeneradorPdfFicha
{
    byte[] Generar(FichaPdf datos, EmpresaDto emisor);

    /// <summary>Un libro de fichas: varias en el mismo PDF bajo un título común.</summary>
    byte[] GenerarLibro(LibroFichasPdf libro, EmpresaDto emisor);
}

/// <summary>
/// Caso de uso: generar el PDF de una ficha por secciones con la cabecera y el pie de la empresa activa.
/// Valida la entrada (título, columnas de cada sección y tope de filas) y resuelve el emisor.
/// </summary>
public sealed class GenerarPdfFicha
{
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorPdfFicha _generador;
    private readonly IReloj _reloj;

    public GenerarPdfFicha(IConsultaEmpresas empresas, IGeneradorPdfFicha generador, IReloj reloj)
    {
        _reloj = reloj;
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
        var nombre = string.IsNullOrWhiteSpace(datos.NombreArchivo) ? $"{Slug(datos.Titulo)}-{_reloj.Hoy:yyyyMMdd}.pdf" : datos.NombreArchivo!;
        return Resultado.Ok(new DocumentoPdf(nombre, bytes));
    }

    /// <summary>Tope de fichas por libro (red de seguridad frente a peticiones enormes).</summary>
    public const int MaximoFichas = 2_000;

    /// <summary>
    /// Genera el PDF de un libro de fichas con la cabecera y el pie de la empresa. Valida el título, las columnas
    /// de cada sección y los topes de fichas y de filas (contadas entre todas las fichas).
    /// </summary>
    public async Task<Resultado<DocumentoPdf>> LibroAsync(Guid empresaId, LibroFichasPdf libro, CancellationToken ct = default)
    {
        var valido = Validar(libro);
        if (valido.EsFallo)
        {
            return Resultado.Fallo<DocumentoPdf>(valido.Error);
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var bytes = _generador.GenerarLibro(libro, empresa);
        var nombre = string.IsNullOrWhiteSpace(libro.NombreArchivo) ? $"{Slug(libro.Titulo)}-{_reloj.Hoy:yyyyMMdd}.pdf" : libro.NombreArchivo!;
        return Resultado.Ok(new DocumentoPdf(nombre, bytes));
    }

    /// <summary>Comprueba que el libro se puede imprimir (título, columnas y topes de fichas y filas).</summary>
    public static Resultado Validar(LibroFichasPdf? libro)
    {
        if (libro is null || string.IsNullOrWhiteSpace(libro.Titulo))
        {
            return Resultado.Fallo(Error.Validacion("informe.titulo_requerido", "El impreso necesita un título."));
        }

        var fichas = libro.Fichas ?? [];
        if (fichas.Count > MaximoFichas)
        {
            return Resultado.Fallo(Error.Validacion("informe.demasiadas_fichas",
                $"El impreso supera el máximo de {MaximoFichas} fichas; acota el filtro."));
        }

        if (fichas.Any(f => string.IsNullOrWhiteSpace(f.Titulo)) || fichas.SelectMany(f => f.Secciones).Any(s => s.Columnas is null || s.Columnas.Count == 0))
        {
            return Resultado.Fallo(Error.Validacion("informe.sin_columnas", "Cada ficha necesita su título y cada sección sus columnas."));
        }

        if (fichas.SelectMany(f => f.Secciones).Sum(s => s.Filas?.Count ?? 0) > GenerarPdfInforme.MaximoFilas)
        {
            return Resultado.Fallo(Error.Validacion("informe.demasiadas_filas",
                $"El impreso supera el máximo de {GenerarPdfInforme.MaximoFilas} filas; acota el filtro."));
        }

        return Resultado.Ok();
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
