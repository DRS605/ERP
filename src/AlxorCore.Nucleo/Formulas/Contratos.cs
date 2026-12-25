using System.Globalization;

namespace AlxorCore.Nucleo.Formulas;

/// <summary>De qué clase es un valor en una fórmula.</summary>
public enum TipoValor
{
    Numero = 1,
    Texto = 2,
    Fecha = 3,
    Logico = 4,
}

/// <summary>Cómo se escribe un valor cuando no se dice otra cosa.</summary>
public enum FormatoValor
{
    Texto = 1,

    /// <summary>Con los decimales que tenga, hasta cuatro.</summary>
    Numero = 2,

    /// <summary>Con dos decimales y la moneda del documento.</summary>
    Importe = 3,

    /// <summary>De dos a seis decimales, sin moneda.</summary>
    Precio = 4,

    /// <summary>Con los decimales que tenga, hasta tres.</summary>
    Cantidad = 5,

    Porcentaje = 6,

    Entero = 7,

    Fecha = 8,

    /// <summary>«Sí» o «No».</summary>
    Logico = 9,

    /// <summary>Con dos decimales y sin moneda.</summary>
    Decimales = 10,
}

/// <summary>Un dato que se puede usar en una fórmula.</summary>
/// <param name="Clave">Como se escribe en ella: «Cliente.Nombre», «Linea.Cantidad».</param>
/// <param name="Nombre">Como se enseña a quien lo busca.</param>
/// <param name="Fila">De qué tabla del documento es («Linea», «Vencimiento»…). Null = del documento entero.</param>
public sealed record CampoFormula(string Clave, string Nombre, FormatoValor Formato, string? Fila = null)
{
    public TipoValor Tipo => Formatos.TipoDe(Formato);
}

/// <summary>Los datos que admite una fórmula. Se buscan sin distinguir mayúsculas ni tildes.</summary>
public interface IDiccionarioFormula
{
    CampoFormula? Buscar(string clave);
}

/// <summary>De dónde salen los valores al calcular.</summary>
public interface IDatosFormula
{
    /// <summary>El valor de un campo: <see cref="decimal"/>, <see cref="string"/>, <see cref="DateOnly"/> o <see cref="bool"/>. Null = no tiene.</summary>
    object? Leer(CampoFormula campo);

    /// <summary>Las filas de una tabla del documento. Cada una lee también los campos del documento.</summary>
    IReadOnlyList<IDatosFormula> Filas(string tabla);
}

/// <summary>Cómo se escriben los valores en el idioma del documento.</summary>
public interface IIdiomaFormula
{
    NumberFormatInfo Numeros { get; }

    DateOnly Hoy { get; }

    string Escribir(object? valor, FormatoValor formato);

    /// <param name="mes">De 1 a 12.</param>
    string Mes(int mes);

    string Dia(DayOfWeek dia);
}

public static class Formatos
{
    public static TipoValor TipoDe(FormatoValor formato) => formato switch
    {
        FormatoValor.Texto => TipoValor.Texto,
        FormatoValor.Fecha => TipoValor.Fecha,
        FormatoValor.Logico => TipoValor.Logico,
        _ => TipoValor.Numero,
    };
}
