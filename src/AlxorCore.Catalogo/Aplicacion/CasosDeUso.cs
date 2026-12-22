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
    bool AdrContaminante = false)
{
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
            MercanciaPeligrosaId: p.MercanciaPeligrosaId, AdrNombreTecnico: p.AdrNombreTecnico, AdrRegimen: p.AdrRegimen, AdrCantidad: p.AdrCantidad, AdrContaminante: p.AdrContaminante);
    }
}

/// <summary>Comprueba que los códigos de barras de un artículo no los tenga otro del grupo.</summary>
internal static class CodigosBarrasDelGrupo
{
    public static async Task<Resultado> ComprobarAsync(IRepositorioProductos productos, Producto producto, CancellationToken ct)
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
    private readonly IRepositorioHistoricoPrecios _historico;
    private readonly ILibroExistencias _existencias;
    private readonly IConsultaFamilias _familias;
    private readonly MaestroUnidades _unidades;
    private readonly MaestroMarcas _marcas;
    private readonly MaestroMercancias _mercancias;
    private readonly MaestroPeligrosas _peligrosas;
    private readonly ICatalogoIvaEmpresa _iva;
    private readonly IUnidadDeTrabajoCatalogo _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public CrearProducto(IRepositorioProductos productos, IRepositorioHistoricoPrecios historico, ILibroExistencias existencias, IConsultaFamilias familias, MaestroUnidades unidades, MaestroMarcas marcas, MaestroMercancias mercancias, MaestroPeligrosas peligrosas, ICatalogoIvaEmpresa iva, IUnidadDeTrabajoCatalogo unidadDeTrabajo, IReloj reloj)
    {
        _iva = iva;
        _unidades = unidades;
        _marcas = marcas;
        _mercancias = mercancias;
        _peligrosas = peligrosas;
        _productos = productos;
        _historico = historico;
        _existencias = existencias;
        _familias = familias;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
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

        var efectivos = familia.Valor?.Efectivos;
        var conUnidades = await _unidades.ResolverAsync(grupoId, ResolverFamilia.Completar(datos, efectivos), null, ct).ConfigureAwait(false);
        if (conUnidades.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(conUnidades.Error);
        }

        var fiscal = await FiscalidadArticulo.ResolverAsync(_iva, efectivos, conUnidades.Valor, null, ct).ConfigureAwait(false);
        if (fiscal.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(fiscal.Error);
        }

        datos = fiscal.Valor;
        var codigo = await CodigosArticulo.ResolverAsync(_productos, grupoId, datos.Referencia, null, prefijo: efectivos?.PrefijoArticulos, ct: ct).ConfigureAwait(false);
        if (codigo.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(codigo.Error);
        }

        var producto = Producto.Crear(grupoId, codigo.Valor, datos.Nombre, datos.Tipo!.Value, datos.PrecioUnitario, datos.PrecioCompra, datos.CodigoIva, datos.Unidad, _reloj, datos.ProveedorHabitualId, datos.ControlarStock!.Value, datos.UnidadCompra, datos.FactorCompra, datos.UnidadVenta, datos.FactorVenta, datos.Seguimiento!.Value, datos.Unidades);
        if (producto.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(producto.Error);
        }

        var identificacion = IdentificacionArticulo.Aplicar(producto.Valor, datos, _reloj, nuevo: true);
        if (identificacion.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(identificacion.Error);
        }

        var lotes = producto.Valor.EstablecerReglasLote(datos.ReglasLote, _reloj);
        if (lotes.EsCorrecto)
        {
            lotes = ComprobarStockInicial(producto.Valor, datos);
        }

        if (lotes.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(lotes.Error);
        }

        ResolverFamilia.Aplicar(producto.Valor, familia.Valor, datos.Familia);
        producto.Valor.EstablecerFiscalidadAdicional(datos.CodigoIvaCompra, datos.SinRecargo);
        producto.Valor.EstablecerActividad(datos.ActividadNegocioId);
        producto.Valor.EstablecerFichaLogistica(datos.PesoNeto, datos.PesoBruto, datos.Alto, datos.Ancho, datos.Fondo, datos.PaisOrigen, datos.CodigoIntrastat, datos.FactorSuplementario, datos.Volumen);
        var marca = await _marcas.AplicarAsync(producto.Valor, datos, ct).ConfigureAwait(false);
        if (marca.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(marca.Error);
        }

        var mercancia = await _mercancias.AplicarAsync(producto.Valor, familia.Valor?.Efectivos.CodigoIntrastat, ct: ct).ConfigureAwait(false);
        if (mercancia.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(mercancia.Error);
        }

        var transporte = await _peligrosas.AplicarTransporteAsync(producto.Valor, datos, ct).ConfigureAwait(false);
        if (transporte.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(transporte.Error);
        }

        var codigosBarras = producto.Valor.EstablecerCodigosBarras(datos.CodigoBarras, datos.CodigosBarras, _reloj);
        if (codigosBarras.EsCorrecto)
        {
            codigosBarras = await CodigosBarrasDelGrupo.ComprobarAsync(_productos, producto.Valor, ct).ConfigureAwait(false);
        }

        if (codigosBarras.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(codigosBarras.Error);
        }

        await _unidades.GuardarNuevasAsync([producto.Valor], ct).ConfigureAwait(false);
        await _marcas.GuardarNuevasAsync([producto.Valor], ct).ConfigureAwait(false);
        await _mercancias.GuardarNuevosAsync([producto.Valor.CodigoIntrastat], ct).ConfigureAwait(false);
        _productos.Agregar(producto.Valor);
        _historico.Agregar(HistoricoPrecio.Registrar(grupoId, producto.Valor.Id, producto.Valor.PrecioUnitario, producto.Valor.PrecioCompra, _reloj.AhoraUtc));

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);

        // El stock inicial entra en el libro de existencias una vez guardado el artículo.
        var stock = 0m;
        if (producto.Valor.ControlarStock && datos.StockInicial > 0m)
        {
            var entrada = await _existencias.RegistrarAsync(empresaId, producto.Valor.Id, TipoMovimientoStock.Entrada, datos.StockInicial, "Stock inicial",
                string.IsNullOrWhiteSpace(datos.LoteInicial) ? null : new LoteMovimiento(datos.LoteInicial.Trim(), datos.CaducidadInicial), ct).ConfigureAwait(false);
            if (entrada.EsFallo)
            {
                return Resultado.Fallo<ProductoDto>(Error.Conflicto("producto.stock_inicial_no_entrado",
                    $"El artículo {producto.Valor.Referencia} se ha dado de alta, pero su stock inicial no ha entrado: {entrada.Error.Mensaje}"));
            }

            stock = entrada.Valor;
        }

        return Resultado.Ok(ProductoDto.Desde(producto.Valor, await _iva.ObtenerAsync(ct).ConfigureAwait(false), stock));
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
    private readonly IRepositorioHistoricoPrecios _historico;
    private readonly IConsultaFamilias _familias;
    private readonly IRepositorioProveedoresArticulo _proveedores;
    private readonly IRepositorioTarifas _tarifas;
    private readonly MaestroUnidades _unidades;
    private readonly MaestroMarcas _marcas;
    private readonly MaestroMercancias _mercancias;
    private readonly MaestroPeligrosas _peligrosas;
    private readonly ICatalogoIvaEmpresa _iva;
    private readonly IUnidadDeTrabajoCatalogo _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public ActualizarProducto(IRepositorioProductos productos, IRepositorioHistoricoPrecios historico, IConsultaFamilias familias, IRepositorioProveedoresArticulo proveedores,
        IRepositorioTarifas tarifas, MaestroUnidades unidades, MaestroMarcas marcas, MaestroMercancias mercancias, MaestroPeligrosas peligrosas, ICatalogoIvaEmpresa iva, IUnidadDeTrabajoCatalogo unidadDeTrabajo, IReloj reloj)
    {
        _proveedores = proveedores;
        _tarifas = tarifas;
        _iva = iva;
        _unidades = unidades;
        _marcas = marcas;
        _mercancias = mercancias;
        _peligrosas = peligrosas;
        _productos = productos;
        _historico = historico;
        _familias = familias;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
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

        var conUnidades = await _unidades.ResolverAsync(producto.GrupoId, ResolverFamilia.Completar(datos, producto), producto, ct).ConfigureAwait(false);
        if (conUnidades.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(conUnidades.Error);
        }

        var fiscal = await FiscalidadArticulo.ResolverAsync(_iva, null, conUnidades.Valor, producto, ct).ConfigureAwait(false);
        if (fiscal.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(fiscal.Error);
        }

        datos = fiscal.Valor;
        var precioVentaAnterior = producto.PrecioUnitario;
        var precioCompraAnterior = producto.PrecioCompra;
        var claseAnterior = producto.Clase;
        var tipoAnterior = producto.Tipo;
        var (familiaAnterior, marcaAnterior, fabricanteAnterior) = (producto.FamiliaId, producto.MarcaId, producto.FabricanteId);
        var exteriorAnterior = (producto.CodigoIntrastat, producto.FactorSuplementario, producto.PaisOrigen);
        var adrAnterior = producto.Adr;
        var unidadesAnteriores = producto.Unidades.ToDictionary(u => u.Unidad, u => u.Factor, StringComparer.OrdinalIgnoreCase);
        var tipo = datos.Tipo!.Value;

        var codigo = await CodigosArticulo.ResolverAsync(_productos, producto.GrupoId, datos.Referencia ?? producto.Referencia, producto.Id, ct: ct).ConfigureAwait(false);
        if (codigo.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(codigo.Error);
        }

        var r = producto.Actualizar(codigo.Valor, datos.Nombre, tipo, datos.PrecioUnitario, datos.PrecioCompra, datos.CodigoIva, datos.Unidad, _reloj, datos.ProveedorHabitualId, datos.ControlarStock!.Value, datos.UnidadCompra, datos.FactorCompra, datos.UnidadVenta, datos.FactorVenta, datos.Seguimiento!.Value, datos.Unidades);
        if (r.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(r.Error);
        }

        var lotes = producto.EstablecerReglasLote(datos.ReglasLote, _reloj);
        if (lotes.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(lotes.Error);
        }

        ResolverFamilia.Aplicar(producto, familia.Valor, datos.Familia);

        // La clase manda sobre la naturaleza fiscal; si solo cambia el tipo (clientes antiguos), la clase lo sigue.
        var clase = datos.Clase is { } c && c != claseAnterior ? c
            : tipo != tipoAnterior && Producto.TipoPorClase(claseAnterior) != tipo ? Producto.ClasePorTipo(tipo)
            : claseAnterior;
        var identificacion = IdentificacionArticulo.Aplicar(producto, datos with { Clase = clase }, _reloj, nuevo: false);
        if (identificacion.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(identificacion.Error);
        }

        producto.EstablecerFiscalidadAdicional(datos.CodigoIvaCompra, datos.SinRecargo);
        producto.EstablecerActividad(datos.ActividadNegocioId);
        producto.EstablecerFichaLogistica(datos.PesoNeto, datos.PesoBruto, datos.Alto, datos.Ancho, datos.Fondo, datos.PaisOrigen, datos.CodigoIntrastat, datos.FactorSuplementario, datos.Volumen);
        var marca = await _marcas.AplicarAsync(producto, datos, ct).ConfigureAwait(false);
        if (marca.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(marca.Error);
        }

        var mercancia = await _mercancias.AplicarAsync(producto, null, exteriorAnterior.CodigoIntrastat, exteriorAnterior.FactorSuplementario, ct).ConfigureAwait(false);
        if (mercancia.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(mercancia.Error);
        }

        var transporte = await _peligrosas.AplicarTransporteAsync(producto, datos, ct).ConfigureAwait(false);
        if (transporte.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(transporte.Error);
        }

        var codigosBarras = producto.EstablecerCodigosBarras(datos.CodigoBarras, datos.CodigosBarras, _reloj);
        if (codigosBarras.EsCorrecto)
        {
            codigosBarras = await CodigosBarrasDelGrupo.ComprobarAsync(_productos, producto, ct).ConfigureAwait(false);
        }

        if (codigosBarras.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(codigosBarras.Error);
        }

        // Solo dejamos rastro en el histórico si algún precio cambió.
        if (producto.PrecioUnitario != precioVentaAnterior || producto.PrecioCompra != precioCompraAnterior)
        {
            _historico.Agregar(HistoricoPrecio.Registrar(producto.GrupoId, producto.Id, producto.PrecioUnitario, producto.PrecioCompra, _reloj.AhoraUtc));
        }

        // Las variantes van con su plantilla: las que tenían su misma familia, marca, fabricante, datos de comercio exterior o de mercancía
        // peligrosa cambian con ella.
        if (producto.EsPlantilla && ((producto.FamiliaId, producto.MarcaId, producto.FabricanteId) != (familiaAnterior, marcaAnterior, fabricanteAnterior)
            || (producto.CodigoIntrastat, producto.FactorSuplementario, producto.PaisOrigen) != exteriorAnterior || producto.Adr != adrAnterior))
        {
            foreach (var variante in await _productos.VariantesDeAsync(producto.Id, ct).ConfigureAwait(false))
            {
                if (variante.FamiliaId == familiaAnterior)
                {
                    ResolverFamilia.Aplicar(variante, familia.Valor, null);
                }

                if (variante.MarcaId == marcaAnterior)
                {
                    variante.EstablecerMarca(producto.MarcaId, producto.Marca);
                }

                if (variante.FabricanteId == fabricanteAnterior)
                {
                    variante.EstablecerFabricante(producto.FabricanteId, producto.Fabricante);
                }

                if ((variante.CodigoIntrastat, variante.FactorSuplementario, variante.PaisOrigen) == exteriorAnterior)
                {
                    variante.TomarComercioExterior(producto);
                }

                if (variante.Adr == adrAnterior)
                {
                    _ = variante.EstablecerAdr(producto.Adr);
                }
            }
        }

        // Lo que se le compraba a un proveedor o se vendía en una tarifa en una unidad que el artículo ya no usa pasa a la base.
        decimal? FactorAnterior(string unidad) => unidadesAnteriores.TryGetValue(unidad, out var factor) ? factor : null;
        foreach (var condiciones in await _proveedores.DeArticulosAsync([producto.Id], ct).ConfigureAwait(false))
        {
            condiciones.AdaptarUnidades(producto, FactorAnterior, _reloj);
        }

        foreach (var linea in await _tarifas.LineasDeArticulosAsync([producto.Id], ct).ConfigureAwait(false))
        {
            linea.AdaptarUnidad(producto, FactorAnterior, _reloj);
        }

        await _unidades.GuardarNuevasAsync([producto], ct).ConfigureAwait(false);
        await _marcas.GuardarNuevasAsync([producto], ct).ConfigureAwait(false);
        await _mercancias.GuardarNuevosAsync([producto.CodigoIntrastat], ct).ConfigureAwait(false);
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

    public BuscarProductos(IConsultaProductos consulta) => _consulta = consulta;

    public Task<Nucleo.Consultas.PaginaResultado<ProductoDto>> EjecutarAsync(Guid empresaId, FiltroProductos filtro, Nucleo.Consultas.Paginacion paginacion, CancellationToken ct = default) =>
        _consulta.BuscarAsync(empresaId, filtro, paginacion, ct);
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

/// <summary>Una línea de la lista de materiales al definirla.</summary>
public sealed record ComponenteComando(Guid ComponenteId, decimal Cantidad);

/// <summary>Datos para definir la lista de materiales de un artículo compuesto.</summary>
public sealed record DatosComposicion(IReadOnlyList<ComponenteComando> Componentes);

/// <summary>Caso de uso: definir (o quitar) la lista de materiales de un artículo.</summary>
public sealed class DefinirComposicion
{
    private readonly IRepositorioProductos _productos;
    private readonly IConsultaProductos _consulta;
    private readonly IUnidadDeTrabajoCatalogo _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public DefinirComposicion(IRepositorioProductos productos, IConsultaProductos consulta, IUnidadDeTrabajoCatalogo unidadDeTrabajo, IReloj reloj)
    {
        _productos = productos; _consulta = consulta; _unidadDeTrabajo = unidadDeTrabajo; _reloj = reloj;
    }

    public async Task<Resultado<ComposicionDto>> EjecutarAsync(Guid productoId, DatosComposicion datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var producto = await _productos.ObtenerPorIdAsync(productoId, ct).ConfigureAwait(false);
        if (producto is null)
        {
            return Resultado.Fallo<ComposicionDto>(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        var componentes = datos.Componentes ?? Array.Empty<ComponenteComando>();
        if (componentes.Count == 0)
        {
            producto.QuitarComposicion(_reloj);
            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
            return await ComponerDtoAsync(producto, ct).ConfigureAwait(false);
        }

        // Los componentes deben existir en el catálogo de la empresa.
        foreach (var c in componentes)
        {
            var existe = await _consulta.ObtenerAsync(c.ComponenteId, ct).ConfigureAwait(false);
            if (existe is null)
            {
                return Resultado.Fallo<ComposicionDto>(Error.Validacion("composicion.componente_desconocido", "Algún componente no existe en el catálogo."));
            }
        }

        if (await FormaCicloAsync(productoId, componentes, ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<ComposicionDto>(Error.Validacion("composicion.circular",
                "Algún componente lleva ya este artículo en su composición: un artículo no puede formar parte de sí mismo."));
        }

        var r = producto.DefinirComposicion(componentes.Select(c => (c.ComponenteId, c.Cantidad)).ToList(), _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<ComposicionDto>(r.Error);
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await ComponerDtoAsync(producto, ct).ConfigureAwait(false);
    }

    /// <summary>¿Alguno de los componentes (o de los suyos, a cualquier nivel) lleva el propio artículo?</summary>
    private async Task<bool> FormaCicloAsync(Guid productoId, IReadOnlyList<ComponenteComando> componentes, CancellationToken ct)
    {
        var vistos = new HashSet<Guid>();
        var pendientes = new Queue<Guid>(componentes.Select(c => c.ComponenteId).Where(id => id != productoId));
        while (pendientes.TryDequeue(out var id))
        {
            if (!vistos.Add(id))
            {
                continue;
            }

            var componente = await _productos.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
            foreach (var hijo in componente?.Componentes ?? [])
            {
                if (hijo.ComponenteId == productoId)
                {
                    return true;
                }

                pendientes.Enqueue(hijo.ComponenteId);
            }
        }

        return false;
    }

    private async Task<Resultado<ComposicionDto>> ComponerDtoAsync(Producto producto, CancellationToken ct)
    {
        var lineas = new List<ComponenteDto>();
        decimal total = 0m;
        foreach (var c in producto.Componentes)
        {
            var comp = await _consulta.ObtenerAsync(c.ComponenteId, ct).ConfigureAwait(false);
            var coste = comp?.PrecioCompra ?? 0m;
            var costeLinea = Redondeo.Dos(coste * c.Cantidad);
            total += costeLinea;
            lineas.Add(new ComponenteDto(c.ComponenteId, comp?.Nombre ?? "(desconocido)", c.Cantidad, comp?.Unidad ?? "ud", coste, costeLinea));
        }

        return Resultado.Ok(new ComposicionDto(producto.Id, producto.EsCompuesto, Redondeo.Dos(total), lineas));
    }
}

/// <summary>Caso de uso: obtener la lista de materiales (escandallo) de un artículo.</summary>
public sealed class ObtenerComposicion
{
    private readonly IRepositorioProductos _productos;
    private readonly IConsultaProductos _consulta;

    public ObtenerComposicion(IRepositorioProductos productos, IConsultaProductos consulta)
    {
        _productos = productos; _consulta = consulta;
    }

    public async Task<Resultado<ComposicionDto>> EjecutarAsync(Guid productoId, CancellationToken ct = default)
    {
        var producto = await _productos.ObtenerPorIdAsync(productoId, ct).ConfigureAwait(false);
        if (producto is null)
        {
            return Resultado.Fallo<ComposicionDto>(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        var lineas = new List<ComponenteDto>();
        decimal total = 0m;
        foreach (var c in producto.Componentes)
        {
            var comp = await _consulta.ObtenerAsync(c.ComponenteId, ct).ConfigureAwait(false);
            var coste = comp?.PrecioCompra ?? 0m;
            var costeLinea = Redondeo.Dos(coste * c.Cantidad);
            total += costeLinea;
            lineas.Add(new ComponenteDto(c.ComponenteId, comp?.Nombre ?? "(desconocido)", c.Cantidad, comp?.Unidad ?? "ud", coste, costeLinea));
        }

        return Resultado.Ok(new ComposicionDto(producto.Id, producto.EsCompuesto, Redondeo.Dos(total), lineas));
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
