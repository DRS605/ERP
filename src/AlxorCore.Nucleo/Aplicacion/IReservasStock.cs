namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Una línea a reservar: artículo y cantidad.</summary>
public sealed record LineaAReservar(Guid ProductoId, decimal Cantidad);

/// <summary>
/// Puerto para reservar stock desde otros módulos (p. ej. al confirmar un pedido de venta) sin acoplarse
/// al módulo de Inventario. La implementación vive en Inventario y decide de qué almacén reservar según el
/// disponible. Es best-effort: reserva lo que haya disponible y nunca hace fallar la operación que la invoca.
/// </summary>
public interface IReservasStock
{
    /// <summary>Reserva (best-effort) las líneas indicadas para un documento de origen (tipo + id).</summary>
    Task ReservarParaOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, string? referencia,
        IReadOnlyList<LineaAReservar> lineas, CancellationToken ct = default);

    /// <summary>
    /// Da salida real de stock por las cantidades entregadas de un documento (al emitir el albarán):
    /// consume las reservas activas de ese origen (desde los almacenes reservados) y, si se entrega más
    /// de lo reservado, descuenta el resto del disponible del artículo. Best-effort, no falla la entrega.
    /// </summary>
    Task ServirDeOrigenAsync(Guid empresaId, string origenTipo, Guid origenId,
        IReadOnlyList<LineaAReservar> lineas, CancellationToken ct = default);

    /// <summary>Reservado activo (por artículo) de un documento de origen, para saber cuánto le queda por reservar.</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> ReservadoActivoPorOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default);

    /// <summary>Libera todas las reservas activas de un documento de origen (al cancelar o servir por completo).</summary>
    Task LiberarPorOrigenAsync(Guid empresaId, string origenTipo, Guid origenId, CancellationToken ct = default);
}
