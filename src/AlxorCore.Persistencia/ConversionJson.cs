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

    /// <summary>Compara por contenido: sin él, EF no vería que la lista ha cambiado (o la guardaría siempre).</summary>
    public static ValueComparer<IReadOnlyList<T>> ComparadorLista<T>() =>
        new((a, b) => ReferenceEquals(a, b) || (a != null && b != null && a.SequenceEqual(b)),
            v => v.Aggregate(0, (h, x) => HashCode.Combine(h, x)),
            v => v.ToList());

    private static List<T> Leer<T>(string json) => JsonSerializer.Deserialize<List<T>>(json, Opciones) ?? [];
}
