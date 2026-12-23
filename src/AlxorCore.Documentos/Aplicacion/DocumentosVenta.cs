using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Puerto de generación del PDF de un pedido de venta (confirmación de pedido).</summary>
public interface IGeneradorPdfPedidoVenta
{
    byte[] Generar(PedidoVentaDto pedido, EmpresaDto emisor);
}

/// <summary>A quién va un documento, tal como se imprime.</summary>
public sealed record DestinatarioImpreso(string Nombre, string? Nif, IReadOnlyList<string> Domicilio);

/// <summary>Puerto de generación del PDF de un albarán de venta (nota de entrega).</summary>
public interface IGeneradorPdfAlbaranVenta
{
    /// <param name="valorado">Con precios y totales.</param>
    byte[] Generar(AlbaranVentaDto albaran, DestinatarioImpreso cliente, EmpresaDto emisor, bool valorado);
}

/// <summary>Caso de uso: generar el PDF de un pedido de venta.</summary>
public sealed class GenerarPdfPedidoVenta
{
    private readonly ObtenerPedidoVenta _pedidos;
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorPdfPedidoVenta _generador;

    public GenerarPdfPedidoVenta(ObtenerPedidoVenta pedidos, IConsultaEmpresas empresas, IGeneradorPdfPedidoVenta generador)
    {
        _pedidos = pedidos;
        _empresas = empresas;
        _generador = generador;
    }

    public async Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default)
    {
        var pedido = await _pedidos.EjecutarAsync(empresaId, pedidoId, ct).ConfigureAwait(false);
        if (pedido is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("pedidoventa.no_encontrado", "El pedido de venta no existe."));
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var bytes = _generador.Generar(pedido, empresa);
        return Resultado.Ok(new DocumentoPdf($"pedido-{pedido.NumeroCompleto.Replace('/', '-')}.pdf", bytes));
    }
}

/// <summary>Caso de uso: generar el PDF de un albarán de venta, con precios o sin ellos.</summary>
public sealed class GenerarPdfAlbaranVenta
{
    private readonly ObtenerAlbaranVenta _albaranes;
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorPdfAlbaranVenta _generador;

    public GenerarPdfAlbaranVenta(ObtenerAlbaranVenta albaranes, IConsultaClientes clientes, IConsultaEmpresas empresas, IGeneradorPdfAlbaranVenta generador)
    {
        _albaranes = albaranes;
        _clientes = clientes;
        _empresas = empresas;
        _generador = generador;
    }

    /// <param name="valorado">Con precios y totales. Null = como diga la ficha del cliente.</param>
    public async Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid albaranId, bool? valorado = null, CancellationToken ct = default)
    {
        var albaran = await _albaranes.EjecutarAsync(empresaId, albaranId, ct).ConfigureAwait(false);
        if (albaran.EsFallo)
        {
            return Resultado.Fallo<DocumentoPdf>(albaran.Error);
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var a = albaran.Valor;
        var cliente = await _clientes.ObtenerAsync(a.ClienteId, ct).ConfigureAwait(false);
        var bytes = _generador.Generar(a, new DestinatarioImpreso(a.ClienteNombre, cliente?.NifIva ?? cliente?.NifFiscal, Domicilio(cliente)), empresa, valorado ?? cliente?.AlbaranValorado ?? false);
        return Resultado.Ok(new DocumentoPdf($"albaran-{a.NumeroCompleto.Replace('/', '-')}.pdf", bytes));
    }

    private static List<string> Domicilio(ClienteDto? c)
    {
        if (c is null)
        {
            return [];
        }

        var localidad = string.Join(" ", new[] { c.CodigoPostal, c.Poblacion }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (!string.IsNullOrWhiteSpace(c.Provincia) && !string.Equals(c.Provincia.Trim(), c.Poblacion?.Trim(), StringComparison.OrdinalIgnoreCase))
        {
            localidad = localidad.Length == 0 ? c.Provincia : $"{localidad} ({c.Provincia})";
        }

        return new[] { c.Calle, localidad }.Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
    }
}

/// <summary>Datos para enviar un pedido de venta por correo.</summary>
public sealed record EnviarPedidoVentaComando(Guid PedidoVentaId, string? Email);

/// <summary>Caso de uso: enviar un pedido de venta por correo con su PDF adjunto.</summary>
public sealed class EnviarPedidoVentaPorEmail
{
    private readonly GenerarPdfPedidoVenta _generarPdf;
    private readonly CompositorCorreo _compositor;
    private readonly DestinatariosDocumento _destinatarios;

    public EnviarPedidoVentaPorEmail(GenerarPdfPedidoVenta generarPdf, CompositorCorreo compositor, DestinatariosDocumento destinatarios)
    {
        _generarPdf = generarPdf;
        _compositor = compositor;
        _destinatarios = destinatarios;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, EnviarPedidoVentaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var para = await _destinatarios.ParaEnviarAsync(empresaId, DocumentoCorreo.PedidoVenta, comando.PedidoVentaId, comando.Email, ct).ConfigureAwait(false);
        if (para.EsFallo)
        {
            return Resultado.Fallo(para.Error);
        }

        var pdf = await _generarPdf.EjecutarAsync(empresaId, comando.PedidoVentaId, ct).ConfigureAwait(false);
        if (pdf.EsFallo)
        {
            return Resultado.Fallo(pdf.Error);
        }

        await _compositor.EnviarAsync(empresaId, para.Valor,
            $"Confirmación de pedido {pdf.Valor.NombreArchivo}",
            "Adjuntamos la confirmación de su pedido. Quedamos a su disposición.",
            pdf.Valor.Contenido, pdf.Valor.NombreArchivo, ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>Datos para enviar un albarán de venta por correo.</summary>
public sealed record EnviarAlbaranVentaComando(Guid AlbaranId, string? Email);

/// <summary>Caso de uso: enviar un albarán de venta por correo con su PDF adjunto.</summary>
public sealed class EnviarAlbaranVentaPorEmail
{
    private readonly GenerarPdfAlbaranVenta _generarPdf;
    private readonly CompositorCorreo _compositor;
    private readonly DestinatariosDocumento _destinatarios;

    public EnviarAlbaranVentaPorEmail(GenerarPdfAlbaranVenta generarPdf, CompositorCorreo compositor, DestinatariosDocumento destinatarios)
    {
        _generarPdf = generarPdf;
        _compositor = compositor;
        _destinatarios = destinatarios;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, EnviarAlbaranVentaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var para = await _destinatarios.ParaEnviarAsync(empresaId, DocumentoCorreo.AlbaranVenta, comando.AlbaranId, comando.Email, ct).ConfigureAwait(false);
        if (para.EsFallo)
        {
            return Resultado.Fallo(para.Error);
        }

        var pdf = await _generarPdf.EjecutarAsync(empresaId, comando.AlbaranId, ct: ct).ConfigureAwait(false);
        if (pdf.EsFallo)
        {
            return Resultado.Fallo(pdf.Error);
        }

        await _compositor.EnviarAsync(empresaId, para.Valor,
            $"Albarán de entrega {pdf.Valor.NombreArchivo}",
            "Adjuntamos el albarán de entrega de su pedido.",
            pdf.Valor.Contenido, pdf.Valor.NombreArchivo, ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
