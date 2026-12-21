namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Para qué vale un código del catálogo de IVA de la empresa, visto desde fuera del catálogo.</summary>
public enum UsoCodigoIva
{
    /// <summary>Sujeta y no exenta: repercute IVA (21, 10, 4…), también con criterio de caja, o IGIC en Canarias.</summary>
    Ordinario = 1,

    /// <summary>Compensación a tanto alzado del régimen especial de la agricultura (REAGP12, REAGP105…).</summary>
    CompensacionAgraria = 2,

    /// <summary>Cualquier otra clase: exenta, no sujeta, intracomunitaria, inversión del sujeto pasivo…</summary>
    Otro = 3,
}

/// <summary>
/// Puerto: la clase de un código de IVA de la empresa (Catálogo), para los módulos que guardan un código y tienen
/// que comprobar que vale para su uso (p. ej. el agricultor: compensación en el REAGP, IVA en régimen general).
/// </summary>
public interface IConsultaUsoIva
{
    /// <summary>Para qué vale el código en la empresa; null si no existe o está desactivado.</summary>
    Task<UsoCodigoIva?> UsoAsync(Guid empresaId, string codigo, CancellationToken ct = default);

    /// <summary>
    /// Los códigos de la empresa que tienen ese uso, activos o no: un informe de un periodo pasado (303, 390, libro de
    /// IVA, SII) tiene que reconocer también los que se desactivaron después. Sin distinguir mayúsculas.
    /// </summary>
    Task<IReadOnlySet<string>> CodigosAsync(Guid empresaId, UsoCodigoIva uso, CancellationToken ct = default);
}
