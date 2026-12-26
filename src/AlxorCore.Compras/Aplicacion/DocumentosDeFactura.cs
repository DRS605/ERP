using AlxorCore.Compras.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Compras.Aplicacion;

/// <summary>Los albaranes y pedidos de una factura de compra, con lo que se factura de cada uno.</summary>
/// <param name="DeCada">Los documentos de los que se han tomado las líneas: dicen la moneda. Los pedidos de un albarán no están.</param>
internal sealed record DocumentosDeFactura(IReadOnlyList<AlbaranCompra> Albaranes, IReadOnlyList<PedidoCompra> Pedidos, IReadOnlyList<IDocumentoConMoneda> DeCada, IReadOnlyList<LineaFacturaCompraComando> Lineas,
    Guid? ProveedorId, string? ProveedorTexto)
{
    public IReadOnlyDictionary<Guid, IReadOnlyList<LineaDeAlbaranAFacturar>> DeAlbaran { get; init; } = new Dictionary<Guid, IReadOnlyList<LineaDeAlbaranAFacturar>>();

    public IReadOnlyDictionary<Guid, IReadOnlyList<LineaAFacturarCompra>> DePedido { get; init; } = new Dictionary<Guid, IReadOnlyList<LineaAFacturarCompra>>();

    /// <summary>De cada documento, sus conceptos adicionales con el importe que trae la factura.</summary>
    public IReadOnlyDictionary<Guid, IReadOnlyList<ConceptoAFacturarCompra>> Conceptos { get; init; } = new Dictionary<Guid, IReadOnlyList<ConceptoAFacturarCompra>>();

    /// <summary>La forma de pago de sus pedidos, si es la misma en todos.</summary>
    public Guid? FormaPagoId => Pedidos.Select(p => p.FormaPagoId).Distinct().ToList() is [{ } unica] ? unica : null;

    public Guid? CentroCosteId => Pedidos.Select(p => p.CentroCosteId).Distinct().ToList() is [{ } unico] ? unico : null;

    /// <summary>Anota en cada documento lo que le ha facturado una factura ya registrada.</summary>
    public Resultado Facturar(Guid gastoId)
    {
        // Primero los albaranes: si se factura algo que se había devuelto, su pedido vuelve a esperarlo.
        foreach (var albaran in Albaranes)
        {
            var (lineas, conceptos) = (DeAlbaran.GetValueOrDefault(albaran.Id) ?? [], Conceptos.GetValueOrDefault(albaran.Id) ?? []);
            if (lineas.Count + conceptos.Count > 0 && PedidosDeAlbaranCompra.Cambiar(albaran, Pedidos, () => albaran.Facturar(gastoId, lineas, conceptos)) is { EsFallo: true } no)
            {
                return no;
            }
        }

        foreach (var pedido in Pedidos)
        {
            var (lineas, conceptos) = (DePedido.GetValueOrDefault(pedido.Id) ?? [], Conceptos.GetValueOrDefault(pedido.Id) ?? []);
            if (lineas.Count + conceptos.Count > 0 && pedido.Facturar(gastoId, lineas, conceptos) is { EsFallo: true } no)
            {
                return no;
            }
        }

        return Resultado.Ok();
    }
}

/// <summary>
/// Comprueba de qué albaranes y pedidos vienen las líneas de una factura de compra y completa las que no lo dicen todo con lo de su documento. Lo recibido se factura desde su
/// albarán, con el precio que trae la factura; lo no recibido, desde el pedido. Todo ha de ser del mismo proveedor.
/// </summary>
public sealed class OrigenesDeFacturaCompra
{
    private readonly IRepositorioAlbaranes _albaranes;
    private readonly IRepositorioPedidos _pedidos;

    public OrigenesDeFacturaCompra(IRepositorioAlbaranes albaranes, IRepositorioPedidos pedidos) => (_albaranes, _pedidos) = (albaranes, pedidos);

    internal static bool ConOrigen(LineaFacturaCompraComando l) => l.LineaAlbaranId is not null || l.LineaPedidoId is not null || l.ConceptoId is not null;

    internal static decimal ImporteDe(LineaFacturaCompraComando l) => l.Importe ?? Redondeo.Dos(l.Cantidad * l.PrecioUnitario * (1m - (l.Descuento / 100m)) * (1m - (l.Descuento2 / 100m)));

    /// <param name="proveedorId">El de la factura. Null = el de los documentos.</param>
    /// <param name="sinPrecio">Admite lo que se recibió sin precio: se le pondrá en la factura.</param>
    internal async Task<Resultado<DocumentosDeFactura>> ResolverAsync(Guid empresaId, Guid? proveedorId, IReadOnlyList<LineaFacturaCompraComando> lineas, CancellationToken ct, bool sinPrecio = false)
    {
        var deAlbaran = lineas.Select(l => l.LineaAlbaranId).OfType<Guid>().Distinct().ToList();
        var conceptos = lineas.Where(l => l.LineaAlbaranId is null).Select(l => l.ConceptoId).OfType<Guid>().Distinct().ToList();
        var albaranes = deAlbaran.Count + conceptos.Count == 0 ? [] : await _albaranes.DeLineasAsync(empresaId, deAlbaran, conceptos, ct).ConfigureAwait(false);
        var suyas = albaranes.SelectMany(a => a.Lineas.Select(l => (Albaran: a, Linea: l))).ToDictionary(x => x.Linea.Id);
        var dePedido = lineas.Where(l => l.LineaAlbaranId is null && l.ConceptoId is null).Select(l => l.LineaPedidoId)
            .Concat(deAlbaran.Select(id => suyas.TryGetValue(id, out var x) ? x.Linea.LineaPedidoId : null)).OfType<Guid>().Distinct().ToList();
        var pedidos = dePedido.Count + conceptos.Count == 0 ? [] : await _pedidos.DeLineasYConceptosAsync(empresaId, dePedido, conceptos, ct).ConfigureAwait(false);
        var directos = lineas.Where(l => l.LineaAlbaranId is null && l.ConceptoId is null).Select(l => l.LineaPedidoId).OfType<Guid>().ToHashSet();
        var entregas = directos.Count == 0 ? [] : await _albaranes.DePedidosAsync(empresaId, pedidos.Where(p => p.Lineas.Any(l => directos.Contains(l.Id))).Select(p => p.Id).ToList(), ct).ConfigureAwait(false);
        var hecho = new Preparacion(albaranes, pedidos, suyas, entregas, sinPrecio);
        foreach (var l in lineas)
        {
            if (hecho.Anadir(l) is { } noVale)
            {
                return Resultado.Fallo<DocumentosDeFactura>(noVale);
            }
        }

        return (hecho.LoRecibidoVaDesdeSuAlbaran() ?? hecho.NoCabeEnSuPedido() ?? hecho.OtroProveedor(proveedorId)) is { } error ? Resultado.Fallo<DocumentosDeFactura>(error) : Resultado.Ok(hecho.Terminar(proveedorId));
    }

    /// <param name="entregas">Todos los albaranes de los pedidos de los que se factura algo directamente.</param>
    private sealed class Preparacion(IReadOnlyList<AlbaranCompra> albaranes, IReadOnlyList<PedidoCompra> pedidos, IReadOnlyDictionary<Guid, (AlbaranCompra Albaran, LineaAlbaran Linea)> suyas, IReadOnlyList<AlbaranCompra> entregas, bool sinPrecio)
    {
        private readonly Dictionary<Guid, (PedidoCompra Pedido, LineaPedido Linea)> _pedidas = pedidos.SelectMany(p => p.Lineas.Select(l => (Pedido: p, Linea: l))).ToDictionary(x => x.Linea.Id);
        private readonly Dictionary<Guid, decimal> _deAlbaran = [];
        private readonly Dictionary<Guid, decimal> _dePedido = [];
        private readonly Dictionary<Guid, ConceptoAFacturarCompra> _conceptos = [];
        private readonly List<LineaFacturaCompraComando> _lineas = [];
        private readonly List<IDocumentoConMoneda> _deCada = [];

        public Error? Anadir(LineaFacturaCompraComando l) =>
            !ConOrigen(l) ? Suelta(l) : l.Suplido ? Error.Validacion("gasto.suplido_con_origen", "Un suplido no puede venir de un albarán ni de un pedido.")
            : l.LineaAlbaranId is { } deAlbaran ? DeAlbaran(l, deAlbaran) : l.ConceptoId is { } concepto ? DeConcepto(l, concepto) : DePedido(l, l.LineaPedidoId!.Value);

        private Error? Suelta(LineaFacturaCompraComando l)
        {
            _lineas.Add(l);
            return null;
        }

        private Error? DeAlbaran(LineaFacturaCompraComando l, Guid id)
        {
            if (!suyas.TryGetValue(id, out var x))
            {
                return Error.Validacion("albaran.linea_desconocida", "Una de las líneas no pertenece a ningún albarán de compra de la empresa.");
            }

            var (albaran, linea) = x;
            var antes = _deAlbaran.GetValueOrDefault(id);
            if ((albaran.Estado is EstadoAlbaranCompra.Anulado or EstadoAlbaranCompra.SinFactura ? albaran.PuedeCambiarse().Error : null) is { } noAdmite)
            {
                return noAdmite;
            }

            if (linea.SinValorar && !sinPrecio)
            {
                return Error.Conflicto("albaran.sin_valorar", $"«{linea.Descripcion}» no tiene precio en el albarán {albaran.NumeroCompleto}: indícalo antes de facturarlo.");
            }

            if (NoCabe(l, linea.SinFacturar - antes, linea.Descripcion, linea.Unidad, $"el albarán {albaran.NumeroCompleto}") is { } noCabe)
            {
                return noCabe;
            }

            _deAlbaran[id] = antes + l.Cantidad;
            Viene(albaran);
            _lineas.Add(DeSuDocumento(l, linea) with
            {
                Origen = new OrigenLineaGasto(albaran.Id, linea.Id, linea.PedidoId, linea.LineaPedidoId, null, albaran.NumeroCompleto), BaseReconocida = albaran.Reconocido(linea, l.Cantidad, antes),
            });
            return null;
        }

        private Error? DePedido(LineaFacturaCompraComando l, Guid id)
        {
            if (!_pedidas.TryGetValue(id, out var x))
            {
                return Error.Validacion("pedido.linea_desconocida", "Una de las líneas no pertenece a ningún pedido de compra de la empresa.");
            }

            var (pedido, linea) = x;
            if (!SeFactura(pedido))
            {
                return NoConfirmado(pedido);
            }

            if (NoCabe(l, linea.PendienteFacturar - _dePedido.GetValueOrDefault(id), linea.Descripcion, linea.Unidad, $"el pedido {pedido.NumeroCompleto}") is { } noCabe)
            {
                return noCabe;
            }

            _dePedido[id] = _dePedido.GetValueOrDefault(id) + l.Cantidad;
            Viene(pedido);
            _lineas.Add(DeSuDocumento(l, linea) with { Origen = new OrigenLineaGasto(null, null, pedido.Id, linea.Id, null, pedido.NumeroCompleto), BaseReconocida = 0m });
            return null;
        }

        private static bool SeFactura(PedidoCompra pedido) => pedido.Estado is EstadoPedido.Confirmado or EstadoPedido.Recibido or EstadoPedido.Facturado;

        private static Error NoConfirmado(PedidoCompra pedido) => Error.Conflicto("pedido.no_confirmado", $"El pedido {pedido.NumeroCompleto} no está confirmado: no se puede facturar.");

        /// <summary>Lo que se factura de cada línea de un pedido, desde sus albaranes y directamente.</summary>
        public Error? NoCabeEnSuPedido()
        {
            foreach (var (id, (pedido, linea)) in _pedidas)
            {
                var recibido = _deAlbaran.Where(a => suyas[a.Key].Linea.LineaPedidoId == id).Select(a => (suyas[a.Key].Linea, Cantidad: a.Value)).ToList();
                var cantidad = _dePedido.GetValueOrDefault(id) + recibido.Sum(r => r.Cantidad);

                // Lo devuelto que el proveedor factura vuelve a esperarse.
                var pendiente = linea.PendienteFacturar + recibido.Sum(r => Math.Max(0m, r.Cantidad - r.Linea.PendienteFacturar));
                if (cantidad > 0m && (!SeFactura(pedido) || cantidad > pendiente))
                {
                    return !SeFactura(pedido) ? NoConfirmado(pedido)
                        : Error.Conflicto("gasto.cantidad_superada", $"«{linea.Descripcion}»: en el pedido {pedido.NumeroCompleto} quedan {ConUnidad(pendiente, linea.Unidad)} por facturar, y la factura trae {cantidad.EnEspanol()}.");
                }
            }

            return null;
        }

        private Error? DeConcepto(LineaFacturaCompraComando l, Guid id)
        {
            var (albaran, pedido) = (albaranes.FirstOrDefault(a => a.Conceptos.Any(c => c.Id == id)), pedidos.FirstOrDefault(p => p.Conceptos.Any(c => c.Id == id)));
            if ((albaran?.Conceptos ?? pedido?.Conceptos)?.First(c => c.Id == id) is not { Destino: DestinoCargo.Aparte } concepto)
            {
                return Error.Validacion("pedido.concepto_desconocido", "Uno de los conceptos adicionales no pertenece a ningún albarán ni pedido de compra de la empresa.");
            }

            var numero = albaran?.NumeroCompleto ?? pedido!.NumeroCompleto;
            if (albaran?.Estado is EstadoAlbaranCompra.Anulado or EstadoAlbaranCompra.SinFactura)
            {
                return albaran.PuedeCambiarse().Error;
            }

            if (pedido is not null && !SeFactura(pedido))
            {
                return NoConfirmado(pedido);
            }

            if (concepto.Calculo == CalculoCargo.Importe && (albaran?.ConceptoFacturado(id) ?? pedido!.ConceptoFacturado(id)))
            {
                return Error.Conflicto("pedido.concepto_facturado", $"«{concepto.Concepto}», de {numero}, ya está facturado.");
            }

            // Los de importe fijo se cobran una vez; los demás van con su mercancía, que puede estar en la factura en varias partes.
            var anterior = _conceptos.GetValueOrDefault(id)?.Calculado;
            if (anterior is not null && concepto.Calculo == CalculoCargo.Importe)
            {
                return Error.Validacion("pedido.concepto_repetido", $"«{concepto.Concepto}», de {numero}, está dos veces en la factura.");
            }

            // En el documento queda anotado lo que trae la factura, que puede no ser lo calculado.
            var importe = ImporteDe(l) + (anterior?.Importe ?? 0m);
            var entero = anterior is null && importe == Redondeo.Dos(l.Cantidad * l.PrecioUnitario);
            _conceptos[id] = new ConceptoAFacturarCompra(concepto, new CargoAparte(concepto.Datos(), entero ? l.Cantidad : 1m, entero ? l.PrecioUnitario : importe) { Orden = concepto.Orden });
            Viene(albaran is null ? pedido! : albaran);
            var articulo = concepto is { CuentaContable: null, LineaId: { } suya } ? albaran?.Lineas.FirstOrDefault(x => x.Id == suya)?.ProductoId ?? pedido?.Lineas.FirstOrDefault(x => x.Id == suya)?.ProductoId : null;
            _lineas.Add(l with
            {
                Descripcion = Texto(l.Descripcion) ?? concepto.Concepto, CodigoIva = Texto(l.CodigoIva) ?? concepto.CodigoIva, Cuenta = Texto(l.Cuenta) ?? concepto.CuentaContable, ProductoId = articulo, BaseReconocida = 0m,
                Origen = new OrigenLineaGasto(albaran?.Id, null, pedido?.Id, albaran is null ? concepto.LineaId : null, id, numero),
            });
            return null;
        }

        /// <summary>Del pedido solo se factura directamente lo que no se ha recibido: lo recibido tiene su albarán, que ha de saberlo.</summary>
        public Error? LoRecibidoVaDesdeSuAlbaran()
        {
            foreach (var id in _dePedido.Keys)
            {
                var falta = entregas.Where(a => a.Estado is not (EstadoAlbaranCompra.Anulado or EstadoAlbaranCompra.SinFactura))
                    .SelectMany(a => a.Lineas.Where(l => l.LineaPedidoId == id).Select(l => (Albaran: a, Linea: l, Queda: l.PendienteFacturar - _deAlbaran.GetValueOrDefault(l.Id)))).FirstOrDefault(x => x.Queda > 0m);
                if (falta.Albaran is { } albaran)
                {
                    return Error.Conflicto("pedido.recibido_sin_facturar",
                        $"«{falta.Linea.Descripcion}» tiene {ConUnidad(falta.Queda, falta.Linea.Unidad)} sin facturar en el albarán {albaran.NumeroCompleto}: inclúyelas en la factura antes que lo no recibido del pedido {_pedidas[id].Pedido.NumeroCompleto}.");
                }
            }

            return null;
        }

        private static string ConUnidad(decimal cantidad, string? unidad) => string.IsNullOrWhiteSpace(unidad) ? cantidad.EnEspanol() : $"{cantidad.EnEspanol()} {unidad}";

        public Error? OtroProveedor(Guid? indicado)
        {
            var documentos = Documentos();
            var ids = documentos.Select(d => d.ProveedorId).Append(indicado is { } i && i != Guid.Empty ? i : null).OfType<Guid>().Distinct().ToList();
            var sinFicha = documentos.Where(d => d.ProveedorId is null).Select(d => d.Nombre.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            return ids.Count > 1 || (ids.Count == 0 && sinFicha.Count > 1)
                ? Error.Conflicto("gasto.varios_proveedores", $"Una factura es de un solo proveedor, y estos documentos son de otro: {string.Join(", ", documentos.Select(d => $"{d.Numero} ({d.Nombre})").Distinct())}.")
                : null;
        }

        public DocumentosDeFactura Terminar(Guid? proveedorId)
        {
            var documentos = Documentos();
            var recibido = _deAlbaran.Select(a => new LineaDeAlbaranAFacturar(suyas[a.Key].Linea, a.Value)).ToList();
            var dePedido = recibido.Select(r => r.Linea.LineaPedidoId).OfType<Guid>().Concat(_dePedido.Keys).Distinct().Where(_pedidas.ContainsKey).Select(id =>
            {
                var suyo = recibido.Where(r => r.Linea.LineaPedidoId == id).ToList();
                var cantidad = suyo.Sum(r => r.Cantidad);
                return (_pedidas[id].Pedido.Id, Linea: new LineaAFacturarCompra(_pedidas[id].Linea, cantidad + _dePedido.GetValueOrDefault(id), cantidad) { Recibido = suyo });
            }).ToLookup(x => x.Id, x => x.Linea);
            return new DocumentosDeFactura(albaranes, pedidos, _deCada, _lineas, proveedorId is { } p && p != Guid.Empty ? p : documentos.Select(d => d.ProveedorId).FirstOrDefault(x => x is not null), documentos.Select(d => d.Nombre).FirstOrDefault())
            {
                DeAlbaran = recibido.ToLookup(r => suyas[r.Linea.Id].Albaran.Id).ToDictionary(g => g.Key, g => (IReadOnlyList<LineaDeAlbaranAFacturar>)g.ToList()),
                DePedido = dePedido.ToDictionary(g => g.Key, g => (IReadOnlyList<LineaAFacturarCompra>)g.ToList()),
                Conceptos = _conceptos.ToLookup(c => albaranes.FirstOrDefault(a => a.Conceptos.Any(x => x.Id == c.Key))?.Id ?? pedidos.First(x => x.Conceptos.Any(y => y.Id == c.Key)).Id, c => c.Value)
                    .ToDictionary(g => g.Key, g => (IReadOnlyList<ConceptoAFacturarCompra>)g.ToList()),
            };
        }

        private List<(string Numero, Guid? ProveedorId, string Nombre)> Documentos() => _deCada.Select(d => d switch
        {
            AlbaranCompra a => (a.NumeroCompleto, a.ProveedorId, a.ProveedorTexto),
            PedidoCompra p => (p.NumeroCompleto, p.ProveedorId, p.ProveedorTexto),
            _ => (d.NumeroCompleto, null, string.Empty),
        }).ToList();

        private void Viene(IDocumentoConMoneda documento)
        {
            if (!_deCada.Contains(documento))
            {
                _deCada.Add(documento);
            }
        }

        private static Error? NoCabe(LineaFacturaCompraComando l, decimal pendiente, string descripcion, string? unidad, string donde) =>
            l.Cantidad <= 0m ? Error.Validacion("gasto.cantidad_no_valida", $"«{descripcion}»: la cantidad que se factura de {donde} ha de ser mayor que cero.")
            : l.Cantidad > pendiente ? Error.Conflicto("gasto.cantidad_superada", $"«{descripcion}»: en {donde} quedan {ConUnidad(pendiente, unidad)} por facturar, y la factura trae {l.Cantidad.EnEspanol()}.")
            : null;

        // El artículo y su unidad son los del documento: con otros, la cantidad no diría lo mismo.
        private static LineaFacturaCompraComando DeSuDocumento(LineaFacturaCompraComando l, LineaDeCompra suya) => l with
        {
            ProductoId = suya.ProductoId, Unidad = suya.Unidad, Descripcion = Texto(l.Descripcion) ?? suya.Descripcion, ReferenciaProveedor = Texto(l.ReferenciaProveedor) ?? suya.ReferenciaProveedor,
            CodigoIva = Texto(l.CodigoIva) ?? suya.CodigoIva,
        };

        private static string? Texto(string? t) => string.IsNullOrWhiteSpace(t) ? null : t;
    }
}
