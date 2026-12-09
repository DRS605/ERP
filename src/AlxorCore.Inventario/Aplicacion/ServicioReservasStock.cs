using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>
/// Implementación del puerto <see cref="IReservasStock"/>: reserva stock desde otros módulos (p. ej. al confirmar
/// un pedido de venta) repartiendo entre almacenes según el disponible (físico − reservado). Es best-effort:
/// reserva lo que haya disponible y agrupa las reservas bajo el documento de origen para poder liberarlas luego.
/// Guarda en su propia unidad de trabajo (consistencia eventual entre módulos).
/// </summary>
public sealed class ServicioReservasStock : IReservasStock
{
    private readonly IRepositorioReservas _reservas;
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public ServicioReservasStock(IRepositorioReservas reservas, IRepositorioExistencias existencias,
        IRepositorioMovimientos movimientos, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _reservas = reservas;
        _existencias = existencias;
        _movimientos = movimientos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task ReservarParaOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, string? referencia,
        IReadOnlyList<LineaAReservar> lineas, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (string.IsNullOrWhiteSpace(origenTipo) || lineas.Count == 0)
        {
            return;
        }

        // Agrupa por artículo (un pedido puede repetir producto en varias líneas).
        var porProducto = lineas
            .Where(l => l.Cantidad > 0m)
            .GroupBy(l => l.ProductoId)
            .Select(g => (ProductoId: g.Key, Cantidad: g.Sum(x => x.Cantidad)));

        var creadas = 0;
        foreach (var (productoId, cantidadTotal) in porProducto)
        {
            var disponiblePorAlmacen = await CalcularDisponiblePorAlmacenAsync(empresaId, productoId, ct).ConfigureAwait(false);

            var pendiente = ConsultarDisponibilidad.Round(cantidadTotal);
            foreach (var (almacenId, disponible) in disponiblePorAlmacen)
            {
                if (pendiente <= 0m)
                {
                    break;
                }

                if (disponible <= 0m)
                {
                    continue;
                }

                var aReservar = Math.Min(pendiente, disponible);
                var reserva = Dominio.ReservaStock.Crear(empresaId, productoId, almacenId, null, null,
                    aReservar, origenTipo, origenId, referencia, _reloj);
                if (reserva.EsFallo)
                {
                    continue;
                }

                _reservas.Agregar(reserva.Valor);
                pendiente = ConsultarDisponibilidad.Round(pendiente - aReservar);
                creadas++;
            }
            // Si no hay disponible suficiente, se reserva lo que haya (best-effort); el resto queda sin reservar.
        }

        if (creadas > 0)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
    }

    public async Task ServirDeOrigenAsync(Guid empresaId, string origenTipo, Guid origenId,
        IReadOnlyList<LineaAReservar> lineas, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (string.IsNullOrWhiteSpace(origenTipo) || lineas.Count == 0)
        {
            return;
        }

        var activas = await _reservas.ListarActivasPorOrigenAsync(empresaId, origenTipo, origenId, ct).ConfigureAwait(false);
        var hoy = DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);
        var afectado = false;

        var porProducto = lineas
            .Where(l => l.Cantidad > 0m)
            .GroupBy(l => l.ProductoId)
            .Select(g => (ProductoId: g.Key, Cantidad: ConsultarDisponibilidad.Round(g.Sum(x => x.Cantidad))));

        foreach (var (productoId, cantidadEntregada) in porProducto)
        {
            var pendiente = cantidadEntregada;

            // 1) Consume primero las reservas vivas del documento, desde sus almacenes (FIFO por antigüedad).
            foreach (var reserva in activas.Where(r => r.ProductoId == productoId && r.Estado == EstadoReserva.Activa).OrderBy(r => r.CreadoEn))
            {
                if (pendiente <= 0m)
                {
                    break;
                }

                var t = Math.Min(pendiente, reserva.Cantidad);
                if (await DarSalidaAsync(empresaId, productoId, reserva.AlmacenId, reserva.UbicacionId, reserva.Lote, t, reserva.Referencia, hoy, ct).ConfigureAwait(false))
                {
                    afectado = true;
                }

                if (reserva.Consumir(t, _reloj).EsCorrecto)
                {
                    afectado = true;
                }

                pendiente = ConsultarDisponibilidad.Round(pendiente - t);
            }

            // 2) Si se entregó más de lo reservado, descuenta el resto del disponible físico del artículo.
            if (pendiente > 0m)
            {
                var existencias = await _existencias.ListarPorProductoAsync(empresaId, productoId, ct).ConfigureAwait(false);
                foreach (var e in existencias.Where(x => x.Cantidad > 0m).OrderByDescending(x => x.Cantidad))
                {
                    if (pendiente <= 0m)
                    {
                        break;
                    }

                    var t = Math.Min(pendiente, e.Cantidad);
                    if (await DarSalidaAsync(empresaId, productoId, e.AlmacenId, e.UbicacionId, e.Lote, t, null, hoy, ct).ConfigureAwait(false))
                    {
                        afectado = true;
                        pendiente = ConsultarDisponibilidad.Round(pendiente - t);
                    }
                    else
                    {
                        break;
                    }
                }
            }
        }

        if (afectado)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
    }

    /// <summary>Da salida física de una existencia concreta y registra el movimiento. Devuelve si pudo descontar algo.</summary>
    private async Task<bool> DarSalidaAsync(Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId, string? lote,
        decimal cantidad, string? referencia, DateOnly fecha, CancellationToken ct)
    {
        if (cantidad <= 0m)
        {
            return false;
        }

        var existencia = await _existencias.ObtenerAsync(empresaId, productoId, almacenId, ubicacionId, lote, ct).ConfigureAwait(false);
        if (existencia is null)
        {
            return false;
        }

        var baja = Math.Min(cantidad, existencia.Cantidad);
        if (baja <= 0m || existencia.Disminuir(baja).EsFallo)
        {
            return false;
        }

        _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, productoId, almacenId, ubicacionId,
            TipoMovimientoInventario.Salida, -baja, fecha, "Entrega (albarán)", referencia, _reloj, lote));
        return true;
    }

    public async Task<IReadOnlyDictionary<Guid, decimal>> ReservadoActivoPorOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default)
    {
        var activas = await _reservas.ListarActivasPorOrigenAsync(empresaId, origenTipo, origenId, ct).ConfigureAwait(false);
        return activas
            .GroupBy(r => r.ProductoId)
            .ToDictionary(g => g.Key, g => ConsultarDisponibilidad.Round(g.Sum(x => x.Cantidad)));
    }

    public async Task LiberarPorOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(origenTipo))
        {
            return;
        }

        var activas = await _reservas.ListarActivasPorOrigenAsync(empresaId, origenTipo, origenId, ct).ConfigureAwait(false);
        if (activas.Count == 0)
        {
            return;
        }

        foreach (var reserva in activas)
        {
            reserva.Resolver(Dominio.EstadoReserva.Liberada, _reloj);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Disponible (físico − reservado activo) por almacén, de mayor a menor, descartando los no positivos.</summary>
    private async Task<IReadOnlyList<(Guid AlmacenId, decimal Disponible)>> CalcularDisponiblePorAlmacenAsync(
        Guid empresaId, Guid productoId, CancellationToken ct)
    {
        var existencias = await _existencias.ListarPorProductoAsync(empresaId, productoId, ct).ConfigureAwait(false);
        var reservado = await _reservas.ReservadoActivoPorAlmacenAsync(empresaId, productoId, ct).ConfigureAwait(false);

        var fisicoPorAlmacen = existencias
            .GroupBy(e => e.AlmacenId)
            .ToDictionary(g => g.Key, g => g.Sum(x => x.Cantidad));

        return fisicoPorAlmacen.Keys.Union(reservado.Keys)
            .Select(almacenId =>
            {
                var fisico = fisicoPorAlmacen.GetValueOrDefault(almacenId, 0m);
                var res = reservado.GetValueOrDefault(almacenId, 0m);
                return (AlmacenId: almacenId, Disponible: ConsultarDisponibilidad.Round(fisico - res));
            })
            .Where(x => x.Disponible > 0m)
            .OrderByDescending(x => x.Disponible)
            .ToList();
    }
}
