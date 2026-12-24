using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Un albarán nuevo. Lo que se deja a null lo ponen sus pedidos —el primero que lo diga— o, si no sale de ninguno, la ficha del cliente. Para dejarlo a
/// propósito sin comercial, transportista o centro de coste se envía un identificador vacío; sin Incoterm, dirección u observaciones, un texto vacío.
/// </summary>
/// <param name="AlmacenId">De dónde sale la mercancía. Null = del de sus pedidos o de donde esté reservada o la haya. Un identificador vacío = se junta de varios.</param>
/// <param name="SoloSiHay">No se hace si ahora no hay bastante de algo: el almacén no puede quedar en negativo.</param>
/// <param name="Cargos">Los cargos y abonos propios del albarán. Los de sus pedidos y presupuestos no hace falta repetirlos.</param>
/// <param name="OmitirCargosDefecto">Sin los que la empresa mete siempre en el precio o en el coste.</param>
/// <param name="FormaPagoId">Cómo se cobra. Null = como digan sus pedidos. Un identificador vacío = como diga la ficha del cliente.</param>
/// <param name="FacturarAId">A quién se facturará. Null = a quien digan sus pedidos y presupuestos o, si no sale de ninguno, la ficha del cliente; vacío, a él mismo.</param>
/// <param name="Divisa">En qué moneda van los precios, con su código ISO 4217. Null = la de sus pedidos y presupuestos o, si no sale de ninguno, la del cliente al que se factura.</param>
/// <param name="Cambio">Las unidades que se dan por un euro, si se ha acordado con el cliente. Null = el acordado en ellos o, si no, el del día; cero = el del día.</param>
public sealed record CrearAlbaranVentaComando(Guid ClienteId, IReadOnlyList<LineaAlbaranComando> Lineas, DateOnly? Fecha = null, string? Referencia = null, Guid? ComercialId = null,
    Guid? AlmacenId = null, string? DireccionEnvio = null, string? Incoterm = null, Guid? TransportistaId = null, PortesFactura? Portes = null,
    string? Matricula = null, string? Conductor = null, DateOnly? FechaSalida = null, DateOnly? FechaLlegada = null,
    Guid? CentroCosteId = null, string? Observaciones = null, string? NotasInternas = null, int? Bultos = null, decimal? PesoKg = null, bool SoloSiHay = false,
    IReadOnlyList<CargoComando>? Cargos = null, bool OmitirCargosDefecto = false, Guid? FormaPagoId = null, Guid? FacturarAId = null,
    string? Divisa = null, decimal? Cambio = null)
{
    /// <summary>El prefijo de la serie con la que se numera. Null = la del cliente, la del centro o la general de la empresa.</summary>
    public string? Serie { get; init; }

    internal MonedaPedida Moneda => new(Divisa, Cambio);
}

public sealed record EntregaLineaComando(Guid LineaPedidoId, decimal Cantidad);

/// <summary>Entrega de un pedido. Lo que se deja a null lo pone el pedido.</summary>
public sealed record EntregarPedidoComando(IReadOnlyList<EntregaLineaComando> Lineas, DateOnly? Fecha = null, string? Referencia = null, Guid? ComercialId = null,
    Guid? AlmacenId = null, string? DireccionEnvio = null, string? Incoterm = null, Guid? TransportistaId = null, PortesFactura Portes = PortesFactura.NoAplica,
    string? Matricula = null, string? Conductor = null, DateOnly? FechaSalida = null, DateOnly? FechaLlegada = null,
    Guid? CentroCosteId = null, string? Observaciones = null, string? NotasInternas = null, int? Bultos = null, decimal? PesoKg = null)
{
    /// <summary>El prefijo de la serie con la que se numera. Null = la del cliente, la del centro o la general de la empresa.</summary>
    public string? Serie { get; init; }
}

/// <summary>
/// Hace un albarán: con artículos escritos en él, con lo que falta por servir de uno o varios pedidos, con lo de un presupuesto o con todo a la vez. Saca la
/// mercancía del almacén —antes, lo que esos pedidos tenían reservado— y, si la empresa contabiliza los albaranes, adelanta el ingreso.
/// </summary>
public sealed class CrearAlbaranVenta
{
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly PreparacionAlbaranes _preparacion;
    private readonly PagadoresDeVenta _pagadores;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly IConsultaClientes _clientes;
    private readonly ImputacionCentros _centros;
    private readonly IConsultaAlmacenes _almacenes;
    private readonly IStockVentas _stock;
    private readonly IResolverSerie _series;
    private readonly IControlBloqueoDocumentos _control;
    private readonly PlasticoEnVentas _plastico;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly EncolarSalida _encolar;
    private readonly DespacharSalida _despachar;
    private readonly ObtenerAlbaranVenta _obtener;
    private readonly IReloj _reloj;

    public CrearAlbaranVenta(IRepositorioAlbaranesVenta albaranes, IRepositorioPedidosVenta pedidos, PreparacionAlbaranes preparacion, PagadoresDeVenta pagadores, CabecerasDeVenta cabeceras, IConsultaClientes clientes, ImputacionCentros centros, IConsultaAlmacenes almacenes, IStockVentas stock, IResolverSerie series, IControlBloqueoDocumentos control, PlasticoEnVentas plastico,
        IUnidadDeTrabajoFacturacion unidad, EncolarSalida encolar, DespacharSalida despachar, ObtenerAlbaranVenta obtener, IReloj reloj)
    {
        _albaranes = albaranes;
        _pedidos = pedidos;
        _preparacion = preparacion;
        _pagadores = pagadores;
        _cabeceras = cabeceras;
        _clientes = clientes;
        _centros = centros;
        _almacenes = almacenes;
        _stock = stock;
        _series = series;
        _control = control;
        _plastico = plastico;
        _unidad = unidad;
        _encolar = encolar;
        _despachar = despachar;
        _obtener = obtener;
        _reloj = reloj;
    }

    /// <summary>Entrega un pedido, entero o en parte.</summary>
    public async Task<Resultado<AlbaranVentaDto>> DePedidoAsync(Guid empresaId, Guid pedidoId, EntregarPedidoComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        return await _pedidos.ObtenerPorIdAsync(pedidoId, ct).ConfigureAwait(false) is not { } pedido
            ? Resultado.Fallo<AlbaranVentaDto>(Error.NoEncontrado("pedidoventa.no_encontrado", "No se encontró el pedido."))
            : await HacerAsync(empresaId, new CrearAlbaranVentaComando(pedido.ClienteId,
                (d.Lineas ?? []).Select(l => new LineaAlbaranComando(l.Cantidad, PedidoId: pedidoId, LineaPedidoId: l.LineaPedidoId)).ToList(), d.Fecha, d.Referencia, d.ComercialId, d.AlmacenId,
                d.DireccionEnvio, d.Incoterm, d.TransportistaId, d.Portes == PortesFactura.NoAplica ? null : d.Portes, d.Matricula, d.Conductor, d.FechaSalida, d.FechaLlegada, d.CentroCosteId,
                d.Observaciones, d.NotasInternas, d.Bultos, d.PesoKg) { Serie = d.Serie }, ct).ConfigureAwait(false);
    }

    public async Task<Resultado<AlbaranVentaDto>> EjecutarAsync(Guid empresaId, CrearAlbaranVentaComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        return await HacerAsync(empresaId, d, ct).ConfigureAwait(false);
    }

    /// <summary>Hace uno que nace cerrado sin factura.</summary>
    /// <param name="motivo">Por qué no se factura.</param>
    /// <param name="anotar">Lo que hay que cambiar a la vez que se guarda.</param>
    internal async Task<Resultado<AlbaranVentaDto>> SinCobrarAsync(Guid empresaId, CrearAlbaranVentaComando d, string motivo, Func<AlbaranVenta, Task<Resultado>> anotar, CancellationToken ct)
    {
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        return await HacerAsync(empresaId, d, ct, async a => a.CerrarSinFactura(motivo, _reloj.AhoraUtc) is { EsFallo: true } no ? no : await anotar(a).ConfigureAwait(false)).ConfigureAwait(false);
    }

    private async Task<Resultado<AlbaranVentaDto>> HacerAsync(Guid empresaId, CrearAlbaranVentaComando d, CancellationToken ct, Func<AlbaranVenta, Task<Resultado>>? antesDeGuardar = null)
    {
        var pedidas = d.Lineas ?? [];
        if (pedidas.Count == 0)
        {
            return No(Error.Validacion("albaranventa.sin_lineas", "Indica las cantidades entregadas."));
        }

        if (PreparacionAlbaranes.FechasNoValidas(d.FechaSalida, d.FechaLlegada) is { } fechas)
        {
            return No(fechas);
        }

        var fecha = d.Fecha ?? _reloj.Hoy;
        if (await _control.NoAdmiteAsync(empresaId, TipoDocumento.AlbaranVenta, fecha, "albaranventa", ct).ConfigureAwait(false) is { } cerrado)
        {
            return No(cerrado);
        }

        var cliente = await _clientes.ObtenerAsync(d.ClienteId, ct).ConfigureAwait(false);
        var soloLoPedido = pedidas.All(l => l.LineaPedidoId is not null);
        if (await _preparacion.ClienteNoValidoAsync(d.ClienteId, cliente, soloLoPedido, fecha, ct).ConfigureAwait(false) is { } noVale)
        {
            return No(noVale);
        }

        var preparadas = await _preparacion.LineasAsync(empresaId, d.ClienteId, cliente, d.FacturarAId, d.Moneda, fecha, pedidas, d.Cargos, null, !d.OmitirCargosDefecto, ct).ConfigureAwait(false);
        if (preparadas.EsFallo)
        {
            return No(preparadas.Error);
        }

        // A quién se factura lo de sus pedidos ya se comprobó al pedirlo; si ahora se elige a otro, no.
        var pagador = preparadas.Valor.Pagador;
        var elDeSiempre = soloLoPedido && preparadas.Valor.PedidosQueQuedan.All(p => p.PagadorId == pagador.Id);
        if (await _pagadores.NoValidoAsync(pagador, cliente, cliente?.Nombre ?? preparadas.Valor.PedidosQueQuedan[0].ClienteNombre, ProcesoBloqueado.AlbaranesVenta, fecha, elDeSiempre, ct).ConfigureAwait(false) is { } noSeLeFactura)
        {
            return No(noSeLeFactura);
        }

        var cabecera = await CabeceraAsync(empresaId, d, cliente, preparadas.Valor, ct).ConfigureAwait(false);
        if (cabecera.EsFallo)
        {
            return No(cabecera.Error);
        }

        // Los lotes y el almacén se comprueban antes de guardar nada: la mercancía sale después, y ya no podría decir que no.
        var c = cabecera.Valor;
        var lineas = preparadas.Valor.Lineas.Select(l => l.Datos).ToList();
        if (await _stock.LoteQueNoSirveAsync(empresaId, c.Almacen?.Id, PreparacionAlbaranes.Mercancia(lineas), ct).ConfigureAwait(false) is { } lote)
        {
            return No(lote);
        }

        if (d.SoloSiHay && await _preparacion.NoHayBastanteAsync(empresaId, preparadas.Valor, c.Almacen?.Id, ct).ConfigureAwait(false) is { } noHay)
        {
            return No(noHay);
        }

        var entrega = PreparacionAlbaranes.Entregar([], preparadas.Valor);
        if (entrega.EsFallo)
        {
            return No(entrega.Error);
        }

        var serie = await _series.ParaAsync(empresaId, TipoDocumento.AlbaranVenta, fecha.Year, d.Serie, d.ClienteId, c.CentroCosteId, ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return No(serie.Error);
        }

        var numero = await _albaranes.SiguienteNumeroAsync(empresaId, serie.Valor, ct).ConfigureAwait(false);
        var hecho = AlbaranVenta.Crear(empresaId, d.ClienteId, cliente?.Nombre ?? preparadas.Valor.PedidosQueQuedan[0].ClienteNombre, numero, fecha,
            d.Referencia ?? ReferenciasDe(preparadas.Valor), lineas, _reloj, serie.Valor.PrefijoONulo);
        if (hecho.EsFallo)
        {
            return No(hecho.Error);
        }

        var albaran = hecho.Valor;
        if (albaran.EstablecerCargos(preparadas.Valor.Cargos) is { EsFallo: true } sinCargos)
        {
            return No(sinCargos.Error);
        }

        if (albaran.EstablecerFacturarA(pagador.Id, pagador.Nombre) is { EsFallo: true } noAOtro)
        {
            return No(noAOtro.Error);
        }

        if (albaran.EstablecerMoneda(preparadas.Valor.Moneda) is { EsFallo: true } enOtra)
        {
            return No(enOtra.Error);
        }

        var riesgo = await _preparacion.RiesgoAsync(pagador, albaran, 0m, ct).ConfigureAwait(false);
        if (riesgo.EsFallo)
        {
            return No(riesgo.Error);
        }

        var plasticoIncluido = await _plastico.FijarEnAlbaranAsync(albaran, pagador.Ficha, ct).ConfigureAwait(false);
        albaran.EstablecerComercial(c.Comercial.Id, c.Comercial.Nombre);
        albaran.EstablecerEnvio(c.Almacen?.Id, c.Almacen?.Nombre, c.DireccionEnvio);
        albaran.EstablecerExpedicion(c.Incoterm, c.Transportista.Id, c.Transportista.Nombre, c.Portes);
        albaran.EstablecerTransporte(d.Matricula, d.Conductor, d.FechaSalida, d.FechaLlegada);
        albaran.EstablecerCentroCoste(c.CentroCosteId);
        albaran.EstablecerFormaPago(c.FormaPago.Id, c.FormaPago.Nombre);
        albaran.EstablecerObservaciones(c.Observaciones);
        albaran.EstablecerNotasInternas(d.NotasInternas);
        albaran.EstablecerBultos(d.Bultos, d.PesoKg);
        if (antesDeGuardar is not null && await antesDeGuardar(albaran).ConfigureAwait(false) is { EsFallo: true } noSeGuarda)
        {
            return No(noSeGuarda.Error);
        }

        _albaranes.Agregar(albaran);

        // Se encola siempre, en la misma transacción que el albarán: Contabilidad decide si lo contabiliza según el ajuste de la empresa.
        if (DocumentoContableVenta.DeAlbaran(albaran, plasticoIncluido, pagador.Ficha?.Tipo) is { } contable)
        {
            _encolar.Contabilizacion(empresaId, contable);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despachar.EjecutarAsync(ct: ct).ConfigureAwait(false);

        // El albarán es la salida real del almacén.
        var mercancia = PreparacionAlbaranes.Mercancia(albaran);
        var falta = await _stock.FaltaPorSacarAsync(empresaId, new CorreccionEntrega(EntregaDeAlbaran.De(albaran, _reloj), mercancia, [], null, fecha), ct).ConfigureAwait(false);
        await _preparacion.SacarAsync(albaran, entrega.Valor, falta, ct).ConfigureAwait(false);
        var ficha = await _obtener.EjecutarAsync(empresaId, albaran.Id, ct).ConfigureAwait(false);
        return ficha.EsFallo ? ficha : Resultado.Ok(ficha.Valor with { AvisoRiesgo = riesgo.Valor });
    }

    private static Resultado<AlbaranVentaDto> No(Error error) => Resultado.Fallo<AlbaranVentaDto>(error);

    private sealed record Cabecera((Guid? Id, string? Nombre) Comercial, (Guid? Id, string? Nombre) Transportista, (Guid Id, string Nombre)? Almacen, string? DireccionEnvio, string? Incoterm,
        PortesFactura Portes, Guid? CentroCosteId, string? Observaciones, (Guid? Id, string? Nombre) FormaPago);

    /// <summary>Lo que se indica y, en lo demás, lo de sus pedidos —el primero que lo diga— o, si no sale de ninguno, lo de la ficha del cliente.</summary>
    private async Task<Resultado<Cabecera>> CabeceraAsync(Guid empresaId, CrearAlbaranVentaComando d, ClienteDto? cliente, LineasPreparadas preparadas, CancellationToken ct)
    {
        var suyos = DeSusDocumentos(preparadas);
        var propone = suyos.Count > 0 ? Juntas(suyos) : DeSuFicha(await _cabeceras.DelClienteAsync(empresaId, cliente!, ct).ConfigureAwait(false));

        var comercial = await _cabeceras.ComercialAsync(DocumentoConCabecera.Albaran, d.ComercialId ?? propone.Comercial.Id, propone.Comercial.Id, propone.Comercial.Nombre, ct).ConfigureAwait(false);
        if (comercial.EsFallo)
        {
            return Resultado.Fallo<Cabecera>(comercial.Error);
        }

        var transportista = await _cabeceras.TransportistaAsync(DocumentoConCabecera.Albaran, d.TransportistaId ?? propone.Transportista.Id, propone.Transportista.Id, propone.Transportista.Nombre, ct).ConfigureAwait(false);
        if (transportista.EsFallo)
        {
            return Resultado.Fallo<Cabecera>(transportista.Error);
        }

        var formaPago = await _cabeceras.FormaPagoAsync(d.FormaPagoId ?? propone.FormaPago.Id, propone.FormaPago.Id, propone.FormaPago.Nombre, ct).ConfigureAwait(false);
        if (formaPago.EsFallo)
        {
            return Resultado.Fallo<Cabecera>(formaPago.Error);
        }

        if (await _centros.ComprobarAsync(empresaId, d.CentroCosteId, propone.CentroCosteId, ct).ConfigureAwait(false) is { } centroNoValido)
        {
            return Resultado.Fallo<Cabecera>(centroNoValido);
        }

        (Guid, string)? almacen = null;
        if (d.AlmacenId == Guid.Empty)
        {
            almacen = null;
        }
        else if ((d.AlmacenId ?? propone.Almacen?.Id) is { } elegido)
        {
            var nombre = await _almacenes.ParaServirAsync(elegido, ct).ConfigureAwait(false);
            if (nombre.EsFallo)
            {
                return Resultado.Fallo<Cabecera>(nombre.Error);
            }

            almacen = (elegido, nombre.Valor);
        }
        else if (await _preparacion.AlmacenPropuestoAsync(empresaId, preparadas, ct).ConfigureAwait(false) is { } propuesto
            && await _almacenes.ParaServirAsync(propuesto, ct).ConfigureAwait(false) is { EsCorrecto: true, Valor: var suNombre })
        {
            almacen = (propuesto, suNombre);
        }

        return Resultado.Ok(new Cabecera(comercial.Valor, transportista.Valor, almacen, d.DireccionEnvio ?? propone.DireccionEnvio, d.Incoterm ?? propone.Incoterm, d.Portes ?? propone.Portes,
            d.CentroCosteId ?? propone.CentroCosteId, d.Observaciones ?? propone.Observaciones, formaPago.Valor));
    }

    /// <summary>Los números que les da el cliente a sus pedidos y presupuestos. Null si no ha dado ninguno.</summary>
    private static string? ReferenciasDe(LineasPreparadas preparadas) =>
        preparadas.PedidosQueQuedan.Select(p => p.Referencia).Concat(preparadas.Presupuestos.Select(p => p.Cabecera?.Referencia)).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList()
            is { Count: > 0 } suyas ? string.Join(", ", suyas) : null;

    /// <summary>
    /// Las cabeceras de los pedidos y presupuestos que se entregan. Un presupuesto anterior a que la llevara no propone nada, y de los que se iban a facturar a
    /// otro cliente no vale cómo se paga.
    /// </summary>
    private static List<Cabecera> DeSusDocumentos(LineasPreparadas preparadas) => preparadas.PedidosQueQuedan
        .Select(p => new Cabecera((p.ComercialId, p.ComercialNombre), (p.TransportistaId, p.TransportistaNombre), Almacen(p.AlmacenId, p.AlmacenNombre), p.DireccionEnvio, p.Incoterm, p.Portes, p.CentroCosteId,
            p.Observaciones, p.PagadorId == preparadas.Pagador.Id ? (p.FormaPagoId, p.FormaPagoNombre) : default))
        .Concat(preparadas.Presupuestos.Where(p => p.Cabecera is not null).Select(p => (EsSuyo: p.PagadorId == preparadas.Pagador.Id, c: p.Cabecera!))
            .Select(x => new Cabecera((x.c.ComercialId, x.c.ComercialNombre), (x.c.TransportistaId, x.c.TransportistaNombre), Almacen(x.c.AlmacenId, x.c.AlmacenNombre), x.c.DireccionEnvio, x.c.Incoterm,
                x.c.Portes, x.c.CentroCosteId, x.c.Observaciones, x.EsSuyo ? (x.c.FormaPagoId, x.c.FormaPagoNombre) : default)))
        .ToList();

    private static (Guid Id, string Nombre)? Almacen(Guid? id, string? nombre) => id is { } suyo ? (suyo, nombre ?? string.Empty) : null;

    /// <summary>De cada cosa, lo del primero que la diga.</summary>
    private static Cabecera Juntas(IReadOnlyList<Cabecera> suyas) => new(
        suyas.Select(c => c.Comercial).FirstOrDefault(x => x.Id is not null),
        suyas.Select(c => c.Transportista).FirstOrDefault(x => x.Id is not null),
        suyas.Select(c => c.Almacen).FirstOrDefault(x => x is not null),
        suyas.Select(c => c.DireccionEnvio).FirstOrDefault(x => x is not null),
        suyas.Select(c => c.Incoterm).FirstOrDefault(x => x is not null),
        suyas.Select(c => c.Portes).FirstOrDefault(x => x != PortesFactura.NoAplica, PortesFactura.NoAplica),
        suyas.Select(c => c.CentroCosteId).FirstOrDefault(x => x is not null),
        suyas.Select(c => c.Observaciones).FirstOrDefault(x => x is not null),
        suyas.Select(c => c.FormaPago).FirstOrDefault(x => x.Id is not null));

    private static Cabecera DeSuFicha(PropuestaCabecera p) => new((p.ComercialId, p.ComercialNombre), (p.TransportistaId, p.TransportistaNombre), null, null, p.Incoterm, p.Portes, null, p.Observaciones, default);
}

// ----------------------------------------------------------------------------- Lo que se puede recuperar

/// <param name="CantidadServida">Lo entregado; de un presupuesto, también lo que ya está en pedidos; de un albarán, lo facturado.</param>
/// <param name="PendienteServir">Lo que falta por entregar; de un presupuesto, sin lo que ya está en pedidos ni lo que se ha dado por cerrado; de un albarán, lo que falta por facturar.</param>
public sealed record LineaRecuperable(Guid Id, Guid? ProductoId, string Descripcion, decimal Cantidad, decimal CantidadServida, decimal PendienteServir, decimal PrecioUnitario,
    decimal PorcentajeDescuento, string CodigoIva, string? ReferenciaCliente, bool EsKit)
{
    /// <summary>De un albarán, el pedido que se entregó con esta línea.</summary>
    public string? PedidoNumero { get; init; }

    /// <summary>De un albarán, si se entregó sin precio y aún no lo tiene.</summary>
    public bool SinPrecio { get; init; }

    /// <summary>De un albarán, con qué número lo identifica el cliente: el de su pedido o el del albarán.</summary>
    public string? SuReferencia { get; init; }
}

/// <summary>Un pedido con algo por servir, un presupuesto abierto o un albarán sin facturar, con lo que su cabecera propone para el documento al que va.</summary>
/// <param name="Tipo">«Pedido», «Presupuesto» o «Albarán».</param>
/// <param name="Validez">Hasta cuándo vale el presupuesto. Null en un pedido.</param>
/// <param name="FechaEntrega">Cuándo quiere el cliente el pedido, si se ha acordado.</param>
/// <param name="Referencia">El número que le da el cliente.</param>
/// <param name="FormaPagoId">Cómo se paga. Null = como diga la ficha del cliente.</param>
public sealed record DocumentoRecuperable(Guid Id, string Tipo, string NumeroCompleto, DateOnly Fecha, DateOnly? Validez, decimal Total, Guid? ComercialId, Guid? AlmacenId, string? DireccionEnvio,
    string? Incoterm, Guid? TransportistaId, PortesFactura Portes, Guid? CentroCosteId, string? Observaciones, IReadOnlyList<LineaRecuperable> Lineas, DateOnly? FechaEntrega = null,
    string? Referencia = null, Guid? FormaPagoId = null)
{
    /// <summary>A quién se dirigía el presupuesto en casa del cliente.</summary>
    public string? AtencionDe { get; init; }

    public string? NotasInternas { get; init; }

    /// <summary>De un presupuesto, los cargos y abonos aparte que han de llevar los pedidos que salgan de él. Sin importe: depende de lo que lleve cada uno.</summary>
    public IReadOnlyList<CargoVentaDto> Cargos { get; init; } = [];

    /// <summary>Por qué no se puede facturar todavía un albarán.</summary>
    public string? Impedimento { get; init; }

    /// <summary>El cliente que lo recibe.</summary>
    public ClientePagador? Cliente { get; init; }

    /// <summary>El cliente al que se factura, si es otro.</summary>
    public ClientePagador? FacturarA { get; init; }

    /// <summary>La moneda en la que están sus precios: lo que salga de él va en la misma.</summary>
    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>Las unidades de esa moneda que se dan por un euro.</summary>
    public decimal Cambio { get; init; } = 1m;

    /// <summary>Se acordó ese cambio con el cliente: es también el de lo que salga de él.</summary>
    public bool CambioPactado { get; init; }

    internal static ClientePagador? OtroPagador(IDocumentoConPagador d) => d.FacturarAId is { } id ? new ClientePagador(id, d.PagadorNombre) : null;
}

/// <summary>Con qué se empieza un albarán de un cliente.</summary>
/// <param name="Propuesta">La cabecera que se le pone si no sale de ningún documento.</param>
/// <param name="Documentos">Sus pedidos confirmados con algo por servir y sus presupuestos abiertos, los más antiguos primero.</param>
/// <param name="Albaranes">Cómo quiere los albaranes de sus pedidos.</param>
public sealed record ParaAlbaranDto(PropuestaCabecera Propuesta, IReadOnlyList<DocumentoRecuperable> Documentos, AgrupacionAlbaran Albaranes = AgrupacionAlbaran.Indiferente);

/// <summary>Lo que hace falta para empezar un albarán de un cliente: lo habitual en él y lo que se puede recuperar.</summary>
public sealed class EmpezarAlbaran
{
    private readonly IConsultaClientes _clientes;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly PresupuestosEnPedidos _presupuestos;
    private readonly IReservasStock _reservas;

    public EmpezarAlbaran(IConsultaClientes clientes, CabecerasDeVenta cabeceras, IRepositorioPedidosVenta pedidos, PresupuestosEnPedidos presupuestos, IReservasStock reservas)
    {
        _clientes = clientes;
        _cabeceras = cabeceras;
        _pedidos = pedidos;
        _presupuestos = presupuestos;
        _reservas = reservas;
    }

    public Task<Resultado<ParaAlbaranDto>> EjecutarAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default) => EjecutarAsync(empresaId, clienteId, PapelCliente.Recibe, ct);

    /// <summary>Lo que se le puede facturar de sus pedidos y presupuestos y de los de los clientes que se facturan a él.</summary>
    internal Task<Resultado<ParaAlbaranDto>> ParaFacturarAsync(Guid empresaId, Guid clienteId, CancellationToken ct) => EjecutarAsync(empresaId, clienteId, PapelCliente.Paga, ct);

    private async Task<Resultado<ParaAlbaranDto>> EjecutarAsync(Guid empresaId, Guid clienteId, PapelCliente papel, CancellationToken ct)
    {
        if (await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) is not { } cliente)
        {
            return Resultado.Fallo<ParaAlbaranDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        var documentos = new List<DocumentoRecuperable>();
        foreach (var p in await _pedidos.ListarAbiertosAsync(empresaId, clienteId, papel, ct).ConfigureAwait(false))
        {
            var lineas = p.Lineas.Where(l => l.PendienteServir > 0m).Select(l => new LineaRecuperable(l.Id, l.ProductoId, l.Descripcion, l.Cantidad, l.CantidadServida, l.PendienteServir, l.PrecioUnitario,
                l.PorcentajeDescuento, l.CodigoIva, l.ReferenciaCliente, l.Kit is not null)).ToList();
            if (lineas.Count == 0)
            {
                continue;
            }

            // Si no dice de qué almacén, del que lo tiene reservado.
            var almacen = p.AlmacenId ?? (await _reservas.AlmacenesReservadosAsync(empresaId, DecidirPedidoVenta.OrigenReserva, p.Id, ct).ConfigureAwait(false) is [var unico] ? unico : null);
            documentos.Add(new DocumentoRecuperable(p.Id, "Pedido", p.NumeroCompleto, p.Fecha, null, p.Total, p.ComercialId, almacen, p.DireccionEnvio, p.Incoterm, p.TransportistaId, p.Portes,
                p.CentroCosteId, p.Observaciones, lineas, p.FechaEntrega, p.Referencia, p.FormaPagoId)
            {
                Cliente = new ClientePagador(p.ClienteId, p.ClienteNombre),
                FacturarA = DocumentoRecuperable.OtroPagador(p),
                Divisa = p.Divisa,
                Cambio = p.Moneda.PorEuro,
                CambioPactado = p.CambioPactado,
            });
        }

        var habitual = await _cabeceras.DelClienteAsync(empresaId, cliente, ct).ConfigureAwait(false);
        if (papel == PapelCliente.Paga && habitual.FacturarA is not null)
        {
            // Si aun así se le factura a él, como paga él.
            habitual = habitual with { FormaPago = await _cabeceras.HabitualAsync(empresaId, cliente, ct).ConfigureAwait(false) };
        }

        documentos.AddRange(await _presupuestos.RecuperablesAsync(empresaId, clienteId, papel, habitual, ct).ConfigureAwait(false));
        return Resultado.Ok(new ParaAlbaranDto(habitual, documentos, cliente.AgrupacionAlbaran));
    }
}
