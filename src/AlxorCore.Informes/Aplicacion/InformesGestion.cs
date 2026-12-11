using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Informes.Aplicacion;

// ---------------------------------------------------------------------------
// Informes de gestión: análisis comercial (ventas por cliente/artículo,
// compras por proveedor), rotación de existencias y comparativa mensual.
// Todos agregan en memoria los datos que ya exponen los puertos de lectura de
// los demás módulos; no añaden persistencia.
// ---------------------------------------------------------------------------

/// <summary>
/// Alias interno del criterio canónico <see cref="EstadosVentaFactura"/> (Facturación),
/// conservado para no tocar los numerosos usos existentes en este módulo.
/// </summary>
internal static class EstadosVenta
{
    public static bool Cuenta(string estado) => EstadosVentaFactura.Cuenta(estado);
}

/// <summary>Ventas de un cliente en el periodo.</summary>
public sealed record VentaClienteDto(Guid? ClienteId, string Cliente, int NumFacturas, decimal Base, decimal Cuota, decimal Total);

/// <summary>Ranking de ventas por cliente del periodo, ordenado por total facturado (descendente).</summary>
public sealed record VentasPorClienteDto(DateOnly Desde, DateOnly Hasta, decimal Total, IReadOnlyList<VentaClienteDto> Clientes);

/// <summary>Caso de uso: ventas agregadas por cliente en un periodo (excluye anuladas y rectificadas).</summary>
public sealed class GenerarVentasPorCliente
{
    private readonly IConsultaFacturas _facturas;

    public GenerarVentasPorCliente(IConsultaFacturas facturas) => _facturas = facturas;

    public async Task<VentasPorClienteDto> EjecutarAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var facturas = (await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(f => f.FechaEmision >= desde && f.FechaEmision <= hasta && EstadosVenta.Cuenta(f.Estado))
            .ToList();

        var clientes = facturas
            .GroupBy(f => new { f.ClienteId, f.ClienteNombre })
            .Select(g => new VentaClienteDto(
                g.Key.ClienteId, g.Key.ClienteNombre, g.Count(),
                Redondeo.Dos(g.Sum(f => f.BaseImponible)), Redondeo.Dos(g.Sum(f => f.CuotaIva)), Redondeo.Dos(g.Sum(f => f.Total))))
            .OrderByDescending(c => c.Total)
            .ToList();

        return new VentasPorClienteDto(desde, hasta, Redondeo.Dos(clientes.Sum(c => c.Total)), clientes);
    }
}

/// <summary>Ventas de un artículo (o concepto) en el periodo, con margen.</summary>
public sealed record VentaArticuloDto(Guid? ProductoId, string Descripcion, decimal Unidades, decimal Ingresos, decimal Coste, decimal Margen);

/// <summary>Ranking de ventas por artículo del periodo, ordenado por ingresos (descendente).</summary>
public sealed record VentasPorArticuloDto(DateOnly Desde, DateOnly Hasta, decimal Ingresos, decimal Margen, IReadOnlyList<VentaArticuloDto> Articulos);

/// <summary>Caso de uso: ventas agregadas por artículo en un periodo (unidades, ingresos, coste y margen).</summary>
public sealed class GenerarVentasPorArticulo
{
    private readonly IConsultaFacturas _facturas;

    public GenerarVentasPorArticulo(IConsultaFacturas facturas) => _facturas = facturas;

    public async Task<VentasPorArticuloDto> EjecutarAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var lineas = await _facturas.ListarLineasMargenAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);

        var articulos = lineas
            .GroupBy(l => l.ProductoId is { } id ? "p:" + id : "c:" + l.Descripcion)
            .Select(g =>
            {
                var ingresos = Redondeo.Dos(g.Sum(l => l.Ingreso));
                var coste = Redondeo.Dos(g.Sum(l => l.Coste));
                return new VentaArticuloDto(g.First().ProductoId, g.First().Descripcion, g.Sum(l => l.Cantidad), ingresos, coste, Redondeo.Dos(ingresos - coste));
            })
            .OrderByDescending(a => a.Ingresos)
            .ToList();

        return new VentasPorArticuloDto(desde, hasta, Redondeo.Dos(articulos.Sum(a => a.Ingresos)), Redondeo.Dos(articulos.Sum(a => a.Margen)), articulos);
    }
}

/// <summary>Rentabilidad de un cliente en el periodo: ingresos, coste y margen (importe y %).</summary>
public sealed record MargenClienteDto(Guid? ClienteId, string Cliente, decimal Ingresos, decimal Coste, decimal Margen, decimal? MargenPorcentaje);

/// <summary>Ranking de rentabilidad por cliente del periodo, ordenado por margen (descendente).</summary>
public sealed record MargenPorClienteDto(
    DateOnly Desde, DateOnly Hasta, decimal Ingresos, decimal Coste, decimal Margen, decimal? MargenPorcentaje, IReadOnlyList<MargenClienteDto> Clientes);

/// <summary>
/// Caso de uso: rentabilidad (margen = ingresos − coste) agregada por cliente en un periodo. Complementa
/// al ranking por facturación mostrando <b>qué clientes dejan más margen</b>, no solo quién factura más.
/// El % de margen es sobre ingresos (null cuando el cliente no tiene ingresos en el periodo).
/// </summary>
public sealed class GenerarMargenPorCliente
{
    private readonly IConsultaFacturas _facturas;

    public GenerarMargenPorCliente(IConsultaFacturas facturas) => _facturas = facturas;

    public async Task<MargenPorClienteDto> EjecutarAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var lineas = await _facturas.ListarLineasMargenAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);

        var clientes = lineas
            .GroupBy(l => l.ClienteId is { } id ? "c:" + id : "t:" + l.ClienteNombre)
            .Select(g =>
            {
                var ingresos = Redondeo.Dos(g.Sum(l => l.Ingreso));
                var coste = Redondeo.Dos(g.Sum(l => l.Coste));
                var margen = Redondeo.Dos(ingresos - coste);
                var primera = g.First();
                return new MargenClienteDto(
                    primera.ClienteId,
                    string.IsNullOrWhiteSpace(primera.ClienteNombre) ? "(sin cliente)" : primera.ClienteNombre,
                    ingresos, coste, margen, PorcentajeMargen(margen, ingresos));
            })
            .OrderByDescending(c => c.Margen)
            .ToList();

        var totalIngresos = Redondeo.Dos(clientes.Sum(c => c.Ingresos));
        var totalCoste = Redondeo.Dos(clientes.Sum(c => c.Coste));
        var totalMargen = Redondeo.Dos(totalIngresos - totalCoste);
        return new MargenPorClienteDto(desde, hasta, totalIngresos, totalCoste, totalMargen, PorcentajeMargen(totalMargen, totalIngresos), clientes);
    }

    /// <summary>% de margen sobre ingresos, a dos decimales; null si no hay ingresos.</summary>
    private static decimal? PorcentajeMargen(decimal margen, decimal ingresos) =>
        ingresos != 0m ? Redondeo.Dos(margen / ingresos * 100m) : null;
}

/// <summary>Rentabilidad de un comercial en el periodo: ingresos, coste y margen (importe y %).</summary>
public sealed record MargenComercialDto(Guid? ComercialId, string Comercial, decimal Ingresos, decimal Coste, decimal Margen, decimal? MargenPorcentaje);

/// <summary>Ranking de rentabilidad por comercial del periodo, ordenado por margen (descendente).</summary>
public sealed record MargenPorComercialDto(
    DateOnly Desde, DateOnly Hasta, decimal Ingresos, decimal Coste, decimal Margen, decimal? MargenPorcentaje, IReadOnlyList<MargenComercialDto> Comerciales);

/// <summary>
/// Caso de uso: rentabilidad (margen = ingresos − coste) agregada por <b>comercial/agente</b> en un
/// periodo, a partir del comercial congelado en cada factura. Complementa al informe de comisiones
/// (que mide base facturada) mostrando qué comercial aporta más margen, no solo más volumen.
/// </summary>
public sealed class GenerarMargenPorComercial
{
    private readonly IConsultaFacturas _facturas;

    public GenerarMargenPorComercial(IConsultaFacturas facturas) => _facturas = facturas;

    public async Task<MargenPorComercialDto> EjecutarAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var lineas = await _facturas.ListarLineasMargenAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);

        var comerciales = lineas
            .GroupBy(l => l.ComercialId is { } id ? "c:" + id : "sin")
            .Select(g =>
            {
                var ingresos = Redondeo.Dos(g.Sum(l => l.Ingreso));
                var coste = Redondeo.Dos(g.Sum(l => l.Coste));
                var margen = Redondeo.Dos(ingresos - coste);
                var primera = g.First();
                return new MargenComercialDto(
                    primera.ComercialId,
                    string.IsNullOrWhiteSpace(primera.ComercialNombre) ? "(sin comercial)" : primera.ComercialNombre,
                    ingresos, coste, margen, PorcentajeMargen(margen, ingresos));
            })
            .OrderByDescending(c => c.Margen)
            .ToList();

        var totalIngresos = Redondeo.Dos(comerciales.Sum(c => c.Ingresos));
        var totalCoste = Redondeo.Dos(comerciales.Sum(c => c.Coste));
        var totalMargen = Redondeo.Dos(totalIngresos - totalCoste);
        return new MargenPorComercialDto(desde, hasta, totalIngresos, totalCoste, totalMargen, PorcentajeMargen(totalMargen, totalIngresos), comerciales);
    }

    private static decimal? PorcentajeMargen(decimal margen, decimal ingresos) =>
        ingresos != 0m ? Redondeo.Dos(margen / ingresos * 100m) : null;
}

/// <summary>Compras a un proveedor en el periodo.</summary>
public sealed record CompraProveedorDto(Guid? ProveedorId, string Proveedor, int NumGastos, decimal Base, decimal Total);

/// <summary>Ranking de compras por proveedor del periodo, ordenado por total (descendente).</summary>
public sealed record ComprasPorProveedorDto(DateOnly Desde, DateOnly Hasta, decimal Total, IReadOnlyList<CompraProveedorDto> Proveedores);

/// <summary>Caso de uso: compras/gastos agregados por proveedor en un periodo (excluye anulados).</summary>
public sealed class GenerarComprasPorProveedor
{
    private readonly IConsultaGastos _gastos;
    private readonly IConsultaProveedores _proveedores;

    public GenerarComprasPorProveedor(IConsultaGastos gastos, IConsultaProveedores proveedores)
    {
        _gastos = gastos;
        _proveedores = proveedores;
    }

    public async Task<ComprasPorProveedorDto> EjecutarAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var gastos = (await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(g => g.Fecha >= desde && g.Fecha <= hasta && !string.Equals(g.Estado, "Anulado", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var nombres = (await _proveedores.ListarAsync(empresaId, incluirInactivos: true, ct: ct).ConfigureAwait(false))
            .ToDictionary(p => p.Id, p => p.Nombre);

        var proveedores = gastos
            .GroupBy(g => g.ProveedorId)
            .Select(g =>
            {
                var nombre = g.Key is { } id && nombres.TryGetValue(id, out var n) ? n
                    : (g.Select(x => x.ProveedorTexto).FirstOrDefault(t => !string.IsNullOrWhiteSpace(t)) ?? "(sin proveedor)");
                return new CompraProveedorDto(g.Key, nombre, g.Count(), Redondeo.Dos(g.Sum(x => x.BaseImponible)), Redondeo.Dos(g.Sum(x => x.Total)));
            })
            .OrderByDescending(p => p.Total)
            .ToList();

        return new ComprasPorProveedorDto(desde, hasta, Redondeo.Dos(proveedores.Sum(p => p.Total)), proveedores);
    }
}

/// <summary>Rotación de un artículo: unidades vendidas frente a existencias.</summary>
public sealed record RotacionArticuloDto(Guid ProductoId, string Nombre, decimal UnidadesVendidas, decimal StockActual, decimal Rotacion, decimal? DiasCobertura);

/// <summary>Informe de rotación de existencias del periodo.</summary>
public sealed record RotacionStockDto(DateOnly Desde, DateOnly Hasta, IReadOnlyList<RotacionArticuloDto> Articulos);

/// <summary>
/// Caso de uso: rotación de existencias. Cruza las unidades vendidas por artículo (líneas de factura
/// del periodo) con el stock actual de los artículos con control de existencias. <b>Rotación</b> =
/// unidades vendidas ÷ stock actual; <b>días de cobertura</b> = stock actual ÷ ventas diarias.
/// </summary>
public sealed class GenerarRotacionStock
{
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaProductos _productos;

    public GenerarRotacionStock(IConsultaFacturas facturas, IConsultaProductos productos)
    {
        _facturas = facturas;
        _productos = productos;
    }

    public async Task<RotacionStockDto> EjecutarAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var lineas = await _facturas.ListarLineasMargenAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);
        var productos = await _productos.ListarAsync(empresaId, incluirInactivos: false, ct: ct).ConfigureAwait(false);

        var vendidasPorProducto = lineas
            .Where(l => l.ProductoId is not null)
            .GroupBy(l => l.ProductoId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(l => l.Cantidad));

        var dias = Math.Max(1, hasta.DayNumber - desde.DayNumber + 1);

        var articulos = productos
            .Where(p => p.ControlarStock)
            .Select(p =>
            {
                var vendidas = vendidasPorProducto.TryGetValue(p.Id, out var v) ? v : 0m;
                var stock = p.Stock;
                var rotacion = stock > 0m ? Redondeo.Dos(vendidas / stock) : 0m;
                decimal? cobertura = vendidas > 0m ? Redondeo.Dos(stock / (vendidas / dias)) : null;
                return new RotacionArticuloDto(p.Id, p.Nombre, vendidas, stock, rotacion, cobertura);
            })
            .OrderByDescending(a => a.UnidadesVendidas)
            .ToList();

        return new RotacionStockDto(desde, hasta, articulos);
    }
}

/// <summary>Cifras de un mes: ventas, gastos y resultado (bases imponibles).</summary>
public sealed record MesComparativaDto(int Mes, decimal Ventas, decimal Gastos, decimal Resultado);

/// <summary>Comparativa mensual de un ejercicio: ventas, gastos y resultado por mes, con totales.</summary>
public sealed record ComparativaAnualDto(int Ejercicio, decimal Ventas, decimal Gastos, decimal Resultado, IReadOnlyList<MesComparativaDto> Meses);

/// <summary>
/// Caso de uso: comparativa mes a mes de un ejercicio (ventas de facturas emitidas frente a gastos, en
/// base imponible, y su resultado). Útil para ver la evolución y la estacionalidad del negocio.
/// </summary>
public sealed class GenerarComparativaMensual
{
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaGastos _gastos;

    public GenerarComparativaMensual(IConsultaFacturas facturas, IConsultaGastos gastos)
    {
        _facturas = facturas;
        _gastos = gastos;
    }

    public async Task<ComparativaAnualDto> EjecutarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        var facturas = (await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(f => f.FechaEmision.Year == ejercicio && EstadosVenta.Cuenta(f.Estado))
            .ToList();
        var gastos = (await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(g => g.Fecha.Year == ejercicio && !string.Equals(g.Estado, "Anulado", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var meses = new List<MesComparativaDto>(12);
        for (var mes = 1; mes <= 12; mes++)
        {
            var ventas = Redondeo.Dos(facturas.Where(f => f.FechaEmision.Month == mes).Sum(f => f.BaseImponible));
            var gasto = Redondeo.Dos(gastos.Where(g => g.Fecha.Month == mes).Sum(g => g.BaseImponible));
            meses.Add(new MesComparativaDto(mes, ventas, gasto, Redondeo.Dos(ventas - gasto)));
        }

        var totalVentas = Redondeo.Dos(meses.Sum(m => m.Ventas));
        var totalGastos = Redondeo.Dos(meses.Sum(m => m.Gastos));
        return new ComparativaAnualDto(ejercicio, totalVentas, totalGastos, Redondeo.Dos(totalVentas - totalGastos), meses);
    }
}

/// <summary>Ventas de un mes comparando el ejercicio con el anterior (año contra año).</summary>
public sealed record MesInteranualDto(int Mes, decimal VentasActual, decimal VentasAnterior, decimal Variacion, decimal? VariacionPorcentaje);

/// <summary>
/// Comparativa interanual (year-over-year) de ventas: cada mes del ejercicio frente al mismo mes del
/// ejercicio anterior, con la variación absoluta y el porcentaje de crecimiento. El porcentaje es
/// <c>null</c> cuando el mes anterior no tuvo ventas (no hay base para el crecimiento).
/// </summary>
public sealed record ComparativaInteranualDto(
    int Ejercicio, int EjercicioAnterior, decimal TotalActual, decimal TotalAnterior,
    decimal Variacion, decimal? VariacionPorcentaje, IReadOnlyList<MesInteranualDto> Meses);

/// <summary>
/// Caso de uso: comparativa interanual de ventas (base imponible de facturas que cuentan). Cruza el
/// ejercicio pedido con el anterior, mes a mes, para medir el crecimiento del negocio.
/// </summary>
public sealed class GenerarComparativaInteranual
{
    private readonly IConsultaFacturas _facturas;

    public GenerarComparativaInteranual(IConsultaFacturas facturas) => _facturas = facturas;

    public async Task<ComparativaInteranualDto> EjecutarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        var anterior = ejercicio - 1;
        var facturas = (await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(f => EstadosVenta.Cuenta(f.Estado) && (f.FechaEmision.Year == ejercicio || f.FechaEmision.Year == anterior))
            .ToList();

        decimal VentasMes(int anio, int mes) =>
            Redondeo.Dos(facturas.Where(f => f.FechaEmision.Year == anio && f.FechaEmision.Month == mes).Sum(f => f.BaseImponible));

        var meses = new List<MesInteranualDto>(12);
        for (var mes = 1; mes <= 12; mes++)
        {
            var act = VentasMes(ejercicio, mes);
            var ant = VentasMes(anterior, mes);
            meses.Add(new MesInteranualDto(mes, act, ant, Redondeo.Dos(act - ant), Variacion(act, ant)));
        }

        var totalActual = Redondeo.Dos(meses.Sum(m => m.VentasActual));
        var totalAnterior = Redondeo.Dos(meses.Sum(m => m.VentasAnterior));
        return new ComparativaInteranualDto(
            ejercicio, anterior, totalActual, totalAnterior,
            Redondeo.Dos(totalActual - totalAnterior), Variacion(totalActual, totalAnterior), meses);
    }

    /// <summary>% de variación, o <c>null</c> si no hay base (el periodo anterior no tuvo ventas).</summary>
    private static decimal? Variacion(decimal actual, decimal anterior) =>
        anterior > 0m ? Redondeo.Dos((actual - anterior) / anterior * 100m) : null;
}

/// <summary>Resultado de una actividad de negocio en el periodo (ventas y compras en base imponible).</summary>
public sealed record ActividadResultadoDto(Guid? ActividadNegocioId, string Actividad, decimal Ventas, decimal Compras, decimal Resultado);

/// <summary>Informe de ventas y compras segmentado por actividad de negocio, con totales.</summary>
public sealed record InformePorActividadDto(DateOnly Desde, DateOnly Hasta, decimal Ventas, decimal Compras, decimal Resultado, IReadOnlyList<ActividadResultadoDto> Actividades);

/// <summary>
/// Caso de uso: ventas (facturas emitidas) y compras (gastos) agregadas <b>por actividad de negocio</b>
/// en un periodo, en base imponible. Los documentos guardan la actividad del tercero al emitir/registrar;
/// los que no tienen actividad se agrupan como «Sin actividad». Las actividades se resuelven en el grupo.
/// </summary>
public sealed class GenerarInformePorActividad
{
    private readonly IConsultaFacturas _facturas;
    private readonly IConsultaGastos _gastos;
    private readonly AlxorCore.Organizacion.Aplicacion.CasosDeUso.IRepositorioActividades _actividades;

    public GenerarInformePorActividad(IConsultaFacturas facturas, IConsultaGastos gastos, AlxorCore.Organizacion.Aplicacion.CasosDeUso.IRepositorioActividades actividades)
    {
        _facturas = facturas;
        _gastos = gastos;
        _actividades = actividades;
    }

    public async Task<InformePorActividadDto> EjecutarAsync(Guid empresaId, Guid grupoId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var facturas = (await _facturas.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(f => f.FechaEmision >= desde && f.FechaEmision <= hasta && EstadosVenta.Cuenta(f.Estado))
            .ToList();
        var gastos = (await _gastos.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(g => g.Fecha >= desde && g.Fecha <= hasta && !string.Equals(g.Estado, "Anulado", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var nombres = (await _actividades.ListarAsync(grupoId, ct).ConfigureAwait(false)).ToDictionary(a => a.Id, a => a.Nombre);

        // La agrupación usa Guid.Empty como marcador de «sin actividad» (Guid? no vale como clave notnull).
        static Guid Clave(Guid? id) => id ?? Guid.Empty;
        var ventasPorActividad = facturas.GroupBy(f => Clave(f.ActividadNegocioId))
            .ToDictionary(g => g.Key, g => Redondeo.Dos(g.Sum(f => f.BaseImponible)));
        var comprasPorActividad = gastos.GroupBy(g => Clave(g.ActividadNegocioId))
            .ToDictionary(g => g.Key, g => Redondeo.Dos(g.Sum(x => x.BaseImponible)));

        var claves = ventasPorActividad.Keys.Union(comprasPorActividad.Keys);
        var filas = claves
            .Select(id =>
            {
                var ventas = ventasPorActividad.GetValueOrDefault(id);
                var compras = comprasPorActividad.GetValueOrDefault(id);
                var nombre = id != Guid.Empty && nombres.TryGetValue(id, out var n) ? n : "Sin actividad";
                return new ActividadResultadoDto(id == Guid.Empty ? null : id, nombre, ventas, compras, Redondeo.Dos(ventas - compras));
            })
            .OrderByDescending(f => f.Ventas)
            .ThenBy(f => f.Actividad, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var totalVentas = Redondeo.Dos(filas.Sum(f => f.Ventas));
        var totalCompras = Redondeo.Dos(filas.Sum(f => f.Compras));
        return new InformePorActividadDto(desde, hasta, totalVentas, totalCompras, Redondeo.Dos(totalVentas - totalCompras), filas);
    }
}

// ---------------------------------------------------------------------------
// Análisis ABC (Pareto): clasifica clientes o artículos en A/B/C según su
// contribución acumulada al total, para concentrar la gestión en lo que más
// pesa (la "ley de Pareto": pocos clientes/artículos explican la mayor parte).
// ---------------------------------------------------------------------------

/// <summary>Un elemento del análisis ABC: su importe, peso individual y acumulado, y la clase (A/B/C).</summary>
public sealed record ItemAbcDto(string Nombre, decimal Importe, decimal PorcentajeIndividual, decimal PorcentajeAcumulado, string Clase);

/// <summary>Resumen de una clase ABC: nº de elementos, importe y % del total que representa.</summary>
public sealed record ResumenClaseAbcDto(string Clase, int NumItems, decimal Importe, decimal Porcentaje);

/// <summary>Análisis ABC de una dimensión (clientes o artículos) en un periodo.</summary>
public sealed record AnalisisAbcDto(
    string Dimension, DateOnly Desde, DateOnly Hasta, decimal Total,
    IReadOnlyList<ResumenClaseAbcDto> Resumen, IReadOnlyList<ItemAbcDto> Items);

/// <summary>
/// Caso de uso: análisis ABC (Pareto) de <b>clientes</b> (por total facturado) o <b>artículos</b> (por
/// ingresos) de un periodo. Ordena de mayor a menor, acumula el porcentaje y clasifica: <b>A</b> hasta el
/// 80 % acumulado, <b>B</b> hasta el 95 % y <b>C</b> el resto (umbrales clásicos). Se compone sobre los
/// informes de ventas por cliente/artículo existentes.
/// </summary>
public sealed class GenerarAnalisisAbc
{
    private const decimal UmbralA = 80m;
    private const decimal UmbralB = 95m;

    private readonly GenerarVentasPorCliente _clientes;
    private readonly GenerarVentasPorArticulo _articulos;

    public GenerarAnalisisAbc(GenerarVentasPorCliente clientes, GenerarVentasPorArticulo articulos)
    {
        _clientes = clientes;
        _articulos = articulos;
    }

    public async Task<AnalisisAbcDto> EjecutarAsync(Guid empresaId, string dimension, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var esArticulos = string.Equals(dimension, "articulos", StringComparison.OrdinalIgnoreCase)
            || string.Equals(dimension, "artículos", StringComparison.OrdinalIgnoreCase);

        List<(string Nombre, decimal Importe)> datos;
        if (esArticulos)
        {
            var va = await _articulos.EjecutarAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);
            datos = va.Articulos.Where(a => a.Ingresos > 0m).Select(a => (a.Descripcion, a.Ingresos)).ToList();
        }
        else
        {
            var vc = await _clientes.EjecutarAsync(empresaId, desde, hasta, ct).ConfigureAwait(false);
            datos = vc.Clientes.Where(c => c.Total > 0m).Select(c => (c.Cliente, c.Total)).ToList();
        }

        datos = datos.OrderByDescending(d => d.Importe).ToList();
        var total = Redondeo.Dos(datos.Sum(d => d.Importe));

        var items = new List<ItemAbcDto>(datos.Count);
        decimal acumulado = 0m;
        foreach (var (nombre, importe) in datos)
        {
            // La clase se decide por el acumulado ANTES de sumar este elemento: el que cruza el 80 %
            // sigue siendo A (forma parte de alcanzar ese umbral).
            var pctPrevio = total > 0m ? acumulado / total * 100m : 0m;
            var clase = pctPrevio < UmbralA ? "A" : pctPrevio < UmbralB ? "B" : "C";
            acumulado += importe;
            var pctIndividual = total > 0m ? Redondeo.Dos(importe / total * 100m) : 0m;
            var pctAcumulado = total > 0m ? Redondeo.Dos(acumulado / total * 100m) : 0m;
            items.Add(new ItemAbcDto(nombre, importe, pctIndividual, pctAcumulado, clase));
        }

        var resumen = new[] { "A", "B", "C" }
            .Select(clase =>
            {
                var delClase = items.Where(i => i.Clase == clase).ToList();
                var importe = Redondeo.Dos(delClase.Sum(i => i.Importe));
                return new ResumenClaseAbcDto(clase, delClase.Count, importe, total > 0m ? Redondeo.Dos(importe / total * 100m) : 0m);
            })
            .ToList();

        return new AnalisisAbcDto(esArticulos ? "Artículos" : "Clientes", desde, hasta, total, resumen, items);
    }
}
