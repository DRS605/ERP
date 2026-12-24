using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Inventario.Dominio;

/// <summary>Qué clase de motivo es: agrupa los informes y dice qué impreso le toca.</summary>
public enum ClaseMotivoAlmacen
{
    General = 0,

    /// <summary>Lo que ya había al empezar a usar el programa.</summary>
    Inicial = 1,

    /// <summary>Lo que se pierde solo: se seca, se evapora, se queda en el envase.</summary>
    Merma = 2,

    Caducidad = 3,

    Rotura = 4,

    /// <summary>Robo o extravío.</summary>
    Robo = 5,

    /// <summary>Muestras, regalos y donativos.</summary>
    Muestra = 6,

    /// <summary>Lo que gasta la propia empresa.</summary>
    UsoPropio = 7,

    /// <summary>Lo que se corrige al contar.</summary>
    Inventario = 8,
}

/// <summary>Los datos de un motivo.</summary>
/// <param name="PideExplicacion">El documento tiene que llevar observaciones.</param>
public sealed record DatosMotivoAlmacen(string Codigo, string Nombre, ClaseMotivoAlmacen Clase, bool ParaEntradas, bool ParaSalidas, bool ParaRegularizaciones, bool ParaConsumos, bool PideExplicacion = false,
    bool ParaTraspasos = false);

/// <summary>
/// Por qué se mueve la mercancía sin comprarla ni venderla: una rotura, una muestra, una caducidad… Los comparten todas las empresas del
/// grupo, y cada uno dice en qué documentos de almacén se puede usar.
/// </summary>
public sealed class MotivoAlmacen : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaCodigo = 10;
    public const int LongitudMaximaNombre = 80;

    private MotivoAlmacen(Guid id)
        : base(id, Guid.Empty)
    {
        Codigo = null!;
        Nombre = null!;
    }

    private MotivoAlmacen(Guid id, Guid grupoId, DatosMotivoAlmacen d)
        : base(id, grupoId)
    {
        Codigo = null!;
        Nombre = null!;
        Activo = true;
        Poner(d);
    }

    public string Codigo { get; private set; }

    public string Nombre { get; private set; }

    public ClaseMotivoAlmacen Clase { get; private set; }

    public bool ParaEntradas { get; private set; }

    public bool ParaSalidas { get; private set; }

    public bool ParaRegularizaciones { get; private set; }

    public bool ParaConsumos { get; private set; }

    public bool ParaTraspasos { get; private set; }

    public bool PideExplicacion { get; private set; }

    /// <summary>Uno de baja no se ofrece en documentos nuevos.</summary>
    public bool Activo { get; private set; }

    public static Resultado<MotivoAlmacen> Crear(Guid grupoId, DatosMotivoAlmacen datos) =>
        Revisar(datos) is { } error ? Resultado.Fallo<MotivoAlmacen>(error) : Resultado.Ok(new MotivoAlmacen(Guid.NewGuid(), grupoId, datos));

    public Resultado Actualizar(DatosMotivoAlmacen datos, bool activo)
    {
        if (Revisar(datos) is { } error)
        {
            return Resultado.Fallo(error);
        }

        Poner(datos);
        Activo = activo;
        return Resultado.Ok();
    }

    /// <summary>¿Se puede usar en un documento de ese tipo?</summary>
    public bool Vale(TipoDocumentoAlmacen tipo) => tipo switch
    {
        TipoDocumentoAlmacen.Entrada => ParaEntradas,
        TipoDocumentoAlmacen.Salida => ParaSalidas,
        TipoDocumentoAlmacen.Regularizacion => ParaRegularizaciones,
        TipoDocumentoAlmacen.Consumo => ParaConsumos,
        TipoDocumentoAlmacen.Traspaso => ParaTraspasos,
        _ => false,
    };

    private void Poner(DatosMotivoAlmacen d)
    {
        Codigo = d.Codigo.Trim().ToUpperInvariant();
        Nombre = d.Nombre.Trim();
        Clase = d.Clase;
        ParaEntradas = d.ParaEntradas;
        ParaSalidas = d.ParaSalidas;
        ParaRegularizaciones = d.ParaRegularizaciones;
        ParaConsumos = d.ParaConsumos;
        ParaTraspasos = d.ParaTraspasos;
        PideExplicacion = d.PideExplicacion;
    }

    private static Error? Revisar(DatosMotivoAlmacen d)
    {
        ArgumentNullException.ThrowIfNull(d);
        return string.IsNullOrWhiteSpace(d.Codigo) || d.Codigo.Trim().Length > LongitudMaximaCodigo
                ? Error.Validacion("motivo_almacen.codigo_no_valido", $"El código es obligatorio y no puede pasar de {LongitudMaximaCodigo} caracteres.")
            : string.IsNullOrWhiteSpace(d.Nombre) || d.Nombre.Trim().Length > LongitudMaximaNombre
                ? Error.Validacion("motivo_almacen.nombre_no_valido", $"El nombre es obligatorio y no puede pasar de {LongitudMaximaNombre} caracteres.")
            : !Enum.IsDefined(d.Clase) ? Error.Validacion("motivo_almacen.clase_no_valida", "La clase de motivo no es válida.")
            : !(d.ParaEntradas || d.ParaSalidas || d.ParaRegularizaciones || d.ParaConsumos || d.ParaTraspasos)
                ? Error.Validacion("motivo_almacen.sin_uso", "Marca los documentos en los que se usa: entradas, salidas, consumos, traspasos o regularizaciones.")
            : null;
    }

    /// <summary>Los que trae el programa.</summary>
    public static readonly IReadOnlyList<DatosMotivoAlmacen> Habituales =
    [
        new("INICIAL", "Existencias iniciales", ClaseMotivoAlmacen.Inicial, true, false, false, false),
        new("DEVUELTO", "Devolución de material sin usar", ClaseMotivoAlmacen.General, true, false, false, false),
        new("MERMA", "Merma", ClaseMotivoAlmacen.Merma, false, true, true, false),
        new("CADUCADO", "Producto caducado", ClaseMotivoAlmacen.Caducidad, false, true, false, false),
        new("ROTURA", "Rotura o deterioro", ClaseMotivoAlmacen.Rotura, false, true, true, false),
        new("ROBO", "Robo o extravío", ClaseMotivoAlmacen.Robo, false, true, true, false, PideExplicacion: true),
        new("MUESTRA", "Muestras", ClaseMotivoAlmacen.Muestra, true, true, false, false),
        new("DONATIVO", "Donativo", ClaseMotivoAlmacen.Muestra, false, true, false, false),
        new("INVENTARIO", "Diferencia de inventario", ClaseMotivoAlmacen.Inventario, false, false, true, false),
        new("CONSUMO", "Consumo interno", ClaseMotivoAlmacen.UsoPropio, false, false, false, true),
        new("TRASPASO", "Traspaso entre almacenes", ClaseMotivoAlmacen.General, false, false, false, false, ParaTraspasos: true),
        new("REPONER", "Reposición", ClaseMotivoAlmacen.General, false, false, false, false, ParaTraspasos: true),
        new("OTRO", "Otro motivo", ClaseMotivoAlmacen.General, true, true, true, true, PideExplicacion: true, ParaTraspasos: true),
    ];
}
