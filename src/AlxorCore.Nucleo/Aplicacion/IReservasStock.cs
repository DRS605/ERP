namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Una línea a reservar o a servir: artículo y cantidad.</summary>
/// <param name="Lote">El lote del que se sirve, si se ha elegido uno. Al reservar no se mira.</param>
public sealed record LineaAReservar(Guid ProductoId, decimal Cantidad, string? Lote = null);

/// <summary>
/// Puerto para reservar stock desde otros módulos (p. ej. al confirmar un pedido de venta) sin acoplarse
/// al módulo de Inventario. La implementación vive en Inventario y decide de qué almacén reservar según el
/// disponible. Es best-effort: reserva lo que haya disponible y nunca hace fallar la operación que la invoca.
/// </summary>
public interface IReservasStock
{
    /// <summary>Reserva (best-effort) las líneas indicadas para un documento de origen (tipo + id) y su cliente.</summary>
    /// <param name="almacenId">El almacén del que sale el documento: solo se reserva de él. Null = de donde haya.</param>
    /// <returns>Cuánto se ha podido reservar.</returns>
    Task<decimal> ReservarParaOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, string? referencia,
        IReadOnlyList<LineaAReservar> lineas, Guid? clienteId = null, Guid? almacenId = null, CancellationToken ct = default);

    /// <summary>
    /// Da salida real de stock por las cantidades entregadas de un documento (al emitir el albarán):
    /// consume las reservas activas de ese origen (desde los almacenes reservados) y el resto sale del
    /// <paramref name="almacenId"/> del documento (o de cualquiera si no lo indica; si es otro que el reservado, manda el del documento), repartido por FEFO
    /// entre ubicaciones y lotes. No falla la entrega: si falta stock, la existencia queda en negativo.
    /// Los movimientos llevan la <paramref name="referencia"/> del documento (p. ej. el nº de albarán) y su <paramref name="fecha"/>.
    /// </summary>
    /// <param name="documento">El albarán o la factura con los que sale, para llegar a ellos desde el movimiento.</param>
    /// <param name="motivo">Lo que dice el movimiento. Null = que es una entrega con albarán.</param>
    Task ServirDeOrigenAsync(Guid empresaId, string origenTipo, Guid origenId,
        IReadOnlyList<LineaAReservar> lineas, Guid? almacenId = null, string? referencia = null, DateOnly? fecha = null,
        DocumentoOrigen? documento = null, string? motivo = null, CancellationToken ct = default);

    /// <summary>Los almacenes donde el documento tiene mercancía reservada.</summary>
    Task<IReadOnlyList<Guid>> AlmacenesReservadosAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default);

    /// <summary>Reservado activo (por artículo) de un documento de origen, para saber cuánto le queda por reservar.</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> ReservadoActivoPorOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default);

    /// <summary>
    /// Deja reservado para un documento lo que ahora le falta por entregar de esos artículos: suelta lo que sobra y aparta lo que falta, si lo hay. Lo que ya
    /// tenía de un lote o de un sitio concretos es lo último que se suelta.
    /// </summary>
    /// <param name="pendiente">Los artículos que cambian y cuánto falta de cada uno. Cero = ya no hace falta.</param>
    /// <param name="almacenId">El almacén del que sale. Null = de donde haya.</param>
    /// <param name="otroAlmacen">Ahora sale de otro almacén: lo reservado en los demás no vale.</param>
    Task AjustarOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, string? referencia, IReadOnlyList<LineaAReservar> pendiente,
        Guid? clienteId = null, Guid? almacenId = null, bool otroAlmacen = false, CancellationToken ct = default);

    /// <summary>Libera todas las reservas activas de un documento de origen (al cancelar o servir por completo).</summary>
    Task LiberarPorOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default);
}
