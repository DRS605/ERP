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

    /// <summary>Los cargos y abonos que lleva en su precio o en su coste, suyos o del presupuesto.</summary>
    public IReadOnlyList<CargoDeLinea> Cargos { get; init; } = [];
}

public sealed record PedidoVentaDto(Guid Id, string Estado, int Ejercicio, int Numero, string NumeroCompleto, Guid ClienteId, string ClienteNombre,
    DateOnly Fecha, Guid? PresupuestoOrigenId, Guid? FacturaId, decimal Total, bool ServidoCompleto,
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

    /// <summary>Con su IVA y su recargo. Solo al consultar uno.</summary>
    public TotalesVenta? Totales { get; init; }

    /// <summary>Lo que pesa y abulta.</summary>
    public CargaDeVenta? Carga { get; init; }

    public static PedidoVentaDto Desde(PedidoVenta p) => new(p.Id, p.Estado.ToString(), p.Ejercicio, p.Numero, p.NumeroCompleto, p.ClienteId, p.ClienteNombre,
        p.Fecha, p.PresupuestoOrigenId, p.FacturaId, p.Total, p.ServidoCompleto,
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
        Carga = p.Carga,
    };
}

/// <summary>Un pedido en la lista.</summary>
/// <param name="Base">Lo que suma, sin IVA.</param>
/// <param name="PorServir">Lo que falta por entregar, sin IVA.</param>
/// <param name="PorFacturar">Lo entregado que aún no tiene factura, sin IVA.</param>
public sealed record PedidoVentaResumen(Guid Id, string NumeroCompleto, DateOnly Fecha, DateOnly? FechaEntrega, Guid ClienteId, string ClienteNombre, string? Referencia, string Situacion, bool Urgente,
    ViaPedido? Via, string? SolicitadoPor, string? ComercialNombre, string? AlmacenNombre, string? TransportistaNombre, string? FormaPagoNombre, string? DireccionEnvio, int Lineas, decimal Base,
    decimal PorServir, decimal PorFacturar)
{
    public static PedidoVentaResumen De(PedidoVenta p)
    {
        ArgumentNullException.ThrowIfNull(p);
        var abierto = p.Estado is EstadoPedidoVenta.Confirmado or EstadoPedidoVenta.Servido;
        return new PedidoVentaResumen(p.Id, p.NumeroCompleto, p.Fecha, p.FechaEntrega, p.ClienteId, p.ClienteNombre, p.Referencia, p.Situacion, p.Urgente, p.Via, p.SolicitadoPor, p.ComercialNombre,
            p.AlmacenNombre, p.TransportistaNombre, p.FormaPagoNombre, p.DireccionEnvio, p.Lineas.Count, p.Total,
            abierto ? Redondeo.Dos(p.Lineas.Sum(l => l.BaseDe(l.PendienteServir))) : 0m, abierto ? Redondeo.Dos(p.Lineas.Sum(l => l.BaseDe(l.ServidoSinFacturar))) : 0m);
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

    /// <summary>Pedidos confirmados o en curso de la empresa (de un cliente, si se indica), para calcular su riesgo.</summary>
    Task<IReadOnlyList<PedidoVenta>> ListarAbiertosAsync(Guid empresaId, Guid? clienteId, CancellationToken ct = default);
    Task<PedidoVentaDto?> ObtenerDtoAsync(Guid id, CancellationToken ct = default);
    Task<int> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default);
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
public sealed record LineaPedidoVentaComando(string? Descripcion, decimal Cantidad, decimal? PrecioUnitario = null,
    string? CodigoIva = null, decimal? PorcentajeDescuento = null, Guid? ProductoId = null, Guid? Id = null);

/// <summary>
/// Alta de un pedido de venta. Lo que se deja a null lo pone la ficha del cliente: comercial,
/// transportista, Incoterm, portes y observaciones (las suyas para documentos). Para dejar a propósito
/// el pedido sin Incoterm u observaciones se envía cadena vacía.
/// </summary>
/// <param name="FechaEntrega">El día en que el cliente lo quiere.</param>
/// <param name="Referencia">El número que le da el cliente. Pasa a sus albaranes y a su factura.</param>
/// <param name="OmitirCargosDefecto">Sin los cargos y abonos que la empresa mete siempre en el precio o en el coste.</param>
/// <param name="FormaPagoId">Cómo se paga. Null = como diga la ficha del cliente cuando se facture. Pasa a sus albaranes y a su factura.</param>
/// <param name="SolicitadoPor">Quién lo pide en casa del cliente.</param>
/// <param name="Via">Por dónde ha llegado.</param>
/// <param name="Urgente">Va antes que los demás al repartir la mercancía.</param>
/// <param name="NotasInternas">Lo que solo se lee dentro.</param>
/// <param name="Confirmar">Queda ya confirmado, con la mercancía reservada. Si no se puede confirmar, no se guarda.</param>
public sealed record CrearPedidoVentaComando(Guid ClienteId, IReadOnlyList<LineaPedidoVentaComando> Lineas, DateOnly? Fecha = null,
    Guid? ComercialId = null, string? ComercialNombre = null,
    Guid? AlmacenId = null, string? AlmacenNombre = null, string? DireccionEnvio = null,
    string? Incoterm = null, Guid? TransportistaId = null, string? TransportistaNombre = null, PortesFactura? Portes = null,
    Guid? CentroCosteId = null, string? Observaciones = null, IReadOnlyList<CargoComando>? Cargos = null, DateOnly? FechaEntrega = null, string? Referencia = null,
    bool OmitirCargosDefecto = false, Guid? FormaPagoId = null, string? SolicitadoPor = null, ViaPedido? Via = null, bool Urgente = false, string? NotasInternas = null, bool Confirmar = false);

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
    private readonly IRepositorioComerciales _comerciales;
    private readonly IRepositorioTransportistas _transportistas;
    private readonly PropuestaTransportista _propuestaTransportista;
    private readonly AlxorCore.Catalogo.Aplicacion.IIvaPorClase _ivaPorClase;
    private readonly AlxorCore.Catalogo.Aplicacion.IResolverIvaEmpresa _resolverIva;
    private readonly LineasDeVenta _lineasDeVenta;
    private readonly CargosDeVenta _cargos;
    private readonly AlxorCore.Catalogo.Aplicacion.IConsultaProductos? _productos;
    private readonly AlxorCore.Nucleo.Aplicacion.IConsultaAlmacenes _almacenes;

    private readonly AlxorCore.Nucleo.Aplicacion.ImputacionCentros? _centros;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly DecidirPedidoVenta _decidir;
    private readonly IAvisosPeticion _avisos;

    public CrearPedidoVenta(IRepositorioPedidosVenta pedidos, IRepositorioPresupuestos presupuestos, IRepositorioAlbaranesVenta albaranes, IConsultaClientes clientes,
        ControlBloqueosTercero bloqueos, IResolverSerie resolverSerie, IUnidadDeTrabajoFacturacion unidad, IReloj reloj,
        IRepositorioComerciales comerciales, IRepositorioTransportistas transportistas, PropuestaTransportista propuestaTransportista,
        AlxorCore.Catalogo.Aplicacion.IIvaPorClase ivaPorClase, AlxorCore.Catalogo.Aplicacion.IResolverIvaEmpresa resolverIva, LineasDeVenta lineasDeVenta, CargosDeVenta cargos,
        CabecerasDeVenta cabeceras, DecidirPedidoVenta decidir, IAvisosPeticion avisos, AlxorCore.Nucleo.Aplicacion.IConsultaAlmacenes almacenes, AlxorCore.Catalogo.Aplicacion.IConsultaProductos? productos = null, AlxorCore.Nucleo.Aplicacion.ImputacionCentros? centros = null)
    {
        _cabeceras = cabeceras;
        _decidir = decidir;
        _avisos = avisos;
        _almacenes = almacenes;
        _centros = centros;
        _productos = productos;
        _propuestaTransportista = propuestaTransportista;
        _ivaPorClase = ivaPorClase;
        _resolverIva = resolverIva;
        _lineasDeVenta = lineasDeVenta;
        _cargos = cargos;
        _pedidos = pedidos;
        _presupuestos = presupuestos;
        _albaranes = albaranes;
        _clientes = clientes;
        _bloqueos = bloqueos;
        _resolverSerie = resolverSerie;
        _unidad = unidad;
        _reloj = reloj;
        _comerciales = comerciales;
        _transportistas = transportistas;
    }

    /// <summary>
    /// Cabecera comercial del pedido: lo indicado o, si no, lo de la ficha del cliente (el transportista, su
    /// habitual o el de la ruta de su zona). Los nombres del comercial y del transportista se congelan (se
    /// buscan si no vienen); un id que no existe se descarta.
    /// </summary>
    private async Task<(Guid? ComercialId, string? ComercialNombre, Guid? TransportistaId, string? TransportistaNombre, Error? Fallo)> ResolverCabeceraAsync(
        ClienteDto cliente, Guid? comercialId, string? comercialNombre, Guid? transportistaId, string? transportistaNombre, CancellationToken ct)
    {
        var delCliente = false;
        if (comercialId is null && cliente.ComercialId is { } cmCliente)
        {
            comercialId = cmCliente;
            comercialNombre = null;
            delCliente = true;
        }

        if (comercialId is { } cm)
        {
            // Un comercial de baja no entra en un pedido nuevo: el habitual del cliente se omite y uno indicado se rechaza.
            var comercial = await _comerciales.ObtenerPorIdAsync(cm, ct).ConfigureAwait(false);
            if (comercial is { Activo: false })
            {
                if (!delCliente)
                {
                    return (null, null, null, null, Error.Validacion("pedido_venta.comercial_de_baja", $"El comercial «{comercial.Nombre}» está de baja: elige otro o deja el pedido sin comercial."));
                }

                comercial = null;
            }

            comercialId = comercial?.Id;
            comercialNombre = comercial is null ? null : string.IsNullOrWhiteSpace(comercialNombre) ? comercial.Nombre : comercialNombre;
        }

        if (transportistaId is null)
        {
            var propuesto = await _propuestaTransportista.ParaClienteAsync(cliente, ct).ConfigureAwait(false);
            return (comercialId, comercialNombre, propuesto?.Id, propuesto?.Nombre, null);
        }

        if (transportistaId is { } tr)
        {
            // Un transportista de baja no entra en un pedido nuevo.
            var transportista = await _transportistas.ObtenerPorIdAsync(tr, ct).ConfigureAwait(false);
            if (transportista is { Activo: false })
            {
                return (null, null, null, null, Error.Validacion("pedido_venta.transportista_de_baja",
                    $"El transportista «{transportista.Nombre}» está de baja: elige otro o deja el pedido sin transportista."));
            }

            if (string.IsNullOrWhiteSpace(transportistaNombre))
            {
                transportistaId = transportista is null ? null : tr;
                transportistaNombre = transportista?.Nombre;
            }
        }

        return (comercialId, comercialNombre, transportistaId, transportistaNombre, null);
    }

    /// <summary>
    /// Aplica el régimen de IVA de la ficha del cliente (intracomunitario, exportación, exento, ISP) a
    /// los códigos de IVA de las líneas: las que llevarían cuota pasan al tipo del régimen.
    /// </summary>
    private async Task<Resultado<List<(Guid?, string, decimal, decimal, decimal, string)>>> AplicarRegimenAsync(
        Guid empresaId, ClienteDto? cliente, List<(Guid?, string, decimal, decimal, decimal, string)> lineas, CancellationToken ct)
    {
        if (cliente is null)
        {
            return Resultado.Ok(lineas);
        }

        var regimen = await RegimenIvaVenta.ResolverAsync(empresaId, cliente, _ivaPorClase, ct).ConfigureAwait(false);
        if (regimen.EsFallo)
        {
            return Resultado.Fallo<List<(Guid?, string, decimal, decimal, decimal, string)>>(regimen.Error);
        }

        var resultado = new List<(Guid?, string, decimal, decimal, decimal, string)>(lineas.Count);
        foreach (var l in lineas)
        {
            resultado.Add(l with { Item6 = await RegimenIvaVenta.CodigoLineaAsync(empresaId, l.Item6, regimen.Valor, _resolverIva, ct).ConfigureAwait(false) });
        }

        return Resultado.Ok(resultado);
    }

    public async Task<Resultado<PedidoVentaDto>> EjecutarAsync(Guid empresaId, CrearPedidoVentaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var cliente = await _clientes.ObtenerAsync(comando.ClienteId, ct).ConfigureAwait(false);
        if (cliente is null)
        {
            return Resultado.Fallo<PedidoVentaDto>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        if (!cliente.Activo)
        {
            return Resultado.Fallo<PedidoVentaDto>(TerceroDeBaja.Cliente(cliente.Nombre));
        }

        if (_productos is not null
            && await AlxorCore.Catalogo.Aplicacion.ArticuloEnDocumento.ComprobarVentaAsync(_productos, (comando.Lineas ?? []).Select(l => l.ProductoId), ct).ConfigureAwait(false) is { } articulo)
        {
            return Resultado.Fallo<PedidoVentaDto>(articulo);
        }

        if (_centros is not null && await _centros.ComprobarAsync(empresaId, comando.CentroCosteId, ct: ct).ConfigureAwait(false) is { } centroNoValido)
        {
            return Resultado.Fallo<PedidoVentaDto>(centroNoValido);
        }

        var almacen = comando.AlmacenId is { } deSalida ? await _almacenes.ParaServirAsync(deSalida, ct).ConfigureAwait(false) : null;
        if (almacen is { EsFallo: true })
        {
            return Resultado.Fallo<PedidoVentaDto>(almacen.Error);
        }

        if (cliente.EsPotencial)
        {
            return Resultado.Fallo<PedidoVentaDto>(CondicionesVentaCliente.ErrorPotencial(cliente));
        }

        if (await _bloqueos.ClienteAsync(cliente, ProcesoBloqueado.PedidosVenta, comando.Fecha, ct).ConfigureAwait(false) is { } bloqueo)
        {
            return Resultado.Fallo<PedidoVentaDto>(bloqueo);
        }

        var regimen = await RegimenIvaVenta.ResolverAsync(empresaId, cliente, _ivaPorClase, ct).ConfigureAwait(false);
        if (regimen.EsFallo)
        {
            return Resultado.Fallo<PedidoVentaDto>(regimen.Error);
        }

        var pedidas = (comando.Lineas ?? []).Select(l => new LineaComando(l.Cantidad, l.Descripcion, l.PrecioUnitario, string.IsNullOrWhiteSpace(l.CodigoIva) ? null : l.CodigoIva.Trim(),
            l.PorcentajeDescuento, l.ProductoId)).ToList();
        var resueltas = await _lineasDeVenta.ResolverAsync(empresaId, pedidas,
            _lineasDeVenta.Venta(cliente.Id, comando.Fecha ?? _reloj.Hoy, aMano: true), regimen.Valor, ct: ct).ConfigureAwait(false);
        if (resueltas.EsFallo)
        {
            return Resultado.Fallo<PedidoVentaDto>(resueltas.Error);
        }

        var conCargos = await _cargos.PonerAsync(empresaId, cliente, resueltas.Valor, resueltas.Valor.ConvertAll(_ => true), comando.Cargos, !comando.OmitirCargosDefecto, esFactura: false, regimen.Valor, ct)
            .ConfigureAwait(false);
        if (conCargos.EsFallo)
        {
            return Resultado.Fallo<PedidoVentaDto>(conCargos.Error);
        }

        var lineas = conCargos.Valor.Lineas.ConvertAll(l => (l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento, l.CodigoIva));
        var cabecera = await ResolverCabeceraAsync(cliente, comando.ComercialId, comando.ComercialNombre, comando.TransportistaId, comando.TransportistaNombre, ct).ConfigureAwait(false);
        if (cabecera.Fallo is { } falloCabecera)
        {
            return Resultado.Fallo<PedidoVentaDto>(falloCabecera);
        }

        var formaPago = await _cabeceras.FormaPagoAsync(comando.FormaPagoId, null, null, ct).ConfigureAwait(false);
        if (formaPago.EsFallo)
        {
            return Resultado.Fallo<PedidoVentaDto>(formaPago.Error);
        }

        return await CrearInternoAsync(empresaId, comando.ClienteId, cliente.Nombre, comando.Fecha, null, lineas, comando.Confirmar, ct, p =>
        {
            p.EstablecerInstantaneas(conCargos.Valor.Lineas.ConvertAll(l => l.Instantanea ?? new InstantaneaDeLinea()));
            p.EstablecerComercial(cabecera.ComercialId, cabecera.ComercialNombre);
            p.EstablecerEnvio(comando.AlmacenId, almacen?.Valor ?? comando.AlmacenNombre, comando.DireccionEnvio);
            p.EstablecerExpedicion(comando.Incoterm ?? cliente.Incoterm, cabecera.TransportistaId, cabecera.TransportistaNombre, comando.Portes ?? CondicionesVentaCliente.Portes(cliente));
            p.EstablecerCentroCoste(comando.CentroCosteId);
            p.EstablecerFormaPago(formaPago.Valor.Id, formaPago.Valor.Nombre);
            p.EstablecerSolicitud(comando.SolicitadoPor, comando.Via, comando.Urgente);
            p.EstablecerNotasInternas(comando.NotasInternas);
            p.EstablecerObservaciones(comando.Observaciones ?? cliente.ObservacionesDocumentos);
            return Acordado(p, comando.FechaEntrega, comando.Referencia) is { EsFallo: true } noVale ? noVale : p.EstablecerCargos(conCargos.Valor.Cargos.Select(c => c.Datos).ToList());
        }).ConfigureAwait(false);
    }

    public async Task<Resultado<PedidoVentaDto>> DesdePresupuestoAsync(Guid empresaId, CrearPedidoDesdePresupuestoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);

        // Que nadie lo esté entregando con un albarán mientras se convierte.
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        var presupuesto = await _presupuestos.ObtenerPorIdAsync(comando.PresupuestoId, ct).ConfigureAwait(false);
        if (presupuesto is null)
        {
            return Resultado.Fallo<PedidoVentaDto>(Error.NoEncontrado("presupuesto.no_encontrado", "No se encontró el presupuesto."));
        }

        // Un presupuesto se acepta una sola vez: o se factura o se convierte en un pedido, no las dos cosas
        // ni dos pedidos.
        if (presupuesto.PuedeAceptarse() is { EsFallo: true } cerrado)
        {
            return Resultado.Fallo<PedidoVentaDto>(cerrado.Error);
        }

        var cliente = await _clientes.ObtenerAsync(presupuesto.ClienteId, ct).ConfigureAwait(false);
        if (cliente is { Activo: false })
        {
            return Resultado.Fallo<PedidoVentaDto>(TerceroDeBaja.Cliente(cliente.Nombre));
        }

        if (cliente is { EsPotencial: true })
        {
            return Resultado.Fallo<PedidoVentaDto>(CondicionesVentaCliente.ErrorPotencial(cliente));
        }

        if (cliente is not null && await _bloqueos.ClienteAsync(cliente, ProcesoBloqueado.PedidosVenta, comando.Fecha, ct).ConfigureAwait(false) is { } bloqueo)
        {
            return Resultado.Fallo<PedidoVentaDto>(bloqueo);
        }

        var lineasRegimen = await AplicarRegimenAsync(empresaId, cliente, presupuesto.Lineas
            .Select(l => ((Guid?)l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento, l.CodigoIva)).ToList(), ct).ConfigureAwait(false);
        if (lineasRegimen.EsFallo)
        {
            return Resultado.Fallo<PedidoVentaDto>(lineasRegimen.Error);
        }

        var lineas = lineasRegimen.Valor;

        // Los que entran en el precio ya están en el de cada línea.
        var cargos = await _cargos.ResolverAsync(empresaId, cliente, presupuesto.Cargos.Where(c => c.Destino == DestinoCargo.Aparte).Select(c => CargoComando.De(c.Datos())).ToList(), deSiempre: false,
            esFactura: false, regimen: null, ct).ConfigureAwait(false);
        if (cargos.EsFallo)
        {
            return Resultado.Fallo<PedidoVentaDto>(cargos.Error);
        }

        var c = await _cabeceras.CompletarAsync(presupuesto, ct).ConfigureAwait(false);
        var caducado = presupuesto.Caducado(_reloj.Hoy);
        var pedido = await CrearInternoAsync(empresaId, presupuesto.ClienteId, presupuesto.ClienteNombre, comando.Fecha, presupuesto.Id, lineas, comando.Confirmar, ct,
            p =>
            {
                p.EstablecerInstantaneas(presupuesto.Lineas.Select(l => l.Instantanea()).ToList());
                p.EstablecerComercial(c.ComercialId, c.ComercialNombre);
                p.EstablecerEnvio(c.AlmacenId, c.AlmacenNombre, c.DireccionEnvio);
                p.EstablecerExpedicion(c.Incoterm, c.TransportistaId, c.TransportistaNombre, c.Portes);
                p.EstablecerCentroCoste(c.CentroCosteId);
                p.EstablecerFormaPago(c.FormaPagoId, c.FormaPagoNombre);
                p.EstablecerSolicitud(c.AtencionDe, null, false);
                p.EstablecerObservaciones(c.Observaciones);
                p.EstablecerNotasInternas(c.NotasInternas);
                return Acordado(p, comando.FechaEntrega, comando.Referencia ?? c.Referencia) is { EsFallo: true } noVale ? noVale
                    : p.EstablecerCargos(cargos.Valor.Select(x => x.Datos).ToList()) is { EsFallo: true } sinCargos ? sinCargos
                    : presupuesto.MarcarConvertidoEnPedido(p.Id);
            }).ConfigureAwait(false);
        if (pedido.EsCorrecto && caducado)
        {
            _avisos.Avisar(DecidirPresupuesto.Caduco(presupuesto));
        }

        return pedido;
    }

    /// <summary>Lo que ha dicho el cliente: para cuándo lo quiere y qué número le da él.</summary>
    private static Resultado Acordado(PedidoVenta pedido, DateOnly? entrega, string? referencia) =>
        pedido.EstablecerFechaEntrega(entrega) is { EsFallo: true } fecha ? fecha : pedido.EstablecerReferencia(referencia);

    private async Task<Resultado<PedidoVentaDto>> CrearInternoAsync(Guid empresaId, Guid clienteId, string clienteNombre, DateOnly? fechaOpt, Guid? presupuestoId,
        List<(Guid?, string, decimal, decimal, decimal, string)> lineas, bool confirmar, CancellationToken ct, Func<PedidoVenta, Resultado>? aplicarCabecera = null)
    {
        var fecha = fechaOpt ?? _reloj.Hoy;
        var numero = await _pedidos.SiguienteNumeroAsync(empresaId, fecha.Year, ct).ConfigureAwait(false);
        var serie = await _resolverSerie.ResolverPrefijoAsync(empresaId, TipoDocumento.PedidoVenta, clienteId, ct).ConfigureAwait(false);
        var pedido = PedidoVenta.Crear(empresaId, clienteId, clienteNombre, fecha, numero, presupuestoId, lineas, _reloj, serie);
        if (pedido.EsFallo)
        {
            return Resultado.Fallo<PedidoVentaDto>(pedido.Error);
        }

        if (aplicarCabecera?.Invoke(pedido.Valor) is { EsFallo: true } fallo)
        {
            return Resultado.Fallo<PedidoVentaDto>(fallo.Error);
        }

        var confirmado = confirmar ? await _decidir.ConfirmarSinGuardarAsync(pedido.Valor, ct).ConfigureAwait(false) : Resultado.Ok<string?>(null);
        if (confirmado.EsFallo)
        {
            return Resultado.Fallo<PedidoVentaDto>(confirmado.Error);
        }

        if (await EdicionPedidosVenta.RepetidoAsync(_pedidos, pedido.Valor, ct).ConfigureAwait(false) is { } repetido)
        {
            _avisos.Avisar(repetido);
        }

        _pedidos.Agregar(pedido.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (confirmar)
        {
            await _decidir.ReservarAsync(pedido.Valor, ct).ConfigureAwait(false);
        }

        return Resultado.Ok(PedidoVentaDto.Desde(pedido.Valor) with { AvisoRiesgo = confirmado.Valor });
    }
}

public sealed class DecidirPedidoVenta
{
    /// <summary>Tipo de origen con el que el módulo de inventario agrupa las reservas de un pedido de venta.</summary>
    public const string OrigenReserva = "PedidoVenta";

    private readonly IRepositorioPedidosVenta _repo;
    private readonly IRepositorioPresupuestos _presupuestos;
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IReservasStock _reservas;
    private readonly IConsultaClientes _clientes;
    private readonly CalculoPendienteFacturar _pendiente;
    private readonly ControlRiesgoVenta _controlRiesgo;

    public DecidirPedidoVenta(IRepositorioPedidosVenta repo, IRepositorioPresupuestos presupuestos, IRepositorioAlbaranesVenta albaranes, IUnidadDeTrabajoFacturacion unidad, IReservasStock reservas,
        IConsultaClientes clientes, CalculoPendienteFacturar pendiente, ControlRiesgoVenta controlRiesgo)
    {
        _repo = repo;
        _presupuestos = presupuestos;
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

    /// <summary>Comprueba el límite de riesgo del cliente con lo que le falta por servir al pedido.</summary>
    /// <param name="antes">Lo que ya sumaba, si se está cambiando. Lo que no pide más no se comprueba.</param>
    /// <returns>El aviso, si lo hay.</returns>
    internal async Task<Resultado<string?>> RiesgoAsync(PedidoVenta pedido, decimal antes, CancellationToken ct)
    {
        if (await _clientes.ObtenerAsync(pedido.ClienteId, ct).ConfigureAwait(false) is not { LimiteRiesgo: > 0m } cliente)
        {
            return Resultado.Ok<string?>(null);
        }

        var importe = await ImporteAsync(pedido, ct).ConfigureAwait(false);
        if (antes > 0m && importe <= antes)
        {
            return Resultado.Ok<string?>(null);
        }

        var decision = await _controlRiesgo.ComprobarAsync(pedido.EmpresaId, pedido.ClienteId, cliente.LimiteRiesgo, importe, antes > 0m ? null : pedido.Id, DocumentoRiesgo.Pedido, yaPedido: antes, ct: ct)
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
    /// Cancela el pedido y libera cualquier reserva de stock asociada. Si venía de un presupuesto y no
    /// llegó a facturarse nada, el presupuesto vuelve a borrador (se puede rechazar o volver a convertir).
    /// </summary>
    public Task<Resultado<PedidoVentaDto>> CancelarAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, async p =>
        {
            var r = p.Cancelar();
            if (r.EsCorrecto && p.Facturaciones.Count == 0)
            {
                foreach (var presupuesto in await _presupuestos.ListarPorPedidoAsync(id, ct).ConfigureAwait(false))
                {
                    presupuesto.Reabrir(p.Id);
                }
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
            FormaPagoCliente = await _cabeceras.NombreHabitualAsync(empresaId, p.ClienteId, ct).ConfigureAwait(false),
            Lineas = await ConReservasAsync(empresaId, p, ct).ConfigureAwait(false),
            MencionPlastico = await _plastico.EnOfertaAsync(empresaId, p.ClienteId, p.Fecha, p.Lineas.Select(l => (l.ProductoId, l.Cantidad - l.CantidadAnulada, l.Kit)), ct).ConfigureAwait(false),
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
