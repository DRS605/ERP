namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Con qué serie se numera un documento y por qué número va.</summary>
/// <param name="Prefijo">Lo que va delante del año. Vacío en las series sin prefijo.</param>
/// <param name="Ejercicio">El año de la fecha del documento.</param>
/// <param name="ReiniciaCadaAnio">Si cada año vuelve a empezar, o sigue por donde acabó el anterior.</param>
/// <param name="PrimerNumero">Por cuál empieza ese año, si se ha dicho: la empresa que viene de otro programa sigue por donde iba.</param>
public sealed record NumeracionSerie(string Prefijo, int Ejercicio, bool ReiniciaCadaAnio = true, long? PrimerNumero = null)
{
    /// <summary>El prefijo, o null si la serie no lleva.</summary>
    public string? PrefijoONulo => Prefijo.Length == 0 ? null : Prefijo;

    /// <summary>El que le toca al siguiente documento.</summary>
    /// <param name="ultimoDelAnio">El mayor que ya lleva un documento de ese año. Null si aún no hay ninguno.</param>
    /// <param name="ultimoDeAntes">El mayor del último año anterior con documentos.</param>
    public long Siguiente(long? ultimoDelAnio, long? ultimoDeAntes) =>
        ultimoDelAnio is { } ultimo ? ultimo + 1 : PrimerNumero ?? (ReiniciaCadaAnio ? 1 : (ultimoDeAntes ?? 0) + 1);
}
