using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>De qué precio se parte al calcular los de una tarifa.</summary>
public enum PartidaPrecio
{
    /// <summary>Del que ya tienen en la tarifa.</summary>
    Suyo = 1,

    /// <summary>Del precio de venta de la ficha del artículo.</summary>
    Ficha = 2,

    /// <summary>Del que tienen en otra tarifa.</summary>
    OtraTarifa = 3,

    /// <summary>Del coste de la ficha.</summary>
    Coste = 4,

    /// <summary>De lo que cuesta de media lo que hay en el almacén.</summary>
    CosteMedio = 5,

    /// <summary>De lo que costó la última compra.</summary>
    UltimaCompra = 6,
}

/// <summary>Qué se hace con el precio de partida.</summary>
public enum ModoCalculoPrecio
{
    /// <summary>Un tanto por ciento más o menos.</summary>
    Porcentaje = 1,

    /// <summary>Un importe más o menos, en la divisa y la unidad de cada precio.</summary>
    Importe = 2,

    /// <summary>El mismo precio con otro descuento.</summary>
    Descuento = 3,

    /// <summary>El que deja ese margen sobre la venta: con un coste de 7 y un 30 %, 10.</summary>
    Margen = 4,

    /// <summary>El que deja el margen que se quiere en la familia del artículo.</summary>
    MargenFamilia = 5,
}

/// <summary>Cómo se deja un precio calculado: a múltiplos de una cantidad (0,05…) o terminado en ,95 o ,99.</summary>
/// <param name="Multiplo">0 = sin redondear, con sus cuatro decimales.</param>
/// <param name="Menos">Lo que se quita al múltiplo: múltiplos de 1 menos 0,01 terminan en ,99.</param>
/// <param name="HaciaArriba">Nunca por debajo de lo calculado.</param>
public readonly record struct RedondeoComercial(decimal Multiplo = 0m, decimal Menos = 0m, bool HaciaArriba = false)
{
    public bool EsValido => Multiplo >= 0m && Menos >= 0m && (Menos == 0m || Menos < Multiplo);

    /// <summary>El precio redondeado. Uno mayor que cero no se queda en cero: sube al primero que vale.</summary>
    public decimal Aplicar(decimal precio)
    {
        var exacto = Redondeo.Precio(precio);
        if (Multiplo <= 0m || exacto <= 0m)
        {
            return exacto;
        }

        var veces = (exacto + Menos) / Multiplo;
        veces = HaciaArriba ? Math.Ceiling(veces) : Math.Round(veces, MidpointRounding.AwayFromZero);
        return Redondeo.Precio((Math.Max(1m, veces) * Multiplo) - Menos);
    }
}

/// <summary>Los precios que salen de otro.</summary>
public static class CalculoPrecioVenta
{
    /// <summary>
    /// El precio que sale de uno de partida, en su misma divisa y unidad. <paramref name="valor"/> es el porcentaje, el importe o el
    /// margen. Null si no puede salir: el margen llega al 100 % o el resultado es negativo.
    /// </summary>
    public static decimal? Calcular(decimal partida, ModoCalculoPrecio modo, decimal valor, RedondeoComercial redondeo)
    {
        var precio = modo switch
        {
            ModoCalculoPrecio.Porcentaje => partida * (1m + (valor / 100m)),
            ModoCalculoPrecio.Importe => partida + valor,
            ModoCalculoPrecio.Margen or ModoCalculoPrecio.MargenFamilia => valor < 100m ? partida / (1m - (valor / 100m)) : -1m,
            _ => partida,
        };
        return precio < 0m ? null : redondeo.Aplicar(precio);
    }
}
