using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Datos para anular una factura.</summary>
public sealed record AnularFacturaComando(string Motivo);

/// <summary>
/// Caso de uso: <b>anular</b> una factura emitida conforme a la ley antifraude. La factura no se
/// borra ni se modifica en sus importes: cambia a estado <c>Anulada</c>, se guarda el motivo y se
/// genera un <b>registro de anulación</b> VeriFactu con su huella encadenada. Y deshace lo que la
/// emisión hizo fuera de la factura: revierte su <b>contabilización</b> (contrasiento, o cancela el
/// pendiente), devuelve al <b>stock</b> lo que descontó y la saca de la <b>cartera</b> (una factura anulada
/// no se cobra ni se remesa). Además libera su <b>origen</b>: los albaranes y el pedido de venta vuelven a tener
/// pendiente de facturar lo que ella facturó (y de servir lo que salió con ella, que se vuelve a reservar), el
/// presupuesto aceptado vuelve a borrador y el proyecto queda sin facturar. No se anula una factura con
/// cobros (hay que deshacerlos antes), ni la que va en una carta de porte, ni aquella de la que el cliente ya ha devuelto algo, ni una rectificativa (se corrige con otra
/// rectificativa).
/// </summary>
public sealed class AnularFactura
{
    private readonly IRepositorioFacturas _facturas;
    private readonly IConsultaEmpresas _empresas;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly IReversionContable _reversion;
    private readonly IConsultaPagosDocumento _cobros;
    private readonly IStockVentas _stock;
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IRepositorioDevolucionesVenta _devoluciones;
    private readonly DevolucionesDeAlbaran _devolucionesDeAlbaran;
    private readonly ContabilidadAlbaranes _contabilidadAlbaranes;
    private readonly DespacharSalida _despachar;
    private readonly IRepositorioPresupuestos _presupuestos;
    private readonly PresupuestosEnPedidos _enPresupuestos;
    private readonly IReservasStock _reservas;
    private readonly IProyectosFacturacion _proyectos;
    private readonly IConsultaCartasPorte _cartas;
    private readonly IControlBloqueoDocumentos _control;
    private readonly IReloj _reloj;

    public AnularFactura(
        IRepositorioFacturas facturas,
        IConsultaEmpresas empresas,
        IUnidadDeTrabajoFacturacion unidadDeTrabajo,
        IReversionContable reversion,
        IConsultaPagosDocumento cobros,
        IStockVentas stock,
        IRepositorioPedidosVenta pedidos,
        IRepositorioAlbaranesVenta albaranes,
        IRepositorioDevolucionesVenta devoluciones,
        DevolucionesDeAlbaran devolucionesDeAlbaran,
        ContabilidadAlbaranes contabilidadAlbaranes,
        DespacharSalida despachar,
        IRepositorioPresupuestos presupuestos,
        PresupuestosEnPedidos enPresupuestos,
        IReservasStock reservas,
        IProyectosFacturacion proyectos,
        IConsultaCartasPorte cartas,
        IControlBloqueoDocumentos control,
        IReloj reloj)
    {
        _facturas = facturas;
        _empresas = empresas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _reversion = reversion;
        _cobros = cobros;
        _stock = stock;
        _pedidos = pedidos;
        _albaranes = albaranes;
        _devoluciones = devoluciones;
        _devolucionesDeAlbaran = devolucionesDeAlbaran;
        _contabilidadAlbaranes = contabilidadAlbaranes;
        _despachar = despachar;
        _presupuestos = presupuestos;
        _enPresupuestos = enPresupuestos;
        _reservas = reservas;
        _proyectos = proyectos;
        _cartas = cartas;
        _control = control;
        _reloj = reloj;
    }

    /// <summary>Tipo de documento de origen con el que se encoló la contabilización de la factura.</summary>
    public static string OrigenContable(Factura factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        return factura.TipoFactura == TipoFactura.Simplificada ? "Ticket" : OrigenesContabilizacion.FacturaVenta;
    }

    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, Guid facturaId, AnularFacturaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        await _unidadDeTrabajo.BloquearAsync(Turnos.De("rectificar", facturaId), ct).ConfigureAwait(false);
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        var factura = await _facturas.ObtenerPorIdAsync(facturaId, ct).ConfigureAwait(false);
        if (factura is null)
        {
            return Resultado.Fallo<FacturaDto>(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."));
        }

        if (factura.TipoFactura == TipoFactura.Rectificativa && factura.Estado == EstadoFactura.Emitida)
        {
            return Resultado.Fallo<FacturaDto>(Error.Conflicto("factura.rectificativa_no_anulable",
                "Una rectificativa no se anula: emite otra rectificativa que la corrija."));
        }

        // Lo que ya se declaró no se quita de su periodo: se corrige en el de ahora.
        if (factura.Estado == EstadoFactura.Emitida && await _control.NoDejaTocarAsync(empresaId, factura.TipoFactura == TipoFactura.Simplificada ? TipoDocumento.Ticket : TipoDocumento.Factura,
                factura.FechaEmision, "factura", factura.TipoFactura == TipoFactura.Simplificada ? $"El ticket {factura.NumeroCompleto}" : $"La factura {factura.NumeroCompleto}",
                factura.EsCanje ? "abre el periodo si hay que anularla" : "haz una rectificativa", ct).ConfigureAwait(false) is { } cerrado)
        {
            return Resultado.Fallo<FacturaDto>(cerrado);
        }

        if (factura.EsCanje)
        {
            return await AnularCanjeAsync(empresaId, factura, comando.Motivo, ct).ConfigureAwait(false);
        }

        if (factura.Estado == EstadoFactura.Emitida)
        {
            if (factura.CanjeadaEnNumero is { } suya)
            {
                return Resultado.Fallo<FacturaDto>(Error.Conflicto("factura.canjeada", $"El ticket se cambió por la factura {suya}: anúlala antes."));
            }

            if (await _facturas.ListarDiferenciasAsync(empresaId, [facturaId], ct).ConfigureAwait(false) is [var correccion, ..])
            {
                return Resultado.Fallo<FacturaDto>(Error.Conflicto("factura.corregida",
                    $"La factura ya está corregida por la {correccion.NumeroCompleto}: para dejarla sin efecto, rectifícala también y quita lo que queda."));
            }

            if (await _devoluciones.RecibidasDeFacturasAsync(empresaId, [facturaId], ct).ConfigureAwait(false) is [var devolucion, ..])
            {
                return Resultado.Fallo<FacturaDto>(Error.Conflicto("factura.con_devolucion",
                    $"El cliente ya ha devuelto algo de la factura con la devolución {devolucion.NumeroCompleto}: abónala desde ella o, si al final no lo devolvió, anúlala."));
            }

            var cobrado = await _cobros.TotalCobradoFacturaAsync(empresaId, facturaId, ct).ConfigureAwait(false);
            if (cobrado != 0m)
            {
                return Resultado.Fallo<FacturaDto>(Error.Conflicto("factura.con_cobros",
                    $"La factura tiene cobros registrados ({cobrado:F2} €). Deshaz los cobros antes de anularla, o emite una rectificativa."));
            }

            if (await _cobros.RemesaPendienteFacturaAsync(empresaId, facturaId, ct).ConfigureAwait(false) is { } remesa)
            {
                return Resultado.Fallo<FacturaDto>(Error.Conflicto("factura.en_remesa",
                    $"La factura va en la remesa de adeudos nº {remesa}, que el banco aún puede cargar. Anula la remesa o devuelve sus adeudos antes de anular la factura."));
            }

            if (await _cartas.DeEntregasAsync(empresaId, [], [facturaId], ct).ConfigureAwait(false) is [var carta, ..])
            {
                return Resultado.Fallo<FacturaDto>(Error.Conflicto("factura.con_carta",
                    $"Lo que entrega la factura va en la carta de porte {carta.NumeroCompleto}: {(carta.Envios > 1 ? "quítala de la carta antes, o anula la carta" : "anula la carta antes")}."));
            }
        }

        var emisor = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        var huellaAnterior = await _facturas.UltimaHuellaAsync(empresaId, ct).ConfigureAwait(false);

        var r = factura.Anular(comando.Motivo, emisor?.Nif ?? string.Empty, huellaAnterior, _reloj.Ahora);
        if (r.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(r.Error);
        }

        // Origen: el pedido vuelve a tener pendiente lo que esta factura facturó, y el presupuesto aceptado
        // con ella vuelve a estar pendiente. Se guarda junto con la anulación (misma unidad de trabajo).
        var pedidos = await _pedidos.ListarPorFacturaAsync(factura.Id, ct).ConfigureAwait(false);
        var cancelados = PresupuestosEnPedidos.DeCancelados(pedidos);
        var recontabilizados = new List<Guid>();
        foreach (var albaran in await _albaranes.ListarPorFacturaAsync(empresaId, factura.Id, ct).ConfigureAwait(false))
        {
            // Si lo que quedaba de él se cerró sin factura, se abre entero: hay que volver a decidir qué se hace con todo lo entregado.
            var estabaCerrado = albaran.Reabrir().EsCorrecto;
            if (estabaCerrado)
            {
                PedidosDeAlbaran.Reabrir(albaran, pedidos);
            }

            // Lo que devolvió el cliente y estaba por abonar ya no hay que abonarlo: se descuenta de lo que vuelve a quedar por facturar.
            var descontado = DevolucionesDeAlbaran.Descontado(albaran);
            albaran.LiberarFactura(factura.Id);
            if (await _devolucionesDeAlbaran.PonerAlDiaAsync(albaran, descontado, ct).ConfigureAwait(false) || estabaCerrado)
            {
                recontabilizados.Add(await _contabilidadAlbaranes.RenovarAsync(albaran, ct).ConfigureAwait(false));
            }
        }

        var aReservar = new List<(PedidoVenta Pedido, IReadOnlyList<(LineaPedidoVenta Linea, decimal Cantidad)> Lineas)>();
        foreach (var pedido in pedidos)
        {
            var vuelveAServir = pedido.LiberarFactura(factura.Id);
            if (vuelveAServir.Count > 0 && pedido.Estado is not EstadoPedidoVenta.Cancelado)
            {
                aReservar.Add((pedido, vuelveAServir));
            }
        }

        // El presupuesto que se facturó entero vuelve a estar pendiente; al que se facturó en parte se le devuelve esa parte.
        var ofrecidas = factura.Lineas.Where(l => l is { PresupuestoId: not null, LineaPresupuestoId: not null }).ToLookup(l => l.PresupuestoId!.Value, l => (l.LineaPresupuestoId!.Value, l.Cantidad));
        foreach (var presupuesto in (await _presupuestos.ListarPorFacturaAsync(factura.Id, ct).ConfigureAwait(false))
            .UnionBy(await _presupuestos.ListarPorIdsAsync(empresaId, ofrecidas.Select(o => o.Key).ToList(), ct).ConfigureAwait(false), p => p.Id))
        {
            if (!presupuesto.Reabrir(factura.Id))
            {
                presupuesto.DeshacerEntrega([.. ofrecidas[presupuesto.Id]]);
            }

            presupuesto.LiberarCargosFijos(factura.Id);
        }

        await _enPresupuestos.DevolverAsync(empresaId, cancelados, ct).ConfigureAwait(false);
        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);

        if (recontabilizados.Count > 0)
        {
            await _despachar.EjecutarAsync(ct: ct).ConfigureAwait(false);
            foreach (var anterior in recontabilizados)
            {
                await _contabilidadAlbaranes.DeshacerAsync(empresaId, anterior, ct).ConfigureAwait(false);
            }
        }

        // Contabilidad: contrasiento si ya estaba contabilizada; si seguía pendiente, se cancela.
        await _reversion.RevertirAsync(empresaId, OrigenContable(factura), factura.Id, ct).ConfigureAwait(false);

        // Existencias: vuelve a donde salió lo que la factura sacó del almacén (mejor esfuerzo, como al
        // emitir). Lo entregado antes con albarán no lo sacó la factura y sigue entregado.
        var lineas = factura.Lineas
            .SelectMany(l => l.MercanciaQueMueve)
            .Select(m => new LineaVenta(m.ProductoId, m.Cantidad))
            .ToList();
        if (lineas.Count > 0)
        {
            await _stock.ReponerVentaAsync(empresaId, lineas, $"Anulación de {factura.NumeroCompleto}", factura.AlmacenId, factura.NumeroCompleto,
                documento: new DocumentoOrigen(factura.TipoFactura == TipoFactura.Simplificada ? OrigenesMovimiento.Ticket : OrigenesMovimiento.Factura, factura.Id), ct: ct).ConfigureAwait(false);
        }

        // Lo que la factura sirvió en una venta directa vuelve a estar pendiente de servir: se reserva de nuevo.
        foreach (var (pedido, vuelven) in aReservar)
        {
            var reservas = vuelven
                .SelectMany(x => x.Linea.Mercancia(x.Cantidad))
                .Select(m => new LineaAReservar(m.ProductoId, m.Cantidad))
                .ToList();
            if (reservas.Count > 0)
            {
                await _reservas.ReservarParaOrigenAsync(empresaId, DecidirPedidoVenta.OrigenReserva, pedido.Id, pedido.NumeroCompleto, reservas, pedido.ClienteId, pedido.AlmacenId, ct).ConfigureAwait(false);
            }
        }

        // Proyecto: si se facturó con esta factura, queda otra vez sin facturar (su margen deja de contar el ingreso).
        await _proyectos.LiberarFacturaAsync(empresaId, factura.Id, ct).ConfigureAwait(false);

        return Resultado.Ok(FacturaDto.Desde(factura));
    }

    /// <summary>
    /// La que se hizo a cambio de tickets se anula sola: la venta, los cobros y la mercancía son de ellos, que siguen valiendo y se pueden volver a cambiar por otra.
    /// </summary>
    private async Task<Resultado<FacturaDto>> AnularCanjeAsync(Guid empresaId, Factura factura, string motivo, CancellationToken ct)
    {
        var ids = factura.Canjeados.Select(t => t.Id).Order().ToList();
        foreach (var id in ids)
        {
            await _unidadDeTrabajo.BloquearAsync(Turnos.De("rectificar", id), ct).ConfigureAwait(false);
        }

        // La que le dijo al cliente lo que cambiaba en esta no tiene sentido sin ella.
        var despues = (await _facturas.ListarDiferenciasAsync(empresaId, ids, ct).ConfigureAwait(false)).FirstOrDefault(c => c.CanjeadaEnId is { } en && en != factura.Id);
        if (factura.Estado == EstadoFactura.Emitida && despues is not null)
        {
            return Resultado.Fallo<FacturaDto>(Error.Conflicto("factura.con_otra_despues",
                $"Lo que se corrigió después de hacer esta factura está en la {despues.CanjeadaEnNumero}: anúlala antes."));
        }

        var emisor = await _empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        var anulada = factura.Anular(motivo, emisor?.Nif ?? string.Empty, await _facturas.UltimaHuellaAsync(empresaId, ct).ConfigureAwait(false), _reloj.Ahora);
        if (anulada.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(anulada.Error);
        }

        foreach (var ticket in (await _facturas.ListarPorIdsAsync(empresaId, ids, ct).ConfigureAwait(false)).Where(t => t.CanjeadaEnId == factura.Id))
        {
            ticket.DeshacerCanje();
        }

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(FacturaDto.Desde(factura));
    }
}
