using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>De dónde sale el precio que se propone al pedir un artículo.</summary>
public enum OrigenPropuestaCompra
{
    /// <summary>De las condiciones del proveedor en el artículo.</summary>
    Proveedor = 1,

    /// <summary>Del precio de compra de la ficha: el proveedor no tiene uno que valga ese día.</summary>
    Ficha = 2,
}

/// <summary>Lo que se propone al pedir un artículo a un proveedor. El precio va en la moneda del pedido y por <paramref name="Unidad"/>.</summary>
/// <param name="Factor">Unidades base que hay en la unidad.</param>
/// <param name="PrecioNeto">El precio con sus dos descuentos.</param>
/// <param name="Divisa">La del proveedor en el artículo, si no es la del pedido: el precio ya está convertido.</param>
/// <param name="FaltaCambio">El proveedor tiene precio, pero en una divisa sin tipo de cambio ese día.</param>
/// <param name="TramoDesde">Cantidad desde la que vale, en <paramref name="UnidadPedido"/>. 0 = desde la primera.</param>
/// <param name="CantidadMinima">Lo mínimo que sirve, en <paramref name="UnidadPedido"/>. 0 = sin mínimo.</param>
/// <param name="PlazoEntregaDias">Días que tarda en servirlo. 0 = sin dato.</param>
public sealed record PropuestaCompraDto(Guid ProductoId, Guid? ProveedorId, string? Referencia, string Unidad, decimal Factor, decimal Precio, decimal Descuento, decimal Descuento2,
    decimal PrecioNeto, OrigenPropuestaCompra Origen, string? Divisa, bool FaltaCambio, DateOnly? PrecioDesde, decimal TramoDesde, string UnidadPedido, decimal CantidadMinima, decimal Multiplo,
    int PlazoEntregaDias);

/// <summary>
/// Una línea de un pedido de compra al recibirla. La cantidad pedida, la recibida y el precio van en su unidad, que contiene <paramref name="Factor"/> unidades base,
/// y el precio, en la moneda del pedido.
/// </summary>
public sealed record LineaComprada(Guid LineaId, Guid ProductoId, string? Unidad, decimal Factor, decimal CantidadPedida, decimal CantidadRecibida, decimal Precio, decimal Descuento, decimal Descuento2,
    string? Referencia)
{
    public decimal PrecioNeto => PreciosDeCompra.Neto(Precio, Descuento, Descuento2);
}

/// <summary>Una línea comprada a un precio que no es el que tenía el proveedor el día del pedido. Los dos precios, por <paramref name="Unidad"/> y con descuentos.</summary>
/// <param name="Anterior">Null = el proveedor no tenía precio para el artículo.</param>
public sealed record CambioPrecioCompraDto(Guid LineaId, Guid ProductoId, string Articulo, string Unidad, decimal? Anterior, decimal Nuevo);

/// <summary>Qué precios se cambian al recibir a otro: el del proveedor en el artículo y el de compra de la ficha.</summary>
public sealed record PreciosAlRecibir(bool Proveedor, bool Ficha);

/// <summary>
/// Los precios de compra en los pedidos: el que se propone al pedir y lo que se aprende al recibir (la última compra a cada
/// proveedor y, si se compró a otro precio, el nuevo).
/// </summary>
public sealed class PreciosDeCompra
{
    /// <summary>Decimales del precio de una línea de compra: los de un precio por miles repartido entre sus unidades.</summary>
    public const int Decimales = 6;

    private readonly IRepositorioProductos _productos;
    private readonly IRepositorioProveedoresArticulo _proveedores;
    private readonly IRepositorioHistoricoPrecios _historico;
    private readonly IConversorDivisa _divisas;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public PreciosDeCompra(IRepositorioProductos productos, IRepositorioProveedoresArticulo proveedores, IRepositorioHistoricoPrecios historico, IConversorDivisa divisas,
        IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _productos = productos;
        _proveedores = proveedores;
        _historico = historico;
        _divisas = divisas;
        _unidad = unidad;
        _reloj = reloj;
    }

    internal static decimal Neto(decimal precio, decimal descuento, decimal descuento2) => Redondear(precio * (1m - (descuento / 100m)) * (1m - (descuento2 / 100m)));

    /// <summary>
    /// Unidad, precio, descuentos y referencia con los que se pide una cantidad de un artículo un día. Sin decir la unidad, la que
    /// usa el proveedor para pedir o la de compra de la ficha; sin precio del proveedor, el de la ficha.
    /// </summary>
    /// <param name="moneda">En la que va el pedido. Null = en euros.</param>
    public async Task<PropuestaCompraDto> ProponerAsync(Guid empresaId, ProductoDto articulo, Guid? proveedorId, string? unidad, decimal cantidad, DateOnly dia, MonedaDocumento? moneda = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(articulo);
        var enMoneda = moneda ?? MonedaDocumento.Euro;
        var suyas = proveedorId is null ? null
            : (await _proveedores.DeArticulosAsync([articulo.Id], ct).ConfigureAwait(false)).FirstOrDefault(c => c.ProveedorId == proveedorId);
        var enUnidad = unidad ?? suyas?.UnidadPedido ?? articulo.UnidadCompra ?? articulo.Unidad;
        var factor = articulo.FactorDe(enUnidad);
        var tasa = 1m / enMoneda.Tasa;
        var faltaCambio = false;
        var suyo = suyas?.PrecioPara(dia, cantidad * factor / articulo.FactorDe(suyas.UnidadPedido));
        if (suyo is not null && DivisasConocidas.EsLaMisma(suyas!.Divisa, enMoneda.Divisa))
        {
            tasa = 1m;
        }
        else if (suyo is not null)
        {
            var vigente = await _divisas.TasaVigenteAsync(empresaId, suyas!.Divisa, dia, ct).ConfigureAwait(false);
            (tasa, faltaCambio) = ((vigente ?? 0m) / enMoneda.Tasa, vigente is null);
        }

        var delProveedor = faltaCambio ? null : suyo;
        var precio = delProveedor is null ? Redondear(articulo.PrecioCompra * factor / enMoneda.Tasa)
            : Redondear(EnUnidad(suyas!, delProveedor, articulo.FactorDe(suyas!.UnidadPrecio), factor) * tasa);
        var (descuento, descuento2) = (delProveedor?.Descuento ?? 0m, delProveedor?.Descuento2 ?? 0m);
        return new PropuestaCompraDto(articulo.Id, proveedorId, suyas?.Referencia, enUnidad, factor, precio, descuento, descuento2, Neto(precio, descuento, descuento2),
            delProveedor is null ? OrigenPropuestaCompra.Ficha : OrigenPropuestaCompra.Proveedor, suyas?.Divisa is { } d && !DivisasConocidas.EsLaMisma(d, enMoneda.Divisa) ? d : null, faltaCambio,
            delProveedor?.Desde, delProveedor?.CantidadDesde ?? 0m, suyas?.UnidadPedido ?? enUnidad, suyas?.CantidadMinima ?? 0m, suyas?.Multiplo ?? 0m,
            suyas?.PlazoEntregaDias is > 0 ? suyas.PlazoEntregaDias : articulo.PlazoEntregaDias);
    }

    /// <summary>Qué líneas de un pedido se compraron a un precio que no es el que tenía el proveedor ese día. Los que tiene en otra moneda que la del pedido no se comparan.</summary>
    /// <param name="moneda">La del pedido. Null = en euros.</param>
    public async Task<IReadOnlyList<CambioPrecioCompraDto>> CambiosAsync(Guid proveedorId, DateOnly fechaPedido, IReadOnlyList<LineaComprada> lineas, MonedaDocumento? moneda = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        var (articulos, condiciones) = await LeerAsync(proveedorId, lineas, ct).ConfigureAwait(false);
        var cambios = new List<CambioPrecioCompraDto>();
        foreach (var l in lineas)
        {
            if (articulos.TryGetValue(l.ProductoId, out var articulo) && Cambia(articulo, condiciones.GetValueOrDefault(l.ProductoId), fechaPedido, l, moneda ?? MonedaDocumento.Euro) is (true, var anterior))
            {
                cambios.Add(new CambioPrecioCompraDto(l.LineaId, l.ProductoId, articulo.Nombre, articulo.UnidadPropia(l.Unidad) ?? articulo.Unidad, anterior, l.PrecioNeto));
            }
        }

        return cambios;
    }

    /// <summary>
    /// Anota la última compra de cada artículo al proveedor y, según <paramref name="cambiar"/>, deja el precio del pedido como el
    /// suyo desde el día en que se pidió —si no tenía condiciones en el artículo, se crean— y lo que ha costado como precio de
    /// compra de la ficha, cuando es el proveedor habitual o no hay ninguno. La última compra y el precio de la ficha van siempre en euros.
    /// </summary>
    /// <param name="moneda">La del pedido. Null = en euros.</param>
    public async Task RegistrarRecepcionAsync(Guid proveedorId, DateOnly fechaPedido, DateOnly fechaRecepcion, string documento, IReadOnlyList<LineaComprada> lineas, PreciosAlRecibir cambiar,
        MonedaDocumento? moneda = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(cambiar);
        var enMoneda = moneda ?? MonedaDocumento.Euro;
        var (articulos, condiciones) = await LeerAsync(proveedorId, lineas, ct).ConfigureAwait(false);
        foreach (var l in lineas.Where(l => l.PrecioNeto > 0m))
        {
            if (!articulos.TryGetValue(l.ProductoId, out var articulo))
            {
                continue;
            }

            var suyas = condiciones.GetValueOrDefault(l.ProductoId);
            if (cambiar.Proveedor && Cambia(articulo, suyas, fechaPedido, l, enMoneda).Cambia)
            {
                suyas = PonerPrecio(articulo, suyas, proveedorId, fechaPedido, documento, l, enMoneda);
                condiciones[l.ProductoId] = suyas;
            }

            var costeBase = l.PrecioNeto * enMoneda.Tasa / l.Factor;
            suyas?.AnotarCompra(fechaRecepcion, l.CantidadRecibida * l.Factor, costeBase, documento);
            if (cambiar.Ficha && (articulo.ProveedorHabitualId is null || articulo.ProveedorHabitualId == proveedorId) && articulo.CambiarPrecioCompra(costeBase, _reloj))
            {
                _historico.Agregar(HistoricoPrecio.De(articulo, _reloj.AhoraUtc, ProcesoPrecio.Compra, documento));
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }

    /// <summary>Quién sirve esos artículos: los que tienen condiciones en ellos y sus proveedores habituales, y de cuántos.</summary>
    public async Task<IReadOnlyList<(Guid ProveedorId, int Articulos, bool Habitual)>> QuienesSirvenAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productoIds);
        var habituales = (await _productos.PorVariosIdsAsync([.. productoIds.Distinct()], ct).ConfigureAwait(false)).Where(p => p.ProveedorHabitualId is not null)
            .Select(p => (Proveedor: p.ProveedorHabitualId!.Value, Articulo: p.Id, Habitual: true));
        var condiciones = (await _proveedores.DeArticulosAsync([.. productoIds.Distinct()], ct).ConfigureAwait(false)).Where(c => c.Activo).Select(c => (Proveedor: c.ProveedorId, Articulo: c.ProductoId, Habitual: false));
        return habituales.Concat(condiciones).GroupBy(x => x.Proveedor).Select(g => (g.Key, g.Select(x => x.Articulo).Distinct().Count(), g.Any(x => x.Habitual))).ToList();
    }

    /// <summary>Los códigos con los que un proveedor conoce esos artículos. Los que no los tienen no salen.</summary>
    public async Task<IReadOnlyDictionary<Guid, string>> ReferenciasAsync(Guid proveedorId, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productoIds);
        return (await _proveedores.DeArticulosAsync([.. productoIds.Distinct()], ct).ConfigureAwait(false)).Where(c => c.ProveedorId == proveedorId && !string.IsNullOrWhiteSpace(c.Referencia))
            .ToDictionary(c => c.ProductoId, c => c.Referencia!);
    }

    /// <summary>
    /// Guarda los precios de una oferta aceptada como los del proveedor: desde ese día y, si la oferta tiene validez, hasta que acabe. Si no tenía condiciones en el artículo, se crean.
    /// Devuelve por qué no se ha guardado alguno.
    /// </summary>
    /// <param name="hasta">Null = hasta que haya otro precio.</param>
    public async Task<IReadOnlyList<string>> RegistrarOfertaAsync(Guid proveedorId, DateOnly desde, DateOnly? hasta, string documento, IReadOnlyList<LineaComprada> lineas, MonedaDocumento moneda, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(moneda);
        var (articulos, condiciones) = await LeerAsync(proveedorId, lineas, ct).ConfigureAwait(false);
        var noGuardados = new List<string>();
        foreach (var l in lineas.Where(l => l.PrecioNeto > 0m && articulos.ContainsKey(l.ProductoId)))
        {
            var articulo = articulos[l.ProductoId];
            var suyas = condiciones.GetValueOrDefault(l.ProductoId);
            if (suyas is not null && !DivisasConocidas.EsLaMisma(suyas.Divisa, moneda.Divisa))
            {
                noGuardados.Add($"El precio de «{articulo.Nombre}» no se ha guardado: el proveedor lo tiene en {suyas.Divisa}.");
                continue;
            }

            suyas ??= Condiciones(articulo, proveedorId, l, moneda);
            if (suyas is null)
            {
                continue;
            }

            condiciones[l.ProductoId] = suyas;
            var vigencia = hasta < desde ? null : hasta;
            var precio = l.Precio / l.Factor * (articulo.FactorDe(suyas.UnidadPrecio) ?? 1m) * suyas.PrecioPor;
            var puesto = vigencia is null
                ? suyas.FijarPrecio(desde, l.CantidadPedida * l.Factor / (articulo.FactorDe(suyas.UnidadPedido) ?? 1m), precio, l.Descuento, l.Descuento2, OrigenPrecioCompra.Oferta, documento, _reloj).Error
                : suyas.PonerLista(desde, vigencia, [new DatosPrecioProveedor(desde, precio, 0m, vigencia, l.Descuento, l.Descuento2)], OrigenPrecioCompra.Oferta, documento, _reloj).Error;
            if (!string.IsNullOrEmpty(puesto.Mensaje))
            {
                noGuardados.Add($"El precio de «{articulo.Nombre}» no se ha guardado. {puesto.Mensaje}");
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return noGuardados;
    }

    // Con precios en otra divisa que la del pedido no se compara ni se cambia nada: la diferencia sería la del cambio.
    private static (bool Cambia, decimal? Anterior) Cambia(Producto articulo, ProveedorArticulo? suyas, DateOnly fechaPedido, LineaComprada l, MonedaDocumento moneda)
    {
        if (l.PrecioNeto <= 0m || (suyas is not null && !DivisasConocidas.EsLaMisma(suyas.Divisa, moneda.Divisa)))
        {
            return (false, null);
        }

        var suyo = suyas?.PrecioPara(fechaPedido, l.CantidadPedida * l.Factor / (articulo.FactorDe(suyas.UnidadPedido) ?? 1m));
        if (suyo is null)
        {
            return (true, null);
        }

        // Se compara lo que se propuso en la línea, con su mismo redondeo: un precio por miles no cambia por repartirlo.
        var anterior = Neto(Redondear(EnUnidad(suyas!, suyo, articulo.FactorDe(suyas!.UnidadPrecio) ?? 1m, l.Factor)), suyo.Descuento, suyo.Descuento2);
        return (anterior != l.PrecioNeto, anterior);
    }

    private ProveedorArticulo? PonerPrecio(Producto articulo, ProveedorArticulo? suyas, Guid proveedorId, DateOnly fechaPedido, string documento, LineaComprada l, MonedaDocumento moneda)
    {
        suyas ??= Condiciones(articulo, proveedorId, l, moneda);
        if (suyas is null)
        {
            return null;
        }

        var precio = l.Precio / l.Factor * (articulo.FactorDe(suyas.UnidadPrecio) ?? 1m) * suyas.PrecioPor;
        var cantidad = l.CantidadPedida * l.Factor / (articulo.FactorDe(suyas.UnidadPedido) ?? 1m);
        suyas.FijarPrecio(fechaPedido, cantidad, precio, l.Descuento, l.Descuento2, OrigenPrecioCompra.Albaran, documento, _reloj);
        return suyas;
    }

    // Las de un proveedor que todavía no servía el artículo, en la unidad en la que se le compra.
    private ProveedorArticulo? Condiciones(Producto articulo, Guid proveedorId, LineaComprada l, MonedaDocumento moneda)
    {
        var unidad = articulo.UnidadPropia(l.Unidad) ?? articulo.Unidad;
        var nuevas = ProveedorArticulo.Crear(articulo, proveedorId, new CondicionesProveedor(l.Referencia, UnidadPedido: unidad, UnidadPrecio: unidad, Divisa: moneda.Divisa), _reloj);
        if (nuevas.EsFallo)
        {
            return null;
        }

        _proveedores.Agregar(nuevas.Valor);
        return nuevas.Valor;
    }

    private async Task<(Dictionary<Guid, Producto> Articulos, Dictionary<Guid, ProveedorArticulo?> Condiciones)> LeerAsync(Guid proveedorId, IReadOnlyList<LineaComprada> lineas, CancellationToken ct)
    {
        var ids = lineas.Select(l => l.ProductoId).Distinct().ToList();
        var articulos = (await _productos.PorVariosIdsAsync(ids, ct).ConfigureAwait(false)).ToDictionary(p => p.Id);
        var condiciones = (await _proveedores.DeArticulosAsync(ids, ct).ConfigureAwait(false)).Where(c => c.ProveedorId == proveedorId).ToDictionary(c => c.ProductoId, c => (ProveedorArticulo?)c);
        return (articulos, condiciones);
    }

    /// <summary>El precio de tarifa, sin descuentos, de una unidad que contiene <paramref name="factor"/> unidades base.</summary>
    private static decimal EnUnidad(ProveedorArticulo suyas, PrecioProveedor precio, decimal factorUnidadPrecio, decimal factor) => precio.Precio / suyas.PrecioPor / factorUnidadPrecio * factor;

    private static decimal Redondear(decimal precio) => Math.Round(precio, Decimales, MidpointRounding.AwayFromZero);
}
