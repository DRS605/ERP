namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Uso que se ha hecho de un mandato SEPA en las remesas de la empresa (sin contar las remesas ni los
/// adeudos anulados).
/// </summary>
/// <param name="Adeudos">Adeudos presentados y no devueltos: decide si el siguiente es FRST o RCUR y si un mandato único ya se consumió.</param>
/// <param name="UltimoCargo">Fecha de cargo del último adeudo presentado, aunque se devolviera: desde ella cuentan los 36 meses de caducidad.</param>
/// <param name="UltimaReferencia">Referencia con la que se presentó el último adeudo: si ya no es la del mandato, el banco tiene que saber que cambió.</param>
/// <param name="UltimoIban">Cuenta en la que se cargó el último adeudo: si ya no es la del mandato, el banco tiene que saber que cambió.</param>
public sealed record UsoMandato(int Adeudos, DateOnly? UltimoCargo, string? UltimaReferencia, string? UltimoIban)
{
    public static readonly UsoMandato Ninguno = new(0, null, null, null);

    /// <summary>¿Se ha presentado alguna vez al banco (aunque se devolviera)?</summary>
    public bool Presentado => UltimoCargo is not null;
}

/// <summary>
/// Uso de los mandatos SEPA en las remesas de adeudos. Lo implementa Tesorería (que guarda las remesas) y lo
/// consume Terceros para calcular el estado del mandato, su siguiente secuencia y si se puede cambiar.
/// </summary>
public interface IConsultaUsoMandatos
{
    /// <summary>Uso de cada mandato en la empresa; los que no se han usado no aparecen.</summary>
    Task<IReadOnlyDictionary<Guid, UsoMandato>> UsoAsync(Guid empresaId, IReadOnlyCollection<Guid> mandatoIds, CancellationToken ct = default);
}
