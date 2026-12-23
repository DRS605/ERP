using AlxorCore.Nucleo.Multiempresa;

namespace AlxorCore.Nucleo.Tiempo;

/// <summary>
/// Abstracción del tiempo actual. Inyectarla (en lugar de usar el reloj de la máquina directamente) mantiene el dominio determinista
/// y testeable, y hace que «hoy» sea el día de la empresa y no el de Greenwich.
/// </summary>
public interface IReloj
{
    /// <summary>Instante actual en UTC: es lo que se guarda (cuándo se creó, se cambió, caduca…).</summary>
    DateTimeOffset AhoraUtc { get; }

    /// <summary>La zona horaria de la empresa activa.</summary>
    ZonaHoraria Zona => ZonaHoraria.Peninsula;

    /// <summary>La fecha y la hora que marca ahora el reloj de la empresa, con su huso: lo que se imprime y se declara.</summary>
    DateTimeOffset Ahora => Zona.Hora(AhoraUtc);

    /// <summary>El día de hoy en la empresa: la fecha de los documentos, las vigencias y los vencimientos.</summary>
    DateOnly Hoy => Zona.Dia(AhoraUtc);
}

public static class FechasDelReloj
{
    /// <summary>La fecha de algo que ya ha pasado: la que se dice, sin pasar de hoy; hoy si no se dice.</summary>
    public static DateOnly NoFutura(this IReloj reloj, DateOnly? fecha)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var hoy = reloj.Hoy;
        return fecha is { } dia && dia < hoy ? dia : hoy;
    }
}

/// <summary>
/// Reloj del sistema con la hora peninsular, para lo que no pertenece a una empresa: los procesos en segundo plano que las recorren
/// todas. Dentro de una empresa se usa <see cref="RelojEmpresa"/>.
/// </summary>
public sealed class RelojSistema : IReloj
{
    public DateTimeOffset AhoraUtc => DateTimeOffset.UtcNow;
}

/// <summary>Reloj del sistema con la zona horaria de la empresa activa: la península, o Canarias si su domicilio está allí.</summary>
public sealed class RelojEmpresa : IReloj
{
    private readonly IContextoEmpresa _contexto;

    public RelojEmpresa(IContextoEmpresa contexto) => _contexto = contexto;

    public DateTimeOffset AhoraUtc => DateTimeOffset.UtcNow;

    public ZonaHoraria Zona => _contexto.Zona;
}
