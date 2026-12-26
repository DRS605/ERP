namespace AlxorCore.Nucleo.Comun;

/// <summary>Un plazo de un documento, con su importe o con lo que queda de él.</summary>
public readonly record struct PlazoPendiente(int Numero, DateOnly Fecha, decimal Importe);

/// <summary>Lo pagado de un documento que se apuntó a un plazo concreto, por el número del plazo.</summary>
public sealed record PagadoPorPlazo(IReadOnlyDictionary<int, decimal> Euros, IReadOnlyDictionary<int, decimal> EnDivisa)
{
    public static readonly PagadoPorPlazo Nada = new(new Dictionary<int, decimal>(), new Dictionary<int, decimal>());
}

/// <summary>
/// Reparte lo cobrado o pagado de un documento entre sus plazos: lo que se apuntó a un plazo concreto salda ese plazo, y el resto, los que vencen antes.
/// </summary>
public static class RepartoPlazos
{
    /// <summary>Lo que queda de cada plazo, por orden de vencimiento. Lo que se ha pagado de más va en negativo en el último.</summary>
    /// <param name="liquidado">Todo lo pagado del documento, también lo asignado.</param>
    /// <param name="asignado">De ello, lo que se apuntó a cada plazo.</param>
    public static IReadOnlyList<PlazoPendiente> Pendiente(IEnumerable<PlazoPendiente> plazos, decimal liquidado, IReadOnlyDictionary<int, decimal>? asignado = null)
    {
        ArgumentNullException.ThrowIfNull(plazos);
        var ordenados = plazos.OrderBy(p => p.Fecha).ThenBy(p => p.Numero).ToList();
        var libre = liquidado;
        for (var i = 0; i < ordenados.Count; i++)
        {
            var (importe, suyo) = (ordenados[i].Importe, asignado?.GetValueOrDefault(ordenados[i].Numero) ?? 0m);
            var usado = importe < 0m ? Math.Clamp(suyo, importe, 0m) : Math.Clamp(suyo, 0m, importe);
            ordenados[i] = ordenados[i] with { Importe = importe - usado };
            libre -= usado;
        }

        for (var i = 0; i < ordenados.Count && libre != 0m; i++)
        {
            var usado = Math.Max(0m, Math.Min(libre, ordenados[i].Importe));
            ordenados[i] = ordenados[i] with { Importe = ordenados[i].Importe - usado };
            libre -= usado;
        }

        if (libre != 0m && ordenados.Count > 0)
        {
            ordenados[^1] = ordenados[^1] with { Importe = ordenados[^1].Importe - libre };
        }

        return ordenados.ConvertAll(p => p with { Importe = Redondeo.Dos(p.Importe) });
    }
}
