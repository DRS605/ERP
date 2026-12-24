using System.Text.Json.Serialization;

namespace AlxorCore.Facturacion.Dominio;

/// <param name="Espanol">Como se llama en el catálogo.</param>
public sealed record NombreTraducido(string Espanol, string Traducido);

/// <summary>
/// Los nombres de un documento en el idioma del cliente. La factura guarda el suyo al emitirse: una copia dice lo mismo aunque después cambie el catálogo.
/// </summary>
/// <param name="Articulos">Por artículo.</param>
/// <param name="Textos">Lo que no es un artículo (la forma de pago, un cargo), por cómo está escrito en el documento.</param>
public sealed record GlosarioDocumento(IReadOnlyDictionary<Guid, NombreTraducido> Articulos, IReadOnlyDictionary<string, string> Textos)
{
    public static readonly GlosarioDocumento Vacio = new(new Dictionary<Guid, NombreTraducido>(), new Dictionary<string, string>());

    [JsonIgnore]
    public bool EstaVacio => Articulos.Count == 0 && Textos.Count == 0;

    /// <summary>
    /// La descripción de una línea: se cambia el nombre del artículo si empieza por él, y se deja lo que se haya escrito detrás («Naranja navel calibre 3»
    /// es «Navel orange calibre 3»). Si no empieza por él, la escribió alguien a mano y sale como está.
    /// </summary>
    /// <param name="productoId">Null = no es un artículo del catálogo: es un cargo o lo escribió alguien.</param>
    public string Descripcion(Guid? productoId, string descripcion)
    {
        ArgumentNullException.ThrowIfNull(descripcion);
        if (productoId is not { } id || !Articulos.TryGetValue(id, out var nombre))
        {
            return productoId is null ? Texto(descripcion)! : descripcion;
        }

        var empieza = descripcion.StartsWith(nombre.Espanol, StringComparison.OrdinalIgnoreCase)
            && (descripcion.Length == nombre.Espanol.Length || !char.IsLetterOrDigit(descripcion[nombre.Espanol.Length]));
        return empieza ? nombre.Traducido + descripcion[nombre.Espanol.Length..] : descripcion;
    }

    public string? Texto(string? espanol) => espanol is not null && Textos.TryGetValue(espanol, out var traducido) ? traducido : espanol;

    /// <summary>Lo que lleva un kit.</summary>
    public KitDeLinea? Kit(KitDeLinea? kit) =>
        kit is null ? null : kit with { Componentes = kit.Componentes.Select(c => c with { Descripcion = Descripcion(c.ProductoId, c.Descripcion) }).ToList() };
}
