using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Petición para enviar una factura por correo. Sin email, va a los recomendados del cliente para facturas.</summary>
public sealed record EnviarFacturaPeticion(string? Email = null);

/// <summary>Los documentos que se imprimen juntos.</summary>
/// <param name="Diseno">El identificador de un diseño o «estandar». Null = cada uno con el que tenga asignado.</param>
public sealed record ImprimirFacturasPeticion(IReadOnlyList<Guid>? Ids, string? Diseno = null);

/// <summary>Los albaranes que se imprimen juntos.</summary>
/// <param name="Valorado">Con precios y totales. Null = como diga la ficha de cada cliente.</param>
/// <param name="Diseno">El identificador de un diseño o «estandar». Null = cada uno con el que tenga asignado.</param>
public sealed record ImprimirAlbaranesPeticion(IReadOnlyList<Guid>? Ids, bool? Valorado = null, string? Diseno = null);

/// <summary>Petición para enviar un presupuesto por correo. Sin email, va a los recomendados del cliente para presupuestos.</summary>
public sealed record EnviarPresupuestoPeticion(string? Email = null);

/// <summary>Petición para enviar un documento de venta por correo (uno o varios emails separados por coma). Sin email, va a los recomendados del cliente.</summary>
public sealed record EnviarDocumentoPeticion(string? Email = null);

/// <summary>Endpoints REST del módulo Documentos (PDF y correo de facturas).</summary>
public static class EndpointsDocumentos
{
    public static IEndpointRouteBuilder MapearDocumentos(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        rutas.MapGet("/facturas/{id:guid}/pdf", PdfAsync)
            .WithTags("Documentos").WithSummary("Descarga el PDF de una factura, en el idioma en que se emitió o en otro (idioma=es para una copia en español). Con rollo=true, en el papel de 80 mm del mostrador.")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapGet("/facturas/{id:guid}/rollo.svg", async (Guid id, IContextoEmpresa contexto, GenerarPdfFactura caso, CancellationToken ct) =>
            {
                if (contexto.EmpresaId is not { } empresaId)
                {
                    return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
                }

                var rollo = await caso.RolloAsync(empresaId, id, ct).ConfigureAwait(false);
                return rollo.EsCorrecto ? Results.Text(rollo.Valor, "image/svg+xml") : ResultadosHttp.AProblema(rollo.Error);
            })
            .WithTags("Documentos").WithSummary("El papel de 80 mm de un ticket o de una factura de mostrador, para mandarlo a la impresora desde el navegador.")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapGet("/facturas/{id:guid}/qr", async (Guid id, IContextoEmpresa contexto, GenerarPdfFactura caso, CancellationToken ct) =>
            {
                if (contexto.EmpresaId is not { } empresaId)
                {
                    return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
                }

                var qr = await caso.QrAsync(empresaId, id, ct).ConfigureAwait(false);
                return qr.EsFallo ? ResultadosHttp.AProblema(qr.Error) : qr.Valor is null ? Results.NoContent() : Results.Ok(qr.Valor);
            })
            .WithTags("Documentos").WithSummary("El QR tributario de una factura (PNG en Base64) con su rótulo y su leyenda, para imprimirla sin su PDF. 204 si no lo lleva.")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapPost("/facturas/impresion", async (ImprimirFacturasPeticion peticion, IContextoEmpresa contexto, GenerarPdfFactura caso, CancellationToken ct) =>
            {
                if (contexto.EmpresaId is not { } empresaId)
                {
                    return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
                }

                var diseno = DisenoPedido.Leer(peticion.Diseno);
                if (diseno.EsFallo)
                {
                    return ResultadosHttp.AProblema(diseno.Error);
                }

                var pdf = await caso.VariasAsync(empresaId, peticion.Ids, diseno.Valor, ct).ConfigureAwait(false);
                return pdf.EsCorrecto ? Results.File(pdf.Valor.Contenido, "application/pdf", pdf.Valor.NombreArchivo) : ResultadosHttp.AProblema(pdf.Error);
            })
            .WithTags("Documentos").WithSummary("Un solo PDF con varias facturas, en el orden en que se piden.")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapPost("/facturas/{id:guid}/enviar", EnviarAsync)
            .WithTags("Documentos").WithSummary("Envía la factura por correo con el PDF adjunto.")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapGet("/presupuestos/{id:guid}/pdf", PdfPresupuestoAsync)
            .WithTags("Documentos").WithSummary("Descarga el PDF de un presupuesto, en el idioma del cliente o en otro (idioma=es para una copia en español).")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapPost("/presupuestos/impresion", async (ImprimirFacturasPeticion peticion, IContextoEmpresa contexto, GenerarPdfPresupuesto caso, CancellationToken ct) =>
            {
                if (contexto.EmpresaId is not { } empresaId)
                {
                    return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
                }

                var diseno = DisenoPedido.Leer(peticion.Diseno);
                if (diseno.EsFallo)
                {
                    return ResultadosHttp.AProblema(diseno.Error);
                }

                var pdf = await caso.VariosAsync(empresaId, peticion.Ids, diseno: diseno.Valor, ct: ct).ConfigureAwait(false);
                return pdf.EsCorrecto ? Results.File(pdf.Valor.Contenido, "application/pdf", pdf.Valor.NombreArchivo) : ResultadosHttp.AProblema(pdf.Error);
            })
            .WithTags("Documentos").WithSummary("Un solo PDF con varios presupuestos, en el orden en que se piden.")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapPost("/presupuestos/{id:guid}/enviar", EnviarPresupuestoAsync)
            .WithTags("Documentos").WithSummary("Envía el presupuesto por correo con el PDF adjunto.")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapGet("/pedidos-venta/{id:guid}/pdf", PdfPedidoVentaAsync)
            .WithTags("Documentos").WithSummary("Descarga el PDF de un pedido de venta, en el idioma del cliente o en otro (idioma=es para una copia en español).")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapPost("/pedidos-venta/impresion", async (ImprimirFacturasPeticion peticion, IContextoEmpresa contexto, GenerarPdfPedidoVenta caso, CancellationToken ct) =>
            {
                if (contexto.EmpresaId is not { } empresaId)
                {
                    return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
                }

                var diseno = DisenoPedido.Leer(peticion.Diseno);
                if (diseno.EsFallo)
                {
                    return ResultadosHttp.AProblema(diseno.Error);
                }

                var pdf = await caso.VariosAsync(empresaId, peticion.Ids, diseno: diseno.Valor, ct: ct).ConfigureAwait(false);
                return pdf.EsCorrecto ? Results.File(pdf.Valor.Contenido, "application/pdf", pdf.Valor.NombreArchivo) : ResultadosHttp.AProblema(pdf.Error);
            })
            .WithTags("Documentos").WithSummary("Un solo PDF con varios pedidos de venta, en el orden en que se piden.")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapPost("/pedidos-venta/{id:guid}/enviar", EnviarPedidoVentaAsync)
            .WithTags("Documentos").WithSummary("Envía el pedido de venta por correo con el PDF adjunto.")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapGet("/albaranes-venta/{id:guid}/pdf", PdfAlbaranVentaAsync)
            .WithTags("Documentos").WithSummary("Descarga el PDF de un albarán de venta, en el idioma del cliente o en otro (idioma=es para una copia en español).")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapPost("/albaranes-venta/impresion", async (ImprimirAlbaranesPeticion peticion, IContextoEmpresa contexto, GenerarPdfAlbaranVenta caso, CancellationToken ct) =>
            {
                if (contexto.EmpresaId is not { } empresaId)
                {
                    return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
                }

                var diseno = DisenoPedido.Leer(peticion.Diseno);
                if (diseno.EsFallo)
                {
                    return ResultadosHttp.AProblema(diseno.Error);
                }

                var pdf = await caso.VariosAsync(empresaId, peticion.Ids, peticion.Valorado, diseno: diseno.Valor, ct: ct).ConfigureAwait(false);
                return pdf.EsCorrecto ? Results.File(pdf.Valor.Contenido, "application/pdf", pdf.Valor.NombreArchivo) : ResultadosHttp.AProblema(pdf.Error);
            })
            .WithTags("Documentos").WithSummary("Un solo PDF con varios albaranes de venta, en el orden en que se piden.")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapPost("/albaranes-venta/{id:guid}/enviar", EnviarAlbaranVentaAsync)
            .WithTags("Documentos").WithSummary("Envía el albarán de venta por correo con el PDF adjunto.")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapGet("/facturas/{id:guid}/destinatarios", (Guid id, IContextoEmpresa contexto, DestinatariosDocumento caso, CancellationToken ct) => DestinatariosAsync(DocumentoCorreo.Factura, id, contexto, caso, ct))
            .WithTags("Documentos").WithSummary("Emails del cliente a los que enviar la factura (los recomendados primero).")
            .RequierePermiso(Permisos.FacturaLeer);
        rutas.MapGet("/presupuestos/{id:guid}/destinatarios", (Guid id, IContextoEmpresa contexto, DestinatariosDocumento caso, CancellationToken ct) => DestinatariosAsync(DocumentoCorreo.Presupuesto, id, contexto, caso, ct))
            .WithTags("Documentos").WithSummary("Emails del cliente a los que enviar el presupuesto (los recomendados primero).")
            .RequierePermiso(Permisos.FacturaLeer);
        rutas.MapGet("/pedidos-venta/{id:guid}/destinatarios", (Guid id, IContextoEmpresa contexto, DestinatariosDocumento caso, CancellationToken ct) => DestinatariosAsync(DocumentoCorreo.PedidoVenta, id, contexto, caso, ct))
            .WithTags("Documentos").WithSummary("Emails del cliente a los que enviar el pedido (los recomendados primero).")
            .RequierePermiso(Permisos.FacturaLeer);
        rutas.MapGet("/albaranes-venta/{id:guid}/destinatarios", (Guid id, IContextoEmpresa contexto, DestinatariosDocumento caso, CancellationToken ct) => DestinatariosAsync(DocumentoCorreo.AlbaranVenta, id, contexto, caso, ct))
            .WithTags("Documentos").WithSummary("Emails del cliente a los que enviar el albarán (los recomendados primero).")
            .RequierePermiso(Permisos.FacturaLeer);

        return rutas;
    }

    private static async Task<IResult> DestinatariosAsync(DocumentoCorreo documento, Guid id, IContextoEmpresa contexto, DestinatariosDocumento caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, documento, id, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> PdfAsync(Guid id, string? idioma, bool? rollo, string? diseno, IContextoEmpresa contexto, GenerarPdfFactura caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var pedido = DisenoPedido.Leer(diseno);
        if (pedido.EsFallo)
        {
            return ResultadosHttp.AProblema(pedido.Error);
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, idioma, rollo == true, pedido.Valor, ct).ConfigureAwait(false);
        return resultado.EsCorrecto
            ? Results.File(resultado.Valor.Contenido, "application/pdf", resultado.Valor.NombreArchivo)
            : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> EnviarAsync(Guid id, EnviarFacturaPeticion? peticion, IContextoEmpresa contexto, EnviarFacturaPorEmail caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, new EnviarFacturaComando(id, peticion?.Email), ct).ConfigureAwait(false);
        return resultado.ASinContenido();
    }

    private static async Task<IResult> PdfPresupuestoAsync(Guid id, string? idioma, string? diseno, IContextoEmpresa contexto, GenerarPdfPresupuesto caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var pedido = DisenoPedido.Leer(diseno);
        if (pedido.EsFallo)
        {
            return ResultadosHttp.AProblema(pedido.Error);
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, idioma, pedido.Valor, ct).ConfigureAwait(false);
        return resultado.EsCorrecto
            ? Results.File(resultado.Valor.Contenido, "application/pdf", resultado.Valor.NombreArchivo)
            : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> EnviarPresupuestoAsync(Guid id, EnviarPresupuestoPeticion? peticion, IContextoEmpresa contexto, EnviarPresupuestoPorEmail caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, new EnviarPresupuestoComando(id, peticion?.Email), ct).ConfigureAwait(false);
        return resultado.ASinContenido();
    }

    private static async Task<IResult> PdfPedidoVentaAsync(Guid id, string? idioma, string? diseno, IContextoEmpresa contexto, GenerarPdfPedidoVenta caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var pedido = DisenoPedido.Leer(diseno);
        if (pedido.EsFallo)
        {
            return ResultadosHttp.AProblema(pedido.Error);
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, idioma, pedido.Valor, ct).ConfigureAwait(false);
        return resultado.EsCorrecto
            ? Results.File(resultado.Valor.Contenido, "application/pdf", resultado.Valor.NombreArchivo)
            : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> EnviarPedidoVentaAsync(Guid id, EnviarDocumentoPeticion? peticion, IContextoEmpresa contexto, EnviarPedidoVentaPorEmail caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, new EnviarPedidoVentaComando(id, peticion?.Email), ct).ConfigureAwait(false);
        return resultado.ASinContenido();
    }

    private static async Task<IResult> PdfAlbaranVentaAsync(Guid id, bool? valorado, string? idioma, string? diseno, IContextoEmpresa contexto, GenerarPdfAlbaranVenta caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var pedido = DisenoPedido.Leer(diseno);
        if (pedido.EsFallo)
        {
            return ResultadosHttp.AProblema(pedido.Error);
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, valorado, idioma, pedido.Valor, ct).ConfigureAwait(false);
        return resultado.EsCorrecto
            ? Results.File(resultado.Valor.Contenido, "application/pdf", resultado.Valor.NombreArchivo)
            : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> EnviarAlbaranVentaAsync(Guid id, EnviarDocumentoPeticion? peticion, IContextoEmpresa contexto, EnviarAlbaranVentaPorEmail caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, new EnviarAlbaranVentaComando(id, peticion?.Email), ct).ConfigureAwait(false);
        return resultado.ASinContenido();
    }
}
