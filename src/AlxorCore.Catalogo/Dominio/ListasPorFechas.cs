namespace AlxorCore.Catalogo.Dominio;

/// <summary>Un precio que vale entre dos fechas y desde una cantidad. Los que empiezan el mismo día forman una lista con sus tramos.</summary>
public interface IPrecioPorFechas
{
    /// <summary>Primer día en que vale. El menor posible = desde siempre.</summary>
    DateOnly Desde { get; }

    /// <summary>Último día en que vale. Null = hasta que empiece otra lista.</summary>
    DateOnly? Hasta { get; }

    /// <summary>Desde qué cantidad se aplica. 0 = desde la primera.</summary>
    decimal CantidadDesde { get; }
}

/// <summary>
/// Qué precio vale cada día. De las listas que valen un día manda la que ha empezado más tarde: una oferta con fecha de fin se
/// antepone a la tarifa y, cuando termina, la tarifa vuelve sola.
/// </summary>
internal static class ListasPorFechas
{
    /// <summary>Los precios que valen un día, por tramos de menor a mayor cantidad. Vacía si ese día no hay.</summary>
    public static List<T> DelDia<T>(IEnumerable<T> precios, DateOnly dia)
        where T : IPrecioPorFechas =>
        Tramos(precios.Where(p => p.Desde <= dia && (p.Hasta is null || p.Hasta >= dia)).GroupBy(p => p.Desde).MaxBy(g => g.Key));

    /// <summary>
    /// La lista sobre la que se calcula una nueva que empieza <paramref name="desde"/>, y el día en que esa nueva puede empezar. Sin
    /// <paramref name="hasta"/> es la tarifa: una oferta que valga ese día se respeta y la tarifa nueva empieza al acabar. Si ese día
    /// no vale ninguna, la última que valió. Sin precios anteriores, vacía.
    /// </summary>
    public static (DateOnly Desde, IReadOnlyList<T> Precios) Anterior<T>(IReadOnlyCollection<T> precios, DateOnly desde, DateOnly? hasta)
        where T : IPrecioPorFechas
    {
        var dia = desde;
        var lista = DelDia(precios, dia);
        while (hasta is null && lista.Count > 0 && lista[0].Hasta is { } fin)
        {
            dia = fin.AddDays(1);
            lista = DelDia(precios, dia);
        }

        return (dia, lista.Count > 0 ? lista : Tramos(precios.Where(p => p.Desde < dia).GroupBy(p => p.Desde).MaxBy(g => g.Key)));
    }

    /// <summary>El primer día posterior a ese en el que empieza otra lista ya puesta. Null = ninguna.</summary>
    public static DateOnly? Siguiente<T>(IEnumerable<T> precios, DateOnly dia)
        where T : IPrecioPorFechas =>
        precios.Where(p => p.Desde > dia).Select(p => (DateOnly?)p.Desde).Min();

    private static List<T> Tramos<T>(IEnumerable<T>? lista)
        where T : IPrecioPorFechas => lista?.OrderBy(p => p.CantidadDesde).ToList() ?? [];
}
