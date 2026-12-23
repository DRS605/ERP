using AlxorCore.Nucleo.Comun;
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
    public const int LongitudMaximaObservaciones = 300;

    /// <summary>La que hace un pedido de venta al confirmarse o al entrar lo que le falta.</summary>
    public const string DePedidoVenta = "PedidoVenta";

    public const string AMano = "Manual";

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

    /// <summary>El último día que vale: desde el siguiente ya no aparta nada, aunque sigue en la lista hasta que se alarga o se libera. Null = no vence.</summary>
    public DateOnly? VenceEl { get; private set; }

    /// <summary>Para quién es, si se sabe.</summary>
    public Guid? ClienteId { get; private set; }

    public string? Observaciones { get; private set; }

    /// <summary>Quién la hizo; en la de un pedido, quien lo confirmó.</summary>
    public Guid? UsuarioId { get; private set; }

    /// <summary>Quién la sirvió o la liberó.</summary>
    public Guid? ResueltaPor { get; private set; }

    /// <summary>Lo que ya ha salido de ella; <see cref="Cantidad"/> es lo que queda.</summary>
    public decimal Servido { get; private set; }

    /// <summary>La última salida de almacén con la que se sirvió a mano.</summary>
    public Guid? DocumentoId { get; private set; }

    public bool EsDePedido => OrigenTipo == DePedidoVenta;

    /// <summary>¿Aparta mercancía ese día?</summary>
    public bool Viva(DateOnly dia) => Estado == EstadoReserva.Activa && (VenceEl is null || VenceEl >= dia);

    /// <summary>¿Es de un sitio o un lote concretos, y no de lo que haya en el almacén?</summary>
    public bool Concreta => UbicacionId is not null || Lote is not null;

    /// <summary>¿Lo de ese hueco vale para esta reserva?</summary>
    public bool EsDe(Guid almacenId, Guid? ubicacionId, string? lote) => AlmacenId == almacenId
        && (UbicacionId is null || UbicacionId == ubicacionId) && (Lote is null || string.Equals(Lote, lote, StringComparison.Ordinal));

    public static Resultado<ReservaStock> Crear(Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId, string? lote,
        decimal cantidad, string? origenTipo, Guid? origenId, string? referencia, IReloj reloj, DateOnly? venceEl = null, Guid? clienteId = null, string? observaciones = null, Guid? usuarioId = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        if (cantidad <= 0m)
        {
            return Resultado.Fallo<ReservaStock>(Error.Validacion("reserva.cantidad_invalida", "La cantidad a reservar debe ser mayor que cero."));
        }

        if (venceEl < reloj.Hoy)
        {
            return Resultado.Fallo<ReservaStock>(YaVencida);
        }

        var tipo = string.IsNullOrWhiteSpace(origenTipo) ? AMano : origenTipo.Trim();
        return Resultado.Ok(new ReservaStock(Guid.NewGuid(), empresaId, productoId, almacenId, ubicacionId,
            Texto(lote, int.MaxValue), Redondear(cantidad),
            tipo, origenId, Texto(referencia, LongitudMaximaReferencia), reloj.AhoraUtc)
        {
            VenceEl = venceEl,
            ClienteId = clienteId,
            Observaciones = Texto(observaciones, LongitudMaximaObservaciones),
            UsuarioId = usuarioId,
        });
    }

    /// <summary>
    /// Cambia de dónde es, cuánta y hasta cuándo. La de un pedido no puede pasar de lo que tenía: la cantidad la dice el pedido, y su referencia y su cliente también.
    /// </summary>
    public Resultado Cambiar(Guid almacenId, Guid? ubicacionId, string? lote, decimal cantidad, DateOnly? venceEl, string? referencia, Guid? clienteId, string? observaciones, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoReserva.Activa)
        {
            return Resultado.Fallo(NoActiva);
        }

        if (cantidad <= 0m)
        {
            return Resultado.Fallo(Error.Validacion("reserva.cantidad_invalida", "La cantidad a reservar debe ser mayor que cero."));
        }

        if (EsDePedido && Redondear(cantidad) > Cantidad)
        {
            return Resultado.Fallo(Error.Validacion("reserva.mas_que_el_pedido", $"Es de un pedido: no puede pasar de {Cantidad.EnEspanol()}, que es lo que tiene reservado."));
        }

        if (venceEl < reloj.Hoy && venceEl != VenceEl)
        {
            return Resultado.Fallo(YaVencida);
        }

        (AlmacenId, UbicacionId, Lote, Cantidad, VenceEl) = (almacenId, ubicacionId, Texto(lote, int.MaxValue), Redondear(cantidad), venceEl);
        Observaciones = Texto(observaciones, LongitudMaximaObservaciones);
        if (!EsDePedido)
        {
            Referencia = Texto(referencia, LongitudMaximaReferencia);
            ClienteId = clienteId;
        }

        return Resultado.Ok();
    }

    /// <summary>Aparta en otra reserva igual parte de lo que queda de esta, para poder dársela de otro lote o de otro sitio.</summary>
    public ReservaStock Separar(decimal cantidad, Guid? usuarioId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var otra = new ReservaStock(Guid.NewGuid(), EmpresaId, ProductoId, AlmacenId, UbicacionId, Lote, Redondear(cantidad), OrigenTipo, OrigenId, Referencia, reloj.AhoraUtc)
        {
            VenceEl = VenceEl,
            ClienteId = ClienteId,
            Observaciones = Observaciones,
            UsuarioId = usuarioId,
        };
        Cantidad = Redondear(Cantidad - cantidad);
        return otra;
    }

    /// <summary>Apunta con qué documento ha salido.</summary>
    public void ServidaCon(Guid documentoId) => DocumentoId = documentoId;

    private static readonly Error NoActiva = Error.Conflicto("reserva.no_activa", "La reserva ya no está activa.");

    private static readonly Error YaVencida = Error.Validacion("reserva.vencida", "La reserva no puede vencer antes de hoy.");

    private static decimal Redondear(decimal v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);

    private static string? Texto(string? t, int maximo) => string.IsNullOrWhiteSpace(t) ? null : t.Trim() is { } limpio && limpio.Length > maximo ? limpio[..maximo] : t.Trim();

    /// <summary>Marca la reserva como resuelta (liberada o servida). Falla si ya no está activa.</summary>
    public Resultado Resolver(EstadoReserva estado, IReloj reloj, Guid? usuarioId = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoReserva.Activa)
        {
            return Resultado.Fallo(NoActiva);
        }

        Estado = estado;
        ResueltaPor = usuarioId;
        ResueltoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>
    /// Consume (sirve) parte o toda la reserva al entregar la mercancía: reduce la cantidad viva.
    /// Si se agota, la reserva queda <see cref="EstadoReserva.Servida"/>. Permite entregas parciales.
    /// </summary>
    public Resultado Consumir(decimal cantidad, IReloj reloj, Guid? usuarioId = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoReserva.Activa)
        {
            return Resultado.Fallo(NoActiva);
        }

        if (cantidad <= 0m)
        {
            return Resultado.Fallo(Error.Validacion("reserva.consumo_invalido", "La cantidad a servir debe ser mayor que cero."));
        }

        var c = Redondear(cantidad);
        if (c > Cantidad)
        {
            return Resultado.Fallo(Error.Validacion("reserva.consumo_excesivo", "No puedes servir más de lo reservado."));
        }

        Cantidad = Redondear(Cantidad - c);
        Servido = Redondear(Servido + c);
        if (Cantidad <= 0m)
        {
            ResueltaPor = usuarioId;
            Estado = EstadoReserva.Servida;
            ResueltoEn = reloj.AhoraUtc;
        }

        return Resultado.Ok();
    }
}
