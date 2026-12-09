using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Terceros.Dominio;

/// <summary>¿A qué terceros aplica una categoría (tipo)?</summary>
public enum AmbitoCategoria
{
    /// <summary>Solo clientes.</summary>
    Cliente = 1,

    /// <summary>Solo proveedores.</summary>
    Proveedor = 2,

    /// <summary>Clientes y proveedores.</summary>
    Ambos = 3,
}

/// <summary>
/// Categoría (tipo) de tercero, definida en su propio maestro y reutilizable para clasificar clientes y
/// proveedores. Su <see cref="Nombre"/> es el valor que se guarda en la ficha del tercero y con el que
/// casan las reglas de contabilización, así que el maestro aporta un vocabulario controlado sin cambiar
/// cómo se contabiliza. En la interfaz se presenta como «Tipo de cliente/proveedor».
/// </summary>
public sealed class CategoriaTercero : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 80;

    private CategoriaTercero(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
    }

    private CategoriaTercero(Guid id, Guid grupoId, string nombre, AmbitoCategoria ambito, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Nombre = nombre;
        Ambito = ambito;
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    /// <summary>Nombre visible y valor que se guarda en el tercero (p. ej. «Mayorista», «Intracomunitario»).</summary>
    public string Nombre { get; private set; }

    public AmbitoCategoria Ambito { get; private set; }

    public bool Activo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>¿Aplica esta categoría a los clientes?</summary>
    public bool AplicaACliente => Ambito is AmbitoCategoria.Cliente or AmbitoCategoria.Ambos;

    /// <summary>¿Aplica esta categoría a los proveedores?</summary>
    public bool AplicaAProveedor => Ambito is AmbitoCategoria.Proveedor or AmbitoCategoria.Ambos;

    public static Resultado<CategoriaTercero> Crear(Guid grupoId, string? nombre, AmbitoCategoria ambito, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var limpio = nombre?.Trim();
        if (string.IsNullOrWhiteSpace(limpio))
        {
            return Resultado.Fallo<CategoriaTercero>(Error.Validacion("categoria_tercero.nombre_vacio", "El tipo necesita un nombre."));
        }

        if (limpio.Length > LongitudMaximaNombre)
        {
            limpio = limpio[..LongitudMaximaNombre];
        }

        return Resultado.Ok(new CategoriaTercero(Guid.NewGuid(), grupoId, limpio, ambito, reloj.AhoraUtc));
    }

    public Resultado Actualizar(string? nombre, AmbitoCategoria ambito, bool activo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var limpio = nombre?.Trim();
        if (string.IsNullOrWhiteSpace(limpio))
        {
            return Resultado.Fallo(Error.Validacion("categoria_tercero.nombre_vacio", "El tipo necesita un nombre."));
        }

        Nombre = limpio.Length > LongitudMaximaNombre ? limpio[..LongitudMaximaNombre] : limpio;
        Ambito = ambito;
        Activo = activo;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }
}
