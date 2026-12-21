using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Contabilidad.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Api.Endpoints.Implantacion;

/// <summary>Petición de importación por Excel (.xlsx en base64). Previsualizar no aplica cambios.</summary>
public sealed record ImportarExcelPeticion(string ContenidoBase64, bool Previsualizar = true);

/// <summary>Resultado de una importación por Excel.</summary>
public sealed record ResultadoImportacionExcel(int Total, int Correctas, int Errores, bool Aplicado, IReadOnlyList<string> Mensajes);

/// <summary>
/// Importaciones de arranque por Excel (.xlsx): saldos contables (asiento de apertura), cartera
/// (partidas de cartera inicial: cobros/pagos pendientes) y stock (existencias iniciales). Cada
/// endpoint admite <c>previsualizar</c> para validar sin aplicar.
/// </summary>
public static class EndpointsImportacion
{
    public static IEndpointRouteBuilder MapearImportacion(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var grupo = rutas.MapGroup("/importar").WithTags("Importación");

        grupo.MapPost("/saldos", SaldosAsync)
            .WithSummary("Importa saldos contables desde Excel (columnas: cuenta, debe, haber) como asiento de apertura.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPost("/cartera", CarteraAsync)
            .WithSummary("Importa la cartera pendiente desde Excel (columnas: sentido, tercero, referencia, importe, vencimiento) como partidas de cartera inicial.")
            .RequierePermiso(Permisos.CobroRegistrar);

        grupo.MapPost("/stock", StockAsync)
            .WithSummary("Importa existencias iniciales desde Excel (columnas: referencia o código de barras, y cantidad) ajustando el stock.")
            .RequierePermiso(Permisos.ProductoGestionar);

        return rutas;
    }

    private static bool TryLeer(ImportarExcelPeticion peticion, out IReadOnlyList<LectorCsv.FilaCsv> filas, out IResult? error)
    {
        filas = [];
        error = null;
        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(peticion.ContenidoBase64 ?? string.Empty);
        }
        catch (FormatException)
        {
            error = ResultadosHttp.AProblema(Error.Validacion("importar.base64", "El archivo no es un base64 válido."));
            return false;
        }

        try
        {
            filas = LectorExcel.Parsear(bytes);
        }
        catch (Exception ex) when (ex is InvalidOperationException or InvalidDataException)
        {
            error = ResultadosHttp.AProblema(Error.Validacion("importar.xlsx_invalido", "No se pudo leer el Excel: " + ex.Message));
            return false;
        }

        return true;
    }

    private static async Task<IResult> SaldosAsync(ImportarExcelPeticion peticion, IContextoEmpresa contexto, RegistrarSaldosIniciales caso, IReloj reloj, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (!TryLeer(peticion, out var filas, out var err))
        {
            return err!;
        }

        var lineas = new List<LineaAsientoComando>();
        var mensajes = new List<string>();
        foreach (var f in filas)
        {
            var cuenta = f.Campo("cuenta", "codigo", "cuenta_codigo");
            if (string.IsNullOrWhiteSpace(cuenta))
            {
                mensajes.Add($"Fila {f.Numero}: sin cuenta.");
                continue;
            }

            var debe = ImportacionCsv.Numero(f.Campo("debe"));
            var haber = ImportacionCsv.Numero(f.Campo("haber"));
            lineas.Add(new LineaAsientoComando(cuenta, debe, haber, "Apertura"));
        }

        var sumaDebe = lineas.Sum(l => l.Debe);
        var sumaHaber = lineas.Sum(l => l.Haber);
        mensajes.Insert(0, $"{lineas.Count} apunte(s). Debe {sumaDebe:F2} € / Haber {sumaHaber:F2} €.");

        if (peticion.Previsualizar)
        {
            if (sumaDebe != sumaHaber)
            {
                mensajes.Add("El asiento no cuadra: la suma del debe debe igualar la del haber.");
            }

            return Results.Ok(new ResultadoImportacionExcel(lineas.Count, lineas.Count, sumaDebe == sumaHaber ? 0 : 1, false, mensajes));
        }

        var anio = reloj.AhoraUtc.Year;
        var slineas = lineas.Select(l => new SaldoInicialLinea(l.CuentaCodigo, l.Debe, l.Haber)).ToList();
        var comando = new SaldosInicialesComando(new DateOnly(anio, 1, 1), slineas, "Apertura — saldos iniciales (importación)");
        var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, comando, ct).ConfigureAwait(false);
        return r.EsCorrecto
            ? Results.Ok(new ResultadoImportacionExcel(lineas.Count, lineas.Count, 0, true, mensajes))
            : ResultadosHttp.AProblema(r.Error);
    }

    private static async Task<IResult> CarteraAsync(ImportarExcelPeticion peticion, IContextoEmpresa contexto, CrearPartidaCartera caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (!TryLeer(peticion, out var filas, out var err))
        {
            return err!;
        }

        var items = new List<DatosPartidaCartera>();
        var mensajes = new List<string>();
        foreach (var f in filas)
        {
            var sentidoTxt = (f.Campo("sentido", "tipo") ?? string.Empty).ToLowerInvariant();
            var sentido = sentidoTxt is "cobro" or "ingreso" or "cliente" ? "Cobro"
                : sentidoTxt is "pago" or "gasto" or "proveedor" ? "Pago"
                : null;
            var tercero = f.Campo("tercero", "cliente", "proveedor", "concepto", "nombre");
            var referencia = f.Campo("referencia", "documento", "factura", "numero");
            var importe = ImportacionCsv.Numero(f.Campo("importe", "total", "pendiente"));
            var vencimiento = LectorExcel.FechaDeSerie(f.Campo("vencimiento", "fecha"));
            var emision = LectorExcel.FechaDeSerie(f.Campo("fecha emision", "fecha", "vencimiento"));
            if (sentido is null || string.IsNullOrWhiteSpace(tercero) || importe <= 0m || vencimiento is null)
            {
                mensajes.Add($"Fila {f.Numero}: revisa sentido (cobro/pago), tercero, importe y vencimiento.");
                continue;
            }

            items.Add(new DatosPartidaCartera(sentido, null, tercero!, referencia, importe, emision ?? vencimiento.Value, vencimiento.Value));
        }

        mensajes.Insert(0, $"{items.Count} partida(s) de cartera válidas de {filas.Count} fila(s).");
        if (peticion.Previsualizar)
        {
            return Results.Ok(new ResultadoImportacionExcel(filas.Count, items.Count, filas.Count - items.Count, false, mensajes));
        }

        var creadas = 0;
        foreach (var it in items)
        {
            var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, it, ct).ConfigureAwait(false);
            if (r.EsCorrecto)
            {
                creadas++;
            }
        }

        return Results.Ok(new ResultadoImportacionExcel(filas.Count, creadas, filas.Count - creadas, true, mensajes));
    }

    private static async Task<IResult> StockAsync(ImportarExcelPeticion peticion, IContextoEmpresa contexto, IConsultaProductos productos, RegistrarMovimientoStock caso, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        if (!TryLeer(peticion, out var filas, out var err))
        {
            return err!;
        }

        var articulos = new ArticulosPorCodigo(await productos.ListarAsync(contexto.GrupoRequerido, incluirInactivos: true, ct: ct).ConfigureAwait(false));

        // Un artículo contado en varias filas (cajas por un lado y sueltas por otro) suma: el ajuste fija el total.
        var contado = new Dictionary<Guid, (ProductoDto Articulo, decimal Cantidad, int Filas)>();
        var mensajes = new List<string>();
        foreach (var f in filas)
        {
            var referencia = f.Campo("referencia", "codigo", "codigo de barras", "codigo barras", "ean", "ean13", "gtin", "sku");
            var cantidad = ImportacionCsv.Numero(f.Campo("cantidad", "stock", "existencias"));
            if (string.IsNullOrWhiteSpace(referencia) || articulos.Buscar(referencia) is not { } leido)
            {
                mensajes.Add($"Fila {f.Numero}: artículo con código «{referencia}» no encontrado.");
                continue;
            }

            var prod = leido.Producto;
            if (!prod.ControlarStock)
            {
                mensajes.Add($"Fila {f.Numero}: «{prod.Nombre}» no lleva control de stock.");
                continue;
            }

            // Contado por el código de la caja: entran las unidades que contiene.
            var previo = contado.GetValueOrDefault(prod.Id);
            contado[prod.Id] = (prod, previo.Cantidad + (cantidad * leido.Factor), previo.Filas + 1);
        }

        var filasValidas = contado.Values.Sum(c => c.Filas);
        mensajes.InsertRange(0, contado.Values.Where(c => c.Filas > 1)
            .Select(c => $"«{c.Articulo.Nombre}»: sus {c.Filas} filas suman {c.Cantidad:0.###} {c.Articulo.Unidad}."));
        mensajes.Insert(0, $"{contado.Count} ajuste(s) de stock válidos de {filas.Count} fila(s).");
        if (peticion.Previsualizar)
        {
            return Results.Ok(new ResultadoImportacionExcel(filas.Count, filasValidas, filas.Count - filasValidas, false, mensajes));
        }

        var aplicados = 0;
        foreach (var a in contado.Values)
        {
            var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, a.Articulo.Id, new DatosMovimientoStock(TipoMovimientoStock.Ajuste, a.Cantidad, "Importación de existencias iniciales"), ct).ConfigureAwait(false);
            if (r.EsCorrecto)
            {
                aplicados += a.Filas;
            }
            else
            {
                mensajes.Add($"«{a.Articulo.Nombre}»: {r.Error.Mensaje}");
            }
        }

        return Results.Ok(new ResultadoImportacionExcel(filas.Count, aplicados, filas.Count - aplicados, true, mensajes));
    }
}
