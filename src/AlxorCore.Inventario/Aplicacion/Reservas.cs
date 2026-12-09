using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

// ---------------------------------------------------------------------------- DTOs y comandos
public sealed record ReservaStockDto(
    Guid Id, Guid ProductoId, Guid AlmacenId, string AlmacenNombre, Guid? UbicacionId, string? Lote,
    decimal Cantidad, string OrigenTipo, Guid? OrigenId, string? Referencia, string Estado, DateTimeOffset CreadoEn);

/// <summary>Disponibilidad de un artículo en un almacén: físico, reservado y disponible.</summary>
public sealed record DisponibilidadAlmacenDto(Guid AlmacenId, string AlmacenNombre, decimal Fisico, decimal Reservado, decimal Disponible);

/// <summary>Disponibilidad de un artículo (total y por almacén).</summary>
public sealed record DisponibilidadDto(
    Guid ProductoId, decimal FisicoTotal, decimal ReservadoTotal, decimal DisponibleTotal,
    IReadOnlyList<DisponibilidadAlmacenDto> PorAlmacen);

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
/// <summary>Calcula la disponibilidad (físico − reservado activo) de un artículo, total y por almacén.</summary>
public sealed class ConsultarDisponibilidad
{
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioReservas _reservas;

    public ConsultarDisponibilidad(IRepositorioExistencias existencias, IRepositorioReservas reservas)
    {
        _existencias = existencias;
        _reservas = reservas;
    }

    public async Task<DisponibilidadDto> EjecutarAsync(Guid empresaId, Guid productoId, CancellationToken ct = default)
    {
        var existencias = await _existencias.ListarPorProductoAsync(empresaId, productoId, ct).ConfigureAwait(false);
        var reservado = await _reservas.ReservadoActivoPorAlmacenAsync(empresaId, productoId, ct).ConfigureAwait(false);

        var fisicoPorAlmacen = existencias
            .GroupBy(e => (e.AlmacenId, e.AlmacenNombre))
            .ToDictionary(g => g.Key.AlmacenId, g => (g.Key.AlmacenNombre, Fisico: Round(g.Sum(x => x.Cantidad))));

        var almacenes = fisicoPorAlmacen.Keys.Union(reservado.Keys).ToList();
        var porAlmacen = new List<DisponibilidadAlmacenDto>();
        foreach (var almacenId in almacenes)
        {
            var nombre = fisicoPorAlmacen.TryGetValue(almacenId, out var f) ? f.AlmacenNombre : "—";
            var fisico = fisicoPorAlmacen.TryGetValue(almacenId, out var fv) ? fv.Fisico : 0m;
            var res = reservado.GetValueOrDefault(almacenId, 0m);
            porAlmacen.Add(new DisponibilidadAlmacenDto(almacenId, nombre, fisico, Round(res), Round(Math.Max(0m, fisico - res))));
        }

        porAlmacen = porAlmacen.OrderByDescending(a => a.Disponible).ToList();
        return new DisponibilidadDto(
            productoId,
            Round(porAlmacen.Sum(a => a.Fisico)), Round(porAlmacen.Sum(a => a.Reservado)), Round(porAlmacen.Sum(a => a.Disponible)),
            porAlmacen);
    }

    internal static decimal Round(decimal v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);
}

// ---------------------------------------------------------------------------- Reservar / liberar / servir
public sealed class GestionReservas
{
    private readonly IRepositorioReservas _reservas;
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public GestionReservas(IRepositorioReservas reservas, IRepositorioExistencias existencias,
        IRepositorioMovimientos movimientos, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _reservas = reservas;
        _existencias = existencias;
        _movimientos = movimientos;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>Reserva stock de un artículo en un almacén si hay disponible suficiente.</summary>
    public async Task<Resultado<ReservaStockDto>> ReservarAsync(Guid empresaId, ReservarComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        if (comando.Cantidad <= 0m)
        {
            return Resultado.Fallo<ReservaStockDto>(Error.Validacion("reserva.cantidad_invalida", "La cantidad a reservar debe ser mayor que cero."));
        }

        var existencias = await _existencias.ListarPorProductoAsync(empresaId, comando.ProductoId, ct).ConfigureAwait(false);
        var fisico = ConsultarDisponibilidad.Round(existencias.Where(e => e.AlmacenId == comando.AlmacenId).Sum(e => e.Cantidad));
        var reservadoPorAlmacen = await _reservas.ReservadoActivoPorAlmacenAsync(empresaId, comando.ProductoId, ct).ConfigureAwait(false);
        var reservado = reservadoPorAlmacen.GetValueOrDefault(comando.AlmacenId, 0m);
        var disponible = ConsultarDisponibilidad.Round(fisico - reservado);

        if (comando.Cantidad > disponible)
        {
            return Resultado.Fallo<ReservaStockDto>(Error.Validacion("reserva.sin_disponible", $"No hay disponible suficiente en el almacén (disponible {disponible})."));
        }

        var reserva = ReservaStock.Crear(empresaId, comando.ProductoId, comando.AlmacenId, comando.UbicacionId, comando.Lote,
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

    /// <summary>Sirve una reserva: marca la reserva como servida y genera la salida de stock (picking).</summary>
    public async Task<Resultado> ServirAsync(Guid empresaId, Guid reservaId, CancellationToken ct = default)
    {
        var reserva = await _reservas.ObtenerAsync(empresaId, reservaId, ct).ConfigureAwait(false);
        if (reserva is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("reserva.no_encontrada", "La reserva no existe."));
        }

        var existencia = await _existencias.ObtenerAsync(empresaId, reserva.ProductoId, reserva.AlmacenId, reserva.UbicacionId, reserva.Lote, ct).ConfigureAwait(false);
        if (existencia is null)
        {
            return Resultado.Fallo(Error.Validacion("existencia.insuficiente", "No hay existencia de la que servir la reserva."));
        }

        var baja = existencia.Disminuir(reserva.Cantidad);
        if (baja.EsFallo)
        {
            return baja;
        }

        var servir = reserva.Resolver(EstadoReserva.Servida, _reloj);
        if (servir.EsFallo)
        {
            return servir;
        }

        _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, reserva.ProductoId, reserva.AlmacenId, reserva.UbicacionId,
            TipoMovimientoInventario.Salida, -reserva.Cantidad, DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime),
            "Servir reserva", reserva.Referencia, _reloj, reserva.Lote));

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
