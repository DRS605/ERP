using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Seguridad;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using Microsoft.Extensions.Logging;

namespace AlxorCore.Api.Endpoints;

/// <summary>Petición para emitir un acceso al portal de un cliente.</summary>
public sealed record CrearAccesoPortalPeticion(int? DiasValidez = null);

/// <summary>Acceso al portal emitido: token, caducidad y enlace para el cliente.</summary>
public sealed record AccesoPortalDto(string Token, DateTimeOffset ExpiraEn, string Enlace);

/// <summary>Un artículo del catálogo del portal, con el precio de la tarifa del cliente y su disponibilidad.</summary>
/// <param name="Nombre">El que le da el cliente; si no le da ninguno, el nuestro.</param>
/// <param name="SuReferencia">El código que le da el cliente.</param>
/// <param name="Divisa">En qué moneda está el precio: la que se le factura.</param>
public sealed record ArticuloPortalDto(Guid Id, string? Referencia, string Nombre, string Unidad, decimal Precio, decimal PorcentajeIva,
    string? Familia, bool ControlarStock, decimal Stock, string? SuReferencia = null, string Divisa = DivisasConocidas.Euro);

/// <summary>Línea de un pedido hecho desde el portal (el precio lo pone el servidor, no el cliente).</summary>
public sealed record LineaPedidoPortalPeticion(Guid ProductoId, decimal Cantidad);

/// <summary>Pedido hecho desde el portal.</summary>
public sealed record PedidoPortalPeticion(IReadOnlyList<LineaPedidoPortalPeticion> Lineas, string? Referencia = null);

/// <summary>Resultado de crear un pedido desde el portal.</summary>
/// <param name="Total">En la moneda del pedido.</param>
public sealed record PedidoPortalCreadoDto(Guid Id, string Numero, decimal Total, string Estado, string Divisa = DivisasConocidas.Euro);

/// <summary>Línea de un pedido del cliente, para repetir el pedido desde el portal.</summary>
public sealed record LineaPedidoDetallePortalDto(Guid? ProductoId, string Descripcion, decimal Cantidad);

/// <summary>Detalle de un pedido del cliente (para repetirlo).</summary>
public sealed record PedidoDetallePortalDto(Guid Id, string Numero, IReadOnlyList<LineaPedidoDetallePortalDto> Lineas);

/// <summary>Composición del aviso de correo de un pedido hecho desde el portal (puro, testeable).</summary>
public static class AvisoPedidoPortal
{
    // Formato es-ES (miles «.» y decimal «,») construido a mano: el contenedor corre en modo
    // globalization-invariant y no admite culturas con nombre.
    private static readonly System.Globalization.NumberFormatInfo FormatoEs =
        new() { NumberGroupSeparator = ".", NumberDecimalSeparator = ",", NumberDecimalDigits = 2 };

    public static (string Asunto, string Cuerpo) Componer(string clienteNombre, string numero, decimal totalBase, string divisa = DivisasConocidas.Euro) => (
        $"Nuevo pedido del portal: {numero}",
        $"{clienteNombre} ha realizado un pedido desde el portal del cliente.\n\n" +
        $"Pedido: {numero}\nImporte (base imponible): {totalBase.ToString("N2", FormatoEs)} {(DivisasConocidas.EsEuro(divisa) ? "€" : divisa)}\n\n" +
        "El pedido se ha registrado como borrador en Pedidos de venta. Revísalo y confírmalo para reservar stock.");
}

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
        portal.MapGet("/pedidos/{id:guid}", PedidoDetalleAsync)
            .WithSummary("Líneas de un pedido del cliente, para repetirlo.").RequierePermiso(Permisos.PortalAcceso);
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
        ListarProductos productos, PreciosDeVenta precios, ReferenciasParaVender referencias, IConsultaClientes clientes, CargosDeVenta cargos, MonedasDeVenta monedas, IReloj reloj, CancellationToken ct)
    {
        if (!TryContexto(usuario, contexto, out var empresaId, out var clienteId) || contexto.GrupoId is not { } grupoId) return NoAutorizado();
        var moneda = await MonedaAsync(empresaId, clienteId, clientes, monedas, reloj, ct).ConfigureAwait(false);
        var (items, _) = await CatalogoInternoAsync(empresaId, grupoId, clienteId, moneda, productos, precios, ct).ConfigureAwait(false);
        if (await clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) is { } cliente)
        {
            // Con lo que la empresa mete siempre en el precio: es lo que dirá su pedido.
            var conCargos = await cargos.PreciosAsync(empresaId, cliente, items.Select(i => (i.Id, i.Nombre, i.Precio)).ToList(), moneda, ct).ConfigureAwait(false);
            items = items.Select(i => i with { Precio = conCargos[i.Id] }).ToList();
        }

        var suyas = await referencias.DelDiaAsync(empresaId, clienteId, null, items.Select(i => i.Id).ToList(), ct).ConfigureAwait(false);
        return Results.Ok(items.Select(i => suyas.GetValueOrDefault(i.Id) is { } r ? i with { Nombre = r.Nombre ?? i.Nombre, SuReferencia = r.Codigo } : i)
            .OrderBy(i => i.Nombre, StringComparer.OrdinalIgnoreCase));
    }

    private static async Task<IResult> CrearPedidoAsync(PedidoPortalPeticion? peticion, ClaimsPrincipal usuario, IContextoEmpresa contexto,
        ListarProductos productos, PreciosDeVenta precios, CrearPedidoVenta caso, IConsultaClientes clientes, MonedasDeVenta monedas, IReloj reloj,
        IConsultaEmpresas empresas, CompositorCorreo correo, ILoggerFactory logs, CancellationToken ct)
    {
        if (!TryContexto(usuario, contexto, out var empresaId, out var clienteId) || contexto.GrupoId is not { } grupoId) return NoAutorizado();

        var pedidas = (peticion?.Lineas ?? Array.Empty<LineaPedidoPortalPeticion>()).Where(l => l.Cantidad > 0m).ToList();
        if (pedidas.Count == 0)
        {
            return ResultadosHttp.AProblema(Error.Validacion("pedido.vacio", "El pedido no tiene líneas."));
        }

        var moneda = await MonedaAsync(empresaId, clienteId, clientes, monedas, reloj, ct).ConfigureAwait(false);
        var (_, articulos) = await CatalogoInternoAsync(empresaId, grupoId, clienteId, moneda, productos, precios, ct).ConfigureAwait(false);

        var lineas = new List<LineaPedidoVentaComando>();
        foreach (var l in pedidas)
        {
            if (!articulos.TryGetValue(l.ProductoId, out var p))
            {
                return ResultadosHttp.AProblema(Error.Validacion("pedido.articulo_desconocido", "Algún artículo no está en tu catálogo."));
            }

            // Sin precio ni descripción: el pedido lleva los del cliente, con su descuento y el nombre que él le da; nunca se confía
            // en lo que mande el navegador.
            lineas.Add(new LineaPedidoVentaComando(null, l.Cantidad, ProductoId: p.Id));
        }

        var r = await caso.EjecutarAsync(empresaId, new CrearPedidoVentaComando(clienteId, lineas, Referencia: peticion?.Referencia, Via: ViaPedido.Portal, Divisa: moneda.Divisa), ct).ConfigureAwait(false);
        if (r.EsFallo)
        {
            return ResultadosHttp.AProblema(r.Error);
        }

        // Aviso por correo a la empresa (mejor esfuerzo: el pedido ya está creado, un fallo de correo no lo deshace).
        await AvisarEmpresaAsync(empresaId, r.Valor, empresas, correo, logs, ct).ConfigureAwait(false);
        return Results.Ok(new PedidoPortalCreadoDto(r.Valor.Id, r.Valor.NumeroCompleto, r.Valor.Total, r.Valor.Estado, r.Valor.Divisa));
    }

    private static async Task AvisarEmpresaAsync(Guid empresaId, PedidoVentaDto pedido, IConsultaEmpresas empresas, CompositorCorreo correo, ILoggerFactory logs, CancellationToken ct)
    {
        try
        {
            var empresa = await empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
            if (string.IsNullOrWhiteSpace(empresa?.EmailContacto))
            {
                return; // sin dirección de aviso configurada
            }

            var (asunto, cuerpo) = AvisoPedidoPortal.Componer(pedido.ClienteNombre, pedido.NumeroCompleto, pedido.Total, pedido.Divisa);
            await correo.EnviarAsync(empresaId, empresa.EmailContacto!, asunto, cuerpo, Array.Empty<byte>(), string.Empty, ct).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            logs.CreateLogger("Portal").LogWarning(ex, "No se pudo enviar el aviso de pedido del portal (empresa {EmpresaId}).", empresaId);
        }
    }

    private static async Task<IResult> PedidoDetalleAsync(Guid id, ClaimsPrincipal usuario, IContextoEmpresa contexto,
        IConsultaDocumentosCliente docs, ObtenerPedidoVenta caso, CancellationToken ct)
    {
        if (!TryContexto(usuario, contexto, out var empresaId, out var clienteId)) return NoAutorizado();
        if (!await docs.PedidoEsDelClienteAsync(empresaId, id, clienteId, ct).ConfigureAwait(false)) return NoEncontrado();

        var pedido = await caso.EjecutarAsync(empresaId, id, ct).ConfigureAwait(false);
        if (pedido is null) return NoEncontrado();

        var lineas = pedido.Lineas.Select(l => new LineaPedidoDetallePortalDto(l.ProductoId, l.Descripcion, l.Cantidad)).ToList();
        return Results.Ok(new PedidoDetallePortalDto(pedido.Id, pedido.NumeroCompleto, lineas));
    }

    /// <summary>La moneda en la que se le factura, que es en la que ve los precios. Mientras no haya un cambio para ella, en euros.</summary>
    private static async Task<MonedaDocumento> MonedaAsync(Guid empresaId, Guid clienteId, IConsultaClientes clientes, MonedasDeVenta monedas, IReloj reloj, CancellationToken ct)
    {
        var cliente = await clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false);
        var pagador = cliente?.FacturarAId is { } otro ? await clientes.ObtenerAsync(otro, ct).ConfigureAwait(false) : cliente;
        var moneda = await monedas.ParaCalcularAsync(empresaId, pagador?.Divisa, null, reloj.Hoy, ct).ConfigureAwait(false);
        return moneda.EsCorrecto ? moneda.Valor : MonedaDocumento.Euro;
    }

    /// <summary>El catálogo de un cliente con sus precios de hoy en su moneda, y los artículos que puede pedir.</summary>
    private static async Task<(IReadOnlyList<ArticuloPortalDto> Items, IReadOnlyDictionary<Guid, ProductoDto> Articulos)> CatalogoInternoAsync(
        Guid empresaId, Guid grupoId, Guid clienteId, MonedaDocumento moneda, ListarProductos productos, PreciosDeVenta precios, CancellationToken ct)
    {
        var articulos = (await productos.EjecutarAsync(grupoId, null, ct).ConfigureAwait(false))
            .Where(p => p.Activo && p.SeVende && !p.EsPlantilla)
            .ToList();
        var libro = await precios.DeClienteAsync(empresaId, clienteId, null, null, moneda.EsEuro ? null : (moneda.Divisa, moneda.Tasa), ct).ConfigureAwait(false);
        var items = articulos
            .Select(p => new ArticuloPortalDto(p.Id, p.Referencia, p.Nombre, p.Unidad, libro.Precio(p, 1m).En(moneda.Tasa).Neto, p.PorcentajeIva, p.Familia, p.ControlarStock, p.Stock, Divisa: moneda.Divisa))
            .OrderBy(x => x.Nombre, StringComparer.OrdinalIgnoreCase)
            .ToList();
        return (items, articulos.ToDictionary(p => p.Id));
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
        return await PdfAsync(caso.EjecutarAsync(empresaId, id, ct: ct)).ConfigureAwait(false);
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
