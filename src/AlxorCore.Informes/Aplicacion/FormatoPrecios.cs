using System.Globalization;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Cómo se escriben los precios en los impresos y en las hojas de cálculo, y lo que comparten los informes de precios.</summary>
internal static class FormatoPrecios
{
    public const string SinFamilia = "Sin familia";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    /// <summary>Con dos decimales, o con los que tenga hasta cuatro.</summary>
    public static string Precio(decimal n) => n.ToString("0.00##", Inv).Replace('.', ',');

    public static string Cantidad(decimal n) => n.ToString("0.####", Inv).Replace('.', ',');

    /// <summary>Para una hoja de cálculo. Vacío = no hay.</summary>
    public static string Num(decimal? n) => n is { } v ? Cantidad(v) : "";

    /// <summary>«+4,5 %».</summary>
    public static string Porcentaje(decimal n) => (n > 0m ? "+" : "") + n.ToString("0.0", Inv).Replace('.', ',') + " %";

    public static string Fecha(DateOnly? f) => f?.ToString("dd/MM/yyyy", Inv) ?? "";

    /// <summary>A qué se refiere un precio: «ud», «1000 × ud», «USD / caja».</summary>
    public static string PorUnidad(string divisa, decimal precioPor, string unidad) =>
        (divisa == "EUR" ? "" : $"{divisa} / ") + (precioPor == 1m ? unidad : $"{Cantidad(precioPor)} × {unidad}");

    /// <summary>«Menos de 5: », «5 o más: ». Un solo precio para cualquier cantidad no necesita decirlo.</summary>
    public static string Tramo(IReadOnlyList<decimal> desde, int i) =>
        desde[i] > 0m ? $"{Cantidad(desde[i])} o más: " : desde.Count > 1 ? $"Menos de {Cantidad(desde[1])}: " : "";

    /// <summary>Una fila de un CSV con punto y coma.</summary>
    public static string Fila(IEnumerable<string?> celdas) => string.Join(';', celdas.Select(c => Escapar(c ?? "")));

    /// <summary>Una hoja de cálculo entera, en CSV.</summary>
    public static string Csv(string[] cabecera, IEnumerable<string?[]> filas) => string.Join("\r\n", filas.Select(Fila).Prepend(Fila(cabecera))) + "\r\n";

    /// <summary>Una fila de un listado impreso.</summary>
    public static string[] Celdas(params string[] celdas) => celdas;

    public static InformePdfColumna Col(string titulo, float peso) => new(titulo, false, peso);

    public static InformePdfColumna Cifra(string titulo, float? peso = null) => new(titulo, true, peso);

    private static string Escapar(string valor) =>
        valor.Contains(';', StringComparison.Ordinal) || valor.Contains('"', StringComparison.Ordinal) || valor.Contains('\n', StringComparison.Ordinal)
            ? "\"" + valor.Replace("\"", "\"\"", StringComparison.Ordinal) + "\""
            : valor;

    /// <summary>Lo que ha cambiado un precio, en %. Null si no se puede decir.</summary>
    public static decimal? Variacion(decimal? nuevo, decimal? viejo) =>
        nuevo is null || viejo is null or 0m ? null : Math.Round(((nuevo.Value / viejo.Value) - 1m) * 100m, 2, MidpointRounding.AwayFromZero);

    /// <summary>El nombre de un artículo con lo que lo distingue de las demás variantes, si no lo lleva ya.</summary>
    public static string ConVariante(ProductoDto a) =>
        // El nombre que se pone solo a una variante ya lleva sus valores, separados con barras.
        a.ProductoPadreId is null || a.Variante.Length == 0 || a.Nombre.Contains(a.Variante.Replace(" · ", " / ", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase)
            || a.Nombre.Contains(a.Variante, StringComparison.OrdinalIgnoreCase) ? a.Nombre : $"{a.Nombre} · {a.Variante}";

    /// <summary>Para comparar y ordenar sin mayúsculas ni tildes.</summary>
    public static string Plano(string texto) => TextoPlano.SinAcentos(texto.Trim().ToLowerInvariant());

    public static HashSet<Guid> ConSubfamilias(Guid raiz, IReadOnlyList<FamiliaDto> familias)
    {
        var hijas = familias.ToLookup(x => x.PadreId);
        var todas = new HashSet<Guid>();
        var pendientes = new Queue<Guid>([raiz]);
        while (pendientes.TryDequeue(out var id))
        {
            if (todas.Add(id))
            {
                foreach (var hija in hijas[id])
                {
                    pendientes.Enqueue(hija.Id);
                }
            }
        }

        return todas;
    }
}
