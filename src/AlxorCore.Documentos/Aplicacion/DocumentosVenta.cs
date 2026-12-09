using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;

namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Puerto de generación del PDF de un pedido de venta (confirmación de pedido).</summary>
public interface IGeneradorPdfPedidoVenta
{
    byte[] Generar(PedidoVentaDto pedido, EmpresaDto emisor);
}

/// <summary>Puerto de generación del PDF de un albarán de venta (nota de entrega).</summary>
public interface IGeneradorPdfAlbaranVenta
{
    byte[] Generar(AlbaranVentaDto albaran, string clienteNombre, EmpresaDto emisor);
}

/// <summary>Caso de uso: generar el PDF de un pedido de venta.</summary>
public sealed class GenerarPdfPedidoVenta
{
    private readonly IConsultaPedidosVenta _pedidos;
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorPdfPedidoVenta _generador;

    public GenerarPdfPedidoVenta(IConsultaPedidosVenta pedidos, IConsultaEmpresas empresas, IGeneradorPdfPedidoVenta generador)
    {
        _pedidos = pedidos;
        _empresas = empresas;
        _generador = generador;
    }

    public async Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default)
    {
        var pedido = await _pedidos.ObtenerAsync(pedidoId, ct).ConfigureAwait(false);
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

/// <summary>Caso de uso: generar el PDF de un albarán de venta.</summary>
public sealed class GenerarPdfAlbaranVenta
{
    private readonly IConsultaAlbaranesVenta _albaranes;
    private readonly IConsultaPedidosVenta _pedidos;
    private readonly IConsultaEmpresas _empresas;
    private readonly IGeneradorPdfAlbaranVenta _generador;

    public GenerarPdfAlbaranVenta(IConsultaAlbaranesVenta albaranes, IConsultaPedidosVenta pedidos, IConsultaEmpresas empresas, IGeneradorPdfAlbaranVenta generador)
    {
        _albaranes = albaranes;
        _pedidos = pedidos;
        _empresas = empresas;
        _generador = generador;
    }

    public async Task<Resultado<DocumentoPdf>> EjecutarAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default)
    {
        var albaran = await _albaranes.ObtenerAsync(empresaId, albaranId, ct).ConfigureAwait(false);
        if (albaran is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("albaranventa.no_encontrado", "El albarán no existe."));
        }

        var empresa = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        if (empresa is null)
        {
            return Resultado.Fallo<DocumentoPdf>(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        // El cliente se toma del pedido de origen (el albarán no lo lleva embebido).
        var pedido = await _pedidos.ObtenerAsync(albaran.PedidoId, ct).ConfigureAwait(false);
        var clienteNombre = pedido?.ClienteNombre ?? "—";

        var bytes = _generador.Generar(albaran, clienteNombre, empresa);
        return Resultado.Ok(new DocumentoPdf($"albaran-{albaran.NumeroCompleto.Replace('/', '-')}.pdf", bytes));
    }
}

/// <summary>Datos para enviar un pedido de venta por correo.</summary>
public sealed record EnviarPedidoVentaComando(Guid PedidoVentaId, string Email);

/// <summary>Caso de uso: enviar un pedido de venta por correo con su PDF adjunto.</summary>
public sealed class EnviarPedidoVentaPorEmail
{
    private readonly GenerarPdfPedidoVenta _generarPdf;
    private readonly IServicioCorreo _correo;

    public EnviarPedidoVentaPorEmail(GenerarPdfPedidoVenta generarPdf, IServicioCorreo correo)
    {
        _generarPdf = generarPdf;
        _correo = correo;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, EnviarPedidoVentaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (string.IsNullOrWhiteSpace(comando.Email))
        {
            return Resultado.Fallo(Error.Validacion("correo.destinatario", "El correo del destinatario es obligatorio."));
        }

        var pdf = await _generarPdf.EjecutarAsync(empresaId, comando.PedidoVentaId, ct).ConfigureAwait(false);
        if (pdf.EsFallo)
        {
            return Resultado.Fallo(pdf.Error);
        }

        var mensaje = new MensajeCorreo(
            comando.Email.Trim(),
            $"Confirmación de pedido {pdf.Valor.NombreArchivo}",
            "Adjuntamos la confirmación de su pedido. Quedamos a su disposición.",
            pdf.Valor.Contenido,
            pdf.Valor.NombreArchivo);

        await _correo.EnviarAsync(mensaje, ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}

/// <summary>Datos para enviar un albarán de venta por correo.</summary>
public sealed record EnviarAlbaranVentaComando(Guid AlbaranId, string Email);

/// <summary>Caso de uso: enviar un albarán de venta por correo con su PDF adjunto.</summary>
public sealed class EnviarAlbaranVentaPorEmail
{
    private readonly GenerarPdfAlbaranVenta _generarPdf;
    private readonly IServicioCorreo _correo;

    public EnviarAlbaranVentaPorEmail(GenerarPdfAlbaranVenta generarPdf, IServicioCorreo correo)
    {
        _generarPdf = generarPdf;
        _correo = correo;
    }

    public async Task<Resultado> EjecutarAsync(Guid empresaId, EnviarAlbaranVentaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (string.IsNullOrWhiteSpace(comando.Email))
        {
            return Resultado.Fallo(Error.Validacion("correo.destinatario", "El correo del destinatario es obligatorio."));
        }

        var pdf = await _generarPdf.EjecutarAsync(empresaId, comando.AlbaranId, ct).ConfigureAwait(false);
        if (pdf.EsFallo)
        {
            return Resultado.Fallo(pdf.Error);
        }

        var mensaje = new MensajeCorreo(
            comando.Email.Trim(),
            $"Albarán de entrega {pdf.Valor.NombreArchivo}",
            "Adjuntamos el albarán de entrega de su pedido.",
            pdf.Valor.Contenido,
            pdf.Valor.NombreArchivo);

        await _correo.EnviarAsync(mensaje, ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
