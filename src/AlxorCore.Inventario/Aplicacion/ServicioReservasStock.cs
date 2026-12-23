using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>
/// Implementación del puerto <see cref="IReservasStock"/>: reserva stock desde otros módulos (p. ej. al confirmar
/// un pedido de venta) repartiendo entre almacenes según el disponible (lo que se puede servir − lo reservado). Es best-effort:
/// reserva lo que haya disponible y agrupa las reservas bajo el documento de origen para poder liberarlas luego.
/// Guarda en su propia unidad de trabajo (consistencia eventual entre módulos).
/// </summary>
public sealed class ServicioReservasStock : IReservasStock
{
    private readonly IRepositorioReservas _reservas;
    private readonly StockPorLotes _stock;
    private readonly SalidasStock _salidas;
    private readonly IUnidadDeTrabajoInventario _unidad;
    /// <summary>Lo que dice un movimiento de lo que sale con un albarán.</summary>
    public const string PorAlbaran = "Entrega (albarán)";

    private readonly IContextoEmpresa _contexto;
    private readonly IReloj _reloj;

    public ServicioReservasStock(IRepositorioReservas reservas, StockPorLotes stock,
        SalidasStock salidas, IUnidadDeTrabajoInventario unidad, IContextoEmpresa contexto, IReloj reloj)
    {
        _contexto = contexto;
        _reservas = reservas;
        _stock = stock;
        _salidas = salidas;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<decimal> ReservarParaOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, string? referencia,
        IReadOnlyList<LineaAReservar> lineas, Guid? clienteId = null, Guid? almacenId = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (string.IsNullOrWhiteSpace(origenTipo) || lineas.Count == 0)
        {
            return 0m;
        }

        // Las que se le habían vencido ya no apartan nada: las sustituyen las nuevas.
        var reservado = 0m;
        foreach (var vencida in (await _reservas.ListarActivasPorOrigenAsync(empresaId, origenTipo, origenId, ct).ConfigureAwait(false)).Where(r => !r.Viva(_reloj.Hoy)))
        {
            vencida.Resolver(EstadoReserva.Liberada, _reloj, _contexto.UsuarioId);
        }

        // Agrupa por artículo (un pedido puede repetir producto en varias líneas).
        var porProducto = lineas
            .Where(l => l.Cantidad > 0m)
            .GroupBy(l => l.ProductoId)
            .Select(g => (ProductoId: g.Key, Cantidad: g.Sum(x => x.Cantidad)))
            .OrderBy(x => x.ProductoId);

        foreach (var (productoId, cantidadTotal) in porProducto)
        {
            await _reservas.BloquearAsync(empresaId, productoId, ct).ConfigureAwait(false);
            var disponiblePorAlmacen = await CalcularDisponiblePorAlmacenAsync(empresaId, productoId, ct).ConfigureAwait(false);

            var pendiente = ConsultarDisponibilidad.Round(cantidadTotal);
            foreach (var (sitio, disponible) in disponiblePorAlmacen.Where(d => almacenId is null || d.AlmacenId == almacenId))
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
                var reserva = ReservaStock.Crear(empresaId, productoId, sitio, null, null,
                    aReservar, origenTipo, origenId, referencia, _reloj, clienteId: clienteId, usuarioId: _contexto.UsuarioId);
                if (reserva.EsFallo)
                {
                    continue;
                }

                _reservas.Agregar(reserva.Valor);
                pendiente = ConsultarDisponibilidad.Round(pendiente - aReservar);
                reservado += aReservar;
            }
            // Si no hay disponible suficiente, se reserva lo que haya (best-effort); el resto queda sin reservar.
        }

        // Aunque no se haya reservado nada: así se suelta el turno de los artículos que se han mirado.
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return reservado;
    }

    public async Task ServirDeOrigenAsync(Guid empresaId, string origenTipo, Guid origenId,
        IReadOnlyList<LineaAReservar> lineas, Guid? almacenId = null, string? referencia = null, DateOnly? fecha = null,
        DocumentoOrigen? documento = null, string? motivo = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (string.IsNullOrWhiteSpace(origenTipo) || lineas.Count == 0)
        {
            return;
        }

        var activas = await _reservas.ListarActivasPorOrigenAsync(empresaId, origenTipo, origenId, ct).ConfigureAwait(false);
        var afectado = false;

        // Lo que lleva un lote elegido, antes: lo demás se reparte después sobre lo que quede.
        var porProducto = lineas
            .Where(l => l.Cantidad > 0m)
            .GroupBy(l => (l.ProductoId, l.Lote))
            .OrderBy(g => g.Key.Lote is null ? 1 : 0)
            .Select(g => (g.Key.ProductoId, g.Key.Lote, Cantidad: ConsultarDisponibilidad.Round(g.Sum(x => x.Cantidad))));

        foreach (var (productoId, lote, cantidadEntregada) in porProducto)
        {
            var pendiente = cantidadEntregada;

            // 1) Consume primero las reservas vivas del documento: la mercancía sale del almacén reservado
            //    (y de su ubicación o lote, si la reserva los fija), repartida entre lo que haya.
            //    Primero las que dicen de qué lote o de qué sitio: por algo se le dio ese.
            //    Si se ha elegido un lote, antes la que era de ese.
            foreach (var reserva in activas.Where(r => r.ProductoId == productoId && r.Estado == EstadoReserva.Activa)
                .OrderBy(r => lote is not null && string.Equals(r.Lote, lote, StringComparison.Ordinal) ? 0 : 1).ThenBy(r => r.Concreta ? 0 : 1).ThenBy(r => r.CreadoEn))
            {
                if (pendiente <= 0m)
                {
                    break;
                }

                var t = Math.Min(pendiente, reserva.Cantidad);
                var sinSacar = t;
                if ((almacenId is null || almacenId == reserva.AlmacenId) && (lote is null || reserva.Lote is null || string.Equals(reserva.Lote, lote, StringComparison.Ordinal)))
                {
                    var salida = await _salidas.SacarAsync(empresaId, new OrdenSalida(productoId, t, TipoMovimientoInventario.Venta,
                        motivo ?? PorAlbaran, referencia ?? reserva.Referencia, reserva.AlmacenId, reserva.UbicacionId, lote ?? reserva.Lote,
                        SiFaltaStock.SacarLoQueHaya, Fecha: _reloj.NoFutura(fecha), Documento: documento), ct).ConfigureAwait(false);
                    sinSacar = salida.EsCorrecto ? salida.Valor : t;
                }

                if (sinSacar < t)
                {
                    afectado = true;
                }

                if (reserva.Consumir(t, _reloj, _contexto.UsuarioId).EsCorrecto)
                {
                    afectado = true;
                }

                // Lo que el almacén reservado ya no tenía, o lo que el documento saca de otro almacén o de otro lote, sale en el paso 2.
                pendiente = ConsultarDisponibilidad.Round(pendiente - t + sinSacar);
            }

            // 2) Lo entregado de más (o lo que faltaba en el almacén reservado) sale del almacén del albarán
            //    o, si no lo indica, de cualquiera. La entrega ya es un hecho: si no hay stock, la
            //    existencia general queda en negativo y el descuadre se ve, en vez de perderse.
            if (pendiente > 0m)
            {
                var salida = await _salidas.SacarAsync(empresaId, new OrdenSalida(productoId, pendiente, TipoMovimientoInventario.Venta,
                    motivo ?? PorAlbaran, referencia, almacenId, Lote: lote, SiFalta: SiFaltaStock.DejarEnNegativo, Fecha: _reloj.NoFutura(fecha), Documento: documento), ct).ConfigureAwait(false);
                afectado |= salida.EsCorrecto;
            }
        }

        if (afectado)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
    }

    public async Task<IReadOnlyList<Guid>> AlmacenesReservadosAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default) =>
        (await _reservas.ListarActivasPorOrigenAsync(empresaId, origenTipo, origenId, ct).ConfigureAwait(false)).Select(r => r.AlmacenId).Distinct().ToList();

    public async Task<IReadOnlyDictionary<Guid, decimal>> ReservadoActivoPorOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default)
    {
        var activas = await _reservas.ListarActivasPorOrigenAsync(empresaId, origenTipo, origenId, ct).ConfigureAwait(false);
        return activas.Where(r => r.Viva(_reloj.Hoy))
            .GroupBy(r => r.ProductoId)
            .ToDictionary(g => g.Key, g => ConsultarDisponibilidad.Round(g.Sum(x => x.Cantidad)));
    }

    public async Task AjustarOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, string? referencia, IReadOnlyList<LineaAReservar> pendiente,
        Guid? clienteId = null, Guid? almacenId = null, bool otroAlmacen = false, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pendiente);
        if (string.IsNullOrWhiteSpace(origenTipo) || pendiente.Count == 0)
        {
            return;
        }

        var activas = await _reservas.ListarActivasPorOrigenAsync(empresaId, origenTipo, origenId, ct).ConfigureAwait(false);
        var faltan = new List<LineaAReservar>();
        foreach (var suyo in pendiente.GroupBy(p => p.ProductoId))
        {
            var falta = ConsultarDisponibilidad.Round(suyo.Sum(p => Math.Max(0m, p.Cantidad)));
            foreach (var reserva in activas.Where(r => r.ProductoId == suyo.Key && r.Viva(_reloj.Hoy)).OrderBy(r => r.Concreta ? 0 : 1).ThenBy(r => r.CreadoEn))
            {
                if (falta <= 0m || (otroAlmacen && almacenId is { } sitio && reserva.AlmacenId != sitio))
                {
                    reserva.Resolver(EstadoReserva.Liberada, _reloj, _contexto.UsuarioId);
                    continue;
                }

                if (reserva.Cantidad > falta)
                {
                    reserva.Cambiar(reserva.AlmacenId, reserva.UbicacionId, reserva.Lote, falta, reserva.VenceEl, reserva.Referencia, reserva.ClienteId, reserva.Observaciones, _reloj);
                }

                falta = ConsultarDisponibilidad.Round(falta - reserva.Cantidad);
            }

            if (falta > 0m)
            {
                faltan.Add(new LineaAReservar(suyo.Key, falta));
            }
        }

        // Primero se suelta lo que sobra: lo de otro almacén no cuenta como disponible hasta que se guarda.
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (faltan.Count > 0)
        {
            await ReservarParaOrigenAsync(empresaId, origenTipo, origenId, referencia, faltan, clienteId, almacenId, ct).ConfigureAwait(false);
        }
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
            reserva.Resolver(EstadoReserva.Liberada, _reloj, _contexto.UsuarioId);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Disponible (físico que se puede servir − reservado activo) por almacén, de mayor a menor, descartando los no positivos.</summary>
    private async Task<IReadOnlyList<(Guid AlmacenId, decimal Disponible)>> CalcularDisponiblePorAlmacenAsync(
        Guid empresaId, Guid productoId, CancellationToken ct)
    {
        var stock = await _stock.ObtenerAsync(empresaId, productoId, ct).ConfigureAwait(false);
        return stock.Almacenes.Keys
            .Select(almacenId => (AlmacenId: almacenId, Disponible: stock.DisponibleEn(almacenId)))
            .Where(x => x.Disponible > 0m)
            .OrderByDescending(x => x.Disponible)
            .ToList();
    }
}
