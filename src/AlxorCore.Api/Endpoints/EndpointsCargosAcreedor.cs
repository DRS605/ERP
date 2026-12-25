using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Api.Endpoints;

/// <summary>Lo que hay que pagar a cada acreedor por los conceptos adicionales de las ventas y las compras.</summary>
public static class EndpointsCargosAcreedor
{
    public static IEndpointRouteBuilder MapearCargosAcreedor(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var informes = rutas.MapGroup("/informes/cargos-acreedor").WithTags("Informes");

        informes.MapGet("", async ([AsParameters] Filtro q, Lector lector, CancellationToken ct) => (await lector.LeerAsync(q, ct).ConfigureAwait(false)).AOk())
            .WithSummary("Lo que hay que pagar a cada acreedor (transportista, aseguradora, agente…) por los conceptos adicionales de las ventas y las compras entre dos días (el mes en curso): lo facturado, con lo que quitan las rectificativas, lo entregado sin facturar y la mercancía recibida. En euros y sin IVA.")
            .Produces<CargosAcreedorDto>()
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/pdf", async ([AsParameters] Filtro q, Lector lector, GenerarPdfInforme pdf, CancellationToken ct) =>
            {
                var datos = await lector.LeerAsync(q, ct).ConfigureAwait(false);
                if (datos.EsFallo)
                {
                    return ResultadosHttp.AProblema(datos.Error);
                }

                var documento = await pdf.EjecutarAsync(lector.EmpresaId, ImpresoCargosAcreedor.Pdf(datos.Valor), ct).ConfigureAwait(false);
                return documento.EsCorrecto
                    ? Results.File(documento.Valor.Contenido, "application/pdf", ImpresoCargosAcreedor.NombreArchivo(datos.Valor, "pdf"))
                    : ResultadosHttp.AProblema(documento.Error);
            })
            .WithSummary("Impreso de los conceptos por acreedor con los mismos filtros.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/csv", async ([AsParameters] Filtro q, Lector lector, CancellationToken ct) =>
            {
                var datos = await lector.LeerAsync(q, ct).ConfigureAwait(false);
                return datos.EsCorrecto
                    ? EndpointsPreciosCompra.Csv(ImpresoCargosAcreedor.Csv(datos.Valor), ImpresoCargosAcreedor.NombreArchivo(datos.Valor, "csv"))
                    : ResultadosHttp.AProblema(datos.Error);
            })
            .WithSummary("Los conceptos por acreedor en CSV, uno por fila.")
            .RequierePermiso(Permisos.DatosExportar);

        return rutas;
    }

    internal sealed record Filtro(DateOnly? Desde, DateOnly? Hasta, Guid? Acreedor, SituacionCargoAcreedor? Situacion, LiquidacionConceptos? Liquidacion);

    internal sealed class Lector(IContextoEmpresa contexto, IReloj reloj, ConsultarCargosAcreedor caso)
    {
        public Guid EmpresaId => contexto.EmpresaId!.Value;

        public async Task<Resultado<CargosAcreedorDto>> LeerAsync(Filtro q, CancellationToken ct)
        {
            if (contexto.EmpresaId is not { } empresaId)
            {
                return Resultado.Fallo<CargosAcreedorDto>(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
            }

            var hasta = q.Hasta ?? reloj.Hoy;
            return await caso.EjecutarAsync(empresaId, q.Desde ?? new DateOnly(hasta.Year, hasta.Month, 1), hasta, q.Acreedor, q.Situacion ?? SituacionCargoAcreedor.Todo, q.Liquidacion ?? LiquidacionConceptos.Todos, ct).ConfigureAwait(false);
        }
    }
}
