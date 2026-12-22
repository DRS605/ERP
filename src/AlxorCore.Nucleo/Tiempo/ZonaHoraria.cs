using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Nucleo.Tiempo;

/// <summary>
/// La zona horaria con la que trabaja una empresa española. Los instantes se guardan en UTC, pero el día de un documento es el del
/// reloj de la oficina: a las 00:30 del 1 de enero en Madrid todavía son las 23:30 del 31 de diciembre en UTC (y también en Canarias).
/// Lleva su propia regla de horario de verano para no depender de las zonas horarias que tenga instaladas el servidor.
/// </summary>
public sealed class ZonaHoraria
{
    /// <summary>Península, Baleares, Ceuta y Melilla.</summary>
    public static readonly ZonaHoraria Peninsula = new("Europe/Madrid", 1);

    /// <summary>Canarias: una hora menos, con el cambio de hora en el mismo instante.</summary>
    public static readonly ZonaHoraria Canarias = new("Atlantic/Canary", 0);

    private readonly TimeZoneInfo _zona;

    // La Unión Europea cambia la hora a la 01:00 UTC del último domingo de marzo y del último de octubre.
    private ZonaHoraria(string nombre, int horas)
    {
        Nombre = nombre;
        _zona = TimeZoneInfo.CreateCustomTimeZone(nombre, TimeSpan.FromHours(horas), nombre, nombre, nombre,
        [
            TimeZoneInfo.AdjustmentRule.CreateAdjustmentRule(new DateTime(1996, 1, 1), DateTime.MaxValue.Date, TimeSpan.FromHours(1),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, horas + 1, 0, 0), 3, 5, DayOfWeek.Sunday),
                TimeZoneInfo.TransitionTime.CreateFloatingDateRule(new DateTime(1, 1, 1, horas + 2, 0, 0), 10, 5, DayOfWeek.Sunday)),
        ]);
    }

    /// <summary>Su nombre internacional (IANA), el que entienden los navegadores.</summary>
    public string Nombre { get; }

    /// <summary>La de un domicilio: Canarias si su código postal es de Las Palmas (35) o de Santa Cruz de Tenerife (38), y si no, la península.</summary>
    public static ZonaHoraria De(string? pais, string? codigoPostal)
    {
        var espana = string.IsNullOrWhiteSpace(pais) || string.Equals(pais.Trim(), "ES", StringComparison.OrdinalIgnoreCase);
        var cp = CodigosPostales.Compactar(codigoPostal ?? string.Empty);
        return espana && cp.Length == 5 && cp[..2] is "35" or "38" ? Canarias : Peninsula;
    }

    /// <summary>La fecha y la hora que marca el reloj en un instante.</summary>
    public DateTimeOffset Hora(DateTimeOffset instante) => TimeZoneInfo.ConvertTime(instante, _zona);

    /// <summary>El día en que cae un instante.</summary>
    public DateOnly Dia(DateTimeOffset instante) => DateOnly.FromDateTime(Hora(instante).DateTime);

    /// <summary>El instante, en UTC, en el que empieza un día.</summary>
    public DateTimeOffset Inicio(DateOnly dia)
    {
        if (dia == DateOnly.MinValue)
        {
            return DateTimeOffset.MinValue;
        }

        return Instante(dia, TimeOnly.MinValue);
    }

    /// <summary>El instante, en UTC, en el que el reloj marca una hora de un día.</summary>
    public DateTimeOffset Instante(DateOnly dia, TimeOnly hora)
    {
        var local = dia.ToDateTime(hora);
        return new DateTimeOffset(local, _zona.GetUtcOffset(local)).ToUniversalTime();
    }

    /// <summary>El instante, en UTC, en el que acaba un día y empieza el siguiente.</summary>
    public DateTimeOffset Fin(DateOnly dia) => dia == DateOnly.MaxValue ? DateTimeOffset.MaxValue : Inicio(dia.AddDays(1));

    public override string ToString() => Nombre;
}
