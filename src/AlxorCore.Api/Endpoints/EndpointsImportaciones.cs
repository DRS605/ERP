using AlxorCore.Api.Comun;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Las declaraciones de importación (DUA). Se registran, se corrigen y se anulan con las facturas de compra: aquí está su lista y con qué se empieza una.</summary>
public static class EndpointsImportaciones
{
    public static IEndpointRouteBuilder MapearImportaciones(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var g = rutas.MapGroup("/compras/importaciones").WithTags("Compras · Importaciones");
        g.MapGet("", async (IContextoEmpresa c, IConsultaDuas consulta, DateOnly? desde, DateOnly? hasta, Guid? proveedorId, SituacionDua? situacion, string? texto, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : Results.Ok(await consulta.ListarAsync(e, new FiltroDuas(desde, hasta, proveedorId, situacion, texto), ct).ConfigureAwait(false)))
            .WithSummary("Busca declaraciones de importación por fecha de registro, representante aduanero o proveedor, situación o texto, con sus bases, sus cuotas y la factura del representante.")
            .RequierePermiso(Permisos.GastoLeer);
        g.MapGet("/nueva", async (IContextoEmpresa c, EmpezarDua caso, Guid[]? factura, CancellationToken ct) =>
                c.EmpresaId is not { } e ? SinEmpresa() : Results.Ok(await caso.EjecutarAsync(e, factura ?? [], ct).ConfigureAwait(false)))
            .WithSummary("Datos iniciales de una declaración: las facturas de importación pendientes de despachar y, de las elegidas, sus albaranes, su valor y las bases según el IVA de cada artículo.")
            .RequierePermiso(Permisos.GastoLeer);
        return rutas;
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
