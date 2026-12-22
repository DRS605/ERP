using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Una línea de la lista de materiales al definirla, en su orden.</summary>
/// <param name="Cantidad">Por unidad del compuesto, en la unidad base del componente.</param>
/// <param name="Merma">Lo que se gasta de más al fabricar, en % de la cantidad. En un kit, 0.</param>
/// <param name="AjustePrecio">Lo que sube o baja su precio dentro del compuesto, en %.</param>
public sealed record ComponenteComando(Guid ComponenteId, decimal Cantidad, decimal Merma = 0m, decimal AjustePrecio = 0m);

/// <summary>Datos para definir la lista de materiales de un artículo compuesto. Lo que se deja a null se queda como estaba.</summary>
/// <param name="Componentes">La lista completa. Vacía, el artículo deja de ser compuesto.</param>
public sealed record DatosComposicion(IReadOnlyList<ComponenteComando> Componentes, TipoComposicion? Tipo = null, bool? PrecioSegunComponentes = null, decimal? AjustePrecio = null,
    bool? CosteSegunComponentes = null, bool? DesglosarEnDocumentos = null);

/// <summary>Componente de la lista de materiales, con sus datos y lo que aporta a una unidad del compuesto.</summary>
/// <param name="CosteUnitario">Precio de compra de la ficha del componente, por unidad base.</param>
/// <param name="CosteLinea">Lo que cuesta la cantidad con su merma.</param>
/// <param name="PrecioUnitario">Precio de venta de la ficha del componente, por unidad base.</param>
/// <param name="PrecioLinea">Lo que vale la cantidad, con el ajuste del componente.</param>
/// <param name="Composicion">Si el componente es a su vez un compuesto, de qué tipo.</param>
/// <param name="Stock">Lo que hay de él en la empresa; de un kit, los que se pueden montar. Null = no lleva existencias.</param>
/// <param name="Componentes">Sus componentes, si es un compuesto.</param>
public sealed record ComponenteDto(Guid ComponenteId, string Nombre, decimal Cantidad, string Unidad, decimal CosteUnitario, decimal CosteLinea, string? Referencia = null, int Orden = 0,
    decimal Merma = 0m, decimal AjustePrecio = 0m, decimal PrecioUnitario = 0m, decimal PrecioLinea = 0m, bool Activo = true, TipoComposicion? Composicion = null, decimal? Stock = null,
    IReadOnlyList<ComponenteDto>? Componentes = null);

/// <summary>Lo que hace falta de un material para una unidad del compuesto, bajando hasta lo que no se compone de nada.</summary>
/// <param name="Stock">Lo que hay en la empresa. Null = no lleva existencias.</param>
public sealed record MaterialDto(Guid ProductoId, string? Referencia, string Nombre, string Unidad, decimal Cantidad, decimal? Stock);

/// <summary>Un compuesto que tiene la misma lista de materiales.</summary>
public sealed record CompuestoIgualDto(Guid Id, string? Referencia, string Nombre);

/// <summary>Lista de materiales de un artículo compuesto, con lo que cuesta y vale (escandallo).</summary>
/// <param name="CosteTotal">Lo que cuestan sus componentes, con su merma.</param>
/// <param name="PrecioComponentes">Lo que valen, con el ajuste de cada uno y sin el del compuesto.</param>
/// <param name="PrecioCalculado">Con el ajuste del compuesto: su precio de venta si es según sus componentes.</param>
/// <param name="PesoNeto">Lo que pesan sus componentes en kg, sin merma. Null si ninguno tiene peso.</param>
/// <param name="PesoIncompleto">A algún componente le falta el peso en su ficha.</param>
/// <param name="Niveles">Cuántos niveles tiene: 1 si ningún componente es un compuesto.</param>
/// <param name="Disponible">Cuántas unidades enteras salen con lo que hay de sus componentes. Null = ninguno lleva existencias.</param>
/// <param name="Iguales">Otros compuestos con los mismos componentes y cantidades.</param>
public sealed record ComposicionDto(Guid ProductoId, bool EsCompuesto, decimal CosteTotal, IReadOnlyList<ComponenteDto> Componentes, TipoComposicion? Tipo = null,
    bool PrecioSegunComponentes = false, decimal AjustePrecio = 0m, bool CosteSegunComponentes = false, bool DesglosarEnDocumentos = false, decimal PrecioComponentes = 0m, decimal PrecioCalculado = 0m,
    decimal? PesoNeto = null, decimal? PesoBruto = null, bool PesoIncompleto = false, int Niveles = 0, decimal? Disponible = null, IReadOnlyList<MaterialDto>? Materiales = null,
    IReadOnlyList<CompuestoIgualDto>? Iguales = null);

/// <summary>Un compuesto que lleva un artículo.</summary>
/// <param name="Nivel">1 si lo lleva directamente; 2 o más, dentro de otro compuesto.</param>
/// <param name="Cantidad">Lo que gasta de él una unidad del compuesto, con las mermas.</param>
public sealed record UsoComponenteDto(Guid ProductoId, string? Referencia, string Nombre, bool Activo, TipoComposicion Tipo, int Nivel, decimal Cantidad);

/// <summary>Lo que sale del almacén por cada unidad de un kit.</summary>
/// <param name="Cantidad">Por unidad del kit, en la unidad base del componente.</param>
public sealed record ComponenteVendido(Guid ProductoId, string? Referencia, string Nombre, decimal Cantidad, string Unidad);

/// <summary>Un kit tal como se vende: lo que lleva y si se imprime en los documentos.</summary>
public sealed record KitVendido(bool Desglosar, IReadOnlyList<ComponenteVendido> Componentes);

/// <summary>
/// Las listas de materiales de unos artículos con todo lo que cuelga de ellas: un compuesto puede llevar otros compuestos.
/// </summary>
public sealed class ArbolComposiciones
{
    /// <summary>Cuántos niveles puede tener una composición.</summary>
    public const int MaximoNiveles = 10;

    private readonly IReadOnlyDictionary<Guid, Producto> _articulos;

    private ArbolComposiciones(IReadOnlyDictionary<Guid, Producto> articulos) => _articulos = articulos;

    /// <summary>Lee los artículos y, por niveles, los componentes de los que son compuestos.</summary>
    /// <param name="soloKits">Baja solo por los kits: lo que sale del almacén al vender.</param>
    public static async Task<ArbolComposiciones> AbrirAsync(IRepositorioProductos productos, IReadOnlyCollection<Guid> ids, bool soloKits, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productos);
        ArgumentNullException.ThrowIfNull(ids);
        var articulos = new Dictionary<Guid, Producto>();
        var pendientes = ids.Distinct().ToList();
        while (pendientes.Count > 0)
        {
            var leidos = await productos.PorVariosIdsAsync(pendientes, ct).ConfigureAwait(false);
            foreach (var p in leidos)
            {
                articulos[p.Id] = p;
            }

            pendientes = leidos.Where(p => p.EsKit || (p.EsCompuesto && !soloKits)).SelectMany(p => p.Componentes).Select(c => c.ComponenteId).Distinct()
                .Where(id => !articulos.ContainsKey(id)).ToList();
        }

        return new ArbolComposiciones(articulos);
    }

    /// <summary>El artículo, si se ha leído.</summary>
    public Producto? this[Guid id] => _articulos.GetValueOrDefault(id);

    /// <summary>Los identificadores de todo lo leído.</summary>
    public IReadOnlyCollection<Guid> Ids => _articulos.Keys.ToList();

    /// <summary>¿Alguno de esos artículos es, o lleva a cualquier nivel, este otro?</summary>
    public bool Lleva(IEnumerable<Guid> articulos, Guid buscado)
    {
        ArgumentNullException.ThrowIfNull(articulos);
        var vistos = new HashSet<Guid>();
        var pendientes = new Queue<Guid>(articulos);
        while (pendientes.TryDequeue(out var id))
        {
            if (id == buscado)
            {
                return true;
            }

            if (vistos.Add(id))
            {
                foreach (var c in this[id]?.Componentes ?? [])
                {
                    pendientes.Enqueue(c.ComponenteId);
                }
            }
        }

        return false;
    }

    /// <summary>Cuántos niveles cuelgan de una lista de componentes: 1 si ninguno es un compuesto.</summary>
    public int Niveles(IEnumerable<Guid> componentes) => Niveles(componentes, 0);

    private int Niveles(IEnumerable<Guid> componentes, int nivel)
    {
        var maximo = 0;
        foreach (var id in componentes)
        {
            var suyos = nivel <= MaximoNiveles && this[id] is { EsCompuesto: true } p ? Niveles(p.Componentes.Select(c => c.ComponenteId), nivel + 1) : 0;
            maximo = Math.Max(maximo, 1 + suyos);
        }

        return maximo;
    }

    /// <summary>
    /// Lo que hace falta de cada artículo para una unidad de un compuesto. Bajando solo por los kits, lo que sale del almacén al
    /// venderlo: un compuesto que se fabrica tiene sus propias existencias. Si no, hasta los materiales que no se componen de nada, con
    /// sus mermas. En el orden de la composición.
    /// </summary>
    public IReadOnlyList<(Guid ProductoId, decimal Cantidad)> Desglosar(Producto compuesto, bool soloKits)
    {
        ArgumentNullException.ThrowIfNull(compuesto);
        var orden = new List<Guid>();
        var cantidades = new Dictionary<Guid, decimal>();
        Bajar(compuesto, 1m, 0);
        return orden.ConvertAll(id => (id, ComponenteArticulo.RedondearCantidad(cantidades[id])));

        void Bajar(Producto p, decimal unidades, int nivel)
        {
            foreach (var c in p.Componentes)
            {
                var cantidad = unidades * (soloKits ? c.Cantidad : c.CantidadConMerma);
                if (nivel < MaximoNiveles && this[c.ComponenteId] is { } hijo && (hijo.EsKit || (hijo.EsCompuesto && !soloKits)))
                {
                    Bajar(hijo, cantidad, nivel + 1);
                }
                else if (cantidades.TryGetValue(c.ComponenteId, out var ya))
                {
                    cantidades[c.ComponenteId] = ya + cantidad;
                }
                else
                {
                    orden.Add(c.ComponenteId);
                    cantidades[c.ComponenteId] = cantidad;
                }
            }
        }
    }

    /// <summary>Un kit tal como se vende, para guardarlo en la línea del documento. Null si no lo es.</summary>
    public KitVendido? Kit(Guid id) => this[id] is { EsKit: true } kit
        ? new KitVendido(kit.DesglosarEnDocumentos, Desglosar(kit, soloKits: true).Where(c => this[c.ProductoId] is not null)
            .Select(c => (Componente: this[c.ProductoId]!, c.Cantidad))
            .Select(c => new ComponenteVendido(c.Componente.Id, c.Componente.Referencia, c.Componente.Nombre, c.Cantidad, c.Componente.Unidad)).ToList())
        : null;

    /// <summary>
    /// Cuántas unidades enteras de un kit se pueden servir, o de un compuesto se pueden fabricar, con lo que hay de sus componentes. Null si
    /// ninguno lleva existencias.
    /// </summary>
    public decimal? Disponible(Producto compuesto, IReadOnlyDictionary<Guid, decimal> stocks)
    {
        ArgumentNullException.ThrowIfNull(compuesto);
        ArgumentNullException.ThrowIfNull(stocks);
        var componentes = compuesto.EsKit ? Desglosar(compuesto, soloKits: true)
            : compuesto.Componentes.Select(c => (ProductoId: c.ComponenteId, Cantidad: c.CantidadConMerma)).ToList();
        decimal? disponible = null;
        foreach (var (id, cantidad) in componentes)
        {
            if (this[id] is { ControlarStock: true } && cantidad > 0m)
            {
                var caben = Math.Floor(Math.Max(stocks.GetValueOrDefault(id), 0m) / cantidad);
                disponible = Math.Min(disponible ?? caben, caben);
            }
        }

        return disponible;
    }
}

/// <summary>Lee la composición de un artículo con lo que cuesta, vale, pesa y se puede servir.</summary>
public sealed class ObtenerComposicion
{
    private readonly IRepositorioProductos _productos;
    private readonly ILibroExistencias _existencias;
    private readonly IContextoEmpresa _empresa;

    public ObtenerComposicion(IRepositorioProductos productos, ILibroExistencias existencias, IContextoEmpresa empresa)
    {
        _productos = productos;
        _existencias = existencias;
        _empresa = empresa;
    }

    public async Task<Resultado<ComposicionDto>> EjecutarAsync(Guid productoId, CancellationToken ct = default)
    {
        var arbol = await ArbolComposiciones.AbrirAsync(_productos, [productoId], soloKits: false, ct).ConfigureAwait(false);
        if (arbol[productoId] is not { } producto)
        {
            return Resultado.Fallo<ComposicionDto>(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        if (!producto.EsCompuesto)
        {
            return Resultado.Ok(new ComposicionDto(producto.Id, false, 0m, []));
        }

        var stocks = _empresa.EmpresaId is { } empresaId ? await _existencias.TotalesAsync(empresaId, arbol.Ids, ct).ConfigureAwait(false) : new Dictionary<Guid, decimal>();
        var valores = arbol.Ids.Select(id => arbol[id]!).ToDictionary(p => p.Id, p => new ValorComponente(p.PrecioUnitario, p.PrecioCompra));
        var precio = producto.PrecioDeComponentes(valores);
        var (neto, bruto, incompleto) = Peso(arbol, producto, 0);
        return Resultado.Ok(new ComposicionDto(producto.Id, true, Redondeo.Precio(producto.CosteDeComponentes(valores)), Componentes(arbol, producto, stocks, 0), producto.Composicion,
            producto.PrecioSegunComponentes, producto.AjustePrecioComponentes, producto.CosteSegunComponentes, producto.DesglosarEnDocumentos,
            Redondeo.Precio(precio), Redondeo.Precio(precio * (1m + (producto.AjustePrecioComponentes / 100m))), neto, bruto, incompleto,
            arbol.Niveles(producto.Componentes.Select(c => c.ComponenteId)), arbol.Disponible(producto, stocks),
            arbol.Desglosar(producto, soloKits: false).Where(m => arbol[m.ProductoId] is not null).Select(m => (Material: arbol[m.ProductoId]!, m.Cantidad))
                .Select(m => new MaterialDto(m.Material.Id, m.Material.Referencia, m.Material.Nombre, m.Material.Unidad, m.Cantidad, Stock(arbol, m.Material, stocks))).ToList(),
            (await IgualesAsync(_productos, producto.Componentes.Select(c => (c.ComponenteId, c.Cantidad)).ToList(), ct).ConfigureAwait(false)).Where(p => p.Id != producto.Id).ToList()));
    }

    /// <summary>Los compuestos que ya hay con esos componentes y cantidades, y ninguno más.</summary>
    public async Task<IReadOnlyList<CompuestoIgualDto>> IgualesAsync(IReadOnlyList<ComponenteComando> componentes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(componentes);
        return await IgualesAsync(_productos, componentes.Select(c => (c.ComponenteId, c.Cantidad)).ToList(), ct).ConfigureAwait(false);
    }

    private static async Task<IReadOnlyList<CompuestoIgualDto>> IgualesAsync(IRepositorioProductos productos, IReadOnlyList<(Guid ComponenteId, decimal Cantidad)> componentes, CancellationToken ct)
    {
        if (componentes.Count == 0)
        {
            return [];
        }

        var buscada = componentes.Select(c => (c.ComponenteId, Cantidad: ComponenteArticulo.RedondearCantidad(c.Cantidad))).ToHashSet();
        return (await productos.CompuestosSoloDeAsync(componentes.Select(c => c.ComponenteId).Distinct().ToList(), ct).ConfigureAwait(false))
            .Where(p => buscada.SetEquals(p.Componentes.Select(c => (c.ComponenteId, c.Cantidad))))
            .OrderBy(p => p.Nombre, StringComparer.CurrentCulture).Select(p => new CompuestoIgualDto(p.Id, p.Referencia, p.Nombre)).ToList();
    }

    private static List<ComponenteDto> Componentes(ArbolComposiciones arbol, Producto compuesto, IReadOnlyDictionary<Guid, decimal> stocks, int nivel) =>
        compuesto.Componentes.Select(c =>
        {
            var p = arbol[c.ComponenteId];
            var coste = p?.PrecioCompra ?? 0m;
            var precio = p?.PrecioUnitario ?? 0m;
            return new ComponenteDto(c.ComponenteId, p?.Nombre ?? "(desconocido)", c.Cantidad, p?.Unidad ?? "ud", coste, Redondeo.Precio(coste * c.CantidadConMerma), p?.Referencia, c.Orden,
                c.Merma, c.AjustePrecio, precio, Redondeo.Precio(precio * c.Cantidad * (1m + (c.AjustePrecio / 100m))), p?.Activo ?? false, p is { EsCompuesto: true } ? p.Composicion : null,
                p is null ? null : Stock(arbol, p, stocks),
                p is { EsCompuesto: true } && nivel < ArbolComposiciones.MaximoNiveles ? Componentes(arbol, p, stocks, nivel + 1) : null);
        }).ToList();

    private static decimal? Stock(ArbolComposiciones arbol, Producto p, IReadOnlyDictionary<Guid, decimal> stocks) =>
        p.EsKit ? arbol.Disponible(p, stocks) : p.ControlarStock ? stocks.GetValueOrDefault(p.Id) : null;

    // El de la ficha de cada componente o, si es un compuesto que no lo tiene, el de los suyos. Los servicios no pesan.
    private static (decimal? Neto, decimal? Bruto, bool Incompleto) Peso(ArbolComposiciones arbol, Producto compuesto, int nivel)
    {
        decimal neto = 0m, bruto = 0m;
        bool hay = false, falta = false;
        foreach (var c in compuesto.Componentes)
        {
            if (arbol[c.ComponenteId] is not { Tipo: TipoProducto.Bien } p)
            {
                continue;
            }

            var (suyoNeto, suyoBruto) = (p.PesoNeto, p.PesoBruto);
            if (suyoNeto is null && suyoBruto is null && p.EsCompuesto && nivel < ArbolComposiciones.MaximoNiveles)
            {
                (suyoNeto, suyoBruto, var faltaDentro) = Peso(arbol, p, nivel + 1);
                falta |= faltaDentro;
            }

            if ((suyoNeto ?? suyoBruto) is null)
            {
                falta = true;
                continue;
            }

            hay = true;
            neto += (suyoNeto ?? suyoBruto)!.Value * c.Cantidad;
            bruto += (suyoBruto ?? suyoNeto)!.Value * c.Cantidad;
        }

        return hay ? (Math.Round(neto, 3, MidpointRounding.AwayFromZero), Math.Round(bruto, 3, MidpointRounding.AwayFromZero), falta) : (null, null, falta);
    }
}

/// <summary>Caso de uso: definir (o quitar) la lista de materiales de un artículo.</summary>
public sealed class DefinirComposicion
{
    private readonly IRepositorioProductos _productos;
    private readonly ObtenerComposicion _obtener;
    private readonly IUnidadDeTrabajoCatalogo _unidadDeTrabajo;
    private readonly IReloj _reloj;

    public DefinirComposicion(IRepositorioProductos productos, ObtenerComposicion obtener, IUnidadDeTrabajoCatalogo unidadDeTrabajo, IReloj reloj)
    {
        _productos = productos;
        _obtener = obtener;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reloj = reloj;
    }

    public async Task<Resultado<ComposicionDto>> EjecutarAsync(Guid productoId, DatosComposicion datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (await _productos.ObtenerPorIdAsync(productoId, ct).ConfigureAwait(false) is not { } producto)
        {
            return Resultado.Fallo<ComposicionDto>(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        var componentes = datos.Componentes ?? [];
        if (componentes.Count == 0)
        {
            producto.QuitarComposicion(_reloj);
            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
            return await _obtener.EjecutarAsync(productoId, ct).ConfigureAwait(false);
        }

        var ids = componentes.Select(c => c.ComponenteId).Distinct().ToList();
        var arbol = await ArbolComposiciones.AbrirAsync(_productos, ids, soloKits: false, ct).ConfigureAwait(false);
        if (ids.Exists(id => arbol[id] is null))
        {
            return Resultado.Fallo<ComposicionDto>(Error.Validacion("composicion.componente_desconocido", "Algún componente no existe en el catálogo."));
        }

        if (!ids.Contains(productoId) && arbol.Lleva(ids, productoId))
        {
            return Resultado.Fallo<ComposicionDto>(Error.Validacion("composicion.circular",
                "Algún componente lleva ya este artículo en su composición: un artículo no puede formar parte de sí mismo."));
        }

        if (arbol.Niveles(ids) > ArbolComposiciones.MaximoNiveles)
        {
            return Resultado.Fallo<ComposicionDto>(Error.Validacion("composicion.niveles", $"Una composición puede tener {ArbolComposiciones.MaximoNiveles} niveles como mucho."));
        }

        var reglas = new ReglasComposicion(datos.Tipo ?? producto.Composicion, datos.PrecioSegunComponentes ?? producto.PrecioSegunComponentes, datos.AjustePrecio ?? producto.AjustePrecioComponentes,
            datos.CosteSegunComponentes ?? producto.CosteSegunComponentes, datos.DesglosarEnDocumentos ?? producto.DesglosarEnDocumentos);
        if (reglas.Tipo == TipoComposicion.Kit && !producto.EsKit && (await _productos.ConExistenciasAsync([productoId], ct).ConfigureAwait(false)).Count > 0)
        {
            return Resultado.Fallo<ComposicionDto>(Error.Conflicto("composicion.kit_con_existencias",
                "Un kit no tiene existencias propias y de este artículo quedan en el almacén: regularízalas a cero antes de convertirlo."));
        }

        var r = producto.DefinirComposicion(componentes.Select(c => new ComponenteNuevo(c.ComponenteId, c.Cantidad, c.Merma, c.AjustePrecio)).ToList(), reglas, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<ComposicionDto>(r.Error);
        }

        // Al guardar se calculan el precio y el coste que salgan de los componentes (véase RecalculoDeCompuestos).
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return await _obtener.EjecutarAsync(productoId, ct).ConfigureAwait(false);
    }
}

/// <summary>Caso de uso: en qué compuestos entra un artículo, directamente o dentro de otro compuesto.</summary>
public sealed class UsosDeComponente
{
    private readonly IRepositorioProductos _productos;

    public UsosDeComponente(IRepositorioProductos productos) => _productos = productos;

    public async Task<Resultado<IReadOnlyList<UsoComponenteDto>>> EjecutarAsync(Guid productoId, CancellationToken ct = default)
    {
        if (await _productos.ObtenerPorIdAsync(productoId, ct).ConfigureAwait(false) is null)
        {
            return Resultado.Fallo<IReadOnlyList<UsoComponenteDto>>(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));
        }

        // Por niveles hacia arriba. Un compuesto puede llevarlo por varios caminos: se suma lo de todos y vale el más corto.
        var usos = new Dictionary<Guid, UsoComponenteDto>();
        var nivel = new Dictionary<Guid, decimal> { [productoId] = 1m };
        for (var n = 1; n <= ArbolComposiciones.MaximoNiveles && nivel.Count > 0; n++)
        {
            var siguiente = new Dictionary<Guid, decimal>();
            foreach (var padre in await _productos.CompuestosConAsync(nivel.Keys.ToList(), ct).ConfigureAwait(false))
            {
                var cantidad = padre.Componentes.Where(c => nivel.ContainsKey(c.ComponenteId)).Sum(c => c.CantidadConMerma * nivel[c.ComponenteId]);
                siguiente[padre.Id] = cantidad;
                usos[padre.Id] = usos.TryGetValue(padre.Id, out var ya) ? ya with { Cantidad = ya.Cantidad + cantidad }
                    : new UsoComponenteDto(padre.Id, padre.Referencia, padre.Nombre, padre.Activo, padre.Composicion, n, cantidad);
            }

            nivel = siguiente;
        }

        return Resultado.Ok<IReadOnlyList<UsoComponenteDto>>(usos.Values.Select(u => u with { Cantidad = ComponenteArticulo.RedondearCantidad(u.Cantidad) })
            .OrderBy(u => u.Nivel).ThenBy(u => u.Nombre, StringComparer.CurrentCulture).ToList());
    }
}

/// <summary>
/// Mantiene el precio y el coste de los compuestos que los sacan de sus componentes. Se ejecuta al guardar cualquier cambio del catálogo,
/// venga de la ficha, de una importación, de una tarifa de compra o de una recepción: el del kit va siempre con los de lo que lleva.
/// </summary>
public sealed class RecalculoDeCompuestos
{
    private readonly IRepositorioProductos _productos;
    private readonly IRepositorioHistoricoPrecios _historico;
    private readonly IReloj _reloj;

    public RecalculoDeCompuestos(IRepositorioProductos productos, IRepositorioHistoricoPrecios historico, IReloj reloj)
    {
        _productos = productos;
        _historico = historico;
        _reloj = reloj;
    }

    /// <summary>Recalcula, sin guardar, los compuestos afectados por los cambios que están sin guardar.</summary>
    public async Task EjecutarAsync(CancellationToken ct = default)
    {
        var (conOtroPrecio, compuestos) = _productos.CambiosDePrecioSinGuardar();
        for (var n = 0; n <= ArbolComposiciones.MaximoNiveles && (conOtroPrecio.Count > 0 || compuestos.Count > 0); n++)
        {
            var aRecalcular = compuestos.ToDictionary(p => p.Id);
            if (conOtroPrecio.Count > 0)
            {
                foreach (var p in (await _productos.CompuestosConAsync(conOtroPrecio, ct).ConfigureAwait(false)).Where(p => p.PrecioSegunComponentes || p.CosteSegunComponentes))
                {
                    aRecalcular[p.Id] = p;
                }
            }

            if (aRecalcular.Count == 0)
            {
                return;
            }

            var componentes = await _productos.PorVariosIdsAsync(aRecalcular.Values.SelectMany(p => p.Componentes).Select(c => c.ComponenteId).Distinct().ToList(), ct).ConfigureAwait(false);
            var valores = componentes.ToDictionary(p => p.Id, p => new ValorComponente(p.PrecioUnitario, p.PrecioCompra));
            var cambiados = aRecalcular.Values.Where(p => p.RecalcularSegunComponentes(valores, _reloj)).ToList();
            foreach (var p in cambiados)
            {
                _historico.Agregar(HistoricoPrecio.Registrar(p.GrupoId, p.Id, p.PrecioUnitario, p.PrecioCompra, _reloj.AhoraUtc));
            }

            (conOtroPrecio, compuestos) = (cambiados.ConvertAll(p => p.Id), []);
        }
    }
}
