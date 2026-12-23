using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Cuánto se factura de una línea de un albarán.</summary>
public sealed record LineaAlbaranAFacturar(Guid LineaAlbaranId, decimal Cantidad);

/// <summary>Factura uno o varios albaranes del mismo cliente en una sola factura.</summary>
/// <param name="Lineas">Lo que se factura ahora de cada línea. Null = todo lo pendiente.</param>
/// <param name="Observaciones">Null = las de los albaranes.</param>
/// <param name="Referencia">Null = la que tenga todo lo que se factura: el número que da el cliente a su pedido o la referencia del albarán.</param>
/// <param name="TotalPrevisto">El total que se ha enseñado antes de emitirla. Si ya no saldría ese, no se emite.</param>
/// <param name="FormaPagoId">Null = la de los albaranes, que ha de ser la misma en todos o, si no la dicen, la del cliente.</param>
/// <param name="SinCargosFijosDe">Los pedidos, presupuestos y albaranes cuyos cargos de importe fijo van en otra factura.</param>
public sealed record FacturarAlbaranesComando(IReadOnlyList<Guid> AlbaranIds, DateOnly? FechaEmision = null, int? DiasVencimiento = null, Guid? FormaPagoId = null,
    IReadOnlyList<LineaAlbaranAFacturar>? Lineas = null, string? Serie = null, string? Observaciones = null, string? Referencia = null,
    decimal? TotalPrevisto = null, IReadOnlyList<Guid>? SinCargosFijosDe = null);

/// <param name="FormaPagoId">Null = la del pedido o, si no la dice, la del cliente.</param>
public sealed record FacturarPedidoVentaComando(DateOnly? FechaEmision = null, int? DiasVencimiento = null, Guid? FormaPagoId = null);

/// <summary>
/// Factura lo entregado con albarán: una factura de verdad (numeración, VeriFactu, vencimientos y contabilización) con los precios de los albaranes, que no
/// vuelve a sacar la mercancía del almacén. La factura y lo que se anota en los albaranes y en sus pedidos se guardan juntos o no se guarda nada.
/// </summary>
public sealed class FacturarAlbaranesVenta
{
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IRepositorioPresupuestos _presupuestos;
    private readonly EmitirFactura _emitir;
    private readonly CalculoPendienteFacturar _pendiente;
    private readonly IReservasStock _reservas;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly AlxorCore.Terceros.Aplicacion.IConsultaClientes _clientes;
    private readonly IReloj _reloj;

    public FacturarAlbaranesVenta(IRepositorioAlbaranesVenta albaranes, IRepositorioPedidosVenta pedidos, IRepositorioPresupuestos presupuestos, EmitirFactura emitir, CalculoPendienteFacturar pendiente,
        IReservasStock reservas, CabecerasDeVenta cabeceras, AlxorCore.Terceros.Aplicacion.IConsultaClientes clientes, IReloj reloj)
    {
        _albaranes = albaranes;
        _pedidos = pedidos;
        _presupuestos = presupuestos;
        _emitir = emitir;
        _pendiente = pendiente;
        _reservas = reservas;
        _cabeceras = cabeceras;
        _clientes = clientes;
        _reloj = reloj;
    }

    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, FacturarAlbaranesComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var ids = (comando.AlbaranIds ?? []).Where(id => id != Guid.Empty).Distinct().ToList();
        if (ids.Count == 0)
        {
            return Resultado.Fallo<FacturaDto>(Error.Validacion("albaranventa.sin_albaranes", "Elige qué albaranes se facturan."));
        }

        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        var albaranes = await _albaranes.ListarPorIdsAsync(empresaId, ids, ct).ConfigureAwait(false);
        return albaranes.Count < ids.Count
            ? Resultado.Fallo<FacturaDto>(ObtenerAlbaranVenta.NoExiste())
            : await FacturarAsync(empresaId, albaranes, comando, ct).ConfigureAwait(false);
    }

    /// <summary>Cómo saldría la factura de esos albaranes. No guarda nada.</summary>
    internal async Task<Resultado<FacturaPrevista>> PreverAsync(Guid empresaId, IReadOnlyList<AlbaranVenta> albaranes, FacturarAlbaranesComando comando, CancellationToken ct)
    {
        var preparada = await PrepararAsync(empresaId, albaranes, comando, ct).ConfigureAwait(false);
        return preparada.EsCorrecto
            ? await _emitir.PreverAsync(empresaId, preparada.Valor.Factura, preparada.Valor.Origen, ct).ConfigureAwait(false)
            : Resultado.Fallo<FacturaPrevista>(preparada.Error);
    }

    /// <summary>Factura esos albaranes, ya leídos con la empresa bloqueada.</summary>
    internal async Task<Resultado<FacturaDto>> FacturarAsync(Guid empresaId, IReadOnlyList<AlbaranVenta> albaranes, FacturarAlbaranesComando comando, CancellationToken ct)
    {
        var preparada = await PrepararAsync(empresaId, albaranes, comando, ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(preparada.Error);
        }

        var emitida = await _emitir.DeAlbaranesAsync(empresaId, preparada.Valor.Factura, preparada.Valor.Origen, ct).ConfigureAwait(false);
        if (emitida.EsFallo)
        {
            return emitida;
        }

        // De un pedido entregado del todo no ha de quedar nada reservado.
        foreach (var pedido in preparada.Valor.Pedidos.Where(p => p.Lineas.All(l => l.PendienteServir <= 0m)))
        {
            await _reservas.LiberarPorOrigenAsync(empresaId, DecidirPedidoVenta.OrigenReserva, pedido.Id, ct).ConfigureAwait(false);
        }

        return emitida;
    }

    private async Task<Resultado<(EmitirFacturaComando Factura, OrigenFactura Origen, IReadOnlyCollection<PedidoVenta> Pedidos)>> PrepararAsync(Guid empresaId, IReadOnlyList<AlbaranVenta> albaranes,
        FacturarAlbaranesComando comando, CancellationToken ct)
    {
        static Resultado<(EmitirFacturaComando, OrigenFactura, IReadOnlyCollection<PedidoVenta>)> No(Error error) =>
            Resultado.Fallo<(EmitirFacturaComando, OrigenFactura, IReadOnlyCollection<PedidoVenta>)>(error);

        var primero = albaranes[0];
        if (albaranes.FirstOrDefault(a => a.ClienteId != primero.ClienteId) is { } deOtro)
        {
            return No(Error.Validacion("albaranventa.varios_clientes",
                $"El albarán {primero.NumeroCompleto} es de {primero.ClienteNombre} y el {deOtro.NumeroCompleto}, de {deOtro.ClienteNombre}: cada factura va a un solo cliente."));
        }

        foreach (var a in albaranes)
        {
            if (a.PuedeFacturarse() is { EsFallo: true } no)
            {
                return No(no.Error);
            }
        }

        var fecha = comando.FechaEmision ?? _reloj.Hoy;
        if (albaranes.MaxBy(a => a.Fecha) is { } ultimo && ultimo.Fecha > fecha)
        {
            return No(Error.Validacion("albaranventa.fecha_factura",
                $"El albarán {ultimo.NumeroCompleto} es del {ultimo.Fecha:dd/MM/yyyy}: la factura no puede tener una fecha anterior."));
        }

        var elegidas = Elegir(albaranes, comando.Lineas);
        if (elegidas.EsFallo)
        {
            return No(elegidas.Error);
        }

        var formaPago = await FormaPagoAsync(empresaId, albaranes, comando.FormaPagoId, ct).ConfigureAwait(false);
        if (formaPago.EsFallo)
        {
            return No(formaPago.Error);
        }

        var lineas = elegidas.Valor;
        var pedidos = (await _pedidos.ListarPorIdsAsync(empresaId, lineas.Select(l => l.Linea.PedidoId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false)).ToDictionary(p => p.Id);

        var presupuestos = await _presupuestos.ListarPorIdsAsync(empresaId, lineas.Where(l => l.Linea.PedidoId is null).Select(l => l.Linea.PresupuestoId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false);
        var documentos = new DocumentosDeEntregas(pedidos.Values, presupuestos);

        // Lo que estos albaranes ya sumaban en el riesgo del cliente deja de estar pendiente de facturar: no se cuenta dos veces.
        var yaContado = await _pendiente.ImporteAsync(empresaId, PendienteVentas.De(lineas, documentos), ct).ConfigureAwait(false);
        var conFijos = pedidos.Values.Concat<IDocumentoConCargos>(presupuestos).Concat(lineas.Select(l => l.Albaran).Distinct())
            .Where(d => d.CargosFijosPendientes() && comando.SinCargosFijosDe?.Contains(d.Id) != true).Select(d => d.Id).ToHashSet();
        var origen = new OrigenFactura(yaContado, factura => Anotar(factura.Id, lineas, documentos, conFijos), TotalPrevisto: comando.TotalPrevisto, Cargos: Cargos(lineas, documentos, conFijos));
        return Resultado.Ok<(EmitirFacturaComando, OrigenFactura, IReadOnlyCollection<PedidoVenta>)>((Comando(comando with { FormaPagoId = formaPago.Valor }, fecha, albaranes, lineas, pedidos), origen, pedidos.Values));
    }

    /// <summary>Cómo se cobra la factura: como se diga o como digan los albaranes, si coinciden. Null = como diga la ficha del cliente.</summary>
    private async Task<Resultado<Guid?>> FormaPagoAsync(Guid empresaId, IReadOnlyList<AlbaranVenta> albaranes, Guid? dicha, CancellationToken ct)
    {
        var primero = albaranes[0];
        if (dicha is not null || albaranes.All(a => a.FormaPagoId == primero.FormaPagoId))
        {
            return Resultado.Ok(dicha ?? primero.FormaPagoId);
        }

        // La del cliente es la misma, se haya puesto en el albarán o no.
        var habitual = await _clientes.ObtenerAsync(primero.ClienteId, ct).ConfigureAwait(false) is { } cliente ? await _cabeceras.HabitualAsync(empresaId, cliente, ct).ConfigureAwait(false) : null;
        return albaranes.FirstOrDefault(a => (a.FormaPagoId ?? habitual?.Id) != (primero.FormaPagoId ?? habitual?.Id)) is not { } otro ? Resultado.Ok<Guid?>(null)
            : Resultado.Fallo<Guid?>(Error.Validacion("albaranventa.formas_pago",
                $"El albarán {primero.NumeroCompleto} se cobra {Como(primero)} y el {otro.NumeroCompleto}, {Como(otro)}: elige cómo se cobra la factura."));

        string Como(AlbaranVenta a) => (a.FormaPagoNombre ?? habitual?.Nombre) is { } nombre ? $"con «{nombre}»" : "sin forma de pago";
    }

    /// <summary>Las líneas que se facturan y cuánto de cada una, por albarán, con las de cada pedido seguidas.</summary>
    private static Resultado<List<EntregaAFacturar>> Elegir(IReadOnlyList<AlbaranVenta> albaranes, IReadOnlyList<LineaAlbaranAFacturar>? pedidas)
    {
        var pendientes = albaranes.OrderBy(a => a.Fecha).ThenBy(a => a.Numero)
            .SelectMany(a => a.Lineas.Where(l => l.PendienteFacturar > 0m).GroupBy(l => l.PedidoId).SelectMany(p => p).Select(l => new EntregaAFacturar(a, l, l.PendienteFacturar))).ToList();
        if (pedidas is null)
        {
            return Resultado.Ok(pendientes);
        }

        var cantidades = pedidas.Where(p => p.Cantidad != 0m).GroupBy(p => p.LineaAlbaranId).ToDictionary(g => g.Key, g => g.Sum(p => p.Cantidad));
        if (cantidades.Count == 0)
        {
            return Resultado.Fallo<List<EntregaAFacturar>>(Error.Validacion("albaranventa.nada_que_facturar", "Indica qué se factura."));
        }

        var elegidas = new List<EntregaAFacturar>();
        foreach (var p in pendientes)
        {
            if (cantidades.Remove(p.Linea.Id, out var cantidad))
            {
                if (cantidad < 0m || cantidad > p.Cantidad)
                {
                    return Resultado.Fallo<List<EntregaAFacturar>>(Error.Validacion("albaranventa.cantidad_factura",
                        $"De «{p.Linea.Descripcion}» quedan {p.Cantidad.EnEspanol()} por facturar en el albarán {p.Albaran.NumeroCompleto}."));
                }

                elegidas.Add(p with { Cantidad = cantidad });
            }
        }

        return cantidades.Count > 0
            ? Resultado.Fallo<List<EntregaAFacturar>>(Error.Validacion("albaranventa.linea_desconocida", "Una de las líneas ya está facturada o no es de esos albaranes."))
            : Resultado.Ok(elegidas);
    }

    /// <summary>
    /// La factura: las líneas con lo que dice su albarán y, en la cabecera, lo que todos tienen igual. Lo que no coincide lo pone la ficha del cliente.
    /// </summary>
    private static EmitirFacturaComando Comando(FacturarAlbaranesComando comando, DateOnly fecha, IReadOnlyList<AlbaranVenta> albaranes, IReadOnlyList<EntregaAFacturar> lineas,
        IReadOnlyDictionary<Guid, PedidoVenta> pedidos)
    {
        var a = albaranes[0];
        var suyas = lineas.Select(l => SuReferencia(l, pedidos)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        bool Igual<T>(Func<AlbaranVenta, T> dato) => albaranes.All(x => EqualityComparer<T>.Default.Equals(dato(x), dato(a)));

        // La de un albarán con varios pedidos solo vale para toda la factura si ninguno tiene la suya y van todos.
        var facturados = lineas.Select(l => l.Linea.PedidoId).ToHashSet();
        var escritaAMano = Igual(x => x.Referencia) && pedidos.Values.All(p => p.Referencia is null) && albaranes.All(x => x.PedidoIds.All(id => facturados.Contains(id)));
        return new EmitirFacturaComando(
            a.ClienteId,
            lineas.Select(l => new LineaComando(l.Cantidad, l.Linea.Descripcion, l.Linea.PrecioUnitario, l.Linea.CodigoIva, l.Linea.PorcentajeDescuento, l.Linea.ProductoId, l.Linea.CosteUnitario,
                CantidadEntregada: l.Cantidad)
            {
                Instantanea = l.Linea.Instantanea(),
                Origen = new OrigenDeLinea(new AlbaranDeLinea(l.Albaran.Id, l.Albaran.NumeroCompleto, l.Albaran.Fecha), Pedido(l, pedidos), SuReferencia(l, pedidos)),
            }).ToList(),
            fecha,
            FechaOperacion: albaranes.Max(x => x.Fecha),
            Serie: comando.Serie,
            DiasVencimiento: comando.DiasVencimiento,
            FormaPagoId: comando.FormaPagoId,
            CentroCosteId: Igual(x => x.CentroCosteId) ? a.CentroCosteId : null,
            Referencia: comando.Referencia ?? (suyas is [{ } unica] ? unica : escritaAMano ? a.Referencia : null),
            Observaciones: comando.Observaciones ?? string.Join("\n", albaranes.Select(x => x.Observaciones).OfType<string>().Distinct(StringComparer.Ordinal)),
            ComercialId: Igual(x => x.ComercialId) ? a.ComercialId : null,
            AlmacenId: Igual(x => x.AlmacenId) ? a.AlmacenId : null,
            DireccionEnvio: Igual(x => x.DireccionEnvio) ? a.DireccionEnvio : null,
            Incoterm: Igual(x => x.Incoterm) ? a.Incoterm ?? string.Empty : null,
            TransportistaId: Igual(x => x.TransportistaId) ? a.TransportistaId : null,
            Portes: Igual(x => x.Portes) ? a.Portes : null);
    }

    private static PedidoDeLinea? Pedido(EntregaAFacturar l, IReadOnlyDictionary<Guid, PedidoVenta> pedidos) =>
        l.Linea.PedidoId is { } id && pedidos.TryGetValue(id, out var p) ? new PedidoDeLinea(p.Id, p.NumeroCompleto) : null;

    private static string? SuReferencia(EntregaAFacturar l, IReadOnlyDictionary<Guid, PedidoVenta> pedidos) =>
        SuReferencia(l.Albaran, l.Linea.PedidoId is { } id ? pedidos.GetValueOrDefault(id) : null);

    /// <summary>El número que le da el cliente a su pedido o, si no lo ha dicho, la referencia del albarán, salvo que en él vaya lo de varios pedidos.</summary>
    internal static string? SuReferencia(AlbaranVenta albaran, PedidoVenta? pedido) => pedido?.Referencia ?? (albaran.PedidoIds.Count < 2 ? albaran.Referencia : null);

    /// <summary>
    /// Los cargos y abonos que van aparte de los pedidos, de los presupuestos que se entregaron sin pedido y de los propios albaranes, cada uno sobre lo suyo.
    /// Los de importe fijo solo van en la primera factura; los demás, en todas. Si la factura lleva algo más, dicen de qué documento son.
    /// </summary>
    private static List<CargoAparte> Cargos(IReadOnlyList<EntregaAFacturar> entregas, DocumentosDeEntregas documentos, HashSet<Guid> conFijos)
    {
        var fuentes = documentos.Repartir(entregas).Select(x => (x.Documento, x.Entregas))
            .Concat(entregas.GroupBy(e => e.Albaran).Select(g => (Documento: (IDocumentoConCargos)g.Key, Entregas: (IReadOnlyList<EntregaAFacturar>)g.ToList())));
        var cargos = new List<CargoAparte>();
        foreach (var (documento, suyas) in fuentes)
        {
            var deQuien = suyas.Count == entregas.Count ? string.Empty : $" ({documento switch { PedidoVenta => "pedido", Presupuesto => "presupuesto", _ => "albarán" }} {documento.NumeroCompleto})";
            cargos.AddRange(documento.CargosDe(suyas.Select(e => e.ParaCargos()).ToList(), conFijos.Contains(documento.Id))
                .Select(c => c with { Cargo = c.Cargo with { Concepto = c.Cargo.Concepto + deQuien } }));
        }

        return cargos;
    }

    /// <summary>Anota la factura en los albaranes, en sus pedidos y en los presupuestos.</summary>
    private static Resultado Anotar(Guid facturaId, IReadOnlyList<EntregaAFacturar> lineas, DocumentosDeEntregas documentos, HashSet<Guid> conFijos)
    {
        foreach (var suyas in lineas.GroupBy(l => l.Albaran))
        {
            if (suyas.Key.Facturar(facturaId, suyas.Select(l => (l.Linea.Id, l.Cantidad)).ToList(), conFijos.Contains(suyas.Key.Id)) is { EsFallo: true } no)
            {
                return no;
            }
        }

        foreach (var presupuesto in documentos.Presupuestos.Where(p => conFijos.Contains(p.Id)))
        {
            presupuesto.AnotarCargosFijos(facturaId);
        }

        foreach (var pedido in documentos.Pedidos)
        {
            var suyas = lineas.Where(l => l.Linea.PedidoId == pedido.Id && l.Linea.LineaPedidoId is not null).GroupBy(l => l.Linea.LineaPedidoId!.Value)
                .Select(g => new LineaAFacturarPedido(pedido.Lineas.Single(l => l.Id == g.Key), g.Sum(l => l.Cantidad), g.Sum(l => l.Cantidad))).ToList();
            if (pedido.Facturar(facturaId, suyas, conFijos.Contains(pedido.Id)) is { EsFallo: true } no)
            {
                return no;
            }
        }

        return Resultado.Ok();
    }
}

/// <summary>
/// Factura un pedido de venta: lo entregado con albarán y aún no facturado o, si no se entregó nada, el pedido entero (venta directa: la mercancía sale con la
/// factura). Un pedido puede facturarse en varias veces, a medida que se entrega.
/// </summary>
public sealed class FacturarPedidoVenta
{
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly FacturarAlbaranesVenta _facturarAlbaranes;
    private readonly EmitirFactura _emitir;
    private readonly IReservasStock _reservas;

    public FacturarPedidoVenta(IRepositorioPedidosVenta pedidos, IRepositorioAlbaranesVenta albaranes, FacturarAlbaranesVenta facturarAlbaranes, EmitirFactura emitir, IReservasStock reservas)
    {
        _pedidos = pedidos;
        _albaranes = albaranes;
        _facturarAlbaranes = facturarAlbaranes;
        _emitir = emitir;
        _reservas = reservas;
    }

    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, Guid pedidoId, FacturarPedidoVentaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        var pedido = await _pedidos.ObtenerPorIdAsync(pedidoId, ct).ConfigureAwait(false);
        if (pedido is null)
        {
            return Resultado.Fallo<FacturaDto>(Error.NoEncontrado("pedidoventa.no_encontrado", "No se encontró el pedido."));
        }

        var preparada = pedido.PrepararFactura();
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(preparada.Error);
        }

        if (pedido.HayEntregas)
        {
            // Un albarán puede llevar además lo de otro pedido: aquí solo se factura lo de este.
            var albaranes = (await _albaranes.DePedidoAsync(empresaId, pedidoId, ct).ConfigureAwait(false)).Where(a => a.AdmiteFactura).ToList();
            var suyas = albaranes.SelectMany(a => a.Lineas).Where(l => l.PedidoId == pedidoId && l.PendienteFacturar > 0m).ToList();
            if (suyas.Count > 0)
            {
                return await _facturarAlbaranes.FacturarAsync(empresaId, albaranes.Where(a => a.Lineas.Any(suyas.Contains)).ToList(),
                    new FacturarAlbaranesComando([], comando.FechaEmision, comando.DiasVencimiento, comando.FormaPagoId, suyas.ConvertAll(l => new LineaAlbaranAFacturar(l.Id, l.PendienteFacturar))), ct)
                    .ConfigureAwait(false);
            }
        }

        return await DirectaAsync(empresaId, pedido, preparada.Valor, comando, ct).ConfigureAwait(false);
    }

    /// <summary>La factura hereda la cabecera del pedido y sus cargos y abonos. La mercancía sale con ella.</summary>
    private async Task<Resultado<FacturaDto>> DirectaAsync(Guid empresaId, PedidoVenta pedido, IReadOnlyList<LineaAFacturarPedido> aFacturar, FacturarPedidoVentaComando comando, CancellationToken ct)
    {
        var conCargosFijos = pedido.CargosFijosPendientes();
        var lineas = aFacturar.Select(x => new LineaComando(
            x.Cantidad, x.Linea.Descripcion, x.Linea.PrecioUnitario, x.Linea.CodigoIva, x.Linea.PorcentajeDescuento, x.Linea.ProductoId,
            CantidadEntregada: x.CantidadEntregada) { Instantanea = x.Linea.Instantanea(), Origen = new OrigenDeLinea(null, new PedidoDeLinea(pedido.Id, pedido.NumeroCompleto), pedido.Referencia) }).ToList();
        var factura = await _emitir.DePedidoAsync(empresaId, new EmitirFacturaComando(
            pedido.ClienteId, lineas, comando.FechaEmision, null, null, null, comando.DiasVencimiento, false, comando.FormaPagoId ?? pedido.FormaPagoId,
            CentroCosteId: pedido.CentroCosteId,
            Referencia: pedido.Referencia,
            Observaciones: pedido.Observaciones ?? string.Empty,
            ComercialId: pedido.ComercialId,
            AlmacenId: pedido.AlmacenId,
            DireccionEnvio: pedido.DireccionEnvio,
            Incoterm: pedido.Incoterm ?? string.Empty,
            TransportistaId: pedido.TransportistaId,
            Portes: pedido.Portes),
            pedido.Id, pedido.CargosDe(aFacturar.Select(x => x.Linea.ParaCargos(x.Cantidad)).ToList()), f => pedido.Facturar(f.Id, aFacturar, conCargosFijos), ct).ConfigureAwait(false);

        // Si ya no queda nada por servir, lo que siguiera reservado se restaría dos veces.
        if (factura.EsCorrecto && pedido.Lineas.All(l => l.PendienteServir <= 0m))
        {
            await _reservas.LiberarPorOrigenAsync(empresaId, DecidirPedidoVenta.OrigenReserva, pedido.Id, ct).ConfigureAwait(false);
        }

        return factura;
    }
}
