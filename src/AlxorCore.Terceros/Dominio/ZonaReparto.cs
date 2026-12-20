using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>Datos de la ficha de una zona o ruta de reparto.</summary>
/// <param name="Nombre">Nombre de la zona o ruta.</param>
/// <param name="Codigo">Código corto opcional.</param>
/// <param name="DiasReparto">Días de la semana en que sale la ruta (1 = lunes … 7 = domingo). Vacío = sin días fijos.</param>
/// <param name="Orden">Orden para secuenciar las rutas.</param>
/// <param name="TransportistaId">Transportista que cubre la ruta: se propone en los documentos de los clientes de la zona que no tienen uno habitual.</param>
/// <param name="Observaciones">Instrucciones de reparto (hora de salida, muelle de carga, avisos al cliente…).</param>
/// <param name="Activa">Si la zona se puede asignar a clientes y direcciones nuevos.</param>
public sealed record DatosFichaZona(
    string? Nombre,
    string? Codigo,
    IReadOnlyCollection<int>? DiasReparto,
    int Orden = 0,
    Guid? TransportistaId = null,
    string? Observaciones = null,
    bool Activa = true);

/// <summary>
/// Zona o <b>ruta de reparto</b> del grupo: agrupa a los clientes por su zona geográfica o por la ruta de
/// entrega para organizar el reparto. Se asigna en la ficha del cliente y, con más detalle, en cada una de
/// sus direcciones de envío. La ruta sale unos <b>días</b> de la semana, la cubre un <b>transportista</b>
/// (el que se propone en los documentos del cliente que no tiene uno habitual), lleva sus
/// <b>instrucciones de reparto</b> y un <b>orden</b> para secuenciar las rutas. Una zona en uso no se
/// elimina: se desactiva.
/// </summary>
public sealed class ZonaReparto : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 100;
    public const int LongitudMaximaCodigo = 20;
    public const int LongitudMaximaObservaciones = 1000;

    private static readonly string[] NombresDias = ["lunes", "martes", "miércoles", "jueves", "viernes", "sábado", "domingo"];

    private ZonaReparto(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
    }

    private ZonaReparto(Guid id, Guid grupoId, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = string.Empty;
        Activa = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public string Nombre { get; private set; }

    /// <summary>Código corto opcional de la zona/ruta (p. ej. «NORTE», «R1»).</summary>
    public string? Codigo { get; private set; }

    /// <summary>
    /// Días de reparto como máscara de bits: el bit 0 es el lunes y el bit 6 el domingo. Es lo que se
    /// guarda; para leerlos, <see cref="DiasReparto"/>.
    /// </summary>
    public int DiasMascara { get; private set; }

    /// <summary>Días de la semana en que sale la ruta, ordenados (1 = lunes … 7 = domingo).</summary>
    public IReadOnlyList<int> DiasReparto => Enumerable.Range(1, 7).Where(d => (DiasMascara & (1 << (d - 1))) != 0).ToList();

    /// <summary>Orden de la zona/ruta para secuenciar el reparto (menor = antes). Por defecto 0.</summary>
    public int Orden { get; private set; }

    /// <summary>Transportista que cubre la ruta. Null = sin transportista fijo.</summary>
    public Guid? TransportistaId { get; private set; }

    /// <summary>Instrucciones de reparto de la ruta.</summary>
    public string? Observaciones { get; private set; }

    public bool Activa { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    public static Resultado<ZonaReparto> Crear(Guid grupoId, DatosFichaZona datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);

        var zona = new ZonaReparto(Guid.NewGuid(), grupoId, reloj.AhoraUtc);
        var r = zona.Aplicar(datos);
        return r.EsFallo ? Resultado.Fallo<ZonaReparto>(r.Error) : Resultado.Ok(zona);
    }

    /// <summary>Cambia solo el transportista que cubre la ruta (traspaso de un transportista a otro; null = ninguno).</summary>
    public void CambiarTransportista(Guid? transportistaId, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        TransportistaId = transportistaId is { } t && t != Guid.Empty ? t : null;
        ActualizadoEn = reloj.AhoraUtc;
    }

    public Resultado Actualizar(DatosFichaZona datos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);

        var r = Aplicar(datos);
        if (r.EsCorrecto)
        {
            ActualizadoEn = reloj.AhoraUtc;
        }

        return r;
    }

    /// <summary>
    /// Siguiente día en que sale la ruta a partir de <paramref name="desde"/> (incluido). Null si la ruta
    /// no tiene días fijos.
    /// </summary>
    public DateOnly? ProximoReparto(DateOnly desde)
    {
        if (DiasMascara == 0)
        {
            return null;
        }

        for (var i = 0; i < 7; i++)
        {
            var fecha = desde.AddDays(i);
            if ((DiasMascara & (1 << (DiaIso(fecha) - 1))) != 0)
            {
                return fecha;
            }
        }

        return null;
    }

    /// <summary>Los días de reparto en texto: «lunes, miércoles y viernes». Vacío si no tiene.</summary>
    public string DiasEnTexto()
    {
        var nombres = DiasReparto.Select(d => NombresDias[d - 1]).ToList();
        return nombres.Count switch
        {
            0 => string.Empty,
            1 => nombres[0],
            _ => string.Join(", ", nombres.Take(nombres.Count - 1)) + " y " + nombres[^1],
        };
    }

    /// <summary>Día de la semana ISO (1 = lunes … 7 = domingo).</summary>
    public static int DiaIso(DateOnly fecha) => fecha.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)fecha.DayOfWeek;

    /// <summary>Máscara de bits de unos días (1 = lunes … 7 = domingo); los repetidos cuentan una vez.</summary>
    public static Resultado<int> Mascara(IEnumerable<int>? dias)
    {
        var mascara = 0;
        foreach (var d in dias ?? [])
        {
            if (d is < 1 or > 7)
            {
                return Resultado.Fallo<int>(Error.Validacion("zona_reparto.dia_invalido", "Los días de reparto van del 1 (lunes) al 7 (domingo)."));
            }

            mascara |= 1 << (d - 1);
        }

        return Resultado.Ok(mascara);
    }

    private Resultado Aplicar(DatosFichaZona datos)
    {
        if (string.IsNullOrWhiteSpace(datos.Nombre))
        {
            return Resultado.Fallo(Error.Validacion("zona_reparto.nombre_vacio", "La zona/ruta necesita un nombre."));
        }

        if (datos.Nombre.Trim().Length > LongitudMaximaNombre)
        {
            return Resultado.Fallo(Error.Validacion("zona_reparto.nombre_largo", $"El nombre de la zona/ruta admite {LongitudMaximaNombre} caracteres."));
        }

        var mascara = Mascara(datos.DiasReparto);
        if (mascara.EsFallo)
        {
            return Resultado.Fallo(mascara.Error);
        }

        if (datos.Orden < 0)
        {
            return Resultado.Fallo(Error.Validacion("zona_reparto.orden_negativo", "El orden de la ruta no puede ser negativo."));
        }

        var observaciones = string.IsNullOrWhiteSpace(datos.Observaciones) ? null : datos.Observaciones.Trim();
        if (observaciones?.Length > LongitudMaximaObservaciones)
        {
            return Resultado.Fallo(Error.Validacion("zona_reparto.observaciones_largas", $"Las instrucciones de reparto admiten {LongitudMaximaObservaciones} caracteres."));
        }

        Nombre = datos.Nombre.Trim();
        Codigo = NormalizarCodigo(datos.Codigo);
        DiasMascara = mascara.Valor;
        Orden = datos.Orden;
        TransportistaId = datos.TransportistaId == Guid.Empty ? null : datos.TransportistaId;
        Observaciones = observaciones;
        Activa = datos.Activa;
        return Resultado.Ok();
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
