using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Resultados;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Inventario.Infraestructura;

/// <summary>
/// Implementación del puerto de Catálogo <see cref="ILibroExistencias"/>: el stock de la ficha del
/// artículo es la suma de sus existencias en todos los almacenes de la empresa, y los movimientos de la
/// ficha se registran en el almacén por defecto. No hay un segundo libro que cuadrar.
/// </summary>
internal sealed class LibroExistencias : ILibroExistencias
{
    private readonly InventarioDbContext _contexto;
    private readonly SalidasStock _salidas;

    public LibroExistencias(InventarioDbContext contexto, SalidasStock salidas)
    {
        _contexto = contexto;
        _salidas = salidas;
    }

    public async Task<IReadOnlyDictionary<Guid, decimal>> TotalesAsync(Guid empresaId, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productoIds);
        if (productoIds.Count == 0)
        {
            return new Dictionary<Guid, decimal>();
        }

        var ids = productoIds.ToHashSet();
        var filas = await _contexto.Existencias.AsNoTracking()
            .Where(e => e.EmpresaId == empresaId && ids.Contains(e.ProductoId))
            .GroupBy(e => e.ProductoId)
            .Select(g => new { ProductoId = g.Key, Total = g.Sum(x => x.Cantidad) })
            .ToListAsync(ct).ConfigureAwait(false);
        return filas.ToDictionary(f => f.ProductoId, f => f.Total);
    }

    public async Task<Resultado<decimal>> RegistrarAsync(Guid empresaId, Guid productoId, TipoMovimientoStock tipo, decimal cantidad, string? motivo, CancellationToken ct = default)
    {
        if (cantidad < 0m)
        {
            return Resultado.Fallo<decimal>(Error.Validacion("stock.cantidad_negativa", "La cantidad no puede ser negativa."));
        }

        var texto = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim();
        Resultado resultado;
        switch (tipo)
        {
            case TipoMovimientoStock.Entrada:
            case TipoMovimientoStock.DevolucionVenta:
                if (cantidad == 0m)
                {
                    return Resultado.Ok(await _salidas.TotalAsync(empresaId, productoId, ct).ConfigureAwait(false));
                }

                resultado = await _salidas.EntrarAsync(empresaId, productoId, cantidad, Mapear(tipo), texto ?? "Entrada", ct: ct).ConfigureAwait(false);
                break;

            case TipoMovimientoStock.Salida:
            case TipoMovimientoStock.Venta:
                if (cantidad == 0m)
                {
                    return Resultado.Ok(await _salidas.TotalAsync(empresaId, productoId, ct).ConfigureAwait(false));
                }

                // La ficha siempre ha admitido sacar sin stock: lo que falte queda en negativo, a la vista.
                var salida = await _salidas.SacarAsync(empresaId, new OrdenSalida(productoId, cantidad, Mapear(tipo),
                    texto ?? "Salida", SiFalta: SiFaltaStock.DejarEnNegativo), ct).ConfigureAwait(false);
                resultado = salida.EsFallo ? Resultado.Fallo(salida.Error) : Resultado.Ok();
                break;

            case TipoMovimientoStock.Ajuste:
                // Ajuste a lo contado: se mueve la diferencia con el total de todos los almacenes.
                var total = await _salidas.TotalAsync(empresaId, productoId, ct).ConfigureAwait(false);
                var diferencia = ReglaFefo.Redondear(cantidad - total);
                if (diferencia > 0m)
                {
                    resultado = await _salidas.EntrarAsync(empresaId, productoId, diferencia, TipoMovimientoInventario.Ajuste, texto ?? "Recuento", ct: ct).ConfigureAwait(false);
                }
                else if (diferencia < 0m)
                {
                    var baja = await _salidas.SacarAsync(empresaId, new OrdenSalida(productoId, -diferencia, TipoMovimientoInventario.Ajuste,
                        texto ?? "Recuento", SiFalta: SiFaltaStock.DejarEnNegativo), ct).ConfigureAwait(false);
                    resultado = baja.EsFallo ? Resultado.Fallo(baja.Error) : Resultado.Ok();
                }
                else
                {
                    return Resultado.Ok(total);
                }

                break;

            default:
                return Resultado.Fallo<decimal>(Error.Validacion("stock.tipo_invalido", "Tipo de movimiento de stock no válido."));
        }

        if (resultado.EsFallo)
        {
            return Resultado.Fallo<decimal>(resultado.Error);
        }

        await _contexto.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await _salidas.TotalAsync(empresaId, productoId, ct).ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<MovimientoStockDto>> MovimientosAsync(Guid empresaId, Guid productoId, CancellationToken ct = default)
    {
        var movimientos = await _contexto.Movimientos.AsNoTracking()
            .Where(m => m.EmpresaId == empresaId && m.ProductoId == productoId
                && m.Tipo != TipoMovimientoInventario.TraspasoSalida && m.Tipo != TipoMovimientoInventario.TraspasoEntrada)
            .OrderByDescending(m => m.CreadoEn)
            .ToListAsync(ct).ConfigureAwait(false);

        // El stock tras cada movimiento se reconstruye hacia atrás desde el total actual, así la fila más
        // reciente coincide siempre con el stock de la ficha.
        var saldo = await _salidas.TotalAsync(empresaId, productoId, ct).ConfigureAwait(false);
        var filas = new List<MovimientoStockDto>(movimientos.Count);
        foreach (var m in movimientos)
        {
            filas.Add(new MovimientoStockDto(m.CreadoEn, m.Tipo.ToString(), m.Cantidad, saldo, m.Motivo));
            saldo = ReglaFefo.Redondear(saldo - m.Cantidad);
        }

        return filas;
    }

    private static TipoMovimientoInventario Mapear(TipoMovimientoStock tipo) => tipo switch
    {
        TipoMovimientoStock.Entrada => TipoMovimientoInventario.Entrada,
        TipoMovimientoStock.Salida => TipoMovimientoInventario.Salida,
        TipoMovimientoStock.Venta => TipoMovimientoInventario.Venta,
        TipoMovimientoStock.DevolucionVenta => TipoMovimientoInventario.DevolucionVenta,
        _ => TipoMovimientoInventario.Ajuste,
    };
}

/// <summary>
/// Implementación del puerto de Catálogo <see cref="IStockVentas"/> sobre el libro único: las facturas y
/// tickets sacan del almacén del documento (o de cualquiera, por FEFO) y las anulaciones y rectificativas
/// a la baja devuelven a donde salió. Ignora los artículos sin control de stock y no falla por falta de
/// stock: la venta ya es un hecho fiscal, así que la existencia queda en negativo y el descuadre se ve.
/// </summary>
internal sealed class StockVentasInventario : IStockVentas
{
    private readonly IRepositorioProductos _productos;
    private readonly SalidasStock _salidas;
    private readonly IUnidadDeTrabajoInventario _unidad;

    public StockVentasInventario(IRepositorioProductos productos, SalidasStock salidas, IUnidadDeTrabajoInventario unidad)
    {
        _productos = productos;
        _salidas = salidas;
        _unidad = unidad;
    }

    public async Task DescontarVentaAsync(Guid empresaId, IReadOnlyList<LineaVenta> lineas, Guid? almacenId = null, string? referencia = null, CancellationToken ct = default)
    {
        var movido = false;
        foreach (var (productoId, cantidad) in await ConStockAsync(lineas, ct).ConfigureAwait(false))
        {
            var salida = await _salidas.SacarAsync(empresaId, new OrdenSalida(productoId, cantidad, TipoMovimientoInventario.Venta,
                "Venta", referencia, almacenId, SiFalta: SiFaltaStock.DejarEnNegativo), ct).ConfigureAwait(false);
            movido |= salida.EsCorrecto;
        }

        if (movido)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
    }

    public async Task ReponerVentaAsync(Guid empresaId, IReadOnlyList<LineaVenta> lineas, string motivo, Guid? almacenId = null, string? referencia = null, CancellationToken ct = default)
    {
        var texto = string.IsNullOrWhiteSpace(motivo) ? "Devolución de venta" : motivo.Trim();
        var movido = false;
        foreach (var (productoId, cantidad) in await ConStockAsync(lineas, ct).ConfigureAwait(false))
        {
            await _salidas.DevolverVentaAsync(empresaId, productoId, cantidad, texto, referencia, almacenId, ct).ConfigureAwait(false);
            movido = true;
        }

        if (movido)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
    }

    /// <summary>Cantidades por artículo (sumando líneas repetidas) de los que llevan control de stock.</summary>
    private async Task<IReadOnlyList<(Guid ProductoId, decimal Cantidad)>> ConStockAsync(IReadOnlyList<LineaVenta> lineas, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        var resultado = new List<(Guid, decimal)>();
        foreach (var grupo in lineas.Where(l => l.Cantidad > 0m).GroupBy(l => l.ProductoId))
        {
            var producto = await _productos.ObtenerPorIdAsync(grupo.Key, ct).ConfigureAwait(false);
            if (producto is { ControlarStock: true })
            {
                resultado.Add((grupo.Key, grupo.Sum(l => l.Cantidad)));
            }
        }

        return resultado;
    }
}
