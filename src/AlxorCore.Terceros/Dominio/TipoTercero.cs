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
/// casan las reglas de contabilización y los cargos/abonos por defecto, así que el maestro aporta un
/// vocabulario controlado sin cambiar cómo se contabiliza. Al renombrarlo, el nombre nuevo se lleva a todo
/// lo que guardaba el anterior (ver <c>ActualizarCategoriaTercero</c>). En la interfaz se presenta como
/// «Tipo de cliente/proveedor».
/// </summary>
public sealed class CategoriaTercero : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 80;
    public const int LongitudMaximaCodigo = 10;
    public const int LongitudMaximaObservaciones = 500;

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

    /// <summary>Código corto del tipo (p. ej. «MAY»), opcional y único en el grupo.</summary>
    public string? Codigo { get; private set; }

    /// <summary>Nombre visible y valor que se guarda en el tercero (p. ej. «Mayorista», «Intracomunitario»).</summary>
    public string Nombre { get; private set; }

    /// <summary>Criterio de uso: a quién se asigna este tipo y qué implica.</summary>
    public string? Observaciones { get; private set; }

    public AmbitoCategoria Ambito { get; private set; }

    public bool Activo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    /// <summary>¿Aplica esta categoría a los clientes?</summary>
    public bool AplicaACliente => Ambito is AmbitoCategoria.Cliente or AmbitoCategoria.Ambos;

    /// <summary>¿Aplica esta categoría a los proveedores?</summary>
    public bool AplicaAProveedor => Ambito is AmbitoCategoria.Proveedor or AmbitoCategoria.Ambos;

    public static Resultado<CategoriaTercero> Crear(Guid grupoId, string? nombre, AmbitoCategoria ambito, IReloj reloj,
        string? codigo = null, string? observaciones = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var datos = Validar(nombre, ambito, codigo, observaciones);
        if (datos.EsFallo)
        {
            return Resultado.Fallo<CategoriaTercero>(datos.Error);
        }

        return Resultado.Ok(new CategoriaTercero(Guid.NewGuid(), grupoId, datos.Valor.Nombre, ambito, reloj.AhoraUtc)
        {
            Codigo = datos.Valor.Codigo,
            Observaciones = datos.Valor.Observaciones,
        });
    }

    /// <summary>Cambia los datos del tipo. Quien lo llama se encarga de llevar el nombre nuevo a lo que guardaba el anterior.</summary>
    public Resultado Actualizar(string? nombre, AmbitoCategoria ambito, bool activo, IReloj reloj,
        string? codigo = null, string? observaciones = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var datos = Validar(nombre, ambito, codigo, observaciones);
        if (datos.EsFallo)
        {
            return Resultado.Fallo(datos.Error);
        }

        Codigo = datos.Valor.Codigo;
        Nombre = datos.Valor.Nombre;
        Observaciones = datos.Valor.Observaciones;
        Ambito = ambito;
        Activo = activo;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>¿Es <paramref name="nombre"/> el de este tipo? Sin distinguir mayúsculas ni espacios de los extremos.</summary>
    public bool SeLlama(string? nombre) =>
        !string.IsNullOrWhiteSpace(nombre) && string.Equals(nombre.Trim(), Nombre, StringComparison.OrdinalIgnoreCase);

    private static Resultado<(string? Codigo, string Nombre, string? Observaciones)> Validar(
        string? nombre, AmbitoCategoria ambito, string? codigo, string? observaciones)
    {
        var limpio = nombre?.Trim();
        if (string.IsNullOrWhiteSpace(limpio))
        {
            return Resultado.Fallo<(string?, string, string?)>(Error.Validacion("categoria_tercero.nombre_vacio", "El tipo necesita un nombre."));
        }

        if (limpio.Length > LongitudMaximaNombre)
        {
            return Resultado.Fallo<(string?, string, string?)>(Error.Validacion(
                "categoria_tercero.nombre_largo", $"El nombre del tipo admite hasta {LongitudMaximaNombre} caracteres."));
        }

        if (!Enum.IsDefined(ambito))
        {
            return Resultado.Fallo<(string?, string, string?)>(Error.Validacion(
                "categoria_tercero.ambito", "Indica si el tipo es de clientes, de proveedores o de los dos."));
        }

        var cod = string.IsNullOrWhiteSpace(codigo) ? null : codigo.Trim();
        if (cod is not null)
        {
            if (cod.Length > LongitudMaximaCodigo)
            {
                return Resultado.Fallo<(string?, string, string?)>(Error.Validacion(
                    "categoria_tercero.codigo_largo", $"El código del tipo admite hasta {LongitudMaximaCodigo} caracteres."));
            }

            if (cod.Any(char.IsWhiteSpace))
            {
                return Resultado.Fallo<(string?, string, string?)>(Error.Validacion(
                    "categoria_tercero.codigo_espacios", "El código del tipo no admite espacios."));
            }
        }

        var obs = string.IsNullOrWhiteSpace(observaciones) ? null : observaciones.Trim();
        if (obs is not null && obs.Length > LongitudMaximaObservaciones)
        {
            return Resultado.Fallo<(string?, string, string?)>(Error.Validacion(
                "categoria_tercero.observaciones_largas", $"Las observaciones admiten hasta {LongitudMaximaObservaciones} caracteres."));
        }

        return Resultado.Ok((cod, limpio, obs));
    }
}
