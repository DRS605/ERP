using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Inventario.Dominio;

/// <summary>Un movimiento de un artículo visto por la valoración: lo que entra (+) o sale (−) y, si se conoce, su coste.</summary>
public readonly record struct PasoValoracion(decimal Cantidad, decimal? Coste);

/// <summary>Las existencias de un artículo ya valoradas.</summary>
/// <param name="CosteSalida">Coste de la próxima unidad que salga (en FIFO, el de la capa más antigua que queda).</param>
public readonly record struct ExistenciasValoradas(decimal Cantidad, decimal Valor, decimal CosteSalida)
{
    /// <summary>Coste medio de lo que hay; sin existencias, el de salida.</summary>
    public decimal CosteUnitario => Cantidad > 0m ? Redondeo.Precio(Valor / Cantidad) : CosteSalida;
}

/// <summary>
/// Valora las existencias de un artículo repasando sus movimientos por orden de fecha:
/// <list type="bullet">
/// <item><b>Estándar</b>: el coste de la ficha.</item>
/// <item><b>Última compra</b>: el de la última entrada con coste.</item>
/// <item><b>PMP</b>: precio medio ponderado móvil. Cada entrada con coste lo recalcula con lo que quedaba en ese momento;
/// las salidas no lo cambian.</item>
/// <item><b>FIFO</b>: cada entrada es una capa con su coste y las salidas gastan las más antiguas; lo que hay vale lo que
/// suman las capas que quedan.</item>
/// </list>
/// Lo que entra sin coste (un recuento, una devolución, un montaje) lo hace al coste que lleva el artículo en ese momento y,
/// si aún no tiene ninguno, al de la ficha.
/// </summary>
public static class ValoradorExistencias
{
    public static ExistenciasValoradas Valorar(MetodoValoracion metodo, decimal costeFicha, IEnumerable<PasoValoracion> pasos)
    {
        ArgumentNullException.ThrowIfNull(pasos);
        return metodo switch
        {
            MetodoValoracion.UltimaCompra => PorUltimaCompra(costeFicha, pasos),
            MetodoValoracion.Pmp => PorMedio(costeFicha, pasos),
            MetodoValoracion.Fifo => PorCapas(costeFicha, pasos),
            _ => ACoste(pasos.Sum(p => p.Cantidad), costeFicha),
        };
    }

    /// <summary>Coste unitario de sacar una cantidad: en FIFO, el medio de las capas que gasta; en los demás, el de salida.</summary>
    public static decimal CosteDeSalida(MetodoValoracion metodo, decimal costeFicha, IReadOnlyCollection<PasoValoracion> pasos, decimal cantidad)
    {
        var antes = Valorar(metodo, costeFicha, pasos);
        if (metodo != MetodoValoracion.Fifo || cantidad <= 0m || antes.Cantidad < cantidad)
        {
            return antes.CosteSalida;
        }

        var despues = Valorar(metodo, costeFicha, pasos.Append(new PasoValoracion(-cantidad, null)));
        return Redondeo.Precio((antes.Valor - despues.Valor) / cantidad);
    }

    private static ExistenciasValoradas ACoste(decimal cantidad, decimal coste) => new(cantidad, Redondeo.Dos(cantidad * coste), Redondeo.Precio(coste));

    private static ExistenciasValoradas PorUltimaCompra(decimal costeFicha, IEnumerable<PasoValoracion> pasos)
    {
        var (cantidad, coste) = (0m, costeFicha);
        foreach (var paso in pasos)
        {
            cantidad += paso.Cantidad;
            coste = paso.Cantidad > 0m ? paso.Coste ?? coste : coste;
        }

        return ACoste(cantidad, coste);
    }

    private static ExistenciasValoradas PorMedio(decimal costeFicha, IEnumerable<PasoValoracion> pasos)
    {
        var (cantidad, medio) = (0m, costeFicha);
        foreach (var paso in pasos)
        {
            if (paso is { Cantidad: > 0m, Coste: { } coste })
            {
                // Sin existencias (o en negativo, por una venta sin stock) no hay nada con lo que promediar.
                medio = cantidad <= 0m ? coste : (cantidad * medio + paso.Cantidad * coste) / (cantidad + paso.Cantidad);
            }

            cantidad += paso.Cantidad;
        }

        return ACoste(cantidad, medio);
    }

    private static ExistenciasValoradas PorCapas(decimal costeFicha, IEnumerable<PasoValoracion> pasos)
    {
        // Las capas se gastan por el principio: «primera» es la más antigua que queda.
        var (capas, primera) = (new List<(decimal Cantidad, decimal Coste)>(), 0);
        var (falta, ultimo) = (0m, costeFicha);
        foreach (var paso in pasos)
        {
            if (paso.Cantidad > 0m)
            {
                ultimo = paso.Coste ?? ultimo;
                // Lo que se vendió sin tenerlo sale de la siguiente entrada.
                var cubre = Math.Min(falta, paso.Cantidad);
                falta -= cubre;
                if (paso.Cantidad > cubre)
                {
                    capas.Add((paso.Cantidad - cubre, ultimo));
                }

                continue;
            }

            var sale = -paso.Cantidad;
            while (sale > 0m && primera < capas.Count)
            {
                var (hay, coste) = capas[primera];
                if (hay > sale)
                {
                    capas[primera] = (hay - sale, coste);
                    sale = 0m;
                }
                else
                {
                    sale -= hay;
                    primera++;
                }
            }

            falta += sale;
        }

        if (primera == capas.Count)
        {
            return ACoste(-falta, ultimo);
        }

        var quedan = capas.Skip(primera).ToList();
        return new ExistenciasValoradas(quedan.Sum(c => c.Cantidad), Redondeo.Dos(quedan.Sum(c => c.Cantidad * c.Coste)), Redondeo.Precio(quedan[0].Coste));
    }
}
