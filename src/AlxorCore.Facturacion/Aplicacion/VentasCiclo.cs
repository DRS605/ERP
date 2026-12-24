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

// ----------------------------------------------------------------------------- DTOs
public sealed record LineaPedidoVentaDto(Guid Id, Guid? ProductoId, string Descripcion, decimal Cantidad, decimal PrecioUnitario,
    decimal PorcentajeDescuento, string CodigoIva, decimal Base, decimal CantidadServida, decimal CantidadFacturada, decimal PendienteServir, KitDeLinea? Kit = null, string? ReferenciaCliente = null)
{
    /// <summary>Lo servido que no se factura, porque su albarán se cerró así.</summary>
    public decimal CantidadSinFactura { get; init; }

    /// <summary>Lo que ya no se va a entregar: la línea se dio por servida. No cuenta en la base.</summary>
    public decimal CantidadAnulada { get; init; }

    /// <summary>Por qué se dio por servida.</summary>
    public string? MotivoAnulada { get; init; }

    /// <summary>Se ha entregado, facturado o dado por servido algo: solo se le pueden cambiar el texto y cuánto se pide.</summary>
    public bool ConMovimiento { get; init; }

    /// <summary>De lo que falta por entregar, lo que tiene apartado en el almacén. Solo al consultar un pedido, y no en los kits.</summary>
    public decimal? Reservado { get; init; }

    /// <summary>El precio sin los cargos y abonos del pedido que van dentro de él.</summary>
    public decimal PrecioSinCargos { get; init; }

    /// <summary>El presupuesto del que sale. Null si no sale de ninguno.</summary>
    public Guid? PresupuestoId { get; init; }

    public Guid? LineaPresupuestoId { get; init; }

    /// <summary>De lo que se pide, lo que estaba en el presupuesto. Lo demás se pidió de más, al precio que se ofreció.</summary>
    public decimal CantidadPresupuesto { get; init; }

    /// <summary>Los cargos y abonos que lleva en su precio o en su coste, suyos o del presupuesto.</summary>
    public IReadOnlyList<CargoDeLinea> Cargos { get; init; } = [];
}

public sealed record PedidoVentaDto(Guid Id, string Estado, int Ejercicio, int Numero, string NumeroCompleto, Guid ClienteId, string ClienteNombre,
    DateOnly Fecha, Guid? FacturaId, decimal Total, bool ServidoCompleto,
    Guid? ComercialId, string? ComercialNombre, Guid? AlmacenId, string? AlmacenNombre, string? DireccionEnvio,
    string? Incoterm, Guid? TransportistaId, string? TransportistaNombre, PortesFactura Portes,
    Guid? CentroCosteId, string? Observaciones, decimal TotalCargos, IReadOnlyList<CargoVentaDto> Cargos, IReadOnlyList<LineaPedidoVentaDto> Lineas,
    IReadOnlyList<Guid> FacturaIds, bool HayQueFacturar, string? AvisoRiesgo = null)
{
    /// <summary>El impuesto de los envases de plástico que se añadirá en la factura. Solo al consultar uno.</summary>
    public string? MencionPlastico { get; init; }

    /// <summary>El día en que el cliente lo quiere. Null = no se ha acordado ninguno.</summary>
    public DateOnly? FechaEntrega { get; init; }

    /// <summary>El número que le da el cliente a este pedido.</summary>
    public string? Referencia { get; init; }

    /// <summary>En qué está: como el estado, pero a medias dice si se ha servido o facturado una parte.</summary>
    public string Situacion { get; init; } = nameof(EstadoPedidoVenta.Borrador);

    /// <summary>Queda algo por facturar y no está cancelado.</summary>
    public bool PuedeCambiarse { get; init; }

    /// <summary>Se ha entregado, facturado o dado por servido algo: su fecha y sus cargos y abonos ya no cambian.</summary>
    public bool ConMovimiento { get; init; }

    /// <summary>Cómo se paga. Null = como diga la ficha del cliente.</summary>
    public Guid? FormaPagoId { get; init; }

    public string? FormaPagoNombre { get; init; }

    /// <summary>El idioma en el que lo recibe el cliente. Null = en español. Solo al consultar uno.</summary>
    public string? Idioma { get; init; }

    /// <summary>Cómo paga el cliente si el pedido no lo dice. Solo al consultar uno.</summary>
    public string? FormaPagoCliente { get; init; }

    /// <summary>Quién lo ha pedido en casa del cliente.</summary>
    public string? SolicitadoPor { get; init; }

    /// <summary>Por dónde ha llegado.</summary>
    public ViaPedido? Via { get; init; }

    /// <summary>Va antes que los demás al repartir la mercancía.</summary>
    public bool Urgente { get; init; }

    /// <summary>Lo que solo se lee dentro.</summary>
    public string? NotasInternas { get; init; }

    /// <summary>El cliente al que se factura, si no es el que lo recibe.</summary>
    public Guid? FacturarAId { get; init; }

    public string? FacturarANombre { get; init; }

    /// <summary>A quien se factura: al otro cliente o, si no lo hay, al que lo recibe.</summary>
    public Guid PagadorId => FacturarAId ?? ClienteId;

    /// <summary>Con su IVA y su recargo. Solo al consultar uno.</summary>
    public TotalesVenta? Totales { get; init; }

    /// <summary>En la que están todos sus importes.</summary>
    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>Las unidades de su moneda que se dan por un euro.</summary>
    public decimal Cambio { get; init; } = 1m;

    /// <summary>Se ha acordado ese cambio con el cliente: es también el de los documentos que salgan de él.</summary>
    public bool CambioPactado { get; init; }

    /// <summary>Lo que pesa y abulta.</summary>
    public CargaDeVenta? Carga { get; init; }

    /// <summary>De los que salen sus líneas. Solo al consultar uno.</summary>
    public IReadOnlyList<DocumentoVinculado> Presupuestos { get; init; } = [];

    public static PedidoVentaDto Desde(PedidoVenta p) => new(p.Id, p.Estado.ToString(), p.Ejercicio, p.Numero, p.NumeroCompleto, p.ClienteId, p.ClienteNombre,
        p.Fecha, p.FacturaId, p.Total, p.ServidoCompleto,
        p.ComercialId, p.ComercialNombre, p.AlmacenId, p.AlmacenNombre, p.DireccionEnvio,
        p.Incoterm, p.TransportistaId, p.TransportistaNombre, p.Portes,
        p.CentroCosteId, p.Observaciones, p.TotalCargos,
        CargoVentaDto.De(p, p.CargosAparte, p.Lineas.Select(l => (l.CantidadEnPie, l.PorcentajeDescuento, l.Cargos))),
        p.Lineas.Select(l => new LineaPedidoVentaDto(l.Id, l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento,
            l.CodigoIva, l.Base, l.CantidadServida, l.CantidadFacturada, l.PendienteServir, l.Kit, l.ReferenciaCliente) 
            {
                CantidadSinFactura = l.CantidadSinFactura,
                CantidadAnulada = l.CantidadAnulada,
                MotivoAnulada = l.MotivoAnulada,
                ConMovimiento = l.ConMovimiento,
                PrecioSinCargos = l.PrecioSinCargos,
                Cargos = l.Cargos,
                PresupuestoId = l.PresupuestoId,
                LineaPresupuestoId = l.LineaPresupuestoId,
                CantidadPresupuesto = l.CantidadPresupuesto,
            }).ToList(),
        p.FacturaIds,
        (p.Estado is EstadoPedidoVenta.Confirmado or EstadoPedidoVenta.Servido) && p.PendienteDeFacturar().Count > 0)
    {
        FechaEntrega = p.FechaEntrega,
        Referencia = p.Referencia,
        Situacion = p.Situacion,
        PuedeCambiarse = p.PuedeCambiarse().EsCorrecto,
        ConMovimiento = p.ConMovimiento,
        FormaPagoId = p.FormaPagoId,
        FormaPagoNombre = p.FormaPagoNombre,
        SolicitadoPor = p.SolicitadoPor,
        Via = p.Via,
        Urgente = p.Urgente,
        NotasInternas = p.NotasInternas,
        FacturarAId = p.FacturarAId,
        FacturarANombre = p.FacturarANombre,
        Divisa = p.Divisa,
        Cambio = p.Moneda.PorEuro,
        CambioPactado = p.CambioPactado,
        Carga = p.Carga,
    };
}

/// <summary>Un pedido en la lista.</summary>
/// <param name="Base">Lo que suma, sin IVA y en euros.</param>
/// <param name="PorServir">Lo que falta por entregar, sin IVA y en euros.</param>
/// <param name="PorFacturar">Lo entregado que aún no tiene factura, sin IVA y en euros.</param>
/// <param name="FacturarANombre">El cliente al que se factura, si no es el que lo recibe.</param>
/// <param name="BaseDivisa">Lo que suma en su moneda, si no es el euro.</param>
public sealed record PedidoVentaResumen(Guid Id, string NumeroCompleto, DateOnly Fecha, DateOnly? FechaEntrega, Guid ClienteId, string ClienteNombre, string? Referencia, string Situacion, bool Urgente,
    ViaPedido? Via, string? SolicitadoPor, string? ComercialNombre, string? AlmacenNombre, string? TransportistaNombre, string? FormaPagoNombre, string? DireccionEnvio, int Lineas, decimal Base,
    decimal PorServir, decimal PorFacturar, string? FacturarANombre = null, string Divisa = DivisasConocidas.Euro, decimal? BaseDivisa = null)
{
    public static PedidoVentaResumen De(PedidoVenta p)
    {
        ArgumentNullException.ThrowIfNull(p);
        var (abierto, moneda) = (p.Estado is EstadoPedidoVenta.Confirmado or EstadoPedidoVenta.Servido, p.Moneda);
        return new PedidoVentaResumen(p.Id, p.NumeroCompleto, p.Fecha, p.FechaEntrega, p.ClienteId, p.ClienteNombre, p.Referencia, p.Situacion, p.Urgente, p.Via, p.SolicitadoPor, p.ComercialNombre,
            p.AlmacenNombre, p.TransportistaNombre, p.FormaPagoNombre, p.DireccionEnvio, p.Lineas.Count, moneda.AEuros(p.Total),
            abierto ? moneda.AEuros(Redondeo.Dos(p.Lineas.Sum(l => l.BaseDe(l.PendienteServir)))) : 0m, abierto ? moneda.AEuros(Redondeo.Dos(p.Lineas.Sum(l => l.BaseDe(l.ServidoSinFacturar)))) : 0m,
            p.FacturarANombre, p.Divisa, moneda.EsEuro ? null : p.Total);
    }
}

/// <summary>Los pedidos que se buscan, los últimos primero.</summary>
/// <param name="HayMas">Hay más de los que se enseñan: conviene acotar la búsqueda.</param>
public sealed record ListaPedidosVenta(IReadOnlyList<PedidoVentaResumen> Pedidos, bool HayMas);

/// <summary>Lo que se busca de un pedido abierto.</summary>
public enum PedidosPendientes
{
    /// <summary>Los que tienen algo por entregar.</summary>
    DeServir = 1,

    /// <summary>Los que tienen algo entregado sin factura.</summary>
    DeFacturar = 2,
}

/// <summary>Qué pedidos se buscan.</summary>
/// <param name="ClienteId">Los que recibe ese cliente y los que se le facturan.</param>
/// <param name="EntregaHasta">Los que hay que entregar ese día o antes: el acordado o, si no hay, el del pedido.</param>
/// <param name="Texto">En el número, la referencia, el cliente, quien lo pide y los artículos.</param>
public sealed record FiltroPedidosVenta(DateOnly? Desde = null, DateOnly? Hasta = null, DateOnly? EntregaHasta = null, Guid? ClienteId = null, EstadoPedidoVenta? Estado = null, PedidosPendientes? Pendientes = null,
    bool Urgentes = false, Guid? AlmacenId = null, Guid? ComercialId = null, Guid? TransportistaId = null, ViaPedido? Via = null, string? Texto = null)
{
    public const int Maximo = 1000;
}

// ----------------------------------------------------------------------------- Puertos
public interface IRepositorioPedidosVenta
{
    Task<PedidoVenta?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Pedidos (con seguimiento) que facturó la factura indicada.</summary>
    Task<IReadOnlyList<PedidoVenta>> ListarPorFacturaAsync(Guid facturaId, CancellationToken ct = default);

    void Agregar(PedidoVenta pedido);
    Task<IReadOnlyList<PedidoVentaDto>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    Task<ListaPedidosVenta> BuscarAsync(Guid empresaId, FiltroPedidosVenta filtro, CancellationToken ct = default);

    /// <summary>El número de otro pedido del cliente, sin cancelar, al que él le da la misma referencia. Null si no lo hay.</summary>
    Task<string?> OtroConReferenciaAsync(Guid empresaId, Guid clienteId, string referencia, Guid salvo, CancellationToken ct = default);

    /// <summary>Esos pedidos, para cambiarlos.</summary>
    Task<IReadOnlyList<PedidoVenta>> ListarPorIdsAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>Pedidos confirmados o en curso de la empresa.</summary>
    /// <param name="clienteId">Solo los de un cliente.</param>
    /// <param name="papel">Los que recibe ese cliente o los que se le facturan.</param>
    Task<IReadOnlyList<PedidoVenta>> ListarAbiertosAsync(Guid empresaId, Guid? clienteId, PapelCliente papel, CancellationToken ct = default);

    Task<PedidoVentaDto?> ObtenerDtoAsync(Guid id, CancellationToken ct = default);
    /// <summary>El número que le toca al siguiente de la serie. Queda reservado hasta que se guarda, y si no se guarda lo lleva otro.</summary>
    Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default);
}

/// <summary>Lectura de un pedido de venta por id (para generar su documento).</summary>
public interface IConsultaPedidosVenta
{
    Task<PedidoVentaDto?> ObtenerAsync(Guid id, CancellationToken ct = default);
}

// ----------------------------------------------------------------------------- Comandos
/// <summary>
/// Línea de un pedido de venta. Lo que se deja a null sale del artículo, y el precio y el descuento, de los que le tocan al cliente ese día (ver
/// <see cref="LineaComando"/>) o, si el pedido ya la tenía, de ella.
/// </summary>
/// <param name="PrecioUnitario">Sin los cargos y abonos del pedido que entran en el precio.</param>
/// <param name="Id">La que ya tenía el pedido, al cambiarlo. Null = se añade.</param>
/// <param name="LineaPresupuestoId">La línea del presupuesto de la que sale una que se añade: lo que se deja a null se toma de ella. Se puede pedir más de lo que quedaba.</param>
public sealed record LineaPedidoVentaComando(string? Descripcion, decimal Cantidad, decimal? PrecioUnitario = null,
    string? CodigoIva = null, decimal? PorcentajeDescuento = null, Guid? ProductoId = null, Guid? Id = null, Guid? PresupuestoId = null, Guid? LineaPresupuestoId = null);

/// <summary>
/// Alta de un pedido de venta. Lo que se deja a null lo ponen los presupuestos de los que salen sus líneas o, si no sale de ninguno, la ficha del cliente:
/// comercial, transportista, Incoterm, portes y observaciones (las suyas para documentos). Para dejar algo a propósito sin poner se envía una cadena vacía o
/// un identificador a ceros.
/// </summary>
/// <param name="Cargos">Null = los que iban aparte en sus presupuestos.</param>
/// <param name="FechaEntrega">El día en que el cliente lo quiere.</param>
/// <param name="Referencia">El número que le da el cliente. Pasa a sus albaranes y a su factura.</param>
/// <param name="OmitirCargosDefecto">Sin los cargos y abonos que la empresa mete siempre en el precio o en el coste.</param>
/// <param name="FormaPagoId">Cómo se paga. Null = como diga la ficha del cliente cuando se facture. Pasa a sus albaranes y a su factura.</param>
/// <param name="SolicitadoPor">Quién lo pide en casa del cliente.</param>
/// <param name="Via">Por dónde ha llegado.</param>
/// <param name="Urgente">Va antes que los demás al repartir la mercancía.</param>
/// <param name="NotasInternas">Lo que solo se lee dentro.</param>
/// <param name="Confirmar">Queda ya confirmado, con la mercancía reservada. Si no se puede confirmar, no se guarda.</param>
/// <param name="FacturarAId">A quién se facturará. Null = a quien digan sus presupuestos o la ficha del cliente; vacío, a él mismo.</param>
/// <param name="Divisa">En qué moneda van los precios, con su código ISO 4217. Null = la de sus presupuestos o la del cliente al que se factura.</param>
/// <param name="Cambio">Las unidades que se dan por un euro, si se ha acordado con el cliente. Null = el acordado en ellos o, si no, el del día; cero = el del día.</param>
public sealed record CrearPedidoVentaComando(Guid ClienteId, IReadOnlyList<LineaPedidoVentaComando> Lineas, DateOnly? Fecha = null,
    Guid? ComercialId = null, Guid? AlmacenId = null, string? DireccionEnvio = null,
    string? Incoterm = null, Guid? TransportistaId = null, PortesFactura? Portes = null,
    Guid? CentroCosteId = null, string? Observaciones = null, IReadOnlyList<CargoComando>? Cargos = null, DateOnly? FechaEntrega = null, string? Referencia = null,
    bool OmitirCargosDefecto = false, Guid? FormaPagoId = null, string? SolicitadoPor = null, ViaPedido? Via = null, bool Urgente = false, string? NotasInternas = null, bool Confirmar = false,
    Guid? FacturarAId = null, string? Divisa = null, decimal? Cambio = null)
{
    /// <summary>El prefijo de la serie con la que se numera. Null = la del cliente, la del centro o la general de la empresa.</summary>
    public string? Serie { get; init; }

    internal MonedaPedida Moneda => new(Divisa, Cambio);
}

/// <param name="Referencia">El número que le da el cliente al pedido. Null = la referencia del presupuesto.</param>
/// <param name="Confirmar">Queda ya confirmado y con la mercancía reservada. Si no se puede confirmar, no se crea.</param>
public sealed record CrearPedidoDesdePresupuestoComando(Guid PresupuestoId, DateOnly? Fecha = null, DateOnly? FechaEntrega = null, string? Referencia = null, bool Confirmar = false);

// ----------------------------------------------------------------------------- Pedidos
public sealed class CrearPedidoVenta
{
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IRepositorioPresupuestos _presupuestos;
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IConsultaClientes _clientes;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IResolverSerie _resolverSerie;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IReloj _reloj;
    private readonly PreparacionPedidos _preparacion;
    private readonly PresupuestosEnPedidos _enPresupuestos;
    private readonly PagadoresDeVenta _pagadores;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly IConsultaAlmacenes _almacenes;
    private readonly ImputacionCentros _centros;
    private readonly DecidirPedidoVenta _decidir;
    private readonly IAvisosPeticion _avisos;

    public CrearPedidoVenta(IRepositorioPedidosVenta pedidos, IRepositorioPresupuestos presupuestos, IRepositorioAlbaranesVenta albaranes, IConsultaClientes clientes, ControlBloqueosTercero bloqueos,
        IResolverSerie resolverSerie, IUnidadDeTrabajoFacturacion unidad, IReloj reloj, PreparacionPedidos preparacion, PresupuestosEnPedidos enPresupuestos, PagadoresDeVenta pagadores,
        CabecerasDeVenta cabeceras, IConsultaAlmacenes almacenes, ImputacionCentros centros, DecidirPedidoVenta decidir, IAvisosPeticion avisos)
    {
        _pedidos = pedidos;
        _presupuestos = presupuestos;
        _albaranes = albaranes;
        _clientes = clientes;
        _bloqueos = bloqueos;
        _resolverSerie = resolverSerie;
        _unidad = unidad;
        _reloj = reloj;
        _preparacion = preparacion;
        _enPresupuestos = enPresupuestos;
        _pagadores = pagadores;
        _cabeceras = cabeceras;
        _almacenes = almacenes;
        _centros = centros;
        _decidir = decidir;
        _avisos = avisos;
    }

    public async Task<Resultado<PedidoVentaDto>> EjecutarAsync(Guid empresaId, CrearPedidoVentaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (comando.Lineas?.Any(l => l.LineaPresupuestoId is not null) == true)
        {
            // Que nadie esté entregando ni pidiendo lo mismo del presupuesto a la vez.
            await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        }

        if (await _clientes.ObtenerAsync(comando.ClienteId, ct).ConfigureAwait(false) is not { } cliente)
        {
            return No(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        if (!cliente.Activo)
        {
            return No(TerceroDeBaja.Cliente(cliente.Nombre));
        }

        if (cliente.EsPotencial)
        {
            return No(CondicionesVentaCliente.ErrorPotencial(cliente));
        }

        var fecha = comando.Fecha ?? _reloj.Hoy;
        if (await _bloqueos.ClienteAsync(cliente, ProcesoBloqueado.PedidosVenta, fecha, ct).ConfigureAwait(false) is { } bloqueo)
        {
            return No(bloqueo);
        }

        var lineas = await _preparacion.LineasAsync(empresaId, cliente.Id, cliente, comando.FacturarAId, comando.Moneda, fecha, comando.Lineas ?? [], comando.Cargos, null, !comando.OmitirCargosDefecto, ct).ConfigureAwait(false);
        if (lineas.EsFallo)
        {
            return No(lineas.Error);
        }

        var pagador = lineas.Valor.Pagador;
        if (await _pagadores.NoValidoAsync(pagador, cliente, cliente.Nombre, ProcesoBloqueado.PedidosVenta, fecha, soloLoPedido: false, ct).ConfigureAwait(false) is { } noSeLeFactura)
        {
            return No(noSeLeFactura);
        }

        var cabecera = await CabeceraAsync(empresaId, comando, cliente, pagador.Id, lineas.Valor.Presupuestos, ct).ConfigureAwait(false);
        if (cabecera.EsFallo)
        {
            return No(cabecera.Error);
        }

        var serie = await _resolverSerie.ParaAsync(empresaId, TipoDocumento.PedidoVenta, fecha.Year, comando.Serie, cliente.Id, cabecera.Valor.CentroCosteId, ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return No(serie.Error);
        }

        var numero = await _pedidos.SiguienteNumeroAsync(empresaId, serie.Valor, ct).ConfigureAwait(false);
        var hecho = PedidoVenta.Crear(empresaId, cliente.Id, cliente.Nombre, fecha, numero, lineas.Valor.Lineas, _reloj, serie.Valor.PrefijoONulo);
        if (hecho.EsFallo)
        {
            return No(hecho.Error);
        }

        var (pedido, c) = (hecho.Valor, cabecera.Valor);
        pedido.EstablecerComercial(c.ComercialId, c.ComercialNombre);
        pedido.EstablecerEnvio(c.AlmacenId, c.AlmacenNombre, c.DireccionEnvio);
        pedido.EstablecerExpedicion(c.Incoterm, c.TransportistaId, c.TransportistaNombre, c.Portes);
        pedido.EstablecerCentroCoste(c.CentroCosteId);
        pedido.EstablecerFormaPago(c.FormaPagoId, c.FormaPagoNombre);
        pedido.EstablecerSolicitud(c.AtencionDe, comando.Via, comando.Urgente);
        pedido.EstablecerNotasInternas(c.NotasInternas);
        pedido.EstablecerObservaciones(c.Observaciones);
        var puesto = pedido.EstablecerFechaEntrega(comando.FechaEntrega) is { EsFallo: true } entrega ? entrega
            : pedido.EstablecerReferencia(c.Referencia) is { EsFallo: true } referencia ? referencia
            : pedido.EstablecerCargos(lineas.Valor.Cargos ?? []) is { EsFallo: true } cargos ? cargos
            : pedido.EstablecerFacturarA(pagador.Id, pagador.Nombre) is { EsFallo: true } aOtro ? aOtro
            : pedido.EstablecerMoneda(lineas.Valor.Moneda) is { EsFallo: true } enOtra ? enOtra
            : _enPresupuestos.Anotar(pedido, [], lineas.Valor.Presupuestos);
        if (puesto.EsFallo)
        {
            return No(puesto.Error);
        }

        var confirmado = comando.Confirmar ? await _decidir.ConfirmarSinGuardarAsync(pedido, ct).ConfigureAwait(false) : Resultado.Ok<string?>(null);
        if (confirmado.EsFallo)
        {
            return No(confirmado.Error);
        }

        if (await EdicionPedidosVenta.RepetidoAsync(_pedidos, pedido, ct).ConfigureAwait(false) is { } repetido)
        {
            _avisos.Avisar(repetido);
        }

        _pedidos.Agregar(pedido);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (comando.Confirmar)
        {
            await _decidir.ReservarAsync(pedido, ct).ConfigureAwait(false);
        }

        return Resultado.Ok(PedidoVentaDto.Desde(pedido) with { AvisoRiesgo = confirmado.Valor });
    }

    private static Resultado<PedidoVentaDto> No(Error error) => Resultado.Fallo<PedidoVentaDto>(error);

    /// <summary>Lo que se indica y, en lo demás, lo de sus presupuestos —el primero que lo diga— o, si no sale de ninguno, lo de la ficha del cliente.</summary>
    private async Task<Resultado<CabeceraPresupuesto>> CabeceraAsync(Guid empresaId, CrearPedidoVentaComando d, ClienteDto cliente, Guid pagadorId, IReadOnlyList<Presupuesto> presupuestos, CancellationToken ct)
    {
        var suyas = new List<CabeceraPresupuesto>();
        foreach (var presupuesto in presupuestos)
        {
            // Cómo se paga lo dice quien paga: si ahora es otro, no vale lo que se acordó con el de antes.
            var suya = await _cabeceras.CompletarAsync(presupuesto, ct).ConfigureAwait(false);
            suyas.Add(presupuesto.PagadorId == pagadorId ? suya : suya with { FormaPagoId = null, FormaPagoNombre = null });
        }

        var propone = suyas.Count > 0 ? CabeceraPresupuesto.Juntar(suyas) : EdicionPresupuestos.DeSuFicha(await _cabeceras.DelClienteAsync(empresaId, cliente, ct).ConfigureAwait(false));
        var comercial = await _cabeceras.ComercialAsync(DocumentoConCabecera.Pedido, d.ComercialId ?? propone.ComercialId, propone.ComercialId, propone.ComercialNombre, ct).ConfigureAwait(false);
        var transportista = await _cabeceras.TransportistaAsync(DocumentoConCabecera.Pedido, d.TransportistaId ?? propone.TransportistaId, propone.TransportistaId, propone.TransportistaNombre, ct)
            .ConfigureAwait(false);
        var formaPago = await _cabeceras.FormaPagoAsync(d.FormaPagoId ?? propone.FormaPagoId, propone.FormaPagoId, propone.FormaPagoNombre, ct).ConfigureAwait(false);
        var almacen = d.AlmacenId is { } elegido && elegido != Guid.Empty && elegido != propone.AlmacenId ? await _almacenes.ParaServirAsync(elegido, ct).ConfigureAwait(false)
            : Resultado.Ok(propone.AlmacenNombre ?? string.Empty);
        if (comercial.EsFallo || transportista.EsFallo || formaPago.EsFallo || almacen.EsFallo)
        {
            return Resultado.Fallo<CabeceraPresupuesto>(comercial.EsFallo ? comercial.Error : transportista.EsFallo ? transportista.Error : formaPago.EsFallo ? formaPago.Error : almacen.Error);
        }

        return await _centros.ComprobarAsync(empresaId, d.CentroCosteId, propone.CentroCosteId, ct).ConfigureAwait(false) is { } centroNoValido ? Resultado.Fallo<CabeceraPresupuesto>(centroNoValido)
            : Resultado.Ok(propone with
            {
                Referencia = d.Referencia ?? propone.Referencia,
                AtencionDe = d.SolicitadoPor ?? propone.AtencionDe,
                ComercialId = comercial.Valor.Id,
                ComercialNombre = comercial.Valor.Nombre,
                AlmacenId = d.AlmacenId ?? propone.AlmacenId,
                AlmacenNombre = almacen.Valor,
                DireccionEnvio = d.DireccionEnvio ?? propone.DireccionEnvio,
                Incoterm = d.Incoterm ?? propone.Incoterm,
                TransportistaId = transportista.Valor.Id,
                TransportistaNombre = transportista.Valor.Nombre,
                Portes = d.Portes ?? propone.Portes,
                CentroCosteId = d.CentroCosteId ?? propone.CentroCosteId,
                FormaPagoId = formaPago.Valor.Id,
                FormaPagoNombre = formaPago.Valor.Nombre,
                Observaciones = d.Observaciones ?? propone.Observaciones,
                NotasInternas = d.NotasInternas ?? propone.NotasInternas,
            });
    }

    /// <summary>Un pedido con todo lo que queda de un presupuesto: entero o, si ya se ha pedido o entregado una parte, el resto.</summary>
    public async Task<Resultado<PedidoVentaDto>> DesdePresupuestoAsync(Guid empresaId, CrearPedidoDesdePresupuestoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        // Que nadie lo esté entregando ni pidiendo a la vez.
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        if (await _presupuestos.ObtenerPorIdAsync(comando.PresupuestoId, ct).ConfigureAwait(false) is not { } presupuesto)
        {
            return No(Error.NoEncontrado("presupuesto.no_encontrado", "No se encontró el presupuesto."));
        }

        return presupuesto.PuedePedirse() is { EsFallo: true } cerrado ? No(cerrado.Error)
            : await EjecutarAsync(empresaId, new CrearPedidoVentaComando(presupuesto.ClienteId,
                presupuesto.Lineas.Where(l => l.Pendiente > 0m).Select(l => new LineaPedidoVentaComando(null, l.Pendiente, PresupuestoId: presupuesto.Id, LineaPresupuestoId: l.Id)).ToList(),
                comando.Fecha, FechaEntrega: comando.FechaEntrega, Referencia: comando.Referencia, Confirmar: comando.Confirmar), ct).ConfigureAwait(false);
    }
}

public sealed class DecidirPedidoVenta
{
    /// <summary>Tipo de origen con el que el módulo de inventario agrupa las reservas de un pedido de venta.</summary>
    public const string OrigenReserva = "PedidoVenta";

    private readonly IRepositorioPedidosVenta _repo;
    private readonly PresupuestosEnPedidos _enPresupuestos;
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IReservasStock _reservas;
    private readonly IConsultaClientes _clientes;
    private readonly CalculoPendienteFacturar _pendiente;
    private readonly ControlRiesgoVenta _controlRiesgo;

    public DecidirPedidoVenta(IRepositorioPedidosVenta repo, PresupuestosEnPedidos enPresupuestos, IRepositorioAlbaranesVenta albaranes, IUnidadDeTrabajoFacturacion unidad, IReservasStock reservas,
        IConsultaClientes clientes, CalculoPendienteFacturar pendiente, ControlRiesgoVenta controlRiesgo)
    {
        _repo = repo;
        _enPresupuestos = enPresupuestos;
        _albaranes = albaranes;
        _unidad = unidad;
        _reservas = reservas;
        _clientes = clientes;
        _pendiente = pendiente;
        _controlRiesgo = controlRiesgo;
    }

    /// <summary>
    /// Confirma el pedido y reserva (best-effort) el stock pendiente de servir de sus líneas con artículo.
    /// Si el cliente tiene límite de riesgo, comprueba su riesgo más este pedido (con IVA) y aplica la
    /// política de la empresa: avisa, o no lo confirma si la empresa bloquea y el usuario no fuerza el riesgo.
    /// </summary>
    public async Task<Resultado<PedidoVentaDto>> ConfirmarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await ParaCambiarAsync(empresaId, id, ct).ConfigureAwait(false) is not { } pedido)
        {
            return Resultado.Fallo<PedidoVentaDto>(NoExiste());
        }

        var confirmado = await ConfirmarSinGuardarAsync(pedido, ct).ConfigureAwait(false);
        if (confirmado.EsFallo)
        {
            return Resultado.Fallo<PedidoVentaDto>(confirmado.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await ReservarAsync(pedido, ct).ConfigureAwait(false);
        return Resultado.Ok(PedidoVentaDto.Desde(pedido) with { AvisoRiesgo = confirmado.Valor });
    }

    /// <summary>Confirma el pedido y comprueba el riesgo del cliente. Falta guardarlo y, después, reservar su mercancía.</summary>
    /// <returns>El aviso, si pasa su límite y se puede seguir.</returns>
    internal async Task<Resultado<string?>> ConfirmarSinGuardarAsync(PedidoVenta pedido, CancellationToken ct)
    {
        var confirmado = pedido.Confirmar();
        return confirmado.EsFallo ? Resultado.Fallo<string?>(confirmado.Error) : await RiesgoAsync(pedido, 0m, ct).ConfigureAwait(false);
    }

    /// <summary>Comprueba el límite de riesgo del cliente al que se factura con lo que le falta por servir al pedido.</summary>
    /// <param name="antes">Lo que ya sumaba, si se está cambiando. Lo que no pide más no se comprueba.</param>
    /// <returns>El aviso, si lo hay.</returns>
    internal async Task<Resultado<string?>> RiesgoAsync(PedidoVenta pedido, decimal antes, CancellationToken ct)
    {
        if (await _clientes.ObtenerAsync(pedido.PagadorId, ct).ConfigureAwait(false) is not { LimiteRiesgo: > 0m } cliente)
        {
            return Resultado.Ok<string?>(null);
        }

        var importe = await ImporteAsync(pedido, ct).ConfigureAwait(false);
        if (antes > 0m && importe <= antes)
        {
            return Resultado.Ok<string?>(null);
        }

        var decision = await _controlRiesgo.ComprobarAsync(pedido.EmpresaId, cliente.Id, cliente.LimiteRiesgo, importe, antes > 0m ? null : pedido.Id, DocumentoRiesgo.Pedido, yaPedido: antes,
                pagador: pedido.FacturarANombre, ct: ct)
            .ConfigureAwait(false);
        return decision.EsFallo ? Resultado.Fallo<string?>(decision.Error) : Resultado.Ok(decision.Valor.Aviso);
    }

    /// <summary>Lo que le falta por servir al pedido, con IVA.</summary>
    internal Task<decimal> ImporteAsync(PedidoVenta pedido, CancellationToken ct) => _pendiente.ImporteAsync(pedido.EmpresaId, pedido, ct);

    /// <summary>Reserva lo que haya de lo que le falta por entregar.</summary>
    internal async Task ReservarAsync(PedidoVenta pedido, CancellationToken ct)
    {
        var lineas = Pendiente(pedido).Select(m => new LineaAReservar(m.Key, m.Value)).ToList();
        if (lineas.Count > 0)
        {
            await _reservas.ReservarParaOrigenAsync(pedido.EmpresaId, OrigenReserva, pedido.Id, pedido.NumeroCompleto, lineas, pedido.ClienteId, pedido.AlmacenId, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Ajusta lo reservado a lo que ahora le falta por entregar. Lo que no cambia sigue como estaba.</summary>
    /// <param name="antes">Lo que le faltaba.</param>
    internal async Task AjustarReservasAsync(PedidoVenta pedido, IReadOnlyDictionary<Guid, decimal> antes, bool otroAlmacen, CancellationToken ct)
    {
        var ahora = Pendiente(pedido);
        var cambian = antes.Keys.Union(ahora.Keys).Where(id => otroAlmacen || antes.GetValueOrDefault(id) != ahora.GetValueOrDefault(id))
            .Select(id => new LineaAReservar(id, ahora.GetValueOrDefault(id))).ToList();
        if (cambian.Count > 0)
        {
            await _reservas.AjustarOrigenAsync(pedido.EmpresaId, OrigenReserva, pedido.Id, pedido.NumeroCompleto, cambian, pedido.ClienteId, pedido.AlmacenId, otroAlmacen, ct).ConfigureAwait(false);
        }
    }

    /// <summary>Lo que le falta por entregar de cada artículo; de un kit, de sus componentes.</summary>
    internal static Dictionary<Guid, decimal> Pendiente(PedidoVenta pedido) =>
        pedido.Lineas.SelectMany(l => l.Mercancia(l.PendienteServir)).GroupBy(m => m.ProductoId).ToDictionary(g => g.Key, g => g.Sum(m => m.Cantidad));

    /// <summary>Da por servido lo que falta de esas líneas, o de todas: suelta lo reservado para ellas.</summary>
    public Task<Resultado<PedidoVentaDto>> DarPorServidoAsync(Guid empresaId, Guid id, IReadOnlyList<Guid>? lineaIds, string? motivo, CancellationToken ct = default) =>
        CambiarPendienteAsync(empresaId, id, p => Task.FromResult(p.DarPorServido(lineaIds, motivo)), ct);

    /// <summary>Vuelve a dejar por entregar lo que se dio por servido, y lo reserva si lo hay.</summary>
    public async Task<Resultado<PedidoVentaDto>> VolverAAbrirAsync(Guid empresaId, Guid id, IReadOnlyList<Guid>? lineaIds, CancellationToken ct = default)
    {
        string? aviso = null;
        var abierto = await CambiarPendienteAsync(empresaId, id, async p =>
        {
            var antes = await ImporteAsync(p, ct).ConfigureAwait(false);
            if (p.VolverAAbrir(lineaIds) is { EsFallo: true } no)
            {
                return no;
            }

            var riesgo = await RiesgoAsync(p, antes, ct).ConfigureAwait(false);
            aviso = riesgo.EsCorrecto ? riesgo.Valor : null;
            return riesgo.EsFallo ? Resultado.Fallo(riesgo.Error) : Resultado.Ok();
        }, ct).ConfigureAwait(false);
        return abierto.EsFallo ? abierto : Resultado.Ok(abierto.Valor with { AvisoRiesgo = aviso });
    }

    private async Task<Resultado<PedidoVentaDto>> CambiarPendienteAsync(Guid empresaId, Guid id, Func<PedidoVenta, Task<Resultado>> accion, CancellationToken ct)
    {
        if (await ParaCambiarAsync(empresaId, id, ct).ConfigureAwait(false) is not { } pedido)
        {
            return Resultado.Fallo<PedidoVentaDto>(NoExiste());
        }

        var antes = Pendiente(pedido);
        if (await accion(pedido).ConfigureAwait(false) is { EsFallo: true } no)
        {
            return Resultado.Fallo<PedidoVentaDto>(no.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await AjustarReservasAsync(pedido, antes, otroAlmacen: false, ct).ConfigureAwait(false);
        return Resultado.Ok(PedidoVentaDto.Desde(pedido));
    }

    /// <summary>El pedido, sin que nadie lo esté entregando, facturando ni cambiando a la vez. Null si no existe.</summary>
    private async Task<PedidoVenta?> ParaCambiarAsync(Guid empresaId, Guid id, CancellationToken ct)
    {
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        return await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
    }

    internal static Error NoExiste() => Error.NoEncontrado("pedidoventa.no_encontrado", "No se encontró el pedido.");

    /// <summary>
    /// Cancela el pedido y libera cualquier reserva de stock asociada. Lo que tomaba de sus presupuestos y no ha salido
    /// vuelve a estar pendiente en ellos: se puede pedir, entregar o dar por cerrado.
    /// </summary>
    public Task<Resultado<PedidoVentaDto>> CancelarAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, async p =>
        {
            var tomaba = p.Tomado();
            var r = p.Cancelar();
            if (r.EsCorrecto)
            {
                await _enPresupuestos.DevolverAsync(empresaId, [(p, tomaba)], ct).ConfigureAwait(false);
            }

            return r;
        }, p => _reservas.LiberarPorOrigenAsync(empresaId, OrigenReserva, p.Id, ct), ct);

    /// <summary>Cambia el día en que hay que entregarlo. Null = el que se pueda.</summary>
    public Task<Resultado<PedidoVentaDto>> CambiarFechaEntregaAsync(Guid empresaId, Guid id, DateOnly? fecha, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, p => Task.FromResult(p.EstablecerFechaEntrega(fecha)), null, ct);

    /// <summary>Cambia el número que le da el cliente. Null = sin él.</summary>
    public Task<Resultado<PedidoVentaDto>> CambiarReferenciaAsync(Guid empresaId, Guid id, string? referencia, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, p => Task.FromResult(p.EstablecerReferencia(referencia)), null, ct);

    private async Task<Resultado<PedidoVentaDto>> CambiarAsync(Guid empresaId, Guid id, Func<PedidoVenta, Task<Resultado>> accion, Func<PedidoVenta, Task>? despuesDeGuardar, CancellationToken ct)
    {
        if (await ParaCambiarAsync(empresaId, id, ct).ConfigureAwait(false) is not { } pedido)
        {
            return Resultado.Fallo<PedidoVentaDto>(NoExiste());
        }

        var r = await accion(pedido).ConfigureAwait(false);
        if (r.EsFallo)
        {
            return Resultado.Fallo<PedidoVentaDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (despuesDeGuardar is not null)
        {
            await despuesDeGuardar(pedido).ConfigureAwait(false);
        }

        return Resultado.Ok(PedidoVentaDto.Desde(pedido));
    }
}

public sealed class ListarPedidosVenta
{
    private readonly IRepositorioPedidosVenta _repo;
    public ListarPedidosVenta(IRepositorioPedidosVenta repo) => _repo = repo;
    public Task<IReadOnlyList<PedidoVentaDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default) => _repo.ListarAsync(empresaId, ct);

    public Task<ListaPedidosVenta> BuscarAsync(Guid empresaId, FiltroPedidosVenta filtro, CancellationToken ct = default) => _repo.BuscarAsync(empresaId, filtro, ct);
}

public sealed class ObtenerPedidoVenta
{
    private readonly IRepositorioPedidosVenta _repo;
    private readonly PlasticoEnVentas _plastico;
    private readonly TotalesDeVenta _totales;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly IReservasStock _reservas;

    public ObtenerPedidoVenta(IRepositorioPedidosVenta repo, PlasticoEnVentas plastico, TotalesDeVenta totales, CabecerasDeVenta cabeceras, IReservasStock reservas)
    {
        _reservas = reservas;
        _cabeceras = cabeceras;
        _repo = repo;
        _plastico = plastico;
        _totales = totales;
    }

    public async Task<PedidoVentaDto?> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _repo.ObtenerDtoAsync(id, ct).ConfigureAwait(false) is not { } p ? null : p with
        {
            Totales = await _totales.CalcularAsync(empresaId, p, ct).ConfigureAwait(false),
            Idioma = await _cabeceras.IdiomaAsync(p.ClienteId, ct).ConfigureAwait(false),
            FormaPagoCliente = await _cabeceras.NombreHabitualAsync(empresaId, p.PagadorId, ct).ConfigureAwait(false),
            Lineas = await ConReservasAsync(empresaId, p, ct).ConfigureAwait(false),
            MencionPlastico = await _plastico.EnOfertaAsync(empresaId, p.PagadorId, p.ClienteId, p.Fecha, p.Lineas.Select(l => (l.ProductoId, l.Cantidad - l.CantidadAnulada, l.Kit)), ct).ConfigureAwait(false),
        };

    /// <summary>Lo reservado se guarda por artículo: si hay dos líneas del mismo, se llenan por su orden.</summary>
    private async Task<IReadOnlyList<LineaPedidoVentaDto>> ConReservasAsync(Guid empresaId, PedidoVentaDto p, CancellationToken ct)
    {
        if (p.Estado is not (nameof(EstadoPedidoVenta.Confirmado) or nameof(EstadoPedidoVenta.Servido)) || p.ServidoCompleto)
        {
            return p.Lineas;
        }

        var quedan = new Dictionary<Guid, decimal>(await _reservas.ReservadoActivoPorOrigenAsync(empresaId, DecidirPedidoVenta.OrigenReserva, p.Id, ct).ConfigureAwait(false));
        return p.Lineas.Select(l =>
        {
            if (l.ProductoId is not { } articulo || l.Kit is not null)
            {
                return l;
            }

            var suyo = Math.Min(l.PendienteServir, quedan.GetValueOrDefault(articulo));
            quedan[articulo] = quedan.GetValueOrDefault(articulo) - suyo;
            return l with { Reservado = suyo };
        }).ToList();
    }
}
