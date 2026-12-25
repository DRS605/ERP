using AlxorCore.Nucleo.Aplicacion;
using System.Security.Claims;
using AlxorCore.Api.Comun;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Seguridad;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Api.Endpoints;

/// <summary>Motivo de rechazo de una solicitud.</summary>
public sealed record RechazarSolicitudPeticion(string? Motivo = null);

/// <summary>Endpoints REST del módulo Compras (solicitud → pedido → albarán → factura).</summary>
public static class EndpointsCompras
{
    public static IEndpointRouteBuilder MapearCompras(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var sol = rutas.MapGroup("/compras/solicitudes").WithTags("Compras · Solicitudes");
        sol.MapGet("", ListarSolicitudesAsync).WithSummary("Lista las solicitudes de compra.").RequierePermiso(Permisos.CompraLeer);
        sol.MapPost("", CrearSolicitudAsync).WithSummary("Crea una solicitud de compra.").RequierePermiso(Permisos.CompraGestionar);
        sol.MapPost("/{id:guid}/aprobar", AprobarSolicitudAsync).WithSummary("Aprueba una solicitud.").RequierePermiso(Permisos.CompraGestionar);
        sol.MapPost("/{id:guid}/rechazar", RechazarSolicitudAsync).WithSummary("Rechaza una solicitud.").RequierePermiso(Permisos.CompraGestionar);

        var ped = rutas.MapGroup("/compras/pedidos").WithTags("Compras · Pedidos");
        ped.MapGet("", ListarPedidosAsync).WithSummary("Lista los pedidos de compra.").RequierePermiso(Permisos.CompraLeer);
        ped.MapGet("/lista", async (IContextoEmpresa c, ListarPedidos caso, DateOnly? desde, DateOnly? hasta, DateOnly? entregaHasta, Guid? proveedorId, EstadoPedido? estado, PedidosCompraPendientes? pendientes,
                Guid? almacenId, Guid? compradorId, string? texto, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa()
                    : Results.Ok(await caso.BuscarAsync(e, new FiltroPedidosCompra(desde, hasta, entregaHasta, proveedorId, estado, pendientes, almacenId, compradorId, texto), ct).ConfigureAwait(false)))
            .WithSummary("Busca pedidos de compra por fecha, entrega, proveedor, estado, lo que les falta, almacén, comprador o texto.").RequierePermiso(Permisos.CompraLeer);
        ped.MapGet("/nuevo", async (Guid proveedorId, DateOnly? fecha, IContextoEmpresa c, EmpezarPedidoCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EjecutarAsync(e, proveedorId, fecha, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Con qué se empieza un pedido a un proveedor: divisa, forma de pago, portes, transportista, plazo, pedido mínimo y los pedidos que tiene sin recibir.").RequierePermiso(Permisos.CompraLeer);
        ped.MapGet("/{id:guid}", ObtenerPedidoAsync).WithSummary("Obtiene un pedido.").RequierePermiso(Permisos.CompraLeer);
        ped.MapGet("/{id:guid}/albaranes", AlbaranesAsync).WithSummary("Albaranes de recepción del pedido.").RequierePermiso(Permisos.CompraLeer);
        ped.MapPost("", CrearPedidoAsync).WithSummary("Crea un pedido de compra (opcionalmente desde una solicitud).").RequierePermiso(Permisos.CompraGestionar);
        ped.MapPut("/{id:guid}", (Guid id, ModificarPedidoCompraComando d, IContextoEmpresa c, ModificarPedidoCompra caso, ObtenerPedido obtener, CancellationToken ct) =>
                CambiarAsync(c, obtener, e => caso.EjecutarAsync(e, id, d, ct), ct))
            .WithSummary("Cambia un pedido entero, su cabecera y sus líneas, mientras quede algo por facturar. Lo recibido o facturado no se toca.").RequierePermiso(Permisos.CompraGestionar);
        ped.MapPost("/{id:guid}/cerrar-pendiente", (Guid id, PendienteDePedidoComando? d, IContextoEmpresa c, SeguimientoPedidos caso, ObtenerPedido obtener, CancellationToken ct) =>
                CambiarAsync(c, obtener, e => caso.CerrarPendienteAsync(e, id, d, ct), ct))
            .WithSummary("Lo que falta por recibir de un pedido, o de algunas de sus líneas, ya no se espera.").RequierePermiso(Permisos.CompraGestionar);
        ped.MapPost("/{id:guid}/reabrir", (Guid id, PendienteDePedidoComando? d, IContextoEmpresa c, SeguimientoPedidos caso, ObtenerPedido obtener, CancellationToken ct) =>
                CambiarAsync(c, obtener, e => caso.ReabrirPendienteAsync(e, id, d, ct), ct))
            .WithSummary("Lo que se cerró de un pedido vuelve a esperarse.").RequierePermiso(Permisos.CompraGestionar);
        ped.MapPost("/{id:guid}/marcar-enviado", (Guid id, MarcarPedidoEnviadoComando d, IContextoEmpresa c, SeguimientoPedidos caso, ObtenerPedido obtener, CancellationToken ct) =>
                CambiarAsync(c, obtener, e => caso.MarcarEnviadoAsync(e, id, d, ct), ct))
            .WithSummary("Anota que se le ha hecho llegar al proveedor por teléfono, WhatsApp, su web, su comercial u otra vía.").RequierePermiso(Permisos.CompraGestionar);
        ped.MapDelete("/{id:guid}/marcar-enviado", (Guid id, IContextoEmpresa c, SeguimientoPedidos caso, ObtenerPedido obtener, CancellationToken ct) =>
                CambiarAsync(c, obtener, e => caso.DesmarcarEnviadoAsync(e, id, ct), ct))
            .WithSummary("Quita la marca de enviado de un pedido.").RequierePermiso(Permisos.CompraGestionar);
        ped.MapPost("/{id:guid}/confirmar", ConfirmarPedidoAsync).WithSummary("Confirma un pedido.").RequierePermiso(Permisos.CompraGestionar);
        ped.MapGet("/compradores", async (IContextoEmpresa contexto, IUsuariosDeEmpresa usuarios, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? Results.Ok(await usuarios.ActivosAsync(empresaId, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Quiénes pueden figurar como comprador de un pedido: los usuarios de la empresa, por su nombre.").RequierePermiso(Permisos.CompraLeer);
        ped.MapGet("/{id:guid}/por-recibir", PorRecibirAsync)
            .WithSummary("Líneas pendientes de recibir, con lo que pide cada artículo de sus lotes o números de serie.").RequierePermiso(Permisos.CompraLeer);
        ped.MapPost("/{id:guid}/recibir", RecibirAsync).WithSummary("Registra un albarán de recepción.").RequierePermiso(Permisos.CompraGestionar);
        ped.MapGet("/{id:guid}/cambios-precio", async (Guid id, IContextoEmpresa contexto, PreciosAlRecibirPedido caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await caso.CambiosAsync(empresaId, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Líneas por recibir compradas a un precio que no es el que tenía el proveedor el día del pedido.").RequierePermiso(Permisos.CompraLeer);
        ped.MapGet("/{id:guid}/propuesta-factura", PropuestaFacturaAsync).WithSummary("Lo que se registraría al facturar ahora el pedido: líneas, base y cuota de cada tipo de IVA y retención. «codigoIva» fuerza un tipo para todo; «sinConceptos» deja fuera los conceptos adicionales de importe fijo que esa factura no trae.").RequierePermiso(Permisos.CompraLeer);
        ped.MapPost("/{id:guid}/facturar", FacturarAsync).WithSummary("Factura lo recibido y aún sin facturar, o el pedido entero si no hay recepciones (genera el gasto y, en modo Completo, el asiento).").RequierePermiso(Permisos.CompraGestionar);
        ped.MapPost("/{id:guid}/cancelar", CancelarPedidoAsync).WithSummary("Cancela un pedido.").RequierePermiso(Permisos.CompraGestionar);

        rutas.MapPost("/compras/conceptos/calcular", async (PreverPedidoCompraComando d, IContextoEmpresa c, PreverPedidoCompra caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EjecutarAsync(e, d, ct).ConfigureAwait(false)).AOk())
            .WithTags("Compras · Conceptos adicionales").WithSummary("Calcula un pedido sin guardarlo: los conceptos adicionales repartidos en el precio y en el coste de cada línea, los que van aparte y los totales.")
            .RequierePermiso(Permisos.CompraLeer);
        rutas.MapGet("/compras/conceptos/proveedor/{id:guid}", async (Guid id, string? divisa, decimal? cambio, IContextoEmpresa c, ConceptosDeLaEmpresa caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.DeProveedorAsync(e, id, divisa, cambio, ct).ConfigureAwait(false)).AOk())
            .WithTags("Compras · Conceptos adicionales").WithSummary("Los conceptos adicionales que la empresa añade siempre a los pedidos de un proveedor, en su orden. Sus importes, en la moneda dicha o en la del proveedor, al cambio dicho (unidades por euro) o al de hoy.")
            .RequierePermiso(Permisos.CompraLeer);
        rutas.MapGet("/compras/conceptos/guardados", async (string? divisa, decimal? cambio, IContextoEmpresa c, ConceptosDeLaEmpresa caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.GuardadosAsync(e, divisa, cambio, ct).ConfigureAwait(false)).AOk())
            .WithTags("Compras · Conceptos adicionales").WithSummary("Los conceptos adicionales de compra guardados para elegirlos al hacer un pedido, en su orden. Con divisa, sus importes en esa moneda.")
            .RequierePermiso(Permisos.CompraLeer);
        MapearConceptosPorDefecto(rutas.MapGroup("/parametros/conceptos-compra").WithTags("Parámetros"));

        rutas.MapGet("/compras/precio", PrecioAsync).WithTags("Compras · Pedidos")
            .WithSummary("A cuánto se pide un artículo a un proveedor: unidad, precio de su tramo, descuentos, referencia, mínimo y plazo. Sin precio suyo, el de la ficha.")
            .RequierePermiso(Permisos.CompraLeer);

        var sug = rutas.MapGroup("/compras/sugerencias").WithTags("Compras · Sugerencias");
        sug.MapGet("/proveedor/{proveedorId:guid}/articulos", ArticulosDeProveedorAsync)
            .WithSummary("Artículos que este proveedor suele suministrar (aprendido del histórico).").RequierePermiso(Permisos.CompraLeer);
        sug.MapGet("/articulo/{productoId:guid}/proveedores", ProveedoresDeArticuloAsync)
            .WithSummary("Proveedores a los que se suele comprar este artículo (aprendido del histórico).").RequierePermiso(Permisos.CompraLeer);

        var rep = rutas.MapGroup("/compras/reposicion").WithTags("Compras · Reposición");
        rep.MapGet("", ReposicionAsync)
            .WithSummary("Lo que hay que reponer por almacén o en toda la empresa: lo que falta para los pedidos de venta y la fabricación y lo que ha llegado a sus niveles, con el proveedor que se propone (criterio=Habitual|Precio|Plazo), lo que cuesta pedírselo a los demás y de qué almacén se puede traer.")
            .RequierePermiso(Permisos.CompraLeer);
        rep.MapPost("/generar", GenerarEncargosAsync)
            .WithSummary("Genera un pedido de compra (borrador) por proveedor y almacén de entrega: con lo propuesto o con el proveedor y la cantidad que se diga de cada artículo.").RequierePermiso(Permisos.CompraGestionar);
        rep.MapGet("/niveles", NivelesAsync)
            .WithSummary("Informe de niveles de stock: cada artículo con niveles, por almacén o en toda la empresa, y si está bajo mínimo, por reponer, sobre máximo o bien.").RequierePermiso(Permisos.InventarioLeer);

        return rutas;
    }

    private static async Task<IResult> ArticulosDeProveedorAsync(Guid proveedorId, int? limite, IContextoEmpresa contexto, SugerirArticulosDeProveedor caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, proveedorId, limite ?? 10, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ProveedoresDeArticuloAsync(Guid productoId, int? limite, IContextoEmpresa contexto, SugerirProveedoresDeArticulo caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, productoId, limite ?? 5, ct).ConfigureAwait(false));
    }

    private static Guid? Empresa(IContextoEmpresa c) => c.EmpresaId;

    private static async Task<IResult> ListarSolicitudesAsync(IContextoEmpresa contexto, ListarSolicitudes caso, CancellationToken ct)
    {
        if (Empresa(contexto) is null) return SinEmpresa();
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId!.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CrearSolicitudAsync(CrearSolicitudComando comando, IContextoEmpresa contexto, CrearSolicitud caso, CancellationToken ct)
    {
        if (Empresa(contexto) is null) return SinEmpresa();
        var r = await caso.EjecutarAsync(contexto.EmpresaId!.Value, comando, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado($"/compras/solicitudes") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> AprobarSolicitudAsync(Guid id, DecidirSolicitud caso, CancellationToken ct)
        => (await caso.AprobarAsync(id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> RechazarSolicitudAsync(Guid id, RechazarSolicitudPeticion peticion, DecidirSolicitud caso, CancellationToken ct)
        => (await caso.RechazarAsync(id, peticion?.Motivo, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> ListarPedidosAsync(IContextoEmpresa contexto, ListarPedidos caso, CancellationToken ct)
    {
        if (Empresa(contexto) is null) return SinEmpresa();
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId!.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CambiarAsync(IContextoEmpresa contexto, ObtenerPedido obtener, Func<Guid, Task<Resultado<PedidoDto>>> accion, CancellationToken ct) =>
        contexto.EmpresaId is not { } e ? SinEmpresa() : (await obtener.CompletarAsync(e, await accion(e).ConfigureAwait(false), ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> ObtenerPedidoAsync(Guid id, IContextoEmpresa contexto, ObtenerPedido caso, CancellationToken ct)
    {
        if (Empresa(contexto) is not { } empresaId) return SinEmpresa();
        var dto = await caso.EjecutarAsync(empresaId, id, ct).ConfigureAwait(false);
        return dto is null ? ResultadosHttp.AProblema(Error.NoEncontrado("pedido.no_encontrado", "No se encontró el pedido.")) : Results.Ok(dto);
    }

    private static async Task<IResult> AlbaranesAsync(Guid id, IContextoEmpresa contexto, ListarAlbaranesPedido caso, CancellationToken ct)
    {
        if (Empresa(contexto) is null) return SinEmpresa();
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId!.Value, id, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CrearPedidoAsync(CrearPedidoComando comando, IContextoEmpresa contexto, CrearPedido caso, ObtenerPedido obtener, CancellationToken ct)
    {
        if (Empresa(contexto) is not { } empresaId) return SinEmpresa();
        var r = await obtener.CompletarAsync(empresaId, await caso.EjecutarAsync(empresaId, comando, ct).ConfigureAwait(false), ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado($"/compras/pedidos/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
    }

    private static Task<IResult> ConfirmarPedidoAsync(Guid id, IContextoEmpresa contexto, DecidirPedido caso, ObtenerPedido obtener, CancellationToken ct) =>
        CambiarAsync(contexto, obtener, e => caso.ConfirmarAsync(e, id, ct), ct);

    private static Task<IResult> CancelarPedidoAsync(Guid id, IContextoEmpresa contexto, DecidirPedido caso, ObtenerPedido obtener, CancellationToken ct) =>
        CambiarAsync(contexto, obtener, e => caso.CancelarAsync(e, id, ct), ct);

    private static async Task<IResult> PorRecibirAsync(Guid id, IContextoEmpresa contexto, ConsultarPorRecibir caso, CancellationToken ct)
    {
        if (Empresa(contexto) is null) return SinEmpresa();
        return (await caso.EjecutarAsync(contexto.EmpresaId!.Value, id, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> RecibirAsync(Guid id, RecibirMercanciaComando comando, IContextoEmpresa contexto, RecibirMercancia caso, CancellationToken ct)
    {
        if (Empresa(contexto) is null) return SinEmpresa();
        var r = await caso.EjecutarAsync(contexto.EmpresaId!.Value, id, comando, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado($"/compras/pedidos/{id}/albaranes") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> PropuestaFacturaAsync(Guid id, string? codigoIva, decimal? porcentajeIrpf, Guid[]? sinConceptos, IContextoEmpresa contexto, ProponerFacturaPedido caso, CancellationToken ct)
    {
        if (Empresa(contexto) is null) return SinEmpresa();
        return (await caso.EjecutarAsync(contexto.EmpresaId!.Value, id, codigoIva, porcentajeIrpf, sinConceptos, ct).ConfigureAwait(false)).AOk();
    }

    private static Task<IResult> FacturarAsync(Guid id, FacturarPedidoComando comando, IContextoEmpresa contexto, FacturarPedido caso, ObtenerPedido obtener, CancellationToken ct) =>
        CambiarAsync(contexto, obtener, e => caso.EjecutarAsync(e, id, comando, ct), ct);

    private static async Task<IResult> PrecioAsync(Guid productoId, Guid? proveedorId, string? unidad, decimal? cantidad, DateOnly? fecha, string? divisa, decimal? cambio, IContextoEmpresa contexto, ConsultarPrecioCompra caso,
        CancellationToken ct)
    {
        if (Empresa(contexto) is null) return SinEmpresa();
        return (await caso.EjecutarAsync(contexto.EmpresaId!.Value, productoId, proveedorId, unidad, cantidad, fecha, new MonedaPedida(divisa, cambio), ct).ConfigureAwait(false)).AOk();
    }

    /// <summary>Las actividades cuyos artículos puede ver el usuario. Null = todas.</summary>
    private static async Task<IReadOnlyCollection<Guid>?> ActividadesAsync(ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, CancellationToken ct) =>
        usuario.ObtenerUsuarioId() is { } id ? await visibilidad.ActividadesPermitidasAsync(id, AreaVisibilidad.Articulos, ct).ConfigureAwait(false) : null;

    private static async Task<IResult> ReposicionAsync(CriterioEncargo? criterio, IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, CalcularReposicion caso, CancellationToken ct)
    {
        if (Empresa(contexto) is not { } empresaId) return SinEmpresa();
        var actividades = await ActividadesAsync(usuario, visibilidad, ct).ConfigureAwait(false);
        return Results.Ok(await caso.ProponerAsync(empresaId, criterio ?? CriterioEncargo.Habitual, actividades, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> NivelesAsync(IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, CalcularReposicion caso, CancellationToken ct)
    {
        if (Empresa(contexto) is not { } empresaId) return SinEmpresa();
        return Results.Ok(await caso.NivelesAsync(empresaId, await ActividadesAsync(usuario, visibilidad, ct).ConfigureAwait(false), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> GenerarEncargosAsync(GenerarEncargosComando? comando, IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, GenerarEncargosCompra caso, CancellationToken ct)
    {
        if (Empresa(contexto) is not { } empresaId) return SinEmpresa();
        var actividades = await ActividadesAsync(usuario, visibilidad, ct).ConfigureAwait(false);
        var r = await caso.EjecutarAsync(empresaId, comando ?? new GenerarEncargosComando(), actividades, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    /// <summary>El maestro de los conceptos adicionales de compra: los que se añaden siempre y los que se guardan para elegirlos.</summary>
    private static void MapearConceptosPorDefecto(RouteGroupBuilder g)
    {
        g.MapGet("", async (IContextoEmpresa c, GestionConceptosPorDefecto caso, CancellationToken ct) => c.EmpresaId is not { } e ? SinEmpresa() : Results.Ok(await caso.ListarAsync(e, ct).ConfigureAwait(false)))
            .WithSummary("Los conceptos adicionales de compra por defecto de la empresa, en el orden en que se aplican.").RequierePermiso(Permisos.EmpresaAjustes);
        g.MapGet("/{id:guid}", async (Guid id, IContextoEmpresa c, GestionConceptosPorDefecto caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Un concepto adicional de compra por defecto.").RequierePermiso(Permisos.EmpresaAjustes);
        g.MapPost("", async (ConceptoPorDefectoComando d, IContextoEmpresa c, GestionConceptosPorDefecto caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.CrearAsync(e, d, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Crea un concepto adicional de compra: para todos los proveedores, para los de un tipo, para uno o solo a petición.").RequierePermiso(Permisos.EmpresaAjustes);
        g.MapPut("/{id:guid}", async (Guid id, ConceptoPorDefectoComando d, IContextoEmpresa c, GestionConceptosPorDefecto caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.CambiarAsync(e, id, d, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Cambia un concepto adicional de compra. Los pedidos ya hechos no cambian.").RequierePermiso(Permisos.EmpresaAjustes);
        g.MapPut("/{id:guid}/activo", async (Guid id, ConceptoActivoPeticion d, IContextoEmpresa c, GestionConceptosPorDefecto caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ActivarAsync(e, id, d.Activo, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Activa o desactiva un concepto adicional de compra.").RequierePermiso(Permisos.EmpresaAjustes);
        g.MapDelete("/{id:guid}", async (Guid id, IContextoEmpresa c, GestionConceptosPorDefecto caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EliminarAsync(e, id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Elimina un concepto adicional de compra. Los pedidos ya hechos no cambian.").RequierePermiso(Permisos.EmpresaAjustes);
    }

    private sealed record ConceptoActivoPeticion(bool Activo);

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
