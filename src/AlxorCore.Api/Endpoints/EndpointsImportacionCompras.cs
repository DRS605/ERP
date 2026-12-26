using AlxorCore.Api.Comun;
using AlxorCore.Api.Endpoints.Implantacion;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Api.Endpoints;

/// <summary>Petición de importación de factura de proveedor (Excel/CSV en base64).</summary>
public sealed record ImportarFacturaPeticion(
    string ContenidoBase64, bool Previsualizar = true, string? ProveedorTexto = null, string? Fecha = null, bool SoloArticulos = false, bool PreciosConIva = true,
    string? NumeroFactura = null, string? ProveedorNif = null);

/// <summary>Petición de importación de precios de venta por EAN.</summary>
public sealed record ImportarPreciosPeticion(string ContenidoBase64, bool Previsualizar = true, bool PreciosConIva = true);

/// <summary>
/// Importaciones de compras: (A) factura de proveedor por EAN que crea los artículos que no existan
/// (con su IVA y coste), da entrada de stock y registra el gasto; y (B) precios de venta por EAN.
/// </summary>
public static class EndpointsImportacionCompras
{
    public static IEndpointRouteBuilder MapearImportacionCompras(this IEndpointRouteBuilder rutas)
    {
        ArgumentNullException.ThrowIfNull(rutas);
        var grupo = rutas.MapGroup("/importar").WithTags("Importación");

        grupo.MapPost("/factura-proveedor", FacturaProveedorAsync)
            .WithSummary("Importa una factura de proveedor (EAN, descripción, cantidad, coste, IVA, lote, caducidad): crea los artículos nuevos, da entrada de stock y registra el gasto.")
            .RequierePermiso(Permisos.ProductoGestionar);

        grupo.MapPost("/precios-venta", PreciosVentaAsync)
            .WithSummary("Fija el precio de venta de los artículos por EAN desde Excel/CSV (columnas: ean, precio).")
            .RequierePermiso(Permisos.ProductoGestionar);

        return rutas;
    }

    /// <summary>
    /// Una línea del fichero. Cantidad y coste, tal como vienen (en la unidad del código: 3 cajas a 6 €);
    /// <paramref name="Factor"/>, las unidades base que hay en ella; el precio de venta, por unidad base.
    /// </summary>
    private sealed record LineaFactura(int Fila, string Ean, string Descripcion, decimal Cantidad, decimal Coste, string CodigoIva, ProductoDto? Producto, decimal Factor, decimal? PrecioVentaBase,
        string? Lote, DateOnly? Caducidad);

    private static async Task<IResult> FacturaProveedorAsync(
        ImportarFacturaPeticion peticion, IContextoEmpresa contexto, IConsultaProductos productos,
        CrearProducto crear, ActualizarProducto actualizar, RegistrarMovimientoStock stock, RegistrarGasto gasto, ICatalogoIvaEmpresa catalogoIva, IConsultaProveedores proveedores, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null || contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var fichero = LectorFichero.Filas(peticion.ContenidoBase64);
        if (fichero.EsFallo)
        {
            return ResultadosHttp.AProblema(fichero.Error);
        }

        var filas = fichero.Valor;

        var articulos = new ArticulosPorCodigo(await productos.ListarAsync(contexto.GrupoId.Value, incluirInactivos: true, ct: ct).ConfigureAwait(false));

        var iva = await catalogoIva.ObtenerAsync(ct).ConfigureAwait(false);
        var ivaGeneral = await catalogoIva.GeneralAsync(ct).ConfigureAwait(false);
        var lineas = new List<LineaFactura>();
        var mensajes = new List<string>();
        foreach (var f in filas)
        {
            var ean = f.Campo("ean", "codigo", "referencia", "sku", "código", "codigo de barras")?.Trim();
            var descripcion = f.Campo("descripcion", "nombre", "articulo", "artículo", "producto", "concepto");
            var cantidad = ImportacionCsv.Numero(f.Campo("cantidad", "uds", "unidades", "cant"));
            var coste = ImportacionCsv.Numero(f.Campo("coste", "precio compra", "precio de compra", "importe", "neto"));
            var ivaFichero = ImportacionCsv.CodigoIva(f.Campo("iva", "tipo iva", "codigo iva", "% iva"), iva);
            // Precio de venta opcional (PVP). No se usa el alias «precio» a secas para no chocar con el coste.
            var pvpTexto = f.Campo("pvp", "precio venta", "precio de venta", "precioventa", "p.v.p", "pvp venta");
            var pvp = string.IsNullOrWhiteSpace(pvpTexto) ? (decimal?)null : ImportacionCsv.Numero(pvpTexto);

            var lote = ImportacionCsv.Lote(f);
            if (!ImportacionCsv.TryCaducidad(f, out var caducidad))
            {
                mensajes.Add($"Fila {f.Numero}: la caducidad no es una fecha válida.");
                continue;
            }

            if (string.IsNullOrWhiteSpace(ean))
            {
                mensajes.Add($"Fila {f.Numero}: sin EAN/código.");
                continue;
            }

            if (cantidad <= 0m)
            {
                cantidad = 1m;
            }

            if (ivaFichero is not null && iva.ParaCompra(ivaFichero) is { EsFallo: true } ivaMalo)
            {
                mensajes.Add($"Fila {f.Numero}: {ivaMalo.Error.Mensaje}");
                continue;
            }

            var hallado = articulos.Buscar(ean);
            var factor = hallado?.Factor ?? 1m;

            // El IVA de la factura es el que trae el fichero; sin él, el de compra del artículo. El PVP lleva el de venta.
            var articulo = hallado?.Producto;
            var ivaArticulo = articulo is null ? null : iva.DeCompra(articulo.CodigoIva, articulo.CodigoIvaCompra);
            var codigoIva = ivaFichero ?? ivaArticulo ?? ivaGeneral;
            if (ivaFichero is not null && ivaArticulo is not null && !string.Equals(ivaFichero, ivaArticulo, StringComparison.OrdinalIgnoreCase))
            {
                mensajes.Add($"Fila {f.Numero}: la factura trae {ivaFichero} y «{articulo!.Nombre}» se compra con {ivaArticulo}; se registra con {ivaFichero}.");
            }

            var ivaVenta = articulo?.PorcentajeIva ?? iva.Porcentaje(codigoIva);
            decimal? ventaBase = null;
            if (pvp is { } p && p > 0m)
            {
                ventaBase = Math.Round((peticion.PreciosConIva ? p / (1 + (ivaVenta / 100m)) : p) / factor, 4);
            }

            if (articulo is { } prod)
            {
                lineas.Add(new LineaFactura(f.Numero, ean, prod.Nombre, cantidad, coste, codigoIva, prod, factor, ventaBase, lote, caducidad));
                if (!peticion.SoloArticulos && lote is null && prod is { ControlarStock: true, Seguimiento: not SeguimientoArticulo.Ninguno })
                {
                    mensajes.Add($"Fila {f.Numero}: «{prod.Nombre}» va por {(prod.Seguimiento == SeguimientoArticulo.Serie ? "número de serie" : "lotes")} y la fila no indica ninguno: se registrará el gasto, sin entrada en almacén.");
                }
            }
            else
            {
                if (string.IsNullOrWhiteSpace(descripcion))
                {
                    descripcion = "Artículo " + ean;
                }

                lineas.Add(new LineaFactura(f.Numero, ean, descripcion!, cantidad, coste, codigoIva, null, 1m, ventaBase, lote, caducidad));
            }
        }

        var nuevos = lineas.Where(l => l.Producto is null).Select(l => l.Ean).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        var existentes = lineas.Count(l => l.Producto is not null);
        var totalBase = lineas.Sum(l => l.Cantidad * l.Coste);
        mensajes.Insert(0, peticion.SoloArticulos
            ? $"{lineas.Count} línea(s): se crearán {nuevos} artículo(s) nuevo(s); {existentes} ya existen (se omiten). Sin stock ni gasto."
            : $"{lineas.Count} línea(s): {nuevos} artículo(s) nuevo(s), {existentes} ya existente(s). Base total {totalBase:F2} €.");

        if (peticion.Previsualizar)
        {
            return Results.Ok(new ResultadoImportacionExcel(filas.Count, lineas.Count, filas.Count - lineas.Count, false, mensajes));
        }

        var fecha = LectorExcel.FechaDeSerie(peticion.Fecha ?? string.Empty);
        var empresaId = contexto.EmpresaId.Value;
        var grupoId = contexto.GrupoId.Value;
        var articulosDeLinea = new Dictionary<int, ProductoDto>();
        var creados = 0;
        var preciosActualizados = 0;

        foreach (var l in lineas)
        {
            // El mismo código nuevo puede venir en varias líneas: la primera crea el artículo.
            var producto = l.Producto ?? articulos.Buscar(l.Ean)?.Producto;

            // En artículos ya existentes: si llega PVP, se actualiza el precio de venta.
            if (l.Producto is { } existente && l.PrecioVentaBase is { } nuevoPrecio)
            {
                var r = await actualizar.EjecutarAsync(existente.Id, DatosProducto.Desde(existente) with { PrecioUnitario = nuevoPrecio }, ct).ConfigureAwait(false);
                if (r.EsCorrecto)
                {
                    preciosActualizados++;
                }
            }

            if (producto is null)
            {
                // Un tipo que solo se da en compras (importación) no sirve para vender: el artículo se vende al general.
                var seVendeIgual = iva.ParaVenta(l.CodigoIva).EsCorrecto;
                var datos = new DatosProducto(
                    Nombre: l.Descripcion, PrecioUnitario: l.PrecioVentaBase ?? 0m, Referencia: l.Ean, Tipo: TipoProducto.Bien,
                    CodigoIva: seVendeIgual ? l.CodigoIva : ivaGeneral, PrecioCompra: l.Coste, ControlarStock: true, CodigoBarras: CodigosBarras.EsGtin(l.Ean) ? l.Ean : null,
                    CodigoIvaCompra: seVendeIgual ? null : l.CodigoIva);
                var creado = await crear.EjecutarAsync(grupoId, empresaId, datos, ct).ConfigureAwait(false);
                if (creado.EsFallo)
                {
                    mensajes.Add($"EAN {l.Ean}: no se pudo crear ({creado.Error.Mensaje}).");
                    continue;
                }

                producto = creado.Valor;
                articulos.Agregar(producto);
                creados++;
            }

            articulosDeLinea[l.Fila] = producto;
        }

        if (peticion.SoloArticulos)
        {
            var notaPvp = preciosActualizados > 0 ? $" Precio de venta actualizado en {preciosActualizados} artículo(s) existente(s)." : string.Empty;
            mensajes.Add($"Creados {creados} artículo(s) nuevo(s).{notaPvp} No se ha tocado el stock ni se ha registrado ningún gasto.");
            return Results.Ok(new ResultadoImportacionExcel(filas.Count, lineas.Count, filas.Count - lineas.Count, true, mensajes));
        }

        var concepto = string.IsNullOrWhiteSpace(peticion.ProveedorTexto)
            ? "Factura de proveedor (importada)"
            : $"Factura de {peticion.ProveedorTexto!.Trim()}";
        var facturadas = lineas.Where(l => l.Cantidad * l.Coste > 0m && articulosDeLinea.ContainsKey(l.Fila)).ToList();
        var registro = string.Empty;
        if (facturadas.Count > 0)
        {
            // La factura se registra antes que las entradas: si se rechaza (repetida, periodo cerrado…), el almacén queda como estaba.
            var suyos = Nif.Compactar(peticion.ProveedorNif) is { Length: > 0 } nif ? await proveedores.IdentificarAsync([nif], null, ct).ConfigureAwait(false) : [];
            var registrada = await gasto.EjecutarAsync(empresaId, new RegistrarGastoComando(
                Concepto: concepto, BaseImponible: 0m, ProveedorId: suyos.Count(p => p.Activo) == 1 ? suyos.First(p => p.Activo).Id : null, ProveedorTexto: peticion.ProveedorTexto, Fecha: fecha, NumeroFacturaProveedor: peticion.NumeroFactura, ProveedorNif: peticion.ProveedorNif)
            {
                Lineas = facturadas.ConvertAll(l => new LineaFacturaCompraComando(l.Descripcion, Math.Round(l.Cantidad * l.Factor, 3, MidpointRounding.AwayFromZero), Redondeo.PrecioLinea(l.Coste / l.Factor), l.CodigoIva)
                {
                    ProductoId = articulosDeLinea[l.Fila].Id, Importe = Redondeo.Dos(l.Cantidad * l.Coste),
                }),
            }, ct).ConfigureAwait(false);
            if (registrada.EsFallo)
            {
                return ResultadosHttp.AProblema(registrada.Error);
            }

            registro = $" Factura registrada con el número {registrada.Valor.NumeroCompleto} por {Redondeo.Formatear(registrada.Valor.Total)} €.";
        }

        foreach (var l in lineas)
        {
            if (!articulosDeLinea.TryGetValue(l.Fila, out var producto) || !producto.ControlarStock)
            {
                continue;
            }

            var unidadesBase = Math.Round(l.Cantidad * l.Factor, 3, MidpointRounding.AwayFromZero);
            var entrada = await stock.EjecutarAsync(empresaId, producto.Id,
                new DatosMovimientoStock(TipoMovimientoStock.Entrada, unidadesBase, AlxorCore.Inventario.Dominio.MotivosEntrada.Importacion, l.Lote, l.Caducidad), ct).ConfigureAwait(false);
            if (entrada.EsFallo)
            {
                mensajes.Add($"Fila {l.Fila}: «{l.Descripcion}» no ha entrado en el almacén: {entrada.Error.Mensaje}");
            }
        }

        mensajes.Add($"Creados {creados} artículo(s).{registro}");
        return Results.Ok(new ResultadoImportacionExcel(filas.Count, lineas.Count, filas.Count - lineas.Count, true, mensajes));
    }

    private static async Task<IResult> PreciosVentaAsync(
        ImportarPreciosPeticion peticion, IContextoEmpresa contexto, IConsultaProductos productos,
        ActualizarProducto actualizar, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (contexto.EmpresaId is null || contexto.GrupoId is null)
        {
            return ResultadosHttp.AProblema(Error.Validacion("empresa.no_seleccionada", "Selecciona una empresa primero."));
        }

        var fichero = LectorFichero.Filas(peticion.ContenidoBase64);
        if (fichero.EsFallo)
        {
            return ResultadosHttp.AProblema(fichero.Error);
        }

        var filas = fichero.Valor;

        var articulos = new ArticulosPorCodigo(await productos.ListarAsync(contexto.GrupoId.Value, incluirInactivos: true, ct: ct).ConfigureAwait(false));

        var cambios = new List<(ProductoDto Prod, decimal Base)>();
        var mensajes = new List<string>();
        foreach (var f in filas)
        {
            var ean = f.Campo("ean", "codigo", "referencia", "sku", "código", "codigo de barras")?.Trim();
            var precio = ImportacionCsv.Numero(f.Campo("precio", "pvp", "precio venta", "precio de venta", "importe"));
            if (string.IsNullOrWhiteSpace(ean) || articulos.Buscar(ean) is not { Producto: var prod, Factor: var factor })
            {
                mensajes.Add($"Fila {f.Numero}: EAN «{ean}» no encontrado.");
                continue;
            }

            if (precio <= 0m)
            {
                mensajes.Add($"Fila {f.Numero}: precio no válido para «{prod.Nombre}».");
                continue;
            }

            // El precio del código de una caja es el de la caja; la ficha lleva el de la unidad base.
            var baseUnit = Math.Round((peticion.PreciosConIva ? precio / (1 + (prod.PorcentajeIva / 100m)) : precio) / factor, 4);
            cambios.Add((prod, baseUnit));
        }

        mensajes.Insert(0, $"{cambios.Count} precio(s) a actualizar de {filas.Count} fila(s). ({(peticion.PreciosConIva ? "precios con IVA" : "precios sin IVA")})");
        if (peticion.Previsualizar)
        {
            return Results.Ok(new ResultadoImportacionExcel(filas.Count, cambios.Count, filas.Count - cambios.Count, false, mensajes));
        }

        var aplicados = 0;
        foreach (var (prod, baseUnit) in cambios)
        {
            var r = await actualizar.EjecutarAsync(prod.Id, DatosProducto.Desde(prod) with { PrecioUnitario = baseUnit }, ct).ConfigureAwait(false);
            if (r.EsCorrecto)
            {
                aplicados++;
            }
        }

        return Results.Ok(new ResultadoImportacionExcel(filas.Count, aplicados, filas.Count - aplicados, true, mensajes));
    }
}
