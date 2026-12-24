using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Inventario.Dominio;

/// <summary>Para qué es una ubicación.</summary>
public enum TipoUbicacion
{
    /// <summary>Donde se guarda la reserva: palés y cajas enteras.</summary>
    Almacenaje = 1,

    /// <summary>De donde se preparan los pedidos.</summary>
    Picking = 2,

    /// <summary>El muelle o la playa donde se deja lo que llega.</summary>
    Recepcion = 3,

    /// <summary>Lo preparado para cargar.</summary>
    Expedicion = 4,

    /// <summary>Pendiente de revisar o de análisis: no se sirve, ni se reserva, ni se gasta en fabricaciones.</summary>
    Cuarentena = 5,

    /// <summary>Lo que devuelven los clientes, hasta que se revisa. Tampoco se sirve.</summary>
    Devoluciones = 6,
}

/// <summary>Los datos de una ubicación. Zona, pasillo, estantería, altura y hueco dicen dónde está; el código la identifica.</summary>
/// <param name="Codigo">Único en su almacén. Es lo que lleva el código de barras de su etiqueta.</param>
public sealed record DatosUbicacion(string? Codigo, string? Nombre = null)
{
    public TipoUbicacion Tipo { get; init; } = TipoUbicacion.Almacenaje;

    public string? Zona { get; init; }

    public string? Pasillo { get; init; }

    public string? Estanteria { get; init; }

    public string? Altura { get; init; }

    public string? Hueco { get; init; }

    /// <summary>El orden en que se recorre al preparar: a igual caducidad se coge antes de la de número más bajo.</summary>
    public int? OrdenPicking { get; init; }

    /// <summary>Los kilos que aguanta.</summary>
    public decimal? CargaMaximaKg { get; init; }

    /// <summary>Los palés que caben.</summary>
    public decimal? CapacidadPales { get; init; }

    /// <summary>Los metros cúbicos que tiene.</summary>
    public decimal? VolumenM3 { get; init; }

    public string? Observaciones { get; init; }
}

/// <summary>Una ubicación dentro de un almacén (p. ej. «A-03-2»). Hereda del almacén si es compartida.</summary>
public sealed class Ubicacion : RaizAgregadoEmpresaCompartible<Guid>
{
    public const int LongitudMaximaCodigo = 40;
    public const int LongitudMaximaNombre = 120;
    public const int LongitudMaximaTramo = 20;
    public const int LongitudMaximaObservaciones = 500;
    public const int LongitudMaximaMotivo = 200;
    public const decimal CapacidadMaxima = 9_999_999m;
    public const int OrdenMaximo = 999_999;

    /// <summary>El <see cref="Orden"/> de lo que no está en ninguna ubicación: se coge lo último.</summary>
    public const int SinOrden = int.MaxValue;

    private const int DetrasDePicking = 10_000_000;

    private Ubicacion(Guid id) : base(id, Guid.Empty, Guid.Empty, false) { Codigo = null!; Nombre = null!; }

    private Ubicacion(Guid empresaId, Guid grupoId, Guid almacenId, bool esCompartido)
        : base(Guid.NewGuid(), empresaId, grupoId, esCompartido)
    {
        AlmacenId = almacenId;
        Codigo = string.Empty;
        Nombre = string.Empty;
        Activa = true;
    }

    public Guid AlmacenId { get; private set; }

    public string Codigo { get; private set; }

    public string Nombre { get; private set; }

    public TipoUbicacion Tipo { get; private set; } = TipoUbicacion.Almacenaje;

    public string? Zona { get; private set; }

    public string? Pasillo { get; private set; }

    public string? Estanteria { get; private set; }

    public string? Altura { get; private set; }

    public string? Hueco { get; private set; }

    public int? OrdenPicking { get; private set; }

    /// <summary>
    /// En qué lugar del recorrido se coge lo que hay en ella: antes de las de preparación que de las demás y, entre las del mismo
    /// tipo, por su orden de preparación.
    /// </summary>
    public int Orden => (Tipo == TipoUbicacion.Picking ? 0 : DetrasDePicking) + (OrdenPicking ?? OrdenMaximo + 1);

    public decimal? CargaMaximaKg { get; private set; }

    public decimal? CapacidadPales { get; private set; }

    public decimal? VolumenM3 { get; private set; }

    public string? Observaciones { get; private set; }

    public bool Activa { get; private set; }

    /// <summary>Bloqueada: no se guarda nada en ella, y lo que hay ni se sirve ni se reserva. A mano se puede sacar o traspasar.</summary>
    public bool Bloqueada { get; private set; }

    public string? MotivoBloqueo { get; private set; }

    public DateOnly? BloqueadaDesde { get; private set; }

    /// <summary>Por qué no sale solo lo que hay en ella. Null si sale.</summary>
    public string? Retiene => Bloqueada ? $"la ubicación {Codigo} está bloqueada ({MotivoBloqueo})"
        : Tipo switch
        {
            TipoUbicacion.Cuarentena => $"la ubicación {Codigo} es de cuarentena",
            TipoUbicacion.Devoluciones => $"la ubicación {Codigo} es de devoluciones",
            _ => null,
        };

    public static Resultado<Ubicacion> Crear(Guid empresaId, Guid grupoId, Guid almacenId, string? codigo, string? nombre, bool esCompartido = false) =>
        Crear(empresaId, grupoId, almacenId, new DatosUbicacion(codigo, nombre), esCompartido);

    public static Resultado<Ubicacion> Crear(Guid empresaId, Guid grupoId, Guid almacenId, DatosUbicacion datos, bool esCompartido = false)
    {
        var ubicacion = new Ubicacion(empresaId, grupoId, almacenId, esCompartido);
        var datosPuestos = ubicacion.Actualizar(datos);
        return datosPuestos.EsFallo ? Resultado.Fallo<Ubicacion>(datosPuestos.Error) : Resultado.Ok(ubicacion);
    }

    /// <summary>Pone los datos. Si algo no vale no cambia nada.</summary>
    public Resultado Actualizar(DatosUbicacion datos)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (string.IsNullOrWhiteSpace(datos.Codigo))
        {
            return Fallo("ubicacion.codigo_vacio", "El código de la ubicación es obligatorio.");
        }

        if ((Almacen.Largo("El código", datos.Codigo, LongitudMaximaCodigo) ?? Almacen.Largo("El nombre", datos.Nombre, LongitudMaximaNombre)
            ?? Almacen.Largo("La zona", datos.Zona, LongitudMaximaTramo) ?? Almacen.Largo("El pasillo", datos.Pasillo, LongitudMaximaTramo)
            ?? Almacen.Largo("La estantería", datos.Estanteria, LongitudMaximaTramo) ?? Almacen.Largo("La altura", datos.Altura, LongitudMaximaTramo)
            ?? Almacen.Largo("El hueco", datos.Hueco, LongitudMaximaTramo) ?? Almacen.Largo("Las observaciones", datos.Observaciones, LongitudMaximaObservaciones)) is { } largo)
        {
            return Resultado.Fallo(largo);
        }

        if (!Enum.IsDefined(datos.Tipo))
        {
            return Fallo("ubicacion.tipo_invalido", "El tipo de ubicación no existe.");
        }

        if (datos.OrdenPicking is < 0 or > OrdenMaximo)
        {
            return Fallo("ubicacion.orden_invalido", "El orden de preparación va de 0 a 999.999.");
        }

        if (new[] { datos.CargaMaximaKg, datos.CapacidadPales, datos.VolumenM3 }.Any(c => c is < 0m or > CapacidadMaxima))
        {
            return Fallo("ubicacion.capacidad_invalida", "La capacidad no puede ser negativa.");
        }

        Codigo = datos.Codigo.Trim();
        Nombre = Almacen.Texto(datos.Nombre) ?? Codigo;
        Tipo = datos.Tipo;
        Zona = Almacen.Texto(datos.Zona);
        Pasillo = Almacen.Texto(datos.Pasillo);
        Estanteria = Almacen.Texto(datos.Estanteria);
        Altura = Almacen.Texto(datos.Altura);
        Hueco = Almacen.Texto(datos.Hueco);
        OrdenPicking = datos.OrdenPicking;
        CargaMaximaKg = Capacidad(datos.CargaMaximaKg);
        CapacidadPales = Capacidad(datos.CapacidadPales);
        VolumenM3 = Capacidad(datos.VolumenM3);
        Observaciones = Almacen.Texto(datos.Observaciones);
        return Resultado.Ok();
    }

    /// <summary>Alinea el compartido de la ubicación con el de su almacén.</summary>
    public void FijarCompartido(bool compartido) => EsCompartido = compartido;

    public void Desactivar() => Activa = false;

    public void Activar() => Activa = true;

    public Resultado Bloquear(string? motivo, DateOnly dia)
    {
        if (string.IsNullOrWhiteSpace(motivo))
        {
            return Fallo("ubicacion.motivo_vacio", "Indica el motivo del bloqueo, que se muestra al intentar usarla.");
        }

        if (Almacen.Largo("El motivo", motivo, LongitudMaximaMotivo) is { } largo)
        {
            return Resultado.Fallo(largo);
        }

        BloqueadaDesde = Bloqueada ? BloqueadaDesde : dia;
        Bloqueada = true;
        MotivoBloqueo = motivo.Trim();
        return Resultado.Ok();
    }

    public void Desbloquear()
    {
        Bloqueada = false;
        MotivoBloqueo = null;
        BloqueadaDesde = null;
    }

    /// <summary>Cero es «sin límite conocido», como en blanco.</summary>
    private static decimal? Capacidad(decimal? valor) => valor is { } v and > 0m ? Math.Round(v, 3, MidpointRounding.AwayFromZero) : null;

    private static Resultado Fallo(string codigo, string mensaje) => Resultado.Fallo(Error.Validacion(codigo, mensaje));
}
