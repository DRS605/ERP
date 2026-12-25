using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Inventario.Aplicacion;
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
/// La cantidad recibida llega en la <b>unidad del pedido</b> (p. ej. cajas); aquí se convierte a
/// <b>unidades base</b> con el factor que quedó fijado en la línea del pedido, porque el stock
/// siempre se lleva en la unidad base del artículo.
/// </summary>
internal sealed class EntradaInventarioCompras : IEntradaInventarioCompras
{
    private readonly MovimientosInventario _movimientos;
    private readonly EntradasStock _entradas;
    private readonly AlmacenPorDefecto _almacenPorDefecto;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly IConsultaProductos _productos;
    private readonly IRepositorioAlmacenes _almacenes;
    private readonly LugaresStock _lugares;

    public EntradaInventarioCompras(MovimientosInventario movimientos, EntradasStock entradas, AlmacenPorDefecto almacenPorDefecto,
        IConsultaArticulosInventario articulos, IConsultaProductos productos, IRepositorioAlmacenes almacenes, LugaresStock lugares)
    {
        _lugares = lugares;
        _almacenes = almacenes;
        _movimientos = movimientos;
        _entradas = entradas;
        _almacenPorDefecto = almacenPorDefecto;
        _articulos = articulos;
        _productos = productos;
    }

    public async Task<Resultado<bool>> RegistrarEntradaAsync(Guid empresaId, Guid productoId, Guid? almacenIndicado, Guid? proveedorId,
        decimal cantidad, decimal factorUnidad, string? referencia, DateOnly fecha, IReadOnlyList<LoteAlbaran> lotes, decimal costeUnitarioCompra, string? origen,
        Guid albaranId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lotes);
        if (!await EntraAsync(productoId, almacenIndicado, ct).ConfigureAwait(false))
        {
            return Resultado.Ok(false);
        }

        var almacenId = almacenIndicado ?? await _almacenPorDefecto.ResolverAsync(empresaId, ct).ConfigureAwait(false);
        // El precio del pedido es por su unidad; el coste por unidad base = precio / factor.
        var costeBase = Math.Round(costeUnitarioCompra / factorUnidad, 4, MidpointRounding.AwayFromZero);
        var entrada = await _movimientos.EntradaAsync(empresaId,
            new MovimientoComando(productoId, almacenId, EnBase(cantidad, factorUnidad), null, fecha, AlxorCore.Inventario.Dominio.MotivosEntrada.Recepcion, referencia, CosteUnitario: costeBase,
                Origen: origen, ProveedorId: proveedorId,
                Lotes: lotes.Select(l => new LoteEntrada(l.Codigo, l.Cantidad, l.Caducidad, l.FechaFabricacion, l.LoteProveedor)).ToList())
            {
                Documento = new DocumentoOrigen(OrigenesMovimiento.AlbaranCompra, albaranId),
            }, ct).ConfigureAwait(false);
        return entrada.EsCorrecto ? Resultado.Ok(true) : Resultado.Fallo<bool>(entrada.Error);
    }

    public async Task<Resultado<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>> PrepararAsync(Guid empresaId, DateOnly fecha, IReadOnlyList<EntradaCompra> lineas,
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
                : await _entradas.PrepararAsync(empresaId, linea.ProductoId, EnBase(linea.Cantidad, linea.FactorUnidad), fecha, indicados.Valor, series, ct).ConfigureAwait(false);
            if (preparados.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>(preparados.Error);
            }

            resultado.Add(preparados.Valor.Where(l => l.Codigo is not null)
                .Select(l => new LoteAlbaran(l.Codigo!, l.Cantidad, l.Caducidad, l.FechaFabricacion, l.LoteProveedor)).ToList());
        }

        return Resultado.Ok<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>(resultado);
    }

    public async Task<string?> NombreAlmacenAsync(Guid almacenId, CancellationToken ct = default) =>
        (await _almacenes.ObtenerAsync(almacenId, ct).ConfigureAwait(false))?.Nombre;

    public async Task<Resultado<string>> AlmacenParaPedirAsync(Guid almacenId, CancellationToken ct = default) =>
        await _lugares.AdmiteEntradaAsync(almacenId, ct: ct).ConfigureAwait(false) is { Codigo: not "almacen.bloqueado" } error
            ? Resultado.Fallo<string>(error)
            : Resultado.Ok((await NombreAlmacenAsync(almacenId, ct).ConfigureAwait(false))!);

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
