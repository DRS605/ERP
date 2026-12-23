using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

// ---------------------------------------------------------------------------- DTOs y comandos
public sealed record ReservaStockDto(
    Guid Id, Guid ProductoId, Guid AlmacenId, string AlmacenNombre, Guid? UbicacionId, string? Lote,
    decimal Cantidad, string OrigenTipo, Guid? OrigenId, string? Referencia, string Estado, DateTimeOffset CreadoEn);

/// <summary>Disponibilidad de un artículo en un almacén: físico, reservado y disponible.</summary>
/// <param name="NoServible">Parte del físico que no está disponible: en lotes caducados o a los que les queda menos vida de la que hay que servir, en sitios bloqueados o en un almacén que no sirve ventas.</param>
/// <param name="Huecos">Dónde está el físico, en el orden en que sale; lo que no se sirve, al final.</param>
public sealed record DisponibilidadAlmacenDto(Guid AlmacenId, string AlmacenNombre, decimal Fisico, decimal Reservado, decimal Disponible, decimal NoServible = 0m,
    IReadOnlyList<HuecoDto>? Huecos = null);

/// <summary>Lo que hay de un artículo en una ubicación y un lote.</summary>
/// <param name="Entrada">Cuándo entró el lote por primera vez.</param>
/// <param name="Estado">«Servible», «PocaVida», «Caducado», «Retenido» o «FueraDeVentas».</param>
/// <param name="Retenido">Si está retenido, por qué.</param>
public sealed record HuecoDto(Guid? UbicacionId, string? Ubicacion, string? Lote, DateOnly? Caducidad, DateOnly? Entrada, decimal Cantidad, string Estado, string? Retenido = null, Guid? LoteId = null);

/// <summary>Disponibilidad de un artículo (total y por almacén).</summary>
public sealed record DisponibilidadDto(
    Guid ProductoId, decimal FisicoTotal, decimal ReservadoTotal, decimal DisponibleTotal,
    IReadOnlyList<DisponibilidadAlmacenDto> PorAlmacen, decimal NoServibleTotal = 0m);

public sealed record ReservarComando(
    Guid ProductoId, Guid AlmacenId, decimal Cantidad,
    Guid? UbicacionId = null, string? Lote = null, string? OrigenTipo = null, Guid? OrigenId = null, string? Referencia = null);

// ---------------------------------------------------------------------------- Puerto
public interface IRepositorioReservas
{
    void Agregar(ReservaStock reserva);

    Task<ReservaStock?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>Reservado activo por almacén para un artículo (suma con <c>GROUP BY</c>).</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> ReservadoActivoPorAlmacenAsync(Guid empresaId, Guid productoId, CancellationToken ct = default);

    /// <summary>Reservas activas de un documento de origen (rastreadas, para poder resolverlas).</summary>
    Task<IReadOnlyList<ReservaStock>> ListarActivasPorOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default);

    Task<IReadOnlyList<ReservaStockDto>> ListarAsync(Guid empresaId, string? estado, Guid? productoId, CancellationToken ct = default);
}

// ---------------------------------------------------------------------------- Disponibilidad
/// <summary>Calcula la disponibilidad (físico que se puede servir − reservado activo) de un artículo, total y por almacén.</summary>
public sealed class ConsultarDisponibilidad
{
    private readonly StockPorLotes _stock;
    private readonly IRepositorioReservas _reservas;

    public ConsultarDisponibilidad(StockPorLotes stock, IRepositorioReservas reservas)
    {
        _stock = stock;
        _reservas = reservas;
    }

    public async Task<DisponibilidadDto> EjecutarAsync(Guid empresaId, Guid productoId, CancellationToken ct = default)
    {
        var stock = await _stock.ObtenerAsync(empresaId, productoId, ct).ConfigureAwait(false);
        var reservado = await _reservas.ReservadoActivoPorAlmacenAsync(empresaId, productoId, ct).ConfigureAwait(false);
        var porAlmacen = stock.Almacenes.Keys.Union(reservado.Keys)
            .Select(almacenId =>
            {
                var fisico = stock.FisicoEn(almacenId);
                var noServible = stock.NoServibleEn(almacenId);
                var res = reservado.GetValueOrDefault(almacenId, 0m);
                return new DisponibilidadAlmacenDto(almacenId, stock.Almacenes.GetValueOrDefault(almacenId, "—"), fisico, Round(res),
                    Round(Math.Max(0m, fisico - noServible - res)), noServible, Huecos(stock, almacenId));
            })
            .OrderByDescending(a => a.Disponible)
            .ToList();
        return new DisponibilidadDto(
            productoId,
            Round(porAlmacen.Sum(a => a.Fisico)), Round(porAlmacen.Sum(a => a.Reservado)), Round(porAlmacen.Sum(a => a.Disponible)),
            porAlmacen, Round(porAlmacen.Sum(a => a.NoServible)));
    }

    private static List<HuecoDto> Huecos(StockArticulo stock, Guid almacenId) =>
        ReglaReparto.Ordenar(stock.Huecos.Where(h => h.AlmacenId == almacenId && h.Cantidad != 0m), stock.ParaServir.SalePrimero)
            .Select(h => new HuecoDto(h.UbicacionId, h.UbicacionCodigo, h.Lote, h.Caducidad, h.Entrada, h.Cantidad,
                stock.ParaServir.PorQueNo(h)?.ToString() ?? "Servible", h.Retenido, h.LoteId))
            .OrderBy(h => h.Estado == "Servible" ? 0 : 1)
            .ToList();

    internal static decimal Round(decimal v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);
}

// ---------------------------------------------------------------------------- Reservar / liberar / servir
public sealed class GestionReservas
{
    private readonly IRepositorioReservas _reservas;
    private readonly StockPorLotes _stock;
    private readonly SalidasStock _salidas;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public GestionReservas(IRepositorioReservas reservas, StockPorLotes stock,
        SalidasStock salidas, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _reservas = reservas;
        _stock = stock;
        _salidas = salidas;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>
    /// Reserva stock de un artículo en un almacén si hay disponible suficiente. Lo que no se sirve a un cliente (caducado o con
    /// poca vida) no cuenta, salvo que se reserve ese lote expresamente; lo que está en un sitio bloqueado, nunca.
    /// </summary>
    public async Task<Resultado<ReservaStockDto>> ReservarAsync(Guid empresaId, ReservarComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        if (comando.Cantidad <= 0m)
        {
            return Resultado.Fallo<ReservaStockDto>(Error.Validacion("reserva.cantidad_invalida", "La cantidad a reservar debe ser mayor que cero."));
        }

        var lote = string.IsNullOrWhiteSpace(comando.Lote) ? null : comando.Lote.Trim();
        var stock = await _stock.ObtenerAsync(empresaId, comando.ProductoId, ct).ConfigureAwait(false);
        var fuera = stock.FueraEn(comando.AlmacenId, lote);
        var noServible = fuera.Total;
        var fisico = ConsultarDisponibilidad.Round(stock.FisicoEn(comando.AlmacenId) - noServible);
        var reservadoPorAlmacen = await _reservas.ReservadoActivoPorAlmacenAsync(empresaId, comando.ProductoId, ct).ConfigureAwait(false);
        var reservado = reservadoPorAlmacen.GetValueOrDefault(comando.AlmacenId, 0m);
        var disponible = ConsultarDisponibilidad.Round(fisico - reservado);

        if (comando.Cantidad > disponible)
        {
            return Resultado.Fallo<ReservaStockDto>(Error.Validacion("reserva.sin_disponible", $"No hay disponible suficiente en el almacén (disponible {disponible.EnEspanol()}{fuera.Nota})."));
        }

        var delLote = lote is null ? comando.Cantidad
            : stock.Huecos.Where(h => h.AlmacenId == comando.AlmacenId && string.Equals(h.Lote, lote, StringComparison.Ordinal)).Sum(h => h.Cantidad);
        if (comando.Cantidad > delLote)
        {
            return Resultado.Fallo<ReservaStockDto>(Error.Validacion("reserva.sin_disponible", $"Del lote «{lote}» solo hay {delLote.EnEspanol()} en el almacén."));
        }

        var reserva = ReservaStock.Crear(empresaId, comando.ProductoId, comando.AlmacenId, comando.UbicacionId, lote,
            comando.Cantidad, comando.OrigenTipo, comando.OrigenId, comando.Referencia, _reloj);
        if (reserva.EsFallo)
        {
            return Resultado.Fallo<ReservaStockDto>(reserva.Error);
        }

        _reservas.Agregar(reserva.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(Mapear(reserva.Valor, string.Empty));
    }

    /// <summary>Libera una reserva (cancelada): su stock vuelve a estar disponible.</summary>
    public async Task<Resultado> LiberarAsync(Guid empresaId, Guid reservaId, CancellationToken ct = default)
    {
        var reserva = await _reservas.ObtenerAsync(empresaId, reservaId, ct).ConfigureAwait(false);
        if (reserva is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("reserva.no_encontrada", "La reserva no existe."));
        }

        var r = reserva.Resolver(EstadoReserva.Liberada, _reloj);
        if (r.EsFallo)
        {
            return r;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>
    /// Sirve una reserva: genera la salida de stock (picking) y la marca como servida. Sale del almacén
    /// reservado (y de su ubicación o lote, si la reserva los fija) según las reglas del artículo; si no hay bastante
    /// no se toca nada.
    /// </summary>
    public async Task<Resultado> ServirAsync(Guid empresaId, Guid reservaId, CancellationToken ct = default)
    {
        var reserva = await _reservas.ObtenerAsync(empresaId, reservaId, ct).ConfigureAwait(false);
        if (reserva is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("reserva.no_encontrada", "La reserva no existe."));
        }

        if (reserva.Estado != EstadoReserva.Activa)
        {
            return Resultado.Fallo(Error.Conflicto("reserva.no_activa", "La reserva ya no está activa."));
        }

        var salida = await _salidas.SacarAsync(empresaId, new OrdenSalida(reserva.ProductoId, reserva.Cantidad,
            TipoMovimientoInventario.Salida, "Servir reserva", reserva.Referencia, reserva.AlmacenId, reserva.UbicacionId, reserva.Lote,
            Lotes: QueLotes.ParaServir), ct).ConfigureAwait(false);
        if (salida.EsFallo)
        {
            return Resultado.Fallo(salida.Error);
        }

        var servir = reserva.Resolver(EstadoReserva.Servida, _reloj);
        if (servir.EsFallo)
        {
            return servir;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    private static ReservaStockDto Mapear(ReservaStock r, string almacenNombre) => new(
        r.Id, r.ProductoId, r.AlmacenId, almacenNombre, r.UbicacionId, r.Lote, r.Cantidad,
        r.OrigenTipo, r.OrigenId, r.Referencia, r.Estado.ToString(), r.CreadoEn);
}

/// <summary>Lista las reservas de stock (con filtro opcional por estado y artículo).</summary>
public sealed class ListarReservas
{
    private readonly IRepositorioReservas _reservas;

    public ListarReservas(IRepositorioReservas reservas) => _reservas = reservas;

    public Task<IReadOnlyList<ReservaStockDto>> EjecutarAsync(Guid empresaId, string? estado, Guid? productoId, CancellationToken ct = default) =>
        _reservas.ListarAsync(empresaId, estado, productoId, ct);
}
