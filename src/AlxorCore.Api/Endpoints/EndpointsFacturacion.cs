using AlxorCore.Api.Comun;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints REST del módulo Facturación.</summary>
public static class EndpointsFacturacion
{
    public static IEndpointRouteBuilder MapearFacturacion(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var facturas = rutas.MapGroup("/facturas").WithTags("Facturas");

        facturas.MapPost("", EmitirAsync)
            .WithSummary("Emite una factura, con líneas nuevas o de los albaranes, los pedidos y los presupuestos del cliente.")
            .RequierePermiso(Permisos.FacturaEmitir);

        facturas.MapPost("/prever", PreverAsync)
            .WithSummary("Cómo quedaría una factura: importes, impuestos, cargos, vencimientos, cuenta de cobro y lo que impide emitirla. No guarda nada.")
            .RequierePermiso(Permisos.FacturaEmitir);

        facturas.MapGet("/nueva", EmpezarAsync)
            .WithSummary("Con qué se empieza una factura de un cliente: su cabecera habitual y sus albaranes, pedidos y presupuestos por facturar.")
            .RequierePermiso(Permisos.FacturaEmitir);

        facturas.MapGet("", ListarAsync)
            .WithSummary("Lista las facturas de la empresa activa.")
            .RequierePermiso(Permisos.FacturaLeer);

        facturas.MapGet("/buscar", BuscarAsync)
            .WithSummary("Busca facturas con filtros (texto, estado, fechas, importe, cliente) y paginación.")
            .RequierePermiso(Permisos.FacturaLeer);

        facturas.MapGet("/lista", async (IContextoEmpresa c, IConsultaListaFacturas consulta, IReloj reloj, DateOnly? desde, DateOnly? hasta, Guid? clienteId, Guid? comercialId,
                TipoFactura? tipo, SituacionFactura? situacion, bool? sinEnviar, string? texto, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa()
                    : Results.Ok(await consulta.ListarAsync(e, new FiltroListaFacturas(desde, hasta, clienteId, comercialId, tipo, situacion, sinEnviar ?? false, texto), reloj.Hoy, ct).ConfigureAwait(false)))
            .WithSummary("Busca facturas por fecha, cliente, comercial, tipo, si están cobradas, si se han enviado o texto, con lo que falta por cobrar de cada una.")
            .RequierePermiso(Permisos.FacturaLeer);

        facturas.MapPut("/{id:guid}/gestion", async (Guid id, ModificarFacturaComando comando, IContextoEmpresa c, GestionFacturas caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ModificarAsync(e, id, comando, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Cambia lo que no es de la factura ante Hacienda: sus vencimientos, cómo y en qué cuenta se cobra, la referencia del cliente y las notas internas.")
            .RequierePermiso(Permisos.FacturaEmitir);

        facturas.MapGet("/{id:guid}/vencimientos/propuesta", async (Guid id, Guid? formaPagoId, IContextoEmpresa c, GestionFacturas caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.ProponerAsync(e, id, formaPagoId, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Los vencimientos y la cuenta de cobro que tendría la factura con otra forma de pago.")
            .RequierePermiso(Permisos.FacturaLeer);

        facturas.MapGet("/{id:guid}", ObtenerAsync)
            .WithSummary("Obtiene una factura con sus líneas.")
            .RequierePermiso(Permisos.FacturaLeer);

        facturas.MapGet("/{id:guid}/verifactu.xml", VerifactuXmlAsync)
            .WithSummary("Descarga el registro de alta VeriFactu (XML) de la factura.")
            .RequierePermiso(Permisos.FacturaLeer);

        facturas.MapGet("/{id:guid}/facturae.xml", FacturaeXmlAsync)
            .WithSummary("Descarga la factura electrónica (Facturae 3.2.2, XML) de la factura, con centros DIR3 si el cliente es AAPP.")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapPost("/tickets", EmitirTicketAsync)
            .WithTags("TPV / Tickets")
            .WithSummary("Emite un ticket (factura simplificada) desde el TPV.")
            .RequierePermiso(Permisos.FacturaEmitir);

        facturas.MapGet("/rectificar/propuesta", async (Guid[] ids, IContextoEmpresa contexto, EmitirRectificativa caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresa ? (await caso.ProponerAsync(empresa, ids, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Cómo están hoy unas facturas, con lo que ya les han corregido, para decir cómo han de quedar.")
            .RequierePermiso(Permisos.FacturaEmitir);

        facturas.MapPost("/rectificar/prever", async (RectificarFacturasComando comando, IContextoEmpresa contexto, EmitirRectificativa caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresa ? (await caso.PreverAsync(empresa, comando, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("La rectificativa que saldría, sin emitirla.")
            .RequierePermiso(Permisos.FacturaEmitir);

        facturas.MapPost("/rectificar", async (RectificarFacturasComando comando, IContextoEmpresa contexto, EmitirRectificativa caso, CancellationToken ct) =>
            {
                if (contexto.EmpresaId is not { } empresa)
                {
                    return SinEmpresa();
                }

                var resultado = await caso.EjecutarAsync(empresa, comando, ct).ConfigureAwait(false);
                return resultado.EsCorrecto ? resultado.ACreado($"/facturas/{resultado.Valor.Id}") : ResultadosHttp.AProblema(resultado.Error);
            })
            .WithSummary("Emite una rectificativa que corrige una o varias facturas de un cliente, entera o solo con lo que cambia.")
            .RequierePermiso(Permisos.FacturaEmitir);

        facturas.MapPost("/{id:guid}/rectificar", RectificarAsync)
            .WithSummary("Emite una factura rectificativa que corrige a esta factura.")
            .RequierePermiso(Permisos.FacturaEmitir);

        facturas.MapPost("/{id:guid}/anular", AnularAsync)
            .WithSummary("Anula la factura (antifraude: no la borra; genera un registro de anulación).")
            .RequierePermiso(Permisos.FacturaEmitir);

        var recurrentes = rutas.MapGroup("/facturas-recurrentes").WithTags("Facturación periódica");

        recurrentes.MapGet("", ListarRecurrentesAsync)
            .WithSummary("Lista las facturas recurrentes (suscripciones) de la empresa activa.")
            .RequierePermiso(Permisos.FacturaLeer);

        recurrentes.MapGet("/{id:guid}", ObtenerRecurrenteAsync)
            .WithSummary("Obtiene una factura recurrente con su plantilla de líneas.")
            .RequierePermiso(Permisos.FacturaLeer);

        recurrentes.MapPost("", CrearRecurrenteAsync)
            .WithSummary("Crea una factura recurrente (facturación automática periódica).")
            .RequierePermiso(Permisos.FacturaEmitir);

        recurrentes.MapPut("/{id:guid}", ActualizarRecurrenteAsync)
            .WithSummary("Actualiza una factura recurrente.")
            .RequierePermiso(Permisos.FacturaEmitir);

        recurrentes.MapPost("/{id:guid}/estado", CambiarEstadoRecurrenteAsync)
            .WithSummary("Activa o pausa una factura recurrente.")
            .RequierePermiso(Permisos.FacturaEmitir);

        recurrentes.MapPost("/procesar", ProcesarRecurrentesAsync)
            .WithSummary("Emite ahora todas las facturas recurrentes vencidas de la empresa activa.")
            .RequierePermiso(Permisos.FacturaEmitir);

        var presupuestos = rutas.MapGroup("/presupuestos").WithTags("Presupuestos");

        presupuestos.MapGet("", ListarPresupuestosAsync)
            .WithSummary("Lista los presupuestos de la empresa activa.")
            .RequierePermiso(Permisos.FacturaLeer);

        presupuestos.MapGet("/lista", async (IContextoEmpresa c, ListarPresupuestos caso, DateOnly? desde, DateOnly? hasta, DateOnly? caducaHasta, Guid? clienteId, PresupuestosBuscados? situacion,
                Guid? comercialId, string? texto, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa()
                    : Results.Ok(await caso.BuscarAsync(e, new FiltroPresupuestos(desde, hasta, caducaHasta, clienteId, situacion, comercialId, texto), ct).ConfigureAwait(false)))
            .WithSummary("Busca presupuestos por fecha, hasta cuándo valen, cliente, en qué están, comercial o texto. Las versiones ya sustituidas solo salen si se piden.")
            .RequierePermiso(Permisos.FacturaLeer);

        presupuestos.MapGet("/nuevo", async (Guid clienteId, IContextoEmpresa c, EdicionPresupuestos caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EmpezarAsync(e, clienteId, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Con qué se empieza un presupuesto de un cliente: su comercial, su transportista, sus portes, cómo paga, cuántos días vale y los que tiene sin contestar.")
            .RequierePermiso(Permisos.FacturaLeer);

        presupuestos.MapGet("/{id:guid}", ObtenerPresupuestoAsync)
            .WithSummary("Obtiene un presupuesto con sus líneas.")
            .RequierePermiso(Permisos.FacturaLeer);

        presupuestos.MapPost("", CrearPresupuestoAsync)
            .WithSummary("Crea un presupuesto.")
            .RequierePermiso(Permisos.FacturaEmitir);

        presupuestos.MapPut("/{id:guid}", ActualizarPresupuestoAsync)
            .WithSummary("Cambia un presupuesto en borrador, su cabecera y sus líneas.")
            .RequierePermiso(Permisos.FacturaEmitir);

        presupuestos.MapDelete("/{id:guid}", async (Guid id, IContextoEmpresa c, DecidirPresupuesto caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : (await caso.EliminarAsync(e, id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Borra un presupuesto en borrador del que no ha salido nada. Si era una versión nueva, la anterior vuelve a valer.")
            .RequierePermiso(Permisos.FacturaEmitir);

        presupuestos.MapPut("/{id:guid}/seguimiento", (Guid id, SeguirPresupuestoCuerpo d, IContextoEmpresa c, DecidirPresupuesto caso, ObtenerPresupuesto obtener, CancellationToken ct) =>
                CambiarPresupuestoAsync(c, obtener, id, e => caso.SeguirAsync(e, id, d.Validez, d.NotasInternas, ct), ct))
            .WithSummary("Cambia hasta cuándo vale un presupuesto y sus notas internas, aunque el cliente ya lo tenga.")
            .RequierePermiso(Permisos.FacturaEmitir);

        presupuestos.MapPost("/{id:guid}/enviado", (Guid id, IContextoEmpresa c, DecidirPresupuesto caso, ObtenerPresupuesto obtener, CancellationToken ct) =>
                CambiarPresupuestoAsync(c, obtener, id, e => caso.MarcarEnviadoAsync(e, id, ct), ct))
            .WithSummary("Anota que el cliente ya tiene el presupuesto, sin mandárselo desde aquí.")
            .RequierePermiso(Permisos.FacturaEmitir);

        presupuestos.MapPost("/{id:guid}/borrador", (Guid id, IContextoEmpresa c, DecidirPresupuesto caso, ObtenerPresupuesto obtener, CancellationToken ct) =>
                CambiarPresupuestoAsync(c, obtener, id, e => caso.VolverABorradorAsync(e, id, ct), ct))
            .WithSummary("Un presupuesto enviado vuelve a ser un borrador que se puede cambiar.")
            .RequierePermiso(Permisos.FacturaEmitir);

        presupuestos.MapPost("/{id:guid}/reabrir", (Guid id, IContextoEmpresa c, DecidirPresupuesto caso, ObtenerPresupuesto obtener, CancellationToken ct) =>
                CambiarPresupuestoAsync(c, obtener, id, e => caso.VolverAAbrirAsync(e, id, ct), ct))
            .WithSummary("Un presupuesto rechazado vuelve a estar pendiente de que conteste el cliente, y lo que se dio por cerrado, de pedirse o entregarse.")
            .RequierePermiso(Permisos.FacturaEmitir);

        presupuestos.MapPost("/{id:guid}/cerrar", (Guid id, CerrarPresupuestoCuerpo d, IContextoEmpresa c, DecidirPresupuesto caso, ObtenerPresupuesto obtener, CancellationToken ct) =>
                CambiarPresupuestoAsync(c, obtener, id, e => caso.DarPorCerradoAsync(e, id, d.Lineas, d.Motivo, ct), ct))
            .WithSummary("El cliente ya no quiere lo que falta de un presupuesto del que ha pedido una parte: de esas líneas o, si no se dicen, de todas.")
            .RequierePermiso(Permisos.FacturaEmitir);

        presupuestos.MapPost("/{id:guid}/version", async (Guid id, IContextoEmpresa c, EdicionPresupuestos caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var r = await caso.NuevaVersionAsync(e, id, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/presupuestos/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Hace otra versión del presupuesto, en borrador y con el mismo número. La anterior queda sustituida.")
            .RequierePermiso(Permisos.FacturaEmitir);

        presupuestos.MapPost("/{id:guid}/aceptar", AceptarPresupuestoAsync)
            .WithSummary("Acepta el presupuesto y lo convierte en factura.")
            .RequierePermiso(Permisos.FacturaEmitir);

        presupuestos.MapPost("/{id:guid}/rechazar", RechazarPresupuestoAsync)
            .WithSummary("Anota que el cliente no quiere el presupuesto y, si se sabe, por qué.")
            .RequierePermiso(Permisos.FacturaEmitir);

        facturas.MapGet("/sugerencias/cliente/{clienteId:guid}", SugerenciasClienteAsync)
            .WithSummary("Artículos que este cliente suele comprar (aprendido del histórico), con su último precio.")
            .RequierePermiso(Permisos.FacturaLeer);

        return rutas;
    }

    private static async Task<IResult> SugerenciasClienteAsync(Guid clienteId, int? limite, IContextoEmpresa contexto, SugerirArticulosDeCliente caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, clienteId, limite ?? 8, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> RectificarAsync(Guid id, EmitirRectificativaComando comando, IContextoEmpresa contexto, EmitirRectificativa caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, comando, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? resultado.ACreado($"/facturas/{resultado.Valor.Id}") : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> AnularAsync(Guid id, AnularFacturaComando comando, IContextoEmpresa contexto, AnularFactura caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, comando, ct).ConfigureAwait(false);
        return resultado.AOk();
    }

    private static async Task<IResult> ListarPresupuestosAsync(IContextoEmpresa contexto, ListarPresupuestos caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ObtenerPresupuestoAsync(Guid id, IContextoEmpresa contexto, ObtenerPresupuesto caso, CancellationToken ct) =>
        contexto.EmpresaId is { } empresaId
            ? (await caso.EjecutarAsync(empresaId, id, ct).ConfigureAwait(false)).AOk()
            : ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    /// <summary>Hace el cambio y devuelve el presupuesto como se lee al abrirlo.</summary>
    private static async Task<IResult> CambiarPresupuestoAsync(IContextoEmpresa contexto, ObtenerPresupuesto obtener, Guid id, Func<Guid, Task<Resultado>> hacer, CancellationToken ct)
    {
        if (contexto.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        var r = await hacer(empresaId).ConfigureAwait(false);
        return r.EsFallo ? ResultadosHttp.AProblema(r.Error) : (await obtener.EjecutarAsync(empresaId, id, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> CrearPresupuestoAsync(DatosPresupuesto datos, IContextoEmpresa contexto, EdicionPresupuestos caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.CrearAsync(contexto.EmpresaId.Value, datos, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? resultado.ACreado($"/presupuestos/{resultado.Valor.Id}") : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> ActualizarPresupuestoAsync(Guid id, DatosPresupuesto datos, IContextoEmpresa contexto, EdicionPresupuestos caso, CancellationToken ct) =>
        contexto.EmpresaId is not { } empresaId ? SinEmpresa() : (await caso.ModificarAsync(empresaId, id, datos, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> AceptarPresupuestoAsync(Guid id, AceptarPresupuestoComando? cuerpo, IContextoEmpresa contexto, AceptarPresupuesto caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, cuerpo ?? new AceptarPresupuestoComando(), ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? resultado.ACreado($"/facturas/{resultado.Valor.Id}") : ResultadosHttp.AProblema(resultado.Error);
    }

    private static Task<IResult> RechazarPresupuestoAsync(Guid id, RechazarPresupuestoCuerpo? cuerpo, IContextoEmpresa contexto, DecidirPresupuesto caso, ObtenerPresupuesto obtener, CancellationToken ct) =>
        CambiarPresupuestoAsync(contexto, obtener, id, e => caso.RechazarAsync(e, id, cuerpo?.Motivo, ct), ct);

    private static async Task<IResult> EmitirTicketAsync(EmitirTicketComando comando, IContextoEmpresa contexto, EmitirTicket caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? resultado.ACreado($"/facturas/{resultado.Valor.Id}") : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> ListarRecurrentesAsync(IContextoEmpresa contexto, ListarFacturasRecurrentes caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ObtenerRecurrenteAsync(Guid id, ObtenerFacturaRecurrente caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> CrearRecurrenteAsync(DatosFacturaRecurrente datos, IContextoEmpresa contexto, CrearFacturaRecurrente caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, datos, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? resultado.ACreado($"/facturas-recurrentes/{resultado.Valor.Id}") : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> ActualizarRecurrenteAsync(Guid id, DatosFacturaRecurrente datos, ActualizarFacturaRecurrente caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(id, datos, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> CambiarEstadoRecurrenteAsync(Guid id, CambioEstadoRecurrente cuerpo, CambiarEstadoFacturaRecurrente caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(id, cuerpo.Activa, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> ProcesarRecurrentesAsync(IContextoEmpresa contexto, EmitirFacturasRecurrentesVencidas caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> EmitirAsync(EmitirFacturaComando comando, IContextoEmpresa contexto, System.Security.Claims.ClaimsPrincipal usuario,
        AlxorCore.Organizacion.Aplicacion.CasosDeUso.IConsultaVisibilidad visibilidad, NuevaFactura caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        // Si se elige explícitamente una actividad, el usuario debe tener acceso a ella (área Ventas).
        var acceso = await AccesoActividad.ValidarAsync(usuario, visibilidad, AlxorCore.Organizacion.Dominio.AreaVisibilidad.Ventas, comando.ActividadNegocioId, ct).ConfigureAwait(false);
        if (acceso is not null)
        {
            return ResultadosHttp.AProblema(acceso);
        }

        // El usuario que emite es el solicitante: si la factura supera el umbral, quedará pendiente de
        // aprobación (no se emite) y no podrá aprobársela él mismo (segregación de funciones).
        var solicitante = usuario.ObtenerUsuarioId() ?? Guid.Empty;
        var resultado = await caso.EmitirAsync(contexto.EmpresaId.Value, comando, solicitante, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? resultado.ACreado($"/facturas/{resultado.Valor.Id}") : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> PreverAsync(EmitirFacturaComando comando, IContextoEmpresa contexto, System.Security.Claims.ClaimsPrincipal usuario, NuevaFactura caso, CancellationToken ct) =>
        contexto.EmpresaId is { } empresa
            ? (await caso.PreverAsync(empresa, comando, usuario.ObtenerUsuarioId() ?? Guid.Empty, ct).ConfigureAwait(false)).AOk()
            : ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    private static async Task<IResult> EmpezarAsync(Guid clienteId, IContextoEmpresa contexto, NuevaFactura caso, CancellationToken ct) =>
        contexto.EmpresaId is { } empresa
            ? (await caso.EmpezarAsync(empresa, clienteId, ct).ConfigureAwait(false)).AOk()
            : ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    private static async Task<IResult> ListarAsync(IContextoEmpresa contexto, ListarFacturas caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> BuscarAsync(IContextoEmpresa contexto, BuscarFacturas caso,
        string? texto, string? estado, DateOnly? desde, DateOnly? hasta, decimal? importeMin, decimal? importeMax, Guid? clienteId,
        int? pagina, int? tamanoPagina, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var filtro = new FiltroFacturas(texto, estado, desde, hasta, importeMin, importeMax, clienteId);
        var paginacion = Paginacion.Normalizar(pagina, tamanoPagina);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, filtro, paginacion, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ObtenerAsync(Guid id, ObtenerFactura caso, CancellationToken ct) =>
        (await caso.EjecutarAsync(id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> VerifactuXmlAsync(
        Guid id, IContextoEmpresa contexto, IConsultaFacturas facturas,
        AlxorCore.Organizacion.Aplicacion.Puertos.IConsultaEmpresas empresas, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var factura = await facturas.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (factura is null)
        {
            return ResultadosHttp.AProblema(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."));
        }

        var emisor = await empresas.ObtenerAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false);
        if (emisor is null)
        {
            return ResultadosHttp.AProblema(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var xml = AlxorCore.Api.Comun.GeneradorXmlVerifactu.Generar(factura, emisor);
        return Results.Text(xml, "application/xml");
    }

    private static async Task<IResult> FacturaeXmlAsync(
        Guid id, IContextoEmpresa contexto, IConsultaFacturas facturas,
        AlxorCore.Organizacion.Aplicacion.Puertos.IConsultaEmpresas empresas,
        AlxorCore.Terceros.Aplicacion.IConsultaClientes clientes, AlxorCore.Organizacion.Aplicacion.Puertos.IConsultaFormasPago formasPago, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var factura = await facturas.ObtenerAsync(id, ct).ConfigureAwait(false);
        if (factura is null)
        {
            return ResultadosHttp.AProblema(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."));
        }

        // Facturae necesita un destinatario identificado; un ticket sin cliente no puede convertirse.
        if (string.IsNullOrWhiteSpace(factura.ClienteNif))
        {
            return ResultadosHttp.AProblema(factura.ClienteId is null
                ? Error.Validacion("facturae.sin_destinatario", "La factura electrónica exige un destinatario identificado (con NIF).")
                : Error.Validacion("facturae.sin_nif", $"{factura.NumeroCompleto} se hizo sin el NIF de {factura.ClienteNombre}, y la factura electrónica lo exige."));
        }

        var emisor = await empresas.ObtenerAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false);
        if (emisor is null)
        {
            return ResultadosHttp.AProblema(Error.NoEncontrado("empresa.no_encontrada", "La empresa no existe."));
        }

        var cliente = factura.ClienteId is null
            ? null
            : await clientes.ObtenerAsync(factura.ClienteId.Value, ct).ConfigureAwait(false);

        var forma = factura.FormaPagoId is { } formaId ? await formasPago.ObtenerAsync(formaId, ct).ConfigureAwait(false) : null;
        var xml = AlxorCore.Api.Comun.GeneradorXmlFacturae.Generar(factura, emisor, cliente, forma?.Medio);
        return Results.Text(xml, "application/xml");
    }
}

/// <summary>Cuerpo para activar/pausar una factura recurrente.</summary>
public sealed record CambioEstadoRecurrente(bool Activa);

/// <summary>Opciones al aceptar un presupuesto (serie y vencimiento de la factura resultante).</summary>
/// <param name="Motivo">Por qué no lo quiere.</param>
public sealed record RechazarPresupuestoCuerpo(string? Motivo = null);

/// <param name="Validez">Null = hasta el día que valía.</param>
/// <param name="NotasInternas">Como han de quedar.</param>
public sealed record SeguirPresupuestoCuerpo(DateOnly? Validez = null, string? NotasInternas = null);

/// <summary>Lo que el cliente ya no quiere de un presupuesto.</summary>
/// <param name="Lineas">Null = todo lo que falta.</param>
public sealed record CerrarPresupuestoCuerpo(IReadOnlyList<Guid>? Lineas = null, string? Motivo = null);
