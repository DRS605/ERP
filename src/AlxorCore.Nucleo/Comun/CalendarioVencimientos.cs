namespace AlxorCore.Nucleo.Comun;

/// <summary>Un vencimiento calculado: su fecha y su importe.</summary>
public readonly record struct Vencimiento(DateOnly Fecha, decimal Importe);

/// <summary>
/// Calculador puro (sin estado) del calendario de vencimientos de un documento. Reparte un importe en uno
/// o varios plazos a partir de una fecha base, con separación entre plazos y, opcionalmente, ajuste a un
/// día de pago fijo del mes. Lo usan tanto la forma de pago como la factura para que el cálculo sea único.
/// </summary>
public static class CalendarioVencimientos
{
    /// <summary>
    /// Reparte <paramref name="total"/> desde <paramref name="fechaBase"/>: un vencimiento por plazo, con
    /// importe a partes iguales (el último absorbe el redondeo, de modo que la suma cuadra con el total) y
    /// la fecha ajustada al día de pago fijo si se indica. Si <paramref name="generaVencimiento"/> es
    /// <c>false</c>, devuelve un único vencimiento al contado en la fecha base.
    /// </summary>
    /// <param name="total">Importe total a repartir.</param>
    /// <param name="fechaBase">Fecha del documento (emisión).</param>
    /// <param name="generaVencimiento">Si no genera vencimiento, se considera al contado (un vencimiento en la fecha base).</param>
    /// <param name="diasPrimerPlazo">Días desde la fecha base hasta el primer vencimiento.</param>
    /// <param name="numeroPlazos">Número de plazos (≥ 1).</param>
    /// <param name="diasEntrePlazos">Días entre plazos consecutivos.</param>
    /// <param name="diaPagoFijo">Día del mes (1–31) al que ajustar cada vencimiento, o null.</param>
    public static IReadOnlyList<Vencimiento> Calcular(
        decimal total, DateOnly fechaBase, bool generaVencimiento,
        int diasPrimerPlazo, int numeroPlazos, int diasEntrePlazos, int? diaPagoFijo)
    {
        var plazos = generaVencimiento ? Math.Max(1, numeroPlazos) : 1;
        var lista = new List<Vencimiento>(plazos);
        var cuota = Redondeo.Dos(total / plazos);
        decimal acumulado = 0m;

        for (var i = 0; i < plazos; i++)
        {
            var dias = generaVencimiento ? diasPrimerPlazo + (i * diasEntrePlazos) : 0;
            var fecha = AjustarDiaFijo(fechaBase.AddDays(Math.Max(0, dias)), diaPagoFijo);
            var importe = i == plazos - 1 ? total - acumulado : cuota;
            acumulado += importe;
            lista.Add(new Vencimiento(fecha, importe));
        }

        return lista;
    }

    /// <summary>Lista de fechas de vencimiento (sin importes), útil cuando solo interesa el calendario.</summary>
    public static IReadOnlyList<DateOnly> Fechas(DateOnly fechaBase, bool generaVencimiento, int diasPrimerPlazo, int numeroPlazos, int diasEntrePlazos, int? diaPagoFijo)
    {
        var plazos = generaVencimiento ? Math.Max(1, numeroPlazos) : 1;
        var fechas = new List<DateOnly>(plazos);
        for (var i = 0; i < plazos; i++)
        {
            var dias = generaVencimiento ? diasPrimerPlazo + (i * diasEntrePlazos) : 0;
            fechas.Add(AjustarDiaFijo(fechaBase.AddDays(Math.Max(0, dias)), diaPagoFijo));
        }

        return fechas;
    }

    private static DateOnly AjustarDiaFijo(DateOnly fecha, int? diaPagoFijo)
    {
        if (diaPagoFijo is not { } dia || dia is < 1 or > 31)
        {
            return fecha;
        }

        var diasMes = DateTime.DaysInMonth(fecha.Year, fecha.Month);
        var ajustada = new DateOnly(fecha.Year, fecha.Month, Math.Min(dia, diasMes));
        if (ajustada >= fecha)
        {
            return ajustada;
        }

        var siguiente = fecha.AddMonths(1);
        var diasMesSig = DateTime.DaysInMonth(siguiente.Year, siguiente.Month);
        return new DateOnly(siguiente.Year, siguiente.Month, Math.Min(dia, diasMesSig));
    }
}
