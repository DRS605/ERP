using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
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

    public static PedidoVentaDto Desde(PedidoVenta p) => new(p.Id, p.Estado.ToString(), p.Ejercicio, p.Numero, p.NumeroCompleto, p.ClienteId, p.ClienteNombre,
        p.Fecha, p.PresupuestoOrigenId, p.FacturaId, p.Total, p.ServidoCompleto,
        p.ComercialId, p.ComercialNombre, p.AlmacenId, p.AlmacenNombre, p.DireccionEnvio,
        p.Incoterm, p.TransportistaId, p.TransportistaNombre, p.Portes,
        p.CentroCosteId, p.Observaciones, p.TotalCargos,
        CargoVentaDto.De(p, p.CargosAparte, p.Lineas.Select(l => (l.Cantidad, l.PorcentajeDescuento, l.Cargos))),
        p.Lineas.Select(l => new LineaPedidoVentaDto(l.Id, l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento,
            l.CodigoIva, l.Base, l.CantidadServida, l.CantidadFacturada, l.PendienteServir, l.Kit, l.ReferenciaCliente) { CantidadSinFactura = l.CantidadSinFactura, PrecioSinCargos = l.PrecioSinCargos, Cargos = l.Cargos }).ToList(),
        p.FacturaIds,
        (p.Estado is EstadoPedidoVenta.Confirmado or EstadoPedidoVenta.Servido) && p.PendienteDeFacturar().Count > 0) { FechaEntrega = p.FechaEntrega, Referencia = p.Referencia };
}

// ----------------------------------------------------------------------------- Puertos
public interface IRepositorioPedidosVenta
{
    Task<PedidoVenta?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Pedidos (con seguimiento) que facturó la factura indicada.</summary>
    Task<IReadOnlyList<PedidoVenta>> ListarPorFacturaAsync(Guid facturaId, CancellationToken ct = default);

    void Agregar(PedidoVenta pedido);
    Task<IReadOnlyList<PedidoVentaDto>> ListarAsync(Guid empresaId, CancellationToken ct = default);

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
/// <summary>Línea de un pedido de venta. Lo que se deja a null sale del artículo, y el precio y el descuento, de los que le tocan al cliente ese día (ver <see cref="LineaComando"/>).</summary>
public sealed record LineaPedidoVentaComando(string? Descripcion, decimal Cantidad, decimal? PrecioUnitario = null,
    string? CodigoIva = null, decimal? PorcentajeDescuento = null, Guid? ProductoId = null);

/// <summary>
/// Alta de un pedido de venta. Lo que se deja a null lo pone la ficha del cliente: comercial,
/// transportista, Incoterm, portes y observaciones (las suyas para documentos). Para dejar a propósito
/// el pedido sin Incoterm u observaciones se envía cadena vacía.
/// </summary>
/// <param name="FechaEntrega">El día en que el cliente lo quiere.</param>
/// <param name="Referencia">El número que le da el cliente. Pasa a sus albaranes y a su factura.</param>
/// <param name="OmitirCargosDefecto">Sin los cargos y abonos que la empresa mete siempre en el precio o en el coste.</param>
public sealed record CrearPedidoVentaComando(Guid ClienteId, IReadOnlyList<LineaPedidoVentaComando> Lineas, DateOnly? Fecha = null,
    Guid? ComercialId = null, string? ComercialNombre = null,
    Guid? AlmacenId = null, string? AlmacenNombre = null, string? DireccionEnvio = null,
    string? Incoterm = null, Guid? TransportistaId = null, string? TransportistaNombre = null, PortesFactura? Portes = null,
    Guid? CentroCosteId = null, string? Observaciones = null, IReadOnlyList<CargoComando>? Cargos = null, DateOnly? FechaEntrega = null, string? Referencia = null,
    bool OmitirCargosDefecto = false);

public sealed record CrearPedidoDesdePresupuestoComando(Guid PresupuestoId, DateOnly? Fecha = null, DateOnly? FechaEntrega = null, string? Referencia = null);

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

    public CrearPedidoVenta(IRepositorioPedidosVenta pedidos, IRepositorioPresupuestos presupuestos, IRepositorioAlbaranesVenta albaranes, IConsultaClientes clientes,
        ControlBloqueosTercero bloqueos, IResolverSerie resolverSerie, IUnidadDeTrabajoFacturacion unidad, IReloj reloj,
        IRepositorioComerciales comerciales, IRepositorioTransportistas transportistas, PropuestaTransportista propuestaTransportista,
        AlxorCore.Catalogo.Aplicacion.IIvaPorClase ivaPorClase, AlxorCore.Catalogo.Aplicacion.IResolverIvaEmpresa resolverIva, LineasDeVenta lineasDeVenta, CargosDeVenta cargos,
        AlxorCore.Nucleo.Aplicacion.IConsultaAlmacenes almacenes, AlxorCore.Catalogo.Aplicacion.IConsultaProductos? productos = null, AlxorCore.Nucleo.Aplicacion.ImputacionCentros? centros = null)
    {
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

        return await CrearInternoAsync(empresaId, comando.ClienteId, cliente.Nombre, comando.Fecha, null, lineas, ct, p =>
        {
            p.EstablecerInstantaneas(conCargos.Valor.Lineas.ConvertAll(l => l.Instantanea ?? new InstantaneaDeLinea()));
            p.EstablecerComercial(cabecera.ComercialId, cabecera.ComercialNombre);
            p.EstablecerEnvio(comando.AlmacenId, almacen?.Valor ?? comando.AlmacenNombre, comando.DireccionEnvio);
            p.EstablecerExpedicion(comando.Incoterm ?? cliente.Incoterm, cabecera.TransportistaId, cabecera.TransportistaNombre, comando.Portes ?? CondicionesVentaCliente.Portes(cliente));
            p.EstablecerCentroCoste(comando.CentroCosteId);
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
        if (presupuesto.Estado != EstadoPresupuesto.Borrador)
        {
            return Resultado.Fallo<PedidoVentaDto>(Error.Conflicto("presupuesto.no_borrador",
                presupuesto.ConEntregas ? "El presupuesto ya se está entregando con albaranes: lo que falta se recupera en otro albarán."
                : presupuesto.Estado == EstadoPresupuesto.Aceptado ? "El presupuesto ya se convirtió en un pedido o en una factura."
                : "Solo se puede convertir un presupuesto en borrador."));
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

        // El presupuesto no lleva cabecera comercial: el pedido toma la de la ficha del cliente.
        var cabecera = cliente is null
            ? default
            : await ResolverCabeceraAsync(cliente, null, null, null, null, ct).ConfigureAwait(false);
        return await CrearInternoAsync(empresaId, presupuesto.ClienteId, presupuesto.ClienteNombre, comando.Fecha, presupuesto.Id, lineas, ct,
            p =>
            {
                p.EstablecerInstantaneas(presupuesto.Lineas.Select(l => l.Instantanea()).ToList());
                if (cliente is not null)
                {
                    p.EstablecerComercial(cabecera.ComercialId, cabecera.ComercialNombre);
                    p.EstablecerExpedicion(cliente.Incoterm, cabecera.TransportistaId, cabecera.TransportistaNombre, CondicionesVentaCliente.Portes(cliente));
                    p.EstablecerObservaciones(cliente.ObservacionesDocumentos);
                }

                return Acordado(p, comando.FechaEntrega, comando.Referencia) is { EsFallo: true } noVale ? noVale
                    : p.EstablecerCargos(cargos.Valor.Select(c => c.Datos).ToList()) is { EsFallo: true } sinCargos ? sinCargos
                    : presupuesto.MarcarConvertidoEnPedido(p.Id);
            }).ConfigureAwait(false);
    }

    /// <summary>Lo que ha dicho el cliente: para cuándo lo quiere y qué número le da él.</summary>
    private static Resultado Acordado(PedidoVenta pedido, DateOnly? entrega, string? referencia) =>
        pedido.EstablecerFechaEntrega(entrega) is { EsFallo: true } fecha ? fecha : pedido.EstablecerReferencia(referencia);

    private async Task<Resultado<PedidoVentaDto>> CrearInternoAsync(Guid empresaId, Guid clienteId, string clienteNombre, DateOnly? fechaOpt, Guid? presupuestoId,
        List<(Guid?, string, decimal, decimal, decimal, string)> lineas, CancellationToken ct, Func<PedidoVenta, Resultado>? aplicarCabecera = null)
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

        _pedidos.Agregar(pedido.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(PedidoVentaDto.Desde(pedido.Valor));
    }
}

public sealed class DecidirPedidoVenta
{
    /// <summary>Tipo de origen con el que el módulo de inventario agrupa las reservas de un pedido de venta.</summary>
    public const string OrigenReserva = "PedidoVenta";

    private readonly IRepositorioPedidosVenta _repo;
    private readonly IRepositorioPresupuestos _presupuestos;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IReservasStock _reservas;
    private readonly IConsultaClientes _clientes;
    private readonly CalculoPendienteFacturar _pendiente;
    private readonly ControlRiesgoVenta _controlRiesgo;

    public DecidirPedidoVenta(IRepositorioPedidosVenta repo, IRepositorioPresupuestos presupuestos, IUnidadDeTrabajoFacturacion unidad, IReservasStock reservas,
        IConsultaClientes clientes, CalculoPendienteFacturar pendiente, ControlRiesgoVenta controlRiesgo)
    {
        _repo = repo;
        _presupuestos = presupuestos;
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
    public async Task<Resultado<PedidoVentaDto>> ConfirmarAsync(Guid id, CancellationToken ct = default)
    {
        var pedido = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (pedido is null)
        {
            return Resultado.Fallo<PedidoVentaDto>(Error.NoEncontrado("pedidoventa.no_encontrado", "No se encontró el pedido."));
        }

        var confirmado = pedido.Confirmar();
        if (confirmado.EsFallo)
        {
            return Resultado.Fallo<PedidoVentaDto>(confirmado.Error);
        }

        string? aviso = null;
        if (await _clientes.ObtenerAsync(pedido.ClienteId, ct).ConfigureAwait(false) is { LimiteRiesgo: > 0m } cliente)
        {
            var importe = await _pendiente.ImporteAsync(pedido.EmpresaId, pedido, ct).ConfigureAwait(false);
            var decision = await _controlRiesgo.ComprobarAsync(pedido.EmpresaId, pedido.ClienteId, cliente.LimiteRiesgo, importe, pedido.Id, DocumentoRiesgo.Pedido, ct: ct)
                .ConfigureAwait(false);
            if (decision.EsFallo)
            {
                return Resultado.Fallo<PedidoVentaDto>(decision.Error);
            }

            aviso = decision.Valor.Aviso;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        var lineas = pedido.Lineas
            .SelectMany(l => l.Mercancia(l.PendienteServir))
            .Select(m => new LineaAReservar(m.ProductoId, m.Cantidad))
            .ToList();
        if (lineas.Count > 0)
        {
            await _reservas.ReservarParaOrigenAsync(pedido.EmpresaId, OrigenReserva, pedido.Id, pedido.NumeroCompleto, lineas, pedido.ClienteId, pedido.AlmacenId, ct).ConfigureAwait(false);
        }

        return Resultado.Ok(PedidoVentaDto.Desde(pedido) with { AvisoRiesgo = aviso });
    }

    /// <summary>
    /// Cancela el pedido y libera cualquier reserva de stock asociada. Si venía de un presupuesto y no
    /// llegó a facturarse nada, el presupuesto vuelve a borrador (se puede rechazar o volver a convertir).
    /// </summary>
    public async Task<Resultado<PedidoVentaDto>> CancelarAsync(Guid id, CancellationToken ct = default)
    {
        var presupuestos = await _presupuestos.ListarPorPedidoAsync(id, ct).ConfigureAwait(false);
        return await CambiarAsync(id, p =>
        {
            var r = p.Cancelar();
            if (r.EsCorrecto && p.Facturaciones.Count == 0)
            {
                foreach (var presupuesto in presupuestos)
                {
                    presupuesto.Reabrir(p.Id);
                }
            }

            return r;
        }, (p, c) => _reservas.LiberarPorOrigenAsync(p.EmpresaId, OrigenReserva, p.Id, c), ct).ConfigureAwait(false);
    }

    /// <summary>Cambia el día en que hay que entregarlo. Null = el que se pueda.</summary>
    public Task<Resultado<PedidoVentaDto>> CambiarFechaEntregaAsync(Guid id, DateOnly? fecha, CancellationToken ct = default) =>
        CambiarAsync(id, p => p.EstablecerFechaEntrega(fecha), (_, _) => Task.CompletedTask, ct);

    /// <summary>Cambia el número que le da el cliente. Null = sin él.</summary>
    public Task<Resultado<PedidoVentaDto>> CambiarReferenciaAsync(Guid id, string? referencia, CancellationToken ct = default) =>
        CambiarAsync(id, p => p.EstablecerReferencia(referencia), (_, _) => Task.CompletedTask, ct);

    private async Task<Resultado<PedidoVentaDto>> CambiarAsync(Guid id, Func<PedidoVenta, Resultado> accion,
        Func<PedidoVenta, CancellationToken, Task> despuesDeGuardar, CancellationToken ct)
    {
        var pedido = await _repo.ObtenerPorIdAsync(id, ct).ConfigureAwait(false);
        if (pedido is null)
        {
            return Resultado.Fallo<PedidoVentaDto>(Error.NoEncontrado("pedidoventa.no_encontrado", "No se encontró el pedido."));
        }

        var r = accion(pedido);
        if (r.EsFallo)
        {
            return Resultado.Fallo<PedidoVentaDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await despuesDeGuardar(pedido, ct).ConfigureAwait(false);
        return Resultado.Ok(PedidoVentaDto.Desde(pedido));
    }
}

public sealed class ListarPedidosVenta
{
    private readonly IRepositorioPedidosVenta _repo;
    public ListarPedidosVenta(IRepositorioPedidosVenta repo) => _repo = repo;
    public Task<IReadOnlyList<PedidoVentaDto>> EjecutarAsync(Guid empresaId, CancellationToken ct = default) => _repo.ListarAsync(empresaId, ct);
}

public sealed class ObtenerPedidoVenta
{
    private readonly IRepositorioPedidosVenta _repo;
    private readonly PlasticoEnVentas _plastico;

    public ObtenerPedidoVenta(IRepositorioPedidosVenta repo, PlasticoEnVentas plastico)
    {
        _repo = repo;
        _plastico = plastico;
    }

    public async Task<PedidoVentaDto?> EjecutarAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _repo.ObtenerDtoAsync(id, ct).ConfigureAwait(false) is not { } p ? null : p with
        {
            MencionPlastico = await _plastico.EnOfertaAsync(empresaId, p.ClienteId, p.Fecha, p.Lineas.Select(l => (l.ProductoId, l.Cantidad, l.Kit)), ct).ConfigureAwait(false),
        };
}
