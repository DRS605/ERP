using System.Globalization;
using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Api.Endpoints;

/// <summary>Presupuestos sin respuesta, líneas de pedido sin servir y albaranes sin facturar, con filtros, agrupaciones, impreso y hoja de cálculo.</summary>
public static class EndpointsDocumentosPendientes
{
    public static IEndpointRouteBuilder MapearDocumentosPendientes(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var grupo = rutas.MapGroup("/informes/documentos-pendientes").WithTags("Informes");

        Mapear<PresupuestoPendiente, SituacionPresupuestoPendiente>(grupo, "presupuestos", (c, e, g, f, s, ct) => c.PresupuestosAsync(e, g, f, s, ct), NombrePendientes.De,
            ImpresoDocumentosPendientes.Presupuestos, ImpresoDocumentosPendientes.CsvPresupuestos,
            "Presupuestos sin respuesta o aceptados en parte, con los días que faltan para que caduquen y los que han pasado desde el envío.");
        Mapear<PedidoPendiente, SituacionPedidoPendiente>(grupo, "pedidos", (c, e, g, f, s, ct) => c.PedidosAsync(e, g, f, s, ct), NombrePendientes.De,
            ImpresoDocumentosPendientes.Pedidos, ImpresoDocumentosPendientes.CsvPedidos,
            "Líneas de los pedidos confirmados pendientes de servir, con las existencias que cubren cada una según el orden de entrega de todos los pedidos.");
        Mapear<AlbaranPendiente, SituacionAlbaranPendiente>(grupo, "albaranes", (c, e, g, f, s, ct) => c.AlbaranesAsync(e, g, f, s, ct), NombrePendientes.De,
            ImpresoDocumentosPendientes.Albaranes, ImpresoDocumentosPendientes.CsvAlbaranes,
            "Albaranes pendientes de facturar, con el importe que falta y el plazo legal para emitir la factura.");
        return rutas;
    }

    private delegate Task<Resultado<InformePendientes<T>>> Consulta<T, TSituacion>(ConsultarDocumentosPendientes caso, Guid empresaId, Guid grupoId, FiltroPendientes filtro, TSituacion? situacion, CancellationToken ct)
        where TSituacion : struct, Enum;

    private static void Mapear<T, TSituacion>(RouteGroupBuilder grupo, string ruta, Consulta<T, TSituacion> consulta, Func<TSituacion, string> nombre, Func<InformePendientes<T>, string, bool, InformePdf> pdf,
        Func<InformePendientes<T>, string> csv, string resumen)
        where TSituacion : struct, Enum
    {
        Task<Resultado<InformePendientes<T>>> LeerAsync(Lector lector, Filtro q, TSituacion? situacion, CancellationToken ct) =>
            lector.LeerAsync(q, (caso, empresa, grupoId, filtro) => consulta(caso, empresa, grupoId, filtro, situacion, ct));

        grupo.MapGet($"/{ruta}", async ([AsParameters] Filtro q, TSituacion? situacion, Lector lector, CancellationToken ct) => (await LeerAsync(lector, q, situacion, ct).ConfigureAwait(false)).AOk())
            .WithSummary(resumen)
            .Produces<InformePendientes<T>>()
            .RequierePermiso(Permisos.InformeLeer);

        grupo.MapGet($"/{ruta}/pdf", async ([AsParameters] Filtro q, TSituacion? situacion, bool? resumen, Lector lector, GenerarPdfInforme generar, CancellationToken ct) =>
            {
                var datos = await LeerAsync(lector, q, situacion, ct).ConfigureAwait(false);
                if (datos.EsFallo)
                {
                    return ResultadosHttp.AProblema(datos.Error);
                }

                var filtros = await lector.DescribirAsync(q, situacion is { } s ? nombre(s) : null, ct).ConfigureAwait(false);
                var documento = await generar.EjecutarAsync(lector.EmpresaId, pdf(datos.Valor, filtros, resumen ?? false), ct).ConfigureAwait(false);
                return documento.EsCorrecto
                    ? Results.File(documento.Valor.Contenido, "application/pdf", ImpresoDocumentosPendientes.NombreArchivo(ruta, datos.Valor.Hoy, "pdf"))
                    : ResultadosHttp.AProblema(documento.Error);
            })
            .WithSummary($"Impreso de {ruta} pendientes con los mismos filtros (?resumen=true, solo los totales de cada grupo).")
            .RequierePermiso(Permisos.InformeLeer);

        grupo.MapGet($"/{ruta}/csv", async ([AsParameters] Filtro q, TSituacion? situacion, Lector lector, CancellationToken ct) =>
            {
                var datos = await LeerAsync(lector, q, situacion, ct).ConfigureAwait(false);
                return datos.EsCorrecto
                    ? EndpointsPreciosCompra.Csv(csv(datos.Valor), ImpresoDocumentosPendientes.NombreArchivo(ruta, datos.Valor.Hoy, "csv"))
                    : ResultadosHttp.AProblema(datos.Error);
            })
            .WithSummary($"Hoja de cálculo (CSV) de {ruta} pendientes con los mismos filtros.")
            .RequierePermiso(Permisos.DatosExportar);
    }

    internal sealed record Filtro(DateOnly? Desde, DateOnly? Hasta, Guid? Cliente, Guid? Comercial, Guid? Zona, Guid? Almacen, string? Texto, AgrupacionPendientes? Agrupar);

    internal sealed class Lector(IContextoEmpresa contexto, ConsultarDocumentosPendientes caso, IConsultaClientes clientes, IRepositorioComerciales comerciales, IRepositorioZonasReparto zonas,
        IConsultaAlmacenes almacenes)
    {
        public Guid EmpresaId => contexto.EmpresaId!.Value;

        public async Task<Resultado<InformePendientes<T>>> LeerAsync<T>(Filtro q, Func<ConsultarDocumentosPendientes, Guid, Guid, FiltroPendientes, Task<Resultado<InformePendientes<T>>>> consulta) =>
            contexto is { EmpresaId: { } empresaId, GrupoId: { } grupoId }
                ? await consulta(caso, empresaId, grupoId, new FiltroPendientes(q.Desde, q.Hasta, q.Cliente, q.Comercial, q.Zona, q.Almacen, q.Texto, q.Agrupar)).ConfigureAwait(false)
                : Resultado.Fallo<InformePendientes<T>>(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));

        /// <summary>Los filtros, como se escriben en el impreso.</summary>
        public async Task<string> DescribirAsync(Filtro q, string? situacion, CancellationToken ct)
        {
            var grupoId = contexto.GrupoId!.Value;
            var partes = new List<string?>
            {
                situacion,
                q.Desde is { } desde ? $"Desde {desde.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}" : null,
                q.Hasta is { } hasta ? $"Hasta {hasta.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}" : null,
                q.Cliente is { } cliente ? $"Cliente: {(await clientes.ObtenerAsync(cliente, ct).ConfigureAwait(false))?.Nombre}" : null,
                q.Comercial is { } comercial ? $"Comercial: {(await comerciales.ListarAsync(grupoId, false, ct).ConfigureAwait(false)).FirstOrDefault(c => c.Id == comercial)?.Nombre}" : null,
                q.Zona is { } zona ? $"Zona: {(await zonas.ListarAsync(grupoId, false, ct).ConfigureAwait(false)).FirstOrDefault(z => z.Id == zona)?.Nombre}" : null,
                q.Almacen is { } almacen ? $"Almacén: {await almacenes.NombreAsync(almacen, ct).ConfigureAwait(false)}" : null,
                string.IsNullOrWhiteSpace(q.Texto) ? null : $"«{q.Texto.Trim()}»",
            };
            return string.Join(" · ", partes.OfType<string>());
        }
    }
}
