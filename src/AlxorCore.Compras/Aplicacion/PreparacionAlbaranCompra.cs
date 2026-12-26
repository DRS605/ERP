using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Lo que ha de llevar un albarán de compra.</summary>
/// <param name="Conceptos">Null = los que tiene o, si es nuevo, los que la empresa añade siempre a ese proveedor.</param>
/// <param name="AlmacenId">El del albarán. Null = el de cada línea.</param>
/// <param name="Pedidos">Los de sus líneas.</param>
/// <param name="Actual">El que se cambia. Null si es nuevo.</param>
/// <param name="ParaGuardar">Falso = solo para calcularlo: sin mirar los lotes ni si cabe en el almacén.</param>
internal sealed record ContenidoAlbaran(ProveedorDto? Proveedor, MonedaDocumento Moneda, DateOnly Fecha, IReadOnlyList<LineaAlbaranCompraComando> Lineas, IReadOnlyList<ConceptoCompraComando>? Conceptos, Guid? AlmacenId,
    IReadOnlyList<PedidoCompra> Pedidos, AlbaranCompra? Actual, bool ParaGuardar = true);

/// <summary>Las líneas de un albarán ya completas, con sus conceptos adicionales y sus lotes.</summary>
/// <param name="Almacen">El de todas o, si entran en varios, el del albarán.</param>
internal sealed record AlbaranPreparado(IReadOnlyList<DatosLineaAlbaran> Lineas, IReadOnlyList<DatosConceptoCompra> Conceptos, DeMaestro Almacen, IReadOnlyList<string> Avisos);

/// <summary>
/// Completa las líneas de un albarán de compra: a las de un pedido les pone su precio, su unidad y su IVA; a las demás, los del proveedor y el artículo. Reparte los conceptos
/// adicionales y comprueba que todo puede entrar en el almacén.
/// </summary>
public sealed class PreparacionAlbaranCompra
{
    private readonly LineasDePedido _lineas;
    private readonly ConceptosDeCompra _conceptos;
    private readonly IvaDePedido _iva;
    private readonly IEntradaInventarioCompras _inventario;
    private readonly IConsultaProductos _productos;

    public PreparacionAlbaranCompra(LineasDePedido lineas, ConceptosDeCompra conceptos, IvaDePedido iva, IEntradaInventarioCompras inventario, IConsultaProductos productos)
    {
        _lineas = lineas;
        _conceptos = conceptos;
        _iva = iva;
        _inventario = inventario;
        _productos = productos;
    }

    internal async Task<Resultado<AlbaranPreparado>> PrepararAsync(Guid empresaId, ContenidoAlbaran c, CancellationToken ct)
    {
        var completas = await CompletarAsync(empresaId, c, ct).ConfigureAwait(false);
        if (completas.EsFallo)
        {
            return No(completas.Error);
        }

        // Los conceptos de los pedidos ya están en el precio o en el coste de sus líneas: se reparten solo los del albarán.
        var lineas = completas.Valor;
        var heredados = lineas.ToDictionary(l => l.Linea.SuId, l => l.Linea.Conceptos);
        var conConceptos = await _conceptos.PonerAsync(empresaId, c.Proveedor, lineas.Select(l => l.Linea with { Conceptos = [] }).ToList(), c.Conceptos, c.Moneda,
            c.Actual is null ? null : DocumentoDeAntes.De(c.Actual), c.ParaGuardar, ct).ConfigureAwait(false);
        if (conConceptos.EsFallo)
        {
            return No(conConceptos.Error);
        }

        lineas = lineas.Zip(conConceptos.Valor.Lineas, (l, repartida) => l with { Linea = repartida with { Conceptos = [.. heredados[repartida.SuId], .. repartida.Conceptos] } }).ToList();
        var almacenes = await AlmacenesAsync(c, lineas, ct).ConfigureAwait(false);
        if (almacenes.EsFallo)
        {
            return No(almacenes.Error);
        }

        var (delAlbaran, destinos) = almacenes.Valor;
        var lotes = await LotesAsync(empresaId, c, lineas, destinos, ct).ConfigureAwait(false);
        if (lotes.EsFallo)
        {
            return No(lotes.Error);
        }

        var suyas = c.Actual?.Lineas.ToDictionary(l => l.Id) ?? [];
        var plasticos = await _productos.PlasticosAsync(lineas.Select(l => l.Linea.ProductoId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false);
        return Resultado.Ok(new AlbaranPreparado(lineas.Select((l, i) => l with
        {
            Linea = l.Linea with { AlmacenId = destinos[i].Id == delAlbaran.Id ? null : destinos[i].Id, AlmacenNombre = destinos[i].Id == delAlbaran.Id ? null : destinos[i].Nombre },
            Lotes = lotes.Valor[i],
            Plastico = Plastico(l.Linea, suyas.GetValueOrDefault(l.Linea.SuId), plasticos),
            PaisOrigen = c.Lineas[i].PaisOrigen is { } pais ? pais.Trim() is { Length: > 0 } suyo ? suyo.ToUpperInvariant() : null : suyas.GetValueOrDefault(l.Linea.SuId)?.PaisOrigen,
        }).ToList(), conConceptos.Valor.Conceptos, delAlbaran, conConceptos.Valor.Avisos));

        static Resultado<AlbaranPreparado> No(Error error) => Resultado.Fallo<AlbaranPreparado>(error);
    }

    private async Task<Resultado<List<DatosLineaAlbaran>>> CompletarAsync(Guid empresaId, ContenidoAlbaran c, CancellationToken ct)
    {
        var suyas = c.Actual?.Lineas.ToDictionary(l => l.Id) ?? [];
        var dePedido = c.Pedidos.SelectMany(p => p.Lineas.Select(l => (Pedido: p, Linea: l))).ToDictionary(x => x.Linea.Id);
        var completas = new DatosLineaAlbaran?[c.Lineas.Count];
        var sinPedido = new List<(int Puesto, LineaAlbaranCompraComando Pedida, LineaAlbaran? Suya)>();
        for (var i = 0; i < c.Lineas.Count; i++)
        {
            var l = c.Lineas[i];
            var suya = l.Id is { } id ? suyas.GetValueOrDefault(id) : null;
            if (l.Id is not null && (suya is null || (l.LineaPedidoId is { } otra && otra != suya.LineaPedidoId)))
            {
                return No(suya is null ? Error.Validacion("albaran.linea_desconocida", "Una de las líneas no es de este albarán.")
                    : Error.Validacion("albaran.linea_de_otro_pedido", $"«{suya.Descripcion}» no es de esa línea del pedido: elimínala y añade la del pedido."));
            }

            if ((suya is null ? l.LineaPedidoId : suya.LineaPedidoId) is not { } origen)
            {
                sinPedido.Add((i, l, suya));
                continue;
            }

            if (!dePedido.TryGetValue(origen, out var pedida))
            {
                return No(Error.Validacion("pedido.linea_desconocida", "Una línea recibida no pertenece al pedido."));
            }

            var iva = await IvaAsync(empresaId, c.Proveedor, l, suya?.CodigoIva ?? pedida.Linea.CodigoIva, pedida.Linea.Descripcion, ct).ConfigureAwait(false);
            if (iva.EsFallo)
            {
                return No(iva.Error);
            }

            completas[i] = DelPedido(l, suya, pedida.Pedido, pedida.Linea, iva.Valor);
        }

        if (sinPedido.Count > 0)
        {
            var directas = await _lineas.PrepararAsync(empresaId, c.Proveedor, c.Moneda, c.Fecha, sinPedido.ConvertAll(s => Comando(s.Pedida)), c.Actual is null ? null : DocumentoDeAntes.De(c.Actual), ct).ConfigureAwait(false);
            if (directas.EsFallo)
            {
                return No(directas.Error);
            }

            foreach (var ((puesto, l, suya), linea) in sinPedido.Zip(directas.Valor.Lineas))
            {
                // Sin precio porque no se sabe: un cero escrito es que viene sin cargo.
                var noSeSabe = l.PrecioUnitario is null && linea.Precio == 0m && (suya is null || suya.SinValorar || suya.ProductoId != linea.ProductoId);
                completas[puesto] = new DatosLineaAlbaran(linea) { SinValorar = l.SinPrecio || noSeSabe };
            }
        }

        return Resultado.Ok(completas.OfType<DatosLineaAlbaran>().ToList());

        static Resultado<List<DatosLineaAlbaran>> No(Error error) => Resultado.Fallo<List<DatosLineaAlbaran>>(error);
    }

    private static LineaPedidoComando Comando(LineaAlbaranCompraComando l) =>
        new(l.Descripcion, l.Cantidad, l.SinPrecio ? 0m : l.PrecioUnitario, l.ProductoId, l.Unidad, l.SinPrecio ? 0m : l.Descuento, l.SinPrecio ? 0m : l.Descuento2, l.ReferenciaProveedor) { Id = l.Id, CodigoIva = l.CodigoIva };

    // Se recibe como se pidió: el artículo, la unidad y lo que ya llevaba en el precio o en el coste son del pedido.
    private static DatosLineaAlbaran DelPedido(LineaAlbaranCompraComando l, LineaAlbaran? suya, PedidoCompra pedido, LineaPedido pedida, string? codigoIva)
    {
        var sinValorar = l.SinPrecio || (l.PrecioUnitario is null && suya is { SinValorar: true });
        var estabaValorada = suya is { SinValorar: false } ? suya : null;
        return new DatosLineaAlbaran(new DatosLineaCompra(pedida.ProductoId, l.Descripcion is { } texto && !string.IsNullOrWhiteSpace(texto) ? texto : suya?.Descripcion ?? pedida.Descripcion, l.Cantidad,
            sinValorar ? 0m : l.PrecioUnitario ?? estabaValorada?.PrecioSinConceptos ?? pedida.PrecioUnitario, pedida.Unidad, pedida.FactorUnidad,
            sinValorar ? 0m : l.Descuento ?? estabaValorada?.Descuento ?? pedida.Descuento, sinValorar ? 0m : l.Descuento2 ?? estabaValorada?.Descuento2 ?? pedida.Descuento2,
            l.ReferenciaProveedor ?? suya?.ReferenciaProveedor ?? pedida.ReferenciaProveedor)
        {
            LineaId = l.Id, NuevoId = l.Id is null ? Guid.NewGuid() : null, CodigoIva = codigoIva, Medidas = suya?.Medidas ?? pedida.Medidas,
            Conceptos = sinValorar ? [] : pedida.Conceptos.Select(c => c with { Heredado = true }).ToList(),
        }, new OrigenDeLinea(pedido.Id, pedida.Id)) { SinValorar = sinValorar };
    }

    private async Task<Resultado<string?>> IvaAsync(Guid empresaId, ProveedorDto? proveedor, LineaAlbaranCompraComando l, string? actual, string descripcion, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(l.CodigoIva) || string.Equals(l.CodigoIva.Trim(), actual, StringComparison.OrdinalIgnoreCase))
        {
            return Resultado.Ok(actual);
        }

        var regla = await _iva.ReglaAsync(empresaId, proveedor, null, ct).ConfigureAwait(false);
        if (regla.EsFallo)
        {
            return Resultado.Fallo<string?>(regla.Error);
        }

        var codigo = await _iva.CodigoAsync(empresaId, regla.Valor, l.CodigoIva, actual, null, descripcion, ct).ConfigureAwait(false);
        return codigo.EsFallo ? Resultado.Fallo<string?>(codigo.Error) : Resultado.Ok<string?>(codigo.Valor);
    }

    /// <summary>Dónde entra cada línea. Si todo entra en el mismo sitio, es el almacén del albarán; si no, cada línea dice el suyo.</summary>
    private async Task<Resultado<(DeMaestro DelAlbaran, IReadOnlyList<DeMaestro> Destinos)>> AlmacenesAsync(ContenidoAlbaran c, IReadOnlyList<DatosLineaAlbaran> lineas, CancellationToken ct)
    {
        var elegido = c.AlmacenId is { } suyo && suyo != Guid.Empty ? suyo : (Guid?)null;
        var pedidos = c.Pedidos.ToDictionary(p => p.Id);
        var ids = lineas.Select((l, i) => c.Lineas[i].AlmacenId is { } propio && propio != Guid.Empty ? propio
            : elegido ?? (c.Actual is null && l.Origen is { } o && pedidos[o.PedidoId] is var p ? p.AlmacenDe(p.Lineas.Single(x => x.Id == o.LineaPedidoId)) : null)).ToList();
        var delAlbaran = ids.Count > 0 && ids.Distinct().Count() == 1 ? ids[0] : elegido ?? (c.Actual is null ? CabeceraDePedidos.Comun(c.Pedidos, p => p.AlmacenId) : null);

        // El que ya tenía, o el que dice su pedido, vale aunque ahora no se pudiera elegir: si no admite entradas, se sabrá al mirar los lotes.
        var conocidos = new Dictionary<Guid, string?>();
        foreach (var (id, nombre) in c.Pedidos.SelectMany(p => p.Lineas.Select(l => (l.AlmacenId, l.AlmacenNombre)).Append((p.AlmacenId, p.AlmacenNombre)))
            .Concat(c.Actual?.Lineas.Select(l => (l.AlmacenId, l.AlmacenNombre)).Append((c.Actual.AlmacenId, c.Actual.AlmacenNombre)) ?? []))
        {
            if (id is { } deAntes)
            {
                conocidos[deAntes] = nombre;
            }
        }

        foreach (var nuevo in ids.Append(delAlbaran).OfType<Guid>().Distinct().Where(id => !conocidos.ContainsKey(id)).ToList())
        {
            var nombre = await _inventario.AlmacenParaPedirAsync(nuevo, ct).ConfigureAwait(false);
            if (nombre.EsFallo)
            {
                return Resultado.Fallo<(DeMaestro, IReadOnlyList<DeMaestro>)>(nombre.Error);
            }

            conocidos[nuevo] = nombre.Valor;
        }

        return Resultado.Ok<(DeMaestro DelAlbaran, IReadOnlyList<DeMaestro> Destinos)>((De(delAlbaran), ids.ConvertAll(De)));

        DeMaestro De(Guid? id) => id is { } x ? new DeMaestro(x, conocidos[x]) : DeMaestro.Ninguno;
    }

    /// <summary>Los lotes de cada línea, comprobados. Las líneas sin artículo no entran en el almacén.</summary>
    private async Task<Resultado<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>> LotesAsync(Guid empresaId, ContenidoAlbaran c, IReadOnlyList<DatosLineaAlbaran> lineas, IReadOnlyList<DeMaestro> destinos, CancellationToken ct)
    {
        var suyas = c.Actual?.Lineas.ToDictionary(l => l.Id) ?? [];
        var resultado = lineas.Select(l => suyas.GetValueOrDefault(l.Linea.SuId)?.Lotes ?? []).ToArray();
        var conArticulo = lineas.Select((l, i) => (l.Linea, Puesto: i)).Where(l => l.Linea.ProductoId is not null).ToList();
        if (!c.ParaGuardar || conArticulo.Count == 0)
        {
            return Resultado.Ok<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>(resultado);
        }

        var preparados = await _inventario.PrepararAsync(empresaId, c.Fecha, conArticulo.ConvertAll(l => new EntradaCompra(l.Linea.ProductoId!.Value, l.Linea.Cantidad, l.Linea.Factor, c.Lineas[l.Puesto].Lotes ?? [], destinos[l.Puesto].Id)
        {
            DeAntes = c.Lineas[l.Puesto].Lotes is null ? resultado[l.Puesto] : [],
        }), c.Actual?.Id, ct).ConfigureAwait(false);
        if (preparados.EsFallo)
        {
            return preparados;
        }

        foreach (var (linea, suyos) in conArticulo.Zip(preparados.Valor))
        {
            resultado[linea.Puesto] = suyos;
        }

        return Resultado.Ok<IReadOnlyList<IReadOnlyList<LoteAlbaran>>>(resultado);
    }

    /// <summary>El plástico de lo recibido: el que decía la ficha del artículo al recibirlo, por cada unidad de stock.</summary>
    private static PlasticoRecibido? Plastico(DatosLineaCompra linea, LineaAlbaran? suya, IReadOnlyDictionary<Guid, PlasticoDeArticulo> plasticos)
    {
        if (suya is not null && suya.ProductoId == linea.ProductoId && suya.Cantidad == linea.Cantidad && suya.FactorUnidad == linea.Factor)
        {
            return suya.Plastico;
        }

        if (linea.ProductoId is not { } id || !plasticos.TryGetValue(id, out var articulo))
        {
            return null;
        }

        var unidades = linea.Cantidad * linea.Factor;
        var p = articulo.Plastico;
        return new PlasticoRecibido(articulo.Nombre, p.Clave, Math.Round(unidades * p.Kg, 6, MidpointRounding.AwayFromZero), Math.Round(unidades * p.KgNoReciclado, 6, MidpointRounding.AwayFromZero), p.Regimen);
    }
}

/// <summary>Lo que un albarán toma de la cabecera de sus pedidos: solo lo que todos dicen igual.</summary>
internal static class CabeceraDePedidos
{
    /// <summary>El valor que tienen todos. El de por defecto si no hay pedidos o no coinciden.</summary>
    public static T? Comun<T>(IReadOnlyList<PedidoCompra> pedidos, Func<PedidoCompra, T?> que) => pedidos.Count > 0 && pedidos.Select(que).Distinct().Count() == 1 ? que(pedidos[0]) : default;

    public static DeMaestro MaestroComun(IReadOnlyList<PedidoCompra> pedidos, Func<PedidoCompra, (Guid? Id, string? Nombre)> que) =>
        Comun<Guid?>(pedidos, p => que(p).Id) is { } id ? new DeMaestro(id, que(pedidos[0]).Nombre) : DeMaestro.Ninguno;
}
