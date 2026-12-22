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
    bool HeredarDeFamilia = true)
{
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
            p.Unidades?.Select(u => new DatosUnidadArticulo(u.Unidad, u.Cantidad, u.EnUnidad, u.Tara)).ToList(),
            p.CodigosBarras?.Select(c => new DatosCodigoBarras(c.Codigo, c.Unidad, c.Principal, c.Tipo)).ToList(),
            p.CodigoIvaCompra, p.SinRecargo);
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
    private readonly ICatalogoIvaEmpresa _iva;
    private readonly IUnidadDeTrabajoCatalogo _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public CrearProducto(IRepositorioProductos productos, IRepositorioHistoricoPrecios historico, ILibroExistencias existencias, IConsultaFamilias familias, MaestroUnidades unidades, ICatalogoIvaEmpresa iva, IUnidadDeTrabajoCatalogo unidadDeTrabajo, IReloj reloj)
    {
        _iva = iva;
        _unidades = unidades;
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

        ResolverFamilia.Aplicar(producto.Valor, familia.Valor, datos.Familia);
        producto.Valor.EstablecerFiscalidadAdicional(datos.CodigoIvaCompra, datos.SinRecargo);
        producto.Valor.EstablecerActividad(datos.ActividadNegocioId);
        producto.Valor.EstablecerFichaLogistica(datos.PesoNeto, datos.PesoBruto, datos.Alto, datos.Ancho, datos.Fondo, datos.PaisOrigen, datos.CodigoIntrastat, datos.Marca, datos.Fabricante);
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
        _productos.Agregar(producto.Valor);
        _historico.Agregar(HistoricoPrecio.Registrar(grupoId, producto.Valor.Id, producto.Valor.PrecioUnitario, producto.Valor.PrecioCompra, _reloj.AhoraUtc));

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);

        // El stock inicial entra en el libro de existencias una vez guardado el artículo.
        var stock = 0m;
        if (producto.Valor.ControlarStock && datos.StockInicial > 0m)
        {
            var entrada = await _existencias.RegistrarAsync(empresaId, producto.Valor.Id, TipoMovimientoStock.Entrada, datos.StockInicial, "Stock inicial", ct).ConfigureAwait(false);
            if (entrada.EsCorrecto)
            {
                stock = entrada.Valor;
            }
        }

        return Resultado.Ok(ProductoDto.Desde(producto.Valor, await _iva.ObtenerAsync(ct).ConfigureAwait(false), stock));
    }
}

/// <summary>Caso de uso: actualizar un producto.</summary>
public sealed class ActualizarProducto
{
    private readonly IRepositorioProductos _productos;
    private readonly IRepositorioHistoricoPrecios _historico;
    private readonly IConsultaFamilias _familias;
    private readonly MaestroUnidades _unidades;
    private readonly ICatalogoIvaEmpresa _iva;
    private readonly IUnidadDeTrabajoCatalogo _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public ActualizarProducto(IRepositorioProductos productos, IRepositorioHistoricoPrecios historico, IConsultaFamilias familias, MaestroUnidades unidades, ICatalogoIvaEmpresa iva, IUnidadDeTrabajoCatalogo unidadDeTrabajo, IReloj reloj)
    {
        _iva = iva;
        _unidades = unidades;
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
        var familiaAnterior = producto.FamiliaId;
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
        producto.EstablecerFichaLogistica(datos.PesoNeto, datos.PesoBruto, datos.Alto, datos.Ancho, datos.Fondo, datos.PaisOrigen, datos.CodigoIntrastat, datos.Marca, datos.Fabricante);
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

        // Las variantes van con su plantilla: las que estaban en su misma familia pasan con ella a la nueva.
        if (producto.EsPlantilla && producto.FamiliaId != familiaAnterior)
        {
            foreach (var variante in await _productos.VariantesDeAsync(producto.Id, ct).ConfigureAwait(false))
            {
                if (variante.FamiliaId == familiaAnterior)
                {
                    ResolverFamilia.Aplicar(variante, familia.Valor, null);
                }
            }
        }

        await _unidades.GuardarNuevasAsync([producto], ct).ConfigureAwait(false);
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

/// <summary>Un eje de la variante (p. ej. Talla=M).</summary>
public sealed record AtributoComando(string Nombre, string Valor);

/// <summary>Datos para crear una variante de un artículo plantilla.</summary>
public sealed record DatosVariante(IReadOnlyList<AtributoComando> Atributos, string? Referencia = null, decimal? PrecioUnitario = null, decimal? PrecioCompra = null);

/// <summary>Caso de uso: crear una variante (talla/color/…) de un artículo, que pasa a ser plantilla.</summary>
public sealed class CrearVariante
{
    private readonly IRepositorioProductos _productos;
    private readonly IRepositorioHistoricoPrecios _historico;
    private readonly ICatalogoIvaEmpresa _iva;
    private readonly IUnidadDeTrabajoCatalogo _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public CrearVariante(IRepositorioProductos productos, IRepositorioHistoricoPrecios historico, ICatalogoIvaEmpresa iva, IUnidadDeTrabajoCatalogo unidadDeTrabajo, IReloj reloj)
    {
        _iva = iva; _productos = productos; _historico = historico; _unidadDeTrabajo = unidadDeTrabajo; _reloj = reloj;
    }

    public async Task<Resultado<ProductoDto>> EjecutarAsync(Guid padreId, DatosVariante datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var padre = await _productos.ObtenerPorIdAsync(padreId, ct).ConfigureAwait(false);
        if (padre is null)
        {
            return Resultado.Fallo<ProductoDto>(Error.NoEncontrado("producto.no_encontrado", "El artículo no existe."));
        }

        if (padre.EsVariante)
        {
            return Resultado.Fallo<ProductoDto>(Error.Validacion("variante.padre_es_variante", "No se pueden crear variantes de otra variante."));
        }

        var atributos = (datos.Atributos ?? Array.Empty<AtributoComando>())
            .Where(a => !string.IsNullOrWhiteSpace(a.Nombre) && !string.IsNullOrWhiteSpace(a.Valor)).ToList();
        if (atributos.Count == 0)
        {
            return Resultado.Fallo<ProductoDto>(Error.Validacion("variante.sin_atributos", "Indica al menos un atributo (p. ej. Talla o Color)."));
        }

        var sufijo = string.Join(" / ", atributos.Select(a => a.Valor.Trim()));
        var nombre = $"{padre.Nombre} {sufijo}";
        var precio = datos.PrecioUnitario ?? padre.PrecioUnitario;
        var precioCompra = datos.PrecioCompra ?? padre.PrecioCompra;

        // Sin código, el del padre con un sufijo correlativo («CAM-01» → «CAM-01-0001»).
        var codigo = await CodigosArticulo.ResolverAsync(_productos, padre.GrupoId, datos.Referencia, null, prefijo: $"{padre.Referencia}-", ct: ct).ConfigureAwait(false);
        if (codigo.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(codigo.Error);
        }

        var variante = Producto.Crear(padre.GrupoId, codigo.Valor, nombre, padre.Tipo, precio, precioCompra, padre.CodigoIva, padre.Unidad, _reloj,
            padre.ProveedorHabitualId, padre.ControlarStock, padre.UnidadCompra, padre.FactorCompra, padre.UnidadVenta, padre.FactorVenta, padre.Seguimiento,
            padre.Unidades.Select(u => new DatosUnidadArticulo(u.Unidad, u.Cantidad, u.EnUnidad, u.Tara)).ToList());
        if (variante.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(variante.Error);
        }

        // Hereda la clase, los usos, el IVA, las unidades, la familia, la actividad y la logística del padre; los códigos de
        // barras son de cada variante.
        variante.Valor.EstablecerFamiliaId(padre.FamiliaId, padre.Familia);
        if (padre.FamiliaId is null)
        {
            variante.Valor.EstablecerFamilia(padre.Familia);
        }

        variante.Valor.EstablecerActividad(padre.ActividadNegocioId);
        variante.Valor.EstablecerFichaLogistica(padre.PesoNeto, padre.PesoBruto, padre.Alto, padre.Ancho, padre.Fondo, padre.PaisOrigen, padre.CodigoIntrastat, padre.Marca, padre.Fabricante);
        variante.Valor.EstablecerFiscalidadAdicional(padre.CodigoIvaCompra, padre.SinRecargo);
        var identificacion = variante.Valor.EstablecerClase(padre.Clase, _reloj);
        if (identificacion.EsCorrecto)
        {
            identificacion = variante.Valor.EstablecerIdentificacion(null, null, null, null, padre.SeVende, padre.SeCompra, _reloj);
        }

        if (identificacion.EsFallo)
        {
            return Resultado.Fallo<ProductoDto>(identificacion.Error);
        }

        variante.Valor.AsignarComoVariante(padre.Id, atributos.Select(a => (a.Nombre, a.Valor)).ToList());
        padre.MarcarPlantilla(true, _reloj);

        _productos.Agregar(variante.Valor);
        _historico.Agregar(HistoricoPrecio.Registrar(padre.GrupoId, variante.Valor.Id, precio, precioCompra, _reloj.AhoraUtc));
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ProductoDto.Desde(variante.Valor, await _iva.ObtenerAsync(ct).ConfigureAwait(false)));
    }
}

/// <summary>Caso de uso: listar las variantes de un artículo plantilla.</summary>
public sealed class ListarVariantes
{
    private readonly IConsultaProductos _consulta;

    public ListarVariantes(IConsultaProductos consulta) => _consulta = consulta;

    public Task<IReadOnlyList<ProductoDto>> EjecutarAsync(Guid padreId, CancellationToken ct = default) =>
        _consulta.ListarVariantesAsync(padreId, ct);
}

/// <summary>Datos de un movimiento de stock manual.</summary>
public sealed record DatosMovimientoStock(TipoMovimientoStock Tipo, decimal Cantidad, string? Motivo = null);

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

        var total = await _existencias.RegistrarAsync(empresaId, productoId, datos.Tipo, datos.Cantidad, datos.Motivo, ct).ConfigureAwait(false);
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

    public Task<IReadOnlyList<MovimientoStockDto>> EjecutarAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) =>
        _existencias.MovimientosAsync(empresaId, productoId, ct);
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

/// <summary>Línea de proveedor de un artículo (multiproveedor) en un comando de aplicación.</summary>
public sealed record ProveedorArticuloComando(Guid ProveedorId, decimal PrecioCompra, int PlazoEntregaDias, string? ReferenciaProveedor, bool Preferente, decimal CantidadMinima);

/// <summary>Caso de uso: fija los proveedores de un artículo y sus condiciones de compra (multiproveedor).</summary>
public sealed class EstablecerProveedoresArticulo
{
    private readonly IRepositorioProductos _productos;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public EstablecerProveedoresArticulo(IRepositorioProductos productos, IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _productos = productos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado> EjecutarAsync(Guid productoId, IReadOnlyList<ProveedorArticuloComando> proveedores, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(proveedores);
        var producto = await _productos.ObtenerPorIdAsync(productoId, ct).ConfigureAwait(false);
        if (producto is null)
        {
            return Resultado.Fallo(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        var r = producto.EstablecerProveedores(
            proveedores.Select(p => (p.ProveedorId, p.PrecioCompra, p.PlazoEntregaDias, p.ReferenciaProveedor, p.Preferente, p.CantidadMinima)).ToList(),
            _reloj);
        if (r.EsFallo)
        {
            return r;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
