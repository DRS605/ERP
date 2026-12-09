using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Dominio;

/// <summary>Estado de una reserva de stock.</summary>
public enum EstadoReserva
{
    /// <summary>Reserva viva: resta del disponible.</summary>
    Activa = 1,

    /// <summary>Liberada (cancelada): el stock vuelve a estar disponible.</summary>
    Liberada = 2,

    /// <summary>Servida: la mercancía salió (la reserva se consumió con la salida).</summary>
    Servida = 3,
}

/// <summary>
/// Reserva de stock de un artículo en un almacén, normalmente por un pedido de venta. Mientras está
/// <see cref="EstadoReserva.Activa"/>, resta del disponible de la existencia para que no se venda ni
/// consuma dos veces lo mismo. Se libera (vuelve disponible) o se sirve (sale la mercancía).
/// </summary>
public sealed class ReservaStock : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaReferencia = 120;

    private ReservaStock(Guid id) : base(id, Guid.Empty)
    {
        OrigenTipo = null!;
    }

    private ReservaStock(Guid id, Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId, string? lote,
        decimal cantidad, string origenTipo, Guid? origenId, string? referencia, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        ProductoId = productoId;
        AlmacenId = almacenId;
        UbicacionId = ubicacionId;
        Lote = lote;
        Cantidad = cantidad;
        OrigenTipo = origenTipo;
        OrigenId = origenId;
        Referencia = referencia;
        Estado = EstadoReserva.Activa;
        CreadoEn = ahora;
    }

    public Guid ProductoId { get; private set; }

    public Guid AlmacenId { get; private set; }

    public Guid? UbicacionId { get; private set; }

    public string? Lote { get; private set; }

    public decimal Cantidad { get; private set; }

    /// <summary>De dónde viene la reserva (p. ej. «PedidoVenta», «Manual»).</summary>
    public string OrigenTipo { get; private set; }

    /// <summary>Id del documento de origen (p. ej. el pedido), si lo hay.</summary>
    public Guid? OrigenId { get; private set; }

    public string? Referencia { get; private set; }

    public EstadoReserva Estado { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset? ResueltoEn { get; private set; }

    public static Resultado<ReservaStock> Crear(Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId, string? lote,
        decimal cantidad, string? origenTipo, Guid? origenId, string? referencia, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        if (cantidad <= 0m)
        {
            return Resultado.Fallo<ReservaStock>(Error.Validacion("reserva.cantidad_invalida", "La cantidad a reservar debe ser mayor que cero."));
        }

        var tipo = string.IsNullOrWhiteSpace(origenTipo) ? "Manual" : origenTipo.Trim();
        var refe = string.IsNullOrWhiteSpace(referencia) ? null : referencia.Trim();
        if (refe is { Length: > LongitudMaximaReferencia })
        {
            refe = refe[..LongitudMaximaReferencia];
        }

        return Resultado.Ok(new ReservaStock(Guid.NewGuid(), empresaId, productoId, almacenId, ubicacionId,
            string.IsNullOrWhiteSpace(lote) ? null : lote.Trim(), Math.Round(cantidad, 3, MidpointRounding.AwayFromZero),
            tipo, origenId, refe, reloj.AhoraUtc));
    }

    /// <summary>Marca la reserva como resuelta (liberada o servida). Falla si ya no está activa.</summary>
    public Resultado Resolver(EstadoReserva estado, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoReserva.Activa)
        {
            return Resultado.Fallo(Error.Conflicto("reserva.no_activa", "La reserva ya no está activa."));
        }

        Estado = estado;
        ResueltoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>
    /// Consume (sirve) parte o toda la reserva al entregar la mercancía: reduce la cantidad viva.
    /// Si se agota, la reserva queda <see cref="EstadoReserva.Servida"/>. Permite entregas parciales.
    /// </summary>
    public Resultado Consumir(decimal cantidad, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoReserva.Activa)
        {
            return Resultado.Fallo(Error.Conflicto("reserva.no_activa", "La reserva ya no está activa."));
        }

        if (cantidad <= 0m)
        {
            return Resultado.Fallo(Error.Validacion("reserva.consumo_invalido", "La cantidad a servir debe ser mayor que cero."));
        }

        var c = Math.Round(cantidad, 3, MidpointRounding.AwayFromZero);
        if (c > Cantidad)
        {
            return Resultado.Fallo(Error.Validacion("reserva.consumo_excesivo", "No puedes servir más de lo reservado."));
        }

        Cantidad = Math.Round(Cantidad - c, 3, MidpointRounding.AwayFromZero);
        if (Cantidad <= 0m)
        {
            Estado = EstadoReserva.Servida;
            ResueltoEn = reloj.AhoraUtc;
        }

        return Resultado.Ok();
    }
}
