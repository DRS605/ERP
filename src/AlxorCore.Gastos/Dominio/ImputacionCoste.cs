using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Gastos.Dominio;

/// <summary>Los albaranes de compra a cuyo coste se carga una línea: el transporte, el arancel, el seguro o la descarga de su mercancía.</summary>
/// <param name="Reparto">Con qué se reparte entre los albaranes y, dentro de cada uno, entre sus artículos.</param>
public sealed record ImputacionCoste(RepartoCargo Reparto, IReadOnlyList<AlbaranImputado> Albaranes)
{
    /// <summary>Lo que le toca a un albarán de un importe. Entre todos suman justo ese importe.</summary>
    public decimal ParteDe(Guid albaranId, decimal importe)
    {
        var suyo = Albaranes.TakeWhile(a => a.Id != albaranId).Count();
        return suyo == Albaranes.Count ? 0m : Redondeo.Parte(importe, [.. Albaranes.Select(a => a.Peso)], suyo);
    }

    /// <summary>¿Son esos los albaranes y el reparto que tiene?</summary>
    public bool EsLaDe(IReadOnlyCollection<Guid> albaranes, RepartoCargo reparto) => Reparto == reparto && Albaranes.Select(a => a.Id).ToHashSet().SetEquals(albaranes);
}

/// <summary>Uno de los albaranes de una imputación.</summary>
/// <param name="Peso">El importe en euros, los kilos, las unidades o los bultos de su mercancía al imputarle la línea.</param>
public sealed record AlbaranImputado(Guid Id, string Numero, DateOnly Fecha, decimal Peso);
