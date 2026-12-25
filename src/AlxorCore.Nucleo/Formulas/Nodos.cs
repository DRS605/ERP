using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Nucleo.Formulas;

/// <summary>Con qué se calcula: los datos de la fila o del documento, el idioma y lo que ya se ha resumido, que vale lo mismo en todas las filas.</summary>
internal sealed record Calculo(IDatosFormula Datos, IIdiomaFormula Idioma, Dictionary<Nodo, object?> Resumidos)
{
    public string Texto(Nodo nodo) => nodo.Calcular(this) switch
    {
        null => string.Empty,
        string texto => texto,
        var valor => Idioma.Escribir(valor, nodo.Formato),
    };
}

/// <summary>Una parte de una fórmula ya comprobada: se sabe qué da antes de calcularla.</summary>
internal abstract class Nodo(FormatoValor formato)
{
    /// <summary>Cómo se escribe lo que da.</summary>
    public FormatoValor Formato { get; } = formato;

    public TipoValor Tipo => Formatos.TipoDe(Formato);

    public abstract object? Calcular(Calculo c);
}

internal sealed class Constante(object valor, FormatoValor formato) : Nodo(formato)
{
    public object Valor { get; } = valor;

    public override object? Calcular(Calculo c) => Valor;
}

internal sealed class Campo(CampoFormula campo) : Nodo(campo.Formato)
{
    public CampoFormula Dato { get; } = campo;

    public override object? Calcular(Calculo c) => c.Datos.Leer(Dato);
}

internal sealed class Calculado(FormatoValor formato, Func<Calculo, object?> como) : Nodo(formato)
{
    public override object? Calcular(Calculo c) => como(c);
}

/// <summary>Lo que resume las filas de una tabla. Da lo mismo desde todas, así que se calcula una vez.</summary>
internal sealed class Resumen(FormatoValor formato, string tabla, Func<IReadOnlyList<Calculo>, object?> como) : Nodo(formato)
{
    public override object? Calcular(Calculo c)
    {
        if (!c.Resumidos.TryGetValue(this, out var valor))
        {
            c.Resumidos[this] = valor = como(c.Datos.Filas(tabla).Select(f => c with { Datos = f }).ToList());
        }

        return valor;
    }
}

/// <summary>Las operaciones con signo. Lo que está vacío suma cero, y multiplicado o dividido sigue vacío.</summary>
internal static class Operaciones
{
    public static Nodo Sumar(Nodo a, string signo, Nodo b, Func<string, Exception> mal)
    {
        var resta = signo == "-";
        if (a.Tipo == TipoValor.Fecha && b.Tipo == TipoValor.Numero)
        {
            return new Calculado(FormatoValor.Fecha, c => a.Calcular(c) is DateOnly dia ? MasDias(dia, b.Calcular(c) is decimal n ? resta ? -n : n : 0m) : null);
        }

        if (resta && a.Tipo == TipoValor.Fecha && b.Tipo == TipoValor.Fecha)
        {
            return new Calculado(FormatoValor.Entero, c => a.Calcular(c) is DateOnly uno && b.Calcular(c) is DateOnly otro ? (decimal)(uno.DayNumber - otro.DayNumber) : null);
        }

        if (a.Tipo != TipoValor.Numero || b.Tipo != TipoValor.Numero)
        {
            throw mal(resta ? "Solo se restan números o fechas" : "Solo se suman números: los textos se unen con &");
        }

        return new Calculado(DeSuma(a, b), c => (a.Calcular(c), b.Calcular(c)) switch
        {
            (null, null) => null,
            (var x, var y) => Cuenta(() => resta ? (x as decimal? ?? 0m) - (y as decimal? ?? 0m) : (x as decimal? ?? 0m) + (y as decimal? ?? 0m)),
        });
    }

    public static Nodo Multiplicar(Nodo a, string signo, Nodo b, Func<string, Exception> mal)
    {
        if (a.Tipo != TipoValor.Numero || b.Tipo != TipoValor.Numero)
        {
            throw mal(signo == "*" ? "Solo se multiplican números" : "Solo se dividen números");
        }

        var divide = signo == "/";
        return new Calculado(divide ? DeDivision(a, b) : DeProducto(a, b), c => a.Calcular(c) is decimal x && b.Calcular(c) is decimal y
            ? divide ? y == 0m ? null : Cuenta(() => x / y) : Cuenta(() => x * y) : null);
    }

    public static Nodo Unir(Nodo a, Nodo b) => new Calculado(FormatoValor.Texto, c => c.Texto(a) + c.Texto(b));

    public static Nodo Comparar(Nodo a, string signo, Nodo b, Func<string, Exception> mal)
    {
        if (a.Tipo != b.Tipo)
        {
            throw mal("Solo se comparan valores de la misma clase: dos números, dos textos o dos fechas");
        }

        if (a.Tipo == TipoValor.Logico && signo is not ("=" or "<>"))
        {
            throw mal("Un valor de sí o no solo se compara con = o <>");
        }

        return new Calculado(FormatoValor.Logico, c => Compara(a.Tipo, a.Calcular(c), b.Calcular(c)) is { } orden ? signo switch
        {
            "=" => orden == 0,
            "<>" => orden != 0,
            "<" => orden < 0,
            "<=" => orden <= 0,
            ">" => orden > 0,
            _ => orden >= 0,
        }
        : signo == "<>");
    }

    /// <summary>Negativo si el primero es menor. Null = falta una fecha, que no es ni mayor ni menor.</summary>
    internal static int? Compara(TipoValor tipo, object? a, object? b) => tipo switch
    {
        TipoValor.Numero => (a as decimal? ?? 0m).CompareTo(b as decimal? ?? 0m),
        TipoValor.Texto => string.Compare(TextoPlano.SinAcentos(a as string).Trim(), TextoPlano.SinAcentos(b as string).Trim(), StringComparison.OrdinalIgnoreCase),
        TipoValor.Fecha => (a, b) switch
        {
            (null, null) => 0,
            (DateOnly uno, DateOnly otro) => uno.CompareTo(otro),
            _ => null,
        },
        _ => (a is true).CompareTo(b is true),
    };

    /// <summary>Un resultado que no cabe se queda vacío.</summary>
    internal static object? Cuenta(Func<decimal> como)
    {
        try
        {
            return como();
        }
        catch (OverflowException)
        {
            return null;
        }
    }

    internal static object? MasDias(DateOnly dia, decimal dias)
    {
        var destino = dia.DayNumber + decimal.Truncate(dias);
        return destino < DateOnly.MinValue.DayNumber || destino > DateOnly.MaxValue.DayNumber ? null : DateOnly.FromDayNumber((int)destino);
    }

    // Un número escrito en la fórmula no cambia cómo se escribe lo demás: el doble de un importe es un importe.
    private static FormatoValor DeSuma(Nodo a, Nodo b) =>
        a.Formato == b.Formato || b is Constante ? a.Formato : a is Constante ? b.Formato
        : EsDinero(a) && EsDinero(b) ? FormatoValor.Importe : EsDinero(a) ? a.Formato : EsDinero(b) ? b.Formato : FormatoValor.Numero;

    private static FormatoValor DeProducto(Nodo a, Nodo b) =>
        a is Constante && b is not Constante ? b.Formato : b is Constante ? a.Formato
        : EsDinero(a) || EsDinero(b) ? FormatoValor.Importe
        : a.Formato == FormatoValor.Cantidad || b.Formato == FormatoValor.Cantidad ? FormatoValor.Cantidad : FormatoValor.Numero;

    private static FormatoValor DeDivision(Nodo a, Nodo b) =>
        EsDinero(a) && EsDinero(b) ? FormatoValor.Numero : EsDinero(a) ? b is Constante ? a.Formato : FormatoValor.Precio
        : a.Formato is FormatoValor.Cantidad or FormatoValor.Porcentaje && b is Constante ? a.Formato : FormatoValor.Numero;

    private static bool EsDinero(Nodo n) => n.Formato is FormatoValor.Importe or FormatoValor.Precio or FormatoValor.Decimales;
}
