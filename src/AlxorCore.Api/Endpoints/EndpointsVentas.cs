using AlxorCore.Api.Comun;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints del ciclo de venta: pedido de venta y albarán de entrega.</summary>
public static class EndpointsVentas
{
    public sealed record PeticionFechaEntrega(DateOnly? Fecha);

    public sealed record PeticionReferencia(string? Referencia);

    public static IEndpointRouteBuilder MapearVentas(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var pedidos = rutas.MapGroup("/pedidos-venta").WithTags("Ventas");

        pedidos.MapGet("", ListarAsync)
            .WithSummary("Lista los pedidos de venta de la empresa.")
            .RequierePermiso(Permisos.FacturaLeer);

        pedidos.MapGet("/{id:guid}", ObtenerAsync)
            .WithSummary("Obtiene un pedido de venta con sus líneas.")
            .RequierePermiso(Permisos.FacturaLeer);

        pedidos.MapPost("", CrearAsync)
            .WithSummary("Crea un pedido de venta.")
            .RequierePermiso(Permisos.FacturaEmitir);

        pedidos.MapPost("/desde-presupuesto", DesdePresupuestoAsync)
            .WithSummary("Crea un pedido de venta a partir de un presupuesto.")
            .RequierePermiso(Permisos.FacturaEmitir);

        pedidos.MapPost("/{id:guid}/confirmar", ConfirmarAsync)
            .WithSummary("Confirma un pedido de venta en borrador.")
            .RequierePermiso(Permisos.FacturaEmitir);

        pedidos.MapPost("/{id:guid}/cancelar", CancelarAsync)
            .WithSummary("Cancela un pedido de venta.")
            .RequierePermiso(Permisos.FacturaEmitir);

        pedidos.MapPut("/{id:guid}/fecha-entrega", async (Guid id, PeticionFechaEntrega p, IContextoEmpresa c, DecidirPedidoVenta caso, CancellationToken ct) =>
                c.EmpresaId is null ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await caso.CambiarFechaEntregaAsync(id, p.Fecha, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Cambia el día en que hay que entregar un pedido, o lo quita.")
            .RequierePermiso(Permisos.FacturaEmitir);

        pedidos.MapPut("/{id:guid}/referencia", async (Guid id, PeticionReferencia p, IContextoEmpresa c, DecidirPedidoVenta caso, CancellationToken ct) =>
                c.EmpresaId is null ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await caso.CambiarReferenciaAsync(id, p.Referencia, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Cambia el número que le da el cliente a un pedido, o lo quita.")
            .RequierePermiso(Permisos.FacturaEmitir);

        pedidos.MapPost("/{id:guid}/entregar", EntregarAsync)
            .WithSummary("Registra un albarán de entrega contra el pedido.")
            .RequierePermiso(Permisos.FacturaEmitir);

        pedidos.MapGet("/{id:guid}/albaranes", AlbaranesAsync)
            .WithSummary("Lista los albaranes de entrega del pedido.")
            .RequierePermiso(Permisos.FacturaLeer);

        pedidos.MapPost("/{id:guid}/facturar", FacturarAsync)
            .WithSummary("Factura lo entregado y aún sin facturar (o el pedido entero si no hay albaranes): genera la factura real y la anota en el pedido.")
            .RequierePermiso(Permisos.FacturaEmitir);

        rutas.MapGet("/ventas/traza", async (DocumentoVenta tipo, Guid id, IContextoEmpresa c, ObtenerTrazaVenta caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await caso.EjecutarAsync(e, tipo, id, ct).ConfigureAwait(false)).AOk())
            .WithTags("Ventas")
            .WithSummary("De dónde viene un documento de venta y en qué ha acabado: presupuestos, pedidos, albaranes, cartas de porte, facturas y rectificativas.")
            .RequierePermiso(Permisos.FacturaLeer);

        var cargos = rutas.MapGroup("/ventas/cargos").WithTags("Ventas");
        cargos.MapGet("/cliente/{id:guid}", async (Guid id, IContextoEmpresa c, PreverCargos caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await caso.DeClienteAsync(e, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Los cargos y abonos que la empresa aplica siempre a un cliente, en su orden.")
            .RequierePermiso(Permisos.FacturaLeer);

        cargos.MapPost("/calcular", async (PreverCargosComando d, IContextoEmpresa c, PreverCargos caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await caso.EjecutarAsync(e, d, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Cómo quedan los precios, el coste y el total de un documento de venta con sus cargos y abonos. No guarda nada.")
            .RequierePermiso(Permisos.FacturaLeer);

        return rutas;
    }

    private static async Task<IResult> ListarAsync(IContextoEmpresa contexto, ListarPedidosVenta caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ObtenerAsync(Guid id, IContextoEmpresa contexto, ObtenerPedidoVenta caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var dto = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false);
        return dto is null ? Results.NotFound() : Results.Ok(dto);
    }

    private static async Task<IResult> CrearAsync(CrearPedidoVentaComando comando, IContextoEmpresa contexto, CrearPedidoVenta caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado($"/pedidos-venta/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> DesdePresupuestoAsync(CrearPedidoDesdePresupuestoComando comando, IContextoEmpresa contexto, CrearPedidoVenta caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.DesdePresupuestoAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado($"/pedidos-venta/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ConfirmarAsync(Guid id, IContextoEmpresa contexto, DecidirPedidoVenta caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.ConfirmarAsync(id, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> CancelarAsync(Guid id, IContextoEmpresa contexto, DecidirPedidoVenta caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.CancelarAsync(id, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> EntregarAsync(Guid id, EntregarPedidoComando comando, IContextoEmpresa contexto, CrearAlbaranVenta caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.DePedidoAsync(contexto.EmpresaId.Value, id, comando, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> AlbaranesAsync(Guid id, IContextoEmpresa contexto, ListarAlbaranesVenta caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> FacturarAsync(Guid id, FacturarPedidoVentaComando comando, IContextoEmpresa contexto, FacturarPedidoVenta caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, comando ?? new FacturarPedidoVentaComando(), ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado($"/facturas/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
    }
}
