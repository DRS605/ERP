using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>
/// Datos de un producto para crear o actualizar. Lo que se omite (null) al crear sale de su familia y, sin ella, del valor de
/// siempre: servicio, sin control de stock ni lote, se vende y se compra; al actualizar, se queda como estaba.
/// </summary>
/// <param name="HeredarDeFamilia">
/// False en un alta que ya trae resuelto lo de la familia (la ficha, que lo enseña y deja quitarlo): lo vacío se queda vacío.
/// El IVA y el código se siguen proponiendo si faltan.
/// </param>
/// <param name="VidaUtilDias">Véase <see cref="ReglasLote"/>; solo en artículos con lote o número de serie.</param>
/// <param name="LoteInicial">Lote (o número de serie) del stock inicial. Obligatorio si lo hay y el artículo va por lote.</param>
/// <param name="CaducidadInicial">Caducidad del stock inicial. Null = la que salga de la vida útil.</param>
/// <param name="MarcaId">Su marca. Sin ella vale <paramref name="Marca"/>, por su nombre: si no existe se crea. Lo mismo el fabricante.</param>
/// <param name="FactorSuplementario">Unidades suplementarias, las que pide <paramref name="CodigoIntrastat"/>, por unidad base. Null = las que se calculen.</param>
/// <param name="Volumen">Lo que ocupa una unidad base, en dm³. Null = lo que salga de sus medidas.</param>
/// <param name="UnidadBulto">Unidad en la que se transporta: una de cada es un bulto. Null = la de venta.</param>
/// <param name="MercanciaPeligrosaId">Su entrada en la lista del ADR, con lo que añade el artículo (véase <see cref="DatosAdrArticulo"/>). Null = no es mercancía peligrosa.</param>
/// <param name="Plastico">El plástico que lleva una unidad base, para el impuesto sobre los envases. Null = ninguno que declarar.</param>
public sealed record DatosProducto(
    string Nombre,
    decimal PrecioUnitario,
    string? Referencia = null,
    TipoProducto? Tipo = null,
    string? CodigoIva = null,
    string? Unidad = null,
    decimal PrecioCompra = 0m,
    Guid? ProveedorHabitualId = null,
    bool? ControlarStock = null,
    decimal StockInicial = 0m,
    string? UnidadCompra = null,
    decimal FactorCompra = 1m,
    string? UnidadVenta = null,
    decimal FactorVenta = 1m,
    SeguimientoArticulo? Seguimiento = null,
    string? Familia = null,
    Guid? FamiliaId = null,
    Guid? ActividadNegocioId = null,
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
    ClaseArticulo? Clase = null,
    string? DescripcionCorta = null,
    string? Descripcion = null,
    string? Alias = null,
    string? Observaciones = null,
    bool? SeVende = null,
    bool? SeCompra = null,
    IReadOnlyList<DatosUnidadArticulo>? Unidades = null,
    IReadOnlyList<DatosCodigoBarras>? CodigosBarras = null,
    string? CodigoIvaCompra = null,
    bool SinRecargo = false,
    bool HeredarDeFamilia = true,
    int? VidaUtilDias = null,
    int? DiasMinimosVida = null,
    OrdenSalidaLote? SalidaLotes = null,
    string? LoteInicial = null,
    DateOnly? CaducidadInicial = null,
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
    DatosPlastico? Plastico = null,
    decimal? ComisionVenta = null,
    IReadOnlyList<Guid>? OtrasActividades = null)
{
    /// <summary>Su nombre en los otros idiomas de los documentos, por código de idioma. Null = en ninguno.</summary>
    public IReadOnlyDictionary<string, string?>? NombreEnIdiomas { get; init; }

    /// <summary>Cómo se llevan sus lotes, con el valor de siempre en lo que falte.</summary>
    internal ReglasLote ReglasLote => new(VidaUtilDias, DiasMinimosVida, SalidaLotes ?? OrdenSalidaLote.Caducidad);

    internal DatosAdrArticulo? Adr => MercanciaPeligrosaId is { } id ? new DatosAdrArticulo(id, AdrNombreTecnico, AdrRegimen ?? RegimenAdr.Completo, AdrCantidad, AdrContaminante) : null;

    /// <summary>
    /// Todos los datos de una ficha tal como están, para cambiar solo alguno (<c>with { … }</c>) sin borrar los demás. El
    /// stock inicial no se repite: las existencias no son de la ficha.
    /// </summary>
    public static DatosProducto Desde(ProductoDto p)
    {
        ArgumentNullException.ThrowIfNull(p);
        return new DatosProducto(p.Nombre, p.PrecioUnitario, p.Referencia, p.Tipo, p.CodigoIva, p.Unidad, p.PrecioCompra, p.ProveedorHabitualId,
            p.ControlarStock, 0m, p.UnidadCompra, p.FactorCompra, p.UnidadVenta, p.FactorVenta, p.Seguimiento, p.Familia, p.FamiliaId, p.ActividadNegocioId,
            p.PesoNeto, p.PesoBruto, p.Alto, p.Ancho, p.Fondo, p.PaisOrigen, p.CodigoIntrastat, p.CodigoBarras, p.Marca, p.Fabricante,
            p.Clase, p.DescripcionCorta, p.Descripcion, p.Alias, p.Observaciones, p.SeVende, p.SeCompra,
            p.Unidades?.Select(u => new DatosUnidadArticulo(u.Unidad, u.Cantidad, u.EnUnidad, u.Tara, u.Volumen)).ToList(),
            p.CodigosBarras?.Select(c => new DatosCodigoBarras(c.Codigo, c.Unidad, c.Principal, c.Tipo)).ToList(),
            p.CodigoIvaCompra, p.SinRecargo, VidaUtilDias: p.VidaUtilDias, DiasMinimosVida: p.DiasMinimosVida, SalidaLotes: p.SalidaLotes,
            MarcaId: p.MarcaId, FabricanteId: p.FabricanteId, FactorSuplementario: p.FactorSuplementario, Volumen: p.Volumen, UnidadBulto: p.UnidadBulto,
            MercanciaPeligrosaId: p.MercanciaPeligrosaId, AdrNombreTecnico: p.AdrNombreTecnico, AdrRegimen: p.AdrRegimen, AdrCantidad: p.AdrCantidad, AdrContaminante: p.AdrContaminante,
            Plastico: p.Plastico, ComisionVenta: p.ComisionVenta, OtrasActividades: p.OtrasActividades)
        {
            NombreEnIdiomas = p.NombreEnIdiomas.ToDictionary(n => n.Key, n => (string?)n.Value),
        };
    }
}

/// <summary>Comprueba que los códigos de barras de un artículo no los tenga otro del grupo.</summary>
internal static class CodigosBarrasDelGrupo
{
    public static async Task<Resultado> ComprobarAsync(ICodigosDeArticulos productos, Producto producto, CancellationToken ct)
    {
        if (producto.CodigosBarras.Count == 0)
        {
            return Resultado.Ok();
        }

        var ocupado = await productos.CodigoBarrasOcupadoAsync(producto.CodigosBarras.Select(c => c.Clave).ToList(), producto.Id, ct).ConfigureAwait(false);
        return ocupado is null ? Resultado.Ok() : Resultado.Fallo(Duplicado(ocupado.Codigo, ocupado.Articulo));
    }

    public static Error Duplicado(string codigo, string? articulo) =>
        Error.Conflicto("producto.codigo_barras_duplicado", articulo is null
            ? $"El código de barras {codigo} está repetido."
            : $"El código de barras {codigo} ya lo tiene el artículo «{articulo}».");
}

/// <summary>Caso de uso: crear un producto en la empresa activa.</summary>
public sealed class CrearProducto
{
    private readonly IRepositorioProductos _productos;
    private readonly PreparadorArticulos _preparador;
    private readonly ILibroExistencias _existencias;
    private readonly IConsultaFamilias _familias;
    private readonly ICatalogoIvaEmpresa _iva;
    private readonly IUnidadDeTrabajoCatalogo _unidadDeTrabajo;

    public CrearProducto(IRepositorioProductos productos, PreparadorArticulos preparador, ILibroExistencias existencias, IConsultaFamilias familias, ICatalogoIvaEmpresa iva,
        IUnidadDeTrabajoCatalogo unidadDeTrabajo)
    {
        _productos = productos;
        _preparador = preparador;
        _existencias = existencias;
        _familias = familias;
        _iva = iva;
        _unidadDeTrabajo = unidadDeTrabajo;
    }

    /// <summary>
    /// Crea el artículo en el grupo (catálogo compartido). Si lleva control de stock y se indica un
    /// stock inicial, entra en el almacén por defecto de la <b>empresa</b> activa
    /// (<paramref name="empresaId"/>), pues las existencias son por empresa.
    /// </summary>
    public async Task<Resultado<ProductoDto>> EjecutarAsync(Guid grupoId, Guid empresaId, DatosProducto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var familia = await ResolverFamilia.BuscarAsync(_familias, datos, null, ct).ConfigureAwait(false);
        if (familia.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(familia.Error);
        }

        var preparado = await _preparador.NuevoAsync(grupoId, datos, familia.Valor, _productos, ct: ct).ConfigureAwait(false);
        if (preparado.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(preparado.Error);
        }

        var producto = preparado.Valor.Producto;
        var inicial = ComprobarStockInicial(producto, datos);
        if (inicial.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(inicial.Error);
        }

        await _preparador.AntesDeGuardarAsync([preparado.Valor], ct: ct).ConfigureAwait(false);
        _productos.Agregar(producto);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);

        // El stock inicial entra en el libro de existencias una vez guardado el artículo.
        var stock = 0m;
        if (producto.ControlarStock && datos.StockInicial > 0m)
        {
            var entrada = await _existencias.RegistrarAsync(empresaId, producto.Id, TipoMovimientoStock.Entrada, datos.StockInicial, "Stock inicial",
                string.IsNullOrWhiteSpace(datos.LoteInicial) ? null : new LoteMovimiento(datos.LoteInicial.Trim(), datos.CaducidadInicial), ct).ConfigureAwait(false);
            if (entrada.EsFallo)
            {
                return Resultado.Fallo<ProductoDto>(Error.Conflicto("producto.stock_inicial_no_entrado",
                    $"El artículo {producto.Referencia} se ha dado de alta, pero su stock inicial no ha entrado: {entrada.Error.Mensaje}"));
            }

            stock = entrada.Valor;
        }

        return Resultado.Ok(ProductoDto.Desde(producto, await _iva.ObtenerAsync(ct).ConfigureAwait(false), stock));
    }

    /// <summary>El stock inicial de un artículo por lote entra con el suyo: si falta, se dice antes de darlo de alta.</summary>
    private static Resultado ComprobarStockInicial(Producto producto, DatosProducto datos)
    {
        if (!producto.ControlarStock || datos.StockInicial <= 0m || (!producto.RequiereLoteOSerie && string.IsNullOrWhiteSpace(datos.LoteInicial)))
        {
            return Resultado.Ok();
        }

        if (producto.Seguimiento == SeguimientoArticulo.Serie && datos.StockInicial != 1m)
        {
            return Resultado.Fallo(Error.Validacion("producto.stock_inicial_serie",
                "Cada unidad entra con su número de serie: da de alta el artículo sin stock inicial y registra después la entrada con sus números."));
        }

        if (datos.LoteInicial?.Trim().Length > LoteMovimiento.LongitudMaxima)
        {
            return Resultado.Fallo(Error.Validacion("producto.lote_inicial_largo", $"El lote del stock inicial no puede pasar de {LoteMovimiento.LongitudMaxima} caracteres."));
        }

        return string.IsNullOrWhiteSpace(datos.LoteInicial)
            ? Resultado.Fallo(Error.Validacion("producto.stock_inicial_sin_lote", producto.Seguimiento == SeguimientoArticulo.Serie
                ? "Indica el número de serie de la unidad con la que empieza."
                : "Indica el lote del stock inicial: el artículo va por lotes."))
            : Resultado.Ok();
    }
}

/// <summary>Caso de uso: actualizar un producto.</summary>
public sealed class ActualizarProducto
{
    private readonly IRepositorioProductos _productos;
    private readonly PreparadorArticulos _preparador;
    private readonly IConsultaFamilias _familias;
    private readonly ICatalogoIvaEmpresa _iva;
    private readonly IUnidadDeTrabajoCatalogo _unidadDeTrabajo;

    public ActualizarProducto(IRepositorioProductos productos, PreparadorArticulos preparador, IConsultaFamilias familias, ICatalogoIvaEmpresa iva, IUnidadDeTrabajoCatalogo unidadDeTrabajo)
    {
        _productos = productos;
        _preparador = preparador;
        _familias = familias;
        _iva = iva;
        _unidadDeTrabajo = unidadDeTrabajo;
    }

    public async Task<Resultado<ProductoDto>> EjecutarAsync(Guid productoId, DatosProducto datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var producto = await _productos.ObtenerPorIdAsync(productoId, ct).ConfigureAwait(false);
        if (producto is null)
        {
            return Resultado.Fallo<ProductoDto>(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        var familia = await ResolverFamilia.BuscarAsync(_familias, datos, producto, ct).ConfigureAwait(false);
        if (familia.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(familia.Error);
        }

        var preparado = await _preparador.CambiarAsync(producto, datos, familia.Valor, _productos, ct).ConfigureAwait(false);
        if (preparado.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(preparado.Error);
        }

        await _preparador.AntesDeGuardarAsync([preparado.Valor], ct: ct).ConfigureAwait(false);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ProductoDto.Desde(producto, await _iva.ObtenerAsync(ct).ConfigureAwait(false)));
    }
}

/// <summary>Caso de uso: listar el histórico de precios de un producto (más reciente primero).</summary>
public sealed class ListarHistoricoPrecios
{
    private readonly IConsultaHistoricoPrecios _consulta;

    public ListarHistoricoPrecios(IConsultaHistoricoPrecios consulta) => _consulta = consulta;

    public Task<IReadOnlyList<HistoricoPrecioDto>> EjecutarAsync(Guid productoId, CancellationToken ct = default) =>
        _consulta.ListarPorProductoAsync(productoId, ct);
}

/// <summary>Caso de uso: listar los productos de la empresa activa.</summary>
public sealed class ListarProductos
{
    private readonly IConsultaProductos _consulta;

    public ListarProductos(IConsultaProductos consulta) => _consulta = consulta;

    public Task<IReadOnlyList<ProductoDto>> EjecutarAsync(Guid grupoId, IReadOnlyCollection<Guid>? actividadesPermitidas = null, CancellationToken ct = default) =>
        _consulta.ListarAsync(grupoId, false, actividadesPermitidas, ct);
}

/// <summary>Caso de uso: buscar productos con filtros (texto, familia, activos) y paginación en servidor.</summary>
public sealed class BuscarProductos
{
    private readonly IConsultaProductos _consulta;
    private readonly ReferenciasParaVender _referencias;

    public BuscarProductos(IConsultaProductos consulta, ReferenciasParaVender referencias)
    {
        _consulta = consulta;
        _referencias = referencias;
    }

    /// <summary>Con <paramref name="clienteId"/>, busca también por el código y el nombre que les da ese cliente, y los devuelve con ellos.</summary>
    public async Task<Nucleo.Consultas.PaginaResultado<ProductoDto>> EjecutarAsync(Guid grupoId, FiltroProductos filtro, Nucleo.Consultas.Paginacion paginacion, Guid? empresaId = null, Guid? clienteId = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (empresaId is not { } empresa || clienteId is not { } cliente)
        {
            return await _consulta.BuscarAsync(grupoId, filtro, paginacion, ct).ConfigureAwait(false);
        }

        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            filtro = filtro with { ComoLosLlamaElCliente = await _referencias.ConTextoAsync(empresa, cliente, filtro.Texto, ct).ConfigureAwait(false) };
        }

        var pagina = await _consulta.BuscarAsync(grupoId, filtro, paginacion, ct).ConfigureAwait(false);
        var suyas = await _referencias.DelDiaAsync(empresa, cliente, null, pagina.Elementos.Select(p => p.Id).ToList(), ct).ConfigureAwait(false);
        return pagina with { Elementos = pagina.Elementos.Select(p => suyas.TryGetValue(p.Id, out var suya) ? p with { DelCliente = suya } : p).ToList() };
    }
}

/// <summary>Caso de uso: obtener un producto por su identificador.</summary>
public sealed class ObtenerProducto
{
    private readonly IConsultaProductos _consulta;

    public ObtenerProducto(IConsultaProductos consulta) => _consulta = consulta;

    public async Task<Resultado<ProductoDto>> EjecutarAsync(Guid productoId, CancellationToken ct = default)
    {
        var producto = await _consulta.ObtenerAsync(productoId, ct).ConfigureAwait(false);
        return producto is null
            ? Resultado.Fallo<ProductoDto>(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."))
            : Resultado.Ok(producto);
    }
}

/// <summary>Datos de un movimiento de stock manual.</summary>
/// <param name="Lote">Lote o número de serie. Un artículo que va por lote no entra sin él; una salida sin lote toma el que toque.</param>
/// <param name="Caducidad">Caducidad del lote que entra. Null = la que salga de la vida útil del artículo.</param>
public sealed record DatosMovimientoStock(TipoMovimientoStock Tipo, decimal Cantidad, string? Motivo = null, string? Lote = null, DateOnly? Caducidad = null,
    DateOnly? FechaFabricacion = null);

/// <summary>
/// Caso de uso: registrar un movimiento de stock (entrada, salida o ajuste) de un producto en la empresa
/// activa, desde su ficha. Va al libro único de existencias (almacén por defecto).
/// </summary>
public sealed class RegistrarMovimientoStock
{
    private readonly IRepositorioProductos _productos;
    private readonly ILibroExistencias _existencias;
    private readonly ICatalogoIvaEmpresa _iva;

    public RegistrarMovimientoStock(IRepositorioProductos productos, ILibroExistencias existencias, ICatalogoIvaEmpresa iva)
    {
        _iva = iva;
        _productos = productos;
        _existencias = existencias;
    }

    public async Task<Resultado<ProductoDto>> EjecutarAsync(Guid empresaId, Guid productoId, DatosMovimientoStock datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);

        var producto = await _productos.ObtenerPorIdAsync(productoId, ct).ConfigureAwait(false);
        if (producto is null)
        {
            return Resultado.Fallo<ProductoDto>(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        if (!producto.ControlarStock)
        {
            return Resultado.Fallo<ProductoDto>(Error.Conflicto("producto.sin_control_stock", "Este artículo no lleva control de stock."));
        }

        var total = await _existencias.RegistrarAsync(empresaId, productoId, datos.Tipo, datos.Cantidad, datos.Motivo,
            string.IsNullOrWhiteSpace(datos.Lote) ? null : new LoteMovimiento(datos.Lote.Trim(), datos.Caducidad, datos.FechaFabricacion), ct).ConfigureAwait(false);
        return total.EsFallo
            ? Resultado.Fallo<ProductoDto>(total.Error)
            : Resultado.Ok(ProductoDto.Desde(producto, await _iva.ObtenerAsync(ct).ConfigureAwait(false), total.Valor));
    }
}

/// <summary>Caso de uso: listar los movimientos de stock de un producto en la empresa activa (más reciente primero).</summary>
public sealed class ListarMovimientosStock
{
    private readonly ILibroExistencias _existencias;

    public ListarMovimientosStock(ILibroExistencias existencias) => _existencias = existencias;

    public Task<IReadOnlyList<MovimientoStockDto>> EjecutarAsync(Guid empresaId, Guid productoId, bool conTraspasos = false, CancellationToken ct = default) =>
        _existencias.MovimientosAsync(empresaId, productoId, conTraspasos, ct);
}

/// <summary>Caso de uso: fijar los niveles de reposición (stock mínimo y máximo) de un artículo.</summary>
public sealed class EstablecerNivelesStock
{
    private readonly IRepositorioProductos _productos;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public EstablecerNivelesStock(IRepositorioProductos productos, IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _productos = productos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado> EjecutarAsync(Guid productoId, decimal minimo, decimal maximo, int plazoEntregaDias = 0, decimal stockSeguridad = 0m, CancellationToken ct = default)
    {
        var producto = await _productos.ObtenerPorIdAsync(productoId, ct).ConfigureAwait(false);
        if (producto is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        var r = producto.EstablecerNiveles(minimo, maximo, plazoEntregaDias, stockSeguridad, _reloj);
        if (r.EsFallo)
        {
            return r;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
