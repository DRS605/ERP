using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Puerto de generación del PDF de una reclamación.</summary>
public interface IGeneradorPdfReclamacion
{
    byte[] Generar(ReclamacionImpresa reclamacion, EmpresaDto emisor);
}

/// <param name="FacturarA">El cliente al que se factura, si no es el que reclama.</param>
/// <param name="Idioma">En el que se imprime. Null = en español.</param>
/// <param name="Interna">Para la empresa: con quién la lleva, las notas y el seguimiento.</param>
public sealed record ReclamacionImpresa(ReclamacionVentaDto Reclamacion, DestinatarioImpreso Cliente, DestinatarioImpreso? FacturarA, IReadOnlyList<byte[]> Fotos, string? Idioma, bool Interna);

/// <summary>
/// Caso de uso: generar el PDF de una reclamación. Al cliente le sirve de acuse de recibo y, cuando se le contesta, de respuesta; para la empresa sale con el
/// seguimiento.
/// </summary>
public sealed class GenerarPdfReclamacion
{
    private readonly GestionReclamaciones _reclamaciones;
    private readonly IConsultaReclamacionesVenta _consulta;
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorPdfReclamacion _generador;
    private readonly TraduccionDocumentos _traduccion;

    public GenerarPdfReclamacion(GestionReclamaciones reclamaciones, IConsultaReclamacionesVenta consulta, IConsultaClientes clientes, IConsultaEmpresas empresas, IGeneradorPdfReclamacion generador,
        TraduccionDocumentos traduccion)
    {
        _reclamaciones = reclamaciones;
        _consulta = consulta;
        _clientes = clientes;
        _empresas = empresas;
        _generador = generador;
        _traduccion = traduccion;
    }

    /// <param name="idioma">En cuál. Null = en el del cliente; «es» = en español. La interna va siempre en español.</param>
    public async Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid reclamacionId, string? idioma = null, bool interna = false, CancellationToken ct = default)
    {
        var reclamacion = await _reclamaciones.ObtenerAsync(empresaId, reclamacionId, ct).ConfigureAwait(false);
        if (reclamacion.EsFallo)
        {
            return Resultado.Fallo<DocumentoPdf>(reclamacion.Error);
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var elegido = interna ? Resultado.Ok<string?>(null) : Idiomas.Elegir(idioma, reclamacion.Valor.Idioma);
        if (elegido.EsFallo)
        {
            return Resultado.Fallo<DocumentoPdf>(elegido.Error);
        }

        var r = await _traduccion.EnAsync(empresaId, reclamacion.Valor, elegido.Valor, ct).ConfigureAwait(false);
        var ficha = r.ClienteId is { } cliente ? await _clientes.ObtenerAsync(cliente, ct).ConfigureAwait(false) : null;
        var facturarA = await DestinatarioImpreso.DelPagadorAsync(r.FacturarAId, r.FacturarANombre, _clientes, elegido.Valor, ct).ConfigureAwait(false);
        var fotos = (await _consulta.FotosAsync(empresaId, reclamacionId, ct).ConfigureAwait(false)).Select(f => f.Contenido).ToList();
        var t = TextosImpreso.De(elegido.Valor);
        return Resultado.Ok(new DocumentoPdf(t.Fichero("Reclamación", r.NumeroCompleto),
            _generador.Generar(new ReclamacionImpresa(r, DestinatarioImpreso.De(r.ClienteNombre, ficha, elegido.Valor), facturarA, fotos, elegido.Valor, interna), empresa),
            Contestada(r) ? t.Con("Respuesta a la reclamación {0}", r.NumeroCompleto) : t.Con("Reclamación {0}", r.NumeroCompleto)) { Idioma = elegido.Valor });
    }

    internal static bool Contestada(ReclamacionVentaDto r) => r.Resolucion is not null;
}

/// <summary>Caso de uso: enviar al cliente por correo el acuse de recibo de su reclamación o, si ya se le ha contestado, la respuesta.</summary>
public sealed class EnviarReclamacionPorEmail
{
    private readonly GenerarPdfReclamacion _generarPdf;
    private readonly GestionReclamaciones _reclamaciones;
    private readonly CompositorCorreo _compositor;
    private readonly DestinatariosDocumento _destinatarios;

    public EnviarReclamacionPorEmail(GenerarPdfReclamacion generarPdf, GestionReclamaciones reclamaciones, CompositorCorreo compositor, DestinatariosDocumento destinatarios)
    {
        _generarPdf = generarPdf;
        _reclamaciones = reclamaciones;
        _compositor = compositor;
        _destinatarios = destinatarios;
    }

    /// <param name="email">Null = el de quien reclamó o, si no lo dejó, el general del cliente.</param>
    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid reclamacionId, string? email, CancellationToken ct = default)
    {
        var reclamacion = await _reclamaciones.ObtenerAsync(empresaId, reclamacionId, ct).ConfigureAwait(false);
        if (reclamacion.EsFallo)
        {
            return Resultado.Fallo(reclamacion.Error);
        }

        if (reclamacion.Valor.Estado is EstadoReclamacionVenta.Anulada)
        {
            return Resultado.Fallo(Error.Conflicto("reclamacion.anulada", $"La reclamación {reclamacion.Valor.NumeroCompleto} está anulada."));
        }

        var para = await _destinatarios.ParaEnviarAsync(empresaId, DocumentoCorreo.Reclamacion, reclamacionId, email, ct).ConfigureAwait(false);
        if (para.EsFallo)
        {
            return Resultado.Fallo(para.Error);
        }

        var pdf = await _generarPdf.EjecutarAsync(empresaId, reclamacionId, ct: ct).ConfigureAwait(false);
        if (pdf.EsFallo)
        {
            return Resultado.Fallo(pdf.Error);
        }

        var t = TextosImpreso.De(pdf.Valor.Idioma);
        await _compositor.EnviarAsync(empresaId, para.Valor, pdf.Valor.Titulo!,
            GenerarPdfReclamacion.Contestada(reclamacion.Valor) ? t["Adjuntamos la respuesta a su reclamación."] : t["Hemos recibido su reclamación. Adjuntamos un resumen de lo que nos ha indicado."],
            pdf.Valor.Contenido, pdf.Valor.NombreArchivo, ct).ConfigureAwait(false);

        // El correo ya ha salido: aunque quien lo pidió se haya ido, queda dicho en el seguimiento.
        await _reclamaciones.AnotarEnvioAsync(empresaId, reclamacionId, para.Valor, CancellationToken.None).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
