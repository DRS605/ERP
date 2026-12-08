using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Contabilidad.Aplicacion;

/// <summary>
/// Ratios financieros del ejercicio calculados sobre las Cuentas Anuales normalizadas: liquidez,
/// solvencia, endeudamiento y rentabilidad. Cada ratio es <c>null</c> cuando su denominador es cero.
/// </summary>
public sealed record RatiosFinancierosDto(
    int Ejercicio,
    decimal ActivoTotal, decimal ActivoCorriente, decimal Existencias, decimal PasivoCorriente,
    decimal PasivoExigible, decimal PatrimonioNeto, decimal Ingresos, decimal Resultado, decimal FondoManiobra,
    decimal? Liquidez, decimal? Tesoreria, decimal? Solvencia,
    decimal? Endeudamiento, decimal? Autonomia,
    decimal? RentabilidadEconomica, decimal? RentabilidadFinanciera, decimal? Margen, decimal? RotacionActivo);

/// <summary>Calcula los ratios financieros del ejercicio a partir de las Cuentas Anuales normalizadas.</summary>
public sealed class CalcularRatiosFinancieros
{
    private readonly GenerarCuentasAnuales _cuentasAnuales;

    public CalcularRatiosFinancieros(GenerarCuentasAnuales cuentasAnuales) => _cuentasAnuales = cuentasAnuales;

    public async Task<RatiosFinancierosDto> EjecutarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        var ca = await _cuentasAnuales.EjecutarAsync(empresaId, ejercicio, ct).ConfigureAwait(false);
        var b = ca.Balance;
        var pg = ca.PerdidasGanancias;

        var activoTotal = b.TotalActivo;
        var activoCorriente = Redondeo.Dos(b.ActivoCorriente.Sum(e => e.Importe));
        var existencias = Redondeo.Dos(b.ActivoCorriente.Where(e => e.Concepto.Contains("Existencias", StringComparison.OrdinalIgnoreCase)).Sum(e => e.Importe));
        var pasivoCorriente = Redondeo.Dos(b.PasivoCorriente.Sum(e => e.Importe));
        var pasivoNoCorriente = Redondeo.Dos(b.PasivoNoCorriente.Sum(e => e.Importe));
        var pasivoExigible = Redondeo.Dos(pasivoCorriente + pasivoNoCorriente);
        var patrimonioNeto = Redondeo.Dos(b.PatrimonioNeto.Sum(e => e.Importe));
        var ingresos = Redondeo.Dos(pg.Explotacion.Where(e => e.Concepto.Contains("cifra de negocios", StringComparison.OrdinalIgnoreCase)).Sum(e => e.Importe));
        var resultado = pg.ResultadoEjercicio;
        var fondoManiobra = Redondeo.Dos(activoCorriente - pasivoCorriente);

        return new RatiosFinancierosDto(
            ejercicio,
            activoTotal, activoCorriente, existencias, pasivoCorriente,
            pasivoExigible, patrimonioNeto, ingresos, resultado, fondoManiobra,
            Liquidez: Dividir(activoCorriente, pasivoCorriente),
            Tesoreria: Dividir(activoCorriente - existencias, pasivoCorriente),
            Solvencia: Dividir(activoTotal, pasivoExigible),
            Endeudamiento: Dividir(pasivoExigible, patrimonioNeto),
            Autonomia: Dividir(patrimonioNeto, pasivoExigible),
            RentabilidadEconomica: Porcentaje(resultado, activoTotal),
            RentabilidadFinanciera: Porcentaje(resultado, patrimonioNeto),
            Margen: Porcentaje(resultado, ingresos),
            RotacionActivo: Dividir(ingresos, activoTotal));
    }

    private static decimal? Dividir(decimal numerador, decimal denominador) =>
        denominador == 0m ? null : Redondeo.Dos(numerador / denominador);

    private static decimal? Porcentaje(decimal numerador, decimal denominador) =>
        denominador == 0m ? null : Redondeo.Dos(numerador / denominador * 100m);
}
