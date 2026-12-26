using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Las líneas de una devolución ya completas, con sus albaranes y de quién es.</summary>
internal sealed record DevolucionPreparada(IReadOnlyList<DatosLineaDevolucion> Lineas, ProveedorDelAlbaran Proveedor, MonedaDocumento Moneda);

/// <summary>
/// Completa las líneas de una devolución a proveedor: a las de un albarán les pone su precio, su unidad y los lotes que quedan de ellas, y comprueba que no se devuelve más de lo recibido;
/// a las demás, el precio del proveedor.
/// </summary>
public sealed class PreparacionDevolucionCompra
{
    private static readonly DocumentoEnMoneda Documento = new("devolucion_compra", "una devolución");

    private readonly IRepositorioAlbaranes _albaranes;
    private readonly IRepositorioDevolucionesCompra _devoluciones;
    private readonly CabecerasDePedido _cabeceras;
    private readonly LineasDePedido _lineas;
    private readonly MonedasDeDocumento _monedas;
    private readonly IEntradaInventarioCompras _inventario;

    public PreparacionDevolucionCompra(IRepositorioAlbaranes albaranes, IRepositorioDevolucionesCompra devoluciones, CabecerasDePedido cabeceras, LineasDePedido lineas, MonedasDeDocumento monedas, IEntradaInventarioCompras inventario) =>
        (_albaranes, _devoluciones, _cabeceras, _lineas, _monedas, _inventario) = (albaranes, devoluciones, cabeceras, lineas, monedas, inventario);

    /// <param name="actual">La que se cambia: lo suyo no cuenta como devuelto. Null si es nueva.</param>
    internal async Task<Resultado<DevolucionPreparada>> PrepararAsync(Guid empresaId, Guid? proveedorId, DateOnly fecha, IReadOnlyList<LineaDevolucionCompraComando> lineas, DevolucionCompra? actual, CancellationToken ct)
    {
        if (lineas.Count == 0)
        {
            return No(Error.Validacion("devolucion_compra.sin_lineas", "Indica las líneas que se devuelven."));
        }

        var ids = lineas.Select(l => l.LineaAlbaranId).OfType<Guid>().Distinct().ToList();
        var albaranes = ids.Count == 0 ? [] : await _albaranes.DeLineasAsync(empresaId, ids, [], ct).ConfigureAwait(false);
        var recibidas = albaranes.SelectMany(a => a.Lineas.Select(l => (Albaran: a, Linea: l))).ToDictionary(x => x.Linea.Id);
        if (NoSeDevuelve(ids, recibidas, proveedorId) is { } noVale)
        {
            return No(noVale);
        }

        // En el orden en que se han elegido.
        var primero = ids.Count > 0 ? recibidas[ids[0]].Albaran : null;
        var proveedor = await _cabeceras.ProveedorAsync(primero is null ? proveedorId : primero.ProveedorId, ct).ConfigureAwait(false);
        if (primero is null && proveedor is null)
        {
            return No(proveedorId is null ? Error.Validacion("devolucion_compra.proveedor_vacio", "El proveedor es obligatorio.") : Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe."));
        }

        var moneda = primero is null ? await _monedas.ResolverAsync(Documento, empresaId, MonedaPedida.SinDecir, proveedor!.Divisa, fecha, null, [], ct).ConfigureAwait(false) : Resultado.Ok(primero.Moneda);
        if (moneda.EsFallo)
        {
            return No(moneda.Error);
        }

        var otras = (await _devoluciones.DeAlbaranesAsync(empresaId, albaranes.Select(a => a.Id).ToList(), ct).ConfigureAwait(false)).Where(d => d.Id != actual?.Id).ToList();
        var ya = LoDevuelto.De(otras);
        var sinAlbaran = await SinAlbaranAsync(empresaId, proveedor, moneda.Valor, fecha, lineas, ct).ConfigureAwait(false);
        if (sinAlbaran.EsFallo)
        {
            return No(sinAlbaran.Error);
        }

        var sueltas = new Queue<DatosLineaDevolucion>(sinAlbaran.Valor);
        var completas = new List<DatosLineaDevolucion>(lineas.Count);
        foreach (var l in lineas)
        {
            var completa = l.LineaAlbaranId is { } id ? await DelAlbaranAsync(recibidas[id].Albaran, recibidas[id].Linea, l, ya, ct).ConfigureAwait(false) : Resultado.Ok(sueltas.Dequeue());
            if (completa.EsFallo)
            {
                return No(completa.Error);
            }

            completas.Add(completa.Valor);
        }

        var retrato = proveedor is null ? null : CabecerasDePedido.Retrato(proveedor);
        return Resultado.Ok(new DevolucionPreparada(completas, primero is null ? new ProveedorDelAlbaran(proveedor!.Id, proveedor.Nombre, retrato!.Nif, retrato.Domicilio)
            : new ProveedorDelAlbaran(primero.ProveedorId, proveedor?.Nombre ?? primero.ProveedorTexto, retrato?.Nif ?? primero.ProveedorNif, retrato?.Domicilio ?? primero.ProveedorDomicilio), moneda.Valor));
    }

    private static Error? NoSeDevuelve(List<Guid> ids, Dictionary<Guid, (AlbaranCompra Albaran, LineaAlbaran Linea)> recibidas, Guid? proveedorId)
    {
        if (ids.Exists(id => !recibidas.ContainsKey(id)))
        {
            return Error.Validacion("devolucion_compra.linea_desconocida", "Una de las líneas no pertenece a ningún albarán de compra.");
        }

        if (ids.Count == 0)
        {
            return null;
        }

        var albaranes = ids.ConvertAll(id => recibidas[id].Albaran);
        var primero = albaranes[0];
        return albaranes.Find(a => a.Estado is EstadoAlbaranCompra.Anulado) is { } anulado ? Error.Conflicto("albaran.anulado", $"El albarán {anulado.NumeroCompleto} está anulado.")
            : albaranes.Find(a => a.ProveedorId != (proveedorId ?? primero.ProveedorId) || (a.ProveedorId is null && !string.Equals(a.ProveedorTexto, primero.ProveedorTexto, StringComparison.OrdinalIgnoreCase))) is { } otro
                ? Error.Validacion("devolucion_compra.varios_proveedores", $"El albarán {otro.NumeroCompleto} es de {otro.ProveedorTexto}: cada devolución es de un solo proveedor.")
            : albaranes.Find(a => a.Divisa != primero.Divisa) is { } enOtra
                ? Error.Validacion("devolucion_compra.varias_divisas", $"El albarán {enOtra.NumeroCompleto} está en {enOtra.Divisa} y el {primero.NumeroCompleto}, en {primero.Divisa}: requieren devoluciones distintas.")
            : null;
    }

    private async Task<Resultado<DatosLineaDevolucion>> DelAlbaranAsync(AlbaranCompra albaran, LineaAlbaran recibida, LineaDevolucionCompraComando l, LoDevuelto ya, CancellationToken ct)
    {
        var cantidad = Math.Round(l.Cantidad, 3, MidpointRounding.AwayFromZero);
        var quedan = recibida.Cantidad - ya.De(recibida.Id);
        if (cantidad > quedan)
        {
            return Resultado.Fallo<DatosLineaDevolucion>(Error.Conflicto("devolucion_compra.cantidad_superada",
                $"«{recibida.Descripcion}»: se devuelven {cantidad.EnEspanol()} y del albarán {albaran.NumeroCompleto} se pueden devolver {quedan.EnEspanol()}."));
        }

        var lotes = Lotes(recibida, ya, l, cantidad);
        if (lotes.EsFallo)
        {
            return Resultado.Fallo<DatosLineaDevolucion>(lotes.Error);
        }

        var almacen = await _cabeceras.AlmacenAsync(l.AlmacenId, DeMaestro.Ninguno, ct).ConfigureAwait(false);
        if (almacen.EsFallo)
        {
            return Resultado.Fallo<DatosLineaDevolucion>(almacen.Error);
        }

        ya.Anotar(recibida.Id, cantidad, lotes.Valor);
        var datos = DevueltoDeAlbaranes.ConSuPrecio(DevolucionCompra.DatosDe(recibida), albaran, recibida);
        return Resultado.Ok(new DatosLineaDevolucion(datos with { LineaId = null, NuevoId = Guid.NewGuid(), Cantidad = cantidad, AlmacenId = almacen.Valor.Id, AlmacenNombre = almacen.Valor.Nombre },
            new OrigenDeDevolucion(albaran.Id, recibida.Id, albaran.NumeroCompleto, albaran.Fecha, albaran.Referencia))
        {
            Lotes = lotes.Valor, SinValorar = recibida.SinValorar, Causa = l.Causa,
        });
    }

    /// <summary>Los lotes con los que sale una línea: los que se indican o, si no hay duda, los que quedan de ella.</summary>
    private static Resultado<IReadOnlyList<LoteDevuelto>> Lotes(LineaAlbaran recibida, LoDevuelto ya, LineaDevolucionCompraComando l, decimal cantidad)
    {
        var enStock = EnStock(cantidad, recibida.FactorUnidad);
        var suyos = recibida.Lotes.Select(x => new LoteDevuelto(x.Codigo, x.Cantidad - ya.De(recibida.Id, x.Codigo))).Where(x => x.Cantidad > 0m).ToList();
        if (l.Lotes is not { Count: > 0 } indicados)
        {
            return recibida.Lotes.Count == 0 ? Resultado.Ok<IReadOnlyList<LoteDevuelto>>([])
                : suyos is [{ } unico] && unico.Cantidad >= enStock ? Resultado.Ok<IReadOnlyList<LoteDevuelto>>([unico with { Cantidad = enStock }])
                : suyos.Sum(x => x.Cantidad) == enStock ? Resultado.Ok<IReadOnlyList<LoteDevuelto>>(suyos)
                : No($"Indica los lotes de «{recibida.Descripcion}» que se devuelven.");
        }

        var lotes = indicados.Select(x => new LoteDevuelto((x.Codigo ?? string.Empty).Trim(), x.Cantidad ?? (indicados.Count == 1 ? enStock : 0m))).ToList();
        if (recibida.Lotes.Count > 0 && lotes.Find(x => suyos.Find(s => string.Equals(s.Codigo, x.Codigo, StringComparison.Ordinal)) is not { } suyo || x.Cantidad > suyo.Cantidad) is { } sobra)
        {
            return No($"«{recibida.Descripcion}»: del lote {sobra.Codigo} se pueden devolver {(suyos.Find(s => string.Equals(s.Codigo, sobra.Codigo, StringComparison.Ordinal))?.Cantidad ?? 0m).EnEspanol()}.");
        }

        return lotes.Sum(x => x.Cantidad) == enStock ? Resultado.Ok<IReadOnlyList<LoteDevuelto>>(lotes)
            : No($"Los lotes de «{recibida.Descripcion}» suman {lotes.Sum(x => x.Cantidad).EnEspanol()} y se devuelven {enStock.EnEspanol()}.");

        static Resultado<IReadOnlyList<LoteDevuelto>> No(string mensaje) => Resultado.Fallo<IReadOnlyList<LoteDevuelto>>(Error.Validacion("devolucion_compra.lotes", mensaje));
    }

    /// <summary>Las de artículos de los que no hay albarán, al precio que se indica o al del proveedor.</summary>
    private async Task<Resultado<IReadOnlyList<DatosLineaDevolucion>>> SinAlbaranAsync(Guid empresaId, ProveedorDto? proveedor, MonedaDocumento moneda, DateOnly fecha, IReadOnlyList<LineaDevolucionCompraComando> lineas, CancellationToken ct)
    {
        var sueltas = lineas.Where(l => l.LineaAlbaranId is null).ToList();
        if (sueltas.Count == 0)
        {
            return Resultado.Ok<IReadOnlyList<DatosLineaDevolucion>>([]);
        }

        if (sueltas.Exists(l => l.ProductoId is null))
        {
            return Resultado.Fallo<IReadOnlyList<DatosLineaDevolucion>>(Error.Validacion("devolucion_compra.sin_articulo", "Una línea sin albarán requiere un artículo."));
        }

        var preparadas = await _lineas.PrepararAsync(empresaId, proveedor, moneda, fecha, sueltas.ConvertAll(l => new LineaPedidoComando(null, l.Cantidad, l.PrecioUnitario, l.ProductoId) { AlmacenId = l.AlmacenId }), null, ct).ConfigureAwait(false);
        if (preparadas.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<DatosLineaDevolucion>>(preparadas.Error);
        }

        var reglas = await _inventario.ReglasAsync(sueltas.Select(l => l.ProductoId!.Value).Distinct().ToList(), ct).ConfigureAwait(false);
        var completas = new List<DatosLineaDevolucion>(sueltas.Count);
        foreach (var (pedida, datos) in sueltas.Zip(preparadas.Valor.Lineas))
        {
            var enStock = EnStock(datos.Cantidad, datos.Factor);
            var lotes = (pedida.Lotes ?? []).Select(x => new LoteDevuelto((x.Codigo ?? string.Empty).Trim(), x.Cantidad ?? (pedida.Lotes!.Count == 1 ? enStock : 0m))).ToList();
            var vaPorLote = reglas.TryGetValue(pedida.ProductoId!.Value, out var regla) && regla.Trazabilidad != "Ninguna";
            if (vaPorLote ? lotes.Count == 0 : lotes.Count > 0)
            {
                return No(vaPorLote ? $"Indica los lotes de «{datos.Descripcion}» que se devuelven." : $"«{datos.Descripcion}» no se lleva por lotes.");
            }

            if (lotes.Count > 0 && lotes.Sum(x => x.Cantidad) != enStock)
            {
                return No($"Los lotes de «{datos.Descripcion}» suman {lotes.Sum(x => x.Cantidad).EnEspanol()} y se devuelven {enStock.EnEspanol()}.");
            }

            completas.Add(new DatosLineaDevolucion(datos) { Lotes = lotes, SinValorar = datos.Precio == 0m && pedida.PrecioUnitario is null, Causa = pedida.Causa });
        }

        return Resultado.Ok<IReadOnlyList<DatosLineaDevolucion>>(completas);

        static Resultado<IReadOnlyList<DatosLineaDevolucion>> No(string mensaje) => Resultado.Fallo<IReadOnlyList<DatosLineaDevolucion>>(Error.Validacion("devolucion_compra.lotes", mensaje));
    }

    internal static decimal EnStock(decimal cantidad, decimal factor) => Math.Round(cantidad * factor, 3, MidpointRounding.AwayFromZero);

    private static Resultado<DevolucionPreparada> No(Error error) => Resultado.Fallo<DevolucionPreparada>(error);
}

/// <summary>Lo que ya está en otras devoluciones de cada línea de albarán, hayan salido o no.</summary>
internal sealed class LoDevuelto
{
    private readonly Dictionary<Guid, decimal> _lineas = [];
    private readonly Dictionary<(Guid Linea, string Lote), decimal> _lotes = [];

    public static LoDevuelto De(IEnumerable<DevolucionCompra> devoluciones)
    {
        var suyo = new LoDevuelto();
        foreach (var l in devoluciones.Where(d => d.Estado is not EstadoDevolucionCompra.Anulada).SelectMany(d => d.Lineas).Where(l => l.LineaAlbaranId is not null))
        {
            suyo.Anotar(l.LineaAlbaranId!.Value, l.Cantidad, l.Lotes);
        }

        return suyo;
    }

    public void Anotar(Guid linea, decimal cantidad, IReadOnlyList<LoteDevuelto> lotes)
    {
        _lineas[linea] = De(linea) + cantidad;
        foreach (var lote in lotes)
        {
            _lotes[(linea, lote.Codigo)] = De(linea, lote.Codigo) + lote.Cantidad;
        }
    }

    public decimal De(Guid linea) => _lineas.GetValueOrDefault(linea);

    public decimal De(Guid linea, string lote) => _lotes.GetValueOrDefault((linea, lote));
}

/// <summary>Los albaranes de los que se puede devolver mercancía, con lo que queda por devolver de cada línea y lo que hay en el almacén.</summary>
public sealed class ConsultarPorDevolver
{
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly IRepositorioDevolucionesCompra _devoluciones;
    private readonly ISalidaInventarioCompras _inventario;

    public ConsultarPorDevolver(IRepositorioAlbaranes albaranes, IRepositorioDevolucionesCompra devoluciones, ISalidaInventarioCompras inventario) =>
        (_albaranes, _devoluciones, _inventario) = (albaranes, devoluciones, inventario);

    public async Task<IReadOnlyList<AlbaranPorDevolver>> EjecutarAsync(Guid empresaId, FiltroPorDevolver filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        var albaranes = await _albaranes.PorDevolverAsync(empresaId, filtro, ct).ConfigureAwait(false);
        var ya = LoDevuelto.De((await _devoluciones.DeAlbaranesAsync(empresaId, albaranes.Select(a => a.Id).ToList(), ct).ConfigureAwait(false)).Where(d => d.Id != filtro.DevolucionId));
        var hay = await _inventario.ExistenciasAsync(empresaId, albaranes.SelectMany(a => a.Lineas.Where(l => l.ProductoId is not null).Select(l => (a.Id, l.ProductoId!.Value))).Distinct().ToList(), ct).ConfigureAwait(false);
        return albaranes.Select(a => new AlbaranPorDevolver(a.Id, a.NumeroCompleto, a.Fecha, a.Referencia, a.ProveedorId, a.ProveedorTexto, a.Divisa,
                a.Lineas.Where(l => l.Cantidad > ya.De(l.Id)).Select(l => De(a, l, ya, l.ProductoId is { } p ? hay.GetValueOrDefault((a.Id, p)) : null)).ToList()))
            .Where(a => a.Lineas.Count > 0).ToList();
    }

    private static LineaPorDevolver De(AlbaranCompra a, LineaAlbaran l, LoDevuelto ya, ExistenciasPorDevolver? hay)
    {
        var valor = DevueltoDeAlbaranes.ConSuPrecio(DevolucionCompra.DatosDe(l), a, l);
        return new(l.Id, l.ProductoId, l.ReferenciaProveedor, l.Descripcion, l.Unidad, l.FactorUnidad, l.Cantidad, l.CantidadFacturada, ya.De(l.Id), l.Cantidad - ya.De(l.Id), valor.Precio, valor.Descuento, valor.Descuento2,
            l.SinValorar, l.CodigoIva,
            l.Lotes.Select(x => new LotePorDevolver(x.Codigo, x.Cantidad - ya.De(l.Id, x.Codigo), hay?.PorLote.GetValueOrDefault(x.Codigo) ?? 0m, x.Caducidad)).Where(x => x.Devolvible > 0m).ToList())
        {
            Existencias = hay?.Total, UnidadStock = hay?.Unidad,
        };
    }
}
