using AlxorCore.Api.Comun;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using Microsoft.AspNetCore.Http.Json;
using Microsoft.Extensions.Options;
using System.Text.Json;

namespace AlxorCore.Api.Endpoints;

/// <summary>Petición para conciliar un extracto bancario en formato Norma 43.</summary>
public sealed record ConciliarPeticion(string Contenido);

/// <summary>Petición para fijar el saldo actual de una cuenta bancaria.</summary>
public sealed record SaldoCuentaPeticion(decimal Saldo);

/// <summary>Endpoints REST del módulo Tesorería (cobros y pagos).</summary>
public static class EndpointsTesoreria
{
    public static IEndpointRouteBuilder MapearTesoreria(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        rutas.MapPost("/cobros", CobrarAsync)
            .WithTags("Tesorería").WithSummary("Registra un cobro contra una factura.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapPost("/pagos", PagarAsync)
            .WithTags("Tesorería").WithSummary("Registra un pago contra un gasto.")
            .RequierePermiso(Permisos.PagoRegistrar);

        rutas.MapDelete("/tesoreria/movimientos/{id:guid}", DeshacerMovimientoAsync)
            .WithTags("Tesorería").WithSummary("Deshace un cobro o un pago (el documento vuelve a quedar pendiente por ese importe).")
            .RequiereAlgunPermiso(Permisos.CobroRegistrar, Permisos.PagoRegistrar);

        rutas.MapGet("/cartera-inicial", ListarCarteraAsync)
            .WithTags("Tesorería").WithSummary("Cartera inicial: cobros/pagos pendientes cargados al implantar.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapPost("/cartera-inicial", CrearPartidaCarteraAsync)
            .WithTags("Tesorería").WithSummary("Da de alta una partida de cartera inicial (cobro de cliente o pago a proveedor).")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapPost("/cartera-inicial/{id:guid}/movimiento", MovimientoCarteraAsync)
            .WithTags("Tesorería").WithSummary("Registra un cobro o pago contra una partida de cartera inicial.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapDelete("/cartera-inicial/{id:guid}", EliminarPartidaCarteraAsync)
            .WithTags("Tesorería").WithSummary("Elimina una partida de cartera inicial sin movimientos.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapGet("/financiacion", ListarFinanciacionAsync)
            .WithTags("Tesorería").WithSummary("Lista los préstamos y leasing de la empresa.")
            .RequierePermiso(Permisos.PagoRegistrar);

        rutas.MapPost("/financiacion", CrearFinanciacionAsync)
            .WithTags("Tesorería").WithSummary("Da de alta un préstamo o leasing.")
            .RequierePermiso(Permisos.PagoRegistrar);

        rutas.MapGet("/financiacion/cuotas-pendientes", CuotasPendientesAsync)
            .WithTags("Tesorería").WithSummary("Cuotas futuras pendientes de préstamos/leasing (para la previsión).")
            .RequierePermiso(Permisos.PagoRegistrar);

        rutas.MapGet("/financiacion/{id:guid}/cuadro", CuadroAmortizacionAsync)
            .WithTags("Tesorería").WithSummary("Cuadro de amortización de una financiación.")
            .RequierePermiso(Permisos.PagoRegistrar);

        rutas.MapPost("/financiacion/{id:guid}/cuota", RegistrarCuotaAsync)
            .WithTags("Tesorería").WithSummary("Marca como pagada la siguiente cuota (o deshace la última).")
            .RequierePermiso(Permisos.PagoRegistrar);

        rutas.MapPost("/financiacion/{id:guid}/cancelar", CancelarFinanciacionAsync)
            .WithTags("Tesorería").WithSummary("Cancela una financiación.")
            .RequierePermiso(Permisos.PagoRegistrar);

        rutas.MapGet("/tesoreria/cuentas-bancarias", ListarCuentasAsync)
            .WithTags("Tesorería").WithSummary("Lista las cuentas bancarias de la empresa.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        rutas.MapGet("/tesoreria/cuentas-bancarias/opciones", OpcionesCuentasAsync)
            .WithTags("Tesorería").WithSummary("Cuentas bancarias de la empresa para elegir una (sin saldos): banco propio de un tercero, cuenta de abono de una remesa.")
            .RequireAuthorization();

        rutas.MapGet("/tesoreria/cuentas-bancarias/{id:guid}", ObtenerCuentaAsync)
            .WithTags("Tesorería").WithSummary("Una cuenta bancaria con el saldo de su cuenta contable.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        rutas.MapPost("/tesoreria/cuentas-bancarias", CrearCuentaAsync)
            .WithTags("Tesorería").WithSummary("Da de alta una cuenta bancaria.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        rutas.MapPut("/tesoreria/cuentas-bancarias/{id:guid}", ActualizarCuentaAsync)
            .WithTags("Tesorería").WithSummary("Edita una cuenta bancaria.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        rutas.MapPost("/tesoreria/cuentas-bancarias/{id:guid}/baja", (Guid id, IContextoEmpresa contexto, GestionCuentasBancarias caso, CancellationToken ct) => ActivarCuentaAsync(id, false, contexto, caso, ct))
            .WithTags("Tesorería").WithSummary("Da de baja una cuenta bancaria: deja de ofrecerse y conserva su histórico.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        rutas.MapPost("/tesoreria/cuentas-bancarias/{id:guid}/reactivar", (Guid id, IContextoEmpresa contexto, GestionCuentasBancarias caso, CancellationToken ct) => ActivarCuentaAsync(id, true, contexto, caso, ct))
            .WithTags("Tesorería").WithSummary("Reactiva una cuenta bancaria dada de baja.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        rutas.MapPost("/tesoreria/cuentas-bancarias/{id:guid}/predeterminada", PredeterminadaCuentaAsync)
            .WithTags("Tesorería").WithSummary("Marca una cuenta como predeterminada.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        rutas.MapPut("/tesoreria/cuentas-bancarias/{id:guid}/saldo", SaldoCuentaAsync)
            .WithTags("Tesorería").WithSummary("Fija el saldo actual de una cuenta bancaria.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        rutas.MapGet("/tesoreria/posicion", PosicionAsync)
            .WithTags("Tesorería").WithSummary("Posición de tesorería consolidada (saldo por banco y total).")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapDelete("/tesoreria/cuentas-bancarias/{id:guid}", EliminarCuentaAsync)
            .WithTags("Tesorería").WithSummary("Elimina una cuenta bancaria.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        rutas.MapGet("/facturas/{id:guid}/saldo", SaldoFacturaAsync)
            .WithTags("Tesorería").WithSummary("Saldo de una factura.")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapGet("/facturas/{id:guid}/cobro", async (Guid id, IContextoEmpresa contexto, ConsultarSaldo caso, CancellationToken ct) =>
                contexto.EmpresaId is not { } empresaId
                    ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await caso.CobroDeFacturaAsync(empresaId, id, ct).ConfigureAwait(false)).AOk())
            .WithTags("Tesorería").WithSummary("Cómo va el cobro de una factura: lo que falta de cada vencimiento, en qué remesa va y los cobros hechos.")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapPost("/facturas/{id:guid}/devolver", async (Guid id, DevolverSaldoComando comando, IContextoEmpresa contexto, SaldosAFavor caso, CancellationToken ct) =>
                contexto.EmpresaId is not { } empresaId ? SinEmpresaRemesa() : (await caso.DevolverAsync(empresaId, id, comando, ct).ConfigureAwait(false)).ASinContenido())
            .WithTags("Tesorería").WithSummary("Apunta el dinero que se le devuelve al cliente de una factura en la que tiene saldo a favor.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapGet("/facturas/{id:guid}/compensables", async (Guid id, IContextoEmpresa contexto, SaldosAFavor caso, CancellationToken ct) =>
                contexto.EmpresaId is not { } empresaId ? SinEmpresaRemesa() : (await caso.CompensablesAsync(empresaId, id, ct).ConfigureAwait(false)).AOk())
            .WithTags("Tesorería").WithSummary("Las facturas del cliente con las que se puede compensar una: si tiene saldo a favor, las que le falta por pagar, y al revés.")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapPost("/facturas/{id:guid}/compensar", async (Guid id, CompensarFacturaComando comando, IContextoEmpresa contexto, SaldosAFavor caso, CancellationToken ct) =>
                contexto.EmpresaId is not { } empresaId ? SinEmpresaRemesa() : (await caso.CompensarAsync(empresaId, id, comando, ct).ConfigureAwait(false)).ASinContenido())
            .WithTags("Tesorería").WithSummary("Descuenta de unas facturas el saldo a favor que el cliente tiene en otra. No mueve dinero.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapGet("/gastos/{id:guid}/saldo", SaldoGastoAsync)
            .WithTags("Tesorería").WithSummary("Saldo de un gasto.")
            .RequierePermiso(Permisos.GastoLeer);

        rutas.MapPost("/tesoreria/conciliacion", ConciliarAsync)
            .WithTags("Tesorería").WithSummary("Lee un extracto bancario (Norma 43) y propone casaciones con facturas y gastos pendientes.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapPost("/tesoreria/remesa", RemesaAsync)
            .WithTags("Tesorería").WithSummary("Genera y guarda una remesa de adeudos SEPA (pain.008 / Norma 19): un adeudo por vencimiento, sin repetir los que ya van en otra remesa.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapGet("/tesoreria/remesas", ListarRemesasAsync)
            .WithTags("Tesorería").WithSummary("Remesas de adeudos generadas, de la más reciente a la más antigua.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapGet("/tesoreria/remesas/vencimientos", VencimientosRemesablesAsync)
            .WithTags("Tesorería").WithSummary("Vencimientos de cobro pendientes para remesar (?hasta=, ?formato=SepaXml|Cuaderno19, ?cuenta= banco propio de abono): si se pueden domiciliar y si ya van en una remesa.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapGet("/tesoreria/remesas/{id:guid}", ObtenerRemesaAsync)
            .WithTags("Tesorería").WithSummary("Detalle de una remesa de adeudos con sus adeudos.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapGet("/tesoreria/remesas/{id:guid}/fichero", FicheroRemesaAsync)
            .WithTags("Tesorería").WithSummary("El fichero de la remesa tal como se generó, para volver a descargarlo.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapPost("/tesoreria/remesas/{id:guid}/cobrar", CobrarRemesaAsync)
            .WithTags("Tesorería").WithSummary("Marca la remesa como cobrada y registra el cobro de cada adeudo vivo.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapPost("/tesoreria/remesas/{id:guid}/anular", AnularRemesaAsync)
            .WithTags("Tesorería").WithSummary("Anula una remesa aún no cobrada: sus vencimientos vuelven a poder remesarse.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapPost("/tesoreria/remesas/{id:guid}/lineas/{lineaId:guid}/devolver", DevolverAdeudoAsync)
            .WithTags("Tesorería").WithSummary("Devuelve un adeudo (rechazado o devuelto por el banco): deshace su cobro si lo tenía y libera el vencimiento.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapGet("/tesoreria/pagos/pendientes", GastosPagablesAsync)
            .WithTags("Tesorería").WithSummary("Gastos pendientes de pago para remesar (?cuenta= banco propio de cargo, ?hasta= primer vencimiento): a qué cuenta se le paga a cada proveedor y si puede ir en la remesa.")
            .RequierePermiso(Permisos.PagoRegistrar);

        rutas.MapPost("/tesoreria/transferencias", TransferenciasAsync)
            .WithTags("Tesorería").WithSummary("Genera una remesa de transferencias SEPA (pain.001 / Cuaderno 34) para pagar los gastos indicados.")
            .RequierePermiso(Permisos.PagoRegistrar);

        rutas.MapPost("/tesoreria/cuaderno19", Cuaderno19Async)
            .WithTags("Tesorería").WithSummary("Genera y guarda una remesa en Cuaderno 19 clásico (CSB, texto): un adeudo por vencimiento, sin repetir los que ya van en otra remesa.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapPost("/tesoreria/confirming", ConfirmingAsync)
            .WithTags("Tesorería").WithSummary("Genera un fichero de confirming (Cuaderno 68) para pagar los gastos indicados.")
            .RequierePermiso(Permisos.PagoRegistrar);

        rutas.MapGet("/tesoreria/diferencias-cambio", async (DateOnly? desde, DateOnly? hasta, IContextoEmpresa contexto, ListarDiferenciasCambio caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId
                    ? Results.Ok(await caso.EjecutarAsync(empresaId, desde, hasta, ct).ConfigureAwait(false))
                    : ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero.")))
            .WithTags("Tesorería").WithSummary("Diferencias de cambio de los cobros de facturas en otra moneda.")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapGet("/tesoreria/previsiones", ListarPrevisionesAsync)
            .WithTags("Tesorería").WithSummary("Lista los ingresos y gastos previstos (previsión de tesorería).")
            .RequierePermiso(Permisos.FacturaLeer);

        rutas.MapPost("/tesoreria/previsiones", CrearPrevisionAsync)
            .WithTags("Tesorería").WithSummary("Añade un ingreso o gasto previsto.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapDelete("/tesoreria/previsiones/{id:guid}", EliminarPrevisionAsync)
            .WithTags("Tesorería").WithSummary("Elimina una previsión.")
            .RequierePermiso(Permisos.CobroRegistrar);

        rutas.MapGet("/tesoreria/proyeccion", ProyeccionAsync)
            .WithTags("Tesorería").WithSummary("Flujo de caja proyectado semana a semana (saldo previsto).")
            .RequierePermiso(Permisos.FacturaLeer);

        return rutas;
    }

    private static async Task<IResult> ProyeccionAsync(decimal? saldoInicial, int? semanas, int? periodos, int? retrasoCobros, decimal? tasaImpago, GranularidadTesoreria? granularidad, IContextoEmpresa contexto, ProyectarTesoreria caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var granul = granularidad ?? GranularidadTesoreria.Semanal;
        // `periodos` es el nombre genérico; se acepta `semanas` por compatibilidad. Por defecto 12
        // semanas o 12 meses según la granularidad.
        var cuantos = periodos ?? semanas ?? 12;
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, saldoInicial, cuantos, retrasoCobros ?? 0, tasaImpago ?? 0m, granul, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> RemesaAsync(GenerarRemesaComando comando, IContextoEmpresa contexto, GenerarRemesaSepa caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return resultado.AOk();
    }

    private static async Task<IResult> TransferenciasAsync(GenerarPagosComando comando, IContextoEmpresa contexto, GenerarTransferenciasSepa caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return resultado.AOk();
    }

    private static async Task<IResult> GastosPagablesAsync(Guid? cuenta, DateOnly? hasta, IContextoEmpresa contexto, CarteraPagable caso, CancellationToken ct) =>
        contexto.EmpresaId is null
            ? SinEmpresaRemesa()
            : (await caso.ListarAsync(contexto.EmpresaId.Value, cuenta, hasta, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> ListarRemesasAsync(IContextoEmpresa contexto, GestionRemesas caso, CancellationToken ct) =>
        contexto.EmpresaId is null ? SinEmpresaRemesa() : Results.Ok(await caso.ListarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));

    private static async Task<IResult> VencimientosRemesablesAsync(DateOnly? hasta, FormatoRemesa? formato, Guid? cuenta, IContextoEmpresa contexto, CarteraRemesable caso, CancellationToken ct) =>
        contexto.EmpresaId is null
            ? SinEmpresaRemesa()
            : Results.Ok(await caso.ListarAsync(contexto.EmpresaId.Value, hasta, formato ?? FormatoRemesa.SepaXml, cuenta, ct).ConfigureAwait(false));

    private static async Task<IResult> ObtenerRemesaAsync(Guid id, IContextoEmpresa contexto, GestionRemesas caso, CancellationToken ct) =>
        contexto.EmpresaId is null ? SinEmpresaRemesa() : (await caso.ObtenerAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> FicheroRemesaAsync(Guid id, IContextoEmpresa contexto, GestionRemesas caso, CancellationToken ct) =>
        contexto.EmpresaId is null ? SinEmpresaRemesa() : (await caso.FicheroAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> CobrarRemesaAsync(Guid id, CobrarRemesaComando? comando, IContextoEmpresa contexto, GestionRemesas caso, CancellationToken ct) =>
        contexto.EmpresaId is null
            ? SinEmpresaRemesa()
            : (await caso.CobrarAsync(contexto.EmpresaId.Value, id, comando ?? new CobrarRemesaComando(), ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> AnularRemesaAsync(Guid id, MotivoRemesaComando? comando, IContextoEmpresa contexto, GestionRemesas caso, CancellationToken ct) =>
        contexto.EmpresaId is null
            ? SinEmpresaRemesa()
            : (await caso.AnularAsync(contexto.EmpresaId.Value, id, comando ?? new MotivoRemesaComando(), ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> DevolverAdeudoAsync(Guid id, Guid lineaId, MotivoRemesaComando? comando, IContextoEmpresa contexto, GestionRemesas caso, CancellationToken ct) =>
        contexto.EmpresaId is null
            ? SinEmpresaRemesa()
            : (await caso.DevolverAsync(contexto.EmpresaId.Value, id, lineaId, comando ?? new MotivoRemesaComando(), ct).ConfigureAwait(false)).AOk();

    private static IResult SinEmpresaRemesa() =>
        ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

    private static async Task<IResult> Cuaderno19Async(GenerarRemesaComando comando, IContextoEmpresa contexto, GenerarCuaderno19 caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return resultado.AOk();
    }

    private static async Task<IResult> ConfirmingAsync(GenerarPagosComando comando, IContextoEmpresa contexto, GenerarConfirming caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return resultado.AOk();
    }

    private static async Task<IResult> ConciliarAsync(ConciliarPeticion peticion, IContextoEmpresa contexto, ConciliarExtracto caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, peticion.Contenido, ct).ConfigureAwait(false);
        return resultado.AOk();
    }

    private static async Task<IResult> CobrarAsync(RegistrarCobroComando comando, IContextoEmpresa contexto, RegistrarCobro caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> PagarAsync(RegistrarPagoComando comando, IContextoEmpresa contexto, RegistrarPago caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> ListarCarteraAsync(string? sentido, bool? soloVivas, IContextoEmpresa contexto, ListarCarteraInicial caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, sentido, soloVivas ?? false, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CrearPartidaCarteraAsync(DatosPartidaCartera datos, IContextoEmpresa contexto, CrearPartidaCartera caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, datos, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado("/cartera-inicial") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> MovimientoCarteraAsync(Guid id, MovimientoCarteraComando comando, IContextoEmpresa contexto, RegistrarMovimientoCartera caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, id, comando, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> EliminarPartidaCarteraAsync(Guid id, IContextoEmpresa contexto, EliminarPartidaCartera caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false)).ASinContenido();
    }

    public sealed record PeticionCuota(bool Deshacer = false);

    private static async Task<IResult> ListarFinanciacionAsync(IContextoEmpresa contexto, ListarFinanciaciones caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CrearFinanciacionAsync(DatosFinanciacion datos, IContextoEmpresa contexto, CrearFinanciacion caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, datos, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado("/financiacion") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> CuotasPendientesAsync(DateOnly? hasta, IContextoEmpresa contexto, ListarCuotasPendientes caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, hasta, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CuadroAmortizacionAsync(Guid id, IContextoEmpresa contexto, ObtenerCuadroAmortizacion caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> RegistrarCuotaAsync(Guid id, PeticionCuota p, IContextoEmpresa contexto, RegistrarCuota caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, id, p?.Deshacer ?? false, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> CancelarFinanciacionAsync(Guid id, IContextoEmpresa contexto, CancelarFinanciacion caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return (await caso.EjecutarAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false)).ASinContenido();
    }

    private static async Task<IResult> OpcionesCuentasAsync(IContextoEmpresa contexto, GestionCuentasBancarias caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return Results.Ok((await caso.ListarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false)).Select(CuentaBancariaOpcionDto.Desde).ToList());
    }

    private static async Task<IResult> ListarCuentasAsync(IContextoEmpresa contexto, GestionCuentasBancarias caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return Results.Ok(await caso.ListarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ObtenerCuentaAsync(Guid id, IContextoEmpresa contexto, GestionCuentasBancarias caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return (await caso.ObtenerAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> CrearCuentaAsync(DatosCuentaBancaria datos, IContextoEmpresa contexto, GestionCuentasBancarias caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var r = await caso.CrearAsync(contexto.EmpresaId.Value, datos, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado("/tesoreria/cuentas-bancarias") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ActualizarCuentaAsync(Guid id, JsonElement cuerpo, IContextoEmpresa contexto, GestionCuentasBancarias caso, IOptions<JsonOptions> json, CancellationToken ct)
    {
        if (contexto.EmpresaId is not { } empresaId) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var datos = await ActualizacionParcial.FusionarAsync<CuentaBancariaDto, DatosCuentaBancaria>(caso.ObtenerAsync(empresaId, id, ct), cuerpo, json.Value.SerializerOptions).ConfigureAwait(false);
        return datos.EsFallo ? ResultadosHttp.AProblema(datos.Error) : (await caso.ActualizarAsync(empresaId, id, datos.Valor, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> ActivarCuentaAsync(Guid id, bool activa, IContextoEmpresa contexto, GestionCuentasBancarias caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is not { } empresaId) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var hecho = await caso.ActivarAsync(empresaId, id, activa, ct).ConfigureAwait(false);
        return hecho.EsFallo ? ResultadosHttp.AProblema(hecho.Error) : (await caso.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> PredeterminadaCuentaAsync(Guid id, IContextoEmpresa contexto, GestionCuentasBancarias caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return (await caso.MarcarPredeterminadaAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false)).ASinContenido();
    }

    private static async Task<IResult> EliminarCuentaAsync(Guid id, IContextoEmpresa contexto, GestionCuentasBancarias caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return (await caso.EliminarAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false)).ASinContenido();
    }

    private static async Task<IResult> SaldoCuentaAsync(Guid id, SaldoCuentaPeticion peticion, IContextoEmpresa contexto, GestionCuentasBancarias caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return (await caso.ActualizarSaldoAsync(contexto.EmpresaId.Value, id, peticion.Saldo, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> PosicionAsync(IContextoEmpresa contexto, GestionCuentasBancarias caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return Results.Ok(await caso.PosicionAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ListarPrevisionesAsync(IContextoEmpresa contexto, ListarPrevisiones caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CrearPrevisionAsync(CrearPrevisionComando comando, IContextoEmpresa contexto, CrearPrevision caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return r.EsCorrecto ? r.ACreado("/tesoreria/previsiones") : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> DeshacerMovimientoAsync(Guid id, IContextoEmpresa contexto, DeshacerMovimiento caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.NoContent() : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> EliminarPrevisionAsync(Guid id, EliminarPrevision caso, CancellationToken ct)
    {
        var r = await caso.EjecutarAsync(id, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.NoContent() : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> SaldoFacturaAsync(Guid id, ConsultarSaldo caso, CancellationToken ct) =>
        (await caso.DeFacturaAsync(id, ct).ConfigureAwait(false)).AOk();

    private static async Task<IResult> SaldoGastoAsync(Guid id, ConsultarSaldo caso, CancellationToken ct) =>
        (await caso.DeGastoAsync(id, ct).ConfigureAwait(false)).AOk();
}
