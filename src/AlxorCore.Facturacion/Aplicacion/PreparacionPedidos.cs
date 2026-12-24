using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Lo que un pedido toma de los presupuestos: lo que les queda, lo que se anota en ellos y con qué documento se cobran sus cargos de importe fijo.</summary>
public sealed class PresupuestosEnPedidos
{
    private readonly IRepositorioPresupuestos _presupuestos;
    private readonly IReloj _reloj;
    private readonly IAvisosPeticion _avisos;

    public PresupuestosEnPedidos(IRepositorioPresupuestos presupuestos, IReloj reloj, IAvisosPeticion avisos)
    {
        _presupuestos = presupuestos;
        _reloj = reloj;
        _avisos = avisos;
    }

    /// <summary>Lo que se puede recuperar de los presupuestos de un cliente, los más antiguos primero.</summary>
    /// <param name="habitual">Lo que propone uno anterior a que llevaran cabecera.</param>
    /// <param name="papel">Los que se le hicieron a él, o los que se le facturan.</param>
    internal async Task<IReadOnlyList<DocumentoRecuperable>> RecuperablesAsync(Guid empresaId, Guid clienteId, PapelCliente papel, PropuestaCabecera habitual, CancellationToken ct) =>
        (await _presupuestos.ListarRecuperablesAsync(empresaId, clienteId, papel, ct).ConfigureAwait(false)).Select(p =>
        {
            var c = p.Cabecera ?? EdicionPresupuestos.DeSuFicha(habitual);
            return new DocumentoRecuperable(p.Id, "Presupuesto", p.NumeroCompleto, p.Fecha, p.Validez, p.Total, c.ComercialId, c.AlmacenId, c.DireccionEnvio, c.Incoterm, c.TransportistaId, c.Portes,
                c.CentroCosteId, c.Observaciones, p.Lineas.Where(l => l.Pendiente > 0m).Select(l => new LineaRecuperable(l.Id, l.ProductoId, l.Descripcion, l.Cantidad, l.CantidadServida + l.CantidadPedida, l.Pendiente,
                    l.PrecioUnitario, l.PorcentajeDescuento, l.CodigoIva, l.ReferenciaCliente, l.Kit is not null)).ToList(), null, c.Referencia, c.FormaPagoId)
            {
                AtencionDe = c.AtencionDe,
                NotasInternas = c.NotasInternas,
                Cliente = new ClientePagador(p.ClienteId, p.ClienteNombre),
                FacturarA = DocumentoRecuperable.OtroPagador(p),
                Divisa = p.Divisa,
                Cambio = p.Moneda.PorEuro,
                CambioPactado = p.CambioPactado,
                Cargos = CargoVentaDto.De(PorPasar(p).Select(x => (x.Id, x.Orden, x.Datos(), x.PorcentajeIva)), [], []),
            };
        }).ToList();

    /// <summary>Los cargos y abonos aparte que han de llevar los pedidos que salen de él: los de importe fijo, solo el primero. Los de una línea, el que la lleve.</summary>
    internal static IReadOnlyList<LineaCargoVenta> PorPasar(Presupuesto presupuesto) =>
        presupuesto.Cargos.Where(c => c.Datos().VaAparte && !(c.SeCobraUnaVez && presupuesto.Cobrado(c))).ToList();

    /// <summary>Los que pasan a las líneas del pedido que se recuperan ahora de él. Si de una línea salen varias, los de importe fijo van en la primera.</summary>
    /// <param name="recuperadas">De qué línea del presupuesto sale cada una de las nuevas.</param>
    internal static IEnumerable<DatosCargo> PorPasar(Presupuesto presupuesto, IReadOnlyList<(Guid Id, Guid DeQue)> recuperadas) => PorPasar(presupuesto).SelectMany(c =>
        c.LineaId is not { } suya ? [c.Datos()] : recuperadas.Where(l => l.DeQue == suya).Take(c.SeCobraUnaVez ? 1 : int.MaxValue).Select(l => c.Datos() with { LineaId = l.Id }));

    /// <summary>Los de las líneas que se recuperan, que han de ser del cliente, y los que el pedido ya tenía.</summary>
    internal async Task<Resultado<IReadOnlyDictionary<Guid, Presupuesto>>> CargarAsync(Guid empresaId, Guid clienteId, IEnumerable<LineaPedidoVentaComando> nuevas, PedidoVenta? actual, CancellationToken ct)
    {
        var suyos = nuevas.Where(l => l.LineaPresupuestoId is not null).Select(l => l.PresupuestoId ?? Guid.Empty).Distinct().ToList();
        var todos = suyos.Union(actual?.PresupuestoIds ?? []).ToList();

        // En el orden de las líneas: lo que digan varios lo pone el primero.
        var presupuestos = (await _presupuestos.ListarPorIdsAsync(empresaId, todos, ct).ConfigureAwait(false)).OrderBy(p => todos.IndexOf(p.Id)).ToDictionary(p => p.Id);
        foreach (var id in suyos)
        {
            if (!presupuestos.TryGetValue(id, out var p))
            {
                return Fallo(Error.NoEncontrado("presupuesto.no_encontrado", "No se encontró el presupuesto."));
            }

            if (p.ClienteId != clienteId)
            {
                return Fallo(Error.Validacion("pedidoventa.otro_cliente", $"El presupuesto {p.NumeroCompleto} es de {p.ClienteNombre}: un pedido es de un solo cliente."));
            }

            if (p.PuedePedirse() is { EsFallo: true } no)
            {
                return Fallo(no.Error);
            }
        }

        return Resultado.Ok<IReadOnlyDictionary<Guid, Presupuesto>>(presupuestos);

        static Resultado<IReadOnlyDictionary<Guid, Presupuesto>> Fallo(Error error) => Resultado.Fallo<IReadOnlyDictionary<Guid, Presupuesto>>(error);
    }

    /// <summary>Cuánto toma cada línea del pedido de la del presupuesto de la que sale: lo que pide, sin pasar de lo que quedaba. Lo que ya tomaba el pedido cuenta como si quedara.</summary>
    /// <param name="lineas">De cada línea, de qué presupuesto sale y cuánto se pide. Null = de ninguno.</param>
    internal static IReadOnlyList<LineaDePresupuesto?> Repartir(IReadOnlyList<LineaDePresupuesto?> lineas, PedidoVenta? actual, IReadOnlyDictionary<Guid, Presupuesto> presupuestos)
    {
        var quedan = presupuestos.Values.SelectMany(p => p.Lineas).ToDictionary(l => l.Id, l => l.Pendiente);
        foreach (var tenia in actual?.Tomado() ?? [])
        {
            quedan[tenia.LineaId] = quedan.GetValueOrDefault(tenia.LineaId) + tenia.Cantidad;
        }

        return lineas.Select(l =>
        {
            if (l is null)
            {
                return null;
            }

            var toma = Math.Clamp(l.Cantidad, 0m, quedan.GetValueOrDefault(l.LineaId));
            quedan[l.LineaId] = quedan.GetValueOrDefault(l.LineaId) - toma;
            return l with { Cantidad = toma };
        }).ToList();
    }

    /// <summary>Anota en los presupuestos lo que el pedido toma ahora de ellos y si lleva sus cargos de importe fijo.</summary>
    /// <param name="tomaba">Lo que tomaba. Vacío si es nuevo.</param>
    internal Resultado Anotar(PedidoVenta pedido, IReadOnlyList<LineaDePresupuesto> tomaba, IEnumerable<Presupuesto> presupuestos)
    {
        var toma = pedido.Tomado();
        foreach (var p in presupuestos)
        {
            var cambios = toma.Where(l => l.PresupuestoId == p.Id).Select(l => (l.LineaId, l.Cantidad)).Concat(tomaba.Where(l => l.PresupuestoId == p.Id).Select(l => (l.LineaId, Cantidad: -l.Cantidad)))
                .GroupBy(l => l.LineaId).Select(g => (LineaId: g.Key, Cantidad: g.Sum(l => l.Cantidad))).ToList();
            var deMas = cambios.FindAll(c => c.Cantidad > 0m);
            if (deMas.Count > 0)
            {
                var caducado = p.Caducado(_reloj.Hoy);
                if (p.RegistrarPedido(deMas) is { EsFallo: true } no)
                {
                    return no;
                }

                if (caducado)
                {
                    _avisos.Avisar(DecidirPresupuesto.Caduco(p));
                }
            }

            p.DeshacerPedido(cambios.FindAll(c => c.Cantidad < 0m).ConvertAll(c => (c.LineaId, -c.Cantidad)));
            var (losDeTodo, deLinea) = LlevaLosFijos(pedido, p);
            p.CargosFijosEnPedido(pedido.Id, losDeTodo, deLinea);
        }

        return Resultado.Ok();
    }

    /// <summary>¿Se cobran con el pedido los de importe fijo del presupuesto? Si le ha quitado todos, siguen por cobrar; si se ha cancelado sin entregar nada, también.</summary>
    /// <returns>Si lleva los de todo el presupuesto y cuáles de los que son de una línea.</returns>
    private static (bool LosDeTodo, IReadOnlySet<Guid> DeLinea) LlevaLosFijos(PedidoVenta pedido, Presupuesto presupuesto)
    {
        if (!pedido.PresupuestoIds.Contains(presupuesto.Id) || (pedido.Estado is EstadoPedidoVenta.Cancelado && pedido.Lineas.All(l => l is { CantidadServida: 0m, CantidadFacturada: 0m })))
        {
            return (false, new HashSet<Guid>());
        }

        var suyos = pedido.Cargos.Where(c => c.SeCobraUnaVez).ToList();
        var deQue = pedido.Lineas.Where(l => l.LineaPresupuestoId is not null).ToDictionary(l => l.Id, l => l.LineaPresupuestoId!.Value);
        var lleva = presupuesto.Cargos.Where(c => c.SeCobraUnaVez && suyos.Exists(s => string.Equals(s.Concepto, c.Concepto, StringComparison.OrdinalIgnoreCase)
            && (c.LineaId is { } linea ? s.LineaId is { } enPedido && deQue.GetValueOrDefault(enPedido) == linea : s.LineaId is null))).ToList();
        return (lleva.Exists(c => c.LineaId is null), lleva.Where(c => c.LineaId is not null).Select(c => c.Id).ToHashSet());
    }

    /// <summary>Lo que toman ahora de sus presupuestos los pedidos cancelados. Hay que mirarlo antes de que vuelva algo de lo que se habían llevado: ya no se va a entregar y vuelve a su presupuesto.</summary>
    internal static IReadOnlyList<(PedidoVenta Pedido, IReadOnlyList<LineaDePresupuesto> Tomaba)> DeCancelados(IEnumerable<PedidoVenta> pedidos) =>
        pedidos.Where(p => p.Estado is EstadoPedidoVenta.Cancelado && p.PresupuestoIds.Count > 0).Select(p => (p, p.Tomado())).ToList();

    /// <summary>Devuelve a sus presupuestos lo que unos pedidos han dejado de tomar.</summary>
    internal async Task DevolverAsync(Guid empresaId, IReadOnlyList<(PedidoVenta Pedido, IReadOnlyList<LineaDePresupuesto> Tomaba)> pedidos, CancellationToken ct)
    {
        var presupuestos = await _presupuestos.ListarPorIdsAsync(empresaId, pedidos.SelectMany(p => p.Pedido.PresupuestoIds).Distinct().ToList(), ct).ConfigureAwait(false);
        foreach (var (pedido, tomaba) in pedidos)
        {
            Anotar(pedido, tomaba, presupuestos.Where(p => pedido.PresupuestoIds.Contains(p.Id)));
        }
    }
}

/// <summary>Las líneas de un pedido como han de quedar, sus cargos y abonos y los presupuestos de los que sale.</summary>
/// <param name="Pagador">A quién se factura.</param>
/// <param name="Moneda">En la que van sus precios y sus cargos.</param>
/// <param name="Cargos">Null = los que tiene.</param>
/// <param name="Presupuestos">Los de las líneas que se recuperan ahora y los de las que ya tenía.</param>
internal sealed record PedidoPreparado(Pagador Pagador, MonedaDocumento Moneda, IReadOnlyList<LineaDePedido> Lineas, IReadOnlyList<DatosCargo>? Cargos, IReadOnlyList<Presupuesto> Presupuestos);

/// <summary>Las líneas de un pedido nuevo o cambiado, con su precio, su IVA y los cargos y abonos que van dentro.</summary>
public sealed class PreparacionPedidos
{
    private readonly PresupuestosEnPedidos _presupuestos;
    private readonly PagadoresDeVenta _pagadores;
    private readonly MonedasDeVenta _monedas;
    private readonly IConsultaProductos _productos;
    private readonly IIvaPorClase _ivaPorClase;
    private readonly LineasDeVenta _lineasDeVenta;
    private readonly CargosDeVenta _cargos;
    private readonly IAvisosPeticion _avisos;

    public PreparacionPedidos(PresupuestosEnPedidos presupuestos, PagadoresDeVenta pagadores, MonedasDeVenta monedas, IConsultaProductos productos, IIvaPorClase ivaPorClase, LineasDeVenta lineasDeVenta, CargosDeVenta cargos, IAvisosPeticion avisos)
    {
        _presupuestos = presupuestos;
        _pagadores = pagadores;
        _monedas = monedas;
        _productos = productos;
        _ivaPorClase = ivaPorClase;
        _lineasDeVenta = lineasDeVenta;
        _cargos = cargos;
        _avisos = avisos;
    }

    /// <summary>Lo que ya decía de una línea el pedido o el presupuesto del que se recupera.</summary>
    private sealed record LineaSuya(Guid? ProductoId, string Descripcion, decimal Precio, decimal Descuento, string CodigoIva, InstantaneaDeLinea Instantanea);

    /// <param name="cliente">Null si ya no existe: solo puede ser el de un pedido que ya estaba.</param>
    /// <param name="elegido">A quién se quiere facturar. Null = no se dice.</param>
    /// <param name="moneda">En qué moneda se quiere y a qué cambio.</param>
    /// <param name="cargos">Null = los que tiene. En los dos casos, con los de los presupuestos que se recuperan ahora.</param>
    /// <param name="actual">El pedido que se cambia. Null si es nuevo.</param>
    /// <param name="deSiempre">Con los que la empresa mete siempre en el precio o en el coste. Solo en uno nuevo.</param>
    internal async Task<Resultado<PedidoPreparado>> LineasAsync(Guid empresaId, Guid clienteId, ClienteDto? cliente, Guid? elegido, MonedaPedida moneda, DateOnly fecha, IReadOnlyList<LineaPedidoVentaComando> pedidas,
        IReadOnlyList<CargoComando>? cargos, PedidoVenta? actual, bool deSiempre, CancellationToken ct)
    {
        var suyas = actual?.Lineas.ToDictionary(l => l.Id) ?? [];
        if (pedidas.Any(l => l.Id is { } id && !suyas.ContainsKey(id)))
        {
            return Fallo(Error.Validacion("pedidoventa.linea_desconocida", "Una de las líneas no es de este pedido."));
        }

        var cargados = await _presupuestos.CargarAsync(empresaId, clienteId, pedidas.Where(l => l.Id is null), actual, ct).ConfigureAwait(false);
        if (cargados.EsFallo)
        {
            return Fallo(cargados.Error);
        }

        // Con otro artículo es como si fuera nueva: solo conserva su sitio.
        var presupuestos = cargados.Valor;
        var anteriores = pedidas.Select(l => l.Id is { } id && suyas[id] is var x && (l.ProductoId is null || l.ProductoId == x.ProductoId) ? x : null).ToList();
        var recuperadas = pedidas.Select(l => l is { Id: null, PresupuestoId: { } suyo, LineaPresupuestoId: { } id } ? presupuestos[suyo].Lineas.FirstOrDefault(x => x.Id == id) : null).ToList();
        for (var i = 0; i < pedidas.Count; i++)
        {
            if (pedidas[i] is not { Id: null, LineaPresupuestoId: not null })
            {
                continue;
            }

            if (recuperadas[i] is not { } de)
            {
                return Fallo(Error.Validacion("presupuesto.linea_desconocida", $"Una de las líneas no es del presupuesto {presupuestos[pedidas[i].PresupuestoId!.Value].NumeroCompleto}."));
            }

            if (de.Pendiente <= 0m)
            {
                return Fallo(Error.Conflicto("presupuesto.nada_pendiente", $"«{de.Descripcion}» no tiene cantidad pendiente en el presupuesto {presupuestos[pedidas[i].PresupuestoId!.Value].NumeroCompleto}."));
            }
        }

        if (await ArticuloEnDocumento.ComprobarVentaAsync(_productos, pedidas.Where((_, i) => anteriores[i] is null && recuperadas[i] is null).Select(l => l.ProductoId), ct).ConfigureAwait(false) is { } noSeVende)
        {
            return Fallo(noSeVende);
        }

        // El IVA es el de quien lo paga. Si no es el mismo para el que se hizo, puede no ir igual: exento, intracomunitario...
        var recuperados = pedidas.Select((l, i) => recuperadas[i] is null ? null : l.PresupuestoId).OfType<Guid>().Distinct().Select(id => presupuestos[id]).ToList();
        var aQuien = await _pagadores.ResolverAsync(DocumentoConCabecera.Pedido, clienteId, cliente, elegido, actual is not null ? [actual] : recuperados, ct).ConfigureAwait(false);
        if (aQuien.EsFallo)
        {
            return Fallo(aQuien.Error);
        }

        var pagador = aQuien.Valor;
        if (actual?.PuedeFacturarseA(pagador.Id) is { EsFallo: true } yaEntregado)
        {
            return Fallo(yaEntregado.Error);
        }

        var resuelta = await _monedas.ResolverAsync(DocumentoConCabecera.Pedido, empresaId, moneda, pagador.Ficha, fecha, actual is null ? null : (actual.Moneda, actual.Fecha), [.. presupuestos.Values], ct)
            .ConfigureAwait(false);
        if (resuelta.EsFallo)
        {
            return Fallo(resuelta.Error);
        }

        var suMoneda = resuelta.Valor;
        if (actual?.PuedeEstarEn(suMoneda) is { EsFallo: true } noEnEsa)
        {
            return Fallo(noEnEsa.Error);
        }

        // Si cambia de moneda, lo que no se escriba de nuevo se pasa a la nueva.
        var antes = actual?.Moneda ?? suMoneda;
        var conOtroIva = await _pagadores.ConOtroIvaAsync(pagador.Ficha, recuperados.Select(p => p.PagadorId).Concat(actual is null ? [] : [actual.PagadorId]), ct).ConfigureAwait(false);
        var regimen = pagador.Ficha is null ? Resultado.Ok<IvaResuelto?>(null) : await RegimenIvaVenta.ResolverAsync(empresaId, pagador.Ficha, _ivaPorClase, ct).ConfigureAwait(false);
        if (regimen.EsFallo)
        {
            return Fallo(regimen.Error);
        }

        var lineas = new List<NuevaLinea>();
        var porResolver = new List<(int I, LineaComando Linea)>();
        for (var i = 0; i < pedidas.Count; i++)
        {
            var l = pedidas[i];
            var x = anteriores[i] is { } suya ? new LineaSuya(suya.ProductoId, suya.Descripcion, suMoneda.PrecioDesde(suya.PrecioSinCargos, antes), suya.PorcentajeDescuento, suya.CodigoIva, suya.SinSusCargos().Pasar(antes, suMoneda))
                : recuperadas[i] is { } ofrecida ? new LineaSuya(ofrecida.ProductoId, ofrecida.Descripcion, ofrecida.PrecioUnitario, ofrecida.PorcentajeDescuento, ofrecida.CodigoIva, ofrecida.Instantanea()) : null;
            var iva = Limpio(l.CodigoIva) ?? x?.CodigoIva;
            if (x is not null && string.Equals(iva, x.CodigoIva, StringComparison.OrdinalIgnoreCase) && conOtroIva.Contains(anteriores[i] is null ? presupuestos[l.PresupuestoId!.Value].PagadorId : actual!.PagadorId))
            {
                iva = null;
            }

            var (precio, descuento) = l.PrecioUnitario is { } puesto ? (puesto, l.PorcentajeDescuento ?? 0m) : (x?.Precio, l.PorcentajeDescuento ?? x?.Descuento);
            var cambiaElPrecio = x is not null && Redondeo.PrecioLinea(precio!.Value) != Redondeo.PrecioLinea(x.Precio);
            var instantanea = cambiaElPrecio ? x!.Instantanea.ConOtroPrecio() : x?.Instantanea;
            var descripcion = Limpio(l.Descripcion) ?? x?.Descripcion;

            // Lo que no cambia no se vuelve a calcular. Lo de un presupuesto sí: su IVA no miraba el régimen del cliente.
            if (anteriores[i] is null || cambiaElPrecio || descuento != x!.Descuento || !string.Equals(iva, x.CodigoIva, StringComparison.OrdinalIgnoreCase))
            {
                porResolver.Add((i, new LineaComando(l.Cantidad, descripcion, precio, iva, descuento, x is null ? l.ProductoId : x.ProductoId) { Instantanea = instantanea }));
            }

            lineas.Add(new NuevaLinea(descripcion ?? string.Empty, l.Cantidad, precio ?? 0m, iva ?? string.Empty, 0m, descuento ?? 0m, x is null ? l.ProductoId : x.ProductoId, Instantanea: instantanea) { Id = l.Id ?? Guid.NewGuid() });
        }

        if (porResolver.Count > 0)
        {
            // Lo que ya se le puso a un artículo en este pedido, o se ofreció en sus presupuestos, siempre vale.
            var acordados = (actual?.Lineas ?? []).Select(l => (l.ProductoId, Precio: suMoneda.PrecioDesde(l.PrecioSinCargos, antes), l.PorcentajeDescuento))
                .Concat(presupuestos.Values.SelectMany(p => p.Lineas).Select(l => (l.ProductoId, Precio: l.PrecioUnitario, l.PorcentajeDescuento)))
                .Where(l => l.ProductoId is not null).Select(l => new PrecioAcordado(l.ProductoId!.Value, Redondeo.PrecioLinea(l.Precio), l.PorcentajeDescuento)).ToList();
            var resueltas = await _lineasDeVenta.ResolverAsync(empresaId, porResolver.ConvertAll(p => p.Linea), _lineasDeVenta.Venta(clienteId, fecha, aMano: true, suMoneda, acordados), regimen.Valor, ct: ct)
                .ConfigureAwait(false);
            if (resueltas.EsFallo)
            {
                return Fallo(resueltas.Error);
            }

            foreach (var ((i, _), r) in porResolver.Zip(resueltas.Valor))
            {
                lineas[i] = anteriores[i] is null && recuperadas[i] is null ? r with { Id = lineas[i].Id } : lineas[i] with { CodigoIva = r.CodigoIva };
            }
        }

        // Las del presupuesto ya llevan en su precio los cargos que la empresa aplica siempre; los que iban aparte pasan al pedido.
        var tenia = actual?.Cargos.Select(c => c.Datos()).ToList() ?? [];
        var delPresupuesto = pedidas.Select((l, i) => recuperadas[i] is null ? null : l.PresupuestoId).OfType<Guid>().Distinct()
            .SelectMany(id => PresupuestosEnPedidos.PorPasar(presupuestos[id], lineas.Zip(recuperadas).Where(l => l.Second is not null).Select(l => (l.First.Id!.Value, l.Second!.Id)).ToList())).Distinct().ToList();
        var deAqui = lineas.Select((_, i) => recuperadas[i] is null && (anteriores[i]?.PresupuestoId is null
            || anteriores[i]!.CargosPropios.Any(c => actual!.Cargos.Any(x => x.Orden == c.Orden && x.PorDefecto)))).ToList();
        if (actual is null)
        {
            var conElOtroIva = recuperados.Where(p => conOtroIva.Contains(p.PagadorId)).SelectMany(p => p.Cargos).Select(c => c.Datos()).ToList();
            cargos = CargosDeVenta.SinIva(cargos ?? delPresupuesto.ConvertAll(CargoComando.De), conElOtroIva);
        }

        var conCargos = actual is null ? await PonerCargosAsync(empresaId, cliente!, lineas, deAqui, cargos!, deSiempre, regimen.Valor, suMoneda, ct).ConfigureAwait(false)
            : await CambiarCargosAsync(empresaId, actual, cliente, lineas, anteriores, deAqui, tenia, cargos, delPresupuesto, conOtroIva.Contains(actual.PagadorId), regimen.Valor, suMoneda, ct).ConfigureAwait(false);
        if (conCargos.EsFallo)
        {
            return Fallo(conCargos.Error);
        }

        var toman = PresupuestosEnPedidos.Repartir(pedidas.Select((l, i) => recuperadas[i] is { } de ? new LineaDePresupuesto(l.PresupuestoId!.Value, de.Id, l.Cantidad)
            : anteriores[i] is { PresupuestoId: { } suyo, LineaPresupuestoId: { } linea } ? new LineaDePresupuesto(suyo, linea, l.Cantidad) : null).ToList(), actual, presupuestos);
        return Resultado.Ok(new PedidoPreparado(pagador, suMoneda, conCargos.Valor.Lineas.Select((l, i) =>
            new LineaDePedido(pedidas[i].Id, l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento, l.CodigoIva, l.Instantanea, toman[i]) { NuevoId = l.Id }).ToList(), conCargos.Valor.Cargos, [.. presupuestos.Values]));

        static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

        static Resultado<PedidoPreparado> Fallo(Error error) => Resultado.Fallo<PedidoPreparado>(error);
    }

    private async Task<Resultado<(List<NuevaLinea> Lineas, IReadOnlyList<DatosCargo>? Cargos)>> PonerCargosAsync(Guid empresaId, ClienteDto cliente, List<NuevaLinea> lineas, List<bool> deAqui,
        IReadOnlyList<CargoComando> cargos, bool deSiempre, IvaResuelto? regimen, MonedaDocumento moneda, CancellationToken ct)
    {
        var puestos = await _cargos.PonerAsync(empresaId, cliente, lineas, deAqui, cargos, deSiempre, esFactura: false, regimen, moneda, ct).ConfigureAwait(false);
        return puestos.EsFallo ? Resultado.Fallo<(List<NuevaLinea>, IReadOnlyList<DatosCargo>?)>(puestos.Error)
            : Resultado.Ok<(List<NuevaLinea>, IReadOnlyList<DatosCargo>?)>((puestos.Valor.Lineas, puestos.Valor.Cargos.Select(c => c.Datos).ToList()));
    }

    /// <summary>
    /// Reparte entre las líneas, que llegan sin ellos, los cargos y abonos del pedido que entran en su precio o en su coste. Con algo ya entregado no se reparten
    /// de nuevo, porque lo que salió lleva los suyos: cada línea se queda con los que tenía, y las que se añaden, sin ninguno.
    /// </summary>
    /// <param name="deAqui">Las líneas en las que entran los cargos que la empresa aplica siempre: en las que vinieron de un presupuesto ya se pusieron allí.</param>
    /// <param name="otroIva">Ahora lo paga un cliente al que no le va igual el IVA: hay que ponérselo de nuevo.</param>
    /// <param name="moneda">En la que queda el pedido. Los que ya tenía, si no se escriben de nuevo, se pasan a ella.</param>
    private async Task<Resultado<(List<NuevaLinea> Lineas, IReadOnlyList<DatosCargo>? Cargos)>> CambiarCargosAsync(Guid empresaId, PedidoVenta pedido, ClienteDto? cliente, List<NuevaLinea> lineas,
        List<LineaPedidoVenta?> anteriores, List<bool> deAqui, List<DatosCargo> tenia, IReadOnlyList<CargoComando>? cargos, List<DatosCargo> delPresupuesto, bool otroIva, IvaResuelto? regimen, MonedaDocumento moneda, CancellationToken ct)
    {
        var otraMoneda = !moneda.MismaDivisa(pedido.Moneda);
        if (otraMoneda)
        {
            tenia = tenia.ConvertAll(c => c.Pasar(pedido.Moneda, moneda));
        }

        var otros = delPresupuesto.FindAll(c => !tenia.Contains(c));
        if (cargos is null && otros.Count > 0)
        {
            if (!pedido.ConMovimiento)
            {
                cargos = tenia.Concat(otros).Select(CargoComando.De).ToList();
            }
            else
            {
                _avisos.Avisar($"Del presupuesto no se {(otros.Count == 1 ? $"ha podido pasar el concepto adicional «{otros[0].Concepto}»" : $"han podido pasar los conceptos adicionales {string.Join(", ", otros.Select(c => $"«{c.Concepto}»"))}")}: los del pedido no se modifican, porque ya tiene entregas.");
            }
        }

        if (otroIva)
        {
            cargos = CargosDeVenta.SinIva(cargos ?? tenia.ConvertAll(CargoComando.De), tenia);
        }

        var conSuIva = CargosDeVenta.ConSuIva(lineas);
        var cambian = otroIva || otraMoneda || CargosDeVenta.Cambian(cargos, tenia, conSuIva);
        if (pedido.ConMovimiento)
        {
            return cambian ? Resultado.Fallo<(List<NuevaLinea>, IReadOnlyList<DatosCargo>?)>(PedidoVenta.CargosYaEntregados())
                : Resultado.Ok<(List<NuevaLinea>, IReadOnlyList<DatosCargo>?)>((lineas.Select((l, i) => CargosDeVenta.ConCargos(l, anteriores[i]?.CargosPropios ?? [])).ToList(), null));
        }

        var quedan = cambian ? await _cargos.ResolverAsync(empresaId, cliente, cargos ?? tenia.ConvertAll(CargoComando.De), conSuIva, deSiempre: false, esFactura: false, regimen, moneda, ct).ConfigureAwait(false)
            : Resultado.Ok<IReadOnlyList<CargoConIva>>(CargosDeVenta.EnOrden(tenia, conSuIva).ConvertAll(c => new CargoConIva(c, 0m)));
        if (quedan.EsFallo)
        {
            return Resultado.Fallo<(List<NuevaLinea>, IReadOnlyList<DatosCargo>?)>(quedan.Error);
        }

        if (quedan.Valor.Count == 0)
        {
            return Resultado.Ok<(List<NuevaLinea>, IReadOnlyList<DatosCargo>?)>((lineas, []));
        }

        // Las líneas de documentos antiguos no guardaron lo que pesan y abultan.
        var medidas = await _cargos.MedidasAsync(lineas.Where(l => l.Instantanea?.Medidas is null).Select(l => l.ProductoId).OfType<Guid>(), ct).ConfigureAwait(false);
        var conMedidas = lineas.ConvertAll(l => l is { ProductoId: { } articulo } && l.Instantanea?.Medidas is null && medidas.TryGetValue(articulo, out var suya)
            ? l with { Instantanea = (l.Instantanea ?? new InstantaneaDeLinea()) with { Medidas = suya } } : l);
        var reparto = _cargos.RepartirYAvisar(conMedidas.Select((l, i) => CargosDeVenta.ParaCargos(l, deAqui[i])).ToList(), quedan.Valor);
        return reparto.EsFallo ? Resultado.Fallo<(List<NuevaLinea>, IReadOnlyList<DatosCargo>?)>(reparto.Error)
            : Resultado.Ok<(List<NuevaLinea>, IReadOnlyList<DatosCargo>?)>((conMedidas.Select((l, i) => CargosDeVenta.ConCargos(l, reparto.Valor.PorLinea[i])).ToList(), reparto.Valor.Cargos.Select(c => c.Datos).ToList()));
    }
}
