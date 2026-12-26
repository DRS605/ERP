using AlxorCore.Api.Comun;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Las peticiones de oferta a varios proveedores: se mandan, se apuntan sus respuestas, se comparan y se adjudican en pedidos de compra.</summary>
public static class EndpointsPeticionesOferta
{
    /// <param name="Motivo">Por qué se cierra, se anula o no oferta el proveedor.</param>
    public sealed record MotivoPeticionComando(string? Motivo = null);

    /// <param name="OfertaIds">A qué proveedores. Vacío = a los que no se les haya mandado.</param>
    public sealed record MarcarPeticionEnviadaComando(IReadOnlyList<Guid>? OfertaIds = null, ViaEnvioPedido Via = ViaEnvioPedido.Otra);

    /// <param name="OfertaIds">A qué proveedores. Vacío = a los que no la tengan o tengan una que ya no vale.</param>
    public sealed record EnviarPeticionComando(IReadOnlyList<Guid>? OfertaIds = null);

    /// <param name="Email">Varias direcciones, separadas por comas. Vacío = las del proveedor.</param>
    public sealed record EnviarAProveedorComando(string? Email = null);

    /// <param name="Contenido">En base64, con o sin el prefijo <c>data:</c>.</param>
    public sealed record AdjuntoDeOfertaComando(string? Nombre, string? Contenido);

    public static IEndpointRouteBuilder MapearPeticionesOferta(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var g = rutas.MapGroup("/compras/peticiones-oferta").WithTags("Compras · Peticiones de oferta");
        MapearConsulta(g);
        MapearCambios(g);
        MapearRespuestas(g);
        return rutas;
    }

    private static void MapearConsulta(RouteGroupBuilder g)
    {
        g.MapGet("/lista", async (IContextoEmpresa c, ConsultarPeticionesOferta caso, DateOnly? desde, DateOnly? hasta, SituacionPeticion? situacion, Guid? proveedorId, string? texto, CancellationToken ct, bool pendientes = false) =>
                c.EmpresaId is not { } e ? SinEmpresa() : Results.Ok(await caso.BuscarAsync(e, new FiltroPeticionesOferta(desde, hasta, situacion, pendientes, proveedorId, texto), ct).ConfigureAwait(false)))
            .WithSummary("Busca peticiones de oferta por fecha, situación, proveedor o texto: su número, el asunto, los artículos, los proveedores y el número de sus ofertas.").RequierePermiso(Permisos.CompraLeer);
        g.MapGet("/proveedores", async (Guid[]? articulo, ConsultarPeticionesOferta caso, CancellationToken ct) => Results.Ok(await caso.ProveedoresAsync(articulo ?? [], ct).ConfigureAwait(false)))
            .WithSummary("Los proveedores que sirven esos artículos, los de más artículos primero.").RequierePermiso(Permisos.CompraLeer);
        g.MapGet("/{id:guid}", async (Guid id, IContextoEmpresa c, ConsultarPeticionesOferta caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Una petición de oferta, con las respuestas de sus proveedores y lo que se ha pedido a cada uno.").RequierePermiso(Permisos.CompraLeer);
        g.MapGet("/{id:guid}/pdf", async (Guid id, Guid[]? proveedor, string? idioma, string? diseno, IContextoEmpresa c, GenerarPdfPeticionOferta caso, CancellationToken ct) =>
            {
                var elegido = DisenoPedido.Leer(diseno);
                return c.EmpresaId is not { } e ? SinEmpresa() : elegido.EsFallo ? ResultadosHttp.AProblema(elegido.Error)
                    : Pdf(await caso.EjecutarAsync(e, id, proveedor is { Length: > 0 } ? proveedor : null, idioma, elegido.Valor, ct).ConfigureAwait(false));
            })
            .WithSummary("La petición de oferta en PDF para cada uno de sus proveedores, o para los que se digan, en el idioma de cada uno.").RequierePermiso(Permisos.CompraLeer);
        g.MapGet("/{id:guid}/comparativa", async (Guid id, IContextoEmpresa c, ConsultarPeticionesOferta caso, GenerarPdfFicha pdf, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var peticion = await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false);
                return peticion.EsFallo ? ResultadosHttp.AProblema(peticion.Error) : Pdf(await pdf.EjecutarAsync(e, ImpresoComparativaOfertas.Ficha(peticion.Valor), ct).ConfigureAwait(false));
            })
            .WithSummary("La comparativa de las ofertas recibidas en PDF, para uso interno.").RequierePermiso(Permisos.CompraLeer);
        g.MapGet("/{id:guid}/proveedores/{ofertaId:guid}/destinatarios", async (Guid id, Guid ofertaId, IContextoEmpresa c, DestinatariosDocumento caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EjecutarAsync(e, DocumentoCorreo.PeticionOferta, ofertaId, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Los emails a los que enviar la petición a un proveedor, los recomendados primero.").RequierePermiso(Permisos.CompraLeer);
        g.MapGet("/{id:guid}/adjuntos/{adjuntoId:guid}", async (Guid id, Guid adjuntoId, IContextoEmpresa c, SeguirPeticionOferta caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var fichero = await caso.LeerAdjuntoAsync(e, id, adjuntoId, ct).ConfigureAwait(false);
                return fichero.EsFallo ? ResultadosHttp.AProblema(fichero.Error) : Results.File(fichero.Valor.Contenido, fichero.Valor.Tipo, fichero.Valor.Nombre);
            })
            .WithSummary("Un documento adjunto a la oferta de un proveedor.").RequierePermiso(Permisos.CompraLeer);
    }

    private static void MapearCambios(RouteGroupBuilder g)
    {
        g.MapPost("", async (PeticionOfertaComando d, IContextoEmpresa c, PrepararPeticionOferta caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var creada = await caso.CrearAsync(e, d, ct).ConfigureAwait(false);
                return creada.ACreado(creada.EsCorrecto ? $"/compras/peticiones-oferta/{creada.Valor.Id}" : string.Empty);
            })
            .WithSummary("Crea una petición de oferta con sus líneas y los proveedores a los que se dirige.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPut("/{id:guid}", (Guid id, PeticionOfertaComando d, IContextoEmpresa c, PrepararPeticionOferta caso, CancellationToken ct) => HacerAsync(c, e => caso.CambiarAsync(e, id, d, ct)))
            .WithSummary("Modifica una petición de oferta de la que no se ha pedido nada. Se envía entera: lo que no lleve identificador se añade y lo que falte se quita.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost("/{id:guid}/marcar-enviada", (Guid id, MarcarPeticionEnviadaComando? d, IContextoEmpresa c, SeguirPeticionOferta caso, CancellationToken ct) =>
                HacerAsync(c, e => caso.MarcarEnviadaAsync(e, id, d?.OfertaIds, d?.Via ?? ViaEnvioPedido.Otra, ct)))
            .WithSummary("Anota que la petición se ha enviado por otro medio.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost("/{id:guid}/enviar", async (Guid id, EnviarPeticionComando? d, IContextoEmpresa c, EnviarPeticionOfertaPorEmail caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.VariasAsync(e, id, d?.OfertaIds, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Envía la petición por correo a cada proveedor, con su PDF, y dice a cuáles no se ha podido enviar y por qué.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost("/{id:guid}/adjudicar", async (Guid id, AdjudicarComando d, IContextoEmpresa c, AdjudicarPeticionOferta caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EjecutarAsync(e, id, d, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Adjudica cada línea a un proveedor, entera o repartida, y crea un pedido de compra para cada uno con los precios y las condiciones de su oferta.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost("/{id:guid}/cerrar", (Guid id, MotivoPeticionComando? d, IContextoEmpresa c, SeguirPeticionOferta caso, CancellationToken ct) => HacerAsync(c, e => caso.CerrarAsync(e, id, d?.Motivo, ct)))
            .WithSummary("Cierra la petición: lo que quede por adjudicar no se va a pedir.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost("/{id:guid}/reabrir", (Guid id, IContextoEmpresa c, SeguirPeticionOferta caso, CancellationToken ct) => HacerAsync(c, e => caso.ReabrirAsync(e, id, ct)))
            .WithSummary("Reabre una petición cerrada.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost("/{id:guid}/anular", (Guid id, MotivoPeticionComando? d, IContextoEmpresa c, SeguirPeticionOferta caso, CancellationToken ct) => HacerAsync(c, e => caso.AnularAsync(e, id, d?.Motivo, ct)))
            .WithSummary("Anula una petición de la que no se ha pedido nada. Conserva su número.").RequierePermiso(Permisos.CompraGestionar);
    }

    private static void MapearRespuestas(RouteGroupBuilder g)
    {
        const string Proveedor = "/{id:guid}/proveedores/{ofertaId:guid}";
        g.MapPost(Proveedor + "/enviar", (Guid id, Guid ofertaId, EnviarAProveedorComando? d, IContextoEmpresa c, EnviarPeticionOfertaPorEmail caso, CancellationToken ct) =>
                HacerAsync(c, e => caso.EjecutarAsync(e, id, ofertaId, d?.Email, ct)))
            .WithSummary("Envía la petición por correo a un proveedor, con su PDF.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPut(Proveedor + "/oferta", (Guid id, Guid ofertaId, OfertaComando d, IContextoEmpresa c, SeguirPeticionOferta caso, CancellationToken ct) => HacerAsync(c, e => caso.RegistrarOfertaAsync(e, id, ofertaId, d, ct)))
            .WithSummary("Registra la oferta de un proveedor, con sus precios y condiciones. Sustituye a la que hubiera.").RequierePermiso(Permisos.CompraGestionar);
        g.MapDelete(Proveedor + "/oferta", (Guid id, Guid ofertaId, IContextoEmpresa c, SeguirPeticionOferta caso, CancellationToken ct) => HacerAsync(c, e => caso.QuitarRespuestaAsync(e, id, ofertaId, ct)))
            .WithSummary("Borra la respuesta de un proveedor, que vuelve a estar pendiente.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost(Proveedor + "/declinar", (Guid id, Guid ofertaId, MotivoPeticionComando? d, IContextoEmpresa c, SeguirPeticionOferta caso, CancellationToken ct) =>
                HacerAsync(c, e => caso.DeclinarAsync(e, id, ofertaId, d?.Motivo, ct)))
            .WithSummary("Anota que un proveedor no presenta oferta.").RequierePermiso(Permisos.CompraGestionar);
        g.MapPost(Proveedor + "/adjuntos", (Guid id, Guid ofertaId, AdjuntoDeOfertaComando d, IContextoEmpresa c, SeguirPeticionOferta caso, CancellationToken ct) =>
                HacerAsync(c, e => caso.AdjuntarAsync(e, id, ofertaId, d.Nombre, d.Contenido, ct)))
            .WithSummary("Adjunta el documento de la oferta: un PDF o una imagen (JPG, PNG o WebP) de hasta 10 MB.").RequierePermiso(Permisos.CompraGestionar);
        g.MapDelete("/{id:guid}/adjuntos/{adjuntoId:guid}", (Guid id, Guid adjuntoId, IContextoEmpresa c, SeguirPeticionOferta caso, CancellationToken ct) => HacerAsync(c, e => caso.QuitarAdjuntoAsync(e, id, adjuntoId, ct)))
            .WithSummary("Elimina un documento adjunto.").RequierePermiso(Permisos.CompraGestionar);
    }

    private static async Task<IResult> HacerAsync(IContextoEmpresa c, Func<Guid, Task<Resultado<PeticionOfertaDto>>> hacer) => c.EmpresaId is { } e ? (await hacer(e).ConfigureAwait(false)).AOk() : SinEmpresa();

    private static IResult Pdf(Resultado<DocumentoPdf> pdf) => pdf.EsFallo ? ResultadosHttp.AProblema(pdf.Error) : Results.File(pdf.Valor.Contenido, "application/pdf", pdf.Valor.NombreArchivo);

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
