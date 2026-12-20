using System.Globalization;

namespace AlxorCore.Nucleo.Comun;

/// <summary>
/// Redondeo monetario. En facturación se redondea a 2 decimales con la regla "mitad hacia arriba"
/// (<see cref="MidpointRounding.AwayFromZero"/>), habitual en el cálculo de impuestos en España.
/// </summary>
public static class Redondeo
{
    // Formato español (coma decimal, punto de miles) definido de forma explícita para no depender
    // de que la cultura es-ES esté instalada (la app se ejecuta en modo de globalización invariante).
    private static readonly NumberFormatInfo FormatoEspanol = new()
    {
        NumberDecimalSeparator = ",",
        NumberGroupSeparator = ".",
        NumberDecimalDigits = 2,
    };

    /// <summary>Decimales con que se guardan los precios unitarios (artículo, tarifa y líneas de documento).</summary>
    public const int DecimalesPrecio = 4;

    /// <summary>Redondea un importe a 2 decimales (mitad hacia arriba).</summary>
    public static decimal Dos(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);

    /// <summary>
    /// Redondea un precio unitario a <see cref="DecimalesPrecio"/> decimales (mitad hacia arriba). Las
    /// columnas de precio son <c>numeric(14,4)</c>: redondear aquí deja en memoria lo mismo que se guarda,
    /// y los importes (base, cuota, total) se siguen redondeando a 2 con <see cref="Dos"/>.
    /// </summary>
    public static decimal Precio(decimal valor) => Math.Round(valor, DecimalesPrecio, MidpointRounding.AwayFromZero);

    /// <summary>Formatea un importe con 2 decimales y coma decimal (formato español).</summary>
    public static string Formatear(decimal valor) => Dos(valor).ToString("N2", FormatoEspanol);

    /// <summary>
    /// Formatea un precio unitario con 2 decimales como mínimo y hasta 4 si los tiene (10,50 · 0,1234),
    /// para que el documento impreso muestre el precio que se aplicó, no uno redondeado.
    /// </summary>
    public static string FormatearPrecio(decimal valor) => Precio(valor).ToString("#,##0.00##", FormatoEspanol);

    /// <summary>Formatea un porcentaje u otra cantidad con los decimales que tenga, hasta dos, y coma decimal (30 · 33,5 · 12,25).</summary>
    public static string FormatearCompacto(decimal valor) => Dos(valor).ToString("#,##0.##", FormatoEspanol);
}
