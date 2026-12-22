using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>
/// Nombres que se comparan sin mirar mayúsculas, tildes ni espacios de más, con otras formas de escribirlos («Coca-Cola»,
/// «Coca Cola»). Los usan las marcas y los fabricantes para que un fichero no los duplique.
/// </summary>
public static class NombresConSinonimos
{
    public const int LongitudMaximaSinonimos = 300;

    private static readonly char[] Separadores = [',', ';'];

    /// <summary>El nombre como se compara.</summary>
    public static string Clave(string? texto) =>
        string.Join(' ', TextoPlano.SinAcentos(texto).ToUpperInvariant().Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>El nombre sin espacios de más; null si no hay nada escrito.</summary>
    public static string? Limpiar(string? texto)
    {
        var limpio = string.Join(' ', (texto ?? string.Empty).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return limpio.Length == 0 ? null : limpio;
    }

    /// <summary>Las otras formas de escribirlo, separadas por comas, sin repetidas ni la que ya es el nombre.</summary>
    public static string? LimpiarSinonimos(string? sinonimos, string nombre)
    {
        var vistas = new HashSet<string>(StringComparer.Ordinal) { Clave(nombre) };
        var formas = Separar(sinonimos).Where(s => vistas.Add(Clave(s))).ToList();
        return formas.Count == 0 ? null : string.Join(", ", formas);
    }

    /// <summary>Todas las claves con las que se reconoce: la del nombre y las de sus otras formas.</summary>
    public static IEnumerable<string> Claves(string nombre, string? sinonimos) => Separados(nombre, sinonimos).Select(Clave);

    /// <summary>El nombre y sus otras formas, una a una.</summary>
    public static IEnumerable<string> Separados(string nombre, string? sinonimos) => Separar(sinonimos).Prepend(nombre);

    /// <summary>Añade una forma más; null si no cabe (se quedan las que había).</summary>
    public static string? Agregar(string? sinonimos, string otro, string nombre)
    {
        var todas = LimpiarSinonimos(string.IsNullOrEmpty(sinonimos) ? otro : $"{sinonimos}, {otro}", nombre);
        return todas is { Length: > LongitudMaximaSinonimos } ? sinonimos : todas;
    }

    private static IEnumerable<string> Separar(string? sinonimos) =>
        (sinonimos ?? string.Empty).Split(Separadores, StringSplitOptions.RemoveEmptyEntries).Select(Limpiar).OfType<string>();
}
