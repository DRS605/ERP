namespace AlxorCore.Aprobaciones.Dominio;

/// <summary>Los documentos que se pueden sujetar a aprobación, por el código con el que los conoce su módulo.</summary>
public static class TiposAprobacion
{
    public const string Factura = "Factura";
    public const string Gasto = "Gasto";
    public const string Pedido = "Pedido";
    public const string SolicitudCompra = "SolicitudCompra";
    public const string RemesaPago = "RemesaPago";

    private static readonly Dictionary<string, string> Nombres = new(StringComparer.OrdinalIgnoreCase)
    {
        [Factura] = "Factura de venta",
        [Gasto] = "Factura de compra",
        [Pedido] = "Pedido de compra",
        [SolicitudCompra] = "Solicitud de compra",
        [RemesaPago] = "Remesa de pagos",
    };

    public static bool Existe(string tipo) => Nombres.ContainsKey(tipo);

    /// <summary>Cómo se llama el documento en pantalla y en los avisos.</summary>
    public static string Nombre(string tipo) => Nombres.GetValueOrDefault(tipo, tipo);

    /// <summary>El código tal como se guarda, o null si no se ha dado ninguno.</summary>
    public static string? Normalizar(string? tipo)
    {
        if (string.IsNullOrWhiteSpace(tipo))
        {
            return null;
        }

        // En la pantalla de reglas se llamó «PedidoCompra» y en Compras «Pedido»: es el mismo documento.
        var t = tipo.Trim();
        if (string.Equals(t, "PedidoCompra", StringComparison.OrdinalIgnoreCase))
        {
            return Pedido;
        }

        return Nombres.Keys.FirstOrDefault(n => string.Equals(n, t, StringComparison.OrdinalIgnoreCase)) ?? (t.Length > ReglaAprobacion.LongitudMaximaTipo ? t[..ReglaAprobacion.LongitudMaximaTipo] : t);
    }
}
