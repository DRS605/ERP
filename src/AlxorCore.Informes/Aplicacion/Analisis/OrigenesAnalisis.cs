using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Informes.Aplicacion.Analisis;

/// <summary>
/// Los orígenes de datos del análisis. Todo el SQL está aquí y en los de cada área, siempre fijo: quien consulta solo elige claves, y lo que escribe
/// va en parámetros.
/// </summary>
public static class OrigenesAnalisis
{
    public static IReadOnlyList<DatosAnalisis> Todos { get; } = [.. DatosDeVentas.Todos];

    public static DatosAnalisis? Buscar(string? clave) => Todos.FirstOrDefault(d => d.Clave == clave);
}

/// <summary>
/// Las dimensiones que comparten los documentos con cliente y artículos. Cada origen de datos es una subconsulta <c>x</c> con las mismas columnas
/// (<c>cliente_id</c>, <c>producto_id</c>, <c>comercial_id</c>…), a la que se unen las fichas.
/// </summary>
internal static class FichasDeAnalisis
{
    /// <summary>
    /// Las fichas de cada registro: el cliente (<c>c</c>), el otro del documento (<c>r</c>), el comercial (<c>co</c>), el artículo (<c>p</c>), su
    /// familia con la principal de su rama y el centro de coste que hereda (<c>fa</c>), y el centro propio del artículo o el de su plantilla.
    /// </summary>
    public const string Uniones = """

        LEFT JOIN terceros.cliente c ON c.id = x.cliente_id
        LEFT JOIN terceros.cliente r ON r.id = x.otro_cliente_id
        LEFT JOIN terceros.comercial co ON co.id = x.comercial_id
        LEFT JOIN catalogo.producto p ON p.id = x.producto_id
        LEFT JOIN (
            WITH RECURSIVE rama AS (
                SELECT f.id, f.id AS principal_id, cf.centro_coste_id
                FROM catalogo.familia f LEFT JOIN catalogo.centro_coste_articulo cf ON cf.familia_id = f.id AND cf.empresa_id = @empresa
                WHERE f.padre_id IS NULL
                UNION ALL
                SELECT f.id, rama.principal_id, coalesce(cf.centro_coste_id, rama.centro_coste_id)
                FROM catalogo.familia f JOIN rama ON rama.id = f.padre_id LEFT JOIN catalogo.centro_coste_articulo cf ON cf.familia_id = f.id AND cf.empresa_id = @empresa)
            SELECT id, principal_id, centro_coste_id FROM rama) fa ON fa.id = p.familia_id
        LEFT JOIN catalogo.centro_coste_articulo ca ON ca.producto_id = x.producto_id AND ca.empresa_id = @empresa
        LEFT JOIN catalogo.centro_coste_articulo cp ON cp.producto_id = p.producto_padre_id AND cp.empresa_id = @empresa
        """;

    /// <summary>El centro de coste del artículo: el suyo, el de su plantilla o el de su familia.</summary>
    public const string CentroDelArticulo = "coalesce(ca.centro_coste_id, cp.centro_coste_id, fa.centro_coste_id)";

    private static readonly MaestroDimension Clientes = new("terceros.cliente");
    private static readonly MaestroDimension Comerciales = new("terceros.comercial");
    private static readonly MaestroDimension Familias = new("catalogo.familia");

    /// <summary>Los kilos de esas unidades: los que se guardaron en la línea o, si es antigua, los de la ficha.</summary>
    public static string Kilos(string cantidad) =>
        $"{cantidad} * coalesce(x.kilos_por_unidad, CASE WHEN lower(p.unidad) IN ('kg', 'kilo', 'kilos', 'kilogramo', 'kilogramos') THEN 1 ELSE p.peso_neto END, 0)";

    /// <summary>Los bultos de esas unidades, contando entero el que no va lleno.</summary>
    public static string Bultos(string cantidad) => $"sign({cantidad}) * ceil(round(abs({cantidad}) / nullif(x.unidades_por_bulto, 0), 6))";

    /// <param name="otro">El nombre del otro cliente del documento: a quien se entrega o a quien se factura, cuando no son el mismo.</param>
    /// <param name="recibe">Cuál de los dos recibe la mercancía: su zona de reparto es la que cuenta.</param>
    public static IReadOnlyList<DimensionAnalisis> Cliente(string otro, string recibe) =>
    [
        new("cliente", "Cliente", "Cliente", "coalesce(x.cliente_id::text, x.cliente_nombre)", Maestro: Clientes),
        new("otro_cliente", otro, "Cliente", "coalesce(x.otro_cliente_id::text, x.otro_cliente_nombre)", Maestro: Clientes),
        new("tipo_cliente", "Tipo de cliente", "Cliente", "c.tipo"),
        new("zona", "Zona de reparto", "Cliente", $"{recibe}.zona_reparto_id", Maestro: new("terceros.zona_reparto")),
        new("provincia", "Provincia", "Cliente", "coalesce(nullif(c.direccion_provincia, ''), x.provincia)"),
        new("poblacion", "Población", "Cliente", "coalesce(nullif(c.direccion_poblacion, ''), x.poblacion)"),
        new("pais", "País", "Cliente", Pais, Escribir: p => NombresDePais.En(null, p)),
        new("mercado", "Mercado", "Cliente", $"CASE WHEN {Pais} = 'ES' THEN 'Nacional' WHEN {Pais} IN ({string.Join(", ", PaisesUe.Todos.Select(c => $"'{c}'"))}) THEN 'Unión Europea' ELSE 'Terceros países' END"),
        new("comercial", "Comercial", "Cliente", "coalesce(x.comercial_id::text, x.comercial_nombre)", Maestro: Comerciales),
        new("responsable", "Responsable comercial", "Cliente", "coalesce(co.responsable_id, co.id)", Maestro: Comerciales),
    ];

    private const string Pais = "upper(coalesce(nullif(x.pais, ''), nullif(c.direccion_pais, ''), 'ES'))";

    public static IReadOnlyList<DimensionAnalisis> Articulo { get; } =
    [
        new("articulo", "Artículo", "Artículo", "coalesce(x.producto_id::text, x.descripcion)", Maestro: new("catalogo.producto", "referencia")),
        new("familia", "Familia", "Artículo", "p.familia_id", Maestro: Familias),
        new("familia_principal", "Familia principal", "Artículo", "fa.principal_id", Maestro: Familias),
        new("marca", "Marca", "Artículo", "coalesce(p.marca_id::text, p.marca)", Maestro: new("catalogo.marca", null)),
        new("tipo_articulo", "Tipo de artículo", "Artículo", "p.tipo"),
        new("unidad", "Unidad", "Artículo", "p.unidad"),
        new("actividad", "Actividad", "Artículo", "coalesce(x.actividad_id, p.actividad_negocio_id)", Maestro: new("organizacion.actividad_negocio", null)),
    ];

    public static IReadOnlyList<DimensionAnalisis> Logistica { get; } =
    [
        new("almacen", "Almacén", "Logística", "x.almacen_id", Maestro: new("inventario.almacen")),
        new("transportista", "Transportista", "Logística", "coalesce(x.transportista_id::text, x.transportista_nombre)", Maestro: new("terceros.transportista")),
    ];

    /// <param name="centro">El centro de coste de cada registro.</param>
    public static IReadOnlyList<DimensionAnalisis> Condiciones(string centro) =>
    [
        new("forma_pago", "Forma de pago", "Documento", "coalesce(x.forma_pago_id::text, x.forma_pago_nombre)", Maestro: new("organizacion.forma_pago")),
        new("divisa", "Divisa", "Documento", "x.divisa"),
        new("centro", "Centro de coste", "Documento", centro, Maestro: new("analitica.centro_coste")),
    ];

    /// <summary>Lo que se lee de cada valor guardado.</summary>
    public static Func<string, string> Nombres(params (string Clave, string Nombre)[] nombres)
    {
        var tabla = nombres.ToDictionary(n => n.Clave, n => n.Nombre, StringComparer.Ordinal);
        return clave => tabla.GetValueOrDefault(clave, clave);
    }
}
