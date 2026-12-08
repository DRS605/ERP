using AlxorCore.Analitica.Aplicacion;
using AlxorCore.Api.Comun;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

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

        return rutas;
    }

    /// <summary>Fila del informe de resultado por centro de coste.</summary>
    public sealed record FilaResultadoCentro(Guid? CentroCosteId, string Codigo, string Nombre, decimal Ingresos, decimal Gastos, decimal Resultado);

    /// <summary>Informe de resultado por centro de coste en un periodo.</summary>
    public sealed record ResultadoPorCentroDto(DateOnly? Desde, DateOnly? Hasta, decimal TotalIngresos, decimal TotalGastos, decimal TotalResultado, IReadOnlyList<FilaResultadoCentro> Filas);

    private static async Task<IResult> ResultadoPorCentroAsync(
        DateOnly? desde, DateOnly? hasta, IContextoEmpresa ctx,
        ListarCentrosCoste listarCentros, IConsultaFacturas consultaFacturas, IConsultaGastos consultaGastos, CancellationToken ct)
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

        var filas = new List<FilaResultadoCentro>();
        foreach (var c in centros)
        {
            var ing = ingMap.GetValueOrDefault(c.Id);
            var gas = gasMap.GetValueOrDefault(c.Id);
            if (ing == 0m && gas == 0m)
            {
                continue; // no mostramos centros sin movimiento en el periodo
            }

            filas.Add(new FilaResultadoCentro(c.Id, c.Codigo, c.Nombre, ing, gas, ing - gas));
        }

        // Importes no imputados a ningún centro.
        var ingSin = ingMap.GetValueOrDefault(Guid.Empty);
        var gasSin = gasMap.GetValueOrDefault(Guid.Empty);
        if (ingSin != 0m || gasSin != 0m)
        {
            filas.Add(new FilaResultadoCentro(null, "—", "Sin centro de coste", ingSin, gasSin, ingSin - gasSin));
        }

        var totalIng = filas.Sum(f => f.Ingresos);
        var totalGas = filas.Sum(f => f.Gastos);
        return Results.Ok(new ResultadoPorCentroDto(desde, hasta, totalIng, totalGas, totalIng - totalGas,
            filas.OrderByDescending(f => f.Resultado).ToList()));
    }

    private static IResult SinEmpresa() =>
        ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
