using System.Globalization;
using System.Text.RegularExpressions;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Qué se escribe en un dato de la ficha.</summary>
public enum ClaseCampo
{
    Texto = 1,
    TextoLargo = 2,
    Numero = 3,
    SiNo = 4,

    /// <summary>Uno de una lista corta (<see cref="CampoArticulo.Opciones"/>).</summary>
    Opcion = 5,
    Familia = 6,
    Marca = 7,
    Fabricante = 8,
    Proveedor = 9,
    Actividad = 10,
    Unidad = 11,
    Iva = 12,
    CentroCoste = 13,
    Fecha = 14,

    /// <summary>Varias actividades, separadas por punto y coma.</summary>
    Actividades = 15,
}

/// <summary>Un registro de otro maestro que se escribe en una ficha por su código, su NIF o su nombre.</summary>
public sealed record MaestroEscrito(Guid Id, string? Codigo, string Nombre, bool Activo = true, string? Nif = null, string? OtroNombre = null)
{
    /// <summary>Con qué se escribe en un fichero para volver a encontrarlo.</summary>
    public string Clave => Codigo ?? Nif ?? Nombre;
}

/// <summary>Lo que ponen otros módulos en una ficha: los proveedores y las actividades del grupo, y lo que la empresa exige que lleve.</summary>
public interface IMaestrosDeFicha
{
    Task<IReadOnlyList<MaestroEscrito>> ProveedoresAsync(Guid grupoId, CancellationToken ct = default);

    Task<IReadOnlyList<MaestroEscrito>> ActividadesAsync(Guid grupoId, CancellationToken ct = default);

    /// <summary>Dice por qué unos datos no valen en la empresa (le falta uno que ha hecho obligatorio), o null.</summary>
    Task<Func<DatosProducto, Error?>> ExigenciasAsync(Guid empresaId, CancellationToken ct = default);
}

/// <summary>Los registros de un maestro, por lo que se puede escribir de ellos.</summary>
public sealed class IndiceDeMaestro
{
    private readonly Dictionary<Guid, MaestroEscrito> _porId;
    private readonly ILookup<string, MaestroEscrito> _porCodigo;
    private readonly ILookup<string, MaestroEscrito> _porNif;
    private readonly ILookup<string, MaestroEscrito> _porNombre;

    public IndiceDeMaestro(IReadOnlyList<MaestroEscrito> registros)
    {
        ArgumentNullException.ThrowIfNull(registros);
        _porId = registros.ToDictionary(r => r.Id);
        _porCodigo = registros.Where(r => r.Codigo is not null).ToLookup(r => r.Codigo!, StringComparer.OrdinalIgnoreCase);
        _porNif = registros.Where(r => r.Nif is not null).ToLookup(r => Nif.Compactar(r.Nif!), StringComparer.Ordinal);
        _porNombre = registros.SelectMany(r => new[] { r.Nombre, r.OtroNombre }.OfType<string>().Select(CamposArticulo.Titulo).Distinct().Select(n => (Nombre: n, Registro: r)))
            .ToLookup(x => x.Nombre, x => x.Registro, StringComparer.Ordinal);
    }

    public MaestroEscrito? Con(Guid? id) => id is { } i ? _porId.GetValueOrDefault(i) : null;

    /// <summary>Los que tienen ese código; si ninguno, ese NIF, y si tampoco, ese nombre. Entre varios, el único que esté de alta.</summary>
    public IReadOnlyList<MaestroEscrito> Con(string texto)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var son = new[] { _porCodigo[texto], _porNif[Nif.Compactar(texto)], _porNombre[CamposArticulo.Titulo(texto)] }.Select(e => e.ToList()).FirstOrDefault(e => e.Count > 0) ?? [];
        return son.Count > 1 && son.Count(m => m.Activo) == 1 ? son.Where(m => m.Activo).ToList() : son;
    }
}

/// <summary>Las familias del grupo, por su código, su ruta o su nombre.</summary>
public sealed class IndiceDeFamilias
{
    private readonly IReadOnlyList<FamiliaDto> _familias;
    private readonly Dictionary<Guid, FamiliaDto> _porId;
    private readonly Dictionary<string, FamiliaDto?> _escritas = new(StringComparer.Ordinal);

    public IndiceDeFamilias(IReadOnlyList<FamiliaDto> familias)
    {
        ArgumentNullException.ThrowIfNull(familias);
        _familias = familias;
        _porId = familias.ToDictionary(f => f.Id);
    }

    public FamiliaDto? Con(Guid? id) => id is { } i ? _porId.GetValueOrDefault(i) : null;

    public FamiliaDto? Con(string texto)
    {
        if (!_escritas.TryGetValue(texto, out var familia))
        {
            _escritas[texto] = familia = ArbolFamilias.Buscar(_familias, texto);
        }

        return familia;
    }
}

/// <summary>Lo que hace falta para leer y escribir los datos de una ficha con las palabras de una persona.</summary>
public sealed record MaestrosDeFicha(CatalogoIva Iva, IndiceDeFamilias Familias, IndiceDeMaestro Proveedores, IndiceDeMaestro Actividades, IReadOnlyList<CentroCosteRef> Centros,
    IReadOnlyDictionary<Guid, MercanciaPeligrosa> Peligrosas);

/// <summary>Una ficha entera, con lo que no está en el artículo: sus características, sus cuentas y su centro de coste en la empresa.</summary>
/// <param name="Caracteristicas">El valor de hoy de cada una, como se guarda.</param>
public sealed record FichaDeArticulo(ProductoDto Articulo, IReadOnlyDictionary<Guid, string> Caracteristicas, IReadOnlyDictionary<UsoCuentaArticulo, string> Cuentas, Guid? CentroCosteId);

/// <summary>Lo que se va poniendo en una ficha antes de guardarla.</summary>
public sealed class EdicionArticulo
{
    public EdicionArticulo(ProductoDto? actual, MaestrosDeFicha maestros, bool puntoDeMillares = false)
    {
        Actual = actual;
        Maestros = maestros;
        PuntoDeMillares = puntoDeMillares;
        Datos = actual is null ? new DatosProducto("", 0m) : DatosProducto.Desde(actual);
    }

    /// <summary>Cómo estaba el artículo; null si es nuevo.</summary>
    public ProductoDto? Actual { get; }

    public MaestrosDeFicha Maestros { get; }

    public bool PuntoDeMillares { get; }

    public DatosProducto Datos { get; set; }

    public bool? Activo { get; set; }

    public decimal? PrecioConIva { get; set; }

    public decimal? StockMinimo { get; set; }

    public decimal? StockMaximo { get; set; }

    public decimal? StockSeguridad { get; set; }

    public int? PlazoEntregaDias { get; set; }

    public bool ConNiveles => (StockMinimo ?? StockMaximo ?? StockSeguridad ?? PlazoEntregaDias) is not null;

    /// <summary>Número ONU y grupo de embalaje, para buscar la mercancía peligrosa. Vacío = que deje de serlo.</summary>
    public string? NumeroOnu { get; set; }

    public string? GrupoEmbalaje { get; set; }

    /// <summary>Los códigos de barras que no son el principal, si se han escrito.</summary>
    public IReadOnlyList<DatosCodigoBarras>? OtrosCodigos { get; set; }

    public Dictionary<Guid, string?> Caracteristicas { get; } = [];

    public Dictionary<UsoCuentaArticulo, string?> Cuentas { get; } = [];

    /// <summary>El centro de coste, si se ha escrito: con <c>Centro</c> null se le quita.</summary>
    public (bool Escrito, Guid? Centro) CentroCoste { get; set; }

    /// <summary>Junta lo que depende de más de una columna: el precio con IVA y los códigos de barras.</summary>
    public void Cerrar()
    {
        if (PrecioConIva is { } conIva)
        {
            var iva = Maestros.Iva.Porcentaje(Datos.CodigoIva ?? "");
            var sinIva = Redondeo.Precio(conIva / (1m + (iva / 100m)));
            // Un precio con cuatro decimales no siempre vuelve al de antes: si con IVA es el mismo, no cambia.
            var mismo = Actual is not null && Redondeo.Dos(Actual.PrecioUnitario * (1m + (iva / 100m))) == Redondeo.Dos(conIva);
            Datos = Datos with { PrecioUnitario = mismo ? Actual!.PrecioUnitario : sinIva };
        }

        if (OtrosCodigos is { } otros)
        {
            var principal = Datos.CodigoBarras;
            var claves = CodigosBarras.Claves(principal);
            var actual = Actual?.CodigosBarras?.FirstOrDefault(c => c.Codigo == principal);
            Datos = Datos with
            {
                CodigosBarras = [.. principal is null ? [] : new[] { new DatosCodigoBarras(principal, actual?.Unidad, true, actual?.Tipo) },
                    .. otros.Where(o => !CodigosBarras.Claves(o.Codigo).Intersect(claves).Any())],
            };
        }
    }
}

/// <summary>Un dato de la ficha: cómo se llama, con qué títulos viene en un fichero, cómo se lee y cómo se pone.</summary>
/// <param name="Titulos">Cómo se titula su columna, del nombre más claro al más dudoso, sin tildes, signos ni mayúsculas.</param>
/// <param name="Leer">Su valor en una ficha: texto, número o sí/no. Null = no tiene.</param>
/// <param name="Poner">Lo pone en la ficha que se edita; con null lo quita. Devuelve por qué no se puede, o null.</param>
public sealed record CampoArticulo(string Clave, string Nombre, string Grupo, ClaseCampo Clase, IReadOnlyList<string> Titulos,
    Func<FichaDeArticulo, MaestrosDeFicha, object?> Leer, Func<EdicionArticulo, string?, string?> Poner)
{
    /// <summary>Qué se escribe, si no es evidente.</summary>
    public string? Ayuda { get; init; }

    public IReadOnlyList<string> Opciones { get; init; } = [];

    /// <summary>Tiene sentido poner el mismo valor en muchos artículos a la vez.</summary>
    public bool EnBloque { get; init; } = true;

    /// <summary>Sale al exportar los artículos. No, si repite otro dato.</summary>
    public bool Exportable { get; init; } = true;

    /// <summary>Con lo que se escribe para leerlo: el nombre del proveedor en lugar de su código.</summary>
    public Func<FichaDeArticulo, MaestrosDeFicha, object?>? Mostrar { get; init; }

    /// <summary>¿Dice lo escrito lo que ya tiene la ficha? Lo que no cambia no se toca ni se comprueba.</summary>
    public bool EsIgual(FichaDeArticulo ficha, MaestrosDeFicha maestros, string? texto, bool puntoDeMillares = false) => Leer(ficha, maestros) switch
    {
        null => texto is null && Exportable,
        bool si => CamposArticulo.SiONo(texto) == si,
        decimal n => texto is null ? n == 0m : NumeroEscrito.TryLeer(texto, out var x, puntoDeMillares) && x == n,
        int n => texto is null ? n == 0 : NumeroEscrito.TryLeer(texto, out var x, puntoDeMillares) && x == n,
        var v => texto is not null && v.ToString()!.Replace("\r\n", "\n", StringComparison.Ordinal).Trim() == texto.Replace("\r\n", "\n", StringComparison.Ordinal).Trim(),
    };
}

/// <summary>Todos los datos de la ficha de un artículo que se pueden importar, exportar y cambiar en muchos a la vez.</summary>
public static partial class CamposArticulo
{
    public const string Codigo = "codigo";
    public const string CodigoNuevo = "codigoNuevo";
    public const string CodigoDeBarras = "codigoBarras";
    public const string PrecioVenta = "precioVenta";
    public const string PrecioCompra = "precioCompra";
    public const string PrecioConIva = "precioVentaConIva";

    /// <summary>Con lo que empieza la clave de una característica; sigue su id.</summary>
    public const string PrefijoCaracteristica = "caracteristica:";

    private const string Datos = "Datos";
    private const string UnidadesYCodigos = "Unidades y códigos";
    private const string Precios = "Precios e impuestos";
    private const string Stock = "Compras y stock";
    private const string Logistica = "Logística";
    private const string Peligrosa = "Mercancía peligrosa";
    private const string EnvasePlastico = "Envase de plástico";
    private const string Contabilidad = "Contabilidad";
    private const string GrupoCaracteristicas = "Características";

    private static readonly (string Texto, ClaseArticulo Valor, string[] Otros)[] Clases =
    [
        ("Mercadería", ClaseArticulo.Mercaderia, ["mercaderias"]), ("Producto terminado", ClaseArticulo.ProductoTerminado, []), ("Semielaborado", ClaseArticulo.Semielaborado, []),
        ("Materia prima", ClaseArticulo.MateriaPrima, ["materias primas"]), ("Envase o embalaje", ClaseArticulo.Envase, ["envase", "envases", "embalaje"]),
        ("Servicio", ClaseArticulo.Servicio, ["servicios"]), ("Otros", ClaseArticulo.Otros, ["otro", "otros aprovisionamientos"]),
    ];

    private static readonly string[] SoloBien = ["bien", "bienes", "producto", "productos", "articulo", "mercancia"];

    private static readonly (string Texto, SeguimientoArticulo Valor, string[] Otros)[] Trazabilidades =
    [
        ("Sin lote ni serie", SeguimientoArticulo.Ninguno, ["no", "n", "ninguna", "ninguno"]), ("Por lote", SeguimientoArticulo.Lote, ["lote", "lotes", "si", "s"]),
        ("Por número de serie", SeguimientoArticulo.Serie, ["serie", "numero de serie"]),
    ];

    private static readonly (string Texto, OrdenSalidaLote Valor, string[] Otros)[] Salidas =
    [
        ("El que antes caduca (FEFO)", OrdenSalidaLote.Caducidad, ["fefo", "caducidad", "el que antes caduca"]),
        ("El que antes entró (FIFO)", OrdenSalidaLote.Antiguedad, ["fifo", "antiguedad", "el mas antiguo", "el que antes entro"]),
    ];

    private static readonly (string Texto, RegimenAdr Valor, string[] Otros)[] Regimenes =
    [
        ("ADR completo", RegimenAdr.Completo, ["completo", "adr", "si"]), ("Cantidad limitada (LQ)", RegimenAdr.CantidadLimitada, ["lq", "cantidad limitada", "cantidades limitadas"]),
        ("Exento (disposición especial 375)", RegimenAdr.Exento, ["exento", "exenta", "375"]),
    ];

    private static readonly (string Texto, ClavePlastico Valor, string[] Otros)[] Plasticos =
    [
        ("Envase", ClavePlastico.Envase, ["envases", "a", "si"]), ("Semielaborado", ClavePlastico.Semielaborado, ["semielaborados", "b"]), ("Cierre o complemento", ClavePlastico.Cierre, ["cierre", "cierres", "c"]),
    ];

    private static readonly (string Texto, RegimenPlastico Valor, string[] Otros)[] RegimenesPlastico =
    [
        ("Tributa", RegimenPlastico.Sujeto, ["sujeto", "si"]), ("No sujeto: no se entrega con la mercancía", RegimenPlastico.NoSeEntregaConMercancia, ["no se entrega con la mercancia"]),
        ("No sujeto: pintura, tinta, laca o adhesivo", RegimenPlastico.PinturasYAdhesivos, ["pinturas y adhesivos"]), ("Exento: medicamentos y usos sanitarios", RegimenPlastico.Sanitario, ["sanitario"]),
        ("Exento: rollos para ensilar", RegimenPlastico.Ensilado, ["ensilado"]), ("Exento: no se usa para envases", RegimenPlastico.OtroDestino, ["otro destino"]),
    ];

    /// <summary>Los que tiene cualquier artículo, en el orden de la ficha. Con las características, <see cref="Con"/>.</summary>
    public static IReadOnlyList<CampoArticulo> Todos { get; } =
    [
        // La columna de código identifica al artículo; en uno que ya existe no lo cambia.
        new(Codigo, "Código", Datos, ClaseCampo.Texto, ["codigo", "codigo articulo", "codigo del articulo", "cod articulo", "cod", "referencia", "ref", "sku", "nuestro codigo", "codigo interno", "item", "code"],
            (f, _) => f.Articulo.Referencia, (e, v) => Con(e, e.Actual is null ? e.Datos with { Referencia = v } : e.Datos)) { EnBloque = false, Ayuda = "Con el de un artículo que ya existe, se cambia ese. Vacío, se le pone el siguiente." },
        new(CodigoNuevo, "Código nuevo", Datos, ClaseCampo.Texto, ["codigo nuevo", "nuevo codigo", "nueva referencia"], (f, _) => f.Articulo.Referencia, (e, v) => v is null ? null : Con(e, e.Datos with { Referencia = v }))
            { EnBloque = false, Exportable = false, Ayuda = "Para cambiar el código de un artículo que ya existe." },
        new(CodigoDeBarras, "Código de barras", Datos, ClaseCampo.Texto, ["codigo de barras", "codigo barras", "cod barras", "ean", "ean13", "ean 13", "gtin", "barcode"],
            (f, _) => f.Articulo.CodigoBarras, (e, v) => Con(e, e.Datos with { CodigoBarras = v })) { EnBloque = false, Ayuda = "El principal. Si no hay columna de código, identifica al artículo." },
        new("nombre", "Nombre", Datos, ClaseCampo.Texto, ["nombre", "nombre del articulo", "articulo", "producto", "denominacion", "descripcion", "concepto", "description"],
            (f, _) => f.Articulo.Nombre, (e, v) => v is null ? "El nombre no puede quedar vacío." : Con(e, e.Datos with { Nombre = v })) { EnBloque = false },
        Texto("descripcionCorta", "Descripción corta", Datos, p => p.DescripcionCorta, (d, v) => d with { DescripcionCorta = v }, "descripcion corta", "descripcion abreviada", "nombre corto", "iniciales"),
        Texto("descripcion", "Descripción comercial", Datos, p => p.Descripcion, (d, v) => d with { Descripcion = v }, "descripcion comercial", "descripcion larga", "descripcion ampliada", "descripcion detallada",
            "descripcion") with { Clase = ClaseCampo.TextoLargo },
        Texto("alias", "Alias", Datos, p => p.Alias, (d, v) => d with { Alias = v }, "alias", "otros nombres", "palabras clave"),
        .. Idiomas.Traducibles.Select(NombreEn),
        new("clase", "Clase", Datos, ClaseCampo.Opcion, ["clase", "clase de articulo", "tipo de articulo", "tipo articulo", "tipo"], (f, _) => TextoDe(Clases, f.Articulo.Clase), PonerClase) { Opciones = Lista(Clases) },
        new("familia", "Familia", Datos, ClaseCampo.Familia, ["familia", "codigo familia", "codigo de familia", "categoria", "subfamilia", "grupo", "seccion"],
            (f, m) => m.Familias.Con(f.Articulo.FamiliaId)?.RutaCompleta ?? f.Articulo.Familia, PonerFamilia) { Ayuda = "Su código, su nombre o su ruta («Bebidas > Zumos»)." },
        new("marca", "Marca", Datos, ClaseCampo.Marca, ["marca", "marca comercial", "brand"], (f, _) => f.Articulo.Marca, (e, v) => Con(e, e.Datos with { Marca = v, MarcaId = v is null ? null : e.Datos.MarcaId }))
            { Ayuda = "Si no existe, se crea." },
        new("fabricante", "Fabricante", Datos, ClaseCampo.Fabricante, ["fabricante", "manufacturer"], (f, _) => f.Articulo.Fabricante,
            (e, v) => Con(e, e.Datos with { Fabricante = v, FabricanteId = v is null ? null : e.Datos.FabricanteId })) { Ayuda = "Si no existe, se crea." },
        new("actividad", "Actividad de negocio", Datos, ClaseCampo.Actividad, ["actividad", "actividad de negocio", "linea de negocio", "division"], (f, m) => m.Actividades.Con(f.Articulo.ActividadNegocioId)?.Nombre,
            (e, v) => Buscar(e.Maestros.Actividades, v, "la actividad", e.Actual?.ActividadNegocioId, id => e.Datos = e.Datos with { ActividadNegocioId = id })),
        new("otrasActividades", "Otras actividades", Datos, ClaseCampo.Actividades, ["otras actividades", "actividades", "mas actividades", "otras lineas de negocio"],
            (f, m) => string.Join("; ", (f.Articulo.OtrasActividades ?? []).Select(id => m.Actividades.Con(id)?.Nombre).OfType<string>()) is { Length: > 0 } todas ? todas : null, PonerActividades)
            { Ayuda = "Las demás que también lo usan, separadas por «;»." },
        SiNo("seVende", "Se vende", Datos, p => p.SeVende, (d, v) => d with { SeVende = v }, "se vende", "vendible", "uso ventas", "para venta"),
        SiNo("seCompra", "Se compra", Datos, p => p.SeCompra, (d, v) => d with { SeCompra = v }, "se compra", "comprable", "uso compras", "para compra"),
        new("activo", "Activo", Datos, ClaseCampo.SiNo, ["activo", "en alta", "situacion", "estado"], (f, _) => f.Articulo.Activo, PonerActivo) { Ayuda = "«No» lo da de baja: deja de ofrecerse en los documentos nuevos." },
        Texto("observaciones", "Observaciones", Datos, p => p.Observaciones, (d, v) => d with { Observaciones = v }, "observaciones", "notas", "comentarios", "notas internas") with { Clase = ClaseCampo.TextoLargo },

        new("unidad", "Unidad", UnidadesYCodigos, ClaseCampo.Unidad, ["unidad", "unidad de medida", "unidad medida", "unidad base", "ud", "um", "u m", "uom"], (f, _) => f.Articulo.Unidad,
            (e, v) => v is null ? "La unidad no puede quedar vacía." : Con(e, e.Datos with { Unidad = v })) { EnBloque = false, Ayuda = "En la que se cuenta: ud, kg, l, h… Si no existe, se crea." },
        new("unidadCompra", "Unidad de compra", UnidadesYCodigos, ClaseCampo.Unidad, ["unidad compra", "unidad de compra", "unidad para comprar"], (f, _) => f.Articulo.UnidadCompra,
            (e, v) => Con(e, e.Datos with { UnidadCompra = v, FactorCompra = v is null ? 1m : e.Datos.FactorCompra })),
        Numero("factorCompra", "Unidades por unidad de compra", UnidadesYCodigos, p => p.UnidadCompra is null ? null : p.FactorCompra, (d, v) => d with { FactorCompra = v ?? 1m }, "factor compra", "factor de compra",
            "unidades por unidad de compra", "unidades de compra"),
        new("unidadVenta", "Unidad de venta", UnidadesYCodigos, ClaseCampo.Unidad, ["unidad venta", "unidad de venta", "unidad para vender"], (f, _) => f.Articulo.UnidadVenta,
            (e, v) => Con(e, e.Datos with { UnidadVenta = v, FactorVenta = v is null ? 1m : e.Datos.FactorVenta })),
        Numero("factorVenta", "Unidades por unidad de venta", UnidadesYCodigos, p => p.UnidadVenta is null ? null : p.FactorVenta, (d, v) => d with { FactorVenta = v ?? 1m }, "factor venta", "factor de venta",
            "unidades por unidad de venta", "unidades de venta"),
        new("unidades", "Todas sus unidades", UnidadesYCodigos, ClaseCampo.Texto, ["todas sus unidades", "otras unidades"], (f, _) => EscribirUnidades(f.Articulo), PonerUnidades)
            { Ayuda = "Lo que contiene cada una, separadas por punto y coma: «caja = 12; palé = 60 caja»." },
        new("codigosBarras", "Otros códigos de barras", UnidadesYCodigos, ClaseCampo.Texto, ["otros codigos de barras", "codigos de barras", "otros codigos", "otros ean"], (f, _) => EscribirCodigos(f.Articulo), PonerCodigos)
            { EnBloque = false, Ayuda = "Además del principal, cada uno con su unidad, separados por punto y coma: «18412345678902 caja»." },

        Numero(PrecioCompra, "Precio de compra", Precios, p => p.PrecioCompra, (d, v) => d with { PrecioCompra = v ?? 0m }, "precio compra", "precio de compra", "coste", "costo", "compra", "precio coste", "precio de coste", "pvd"),
        new("iva", "IVA de venta", Precios, ClaseCampo.Iva, ["iva", "iva de venta", "iva venta", "codigo iva", "tipo iva", "tipo de iva", "impuesto"], (f, _) => f.Articulo.CodigoIva,
            (e, v) => v is null ? "El IVA no puede quedar vacío." : Con(e, e.Datos with { CodigoIva = e.Maestros.Iva.Leer(v) })) { Ayuda = "El tanto por ciento o el código: 21, 10, IVA4…" },
        new("ivaCompra", "IVA de compra", Precios, ClaseCampo.Iva, ["iva compra", "iva de compra", "codigo iva compra"], (f, _) => f.Articulo.CodigoIvaCompra,
            (e, v) => Con(e, e.Datos with { CodigoIvaCompra = v is null ? null : e.Maestros.Iva.Leer(v) })) { Ayuda = "Solo si no es el de venta." },
        SiNo("sinRecargo", "Sin recargo de equivalencia", Precios, p => p.SinRecargo, (d, v) => d with { SinRecargo = v }, "sin recargo", "sin recargo de equivalencia", "exento de recargo"),
        // Va después del IVA porque depende de él, y antes del precio sin IVA, que manda si vienen los dos.
        new(PrecioConIva, "Precio de venta con IVA", Precios, ClaseCampo.Numero, ["precio con iva", "precio de venta con iva", "precio venta con iva", "pvp con iva", "pvp iva incluido", "precio iva incluido"],
            (f, _) => null, (e, v) => LeerNumero(e, v, n => e.PrecioConIva = n)) { EnBloque = false, Exportable = false, Ayuda = "Si viene también el precio sin IVA, manda ese." },
        new(PrecioVenta, "Precio de venta", Precios, ClaseCampo.Numero, ["precio venta", "precio de venta", "precio", "precio unitario", "pvp", "p v p", "tarifa", "importe", "precio sin iva", "pvp sin iva", "price"],
            (f, _) => f.Articulo.PrecioUnitario, (e, v) => LeerNumero(e, v, n =>
            {
                e.PrecioConIva = null;
                e.Datos = e.Datos with { PrecioUnitario = n ?? 0m };
            })) { Ayuda = "Sin IVA, por unidad base." },
        Numero("comision", "Comisión del comercial (%)", Precios, p => p.ComisionVenta, (d, v) => d with { ComisionVenta = v }, "comision", "comision del comercial", "comision venta", "comision de venta"),

        new("proveedor", "Proveedor habitual", Stock, ClaseCampo.Proveedor, ["proveedor", "proveedor habitual", "codigo proveedor", "codigo de proveedor", "nif proveedor"], (f, m) => m.Proveedores.Con(f.Articulo.ProveedorHabitualId)?.Clave,
            (e, v) => Buscar(e.Maestros.Proveedores, v, "el proveedor", e.Actual?.ProveedorHabitualId, id => e.Datos = e.Datos with { ProveedorHabitualId = id }))
            { Ayuda = "Su código, su NIF o su nombre.", Mostrar = (f, m) => m.Proveedores.Con(f.Articulo.ProveedorHabitualId)?.Nombre },
        SiNo("controlarStock", "Control de stock", Stock, p => p.ControlarStock, (d, v) => d with { ControlarStock = v }, "control de stock", "controlar stock", "stock controlado", "lleva stock"),
        new("trazabilidad", "Trazabilidad", Stock, ClaseCampo.Opcion, ["trazabilidad", "seguimiento", "control de lote", "control de lotes"], (f, _) => TextoDe(Trazabilidades, f.Articulo.Seguimiento),
            (e, v) => Elegir(Trazabilidades, v, SeguimientoArticulo.Ninguno, s =>
            {
                // Lo que va por lote o por número de serie lleva existencias, aunque no haya columna que lo diga.
                e.Datos = e.Datos with { Seguimiento = s, ControlarStock = s == SeguimientoArticulo.Ninguno ? e.Datos.ControlarStock : e.Datos.ControlarStock ?? true };
            })) { Opciones = Lista(Trazabilidades) },
        Entero("vidaUtil", "Vida útil (días)", Stock, p => p.VidaUtilDias, (e, v) => e.Datos = e.Datos with { VidaUtilDias = v }, "vida util", "dias de vida util", "dias vida util", "vida util dias", "caducidad en dias"),
        Entero("diasMinimos", "Días mínimos al servir", Stock, p => p.DiasMinimosVida, (e, v) => e.Datos = e.Datos with { DiasMinimosVida = v }, "dias minimos", "dias minimos de vida", "dias minimos al servir"),
        new("salidaLotes", "Qué lote sale antes", Stock, ClaseCampo.Opcion, ["salida de lotes", "salida lotes", "orden de salida", "que lote sale antes"],
            (f, _) => f.Articulo.Seguimiento == SeguimientoArticulo.Lote ? TextoDe(Salidas, f.Articulo.SalidaLotes) : null,
            (e, v) => Elegir(Salidas, v, OrdenSalidaLote.Caducidad, s => e.Datos = e.Datos with { SalidaLotes = s })) { Opciones = Lista(Salidas) },
        Nivel("stockMinimo", "Stock mínimo", p => p.StockMinimo, (e, v) => e.StockMinimo = v, "stock minimo", "existencias minimas", "minimo"),
        Nivel("stockMaximo", "Stock máximo", p => p.StockMaximo, (e, v) => e.StockMaximo = v, "stock maximo", "existencias maximas", "maximo"),
        Nivel("stockSeguridad", "Stock de seguridad", p => p.StockSeguridad, (e, v) => e.StockSeguridad = v, "stock de seguridad", "stock seguridad"),
        Entero("plazoEntrega", "Plazo de entrega (días)", Stock, p => p.PlazoEntregaDias == 0 ? null : p.PlazoEntregaDias, (e, v) => e.PlazoEntregaDias = v ?? 0, "plazo de entrega", "plazo entrega", "plazo de entrega dias", "plazo",
            "lead time"),

        Medida("pesoNeto", "Peso neto (kg)", p => p.PesoNeto, (d, v) => d with { PesoNeto = v }, "peso neto", "peso", "peso neto kg", "peso kg"),
        Medida("pesoBruto", "Peso bruto (kg)", p => p.PesoBruto, (d, v) => d with { PesoBruto = v }, "peso bruto", "peso bruto kg"),
        Medida("alto", "Alto (cm)", p => p.Alto, (d, v) => d with { Alto = v }, "alto", "alto cm", "altura"),
        Medida("ancho", "Ancho (cm)", p => p.Ancho, (d, v) => d with { Ancho = v }, "ancho", "ancho cm", "anchura"),
        Medida("fondo", "Fondo (cm)", p => p.Fondo, (d, v) => d with { Fondo = v }, "fondo", "largo", "fondo cm", "largo cm", "profundidad"),
        Medida("volumen", "Volumen (dm³)", p => p.Volumen, (d, v) => d with { Volumen = v }, "volumen", "volumen dm3", "volumen dm", "volumen l", "volumen litros"),
        new("bulto", "Bulto en el que se transporta", Logistica, ClaseCampo.Unidad, ["bulto", "bulto en el que se transporta", "unidad de bulto", "unidad bulto", "embalaje"], (f, _) => f.Articulo.UnidadBulto,
            (e, v) => Con(e, e.Datos with { UnidadBulto = v })) { Ayuda = "Una de sus unidades. Vacío, la de venta." },
        Texto("paisOrigen", "País de origen", Logistica, p => p.PaisOrigen, (d, v) => d with { PaisOrigen = v }, "pais de origen", "pais origen", "origen") with { Ayuda = "Sus dos letras: ES, FR, MA…" },
        new("codigoMercancia", "Código de mercancía", Logistica, ClaseCampo.Texto, ["codigo intrastat", "intrastat", "codigo de mercancia", "codigo mercancia", "codigo nc", "codigo taric", "nomenclatura combinada", "partida arancelaria"],
            (f, _) => f.Articulo.CodigoIntrastat, (e, v) => Con(e, e.Datos with { CodigoIntrastat = CodigoMercancia.DeHojaDeCalculo(v) })) { Ayuda = "Ocho cifras (nomenclatura combinada) o diez (TARIC)." },
        Medida("unidadesSuplementarias", "Unidades suplementarias por unidad", p => p.FactorSuplementario, (d, v) => d with { FactorSuplementario = v }, "unidades suplementarias", "factor suplementario",
            "unidades suplementarias por unidad"),

        new("onu", "Número ONU", Peligrosa, ClaseCampo.Texto, ["numero onu", "n onu", "no onu", "onu"], (f, m) => Peligrosidad(f, m)?.NumeroOnu, (e, v) =>
        {
            e.NumeroOnu = v ?? "";
            return null;
        }) { Ayuda = "Cuatro cifras, con su grupo de embalaje si tiene varios («1263 II»)." },
        new("grupoEmbalaje", "Grupo de embalaje", Peligrosa, ClaseCampo.Texto, ["grupo de embalaje", "grupo embalaje"], (f, m) => Peligrosidad(f, m)?.GrupoEmbalaje?.ToString(), (e, v) =>
        {
            e.GrupoEmbalaje = v;
            return null;
        }) { Ayuda = "I, II o III." },
        Texto("nombreTecnico", "Nombre técnico (ADR)", Peligrosa, p => p.AdrNombreTecnico, (d, v) => d with { AdrNombreTecnico = v }, "nombre tecnico", "nombre tecnico adr"),
        new("regimenAdr", "Régimen de transporte (ADR)", Peligrosa, ClaseCampo.Opcion, ["regimen adr", "regimen de transporte adr", "transporte adr", "adr"], (f, _) => f.Articulo.AdrRegimen is { } r ? TextoDe(Regimenes, r) : null,
            (e, v) => Elegir(Regimenes, v, RegimenAdr.Completo, r => e.Datos = e.Datos with { AdrRegimen = r })) { Opciones = Lista(Regimenes) },
        Numero("cantidadAdr", "Cantidad peligrosa por unidad", Peligrosa, p => p.AdrCantidad, (d, v) => d with { AdrCantidad = v }, "cantidad adr", "cantidad peligrosa", "contenido adr", "cantidad peligrosa por unidad")
            with { Ayuda = "Litros o kilos. Vacío, los que salgan de su unidad o de su peso." },
        SiNo("contaminante", "Peligroso para el medio ambiente", Peligrosa, p => p.AdrContaminante, (d, v) => d with { AdrContaminante = v }, "contaminante", "peligroso para el medio ambiente"),

        // Con los kilos basta: sin decir qué es, es un envase.
        new("plastico", "Qué es de plástico", EnvasePlastico, ClaseCampo.Opcion, ["plastico", "tipo de plastico", "clase de plastico", "que es de plastico"], (f, _) => f.Articulo.Plastico is { } p ? TextoDe(Plasticos, p.Clave) : null,
            (e, v) => v is null ? Con(e, e.Datos with { Plastico = null }) : Elegir(Plasticos, v, ClavePlastico.Envase, c => e.Datos = e.Datos with { Plastico = DePlastico(e) with { Clave = c } })) { Opciones = Lista(Plasticos) },
        new("plasticoKg", "Plástico (kg por unidad)", EnvasePlastico, ClaseCampo.Numero, ["plastico kg", "kg de plastico", "peso del plastico", "kilos de plastico", "plastico kg por unidad"], (f, _) => f.Articulo.Plastico?.Kg,
            (e, v) => LeerNumero(e, v, n => e.Datos = e.Datos with { Plastico = n is null ? null : DePlastico(e) with { Kg = n.Value } })),
        new("plasticoReciclado", "De él, reciclado (kg)", EnvasePlastico, ClaseCampo.Numero, ["plastico reciclado", "plastico reciclado kg", "kg de plastico reciclado", "de el reciclado kg"],
            (f, _) => f.Articulo.Plastico is { KgReciclado: > 0m } p ? p.KgReciclado : null, (e, v) => LeerNumero(e, v, n => SiPlastico(e, n is > 0m, p => p with { KgReciclado = n ?? 0m }))),
        new("certificadoPlastico", "Certificado del reciclado", EnvasePlastico, ClaseCampo.Texto, ["certificado plastico", "certificado de reciclado", "certificado del reciclado", "certificado del plastico"],
            (f, _) => f.Articulo.Plastico?.Certificado, (e, v) =>
            {
                SiPlastico(e, v is not null, p => p with { Certificado = v });
                return null;
            }),
        new("regimenPlastico", "Impuesto del plástico", EnvasePlastico, ClaseCampo.Opcion, ["impuesto del plastico", "regimen plastico", "regimen del plastico"], (f, _) => f.Articulo.Plastico is { } p ? TextoDe(RegimenesPlastico, p.Regimen) : null,
            (e, v) => Elegir(RegimenesPlastico, v, RegimenPlastico.Sujeto, r => SiPlastico(e, v is not null, p => p with { Regimen = r }))) { Opciones = Lista(RegimenesPlastico) },
        new("plasticoFabricado", "Lo fabrica la empresa", EnvasePlastico, ClaseCampo.SiNo, ["plastico fabricado", "fabricamos el envase", "envase propio", "lo fabrica la empresa"], (f, _) => f.Articulo.Plastico?.Fabricado,
            (e, v) => LeerSiNo(v, si => SiPlastico(e, si, p => p with { Fabricado = si }))),

        Cuenta(UsoCuentaArticulo.Ventas, "cuentaVentas", "Cuenta de ventas", "cuenta de ventas", "cuenta ventas", "cuenta de ingresos"),
        Cuenta(UsoCuentaArticulo.DevolucionVentas, "cuentaDevolucionVentas", "Cuenta de devoluciones de ventas", "cuenta de devoluciones de ventas", "cuenta devolucion ventas", "cuenta de abonos"),
        Cuenta(UsoCuentaArticulo.Compras, "cuentaCompras", "Cuenta de compras", "cuenta de compras", "cuenta compras", "cuenta de gastos"),
        Cuenta(UsoCuentaArticulo.DevolucionCompras, "cuentaDevolucionCompras", "Cuenta de devoluciones de compras", "cuenta de devoluciones de compras", "cuenta devolucion compras"),
        Cuenta(UsoCuentaArticulo.Existencias, "cuentaExistencias", "Cuenta de existencias", "cuenta de existencias", "cuenta existencias", "cuenta de stock"),
        Cuenta(UsoCuentaArticulo.VariacionExistencias, "cuentaVariacion", "Cuenta de variación de existencias", "cuenta de variacion de existencias", "cuenta variacion de existencias", "cuenta variacion existencias"),
        Cuenta(UsoCuentaArticulo.Consumo, "cuentaConsumo", "Cuenta de consumo interno", "cuenta de consumo interno", "cuenta de consumo", "cuenta consumo"),
        new("centroCoste", "Centro de coste", Contabilidad, ClaseCampo.CentroCoste, ["centro de coste", "centro coste", "centro"], (f, m) => m.Centros.FirstOrDefault(c => c.Id == f.CentroCosteId)?.Codigo, PonerCentro) { Ayuda = "Su código." },
    ];

    /// <summary>Los de cualquier artículo y las características del grupo.</summary>
    public static IReadOnlyList<CampoArticulo> Con(IReadOnlyList<Caracteristica> caracteristicas)
    {
        ArgumentNullException.ThrowIfNull(caracteristicas);
        // Una que se llama como un dato de la ficha tiene su columna con delante «característica».
        var cogidos = Todos.SelectMany(c => c.Titulos).ToHashSet(StringComparer.Ordinal);
        return
        [
            .. Todos,
            .. caracteristicas.Where(c => c.Activa).OrderBy(c => c.Nombre, StringComparer.OrdinalIgnoreCase).Select(c =>
            {
                var titulo = Titulo(c.Nombre);
                var repetida = cogidos.Contains(titulo);
                return new CampoArticulo(PrefijoCaracteristica + c.Id, repetida ? $"Característica {c.Nombre}" : c.Nombre, GrupoCaracteristicas, ClaseDe(c.Tipo),
                    repetida ? [$"caracteristica {titulo}"] : [titulo, $"caracteristica {titulo}"], (f, _) => LeerCaracteristica(f, c), (e, v) =>
                    {
                        e.Caracteristicas[c.Id] = v is null ? null : ComoSeLee(c.Tipo, v, e.PuntoDeMillares);
                        return null;
                    })
                {
                    Opciones = c.Tipo == TipoCaracteristica.Lista ? c.Valores : [],
                    Ayuda = c.Tipo == TipoCaracteristica.Lista && c.AdmiteValoresNuevos ? "Si no está en la lista, se añade." : c.Unidad is { } unidad ? $"En {unidad}." : null,
                    Mostrar = (f, _) => f.Caracteristicas.TryGetValue(c.Id, out var v) ? c.Texto(v) : null,
                };
            }),
        ];
    }

    private static ClaseCampo ClaseDe(TipoCaracteristica tipo) => tipo switch
    {
        TipoCaracteristica.Lista => ClaseCampo.Opcion,
        TipoCaracteristica.Numero => ClaseCampo.Numero,
        TipoCaracteristica.SiNo => ClaseCampo.SiNo,
        TipoCaracteristica.Fecha => ClaseCampo.Fecha,
        _ => ClaseCampo.Texto,
    };

    private static object? LeerCaracteristica(FichaDeArticulo ficha, Caracteristica c) =>
        !ficha.Caracteristicas.TryGetValue(c.Id, out var v) ? null
            : c.Tipo == TipoCaracteristica.Numero && decimal.TryParse(v, NumberStyles.Number, CultureInfo.InvariantCulture, out var n) ? n
            : v;

    // Un número con sus millares y una fecha que Excel guarda como su número de día.
    private static string ComoSeLee(TipoCaracteristica tipo, string texto, bool puntoDeMillares) => tipo switch
    {
        TipoCaracteristica.Numero when NumeroEscrito.TryLeer(texto, out var n, puntoDeMillares) => n.ToString(CultureInfo.InvariantCulture),
        TipoCaracteristica.Fecha when int.TryParse(texto, NumberStyles.None, CultureInfo.InvariantCulture, out var dia) && dia is > 366 and < 200_000 =>
            new DateOnly(1899, 12, 30).AddDays(dia).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
        _ => texto,
    };

    /// <summary>El título de una columna para compararlo: sin tildes, signos ni mayúsculas.</summary>
    public static string Titulo(string titulo)
    {
        ArgumentNullException.ThrowIfNull(titulo);
        return Signos().Replace(TextoPlano.SinAcentos(titulo.ToLowerInvariant()), " ").Trim();
    }

    /// <summary>Sí o no, como lo escriba cada uno; vacío es no. Null si no es ninguna de las dos cosas.</summary>
    public static bool? SiONo(string? texto) => texto is null ? false : Titulo(texto) switch
    {
        "si" or "s" or "x" or "1" or "yes" or "y" or "true" or "verdadero" => true,
        "no" or "n" or "0" or "false" or "falso" => false,
        _ => null,
    };

    /// <summary>Un valor como se le enseña a una persona.</summary>
    public static string? Mostrado(object? valor) => valor switch
    {
        null or "" => null,
        bool si => si ? "Sí" : "No",
        decimal n => n.EnEspanol(),
        int n => n.ToString(CultureInfo.InvariantCulture),
        _ => valor.ToString(),
    };

    /// <summary>Un valor como se escribe en un fichero para que se vuelva a leer igual.</summary>
    public static string? Escrito(object? valor) => valor is decimal n ? n.ToString("0.############", CultureInfo.InvariantCulture) : Mostrado(valor);

    // --- Formas de campo ---

    private static CampoArticulo Texto(string clave, string nombre, string grupo, Func<ProductoDto, string?> leer, Func<DatosProducto, string?, DatosProducto> poner, params string[] titulos) =>
        new(clave, nombre, grupo, ClaseCampo.Texto, titulos, (f, _) => leer(f.Articulo), (e, v) => Con(e, poner(e.Datos, v)));

    /// <summary>El nombre con el que sale en los documentos en ese idioma.</summary>
    private static CampoArticulo NombreEn(Idioma idioma)
    {
        var en = TextoPlano.SinAcentos(idioma.Nombre).ToLowerInvariant();
        return Texto($"nombre{idioma.Codigo.ToUpperInvariant()}", $"Nombre en {idioma.Nombre.ToLowerInvariant()}", Datos, p => p.NombreEnIdiomas.GetValueOrDefault(idioma.Codigo),
            (d, v) => d with { NombreEnIdiomas = new Dictionary<string, string?>(d.NombreEnIdiomas ?? new Dictionary<string, string?>()) { [idioma.Codigo] = v } },
            $"nombre en {en}", $"nombre {en}", $"descripcion en {en}", en, $"nombre {idioma.Codigo}") with { EnBloque = false };
    }

    private static CampoArticulo Numero(string clave, string nombre, string grupo, Func<ProductoDto, decimal?> leer, Func<DatosProducto, decimal?, DatosProducto> poner, params string[] titulos) =>
        new(clave, nombre, grupo, ClaseCampo.Numero, titulos, (f, _) => leer(f.Articulo), (e, v) => LeerNumero(e, v, n => e.Datos = poner(e.Datos, n)));

    // Un cero en una medida es no saberla.
    private static CampoArticulo Medida(string clave, string nombre, Func<ProductoDto, decimal?> leer, Func<DatosProducto, decimal?, DatosProducto> poner, params string[] titulos) =>
        Numero(clave, nombre, Logistica, leer, (d, n) => poner(d, n is > 0m ? n : null), titulos);

    private static CampoArticulo Nivel(string clave, string nombre, Func<ProductoDto, decimal> leer, Action<EdicionArticulo, decimal> poner, params string[] titulos) =>
        new(clave, nombre, Stock, ClaseCampo.Numero, titulos, (f, _) => leer(f.Articulo) is > 0m and var n ? n : null, (e, v) => LeerNumero(e, v, n => poner(e, n ?? 0m)));

    private static CampoArticulo Entero(string clave, string nombre, string grupo, Func<ProductoDto, int?> leer, Action<EdicionArticulo, int?> poner, params string[] titulos) =>
        new(clave, nombre, grupo, ClaseCampo.Numero, titulos, (f, _) => leer(f.Articulo), (e, v) =>
        {
            decimal? leido = null;
            if (LeerNumero(e, v, n => leido = n) is { } error)
            {
                return error;
            }

            if (leido is { } d && (d != decimal.Truncate(d) || d < 0m || d > ReglasLote.MaximoDias))
            {
                return $"«{v}» no es un número de días.";
            }

            poner(e, leido is > 0m ? (int)leido.Value : null);
            return null;
        });

    private static CampoArticulo SiNo(string clave, string nombre, string grupo, Func<ProductoDto, bool> leer, Func<DatosProducto, bool, DatosProducto> poner, params string[] titulos) =>
        new(clave, nombre, grupo, ClaseCampo.SiNo, titulos, (f, _) => leer(f.Articulo), (e, v) => LeerSiNo(v, si => e.Datos = poner(e.Datos, si)));

    private static CampoArticulo Cuenta(UsoCuentaArticulo uso, string clave, string nombre, params string[] titulos) =>
        new(clave, nombre, Contabilidad, ClaseCampo.Texto, titulos, (f, _) => f.Cuentas.TryGetValue(uso, out var c) ? c : null, (e, v) =>
        {
            e.Cuentas[uso] = v;
            return null;
        }) { Ayuda = "En la empresa en la que estás. Vacío, la de su familia." };

    // --- Lectura de lo escrito ---

    private static string? Con(EdicionArticulo e, DatosProducto datos)
    {
        e.Datos = datos;
        return null;
    }

    private static string? LeerNumero(EdicionArticulo e, string? texto, Action<decimal?> poner)
    {
        if (texto is null)
        {
            poner(null);
            return null;
        }

        if (!NumeroEscrito.TryLeer(texto, out var n, e.PuntoDeMillares))
        {
            return $"«{texto}» no es un número.";
        }

        if (n < 0m)
        {
            return "No puede ser negativo.";
        }

        poner(n);
        return null;
    }

    private static string? LeerSiNo(string? texto, Action<bool> poner)
    {
        if (SiONo(texto) is not { } si)
        {
            return $"«{texto}» no es sí ni no.";
        }

        poner(si);
        return null;
    }

    private static string? Elegir<T>((string Texto, T Valor, string[] Otros)[] opciones, string? texto, T sinEl, Action<T> poner)
    {
        if (texto is null)
        {
            poner(sinEl);
            return null;
        }

        var buscado = Titulo(texto);
        foreach (var o in opciones)
        {
            if (Titulo(o.Texto) == buscado || o.Otros.Contains(buscado) || string.Equals(o.Valor?.ToString(), texto, StringComparison.OrdinalIgnoreCase))
            {
                poner(o.Valor);
                return null;
            }
        }

        return $"«{texto}» no vale: {string.Join(", ", opciones.Select(o => $"«{o.Texto}»"))}.";
    }

    private static string TextoDe<T>((string Texto, T Valor, string[] Otros)[] opciones, T valor) => Array.Find(opciones, o => EqualityComparer<T>.Default.Equals(o.Valor, valor)).Texto;

    private static string[] Lista<T>((string Texto, T Valor, string[] Otros)[] opciones) => Array.ConvertAll(opciones, o => o.Texto);

    private static string? Buscar(IndiceDeMaestro maestro, string? texto, string cual, Guid? suyo, Action<Guid?> poner)
    {
        if (texto is null)
        {
            poner(null);
            return null;
        }

        var son = maestro.Con(texto);
        if (son.Count != 1)
        {
            return son.Count == 0 ? $"No existe {cual} «{texto}»." : $"Hay varios con el nombre «{texto}»: escribe su código.";
        }

        if (!son[0].Activo && son[0].Id != suyo)
        {
            return $"«{son[0].Nombre}» está de baja.";
        }

        poner(son[0].Id);
        return null;
    }

    private static readonly char[] EntreVarias = [';', '|'];

    private static string? PonerActividades(EdicionArticulo e, string? texto)
    {
        var suyas = new List<Guid>();
        foreach (var una in (texto ?? "").Split(EntreVarias, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var error = Buscar(e.Maestros.Actividades, una, "la actividad", e.Actual?.OtrasActividades?.FirstOrDefault(id => e.Maestros.Actividades.Con(una).Any(m => m.Id == id)), id => suyas.Add(id!.Value));
            if (error is not null)
            {
                return error;
            }
        }

        e.Datos = e.Datos with { OtrasActividades = suyas };
        return null;
    }

    private static string? PonerClase(EdicionArticulo e, string? texto)
    {
        if (texto is null)
        {
            return "La clase no puede quedar vacía.";
        }

        if (SoloBien.Contains(Titulo(texto)))
        {
            // Solo dice que no es un servicio: de qué clase, lo pone su familia o es la que ya tenía.
            e.Datos = e.Actual is null ? e.Datos with { Tipo = TipoProducto.Bien }
                : e.Actual.Tipo == TipoProducto.Bien ? e.Datos : e.Datos with { Tipo = TipoProducto.Bien, Clase = ClaseArticulo.Mercaderia };
            return null;
        }

        return Elegir(Clases, texto, ClaseArticulo.Mercaderia, c => e.Datos = e.Datos with { Clase = c, Tipo = Producto.TipoPorClase(c) });
    }

    private static string? PonerFamilia(EdicionArticulo e, string? texto)
    {
        if (texto is null)
        {
            return Con(e, e.Datos with { FamiliaId = null, Familia = null });
        }

        // Tiene que existir: una errata crearía otra o dejaría el artículo sin sus valores.
        var familia = e.Maestros.Familias.Con(texto);
        return familia is null ? $"La familia «{texto}» no existe o hay varias con ese nombre: indica su código o dala de alta."
            : !familia.Activo && familia.Id != e.Actual?.FamiliaId ? $"La familia «{familia.Nombre}» está de baja."
            : Con(e, e.Datos with { FamiliaId = familia.Id, Familia = familia.Nombre });
    }

    private static string? PonerActivo(EdicionArticulo e, string? texto)
    {
        var escrito = Titulo(texto ?? "si");
        return escrito is "activo" or "activa" or "alta" or "de alta" ? Activo(true)
            : escrito is "baja" or "de baja" or "inactivo" or "inactiva" or "bloqueado" ? Activo(false)
            : LeerSiNo(texto ?? "sí", si => e.Activo = si);

        string? Activo(bool si)
        {
            e.Activo = si;
            return null;
        }
    }

    private static string? PonerCentro(EdicionArticulo e, string? texto)
    {
        if (texto is null)
        {
            e.CentroCoste = (true, null);
            return null;
        }

        var centro = e.Maestros.Centros.FirstOrDefault(c => string.Equals(c.Codigo, texto, StringComparison.OrdinalIgnoreCase)) ?? e.Maestros.Centros.FirstOrDefault(c => Titulo(c.Nombre) == Titulo(texto) || Titulo(c.Texto) == Titulo(texto));
        if (centro is not { Activo: true })
        {
            return centro is null ? $"No existe el centro de coste «{texto}»." : $"El centro de coste «{centro.Texto}» está cerrado.";
        }

        e.CentroCoste = (true, centro.Id);
        return null;
    }

    // --- Unidades y códigos de barras en una celda ---

    // «caja = 12; palé = 60 caja»
    private static string? EscribirUnidades(ProductoDto p) =>
        p.Unidades is { Count: > 0 } u ? string.Join("; ", u.Select(x => $"{x.Unidad} = {x.Cantidad.EnEspanol()}{(x.EnUnidad is null ? "" : $" {x.EnUnidad}")}")) : null;

    private static string? PonerUnidades(EdicionArticulo e, string? texto)
    {
        var unidades = new List<DatosUnidadArticulo>();
        foreach (var parte in (texto ?? "").Split(Separadores, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var m = UnaUnidad().Match(parte);
            if (!m.Success || !NumeroEscrito.TryLeer(m.Groups["n"].Value, out var cantidad, true))
            {
                return $"«{parte}» no se entiende: escribe cuántas contiene cada unidad, «caja = 12; palé = 60 caja».";
            }

            // El peso del envase y lo que ocupa por fuera no se escriben aquí: se conservan.
            var tenia = e.Actual?.Unidades?.FirstOrDefault(u => string.Equals(u.Unidad, m.Groups["u"].Value, StringComparison.OrdinalIgnoreCase));
            unidades.Add(new DatosUnidadArticulo(m.Groups["u"].Value, cantidad, m.Groups["en"].Value is { Length: > 0 } en ? en : null, tenia?.Tara, tenia?.Volumen));
        }

        return Con(e, e.Datos with { Unidades = unidades });
    }

    private static string? EscribirCodigos(ProductoDto p) =>
        p.CodigosBarras?.Where(c => !c.Principal).Select(c => c.Unidad is null ? c.Codigo : $"{c.Codigo} {c.Unidad}").ToList() is { Count: > 0 } otros ? string.Join("; ", otros) : null;

    private static string? PonerCodigos(EdicionArticulo e, string? texto)
    {
        e.OtrosCodigos = (texto ?? "").Split(Separadores, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(c =>
        {
            var partes = c.Split((char[]?)null, 2, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
            var tenia = e.Actual?.CodigosBarras?.FirstOrDefault(x => x.Codigo == partes[0]);
            return new DatosCodigoBarras(partes[0], partes.Length > 1 ? partes[1] : null, false, tenia?.Tipo);
        }).ToList();
        return null;
    }

    private static MercanciaPeligrosa? Peligrosidad(FichaDeArticulo f, MaestrosDeFicha m) => f.Articulo.MercanciaPeligrosaId is { } id ? m.Peligrosas.GetValueOrDefault(id) : null;

    private static DatosPlastico DePlastico(EdicionArticulo e) => e.Datos.Plastico ?? new DatosPlastico(ClavePlastico.Envase, 0m);

    // Lo que solo dice cómo es su plástico no convierte en envase lo que no lo lleva, salvo que diga algo.
    private static void SiPlastico(EdicionArticulo e, bool diceAlgo, Func<DatosPlastico, DatosPlastico> cambio)
    {
        if (e.Datos.Plastico is not null || diceAlgo)
        {
            e.Datos = e.Datos with { Plastico = cambio(DePlastico(e)) };
        }
    }

    private static readonly char[] Separadores = [';', '\n', '\r'];

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex Signos();

    [GeneratedRegex(@"^(?<u>[^=:]+?)\s*[=:]\s*(?<n>[\d.,]+)\s*(?<en>.*)$")]
    private static partial Regex UnaUnidad();
}
