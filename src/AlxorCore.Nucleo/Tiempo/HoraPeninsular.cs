namespace AlxorCore.Nucleo.Tiempo;

/// <summary>
/// El día y la hora de la península de un instante. Los instantes se guardan en UTC: a las 00:30 del 23 de julio todavía son las 22:30
/// del 22. Lleva su propia regla de horario de verano para no depender de las zonas horarias que tenga instaladas el servidor.
/// </summary>
public static class HoraPeninsular
{
    // Del último domingo de marzo a las 2:00 al último de octubre a las 3:00, una hora más.
    private static readonly TimeZoneInfo Zona = TimeZoneInfo.CreateCustomTimeZone("Peninsula", TimeSpan.FromHours(1), "Hora peninsular", "Hora peninsular", "Hora peninsular de verano",
    [
        TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(new DateTime(1996, 1, 1), DateTime.MaxValue.Date, TimeSpan.FromHours(1),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 2, 0, 0), 3, 5, DayOfWeek.Sunday),
            TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, 3, 0, 0), 10, 5, DayOfWeek.Sunday)),
    ]);

    public static DateTimeOffset De(DateTimeOffset instante) => TimeZoneInfo.ConvertTime(instante, Zona);

    /// <summary>El día en que cae un instante.</summary>
    public static DateOnly Dia(DateTimeOffset instante) => DateOnly.FromDateTime(De(instante).DateTime);

    /// <summary>El instante, en UTC, en el que empieza un día.</summary>
    public static DateTimeOffset Inicio(DateOnly dia)
    {
        if (dia == DateOnly.MinValue)
        {
            return DateTimeOffset.MinValue;
        }

        var medianoche = dia.ToDateTime(TimeOnly.MinValue);
        return new DateTimeOffset(medianoche, Zona.GetUtcOffset(medianoche)).ToUniversalTime();
    }

    /// <summary>El instante, en UTC, en el que acaba un día y empieza el siguiente.</summary>
    public static DateTimeOffset Fin(DateOnly dia) => dia == DateOnly.MaxValue ? DateTimeOffset.MaxValue : Inicio(dia.AddDays(1));
}
