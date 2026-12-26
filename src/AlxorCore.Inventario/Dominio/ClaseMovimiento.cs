using AlxorCore.Nucleo.Aplicacion;

namespace AlxorCore.Inventario.Dominio;

/// <summary>Por qué entró o salió la mercancía, para los informes de almacén.</summary>
public enum ClaseMovimiento
{
    /// <summary>Lo recibido de los proveedores, menos lo que se les devuelve.</summary>
    Compra,

    /// <summary>Lo que se ha fabricado, montado o clasificado.</summary>
    Fabricado,

    /// <summary>Lo demás que entra: existencias iniciales, devoluciones, regalos.</summary>
    OtraEntrada,

    /// <summary>Lo servido a los clientes, menos lo que devuelven.</summary>
    Venta,

    /// <summary>Lo que se gasta para fabricar otra cosa.</summary>
    Componente,

    /// <summary>Lo que gasta la propia empresa.</summary>
    Consumo,

    /// <summary>Lo demás que sale: mermas, caducados, roturas, robos, muestras.</summary>
    Baja,

    /// <summary>Lo que se corrige al contar.</summary>
    Regularizacion,

    /// <summary>Lo que llega de otro almacén.</summary>
    TraspasoEntrada,

    /// <summary>Lo que se lleva a otro almacén.</summary>
    TraspasoSalida,
}

public static class ClasesDeMovimiento
{
    /// <param name="origen">De qué documento sale (<see cref="OrigenesMovimiento"/>). Los movimientos antiguos no lo dicen: se mira su motivo.</param>
    public static ClaseMovimiento De(TipoMovimientoInventario tipo, string? origen, string? motivo)
    {
        bool Pone(string que) => motivo is not null && motivo.StartsWith(que, StringComparison.OrdinalIgnoreCase);
        var fabricando = origen is OrigenesMovimiento.OrdenFabricacion or OrigenesMovimiento.Clasificacion || (origen is null && (Pone("Montaje") || Pone("Clasificación")));
        return tipo switch
        {
            TipoMovimientoInventario.TraspasoEntrada => ClaseMovimiento.TraspasoEntrada,
            TipoMovimientoInventario.TraspasoSalida => ClaseMovimiento.TraspasoSalida,
            TipoMovimientoInventario.Venta or TipoMovimientoInventario.DevolucionVenta => ClaseMovimiento.Venta,
            TipoMovimientoInventario.DevolucionCompra => ClaseMovimiento.Compra,
            TipoMovimientoInventario.Consumo => ClaseMovimiento.Consumo,
            TipoMovimientoInventario.Ajuste => ClaseMovimiento.Regularizacion,
            _ when origen == OrigenesMovimiento.AlbaranCompra || (origen is null && Pone("Recepción")) => ClaseMovimiento.Compra,
            _ when origen is OrigenesMovimiento.Factura or OrigenesMovimiento.Ticket or OrigenesMovimiento.AlbaranVenta or OrigenesMovimiento.DevolucionVenta => ClaseMovimiento.Venta,
            TipoMovimientoInventario.Entrada => fabricando ? ClaseMovimiento.Fabricado : ClaseMovimiento.OtraEntrada,
            _ => fabricando ? ClaseMovimiento.Componente : ClaseMovimiento.Baja,
        };
    }
}
