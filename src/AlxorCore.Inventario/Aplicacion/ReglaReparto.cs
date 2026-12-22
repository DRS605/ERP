using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>Qué lotes pueden salir cuando no se pide uno en concreto.</summary>
public enum QueLotes
{
    /// <summary>Cualquiera: una merma o un ajuste, que suelen ser justo de lo caducado.</summary>
    Todos = 0,

    /// <summary>Los que no han caducado: lo que se gasta en una fabricación.</summary>
    SinCaducar = 1,

    /// <summary>Los que se pueden servir a un cliente: sin caducar y con los días de vida que exige la ficha del artículo.</summary>
    ParaServir = 2,
}

/// <summary>Lo que hay de un artículo en un almacén, ubicación y lote, con la caducidad del lote.</summary>
/// <param name="Entrada">Cuándo entró el lote por primera vez. Null si no va por lote.</param>
public sealed record HuecoStock(Guid AlmacenId, Guid? UbicacionId, string? UbicacionCodigo, string? Lote, DateOnly? Caducidad, decimal Cantidad, DateOnly? Entrada = null);

/// <summary>Un tramo de una salida: cuánto sale de un hueco.</summary>
public sealed record TramoSalida(HuecoStock Hueco, decimal Cantidad);

/// <summary>Con qué criterio se elige de dónde sale un artículo un día.</summary>
/// <param name="DiasMinimosVida">Días que le tienen que quedar a un lote para servirlo (solo con <see cref="QueLotes.ParaServir"/>).</param>
public sealed record CriterioSalida(DateOnly Fecha, QueLotes Lotes = QueLotes.Todos, SalePrimero SalePrimero = SalePrimero.ElQueAntesCaduca, int? DiasMinimosVida = null)
{
    public static CriterioSalida De(LotesArticulo reglas, QueLotes lotes, DateOnly fecha)
    {
        ArgumentNullException.ThrowIfNull(reglas);
        return new CriterioSalida(fecha, lotes, reglas.SalePrimero, reglas.DiasMinimosVida);
    }

    /// <summary>¿El hueco es de un lote que ya ha caducado? El que caduca ese mismo día aún no.</summary>
    public bool Caducado(HuecoStock hueco)
    {
        ArgumentNullException.ThrowIfNull(hueco);
        return hueco.Caducidad is { } c && c < Fecha;
    }

    /// <summary>¿El hueco es de un lote al que le quedan menos días de los que hay que servir?</summary>
    public bool ConPocaVida(HuecoStock hueco)
    {
        ArgumentNullException.ThrowIfNull(hueco);
        return hueco.Caducidad is { } c && c >= Fecha && c < Fecha.AddDays(DiasMinimosVida ?? 0);
    }

    public bool Sale(HuecoStock hueco) => Lotes switch
    {
        QueLotes.ParaServir => !Caducado(hueco) && !ConPocaVida(hueco),
        QueLotes.SinCaducar => !Caducado(hueco),
        _ => true,
    };
}

/// <summary>
/// Reparte una salida entre los huecos con stock: sale antes lo que antes caduca (FEFO) o lo que antes entró (FIFO),
/// según el artículo, y el stock sin caducidad o sin lote, al final. A igualdad sale primero el almacén preferente (el del
/// documento o el por defecto) y después por fecha de entrada, código de ubicación y de lote. Es la misma regla para el picking,
/// las entregas, las ventas y las fabricaciones; el <see cref="CriterioSalida"/> dice qué lotes se quedan fuera.
/// </summary>
public static class ReglaReparto
{
    private const string AlFinal = "\uffff";

    public static IReadOnlyList<TramoSalida> Repartir(IEnumerable<HuecoStock> huecos, decimal cantidad, CriterioSalida criterio, Guid? almacenPreferente = null)
    {
        ArgumentNullException.ThrowIfNull(huecos);
        ArgumentNullException.ThrowIfNull(criterio);
        var tramos = new List<TramoSalida>();
        var restante = Redondear(cantidad);
        if (restante <= 0m)
        {
            return tramos;
        }

        foreach (var hueco in Ordenar(huecos.Where(h => h.Cantidad > 0m && criterio.Sale(h)), criterio.SalePrimero, almacenPreferente))
        {
            if (restante <= 0m)
            {
                break;
            }

            var coger = Redondear(Math.Min(restante, hueco.Cantidad));
            tramos.Add(new TramoSalida(hueco, coger));
            restante = Redondear(restante - coger);
        }

        return tramos;
    }

    /// <summary>Los huecos en el orden en que salen.</summary>
    public static IEnumerable<HuecoStock> Ordenar(IEnumerable<HuecoStock> huecos, SalePrimero salePrimero, Guid? almacenPreferente = null)
    {
        ArgumentNullException.ThrowIfNull(huecos);
        var porAntiguedad = salePrimero == SalePrimero.ElMasAntiguo;
        return huecos
            .OrderBy(h => (porAntiguedad ? h.Entrada : h.Caducidad) ?? DateOnly.MaxValue)
            .ThenBy(h => almacenPreferente is { } p && h.AlmacenId == p ? 0 : 1)
            .ThenBy(h => (porAntiguedad ? h.Caducidad : h.Entrada) ?? DateOnly.MaxValue)
            .ThenBy(h => h.UbicacionCodigo ?? AlFinal, StringComparer.Ordinal)
            .ThenBy(h => h.Lote ?? AlFinal, StringComparer.Ordinal);
    }

    /// <summary>Lo que hay y el criterio deja fuera: en lotes caducados y en lotes con poca vida.</summary>
    public static StockFuera Fuera(IEnumerable<HuecoStock> huecos, CriterioSalida criterio)
    {
        ArgumentNullException.ThrowIfNull(huecos);
        ArgumentNullException.ThrowIfNull(criterio);
        decimal caducado = 0m, conPocaVida = 0m;
        foreach (var hueco in huecos.Where(h => h.Cantidad > 0m && !criterio.Sale(h)))
        {
            if (criterio.Caducado(hueco))
            {
                caducado += hueco.Cantidad;
            }
            else
            {
                conPocaVida += hueco.Cantidad;
            }
        }

        return new StockFuera(Redondear(caducado), Redondear(conPocaVida), criterio.DiasMinimosVida);
    }

    public static decimal Redondear(decimal valor) => Math.Round(valor, 3, MidpointRounding.AwayFromZero);
}

/// <summary>Stock que hay y no sale solo.</summary>
/// <param name="ConPocaVida">En lotes a los que les quedan menos de <paramref name="DiasMinimosVida"/> días.</param>
public sealed record StockFuera(decimal Caducado, decimal ConPocaVida, int? DiasMinimosVida)
{
    public decimal Total => Caducado + ConPocaVida;

    /// <summary>Para el mensaje de falta de stock: «; hay 4 en lotes caducados y 2 en lotes a los que les quedan menos de 30 días».</summary>
    public string Nota
    {
        get
        {
            if (Total == 0m)
            {
                return string.Empty;
            }

            var partes = new List<string>(2);
            if (Caducado > 0m)
            {
                partes.Add($"{Caducado.EnEspanol()} en lotes caducados");
            }

            if (ConPocaVida > 0m)
            {
                partes.Add($"{ConPocaVida.EnEspanol()} en lotes a los que les quedan menos de {DiasMinimosVida} días");
            }

            return $"; hay {string.Join(" y ", partes)}, que no se sirven";
        }
    }
}
