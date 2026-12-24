using System.Globalization;
using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Informes.Aplicacion.Analisis;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Api.Endpoints;

/// <summary>
/// Análisis con las dimensiones y las medidas que se elijan: el catálogo, la consulta, los valores para los filtros, los registros de cada cifra y sus
/// salidas en PDF, Excel y CSV. Los informes guardados son vistas de <c>/informes/vistas</c>.
/// </summary>
public static class EndpointsAnalisis
{
    // En pantalla, los más recientes; a Excel van todos.
    private const int RegistrosEnPantalla = 500;
    private const int RegistrosEnExcel = 50_000;

    public static IEndpointRouteBuilder MapearAnalisis(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var grupo = rutas.MapGroup("/informes/analisis").WithTags("Informes");

        grupo.MapGet("/catalogo", (string? area) => Results.Ok(new CatalogoAnalisis(MotorAnalisis.Catalogo(area), InformesPredefinidos.De(area))))
            .WithSummary("Orígenes de datos de un área, con sus fechas, dimensiones y medidas, y los informes predefinidos.")
            .Produces<CatalogoAnalisis>()
            .RequierePermiso(Permisos.InformeLeer);

        grupo.MapPost("/consulta", async (ConsultaAnalisis consulta, IContextoEmpresa contexto, MotorAnalisis motor, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await motor.ConsultarAsync(empresaId, consulta, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Agrupa los registros por las dimensiones pedidas, con subtotales, comparación con otro periodo, columnas, límite y clases ABC.")
            .Produces<ResultadoAnalisis>()
            .RequierePermiso(Permisos.InformeLeer);

        grupo.MapGet("/{datos}/valores", async (string datos, string dimension, string? texto, string? fecha, DateOnly? desde, DateOnly? hasta, IContextoEmpresa contexto, MotorAnalisis motor, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await motor.ValoresAsync(empresaId, datos, dimension, texto, fecha, desde, hasta, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Valores de una dimensión en el periodo, para los filtros.")
            .Produces<IReadOnlyList<ValorDeFiltro>>()
            .RequierePermiso(Permisos.InformeLeer);

        grupo.MapPost("/registros", async (ConsultaAnalisis consulta, IContextoEmpresa contexto, MotorAnalisis motor, CancellationToken ct) =>
                contexto.EmpresaId is { } empresaId ? (await motor.RegistrosAsync(empresaId, consulta, RegistrosEnPantalla, ct).ConfigureAwait(false)).AOk() : SinEmpresa())
            .WithSummary("Registros que forman una cifra, con el documento de cada uno: los más recientes, y la suma de todos.")
            .Produces<RegistrosAnalisis>()
            .RequierePermiso(Permisos.InformeLeer);

        grupo.MapPost("/registros/excel", async (InformeAnalisisPeticion p, IContextoEmpresa contexto, MotorAnalisis motor, IReloj reloj, CancellationToken ct) =>
            {
                if (contexto.EmpresaId is not { } empresaId)
                {
                    return SinEmpresa();
                }

                var datos = await motor.RegistrosAsync(empresaId, p.Consulta, RegistrosEnExcel, ct).ConfigureAwait(false);
                return datos.EsCorrecto
                    ? Results.File(EscritorExcel.Crear(Hoja("Registros", ImpresoAnalisis.Tabla(datos.Valor))), EscritorExcel.TipoMime, Archivo(p.Titulo ?? "registros", reloj, "xlsx"))
                    : ResultadosHttp.AProblema(datos.Error);
            })
            .WithSummary("Los registros de una cifra en Excel.")
            .RequierePermiso(Permisos.DatosExportar);

        grupo.MapPost("/pdf", async (InformeAnalisisPeticion p, IContextoEmpresa contexto, MotorAnalisis motor, GenerarPdfInforme generar, IReloj reloj, CancellationToken ct) =>
            {
                if (contexto.EmpresaId is not { } empresaId)
                {
                    return SinEmpresa();
                }

                var datos = await motor.ConsultarAsync(empresaId, p.Consulta, ct).ConfigureAwait(false);
                var informe = datos.EsCorrecto ? ImpresoAnalisis.Pdf(datos.Valor, p.Titulo) : Resultado.Fallo<InformePdf>(datos.Error);
                if (informe.EsFallo)
                {
                    return ResultadosHttp.AProblema(informe.Error);
                }

                var documento = await generar.EjecutarAsync(empresaId, informe.Valor, ct).ConfigureAwait(false);
                return documento.EsCorrecto
                    ? Results.File(documento.Valor.Contenido, "application/pdf", Archivo(p.Titulo ?? datos.Valor.Titulo, reloj, "pdf"))
                    : ResultadosHttp.AProblema(documento.Error);
            })
            .WithSummary("El informe impreso.")
            .RequierePermiso(Permisos.InformeLeer);

        grupo.MapPost("/excel", async (InformeAnalisisPeticion p, IContextoEmpresa contexto, MotorAnalisis motor, IReloj reloj, CancellationToken ct) =>
                await ExportarAsync(p, contexto, motor, (datos, titulo) =>
                    Results.File(EscritorExcel.Crear(Hoja("Análisis", ImpresoAnalisis.Tabla(datos)), Criterios(datos, titulo)), EscritorExcel.TipoMime, Archivo(titulo, reloj, "xlsx")), ct).ConfigureAwait(false))
            .WithSummary("El informe en Excel: una fila por cada combinación de dimensiones y, en otra hoja, el periodo y los filtros.")
            .RequierePermiso(Permisos.DatosExportar);

        grupo.MapPost("/csv", async (InformeAnalisisPeticion p, IContextoEmpresa contexto, MotorAnalisis motor, IReloj reloj, CancellationToken ct) =>
                await ExportarAsync(p, contexto, motor, (datos, titulo) => EndpointsPreciosCompra.Csv(ImpresoAnalisis.Csv(ImpresoAnalisis.Tabla(datos)), Archivo(titulo, reloj, "csv")), ct).ConfigureAwait(false))
            .WithSummary("El informe en CSV, una fila por cada combinación de dimensiones.")
            .RequierePermiso(Permisos.DatosExportar);

        return rutas;
    }

    public sealed record CatalogoAnalisis(IReadOnlyList<DatosAnalisisDto> Datos, IReadOnlyList<InformePredefinido> Informes);

    /// <param name="Titulo">El del informe guardado. Null = el que dicen sus dimensiones.</param>
    public sealed record InformeAnalisisPeticion(ConsultaAnalisis Consulta, string? Titulo = null);

    private static async Task<IResult> ExportarAsync(InformeAnalisisPeticion p, IContextoEmpresa contexto, MotorAnalisis motor, Func<ResultadoAnalisis, string, IResult> escribir, CancellationToken ct)
    {
        if (contexto.EmpresaId is not { } empresaId)
        {
            return SinEmpresa();
        }

        var datos = await motor.ConsultarAsync(empresaId, p.Consulta, ct).ConfigureAwait(false);
        return datos.EsCorrecto ? escribir(datos.Valor, string.IsNullOrWhiteSpace(p.Titulo) ? datos.Valor.Titulo : p.Titulo.Trim()) : ResultadosHttp.AProblema(datos.Error);
    }

    private static HojaExcel Hoja(string nombre, TablaAnalisis tabla) => new(nombre,
        tabla.Columnas.Select((c, i) => new ColumnaExcel(c.Titulo, Ancho(tabla, i), c.Formato == FormatoDato.Texto, Formato: c.Formato switch
        {
            FormatoDato.Entero => FormatoExcel.Entero,
            FormatoDato.Cantidad => FormatoExcel.Cantidad,
            FormatoDato.Importe => FormatoExcel.Importe,
            FormatoDato.Precio => FormatoExcel.Precio,
            FormatoDato.Porcentaje => FormatoExcel.Porcentaje,
            _ => FormatoExcel.General,
        })).ToList(),
        tabla.Filas, tabla.Total);

    // Lo que ocupa lo más largo de la columna, sin que una descripción la haga interminable.
    private static double Ancho(TablaAnalisis tabla, int columna) => tabla.Columnas[columna].Formato == FormatoDato.Texto
        ? Math.Clamp(tabla.Filas.Take(500).Select(f => (f[columna] as string)?.Length ?? 0).Append(tabla.Columnas[columna].Titulo.Length).Max() + 3, 10, 50)
        : Math.Max(14, tabla.Columnas[columna].Titulo.Length + 4);

    private static HojaExcel Criterios(ResultadoAnalisis datos, string titulo) => new("Criterios", [new ColumnaExcel("Informe", 22), new ColumnaExcel(titulo, 80)],
    [
        ["Datos", datos.Titulo],
        .. ImpresoAnalisis.Criterios(datos).Split(" · ").Select(c => c.Split(": ", 2)).Select(c => (IReadOnlyList<object?>)(c.Length == 2 ? [c[0], c[1]] : [null, c[0]])),
    ]);

    /// <summary>«ventas-por-cliente-20261224.xlsx».</summary>
    private static string Archivo(string titulo, IReloj reloj, string extension)
    {
        var limpio = string.Concat(TextoPlano.SinAcentos(titulo.Trim().ToLowerInvariant()).Select(c => char.IsAsciiLetterOrDigit(c) ? c : '-'));
        return string.Create(CultureInfo.InvariantCulture, $"{string.Join('-', limpio.Split('-', StringSplitOptions.RemoveEmptyEntries))}-{reloj.Hoy:yyyyMMdd}.{extension}");
    }

    private static IResult SinEmpresa() => ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
}
