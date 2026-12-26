using System.Text;
using System.Text.RegularExpressions;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Reconoce en el documento de un proveedor los albaranes y pedidos que factura: por los números que cita o por su importe.</summary>
internal static partial class CasacionDeRecibida
{
    /// <summary>Los céntimos que pueden bailar entre la suma de los documentos y la base de la factura.</summary>
    internal const decimal Margen = 0.05m;

    /// <summary>Con más documentos, el importe coincide por casualidad con demasiadas combinaciones.</summary>
    private const int MaximoACombinar = 14;

    internal static bool Coincide(decimal a, decimal b) => Math.Abs(a - b) <= Margen;

    /// <summary>Si un texto cita ese número de documento, aunque lo escriba con otros separadores o sin los ceros de la izquierda.</summary>
    internal static bool Cita(string texto, string? numero) => Patron(numero) is { } patron && Regex.IsMatch(texto, patron, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));

    /// <summary>Si dos números de documento son el mismo, escritos con otros separadores o sin los ceros de la izquierda. Vale para los que la factura electrónica declara como suyos, por cortos que sean.</summary>
    internal static bool EsElMismo(string a, string? b)
    {
        var (uno, otro) = (Clave(a), Clave(b));
        return uno.Length > 0 && string.Equals(uno, otro, StringComparison.OrdinalIgnoreCase);

        static string Clave(string? numero) => string.Join('-', Trozos().Matches(TextoPlano.SinAcentos(numero ?? string.Empty)).Select(m => m.Value.TrimStart('0') is { Length: > 0 } t ? t : m.Value));
    }

    /// <summary>Null si es demasiado corto o corriente para reconocerlo: aparecería en cualquier factura.</summary>
    private static string? Patron(string? numero)
    {
        var trozos = Trozos().Matches(TextoPlano.SinAcentos(numero ?? string.Empty)).Select(m => m.Value).ToList();
        var letras = string.Concat(trozos);
        if (letras.Length < 3 || !letras.Any(char.IsAsciiDigit)
            || (letras.All(char.IsAsciiDigit) && (letras.Length < 4 || (letras.Length == 4 && letras.StartsWith("20", StringComparison.Ordinal)))))
        {
            return null;
        }

        var patron = new StringBuilder(@"(?<![\p{L}\d])(?<!\d[.,])");
        for (var i = 0; i < trozos.Count; i++)
        {
            var trozo = trozos[i];
            var sinCeros = trozo.TrimStart('0');
            patron.Append(i == 0 ? string.Empty : @"[\s\-/._]*").Append(char.IsAsciiDigit(trozo[0]) && sinCeros.Length > 0 ? "0*" + sinCeros : Regex.Escape(trozo));
        }

        return patron.Append(@"(?![\p{L}\d]|[.,]\d)").ToString();
    }

    /// <summary>
    /// Los documentos que suman ese importe: uno solo, todos o la única combinación posible. Vacío si no hay ninguna o si hay varias.
    /// </summary>
    /// <param name="varias">El importe se puede formar de más de una manera.</param>
    internal static IReadOnlyList<T> QueSuman<T>(IReadOnlyList<T> documentos, Func<T, decimal> importe, decimal total, out bool varias)
    {
        varias = false;
        var solos = documentos.Where(d => Coincide(importe(d), total)).ToList();
        if (solos.Count > 0)
        {
            varias = solos.Count > 1;
            return varias ? [] : solos;
        }

        if (documentos.Count < 2 || Coincide(documentos.Sum(importe), total))
        {
            return documentos.Count < 2 ? [] : documentos;
        }

        if (documentos.Count > MaximoACombinar)
        {
            return [];
        }

        var importes = documentos.Select(importe).ToArray();
        var encontrada = 0;
        for (var cuales = 1; cuales < 1 << importes.Length; cuales++)
        {
            var suma = 0m;
            for (var i = 0; i < importes.Length; i++)
            {
                suma += (cuales & (1 << i)) == 0 ? 0m : importes[i];
            }

            if (!Coincide(suma, total))
            {
                continue;
            }

            if (encontrada != 0)
            {
                varias = true;
                return [];
            }

            encontrada = cuales;
        }

        return encontrada == 0 ? [] : documentos.Where((_, i) => (encontrada & (1 << i)) != 0).ToList();
    }

    [GeneratedRegex(@"\d+|\p{L}+", RegexOptions.CultureInvariant)]
    private static partial Regex Trozos();
}
