using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Una línea de un albarán. Puede ser nueva, salir de una línea de un pedido o de un presupuesto, o ser una de las que el albarán ya tenía. Lo que se deja
/// a null lo pone de donde sale: esa línea o, si es nueva, el artículo, con el precio que le toca al cliente ese día.
/// </summary>
/// <param name="Id">La línea que ya tenía el albarán, al cambiarlo. Null = se añade.</param>
/// <param name="PrecioUnitario">Sin los cargos y abonos del albarán que entran en el precio. Un precio sin descuento va sin él.</param>
/// <param name="Lote">El lote que se elige. Null = el que toque.</param>
/// <param name="SinPrecio">Se entrega ahora y el precio se pone después.</param>
public sealed record LineaAlbaranComando(decimal Cantidad, Guid? Id = null, Guid? ProductoId = null, string? Descripcion = null, decimal? PrecioUnitario = null,
    decimal? PorcentajeDescuento = null, string? CodigoIva = null, string? Lote = null, Guid? PedidoId = null, Guid? LineaPedidoId = null, Guid? PresupuestoId = null,
    Guid? LineaPresupuestoId = null, bool SinPrecio = false);

/// <summary>Las líneas de un albarán ya resueltas, sus cargos y abonos, y los documentos de los que salen, para anotar en ellos lo entregado.</summary>
/// <param name="Pagador">A quién se factura.</param>
/// <param name="Moneda">En la que van sus precios y sus cargos.</param>
internal sealed record LineasPreparadas(Pagador Pagador, MonedaDocumento Moneda, IReadOnlyList<LineaDeAlbaran> Lineas, IReadOnlyList<PedidoVenta> Pedidos, IReadOnlyList<Presupuesto> Presupuestos, IReadOnlyList<DatosCargo> Cargos)
{
    /// <summary>Los pedidos de los que sale alguna línea, en su orden.</summary>
    public IReadOnlyList<PedidoVenta> PedidosQueQuedan =>
        Lineas.Select(l => l.Datos.PedidoId).OfType<Guid>().Distinct().Select(id => Pedidos.First(p => p.Id == id)).ToList();
}

/// <summary>Lo que se entrega de un artículo de un pedido.</summary>
/// <param name="Lotes">Los que se han elegido para él en el albarán. Con null, también del que toque.</param>
internal sealed record EntregaDeArticulo(Guid ProductoId, decimal Cantidad, IReadOnlyCollection<string?> Lotes);

/// <summary>Lo que cambia en los pedidos cuando se hace o se cambia un albarán.</summary>
/// <param name="Salen">Lo que se entrega de más de cada pedido: sale antes de lo que tenía reservado.</param>
/// <param name="Vuelven">Lo que vuelve a estar por servir en cada pedido: se reserva otra vez.</param>
internal sealed record EntregaDePedidos(IReadOnlyList<(PedidoVenta Pedido, IReadOnlyList<EntregaDeArticulo> Mercancia)> Salen,
    IReadOnlyList<(PedidoVenta Pedido, IReadOnlyList<LineaAReservar> Mercancia)> Vuelven);

/// <summary>Con qué salió la mercancía de un albarán.</summary>
internal static class EntregaDeAlbaran
{
    /// <summary>Un albarán sin serie repite número cada año, y lo que se corrige sale otro día: además del número, van el día en que se hizo y cuál es.</summary>
    public static EntregaAnterior De(AlbaranVenta albaran, Nucleo.Tiempo.IReloj reloj) => new(albaran.NumeroCompleto, reloj.Zona.Dia(albaran.CreadoEn), albaran.Id);
}

/// <summary>Lo que se comprueba y se resuelve igual al hacer un albarán y al cambiarlo: sus líneas, su cabecera, los lotes y el riesgo del cliente.</summary>
public sealed class PreparacionAlbaranes
{
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IRepositorioPresupuestos _presupuestos;
    private readonly PagadoresDeVenta _pagadores;
    private readonly MonedasDeVenta _monedas;
    private readonly IConsultaProductos _productos;
    private readonly LineasDeVenta _lineasDeVenta;
    private readonly IIvaPorClase _ivaPorClase;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IStockVentas _stock;
    private readonly IReservasStock _reservas;
    private readonly IStockParaEntregar _paraEntregar;
    private readonly CalculoPendienteFacturar _pendiente;
    private readonly ControlRiesgoVenta _riesgo;
    private readonly CargosDeVenta _cargos;

    public PreparacionAlbaranes(IRepositorioPedidosVenta pedidos, IRepositorioPresupuestos presupuestos, PagadoresDeVenta pagadores, MonedasDeVenta monedas, IConsultaProductos productos,
        LineasDeVenta lineasDeVenta, IIvaPorClase ivaPorClase,
        ControlBloqueosTercero bloqueos, IStockVentas stock, IReservasStock reservas,
        IStockParaEntregar paraEntregar, CalculoPendienteFacturar pendiente, ControlRiesgoVenta riesgo, CargosDeVenta cargos)
    {
        _pedidos = pedidos;
        _presupuestos = presupuestos;
        _pagadores = pagadores;
        _monedas = monedas;
        _productos = productos;
        _lineasDeVenta = lineasDeVenta;
        _ivaPorClase = ivaPorClase;
        _bloqueos = bloqueos;
        _stock = stock;
        _reservas = reservas;
        _paraEntregar = paraEntregar;
        _pendiente = pendiente;
        _riesgo = riesgo;
        _cargos = cargos;
    }

    // ------------------------------------------------------------------------- Las líneas

    /// <param name="cliente">Null si ya no existe: solo se le puede servir lo que pidió.</param>
    /// <param name="elegido">A quién se quiere facturar. Null = no se dice.</param>
    /// <param name="moneda">En qué moneda se quiere y a qué cambio.</param>
    /// <param name="cargos">Los cargos y abonos del albarán. Null = los que tenga.</param>
    /// <param name="actual">El albarán que se cambia. Null si es nuevo.</param>
    /// <param name="deSiempre">Con los que la empresa mete siempre en el precio o en el coste.</param>
    internal async Task<Resultado<LineasPreparadas>> LineasAsync(Guid empresaId, Guid clienteId, ClienteDto? cliente, Guid? elegido, MonedaPedida moneda, DateOnly fecha, IReadOnlyList<LineaAlbaranComando> pedidas,
        IReadOnlyList<CargoComando>? cargos, AlbaranVenta? actual, bool deSiempre, CancellationToken ct = default)
    {
        var suyas = actual?.Lineas.ToDictionary(l => l.Id) ?? [];
        if (pedidas.Any(l => l.Id is { } id && !suyas.ContainsKey(id)))
        {
            return Resultado.Fallo<LineasPreparadas>(Error.Validacion("albaranventa.linea_desconocida", "Una de las líneas no es de este albarán."));
        }

        var nuevas = pedidas.Where(l => l.Id is null).ToList();
        var documentos = await DocumentosAsync(empresaId, clienteId, nuevas, actual, ct).ConfigureAwait(false);
        if (documentos.EsFallo)
        {
            return Resultado.Fallo<LineasPreparadas>(documentos.Error);
        }

        var (pedidos, presupuestos) = documentos.Valor;
        if (await ArticuloEnDocumento.ComprobarVentaAsync(_productos, nuevas.Where(l => l is { LineaPedidoId: null, LineaPresupuestoId: null }).Select(l => l.ProductoId), ct).ConfigureAwait(false) is { } noSeVende)
        {
            return Resultado.Fallo<LineasPreparadas>(noSeVende);
        }

        // El IVA es el de quien lo paga. Si no es el mismo para el que se pidió, puede no ir igual: exento, intracomunitario...
        var deNuevas = nuevas.Select(l => l.LineaPedidoId is not null ? pedidos[l.PedidoId!.Value] : l.LineaPresupuestoId is not null ? (IDocumentoConPagador)presupuestos[l.PresupuestoId!.Value] : null)
            .OfType<IDocumentoConPagador>().Distinct().ToList();
        var aQuien = await _pagadores.ResolverAsync(DocumentoConCabecera.Albaran, clienteId, cliente, elegido, actual is not null ? [actual] : deNuevas, ct).ConfigureAwait(false);
        if (aQuien.EsFallo)
        {
            return Resultado.Fallo<LineasPreparadas>(aQuien.Error);
        }

        var pagador = aQuien.Valor;
        if (actual?.PuedeFacturarseA(pagador.Id) is { EsFallo: true } yaFacturado)
        {
            return Resultado.Fallo<LineasPreparadas>(yaFacturado.Error);
        }

        var resuelta = await _monedas.ResolverAsync(DocumentoConCabecera.Albaran, empresaId, moneda, pagador.Ficha, fecha, actual is null ? null : (actual.Moneda, actual.Fecha),
            [.. pedidos.Values, .. presupuestos.Values], ct).ConfigureAwait(false);
        if (resuelta.EsFallo)
        {
            return Resultado.Fallo<LineasPreparadas>(resuelta.Error);
        }

        var suMoneda = resuelta.Valor;
        if (actual?.PuedeEstarEn(suMoneda) is { EsFallo: true } noEnEsa)
        {
            return Resultado.Fallo<LineasPreparadas>(noEnEsa.Error);
        }

        var conOtroIva = await _pagadores.ConOtroIvaAsync(pagador.Ficha, deNuevas.Select(d => d.PagadorId).Concat(actual is null ? [] : [actual.PagadorId]), ct).ConfigureAwait(false);
        var datos = new List<LineaDeAlbaran>();
        var porResolver = new List<(int I, LineaComando Linea)>();
        var acordados = new List<PrecioAcordado>();
        foreach (var l in pedidas)
        {
            var origen = DeDonde(l, suyas, pedidos, presupuestos);
            if (origen.EsFallo)
            {
                return Resultado.Fallo<LineasPreparadas>(origen.Error);
            }

            // Si cambia de moneda, lo que no se escriba de nuevo se pasa a la nueva.
            var de = l.Id is not null ? EnOtraMoneda(origen.Valor!, actual!.Moneda, suMoneda) : origen.Valor;
            var linea = Hacer(l, de);
            if (de is { ProductoId: { } articulo, PrecioUnitario: { } suyo })
            {
                acordados.Add(new PrecioAcordado(articulo, suyo, de.PorcentajeDescuento));
            }

            // Con el IVA de otro cliente se le pone de nuevo, salvo que se diga cuál.
            if (de is not null && string.Equals(linea.CodigoIva, de.CodigoIva, StringComparison.OrdinalIgnoreCase)
                && conOtroIva.Contains(l.Id is not null ? actual!.PagadorId : l.LineaPedidoId is not null ? pedidos[l.PedidoId!.Value].PagadorId : presupuestos[l.PresupuestoId!.Value].PagadorId))
            {
                linea = linea with { CodigoIva = string.Empty };
            }

            // Lo que no cambia no se vuelve a calcular. Lo de un presupuesto sí: su IVA no miraba el régimen del cliente.
            if (de is null || l is { Id: null, LineaPresupuestoId: not null } || Cambia(linea, de))
            {
                porResolver.Add((datos.Count, new LineaComando(l.Cantidad, linea.Descripcion.Length == 0 ? null : linea.Descripcion, linea.PrecioUnitario ?? (l.SinPrecio && linea.ProductoId is null ? 0m : null),
                    linea.CodigoIva.Length == 0 ? null : linea.CodigoIva, linea.PrecioUnitario is null ? null : linea.PorcentajeDescuento, linea.ProductoId) { Instantanea = de?.Instantanea }));
            }

            datos.Add(new LineaDeAlbaran(l.Id, linea));
        }

        var regimen = await RegimenAsync(empresaId, pagador.Ficha, ct).ConfigureAwait(false);
        if (regimen.EsFallo)
        {
            return Resultado.Fallo<LineasPreparadas>(regimen.Error);
        }

        // El precio que el pedido o el presupuesto acordaron siempre vale, aunque al albarán se le hubiera puesto otro.
        acordados.AddRange(Acordados(actual, pedidos, presupuestos));
        if (porResolver.Count > 0 && await ResolverAsync(empresaId, clienteId, regimen.Valor, suMoneda, fecha, pedidas, datos, porResolver, acordados, ct).ConfigureAwait(false) is { } noVale)
        {
            return Resultado.Fallo<LineasPreparadas>(noVale);
        }

        var conCargos = await PonerCargosAsync(empresaId, cliente, datos, cargos, actual, deSiempre, actual is not null && conOtroIva.Contains(actual.PagadorId), regimen.Valor, suMoneda, ct).ConfigureAwait(false);
        if (conCargos.EsFallo)
        {
            return Resultado.Fallo<LineasPreparadas>(conCargos.Error);
        }

        var articulos = await _productos.ObtenerVariosAsync(datos.Where(d => d.LineaId is null).Select(d => d.Datos.ProductoId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false);
        for (var i = 0; i < datos.Count; i++)
        {
            var linea = datos[i].Datos;
            if (linea is { Lote: not null, Instantanea.Kit: not null })
            {
                return Resultado.Fallo<LineasPreparadas>(Error.Validacion("albaranventa.lote_kit", $"«{linea.Descripcion}» es un kit: el lote se asigna en sus componentes."));
            }

            if (datos[i].LineaId is null && linea.ProductoId is { } id)
            {
                datos[i] = datos[i] with { Datos = linea with { CosteUnitario = articulos.GetValueOrDefault(id)?.PrecioCompra } };
            }
        }

        return Resultado.Ok(new LineasPreparadas(pagador, suMoneda, datos, [.. pedidos.Values], [.. presupuestos.Values], conCargos.Valor));
    }

    /// <summary>Cómo va el IVA de quien lo paga. Null si ya no existe o va con el de cada artículo.</summary>
    private async Task<Resultado<IvaResuelto?>> RegimenAsync(Guid empresaId, ClienteDto? pagador, CancellationToken ct) =>
        pagador is null ? Resultado.Ok<IvaResuelto?>(null) : await RegimenIvaVenta.ResolverAsync(empresaId, pagador, _ivaPorClase, ct).ConfigureAwait(false);

    /// <summary>
    /// Reparte entre las líneas, que llegan sin ellos, los cargos y abonos del albarán que entran en su precio o en su coste. Con algo ya facturado no se
    /// reparten de nuevo: cada línea se queda con los suyos, y las que se añaden, sin ninguno.
    /// </summary>
    /// <param name="otroIva">Ahora lo paga un cliente al que no le va igual el IVA: hay que ponérselo de nuevo.</param>
    /// <param name="moneda">En la que queda el albarán. Los que ya tenía, si no se escriben de nuevo, se pasan a ella.</param>
    /// <returns>Los cargos y abonos con los que queda el albarán.</returns>
    private async Task<Resultado<IReadOnlyList<DatosCargo>>> PonerCargosAsync(Guid empresaId, ClienteDto? cliente, List<LineaDeAlbaran> datos, IReadOnlyList<CargoComando>? cargos, AlbaranVenta? actual,
        bool deSiempre, bool otroIva, IvaResuelto? regimen, MonedaDocumento moneda, CancellationToken ct)
    {
        var otraMoneda = actual is not null && !moneda.MismaDivisa(actual.Moneda);

        // Las que se añaden llevan ya su identificador, para los que son de una sola.
        for (var i = 0; i < datos.Count; i++)
        {
            datos[i] = datos[i] with { Datos = datos[i].Datos with { Id = datos[i].LineaId ?? Guid.NewGuid() } };
        }

        var lineas = datos.ConvertAll(d => new LineaConIva(d.Datos.Id!.Value, d.Datos.CodigoIva, d.Datos.ProductoId));
        IReadOnlyList<DatosCargo> tenia = actual?.Cargos.Select(c => otraMoneda ? c.Datos().Pasar(actual.Moneda, moneda) : c.Datos()).ToList() ?? [];
        if (otraMoneda || otroIva)
        {
            cargos ??= tenia.Select(CargoComando.De).ToList();
        }

        if (otroIva)
        {
            cargos = CargosDeVenta.SinIva(cargos!, tenia);
        }

        var cambian = otroIva || otraMoneda || actual is null || CargosDeVenta.Cambian(cargos, tenia, lineas);
        if (actual is { ConAlgoFacturado: true })
        {
            if (cambian)
            {
                return Resultado.Fallo<IReadOnlyList<DatosCargo>>(AlbaranVenta.CargosYaFacturados());
            }

            var suyas = actual.Lineas.ToDictionary(l => l.Id, l => l.CargosPropios);
            for (var i = 0; i < datos.Count; i++)
            {
                if (datos[i].LineaId is { } id && suyas[id] is { Count: > 0 } suyos)
                {
                    Poner(i, suyos);
                }
            }

            // Al quitar una línea se van con ella los que eran solo suyos.
            return Resultado.Ok<IReadOnlyList<DatosCargo>>(tenia.Where(c => c.LineaId is not { } id || lineas.Exists(l => l.Id == id)).ToList());
        }

        var quedan = cambian ? await _cargos.ResolverAsync(empresaId, cliente, cargos, lineas, deSiempre, esFactura: false, regimen, moneda, ct).ConfigureAwait(false)
            : Resultado.Ok<IReadOnlyList<CargoConIva>>(CargosDeVenta.EnOrden(tenia, lineas).ConvertAll(c => new CargoConIva(c, 0m)));
        if (quedan.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<DatosCargo>>(quedan.Error);
        }

        if (quedan.Valor.Count == 0)
        {
            return Resultado.Ok<IReadOnlyList<DatosCargo>>([]);
        }

        // Las líneas de documentos antiguos no guardaron lo que pesan y abultan.
        var medidas = await _cargos.MedidasAsync(datos.Where(d => d.Datos.Instantanea?.Medidas is null).Select(d => d.Datos.ProductoId).OfType<Guid>(), ct).ConfigureAwait(false);
        for (var i = 0; i < datos.Count; i++)
        {
            if (datos[i].Datos is { ProductoId: { } articulo } l && l.Instantanea?.Medidas is null && medidas.TryGetValue(articulo, out var suya))
            {
                datos[i] = datos[i] with { Datos = l with { Instantanea = (l.Instantanea ?? new InstantaneaDeLinea()) with { Medidas = suya } } };
            }
        }

        var reparto = _cargos.RepartirYAvisar(datos.ConvertAll(d => new LineaParaCargos(d.Datos.Descripcion, d.Datos.Cantidad, d.Datos.PrecioUnitario, d.Datos.PorcentajeDescuento, d.Datos.Instantanea?.Medidas,
            DeAqui: d.Datos is { LineaPedidoId: null, LineaPresupuestoId: null }) { Id = d.Datos.Id }), quedan.Valor);
        if (reparto.EsFallo)
        {
            return Resultado.Fallo<IReadOnlyList<DatosCargo>>(reparto.Error);
        }

        for (var i = 0; i < datos.Count; i++)
        {
            Poner(i, reparto.Valor.PorLinea[i]);
        }

        return Resultado.Ok<IReadOnlyList<DatosCargo>>(reparto.Valor.Cargos.Select(c => c.Datos).ToList());

        void Poner(int i, IReadOnlyList<CargoDeLinea> suyos)
        {
            if (suyos.Count == 0)
            {
                return;
            }

            var l = datos[i].Datos;
            var instantanea = l.Instantanea ?? new InstantaneaDeLinea();
            datos[i] = datos[i] with
            {
                Datos = l with
                {
                    PrecioUnitario = l.PrecioUnitario + CalculoCargos.EnElPrecio(suyos),
                    Instantanea = instantanea with { Cargos = [.. instantanea.Cargos ?? [], .. suyos.Where(c => l.PrecioUnitario is not null || c.Destino != DestinoCargo.EnElPrecio)] },
                },
            };
        }
    }

    /// <summary>Los pedidos y presupuestos de las líneas nuevas, que han de ser del cliente, y los que el albarán ya tenía.</summary>
    private async Task<Resultado<(Dictionary<Guid, PedidoVenta> Pedidos, Dictionary<Guid, Presupuesto> Presupuestos)>> DocumentosAsync(Guid empresaId, Guid clienteId,
        IReadOnlyList<LineaAlbaranComando> nuevas, AlbaranVenta? actual, CancellationToken ct)
    {
        var suyosPedidos = nuevas.Where(l => l.LineaPedidoId is not null).Select(l => l.PedidoId ?? Guid.Empty).Distinct().ToList();
        var suyosPresupuestos = nuevas.Where(l => l.LineaPresupuestoId is not null).Select(l => l.PresupuestoId ?? Guid.Empty).Distinct().ToList();
        var pedidos = (await _pedidos.ListarPorIdsAsync(empresaId, suyosPedidos.Union(actual?.PedidoIds ?? []).ToList(), ct).ConfigureAwait(false)).ToDictionary(p => p.Id);
        var presupuestos = (await _presupuestos.ListarPorIdsAsync(empresaId, suyosPresupuestos.Union(actual?.PresupuestoIds ?? []).ToList(), ct).ConfigureAwait(false)).ToDictionary(p => p.Id);
        var error = suyosPedidos.Exists(id => !pedidos.ContainsKey(id)) ? Error.NoEncontrado("pedidoventa.no_encontrado", "No se encontró el pedido.")
            : suyosPresupuestos.Exists(id => !presupuestos.ContainsKey(id)) ? Error.NoEncontrado("presupuesto.no_encontrado", "No se encontró el presupuesto.")
            : suyosPedidos.Select(id => pedidos[id]).FirstOrDefault(p => p.ClienteId != clienteId) is { } pedido ? DeOtroCliente("pedido", pedido.NumeroCompleto, pedido.ClienteNombre)
            : suyosPresupuestos.Select(id => presupuestos[id]).FirstOrDefault(p => p.ClienteId != clienteId) is { } presupuesto ? DeOtroCliente("presupuesto", presupuesto.NumeroCompleto, presupuesto.ClienteNombre)
            : null;
        return error is null ? Resultado.Ok((pedidos, presupuestos)) : Resultado.Fallo<(Dictionary<Guid, PedidoVenta>, Dictionary<Guid, Presupuesto>)>(error);

        static Error DeOtroCliente(string documento, string numero, string cliente) =>
            Error.Validacion("albaranventa.otro_cliente", $"El {documento} {numero} es de {cliente}: cada albarán va a un solo cliente.");
    }

    /// <summary>La línea de la que sale: una del albarán, una de un pedido o una de un presupuesto. Null si no sale de ninguna.</summary>
    private static Resultado<NuevaLineaAlbaran?> DeDonde(LineaAlbaranComando l, Dictionary<Guid, LineaAlbaranVenta> suyas, Dictionary<Guid, PedidoVenta> pedidos, Dictionary<Guid, Presupuesto> presupuestos)
    {
        if (l.Id is { } id)
        {
            var x = suyas[id];
            return Resultado.Ok<NuevaLineaAlbaran?>(new NuevaLineaAlbaran(x.ProductoId, x.Descripcion, x.Cantidad, x.PrecioSinCargos, x.PorcentajeDescuento, x.CodigoIva, x.CosteUnitario, x.PedidoId, x.LineaPedidoId,
                x.SinSusCargos(), x.PresupuestoId, x.LineaPresupuestoId, x.Lote));
        }

        if (l.LineaPedidoId is { } lineaPedido)
        {
            var pedido = pedidos[l.PedidoId!.Value];
            return pedido.Lineas.FirstOrDefault(x => x.Id == lineaPedido) is { } x
                ? Resultado.Ok<NuevaLineaAlbaran?>(new NuevaLineaAlbaran(x.ProductoId, x.Descripcion, x.PendienteServir, x.PrecioUnitario, x.PorcentajeDescuento, x.CodigoIva, null, pedido.Id, x.Id, x.Instantanea()))
                : Resultado.Fallo<NuevaLineaAlbaran?>(Error.Validacion("pedidoventa.linea_desconocida", "Una línea entregada no pertenece al pedido."));
        }

        if (l.LineaPresupuestoId is { } lineaPresupuesto)
        {
            var presupuesto = presupuestos[l.PresupuestoId!.Value];
            return presupuesto.Lineas.FirstOrDefault(x => x.Id == lineaPresupuesto) is { } x
                ? Resultado.Ok<NuevaLineaAlbaran?>(new NuevaLineaAlbaran(x.ProductoId, x.Descripcion, x.Pendiente, x.PrecioUnitario, x.PorcentajeDescuento, x.CodigoIva, null, null, null, x.Instantanea(), presupuesto.Id, x.Id))
                : Resultado.Fallo<NuevaLineaAlbaran?>(Error.Validacion("presupuesto.linea_desconocida", $"Una de las líneas no es del presupuesto {presupuesto.NumeroCompleto}."));
        }

        return Resultado.Ok<NuevaLineaAlbaran?>(null);
    }

    /// <summary>Una línea que ya tenía el albarán, si cambia de moneda.</summary>
    private static NuevaLineaAlbaran EnOtraMoneda(NuevaLineaAlbaran linea, MonedaDocumento antes, MonedaDocumento ahora) => ahora.MismaDivisa(antes) ? linea : linea with
    {
        PrecioUnitario = linea.PrecioUnitario is { } precio ? ahora.PrecioDesde(precio, antes) : null,
        Instantanea = linea.Instantanea?.Pasar(antes, ahora),
    };

    /// <summary>Lo que se pide, completado con lo que diga la línea de la que sale.</summary>
    private static NuevaLineaAlbaran Hacer(LineaAlbaranComando l, NuevaLineaAlbaran? de)
    {
        var (descripcion, iva, lote) = (Limpio(l.Descripcion), Limpio(l.CodigoIva), Limpio(l.Lote));
        var (precio, descuento) = l.SinPrecio ? (null, 0m)
            : l.PrecioUnitario is { } puesto ? (puesto, l.PorcentajeDescuento ?? 0m)
            : ((decimal?)de?.PrecioUnitario, l.PorcentajeDescuento ?? de?.PorcentajeDescuento ?? 0m);
        var cambiaElPrecio = de?.PrecioUnitario is { } suyo && (precio is not { } ahora || Redondeo.PrecioLinea(ahora) != Redondeo.PrecioLinea(suyo));
        return (de ?? new NuevaLineaAlbaran(l.ProductoId, "", 0m, null, 0m, "")) with
        {
            Instantanea = cambiaElPrecio ? de?.Instantanea?.ConOtroPrecio() : de?.Instantanea,
            Cantidad = l.Cantidad,
            Descripcion = descripcion ?? de?.Descripcion ?? "",
            PrecioUnitario = precio,
            PorcentajeDescuento = descuento,
            CodigoIva = iva ?? de?.CodigoIva ?? "",
            Lote = (de?.ProductoId ?? l.ProductoId) is null ? null : lote,
        };

        static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
    }

    /// <summary>¿Se le pone otro precio u otro IVA que el que traía? Quitarle el precio no hay que calcularlo.</summary>
    private static bool Cambia(NuevaLineaAlbaran linea, NuevaLineaAlbaran de) => !string.Equals(linea.CodigoIva, de.CodigoIva, StringComparison.OrdinalIgnoreCase)
        || (linea.PrecioUnitario is { } precio && (de.PrecioUnitario != Redondeo.PrecioLinea(precio) || de.PorcentajeDescuento != linea.PorcentajeDescuento));

    private static IEnumerable<PrecioAcordado> Acordados(AlbaranVenta? actual, Dictionary<Guid, PedidoVenta> pedidos, Dictionary<Guid, Presupuesto> presupuestos)
    {
        var deLineas = pedidos.Values.SelectMany(p => p.Lineas).Select(l => (l.Id, l.ProductoId, l.PrecioUnitario, l.PorcentajeDescuento))
            .Concat(presupuestos.Values.SelectMany(p => p.Lineas).Select(l => (l.Id, l.ProductoId, l.PrecioUnitario, l.PorcentajeDescuento))).ToDictionary(l => l.Id);
        return (actual?.Lineas ?? []).Select(l => l.LineaPedidoId ?? l.LineaPresupuestoId).OfType<Guid>().Where(deLineas.ContainsKey).Select(id => deLineas[id])
            .Where(l => l.ProductoId is not null).Select(l => new PrecioAcordado(l.ProductoId!.Value, l.PrecioUnitario, l.PorcentajeDescuento));
    }

    /// <summary>El precio, el IVA y los datos del artículo de las líneas que lo necesitan, con las reglas de cualquier venta.</summary>
    private async Task<Error?> ResolverAsync(Guid empresaId, Guid clienteId, IvaResuelto? regimen, MonedaDocumento moneda, DateOnly fecha, IReadOnlyList<LineaAlbaranComando> pedidas, List<LineaDeAlbaran> datos,
        List<(int I, LineaComando Linea)> porResolver, IReadOnlyCollection<PrecioAcordado> acordados, CancellationToken ct)
    {
        var resueltas = await _lineasDeVenta.ResolverAsync(empresaId, porResolver.ConvertAll(p => p.Linea), _lineasDeVenta.Venta(clienteId, fecha, aMano: true, moneda, acordados), regimen, ct: ct).ConfigureAwait(false);
        if (resueltas.EsFallo)
        {
            return resueltas.Error;
        }

        foreach (var ((i, _), r) in porResolver.Zip(resueltas.Valor))
        {
            var linea = datos[i].Datos;
            var esNueva = linea is { LineaPedidoId: null, LineaPresupuestoId: null } && datos[i].LineaId is null;
            datos[i] = datos[i] with
            {
                Datos = !esNueva ? linea with { CodigoIva = r.CodigoIva } : linea with
                {
                    Descripcion = r.Descripcion,
                    PrecioUnitario = pedidas[i].SinPrecio ? null : r.PrecioUnitario,
                    PorcentajeDescuento = pedidas[i].SinPrecio ? 0m : r.PorcentajeDescuento,
                    CodigoIva = r.CodigoIva,
                    Instantanea = r.Instantanea,
                },
            };
        }

        return null;
    }

    // ------------------------------------------------------------------------- Lo que se anota en los pedidos y los presupuestos

    /// <summary>Anota en los pedidos y los presupuestos lo que se entrega de más y lo que ya no se entrega.</summary>
    /// <param name="antes">Las líneas que tenía el albarán. Vacío si es nuevo.</param>
    internal static Resultado<EntregaDePedidos> Entregar(IReadOnlyList<LineaAlbaranVenta> antes, LineasPreparadas preparadas)
    {
        var ahora = preparadas.Lineas.Select(l => l.Datos).ToList();
        var salen = new List<(PedidoVenta, IReadOnlyList<EntregaDeArticulo>)>();
        var vuelven = new List<(PedidoVenta, IReadOnlyList<LineaAReservar>)>();
        foreach (var pedido in preparadas.Pedidos)
        {
            var cambios = Diferencia(antes.Where(l => l.PedidoId == pedido.Id).Select(l => (l.LineaPedidoId, l.Cantidad)), ahora.Where(l => l.PedidoId == pedido.Id).Select(l => (l.LineaPedidoId, l.Cantidad)));
            var deMenos = pedido.DeshacerEntrega(cambios.Where(c => c.Cantidad < 0m).Select(c => (c.LineaId, -c.Cantidad)).ToList());
            var deMas = cambios.Where(c => c.Cantidad > 0m).ToList();
            if (deMas.Count > 0)
            {
                if (pedido.RegistrarEntrega(deMas) is { EsFallo: true } no)
                {
                    return Resultado.Fallo<EntregaDePedidos>(no.Error);
                }

                // Una línea del pedido puede ir en varias del albarán, cada una con su lote.
                salen.Add((pedido, deMas.SelectMany(c => ahora.Where(l => l.LineaPedidoId == c.LineaId).ToList() is var suyas
                    ? MercanciaDeLinea.De(suyas[0].ProductoId, suyas[0].Instantanea?.Kit, c.Cantidad).Select(m => new EntregaDeArticulo(m.ProductoId, m.Cantidad, suyas.ConvertAll(l => l.Lote))) : []).ToList()));
            }

            var aReservar = deMenos.SelectMany(x => x.Linea.Mercancia(x.Cantidad)).Select(m => new LineaAReservar(m.ProductoId, m.Cantidad)).ToList();
            if (aReservar.Count > 0)
            {
                vuelven.Add((pedido, aReservar));
            }
        }

        foreach (var presupuesto in preparadas.Presupuestos)
        {
            var cambios = Diferencia(antes.Where(l => l.PresupuestoId == presupuesto.Id).Select(l => (l.LineaPresupuestoId, l.Cantidad)), ahora.Where(l => l.PresupuestoId == presupuesto.Id).Select(l => (l.LineaPresupuestoId, l.Cantidad)));
            var deMas = cambios.Where(c => c.Cantidad > 0m).ToList();
            if (deMas.Count > 0 && presupuesto.RegistrarEntrega(deMas) is { EsFallo: true } no)
            {
                return Resultado.Fallo<EntregaDePedidos>(no.Error);
            }

            presupuesto.DeshacerEntrega(cambios.Where(c => c.Cantidad < 0m).Select(c => (c.LineaId, -c.Cantidad)).ToList());
        }

        return Resultado.Ok(new EntregaDePedidos(salen, vuelven));
    }

    private static List<(Guid LineaId, decimal Cantidad)> Diferencia(IEnumerable<(Guid? LineaId, decimal Cantidad)> antes, IEnumerable<(Guid? LineaId, decimal Cantidad)> ahora) =>
        ahora.Concat(antes.Select(l => (l.LineaId, Cantidad: -l.Cantidad))).Where(l => l.LineaId is not null).GroupBy(l => l.LineaId!.Value).Select(g => (g.Key, g.Sum(l => l.Cantidad))).Where(l => l.Item2 != 0m).ToList();

    // ------------------------------------------------------------------------- La cabecera

    /// <summary>El cliente al que se le entrega algo que no pidió antes ha de estar de alta y no ser potencial, y no tener bloqueados los albaranes.</summary>
    /// <param name="soloLoPedido">Todo sale de sus pedidos: ya se comprobó al hacerlos.</param>
    internal async Task<Error?> ClienteNoValidoAsync(Guid clienteId, ClienteDto? cliente, bool soloLoPedido, DateOnly fecha, CancellationToken ct)
    {
        if (!soloLoPedido)
        {
            if (cliente is null)
            {
                return Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe.");
            }

            if (!cliente.Activo)
            {
                return TerceroDeBaja.Cliente(cliente.Nombre);
            }

            if (cliente.EsPotencial)
            {
                return CondicionesVentaCliente.ErrorPotencial(cliente);
            }
        }

        return cliente is null ? await _bloqueos.ClienteAsync(clienteId, ProcesoBloqueado.AlbaranesVenta, fecha, ct).ConfigureAwait(false)
            : await _bloqueos.ClienteAsync(cliente, ProcesoBloqueado.AlbaranesVenta, fecha, ct).ConfigureAwait(false);
    }

    internal static Error? FechasNoValidas(DateOnly? salida, DateOnly? llegada) =>
        salida is { } s && llegada is { } l && l < s ? Error.Validacion("albaranventa.fechas", "La llegada no puede ser anterior a la salida.") : null;

    // ------------------------------------------------------------------------- El almacén y el riesgo

    /// <summary>Lo que lleva un albarán, con el lote de cada línea: los artículos o, si son un kit, sus componentes.</summary>
    internal static IReadOnlyList<LineaVenta> Mercancia(IEnumerable<NuevaLineaAlbaran> lineas) =>
        lineas.SelectMany(l => MercanciaDeLinea.De(l.ProductoId, l.Instantanea?.Kit, l.Cantidad).Select(m => new LineaVenta(m.ProductoId, m.Cantidad, l.Lote))).ToList();

    internal static IReadOnlyList<LineaVenta> Mercancia(AlbaranVenta albaran) =>
        albaran.Lineas.SelectMany(l => l.Mercancia.Select(m => new LineaVenta(m.ProductoId, m.Cantidad, l.Lote))).ToList();

    /// <summary>
    /// De qué almacén sale lo que no dice de cuál: del que lo tiene reservado para sus pedidos o, si no hay nada reservado, del que pueda servirlo todo.
    /// Null si hay que juntarlo de varios, también cuando en el reservado no hay bastante y en otro sí.
    /// </summary>
    internal async Task<Guid?> AlmacenPropuestoAsync(Guid empresaId, LineasPreparadas preparadas, CancellationToken ct)
    {
        var reservado = new HashSet<Guid>();
        foreach (var pedido in preparadas.PedidosQueQuedan)
        {
            reservado.UnionWith(await _reservas.AlmacenesReservadosAsync(empresaId, DecidirPedidoVenta.OrigenReserva, pedido.Id, ct).ConfigureAwait(false));
        }

        return reservado.Count switch
        {
            0 => await _stock.AlmacenQueSirveAsync(empresaId, Mercancia(preparadas.Lineas.Select(l => l.Datos)), ct).ConfigureAwait(false),
            1 => await FaltaYLoHayEnOtroAsync(empresaId, preparadas, reservado.First(), ct).ConfigureAwait(false) ? null : reservado.First(),
            _ => null,
        };
    }

    private async Task<bool> FaltaYLoHayEnOtroAsync(Guid empresaId, LineasPreparadas preparadas, Guid almacenId, CancellationToken ct)
    {
        var (lleva, pedidos) = (PorArticulo(preparadas), preparadas.PedidosQueQuedan.Select(p => p.Id).ToList());
        var stock = await _paraEntregar.ObtenerAsync(empresaId, lleva.Keys, DecidirPedidoVenta.OrigenReserva, ct).ConfigureAwait(false);
        return lleva.Any(l => stock.HayPara(pedidos, l.Key, almacenId) is { } aqui && aqui < l.Value && stock.HayPara(pedidos, l.Key, null) > aqui);
    }

    /// <summary>El primer artículo del que no hay bastante para lo que se entrega. Null si hay de todo.</summary>
    /// <param name="almacenId">Del que sale. Null = de todos.</param>
    internal async Task<Error?> NoHayBastanteAsync(Guid empresaId, LineasPreparadas preparadas, Guid? almacenId, CancellationToken ct)
    {
        var (lleva, pedidos) = (PorArticulo(preparadas), preparadas.PedidosQueQuedan.Select(p => p.Id).ToList());
        var stock = await _paraEntregar.ObtenerAsync(empresaId, lleva.Keys, DecidirPedidoVenta.OrigenReserva, ct).ConfigureAwait(false);
        foreach (var (articulo, cantidad) in lleva)
        {
            if (stock.HayPara(pedidos, articulo, almacenId) is { } hay && hay < cantidad)
            {
                var linea = preparadas.Lineas.Select(l => l.Datos).First(l => MercanciaDeLinea.De(l.ProductoId, l.Instantanea?.Kit, l.Cantidad).Any(m => m.ProductoId == articulo));
                var nombre = linea.Instantanea?.Kit?.Componentes.FirstOrDefault(c => c.ProductoId == articulo)?.Descripcion ?? linea.Descripcion;
                return Error.Conflicto("albaranventa.no_hay_bastante", $"«{nombre}»: hay {hay.EnEspanol()} disponibles para esta entrega y se indican {cantidad.EnEspanol()}.");
            }
        }

        return null;
    }

    private static Dictionary<Guid, decimal> PorArticulo(LineasPreparadas preparadas) =>
        Mercancia(preparadas.Lineas.Select(l => l.Datos)).GroupBy(l => l.ProductoId).ToDictionary(g => g.Key, g => g.Sum(l => l.Cantidad));

    /// <summary>Comprueba el límite de riesgo de quien lo paga con lo que el albarán le añade: lo que no sale de un pedido suyo, que ya contaba.</summary>
    /// <param name="antes">Lo que ya sumaba, si se está cambiando.</param>
    /// <returns>El aviso, si lo hay.</returns>
    internal async Task<Resultado<string?>> RiesgoAsync(Pagador pagador, AlbaranVenta albaran, decimal antes, CancellationToken ct)
    {
        var importe = await SinPedidoAsync(albaran, ct).ConfigureAwait(false);
        if (pagador.Ficha is not { } ficha || importe <= antes)
        {
            return Resultado.Ok<string?>(null);
        }

        var decision = await _riesgo.ComprobarAsync(albaran.EmpresaId, ficha.Id, ficha.LimiteRiesgo, importe, null, DocumentoRiesgo.Albaran, antes, pagador: pagador.OtroNombre, ct: ct).ConfigureAwait(false);
        return decision.EsFallo ? Resultado.Fallo<string?>(decision.Error) : Resultado.Ok(decision.Valor.Aviso);
    }

    /// <summary>Lo que el albarán suma con IVA de lo que no sale de un pedido del mismo pagador y aún no se ha facturado, con sus cargos y abonos.</summary>
    internal async Task<decimal> SinPedidoAsync(AlbaranVenta albaran, CancellationToken ct)
    {
        var pedidos = await _pedidos.ListarPorIdsAsync(albaran.EmpresaId, albaran.PedidoIds, ct).ConfigureAwait(false);
        var presupuestos = await _presupuestos.ListarPorIdsAsync(albaran.EmpresaId, albaran.PresupuestoIds, ct).ConfigureAwait(false);
        return await _pendiente.ImporteAsync(albaran.EmpresaId, PendienteVentas.SinPedido(albaran, new DocumentosDeEntregas(pedidos, presupuestos)), ct).ConfigureAwait(false);
    }

    // ------------------------------------------------------------------------- Lo que sale y lo que vuelve al almacén

    /// <summary>Saca lo que falta de un albarán: lo de sus pedidos, de lo que tenían reservado, y lo demás, de su almacén.</summary>
    /// <param name="falta">Lo que falta por sacar de cada artículo y lote.</param>
    internal async Task SacarAsync(AlbaranVenta albaran, EntregaDePedidos entrega, IReadOnlyList<LineaVenta> falta, CancellationToken ct)
    {
        var (documento, quedan) = (new DocumentoOrigen(OrigenesMovimiento.AlbaranVenta, albaran.Id), falta.ToList());
        foreach (var (pedido, mercancia) in entrega.Salen)
        {
            var suyas = new List<LineaAReservar>();
            foreach (var (articulo, cantidad, lotes) in mercancia)
            {
                var resto = cantidad;
                for (var i = 0; i < quedan.Count; i++)
                {
                    var coger = quedan[i].ProductoId == articulo && lotes.Contains(quedan[i].Lote) ? Math.Min(quedan[i].Cantidad, resto) : 0m;
                    if (coger > 0m)
                    {
                        suyas.Add(new LineaAReservar(articulo, coger, quedan[i].Lote));
                        quedan[i] = quedan[i] with { Cantidad = quedan[i].Cantidad - coger };
                        resto -= coger;
                    }
                }
            }

            if (suyas.Count > 0)
            {
                await _reservas.ServirDeOrigenAsync(albaran.EmpresaId, DecidirPedidoVenta.OrigenReserva, pedido.Id, suyas, albaran.AlmacenId, albaran.NumeroCompleto, albaran.Fecha, documento, ct: ct).ConfigureAwait(false);
            }
        }

        if (quedan.Exists(q => q.Cantidad > 0m))
        {
            await _stock.DescontarVentaAsync(albaran.EmpresaId, quedan.FindAll(q => q.Cantidad > 0m), albaran.AlmacenId, albaran.NumeroCompleto, albaran.Fecha, documento, ct: ct).ConfigureAwait(false);
        }
    }

    /// <summary>Reserva otra vez lo que vuelve a estar por servir en los pedidos.</summary>
    internal async Task ReservarAsync(EntregaDePedidos entrega, CancellationToken ct)
    {
        foreach (var (pedido, mercancia) in entrega.Vuelven)
        {
            await _reservas.ReservarParaOrigenAsync(pedido.EmpresaId, DecidirPedidoVenta.OrigenReserva, pedido.Id, pedido.NumeroCompleto, mercancia, pedido.ClienteId, pedido.AlmacenId, ct).ConfigureAwait(false);
        }
    }
}
