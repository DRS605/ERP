using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Api.Endpoints;

/// <summary>
/// Endpoints de liquidaciones de comisiones: lo pendiente de cada comercial en un periodo, la liquidación que lo
/// congela (con la factura del agente como gasto a su ficha de acreedor), su anulación y su impreso.
/// </summary>
public static class EndpointsComisiones
{
    public static IEndpointRouteBuilder MapearComisiones(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var comisiones = rutas.MapGroup("/comisiones").WithTags("Comisiones");

        comisiones.MapGet("/pendiente", PendienteAsync)
            .WithSummary("Comisiones pendientes de liquidar en el periodo: de un comercial, factura a factura (?comercialId=), o de todos, uno por fila.")
            .RequierePermiso(Permisos.InformeLeer);

        comisiones.MapGet("/liquidaciones", async (Guid? comercialId, IContextoEmpresa contexto, LiquidacionesComisiones caso, CancellationToken ct) =>
                contexto.EmpresaId is null
                    ? SinEmpresa()
                    : Results.Ok(await caso.ListarAsync(contexto.EmpresaId.Value, comercialId, ct).ConfigureAwait(false)))
            .WithSummary("Liquidaciones de comisiones de la empresa (de un comercial con ?comercialId=), de la más reciente a la más antigua.")
            .RequierePermiso(Permisos.InformeLeer);

        comisiones.MapGet("/liquidaciones/{id:guid}", async (Guid id, LiquidacionesComisiones caso, CancellationToken ct) =>
                (await caso.ObtenerAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Una liquidación con sus facturas y la factura del agente, si la tiene.")
            .RequierePermiso(Permisos.InformeLeer);

        comisiones.MapGet("/liquidaciones/{id:guid}/pdf", PdfAsync)
            .WithSummary("Impreso de la liquidación para el comercial (PDF).")
            .RequierePermiso(Permisos.InformeLeer);

        comisiones.MapPost("/liquidaciones", async (LiquidarComisionesPeticion peticion, IContextoEmpresa contexto, LiquidacionesComisiones caso, CancellationToken ct) =>
            {
                if (contexto.EmpresaId is null)
                {
                    return SinEmpresa();
                }

                var r = await caso.LiquidarAsync(contexto.EmpresaId.Value, peticion, ct).ConfigureAwait(false);
                return r.EsCorrecto ? r.ACreado($"/comisiones/liquidaciones/{r.Valor.Id}") : ResultadosHttp.AProblema(r.Error);
            })
            .WithSummary("Liquida lo pendiente del comercial en el periodo; con registrarFacturaAgente, registra la factura del agente como gasto a su ficha de acreedor.")
            .RequierePermiso(Permisos.GastoGestionar);

        comisiones.MapPost("/liquidaciones/{id:guid}/factura-agente", async (Guid id, FacturaAgentePeticion? peticion, IContextoEmpresa contexto, LiquidacionesComisiones caso, CancellationToken ct) =>
                contexto.EmpresaId is null
                    ? SinEmpresa()
                    : (await caso.RegistrarFacturaAgenteAsync(contexto.EmpresaId.Value, id, peticion ?? new FacturaAgentePeticion(), ct).ConfigureAwait(false)).AOk())
            .WithSummary("Registra la factura de comisiones del agente (gasto a su ficha de acreedor, con su IVA e IRPF) en una liquidación que no la tiene.")
            .RequierePermiso(Permisos.GastoGestionar);

        comisiones.MapPost("/liquidaciones/{id:guid}/anular", async (Guid id, AnularLiquidacionPeticion? peticion, IContextoEmpresa contexto, LiquidacionesComisiones caso, CancellationToken ct) =>
                contexto.EmpresaId is null
                    ? SinEmpresa()
                    : (await caso.AnularAsync(contexto.EmpresaId.Value, id, peticion?.Motivo, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Anula la liquidación y la factura del agente: lo que liquidaba vuelve a estar pendiente.")
            .RequierePermiso(Permisos.GastoGestionar);

        return rutas;
    }

    private static async Task<IResult> PendienteAsync(IContextoEmpresa contexto, IReloj reloj, LiquidacionesComisiones caso, CancellationToken ct,
        Guid? comercialId = null, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null || contexto.GrupoId is null)
        {
            return SinEmpresa();
        }

        // Por defecto, el mes anterior al de hoy (el periodo que se suele liquidar).
        var hoy = reloj.Hoy;
        var inicioMes = new DateOnly(hoy.Year, hoy.Month, 1);
        var h = hasta ?? (desde is { } d0 ? new DateOnly(d0.Year, d0.Month, 1).AddMonths(1).AddDays(-1) : inicioMes.AddDays(-1));
        var d = desde ?? new DateOnly(h.Year, h.Month, 1);
        return comercialId is { } id
            ? (await caso.PendienteAsync(contexto.EmpresaId.Value, id, d, h, ct).ConfigureAwait(false)).AOk()
            : (await caso.ResumenAsync(contexto.EmpresaId.Value, contexto.GrupoId.Value, d, h, ct).ConfigureAwait(false)).AOk();
    }

    private static async Task<IResult> PdfAsync(Guid id, IContextoEmpresa contexto, LiquidacionesComisiones liquidaciones, GenerarPdfLiquidacionComisiones caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return SinEmpresa();
        }

        var impreso = await liquidaciones.ImpresoAsync(id, ct).ConfigureAwait(false);
        if (impreso.EsFallo)
        {
            return ResultadosHttp.AProblema(impreso.Error);
        }

        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, impreso.Valor.Liquidacion, impreso.Valor.Comercial, ct).ConfigureAwait(false);
        return r.EsCorrecto ? Results.File(r.Valor.Contenido, "application/pdf", r.Valor.NombreArchivo) : ResultadosHttp.AProblema(r.Error);
    }

    private static IResult SinEmpresa() =>
        ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
