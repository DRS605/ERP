namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto para asignar stock recién entrado (p. ej. al recibir un encargo de compra) a los pedidos de
/// venta que lo esperan: reserva el nuevo disponible a la demanda de venta aún sin cubrir, dando prioridad
/// a los pedidos más antiguos. Lo implementa el módulo de Facturación, que conoce los pedidos de venta.
/// </summary>
public interface IAsignacionVentas
{
    /// <summary>
    /// Reserva (best-effort) el stock disponible de los artículos indicados a los pedidos de venta vivos
    /// con demanda pendiente sin reservar, por orden de antigüedad. Se llama tras una entrada de mercancía.
    /// </summary>
    /// <returns>Los pedidos a los que se les ha reservado algo.</returns>
    Task<int> AsignarEntradaAsync(Guid empresaId, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default);
}
