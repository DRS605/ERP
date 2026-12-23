using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Los periodos en que se agrupan las entregas para facturarlas. Ninguno pasa de un mes a otro.</summary>
public static class PeriodosFactura
{
    /// <summary>El periodo al que pertenece una entrega, con sus dos días incluidos.</summary>
    public static (DateOnly Desde, DateOnly Hasta) De(DateOnly entrega, PeriodicidadFactura periodicidad)
    {
        var primero = new DateOnly(entrega.Year, entrega.Month, 1);
        var ultimo = primero.AddMonths(1).AddDays(-1);
        switch (periodicidad)
        {
            case PeriodicidadFactura.Diaria:
                return (entrega, entrega);
            case PeriodicidadFactura.Quincenal:
                return entrega.Day <= 15 ? (primero, primero.AddDays(14)) : (primero.AddDays(15), ultimo);
            case PeriodicidadFactura.Semanal:
                var lunes = entrega.AddDays(-(((int)entrega.DayOfWeek + 6) % 7));
                var domingo = lunes.AddDays(6);
                return (lunes < primero ? primero : lunes, domingo > ultimo ? ultimo : domingo);
            default:
                return (primero, ultimo);
        }
    }

    /// <summary>
    /// El último día para expedir la factura de unas entregas a un empresario o profesional: el 15 del mes siguiente
    /// (arts. 11 y 13 del Reglamento de facturación).
    /// </summary>
    public static DateOnly UltimoDia(DateOnly entrega) => new DateOnly(entrega.Year, entrega.Month, 15).AddMonths(1);
}
