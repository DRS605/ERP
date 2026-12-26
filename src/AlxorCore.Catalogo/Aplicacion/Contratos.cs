using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Vista de un producto (incluye el porcentaje de IVA resuelto del catálogo).</summary>
/// <param name="DelCliente">Cómo lo llama el cliente para el que se busca, si se ha dicho cuál y le da referencia.</param>
public sealed record ProductoDto(
    Guid Id,
    string? Referencia,
    string Nombre,
    TipoProducto Tipo,
    decimal PrecioUnitario,
    string CodigoIva,
    decimal PorcentajeIva,
    string Unidad,
    bool Activo,
    decimal PrecioCompra,
    Guid? ProveedorHabitualId,
    bool ControlarStock,
    decimal Stock,
    string? UnidadCompra,
    decimal FactorCompra,
    string? UnidadVenta,
    decimal FactorVenta,
    decimal PrecioCompraPorUnidadCompra,
    decimal PrecioVentaPorUnidadVenta,
    SeguimientoArticulo Seguimiento,
    bool EsCompuesto,
    Guid? ProductoPadreId,
    bool EsPlantilla,
    string Variante,
    string? Familia,
    Guid? FamiliaId,
    Guid? ActividadNegocioId = null,
    decimal StockMinimo = 0m,
    decimal StockMaximo = 0m,
    decimal? PesoNeto = null,
    decimal? PesoBruto = null,
    decimal? Alto = null,
    decimal? Ancho = null,
    decimal? Fondo = null,
    string? PaisOrigen = null,
    string? CodigoIntrastat = null,
    string? CodigoBarras = null,
    string? Marca = null,
    string? Fabricante = null,
    int PlazoEntregaDias = 0,
    decimal StockSeguridad = 0m,
    ClaseArticulo Clase = ClaseArticulo.Mercaderia,
    string? DescripcionCorta = null,
    string? Descripcion = null,
    string? Alias = null,
    string? Observaciones = null,
    bool SeVende = true,
    bool SeCompra = true,
    bool TieneImagen = false,
    DateTimeOffset? CreadoEn = null,
    DateTimeOffset? ActualizadoEn = null,
    IReadOnlyList<UnidadArticuloDto>? Unidades = null,
    IReadOnlyList<CodigoBarrasDto>? CodigosBarras = null,
    string? CodigoIvaCompra = null,
    bool SinRecargo = false,
    IReadOnlyList<AtributoVarianteDto>? Atributos = null,
    int? VidaUtilDias = null,
    int? DiasMinimosVida = null,
    OrdenSalidaLote SalidaLotes = OrdenSalidaLote.Caducidad,
    Guid? MarcaId = null,
    Guid? FabricanteId = null,
    decimal? FactorSuplementario = null,
    decimal? Volumen = null,
    string? UnidadBulto = null,
    Guid? MercanciaPeligrosaId = null,
    string? AdrNombreTecnico = null,
    RegimenAdr? AdrRegimen = null,
    decimal? AdrCantidad = null,
    bool AdrContaminante = false,
    TipoComposicion? Composicion = null,
    bool PrecioSegunComponentes = false,
    bool CosteSegunComponentes = false,
    ReferenciaVendida? DelCliente = null,
    DatosPlastico? Plastico = null,
    decimal? ComisionVenta = null,
    IReadOnlyList<Guid>? OtrasActividades = null)
{
    /// <summary>Su nombre en los otros idiomas de los documentos, por código de idioma.</summary>
    public IReadOnlyDictionary<string, string> NombreEnIdiomas { get; init; } = Traducciones.Ninguna;

    /// <summary>¿Lo ve quien solo tiene esas actividades? El que no es de ninguna lo ven todos. Null = las tiene todas.</summary>
    public bool EsDeAlguna(IReadOnlyCollection<Guid>? actividades) =>
        actividades is null || ActividadNegocioId is not { } suya || actividades.Contains(suya) || (OtrasActividades ?? []).Any(actividades.Contains);

    /// <summary>Cuántas unidades base contiene una de las unidades del artículo: 1 la base y la que no sea suya.</summary>
    public decimal FactorDe(string unidad) =>
        Unidades?.FirstOrDefault(u => string.Equals(u.Unidad, unidad, StringComparison.OrdinalIgnoreCase))?.Factor ?? 1m;

    /// <summary>
    /// Construye el DTO. Las existencias (<paramref name="stock"/>) son por empresa (el catálogo se
    /// comparte por grupo), por lo que se pasan aparte; 0 cuando no procede o no hay existencias; las de un kit, los que se pueden
    /// servir con sus componentes. El porcentaje
    /// de IVA es el del catálogo de la empresa activa (<paramref name="iva"/>).
    /// </summary>
    public static ProductoDto Desde(Producto p, CatalogoIva iva, decimal stock = 0m)
    {
        ArgumentNullException.ThrowIfNull(p);
        ArgumentNullException.ThrowIfNull(iva);
        var porcentaje = iva.Porcentaje(p.CodigoIva);
        return new ProductoDto(p.Id, p.Referencia, p.Nombre, p.Tipo, p.PrecioUnitario, p.CodigoIva, porcentaje, p.Unidad, p.Activo, p.PrecioCompra, p.ProveedorHabitualId, p.ControlarStock, stock,
            p.UnidadCompra, p.FactorCompra, p.UnidadVenta, p.FactorVenta, p.PrecioCompraPorUnidadCompra, p.PrecioVentaPorUnidadVenta, p.Seguimiento, p.EsCompuesto,
            p.ProductoPadreId, p.EsPlantilla, p.ResumenVariante, p.Familia, p.FamiliaId, p.ActividadNegocioId, p.StockMinimo, p.StockMaximo,
            p.PesoNeto, p.PesoBruto, p.Alto, p.Ancho, p.Fondo, p.PaisOrigen, p.CodigoIntrastat, p.CodigoBarras, p.Marca, p.Fabricante,
            p.PlazoEntregaDias, p.StockSeguridad,
            p.Clase, p.DescripcionCorta, p.Descripcion, p.Alias, p.Observaciones, p.SeVende, p.SeCompra, p.TieneImagen, p.CreadoEn, p.ActualizadoEn,
            p.Unidades.OrderBy(u => u.Factor).ThenBy(u => u.Unidad, StringComparer.OrdinalIgnoreCase)
                .Select(u => new UnidadArticuloDto(u.Unidad, u.Cantidad, u.EnUnidad, u.Factor, u.Tara, p.PesoBrutoDe(u.Unidad), u.Volumen, p.VolumenDe(u.Unidad))).ToList(),
            p.CodigosBarras.Select(c => new CodigoBarrasDto(c.Codigo, c.Tipo, c.Unidad, c.Principal, p.FactorDe(c.Unidad) ?? 1m))
                .OrderByDescending(c => c.Principal).ThenBy(c => c.Factor).ThenBy(c => c.Codigo, StringComparer.Ordinal).ToList(),
            p.CodigoIvaCompra, p.SinRecargo,
            p.AtributosEnOrden.Select(a => new AtributoVarianteDto(a.CaracteristicaId, a.Nombre, a.Valor)).ToList(),
            p.VidaUtilDias, p.DiasMinimosVida, p.SalidaLotes, p.MarcaId, p.FabricanteId, p.FactorSuplementario,
            p.Volumen, p.UnidadBulto, p.MercanciaPeligrosaId, p.AdrNombreTecnico, p.AdrRegimen, p.AdrCantidad, p.AdrContaminante,
            p.EsCompuesto ? p.Composicion : null, p.PrecioSegunComponentes, p.CosteSegunComponentes, Plastico: p.Plastico,
            ComisionVenta: p.ComisionVenta, OtrasActividades: p.OtrasActividades)
        {
            NombreEnIdiomas = p.NombreEnIdiomas,
        };
    }
}

/// <summary>
/// Otra unidad en la que se maneja el artículo: contiene <paramref name="Cantidad"/> <paramref name="EnUnidad"/> (null = la
/// base), que son <paramref name="Factor"/> unidades base. <paramref name="PesoBruto"/> es el calculado con lo que contiene y su tara;
/// <paramref name="Volumen"/>, lo que ocupa por fuera en dm³ si se ha escrito, y <paramref name="VolumenTotal"/>, eso o lo que ocupa su contenido.
/// </summary>
public sealed record UnidadArticuloDto(string Unidad, decimal Cantidad, string? EnUnidad, decimal Factor, decimal? Tara, decimal? PesoBruto, decimal? Volumen = null, decimal? VolumenTotal = null);

/// <summary>Código de barras del artículo. <paramref name="Unidad"/> es la que lo lleva (null = la base), con sus unidades base.</summary>
public sealed record CodigoBarrasDto(string Codigo, TipoCodigoBarras Tipo, string? Unidad, bool Principal, decimal Factor);

/// <summary>Fila del histórico de movimientos de stock de un producto.</summary>
/// <param name="Fecha">Cuándo se registró.</param>
/// <param name="Dia">El día del movimiento.</param>
public sealed record MovimientoStockDto(DateTimeOffset Fecha, string Tipo, decimal Cantidad, decimal StockResultante, string? Motivo,
    DateOnly? Dia = null, string? Almacen = null, string? Ubicacion = null, string? Lote = null, string? Referencia = null, decimal? Coste = null)
{
    public static MovimientoStockDto Desde(MovimientoStock m) => new(m.CreadoEn, m.Tipo.ToString(), m.Cantidad, m.StockResultante, m.Motivo);
}

/// <summary>Fila del histórico de precios de un producto.</summary>
public sealed record HistoricoPrecioDto(DateTimeOffset RegistradoEn, decimal PrecioVenta, decimal PrecioCompra, string? Usuario = null, ProcesoPrecio Proceso = ProcesoPrecio.Manual, string? Detalle = null)
{
    public static HistoricoPrecioDto Desde(HistoricoPrecio h) => new(h.RegistradoEn, h.PrecioVenta, h.PrecioCompra, h.Usuario, h.Proceso, h.Detalle);
}

/// <summary>Un cambio del precio de venta de la ficha de un artículo.</summary>
public sealed record CambioDeFicha(Guid ProductoId, decimal Anterior, decimal Nuevo, DateTimeOffset RegistradoEn, string? Usuario, ProcesoPrecio Proceso = ProcesoPrecio.Manual, string? Detalle = null);

/// <summary>
/// Un tipo de IVA (o IGIC) que se puede elegir en la empresa. <paramref name="Porcentaje"/> es el que se repercute: 0 en los
/// exentos, no sujetos, con inversión del sujeto pasivo…; la <paramref name="Clase"/> dice cuál de ellos es.
/// </summary>
public sealed record ImpuestoDto(string Codigo, string Nombre, TipoImpuesto Tipo, decimal Porcentaje, decimal RecargoEquivalencia = 0m,
    ClaseIva Clase = ClaseIva.Ordinario);

/// <summary>Repositorio de productos (escritura).</summary>
public interface IRepositorioProductos : ICodigosDeArticulos
{
    /// <summary>El código que se daría ahora con ese prefijo, para enseñarlo: quien lo guarde puede encontrarse con el siguiente.</summary>
    Task<string> CodigoPropuestoAsync(string prefijo, CancellationToken ct = default);

    Task<Producto?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    void Agregar(Producto producto);

    void Eliminar(Producto producto);

    Task<bool> TieneVariantesAsync(Guid productoId, CancellationToken ct = default);

    /// <summary>Las variantes de una plantilla, para cambiarlas con ella.</summary>
    Task<IReadOnlyList<Producto>> VariantesDeAsync(Guid plantillaId, CancellationToken ct = default);

    /// <summary>Los artículos (también de baja) de esas familias, sin los de sus subfamilias.</summary>
    Task<IReadOnlyList<Producto>> DeFamiliasAsync(IReadOnlyCollection<Guid> familias, CancellationToken ct = default);

    /// <summary>Los artículos con esos ids, para cambiarlos; los que no existen no salen.</summary>
    Task<IReadOnlyList<Producto>> PorVariosIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>Los artículos con alguno de esos códigos (en mayúsculas) o de esas claves de código de barras, para cambiarlos.</summary>
    Task<IReadOnlyList<Producto>> PorCodigosAsync(IReadOnlyCollection<string> codigos, IReadOnlyCollection<string> clavesBarras, CancellationToken ct = default);

    /// <summary>Los compuestos (también de baja) que llevan directamente alguno de esos artículos, para cambiarlos.</summary>
    Task<IReadOnlyList<Producto>> CompuestosConAsync(IReadOnlyCollection<Guid> componentes, CancellationToken ct = default);

    /// <summary>Los compuestos que llevan todos esos artículos y ninguno más.</summary>
    Task<IReadOnlyList<Producto>> CompuestosSoloDeAsync(IReadOnlyCollection<Guid> componentes, CancellationToken ct = default);

    /// <summary>
    /// De lo que está sin guardar: los artículos a los que se les ha cambiado algún precio y los compuestos tocados cuyo precio o coste
    /// sale de sus componentes.
    /// </summary>
    (IReadOnlyCollection<Guid> ConOtroPrecio, IReadOnlyCollection<Producto> Compuestos) CambiosDePrecioSinGuardar();

    /// <summary>Cuáles de esos artículos tienen existencias en alguna empresa del grupo.</summary>
    Task<IReadOnlySet<Guid>> ConExistenciasAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    Task<ImagenArticulo?> ImagenAsync(Guid productoId, CancellationToken ct = default);

    Task GuardarImagenAsync(Guid productoId, ImagenArticulo imagen, CancellationToken ct = default);

    Task QuitarImagenAsync(Guid productoId, CancellationToken ct = default);
}

/// <summary>Un código de barras que ya tiene otro artículo.</summary>
public sealed record CodigoBarrasOcupado(string Codigo, string Articulo);

/// <summary>
/// Filtros de búsqueda de productos en servidor (todos opcionales). <paramref name="Texto"/> busca en
/// nombre, código, alias, descripción corta, marca y cualquiera de sus códigos de barras; <paramref name="FamiliaId"/> filtra por familia del catálogo, con
/// sus subfamilias salvo que <paramref name="SoloEsaFamilia"/>; <paramref name="SinFamilia"/>, los que no tienen ninguna;
/// <paramref name="ActividadId"/>, los de esa actividad de negocio, sea la suya o una de las otras;
/// <paramref name="ComoLosLlamaElCliente"/>, los que también salen al buscar ese texto porque el cliente los llama así.
/// </summary>
public sealed record FiltroProductos(
    string? Texto = null,
    Guid? FamiliaId = null,
    bool IncluirInactivos = false,
    IReadOnlyCollection<Guid>? ActividadesPermitidas = null,
    UsoArticulo? Uso = null,
    ClaseArticulo? Clase = null,
    bool SoloEsaFamilia = false,
    bool SinFamilia = false,
    IReadOnlyList<FiltroCaracteristica>? Caracteristicas = null,
    Guid? MarcaId = null,
    Guid? FabricanteId = null,
    IReadOnlyCollection<Guid>? ComoLosLlamaElCliente = null,
    Guid? ActividadId = null);

/// <summary>Un atributo de una variante, en su orden.</summary>
public sealed record AtributoVarianteDto(Guid? CaracteristicaId, string Nombre, string Valor);

/// <summary>
/// Solo los artículos que tienen un valor de una característica ese día; las variantes, también por lo que las distingue. Sin
/// valor ni límites, los que tienen cualquiera.
/// </summary>
/// <param name="Valor">Exactamente ese, como se guarda.</param>
/// <param name="Contiene">Que lo contenga, sin distinguir mayúsculas (textos).</param>
/// <param name="ValorMinimo">Desde esa fecha (AAAA-MM-DD).</param>
/// <param name="ValorMaximo">Hasta esa fecha.</param>
public sealed record FiltroCaracteristica(Guid CaracteristicaId, DateOnly Dia, string? Valor = null, string? Contiene = null, decimal? Minimo = null, decimal? Maximo = null,
    string? ValorMinimo = null, string? ValorMaximo = null);

/// <summary>En qué documentos se ofrece un artículo: los de venta solo ven lo que se vende; los de compra, lo que se compra.</summary>
public enum UsoArticulo
{
    Venta = 1,
    Compra = 2,
}

/// <summary>Consultas de lectura de productos (las usan la API y Facturación).</summary>
/// <summary>Lo que hace falta de un artículo para valorar sus existencias.</summary>
/// <param name="PrecioCompra">Coste de la ficha, por unidad de stock.</param>
public sealed record ArticuloValorable(Guid Id, string? Referencia, string Nombre, ClaseArticulo Clase, decimal PrecioCompra, string Unidad,
    SeguimientoArticulo Seguimiento, ReglasLote Lotes)
{
    /// <summary>Lo que pesa la unidad de stock con su envase, en kilos; si no se sabe, el peso neto.</summary>
    public decimal? Kilos { get; init; }

    /// <summary>Los metros cúbicos que ocupa la unidad de stock.</summary>
    public decimal? Metros { get; init; }
}

/// <summary>Consulta de varios artículos a la vez: para valorar existencias y para saber cómo lleva cada uno sus lotes.</summary>
public interface IConsultaArticulosValorables
{
    /// <summary>Los artículos pedidos, también los dados de baja (pueden tener existencias); los que no existen no salen.</summary>
    Task<IReadOnlyDictionary<Guid, ArticuloValorable>> PorIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>Los artículos en cuyo nombre, código o alias está ese texto, también los de baja.</summary>
    Task<IReadOnlyList<Guid>> QueCoincidenAsync(string texto, CancellationToken ct = default);

    /// <summary>La familia de un artículo y las de encima, de la más cercana a la principal. Vacía si no tiene.</summary>
    Task<IReadOnlyList<Guid>> FamiliasDeArticuloAsync(Guid productoId, CancellationToken ct = default);

    /// <summary>Una familia y las de encima, de ella a la principal. Vacía si no existe.</summary>
    Task<IReadOnlyList<Guid>> FamiliasDesdeAsync(Guid familiaId, CancellationToken ct = default);

    /// <summary>Los artículos de esas familias y de sus subfamilias, también los de baja, y cómo se llaman las que existen.</summary>
    Task<(IReadOnlyList<Guid> Articulos, IReadOnlyList<string> Familias)> DeFamiliasAsync(IReadOnlyCollection<Guid> familias, CancellationToken ct = default);
}

/// <summary>Un artículo que lleva plástico: lo que tiene cada unidad base.</summary>
public sealed record PlasticoDeArticulo(Guid ProductoId, string Nombre, DatosPlastico Plastico);

/// <summary>Lo que pesa y abulta cada unidad base de un artículo de almacén.</summary>
/// <param name="KilosPorUnidad">Kilos netos: su peso neto, lo que diga su unidad si se cuenta en peso o, en un kit sin peso propio, la suma de lo que lleva. Null = no se sabe.</param>
/// <param name="UnidadesPorBulto">Las que lleva el bulto en el que se transporta.</param>
/// <param name="UnidadesPorPale">Null = no se maneja en palés.</param>
public sealed record MedidasDeArticulo(decimal? KilosPorUnidad, decimal UnidadesPorBulto, decimal? UnidadesPorPale);

public interface IConsultaProductos
{
    Task<ProductoDto?> ObtenerAsync(Guid productoId, CancellationToken ct = default);

    /// <summary>Esos artículos, también los de baja; los que no existan no salen.</summary>
    async Task<IReadOnlyDictionary<Guid, ProductoDto>> ObtenerVariosAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productoIds);
        var articulos = new Dictionary<Guid, ProductoDto>();
        foreach (var id in productoIds.Distinct())
        {
            if (await ObtenerAsync(id, ct).ConfigureAwait(false) is { } articulo)
            {
                articulos[id] = articulo;
            }
        }

        return articulos;
    }

    Task<IReadOnlyList<ProductoDto>> ListarAsync(Guid grupoId, bool incluirInactivos = false, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default);

    /// <summary>Búsqueda paginada y filtrada de productos (el filtrado ocurre en la base de datos).</summary>
    Task<PaginaResultado<ProductoDto>> BuscarAsync(Guid empresaId, FiltroProductos filtro, Paginacion paginacion, CancellationToken ct = default);

    /// <summary>Los de esa búsqueda, sin paginar: solo cuáles son, por nombre.</summary>
    Task<IReadOnlyList<Guid>> IdsAsync(FiltroProductos filtro, CancellationToken ct = default);

    Task<IReadOnlyList<ProductoDto>> ListarVariantesAsync(Guid padreId, CancellationToken ct = default);

    /// <summary>Los que son kits de esos artículos, tal como se venden ahora.</summary>
    Task<IReadOnlyDictionary<Guid, KitVendido>> KitsAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default);

    /// <summary>Lo que pesan y abultan esos artículos. Los servicios no salen.</summary>
    Task<IReadOnlyDictionary<Guid, MedidasDeArticulo>> MedidasAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default);

    /// <summary>Los que llevan plástico de esos artículos, con sus datos para el impuesto sobre los envases.</summary>
    Task<IReadOnlyDictionary<Guid, PlasticoDeArticulo>> PlasticosAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default);

    /// <summary>La familia de cada uno de esos artículos y las que tiene por encima, de abajo arriba. Los que no tienen familia no salen.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<Guid>>> FamiliasAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<Guid>>>(new Dictionary<Guid, IReadOnlyList<Guid>>());

    /// <summary>Artículo con alguna de esas claves de código de barras (véase <see cref="CodigosBarras.Claves"/>); null si ninguno.</summary>
    Task<ProductoDto?> PorCodigoBarrasAsync(IReadOnlyList<string> claves, CancellationToken ct = default);

    /// <summary>Artículo con ese código exacto, sin distinguir mayúsculas; null si ninguno.</summary>
    Task<ProductoDto?> PorReferenciaAsync(string referencia, CancellationToken ct = default);
}

/// <summary>Las fotos de muchos artículos a la vez, para el catálogo.</summary>
public interface IFotosArticulos
{
    /// <summary>Las de esos artículos, los que la tengan. Null si entre todas ocupan más de <paramref name="maximo"/> bytes.</summary>
    Task<IReadOnlyDictionary<Guid, byte[]>?> ObtenerAsync(IReadOnlyCollection<Guid> productoIds, long maximo, CancellationToken ct = default);
}

/// <summary>Los envases que fabrica la empresa, para la contabilidad del impuesto sobre los envases de plástico.</summary>
public interface IArticulosPlastico
{
    /// <summary>Los artículos con plástico marcados como fabricados por la empresa, también los que están de baja.</summary>
    Task<IReadOnlyList<EnvaseFabricado>> FabricadosAsync(CancellationToken ct = default);
}

/// <param name="ControlarStock">Lleva control de stock: sus entradas en el almacén dicen cuánto se fabrica.</param>
public sealed record EnvaseFabricado(PlasticoDeArticulo Articulo, bool ControlarStock);

/// <summary>Repositorio del histórico de precios (solo escritura: se añaden filas).</summary>
public interface IRepositorioHistoricoPrecios
{
    void Agregar(HistoricoPrecio historico);

    /// <summary>Borra el histórico de un artículo que se elimina (no tiene sentido sin él).</summary>
    Task EliminarDeProductoAsync(Guid productoId, CancellationToken ct = default);
}

/// <summary>Consulta del histórico de precios de un producto.</summary>
public interface IConsultaHistoricoPrecios
{
    Task<IReadOnlyList<HistoricoPrecioDto>> ListarPorProductoAsync(Guid productoId, CancellationToken ct = default);

    /// <summary>Los artículos a los que se les cambió el precio de venta de la ficha entre dos días. El que se pone al darlos de alta no es un cambio.</summary>
    Task<IReadOnlyList<CambioDeFicha>> CambiosDeVentaAsync(Guid grupoId, DateOnly desde, DateOnly hasta, Guid? productoId, int maximo, CancellationToken ct = default);
}

/// <summary>El lote (o número de serie) de un movimiento de la ficha del artículo.</summary>
public sealed record LoteMovimiento(string Codigo, DateOnly? Caducidad = null, DateOnly? FechaFabricacion = null)
{
    /// <summary>Lo que admite el libro de existencias en un código de lote.</summary>
    public const int LongitudMaxima = 80;
}

/// <summary>
/// Libro único de existencias, que lleva el módulo Inventario por almacén, ubicación y lote. Catálogo no
/// guarda stock propio: los movimientos de la ficha del artículo (stock inicial, entradas, salidas y
/// ajustes) se registran aquí, en el almacén por defecto de la empresa, y el stock del artículo es la
/// suma de sus existencias en todos los almacenes de la empresa.
/// </summary>
public interface ILibroExistencias
{
    /// <summary>Stock total (todos los almacenes de la empresa) de cada artículo indicado.</summary>
    Task<IReadOnlyDictionary<Guid, decimal>> TotalesAsync(Guid empresaId, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default);

    /// <summary>
    /// Registra un movimiento de la ficha del artículo y devuelve el stock total resultante. Entrada y
    /// devolución entran en el almacén por defecto; salida y venta salen por FEFO (si falta stock, queda
    /// en negativo, como siempre ha admitido la ficha); un ajuste fija el total contado. Con <paramref name="lote"/>, entra
    /// con él, sale de él o fija lo contado de él; un artículo que va por lote no entra sin indicarlo.
    /// </summary>
    Task<Resultado<decimal>> RegistrarAsync(Guid empresaId, Guid productoId, TipoMovimientoStock tipo, decimal cantidad, string? motivo, LoteMovimiento? lote = null, CancellationToken ct = default);

    /// <summary>Movimientos del artículo en la empresa (más reciente primero) con el stock total tras cada uno.</summary>
    /// <param name="conTraspasos">Incluir los traspasos entre almacenes, que no cambian ese total.</param>
    Task<IReadOnlyList<MovimientoStockDto>> MovimientosAsync(Guid empresaId, Guid productoId, bool conTraspasos = false, CancellationToken ct = default);
}

/// <summary>Una línea vendida que puede descontar existencias (producto + cantidad).</summary>
/// <param name="Lote">El lote del que sale, si se ha elegido uno. Null = el que toque.</param>
public sealed record LineaVenta(Guid ProductoId, decimal Cantidad, string? Lote = null);

/// <summary>Lo que salió de un lote en una venta.</summary>
public sealed record LoteVendido(Guid ProductoId, string Lote, decimal Cantidad);

/// <summary>Una entrega con albarán, para encontrar lo que salió con él.</summary>
/// <param name="Hecha">El día que se apuntó: un albarán sin serie repite número cada año.</param>
/// <param name="DocumentoId">El albarán: lo que se movió por él se encuentra aunque se apuntara otro día, al corregirlo.</param>
/// <param name="ConFactura">Salió con una factura o un ticket, sin albarán.</param>
public sealed record EntregaAnterior(string Referencia, DateOnly Hecha, Guid? DocumentoId = null, bool ConFactura = false);

/// <summary>Lo que devuelve un cliente de un artículo que se le entregó.</summary>
/// <param name="Lote">El que devuelve. Null = el que salió.</param>
/// <param name="ARevisar">Va a la ubicación de devoluciones, de la que no se sirve nada, en vez de volver a su sitio.</param>
/// <param name="Entrega">Con lo que salió.</param>
public sealed record VueltaDeVenta(Guid ProductoId, decimal Cantidad, string? Lote, bool ARevisar, EntregaAnterior Entrega);

/// <summary>Cómo ha de quedar lo que salió con un albarán que se corrige.</summary>
/// <param name="Entrega">Con lo que salió.</param>
/// <param name="Queda">Lo que al final se ha entregado, con el lote de lo que se eligió. Vacío = no se entregó nada.</param>
/// <param name="Articulos">Los que llevaba y los que lleva.</param>
/// <param name="SoloDe">El almacén del que ha de haber salido todo. Null = vale de donde saliera.</param>
/// <param name="Fecha">El día de la entrega.</param>
/// <param name="FechaAnterior">El día que decía antes, si se ha cambiado.</param>
public sealed record CorreccionEntrega(EntregaAnterior Entrega, IReadOnlyList<LineaVenta> Queda, IReadOnlyCollection<Guid> Articulos, Guid? SoloDe, DateOnly Fecha, DateOnly? FechaAnterior = null);

/// <summary>
/// Puerto que mueve existencias al vender. Lo usa Facturación al emitir, anular o rectificar facturas y
/// tickets, sin conocer el módulo Inventario, que lo implementa sobre el libro único de existencias. Es
/// tolerante: ignora los artículos sin control de stock y no falla por falta de stock (la venta ya es un
/// hecho fiscal).
/// </summary>
public interface IStockVentas
{
    /// <summary>
    /// Saca lo vendido del <paramref name="almacenId"/> del documento o, si no lo indica, de cualquier
    /// almacén por FEFO. Los movimientos llevan la <paramref name="referencia"/> (nº de factura o ticket) y la <paramref name="fecha"/> en que
    /// salió, que es la del documento aunque se haga después: las existencias a fin de mes no cuentan lo ya vendido. Sin ella, o si es futura, hoy.
    /// </summary>
    /// <param name="documento">La factura o el ticket, para llegar a él desde el movimiento.</param>
    /// <param name="pedidoId">El pedido que se sirve: sale lo que tenía reservado, con su lote si se le dio uno.</param>
    Task DescontarVentaAsync(Guid empresaId, IReadOnlyList<LineaVenta> lineas, Guid? almacenId = null, string? referencia = null, DateOnly? fecha = null,
        DocumentoOrigen? documento = null, Guid? pedidoId = null, CancellationToken ct = default);

    /// <summary>
    /// El almacén que sirve todo eso: el de por defecto si lo tiene o si no lo tiene ninguno; si no, otro que lo tenga entero. Null si hay que juntarlo de
    /// varios o si no hay nada que mover.
    /// </summary>
    Task<Guid?> AlmacenQueSirveAsync(Guid empresaId, IReadOnlyList<LineaVenta> lineas, CancellationToken ct = default);

    /// <summary>Lo que falta por sacar para que lo que salió con un albarán quede como se pide, sin mover nada.</summary>
    Task<IReadOnlyList<LineaVenta>> FaltaPorSacarAsync(Guid empresaId, CorreccionEntrega correccion, CancellationToken ct = default);

    /// <summary>
    /// Devuelve a su sitio y a su lote lo que salió de más con un albarán que se corrige, y pasa al nuevo día lo que se queda. Lo que falte por sacar
    /// (<see cref="FaltaPorSacarAsync"/>) lo saca después quien corrige.
    /// </summary>
    Task DevolverLoQueSobraAsync(Guid empresaId, CorreccionEntrega correccion, string motivo, DocumentoOrigen documento, CancellationToken ct = default);

    /// <summary>Comprueba que hay bastante de los lotes que se han elegido y que se pueden servir. Las líneas sin lote no se miran.</summary>
    /// <param name="almacenId">El almacén del que salen. Null = de cualquiera.</param>
    /// <returns>Por qué no se puede; null si se puede.</returns>
    Task<Error?> LoteQueNoSirveAsync(Guid empresaId, Guid? almacenId, IReadOnlyList<LineaVenta> lineas, CancellationToken ct = default);

    /// <summary>
    /// Devuelve a existencias lo que una venta descontó (anulación de la factura o rectificativa que
    /// reduce cantidades): a la ubicación y el lote de donde salió con la <paramref name="referencia"/>
    /// de la venta original y, lo que no se encuentre, al <paramref name="almacenId"/> o al por defecto. Entra con la <paramref name="fecha"/> del documento.
    /// </summary>
    /// <param name="entregas">Los albaranes con los que salió, si la factura se hizo de lo ya entregado.</param>
    /// <param name="documento">Por el que vuelve: la rectificativa o la factura anulada.</param>
    Task ReponerVentaAsync(Guid empresaId, IReadOnlyList<LineaVenta> lineas, string motivo, Guid? almacenId = null, string? referencia = null, DateOnly? fecha = null,
        IReadOnlyList<EntregaAnterior>? entregas = null, DocumentoOrigen? documento = null, CancellationToken ct = default);

    /// <summary>Comprueba que se puede recoger lo que devuelve un cliente: que cada lote salió con esa entrega y que en el almacén elegido puede entrar algo.</summary>
    /// <returns>Por qué no se puede; null si se puede.</returns>
    Task<Error?> NoSePuedeRecogerAsync(Guid empresaId, IReadOnlyList<VueltaDeVenta> vuelven, Guid? almacenId, CancellationToken ct = default);

    /// <summary>
    /// Mete en el almacén lo que devuelve un cliente: en la ubicación y con el lote con los que salió, o en la ubicación de devoluciones si hay que revisarlo.
    /// </summary>
    /// <param name="almacenId">Donde entra todo. Null = cada cosa, en el almacén del que salió.</param>
    /// <param name="documento">La devolución.</param>
    Task RecogerDevolucionAsync(Guid empresaId, IReadOnlyList<VueltaDeVenta> vuelven, Guid? almacenId, string motivo, DateOnly fecha, DocumentoOrigen documento, CancellationToken ct = default);

    /// <summary>Vuelve a sacar lo que entró con una devolución que se anula. Si ya no está donde se dejó, sale de lo que haya.</summary>
    Task DeshacerDevolucionAsync(Guid empresaId, DocumentoOrigen documento, string motivo, CancellationToken ct = default);

    /// <summary>De qué lotes salió lo entregado con un albarán, sin lo que se devolvió al corregirlo, o con una factura.</summary>
    Task<IReadOnlyList<LoteVendido>> LotesVendidosAsync(Guid empresaId, EntregaAnterior entrega, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default);

    /// <summary>El almacén del que salió lo entregado con un albarán o con una factura. Null si salió de varios o no se movió nada.</summary>
    Task<Guid?> AlmacenDeSalidaAsync(Guid empresaId, EntregaAnterior entrega, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default);
}

/// <summary>Unidad de trabajo del módulo Catálogo.</summary>
public interface IUnidadDeTrabajoCatalogo : IUnidadDeTrabajo
{
    /// <summary>Olvida lo que se ha cambiado y no se ha guardado, con todo lo leído: hay que volver a leerlo.</summary>
    void Olvidar();
}
