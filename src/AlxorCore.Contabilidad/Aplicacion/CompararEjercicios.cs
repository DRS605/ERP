using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Contabilidad.Aplicacion;

/// <summary>Cifras clave de un ejercicio para la comparativa (ingresos, gastos, resultado, activo, patrimonio neto).</summary>
public sealed record ComparativaEjercicioDto(
    int Ejercicio, decimal Ingresos, decimal Gastos, decimal Resultado, decimal TotalActivo, decimal PatrimonioNeto);

/// <summary>Comparativa de varios ejercicios, del más antiguo al más reciente.</summary>
public sealed record ComparativaMultiejercicioDto(IReadOnlyList<ComparativaEjercicioDto> Ejercicios);

/// <summary>
/// Compara las cifras clave de los últimos N ejercicios (ingresos, gastos, resultado del grupo 6/7 y,
/// del balance, total activo y patrimonio neto), para ver la evolución del negocio año a año.
/// </summary>
public sealed class CompararEjercicios
{
    public const int MaximoEjercicios = 6;

    private readonly GenerarPerdidasGanancias _pyg;
    private readonly GenerarCuentasAnuales _cuentasAnuales;

    public CompararEjercicios(GenerarPerdidasGanancias pyg, GenerarCuentasAnuales cuentasAnuales)
    {
        _pyg = pyg;
        _cuentasAnuales = cuentasAnuales;
    }

    public async Task<ComparativaMultiejercicioDto> EjecutarAsync(Guid empresaId, int ejercicioHasta, int numeroEjercicios = 3, CancellationToken ct = default)
    {
        var n = Math.Clamp(numeroEjercicios, 1, MaximoEjercicios);
        var lista = new List<ComparativaEjercicioDto>();

        for (var ejercicio = ejercicioHasta - n + 1; ejercicio <= ejercicioHasta; ejercicio++)
        {
            var pyg = await _pyg.EjecutarAsync(empresaId, ejercicio, ct).ConfigureAwait(false);
            var ca = await _cuentasAnuales.EjecutarAsync(empresaId, ejercicio, ct).ConfigureAwait(false);
            var patrimonioNeto = Redondeo.Dos(ca.Balance.PatrimonioNeto.Sum(e => e.Importe));

            lista.Add(new ComparativaEjercicioDto(
                ejercicio, pyg.TotalIngresos, pyg.TotalGastos, pyg.Resultado, ca.Balance.TotalActivo, patrimonioNeto));
        }

        return new ComparativaMultiejercicioDto(lista);
    }
}
