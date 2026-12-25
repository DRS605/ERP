using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Compras.Infraestructura;

/// <summary>
/// Adaptador de <see cref="IEntradaInventarioCompras"/> sobre el módulo Inventario: al recibir un
/// albarán, registra la entrada de la mercancía en el almacén indicado (o, si no lo hay, en el almacén
/// por defecto de la empresa para los artículos con control de stock), en la ubicación
/// por defecto del artículo o de su familia (la de ese proveedor, si la hay).
///
/// La cantidad recibida llega en la <b>unidad de la compra</b> (p. ej. cajas); aquí se convierte a
/// <b>unidades base</b> con el factor que quedó fijado en la línea, porque el stock
/// siempre se lleva en la unidad base del artículo.
/// </summary>
internal sealed class EntradaInventarioCompras : IEntradaInventarioCompras
{
    private readonly MovimientosInventario _movimientos;
    private readonly EntradasStock _entradas;
    private readonly CorreccionEntradas _correccion;
    private readonly IValoracionArticulos _valoracion;
    private readonly AlmacenPorDefecto _almacenPorDefecto;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly IConsultaProductos _productos;
    private readonly IRepositorioAlmacenes _almacenes;
    private readonly LugaresStock _lugares;

    public EntradaInventarioCompras(MovimientosInventario movimientos, EntradasStock entradas, CorreccionEntradas correccion, IValoracionArticulos valoracion, AlmacenPorDefecto almacenPorDefecto,
        IConsultaArticulosInventario articulos, IConsultaProductos productos, IRepositorioAlmacenes almacenes, LugaresStock lugares)
    {
        _correccion = correccion;
        _valoracion = valoracion;
        _lugares = lugares;
        _almacenes = almacenes;
        _movimientos = movimientos;
        _entradas = entradas;
        _almacenPorDefecto = almacenPorDefecto;
        _articulos = articulos;
        _productos = productos;
    }

    public async Task<Resultado<bool>> RegistrarEntradaAsync(Guid empresaId, Guid albaranId, EntradaDeAlbaran entrada, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        if (await OrdenAsync(empresaId, entrada, ct).ConfigureAwait(false) is not { } o)
        {
            return Resultado.Ok(false);
        }

        var estimado = o.CosteUnitario is null ? await _valoracion.ValorUnitarioAsync(empresaId, o.ProductoId, ct: ct).ConfigureAwait(false) : (decimal?)null;
        var hecha = await _movimientos.EntradaAsync(empresaId,
            new MovimientoComando(o.ProductoId, o.AlmacenId, o.Cantidad, null, o.Fecha, o.Motivo, o.Referencia, CosteUnitario: o.CosteUnitario, Origen: o.Origen, ProveedorId: o.ProveedorId, Lotes: o.Lotes)
            {
                Documento = Documento(albaranId), CosteEstimado = estimado,
            }, ct).ConfigureAwait(false);
        return hecha.EsCorrecto ? Resultado.Ok(true) : Resultado.Fallo<bool>(hecha.Error);
    }

    public async Task<Resultado<IReadOnlyCollection<Guid>>> RehacerAsync(Guid empresaId, Guid albaranId, IReadOnlyList<EntradaDeAlbaran> ahora, CancellationToken ct = default) =>
        await _correccion.RehacerAsync(empresaId, Documento(albaranId), await OrdenesAsync(empresaId, ahora, ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    public async Task CorregirCostesAsync(Guid empresaId, Guid albaranId, IReadOnlyList<EntradaDeAlbaran> ahora, CancellationToken ct = default) =>
        await _correccion.CorregirCostesAsync(empresaId, Documento(albaranId), await OrdenesAsync(empresaId, ahora, ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    private async Task<List<OrdenEntrada>> OrdenesAsync(Guid empresaId, IReadOnlyList<EntradaDeAlbaran> entradas, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(entradas);
        var ordenes = new List<OrdenEntrada>(entradas.Count);
        foreach (var entrada in entradas)
        {
            if (await OrdenAsync(empresaId, entrada, ct).ConfigureAwait(false) is { } orden)
            {
                ordenes.Add(orden);
            }
        }

        return ordenes;
    }

    public Task<Resultado<IReadOnlyCollection<Guid>>> AnularAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default) => _correccion.AnularAsync(empresaId, Documento(albaranId), ct);

    private static DocumentoOrigen Documento(Guid albaranId) => new(OrigenesMovimiento.AlbaranCompra, albaranId);

    /// <summary>La entrada en unidades del stock. Null si el artículo no lo lleva.</summary>
    private async Task<OrdenEntrada?> OrdenAsync(Guid empresaId, EntradaDeAlbaran e, CancellationToken ct)
    {
        if (!await EntraAsync(e.ProductoId, e.AlmacenId, ct).ConfigureAwait(false))
        {
            return null;
        }

        var almacenId = e.AlmacenId ?? await _almacenPorDefecto.ResolverAsync(empresaId, ct).ConfigureAwait(false);
        // El precio es por la unidad de la compra; el coste por unidad base = precio / factor.
        var coste = e.Coste is { } deLaUnidad ? Math.Round(deLaUnidad / e.FactorUnidad, 4, MidpointRounding.AwayFromZero) : (decimal?)null;
        return new OrdenEntrada(e.ProductoId, almacenId, EnBase(e.Cantidad, e.FactorUnidad), TipoMovimientoInventario.Entrada, e.Fecha, MotivosEntrada.Recepcion, e.Referencia,
            Lotes: e.Lotes.Select(EnElStock).ToList(), CosteUnitario: coste, Origen: e.Origen, ProveedorId: e.ProveedorId);
    }

    private static LoteEntrada EnElStock(LoteAlbaran l) => new(l.Codigo, l.Cantidad, l.Caducidad, l.FechaFabricacion, l.LoteProveedor);

    public async Task<Resultado<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>> PrepararAsync(Guid empresaId, DateOnly fecha, IReadOnlyList<EntradaCompra> lineas, Guid? albaranId = null,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        foreach (var destino in lineas.Select(l => l.AlmacenId).OfType<Guid>().Distinct())
        {
            if (await _lugares.AdmiteEntradaAsync(destino, ct: ct).ConfigureAwait(false) is { } noEntra)
            {
                return Resultado.Fallo<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>(noEntra);
            }
        }

        var yaDentro = albaranId is { } suyo ? await _correccion.YaDentroAsync(empresaId, Documento(suyo), ct).ConfigureAwait(false) : null;
        var series = new HashSet<(Guid, string)>();
        var resultado = new List<IReadOnlyList<LoteAlbaran>>(lineas.Count);
        foreach (var linea in lineas)
        {
            if (!await EntraAsync(linea.ProductoId, linea.AlmacenId, ct).ConfigureAwait(false))
            {
                resultado.Add([]);
                continue;
            }

            var articulo = await _articulos.ObtenerAsync(linea.ProductoId, ct).ConfigureAwait(false);
            var indicados = EnUnidadesBase(articulo, linea);
            var preparados = indicados.EsFallo ? Resultado.Fallo<IReadOnlyList<LotePreparado>>(indicados.Error)
                : await _entradas.PrepararAsync(empresaId, linea.ProductoId, EnBase(linea.Cantidad, linea.FactorUnidad), fecha, indicados.Valor, series, yaDentro, ct).ConfigureAwait(false);
            if (preparados.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>(preparados.Error);
            }

            resultado.Add(preparados.Valor.Where(l => l.Codigo is not null)
                .Select(l => new LoteAlbaran(l.Codigo!, l.Cantidad, l.Caducidad, l.FechaFabricacion, l.LoteProveedor)).ToList());
        }

        return Resultado.Ok<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>(resultado);
    }

    public async Task<Resultado<string>> AlmacenParaPedirAsync(Guid almacenId, CancellationToken ct = default) =>
        await _lugares.AdmiteEntradaAsync(almacenId, ct: ct).ConfigureAwait(false) is { Codigo: not "almacen.bloqueado" } error
            ? Resultado.Fallo<string>(error)
            : Resultado.Ok((await _almacenes.ObtenerAsync(almacenId, ct).ConfigureAwait(false))!.Nombre);

    public async Task<IReadOnlyDictionary<Guid, ReglasRecepcion>> ReglasAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default) =>
        (await _articulos.PorIdsAsync(productoIds, ct).ConfigureAwait(false)).ToDictionary(a => a.Key,
            a => new ReglasRecepcion(a.Value.Lotes.Trazabilidad.ToString(), a.Value.Lotes.VidaUtilDias, a.Value.Lotes.DiasMinimosVida, a.Value.Unidad));

    /// <summary>Con almacén indicado entra todo; sin él, solo lo que lleva control de stock.</summary>
    private async Task<bool> EntraAsync(Guid productoId, Guid? almacenIndicado, CancellationToken ct) =>
        almacenIndicado is not null || await _productos.ObtenerAsync(productoId, ct).ConfigureAwait(false) is { ControlarStock: true };

    /// <summary>
    /// Los lotes con su cantidad en unidades del stock. Se reparte lo que hace la línea entera, no la suma de los redondeos: el
    /// último lote se lleva la diferencia. Los números de serie son siempre de una unidad del stock.
    /// </summary>
    private static Resultado<IReadOnlyList<LoteEntrada>> EnUnidadesBase(ArticuloInventario articulo, EntradaCompra linea)
    {
        // Los que ya tenía, en unidades del stock. Uno solo se lleva siempre toda la cantidad, aunque cambie.
        if (linea.DeAntes.Count > 0)
        {
            return Resultado.Ok<IReadOnlyList<LoteEntrada>>(linea.DeAntes.Select(l => EnElStock(l) with { Cantidad = linea.DeAntes.Count == 1 || articulo.Lotes.Trazabilidad == TrazabilidadArticulo.Serie ? null : l.Cantidad }).ToList());
        }

        var lotes = linea.Lotes.Where(l => !string.IsNullOrWhiteSpace(l.Codigo)).ToList();
        if (articulo.Lotes.Trazabilidad == TrazabilidadArticulo.Serie || lotes.TrueForAll(l => l.Cantidad is null))
        {
            return Resultado.Ok<IReadOnlyList<LoteEntrada>>(lotes.ConvertAll(l => Entrada(l, null)));
        }

        if (lotes.Exists(l => l.Cantidad is null or <= 0m) || lotes.Sum(l => l.Cantidad!.Value) != linea.Cantidad)
        {
            return Resultado.Fallo<IReadOnlyList<LoteEntrada>>(Error.Validacion("inventario.lotes_no_cuadran",
                $"Los lotes de «{articulo.Nombre}» suman {lotes.Sum(l => l.Cantidad ?? 0m).EnEspanol()} y se reciben {linea.Cantidad.EnEspanol()}."));
        }

        var resto = EnBase(linea.Cantidad, linea.FactorUnidad);
        var entradas = new List<LoteEntrada>(lotes.Count);
        for (var i = 0; i < lotes.Count; i++)
        {
            var suya = i == lotes.Count - 1 ? resto : EnBase(lotes[i].Cantidad!.Value, linea.FactorUnidad);
            resto -= suya;
            entradas.Add(Entrada(lotes[i], suya));
        }

        return Resultado.Ok<IReadOnlyList<LoteEntrada>>(entradas);

        static LoteEntrada Entrada(LoteRecibidoComando l, decimal? cantidad) => new(l.Codigo, cantidad, l.Caducidad, l.FechaFabricacion, l.LoteProveedor);
    }

    private static decimal EnBase(decimal cantidad, decimal factor) => Math.Round(cantidad * factor, 3, MidpointRounding.AwayFromZero);
}
