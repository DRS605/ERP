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

    /// <summary>Entidades cuyo código autonumerado admite longitud fija.</summary>
    public static readonly IReadOnlyList<string> EntidadesValidas = new[] { "cliente", "proveedor", "agricultor" };

    private ParametroCodificacion(Guid id)
        : base(id, Guid.Empty)
    {
        Entidad = null!;
    }

    private ParametroCodificacion(Guid id, Guid grupoId, string entidad, int longitud, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Entidad = entidad;
        Longitud = longitud;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Clave de la entidad (p. ej. «cliente», «proveedor», «agricultor»).</summary>
    public string Entidad { get; private set; }

    /// <summary>Número de dígitos a los que se rellena el código con ceros a la izquierda. 0 = sin relleno.</summary>
    public int Longitud { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<ParametroCodificacion> Crear(Guid grupoId, string? entidad, int longitud, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var clave = Normalizar(entidad);
        if (clave is null)
        {
            return Resultado.Fallo<ParametroCodificacion>(Error.Validacion("parametro.entidad_invalida", "La entidad del parámetro de codificación no es válida."));
        }

        if (longitud < 0 || longitud > LongitudMaxima)
        {
            return Resultado.Fallo<ParametroCodificacion>(Error.Validacion("parametro.longitud_invalida", $"La longitud del código debe estar entre 0 y {LongitudMaxima}."));
        }

        return Resultado.Ok(new ParametroCodificacion(Guid.NewGuid(), grupoId, clave, longitud, reloj.AhoraUtc));
    }

    /// <summary>Actualiza la longitud del relleno (0–20).</summary>
    public Resultado EstablecerLongitud(int longitud, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (longitud < 0 || longitud > LongitudMaxima)
        {
            return Resultado.Fallo(Error.Validacion("parametro.longitud_invalida", $"La longitud del código debe estar entre 0 y {LongitudMaxima}."));
        }

        Longitud = longitud;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Normaliza y valida una clave de entidad; devuelve <c>null</c> si no es válida.</summary>
    public static string? Normalizar(string? entidad)
    {
        var clave = (entidad ?? string.Empty).Trim().ToLowerInvariant();
        return EntidadesValidas.Contains(clave) ? clave : null;
    }

    /// <summary>
    /// Formatea un número correlativo según la longitud configurada: lo rellena con ceros a la izquierda
    /// hasta <see cref="Longitud"/>. Si el número ya es más largo, se deja tal cual (no se trunca).
    /// </summary>
    public string Formatear(long numero) => Formatear(numero, Longitud);

    /// <summary>Formatea un número con la longitud dada (0 = sin relleno).</summary>
    public static string Formatear(long numero, int longitud)
    {
        var texto = numero.ToString(CultureInfo.InvariantCulture);
        return longitud > 0 && texto.Length < longitud ? texto.PadLeft(longitud, '0') : texto;
    }
}
