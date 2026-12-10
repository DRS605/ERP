namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto: resuelve el precio de venta de un producto según una tarifa (lista de precios). Lo publica el
/// módulo Catálogo a partir de sus tarifas y lo consume Facturación al emitir, para que el precio de una
/// línea con artículo salga de la tarifa del cliente cuando no se indica uno explícito.
/// </summary>
public interface IResolverPrecioTarifa
{
    /// <summary>
    /// Precio neto (tras descuento) del producto en la tarifa indicada, vigente en la fecha dada, o
    /// <c>null</c> si no aplica (sin tarifa, tarifa no vigente, o el producto no está en la tarifa): en ese
    /// caso el llamante usa el precio de catálogo.
    /// </summary>
    Task<decimal?> PrecioAsync(Guid? tarifaId, Guid productoId, DateOnly fecha, CancellationToken ct = default);
}
