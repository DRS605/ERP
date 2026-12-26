using AlxorCore.Api.Comun;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Los documentos de compra en PDF y por correo al proveedor.</summary>
public static class EndpointsImpresosCompra
{
    /// <param name="Diseno">Vacío = el que corresponda a cada uno; «estandar»; o el de un diseño.</param>
    public sealed record PeticionImprimir(IReadOnlyList<Guid>? Ids, string? Diseno = null);

    /// <param name="Diseno">Vacío = el que corresponda a cada uno; «estandar»; o el de un diseño.</param>
    /// <param name="Valorado">Con los precios y los totales.</param>
    public sealed record PeticionImprimirAlbaranes(IReadOnlyList<Guid>? Ids, string? Diseno = null, bool Valorado = true);

    /// <param name="Diseno">Vacío = el que corresponda a cada una; «estandar»; o el de un diseño.</param>
    /// <param name="Valorado">Con los precios y el importe. Vacío = solo las que se abonan.</param>
    public sealed record PeticionImprimirDevoluciones(IReadOnlyList<Guid>? Ids, string? Diseno = null, bool? Valorado = null);

    /// <param name="Email">Varias direcciones, separadas por comas. Vacío = las del proveedor para ese documento.</param>
    public sealed record PeticionEnviar(string? Email = null);

    public sealed record PeticionEnviarVarios(IReadOnlyList<Guid>? Ids);

    public static IEndpointRouteBuilder MapearImpresosCompra(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var pedidos = rutas.MapGroup("/compras/pedidos").WithTags("Compras · Pedidos");

        pedidos.MapGet("/{id:guid}/pdf", async (Guid id, string? idioma, string? diseno, IContextoEmpresa c, GenerarPdfPedidoCompra caso, CancellationToken ct) =>
            {
                var pedido = DisenoPedido.Leer(diseno);
                return c.EmpresaId is not { } e ? SinEmpresa() : pedido.EsFallo ? ResultadosHttp.AProblema(pedido.Error) : Pdf(await caso.EjecutarAsync(e, id, idioma, pedido.Valor, ct).ConfigureAwait(false));
            })
            .WithSummary("El pedido de compra en PDF, en el idioma del proveedor o en otro (idioma=es para una copia en español).").RequierePermiso(Permisos.CompraLeer);

        pedidos.MapPost("/impresion", async (PeticionImprimir d, IContextoEmpresa c, GenerarPdfPedidoCompra caso, CancellationToken ct) =>
            {
                var pedido = DisenoPedido.Leer(d.Diseno);
                return c.EmpresaId is not { } e ? SinEmpresa() : pedido.EsFallo ? ResultadosHttp.AProblema(pedido.Error) : Pdf(await caso.VariosAsync(e, d.Ids, diseno: pedido.Valor, ct: ct).ConfigureAwait(false));
            })
            .WithSummary("Un solo PDF con varios pedidos de compra, en el orden en que se piden.").RequierePermiso(Permisos.CompraLeer);

        pedidos.MapGet("/{id:guid}/destinatarios", async (Guid id, IContextoEmpresa c, DestinatariosDocumento caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EjecutarAsync(e, DocumentoCorreo.PedidoCompra, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Los emails del proveedor a los que enviar el pedido, los recomendados primero.").RequierePermiso(Permisos.CompraLeer);

        pedidos.MapPost("/{id:guid}/enviar", async (Guid id, PeticionEnviar? d, IContextoEmpresa c, EnviarPedidoCompraPorEmail caso, ObtenerPedido obtener, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await obtener.CompletarAsync(e, await caso.EjecutarAsync(e, id, d?.Email, ct).ConfigureAwait(false), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Envía el pedido al proveedor por correo, con el PDF adjunto, y lo anota como enviado.").RequierePermiso(Permisos.CompraGestionar);

        pedidos.MapPost("/{id:guid}/reclamar", async (Guid id, PeticionEnviar? d, IContextoEmpresa c, ReclamarPedidoCompraPorEmail caso, ObtenerPedido obtener, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await obtener.CompletarAsync(e, await caso.EjecutarAsync(e, id, d?.Email, ct).ConfigureAwait(false), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Reclama al proveedor por correo la entrega de lo pendiente, con la relación de artículos y el pedido adjunto, y lo anota en el pedido.").RequierePermiso(Permisos.CompraGestionar);

        pedidos.MapPost("/enviar", async (PeticionEnviarVarios d, IContextoEmpresa c, EnviarPedidoCompraPorEmail caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.VariosAsync(e, d.Ids, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Envía varios pedidos, cada uno a su proveedor, y dice cuáles no se han podido enviar y por qué.").RequierePermiso(Permisos.CompraGestionar);

        var albaranes = rutas.MapGroup("/compras/albaranes").WithTags("Compras · Albaranes");

        albaranes.MapGet("/{id:guid}/pdf", async (Guid id, bool? valorado, string? idioma, string? diseno, IContextoEmpresa c, GenerarPdfAlbaranCompra caso, CancellationToken ct) =>
            {
                var pedido = DisenoPedido.Leer(diseno);
                return c.EmpresaId is not { } e ? SinEmpresa() : pedido.EsFallo ? ResultadosHttp.AProblema(pedido.Error) : Pdf(await caso.EjecutarAsync(e, id, valorado ?? true, idioma, pedido.Valor, ct).ConfigureAwait(false));
            })
            .WithSummary("El albarán de compra en PDF, con precios o sin ellos (valorado=false).").RequierePermiso(Permisos.CompraLeer);

        albaranes.MapPost("/impresion", async (PeticionImprimirAlbaranes d, IContextoEmpresa c, GenerarPdfAlbaranCompra caso, CancellationToken ct) =>
            {
                var pedido = DisenoPedido.Leer(d.Diseno);
                return c.EmpresaId is not { } e ? SinEmpresa() : pedido.EsFallo ? ResultadosHttp.AProblema(pedido.Error) : Pdf(await caso.VariosAsync(e, d.Ids, d.Valorado, diseno: pedido.Valor, ct: ct).ConfigureAwait(false));
            })
            .WithSummary("Un solo PDF con varios albaranes de compra, en el orden en que se piden.").RequierePermiso(Permisos.CompraLeer);

        var devoluciones = rutas.MapGroup("/compras/devoluciones").WithTags("Compras · Devoluciones");

        devoluciones.MapGet("/{id:guid}/pdf", async (Guid id, bool? valorado, string? idioma, string? diseno, IContextoEmpresa c, GenerarPdfDevolucionCompra caso, CancellationToken ct) =>
            {
                var pedido = DisenoPedido.Leer(diseno);
                return c.EmpresaId is not { } e ? SinEmpresa() : pedido.EsFallo ? ResultadosHttp.AProblema(pedido.Error) : Pdf(await caso.EjecutarAsync(e, id, valorado, idioma, pedido.Valor, ct).ConfigureAwait(false));
            })
            .WithSummary("La devolución a proveedor en PDF, en el idioma del proveedor o en otro, con importes o sin ellos (valorado=false).").RequierePermiso(Permisos.CompraLeer);

        devoluciones.MapPost("/impresion", async (PeticionImprimirDevoluciones d, IContextoEmpresa c, GenerarPdfDevolucionCompra caso, CancellationToken ct) =>
            {
                var pedido = DisenoPedido.Leer(d.Diseno);
                return c.EmpresaId is not { } e ? SinEmpresa() : pedido.EsFallo ? ResultadosHttp.AProblema(pedido.Error) : Pdf(await caso.VariasAsync(e, d.Ids, d.Valorado, diseno: pedido.Valor, ct: ct).ConfigureAwait(false));
            })
            .WithSummary("Un solo PDF con varias devoluciones a proveedor, en el orden en que se piden.").RequierePermiso(Permisos.CompraLeer);

        devoluciones.MapGet("/{id:guid}/destinatarios", async (Guid id, IContextoEmpresa c, DestinatariosDocumento caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EjecutarAsync(e, DocumentoCorreo.DevolucionCompra, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Los emails del proveedor a los que enviar la devolución, los recomendados primero.").RequierePermiso(Permisos.CompraLeer);

        devoluciones.MapPost("/{id:guid}/enviar", async (Guid id, PeticionEnviar? d, IContextoEmpresa c, EnviarDevolucionCompraPorEmail caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EjecutarAsync(e, id, d?.Email, ct).ConfigureAwait(false)).ASinContenido() : SinEmpresa())
            .WithSummary("Envía la devolución al proveedor por correo, con el PDF adjunto.").RequierePermiso(Permisos.CompraGestionar);

        return rutas;
    }

    private static IResult Pdf(Resultado<DocumentoPdf> pdf) =>
        pdf.EsFallo ? ResultadosHttp.AProblema(pdf.Error) : Results.File(pdf.Valor.Contenido, "application/pdf", pdf.Valor.NombreArchivo);

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
