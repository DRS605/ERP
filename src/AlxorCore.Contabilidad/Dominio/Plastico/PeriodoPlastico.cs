using System.Globalization;

namespace AlxorCore.Contabilidad.Dominio.Plastico;

/// <summary>
/// Un periodo de liquidación del impuesto sobre los envases de plástico: el trimestre o, si la empresa presenta el IVA cada mes, el mes
/// (art. 82.1 de la Ley 7/2022).
/// </summary>
/// <param name="Codigo">Como se escribe en el modelo: 1T a 4T o 1 a 12.</param>
public sealed record PeriodoPlastico
{
    public const int PrimerEjercicio = 2023;

    private PeriodoPlastico(int ejercicio, int numero, bool mensual)
    {
        Ejercicio = ejercicio;
        Numero = numero;
        EsMensual = mensual;
    }

    public int Ejercicio { get; }

    /// <summary>El trimestre (1 a 4) o el mes (1 a 12).</summary>
    public int Numero { get; }

    public bool EsMensual { get; }

    public string Codigo => EsMensual ? Numero.ToString(CultureInfo.InvariantCulture) : $"{Numero}T";

    public DateOnly Desde => new(Ejercicio, EsMensual ? Numero : (Numero * 3) - 2, 1);

    public DateOnly Hasta => Desde.AddMonths(EsMensual ? 1 : 3).AddDays(-1);

    /// <summary>El último del año, en el que se puede pedir la devolución de lo que quede a favor (art. 80.4).</summary>
    public bool EsElUltimoDelAnio => Numero == (EsMensual ? 12 : 4);

    /// <summary>Los veinte primeros días naturales tras acabar el periodo. Si cae en fin de semana, el lunes; los festivos no se tienen en cuenta.</summary>
    public DateOnly FinPlazo => Habil(Hasta.AddDays(20));

    /// <summary>Para domiciliar el pago, los quince primeros.</summary>
    public DateOnly FinDomiciliacion => Habil(Hasta.AddDays(15));

    /// <summary>El libro se envía en el mes siguiente al periodo, y agosto no cuenta (art. 7 de la Orden HFP/1314/2022).</summary>
    public DateOnly FinPlazoLibro
    {
        get
        {
            var mes = Hasta.AddDays(1);
            return Habil((mes.Month == 8 ? mes.AddMonths(2) : mes.AddMonths(1)).AddDays(-1));
        }
    }

    /// <summary>El periodo que se escribe así, o null si no es ninguno o es de antes del impuesto.</summary>
    public static PeriodoPlastico? Leer(int ejercicio, string? codigo)
    {
        var texto = codigo?.Trim().ToUpperInvariant() ?? string.Empty;
        var trimestral = texto.EndsWith('T');
        return ejercicio is >= PrimerEjercicio and <= 9998
            && int.TryParse(trimestral ? texto[..^1] : texto, NumberStyles.None, CultureInfo.InvariantCulture, out var numero) && numero >= 1 && numero <= (trimestral ? 4 : 12)
            ? new PeriodoPlastico(ejercicio, numero, !trimestral)
            : null;
    }

    /// <summary>El periodo en el que cae un día.</summary>
    public static PeriodoPlastico De(DateOnly dia, bool mensual) => new(dia.Year, mensual ? dia.Month : ((dia.Month - 1) / 3) + 1, mensual);

    public override string ToString() => $"{Codigo} de {Ejercicio}";

    private static DateOnly Habil(DateOnly dia) => dia.DayOfWeek switch
    {
        DayOfWeek.Saturday => dia.AddDays(2),
        DayOfWeek.Sunday => dia.AddDays(1),
        _ => dia,
    };
}
