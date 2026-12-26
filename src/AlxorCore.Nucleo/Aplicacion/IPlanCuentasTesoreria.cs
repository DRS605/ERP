using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto entre Tesorería y Contabilidad para las cuentas de los bancos (572), las pólizas de crédito (5201) y las cajas (570): da de alta la
/// subcuenta de cada una en el plan y dice su saldo contable. Lo implementa Contabilidad.
/// </summary>
public interface IPlanCuentasTesoreria
{
    /// <summary>
    /// La subcuenta de una cuenta de tesorería, que se da de alta en el plan si no está. Sin <paramref name="codigo"/>, la siguiente libre de
    /// <paramref name="raiz"/> con la longitud de subcuenta de la empresa (572 → 57200001). Guarda sus propios cambios.
    /// </summary>
    /// <param name="ocupadas">Las que ya son de otra cuenta de tesorería, aunque aún no estén en el plan.</param>
    Task<Resultado<string>> AsegurarSubcuentaAsync(Guid empresaId, string raiz, string? codigo, string nombre, IReadOnlyCollection<string> ocupadas, CancellationToken ct = default);

    /// <summary>
    /// El saldo contable (debe menos haber) a una fecha de cada cuenta pedida. Null si la empresa no lleva la contabilidad completa: no hay asientos.
    /// </summary>
    Task<IReadOnlyDictionary<string, decimal>?> SaldosAsync(Guid empresaId, IReadOnlyCollection<string> codigos, DateOnly fecha, CancellationToken ct = default);
}
