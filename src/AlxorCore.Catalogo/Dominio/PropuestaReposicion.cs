namespace AlxorCore.Catalogo.Dominio;

/// <summary>Cuándo y cuánto reponer de un artículo, en unidades base.</summary>
/// <param name="PuntoPedido">Consumo medio × plazo de entrega + stock de seguridad.</param>
/// <param name="Umbral">Con esto o menos hay que pedir: el mayor entre el punto de pedido y el stock mínimo.</param>
/// <param name="Cantidad">Lo que falta para llegar al objetivo, contando lo que ya está pedido y no ha llegado.</param>
public readonly record struct PropuestaReposicion(decimal PuntoPedido, decimal Umbral, decimal Cantidad, bool HayQuePedir)
{
    /// <param name="pendienteRecibir">Lo pedido a proveedores que aún no ha llegado: cuenta como si estuviera.</param>
    public static PropuestaReposicion Calcular(decimal stock, decimal pendienteRecibir, decimal consumoDiario, int plazoEntregaDias, decimal stockSeguridad,
        decimal stockMinimo, decimal stockMaximo)
    {
        var puntoPedido = Redondear(consumoDiario * plazoEntregaDias + stockSeguridad);
        var umbral = Math.Max(puntoPedido, stockMinimo);
        var previsto = stock + pendienteRecibir;
        return new PropuestaReposicion(puntoPedido, umbral, Redondear(Math.Max(0m, Math.Max(stockMaximo, umbral) - previsto)), umbral > 0m && previsto <= umbral);
    }

    private static decimal Redondear(decimal v) => Math.Round(v, 3, MidpointRounding.AwayFromZero);
}
