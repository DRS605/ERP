using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>
/// <b>Característica</b> del catálogo: un eje de variante definido una sola vez con sus valores
/// permitidos (p. ej. «Color» = Rojo/Verde/Azul, «Talla» = S/M/L). Al crear variantes de un artículo
/// se eligen valores de estas listas en lugar de escribir texto libre, lo que evita erratas y permite
/// filtrar y agrupar de forma consistente. Es un maestro compartido por el grupo.
/// </summary>
public sealed class Caracteristica : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 60;
    public const int LongitudMaximaValor = 60;
    public const int MaximoValores = 100;

    private Caracteristica(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
    }

    private Caracteristica(Guid id, Guid grupoId, string nombre, List<string> valores, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = nombre;
        Valores = valores;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public string Nombre { get; private set; }

    /// <summary>Valores permitidos de la característica (en orden).</summary>
    public List<string> Valores { get; private set; } = new();

    public bool Activa { get; private set; } = true;

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<Caracteristica> Crear(Guid grupoId, string? nombre, IEnumerable<string>? valores, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(ref nombre, valores, out var limpios);
        if (error is not null)
        {
            return Resultado.Fallo<Caracteristica>(error);
        }

        return Resultado.Ok(new Caracteristica(Guid.NewGuid(), grupoId, nombre!, limpios, reloj.AhoraUtc));
    }

    public Resultado Actualizar(string? nombre, IEnumerable<string>? valores, bool activa, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(ref nombre, valores, out var limpios);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        Nombre = nombre!;
        Valores = limpios;
        Activa = activa;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private static Error? Validar(ref string? nombre, IEnumerable<string>? valores, out List<string> limpios)
    {
        limpios = new List<string>();
        nombre = string.IsNullOrWhiteSpace(nombre) ? null : nombre.Trim();
        if (nombre is null)
        {
            return Error.Validacion("caracteristica.nombre_vacio", "El nombre de la característica es obligatorio.");
        }

        if (nombre.Length > LongitudMaximaNombre)
        {
            nombre = nombre[..LongitudMaximaNombre];
        }

        if (valores is not null)
        {
            foreach (var v in valores)
            {
                if (string.IsNullOrWhiteSpace(v))
                {
                    continue;
                }

                var limpio = v.Trim();
                if (limpio.Length > LongitudMaximaValor)
                {
                    limpio = limpio[..LongitudMaximaValor];
                }

                // Sin duplicados (ignorando mayúsculas/acentos no, pero sí espacios).
                if (!limpios.Any(x => string.Equals(x, limpio, StringComparison.OrdinalIgnoreCase)))
                {
                    limpios.Add(limpio);
                }
            }
        }

        if (limpios.Count > MaximoValores)
        {
            return Error.Validacion("caracteristica.demasiados_valores", "La característica tiene demasiados valores.");
        }

        return null;
    }
}
