using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>Qué lote sale antes del almacén cuando no se elige uno.</summary>
public enum OrdenSalidaLote
{
    /// <summary>El que antes caduca (FEFO).</summary>
    Caducidad = 0,

    /// <summary>El que antes entró (FIFO).</summary>
    Antiguedad = 1,
}

/// <summary>
/// Cómo se llevan los lotes de un artículo.
/// </summary>
/// <param name="VidaUtilDias">Días que dura desde que se fabrica: con ella se pone la caducidad al entrar un lote que no la trae.</param>
/// <param name="DiasMinimosVida">Días que le tienen que quedar a un lote para servírselo a un cliente.</param>
/// <param name="Salida">Qué lote sale antes.</param>
public sealed record ReglasLote(int? VidaUtilDias = null, int? DiasMinimosVida = null, OrdenSalidaLote Salida = OrdenSalidaLote.Caducidad)
{
    /// <summary>Cien años: más es una errata.</summary>
    public const int MaximoDias = 36500;

    /// <summary>Por qué no valen esos días, o null si valen.</summary>
    public static Error? Fallo(int? vidaUtilDias, int? diasMinimosVida)
    {
        if (vidaUtilDias is < 1 or > MaximoDias)
        {
            return Error.Validacion("lote.vida_util_no_valida", "La vida útil son los días que dura el artículo desde que se fabrica: 1 o más.");
        }

        if (diasMinimosVida is < 0 or > MaximoDias)
        {
            return Error.Validacion("lote.dias_minimos_no_validos", "Los días mínimos de vida al servir no pueden ser negativos.");
        }

        return vidaUtilDias is { } vida && diasMinimosVida >= vida
            ? Error.Validacion("lote.dias_minimos_no_validos", $"Con {vida} días de vida útil no se puede exigir que queden {diasMinimosVida} al servir: no saldría nunca.")
            : null;
    }
}

public sealed partial class Producto
{
    /// <summary>Días que dura desde que se fabrica. Null = no se calcula la caducidad.</summary>
    public int? VidaUtilDias { get; private set; }

    /// <summary>Días de vida que le tienen que quedar a un lote para servirlo. Null = basta con que no haya caducado.</summary>
    public int? DiasMinimosVida { get; private set; }

    /// <summary>Qué lote sale antes.</summary>
    public OrdenSalidaLote SalidaLotes { get; private set; }

    /// <summary>
    /// Fija cómo se llevan los lotes. Un artículo sin lote ni número de serie no tiene nada de esto: se queda vacío aunque se indique.
    /// </summary>
    public Resultado EstablecerReglasLote(ReglasLote reglas, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reglas);
        ArgumentNullException.ThrowIfNull(reloj);
        if (!RequiereLoteOSerie)
        {
            QuitarReglasLote();
            return Resultado.Ok();
        }

        if (ReglasLote.Fallo(reglas.VidaUtilDias, reglas.DiasMinimosVida) is { } error)
        {
            return Resultado.Fallo(error);
        }

        if (!Enum.IsDefined(reglas.Salida))
        {
            return Resultado.Fallo(Error.Validacion("lote.salida_no_valida", "El orden de salida de los lotes no es válido."));
        }

        VidaUtilDias = reglas.VidaUtilDias;
        DiasMinimosVida = reglas.DiasMinimosVida is 0 ? null : reglas.DiasMinimosVida;
        SalidaLotes = reglas.Salida;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private void QuitarReglasLote()
    {
        VidaUtilDias = null;
        DiasMinimosVida = null;
        SalidaLotes = OrdenSalidaLote.Caducidad;
    }
}
