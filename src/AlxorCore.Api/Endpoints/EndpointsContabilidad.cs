using AlxorCore.Api.Comun;
using AlxorCore.Contabilidad.Aplicacion;
using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Api.Endpoints;

/// <summary>Petición para cambiar el modo de contabilidad de la empresa.</summary>
public sealed record CambiarModoContabilidadPeticion(ModoContabilidad Modo);

/// <summary>Petición para activar/desactivar la contabilización automática.</summary>
public sealed record ContabilizacionAutomaticaPeticion(bool Automatica);
public sealed record ContabilizarAlbaranesPeticion(bool Contabilizar);

/// <summary>Petición para permitir/impedir asientos manuales descuadrados.</summary>
public sealed record PermitirDescuadresPeticion(bool Permitir);

/// <summary>Petición para personalizar las raíces contables de los tipos de tercero (null/vacío = PGC).</summary>
public sealed record RaicesTerceroPeticion(string? Clientes, string? Proveedores, string? Acreedores, string? Trabajadores);

/// <summary>Petición para cambiar la fecha de registro de un documento pendiente.</summary>
public sealed record CambiarFechaRegistroPeticion(DateOnly Fecha);

/// <summary>Cuenta de gasto o ingreso de un documento pendiente (vacía = la de las reglas de contabilización).</summary>
public sealed record CambiarCuentaPendientePeticion(string? Cuenta);

/// <summary>Petición para contabilizar varios documentos pendientes de una vez.</summary>
public sealed record ContabilizarPendientesPeticion(IReadOnlyList<Guid> Ids);

/// <summary>Petición para asignar/editar la subcuenta de un tercero.</summary>
public sealed record AsignarSubcuentaPeticion(TipoTerceroContable Tipo, Guid TerceroId, string Nombre, string? CuentaPreferida);

/// <summary>Petición para cambiar la longitud de las subcuentas de tercero.</summary>
public sealed record LongitudSubcuentaPeticion(int Longitud);

/// <summary>Petición para fijar/retirar la fecha de bloqueo contable (null reabre todos los periodos).</summary>
public sealed record EstablecerBloqueoPeticion(DateOnly? Fecha);

/// <summary>Petición para puntear (conciliar) apuntes del mayor, con referencia opcional común.</summary>
public sealed record PuntearPeticion(IReadOnlyList<Guid> ApunteIds, string? Referencia);

/// <summary>Petición para quitar el punteo de apuntes del mayor.</summary>
public sealed record DespuntearPeticion(IReadOnlyList<Guid> ApunteIds);

/// <summary>Una línea del presupuesto a guardar (cuenta de gestión e importe anual previsto).</summary>
public sealed record PresupuestoLineaPeticion(string CuentaCodigo, decimal Importe);

/// <summary>Petición para guardar el presupuesto de un ejercicio.</summary>
public sealed record GuardarPresupuestoPeticion(int Ejercicio, IReadOnlyList<PresupuestoLineaPeticion> Lineas);

/// <summary>Petición para regularizar existencias; en Ajustes, los importes finales puestos a mano.</summary>
public sealed record RegularizarExistenciasPeticion(DateOnly Fecha, IReadOnlyList<AjusteExistencias>? Ajustes = null);

/// <summary>Endpoints REST del módulo Contabilidad (partida doble).</summary>
public static class EndpointsContabilidad
{
    public static IEndpointRouteBuilder MapearContabilidad(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var grupo = rutas.MapGroup("/contabilidad").WithTags("Contabilidad");

        grupo.MapGet("/cuentas", ListarCuentasAsync)
            .WithSummary("Lista el plan de cuentas de la empresa.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/cuentas-gasto", (IContextoEmpresa contexto, ListarCuentasGasto caso, CancellationToken ct) => CuentasGastoAsync(contexto, caso, ct))
            .WithSummary("Cuentas para elegir la cuenta de gasto de un proveedor: las de los grupos 6 y 2 del plan y las del PGC que aún no están en él (se dan de alta al contabilizar).")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/cuentas-articulo", async (IContextoEmpresa contexto, ListarCuentasGasto caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId
                    ? Results.Ok(await caso.DeArticulosAsync(empresaId, ct).ConfigureAwait(false))
                    : ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero.")))
            .WithSummary("Cuentas para elegir las de un artículo o familia: las de los grupos 2, 3, 6 y 7 del plan y las del PGC que aún no están en él (se dan de alta al contabilizar).")
            .Produces<IReadOnlyList<CuentaGastoDto>>()
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/cuentas-suplido", async (IContextoEmpresa contexto, ListarCuentasGasto caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId
                    ? Results.Ok(await caso.DeSuplidosAsync(empresaId, ct).ConfigureAwait(false))
                    : ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero.")))
            .WithSummary("Cuentas para elegir en la que está apuntado un suplido: las de los grupos 4 y 5 del plan y las del plan básico que aún no están en él.")
            .Produces<IReadOnlyList<CuentaGastoDto>>()
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/diario", DiarioAsync)
            .WithSummary("Libro diario: asientos del ejercicio.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/mayor/{codigo}", MayorAsync)
            .WithSummary("Libro mayor de una cuenta.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/extracto/{codigo}", ExtractoAsync)
            .WithSummary("Extracto de una cuenta por rango de fechas (saldo anterior + movimientos).")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/balance", BalanceAsync)
            .WithSummary("Balance de sumas y saldos del ejercicio.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/verificacion", VerificacionAsync)
            .WithSummary("Verificación de integridad: cuadre global y huecos de numeración del ejercicio.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/presupuesto", PresupuestoAsync)
            .WithSummary("Presupuesto del ejercicio: importe previsto por cuenta de gestión.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapPut("/presupuesto", GuardarPresupuestoAsync)
            .WithSummary("Guarda el presupuesto del ejercicio (importe por cuenta; 0 elimina la cuenta).")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapGet("/presupuesto-vs-real", PresupuestoVsRealAsync)
            .WithSummary("Ejecución presupuestaria: previsto vs real y desviaciones del ejercicio.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/pyg", PyGAsync)
            .WithSummary("Cuenta de Pérdidas y Ganancias del ejercicio.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/balance-situacion", BalanceSituacionAsync)
            .WithSummary("Balance de situación clasificado por masas del ejercicio.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/cuentas-anuales", CuentasAnualesAsync)
            .WithSummary("Cuentas Anuales normalizadas (balance y PyG, PGC-Pymes).")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/flujos-efectivo", FlujosEfectivoAsync)
            .WithSummary("Estado de Flujos de Efectivo (EFE): explotación, inversión y financiación.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/cambios-patrimonio", CambiosPatrimonioAsync)
            .WithSummary("Estado de Cambios en el Patrimonio Neto (ECPN) del ejercicio.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/ratios", RatiosAsync)
            .WithSummary("Ratios financieros del ejercicio (liquidez, solvencia, endeudamiento, rentabilidad).")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/comparativa", ComparativaAsync)
            .WithSummary("Comparativa multi-ejercicio de las cifras clave (ingresos, gastos, resultado, activo, PN).")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/modelo-200", Modelo200Async)
            .WithSummary("Liquidación del Impuesto de Sociedades (modelo 200) desde la contabilidad.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapPost("/cierre", CierreAsync)
            .WithSummary("Cierra el ejercicio (regularización + cierre + apertura del siguiente).")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapGet("/existencias", (DateOnly? fecha, IContextoEmpresa contexto, RegularizarExistencias caso, IReloj reloj, CancellationToken ct) =>
                ConEmpresaAsync(contexto, async empresaId =>
                    Results.Ok(await caso.PreverAsync(empresaId, fecha ?? reloj.Hoy, ct).ConfigureAwait(false))))
            .WithSummary("Existencias a una fecha por cuenta (libros frente a valoración), con sus artículos y lo que impide regularizarlas. No contabiliza nada.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapPost("/existencias", (RegularizarExistenciasPeticion peticion, IContextoEmpresa contexto, RegularizarExistencias caso, CancellationToken ct) =>
                ConEmpresaAsync(contexto, async empresaId =>
                {
                    var r = await caso.ContabilizarAsync(empresaId, peticion.Fecha, peticion.Ajustes, ct).ConfigureAwait(false);
                    return r.EsCorrecto ? Results.Created($"/contabilidad/existencias/regularizaciones/{r.Valor.Regularizacion.Id}", r.Valor) : ResultadosHttp.AProblema(r.Error);
                }))
            .WithSummary("Regulariza las existencias a una fecha: asiento de variación con lo que había en libros y lo que vale el almacén (o el final puesto a mano en ajustes).")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapGet("/existencias/regularizaciones", (IContextoEmpresa contexto, RegularizarExistencias caso, CancellationToken ct) =>
                ConEmpresaAsync(contexto, async empresaId => Results.Ok(await caso.ListarAsync(empresaId, ct).ConfigureAwait(false))))
            .WithSummary("Regularizaciones de existencias, de la más reciente a la más antigua.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/existencias/regularizaciones/{id:guid}", (Guid id, IContextoEmpresa contexto, RegularizarExistencias caso, CancellationToken ct) =>
                ConEmpresaAsync(contexto, async empresaId => Responder(await caso.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false))))
            .WithSummary("Una regularización de existencias con sus cuentas y los artículos con los que se calculó.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapPost("/existencias/regularizaciones/{id:guid}/anular", (Guid id, IContextoEmpresa contexto, RegularizarExistencias caso, CancellationToken ct) =>
                ConEmpresaAsync(contexto, async empresaId => Responder(await caso.AnularAsync(empresaId, id, ct).ConfigureAwait(false))))
            .WithSummary("Anula la última regularización de existencias con su contrasiento, a su misma fecha.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPost("/asientos", CrearAsientoAsync)
            .WithSummary("Crea un asiento manual (debe la suma del debe = suma del haber).")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPost("/saldos-iniciales", SaldosInicialesAsync)
            .WithSummary("Carga el balance de apertura al implantar una empresa (un asiento de saldos iniciales por ejercicio).")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapGet("/modo", ModoAsync)
            .WithSummary("Modo de contabilidad de la empresa (Simple / Completo).")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapPut("/modo", CambiarModoAsync)
            .WithSummary("Cambia el modo de contabilidad de la empresa.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapGet("/config", ConfigAsync)
            .WithSummary("Configuración contable: modo y contabilización automática.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapPut("/contabilizacion-automatica", ContabilizacionAutomaticaAsync)
            .WithSummary("Activa o desactiva la contabilización automática (por defecto: diferida).")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPut("/contabilizar-albaranes", ContabilizarAlbaranesAsync)
            .WithSummary("Activa o desactiva la contabilización del albarán de venta (devengo anticipado vía 4309).")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPut("/contabilizar-tesoreria", ContabilizarTesoreriaAsync)
            .WithSummary("Activa o desactiva los asientos de cobros, pagos, traspasos y cierres de caja.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPut("/permitir-descuadres", PermitirDescuadresAsync)
            .WithSummary("Permite o impide guardar asientos manuales descuadrados (por defecto: no).")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPut("/raices-tercero", RaicesTerceroAsync)
            .WithSummary("Personaliza las raíces contables de cliente/proveedor/acreedor/trabajador (deben extender la raíz PGC).")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapGet("/bloqueo", BloqueoAsync)
            .WithSummary("Bloqueo de periodos: hasta qué fecha está cerrada la contabilidad.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapPut("/bloqueo", EstablecerBloqueoAsync)
            .WithSummary("Cierra o reabre periodos contables (fecha de bloqueo; null para reabrir del todo).")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPost("/puntear", PuntearAsync)
            .WithSummary("Puntea (concilia) apuntes del mayor, con una referencia opcional común.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPost("/despuntear", DespuntearAsync)
            .WithSummary("Quita el punteo de los apuntes indicados.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapGet("/pendientes", PendientesAsync)
            .WithSummary("Documentos pendientes de contabilizar (panel del contable).")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/pendientes/{id:guid}/propuesta", async (Guid id, IContextoEmpresa contexto, ProponerAsientoPendiente caso, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId
                    ? (await caso.EjecutarAsync(empresaId, id, ct).ConfigureAwait(false)).AOk()
                    : ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero.")))
            .WithSummary("El asiento que saldría al contabilizar ahora el documento, con el porqué de cada cuenta de ingreso o gasto. No guarda nada.")
            .Produces<PropuestaAsientoDto>()
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapPut("/pendientes/{id:guid}/fecha-registro", FechaRegistroAsync)
            .WithSummary("Cambia la fecha de registro de un documento pendiente (típico en recibidas).")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPut("/pendientes/{id:guid}/cuenta", CuentaPendienteAsync)
            .WithSummary("Cambia la cuenta de gasto o ingreso de un documento pendiente para toda su base (vacía = la de sus artículos o las reglas). Ha de existir en el plan o colgar de una cuenta suya.")
            .Produces<DocumentoPendienteDto>()
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPost("/pendientes/contabilizar", ContabilizarPendientesAsync)
            .WithSummary("Contabiliza los documentos pendientes indicados. Los que no se pueden contabilizar se quedan pendientes y se devuelven en «errores» con su motivo.")
            .Produces<ResultadoLoteContabilizacion>()
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapGet("/subcuenta-siguiente", SubcuentaSiguienteAsync)
            .WithSummary("Sugiere la siguiente subcuenta contable para un tipo de tercero (código siguiente).")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/subcuenta", SubcuentaTerceroAsync)
            .WithSummary("Subcuenta contable asignada a un tercero (o la raíz común en modo Simple).")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapGet("/subcuentas", SubcuentasAsync)
            .WithSummary("Subcuentas individuales asignadas a los terceros de un tipo (para los listados).")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapPut("/subcuenta", AsignarSubcuentaAsync)
            .WithSummary("Asigna o edita la subcuenta contable de un tercero (autonumerada o manual).")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPut("/longitud-subcuenta", LongitudSubcuentaAsync)
            .WithSummary("Cambia la longitud de las subcuentas de tercero de la empresa.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapGet("/reglas", ReglasAsync)
            .WithSummary("Reglas de contabilización (cuenta por familia / tipo de tercero / combinación).")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapPost("/reglas", CrearReglaAsync)
            .WithSummary("Crea una regla de contabilización.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPut("/reglas/{id:guid}", ActualizarReglaAsync)
            .WithSummary("Actualiza una regla de contabilización.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapDelete("/reglas/{id:guid}", EliminarReglaAsync)
            .WithSummary("Elimina una regla de contabilización.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        return rutas;
    }

    private static int Ejercicio(int? ejercicio, IReloj reloj) => ejercicio ?? reloj.Hoy.Year;

    private static async Task<IResult> CuentasGastoAsync(IContextoEmpresa contexto, ListarCuentasGasto caso, CancellationToken ct) =>
        contexto.EmpresaId is null
            ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
            : Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));

    private static async Task<IResult> ListarCuentasAsync(IContextoEmpresa contexto, ListarCuentas caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> DiarioAsync(int? ejercicio, IContextoEmpresa contexto, ListarDiario caso, IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, Ejercicio(ejercicio, reloj), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> MayorAsync(string codigo, int? ejercicio, IContextoEmpresa contexto, MayorCuenta caso, IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, Ejercicio(ejercicio, reloj), codigo, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> VerificacionAsync(int? ejercicio, IContextoEmpresa contexto, VerificarIntegridad caso, IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, Ejercicio(ejercicio, reloj), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> FlujosEfectivoAsync(int? ejercicio, IContextoEmpresa contexto, GenerarEstadoFlujos caso, IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, Ejercicio(ejercicio, reloj), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CambiosPatrimonioAsync(int? ejercicio, IContextoEmpresa contexto, GenerarEstadoCambiosPatrimonio caso, IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, Ejercicio(ejercicio, reloj), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> RatiosAsync(int? ejercicio, IContextoEmpresa contexto, CalcularRatiosFinancieros caso, IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, Ejercicio(ejercicio, reloj), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ComparativaAsync(int? ejercicio, int? anios, IContextoEmpresa contexto, CompararEjercicios caso, IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, Ejercicio(ejercicio, reloj), anios ?? 3, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> PresupuestoAsync(int? ejercicio, IContextoEmpresa contexto, ListarPresupuesto caso, IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, Ejercicio(ejercicio, reloj), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> GuardarPresupuestoAsync(GuardarPresupuestoPeticion peticion, IContextoEmpresa contexto, GuardarPresupuesto caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var lineas = (peticion.Lineas ?? Array.Empty<PresupuestoLineaPeticion>())
            .Select(l => new GuardarPresupuestoLinea(l.CuentaCodigo, l.Importe)).ToList();
        var comando = new GuardarPresupuestoComando(peticion.Ejercicio, lineas);
        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok(new { cuentas = r.Valor }) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> PresupuestoVsRealAsync(int? ejercicio, IContextoEmpresa contexto, InformePresupuestoVsReal caso, IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, Ejercicio(ejercicio, reloj), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ExtractoAsync(string codigo, int? ejercicio, DateOnly? desde, DateOnly? hasta,
        IContextoEmpresa contexto, ExtractoCuenta caso, IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, Ejercicio(ejercicio, reloj), codigo, desde, hasta, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> BalanceAsync(int? ejercicio, IContextoEmpresa contexto, BalanceSumasYSaldos caso, IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, Ejercicio(ejercicio, reloj), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> PyGAsync(int? ejercicio, IContextoEmpresa contexto, GenerarPerdidasGanancias caso, IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, Ejercicio(ejercicio, reloj), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> BalanceSituacionAsync(int? ejercicio, IContextoEmpresa contexto, GenerarBalanceSituacion caso, IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, Ejercicio(ejercicio, reloj), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CuentasAnualesAsync(int? ejercicio, IContextoEmpresa contexto, GenerarCuentasAnuales caso, IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, Ejercicio(ejercicio, reloj), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> Modelo200Async(int? ejercicio, decimal? tipo, decimal? ajustesAumentos, decimal? ajustesDisminuciones,
        decimal? deducciones, decimal? retenciones, IContextoEmpresa contexto, GenerarCuentasAnuales caso, IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.LiquidacionAsync(contexto.EmpresaId.Value, Ejercicio(ejercicio, reloj),
            tipo ?? 0.25m, ajustesAumentos ?? 0m, ajustesDisminuciones ?? 0m, deducciones ?? 0m, retenciones, ct).ConfigureAwait(false);
        return Results.Ok(resultado);
    }

    private static Task<IResult> ConEmpresaAsync(IContextoEmpresa contexto, Func<Guid, Task<IResult>> accion) => contexto.EmpresaId is { } empresaId
        ? accion(empresaId)
        : Task.FromResult(ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero.")));

    private static IResult Responder<T>(Resultado<T> resultado) => resultado.EsCorrecto ? Results.Ok(resultado.Valor) : ResultadosHttp.AProblema(resultado.Error);

    private static async Task<IResult> CierreAsync(int? ejercicio, IContextoEmpresa contexto, CerrarEjercicio caso, IReloj reloj, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, Ejercicio(ejercicio, reloj), ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? Results.Ok(resultado.Valor) : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> CrearAsientoAsync(CrearAsientoComando comando, IContextoEmpresa contexto, CrearAsiento caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? resultado.ACreado($"/contabilidad/diario?ejercicio={resultado.Valor.Ejercicio}") : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> SaldosInicialesAsync(SaldosInicialesComando comando, IContextoEmpresa contexto, RegistrarSaldosIniciales caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? resultado.ACreado($"/contabilidad/diario?ejercicio={resultado.Valor.Ejercicio}") : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> ModoAsync(IContextoEmpresa contexto, ObtenerModoContabilidad caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var modo = await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false);
        return Results.Ok(new { modo = modo.ToString() });
    }

    private static async Task<IResult> CambiarModoAsync(CambiarModoContabilidadPeticion peticion, IContextoEmpresa contexto, CambiarModoContabilidad caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var modo = await caso.EjecutarAsync(contexto.EmpresaId.Value, peticion.Modo, ct).ConfigureAwait(false);
        return Results.Ok(new { modo = modo.ToString() });
    }

    private static async Task<IResult> ConfigAsync(IContextoEmpresa contexto, ObtenerConfigContabilidad caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> BloqueoAsync(IContextoEmpresa contexto, ObtenerBloqueoContable caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> EstablecerBloqueoAsync(EstablecerBloqueoPeticion peticion, IContextoEmpresa contexto, EstablecerBloqueoContable caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, peticion.Fecha, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> PuntearAsync(PuntearPeticion peticion, IContextoEmpresa contexto, PuntearApuntes caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, peticion.ApunteIds ?? Array.Empty<Guid>(), puntear: true, peticion.Referencia, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> DespuntearAsync(DespuntearPeticion peticion, IContextoEmpresa contexto, PuntearApuntes caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, peticion.ApunteIds ?? Array.Empty<Guid>(), puntear: false, null, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> ContabilizacionAutomaticaAsync(ContabilizacionAutomaticaPeticion peticion, IContextoEmpresa contexto, CambiarContabilizacionAutomatica caso, ObtenerConfigContabilidad config, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        await caso.EjecutarAsync(contexto.EmpresaId.Value, peticion.Automatica, ct).ConfigureAwait(false);
        return Results.Ok(await config.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ContabilizarTesoreriaAsync(ContabilizarAlbaranesPeticion peticion, IContextoEmpresa contexto, CambiarContabilizarTesoreria caso, ObtenerConfigContabilidad config, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is not { } empresaId)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        await caso.EjecutarAsync(empresaId, peticion.Contabilizar, ct).ConfigureAwait(false);
        return Results.Ok(await config.EjecutarAsync(empresaId, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ContabilizarAlbaranesAsync(ContabilizarAlbaranesPeticion peticion, IContextoEmpresa contexto, CambiarContabilizarAlbaranes caso, ObtenerConfigContabilidad config, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        await caso.EjecutarAsync(contexto.EmpresaId.Value, peticion.Contabilizar, ct).ConfigureAwait(false);
        return Results.Ok(await config.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> PermitirDescuadresAsync(PermitirDescuadresPeticion peticion, IContextoEmpresa contexto, CambiarPermitirDescuadres caso, ObtenerConfigContabilidad config, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        await caso.EjecutarAsync(contexto.EmpresaId.Value, peticion.Permitir, ct).ConfigureAwait(false);
        return Results.Ok(await config.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> RaicesTerceroAsync(RaicesTerceroPeticion peticion, IContextoEmpresa contexto, CambiarRaicesTercero caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, new RaicesTerceroComando(peticion.Clientes, peticion.Proveedores, peticion.Acreedores, peticion.Trabajadores), ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> PendientesAsync(IContextoEmpresa contexto, ListarPendientesContabilizar caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> FechaRegistroAsync(Guid id, CambiarFechaRegistroPeticion peticion, IContextoEmpresa contexto, CambiarFechaRegistro caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(id, peticion.Fecha, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? Results.NoContent() : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> CuentaPendienteAsync(Guid id, CambiarCuentaPendientePeticion peticion, IContextoEmpresa contexto, CambiarCuentaResultadoPendiente caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        return contexto.EmpresaId is null
            ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
            : (await caso.EjecutarAsync(contexto.EmpresaId.Value, id, peticion.Cuenta, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> ContabilizarPendientesAsync(ContabilizarPendientesPeticion peticion, IContextoEmpresa contexto, ContabilizarPendientes caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        // Lote tolerante: 200 con lo contabilizado y, aparte, los que no se pudieron y por qué.
        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, peticion.Ids ?? Array.Empty<Guid>(), ct).ConfigureAwait(false);
        return Results.Ok(resultado);
    }

    private static async Task<IResult> SubcuentaSiguienteAsync(TipoTerceroContable tipo, IContextoEmpresa contexto, ObtenerSiguienteSubcuenta caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, tipo, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> SubcuentaTerceroAsync(TipoTerceroContable tipo, Guid terceroId, IContextoEmpresa contexto, ObtenerSubcuentaTercero caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, tipo, terceroId, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> SubcuentasAsync(TipoTerceroContable tipo, IContextoEmpresa contexto, ListarSubcuentasTercero caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, tipo, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> AsignarSubcuentaAsync(AsignarSubcuentaPeticion peticion, IContextoEmpresa contexto, AsignarSubcuentaTercero caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value,
            new AsignarSubcuentaComando(peticion.Tipo, peticion.TerceroId, peticion.Nombre, peticion.CuentaPreferida), ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? Results.Ok(resultado.Valor) : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> LongitudSubcuentaAsync(LongitudSubcuentaPeticion peticion, IContextoEmpresa contexto, CambiarLongitudSubcuenta caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var longitud = await caso.EjecutarAsync(contexto.EmpresaId.Value, peticion.Longitud, ct).ConfigureAwait(false);
        return Results.Ok(new { longitudSubcuenta = longitud });
    }

    private static async Task<IResult> ReglasAsync(IContextoEmpresa contexto, ListarReglasContabilizacion caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CrearReglaAsync(DatosReglaContabilizacion datos, IContextoEmpresa contexto, GuardarReglaContabilizacion caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, null, datos, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? resultado.ACreado("/contabilidad/reglas") : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> ActualizarReglaAsync(Guid id, DatosReglaContabilizacion datos, IContextoEmpresa contexto, GuardarReglaContabilizacion caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, datos, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? Results.Ok(resultado.Valor) : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> EliminarReglaAsync(Guid id, IContextoEmpresa contexto, EliminarReglaContabilizacion caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false);
        return resultado.EsCorrecto ? Results.NoContent() : ResultadosHttp.AProblema(resultado.Error);
    }
}
