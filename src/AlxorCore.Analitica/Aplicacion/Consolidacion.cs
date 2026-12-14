using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Analitica.Aplicacion;

/// <summary>
/// Cifras consolidadas de una sociedad (empresa) del grupo en un ejercicio: ventas y gastos
/// (base imponible), resultado (ventas − gastos) y saldo de tesorería (posición de bancos).
/// </summary>
public sealed record FilaSociedadConsolidada(
    Guid EmpresaId,
    string Sociedad,
    decimal Ventas,
    decimal Gastos,
    decimal Resultado,
    decimal Tesoreria);

/// <summary>
/// Cuadro de mando consolidado de un grupo (holding): suma de las sociedades visibles para el
/// usuario y su desglose. <see cref="SociedadesGrupo"/> es el total de sociedades del grupo y
/// <see cref="SociedadesVisibles"/> cuántas ve el usuario (puede no tener acceso a todas).
/// </summary>
public sealed record ConsolidadoGrupoDto(
    int Ejercicio,
    int SociedadesGrupo,
    int SociedadesVisibles,
    decimal Ventas,
    decimal Gastos,
    decimal Resultado,
    decimal Tesoreria,
    IReadOnlyList<FilaSociedadConsolidada> Sociedades);

/// <summary>
/// Construye el consolidado a partir de las filas por sociedad (lógica pura, sin E/S): suma los
/// importes y ordena las sociedades por ventas descendentes. Testeable de forma aislada.
/// </summary>
public static class ConsolidadorGrupo
{
    public static ConsolidadoGrupoDto Construir(int ejercicio, int sociedadesGrupo, IReadOnlyList<FilaSociedadConsolidada> filas)
    {
        ArgumentNullException.ThrowIfNull(filas);

        var ordenadas = filas
            .OrderByDescending(f => f.Ventas)
            .ThenBy(f => f.Sociedad, StringComparer.OrdinalIgnoreCase)
            .ToList();

        var ventas = Redondeo.Dos(filas.Sum(f => f.Ventas));
        var gastos = Redondeo.Dos(filas.Sum(f => f.Gastos));
        var tesoreria = Redondeo.Dos(filas.Sum(f => f.Tesoreria));

        return new ConsolidadoGrupoDto(
            ejercicio,
            sociedadesGrupo,
            filas.Count,
            ventas,
            gastos,
            Redondeo.Dos(ventas - gastos),
            tesoreria,
            ordenadas);
    }
}
