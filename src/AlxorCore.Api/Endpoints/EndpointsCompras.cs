using AlxorCore.Api.Comun;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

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
        ped.MapGet("/{id:guid}", ObtenerPedidoAsync).WithSummary("Obtiene un pedido.").RequierePermiso(Permisos.CompraLeer);
        ped.MapGet("/{id:guid}/albaranes", AlbaranesAsync).WithSummary("Albaranes de recepción del pedido.").RequierePermiso(Permisos.CompraLeer);
        ped.MapPost("", CrearPedidoAsync).WithSummary("Crea un pedido de compra (opcionalmente desde una solicitud).").RequierePermiso(Permisos.CompraGestionar);
        ped.MapPost("/{id:guid}/confirmar", ConfirmarPedidoAsync).WithSummary("Confirma un pedido.").RequierePermiso(Permisos.CompraGestionar);
        ped.MapGet("/{id:guid}/por-recibir", PorRecibirAsync)
            .WithSummary("Líneas pendientes de recibir, con lo que pide cada artículo de sus lotes o números de serie.").RequierePermiso(Permisos.CompraLeer);
        ped.MapPost("/{id:guid}/recibir", RecibirAsync).WithSummary("Registra un albarán de recepción.").RequierePermiso(Permisos.CompraGestionar);
        ped.MapGet("/{id:guid}/cambios-precio", async (Guid id, IContextoEmpresa contexto, PreciosAlRecibirPedido caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await caso.CambiosAsync(empresaId, id, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Líneas por recibir compradas a un precio que no es el que tenía el proveedor el día del pedido.").RequierePermiso(Permisos.CompraLeer);
        ped.MapGet("/{id:guid}/propuesta-factura", PropuestaFacturaAsync).WithSummary("Lo que se registraría al facturar ahora el pedido: líneas, base y cuota de cada tipo de IVA y retención. «codigoIva» fuerza un tipo para todo.").RequierePermiso(Permisos.CompraLeer);
        ped.MapPost("/{id:guid}/facturar", FacturarAsync).WithSummary("Factura lo recibido y aún sin facturar, o el pedido entero si no hay recepciones (genera el gasto y, en modo Completo, el asiento).").RequierePermiso(Permisos.CompraGestionar);
        ped.MapPost("/{id:guid}/cancelar", CancelarPedidoAsync).WithSummary("Cancela un pedido.").RequierePermiso(Permisos.CompraGestionar);

        rutas.MapGet("/compras/precio", PrecioAsync).WithTags("Compras · Pedidos")
            .WithSummary("A cuánto se pide un artículo a un proveedor: unidad, precio de su tramo, descuentos, referencia, mínimo y plazo. Sin precio suyo, el de la ficha.")
            .RequierePermiso(Permisos.CompraLeer);

        var sug = rutas.MapGroup("/compras/sugerencias").WithTags("Compras · Sugerencias");
        sug.MapGet("/proveedor/{proveedorId:guid}/articulos", ArticulosDeProveedorAsync)
            .WithSummary("Artículos que este proveedor suele suministrar (aprendido del histórico).").RequierePermiso(Permisos.CompraLeer);
        sug.MapGet("/articulo/{productoId:guid}/proveedores", ProveedoresDeArticuloAsync)
            .WithSummary("Proveedores a los que se suele comprar este artículo (aprendido del histórico).").RequierePermiso(Permisos.CompraLeer);

        var nec = rutas.MapGroup("/compras/necesidades-venta").WithTags("Compras · Aprovisionamiento");
        nec.MapGet("", NecesidadesVentaAsync)
            .WithSummary("Necesidades de compra según la demanda de los pedidos de venta (pendiente − físico − pedido), con el proveedor que se propone (criterio=Habitual|Precio|Plazo) y lo que cuesta pedírselo a los demás.").RequierePermiso(Permisos.CompraLeer);
        nec.MapPost("/generar", GenerarEncargosAsync)
            .WithSummary("Genera un pedido de compra (borrador) por proveedor: con lo propuesto o con el proveedor y la cantidad que se diga de cada artículo.").RequierePermiso(Permisos.CompraGestionar);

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

    private static async Task<IResult> ObtenerPedidoAsync(Guid id, ObtenerPedido caso, CancellationToken ct)
    {
        var dto = await caso.EjecutarAsync(id, ct).ConfigureAwait(false);
        return dto is null ? ResultadosHttp.AProblema(Error.NoEncontrado("pedido.no_encontrado", "No se encontró el pedido.")) : Results.Ok(dto);
    }

    private static async Task<IResult> AlbaranesAsync(Guid id, IContextoEmpresa contexto, ListarAlbaranesPedido caso, CancellationToken ct)
    {
        if (Empresa(contexto) is null) return SinEmpresa();
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId!.Value, id, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CrearPedidoAsync(CrearPedidoComando comando, IContextoEmpresa contexto, CrearPedido caso, CancellationToken ct)
    {
        if (Empresa(contexto) is null) return SinEmpresa();
        var r = await caso.EjecutarAsync(contexto.EmpresaId!.Value, comando, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado($"/compras/pedidos/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ConfirmarPedidoAsync(Guid id, System.Security.Claims.ClaimsPrincipal usuario, IContextoEmpresa contexto, DecidirPedido caso, CancellationToken ct)
    {
        if (Empresa(contexto) is null) return SinEmpresa();
        var solicitante = usuario.ObtenerUsuarioId() ?? Guid.Empty;
        return (await caso.ConfirmarAsync(contexto.EmpresaId!.Value, id, solicitante, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> CancelarPedidoAsync(Guid id, DecidirPedido caso, CancellationToken ct)
        => (await caso.CancelarAsync(id, ct).ConfigureAwait(false)).AOk();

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

    private static async Task<IResult> PropuestaFacturaAsync(Guid id, string? codigoIva, decimal? porcentajeIrpf, IContextoEmpresa contexto, ProponerFacturaPedido caso, CancellationToken ct)
    {
        if (Empresa(contexto) is null) return SinEmpresa();
        return (await caso.EjecutarAsync(contexto.EmpresaId!.Value, id, codigoIva, porcentajeIrpf, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> FacturarAsync(Guid id, FacturarPedidoComando comando, IContextoEmpresa contexto, FacturarPedido caso, CancellationToken ct)
    {
        if (Empresa(contexto) is null) return SinEmpresa();
        return (await caso.EjecutarAsync(contexto.EmpresaId!.Value, id, comando, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> PrecioAsync(Guid productoId, Guid? proveedorId, string? unidad, decimal? cantidad, DateOnly? fecha, IContextoEmpresa contexto, ConsultarPrecioCompra caso,
        CancellationToken ct)
    {
        if (Empresa(contexto) is null) return SinEmpresa();
        return (await caso.EjecutarAsync(contexto.EmpresaId!.Value, productoId, proveedorId, unidad, cantidad, fecha, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> NecesidadesVentaAsync(CriterioEncargo? criterio, IContextoEmpresa contexto, NecesidadesCompra caso, CancellationToken ct)
    {
        if (Empresa(contexto) is null) return SinEmpresa();
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId!.Value, criterio ?? CriterioEncargo.Habitual, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> GenerarEncargosAsync(GenerarEncargosComando? comando, IContextoEmpresa contexto, GenerarEncargosCompra caso, CancellationToken ct)
    {
        if (Empresa(contexto) is null) return SinEmpresa();
        var r = await caso.EjecutarAsync(contexto.EmpresaId!.Value, comando ?? new GenerarEncargosComando(), ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
