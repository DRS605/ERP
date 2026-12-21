namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Para qué se usa una cuenta contable de un artículo o de una familia.</summary>
public enum UsoCuentaArticulo
{
    /// <summary>Ingreso por la venta (700, 701, 705…).</summary>
    Ventas = 1,

    /// <summary>Devoluciones de clientes y rectificativas a la baja (708). Sin ella se usa la de ventas.</summary>
    DevolucionVentas = 2,

    /// <summary>Gasto por la compra (600, 602, 629…).</summary>
    Compras = 3,

    /// <summary>Devoluciones a proveedores (608). Sin ella se usa la de compras.</summary>
    DevolucionCompras = 4,

    /// <summary>Existencias en el balance (300, 310, 350…). Sin ella se usa la de la clase del artículo.</summary>
    Existencias = 5,

    /// <summary>Variación de existencias (610-612, 710-713). Sin ella, la que corresponde a la de existencias.</summary>
    VariacionExistencias = 6,

    /// <summary>
    /// Gasto del material que consume la propia empresa (602, 628, 629…). Sin ella el consumo no se contabiliza: su coste
    /// se queda en la variación de existencias.
    /// </summary>
    Consumo = 7,
}

/// <summary>Reglas del PGC para las cuentas de existencias (grupo 3) y su variación.</summary>
public static class CuentasExistencias
{
    /// <summary>Mercaderías: la que se usa si nada dice otra.</summary>
    public const string PorDefecto = "300";

    /// <summary>¿Es una cuenta de existencias? El grupo 3 salvo el deterioro de valor (39).</summary>
    public static bool Es(string? codigo) =>
        codigo is { Length: >= 3 } && codigo[0] == '3' && codigo[1] != '9' && codigo.All(char.IsAsciiDigit);

    /// <summary>¿Es una cuenta de variación de existencias? Las 61 (compradas) y las 71 (fabricadas).</summary>
    public static bool EsVariacion(string? codigo) =>
        codigo is { Length: >= 3 } && codigo[0] is '6' or '7' && codigo[1] == '1' && codigo.All(char.IsAsciiDigit);

    /// <summary>La cuenta de variación que el PGC empareja con una de existencias (300 → 610, 310 → 611, 350 → 712…).</summary>
    public static string VariacionDe(string cuenta) => cuenta.Length > 1 ? cuenta[1] switch
    {
        '1' => "611",
        '2' => "612",
        '3' => "710",
        '4' => "711",
        '5' => "712",
        '6' => "713",
        _ => "610",
    } : "610";
}

/// <summary>Una cuenta de un artículo o familia en la empresa. <paramref name="TipoTercero"/> null = para cualquier cliente o proveedor.</summary>
public sealed record CuentaDeNivel(UsoCuentaArticulo Uso, string? TipoTercero, string Cuenta);

/// <summary>
/// Las cuentas que pone un nivel: el propio artículo (o la plantilla de la que es variante) o una familia de su rama.
/// </summary>
/// <param name="Nombre">Nombre del artículo o de la familia.</param>
/// <param name="EsArticulo">True si es el artículo o su plantilla; false si es una familia.</param>
/// <param name="Cuentas">Sus cuentas en la empresa (puede no tener ninguna).</param>
/// <param name="ExistenciasPorClase">En el nivel del artículo, la cuenta de existencias que le toca por su clase si nadie le pone una.</param>
public sealed record NivelCuentasArticulo(string Nombre, bool EsArticulo, IReadOnlyList<CuentaDeNivel> Cuentas, string? ExistenciasPorClase = null);

/// <summary>
/// Puerto: las cuentas contables de los artículos en una empresa, que guarda Catálogo y usa Contabilidad para repartir el
/// asiento de cada documento. Los niveles van del más cercano al más lejano: el artículo, la plantilla de la que es
/// variante, su familia y las familias de las que esta cuelga.
/// </summary>
public interface ICuentasArticulo
{
    /// <summary>Los niveles de cada artículo pedido (los que no existan no salen).</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<NivelCuentasArticulo>>> NivelesAsync(Guid empresaId, IReadOnlyCollection<Guid> productos, CancellationToken ct = default);

    /// <summary>Los niveles de una familia por su nombre, para los documentos que solo la guardan escrita; vacío si no existe.</summary>
    Task<IReadOnlyList<NivelCuentasArticulo>> NivelesDeFamiliaAsync(Guid empresaId, string familia, CancellationToken ct = default);

    /// <summary>Los niveles de una familia: ella y las familias de las que cuelga; vacío si no existe.</summary>
    Task<IReadOnlyList<NivelCuentasArticulo>> NivelesDeFamiliaAsync(Guid empresaId, Guid familiaId, CancellationToken ct = default);
}

/// <summary>Puerto: el plan contable de una empresa, para los módulos que guardan cuentas sin depender de Contabilidad.</summary>
public interface IConsultaPlanContable
{
    /// <summary>
    /// Los códigos de <paramref name="codigos"/> que la empresa <b>no</b> puede usar: ni están en su plan, ni cuelgan de una
    /// cuenta suya, ni son de una cuenta del PGC (esas se dan de alta al contabilizar).
    /// </summary>
    Task<IReadOnlyList<string>> NoAdmitidasAsync(Guid empresaId, IReadOnlyCollection<string> codigos, CancellationToken ct = default);
}
