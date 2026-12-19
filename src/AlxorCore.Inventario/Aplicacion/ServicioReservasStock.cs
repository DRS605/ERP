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
    private readonly SalidasStock _salidas;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public ServicioReservasStock(IRepositorioReservas reservas, IRepositorioExistencias existencias,
        SalidasStock salidas, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _reservas = reservas;
        _existencias = existencias;
        _salidas = salidas;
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
        IReadOnlyList<LineaAReservar> lineas, Guid? almacenId = null, string? referencia = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (string.IsNullOrWhiteSpace(origenTipo) || lineas.Count == 0)
        {
            return;
        }

        var activas = await _reservas.ListarActivasPorOrigenAsync(empresaId, origenTipo, origenId, ct).ConfigureAwait(false);
        var afectado = false;

        var porProducto = lineas
            .Where(l => l.Cantidad > 0m)
            .GroupBy(l => l.ProductoId)
            .Select(g => (ProductoId: g.Key, Cantidad: ConsultarDisponibilidad.Round(g.Sum(x => x.Cantidad))));

        foreach (var (productoId, cantidadEntregada) in porProducto)
        {
            var pendiente = cantidadEntregada;

            // 1) Consume primero las reservas vivas del documento: la mercancía sale del almacén reservado
            //    (y de su ubicación o lote, si la reserva los fija), repartida por FEFO entre lo que haya.
            foreach (var reserva in activas.Where(r => r.ProductoId == productoId && r.Estado == EstadoReserva.Activa).OrderBy(r => r.CreadoEn))
            {
                if (pendiente <= 0m)
                {
                    break;
                }

                var t = Math.Min(pendiente, reserva.Cantidad);
                var salida = await _salidas.SacarAsync(empresaId, new OrdenSalida(productoId, t, TipoMovimientoInventario.Venta,
                    "Entrega (albarán)", referencia ?? reserva.Referencia, reserva.AlmacenId, reserva.UbicacionId, reserva.Lote,
                    SiFaltaStock.SacarLoQueHaya), ct).ConfigureAwait(false);
                var sinSacar = salida.EsCorrecto ? salida.Valor : t;
                if (sinSacar < t)
                {
                    afectado = true;
                }

                if (reserva.Consumir(t, _reloj).EsCorrecto)
                {
                    afectado = true;
                }

                // Lo que el almacén reservado ya no tenía sale en el paso 2.
                pendiente = ConsultarDisponibilidad.Round(pendiente - t + sinSacar);
            }

            // 2) Lo entregado de más (o lo que faltaba en el almacén reservado) sale del almacén del albarán
            //    o, si no lo indica, de cualquiera por FEFO. La entrega ya es un hecho: si no hay stock, la
            //    existencia general queda en negativo y el descuadre se ve, en vez de perderse.
            if (pendiente > 0m)
            {
                var salida = await _salidas.SacarAsync(empresaId, new OrdenSalida(productoId, pendiente, TipoMovimientoInventario.Venta,
                    "Entrega (albarán)", referencia, almacenId, SiFalta: SiFaltaStock.DejarEnNegativo), ct).ConfigureAwait(false);
                afectado |= salida.EsCorrecto;
            }
        }

        if (afectado)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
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
