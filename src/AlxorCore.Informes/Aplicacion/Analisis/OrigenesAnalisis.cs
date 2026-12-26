using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Informes.Aplicacion.Analisis;

/// <summary>
/// Los orígenes de datos del análisis. Todo el SQL está aquí y en los de cada área, siempre fijo: quien consulta solo elige claves, y lo que escribe
/// va en parámetros.
/// </summary>
public static class OrigenesAnalisis
{
    public static IReadOnlyList<DatosAnalisis> Todos { get; } = [.. DatosDeVentas.Todos, .. DatosDeCompras.Todos];

    public static DatosAnalisis? Buscar(string? clave) => Todos.FirstOrDefault(d => d.Clave == clave);
}

/// <summary>
/// Las dimensiones que comparten los documentos con cliente o proveedor y artículos. Cada origen de datos es una subconsulta <c>x</c> con las mismas
/// columnas (<c>cliente_id</c> o <c>proveedor_id</c>, <c>producto_id</c>, <c>comercial_id</c>…), a la que se unen las fichas.
/// </summary>
internal static class FichasDeAnalisis
{
    /// <summary>Las fichas de cada venta: el cliente (<c>c</c>), el otro del documento (<c>r</c>), el comercial (<c>co</c>) y las del artículo.</summary>
    public const string Uniones = """

        LEFT JOIN terceros.cliente c ON c.id = x.cliente_id
        LEFT JOIN terceros.cliente r ON r.id = x.otro_cliente_id
        LEFT JOIN terceros.comercial co ON co.id = x.comercial_id
        """ + DelArticulo;

    /// <summary>Las de cada compra: el proveedor (<c>pr</c>) y las del artículo.</summary>
    public const string UnionesDeCompra = """

        LEFT JOIN terceros.proveedor pr ON pr.id = x.proveedor_id
        """ + DelArticulo;

    /// <summary>
    /// El artículo (<c>p</c>), su familia con la principal de su rama y el centro de coste que hereda (<c>fa</c>), y el centro propio del artículo o
    /// el de su plantilla.
    /// </summary>
    private const string DelArticulo = """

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

    /// <summary>«PV2026/00012», como lo escriben los documentos.</summary>
    public static string Numero(string doc, string ejercicio) =>
        $"CASE WHEN coalesce({doc}.serie, '') = '' THEN {doc}.numero::text ELSE {doc}.serie || {ejercicio} || '/' || lpad({doc}.numero::text, greatest(5, length({doc}.numero::text)), '0') END";

    public static string Porcentaje(string parte, string total) => $"round(100 * {parte} / nullif({total}, 0), 2)";

    /// <summary>Un tanto por ciento de cantidades, cada una por lo que vale: kilos, horas y unidades no se pueden sumar. Lo que no tiene precio, por cantidades.</summary>
    public static string PorImporte(string parte, string total) =>
        $"coalesce({Porcentaje($"sum(({parte}) * x.importe / nullif(x.pedida, 0))", $"sum(({total}) * x.importe / nullif(x.pedida, 0))")}, {Porcentaje($"sum({parte})", $"sum({total})")})";

    private static readonly MaestroDimension Clientes = new("terceros.cliente");
    private static readonly MaestroDimension Comerciales = new("terceros.comercial");
    private static readonly MaestroDimension Familias = new("catalogo.familia");

    /// <summary>Los kilos de esas unidades: los que se guardaron en la línea o, si es antigua, los de la ficha.</summary>
    public static string Kilos(string cantidad) =>
        $"round({cantidad} * coalesce(x.kilos_por_unidad, CASE WHEN lower(p.unidad) IN ('kg', 'kilo', 'kilos', 'kilogramo', 'kilogramos') THEN 1 ELSE p.peso_neto END, 0), 6)";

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
        new("mercado", "Mercado", "Cliente", Mercado(Pais)),
        new("comercial", "Comercial", "Cliente", "coalesce(x.comercial_id::text, x.comercial_nombre)", Maestro: Comerciales),
        new("responsable", "Responsable comercial", "Cliente", "coalesce(co.responsable_id, co.id)", Maestro: Comerciales),
    ];

    private const string Pais = "upper(coalesce(nullif(x.pais, ''), nullif(c.direccion_pais, ''), 'ES'))";
    private const string PaisDelProveedor = "CASE WHEN pr.id IS NOT NULL THEN upper(coalesce(nullif(pr.direccion_pais, ''), 'ES')) END";

    private static string Mercado(string pais) =>
        $"CASE WHEN {pais} = 'ES' THEN 'Nacional' WHEN {pais} IN ({string.Join(", ", PaisesUe.Todos.Select(c => $"'{c}'"))}) THEN 'Unión Europea' WHEN {pais} IS NOT NULL THEN 'Terceros países' END";

    public static IReadOnlyList<DimensionAnalisis> Proveedor { get; } =
    [
        new("proveedor", "Proveedor", "Proveedor", "coalesce(x.proveedor_id::text, x.proveedor_nombre)", Maestro: new("terceros.proveedor")),
        new("tipo_proveedor", "Tipo de proveedor", "Proveedor", "pr.tipo"),
        new("clase_proveedor", "Proveedor o acreedor", "Proveedor", "CASE WHEN pr.es_acreedor THEN 'Acreedor' WHEN pr.id IS NOT NULL THEN 'Proveedor' END"),
        new("tipo_acreedor", "Tipo de acreedor", "Proveedor", "pr.tipo_acreedor", Escribir: Nombres(("Administracion", "Administración pública"))),
        new("provincia", "Provincia", "Proveedor", "pr.direccion_provincia"),
        new("poblacion", "Población", "Proveedor", "pr.direccion_poblacion"),
        new("pais", "País", "Proveedor", PaisDelProveedor, Escribir: p => NombresDePais.En(null, p)),
        new("mercado", "Mercado", "Proveedor", Mercado(PaisDelProveedor)),
    ];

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

    public static DimensionAnalisis Almacen { get; } = new("almacen", "Almacén", "Logística", "x.almacen_id", Maestro: new("inventario.almacen"));

    public static IReadOnlyList<DimensionAnalisis> Logistica { get; } =
    [
        Almacen,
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
