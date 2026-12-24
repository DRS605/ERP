using AlxorCore.Api.Comun;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Las facturas que se repiten: qué se factura, cuándo toca, cómo cambian sus precios y lo que ha salido de cada una.</summary>
public static class EndpointsFacturasPeriodicas
{
    public sealed record PeticionEstado(bool Activa);

    /// <param name="Numero">Una de las que quedaron sin facturar. Null = la que toca o, si no toca ninguna, la próxima.</param>
    public sealed record PeticionEmitir(int? Numero = null);

    /// <param name="Numeros">Null = todas las que quedaron sin facturar.</param>
    public sealed record PeticionDescartar(IReadOnlyList<int>? Numeros = null);

    /// <param name="Porcentaje">Lo que suben los precios; negativo, si bajan; cero, si se dejan como están.</param>
    /// <param name="Proxima">Cuándo toca la siguiente revisión. Null = un año después.</param>
    public sealed record PeticionRevisar(decimal Porcentaje, DateOnly? Proxima = null, IReadOnlyList<Guid>? Ids = null);

    /// <param name="Ids">Null = todas las que tocan.</param>
    public sealed record PeticionProcesar(IReadOnlyList<Guid>? Ids = null);

    public static IEndpointRouteBuilder MapearFacturasPeriodicas(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var grupo = rutas.MapGroup("/facturas-recurrentes").WithTags("Facturación periódica");

        grupo.MapGet("", async (IContextoEmpresa c, GestionPeriodicas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.ListarAsync(e, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Lista las facturas periódicas de la empresa activa: cuándo toca la próxima, cómo va y si hay algo que hacer.").RequierePermiso(Permisos.FacturaLeer);
        grupo.MapGet("/nueva", async (Guid clienteId, IContextoEmpresa c, EdicionPeriodicas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.EmpezarAsync(e, clienteId, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Lo habitual en un cliente, para empezar una factura periódica.").RequierePermiso(Permisos.FacturaLeer);
        grupo.MapGet("/{id:guid}", async (Guid id, GestionPeriodicas caso, CancellationToken ct) => (await caso.ObtenerAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Obtiene una factura periódica con sus líneas, lo que ha quedado sin facturar y su historial.").RequierePermiso(Permisos.FacturaLeer);

        grupo.MapPost("", async (DatosFacturaRecurrente datos, IContextoEmpresa c, EdicionPeriodicas caso, CancellationToken ct) =>
            {
                if (c.EmpresaId is not { } e)
                {
                    return SinEmpresa();
                }

                var hecha = await caso.CrearAsync(e, datos, ct).ConfigureAwait(false);
                return hecha.EsCorrecto ? hecha.ACreado($"/facturas-recurrentes/{hecha.Valor.Id}") : ResultadosHttp.AProblema(hecha.Error);
            })
            .WithSummary("Da de alta una factura periódica, si la primera se podría emitir tal como está.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPut("/{id:guid}", async (Guid id, DatosFacturaRecurrente datos, IContextoEmpresa c, EdicionPeriodicas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.ModificarAsync(e, id, datos, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Cambia una factura periódica. Lo que ya se ha emitido no cambia.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapDelete("/{id:guid}", async (Guid id, GestionPeriodicas caso, CancellationToken ct) => (await caso.EliminarAsync(id, ct).ConfigureAwait(false)).ASinContenido())
            .WithSummary("Borra una factura periódica de la que todavía no ha salido ninguna factura.").RequierePermiso(Permisos.FacturaEmitir);

        grupo.MapPost("/prever", async (DatosFacturaRecurrente datos, Guid? id, IContextoEmpresa c, EdicionPeriodicas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.PreverAsync(e, id, datos, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Cómo saldría la próxima factura y cuándo tocan las siguientes. No guarda nada.").RequierePermiso(Permisos.FacturaEmitir);

        grupo.MapPost("/{id:guid}/estado", async (Guid id, PeticionEstado p, GestionPeriodicas caso, CancellationToken ct) => (await caso.CambiarEstadoAsync(id, p.Activa, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Pausa o reanuda una factura periódica.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/{id:guid}/emitir", async (Guid id, PeticionEmitir? p, IContextoEmpresa c, EmitirFacturasRecurrentesVencidas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? (await caso.UnaAsync(e, id, new CuotaPorEmitir(p?.Numero, Adelantar: true), ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Emite ahora la que toca, la próxima por adelantado o una que quedó sin facturar.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/{id:guid}/saltar", async (Guid id, GestionPeriodicas caso, CancellationToken ct) => (await caso.SaltarAsync(id, ct).ConfigureAwait(false)).AOk())
            .WithSummary("No factura la próxima: pasa a la siguiente fecha.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/{id:guid}/descartar", async (Guid id, PeticionDescartar? p, GestionPeriodicas caso, CancellationToken ct) => (await caso.DescartarAsync(id, p?.Numeros, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Decide no facturar las que quedaron sin hacer.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/revisar", async (PeticionRevisar p, GestionPeriodicas caso, CancellationToken ct) => (await caso.RevisarAsync(p.Ids ?? [], p.Porcentaje, p.Proxima, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Cambia los precios de unas cuantas un tanto por ciento.").RequierePermiso(Permisos.FacturaEmitir);
        grupo.MapPost("/procesar", async (PeticionProcesar? p, IContextoEmpresa c, EmitirFacturasRecurrentesVencidas caso, CancellationToken ct) =>
                c.EmpresaId is { } e ? Results.Ok(await caso.AManoAsync(e, p?.Ids, ct).ConfigureAwait(false)) : SinEmpresa())
            .WithSummary("Emite ahora las que tocan, también las que no se emiten solas.").RequierePermiso(Permisos.FacturaEmitir);
        return rutas;
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
