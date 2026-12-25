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

    /// <summary>Decimales con que se guardan los precios del artículo y de las tarifas.</summary>
    public const int DecimalesPrecio = 4;

    /// <summary>
    /// Decimales del precio de una línea de documento, que es el de una unidad: un precio por caja, por miles o con el IVA incluido,
    /// repartido entre sus unidades, no cabe en cuatro.
    /// </summary>
    public const int DecimalesPrecioLinea = 6;

    /// <summary>Redondea un importe a 2 decimales (mitad hacia arriba).</summary>
    public static decimal Dos(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);

    /// <summary>La parte de un importe que le toca a uno según lo que pesa cada uno, a dos decimales. Entre todas suman justo el importe redondeado. Si no pesa ninguno, a partes iguales.</summary>
    /// <param name="puesto">El de quien se quiere saber, desde cero.</param>
    public static decimal Parte(decimal importe, IReadOnlyList<decimal> pesos, int puesto)
    {
        ArgumentNullException.ThrowIfNull(pesos);
        var total = pesos.Sum();
        return Hasta(puesto + 1) - Hasta(puesto);

        decimal Hasta(int cuantos) => Dos(total == 0m ? importe * cuantos / pesos.Count : importe * pesos.Take(cuantos).Sum() / total);
    }

    /// <summary>
    /// Redondea el precio de un artículo o de una tarifa a <see cref="DecimalesPrecio"/> decimales (mitad hacia arriba). Sus
    /// columnas son <c>numeric(14,4)</c>: redondear aquí deja en memoria lo mismo que se guarda,
    /// y los importes (base, cuota, total) se siguen redondeando a 2 con <see cref="Dos"/>.
    /// </summary>
    public static decimal Precio(decimal valor) => Math.Round(valor, DecimalesPrecio, MidpointRounding.AwayFromZero);

    /// <summary>Redondea el precio de una línea de documento a <see cref="DecimalesPrecioLinea"/> decimales, los de su columna <c>numeric(18,6)</c>.</summary>
    public static decimal PrecioLinea(decimal valor) => Math.Round(valor, DecimalesPrecioLinea, MidpointRounding.AwayFromZero);

    /// <summary>Formatea un importe con 2 decimales y coma decimal (formato español).</summary>
    public static string Formatear(decimal valor) => Dos(valor).ToString("N2", FormatoEspanol);

    /// <summary>
    /// Formatea un precio unitario con 2 decimales como mínimo y hasta 6 si los tiene (10,50 · 0,1234 · 1,041667),
    /// para que el documento impreso muestre el precio que se aplicó, no uno redondeado.
    /// </summary>
    public static string FormatearPrecio(decimal valor) => PrecioLinea(valor).ToString("#,##0.00####", FormatoEspanol);

    /// <summary>Formatea un porcentaje u otra cantidad con los decimales que tenga, hasta dos, y coma decimal (30 · 33,5 · 12,25).</summary>
    public static string FormatearCompacto(decimal valor) => Dos(valor).ToString("#,##0.##", FormatoEspanol);

    /// <summary>Una cantidad con los decimales que tenga, hasta tres, y coma decimal, para decirla en un mensaje (1.200 · 0,125).</summary>
    public static string EnEspanol(this decimal cantidad) => cantidad.ToString("#,##0.###", FormatoEspanol);
}
