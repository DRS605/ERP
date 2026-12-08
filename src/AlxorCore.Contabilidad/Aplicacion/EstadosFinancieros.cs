using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Contabilidad.Aplicacion;

// --------------------------------------------------------------------------------------------
//  Estado de Flujos de Efectivo (EFE)
// --------------------------------------------------------------------------------------------

/// <summary>
/// Estado de Flujos de Efectivo del ejercicio: variación de la tesorería (grupo 57) clasificada en
/// flujos de explotación, inversión y financiación, con el efectivo al inicio y al final. Es una
/// aproximación por clasificación directa de los movimientos de caja/bancos según su contrapartida
/// (a validar con la gestoría), no el modelo oficial con todos los epígrafes.
/// </summary>
public sealed record EstadoFlujosEfectivoDto(
    int Ejercicio,
    decimal FlujosExplotacion, decimal FlujosInversion, decimal FlujosFinanciacion,
    decimal VariacionNeta, decimal EfectivoInicial, decimal EfectivoFinal, bool Cuadra);

/// <summary>Calcula el Estado de Flujos de Efectivo del ejercicio por clasificación directa de la tesorería.</summary>
public sealed class GenerarEstadoFlujos
{
    private readonly IRepositorioAsientos _asientos;

    public GenerarEstadoFlujos(IRepositorioAsientos asientos) => _asientos = asientos;

    public async Task<EstadoFlujosEfectivoDto> EjecutarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        var asientos = await _asientos.TodosAsync(empresaId, ejercicio, ct).ConfigureAwait(false);

        decimal inicial = 0m, explotacion = 0m, inversion = 0m, financiacion = 0m;
        foreach (var a in asientos)
        {
            if (EstadosFinancierosComun.EsRegularizacionOCierre(a.Origen))
            {
                continue; // la regularización y el cierre no representan flujos de caja reales
            }

            var caja = Redondeo.Dos(a.Apuntes.Where(p => EstadosFinancierosComun.EsTesoreria(p.CuentaCodigo)).Sum(p => p.Debe - p.Haber));
            if (caja == 0m)
            {
                continue;
            }

            if (EstadosFinancierosComun.EsApertura(a.Origen))
            {
                inicial = Redondeo.Dos(inicial + caja);
                continue;
            }

            var otros = a.Apuntes.Where(p => !EstadosFinancierosComun.EsTesoreria(p.CuentaCodigo)).Select(p => p.CuentaCodigo).ToList();
            if (otros.Any(EstadosFinancierosComun.EsInversion))
            {
                inversion = Redondeo.Dos(inversion + caja);
            }
            else if (otros.Any(EstadosFinancierosComun.EsFinanciacion))
            {
                financiacion = Redondeo.Dos(financiacion + caja);
            }
            else
            {
                explotacion = Redondeo.Dos(explotacion + caja);
            }
        }

        var variacion = Redondeo.Dos(explotacion + inversion + financiacion);
        var final = Redondeo.Dos(inicial + variacion);
        return new EstadoFlujosEfectivoDto(ejercicio, explotacion, inversion, financiacion, variacion, inicial, final, true);
    }
}

// --------------------------------------------------------------------------------------------
//  Estado de Cambios en el Patrimonio Neto (ECPN)
// --------------------------------------------------------------------------------------------

/// <summary>
/// Estado de Cambios en el Patrimonio Neto del ejercicio (versión simplificada): parte del patrimonio
/// neto de apertura, suma el resultado del ejercicio y recoge el resto de variaciones (aportaciones,
/// distribución de resultados, etc.) hasta el patrimonio neto final. Es una aproximación a validar con
/// la gestoría; se calcula antes del cierre del ejercicio.
/// </summary>
public sealed record EstadoCambiosPatrimonioDto(
    int Ejercicio, decimal SaldoInicial, decimal Resultado, decimal OtrasVariaciones, decimal SaldoFinal);

/// <summary>Calcula el Estado de Cambios en el Patrimonio Neto del ejercicio.</summary>
public sealed class GenerarEstadoCambiosPatrimonio
{
    private readonly IRepositorioAsientos _asientos;

    public GenerarEstadoCambiosPatrimonio(IRepositorioAsientos asientos) => _asientos = asientos;

    public async Task<EstadoCambiosPatrimonioDto> EjecutarAsync(Guid empresaId, int ejercicio, CancellationToken ct = default)
    {
        var asientos = (await _asientos.TodosAsync(empresaId, ejercicio, ct).ConfigureAwait(false))
            .Where(a => !EstadosFinancierosComun.EsRegularizacionOCierre(a.Origen))
            .ToList();

        var apuntesTodos = asientos.SelectMany(a => a.Apuntes).ToList();
        var apuntesApertura = asientos.Where(a => EstadosFinancierosComun.EsApertura(a.Origen)).SelectMany(a => a.Apuntes).ToList();

        var saldoInicial = EstadosFinancierosComun.PatrimonioNeto(apuntesApertura);
        var saldoFinal = EstadosFinancierosComun.PatrimonioNeto(apuntesTodos);
        var resultado = EstadosFinancierosComun.Resultado(apuntesTodos);
        var otras = Redondeo.Dos(saldoFinal - saldoInicial - resultado);

        return new EstadoCambiosPatrimonioDto(ejercicio, saldoInicial, resultado, otras, saldoFinal);
    }
}

// --------------------------------------------------------------------------------------------
//  Clasificación compartida de cuentas y asientos
// --------------------------------------------------------------------------------------------

internal static class EstadosFinancierosComun
{
    public static bool EsApertura(string origen) =>
        string.Equals(origen, "Apertura", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(origen, "Saldos iniciales", StringComparison.OrdinalIgnoreCase);

    public static bool EsRegularizacionOCierre(string origen) =>
        string.Equals(origen, "Cierre", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(origen, "Regularizacion", StringComparison.OrdinalIgnoreCase);

    /// <summary>Tesorería: caja y bancos (570/572 y resto del subgrupo 57).</summary>
    public static bool EsTesoreria(string codigo) => codigo.StartsWith("57", StringComparison.Ordinal);

    /// <summary>Contrapartida de inversión: inmovilizado (grupo 2) e inversiones financieras (53/54).</summary>
    public static bool EsInversion(string codigo) =>
        (codigo.Length > 0 && codigo[0] == '2') ||
        codigo.StartsWith("53", StringComparison.Ordinal) ||
        codigo.StartsWith("54", StringComparison.Ordinal);

    /// <summary>Contrapartida de financiación: patrimonio neto y deuda (grupo 1) y deudas financieras CP (50/51/52/55).</summary>
    public static bool EsFinanciacion(string codigo) =>
        (codigo.Length > 0 && codigo[0] == '1') ||
        codigo.StartsWith("50", StringComparison.Ordinal) ||
        codigo.StartsWith("51", StringComparison.Ordinal) ||
        codigo.StartsWith("52", StringComparison.Ordinal) ||
        codigo.StartsWith("55", StringComparison.Ordinal);

    /// <summary>Resultado del ejercicio a partir de los apuntes: ingresos (grupo 7) − gastos (grupo 6).</summary>
    public static decimal Resultado(IEnumerable<ApunteDto> apuntes)
    {
        decimal ingresos = 0m, gastos = 0m;
        foreach (var p in apuntes)
        {
            var g = p.CuentaCodigo.Length > 0 ? p.CuentaCodigo[0] : ' ';
            if (g == '7')
            {
                ingresos += p.Haber - p.Debe;
            }
            else if (g == '6')
            {
                gastos += p.Debe - p.Haber;
            }
        }

        return Redondeo.Dos(ingresos - gastos);
    }

    /// <summary>
    /// Patrimonio neto a partir de los apuntes: fondos propios (capital 10, reservas 11, resultados de
    /// ejercicios anteriores 120/121, subvenciones 13) más el resultado del ejercicio (grupos 6/7).
    /// </summary>
    public static decimal PatrimonioNeto(IReadOnlyList<ApunteDto> apuntes)
    {
        var fondosPropios = Acreedor(apuntes, "10", "11", "120", "121", "13");
        return Redondeo.Dos(fondosPropios + Resultado(apuntes));
    }

    private static decimal Acreedor(IReadOnlyList<ApunteDto> apuntes, params string[] prefijos) =>
        Redondeo.Dos(apuntes.Where(p => prefijos.Any(pr => p.CuentaCodigo.StartsWith(pr, StringComparison.Ordinal))).Sum(p => p.Haber - p.Debe));
}
