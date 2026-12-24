namespace AlxorCore.Facturacion.Dominio;

/// <summary>
/// Cuándo se devenga el IVA de una factura, que es lo que decide en qué declaración va (art. 75 de la Ley 37/1992): al entregar la mercancía o prestar el
/// servicio, aunque la factura se haga después. Vale igual para el IGIC.
/// </summary>
public static class DevengoIva
{
    /// <summary>Día del mes siguiente al envío en que se devenga una entrega intracomunitaria que aún no se ha facturado.</summary>
    public const int DiaIntracomunitario = 15;

    /// <param name="entregaIntracomunitaria">
    /// Una entrega exenta a otro país de la Unión se devenga el día 15 del mes siguiente al del envío, o el día de la factura si se hace antes (art. 75.Uno.8.º).
    /// </param>
    public static DateOnly Fecha(DateOnly emision, DateOnly operacion, bool entregaIntracomunitaria)
    {
        if (!entregaIntracomunitaria)
        {
            return operacion;
        }

        var limite = new DateOnly(operacion.Year, operacion.Month, DiaIntracomunitario).AddMonths(1);
        return emision < limite ? emision : limite;
    }

    public static int Trimestre(DateOnly fecha) => ((fecha.Month - 1) / 3) + 1;

    /// <summary>Último día para presentar la declaración del trimestre de esa fecha: el 20 del mes siguiente, o el 30 de enero la del cuarto.</summary>
    public static DateOnly FinDePlazo(DateOnly devengo)
    {
        var mesSiguiente = new DateOnly(devengo.Year, Trimestre(devengo) * 3, 1).AddMonths(1);
        return mesSiguiente.AddDays(mesSiguiente.Month == 1 ? 29 : 19);
    }

    /// <summary>
    /// Lo que hay que saber si el impuesto de una factura que se hace hoy es de un trimestre que ya se ha tenido que declarar. Null si aún se está a tiempo o si
    /// no lleva cuota.
    /// </summary>
    public static string? AvisoFueraDePlazo(DateOnly devengo, decimal cuotaIva, decimal cuotaIgic, DateOnly hoy)
    {
        if ((cuotaIva == 0m && cuotaIgic == 0m) || hoy <= FinDePlazo(devengo))
        {
            return null;
        }

        var (impuesto, modelo) = cuotaIva != 0m ? ("IVA", "303") : ("IGIC", "420");
        return $"El {impuesto} de esta factura corresponde al {Trimestre(devengo)}T de {devengo.Year}, cuyo plazo de declaración ya ha terminado. Si ese {modelo} está presentado, se debe rectificar.";
    }
}
