using System.Text.Json;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace AlxorCore.Persistencia;

/// <summary>
/// Conversión de una lista de registros inmutables a una columna <c>jsonb</c>: para detalles que se leen y escriben siempre
/// enteros con su documento y no se consultan sueltos.
/// </summary>
public static class ConversionJson
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web);

    public static ValueConverter<IReadOnlyList<T>, string> Lista<T>() =>
        new(v => JsonSerializer.Serialize(v, Opciones), v => Leer<T>(v));

    /// <summary>Un registro inmutable entero, que se pone una vez y no se cambia. Una columna nula es null: EF no la convierte.</summary>
    public static ValueConverter<T?, string> Objeto<T>()
        where T : class =>
        new(v => JsonSerializer.Serialize(v, Opciones), v => JsonSerializer.Deserialize<T>(v, Opciones));

    /// <summary>Compara por contenido: sin él, EF no vería que la lista ha cambiado (o la guardaría siempre).</summary>
    public static ValueComparer<IReadOnlyList<T>> ComparadorLista<T>() =>
        new((a, b) => ReferenceEquals(a, b) || (a != null && b != null && a.SequenceEqual(b)),
            v => v.Aggregate(0, (h, x) => HashCode.Combine(h, x)),
            v => v.ToList());

    /// <summary>Textos por su clave: el nombre de un maestro en cada idioma.</summary>
    public static ValueConverter<IReadOnlyDictionary<string, string>, string> Textos() =>
        new(v => JsonSerializer.Serialize(v, Opciones), v => LeerTextos(v));

    public static ValueComparer<IReadOnlyDictionary<string, string>> ComparadorTextos() =>
        new((a, b) => ReferenceEquals(a, b) || (a != null && b != null && a.Count == b.Count && !a.Except(b).Any()),
            v => v.Aggregate(0, (h, x) => h ^ HashCode.Combine(x.Key, x.Value)),
            v => new Dictionary<string, string>(v));

    private static Dictionary<string, string> LeerTextos(string json) => JsonSerializer.Deserialize<Dictionary<string, string>>(json, Opciones) ?? [];

    private static List<T> Leer<T>(string json) => JsonSerializer.Deserialize<List<T>>(json, Opciones) ?? [];
}
