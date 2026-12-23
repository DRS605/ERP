using System.Security.Claims;
using System.Text;
using AlxorCore.Api.Comun;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Seguridad;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.CasosDeUso;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Dominio;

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
            .WithSummary("Libro de IVA (repercutido o soportado) de un periodo; con impuesto=IGIC, el del IGIC.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/libro-iva/csv", LibroIvaCsvAsync)
            .WithSummary("Exporta el libro de IVA a CSV para la gestoría.")
            .RequierePermiso(Permisos.DatosExportar);

        informes.MapGet("/resumen-trimestral", ResumenTrimestralAsync)
            .WithSummary("Resúmenes fiscales del trimestre: modelo 303 (IVA), modelo 130 (IRPF) y, si lo hay, IGIC.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/declaracion-anual", DeclaracionAnualAsync)
            .WithSummary("Declaraciones anuales: modelo 390 (resumen IVA) y modelo 347 (operaciones con terceros).")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/igic/csv", IgicCsvAsync)
            .WithSummary("Exporta a CSV la liquidación del IGIC de un trimestre (modelo 420) o, sin trimestre, del año (modelo 425).")
            .RequierePermiso(Permisos.DatosExportar);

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

        informes.MapGet("/riesgo-clientes", RiesgoClientesAsync)
            .WithSummary("Informe de riesgo de clientes con filtros (comercial, zona, tipo, estado, vencido, límite, bloqueos, bajas), agrupación y orden.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/riesgo-clientes/pdf", RiesgoClientesPdfAsync)
            .WithSummary("Impreso del informe de riesgo de clientes con los mismos filtros.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/riesgo-clientes/csv", RiesgoClientesCsvAsync)
            .WithSummary("Exporta el informe de riesgo de clientes a CSV (hoja de cálculo).")
            .RequierePermiso(Permisos.DatosExportar);

        informes.MapGet("/terceros", ListadoTercerosAsync)
            .WithSummary("Listado de clientes, proveedores o acreedores con filtros (texto, comercial, zona, tipo, provincia, país, códigos postales, alta, estado, potenciales, tipo de acreedor, bloqueos, email), agrupación y orden.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/terceros/pdf", ListadoTercerosPdfAsync)
            .WithSummary("Impreso del listado de terceros con los mismos filtros.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/terceros/detalle/pdf", DetalleTercerosPdfAsync)
            .WithSummary("Detalle de datos de los terceros del listado: la ficha completa de cada uno (?unaPorPagina=true, una por página).")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/terceros/csv", ListadoTercerosCsvAsync)
            .WithSummary("Exporta el listado de terceros a CSV (hoja de cálculo o combinación de correspondencia).")
            .RequierePermiso(Permisos.DatosExportar);

        informes.MapGet("/terceros/etiquetas/formatos", () => Results.Ok(AlxorCore.Documentos.Aplicacion.FormatosEtiquetas.Todos))
            .WithSummary("Formatos de hojas A4 de etiquetas adhesivas (medida, columnas, filas, márgenes).")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/terceros/etiquetas", EtiquetasTercerosAsync)
            .WithSummary("Etiquetas de correspondencia de los terceros del listado (mismos filtros): las que salen, las hojas y los que no tienen dirección.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/terceros/etiquetas/pdf", EtiquetasTercerosPdfAsync)
            .WithSummary("Imprime las etiquetas en hojas A4 (?formato, direccion=fiscal|envio, conContacto, nombreComercial, posicion, copias).")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/terceros/mailing", MailingTercerosAsync)
            .WithSummary("Destinatarios de un mailing a los terceros del listado: solo los que aceptan comunicaciones comerciales (art. 21 LSSI), con email y sin repetir.")
            .RequierePermiso(Permisos.InformeLeer);

        informes.MapGet("/terceros/mailing/csv", MailingTercerosCsvAsync)
            .WithSummary("Exporta los destinatarios del mailing a CSV para combinar correspondencia.")
            .RequierePermiso(Permisos.DatosExportar);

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
        IContextoEmpresa contexto, IReloj reloj, GenerarSii caso, CancellationToken ct,
        TipoLibroSii tipo = TipoLibroSii.Emitidas, int? ejercicio = null, int periodo = 1)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var anio = ejercicio ?? reloj.Hoy.Year;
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
        IContextoEmpresa contexto, IReloj reloj, GenerarLibroIva caso, CancellationToken ct,
        TipoLibroIva tipo = TipoLibroIva.Repercutido, DateOnly? desde = null, DateOnly? hasta = null, string? impuesto = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var (d, h) = RangoPorDefecto(reloj, desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, tipo, d, h, Impuesto.EsIgic(impuesto), ct).ConfigureAwait(false));
    }

    private static async Task<IResult> LibroIvaCsvAsync(
        IContextoEmpresa contexto, IReloj reloj, GenerarLibroIva caso, CancellationToken ct,
        TipoLibroIva tipo = TipoLibroIva.Repercutido, DateOnly? desde = null, DateOnly? hasta = null, string? impuesto = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var (d, h) = RangoPorDefecto(reloj, desde, hasta);
        var libro = await caso.EjecutarAsync(contexto.EmpresaId.Value, tipo, d, h, Impuesto.EsIgic(impuesto), ct).ConfigureAwait(false);
        var csv = ExportadorLibroIvaCsv.Generar(libro);
        var bytes = Encoding.UTF8.GetBytes(csv);
        return Results.File(bytes, "text/csv", $"libro-{libro.Impuesto.ToLowerInvariant()}-{tipo}-{d:yyyyMMdd}-{h:yyyyMMdd}.csv");
    }

    private static async Task<IResult> ResumenTrimestralAsync(
        IContextoEmpresa contexto, IReloj reloj, GenerarResumenesFiscales caso, CancellationToken ct,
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

        var ejercicio = anio ?? reloj.Hoy.Year;
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ejercicio, trimestre, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> DeclaracionAnualAsync(
        IContextoEmpresa contexto, IReloj reloj, GenerarDeclaracionAnual caso, CancellationToken ct, int? anio = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var ejercicio = anio ?? reloj.Hoy.Year;
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ejercicio, ct).ConfigureAwait(false));
    }

    private static IResult CsvFile(string csv, string nombre)
        => Results.File(Encoding.UTF8.GetBytes(csv), "text/csv", nombre);

    private static async Task<IResult> Modelo303CsvAsync(
        IContextoEmpresa contexto, IReloj reloj, GenerarResumenesFiscales caso, CancellationToken ct, int? anio = null, int trimestre = 1)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (trimestre is < 1 or > 4)
        {
            return ResultadosHttp.AProblema(Error.Validacion("trimestre.invalido", "El trimestre debe estar entre 1 y 4."));
        }

        var ejercicio = anio ?? reloj.Hoy.Year;
        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, ejercicio, trimestre, ct).ConfigureAwait(false);
        return CsvFile(ExportadorModelosCsv.Modelo303(r.Modelo303), $"modelo-303-{ejercicio}-{trimestre}T.csv");
    }

    private static async Task<IResult> IgicCsvAsync(
        IContextoEmpresa contexto, IReloj reloj, GenerarResumenesFiscales trimestral, GenerarDeclaracionAnual anual, CancellationToken ct, int? anio = null, int? trimestre = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var ejercicio = anio ?? reloj.Hoy.Year;
        switch (trimestre)
        {
            case null:
                var delAnio = await anual.EjecutarAsync(contexto.EmpresaId.Value, ejercicio, ct).ConfigureAwait(false);
                return CsvFile(ExportadorModelosCsv.Igic(delAnio.Igic, "Modelo 425", $"{ejercicio}"), $"igic-{ejercicio}.csv");
            case >= 1 and <= 4:
                var delTrimestre = await trimestral.EjecutarAsync(contexto.EmpresaId.Value, ejercicio, trimestre.Value, ct).ConfigureAwait(false);
                return CsvFile(ExportadorModelosCsv.Igic(delTrimestre.Igic, "Modelo 420", $"{ejercicio} · {trimestre}T"), $"igic-{ejercicio}-{trimestre}T.csv");
            default:
                return ResultadosHttp.AProblema(Error.Validacion("trimestre.invalido", "El trimestre debe estar entre 1 y 4."));
        }
    }

    private static async Task<IResult> Modelo390CsvAsync(
        IContextoEmpresa contexto, IReloj reloj, GenerarDeclaracionAnual caso, CancellationToken ct, int? anio = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var ejercicio = anio ?? reloj.Hoy.Year;
        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, ejercicio, ct).ConfigureAwait(false);
        return CsvFile(ExportadorModelosCsv.Modelo390(r.Modelo390), $"modelo-390-{ejercicio}.csv");
    }

    private static async Task<IResult> Modelo111CsvAsync(
        IContextoEmpresa contexto, IReloj reloj, GenerarRetencionesIrpf caso, CancellationToken ct, int? anio = null, int trimestre = 1)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (trimestre is < 1 or > 4)
        {
            return ResultadosHttp.AProblema(Error.Validacion("trimestre.invalido", "El trimestre debe estar entre 1 y 4."));
        }

        var ejercicio = anio ?? reloj.Hoy.Year;
        var m = await caso.Modelo111Async(contexto.EmpresaId.Value, ejercicio, trimestre, ct).ConfigureAwait(false);
        return CsvFile(ExportadorModelosCsv.Modelo111(m), $"modelo-111-{ejercicio}-{trimestre}T.csv");
    }

    private static async Task<IResult> Modelo349Async(
        IContextoEmpresa contexto, IReloj reloj, GenerarModelo349 caso, CancellationToken ct, int? anio = null, int trimestre = 1)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (trimestre is < 1 or > 4)
        {
            return ResultadosHttp.AProblema(Error.Validacion("trimestre.invalido", "El trimestre debe estar entre 1 y 4."));
        }

        var ejercicio = anio ?? reloj.Hoy.Year;
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ejercicio, trimestre, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> Modelo349FicheroAsync(
        IContextoEmpresa contexto, IReloj reloj, GenerarModelo349 caso, CancellationToken ct, int? anio = null, int trimestre = 1,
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

        var ejercicio = anio ?? reloj.Hoy.Year;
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
        IContextoEmpresa contexto, IReloj reloj, GenerarDeclaracionAnual caso, CancellationToken ct, int? anio = null,
        string? justificante = null, string? sustituye = null, string? contacto = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var ejercicio = anio ?? reloj.Hoy.Year;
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
        IContextoEmpresa contexto, IReloj reloj, GenerarRetencionesIrpf caso, CancellationToken ct, int? anio = null, int trimestre = 1)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (trimestre is < 1 or > 4)
        {
            return ResultadosHttp.AProblema(Error.Validacion("trimestre.invalido", "El trimestre debe estar entre 1 y 4."));
        }

        var ejercicio = anio ?? reloj.Hoy.Year;
        return Results.Ok(await caso.Modelo115Async(contexto.EmpresaId.Value, ejercicio, trimestre, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> Modelo115CsvAsync(
        IContextoEmpresa contexto, IReloj reloj, GenerarRetencionesIrpf caso, CancellationToken ct, int? anio = null, int trimestre = 1)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (trimestre is < 1 or > 4)
        {
            return ResultadosHttp.AProblema(Error.Validacion("trimestre.invalido", "El trimestre debe estar entre 1 y 4."));
        }

        var ejercicio = anio ?? reloj.Hoy.Year;
        var m = await caso.Modelo115Async(contexto.EmpresaId.Value, ejercicio, trimestre, ct).ConfigureAwait(false);
        return CsvFile(ExportadorModelosCsv.Modelo115(m), $"modelo-115-{ejercicio}-{trimestre}T.csv");
    }

    private static async Task<IResult> Modelo111Async(
        IContextoEmpresa contexto, IReloj reloj, GenerarRetencionesIrpf caso, CancellationToken ct, int? anio = null, int trimestre = 1)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (trimestre is < 1 or > 4)
        {
            return ResultadosHttp.AProblema(Error.Validacion("trimestre.invalido", "El trimestre debe estar entre 1 y 4."));
        }

        var ejercicio = anio ?? reloj.Hoy.Year;
        return Results.Ok(await caso.Modelo111Async(contexto.EmpresaId.Value, ejercicio, trimestre, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> Modelo190Async(
        IContextoEmpresa contexto, IReloj reloj, GenerarRetencionesIrpf caso, CancellationToken ct, int? anio = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var ejercicio = anio ?? reloj.Hoy.Year;
        return Results.Ok(await caso.Modelo190Async(contexto.EmpresaId.Value, ejercicio, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> Modelo190FicheroAsync(
        IContextoEmpresa contexto, IReloj reloj, GenerarRetencionesIrpf caso, CancellationToken ct, int? anio = null,
        string? justificante = null, string? sustituye = null, string? contacto = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var ejercicio = anio ?? reloj.Hoy.Year;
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
        IContextoEmpresa contexto, IReloj reloj, GenerarBeneficio caso, CancellationToken ct,
        DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var (d, h) = RangoPorDefecto(reloj, desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CierreCajaAsync(
        IContextoEmpresa contexto, IReloj reloj, GenerarCierreCaja caso, CancellationToken ct, DateOnly? dia = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var d = dia ?? reloj.Hoy;
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> VentasClienteAsync(IContextoEmpresa contexto, IReloj reloj, GenerarVentasPorCliente caso, CancellationToken ct, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(reloj, desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> VentasArticuloAsync(IContextoEmpresa contexto, IReloj reloj, GenerarVentasPorArticulo caso, CancellationToken ct, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(reloj, desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> MargenClienteAsync(IContextoEmpresa contexto, IReloj reloj, GenerarMargenPorCliente caso, CancellationToken ct, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(reloj, desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> MargenComercialAsync(IContextoEmpresa contexto, IReloj reloj, GenerarMargenPorComercial caso, CancellationToken ct, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(reloj, desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> CuadroMandoComercialAsync(IContextoEmpresa contexto, IReloj reloj, GenerarCuadroMandoComercial caso, CancellationToken ct, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(reloj, desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ComprasProveedorAsync(IContextoEmpresa contexto, IReloj reloj, GenerarComprasPorProveedor caso, CancellationToken ct, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(reloj, desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> RotacionStockAsync(IContextoEmpresa contexto, IReloj reloj, GenerarRotacionStock caso, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, CancellationToken ct, DateOnly? desde = null,
        DateOnly? hasta = null)
    {
        if (contexto is not { EmpresaId: { } empresaId, GrupoId: { } grupoId }) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(reloj, desde, hasta);
        var actividades = await EndpointsCatalogo.ActividadesArticulosAsync(usuario, visibilidad, ct).ConfigureAwait(false);
        return Results.Ok(await caso.EjecutarAsync(empresaId, grupoId, d, h, actividades, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ComparativaInteranualAsync(IContextoEmpresa contexto, IReloj reloj, GenerarComparativaInteranual caso, CancellationToken ct, int? anio = null)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var ejercicio = anio ?? reloj.Hoy.Year;
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ejercicio, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ComparativaMensualAsync(IContextoEmpresa contexto, IReloj reloj, GenerarComparativaMensual caso, CancellationToken ct, int? anio = null)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var ejercicio = anio ?? reloj.Hoy.Year;
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, ejercicio, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> PorActividadAsync(IContextoEmpresa contexto, IReloj reloj, GenerarInformePorActividad caso, DateOnly? desde, DateOnly? hasta, CancellationToken ct)
    {
        if (contexto.EmpresaId is null || contexto.GrupoId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(reloj, desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, contexto.GrupoId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> ExtractoTerceroAsync(IContextoEmpresa contexto, IReloj reloj, GenerarExtractoTercero caso, string tipo, Guid terceroId, DateOnly? desde, DateOnly? hasta, CancellationToken ct)
    {
        if (contexto.EmpresaId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(reloj, desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, tipo, terceroId, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> PeriodoMedioAsync(
        IContextoEmpresa contexto, IReloj reloj, GenerarPeriodoMedio caso, CancellationToken ct,
        DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var (d, h) = RangoPorDefecto(reloj, desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> AnalisisAbcAsync(
        IContextoEmpresa contexto, IReloj reloj, GenerarAnalisisAbc caso, CancellationToken ct,
        string? dimension = null, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var (d, h) = RangoPorDefecto(reloj, desde, hasta);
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

    /// <summary>Filtros del informe de riesgo tal como llegan en la consulta.</summary>
    internal sealed record FiltroRiesgoConsulta(
        string? Comercial, string? Zona, string? Tipo, string? Estados, bool? SoloVencido, bool? SoloLimite, bool? SoloBloqueados,
        bool? Bajas, decimal? RiesgoMinimo, int? DiasMinimo, string? Agrupar, string? Orden);

    /// <summary>Convierte la consulta en el filtro del informe; «sin» en comercial, zona o tipo pide los no asignados.</summary>
    internal static Resultado<FiltroInformeRiesgo> FiltroRiesgo(FiltroRiesgoConsulta q)
    {
        static bool Id(string? texto, out Guid? id)
        {
            id = null;
            if (string.IsNullOrWhiteSpace(texto))
            {
                return true;
            }

            if (texto.Trim().Equals(FiltroInformeRiesgo.SinAsignar, StringComparison.OrdinalIgnoreCase))
            {
                id = Guid.Empty;
                return true;
            }

            if (Guid.TryParse(texto, out var g) && g != Guid.Empty)
            {
                id = g;
                return true;
            }

            return false;
        }

        if (!Id(q.Comercial, out var comercial))
        {
            return Resultado.Fallo<FiltroInformeRiesgo>(Error.Validacion("informe.comercial_invalido", "El comercial del filtro no es válido."));
        }

        if (!Id(q.Zona, out var zona))
        {
            return Resultado.Fallo<FiltroInformeRiesgo>(Error.Validacion("informe.zona_invalida", "La zona del filtro no es válida."));
        }

        var estados = new List<AlxorCore.Tesoreria.Aplicacion.EstadoRiesgo>();
        foreach (var e in (q.Estados ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!Enum.TryParse<AlxorCore.Tesoreria.Aplicacion.EstadoRiesgo>(e, true, out var estado) || !Enum.IsDefined(estado) || int.TryParse(e, out _))
            {
                return Resultado.Fallo<FiltroInformeRiesgo>(Error.Validacion("informe.estado_invalido", $"«{e}» no es un estado de riesgo (Superado, CercaDelLimite, Holgado o SinLimite)."));
            }

            estados.Add(estado);
        }

        var agrupar = AgrupacionRiesgo.Ninguna;
        if (!string.IsNullOrWhiteSpace(q.Agrupar)
            && (!Enum.TryParse(q.Agrupar, true, out agrupar) || !Enum.IsDefined(agrupar) || int.TryParse(q.Agrupar, out _)))
        {
            return Resultado.Fallo<FiltroInformeRiesgo>(Error.Validacion("informe.agrupacion_invalida", "Agrupa por comercial, zona, tipo, estado o ninguna."));
        }

        var orden = OrdenRiesgo.Consumo;
        if (!string.IsNullOrWhiteSpace(q.Orden)
            && (!Enum.TryParse(q.Orden, true, out orden) || !Enum.IsDefined(orden) || int.TryParse(q.Orden, out _)))
        {
            return Resultado.Fallo<FiltroInformeRiesgo>(Error.Validacion("informe.orden_invalido", "Ordena por consumo, riesgo, vencido, antiguedad, nombre o codigo."));
        }

        if (q.RiesgoMinimo is < 0m || q.DiasMinimo is < 0)
        {
            return Resultado.Fallo<FiltroInformeRiesgo>(Error.Validacion("informe.minimo_invalido", "El riesgo y los días mínimos no pueden ser negativos."));
        }

        return Resultado.Ok(new FiltroInformeRiesgo(
            comercial, zona, string.IsNullOrWhiteSpace(q.Tipo) ? null : q.Tipo.Trim(), estados.Distinct().ToList(),
            q.SoloVencido ?? false, q.SoloLimite ?? false, q.SoloBloqueados ?? false, q.Bajas ?? false, q.RiesgoMinimo, q.DiasMinimo, agrupar, orden));
    }

    private static async Task<Resultado<InformeRiesgoClientesDto>> InformeRiesgoAsync(
        FiltroRiesgoConsulta q, IContextoEmpresa contexto, ConsultarInformeRiesgoClientes caso, CancellationToken ct)
    {
        if (contexto.EmpresaId is null || contexto.GrupoId is null)
        {
            return Resultado.Fallo<InformeRiesgoClientesDto>(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var filtro = FiltroRiesgo(q);
        return filtro.EsFallo
            ? Resultado.Fallo<InformeRiesgoClientesDto>(filtro.Error)
            : Resultado.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, contexto.GrupoId.Value, filtro.Valor, ct).ConfigureAwait(false));
    }

    private static async Task<IResult> RiesgoClientesAsync([AsParameters] FiltroRiesgoConsulta q, IContextoEmpresa contexto, ConsultarInformeRiesgoClientes caso, CancellationToken ct)
    {
        var informe = await InformeRiesgoAsync(q, contexto, caso, ct).ConfigureAwait(false);
        return informe.EsCorrecto ? Results.Ok(informe.Valor) : ResultadosHttp.AProblema(informe.Error);
    }

    private static async Task<IResult> RiesgoClientesPdfAsync([AsParameters] FiltroRiesgoConsulta q, IContextoEmpresa contexto, ConsultarInformeRiesgoClientes caso,
        AlxorCore.Documentos.Aplicacion.GenerarPdfInforme pdf, CancellationToken ct)
    {
        var informe = await InformeRiesgoAsync(q, contexto, caso, ct).ConfigureAwait(false);
        if (informe.EsFallo)
        {
            return ResultadosHttp.AProblema(informe.Error);
        }

        var documento = await pdf.EjecutarAsync(contexto.EmpresaId!.Value, ImpresoInformeRiesgo.Pdf(informe.Valor), ct).ConfigureAwait(false);
        return documento.EsCorrecto
            ? Results.File(documento.Valor.Contenido, "application/pdf", ImpresoInformeRiesgo.NombreArchivo(informe.Valor, "pdf"))
            : ResultadosHttp.AProblema(documento.Error);
    }

    private static async Task<IResult> RiesgoClientesCsvAsync([AsParameters] FiltroRiesgoConsulta q, IContextoEmpresa contexto, ConsultarInformeRiesgoClientes caso, CancellationToken ct)
    {
        var informe = await InformeRiesgoAsync(q, contexto, caso, ct).ConfigureAwait(false);
        return informe.EsCorrecto
            // Con BOM, para que Excel abra el UTF-8 con sus tildes al hacer doble clic.
            ? Results.File([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(ImpresoInformeRiesgo.Csv(informe.Valor))], "text/csv",
                ImpresoInformeRiesgo.NombreArchivo(informe.Valor, "csv"))
            : ResultadosHttp.AProblema(informe.Error);
    }

    /// <summary>Filtros del listado de terceros tal como llegan en la consulta.</summary>
    internal sealed record FiltroTercerosConsulta(
        string? Clase, string? Texto, string? Comercial, string? Zona, string? Tipo, string? Provincia, string? Pais,
        string? CpDesde, string? CpHasta, string? Estado, string? Potenciales, string? TipoAcreedor,
        DateOnly? AltaDesde, DateOnly? AltaHasta, bool? SoloBloqueados, bool? ConEmail, string? Agrupar, string? Orden, bool? UnaPorPagina,
        string? Comunicaciones);

    /// <summary>Opciones de las etiquetas tal como llegan en la consulta.</summary>
    internal sealed record EtiquetasConsulta(string? Formato, string? Direccion, bool? ConContacto, bool? NombreComercial, int? Posicion, int? Copias);

    /// <summary>Convierte la consulta en el filtro del listado; «sin» en comercial, zona o tipo pide los no asignados.</summary>
    internal static Resultado<FiltroListadoTerceros> FiltroTerceros(FiltroTercerosConsulta q)
    {
        static bool Id(string? texto, out Guid? id)
        {
            id = null;
            if (string.IsNullOrWhiteSpace(texto))
            {
                return true;
            }

            if (texto.Trim().Equals(FiltroListadoTerceros.SinAsignar, StringComparison.OrdinalIgnoreCase))
            {
                id = Guid.Empty;
                return true;
            }

            if (Guid.TryParse(texto, out var g) && g != Guid.Empty)
            {
                id = g;
                return true;
            }

            return false;
        }

        // Un enumerado por su nombre (sin distinguir mayúsculas); los números no valen.
        static bool Opcion<T>(string? texto, T defecto, out T valor) where T : struct, Enum
        {
            valor = defecto;
            return string.IsNullOrWhiteSpace(texto)
                || (Enum.TryParse(texto.Trim(), true, out valor) && Enum.IsDefined(valor) && !int.TryParse(texto, out _));
        }

        if (!Opcion(q.Clase, ClaseListadoTerceros.Clientes, out var clase))
        {
            return Resultado.Fallo<FiltroListadoTerceros>(Error.Validacion("informe.clase_invalida", "Lista clientes, proveedores, acreedores o proveedoresYAcreedores."));
        }

        if (!Id(q.Comercial, out var comercial))
        {
            return Resultado.Fallo<FiltroListadoTerceros>(Error.Validacion("informe.comercial_invalido", "El comercial del filtro no es válido."));
        }

        if (!Id(q.Zona, out var zona))
        {
            return Resultado.Fallo<FiltroListadoTerceros>(Error.Validacion("informe.zona_invalida", "La zona del filtro no es válida."));
        }

        if (!Opcion(q.Estado, EstadoListadoTerceros.Alta, out var estado))
        {
            return Resultado.Fallo<FiltroListadoTerceros>(Error.Validacion("informe.estado_invalido", "El estado es alta, baja o todos."));
        }

        if (!Opcion(q.Potenciales, PotencialesListado.Incluir, out var potenciales))
        {
            return Resultado.Fallo<FiltroListadoTerceros>(Error.Validacion("informe.potenciales_invalido", "Los potenciales se incluyen, se excluyen o se listan solos (incluir, excluir o solo)."));
        }

        TipoAcreedor? tipoAcreedor = null;
        if (!string.IsNullOrWhiteSpace(q.TipoAcreedor))
        {
            if (!Opcion(q.TipoAcreedor, default(TipoAcreedor), out var t))
            {
                return Resultado.Fallo<FiltroListadoTerceros>(Error.Validacion("informe.tipo_acreedor_invalido", "El tipo de acreedor no existe."));
            }

            tipoAcreedor = t;
        }

        if (!Opcion(q.Agrupar, AgrupacionListadoTerceros.Ninguna, out var agrupar))
        {
            return Resultado.Fallo<FiltroListadoTerceros>(Error.Validacion("informe.agrupacion_invalida", "Agrupa por comercial, zona, tipo, provincia, país o ninguna."));
        }

        if (!Opcion(q.Orden, OrdenListadoTerceros.Nombre, out var orden))
        {
            return Resultado.Fallo<FiltroListadoTerceros>(Error.Validacion("informe.orden_invalido", "Ordena por nombre, código, código postal o población."));
        }

        ComunicacionesListado? comunicaciones = null;
        if (!string.IsNullOrWhiteSpace(q.Comunicaciones))
        {
            if (!Opcion(q.Comunicaciones, default(ComunicacionesListado), out var c))
            {
                return Resultado.Fallo<FiltroListadoTerceros>(Error.Validacion("informe.comunicaciones_invalido",
                    "Filtra las comunicaciones comerciales por acepta, sinIndicar, rechaza o noRechaza."));
            }

            comunicaciones = c;
        }

        static string? Texto(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
        var filtro = new FiltroListadoTerceros(clase, Texto(q.Texto), comercial, zona, Texto(q.Tipo), Texto(q.Provincia), Texto(q.Pais),
            Texto(q.CpDesde), Texto(q.CpHasta), estado, potenciales, tipoAcreedor, q.AltaDesde, q.AltaHasta,
            q.SoloBloqueados ?? false, q.ConEmail, agrupar, orden, comunicaciones);
        var valido = filtro.Validar();
        return valido.EsFallo ? Resultado.Fallo<FiltroListadoTerceros>(valido.Error) : Resultado.Ok(filtro);
    }

    // Filtro, permiso de ver esos terceros y actividades visibles del usuario en su área (ventas o compras).
    private static async Task<Resultado<(FiltroListadoTerceros Filtro, IReadOnlyCollection<Guid>? Actividades)>> PrepararTercerosAsync(
        FiltroTercerosConsulta q, IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, CancellationToken ct)
    {
        if (contexto.EmpresaId is null || contexto.GrupoId is null)
        {
            return Resultado.Fallo<(FiltroListadoTerceros, IReadOnlyCollection<Guid>?)>(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var filtro = FiltroTerceros(q);
        if (filtro.EsFallo)
        {
            return Resultado.Fallo<(FiltroListadoTerceros, IReadOnlyCollection<Guid>?)>(filtro.Error);
        }

        // El listado enseña los datos de contacto: hace falta poder ver esos terceros en su lista.
        var esClientes = filtro.Valor.EsDeClientes;
        if (!usuario.HasClaim(ClaimsAlxor.Permiso, esClientes ? Permisos.ClienteLeer : Permisos.CompraLeer))
        {
            return Resultado.Fallo<(FiltroListadoTerceros, IReadOnlyCollection<Guid>?)>(Error.Prohibido("informe.terceros_sin_permiso",
                esClientes ? "No tienes permiso para ver los clientes." : "No tienes permiso para ver los proveedores ni los acreedores."));
        }

        var usuarioId = usuario.ObtenerUsuarioId();
        var actividades = usuarioId is null ? null
            : await visibilidad.ActividadesPermitidasAsync(usuarioId.Value, esClientes ? AreaVisibilidad.Ventas : AreaVisibilidad.Compras, ct).ConfigureAwait(false);
        return Resultado.Ok<(FiltroListadoTerceros, IReadOnlyCollection<Guid>?)>((filtro.Valor, actividades));
    }

    private static async Task<Resultado<ListadoTercerosDto>> ListadoTercerosConsultaAsync(FiltroTercerosConsulta q, IContextoEmpresa contexto,
        ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, ConsultarListadoTerceros caso, CancellationToken ct)
    {
        var preparado = await PrepararTercerosAsync(q, contexto, usuario, visibilidad, ct).ConfigureAwait(false);
        return preparado.EsFallo
            ? Resultado.Fallo<ListadoTercerosDto>(preparado.Error)
            : await caso.EjecutarAsync(contexto.EmpresaId!.Value, contexto.GrupoId!.Value, preparado.Valor.Filtro, preparado.Valor.Actividades, ct).ConfigureAwait(false);
    }

    private static async Task<IResult> ListadoTercerosAsync([AsParameters] FiltroTercerosConsulta q, IContextoEmpresa contexto, ClaimsPrincipal usuario,
        IConsultaVisibilidad visibilidad, ConsultarListadoTerceros caso, CancellationToken ct)
    {
        var listado = await ListadoTercerosConsultaAsync(q, contexto, usuario, visibilidad, caso, ct).ConfigureAwait(false);
        return listado.EsCorrecto ? Results.Ok(listado.Valor) : ResultadosHttp.AProblema(listado.Error);
    }

    private static async Task<IResult> ListadoTercerosPdfAsync([AsParameters] FiltroTercerosConsulta q, IContextoEmpresa contexto, ClaimsPrincipal usuario,
        IConsultaVisibilidad visibilidad, ConsultarListadoTerceros caso, AlxorCore.Documentos.Aplicacion.GenerarPdfInforme pdf, CancellationToken ct)
    {
        var listado = await ListadoTercerosConsultaAsync(q, contexto, usuario, visibilidad, caso, ct).ConfigureAwait(false);
        if (listado.EsFallo)
        {
            return ResultadosHttp.AProblema(listado.Error);
        }

        var documento = await pdf.EjecutarAsync(contexto.EmpresaId!.Value, ImpresoListadoTerceros.Pdf(listado.Valor), ct).ConfigureAwait(false);
        return documento.EsCorrecto
            ? Results.File(documento.Valor.Contenido, "application/pdf", ImpresoListadoTerceros.NombreArchivo(listado.Valor, "pdf"))
            : ResultadosHttp.AProblema(documento.Error);
    }

    private static async Task<IResult> DetalleTercerosPdfAsync([AsParameters] FiltroTercerosConsulta q, IContextoEmpresa contexto, ClaimsPrincipal usuario,
        IConsultaVisibilidad visibilidad, ConsultarListadoTerceros caso, AlxorCore.Documentos.Aplicacion.GenerarPdfFicha pdf, CancellationToken ct)
    {
        var preparado = await PrepararTercerosAsync(q, contexto, usuario, visibilidad, ct).ConfigureAwait(false);
        if (preparado.EsFallo)
        {
            return ResultadosHttp.AProblema(preparado.Error);
        }

        var detalle = await caso.DetalleAsync(contexto.EmpresaId!.Value, contexto.GrupoId!.Value, preparado.Valor.Filtro, preparado.Valor.Actividades, ct)
            .ConfigureAwait(false);
        if (detalle.EsFallo)
        {
            return ResultadosHttp.AProblema(detalle.Error);
        }

        var libro = ImpresoListadoTerceros.Detalle(detalle.Valor.Listado, detalle.Valor.Detalles, q.UnaPorPagina ?? false);
        var documento = await pdf.LibroAsync(contexto.EmpresaId!.Value, libro, ct).ConfigureAwait(false);
        return documento.EsCorrecto
            ? Results.File(documento.Valor.Contenido, "application/pdf", documento.Valor.NombreArchivo)
            : ResultadosHttp.AProblema(documento.Error);
    }

    private static async Task<IResult> ListadoTercerosCsvAsync([AsParameters] FiltroTercerosConsulta q, IContextoEmpresa contexto, ClaimsPrincipal usuario,
        IConsultaVisibilidad visibilidad, ConsultarListadoTerceros caso, CancellationToken ct)
    {
        var listado = await ListadoTercerosConsultaAsync(q, contexto, usuario, visibilidad, caso, ct).ConfigureAwait(false);
        return listado.EsCorrecto
            // Con BOM, para que Excel abra el UTF-8 con sus tildes al hacer doble clic.
            ? Results.File([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(ImpresoListadoTerceros.Csv(listado.Valor))], "text/csv",
                ImpresoListadoTerceros.NombreArchivo(listado.Valor, "csv"))
            : ResultadosHttp.AProblema(listado.Error);
    }

    /// <summary>Convierte la consulta en las opciones de las etiquetas (la dirección, por su nombre: fiscal o envio).</summary>
    internal static Resultado<OpcionesEtiquetasTerceros> OpcionesEtiquetas(EtiquetasConsulta q)
    {
        var direccion = DireccionEtiqueta.Fiscal;
        if (!string.IsNullOrWhiteSpace(q.Direccion)
            && (!Enum.TryParse(q.Direccion.Trim(), true, out direccion) || !Enum.IsDefined(direccion) || int.TryParse(q.Direccion, out _)))
        {
            return Resultado.Fallo<OpcionesEtiquetasTerceros>(Error.Validacion("etiquetas.direccion_invalida", "La dirección de las etiquetas es fiscal o envio."));
        }

        var opciones = new OpcionesEtiquetasTerceros(string.IsNullOrWhiteSpace(q.Formato) ? null : q.Formato.Trim(), direccion,
            q.ConContacto ?? true, q.NombreComercial ?? false, q.Posicion ?? 1, q.Copias ?? 1);
        var valido = opciones.Validar();
        return valido.EsFallo ? Resultado.Fallo<OpcionesEtiquetasTerceros>(valido.Error) : Resultado.Ok(opciones);
    }

    private static async Task<Resultado<EtiquetasTercerosDto>> EtiquetasTercerosConsultaAsync(FiltroTercerosConsulta q, EtiquetasConsulta e,
        IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, ConsultarListadoTerceros caso, CancellationToken ct)
    {
        var preparado = await PrepararTercerosAsync(q, contexto, usuario, visibilidad, ct).ConfigureAwait(false);
        if (preparado.EsFallo)
        {
            return Resultado.Fallo<EtiquetasTercerosDto>(preparado.Error);
        }

        var opciones = OpcionesEtiquetas(e);
        return opciones.EsFallo
            ? Resultado.Fallo<EtiquetasTercerosDto>(opciones.Error)
            : await caso.EtiquetasAsync(contexto.EmpresaId!.Value, contexto.GrupoId!.Value, preparado.Valor.Filtro, opciones.Valor,
                preparado.Valor.Actividades, ct).ConfigureAwait(false);
    }

    private static async Task<IResult> EtiquetasTercerosAsync([AsParameters] FiltroTercerosConsulta q, [AsParameters] EtiquetasConsulta e,
        IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, ConsultarListadoTerceros caso, CancellationToken ct)
    {
        var etiquetas = await EtiquetasTercerosConsultaAsync(q, e, contexto, usuario, visibilidad, caso, ct).ConfigureAwait(false);
        return etiquetas.EsCorrecto ? Results.Ok(etiquetas.Valor) : ResultadosHttp.AProblema(etiquetas.Error);
    }

    private static async Task<IResult> EtiquetasTercerosPdfAsync([AsParameters] FiltroTercerosConsulta q, [AsParameters] EtiquetasConsulta e,
        IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, ConsultarListadoTerceros caso,
        AlxorCore.Documentos.Aplicacion.GenerarPdfEtiquetas pdf, AlxorCore.Nucleo.Tiempo.IReloj reloj, CancellationToken ct)
    {
        var etiquetas = await EtiquetasTercerosConsultaAsync(q, e, contexto, usuario, visibilidad, caso, ct).ConfigureAwait(false);
        if (etiquetas.EsFallo)
        {
            return ResultadosHttp.AProblema(etiquetas.Error);
        }

        if (etiquetas.Valor.Etiquetas.Count == 0)
        {
            return ResultadosHttp.AProblema(Error.Validacion("etiquetas.sin_terceros", "Ningún tercero del filtro tiene dirección para la etiqueta."));
        }

        var documento = pdf.Ejecutar(ImpresoCorrespondenciaTerceros.Hojas(etiquetas.Valor, reloj.Hoy));
        return documento.EsCorrecto
            ? Results.File(documento.Valor.Contenido, "application/pdf", documento.Valor.NombreArchivo)
            : ResultadosHttp.AProblema(documento.Error);
    }

    private static async Task<Resultado<MailingTercerosDto>> MailingTercerosConsultaAsync(FiltroTercerosConsulta q, bool? incluirSinIndicar,
        IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, ConsultarListadoTerceros caso, CancellationToken ct)
    {
        var preparado = await PrepararTercerosAsync(q, contexto, usuario, visibilidad, ct).ConfigureAwait(false);
        return preparado.EsFallo
            ? Resultado.Fallo<MailingTercerosDto>(preparado.Error)
            : await caso.MailingAsync(contexto.EmpresaId!.Value, contexto.GrupoId!.Value, preparado.Valor.Filtro,
                new OpcionesMailingTerceros(incluirSinIndicar ?? false), preparado.Valor.Actividades, ct).ConfigureAwait(false);
    }

    private static async Task<IResult> MailingTercerosAsync([AsParameters] FiltroTercerosConsulta q, bool? incluirSinIndicar,
        IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, ConsultarListadoTerceros caso, CancellationToken ct)
    {
        var mailing = await MailingTercerosConsultaAsync(q, incluirSinIndicar, contexto, usuario, visibilidad, caso, ct).ConfigureAwait(false);
        return mailing.EsCorrecto ? Results.Ok(mailing.Valor) : ResultadosHttp.AProblema(mailing.Error);
    }

    private static async Task<IResult> MailingTercerosCsvAsync([AsParameters] FiltroTercerosConsulta q, bool? incluirSinIndicar,
        IContextoEmpresa contexto, ClaimsPrincipal usuario, IConsultaVisibilidad visibilidad, ConsultarListadoTerceros caso, CancellationToken ct)
    {
        var mailing = await MailingTercerosConsultaAsync(q, incluirSinIndicar, contexto, usuario, visibilidad, caso, ct).ConfigureAwait(false);
        return mailing.EsCorrecto
            // Con BOM, para que Excel abra el UTF-8 con sus tildes al hacer doble clic.
            ? Results.File([.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(ImpresoCorrespondenciaTerceros.Csv(mailing.Valor))], "text/csv",
                ImpresoCorrespondenciaTerceros.NombreArchivo(mailing.Valor.Clase, mailing.Valor.Fecha, "mailing", "csv"))
            : ResultadosHttp.AProblema(mailing.Error);
    }

    private static async Task<IResult> ComisionesAsync(IContextoEmpresa contexto, IReloj reloj, GenerarComisionesComerciales caso, CancellationToken ct, DateOnly? desde = null, DateOnly? hasta = null)
    {
        if (contexto.EmpresaId is null || contexto.GrupoId is null) return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        var (d, h) = RangoPorDefecto(reloj, desde, hasta);
        return Results.Ok(await caso.EjecutarAsync(contexto.EmpresaId.Value, contexto.GrupoId.Value, d, h, ct).ConfigureAwait(false));
    }

    private static (DateOnly Desde, DateOnly Hasta) RangoPorDefecto(IReloj reloj, DateOnly? desde, DateOnly? hasta)
    {
        // Por defecto, el año en curso del rango indicado (o de 'hasta').
        var h = hasta ?? (desde is { } dd ? new DateOnly(dd.Year, 12, 31) : new DateOnly(reloj.Hoy.Year, 12, 31));
        var d = desde ?? new DateOnly(h.Year, 1, 1);
        return (d, h);
    }
}
