using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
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
    private readonly EntradasStock _entradas;
    private readonly AlmacenPorDefecto _porDefecto;
    private readonly IReloj _reloj;

    public LibroExistencias(InventarioDbContext contexto, SalidasStock salidas, EntradasStock entradas, AlmacenPorDefecto porDefecto, IReloj reloj)
    {
        _contexto = contexto;
        _salidas = salidas;
        _entradas = entradas;
        _porDefecto = porDefecto;
        _reloj = reloj;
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

    public async Task<Resultado<decimal>> RegistrarAsync(Guid empresaId, Guid productoId, TipoMovimientoStock tipo, decimal cantidad, string? motivo, LoteMovimiento? lote = null, CancellationToken ct = default)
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
                    return Resultado.Ok(await _salidas.TotalAsync(empresaId, productoId, ct: ct).ConfigureAwait(false));
                }

                resultado = await EntrarAsync(empresaId, productoId, cantidad, Mapear(tipo), texto ?? "Entrada", lote, ct).ConfigureAwait(false);
                break;

            case TipoMovimientoStock.Salida:
            case TipoMovimientoStock.Venta:
                if (cantidad == 0m)
                {
                    return Resultado.Ok(await _salidas.TotalAsync(empresaId, productoId, ct: ct).ConfigureAwait(false));
                }

                // La ficha siempre ha admitido sacar sin stock: lo que falte queda en negativo, a la vista. De un lote
                // concreto, no: no puede salir de él más de lo que tiene.
                var salida = await _salidas.SacarAsync(empresaId, new OrdenSalida(productoId, cantidad, Mapear(tipo),
                    texto ?? "Salida", Lote: lote?.Codigo, SiFalta: lote is null ? SiFaltaStock.DejarEnNegativo : SiFaltaStock.Fallar), ct).ConfigureAwait(false);
                resultado = salida.EsFallo ? Resultado.Fallo(salida.Error) : Resultado.Ok();
                break;

            case TipoMovimientoStock.Ajuste:
                // Ajuste a lo contado: se mueve la diferencia con el total de todos los almacenes (del lote, si se indica).
                var total = await _salidas.TotalAsync(empresaId, productoId, lote?.Codigo, ct).ConfigureAwait(false);
                var diferencia = ReglaReparto.Redondear(cantidad - total);
                if (diferencia > 0m)
                {
                    resultado = await EntrarAsync(empresaId, productoId, diferencia, TipoMovimientoInventario.Ajuste, texto ?? "Recuento", lote, ct).ConfigureAwait(false);
                }
                else if (diferencia < 0m)
                {
                    var baja = await _salidas.SacarAsync(empresaId, new OrdenSalida(productoId, -diferencia, TipoMovimientoInventario.Ajuste,
                        texto ?? "Recuento", Lote: lote?.Codigo, SiFalta: SiFaltaStock.DejarEnNegativo), ct).ConfigureAwait(false);
                    resultado = baja.EsFallo ? Resultado.Fallo(baja.Error) : Resultado.Ok();
                }
                else
                {
                    return Resultado.Ok(await _salidas.TotalAsync(empresaId, productoId, ct: ct).ConfigureAwait(false));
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
        return Resultado.Ok(await _salidas.TotalAsync(empresaId, productoId, ct: ct).ConfigureAwait(false));
    }

    private async Task<Resultado> EntrarAsync(Guid empresaId, Guid productoId, decimal cantidad, TipoMovimientoInventario tipo, string motivo, LoteMovimiento? lote, CancellationToken ct)
    {
        var almacen = await _porDefecto.ResolverAsync(empresaId, ct).ConfigureAwait(false);
        var entrada = await _entradas.EntrarAsync(empresaId, new OrdenEntrada(productoId, almacen, cantidad, tipo, _reloj.Hoy, motivo,
            Lotes: lote is null ? null : [new LoteEntrada(lote.Codigo, null, lote.Caducidad, lote.FechaFabricacion)], Origen: lote is null ? null : motivo), ct).ConfigureAwait(false);
        return entrada.EsFallo ? Resultado.Fallo(entrada.Error) : Resultado.Ok();
    }

    public async Task<IReadOnlyList<MovimientoStockDto>> MovimientosAsync(Guid empresaId, Guid productoId, bool conTraspasos = false, CancellationToken ct = default)
    {
        var movimientos = await _contexto.Movimientos.AsNoTracking()
            .Where(m => m.EmpresaId == empresaId && m.ProductoId == productoId
                && (conTraspasos || (m.Tipo != TipoMovimientoInventario.TraspasoSalida && m.Tipo != TipoMovimientoInventario.TraspasoEntrada)))
            .OrderByDescending(m => m.CreadoEn)
            .ToListAsync(ct).ConfigureAwait(false);

        // El stock tras cada movimiento se reconstruye hacia atrás desde el total actual, así la fila más
        // reciente coincide siempre con el stock de la ficha.
        var saldo = await _salidas.TotalAsync(empresaId, productoId, ct: ct).ConfigureAwait(false);
        var almacenes = await _contexto.Almacenes.AsNoTracking().ToDictionaryAsync(a => a.Id, a => a.Nombre, ct).ConfigureAwait(false);
        var ubicaciones = movimientos.Exists(m => m.UbicacionId is not null)
            ? await _contexto.Ubicaciones.AsNoTracking().ToDictionaryAsync(u => u.Id, u => u.Codigo, ct).ConfigureAwait(false)
            : [];
        var filas = new List<MovimientoStockDto>(movimientos.Count);
        foreach (var m in movimientos)
        {
            filas.Add(new MovimientoStockDto(m.CreadoEn, m.Tipo.ToString(), m.Cantidad, saldo, m.Motivo, m.Fecha, almacenes.GetValueOrDefault(m.AlmacenId),
                m.UbicacionId is { } u ? ubicaciones.GetValueOrDefault(u) : null, m.Lote, m.Referencia, m.CosteUnitario));
            if (m.Tipo is not (TipoMovimientoInventario.TraspasoSalida or TipoMovimientoInventario.TraspasoEntrada))
            {
                saldo = ReglaReparto.Redondear(saldo - m.Cantidad);
            }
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
/// tickets sacan del almacén del documento (o de cualquiera), del lote que toque según el artículo, y las anulaciones y rectificativas
/// a la baja devuelven a donde salió. Ignora los artículos sin control de stock y no falla por falta de
/// stock: la venta ya es un hecho fiscal, así que la existencia queda en negativo y el descuadre se ve.
/// </summary>
internal sealed class StockVentasInventario : IStockVentas
{
    private readonly IRepositorioProductos _productos;
    private readonly SalidasStock _salidas;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IReservasStock _reservas;
    private readonly IReloj _reloj;

    public StockVentasInventario(IRepositorioProductos productos, SalidasStock salidas, IRepositorioMovimientos movimientos, IReservasStock reservas, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _reservas = reservas;
        _reloj = reloj;
        _productos = productos;
        _salidas = salidas;
        _movimientos = movimientos;
        _unidad = unidad;
    }

    public async Task DescontarVentaAsync(Guid empresaId, IReadOnlyList<LineaVenta> lineas, Guid? almacenId = null, string? referencia = null, DateOnly? fecha = null,
        DocumentoOrigen? documento = null, Guid? pedidoId = null, CancellationToken ct = default)
    {
        var movido = false;
        var llevan = await ConStockAsync(lineas, ct).ConfigureAwait(false);
        if (pedidoId is { } pedido)
        {
            await _reservas.ServirDeOrigenAsync(empresaId, ReservaStock.DePedidoVenta, pedido, llevan.Select(l => new LineaAReservar(l.ProductoId, l.Cantidad)).ToList(), almacenId, referencia, fecha, documento, "Venta", ct)
                .ConfigureAwait(false);
            return;
        }

        foreach (var (productoId, cantidad) in llevan)
        {
            var salida = await _salidas.SacarAsync(empresaId, new OrdenSalida(productoId, cantidad, TipoMovimientoInventario.Venta,
                "Venta", referencia, almacenId, SiFalta: SiFaltaStock.DejarEnNegativo, Fecha: _reloj.NoFutura(fecha), Documento: documento), ct).ConfigureAwait(false);
            movido |= salida.EsCorrecto;
        }

        if (movido)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
    }

    public async Task ReponerVentaAsync(Guid empresaId, IReadOnlyList<LineaVenta> lineas, string motivo, Guid? almacenId = null, string? referencia = null, DateOnly? fecha = null,
        IReadOnlyList<EntregaAnterior>? entregas = null, DocumentoOrigen? documento = null, CancellationToken ct = default)
    {
        var texto = string.IsNullOrWhiteSpace(motivo) ? "Devolución de venta" : motivo.Trim();
        var movido = false;
        var albaranes = entregas?.Select(e => new AlxorCore.Inventario.Aplicacion.EntregaConAlbaran(e.Referencia, e.Hecha)).ToList();
        foreach (var (productoId, cantidad) in await ConStockAsync(lineas, ct).ConfigureAwait(false))
        {
            await _salidas.DevolverVentaAsync(empresaId, productoId, cantidad, texto, referencia, almacenId, fecha, albaranes, documento, ct).ConfigureAwait(false);
            movido = true;
        }

        if (movido)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyList<LoteVendido>> LotesVendidosAsync(Guid empresaId, string referencia, DateOnly dia, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productoIds);
        var lotes = new List<LoteVendido>();
        foreach (var productoId in productoIds.Distinct())
        {
            var movimientos = await _movimientos.ListarVentasPorReferenciaAsync(empresaId, productoId, referencia, ct).ConfigureAwait(false);
            lotes.AddRange(movimientos.Where(m => m.Lote is not null && _reloj.Zona.Dia(m.CreadoEn) is var apuntado && apuntado >= dia && apuntado <= dia.AddDays(1)).GroupBy(m => m.Lote!).Select(g => new LoteVendido(productoId, g.Key, ReglaReparto.Redondear(-g.Sum(m => m.Cantidad)))).Where(l => l.Cantidad > 0m));
        }

        return lotes;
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
