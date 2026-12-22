using AlxorCore.Analitica.Aplicacion;
using AlxorCore.Api.Comun;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Api.Endpoints;

/// <summary>
/// Endpoints de <b>analítica</b>: centros de coste (dimensión para imputar gastos e ingresos) y, más
/// adelante, los informes por centro. Los centros son maestros de la empresa; gestionarlos exige
/// permiso de ajustes.
/// </summary>
public static class EndpointsAnalitica
{
    /// <summary>Cuerpo para crear o editar un centro de coste.</summary>
    public sealed record PeticionCentro(string Codigo, string Nombre, bool Activo = true);

    public static IEndpointRouteBuilder MapearAnalitica(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var grupo = rutas.MapGroup("/centros-coste").WithTags("Analítica");

        grupo.MapGet("", async (bool? soloActivos, IContextoEmpresa ctx, ListarCentrosCoste caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                return Results.Ok(await caso.EjecutarAsync(ctx.EmpresaId.Value, soloActivos ?? false, ct).ConfigureAwait(false));
            })
            .WithSummary("Lista los centros de coste de la empresa.")
            .RequierePermiso(Permisos.ContabilidadLeer);

        grupo.MapPost("", async (PeticionCentro p, IContextoEmpresa ctx, CrearCentroCoste caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                var r = await caso.EjecutarAsync(ctx.EmpresaId.Value, new DatosCentroCoste(p.Codigo, p.Nombre, p.Activo), ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado("/centros-coste") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Crea un centro de coste.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        grupo.MapPut("/{id:guid}", async (Guid id, PeticionCentro p, IContextoEmpresa ctx, ActualizarCentroCoste caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                var r = await caso.EjecutarAsync(ctx.EmpresaId.Value, id, new DatosCentroCoste(p.Codigo, p.Nombre, p.Activo), ct).ConfigureAwait(false);
                return r.AOk();
            })
            .WithSummary("Edita un centro de coste.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        rutas.MapGet("/analitica/resultado-por-centro", ResultadoPorCentroAsync)
            .WithTags("Analítica")
            .WithSummary("Resultado (ingresos − gastos, base imponible) por centro de coste en un periodo.")
            .RequierePermiso(Permisos.InformeLeer);

        var presup = rutas.MapGroup("/analitica/presupuestos-centro").WithTags("Analítica");

        presup.MapGet("", async (int? ejercicio, IContextoEmpresa ctx, IReloj reloj, ListarPresupuestosCentro caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null) { return SinEmpresa(); }
                return Results.Ok(await caso.EjecutarAsync(ctx.EmpresaId.Value, ejercicio ?? reloj.Hoy.Year, ct).ConfigureAwait(false));
            })
            .WithSummary("Lista los presupuestos por centro de coste de un ejercicio.")
            .RequierePermiso(Permisos.InformeLeer);

        presup.MapPut("", async (PeticionPresupuesto p, IContextoEmpresa ctx, GuardarPresupuestoCentro caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null) { return SinEmpresa(); }
                var r = await caso.EjecutarAsync(ctx.EmpresaId.Value, new DatosPresupuestoCentro(p.CentroCosteId, p.Ejercicio, p.Mes, p.Importe), ct).ConfigureAwait(false);
                return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Fija (o borra, con importe 0) el presupuesto de un centro para un mes.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        presup.MapDelete("/{id:guid}", async (Guid id, IContextoEmpresa ctx, EliminarPresupuestoCentro caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null) { return SinEmpresa(); }
                var r = await caso.EjecutarAsync(ctx.EmpresaId.Value, id, ct).ConfigureAwait(false);
                return r.ASinContenido();
            })
            .WithSummary("Elimina un presupuesto de centro.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        rutas.MapGet("/analitica/presupuesto-vs-real", PresupuestoVsRealAsync)
            .WithTags("Analítica")
            .WithSummary("Presupuesto anual vs gasto real por centro de coste, con desviación (€ y %).")
            .RequierePermiso(Permisos.InformeLeer);

        var objetivos = rutas.MapGroup("/analitica/objetivos").WithTags("Analítica");

        objetivos.MapGet("", async (int? ejercicio, IContextoEmpresa ctx, IReloj reloj, ListarObjetivosVenta caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null) { return SinEmpresa(); }
                return Results.Ok(await caso.EjecutarAsync(ctx.EmpresaId.Value, ejercicio ?? reloj.Hoy.Year, ct).ConfigureAwait(false));
            })
            .WithSummary("Lista los objetivos de venta de un ejercicio.")
            .RequierePermiso(Permisos.InformeLeer);

        objetivos.MapPut("", async (PeticionObjetivo p, IContextoEmpresa ctx, GuardarObjetivoVenta caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null) { return SinEmpresa(); }
                var r = await caso.EjecutarAsync(ctx.EmpresaId.Value, new DatosObjetivoVenta(p.Ejercicio, p.Mes, p.ComercialId, p.Importe), ct).ConfigureAwait(false);
                return r.EsCorrecto ? Results.Ok(r.Valor) : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Fija (o borra, con importe 0) el objetivo de venta de un mes/comercial.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        objetivos.MapDelete("/{id:guid}", async (Guid id, IContextoEmpresa ctx, EliminarObjetivoVenta caso, CancellationToken ct) =>
            {
                if (ctx.EmpresaId is null) { return SinEmpresa(); }
                var r = await caso.EjecutarAsync(ctx.EmpresaId.Value, id, ct).ConfigureAwait(false);
                return r.ASinContenido();
            })
            .WithSummary("Elimina un objetivo de venta.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        rutas.MapGet("/analitica/cumplimiento-ventas", CumplimientoVentasAsync)
            .WithTags("Analítica")
            .WithSummary("Cumplimiento de ventas: objetivo frente a venta real por mes del ejercicio.")
            .RequierePermiso(Permisos.InformeLeer);

        return rutas;
    }

    /// <summary>Cuerpo para fijar un objetivo de venta (importe 0 lo elimina).</summary>
    public sealed record PeticionObjetivo(int Ejercicio, int Mes, Guid? ComercialId, decimal Importe);

    /// <summary>Cumplimiento de un mes: objetivo, venta real, desviación y % de cumplimiento.</summary>
    public sealed record FilaCumplimientoDto(int Mes, decimal Objetivo, decimal Real, decimal Desviacion, decimal? Cumplimiento);

    /// <summary>Informe de cumplimiento de ventas de un ejercicio (opcionalmente de un comercial).</summary>
    public sealed record CumplimientoVentasDto(
        int Ejercicio, Guid? ComercialId, decimal TotalObjetivo, decimal TotalReal,
        decimal Desviacion, decimal? Cumplimiento, IReadOnlyList<FilaCumplimientoDto> Meses);

    private static async Task<IResult> CumplimientoVentasAsync(
        int? ejercicio, Guid? comercialId, IContextoEmpresa ctx, IReloj reloj,
        ListarObjetivosVenta listarObjetivos, IConsultaFacturas consultaFacturas, CancellationToken ct)
    {
        if (ctx.EmpresaId is null) { return SinEmpresa(); }
        var empresaId = ctx.EmpresaId.Value;
        var anio = ejercicio ?? reloj.Hoy.Year;

        var objetivos = (await listarObjetivos.EjecutarAsync(empresaId, anio, ct).ConfigureAwait(false))
            .Where(o => o.ComercialId == comercialId)
            .ToDictionary(o => o.Mes, o => o.Importe);

        var facturas = (await consultaFacturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(f => f.FechaEmision.Year == anio && EstadosVentaFactura.Cuenta(f.Estado) && (comercialId is null || f.ComercialId == comercialId))
            .ToList();

        var meses = new List<FilaCumplimientoDto>(12);
        for (var mes = 1; mes <= 12; mes++)
        {
            var objetivo = objetivos.GetValueOrDefault(mes);
            var real = Redondeo.Dos(facturas.Where(f => f.FechaEmision.Month == mes).Sum(f => f.BaseImponible));
            meses.Add(new FilaCumplimientoDto(mes, objetivo, real, Redondeo.Dos(real - objetivo), Cumplimiento(real, objetivo)));
        }

        var totalObjetivo = Redondeo.Dos(meses.Sum(m => m.Objetivo));
        var totalReal = Redondeo.Dos(meses.Sum(m => m.Real));
        return Results.Ok(new CumplimientoVentasDto(
            anio, comercialId, totalObjetivo, totalReal,
            Redondeo.Dos(totalReal - totalObjetivo), Cumplimiento(totalReal, totalObjetivo), meses));

        static decimal? Cumplimiento(decimal real, decimal objetivo) =>
            objetivo > 0m ? Redondeo.Dos(real / objetivo * 100m) : null;
    }

    /// <summary>Cuerpo para fijar un presupuesto de centro para un mes.</summary>
    public sealed record PeticionPresupuesto(Guid CentroCosteId, int Ejercicio, int Mes, decimal Importe);

    /// <summary>
    /// Fila del informe presupuesto vs real por centro de coste. <paramref name="Real"/> son sus gastos y lo que los consumos de
    /// almacén le suman o le quitan (<paramref name="Consumos"/>).
    /// </summary>
    public sealed record FilaPresupuestoCentro(Guid? CentroCosteId, string Codigo, string Nombre, decimal Presupuesto, decimal Real, decimal Desviacion, decimal? DesviacionPct, decimal Consumos = 0m);

    /// <summary>Informe presupuesto anual vs gasto real por centro de coste.</summary>
    public sealed record PresupuestoVsRealDto(int Ejercicio, decimal TotalPresupuesto, decimal TotalReal, decimal TotalDesviacion, IReadOnlyList<FilaPresupuestoCentro> Filas);

    private static async Task<IResult> PresupuestoVsRealAsync(
        int? ejercicio, IContextoEmpresa ctx, IReloj reloj,
        ListarCentrosCoste listarCentros, ListarPresupuestosCentro listarPresupuestos, IConsultaGastos consultaGastos, IRepositorioConsumos consultaConsumos, CancellationToken ct)
    {
        if (ctx.EmpresaId is null)
        {
            return SinEmpresa();
        }

        var empresaId = ctx.EmpresaId.Value;
        var anio = ejercicio ?? reloj.Hoy.Year;
        var desde = new DateOnly(anio, 1, 1);
        var hasta = new DateOnly(anio, 12, 31);

        var centros = await listarCentros.EjecutarAsync(empresaId, soloActivos: false, ct).ConfigureAwait(false);
        var presupuestos = await listarPresupuestos.EjecutarAsync(empresaId, anio, ct).ConfigureAwait(false);
        var gastos = await consultaGastos.TotalesPorCentroAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);

        var presMap = presupuestos.GroupBy(p => p.CentroCosteId).ToDictionary(g => g.Key, g => g.Sum(p => p.Importe));
        var gasMap = gastos.GroupBy(x => x.CentroCosteId ?? Guid.Empty).ToDictionary(g => g.Key, g => g.Sum(x => x.Base));
        var conMap = await ConsumosPorCentroAsync(consultaConsumos, empresaId, desde, hasta, ct).ConfigureAwait(false);

        var filas = new List<FilaPresupuestoCentro>();
        foreach (var c in centros)
        {
            var pres = presMap.GetValueOrDefault(c.Id);
            var consumos = conMap.GetValueOrDefault(c.Id);
            var real = gasMap.GetValueOrDefault(c.Id) + consumos;
            if (pres == 0m && real == 0m && consumos == 0m)
            {
                continue;
            }

            var desv = Math.Round(real - pres, 2, MidpointRounding.AwayFromZero);
            var pct = pres > 0m ? Math.Round(desv / pres * 100m, 1, MidpointRounding.AwayFromZero) : (decimal?)null;
            filas.Add(new FilaPresupuestoCentro(c.Id, c.Codigo, c.Nombre, pres, real, desv, pct, consumos));
        }

        // Gasto real imputado a ningún centro (sin presupuesto posible).
        var consumosSin = conMap.GetValueOrDefault(Guid.Empty);
        var realSin = gasMap.GetValueOrDefault(Guid.Empty) + consumosSin;
        if (realSin != 0m || consumosSin != 0m)
        {
            filas.Add(new FilaPresupuestoCentro(null, "—", "Sin centro de coste", 0m, realSin, Math.Round(realSin, 2, MidpointRounding.AwayFromZero), null, consumosSin));
        }

        var totalPres = filas.Sum(f => f.Presupuesto);
        var totalReal = filas.Sum(f => f.Real);
        return Results.Ok(new PresupuestoVsRealDto(anio, totalPres, totalReal, Math.Round(totalReal - totalPres, 2, MidpointRounding.AwayFromZero),
            filas.OrderByDescending(f => f.Desviacion).ToList()));
    }

    /// <summary>
    /// Fila del informe de resultado por centro de coste. <paramref name="Consumos"/> es lo que ha consumido de almacén menos lo
    /// que otros han consumido de lo que él cargó al comprarse: un consumo cambia el coste de centro, no lo aumenta.
    /// </summary>
    public sealed record FilaResultadoCentro(Guid? CentroCosteId, string Codigo, string Nombre, decimal Ingresos, decimal Gastos, decimal Resultado, decimal Consumos = 0m);

    /// <summary>Informe de resultado por centro de coste en un periodo.</summary>
    public sealed record ResultadoPorCentroDto(DateOnly? Desde, DateOnly? Hasta, decimal TotalIngresos, decimal TotalGastos, decimal TotalResultado, IReadOnlyList<FilaResultadoCentro> Filas);

    private static async Task<IResult> ResultadoPorCentroAsync(
        DateOnly? desde, DateOnly? hasta, IContextoEmpresa ctx,
        ListarCentrosCoste listarCentros, IConsultaFacturas consultaFacturas, IConsultaGastos consultaGastos, IRepositorioConsumos consultaConsumos, CancellationToken ct)
    {
        if (ctx.EmpresaId is null)
        {
            return SinEmpresa();
        }

        var empresaId = ctx.EmpresaId.Value;
        var centros = await listarCentros.EjecutarAsync(empresaId, soloActivos: false, ct).ConfigureAwait(false);
        var ingresos = await consultaFacturas.TotalesPorCentroAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);
        var gastos = await consultaGastos.TotalesPorCentroAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);

        var ingMap = ingresos.GroupBy(x => x.CentroCosteId ?? Guid.Empty).ToDictionary(g => g.Key, g => g.Sum(x => x.Base));
        var gasMap = gastos.GroupBy(x => x.CentroCosteId ?? Guid.Empty).ToDictionary(g => g.Key, g => g.Sum(x => x.Base));
        var conMap = await ConsumosPorCentroAsync(consultaConsumos, empresaId, desde, hasta, ct).ConfigureAwait(false);

        var filas = new List<FilaResultadoCentro>();
        foreach (var c in centros)
        {
            var ing = ingMap.GetValueOrDefault(c.Id);
            var gas = gasMap.GetValueOrDefault(c.Id);
            var con = conMap.GetValueOrDefault(c.Id);
            if (ing == 0m && gas == 0m && con == 0m)
            {
                continue; // no mostramos centros sin movimiento en el periodo
            }

            filas.Add(new FilaResultadoCentro(c.Id, c.Codigo, c.Nombre, ing, gas, ing - gas - con, con));
        }

        // Importes no imputados a ningún centro.
        var ingSin = ingMap.GetValueOrDefault(Guid.Empty);
        var gasSin = gasMap.GetValueOrDefault(Guid.Empty);
        var conSin = conMap.GetValueOrDefault(Guid.Empty);
        if (ingSin != 0m || gasSin != 0m || conSin != 0m)
        {
            filas.Add(new FilaResultadoCentro(null, "—", "Sin centro de coste", ingSin, gasSin, ingSin - gasSin - conSin, conSin));
        }

        var totalIng = filas.Sum(f => f.Ingresos);
        var totalGas = filas.Sum(f => f.Gastos);
        return Results.Ok(new ResultadoPorCentroDto(desde, hasta, totalIng, totalGas, totalIng - totalGas,
            filas.OrderByDescending(f => f.Resultado).ToList()));
    }

    private static async Task<Dictionary<Guid, decimal>> ConsumosPorCentroAsync(IRepositorioConsumos consumos, Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct) =>
        (await consumos.TotalesPorCentroAsync(empresaId, desde, hasta, ct).ConfigureAwait(false)).ToDictionary(x => x.CentroCosteId ?? Guid.Empty, x => x.Importe);

    private static IResult SinEmpresa() =>
        ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
