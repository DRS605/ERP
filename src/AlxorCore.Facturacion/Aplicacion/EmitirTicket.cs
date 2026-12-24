using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Lo que se vende en una línea de un ticket. Sin precio ni descuento, los que le tocan al cliente ese día por esa cantidad; un precio sin descuento va sin él, y un
/// descuento sin precio se aplica al de su tarifa.
/// </summary>
/// <param name="PrecioUnitario">El de una unidad sin IVA.</param>
/// <param name="Servicio">Si es de texto libre, que no es mercancía: no lleva recargo de equivalencia.</param>
public sealed record LineaTicket(
    decimal Cantidad,
    string? Descripcion = null,
    decimal? PrecioUnitario = null,
    string? CodigoIva = null,
    decimal? PorcentajeDescuento = null,
    Guid? ProductoId = null,
    decimal? CosteUnitario = null,
    bool Servicio = false)
{
    /// <summary>El de una unidad con el IVA dentro, como lo dice la etiqueta. Si se da, manda sobre <see cref="PrecioUnitario"/>.</summary>
    public decimal? PrecioConIva { get; init; }
}

/// <summary>Datos para emitir un ticket (factura simplificada), o la factura completa que pide el cliente en el mostrador.</summary>
/// <param name="ClienteId">Null = no se sabe quién es.</param>
/// <param name="FormaPagoId">Solo sin <see cref="Cobros"/>: si es de las que se cobran al momento, se cobra entero con ella.</param>
public sealed record EmitirTicketComando(
    IReadOnlyList<LineaTicket> Lineas,
    Guid? ClienteId = null,
    string? Serie = null,
    DateOnly? FechaEmision = null,
    Guid? FormaPagoId = null)
{
    /// <summary>El identificador que ha de llevar. Si ya hay uno emitido con él no se emite otro: quien no supo si llegó puede volver a pedirlo.</summary>
    public Guid? Id { get; init; }

    /// <summary>En qué caja se vende, que tiene que estar abierta. Hay que decirla para cobrar si la empresa lleva cajas.</summary>
    public Guid? CajaId { get; init; }

    /// <summary>De qué almacén sale. Null = del de la caja, del por defecto o, si no lo tiene, de donde haya.</summary>
    public Guid? AlmacenId { get; init; }

    /// <summary>Null = el del cliente. Vacío = ninguno.</summary>
    public Guid? ComercialId { get; init; }

    /// <summary>En vez del ticket, una factura completa.</summary>
    public bool Completa { get; init; }

    /// <summary>Con qué se paga. Si no llega al total, el resto lo queda a deber el cliente. Null = no se dice, y se cobra después.</summary>
    public IReadOnlyList<CobroMostrador>? Cobros { get; init; }

    /// <summary>El total que se le ha dicho al cliente. Si ya no saldría ese, no se emite.</summary>
    public decimal? TotalPrevisto { get; init; }
}

/// <summary>Cómo queda una línea del ticket que se está haciendo.</summary>
/// <param name="Precio">El de una unidad con IVA, sin el descuento.</param>
/// <param name="Importe">Lo que paga por ella el cliente, sin el recargo de equivalencia.</param>
/// <param name="DeDonde">De dónde sale su precio. Null si es el de la ficha del artículo o se ha puesto a mano.</param>
/// <param name="PrecioFijo">Su tarifa no deja cambiarlo.</param>
/// <param name="Hay">Lo que se puede vender de él. Null si no lleva control de existencias.</param>
public sealed record LineaTicketPrevista(string Descripcion, decimal Cantidad, string? Unidad, decimal Precio, decimal Descuento, decimal Importe, string CodigoIva, decimal PorcentajeIva, string? DeDonde,
    bool PrecioFijo, decimal? Hay);

/// <summary>Cómo quedaría el ticket que se está haciendo. No tiene número ni se guarda.</summary>
/// <param name="NecesitaFactura">Por qué no puede ser un ticket y ha de ser una factura completa. Null si puede.</param>
public sealed record TicketPrevisto(IReadOnlyList<LineaTicketPrevista> Lineas, decimal Base, decimal Iva, decimal Recargo, decimal Total, IReadOnlyList<LineaCuadroImpuestos> Impuestos, string Serie,
    string? NecesitaFactura, IReadOnlyList<string> Avisos)
{
    /// <summary>Por qué no se puede pagar en efectivo, ni entero ni en parte. Null si se puede.</summary>
    public string? SinEfectivo { get; init; }
}

/// <summary>
/// Caso de uso del mostrador: emite un <b>ticket</b> (factura simplificada) o, si el cliente la pide o la ley la exige, una factura completa. En los dos se vende a precio
/// de etiqueta, con el IVA dentro, y se cobra al momento. Por defecto los tickets van en la serie <c>T</c>.
/// </summary>
public sealed class EmitirTicket
{
    /// <summary>Serie por defecto de los tickets.</summary>
    public const string SeriePorDefecto = "T";

    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProductos _productos;
    private readonly IServicioNumeracion _numeracion;
    private readonly IResolverSerie _resolverSerie;
    private readonly IRepositorioFacturas _facturas;
    private readonly IConsultaEmpresas _empresas;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly IStockVentas _stock;
    private readonly IStockParaEntregar _existencias;
    private readonly EncolarSalida _encolarSalida;
    private readonly DespacharSalida _despacharSalida;
    private readonly IConsultaFormasPago _formasPago;
    private readonly ICondicionesTerceros _condiciones;
    private readonly IPagosAutomaticos _pagos;
    private readonly ICajasMostrador _cajas;
    private readonly IResolverIvaEmpresa _resolverIva;
    private readonly LineasDeVenta _lineasDeVenta;
    private readonly PlasticoEnVentas _plastico;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IControlBloqueoDocumentos _control;
    private readonly ControlRiesgoVenta _controlRiesgo;
    private readonly IConsultaAlmacenes _almacenes;
    private readonly IRepositorioComerciales _comerciales;
    private readonly EmitirFactura _factura;
    private readonly IUsuariosDeEmpresa _usuarios;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;
    private readonly IConsultaFamilias? _familias;
    private readonly ImputacionCentros? _centros;

    public EmitirTicket(
        IConsultaClientes clientes,
        IConsultaProductos productos,
        IServicioNumeracion numeracion,
        IResolverSerie resolverSerie,
        IRepositorioFacturas facturas,
        IConsultaEmpresas empresas,
        IUnidadDeTrabajoFacturacion unidadDeTrabajo,
        IStockVentas stock,
        IStockParaEntregar existencias,
        EncolarSalida encolarSalida,
        DespacharSalida despacharSalida,
        IConsultaFormasPago formasPago,
        ICondicionesTerceros condiciones,
        IPagosAutomaticos pagos,
        ICajasMostrador cajas,
        IResolverIvaEmpresa resolverIva,
        LineasDeVenta lineasDeVenta,
        PlasticoEnVentas plastico,
        ControlBloqueosTercero bloqueos,
        IControlBloqueoDocumentos control,
        ControlRiesgoVenta controlRiesgo,
        IConsultaAlmacenes almacenes,
        IRepositorioComerciales comerciales,
        EmitirFactura factura,
        IUsuariosDeEmpresa usuarios,
        IAvisosPeticion avisos,
        IReloj reloj,
        IConsultaFamilias? familias = null,
        ImputacionCentros? centros = null)
    {
        _clientes = clientes;
        _productos = productos;
        _numeracion = numeracion;
        _resolverSerie = resolverSerie;
        _facturas = facturas;
        _empresas = empresas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _stock = stock;
        _existencias = existencias;
        _encolarSalida = encolarSalida;
        _despacharSalida = despacharSalida;
        _formasPago = formasPago;
        _condiciones = condiciones;
        _pagos = pagos;
        _cajas = cajas;
        _resolverIva = resolverIva;
        _lineasDeVenta = lineasDeVenta;
        _plastico = plastico;
        _bloqueos = bloqueos;
        _control = control;
        _controlRiesgo = controlRiesgo;
        _almacenes = almacenes;
        _comerciales = comerciales;
        _factura = factura;
        _usuarios = usuarios;
        _avisos = avisos;
        _reloj = reloj;
        _familias = familias;
        _centros = centros;
    }

    /// <summary>Lo que suma lo que se está vendiendo, con las mismas comprobaciones que al emitirlo.</summary>
    public async Task<Resultado<TicketPrevisto>> PreverAsync(Guid empresaId, EmitirTicketComando comando, CancellationToken ct = default)
    {
        var preparado = await PrepararAsync(empresaId, comando, emitiendo: false, ct).ConfigureAwait(false);
        if (preparado.EsFallo)
        {
            return Resultado.Fallo<TicketPrevisto>(preparado.Error);
        }

        var p = preparado.Valor;
        Factura prevista;
        string serie;
        List<string> avisos = [];
        if (comando.Completa)
        {
            var quien = await _usuarios.ActualAsync(ct).ConfigureAwait(false);
            var calculada = await _factura.PreverEnMostradorAsync(empresaId, DeFactura(p, comando), quien.Id ?? Guid.Empty, Origen(null), ct).ConfigureAwait(false);
            if (calculada.EsFallo)
            {
                return Resultado.Fallo<TicketPrevisto>(calculada.Error);
            }

            (prevista, serie) = (calculada.Valor.Factura, calculada.Valor.Serie ?? SerieNumeracion.PrefijoFacturaPorDefecto);
            avisos.AddRange(calculada.Valor.Avisos);
        }
        else
        {
            var calculado = await CalcularAsync(empresaId, p, comando, ct).ConfigureAwait(false);
            if (calculado.EsFallo)
            {
                return Resultado.Fallo<TicketPrevisto>(calculado.Error);
            }

            (prevista, serie) = (calculado.Valor.Provisional, calculado.Valor.Serie);
        }

        var articulos = await _productos.ObtenerVariosAsync(p.Lineas.Select(l => l.ProductoId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false);
        var libro = await _lineasDeVenta.PreciosAsync(empresaId, comando.ClienteId, p.Fecha, articulos.Values.ToList(), ct).ConfigureAwait(false);
        var almacen = p.Almacen?.Id;
        var mueve = prevista.Lineas.SelectMany(l => l.MercanciaQueMueve).GroupBy(m => m.ProductoId).ToDictionary(g => g.Key, g => g.Sum(m => m.Cantidad));
        var hay = mueve.Count == 0 ? null : await _existencias.ObtenerAsync(empresaId, mueve.Keys, OrigenesMovimiento.Ticket, ct).ConfigureAwait(false);
        var lineas = prevista.Lineas.OrderBy(l => l.Orden).Take(p.Lineas.Count).Select((l, i) =>
        {
            var articulo = l.ProductoId is { } id ? articulos.GetValueOrDefault(id) : null;
            var suyo = articulo is null ? null : libro.Precio(articulo, l.Cantidad);
            return new LineaTicketPrevista(l.Descripcion, l.Cantidad, articulo?.Unidad, Redondeo.Dos(l.PrecioUnitario * (1m + (l.PorcentajeIva / 100m))), l.PorcentajeDescuento, l.Base + l.CuotaIva, l.CodigoIva, l.PorcentajeIva,
                suyo is null || p.Lineas[i].PrecioUnitario is not null ? null : DeDonde(suyo), suyo is { PermiteCambiar: false },
                l.ProductoId is { } suya && mueve.ContainsKey(suya) ? hay?.HayPara([], suya, almacen) : null);
        }).ToList();

        // Lo que solo sale en una línea ya lo dice ella con lo que hay: aquí, lo que falta entre varias o de lo que lleva dentro un kit.
        var faltan = mueve.Where(m => hay?.HayPara([], m.Key, almacen) < m.Value && !prevista.Lineas.Any(l => l.ProductoId == m.Key && l.Cantidad == m.Value)).ToList();
        var nombres = await _productos.ObtenerVariosAsync(faltan.Select(m => m.Key).ToList(), ct).ConfigureAwait(false);
        avisos.AddRange(faltan.Select(m => $"De «{nombres.GetValueOrDefault(m.Key)?.Nombre}» quedan {Math.Max(0m, hay!.HayPara([], m.Key, almacen) ?? 0m).EnEspanol()} y salen {m.Value.EnEspanol()}."));
        return Resultado.Ok(new TicketPrevisto(lineas, prevista.BaseImponible, prevista.CuotaIva, prevista.RecargoTotal, prevista.Total, FacturaDto.Desde(prevista).Impuestos, serie,
            comando.Completa ? null : NecesitaFactura(p.Ficha, prevista.Total), avisos) { SinEfectivo = SinEfectivo(p.Ficha, prevista.Total) });
    }

    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, EmitirTicketComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (comando.Id is { } suyo)
        {
            // Dos veces el mismo a la vez: el segundo espera y se encuentra el primero hecho.
            await _unidadDeTrabajo.BloquearAsync(Turnos.De("ticket", suyo), ct).ConfigureAwait(false);
            if (await _facturas.ObtenerPorIdAsync(suyo, ct).ConfigureAwait(false) is { } yaHecho)
            {
                return Resultado.Ok(FacturaDto.Desde(yaHecho));
            }
        }

        var preparado = await PrepararAsync(empresaId, comando, emitiendo: true, ct).ConfigureAwait(false);
        if (preparado.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(preparado.Error);
        }

        return comando.Completa ? await ConFacturaAsync(empresaId, preparado.Valor, comando, ct).ConfigureAwait(false)
            : await ConTicketAsync(empresaId, preparado.Valor, comando, ct).ConfigureAwait(false);
    }

    private async Task<Resultado<FacturaDto>> ConTicketAsync(Guid empresaId, TicketPreparado p, EmitirTicketComando comando, CancellationToken ct)
    {
        var calculado = await CalcularAsync(empresaId, p, comando, ct).ConfigureAwait(false);
        if (calculado.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(calculado.Error);
        }

        var c = calculado.Valor;
        var total = c.Provisional.Total;
        if (NecesitaFactura(p.Ficha, total) is { } porque)
        {
            return Resultado.Fallo<FacturaDto>(Error.Validacion(total > Factura.TicketImporteMaximo ? "ticket.importe_excedido" : "ticket.necesita_factura", porque));
        }

        if (HaCambiado(comando, total) is { } cambiado)
        {
            return Resultado.Fallo<FacturaDto>(cambiado);
        }

        var venta = await VentaAsync(comando, p, total, ct).ConfigureAwait(false);
        if (venta.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(venta.Error);
        }

        var queda = venta.Valor?.Pendiente ?? 0m;
        if (queda > 0m && await FiarAsync(empresaId, p.Ficha!, queda, ct).ConfigureAwait(false) is { } noSeFia)
        {
            return Resultado.Fallo<FacturaDto>(noSeFia);
        }

        // Todo comprobado: el número es lo último que se pide, para no dejar huecos en la serie.
        var numero = await _numeracion.SiguienteAsync(empresaId, TipoDocumento.Factura, p.Fecha.Year, c.Serie, ct).ConfigureAwait(false);
        if (numero.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(numero.Error);
        }

        var emitido = Factura.EmitirSimplificada(empresaId, new NumeroFactura(numero.Valor.Prefijo, numero.Valor.Ejercicio, numero.Valor.Numero), p.Fecha, p.Cliente, c.Lineas, _reloj, comando.Id);
        if (emitido.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(emitido.Error);
        }

        var t = emitido.Valor;
        t.EstablecerMencionFiscal(c.MencionFiscal);
        t.EstablecerMencionPlastico(c.MencionPlastico);
        if (venta.Valor is { } suya)
        {
            t.VendidaEnMostrador(suya);
        }

        if (venta.Valor is null || queda > 0m)
        {
            t.EstablecerFormaPago(p.FormaPago?.Id, p.FormaPago?.Nombre);
            if (queda > 0m)
            {
                t.GenerarVencimientos(p.Plazos.GeneraVencimiento, p.Plazos.DiasPrimerPlazo, p.Plazos.NumeroPlazos, p.Plazos.DiasEntrePlazos, p.Plazos.DiasPago, p.Plazos.FinDeMes, p.Plazos.Tramos);
            }
        }
        else
        {
            t.EstablecerFormaPago(null, venta.Valor.Metodos);
        }

        if (p.Almacen is { } almacen)
        {
            t.EstablecerEnvio(almacen.Id, almacen.Nombre, null);
        }

        if (p.Comercial is { } comercial)
        {
            t.EstablecerComercial(comercial.Id, comercial.Nombre);
        }

        await ComisionesFactura.FijarAsync(t, p.Comercial, _productos, _familias, ct).ConfigureAwait(false);
        await CentrosFactura.FijarAsync(empresaId, t, p.Centro, _centros, ct).ConfigureAwait(false);
        await RegistroVerifactu.AplicarAsync(empresaId, t, _empresas, _facturas, _reloj, ct).ConfigureAwait(false);
        _facturas.Agregar(t);

        // Bandeja de salida (outbox): la contabilización del ticket se encola en la MISMA transacción
        // que el ticket, garantizando atomicidad (igual que una factura ordinaria).
        _encolarSalida.Contabilizacion(empresaId, DocumentoContableVenta.DeFactura(t, "Ticket", comando.ClienteId, p.Ficha?.Tipo));

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despacharSalida.EjecutarAsync(ct: ct).ConfigureAwait(false);

        // El ticket es entrega en mostrador: sale del almacén en el acto (del elegido o del por defecto, por FEFO).
        var lineasVenta = t.Lineas
            .SelectMany(l => l.MercanciaQueMueve)
            .Select(m => new LineaVenta(m.ProductoId, m.Cantidad))
            .ToList();
        if (lineasVenta.Count > 0)
        {
            await _stock.DescontarVentaAsync(empresaId, lineasVenta, t.AlmacenId, t.NumeroCompleto, t.FechaOperacion, new DocumentoOrigen(OrigenesMovimiento.Ticket, t.Id), ct: ct).ConfigureAwait(false);
        }

        if (venta.Valor is { } pagado)
        {
            await CobrarAsync(empresaId, t.Id, t.NumeroCompleto, t.FechaEmision, pagado, ct).ConfigureAwait(false);
        }
        else if (p.FormaPago?.RegistrarPagoAutomatico == true)
        {
            await _pagos.RegistrarCobroTotalAsync(empresaId, t.Id, t.Total, t.FechaEmision, EmitirFactura.MetodoPagoAutomatico(p.FormaPago), ct).ConfigureAwait(false);
        }

        return Resultado.Ok(FacturaDto.Desde(t));
    }

    private async Task<Resultado<FacturaDto>> ConFacturaAsync(Guid empresaId, TicketPreparado p, EmitirTicketComando comando, CancellationToken ct)
    {
        var peticion = DeFactura(p, comando);
        var quien = await _usuarios.ActualAsync(ct).ConfigureAwait(false);
        var prevista = await _factura.PreverEnMostradorAsync(empresaId, peticion, quien.Id ?? Guid.Empty, Origen(null), ct).ConfigureAwait(false);
        if (prevista.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(prevista.Error);
        }

        var total = prevista.Valor.Factura.Total;
        if (HaCambiado(comando, total) is { } cambiado)
        {
            return Resultado.Fallo<FacturaDto>(cambiado);
        }

        var venta = await VentaAsync(comando with { Cobros = comando.Cobros ?? [] }, p, total, ct).ConfigureAwait(false);
        if (venta.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(venta.Error);
        }

        var suya = venta.Valor!;
        var emitida = await _factura.EnMostradorAsync(empresaId, peticion with { SinCuentaCobro = suya.Pendiente == 0m }, quien.Id ?? Guid.Empty, Origen(suya) with { TotalPrevisto = total, Id = comando.Id }, ct).ConfigureAwait(false);
        if (emitida.EsFallo)
        {
            return emitida;
        }

        var f = emitida.Valor;
        await CobrarAsync(empresaId, f.Id, f.NumeroCompleto, f.FechaEmision, suya, ct).ConfigureAwait(false);
        if (f.AvisoRiesgo is { } aviso)
        {
            _avisos.Avisar(aviso);
        }

        return emitida;
    }

    /// <summary>Lo que hay que decirle a quien quiere dejar a deber algo a un cliente que ya debe demasiado.</summary>
    internal static Error HayQueCobrarlo(string cliente, decimal pendiente) => Error.Conflicto("ticket.hay_que_cobrarlo",
        $"«{cliente}» pasaría de su límite de riesgo si deja a deber {Redondeo.Formatear(pendiente)} €: hay que cobrárselos ahora.");

    /// <summary>Por qué lo que se vende no puede ir en un ticket (Reglamento de facturación, art. 4). Null si puede.</summary>
    private static string? NecesitaFactura(ClienteDto? ficha, decimal total) =>
        total > Factura.TicketImporteMaximo
            ? $"Un ticket no puede pasar de {Redondeo.Formatear(Factura.TicketImporteMaximo)} €, y este suma {Redondeo.Formatear(total)} €: hay que hacer una factura."
        : ficha is null ? null
        : ficha.RegimenIva != RegimenIvaCliente.General
            ? $"A «{ficha.Nombre}» se le vende con un IVA especial ({RegimenIvaVenta.Nombre(ficha.RegimenIva)}): hay que hacerle una factura."
        : total > Factura.TicketImporteMaximoEmpresa && !ficha.EsParticular && Nif.Clasificar(ficha.NifFiscal) == ClaseNif.Cif
            ? $"«{ficha.Nombre}» es una empresa, y a una empresa no se le puede dar un ticket de más de {Redondeo.Formatear(Factura.TicketImporteMaximoEmpresa)} €: hay que hacerle una factura."
        : null;

    private static Error? HaCambiado(EmitirTicketComando comando, decimal total) => comando.TotalPrevisto is { } previsto && previsto != total
        ? Error.Conflicto("ticket.total_distinto", $"Sumaba {Redondeo.Formatear(previsto)} € y ahora sumaría {Redondeo.Formatear(total)} €: algo ha cambiado. Repasa el ticket antes de cobrarlo.") : null;

    private static string? DeDonde(PrecioVentaResuelto precio) => precio.Origen switch
    {
        OrigenPrecioVenta.Cliente => "Precio especial del cliente",
        OrigenPrecioVenta.TipoCliente => "Precio especial de su tipo de cliente",
        OrigenPrecioVenta.Tarifa or OrigenPrecioVenta.TarifaDefecto => $"Tarifa {precio.TarifaNombre}",
        _ => null,
    };

    /// <summary>Lo que se vende, ya comprobado quién lo compra y de dónde sale.</summary>
    /// <param name="Lineas">Con sus precios sin IVA.</param>
    /// <param name="Caja">Null si no se vende en ninguna.</param>
    /// <param name="Centro">El de la caja, si sigue en uso.</param>
    private sealed record TicketPreparado(ClienteFacturado Cliente, ClienteDto? Ficha, IReadOnlyList<LineaComando> Lineas, DateOnly Fecha, FormaPagoDto? FormaPago, PlazosPago Plazos, Comercial? Comercial,
        (Guid Id, string Nombre)? Almacen, CajaAbierta? Caja, Guid? Centro);

    /// <summary>Un ticket calculado, a falta de su número.</summary>
    private sealed record TicketCalculado(Factura Provisional, List<NuevaLinea> Lineas, string? MencionFiscal, string? MencionPlastico, string Serie);

    private async Task<Resultado<TicketPreparado>> PrepararAsync(Guid empresaId, EmitirTicketComando comando, bool emitiendo, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var fecha = comando.FechaEmision ?? _reloj.Hoy;

        // La caja, lo primero: mientras se vende en ella nadie la cierra. Para apuntar una venta sin cobrar nada no hace falta decir cuál.
        CajaAbierta? caja = null;
        if (comando.CajaId is not null || (emitiendo && comando.Cobros is { Count: > 0 }))
        {
            var suya = await _cajas.EnAsync(empresaId, comando.CajaId, emitiendo, ct).ConfigureAwait(false);
            if (suya.EsFallo)
            {
                return Fallo(suya.Error);
            }

            caja = suya.Valor;
        }

        // El de la caja vale mientras esté en uso: que se haya dado de baja no impide vender.
        var centro = caja?.CentroCosteId is { } c && _centros is not null && await _centros.ComprobarAsync(empresaId, c, ct: ct).ConfigureAwait(false) is null ? c : (Guid?)null;

        // Destinatario opcional: si se indica cliente se congelan sus datos; si no, "cliente de contado".
        var cliente = ClienteFacturado.Contado;
        ClienteDto? ficha = null;
        if (comando.ClienteId is { } clienteId)
        {
            ficha = await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false);
            if (ficha is null)
            {
                return Fallo(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
            }

            if (!ficha.Activo)
            {
                return Fallo(TerceroDeBaja.Cliente(ficha.Nombre));
            }

            if (ficha.EsPotencial)
            {
                return Fallo(CondicionesVentaCliente.ErrorPotencial(ficha));
            }

            if (await _bloqueos.ClienteAsync(ficha, ProcesoBloqueado.FacturasVenta, null, ct).ConfigureAwait(false) is { } bloqueo)
            {
                return Fallo(bloqueo);
            }

            cliente = new ClienteFacturado(
                ficha.Id, ficha.Nombre, ficha.NifEnDocumentos(), ficha.Calle, ficha.CodigoPostal, ficha.Poblacion, ficha.Provincia, ficha.Pais, ficha.ActividadNegocioId);
        }
        else if (comando.Completa)
        {
            return Fallo(Error.Validacion("ticket.factura_sin_cliente", "Para hacer una factura hay que decir a qué cliente."));
        }

        var suyas = await _lineasDeVenta.SinIvaAsync(empresaId, comando.Lineas ?? [], ct).ConfigureAwait(false);
        if (suyas.EsFallo)
        {
            return Fallo(suyas.Error);
        }

        var lineas = PlasticoEnVentas.SinImpuesto(suyas.Valor);
        if (lineas.Count == 0)
        {
            return Fallo(Error.Validacion("ticket.sin_lineas", "El ticket debe tener al menos una línea."));
        }

        if (await ArticuloEnDocumento.ComprobarVentaAsync(_productos, lineas.Select(l => l.ProductoId), ct).ConfigureAwait(false) is { } articulo)
        {
            return Fallo(articulo);
        }

        if (!comando.Completa && !await _control.PermiteAsync(empresaId, TipoDocumento.Ticket, fecha, ct).ConfigureAwait(false))
        {
            return Fallo(Error.Validacion("ticket.periodo_bloqueado", "El periodo de tickets está cerrado para esa fecha."));
        }

        // La indicada, la de las condiciones del cliente en esta empresa o la suya habitual.
        var condiciones = ficha is null ? null : await _condiciones.ClienteAsync(empresaId, ficha.Id, ct).ConfigureAwait(false);
        var formaPagoId = comando.FormaPagoId ?? condiciones?.FormaPagoId ?? ficha?.FormaPagoDefectoId;
        var formaPago = formaPagoId is { } fpid ? await _formasPago.ObtenerAsync(fpid, ct).ConfigureAwait(false) : null;
        if (formaPago is not null && !MediosPago.ValeParaCobros(formaPago.Uso))
        {
            if (comando.FormaPagoId is not null)
            {
                return Fallo(Error.Validacion("forma_pago.uso_incompatible",
                    $"La forma de pago «{formaPago.Nombre}» es solo para pagos a proveedores; elige una de cobro."));
            }

            formaPago = null;
        }

        (Guid, string)? almacen = null;
        if ((comando.AlmacenId ?? caja?.AlmacenId) is { } almacenId && almacenId != Guid.Empty)
        {
            var nombre = await _almacenes.ParaServirAsync(almacenId, ct).ConfigureAwait(false);
            if (nombre.EsFallo)
            {
                return Fallo(nombre.Error);
            }

            almacen = (almacenId, nombre.Valor);
        }

        // Uno de baja no se pone en una venta nueva: el habitual del cliente se omite y uno elegido se rechaza.
        var comercial = (comando.ComercialId ?? ficha?.ComercialId) is { } comercialId && comercialId != Guid.Empty
            ? await _comerciales.ObtenerPorIdAsync(comercialId, ct).ConfigureAwait(false) : null;
        if (comercial is { Activo: false })
        {
            if (comando.ComercialId is not null)
            {
                return Fallo(Error.Validacion("ticket.comercial_de_baja", $"El comercial «{comercial.Nombre}» está de baja: elige otro o déjalo sin comercial."));
            }

            comercial = null;
        }

        return Resultado.Ok(new TicketPreparado(cliente, ficha, lineas, fecha, formaPago, PlazosPago.Resolver(formaPago, condiciones), comercial, almacen, caja, centro));

        static Resultado<TicketPreparado> Fallo(Error error) => Resultado.Fallo<TicketPreparado>(error);
    }

    // En el mostrador los precios de venta son CON IVA incluido (precio de estantería): el ticket se
    // calcula desglosando hacia atrás para que el total cuadre al céntimo con lo que paga el cliente.
    // A un minorista en recargo de equivalencia se le repercute además el recargo (art. 154 LIVA),
    // sobre la base desglosada: su ticket suma el recargo al precio de estantería.
    private async Task<Resultado<TicketCalculado>> CalcularAsync(Guid empresaId, TicketPreparado p, EmitirTicketComando comando, CancellationToken ct)
    {
        var resolucion = await _lineasDeVenta.ResolverAsync(empresaId, p.Lineas, _lineasDeVenta.Venta(comando.ClienteId, p.Fecha, aMano: true, MonedaDocumento.Euro),
            recargoEquivalencia: p.Ficha?.RecargoEquivalencia == true, preciosConIvaIncluido: true, ct: ct).ConfigureAwait(false);
        if (resolucion.EsFallo)
        {
            return Resultado.Fallo<TicketCalculado>(resolucion.Error);
        }

        // El precio de estantería ya lleva el impuesto de los envases de plástico: el ticket solo dice cuánto es.
        var conPlastico = await _plastico.EnFacturaAsync(empresaId, resolucion.Valor, p.Ficha, p.Fecha, aparte: false, ct: ct).ConfigureAwait(false);
        var serie = string.IsNullOrWhiteSpace(comando.Serie) ? p.Caja?.SerieTickets : comando.Serie;
        if (string.IsNullOrWhiteSpace(serie))
        {
            serie = await _resolverSerie.ResolverPrefijoAsync(empresaId, TipoDocumento.Ticket, comando.ClienteId, ct).ConfigureAwait(false);
        }

        serie = string.IsNullOrWhiteSpace(serie) ? SeriePorDefecto : serie;
        var provisional = Factura.EmitirSimplificada(empresaId, new NumeroFactura(serie, p.Fecha.Year, 0), p.Fecha, p.Cliente, conPlastico.Lineas, _reloj, soloCalcular: true);
        return provisional.EsFallo ? Resultado.Fallo<TicketCalculado>(provisional.Error)
            : Resultado.Ok(new TicketCalculado(provisional.Valor, conPlastico.Lineas, await ResolucionLineasFactura.MencionFiscalAsync(empresaId, conPlastico.Lineas, _resolverIva, ct).ConfigureAwait(false),
                conPlastico.Mencion, serie));
    }

    /// <summary>Cómo se paga. Null si no se dice.</summary>
    private async Task<Resultado<VentaMostrador?>> VentaAsync(EmitirTicketComando comando, TicketPreparado p, decimal total, CancellationToken ct)
    {
        if (comando.Cobros is not { } cobros)
        {
            return Resultado.Ok<VentaMostrador?>(null);
        }

        var quien = await _usuarios.ActualAsync(ct).ConfigureAwait(false);
        var venta = VentaMostrador.Crear(TimeOnly.FromDateTime(_reloj.Ahora.DateTime), quien.Id is null ? null : quien.Nombre, cobros, total, p.Ficha is not null);
        if (venta.EsFallo)
        {
            return Resultado.Fallo<VentaMostrador?>(venta.Error);
        }

        if (p.Caja is { Metodos.Count: > 0 } suya && venta.Valor.Cobros.FirstOrDefault(c => !suya.Metodos.Contains(c.Metodo, StringComparer.OrdinalIgnoreCase)) is { } otro)
        {
            return Resultado.Fallo<VentaMostrador?>(Error.Validacion("ticket.metodo_no_admitido", $"En la caja «{suya.Nombre}» no se cobra con {CobroMostrador.EnFrase(otro.Metodo)}."));
        }

        if (venta.Valor.Cobros.Any(c => LimiteEfectivo.EsEfectivo(c.Metodo)) && SinEfectivo(p.Ficha, total) is { } noSePuede)
        {
            return Resultado.Fallo<VentaMostrador?>(Error.Validacion("ticket.efectivo_no_permitido", noSePuede));
        }

        return Resultado.Ok<VentaMostrador?>(venta.Valor with { Caja = p.Caja?.Nombre, TurnoCajaId = p.Caja?.TurnoId });
    }

    /// <summary>Por qué no se puede pagar en efectivo. A un particular que vive fuera se le puede cobrar más que a los demás.</summary>
    private static string? SinEfectivo(ClienteDto? cliente, decimal total) =>
        LimiteEfectivo.PorQueNo(total, cliente is { EsParticular: true } && !string.Equals(cliente.Pais, "ES", StringComparison.OrdinalIgnoreCase));

    /// <summary>Por qué no se le puede dejar eso a deber. Null si se puede.</summary>
    private async Task<Error?> FiarAsync(Guid empresaId, ClienteDto cliente, decimal pendiente, CancellationToken ct)
    {
        var decision = await _controlRiesgo.ComprobarAsync(empresaId, cliente.Id, cliente.LimiteRiesgo, pendiente, null, DocumentoRiesgo.Factura, ct: ct).ConfigureAwait(false);
        if (decision.EsFallo || decision.Valor.ForzarContado)
        {
            return decision.EsFallo ? decision.Error : HayQueCobrarlo(cliente.Nombre, pendiente);
        }

        if (decision.Valor.Aviso is { } aviso)
        {
            _avisos.Avisar(aviso);
        }

        return null;
    }

    private async Task CobrarAsync(Guid empresaId, Guid facturaId, string numero, DateOnly fecha, VentaMostrador venta, CancellationToken ct)
    {
        if (venta.Cobros.Count > 0
            && await _pagos.RegistrarCobrosAsync(empresaId, facturaId, venta.Cobros.Select(c => (c.Metodo, c.Importe)).ToList(), fecha, venta.TurnoCajaId, ct).ConfigureAwait(false) is { EsFallo: true } noApuntado)
        {
            _avisos.Avisar($"{numero} está emitido, pero su cobro no se ha apuntado: {noApuntado.Error.Mensaje} Apúntalo en «Cobros».");
        }
    }

    // Ni cargos, ni descuento por pronto pago, ni retención: el cliente paga lo que dice la etiqueta.
    private static EmitirFacturaComando DeFactura(TicketPreparado p, EmitirTicketComando comando) => new(p.Ficha!.Id, p.Lineas, comando.FechaEmision, PorcentajeIrpf: 0m, FormaPagoId: comando.FormaPagoId,
        ComercialId: comando.ComercialId, AlmacenId: comando.AlmacenId ?? p.Caja?.AlmacenId, DescuentoProntoPago: 0m, OmitirCargosDefecto: true)
    {
        Serie = string.IsNullOrWhiteSpace(comando.Serie) ? p.Caja?.SerieFacturas : comando.Serie,
        CentroCosteId = p.Centro,
        Divisa = DivisasConocidas.Euro,
    };

    private static OrigenFactura Origen(VentaMostrador? venta) => new(0m, f =>
    {
        if (venta is not null)
        {
            f.VendidaEnMostrador(venta);
        }

        return Resultado.Ok();
    })
    {
        // Nada de lo elegido viene de otro documento: se comprueba todo.
        Suyos = new HashSet<Guid>(),
        Acordados = [],
        Mostrador = new CobroAlDarla(venta?.Cobrado, venta?.Metodos),
    };
}
