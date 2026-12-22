using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Personalizacion.Dominio;

/// <summary>Un campo <b>de serie</b> (viene en la ficha de fábrica) que una empresa puede marcar como obligatorio.</summary>
public sealed record CampoEstandar(string Clave, string Etiqueta);

/// <summary>
/// Catálogo de los campos de serie que cada entidad permite marcar como obligatorios por instalación.
/// No son todos los campos de la ficha: solo los que de fábrica son opcionales y que un cliente puede
/// querer exigir (p. ej. que el NIF del cliente sea obligatorio en su empresa). Los campos que ya son
/// obligatorios de fábrica (el nombre, el IVA del artículo…) no se listan aquí.
/// </summary>
public static class CamposEstandarCatalogo
{
    private static readonly Dictionary<string, IReadOnlyList<CampoEstandar>> PorEntidadMap =
        new(StringComparer.OrdinalIgnoreCase)
        {
            ["cliente"] =
            [
                new("nif", "NIF / CIF"),
                new("email", "Email"),
                new("tipo", "Tipo (para contabilización)"),
                new("forma_pago", "Forma de pago habitual"),
                new("iban", "IBAN de domiciliación"),
            ],
            ["proveedor"] =
            [
                new("nif", "NIF / CIF"),
                new("email", "Email"),
                new("tipo", "Tipo (para contabilización)"),
                new("forma_pago", "Forma de pago habitual"),
                new("iban", "IBAN"),
            ],
            ["sujeto"] =
            [
                new("identificador", "Identificador fiscal (NIF)"),
            ],
            ["articulo"] =
            [
                new("referencia", "Código / EAN"),
                new("familia", "Familia"),
                new("proveedor", "Proveedor habitual"),
                new("codigo_barras", "Código de barras"),
            ],
            ["familia"] =
            [
                new("codigo", "Código"),
                new("iva_defecto", "IVA por defecto"),
                new("proveedor", "Proveedor habitual"),
                new("margen", "Margen objetivo"),
                new("prefijo", "Prefijo de los artículos"),
            ],
        };

    /// <summary>Los campos de serie que la entidad permite exigir. Vacío si la entidad no tiene ninguno.</summary>
    public static IReadOnlyList<CampoEstandar> PorEntidad(string? entidad)
    {
        var ent = EntidadesPersonalizables.Normalizar(entidad);
        return ent is not null && PorEntidadMap.TryGetValue(ent, out var campos) ? campos : Array.Empty<CampoEstandar>();
    }

    /// <summary>La etiqueta de un campo de serie, o la propia clave si no se reconoce.</summary>
    public static string Etiqueta(string entidad, string clave) =>
        PorEntidad(entidad).FirstOrDefault(c => string.Equals(c.Clave, clave, StringComparison.OrdinalIgnoreCase))?.Etiqueta ?? clave;

    public static bool EsValido(string? entidad, string? clave) =>
        !string.IsNullOrWhiteSpace(clave) && PorEntidad(entidad).Any(c => string.Equals(c.Clave, clave, StringComparison.OrdinalIgnoreCase));
}

/// <summary>
/// Overlay de una empresa sobre un campo <b>de serie</b>: si en esta instalación ese campo es obligatorio.
/// Solo se guardan las desviaciones (un campo marcado obligatorio); lo que no tiene regla sigue opcional.
/// </summary>
public sealed class ReglaCampoEstandar : RaizAgregadoEmpresa<Guid>
{
    private ReglaCampoEstandar(Guid id)
        : base(id, Guid.Empty)
    {
        Entidad = null!;
        Clave = null!;
    }

    private ReglaCampoEstandar(Guid id, Guid empresaId, string entidad, string clave, bool obligatorio, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        Entidad = entidad;
        Clave = clave;
        Obligatorio = obligatorio;
        ActualizadoEn = ahora;
    }

    /// <summary>Entidad del campo (clave del catálogo, p. ej. «cliente»).</summary>
    public string Entidad { get; private set; }

    /// <summary>Clave del campo de serie (p. ej. «nif»).</summary>
    public string Clave { get; private set; }

    /// <summary>Si en esta empresa el campo es obligatorio.</summary>
    public bool Obligatorio { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<ReglaCampoEstandar> Crear(Guid empresaId, string? entidad, string? clave, bool obligatorio, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var ent = EntidadesPersonalizables.Normalizar(entidad);
        if (ent is null)
        {
            return Resultado.Fallo<ReglaCampoEstandar>(Error.Validacion("campo_estandar.entidad_invalida", "La entidad no admite campos de serie configurables."));
        }

        if (!CamposEstandarCatalogo.EsValido(ent, clave))
        {
            return Resultado.Fallo<ReglaCampoEstandar>(Error.Validacion("campo_estandar.clave_invalida", "Ese campo de serie no se puede configurar en esta entidad."));
        }

        return Resultado.Ok(new ReglaCampoEstandar(Guid.NewGuid(), empresaId, ent, clave!.Trim().ToLowerInvariant(), obligatorio, reloj.AhoraUtc));
    }

    public void Establecer(bool obligatorio, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Obligatorio = obligatorio;
        ActualizadoEn = reloj.AhoraUtc;
    }
}
