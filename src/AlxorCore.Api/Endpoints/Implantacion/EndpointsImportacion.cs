using AlxorCore.Api.Comun;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Contabilidad.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Api.Endpoints.Implantacion;

/// <summary>Petición de importación por Excel o CSV (en base64). Previsualizar no aplica cambios.</summary>
public sealed record ImportarExcelPeticion(string ContenidoBase64, bool Previsualizar = true);

/// <summary>Resultado de una importación por Excel.</summary>
public sealed record ResultadoImportacionExcel(int Total, int Correctas, int Errores, bool Aplicado, IReadOnlyList<string> Mensajes);

/// <summary>
/// Importaciones de arranque por Excel o CSV: saldos contables (asiento de apertura), cartera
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
            .WithSummary("Importa saldos contables desde Excel o CSV (columnas: cuenta, debe, haber) como asiento de apertura.")
            .RequierePermiso(Permisos.ContabilidadGestionar);

        grupo.MapPost("/cartera", CarteraAsync)
            .WithSummary("Importa la cartera pendiente desde Excel o CSV (columnas: sentido, tercero, referencia, importe, vencimiento) como partidas de cartera inicial.")
            .RequiereAlgunPermiso(Permisos.CobroRegistrar, Permisos.PagoRegistrar);

        grupo.MapPost("/stock", StockAsync)
            .WithSummary("Importa existencias iniciales desde Excel o CSV (columnas: referencia o código de barras, cantidad, y lote y caducidad si el artículo los lleva) ajustando el stock.")
            .RequierePermiso(Permisos.ProductoGestionar);

        return rutas;
    }

    private static async Task<IResult> SaldosAsync(ImportarExcelPeticion peticion, IContextoEmpresa contexto, RegistrarSaldosIniciales caso, IReloj reloj, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var fichero = LectorFichero.Filas(peticion.ContenidoBase64);
        if (fichero.EsFallo)
        {
            return ResultadosHttp.AProblema(fichero.Error);
        }

        var filas = fichero.Valor;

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
                mensajes.Add("Asiento descuadrado: la suma del debe y la del haber no coinciden.");
            }

            return Results.Ok(new ResultadoImportacionExcel(lineas.Count, lineas.Count, sumaDebe == sumaHaber ? 0 : 1, false, mensajes));
        }

        var anio = reloj.Hoy.Year;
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

        var fichero = LectorFichero.Filas(peticion.ContenidoBase64);
        if (fichero.EsFallo)
        {
            return ResultadosHttp.AProblema(fichero.Error);
        }

        var filas = fichero.Valor;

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

        var fichero = LectorFichero.Filas(peticion.ContenidoBase64);
        if (fichero.EsFallo)
        {
            return ResultadosHttp.AProblema(fichero.Error);
        }

        var filas = fichero.Valor;

        var articulos = new ArticulosPorCodigo(await productos.ListarAsync(contexto.GrupoRequerido, incluirInactivos: true, ct: ct).ConfigureAwait(false));

        // Un artículo contado en varias filas (cajas por un lado y sueltas por otro) suma: el ajuste fija el total, de cada
        // lote si las filas lo traen.
        var contado = new Dictionary<(Guid ProductoId, string? Lote), (ProductoDto Articulo, decimal Cantidad, int Filas, DateOnly? Caducidad)>();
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
                mensajes.Add($"Fila {f.Numero}: «{prod.Nombre}» no tiene control de stock.");
                continue;
            }

            var lote = ImportacionCsv.Lote(f);
            if (lote is null && prod.Seguimiento != SeguimientoArticulo.Ninguno && cantidad > 0m)
            {
                mensajes.Add($"Fila {f.Numero}: «{prod.Nombre}» va por {(prod.Seguimiento == SeguimientoArticulo.Serie ? "número de serie: falta el de cada unidad" : "lotes: falta el lote")}.");
                continue;
            }

            if (!ImportacionCsv.TryCaducidad(f, out var caducidad))
            {
                mensajes.Add($"Fila {f.Numero}: la caducidad de «{prod.Nombre}» no es una fecha válida.");
                continue;
            }

            // Contado por el código de la caja: entran las unidades que contiene.
            var previo = contado.GetValueOrDefault((prod.Id, lote));
            contado[(prod.Id, lote)] = (prod, previo.Cantidad + (cantidad * leido.Factor), previo.Filas + 1, previo.Caducidad ?? caducidad);
        }

        var filasValidas = contado.Values.Sum(c => c.Filas);
        mensajes.InsertRange(0, contado.Where(c => c.Value.Filas > 1)
            .Select(c => $"«{c.Value.Articulo.Nombre}»{(c.Key.Lote is null ? "" : $", lote {c.Key.Lote}")}: sus {c.Value.Filas} filas suman {c.Value.Cantidad.EnEspanol()} {c.Value.Articulo.Unidad}."));
        mensajes.Insert(0, $"{contado.Count} ajuste(s) de stock válidos de {filas.Count} fila(s).");
        if (peticion.Previsualizar)
        {
            return Results.Ok(new ResultadoImportacionExcel(filas.Count, filasValidas, filas.Count - filasValidas, false, mensajes));
        }

        var aplicados = 0;
        // Primero los lotes; lo contado sin lote, después: el ajuste sin lote fija el total del artículo, que incluye los suyos.
        foreach (var ((productoId, lote), a) in contado.OrderBy(c => c.Key.Lote is null))
        {
            var total = lote is null ? contado.Where(c => c.Key.ProductoId == productoId).Sum(c => c.Value.Cantidad) : a.Cantidad;
            var r = await caso.EjecutarAsync(contexto.EmpresaId.Value, productoId,
                new DatosMovimientoStock(TipoMovimientoStock.Ajuste, total, "Importación de existencias iniciales", lote, a.Caducidad), ct).ConfigureAwait(false);
            if (r.EsCorrecto)
            {
                aplicados += a.Filas;
            }
            else
            {
                mensajes.Add($"«{a.Articulo.Nombre}»{(lote is null ? "" : $", lote {lote}")}: {r.Error.Mensaje}");
            }
        }

        return Results.Ok(new ResultadoImportacionExcel(filas.Count, aplicados, filas.Count - aplicados, true, mensajes));
    }
}
