using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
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
/// a la baja devuelven a donde salió. Las facturas y los tickets ignoran los artículos sin control de stock; un albarán
/// solo ignora los que no tienen nada en el almacén. No falla por falta de stock: la venta ya es un hecho fiscal, así que
/// la existencia queda en negativo y el descuadre se ve.
/// </summary>
internal sealed class StockVentasInventario : IStockVentas
{
    private const string PorVenta = "Venta";

    private readonly StockPorLotes _stock;
    private readonly AlmacenPorDefecto _porDefecto;
    private readonly IRepositorioProductos _productos;
    private readonly SalidasStock _salidas;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IReservasStock _reservas;
    private readonly DevolucionesDeClientes _devoluciones;
    private readonly IReloj _reloj;

    public StockVentasInventario(IRepositorioProductos productos, SalidasStock salidas, StockPorLotes stock, AlmacenPorDefecto porDefecto, IRepositorioMovimientos movimientos,
        IReservasStock reservas, DevolucionesDeClientes devoluciones, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _devoluciones = devoluciones;
        _stock = stock;
        _porDefecto = porDefecto;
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
        var conAlbaran = documento is { Tipo: OrigenesMovimiento.AlbaranVenta };
        var llevan = await ConStockAsync(empresaId, lineas, conAlbaran, ct).ConfigureAwait(false);
        if (pedidoId is { } pedido)
        {
            await _reservas.ServirDeOrigenAsync(empresaId, ReservaStock.DePedidoVenta, pedido, llevan.Select(l => new LineaAReservar(l.ProductoId, l.Cantidad, l.Lote)).ToList(), almacenId, referencia, fecha, documento, PorVenta, ct)
                .ConfigureAwait(false);
            return;
        }

        foreach (var (productoId, cantidad, lote) in llevan)
        {
            var salida = await _salidas.SacarAsync(empresaId, new OrdenSalida(productoId, cantidad, TipoMovimientoInventario.Venta,
                conAlbaran ? ServicioReservasStock.PorAlbaran : PorVenta, referencia, almacenId, Lote: lote, SiFalta: SiFaltaStock.DejarEnNegativo, Fecha: _reloj.NoFutura(fecha), Documento: documento), ct).ConfigureAwait(false);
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
        ArgumentNullException.ThrowIfNull(lineas);
        var texto = string.IsNullOrWhiteSpace(motivo) ? "Devolución de venta" : motivo.Trim();
        var movido = false;
        var albaranes = entregas?.Select(e => Como(e)).ToList();
        foreach (var (productoId, cantidad) in lineas.Where(l => l.Cantidad > 0m).GroupBy(l => l.ProductoId).Select(g => (g.Key, g.Sum(l => l.Cantidad))))
        {
            if (await _productos.ObtenerPorIdAsync(productoId, ct).ConfigureAwait(false) is { } producto)
            {
                await _salidas.DevolverVentaAsync(empresaId, productoId, cantidad, texto, referencia, almacenId, fecha, albaranes, documento, !producto.ControlarStock, ct).ConfigureAwait(false);
                movido = true;
            }
        }

        if (movido)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
    }

    private static EntregaConAlbaran Como(EntregaAnterior e) => new(e.Referencia, e.Hecha, e.DocumentoId);

    /// <summary>
    /// ¿Sale del almacén con un albarán? Lo que lleva control de stock, siempre. Lo que no, si ha entrado en él:
    /// la mercancía que hay sale al entregarla, aunque su ficha no diga que se controle.
    /// </summary>
    private async Task<bool> SaleConAlbaranAsync(Guid empresaId, Guid productoId, CancellationToken ct) =>
        await _productos.ObtenerPorIdAsync(productoId, ct).ConfigureAwait(false) is { } producto
        && (producto.ControlarStock || await _salidas.HaEntradoAsync(empresaId, productoId, ct).ConfigureAwait(false));

    /// <summary>El plan de cada artículo que sale del almacén.</summary>
    private async Task<IReadOnlyList<(Guid ProductoId, PlanDeCorreccion Plan)>> PlanesAsync(Guid empresaId, CorreccionEntrega c, CancellationToken ct)
    {
        var planes = new List<(Guid, PlanDeCorreccion)>();
        foreach (var productoId in c.Articulos.Union(c.Queda.Select(l => l.ProductoId)))
        {
            if (await SaleConAlbaranAsync(empresaId, productoId, ct).ConfigureAwait(false))
            {
                planes.Add((productoId, await _salidas.PlanDeCorreccionAsync(empresaId, productoId, Como(c.Entrega), c.Queda.Where(l => l.ProductoId == productoId && l.Cantidad > 0m).Select(l => (l.Lote, l.Cantidad)), c.SoloDe, ct).ConfigureAwait(false)));
            }
        }

        return planes;
    }

    public async Task<Guid?> AlmacenQueSirveAsync(Guid empresaId, IReadOnlyList<LineaVenta> lineas, CancellationToken ct = default)
    {
        var llevan = (await ConStockAsync(empresaId, lineas, true, ct).ConfigureAwait(false)).GroupBy(l => l.ProductoId).Select(g => (g.Key, Cantidad: g.Sum(l => l.Cantidad))).ToList();
        if (llevan.Count == 0)
        {
            return null;
        }

        var porDefecto = await _porDefecto.ResolverAsync(empresaId, ct).ConfigureAwait(false);
        var hayAlgo = false;
        Dictionary<Guid, string>? loTienen = null;
        foreach (var (productoId, cantidad) in llevan)
        {
            var stock = await _stock.ObtenerAsync(empresaId, productoId, ct).ConfigureAwait(false);
            var suyos = stock.Almacenes.Where(a => stock.DisponibleEn(a.Key) is var hay && hay > 0m && (hayAlgo = true) && hay >= cantidad).ToDictionary(a => a.Key, a => a.Value);
            loTienen = loTienen is null ? suyos : loTienen.Where(a => suyos.ContainsKey(a.Key)).ToDictionary(a => a.Key, a => a.Value);
        }

        return !hayAlgo || loTienen!.ContainsKey(porDefecto) ? porDefecto
            : loTienen.OrderBy(a => a.Value, StringComparer.CurrentCulture).Select(a => (Guid?)a.Key).FirstOrDefault();
    }

    public async Task<IReadOnlyList<LineaVenta>> FaltaPorSacarAsync(Guid empresaId, CorreccionEntrega correccion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(correccion);
        return (await PlanesAsync(empresaId, correccion, ct).ConfigureAwait(false)).SelectMany(p => p.Plan.Falta.Select(f => new LineaVenta(p.ProductoId, f.Cantidad, f.Lote))).ToList();
    }

    public async Task DevolverLoQueSobraAsync(Guid empresaId, CorreccionEntrega correccion, string motivo, DocumentoOrigen documento, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(correccion);
        foreach (var (productoId, plan) in await PlanesAsync(empresaId, correccion, ct).ConfigureAwait(false))
        {
            await _salidas.CorregirAsync(empresaId, productoId, plan, Como(correccion.Entrega), correccion.Fecha, correccion.FechaAnterior, motivo, ServicioReservasStock.PorAlbaran, documento, ct).ConfigureAwait(false);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }

    public async Task<Error?> LoteQueNoSirveAsync(Guid empresaId, Guid? almacenId, IReadOnlyList<LineaVenta> lineas, CancellationToken ct = default)
    {
        foreach (var (productoId, cantidad, lote) in (await ConStockAsync(empresaId, lineas, true, ct).ConfigureAwait(false)).Where(l => l.Lote is not null))
        {
            var stock = await _stock.ObtenerAsync(empresaId, productoId, ct).ConfigureAwait(false);
            var suyos = stock.Huecos.Where(h => (almacenId is null || h.AlmacenId == almacenId) && string.Equals(h.Lote, lote, StringComparison.Ordinal) && h.Cantidad > 0m).ToList();
            var criterio = stock.ParaServir.ParaLotePedido();
            var hay = ReglaReparto.Redondear(suyos.Where(criterio.Sale).Sum(h => h.Cantidad));
            if (hay >= cantidad)
            {
                continue;
            }

            var donde = almacenId is { } a && stock.Almacenes.TryGetValue(a, out var nombre) ? $" en {nombre}" : string.Empty;
            return Error.Validacion("albaranventa.lote", suyos.Count == 0 ? $"Sin existencias del lote «{lote}» de «{stock.Articulo.Nombre}»{donde}."
                : suyos.TrueForAll(h => !criterio.Sale(h)) ? $"El lote «{lote}» de «{stock.Articulo.Nombre}» no se puede servir{donde}: {suyos[0].Retenido ?? "está en un almacén que no sirve ventas"}."
                : $"Del lote «{lote}» de «{stock.Articulo.Nombre}» hay disponibles {hay.EnEspanol()}{donde}, y el albarán incluye {cantidad.EnEspanol()}.");
        }

        return null;
    }

    public async Task<Error?> NoSePuedeRecogerAsync(Guid empresaId, IReadOnlyList<VueltaDeVenta> vuelven, Guid? almacenId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(vuelven);
        if (almacenId is { } almacen && await _devoluciones.NoEntraEnAsync(almacen, ct).ConfigureAwait(false) is { } noEntra)
        {
            return noEntra;
        }

        foreach (var v in vuelven.Where(v => v.Lote is not null))
        {
            var salieron = (await LotesVendidosAsync(empresaId, v.Entrega, [v.ProductoId], ct).ConfigureAwait(false)).Select(l => l.Lote).ToList();
            if (salieron.Count > 0 && !salieron.Contains(v.Lote!, StringComparer.Ordinal))
            {
                var articulo = await _productos.ObtenerPorIdAsync(v.ProductoId, ct).ConfigureAwait(false);
                return Error.Validacion("devolucion.lote", $"El lote «{v.Lote}» de «{articulo?.Nombre}» no salió con {v.Entrega.Referencia}: salió {(salieron.Count == 1 ? "el" : "de los lotes")} {string.Join(", ", salieron)}.");
            }
        }

        return null;
    }

    public async Task RecogerDevolucionAsync(Guid empresaId, IReadOnlyList<VueltaDeVenta> vuelven, Guid? almacenId, string motivo, DateOnly fecha, DocumentoOrigen documento, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(vuelven);
        var movido = false;

        // Lo que dice su lote, antes: lo demás se queda con los otros.
        foreach (var v in vuelven.Where(v => v.Cantidad > 0m).OrderBy(v => v.Lote is null ? 1 : 0))
        {
            if (await _productos.ObtenerPorIdAsync(v.ProductoId, ct).ConfigureAwait(false) is { } producto)
            {
                await _devoluciones.RecogerAsync(empresaId, new RecogidaDeCliente(v.ProductoId, v.Cantidad, v.Lote, v.ARevisar, almacenId, motivo, _reloj.NoFutura(fecha), documento),
                    Como(v.Entrega), v.Entrega.ConFactura, soloLoQueSalio: !producto.ControlarStock, ct).ConfigureAwait(false);
                movido = true;
            }
        }

        if (movido)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
    }

    public async Task DeshacerDevolucionAsync(Guid empresaId, DocumentoOrigen documento, string motivo, CancellationToken ct = default)
    {
        if (await _devoluciones.DeshacerAsync(empresaId, documento, motivo, ct).ConfigureAwait(false))
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyList<LoteVendido>> LotesVendidosAsync(Guid empresaId, EntregaAnterior entrega, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        var movimientos = await SalidasDeAsync(empresaId, entrega, productoIds, ct).ConfigureAwait(false);
        return movimientos.Where(m => m.Lote is not null).GroupBy(m => (m.ProductoId, Lote: m.Lote!))
            .Select(g => new LoteVendido(g.Key.ProductoId, g.Key.Lote, ReglaReparto.Redondear(-g.Sum(m => m.Cantidad)))).Where(l => l.Cantidad > 0m).ToList();
    }

    public async Task<Guid?> AlmacenDeSalidaAsync(Guid empresaId, EntregaAnterior entrega, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        var movimientos = await SalidasDeAsync(empresaId, entrega, productoIds, ct).ConfigureAwait(false);
        return movimientos.GroupBy(m => m.AlmacenId).Where(g => g.Sum(m => m.Cantidad) < 0m).Select(g => g.Key).ToList() is [var unico] ? unico : null;
    }

    // Lo que se movió con el albarán o con la factura, también lo que volvió al corregirlo.
    private async Task<List<MovimientoDto>> SalidasDeAsync(Guid empresaId, EntregaAnterior entrega, IReadOnlyCollection<Guid> productoIds, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entrega);
        ArgumentNullException.ThrowIfNull(productoIds);
        var suya = Como(entrega);
        var salidas = new List<MovimientoDto>();
        foreach (var productoId in productoIds.Distinct())
        {
            var movimientos = await _movimientos.ListarVentasPorReferenciaAsync(empresaId, productoId, entrega.Referencia, ct).ConfigureAwait(false);
            salidas.AddRange(movimientos.Where(m => entrega.ConFactura
                ? m.OrigenTipo is OrigenesMovimiento.Factura or OrigenesMovimiento.Ticket && m.OrigenId == entrega.DocumentoId
                : suya.EsSuyo(m, _reloj)));
        }

        return salidas;
    }

    /// <summary>Cantidades por artículo y lote elegido (sumando líneas repetidas) de los que salen del almacén. Lo que va con lote, antes.</summary>
    /// <param name="conAlbaran">Salen con un albarán. Con una factura o un ticket, solo lo que lleva control de stock.</param>
    private async Task<IReadOnlyList<(Guid ProductoId, decimal Cantidad, string? Lote)>> ConStockAsync(Guid empresaId, IReadOnlyList<LineaVenta> lineas, bool conAlbaran, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        var resultado = new List<(Guid, decimal, string?)>();
        foreach (var grupo in lineas.Where(l => l.Cantidad > 0m).GroupBy(l => (l.ProductoId, l.Lote)).OrderBy(g => g.Key.Lote is null ? 1 : 0))
        {
            var articulo = grupo.Key.ProductoId;
            if (conAlbaran ? await SaleConAlbaranAsync(empresaId, articulo, ct).ConfigureAwait(false) : await _productos.ObtenerPorIdAsync(articulo, ct).ConfigureAwait(false) is { ControlarStock: true })
            {
                resultado.Add((articulo, grupo.Sum(l => l.Cantidad), grupo.Key.Lote));
            }
        }

        return resultado;
    }
}
