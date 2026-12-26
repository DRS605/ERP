namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>El documento del que sale un movimiento de almacén: con él se llega de uno a otro, sin depender de que su número se repita.</summary>
/// <param name="Tipo">Uno de <see cref="OrigenesMovimiento"/>.</param>
public sealed record DocumentoOrigen(string Tipo, Guid Id);

/// <summary>De qué documentos salen los movimientos de almacén.</summary>
public static class OrigenesMovimiento
{
    public const string Factura = "Factura";
    public const string Ticket = "Ticket";
    public const string AlbaranVenta = "AlbaranVenta";
    public const string AlbaranCompra = "AlbaranCompra";
    public const string OrdenFabricacion = "OrdenFabricacion";
    public const string Clasificacion = "Clasificacion";
    public const string Recuento = "Recuento";
    public const string DocumentoAlmacen = "DocumentoAlmacen";
    public const string DevolucionVenta = "DevolucionVenta";
    public const string DevolucionCompra = "DevolucionCompra";

    public const int LongitudMaxima = 20;
}
