using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Cada cuánto se emite una factura periódica.</summary>
public enum Periodicidad
{
    Semanal = 1,
    Mensual = 2,
    Trimestral = 3,
    Semestral = 4,
    Anual = 5,
    Bimestral = 6,
    Cuatrimestral = 7,
}

/// <summary>Qué periodo factura cada una.</summary>
public enum PeriodoFacturado
{
    /// <summary>Ninguno en particular: la factura no lo dice.</summary>
    Ninguno = 0,

    /// <summary>El mes (o el trimestre, el año…) natural en el que toca emitirla.</summary>
    Corriente = 1,

    /// <summary>El mes (o el trimestre, el año…) natural ya terminado. Si toca su último día, ese.</summary>
    Anterior = 2,

    /// <summary>De esa fecha a la víspera de la siguiente: por adelantado.</summary>
    DesdeLaFecha = 3,

    /// <summary>De la fecha anterior a la víspera de esa: a periodo vencido.</summary>
    HastaLaFecha = 4,
}

/// <summary>De qué día a qué día, los dos incluidos.</summary>
public readonly record struct Periodo(DateOnly Desde, DateOnly Hasta);

/// <summary>Una de las facturas que salen de una periódica: su número de orden, cuándo toca y qué periodo factura.</summary>
/// <param name="Numero">1 es la primera.</param>
/// <param name="Fecha">El día en que toca. Se puede emitir otro.</param>
public sealed record CuotaPeriodica(int Numero, DateOnly Fecha, DateOnly? Desde = null, DateOnly? Hasta = null);

/// <summary>Las fechas y los periodos de las facturas periódicas.</summary>
public static class CalendarioPeriodico
{
    /// <summary>El que se pone para que siempre sea el último día del mes.</summary>
    public const int UltimoDia = 31;

    /// <summary>Los meses que hay entre una y otra. Cero en las semanales.</summary>
    public static int Meses(this Periodicidad periodicidad) => periodicidad switch
    {
        Periodicidad.Semanal => 0,
        Periodicidad.Bimestral => 2,
        Periodicidad.Trimestral => 3,
        Periodicidad.Cuatrimestral => 4,
        Periodicidad.Semestral => 6,
        Periodicidad.Anual => 12,
        _ => 1,
    };

    /// <summary>La fecha siguiente.</summary>
    /// <param name="dia">El día del mes en que toca. En un mes que no lo tiene, el último; al mes siguiente vuelve a ser ese. Null = el de <paramref name="desde"/>.</param>
    public static DateOnly Avanzar(this Periodicidad periodicidad, DateOnly desde, int? dia = null) => Mover(periodicidad, desde, dia, 1);

    /// <summary>La fecha anterior.</summary>
    public static DateOnly Retroceder(this Periodicidad periodicidad, DateOnly desde, int? dia = null) => Mover(periodicidad, desde, dia, -1);

    /// <summary>El periodo que factura la que toca en una fecha. Null si no factura ninguno en particular.</summary>
    public static Periodo? PeriodoDe(this Periodicidad periodicidad, PeriodoFacturado cual, DateOnly fecha, int? dia = null)
    {
        var natural = Natural(periodicidad, fecha);
        return cual switch
        {
            PeriodoFacturado.Corriente => natural,
            PeriodoFacturado.Anterior => natural.Hasta == fecha ? natural : Natural(periodicidad, natural.Desde.AddDays(-1)),
            PeriodoFacturado.DesdeLaFecha => new Periodo(fecha, periodicidad.Avanzar(fecha, dia).AddDays(-1)),
            PeriodoFacturado.HastaLaFecha => new Periodo(periodicidad.Retroceder(fecha, dia), fecha.AddDays(-1)),
            _ => null,
        };
    }

    /// <summary>Lo que supone al mes lo que se factura cada vez.</summary>
    public static decimal AlMes(this Periodicidad periodicidad, decimal importe) =>
        Redondeo.Dos(periodicidad == Periodicidad.Semanal ? importe * 52m / 12m : importe / periodicidad.Meses());

    private static DateOnly Mover(Periodicidad periodicidad, DateOnly desde, int? dia, int sentido)
    {
        if (periodicidad == Periodicidad.Semanal)
        {
            return desde.AddDays(7 * sentido);
        }

        var mes = new DateOnly(desde.Year, desde.Month, 1).AddMonths(periodicidad.Meses() * sentido);
        return new DateOnly(mes.Year, mes.Month, Math.Min(dia ?? desde.Day, DateTime.DaysInMonth(mes.Year, mes.Month)));
    }

    /// <summary>La semana, de lunes a domingo, o el mes, el trimestre, el año… en que cae un día.</summary>
    private static Periodo Natural(Periodicidad periodicidad, DateOnly dia)
    {
        if (periodicidad == Periodicidad.Semanal)
        {
            var lunes = dia.AddDays(-(((int)dia.DayOfWeek + 6) % 7));
            return new Periodo(lunes, lunes.AddDays(6));
        }

        var meses = periodicidad.Meses();
        var inicio = new DateOnly(dia.Year, ((dia.Month - 1) / meses * meses) + 1, 1);
        return new Periodo(inicio, inicio.AddMonths(meses).AddDays(-1));
    }
}
