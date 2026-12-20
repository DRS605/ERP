using System.Globalization;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Organizacion.Dominio;

/// <summary>
/// <b>Parámetro de codificación</b> de un maestro: define la <b>longitud fija</b> a la que se rellenan
/// con ceros a la izquierda los códigos autonumerados de una entidad (cliente, proveedor, agricultor…).
/// Pertenece al grupo, porque el código de esas entidades es único por grupo. Longitud 0 = sin relleno
/// (el código es el número tal cual). Es el primer bloque de la sección de parámetros de la instalación.
/// </summary>
public sealed class ParametroCodificacion : RaizAgregadoGrupo<Guid>
{
    /// <summary>Longitud máxima admitida para el relleno (coincide con el tamaño de columna del código de tercero).</summary>
    public const int LongitudMaxima = 12;

    /// <summary>Longitud máxima del prefijo. Prefijo + relleno no deben superar <see cref="LongitudMaxima"/>.</summary>
    public const int PrefijoMaximo = 6;

    /// <summary>Entidades cuyo código autonumerado admite longitud fija.</summary>
    public static readonly IReadOnlyList<string> EntidadesValidas = new[] { "cliente", "proveedor", "agricultor", "comercial" };

    private ParametroCodificacion(Guid id)
        : base(id, Guid.Empty)
    {
        Entidad = null!;
        Prefijo = string.Empty;
    }

    private ParametroCodificacion(Guid id, Guid grupoId, string entidad, int longitud, string prefijo, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Entidad = entidad;
        Longitud = longitud;
        Prefijo = prefijo;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Clave de la entidad (p. ej. «cliente», «proveedor», «agricultor»).</summary>
    public string Entidad { get; private set; }

    /// <summary>Número de dígitos a los que se rellena el código con ceros a la izquierda. 0 = sin relleno.</summary>
    public int Longitud { get; private set; }

    /// <summary>Prefijo fijo que antecede al número (p. ej. «CLI»). Cadena vacía = sin prefijo.</summary>
    public string Prefijo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<ParametroCodificacion> Crear(Guid grupoId, string? entidad, int longitud, string? prefijo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var clave = Normalizar(entidad);
        if (clave is null)
        {
            return Resultado.Fallo<ParametroCodificacion>(Error.Validacion("parametro.entidad_invalida", "La entidad del parámetro de codificación no es válida."));
        }

        var validado = ValidarLongitudPrefijo(longitud, prefijo);
        if (validado.EsFallo)
        {
            return Resultado.Fallo<ParametroCodificacion>(validado.Error);
        }

        return Resultado.Ok(new ParametroCodificacion(Guid.NewGuid(), grupoId, clave, longitud, validado.Valor, reloj.AhoraUtc));
    }

    /// <summary>Actualiza la longitud del relleno y el prefijo.</summary>
    public Resultado Establecer(int longitud, string? prefijo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var validado = ValidarLongitudPrefijo(longitud, prefijo);
        if (validado.EsFallo)
        {
            return validado;
        }

        Longitud = longitud;
        Prefijo = validado.Valor;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Normaliza y valida una clave de entidad; devuelve <c>null</c> si no es válida.</summary>
    public static string? Normalizar(string? entidad)
    {
        var clave = (entidad ?? string.Empty).Trim().ToLowerInvariant();
        return EntidadesValidas.Contains(clave) ? clave : null;
    }

    /// <summary>Normaliza un prefijo (recorta y pasa a mayúsculas). Cadena vacía = sin prefijo.</summary>
    public static string NormalizarPrefijo(string? prefijo) => (prefijo ?? string.Empty).Trim().ToUpperInvariant();

    /// <summary>
    /// Formatea un número correlativo: antepone el prefijo al número rellenado con ceros a la izquierda
    /// hasta <see cref="Longitud"/>. Si el número ya es más largo, no se trunca.
    /// </summary>
    public string Formatear(long numero) => Formatear(numero, Longitud, Prefijo);

    /// <summary>Formatea un número con la longitud dada (0 = sin relleno), sin prefijo.</summary>
    public static string Formatear(long numero, int longitud) => Formatear(numero, longitud, string.Empty);

    /// <summary>Formatea un número con la longitud dada y un prefijo opcional.</summary>
    public static string Formatear(long numero, int longitud, string? prefijo)
    {
        var texto = numero.ToString(CultureInfo.InvariantCulture);
        var relleno = longitud > 0 && texto.Length < longitud ? texto.PadLeft(longitud, '0') : texto;
        return NormalizarPrefijo(prefijo) + relleno;
    }

    private static Resultado<string> ValidarLongitudPrefijo(int longitud, string? prefijo)
    {
        if (longitud < 0 || longitud > LongitudMaxima)
        {
            return Resultado.Fallo<string>(Error.Validacion("parametro.longitud_invalida", $"La longitud del código debe estar entre 0 y {LongitudMaxima}."));
        }

        var p = NormalizarPrefijo(prefijo);
        if (p.Length > PrefijoMaximo)
        {
            return Resultado.Fallo<string>(Error.Validacion("parametro.prefijo_largo", $"El prefijo no puede superar {PrefijoMaximo} caracteres."));
        }

        if (p.Length + longitud > LongitudMaxima)
        {
            return Resultado.Fallo<string>(Error.Validacion("parametro.codigo_largo", $"El prefijo más la longitud no pueden superar {LongitudMaxima} caracteres."));
        }

        return Resultado.Ok(p);
    }
}
