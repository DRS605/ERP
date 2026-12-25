using AlxorCore.Catalogo.Dominio;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>La clave de régimen y la calificación que han de llevar una parte del desglose.</summary>
/// <param name="Parte">Su puesto en el desglose, desde 0.</param>
public sealed record ClaveDeParte(int Parte, string ClaveRegimen, string Calificacion);

/// <summary>Lo que cambia en un registro de alta respecto al que corrige. Lo que va a null queda como estaba.</summary>
/// <param name="Destinatario">El nombre del destinatario.</param>
/// <param name="NoCensado">Su NIF es correcto, pero no consta en el censo de la AEAT.</param>
public sealed record CorreccionRegistro(string? Descripcion = null, string? Destinatario = null, bool? NoCensado = null, IReadOnlyList<ClaveDeParte>? Claves = null);

/// <summary>
/// Corrige lo que declara un registro de alta. Solo lo que no consta en la factura: el importe, el IVA y la identificación del cliente se corrigen con una
/// factura rectificativa (RD 1619/2012, art. 15).
/// </summary>
internal static class CorreccionDeRegistro
{
    /// <summary>Lista L7: el NIF español de quien no está en el censo.</summary>
    public const string TipoNoCensado = "07";

    private const string Espana = "ES";

    public static Resultado<AltaRegistro> Aplicar(AltaRegistro alta, CorreccionRegistro correccion)
    {
        var destinatario = alta.Destinatario;
        if (destinatario is not null)
        {
            if (!string.IsNullOrWhiteSpace(correccion.Destinatario))
            {
                destinatario = destinatario with { Nombre = ContenidoRegistro.Nombre(correccion.Destinatario) };
            }

            destinatario = (correccion.NoCensado, destinatario) switch
            {
                (true, { Nif: { } nif }) => destinatario with { Nif = null, Pais = Espana, TipoId = TipoNoCensado, Numero = nif },
                (false, { TipoId: TipoNoCensado, Numero: { } nif }) => destinatario with { Nif = nif, Pais = null, TipoId = null, Numero = null },
                _ => destinatario,
            };
        }

        var desglose = alta.Desglose.ToList();
        foreach (var c in correccion.Claves ?? [])
        {
            if (c.Parte < 0 || c.Parte >= desglose.Count)
            {
                return No("verifactu.parte", "El desglose del registro no tiene esa línea.");
            }

            var (regimen, calificacion) = (c.ClaveRegimen?.Trim() ?? string.Empty, c.Calificacion?.Trim().ToUpperInvariant() ?? string.Empty);
            if ((desglose[c.Parte].Impuesto == "03" ? ClavesDeclaracion.RegimenesIgic : ClavesDeclaracion.Regimenes).All(x => x.Codigo != regimen) || ClavesDeclaracion.Calificaciones.All(x => x.Codigo != calificacion))
            {
                return No("verifactu.clave", $"La clave «{regimen} · {calificacion}» no existe.");
            }

            if (Reclasificar(desglose[c.Parte], regimen, calificacion) is not { } parte)
            {
                return No("verifactu.requiere_rectificativa", $"La factura repercute impuesto en esa operación: declararla como {calificacion} requiere una factura rectificativa.");
            }

            desglose[c.Parte] = parte;
        }

        return Resultado.Ok(alta with
        {
            Descripcion = string.IsNullOrWhiteSpace(correccion.Descripcion) ? alta.Descripcion : ContenidoRegistro.Texto(correccion.Descripcion),
            Destinatario = destinatario,
            Desglose = Juntar(desglose),
        });
    }

    /// <summary>La misma parte con otra clave. Null si cambia lo que se ha cobrado al cliente.</summary>
    private static DetalleDesglose? Reclasificar(DetalleDesglose d, string regimen, string calificacion) => calificacion switch
    {
        "S1" => d with { ClaveRegimen = regimen, Calificacion = calificacion, Tipo = d.Tipo ?? 0m, Cuota = d.Cuota ?? 0m },
        _ when (d.Cuota ?? 0m) != 0m || (d.CuotaRecargo ?? 0m) != 0m => null,
        "S2" => d with { ClaveRegimen = regimen, Calificacion = calificacion, Tipo = 0m, Cuota = 0m, TipoRecargo = null, CuotaRecargo = null },
        _ => d with { ClaveRegimen = regimen, Calificacion = calificacion, Tipo = null, Cuota = null, TipoRecargo = null, CuotaRecargo = null },
    };

    /// <summary>Dos partes que han quedado con la misma clave y el mismo tipo son una.</summary>
    private static List<DetalleDesglose> Juntar(IReadOnlyList<DetalleDesglose> partes) => partes
        .GroupBy(d => (d.Impuesto, d.ClaveRegimen, d.Calificacion, d.Tipo, d.TipoRecargo))
        .Select(g => g.First() with { Base = g.Sum(d => d.Base), Cuota = g.Key.Tipo is null ? null : g.Sum(d => d.Cuota ?? 0m), CuotaRecargo = g.Key.TipoRecargo is null ? null : g.Sum(d => d.CuotaRecargo ?? 0m) })
        .ToList();

    private static Resultado<AltaRegistro> No(string codigo, string mensaje) => Resultado.Fallo<AltaRegistro>(Error.Validacion(codigo, mensaje));
}
