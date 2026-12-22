using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>Tipo de producto.</summary>
public enum TipoProducto
{
    /// <summary>Bien físico.</summary>
    Bien = 1,

    /// <summary>Servicio.</summary>
    Servicio = 2,
}

/// <summary>
/// Clase del artículo: qué es para la empresa. Decide su naturaleza fiscal (<see cref="TipoProducto"/>: solo
/// <see cref="Servicio"/> es prestación de servicios) y, en Contabilidad, a qué grupo de cuentas va (mercaderías,
/// materias primas, envases, productos terminados, servicios).
/// </summary>
public enum ClaseArticulo
{
    /// <summary>Se compra y se vende sin transformarlo.</summary>
    Mercaderia = 1,

    /// <summary>Lo fabrica la empresa para venderlo.</summary>
    ProductoTerminado = 2,

    /// <summary>Fabricado por la empresa para seguir transformándolo o venderlo.</summary>
    Semielaborado = 3,

    /// <summary>Se compra para transformarlo o consumirlo en la fabricación.</summary>
    MateriaPrima = 4,

    /// <summary>Envases y embalajes (cajas, palés, bandejas).</summary>
    Envase = 5,

    /// <summary>Prestación de servicios (portes, mano de obra, cuotas): sin existencias.</summary>
    Servicio = 6,

    /// <summary>Otros aprovisionamientos (repuestos, material de oficina, combustibles).</summary>
    Otros = 7,
}

/// <summary>Cómo se traza el stock de un artículo.</summary>
public enum SeguimientoArticulo
{
    /// <summary>Sin trazabilidad por unidad: solo cantidades.</summary>
    Ninguno = 0,

    /// <summary>Por lote (varias unidades comparten un código de lote; útil para caducidades).</summary>
    Lote = 1,

    /// <summary>Por número de serie (cada unidad es única).</summary>
    Serie = 2,
}

/// <summary>Se ha creado un producto.</summary>
public sealed record ProductoCreado(Guid ProductoId, Guid GrupoId, DateTimeOffset OcurridoEn) : IEventoDominio;

/// <summary>
/// Componente de la lista de materiales de un artículo compuesto: qué artículo entra y en qué
/// cantidad (en la unidad base del componente) para fabricar una unidad del compuesto.
/// </summary>
public sealed class ComponenteArticulo
{
    private ComponenteArticulo() { }

    internal ComponenteArticulo(Guid id, Guid componenteId, decimal cantidad)
    {
        Id = id;
        ComponenteId = componenteId;
        Cantidad = cantidad;
    }

    public Guid Id { get; private set; }

    /// <summary>Artículo que actúa como componente.</summary>
    public Guid ComponenteId { get; private set; }

    /// <summary>Cantidad de componente (en su unidad base) por unidad del artículo compuesto.</summary>
    public decimal Cantidad { get; private set; }
}

/// <summary>Criterio para elegir el mejor proveedor de un artículo en la reposición.</summary>
public enum CriterioProveedor
{
    /// <summary>El más barato (menor precio de compra).</summary>
    Precio = 0,

    /// <summary>El más rápido (menor plazo de entrega).</summary>
    Plazo = 1,
}

/// <summary>
/// Condiciones de compra de un artículo a un proveedor concreto: su precio, plazo de entrega, la
/// referencia con la que ese proveedor lo cataloga y si es el proveedor preferente. Permite comprar
/// el mismo artículo a varios proveedores y elegir el mejor por precio o por plazo.
/// </summary>
public sealed class ProveedorArticulo
{
    private ProveedorArticulo() { }

    internal ProveedorArticulo(Guid id, Guid proveedorId, decimal precioCompra, int plazoEntregaDias,
        string? referenciaProveedor, bool preferente, decimal cantidadMinima)
    {
        Id = id;
        ProveedorId = proveedorId;
        PrecioCompra = precioCompra;
        PlazoEntregaDias = plazoEntregaDias;
        ReferenciaProveedor = referenciaProveedor;
        Preferente = preferente;
        CantidadMinima = cantidadMinima;
    }

    public Guid Id { get; private set; }

    /// <summary>Proveedor (tercero) al que se compra el artículo.</summary>
    public Guid ProveedorId { get; private set; }

    /// <summary>Precio de compra pactado con este proveedor (en la unidad base).</summary>
    public decimal PrecioCompra { get; private set; }

    /// <summary>Plazo de entrega de este proveedor en días. 0 = sin dato.</summary>
    public int PlazoEntregaDias { get; private set; }

    /// <summary>Referencia del artículo en el catálogo del proveedor (para el pedido). Null = sin referencia.</summary>
    public string? ReferenciaProveedor { get; private set; }

    /// <summary>Marca el proveedor preferente (desempata a igualdad de precio o plazo).</summary>
    public bool Preferente { get; private set; }

    /// <summary>Cantidad mínima de pedido de este proveedor. 0 = sin mínimo.</summary>
    public decimal CantidadMinima { get; private set; }
}

/// <summary>Valor de un eje de variante (p. ej. Talla=M, Color=Rojo) de un artículo.</summary>
public sealed class AtributoVariante
{
    private AtributoVariante() { Nombre = null!; Valor = null!; }

    internal AtributoVariante(Guid id, AtributoArticulo atributo, int orden)
    {
        Id = id;
        Nombre = atributo.Nombre.Trim();
        Valor = atributo.Valor.Trim();
        CaracteristicaId = atributo.CaracteristicaId;
        Orden = orden;
    }

    public Guid Id { get; private set; }

    /// <summary>La característica del catálogo que es este eje; su nombre y su valor siguen a los de ella.</summary>
    public Guid? CaracteristicaId { get; private set; }

    /// <summary>Lugar que ocupa entre los atributos de la variante, desde 0 («M · Rojo», no «Rojo · M»).</summary>
    public int Orden { get; private set; }

    /// <summary>Nombre del eje (p. ej. «Talla»).</summary>
    public string Nombre { get; private set; }

    /// <summary>Valor del eje (p. ej. «M»).</summary>
    public string Valor { get; internal set; }
}

/// <summary>Un atributo con el que se distingue una variante.</summary>
public sealed record AtributoArticulo(string Nombre, string Valor, Guid? CaracteristicaId = null);

/// <summary>
/// Producto o servicio del catálogo. Pertenece al <b>grupo</b> (holding): un artículo creado una vez
/// vale para todas las empresas del grupo (definición compartida: nombre, precio, IVA, familia,
/// unidades, composición, variantes…). Las <b>existencias</b> son por empresa (véase
/// <see cref="ExistenciaSimple"/> y el módulo de Inventario). Guarda su precio y el tipo de IVA por
/// defecto, que se prerrellenan al añadirlo a una factura.
/// </summary>
public sealed partial class Producto : RaizAgregadoGrupo<Guid>
{
    public const int LongitudMaximaNombre = 200;
    public const int LongitudMaximaCodigo = 40;
    public const int LongitudMaximaDescripcionCorta = 40;
    public const int LongitudMaximaDescripcion = 4000;
    public const int LongitudMaximaAlias = 60;
    public const int LongitudMaximaObservaciones = 2000;

    private readonly List<ComponenteArticulo> _componentes = new();
    private readonly List<AtributoVariante> _atributos = new();
    private readonly List<ProveedorArticulo> _proveedores = new();

    private Producto(Guid id)
        : base(id, Guid.Empty)
    {
        Nombre = null!;
        CodigoIva = null!;
        Unidad = null!;
        FactorCompra = 1m;
        FactorVenta = 1m;
    }

    private Producto(Guid id, Guid grupoId, string? referencia, string nombre, TipoProducto tipo, decimal precio, decimal precioCompra, string codigoIva, string unidad, Guid? proveedorHabitualId, bool controlarStock, SeguimientoArticulo seguimiento, DateTimeOffset ahora)
        : base(id, grupoId)
    {
        Referencia = referencia;
        Nombre = nombre;
        Tipo = tipo;
        PrecioUnitario = Redondeo.Precio(precio);
        PrecioCompra = Redondeo.Precio(precioCompra);
        CodigoIva = codigoIva;
        Unidad = unidad;
        FactorCompra = 1m;
        FactorVenta = 1m;
        Seguimiento = seguimiento;
        ProveedorHabitualId = proveedorHabitualId;
        ControlarStock = controlarStock;
        Clase = ClasePorTipo(tipo);
        SeVende = true;
        SeCompra = true;
        Activo = true;
        CreadoEn = ahora;
        ActualizadoEn = ahora;
    }

    public const int LongitudMaximaFamilia = 80;

    /// <summary>
    /// Código del artículo (en la API, «referencia»): obligatorio y único en el grupo sin distinguir mayúsculas. Si
    /// no se indica al darlo de alta se le asigna el siguiente libre. Es con el que se busca y el que sale en los
    /// documentos.
    /// </summary>
    public string? Referencia { get; private set; }

    /// <summary>Qué es el artículo (mercadería, materia prima, envase, servicio…). Su naturaleza fiscal es <see cref="Tipo"/>.</summary>
    public ClaseArticulo Clase { get; private set; }

    /// <summary>Descripción corta para el ticket, las etiquetas y las pantallas estrechas. Null = el nombre.</summary>
    public string? DescripcionCorta { get; private set; }

    /// <summary>Texto comercial largo (características, presentación) para presupuestos y catálogos.</summary>
    public string? Descripcion { get; private set; }

    /// <summary>Otro nombre con el que se conoce el artículo; también se busca por él.</summary>
    public string? Alias { get; private set; }

    /// <summary>Notas internas (no salen en los documentos).</summary>
    public string? Observaciones { get; private set; }

    /// <summary>Se ofrece en los documentos de venta (presupuesto, pedido, albarán, factura, ticket).</summary>
    public bool SeVende { get; private set; }

    /// <summary>Se ofrece en los documentos de compra (pedido y albarán de compra).</summary>
    public bool SeCompra { get; private set; }

    /// <summary>La ficha tiene imagen (se guarda aparte, en <c>imagen_articulo</c>).</summary>
    public bool TieneImagen { get; private set; }

    /// <summary>Clase que corresponde a una naturaleza fiscal cuando no se indica otra.</summary>
    public static ClaseArticulo ClasePorTipo(TipoProducto tipo) => tipo == TipoProducto.Servicio ? ClaseArticulo.Servicio : ClaseArticulo.Mercaderia;

    /// <summary>Naturaleza fiscal de una clase: solo los servicios son prestación de servicios.</summary>
    public static TipoProducto TipoPorClase(ClaseArticulo clase) => clase == ClaseArticulo.Servicio ? TipoProducto.Servicio : TipoProducto.Bien;

    /// <summary>
    /// Fija la clase, que arrastra la naturaleza fiscal (<see cref="Tipo"/>): un servicio es prestación de servicios y
    /// todo lo demás, entrega de bienes.
    /// </summary>
    public Resultado EstablecerClase(ClaseArticulo clase, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (!Enum.IsDefined(clase))
        {
            return Resultado.Fallo(Error.Validacion("producto.clase_invalida", "La clase del artículo no es válida."));
        }

        Clase = clase;
        Tipo = TipoPorClase(clase);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>
    /// Fija las descripciones, el alias, las observaciones y en qué documentos se ofrece. Valida las longitudes antes
    /// de cambiar nada.
    /// </summary>
    public Resultado EstablecerIdentificacion(string? descripcionCorta, string? descripcion, string? alias, string? observaciones,
        bool seVende, bool seCompra, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var corta = Normalizar(descripcionCorta);
        var larga = string.IsNullOrWhiteSpace(descripcion) ? null : descripcion.Trim();
        var otro = Normalizar(alias);
        var notas = string.IsNullOrWhiteSpace(observaciones) ? null : observaciones.Trim();
        if (corta is { Length: > LongitudMaximaDescripcionCorta })
        {
            return Resultado.Fallo(Error.Validacion("producto.descripcion_corta_larga",
                $"La descripción corta tiene como mucho {LongitudMaximaDescripcionCorta} caracteres."));
        }

        if (larga is { Length: > LongitudMaximaDescripcion })
        {
            return Resultado.Fallo(Error.Validacion("producto.descripcion_larga",
                $"La descripción tiene como mucho {LongitudMaximaDescripcion} caracteres."));
        }

        if (otro is { Length: > LongitudMaximaAlias })
        {
            return Resultado.Fallo(Error.Validacion("producto.alias_largo", $"El alias tiene como mucho {LongitudMaximaAlias} caracteres."));
        }

        if (notas is { Length: > LongitudMaximaObservaciones })
        {
            return Resultado.Fallo(Error.Validacion("producto.observaciones_largas",
                $"Las observaciones tienen como mucho {LongitudMaximaObservaciones} caracteres."));
        }

        DescripcionCorta = corta;
        Descripcion = larga;
        Alias = otro;
        Observaciones = notas;
        SeVende = seVende;
        SeCompra = seCompra;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Marca si la ficha tiene imagen.</summary>
    public void MarcarImagen(bool tiene, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        TieneImagen = tiene;
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>
    /// Asigna el código ya comprobado (el caso de uso mira que no lo tenga otro artículo del grupo). Vacío no vale:
    /// el alta sin código toma el siguiente libre.
    /// </summary>
    public Resultado AsignarCodigo(string? codigo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var error = ValidarCodigo(codigo);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        Referencia = codigo!.Trim();
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Comprueba un código de artículo: obligatorio, sin saltos de línea ni tabuladores y no más largo de la cuenta.</summary>
    public static Error? ValidarCodigo(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return Error.Validacion("producto.codigo_vacio", "El código del artículo es obligatorio.");
        }

        var limpio = codigo.Trim();
        if (limpio.Length > LongitudMaximaCodigo)
        {
            return Error.Validacion("producto.codigo_largo", $"El código del artículo tiene como mucho {LongitudMaximaCodigo} caracteres.");
        }

        if (limpio.Any(char.IsControl))
        {
            return Error.Validacion("producto.codigo_invalido", "El código del artículo no puede tener saltos de línea ni tabuladores.");
        }

        return null;
    }

    public string Nombre { get; private set; }

    /// <summary>
    /// Familia o categoría del artículo (p. ej. «Mercaderías», «Servicios», «Suministros»). Sirve para
    /// elegir la cuenta contable de ingreso/gasto mediante reglas de contabilización. Null = sin familia.
    /// Cuando el artículo está enlazado a una <see cref="FamiliaId"/>, este texto refleja el nombre de
    /// esa familia; si no, es texto libre (compatibilidad con importaciones antiguas).
    /// </summary>
    public string? Familia { get; private set; }

    /// <summary>Familia del catálogo a la que pertenece el artículo (árbol de familias). Null = sin familia.</summary>
    public Guid? FamiliaId { get; private set; }

    public TipoProducto Tipo { get; private set; }

    /// <summary>Precio de venta unitario.</summary>
    public decimal PrecioUnitario { get; private set; }

    /// <summary>Precio de compra/coste unitario (para el cálculo de márgenes). 0 si no se conoce.</summary>
    public decimal PrecioCompra { get; private set; }

    /// <summary>IVA con el que se vende (un código del catálogo de IVA de la empresa, <see cref="TipoIva"/>).</summary>
    public string CodigoIva { get; private set; }

    /// <summary>IVA con el que se compra, si no es el mismo que el de venta. Null = el de venta.</summary>
    public string? CodigoIvaCompra { get; private set; }

    /// <summary>
    /// No lleva recargo de equivalencia aunque el cliente esté en ese régimen: lo que el minorista no revende (un expositor,
    /// un bien de inversión, material para su propio uso).
    /// </summary>
    public bool SinRecargo { get; private set; }

    /// <summary>
    /// Unidad base del artículo: en ella se guardan las existencias y se expresan sus precios. Es la
    /// unidad canónica del sistema (compras, inventario, facturación y —a futuro— producción operan
    /// sobre ella). Las unidades de compra y venta son solo conversiones para entrada/lectura.
    /// </summary>
    public string Unidad { get; private set; }

    /// <summary>Unidad en la que se compra el artículo (p. ej. «caja»). Null = igual que la unidad base.</summary>
    public string? UnidadCompra { get; private set; }

    /// <summary>Cuántas unidades base equivalen a 1 unidad de compra (p. ej. 12 si la caja trae 12 ud). Siempre &gt; 0.</summary>
    public decimal FactorCompra { get; private set; }

    /// <summary>Unidad en la que se vende el artículo (p. ej. «botella»). Null = igual que la unidad base.</summary>
    public string? UnidadVenta { get; private set; }

    /// <summary>Cuántas unidades base equivalen a 1 unidad de venta. Siempre &gt; 0.</summary>
    public decimal FactorVenta { get; private set; }

    /// <summary>Unidad de compra efectiva (la definida o, si no, la base).</summary>
    public string UnidadCompraEfectiva => string.IsNullOrWhiteSpace(UnidadCompra) ? Unidad : UnidadCompra!;

    /// <summary>Unidad de venta efectiva (la definida o, si no, la base).</summary>
    public string UnidadVentaEfectiva => string.IsNullOrWhiteSpace(UnidadVenta) ? Unidad : UnidadVenta!;

    /// <summary>Precio de compra por unidad de compra (precio base × factor de compra), a 4 decimales.</summary>
    public decimal PrecioCompraPorUnidadCompra => Redondeo.Precio(PrecioCompra * FactorCompra);

    /// <summary>Precio de venta por unidad de venta (precio base × factor de venta), a 4 decimales.</summary>
    public decimal PrecioVentaPorUnidadVenta => Redondeo.Precio(PrecioUnitario * FactorVenta);

    /// <summary>Convierte una cantidad expresada en unidades de compra a unidades base.</summary>
    public decimal CompraABase(decimal cantidadCompra) => Math.Round(cantidadCompra * FactorCompra, 3, MidpointRounding.AwayFromZero);

    /// <summary>Convierte una cantidad expresada en unidades de venta a unidades base.</summary>
    public decimal VentaABase(decimal cantidadVenta) => Math.Round(cantidadVenta * FactorVenta, 3, MidpointRounding.AwayFromZero);

    /// <summary>Modo de trazabilidad del stock (ninguno, por lote o por número de serie).</summary>
    public SeguimientoArticulo Seguimiento { get; private set; }

    /// <summary>El artículo requiere indicar lote o número de serie en sus movimientos de stock.</summary>
    public bool RequiereLoteOSerie => Seguimiento != SeguimientoArticulo.Ninguno;

    /// <summary>El artículo se fabrica a partir de otros (tiene lista de materiales).</summary>
    public bool EsCompuesto { get; private set; }

    /// <summary>Lista de materiales (componentes) del artículo compuesto.</summary>
    public IReadOnlyList<ComponenteArticulo> Componentes => _componentes;

    /// <summary>
    /// Define la lista de materiales del artículo (lo convierte en compuesto). Cada componente es
    /// otro artículo con una cantidad &gt; 0; no puede incluirse a sí mismo.
    /// </summary>
    public Resultado DefinirComposicion(IReadOnlyList<(Guid ComponenteId, decimal Cantidad)> componentes, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentNullException.ThrowIfNull(componentes);

        if (componentes.Count == 0)
        {
            return Resultado.Fallo(Error.Validacion("composicion.vacia", "Un artículo compuesto necesita al menos un componente."));
        }

        foreach (var (componenteId, cantidad) in componentes)
        {
            if (componenteId == Id)
            {
                return Resultado.Fallo(Error.Validacion("composicion.autorreferencia", "Un artículo no puede ser componente de sí mismo."));
            }

            if (cantidad <= 0m)
            {
                return Resultado.Fallo(Error.Validacion("composicion.cantidad", "La cantidad de cada componente debe ser mayor que cero."));
            }
        }

        if (componentes.Select(c => c.ComponenteId).Distinct().Count() != componentes.Count)
        {
            return Resultado.Fallo(Error.Validacion("composicion.duplicado", "Un componente no puede repetirse; suma la cantidad."));
        }

        _componentes.Clear();
        foreach (var (componenteId, cantidad) in componentes)
        {
            _componentes.Add(new ComponenteArticulo(Guid.NewGuid(), componenteId, cantidad));
        }

        EsCompuesto = true;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>Elimina la lista de materiales (deja de ser compuesto).</summary>
    public void QuitarComposicion(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        _componentes.Clear();
        EsCompuesto = false;
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>Explosiona la lista de materiales: componentes y cantidades necesarias para fabricar <paramref name="cantidad"/> unidades.</summary>
    public IReadOnlyList<(Guid ComponenteId, decimal Cantidad)> Explosionar(decimal cantidad) =>
        _componentes.Select(c => (c.ComponenteId, Math.Round(c.Cantidad * cantidad, 3, MidpointRounding.AwayFromZero))).ToList();

    /// <summary>Proveedores del artículo con sus condiciones de compra (multiproveedor).</summary>
    public IReadOnlyList<ProveedorArticulo> Proveedores => _proveedores;

    /// <summary>
    /// Define los proveedores del artículo y sus condiciones (precio, plazo, referencia, preferente,
    /// mínimo de pedido). No admite proveedores repetidos ni más de un preferente; precios, plazos y
    /// mínimos no pueden ser negativos.
    /// </summary>
    public Resultado EstablecerProveedores(
        IReadOnlyList<(Guid ProveedorId, decimal PrecioCompra, int PlazoEntregaDias, string? ReferenciaProveedor, bool Preferente, decimal CantidadMinima)> proveedores,
        IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentNullException.ThrowIfNull(proveedores);

        foreach (var p in proveedores)
        {
            if (p.ProveedorId == Guid.Empty)
            {
                return Resultado.Fallo(Error.Validacion("proveedores.proveedor_vacio", "Falta el proveedor en una de las líneas."));
            }

            if (p.PrecioCompra < 0m || p.PlazoEntregaDias < 0 || p.CantidadMinima < 0m)
            {
                return Resultado.Fallo(Error.Validacion("proveedores.valores_negativos", "El precio, el plazo y el mínimo de pedido no pueden ser negativos."));
            }
        }

        if (proveedores.Select(p => p.ProveedorId).Distinct().Count() != proveedores.Count)
        {
            return Resultado.Fallo(Error.Validacion("proveedores.duplicado", "Un proveedor no puede repetirse en el artículo."));
        }

        if (proveedores.Count(p => p.Preferente) > 1)
        {
            return Resultado.Fallo(Error.Validacion("proveedores.varios_preferentes", "Solo puede haber un proveedor preferente."));
        }

        _proveedores.Clear();
        foreach (var p in proveedores)
        {
            _proveedores.Add(new ProveedorArticulo(Guid.NewGuid(), p.ProveedorId,
                Redondeo.Precio(p.PrecioCompra), p.PlazoEntregaDias,
                string.IsNullOrWhiteSpace(p.ReferenciaProveedor) ? null : p.ReferenciaProveedor.Trim(),
                p.Preferente, Math.Round(p.CantidadMinima, 3, MidpointRounding.AwayFromZero)));
        }

        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>
    /// Elige el mejor proveedor del artículo según el criterio (precio o plazo). A igualdad, gana el
    /// preferente; si sigue el empate, el primero. Devuelve null si el artículo no tiene proveedores.
    /// </summary>
    public ProveedorArticulo? MejorProveedor(CriterioProveedor criterio)
    {
        if (_proveedores.Count == 0)
        {
            return null;
        }

        IOrderedEnumerable<ProveedorArticulo> ordenados = criterio == CriterioProveedor.Plazo
            ? _proveedores.OrderBy(p => p.PlazoEntregaDias).ThenBy(p => p.PrecioCompra)
            : _proveedores.OrderBy(p => p.PrecioCompra).ThenBy(p => p.PlazoEntregaDias);

        // El preferente desempata a igualdad de precio/plazo.
        return ordenados.ThenByDescending(p => p.Preferente).First();
    }

    /// <summary>Artículo «plantilla» del que este es variante (null si no lo es).</summary>
    public Guid? ProductoPadreId { get; private set; }

    /// <summary>Plantilla de variantes: no se vende directamente, agrupa a sus variantes.</summary>
    public bool EsPlantilla { get; private set; }

    /// <summary>Este artículo es una variante de otro.</summary>
    public bool EsVariante => ProductoPadreId is not null;

    /// <summary>Ejes de la variante (p. ej. Talla=M, Color=Rojo).</summary>
    public IReadOnlyList<AtributoVariante> Atributos => _atributos;

    /// <summary>Resumen legible de los atributos («M · Rojo»); vacío si no es variante.</summary>
    public string ResumenVariante => string.Join(" · ", AtributosEnOrden.Select(a => a.Valor));

    /// <summary>Los atributos en el orden en que se dieron.</summary>
    public IEnumerable<AtributoVariante> AtributosEnOrden => _atributos.OrderBy(a => a.Orden);

    /// <summary>Convierte este artículo en variante de <paramref name="padreId"/> con sus atributos.</summary>
    public void AsignarComoVariante(Guid padreId, IReadOnlyList<AtributoArticulo> atributos)
    {
        ProductoPadreId = padreId;
        _atributos.Clear();
        foreach (var atributo in atributos)
        {
            _atributos.Add(new AtributoVariante(Guid.NewGuid(), atributo, _atributos.Count));
        }
    }

    /// <summary>El nombre que toma una variante: el de su plantilla y sus valores («Camiseta M / Rojo»).</summary>
    public static string NombreVariante(string plantilla, IEnumerable<string> valores) => $"{plantilla} {string.Join(" / ", valores)}";

    /// <summary>
    /// La variante es la misma combinación: las mismas características con los mismos valores, en cualquier orden.
    /// </summary>
    public bool EsLaVariante(IReadOnlyCollection<AtributoArticulo> atributos)
    {
        ArgumentNullException.ThrowIfNull(atributos);
        return _atributos.Count == atributos.Count && atributos.All(a => _atributos.Exists(x =>
            (x.CaracteristicaId is { } id && a.CaracteristicaId is { } otra ? id == otra : Caracteristica.Igual(x.Nombre, a.Nombre)) && Caracteristica.Igual(x.Valor, a.Valor)));
    }

    /// <summary>
    /// Cambia el valor de una característica en la variante. Si su nombre es el que tomó al crearla, también cambia; si alguien
    /// lo ha escrito, se respeta.
    /// </summary>
    public void CambiarValorVariante(Guid caracteristicaId, string de, string a, string? plantilla, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        var automatico = plantilla is not null && Nombre == NombreVariante(plantilla, AtributosEnOrden.Select(x => x.Valor));
        var cambia = false;
        foreach (var atributo in _atributos.Where(x => x.CaracteristicaId == caracteristicaId && x.Valor == de))
        {
            atributo.Valor = a;
            cambia = true;
        }

        if (!cambia)
        {
            return;
        }

        if (automatico && NombreVariante(plantilla!, AtributosEnOrden.Select(x => x.Valor)) is { Length: <= LongitudMaximaNombre } nombre)
        {
            Nombre = nombre;
        }

        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>Marca (o desmarca) el artículo como plantilla de variantes.</summary>
    public void MarcarPlantilla(bool esPlantilla, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        EsPlantilla = esPlantilla;
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>Proveedor habitual del artículo (a quién se le compra normalmente). Referencia opcional a Terceros.</summary>
    public Guid? ProveedorHabitualId { get; private set; }

    /// <summary>Si se llevan existencias de este artículo (los servicios normalmente no).</summary>
    public bool ControlarStock { get; private set; }

    /// <summary>Stock mínimo deseado (punto de reposición). 0 = sin control de mínimos.</summary>
    public decimal StockMinimo { get; private set; }

    /// <summary>Stock máximo deseado (objetivo al reponer). 0 = reponer solo hasta el mínimo.</summary>
    public decimal StockMaximo { get; private set; }

    /// <summary>Plazo de entrega del proveedor en días (lead time). 0 = sin dato.</summary>
    public int PlazoEntregaDias { get; private set; }

    /// <summary>Stock de seguridad (colchón) para la reposición inteligente. 0 = sin colchón.</summary>
    public decimal StockSeguridad { get; private set; }

    /// <summary>Fija los niveles de reposición: mínimo, máximo, plazo de entrega y stock de seguridad.</summary>
    public Resultado EstablecerNiveles(decimal minimo, decimal maximo, int plazoEntregaDias, decimal stockSeguridad, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (minimo < 0m || maximo < 0m || stockSeguridad < 0m)
        {
            return Resultado.Fallo(Error.Validacion("producto.niveles_negativos", "Los niveles de stock no pueden ser negativos."));
        }

        if (plazoEntregaDias < 0)
        {
            return Resultado.Fallo(Error.Validacion("producto.plazo_negativo", "El plazo de entrega no puede ser negativo."));
        }

        if (maximo > 0m && maximo < minimo)
        {
            return Resultado.Fallo(Error.Validacion("producto.niveles_incoherentes", "El stock máximo debe ser mayor o igual que el mínimo."));
        }

        StockMinimo = Math.Round(minimo, 3, MidpointRounding.AwayFromZero);
        StockMaximo = Math.Round(maximo, 3, MidpointRounding.AwayFromZero);
        PlazoEntregaDias = plazoEntregaDias;
        StockSeguridad = Math.Round(stockSeguridad, 3, MidpointRounding.AwayFromZero);
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    /// <summary>
    /// Actividad de negocio (línea/división del grupo) con la que se clasifica el artículo. Segmenta
    /// el catálogo y controla qué usuarios lo ven en Artículos. Null = sin actividad (visible a todos).
    /// </summary>
    public Guid? ActividadNegocioId { get; private set; }

    public bool Activo { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public DateTimeOffset ActualizadoEn { get; private set; }

    // --- Ficha logística y de comercio exterior (opcionales) ---

    /// <summary>Peso neto de una unidad (kg). Null = no informado.</summary>
    public decimal? PesoNeto { get; private set; }

    /// <summary>Peso bruto de una unidad con embalaje (kg).</summary>
    public decimal? PesoBruto { get; private set; }

    /// <summary>Alto de una unidad (cm).</summary>
    public decimal? Alto { get; private set; }

    /// <summary>Ancho de una unidad (cm).</summary>
    public decimal? Ancho { get; private set; }

    /// <summary>Fondo/profundidad de una unidad (cm).</summary>
    public decimal? Fondo { get; private set; }

    /// <summary>País de origen de la mercancía (ISO-3166 alfa-2). Para Intrastat y etiquetado.</summary>
    public string? PaisOrigen { get; private set; }

    /// <summary>Código de la nomenclatura combinada (TARIC/Intrastat) de la mercancía.</summary>
    public string? CodigoIntrastat { get; private set; }

    /// <summary>Marca comercial del artículo.</summary>
    public string? Marca { get; private set; }

    /// <summary>Fabricante del artículo.</summary>
    public string? Fabricante { get; private set; }

    /// <summary>Establece la ficha logística y de comercio exterior (todos los campos opcionales).</summary>
    public void EstablecerFichaLogistica(decimal? pesoNeto, decimal? pesoBruto, decimal? alto, decimal? ancho, decimal? fondo,
        string? paisOrigen, string? codigoIntrastat, string? marca, string? fabricante)
    {
        PesoNeto = Positivo(pesoNeto);
        PesoBruto = Positivo(pesoBruto);
        Alto = Positivo(alto);
        Ancho = Positivo(ancho);
        Fondo = Positivo(fondo);
        PaisOrigen = NormalizarPais(paisOrigen);
        CodigoIntrastat = TextoCorto(codigoIntrastat, 20);
        Marca = TextoCorto(marca, 80);
        Fabricante = TextoCorto(fabricante, 120);
    }

    private static decimal? Positivo(decimal? v) => v is > 0m ? v : null;

    private static string? NormalizarPais(string? pais) =>
        string.IsNullOrWhiteSpace(pais) ? null : pais.Trim().ToUpperInvariant()[..Math.Min(2, pais.Trim().Length)];

    private static string? TextoCorto(string? v, int max)
    {
        if (string.IsNullOrWhiteSpace(v))
        {
            return null;
        }

        var limpio = v.Trim();
        return limpio.Length > max ? limpio[..max] : limpio;
    }

    public static Resultado<Producto> Crear(
        Guid grupoId, string? referencia, string? nombre, TipoProducto tipo, decimal precioUnitario, decimal precioCompra, string? codigoIva, string? unidad, IReloj reloj, Guid? proveedorHabitualId = null, bool controlarStock = false,
        string? unidadCompra = null, decimal factorCompra = 1m, string? unidadVenta = null, decimal factorVenta = 1m, SeguimientoArticulo seguimiento = SeguimientoArticulo.Ninguno,
        IReadOnlyList<DatosUnidadArticulo>? unidades = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(nombre, precioUnitario, precioCompra, ref codigoIva)
            ?? (Normalizar(referencia) is { } codigo ? ValidarCodigo(codigo) : null);
        if (error is not null)
        {
            return Resultado.Fallo<Producto>(error);
        }

        var producto = new Producto(
            Guid.NewGuid(), grupoId, Normalizar(referencia), nombre!.Trim(), tipo, precioUnitario, precioCompra, codigoIva!, NormalizarUnidad(unidad), proveedorHabitualId, controlarStock, seguimiento, reloj.AhoraUtc);
        if (producto.FijarUnidades(producto.Unidad, unidadCompra, factorCompra, unidadVenta, factorVenta, unidades ?? []) is { } errorUnidades)
        {
            return Resultado.Fallo<Producto>(errorUnidades);
        }

        producto.RegistrarEvento(new ProductoCreado(producto.Id, grupoId, reloj.AhoraUtc));
        return Resultado.Ok(producto);
    }

    /// <summary>Fija el IVA de compra (null o vacío = el de venta) y si está libre de recargo de equivalencia.</summary>
    public void EstablecerFiscalidadAdicional(string? codigoIvaCompra, bool sinRecargo)
    {
        CodigoIvaCompra = Normalizar(codigoIvaCompra)?.ToUpperInvariant();
        SinRecargo = sinRecargo;
    }

    /// <summary>Clasifica el artículo en una actividad de negocio (null o vacío = sin actividad).</summary>
    public void EstablecerActividad(Guid? actividadNegocioId) =>
        ActividadNegocioId = actividadNegocioId is { } a && a != Guid.Empty ? a : null;

    public Resultado Actualizar(string? referencia, string? nombre, TipoProducto tipo, decimal precioUnitario, decimal precioCompra, string? codigoIva, string? unidad, IReloj reloj, Guid? proveedorHabitualId = null, bool controlarStock = false,
        string? unidadCompra = null, decimal factorCompra = 1m, string? unidadVenta = null, decimal factorVenta = 1m, SeguimientoArticulo seguimiento = SeguimientoArticulo.Ninguno,
        IReadOnlyList<DatosUnidadArticulo>? unidades = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);

        var error = Validar(nombre, precioUnitario, precioCompra, ref codigoIva);
        if (error is not null)
        {
            return Resultado.Fallo(error);
        }

        var codigo = Normalizar(referencia);
        if (codigo is not null && ValidarCodigo(codigo) is { } errorCodigo)
        {
            return Resultado.Fallo(errorCodigo);
        }

        // Las unidades se comprueban y se fijan juntas: si algo no cuadra, el artículo queda como estaba.
        if (FijarUnidades(NormalizarUnidad(unidad), unidadCompra, factorCompra, unidadVenta, factorVenta, unidades) is { } errorUnidades)
        {
            return Resultado.Fallo(errorUnidades);
        }

        // Sin código se conserva el que tiene: el artículo siempre tiene uno.
        Referencia = codigo ?? Referencia;
        Nombre = nombre!.Trim();
        Tipo = tipo;
        PrecioUnitario = Redondeo.Precio(precioUnitario);
        PrecioCompra = Redondeo.Precio(precioCompra);
        ProveedorHabitualId = proveedorHabitualId;
        ControlarStock = controlarStock;
        CodigoIva = codigoIva!;
        Seguimiento = seguimiento;
        ActualizadoEn = reloj.AhoraUtc;
        return Resultado.Ok();
    }

    public void Desactivar(IReloj reloj)
    {
        Activo = false;
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>Vuelve a dar de alta el artículo dado de baja.</summary>
    public void Reactivar(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        Activo = true;
        ActualizadoEn = reloj.AhoraUtc;
    }

    /// <summary>Establece la familia/categoría del artículo (se recorta; vacío = sin familia).</summary>
    public void EstablecerFamilia(string? familia)
    {
        var limpia = string.IsNullOrWhiteSpace(familia) ? null : familia.Trim();
        if (limpia is not null && limpia.Length > LongitudMaximaFamilia)
        {
            limpia = limpia[..LongitudMaximaFamilia];
        }

        Familia = limpia;
    }

    /// <summary>
    /// Enlaza el artículo con una familia del catálogo (o lo desvincula si <paramref name="familiaId"/>
    /// es null). El texto <see cref="Familia"/> se mantiene sincronizado con el nombre de la familia
    /// enlazada, de modo que las reglas de contabilización (que casan por nombre de familia) siguen
    /// funcionando sin cambios.
    /// </summary>
    public void EstablecerFamiliaId(Guid? familiaId, string? nombreFamilia)
    {
        FamiliaId = familiaId;
        if (familiaId is not null)
        {
            EstablecerFamilia(nombreFamilia);
        }
    }

    private static Error? Validar(string? nombre, decimal precio, decimal precioCompra, ref string? codigoIva)
    {
        if (string.IsNullOrWhiteSpace(nombre))
        {
            return Error.Validacion("producto.nombre_vacio", "El nombre del producto es obligatorio.");
        }

        if (nombre.Trim().Length > LongitudMaximaNombre)
        {
            return Error.Validacion("producto.nombre_largo", "El nombre del producto es demasiado largo.");
        }

        if (precio < 0)
        {
            return Error.Validacion("producto.precio_negativo", "El precio no puede ser negativo.");
        }

        if (precioCompra < 0)
        {
            return Error.Validacion("producto.precio_compra_negativo", "El precio de compra no puede ser negativo.");
        }

        // Que el código exista en la empresa lo comprueba el caso de uso, que conoce su catálogo de IVA.
        codigoIva = string.IsNullOrWhiteSpace(codigoIva) ? Impuesto.IvaGeneral.Codigo : codigoIva.Trim().ToUpperInvariant();
        return codigoIva.Length > TipoIva.LongitudMaximaCodigo
            ? Error.Validacion("producto.iva_largo", $"El código de IVA no puede superar {TipoIva.LongitudMaximaCodigo} caracteres.")
            : null;
    }

    private static string? Normalizar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    private static string NormalizarUnidad(string? unidad) => string.IsNullOrWhiteSpace(unidad) ? "ud" : unidad.Trim();

    private static string? NormalizarUnidadOpcional(string? unidad) => string.IsNullOrWhiteSpace(unidad) ? null : unidad.Trim();
}
