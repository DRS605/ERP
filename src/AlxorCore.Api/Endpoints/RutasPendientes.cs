using System.Globalization;
using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Lee los documentos pendientes de la empresa de la petición y escribe los filtros que se han aplicado.</summary>
internal interface ILectorPendientes<TFiltro>
{
    Guid EmpresaId { get; }

    Task<string> DescribirAsync(TFiltro q, string? situacion, CancellationToken ct);
}

/// <summary>Las tres direcciones de una clase de documentos pendientes: el informe, su impreso y su hoja de cálculo, con los mismos filtros.</summary>
internal static class RutasPendientes
{
    internal delegate Task<Resultado<InformePendientes<T>>> Consulta<TLector, TFiltro, T, TSituacion>(TLector lector, TFiltro filtro, TSituacion? situacion, CancellationToken ct)
        where TSituacion : struct, Enum;

    /// <param name="ruta">La clase de documento, que también da nombre a los ficheros: «pedidos».</param>
    /// <param name="fichero">El nombre de los ficheros, si no es la ruta.</param>
    public static void Mapear<TLector, TFiltro, T, TSituacion>(RouteGroupBuilder grupo, string ruta, Consulta<TLector, TFiltro, T, TSituacion> consulta, Func<TSituacion, string> nombre,
        Func<InformePendientes<T>, string, bool, InformePdf> pdf, Func<InformePendientes<T>, string> csv, string resumen, string? fichero = null)
        where TLector : class, ILectorPendientes<TFiltro>
        where TFiltro : class
        where TSituacion : struct, Enum
    {
        fichero ??= ruta;
        grupo.MapGet($"/{ruta}", async ([AsParameters] TFiltro q, TSituacion? situacion, TLector lector, CancellationToken ct) => (await consulta(lector, q, situacion, ct).ConfigureAwait(false)).AOk())
            .WithSummary(resumen)
            .Produces<InformePendientes<T>>()
            .RequierePermiso(Permisos.InformeLeer);

        grupo.MapGet($"/{ruta}/pdf", async ([AsParameters] TFiltro q, TSituacion? situacion, bool? resumen, TLector lector, GenerarPdfInforme generar, CancellationToken ct) =>
            {
                var datos = await consulta(lector, q, situacion, ct).ConfigureAwait(false);
                if (datos.EsFallo)
                {
                    return ResultadosHttp.AProblema(datos.Error);
                }

                var filtros = await lector.DescribirAsync(q, situacion is { } s ? nombre(s) : null, ct).ConfigureAwait(false);
                var documento = await generar.EjecutarAsync(lector.EmpresaId, pdf(datos.Valor, filtros, resumen ?? false), ct).ConfigureAwait(false);
                return documento.EsCorrecto
                    ? Results.File(documento.Valor.Contenido, "application/pdf", ImpresoDocumentosPendientes.NombreArchivo(fichero, datos.Valor.Hoy, "pdf"))
                    : ResultadosHttp.AProblema(documento.Error);
            })
            .WithSummary($"Impreso de {ruta} pendientes con los mismos filtros (?resumen=true, solo los totales de cada grupo).")
            .RequierePermiso(Permisos.InformeLeer);

        grupo.MapGet($"/{ruta}/csv", async ([AsParameters] TFiltro q, TSituacion? situacion, TLector lector, CancellationToken ct) =>
            {
                var datos = await consulta(lector, q, situacion, ct).ConfigureAwait(false);
                return datos.EsCorrecto
                    ? EndpointsPreciosCompra.Csv(csv(datos.Valor), ImpresoDocumentosPendientes.NombreArchivo(fichero, datos.Valor.Hoy, "csv"))
                    : ResultadosHttp.AProblema(datos.Error);
            })
            .WithSummary($"Hoja de cálculo (CSV) de {ruta} pendientes con los mismos filtros.")
            .RequierePermiso(Permisos.DatosExportar);
    }

    /// <summary>«Desde 01/12/2026».</summary>
    public static string? Fecha(string cual, DateOnly? dia) => dia is { } d ? $"{cual} {d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}" : null;

    public static string? Texto(string? buscado) => string.IsNullOrWhiteSpace(buscado) ? null : $"«{buscado.Trim()}»";

    public static string Juntar(params string?[] partes) => string.Join(" · ", partes.OfType<string>());

    public static readonly Error SinEmpresa = Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero.");
}
