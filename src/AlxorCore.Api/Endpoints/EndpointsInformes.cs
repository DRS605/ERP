using System.Text;
using AlxorCore.Api.Comun;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Api.Endpoints;

/// <summary>Endpoints REST del módulo Informes (panel, libros de IVA y exportación).</summary>
public static class EndpointsInformes
{
    public static IEndpointRouteBuilder MapearInformes(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);

        var informes = rutas.MapGroup("/informes").WithTags("Informes");

        informes.MapGet("/dashboard", DashboardAsync)
            .WithSummary("Resumen del panel principal (totales del mes y pendientes).")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/libro-iva", LibroIvaAsync)
            .WithSummary("Libro de IVA (repercutido o soportado) de un periodo.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/libro-iva/csv", LibroIvaCsvAsync)
            .WithSummary("Exporta el libro de IVA a CSV para la gestoría.")
            .RequierePermiso(Permisos.DatosExportar);

        informes.MapGet("/resumen-trimestral", ResumenTrimestralAsync)
            .WithSummary("Resúmenes fiscales del trimestre: modelo 303 (IVA) y modelo 130 (IRPF).")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/declaracion-anual", DeclaracionAnualAsync)
            .WithSummary("Declaraciones anuales: modelo 390 (resumen IVA) y modelo 347 (operaciones con terceros).")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/modelo-303/csv", Modelo303CsvAsync)
            .WithSummary("Exporta las casillas del modelo 303 a CSV (gestoría).")
            .RequierePermiso(Permisos.DatosExportar);

        informes.MapGet("/modelo-390/csv", Modelo390CsvAsync)
            .WithSummary("Exporta las casillas del modelo 390 a CSV (gestoría).")
            .RequierePermiso(Permisos.DatosExportar);

        informes.MapGet("/modelo-111/csv", Modelo111CsvAsync)
            .WithSummary("Exporta las casillas del modelo 111 a CSV (gestoría).")
            .RequierePermiso(Permisos.DatosExportar);

        informes.MapGet("/modelo-349", Modelo349Async)
            .WithSummary("Modelo 349 (operaciones intracomunitarias) del trimestre.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/modelo-349/fichero", Modelo349FicheroAsync)
            .WithSummary("Genera el fichero telemático (diseño AEAT) del modelo 349. Opcionales: justificante (13 cifras), sustituye (nº de la declaración que se sustituye) y contacto.")
            .RequierePermiso(Permisos.DatosExportar);

        informes.MapGet("/modelo-347/fichero", Modelo347FicheroAsync)
            .WithSummary("Genera el fichero telemático (diseño AEAT) del modelo 347. Opcionales: justificante (13 cifras), sustituye (nº de la declaración que se sustituye) y contacto.")
            .RequierePermiso(Permisos.DatosExportar);

        informes.MapGet("/modelo-111", Modelo111Async)
            .WithSummary("Modelo 111 (retenciones de IRPF del trimestre) a partir de los gastos con retención.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/modelo-115", Modelo115Async)
            .WithSummary("Modelo 115 (retenciones sobre arrendamientos de inmuebles urbanos del trimestre): gastos con clave ARR.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/modelo-115/csv", Modelo115CsvAsync)
            .WithSummary("Exporta las casillas del modelo 115 a CSV (gestoría).")
            .RequierePermiso(Permisos.DatosExportar);

        informes.MapGet("/modelo-190", Modelo190Async)
            .WithSummary("Modelo 190 (resumen anual de retenciones de IRPF): detalle por perceptor.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/modelo-190/fichero", Modelo190FicheroAsync)
            .WithSummary("Genera el fichero telemático (diseño AEAT) del modelo 190. Opcionales: justificante (13 cifras), sustituye (nº de la declaración que se sustituye) y contacto.")
            .RequierePermiso(Permisos.DatosExportar);

        informes.MapGet("/beneficio", BeneficioAsync)
            .WithSummary("Beneficio del periodo: margen bruto (venta − compra) y neto (menos gastos).")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/cierre-caja", CierreCajaAsync)
            .WithSummary("Cierre de caja (arqueo) de un día: cobrado por método, pagado y neto.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/ventas-cliente", VentasClienteAsync)
            .WithSummary("Ventas por cliente del periodo (ranking por total facturado).")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/ventas-articulo", VentasArticuloAsync)
            .WithSummary("Ventas por artículo del periodo (unidades, ingresos y margen).")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/margen-cliente", MargenClienteAsync)
            .WithSummary("Rentabilidad por cliente del periodo (ingresos, coste y margen en importe y %).")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/margen-comercial", MargenComercialAsync)
            .WithSummary("Rentabilidad por comercial del periodo (ingresos, coste y margen en importe y %).")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/cuadro-mando-comercial", CuadroMandoComercialAsync)
            .WithSummary("Cuadro de mando comercial: KPIs, embudo presupuesto→pedido→albarán→factura y rankings.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/compras-proveedor", ComprasProveedorAsync)
            .WithSummary("Compras/gastos por proveedor del periodo.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/rotacion-stock", RotacionStockAsync)
            .WithSummary("Rotación de existencias: unidades vendidas frente a stock y días de cobertura.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/comparativa-mensual", ComparativaMensualAsync)
            .WithSummary("Comparativa mes a mes del ejercicio: ventas, gastos y resultado.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/por-actividad", PorActividadAsync)
            .WithSummary("Ventas y compras (base imponible) segmentadas por actividad de negocio en un periodo.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/extracto-tercero", ExtractoTerceroAsync)
            .WithSummary("Extracto de cuenta de un cliente (facturas/cobros) o proveedor (gastos/pagos).")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/periodo-medio", PeriodoMedioAsync)
            .WithSummary("Periodo medio de cobro (DSO) y de pago (DPO) y ciclo de caja del periodo.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/abc", AnalisisAbcAsync)
            .WithSummary("Análisis ABC (Pareto) de clientes o artículos por contribución acumulada.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/comparativa-interanual", ComparativaInteranualAsync)
            .WithSummary("Comparativa interanual (YoY) de ventas: ejercicio frente al anterior, mes a mes.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/aging-cartera", AgingCarteraAsync)
            .WithSummary("Antigüedad de la cartera de cobro pendiente, por tramos de vencimiento.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/cartera-vencimientos", CarteraVencimientosAsync)
            .WithSummary("Cartera de cobro detallada por vencimientos (multiplazo), con días vencido y pendiente.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/cartera-pagos", CarteraPagosAsync)
            .WithSummary("Cartera de pago por vencimientos de los gastos registrados (multiplazo), con días vencido y pendiente; ?proveedorId= la limita a un proveedor.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/comisiones", ComisionesAsync)
            .WithSummary("Liquidación de comisiones de comerciales en un periodo (factura → cliente → comercial).")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/sii", SiiAsync)
            .WithSummary("Genera el XML del SII (libro de facturas emitidas o recibidas) de un mes.")
            .RequierePermiso(Permisos.DatosExportar);

        informes.MapPost("/pdf", PdfAsync)
            .WithSummary("Genera un PDF A4 del informe tabular recibido, con la cabecera y el pie de la empresa.")
            .RequierePermiso(Permisos.DatosExportar);

        informes.MapPost("/pdf/email", EnviarPdfAsync)
            .WithSummary("Genera el PDF del informe y lo envía por correo como adjunto (identidad y firma de la empresa).")
            .RequierePermiso(Permisos.DatosExportar);

        return rutas;
    }

    /// <summary>Columna de un informe para imprimir: título y si es numérica.</summary>
    public sealed record ColumnaInformePeticion(string Titulo, bool Numerica = false);

    /// <summary>Petición para generar el PDF de un informe tabular (celdas ya formateadas).</summary>
    public sealed record InformePdfPeticion(
        string Titulo,
        string? Subtitulo,
        IReadOnlyList<ColumnaInformePeticion> Columnas,
        IReadOnlyList<IReadOnlyList<string>> Filas,
        IReadOnlyList<string>? Totales,
        IReadOnlyList<string>? Estilos = null);

    /// <summary>Petición para enviar un informe por correo: destinatario, asunto/cuerpo opcionales y el informe.</summary>
    public sealed record EnviarInformePeticion(string Email, string? Asunto, string? Cuerpo, InformePdfPeticion Informe);

    private static AlxorCore.Documentos.Aplicacion.InformePdf AInformePdf(InformePdfPeticion peticion) =>
        new(
            peticion.Titulo,
            peticion.Subtitulo,
            (peticion.Columnas ?? Array.Empty<ColumnaInformePeticion>())
                .Select(c => new AlxorCore.Documentos.Aplicacion.InformePdfColumna(c.Titulo, c.Numerica)).ToList(),
            peticion.Filas ?? Array.Empty<IReadOnlyList<string>>(),
            peticion.Totales,
            peticion.Estilos);

    private static async Task<IResult> PdfAsync(InformePdfPeticion peticion, IContextoEmpresa contexto, AlxorCore.Documentos.Aplicacion.GenerarPdfInforme caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, AInformePdf(peticion), ct).ConfigureAwait(false);
        return resultado.EsCorrecto
            ? Results.File(resultado.Valor.Contenido, "application/pdf", resultado.Valor.NombreArchivo)
            : ResultadosHttp.AProblema(resultado.Error);
    }

    private static async Task<IResult> EnviarPdfAsync(EnviarInformePeticion peticion, IContextoEmpresa contexto, AlxorCore.Documentos.Aplicacion.EnviarInformePorEmail caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (peticion.Informe is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("informe.requerido", "Falta el informe a enviar."));
        }

        var comando = new AlxorCore.Documentos.Aplicacion.EnviarInformeComando(
            peticion.Email ?? string.Empty, AInformePdf(peticion.Informe), peticion.Asunto, peticion.Cuerpo);
        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return resultado.ASinContenido();
    }

    private static async Task<IResult> SiiAsync(
        IContextoEmpresa contexto, GenerarSii caso, CancellationToken ct,
        TipoLibroSii tipo = TipoLibroSii.Emitidas, int? ejercicio = null, int periodo = 1)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var anio = ejercicio ?? DateTime.UtcNow.Year;
        var resultado = await caso.EjecutarAsync(contexto.EmpresaId.Value, tipo, anio, periodo, ct).ConfigureAwait(false);
        if (resultado.EsFallo)
        {
            return ResultadosHttp.AProblema(resultado.Error);
        }

        var nombre = $"sii-{(tipo == TipoLibroSii.Emitidas ? "emitidas" : "recibidas")}-{anio}-{periodo:D2}.xml";
        return Results.File(System.Text.Encoding.UTF8.GetBytes(resultado.Valor), "application/xml", nombre);
    }

    private static async Task<IResult> DashboardAsync(IContextoEmpresa contexto, ObtenerDashboard caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> LibroIvaAsync(
        IContextoEmpresa contexto, GenerarLibroIva caso, CancellationToken ct,
        TipoLibroIva tipo = TipoLibroIva.Repercutido, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var (d, h) = RangoPorDefecto(desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, tipo, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> LibroIvaCsvAsync(
        IContextoEmpresa contexto, GenerarLibroIva caso, CancellationToken ct,
        TipoLibroIva tipo = TipoLibroIva.Repercutido, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var (d, h) = RangoPorDefecto(desde, hasta);
        var libro = await caso.EjecutarAsync(contexto.EmpresaId.Value, tipo, d, h, ct).ConfigureAwait(false);
        var csv = ExportadorLibroIvaCsv.Generar(libro);
        var bytes = Encoding.UTF8.GetBytes(csv);
        return Results.File(bytes, "text/csv", $"libro-iva-{tipo}-{d:yyyyMMdd}-{h:yyyyMMdd}.csv");
    }

    private static async Task<IResult> ResumenTrimestralAsync(
        IContextoEmpresa contexto, GenerarResumenesFiscales caso, CancellationToken ct,
        int? anio = null, int trimestre = 1)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (trimestre is < 1 or > 4)
        {
            return ResultadosHttp.AProblema(Error.Validacion("trimestre.invalido", "El trimestre debe estar entre 1 y 4."));
        }

        var ejercicio = anio ?? DateTime.UtcNow.Year;
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ejercicio, trimestre, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> DeclaracionAnualAsync(
        IContextoEmpresa contexto, GenerarDeclaracionAnual caso, CancellationToken ct, int? anio = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var ejercicio = anio ?? DateTime.UtcNow.Year;
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ejercicio, ct).ConfigureAwait(false));
    }

    private static IResult CsvFile(string csv, string nombre)
        => Results.File(Encoding.UTF8.GetBytes(csv), "text/csv", nombre);

    private static async Task<IResult> Modelo303CsvAsync(
        IContextoEmpresa contexto, GenerarResumenesFiscales caso, CancellationToken ct, int? anio = null, int trimestre = 1)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (trimestre is < 1 or > 4)
        {
            return ResultadosHttp.AProblema(Error.Validacion("trimestre.invalido", "El trimestre debe estar entre 1 y 4."));
        }

        var ejercicio = anio ?? DateTime.UtcNow.Year;
        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, ejercicio, trimestre, ct).ConfigureAwait(false);
        return CsvFile(ExportadorModelosCsv.Modelo303(r.Modelo303), $"modelo-303-{ejercicio}-{trimestre}T.csv");
    }

    private static async Task<IResult> Modelo390CsvAsync(
        IContextoEmpresa contexto, GenerarDeclaracionAnual caso, CancellationToken ct, int? anio = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var ejercicio = anio ?? DateTime.UtcNow.Year;
        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, ejercicio, ct).ConfigureAwait(false);
        return CsvFile(ExportadorModelosCsv.Modelo390(r.Modelo390), $"modelo-390-{ejercicio}.csv");
    }

    private static async Task<IResult> Modelo111CsvAsync(
        IContextoEmpresa contexto, GenerarRetencionesIrpf caso, CancellationToken ct, int? anio = null, int trimestre = 1)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (trimestre is < 1 or > 4)
        {
            return ResultadosHttp.AProblema(Error.Validacion("trimestre.invalido", "El trimestre debe estar entre 1 y 4."));
        }

        var ejercicio = anio ?? DateTime.UtcNow.Year;
        var m = await caso.Modelo111Async(contexto.EmpresaId.Value, ejercicio, trimestre, ct).ConfigureAwait(false);
        return CsvFile(ExportadorModelosCsv.Modelo111(m), $"modelo-111-{ejercicio}-{trimestre}T.csv");
    }

    private static async Task<IResult> Modelo349Async(
        IContextoEmpresa contexto, GenerarModelo349 caso, CancellationToken ct, int? anio = null, int trimestre = 1)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (trimestre is < 1 or > 4)
        {
            return ResultadosHttp.AProblema(Error.Validacion("trimestre.invalido", "El trimestre debe estar entre 1 y 4."));
        }

        var ejercicio = anio ?? DateTime.UtcNow.Year;
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ejercicio, trimestre, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> Modelo349FicheroAsync(
        IContextoEmpresa contexto, GenerarModelo349 caso, CancellationToken ct, int? anio = null, int trimestre = 1,
        string? justificante = null, string? sustituye = null, string? contacto = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (trimestre is < 1 or > 4)
        {
            return ResultadosHttp.AProblema(Error.Validacion("trimestre.invalido", "El trimestre debe estar entre 1 y 4."));
        }

        var ejercicio = anio ?? DateTime.UtcNow.Year;
        var presentacion = PresentacionAeat.Crear(FicheroModelo349.Modelo, ejercicio, trimestre, justificante, sustituye, contacto);
        if (presentacion.EsFallo)
        {
            return ResultadosHttp.AProblema(presentacion.Error);
        }

        var bytes = await caso.FicheroAsync(contexto.EmpresaId.Value, ejercicio, trimestre, presentacion.Valor, ct).ConfigureAwait(false);
        if (bytes is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("modelo349.sin_datos", "No hay operaciones intracomunitarias en ese periodo (clientes/proveedores con NIF-IVA)."));
        }

        return Results.File(bytes, "text/plain", $"modelo-349-{ejercicio}-{trimestre}T.txt");
    }

    private static async Task<IResult> Modelo347FicheroAsync(
        IContextoEmpresa contexto, GenerarDeclaracionAnual caso, CancellationToken ct, int? anio = null,
        string? justificante = null, string? sustituye = null, string? contacto = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var ejercicio = anio ?? DateTime.UtcNow.Year;
        var presentacion = PresentacionAeat.Crear(FicheroModelo347.Modelo, ejercicio, 0, justificante, sustituye, contacto);
        if (presentacion.EsFallo)
        {
            return ResultadosHttp.AProblema(presentacion.Error);
        }

        var bytes = await caso.FicheroModelo347Async(contexto.EmpresaId.Value, ejercicio, presentacion.Valor, ct).ConfigureAwait(false);
        if (bytes is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("modelo347.sin_datos", "No hay terceros con NIF que superen el umbral del modelo 347 en ese ejercicio."));
        }

        return Results.File(bytes, "text/plain", $"modelo-347-{ejercicio}.txt");
    }

    private static async Task<IResult> Modelo115Async(
        IContextoEmpresa contexto, GenerarRetencionesIrpf caso, CancellationToken ct, int? anio = null, int trimestre = 1)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (trimestre is < 1 or > 4)
        {
            return ResultadosHttp.AProblema(Error.Validacion("trimestre.invalido", "El trimestre debe estar entre 1 y 4."));
        }

        var ejercicio = anio ?? DateTime.UtcNow.Year;
        return Results.Ok(await caso.Modelo115Async(contexto.EmpresaId.Value, ejercicio, trimestre, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> Modelo115CsvAsync(
        IContextoEmpresa contexto, GenerarRetencionesIrpf caso, CancellationToken ct, int? anio = null, int trimestre = 1)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (trimestre is < 1 or > 4)
        {
            return ResultadosHttp.AProblema(Error.Validacion("trimestre.invalido", "El trimestre debe estar entre 1 y 4."));
        }

        var ejercicio = anio ?? DateTime.UtcNow.Year;
        var m = await caso.Modelo115Async(contexto.EmpresaId.Value, ejercicio, trimestre, ct).ConfigureAwait(false);
        return CsvFile(ExportadorModelosCsv.Modelo115(m), $"modelo-115-{ejercicio}-{trimestre}T.csv");
    }

    private static async Task<IResult> Modelo111Async(
        IContextoEmpresa contexto, GenerarRetencionesIrpf caso, CancellationToken ct, int? anio = null, int trimestre = 1)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (trimestre is < 1 or > 4)
        {
            return ResultadosHttp.AProblema(Error.Validacion("trimestre.invalido", "El trimestre debe estar entre 1 y 4."));
        }

        var ejercicio = anio ?? DateTime.UtcNow.Year;
        return Results.Ok(await caso.Modelo111Async(contexto.EmpresaId.Value, ejercicio, trimestre, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> Modelo190Async(
        IContextoEmpresa contexto, GenerarRetencionesIrpf caso, CancellationToken ct, int? anio = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var ejercicio = anio ?? DateTime.UtcNow.Year;
        return Results.Ok(await caso.Modelo190Async(contexto.EmpresaId.Value, ejercicio, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> Modelo190FicheroAsync(
        IContextoEmpresa contexto, GenerarRetencionesIrpf caso, CancellationToken ct, int? anio = null,
        string? justificante = null, string? sustituye = null, string? contacto = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var ejercicio = anio ?? DateTime.UtcNow.Year;
        var presentacion = PresentacionAeat.Crear(FicheroModelo190.Modelo, ejercicio, 0, justificante, sustituye, contacto);
        if (presentacion.EsFallo)
        {
            return ResultadosHttp.AProblema(presentacion.Error);
        }

        var bytes = await caso.FicheroModelo190Async(contexto.EmpresaId.Value, ejercicio, presentacion.Valor, ct).ConfigureAwait(false);
        if (bytes is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("modelo190.sin_datos", "No hay perceptores con NIF para declarar en el modelo 190 de ese ejercicio."));
        }

        return Results.File(bytes, "text/plain", $"modelo-190-{ejercicio}.txt");
    }

    private static async Task<IResult> BeneficioAsync(
        IContextoEmpresa contexto, GenerarBeneficio caso, CancellationToken ct,
        DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var (d, h) = RangoPorDefecto(desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CierreCajaAsync(
        IContextoEmpresa contexto, GenerarCierreCaja caso, CancellationToken ct, DateOnly? dia = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var d = dia ?? DateOnly.FromDateTime(DateTime.UtcNow);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> VentasClienteAsync(IContextoEmpresa contexto, GenerarVentasPorCliente caso, CancellationToken ct, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> VentasArticuloAsync(IContextoEmpresa contexto, GenerarVentasPorArticulo caso, CancellationToken ct, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> MargenClienteAsync(IContextoEmpresa contexto, GenerarMargenPorCliente caso, CancellationToken ct, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> MargenComercialAsync(IContextoEmpresa contexto, GenerarMargenPorComercial caso, CancellationToken ct, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CuadroMandoComercialAsync(IContextoEmpresa contexto, GenerarCuadroMandoComercial caso, CancellationToken ct, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ComprasProveedorAsync(IContextoEmpresa contexto, GenerarComprasPorProveedor caso, CancellationToken ct, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> RotacionStockAsync(IContextoEmpresa contexto, GenerarRotacionStock caso, CancellationToken ct, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ComparativaInteranualAsync(IContextoEmpresa contexto, GenerarComparativaInteranual caso, CancellationToken ct, int? anio = null)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var ejercicio = anio ?? DateTime.UtcNow.Year;
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ejercicio, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ComparativaMensualAsync(IContextoEmpresa contexto, GenerarComparativaMensual caso, CancellationToken ct, int? anio = null)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var ejercicio = anio ?? DateTime.UtcNow.Year;
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ejercicio, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> PorActividadAsync(IContextoEmpresa contexto, GenerarInformePorActividad caso, DateOnly? desde, DateOnly? hasta, CancellationToken ct)
    {
        if (contexto.EmpresaId is null || contexto.GrupoId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, contexto.GrupoId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ExtractoTerceroAsync(IContextoEmpresa contexto, GenerarExtractoTercero caso, string tipo, Guid terceroId, DateOnly? desde, DateOnly? hasta, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, tipo, terceroId, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> PeriodoMedioAsync(
        IContextoEmpresa contexto, GenerarPeriodoMedio caso, CancellationToken ct,
        DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var (d, h) = RangoPorDefecto(desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> AnalisisAbcAsync(
        IContextoEmpresa contexto, GenerarAnalisisAbc caso, CancellationToken ct,
        string? dimension = null, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var (d, h) = RangoPorDefecto(desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, dimension ?? "clientes", d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> AgingCarteraAsync(IContextoEmpresa contexto, GenerarAgingCartera caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CarteraVencimientosAsync(IContextoEmpresa contexto, GenerarCarteraVencimientos caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CarteraPagosAsync(IContextoEmpresa contexto, GenerarCarteraPagos caso, Guid? proveedorId, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, proveedorId, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ComisionesAsync(IContextoEmpresa contexto, GenerarComisionesComerciales caso, CancellationToken ct, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null || contexto.GrupoId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, contexto.GrupoId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static (DateOnly Desde, DateOnly Hasta) RangoPorDefecto(DateOnly? desde, DateOnly? hasta)
    {
        // Por defecto, el año en curso del rango indicado (o de 'hasta').
        var h = hasta ?? (desde is { } dd ? new DateOnly(dd.Year, 12, 31) : new DateOnly(DateTime.UtcNow.Year, 12, 31));
        var d = desde ?? new DateOnly(h.Year, 1, 1);
        return (d, h);
    }
}
