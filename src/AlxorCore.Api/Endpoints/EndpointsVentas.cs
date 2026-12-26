using AlxorCore.Api.Comun;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints del ciclo de venta: pedido de venta y albarán de entrega.</summary>
public static class EndpointsVentas
{
    public sealed record PeticionFechaEntrega(DateOnly? Fecha);

    public sealed record PeticionReferencia(string? Referencia);

    /// <param name="Lineas">Null = todas.</param>
    /// <param name="Motivo">Por qué no se entrega lo que falta.</param>
    public sealed record PeticionDarPorServido(IReadOnlyList<Guid>? Lineas = null, string? Motivo = null);

    /// <param name="Lineas">Null = todas las que se dieron por servidas.</param>
    public sealed record PeticionReabrir(IReadOnlyList<Guid>? Lineas = null);

    public static IEndpointRouteBuilder MapearVentas(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var pedidos = rutas.MapGroup("/pedidos-venta").WithTags("Ventas");

        pedidos.MapGet("", ListarAsync)
            .WithSummary("Lista los pedidos de venta de la empresa.")
            .RequierePermiso(Permisos.FacturaLeer);

        pedidos.MapGet("/lista", async (IContextoEmpresa c, ListarPedidosVenta caso, DateOnly? desde, DateOnly? hasta, DateOnly? entregaHasta, Guid? clienteId, EstadoPedidoVenta? estado,
                PedidosPendientes? pendientes, bool? urgentes, Guid? almacenId, Guid? comercialId, Guid? transportistaId, ViaPedido? via, string? texto, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa()
                    : Results.Ok(await caso.BuscarAsync(e, new FiltroPedidosVenta(desde, hasta, entregaHasta, clienteId, estado, pendientes, urgentes ?? false, almacenId, comercialId, transportistaId, via, texto), ct)
                        .ConfigureAwait(false)))
            .WithSummary("Busca pedidos de venta por fecha, entrega, cliente, estado, lo que les falta, almacén, comercial, transportista, vía o texto.")
            .RequierePermiso(Permisos.FacturaLeer);

        pedidos.MapGet("/nuevo", async (Guid clienteId, IContextoEmpresa c, EdicionPedidosVenta caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EmpezarAsync(e, clienteId, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Con qué se empieza un pedido de un cliente: su comercial, su transportista, sus portes, cómo paga, cuándo pasa su ruta y lo que tiene ya pedido.")
            .RequierePermiso(Permisos.FacturaLeer);

        pedidos.MapPut("/{id:guid}", (Guid id, ModificarPedidoVentaComando d, IContextoEmpresa c, EdicionPedidosVenta caso, ObtenerPedidoVenta obtener, CancellationToken ct) =>
                CambiarAsync(c, obtener, id, e => caso.ModificarAsync(e, id, d, ct), ct))
            .WithSummary("Cambia un pedido entero, su cabecera y sus líneas, mientras quede algo por facturar. Lo que ya ha salido no se toca, y lo reservado se ajusta a lo que ahora falta.")
            .RequierePermiso(Permisos.FacturaEmitir);

        pedidos.MapPost("/{id:guid}/dar-por-servido", (Guid id, PeticionDarPorServido p, IContextoEmpresa c, DecidirPedidoVenta caso, ObtenerPedidoVenta obtener, CancellationToken ct) =>
                CambiarAsync(c, obtener, id, e => caso.DarPorServidoAsync(e, id, p.Lineas, p.Motivo, ct), ct))
            .WithSummary("Lo que falta por entregar de un pedido, o de algunas de sus líneas, ya no se entrega: se suelta lo reservado y no se factura.")
            .RequierePermiso(Permisos.FacturaEmitir);

        pedidos.MapPost("/{id:guid}/reabrir", (Guid id, PeticionReabrir p, IContextoEmpresa c, DecidirPedidoVenta caso, ObtenerPedidoVenta obtener, CancellationToken ct) =>
                CambiarAsync(c, obtener, id, e => caso.VolverAAbrirAsync(e, id, p.Lineas, ct), ct))
            .WithSummary("Lo que se dio por servido vuelve a estar por entregar, y se reserva si lo hay.")
            .RequierePermiso(Permisos.FacturaEmitir);

        pedidos.MapGet("/{id:guid}", ObtenerAsync)
            .WithSummary("Obtiene un pedido de venta con sus líneas.")
            .RequierePermiso(Permisos.FacturaLeer);

        pedidos.MapPost("", CrearAsync)
            .WithSummary("Crea un pedido de venta.")
            .RequierePermiso(Permisos.FacturaEmitir);

        pedidos.MapPost("/desde-presupuesto", DesdePresupuestoAsync)
            .WithSummary("Crea un pedido de venta a partir de un presupuesto.")
            .RequierePermiso(Permisos.FacturaEmitir);

        pedidos.MapPost("/{id:guid}/confirmar", (Guid id, IContextoEmpresa c, DecidirPedidoVenta caso, ObtenerPedidoVenta obtener, CancellationToken ct) =>
                CambiarAsync(c, obtener, id, e => caso.ConfirmarAsync(e, id, ct), ct))
            .WithSummary("Confirma un pedido de venta en borrador.")
            .RequierePermiso(Permisos.FacturaEmitir);

        pedidos.MapPost("/{id:guid}/cancelar", (Guid id, IContextoEmpresa c, DecidirPedidoVenta caso, ObtenerPedidoVenta obtener, CancellationToken ct) =>
                CambiarAsync(c, obtener, id, e => caso.CancelarAsync(e, id, ct), ct))
            .WithSummary("Cancela un pedido de venta.")
            .RequierePermiso(Permisos.FacturaEmitir);

        pedidos.MapPut("/{id:guid}/fecha-entrega", (Guid id, PeticionFechaEntrega p, IContextoEmpresa c, DecidirPedidoVenta caso, ObtenerPedidoVenta obtener, CancellationToken ct) =>
                CambiarAsync(c, obtener, id, e => caso.CambiarFechaEntregaAsync(e, id, p.Fecha, ct), ct))
            .WithSummary("Cambia el día en que hay que entregar un pedido, o lo quita.")
            .RequierePermiso(Permisos.FacturaEmitir);

        pedidos.MapPut("/{id:guid}/referencia", (Guid id, PeticionReferencia p, IContextoEmpresa c, DecidirPedidoVenta caso, ObtenerPedidoVenta obtener, CancellationToken ct) =>
                CambiarAsync(c, obtener, id, e => caso.CambiarReferenciaAsync(e, id, p.Referencia, ct), ct))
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

        rutas.MapGet("/ventas/forma-pago/{clienteId:guid}", async (Guid clienteId, IContextoEmpresa c, CabecerasDeVenta cabeceras, CancellationToken ct) =>
                c.EmpresaId is not { } e ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : Results.Ok(new { FormaPago = await cabeceras.HabitualAsync(e, clienteId, ct).ConfigureAwait(false) }))
            .WithTags("Ventas")
            .WithSummary("Cómo paga un cliente si el documento no lo dice. Hace falta al elegir a otro para facturárselo.")
            .RequierePermiso(Permisos.FacturaLeer);

        var cargos = rutas.MapGroup("/ventas/cargos").WithTags("Ventas");
        cargos.MapGet("/cliente/{id:guid}", async (Guid id, string? divisa, decimal? cambio, IContextoEmpresa c, PreverCargos caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await caso.DeClienteAsync(e, id, divisa, cambio, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Los conceptos adicionales que la empresa aplica siempre a un cliente, en su orden. Con divisa, sus importes en esa moneda al cambio dicho (unidades por euro) o al de hoy.")
            .RequierePermiso(Permisos.FacturaLeer);

        cargos.MapGet("/cliente/{id:guid}/articulos", async (Guid id, Guid[]? articulo, string? divisa, decimal? cambio, IContextoEmpresa c, PreverCargos caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await caso.DeArticulosAsync(e, id, articulo ?? [], divisa, cambio, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Los conceptos adicionales que la empresa aplica siempre en las líneas de esos artículos (?articulo=, repetido) al venderlos a un cliente, por artículo.")
            .RequierePermiso(Permisos.FacturaLeer);

        cargos.MapGet("/guardados", async (string? divisa, decimal? cambio, IContextoEmpresa c, PreverCargos caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await caso.GuardadosAsync(e, divisa, cambio, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Los conceptos adicionales que la empresa tiene guardados para elegirlos al hacer un documento, en su orden. Con divisa, sus importes en esa moneda.")
            .RequierePermiso(Permisos.FacturaLeer);

        cargos.MapPost("/calcular", async (PreverCargosComando d, IContextoEmpresa c, PreverCargos caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await caso.EjecutarAsync(e, d, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Cómo quedan los precios, el coste y el total de un documento de venta con sus conceptos adicionales. No guarda nada.")
            .RequierePermiso(Permisos.FacturaLeer);

        return rutas;
    }

    /// <summary>Hace el cambio y devuelve el pedido como se lee al abrirlo, con sus totales y lo que tiene reservado.</summary>
    private static async Task<IResult> CambiarAsync(IContextoEmpresa contexto, ObtenerPedidoVenta obtener, Guid id, Func<Guid, Task<Resultado<PedidoVentaDto>>> hacer, CancellationToken ct)
    {
        if (contexto.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        var r = await hacer(empresaId).ConfigureAwait(false);
        return r.EsFallo ? ResultadosHttp.AProblema(r.Error)
            : Results.Ok((await obtener.EjecutarAsync(empresaId, id, ct).ConfigureAwait(false) ?? r.Valor) with { AvisoRiesgo = r.Valor.AvisoRiesgo });
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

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
