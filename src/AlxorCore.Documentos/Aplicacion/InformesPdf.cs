using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>
/// Columna de un informe imprimible: su título, si es numérica (alineación a la derecha) y, si se indica, su
/// anchura relativa (sin ella, 2 las de texto y 1,1 las numéricas).
/// </summary>
public sealed record InformePdfColumna(string Titulo, bool Numerica, float? Peso = null);

/// <summary>
/// Datos de un <b>informe tabular imprimible</b>, independientes del origen: título, subtítulo, columnas,
/// filas (celdas ya formateadas como texto) y una fila opcional de totales. La interfaz lo compone a partir
/// de la tabla que el usuario está viendo (columnas visibles, filas filtradas y agregados).
/// </summary>
/// <param name="Vertical">En hoja vertical, para lo que tiene pocas columnas.</param>
public sealed record InformePdf(
    string Titulo,
    string? Subtitulo,
    IReadOnlyList<InformePdfColumna> Columnas,
    IReadOnlyList<IReadOnlyList<string>> Filas,
    IReadOnlyList<string>? Totales,
    IReadOnlyList<string>? Estilos = null,
    bool Vertical = false);

/// <summary>Estilo de una fila del informe: cabecera de grupo, subtotal o fila normal.</summary>
public static class EstiloFilaInforme
{
    public const string Grupo = "grupo";
    public const string Subtotal = "subtotal";
}

/// <summary>Puerto de generación del PDF de un informe genérico con la plantilla de la empresa.</summary>
public interface IGeneradorPdfInforme
{
    byte[] Generar(InformePdf datos, EmpresaDto emisor);
}

/// <summary>
/// Caso de uso: generar el PDF de un informe tabular con la cabecera y el pie de la empresa activa
/// (logotipo, color, dirección y pie). Valida la entrada y resuelve el emisor.
/// </summary>
public sealed class GenerarPdfInforme
{
    /// <summary>Tope de filas por informe (red de seguridad frente a peticiones enormes).</summary>
    public const int MaximoFilas = 10_000;

    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorPdfInforme _generador;
    private readonly IReloj _reloj;

    public GenerarPdfInforme(IConsultaEmpresas empresas, IGeneradorPdfInforme generador, IReloj reloj)
    {
        _reloj = reloj;
        _empresas = empresas;
        _generador = generador;
    }

    public async Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, InformePdf datos, CancellationToken ct = default)
    {
        if (datos is null || string.IsNullOrWhiteSpace(datos.Titulo))
        {
            return Resultado.Fallo<DocumentoPdf>(Error.Validacion("informe.titulo_requerido", "El informe necesita un título."));
        }

        if (datos.Columnas is null || datos.Columnas.Count == 0)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.Validacion("informe.sin_columnas", "El informe no tiene columnas."));
        }

        if (datos.Filas is not null && datos.Filas.Count > MaximoFilas)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.Validacion("informe.demasiadas_filas", $"El informe supera el máximo de {MaximoFilas} filas; acota el filtro."));
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var bytes = _generador.Generar(datos, empresa);
        return Resultado.Ok(new DocumentoPdf($"informe-{Slug(datos.Titulo)}-{_reloj.Hoy:yyyyMMdd}.pdf", bytes));
    }

    private static string Slug(string texto)
    {
        var limpio = new string(texto.Trim().ToLowerInvariant()
            .Select(c => char.IsLetterOrDigit(c) ? c : '-').ToArray());
        limpio = string.Join("-", limpio.Split('-', StringSplitOptions.RemoveEmptyEntries));
        return limpio.Length == 0 ? "informe" : limpio;
    }
}

/// <summary>Orden de envío de un informe por correo: destinatario, datos del informe y asunto/cuerpo opcionales.</summary>
/// <param name="NombreArchivo">El del adjunto. Null = el del informe con la fecha.</param>
public sealed record EnviarInformeComando(string Email, InformePdf Datos, string? Asunto = null, string? Cuerpo = null, string? NombreArchivo = null);

/// <summary>
/// Caso de uso: generar el PDF de un informe y <b>enviarlo por correo</b> como adjunto, aplicando la
/// identidad y la firma de la empresa (remitente, responder-a y firma por empresa vía <see cref="CompositorCorreo"/>).
/// </summary>
public sealed class EnviarInformePorEmail
{
    private readonly GenerarPdfInforme _generarPdf;
    private readonly CompositorCorreo _compositor;

    public EnviarInformePorEmail(GenerarPdfInforme generarPdf, CompositorCorreo compositor)
    {
        _generarPdf = generarPdf;
        _compositor = compositor;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, EnviarInformeComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        if (string.IsNullOrWhiteSpace(comando.Email))
        {
            return Resultado.Fallo(Error.Validacion("correo.destinatario", "El correo del destinatario es obligatorio."));
        }

        var pdf = await _generarPdf.EjecutarAsync(empresaId, comando.Datos, ct).ConfigureAwait(false);
        if (pdf.EsFallo)
        {
            return Resultado.Fallo(pdf.Error);
        }

        var titulo = comando.Datos.Titulo.Trim();
        var asunto = string.IsNullOrWhiteSpace(comando.Asunto) ? $"Informe: {titulo}" : comando.Asunto.Trim();
        var cuerpo = string.IsNullOrWhiteSpace(comando.Cuerpo)
            ? $"Adjuntamos el informe «{titulo}»."
            : comando.Cuerpo.Trim();

        await _compositor.EnviarAsync(empresaId, comando.Email.Trim(), asunto, cuerpo,
            pdf.Valor.Contenido, comando.NombreArchivo ?? pdf.Valor.NombreArchivo, ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
