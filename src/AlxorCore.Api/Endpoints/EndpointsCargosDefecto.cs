using AlxorCore.Api.Comun;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>
/// Endpoints de <b>cargos/abonos por defecto</b> de la empresa (recargos o descuentos que se aplican
/// automáticamente a las facturas de venta). Bajo <c>/parametros</c> por coherencia con el resto de ajustes.
/// </summary>
public static class EndpointsCargosDefecto
{
    public static IEndpointRouteBuilder MapearCargosDefecto(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var g = rutas.MapGroup("/parametros/cargos-defecto").WithTags("Parámetros");

        g.MapGet("", ListarAsync)
            .WithSummary("Los conceptos adicionales de venta por defecto de la empresa.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapGet("/{id:guid}", async (Guid id, IContextoEmpresa c, GestionCargosDefecto caso, CancellationToken ct) =>
                c.EmpresaId is not { } e ? ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."))
                    : (await caso.ObtenerAsync(e, id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Un concepto adicional de venta por defecto.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapPost("", CrearAsync)
            .WithSummary("Crea un concepto adicional de venta por defecto.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapPut("/{id:guid}", ActualizarAsync)
            .WithSummary("Actualiza un concepto adicional de venta por defecto.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapPut("/{id:guid}/activo", ActivarAsync)
            .WithSummary("Activa o desactiva un concepto adicional de venta por defecto.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        g.MapDelete("/{id:guid}", EliminarAsync)
            .WithSummary("Elimina un concepto adicional de venta por defecto.")
            .RequierePermiso(Permisos.EmpresaAjustes);

        return rutas;
    }

    private sealed record ActivoPeticion(bool Activo);

    private static async Task<IResult> ListarAsync(IContextoEmpresa contexto, GestionCargosDefecto caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.ListarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CrearAsync(CargoAbonoDefectoComando comando, IContextoEmpresa contexto, GestionCargosDefecto caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.CrearAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return r.EsFallo ? ResultadosHttp.AProblema(r.Error) : Results.Ok(r.Valor);
    }

    private static async Task<IResult> ActualizarAsync(Guid id, CargoAbonoDefectoComando comando, IContextoEmpresa contexto, GestionCargosDefecto caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.ActualizarAsync(contexto.EmpresaId.Value, id, comando, ct).ConfigureAwait(false);
        return r.EsFallo ? ResultadosHttp.AProblema(r.Error) : Results.Ok(r.Valor);
    }

    private static async Task<IResult> ActivarAsync(Guid id, ActivoPeticion peticion, IContextoEmpresa contexto, GestionCargosDefecto caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.ActivarAsync(contexto.EmpresaId.Value, id, peticion.Activo, ct).ConfigureAwait(false);
        return r.EsFallo ? ResultadosHttp.AProblema(r.Error) : Results.NoContent();
    }

    private static async Task<IResult> EliminarAsync(Guid id, IContextoEmpresa contexto, GestionCargosDefecto caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var r = await caso.EliminarAsync(contexto.EmpresaId.Value, id, ct).ConfigureAwait(false);
        return r.EsFallo ? ResultadosHttp.AProblema(r.Error) : Results.NoContent();
    }
}
