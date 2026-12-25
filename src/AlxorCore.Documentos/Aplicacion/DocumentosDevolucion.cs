using AlxorCore.Documentos.Disenos;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Puerto de generación del PDF de una devolución de venta.</summary>
public interface IGeneradorPdfDevolucionVenta
{
    byte[] Generar(DevolucionImpresa devolucion, EmpresaDto emisor);
}

/// <param name="FacturarA">El cliente al que se factura, si no es el que lo devuelve.</param>
/// <param name="Idioma">En el que se imprime. Null = en español.</param>
public sealed record DevolucionImpresa(DevolucionVentaDto Devolucion, DestinatarioImpreso Cliente, DestinatarioImpreso? FacturarA = null, string? Idioma = null)
{
    /// <summary>El diseño con el que se imprime. Null = el estándar.</summary>
    public AjusteImpreso? Ajuste { get; init; }
}

/// <summary>Caso de uso: generar el PDF de una devolución de venta. Sirve de justificante para el cliente y para quien la trae.</summary>
public sealed class GenerarPdfDevolucionVenta
{
    private readonly GestionDevoluciones _devoluciones;
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorPdfDevolucionVenta _generador;
    private readonly TraduccionDocumentos _traduccion;
    private readonly SelectorDeDisenos _disenos;

    public GenerarPdfDevolucionVenta(GestionDevoluciones devoluciones, IConsultaClientes clientes, IConsultaEmpresas empresas, IGeneradorPdfDevolucionVenta generador, TraduccionDocumentos traduccion,
        SelectorDeDisenos disenos)
    {
        _disenos = disenos;
        _devoluciones = devoluciones;
        _clientes = clientes;
        _empresas = empresas;
        _generador = generador;
        _traduccion = traduccion;
    }

    /// <param name="idioma">En cuál. Null = en el del cliente; «es» = en español.</param>
    /// <param name="diseno">Con cuál. Sin decirlo, con el que le corresponda.</param>
    public async Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid devolucionId, string? idioma = null, DisenoPedido diseno = default, CancellationToken ct = default)
    {
        var leida = await LeerAsync(empresaId, devolucionId, idioma, ct).ConfigureAwait(false);
        if (leida.EsFallo)
        {
            return Resultado.Fallo<DocumentoPdf>(leida.Error);
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var ajuste = await _disenos.ParaAsync(empresaId, leida.Valor.AImprimir(), diseno, ct).ConfigureAwait(false);
        if (ajuste.EsFallo)
        {
            return Resultado.Fallo<DocumentoPdf>(ajuste.Error);
        }

        var t = TextosImpreso.De(leida.Valor.Idioma);
        var numero = leida.Valor.Devolucion.NumeroCompleto;
        return Resultado.Ok(new DocumentoPdf(t.Fichero("Devolución", numero), _generador.Generar(leida.Valor with { Ajuste = ajuste.Valor }, empresa), t.Con("Devolución {0}", numero))
        {
            Idioma = leida.Valor.Idioma,
        });
    }

    /// <summary>La devolución como se imprime, en el idioma de su cliente o en el que se pida.</summary>
    public async Task<Resultado<DevolucionImpresa>> LeerAsync(Guid empresaId, Guid devolucionId, string? idioma = null, CancellationToken ct = default)
    {
        var devolucion = await _devoluciones.ObtenerAsync(empresaId, devolucionId, ct).ConfigureAwait(false);
        if (devolucion.EsFallo)
        {
            return Resultado.Fallo<DevolucionImpresa>(devolucion.Error);
        }

        var elegido = Idiomas.Elegir(idioma, devolucion.Valor.Idioma);
        if (elegido.EsFallo)
        {
            return Resultado.Fallo<DevolucionImpresa>(elegido.Error);
        }

        var d = await _traduccion.EnAsync(empresaId, devolucion.Valor, elegido.Valor, ct).ConfigureAwait(false);
        var ficha = d.ClienteId is { } cliente ? await _clientes.ObtenerAsync(cliente, ct).ConfigureAwait(false) : null;
        return Resultado.Ok(new DevolucionImpresa(d, DestinatarioImpreso.De(d.ClienteNombre, ficha, elegido.Valor),
            await DestinatarioImpreso.DelPagadorAsync(d.FacturarAId, d.FacturarANombre, _clientes, elegido.Valor, ct).ConfigureAwait(false), elegido.Valor));
    }
}

/// <summary>Caso de uso: enviar por correo el justificante de una devolución.</summary>
public sealed class EnviarDevolucionVentaPorEmail
{
    private readonly GenerarPdfDevolucionVenta _generarPdf;
    private readonly CompositorCorreo _compositor;
    private readonly DestinatariosDocumento _destinatarios;

    public EnviarDevolucionVentaPorEmail(GenerarPdfDevolucionVenta generarPdf, CompositorCorreo compositor, DestinatariosDocumento destinatarios)
    {
        _generarPdf = generarPdf;
        _compositor = compositor;
        _destinatarios = destinatarios;
    }

    /// <param name="email">Null = el del cliente para sus albaranes.</param>
    public async Task<Resultado> EjecutarAsync(Guid empresaId, Guid devolucionId, string? email, CancellationToken ct = default)
    {
        var para = await _destinatarios.ParaEnviarAsync(empresaId, DocumentoCorreo.DevolucionVenta, devolucionId, email, ct).ConfigureAwait(false);
        if (para.EsFallo)
        {
            return Resultado.Fallo(para.Error);
        }

        var pdf = await _generarPdf.EjecutarAsync(empresaId, devolucionId, ct: ct).ConfigureAwait(false);
        if (pdf.EsFallo)
        {
            return Resultado.Fallo(pdf.Error);
        }

        await _compositor.EnviarAsync(empresaId, para.Valor, pdf.Valor.Titulo!, TextosImpreso.De(pdf.Valor.Idioma)["Adjuntamos el justificante de su devolución."],
            pdf.Valor.Contenido, pdf.Valor.NombreArchivo, ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
