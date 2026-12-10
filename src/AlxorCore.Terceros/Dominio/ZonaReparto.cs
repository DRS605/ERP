using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>
/// Zona o <b>ruta de reparto</b> del grupo: agrupa a los clientes por su zona geográfica o por la ruta de
/// entrega para organizar el reparto. Se asigna a los clientes desde su ficha. Opcionalmente fija el
/// <b>día de reparto</b> (de la semana) y un <b>orden</b> para secuenciar las paradas de la ruta.
/// </summary>
public sealed class ZonaReparto : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 100;
    public const int LongitudMaximaCodigo = 20;

    private ZonaReparto(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
    }

    private ZonaReparto(Guid id, Guid grupoId, string nombre, string? codigo, int? diaReparto, int orden, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = nombre;
        Codigo = codigo;
        DiaReparto = diaReparto;
        Orden = orden;
        Activa = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public string Nombre { get; private set; }

    /// <summary>Código corto opcional de la zona/ruta (p. ej. «NORTE», «R1»).</summary>
    public string? Codigo { get; private set; }

    /// <summary>Día de la semana de reparto (1 = lunes … 7 = domingo). Null = sin día fijo.</summary>
    public int? DiaReparto { get; private set; }

    /// <summary>Orden de la zona/ruta para secuenciar el reparto (menor = antes). Por defecto 0.</summary>
    public int Orden { get; private set; }

    public bool Activa { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<ZonaReparto> Crear(Guid grupoId, string? nombre, string? codigo, int? diaReparto, int orden, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(nombre, diaReparto);
        if (error is not null)
        {
            return Resultado.Fallo<ZonaReparto>(error);
        }

        return Resultado.Ok(new ZonaReparto(Guid.NewGuid(), grupoId, nombre!.Trim(), NormalizarCodigo(codigo), diaReparto, orden, reloj.AhoraUtc));
    }

    public Resultado Actualizar(string? nombre, string? codigo, int? diaReparto, int orden, bool activa, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(nombre, diaReparto);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        Nombre = nombre!.Trim();
        Codigo = NormalizarCodigo(codigo);
        DiaReparto = diaReparto;
        Orden = orden;
        Activa = activa;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    private static Error? Validar(string? nombre, int? diaReparto)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Error.Validacion("zona_reparto.nombre_vacio", "La zona/ruta necesita un nombre.");
        }

        if (nombre.Trim().Length > LongitudMaximaNombre)
        {
            return Error.Validacion("zona_reparto.nombre_largo", "El nombre de la zona/ruta es demasiado largo.");
        }

        if (diaReparto is < 1 or > 7)
        {
            return Error.Validacion("zona_reparto.dia_invalido", "El día de reparto debe estar entre 1 (lunes) y 7 (domingo).");
        }

        return null;
    }

    private static string? NormalizarCodigo(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return null;
        }

        var limpio = codigo.Trim().ToUpperInvariant();
        return limpio.Length > LongitudMaximaCodigo ? limpio[..LongitudMaximaCodigo] : limpio;
    }
}
