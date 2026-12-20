namespace AlxorCore.Nucleo.Comun;

/// <summary>Un vencimiento calculado: su fecha y su importe.</summary>
public readonly record struct Vencimiento(DateOnly Fecha, decimal Importe);

/// <summary>
/// Un plazo de una forma de pago con días y porcentaje propios (p. ej. 50 % a 30 días y 50 % a 90): los
/// <paramref name="Dias"/> se cuentan desde la fecha del documento y el <paramref name="Porcentaje"/> es la
/// parte del total que vence en ese plazo.
/// </summary>
public readonly record struct TramoVencimiento(int Dias, decimal Porcentaje);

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
    /// <c>false</c>, devuelve un único vencimiento al contado en la fecha base (sin ajustar).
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
        int diasPrimerPlazo, int numeroPlazos, int diasEntrePlazos, int? diaPagoFijo) =>
        CalcularConDiasPago(total, fechaBase, generaVencimiento, diasPrimerPlazo, numeroPlazos, diasEntrePlazos, DiasDe(diaPagoFijo));

    /// <summary>
    /// Como <see cref="Calcular"/>, pero con varios <b>días de pago</b> del mes (hasta tres, p. ej. 5, 20 y
    /// 30): cada vencimiento se mueve al primero de esos días que no sea anterior a su fecha, y si en ese mes
    /// ya pasaron todos, al primero del mes siguiente. Sin días, las fechas no se ajustan.
    /// </summary>
    /// <param name="finDeMes">Lleva cada vencimiento al último día de su mes (antes de aplicar los días de pago).</param>
    /// <param name="tramos">
    /// Plazos con días y porcentaje propios; si hay, sustituyen a los días del primer plazo, el número de plazos y
    /// la separación, y el total se reparte según sus porcentajes en lugar de a partes iguales.
    /// </param>
    public static IReadOnlyList<Vencimiento> CalcularConDiasPago(
        decimal total, DateOnly fechaBase, bool generaVencimiento,
        int diasPrimerPlazo, int numeroPlazos, int diasEntrePlazos, IReadOnlyCollection<int>? diasPago,
        bool finDeMes = false, IReadOnlyList<TramoVencimiento>? tramos = null)
    {
        var fechas = FechasConDiasPago(fechaBase, generaVencimiento, diasPrimerPlazo, numeroPlazos, diasEntrePlazos, diasPago, finDeMes, tramos);
        var porcentajes = generaVencimiento && tramos is { Count: > 0 } ? tramos.Select(t => t.Porcentaje).ToList() : null;
        var lista = new List<Vencimiento>(fechas.Count);
        var cuota = Redondeo.Dos(total / fechas.Count);
        decimal acumulado = 0m;
        for (var i = 0; i < fechas.Count; i++)
        {
            var importe = i == fechas.Count - 1 ? total - acumulado
                : porcentajes is not null ? Redondeo.Dos(total * porcentajes[i] / 100m)
                : cuota;
            acumulado += importe;
            lista.Add(new Vencimiento(fechas[i], importe));
        }

        return lista;
    }

    /// <summary>Lista de fechas de vencimiento (sin importes), útil cuando solo interesa el calendario.</summary>
    public static IReadOnlyList<DateOnly> Fechas(DateOnly fechaBase, bool generaVencimiento, int diasPrimerPlazo, int numeroPlazos, int diasEntrePlazos, int? diaPagoFijo) =>
        FechasConDiasPago(fechaBase, generaVencimiento, diasPrimerPlazo, numeroPlazos, diasEntrePlazos, DiasDe(diaPagoFijo));

    /// <summary>
    /// Lista de fechas de vencimiento ajustadas a varios días de pago del mes; con <paramref name="finDeMes"/>,
    /// cada una pasa antes al último día de su mes, y con <paramref name="tramos"/> los días de cada plazo son los suyos.
    /// </summary>
    public static IReadOnlyList<DateOnly> FechasConDiasPago(DateOnly fechaBase, bool generaVencimiento, int diasPrimerPlazo, int numeroPlazos, int diasEntrePlazos,
        IReadOnlyCollection<int>? diasPago, bool finDeMes = false, IReadOnlyList<TramoVencimiento>? tramos = null)
    {
        // Al contado no hay vencimiento que mover: se paga en la fecha del documento.
        var desplazamientos = !generaVencimiento ? [0]
            : tramos is { Count: > 0 } ? tramos.Select(t => t.Dias).ToList()
            : Enumerable.Range(0, Math.Max(1, numeroPlazos)).Select(i => diasPrimerPlazo + (i * diasEntrePlazos)).ToList();
        var dias = generaVencimiento ? DiasValidos(diasPago) : [];
        var fechas = new List<DateOnly>(desplazamientos.Count);
        foreach (var desplazamiento in desplazamientos)
        {
            var fecha = fechaBase.AddDays(Math.Max(0, desplazamiento));
            if (generaVencimiento && finDeMes)
            {
                fecha = FinDeMes(fecha);
            }

            fechas.Add(Ajustar(fecha, dias));
        }

        return fechas;
    }

    /// <summary>Último día del mes de <paramref name="fecha"/>.</summary>
    public static DateOnly FinDeMes(DateOnly fecha) => new(fecha.Year, fecha.Month, DateTime.DaysInMonth(fecha.Year, fecha.Month));

    /// <summary>
    /// Mueve <paramref name="fecha"/> al siguiente día de pago (el mismo día si lo es). En los meses más cortos
    /// un día que no existe pasa al último del mes (el 31 en febrero es el 28 o el 29). Sin días válidos
    /// (1–31) devuelve la fecha tal cual.
    /// </summary>
    public static DateOnly AjustarADiasPago(DateOnly fecha, IReadOnlyCollection<int>? diasPago) => Ajustar(fecha, DiasValidos(diasPago));

    private static int[] DiasDe(int? diaPagoFijo) => diaPagoFijo is { } d ? [d] : [];

    private static List<int> DiasValidos(IReadOnlyCollection<int>? diasPago) =>
        diasPago is null ? [] : diasPago.Where(d => d is >= 1 and <= 31).Distinct().Order().ToList();

    private static DateOnly Ajustar(DateOnly fecha, List<int> dias)
    {
        if (dias.Count == 0)
        {
            return fecha;
        }

        var diasMes = DateTime.DaysInMonth(fecha.Year, fecha.Month);
        foreach (var dia in dias)
        {
            var candidata = new DateOnly(fecha.Year, fecha.Month, Math.Min(dia, diasMes));
            if (candidata >= fecha)
            {
                return candidata;
            }
        }

        var siguiente = fecha.AddMonths(1);
        return new DateOnly(siguiente.Year, siguiente.Month, Math.Min(dias[0], DateTime.DaysInMonth(siguiente.Year, siguiente.Month)));
    }
}
