namespace AlxorCore.Inventario.Dominio;

/// <summary>El motivo con el que entra en el almacén lo comprado. Las demás entradas de un artículo que hace la empresa son lo que fabrica.</summary>
public static class MotivosEntrada
{
    public const string Recepcion = "Recepción de compra";

    public const string Importacion = "Importación factura proveedor";

    public static readonly IReadOnlyList<string> Compras = [Recepcion, Importacion];
}
