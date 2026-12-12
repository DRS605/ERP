using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Seguridad;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Api.Endpoints;

/// <summary>Petición para emitir un acceso al portal de un cliente.</summary>
public sealed record CrearAccesoPortalPeticion(int? DiasValidez = null);

/// <summary>Acceso al portal emitido: token, caducidad y enlace para el cliente.</summary>
public sealed record AccesoPortalDto(string Token, DateTimeOffset ExpiraEn, string Enlace);

/// <summary>Un artículo del catálogo del portal, con el precio de la tarifa del cliente.</summary>
public sealed record ArticuloPortalDto(Guid Id, string? Referencia, string Nombre, string Unidad, decimal Precio, decimal PorcentajeIva, string? Familia);

/// <summary>Línea de un pedido hecho desde el portal (el precio lo pone el servidor, no el cliente).</summary>
public sealed record LineaPedidoPortalPeticion(Guid ProductoId, decimal Cantidad);

/// <summary>Pedido hecho desde el portal.</summary>
public sealed record PedidoPortalPeticion(IReadOnlyList<LineaPedidoPortalPeticion> Lineas);

/// <summary>Resultado de crear un pedido desde el portal.</summary>
public sealed record PedidoPortalCreadoDto(Guid Id, string Numero, decimal Total, string Estado);

/// <summary>
/// Endpoints del portal de cliente (self-service). La empresa emite un token acotado a un cliente; con él,
/// el cliente consulta y descarga sus propios documentos. Los endpoints <c>/portal/*</c> exigen el permiso
/// <c>portal.acceso</c> que solo lleva ese token, y vuelven a comprobar la pertenencia de cada documento.
/// </summary>
public static class EndpointsPortal
{
    public static IEndpointRouteBuilder MapearPortal(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        // Emisión del acceso (lado ERP).
        rutas.MapPost("/clientes/{id:guid}/portal/acceso", CrearAccesoAsync)
            .WithTags("Portal").WithSummary("Emite un acceso al portal para un cliente (token + enlace).")
            .RequierePermiso(Permisos.ClienteGestionar);

        // Portal (lado cliente).
        var portal = rutas.MapGroup("/portal").WithTags("Portal");
        portal.MapGet("/resumen", ResumenAsync)
            .WithSummary("Documentos y estado de cuenta del cliente autenticado.").RequierePermiso(Permisos.PortalAcceso);
        portal.MapGet("/catalogo", CatalogoAsync)
            .WithSummary("Catálogo de artículos con el precio de la tarifa del cliente.").RequierePermiso(Permisos.PortalAcceso);
        portal.MapPost("/pedidos", CrearPedidoAsync)
            .WithSummary("Crea un pedido (borrador) con los artículos elegidos por el cliente.").RequierePermiso(Permisos.PortalAcceso);
        portal.MapGet("/facturas/{id:guid}/pdf", FacturaPdfAsync)
            .WithSummary("PDF de una factura del cliente.").RequierePermiso(Permisos.PortalAcceso);
        portal.MapGet("/pedidos/{id:guid}/pdf", PedidoPdfAsync)
            .WithSummary("PDF de un pedido del cliente.").RequierePermiso(Permisos.PortalAcceso);
        portal.MapGet("/albaranes/{id:guid}/pdf", AlbaranPdfAsync)
            .WithSummary("PDF de un albarán del cliente.").RequierePermiso(Permisos.PortalAcceso);
        portal.MapGet("/presupuestos/{id:guid}/pdf", PresupuestoPdfAsync)
            .WithSummary("PDF de un presupuesto del cliente.").RequierePermiso(Permisos.PortalAcceso);

        return rutas;
    }

    private static async Task<IResult> CrearAccesoAsync(Guid id, CrearAccesoPortalPeticion? peticion, IContextoEmpresa contexto,
        IConsultaClientes clientes, IProveedorTokens tokens, CancellationToken ct)
    {
        if (contexto.EmpresaId is null || contexto.GrupoId is null) return SinEmpresa();
        var cliente = await clientes.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (cliente is null)
        {
            return ResultadosHttp.AProblema(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        var dias = peticion?.DiasValidez is { } d && d > 0 ? d : 30;
        var token = tokens.GenerarTokenPortal(new AlcancePortal(contexto.EmpresaId.Value, contexto.GrupoId.Value, id, cliente.Nombre, dias));
        return Results.Ok(new AccesoPortalDto(token.Token, token.ExpiraEn, $"/portal.html#token={token.Token}"));
    }

    private static async Task<IResult> ResumenAsync(ClaimsPrincipal usuario, IContextoEmpresa contexto, GenerarResumenPortal caso, CancellationToken ct)
    {
        if (!TryContexto(usuario, contexto, out var empresaId, out var clienteId)) return NoAutorizado();
        return Results.Ok(await caso.EjecutarAsync(empresaId, clienteId, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CatalogoAsync(ClaimsPrincipal usuario, IContextoEmpresa contexto,
        IConsultaClientes clientes, ListarProductos productos, ListarPreciosTarifa preciosTarifa, CancellationToken ct)
    {
        if (!TryContexto(usuario, contexto, out _, out var clienteId) || contexto.GrupoId is not { } grupoId) return NoAutorizado();
        var (items, _, _) = await CatalogoInternoAsync(grupoId, clienteId, clientes, productos, preciosTarifa, ct).ConfigureAwait(false);
        return Results.Ok(items);
    }

    private static async Task<IResult> CrearPedidoAsync(PedidoPortalPeticion? peticion, ClaimsPrincipal usuario, IContextoEmpresa contexto,
        IConsultaClientes clientes, ListarProductos productos, ListarPreciosTarifa preciosTarifa, CrearPedidoVenta caso, CancellationToken ct)
    {
        if (!TryContexto(usuario, contexto, out var empresaId, out var clienteId) || contexto.GrupoId is not { } grupoId) return NoAutorizado();

        var pedidas = (peticion?.Lineas ?? Array.Empty<LineaPedidoPortalPeticion>()).Where(l => l.Cantidad > 0m).ToList();
        if (pedidas.Count == 0)
        {
            return ResultadosHttp.AProblema(Error.Validacion("pedido.vacio", "El pedido no tiene líneas."));
        }

        var (_, mapProducto, mapPrecio) = await CatalogoInternoAsync(grupoId, clienteId, clientes, productos, preciosTarifa, ct).ConfigureAwait(false);

        var lineas = new List<LineaPedidoVentaComando>();
        foreach (var l in pedidas)
        {
            if (!mapProducto.TryGetValue(l.ProductoId, out var p))
            {
                return ResultadosHttp.AProblema(Error.Validacion("pedido.articulo_desconocido", "Algún artículo no está en tu catálogo."));
            }

            // El precio lo fija el servidor desde la tarifa del cliente; nunca se confía el precio del cliente.
            var precio = mapPrecio.GetValueOrDefault(p.Id, p.PrecioUnitario);
            lineas.Add(new LineaPedidoVentaComando(p.Nombre, l.Cantidad, precio, p.CodigoIva, 0m, p.Id));
        }

        var r = await caso.EjecutarAsync(empresaId, new CrearPedidoVentaComando(clienteId, lineas), ct).ConfigureAwait(false);
        return r.EsCorrecto
            ? Results.Ok(new PedidoPortalCreadoDto(r.Valor.Id, r.Valor.NumeroCompleto, r.Valor.Total, r.Valor.Estado))
            : ResultadosHttp.AProblema(r.Error);
    }

    /// <summary>Construye el catálogo del cliente con el precio de su tarifa y devuelve además los mapas para pedir.</summary>
    private static async Task<(IReadOnlyList<ArticuloPortalDto> Items, Dictionary<Guid, ProductoDto> PorId, Dictionary<Guid, decimal> Precios)> CatalogoInternoAsync(
        Guid grupoId, Guid clienteId, IConsultaClientes clientes, ListarProductos productos, ListarPreciosTarifa preciosTarifa, CancellationToken ct)
    {
        var cliente = await clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false);
        var prods = (await productos.EjecutarAsync(grupoId, null, ct).ConfigureAwait(false))
            .Where(p => p.Activo && !p.EsPlantilla)
            .ToList();

        var precios = new Dictionary<Guid, decimal>();
        if (cliente?.TarifaId is { } tarifaId)
        {
            foreach (var pr in await preciosTarifa.EjecutarAsync(tarifaId, ct).ConfigureAwait(false))
            {
                precios[pr.ProductoId] = pr.PrecioNeto;
            }
        }

        var items = prods
            .Select(p => new ArticuloPortalDto(p.Id, p.Referencia, p.Nombre, p.Unidad, precios.GetValueOrDefault(p.Id, p.PrecioUnitario), p.PorcentajeIva, p.Familia))
            .OrderBy(x => x.Nombre, StringComparer.OrdinalIgnoreCase)
            .ToList();

        return (items, prods.ToDictionary(p => p.Id), precios);
    }

    private static async Task<IResult> FacturaPdfAsync(Guid id, ClaimsPrincipal usuario, IContextoEmpresa contexto,
        IConsultaDocumentosCliente docs, GenerarPdfFactura caso, CancellationToken ct)
    {
        if (!TryContexto(usuario, contexto, out var empresaId, out var clienteId)) return NoAutorizado();
        if (!await docs.FacturaEsDelClienteAsync(empresaId, id, clienteId, ct).ConfigureAwait(false)) return NoEncontrado();
        return await PdfAsync(caso.EjecutarAsync(empresaId, id, ct)).ConfigureAwait(false);
    }

    private static async Task<IResult> PedidoPdfAsync(Guid id, ClaimsPrincipal usuario, IContextoEmpresa contexto,
        IConsultaDocumentosCliente docs, GenerarPdfPedidoVenta caso, CancellationToken ct)
    {
        if (!TryContexto(usuario, contexto, out var empresaId, out var clienteId)) return NoAutorizado();
        if (!await docs.PedidoEsDelClienteAsync(empresaId, id, clienteId, ct).ConfigureAwait(false)) return NoEncontrado();
        return await PdfAsync(caso.EjecutarAsync(empresaId, id, ct)).ConfigureAwait(false);
    }

    private static async Task<IResult> AlbaranPdfAsync(Guid id, ClaimsPrincipal usuario, IContextoEmpresa contexto,
        IConsultaDocumentosCliente docs, GenerarPdfAlbaranVenta caso, CancellationToken ct)
    {
        if (!TryContexto(usuario, contexto, out var empresaId, out var clienteId)) return NoAutorizado();
        if (!await docs.AlbaranEsDelClienteAsync(empresaId, id, clienteId, ct).ConfigureAwait(false)) return NoEncontrado();
        return await PdfAsync(caso.EjecutarAsync(empresaId, id, ct)).ConfigureAwait(false);
    }

    private static async Task<IResult> PresupuestoPdfAsync(Guid id, ClaimsPrincipal usuario, IContextoEmpresa contexto,
        IConsultaDocumentosCliente docs, GenerarPdfPresupuesto caso, CancellationToken ct)
    {
        if (!TryContexto(usuario, contexto, out var empresaId, out var clienteId)) return NoAutorizado();
        if (!await docs.PresupuestoEsDelClienteAsync(empresaId, id, clienteId, ct).ConfigureAwait(false)) return NoEncontrado();
        return await PdfAsync(caso.EjecutarAsync(empresaId, id, ct)).ConfigureAwait(false);
    }

    private static async Task<IResult> PdfAsync(Task<Resultado<DocumentoPdf>> tarea)
    {
        var r = await tarea.ConfigureAwait(false);
        return r.EsCorrecto ? Results.File(r.Valor.Contenido, "application/pdf", r.Valor.NombreArchivo) : ResultadosHttp.AProblema(r.Error);
    }

    private static bool TryContexto(ClaimsPrincipal usuario, IContextoEmpresa contexto, out Guid empresaId, out Guid clienteId)
    {
        empresaId = contexto.EmpresaId ?? Guid.Empty;
        clienteId = Guid.TryParse(usuario.FindFirstValue(ClaimsAlxor.ClienteId), out var c) ? c : Guid.Empty;
        return empresaId != Guid.Empty && clienteId != Guid.Empty;
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
    private static IResult NoAutorizado() => Results.Problem(statusCode: 403, title: "Acceso de portal no válido.");
    private static IResult NoEncontrado() => ResultadosHttp.AProblema(Error.NoEncontrado("documento.no_encontrado", "El documento no existe o no pertenece a este cliente."));
}
