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
    decimal PorcentajeDescuento, string CodigoIva, decimal Base, decimal CantidadServida, decimal CantidadFacturada, decimal PendienteServir, KitDeLinea? Kit = null, string? ReferenciaCliente = null);

public sealed record LineaCargoVentaDto(Guid Id, string Concepto, decimal Valor, string CodigoIva, bool Porcentaje, bool EsAbono);

public sealed record PedidoVentaDto(Guid Id, string Estado, int Ejercicio, int Numero, string NumeroCompleto, Guid ClienteId, string ClienteNombre,
    DateOnly Fecha, Guid? PresupuestoOrigenId, Guid? FacturaId, decimal Total, bool ServidoCompleto,
    Guid? ComercialId, string? ComercialNombre, Guid? AlmacenId, string? AlmacenNombre, string? DireccionEnvio,
    string? Incoterm, Guid? TransportistaId, string? TransportistaNombre, PortesFactura Portes,
    Guid? CentroCosteId, string? Observaciones, decimal TotalCargos, IReadOnlyList<LineaCargoVentaDto> Cargos, IReadOnlyList<LineaPedidoVentaDto> Lineas,
    IReadOnlyList<Guid> FacturaIds, bool HayQueFacturar, string? AvisoRiesgo = null)
{
    /// <summary>El impuesto de los envases de plástico que se añadirá en la factura. Solo al consultar uno.</summary>
    public string? MencionPlastico { get; init; }

    public static PedidoVentaDto Desde(PedidoVenta p) => new(p.Id, p.Estado.ToString(), p.Ejercicio, p.Numero, p.NumeroCompleto, p.ClienteId, p.ClienteNombre,
        p.Fecha, p.PresupuestoOrigenId, p.FacturaId, p.Total, p.ServidoCompleto,
        p.ComercialId, p.ComercialNombre, p.AlmacenId, p.AlmacenNombre, p.DireccionEnvio,
        p.Incoterm, p.TransportistaId, p.TransportistaNombre, p.Portes,
        p.CentroCosteId, p.Observaciones, p.TotalCargos,
        p.Cargos.Select(c => new LineaCargoVentaDto(c.Id, c.Concepto, c.Valor, c.CodigoIva, c.Porcentaje, c.EsAbono)).ToList(),
        p.Lineas.Select(l => new LineaPedidoVentaDto(l.Id, l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento,
            l.CodigoIva, l.Base, l.CantidadServida, l.CantidadFacturada, l.PendienteServir, l.Kit, l.ReferenciaCliente)).ToList(),
        p.FacturaIds,
        (p.Estado is EstadoPedidoVenta.Confirmado or EstadoPedidoVenta.Servido) && p.PendienteDeFacturar().Count > 0);
}

public sealed record LineaAlbaranVentaDto(Guid LineaPedidoId, Guid? ProductoId, string Descripcion, decimal Cantidad, KitDeLinea? Kit = null, string? ReferenciaCliente = null,
    IReadOnlyList<PlasticoDeLinea>? Plastico = null);

public sealed record AlbaranVentaDto(Guid Id, Guid PedidoId, Guid ClienteId, string ClienteNombre, int Numero, string NumeroCompleto, DateOnly Fecha, string? Referencia,
    Guid? ComercialId, string? ComercialNombre, Guid? AlmacenId, string? AlmacenNombre, string? DireccionEnvio,
    string? Incoterm, Guid? TransportistaId, string? TransportistaNombre, PortesFactura Portes,
    string? Matricula, string? Conductor, DateOnly? FechaSalida, DateOnly? FechaLlegada,
    Guid? CentroCosteId, string? Observaciones, DateTimeOffset CreadoEn, IReadOnlyList<LineaAlbaranVentaDto> Lineas,
    string? MencionPlastico = null)
{
    public static AlbaranVentaDto Desde(AlbaranVenta a) => new(a.Id, a.PedidoId, a.ClienteId, a.ClienteNombre, a.Numero, a.NumeroCompleto, a.Fecha, a.Referencia,
        a.ComercialId, a.ComercialNombre, a.AlmacenId, a.AlmacenNombre, a.DireccionEnvio,
        a.Incoterm, a.TransportistaId, a.TransportistaNombre, a.Portes,
        a.Matricula, a.Conductor, a.FechaSalida, a.FechaLlegada,
        a.CentroCosteId, a.Observaciones, a.CreadoEn,
        a.Lineas.Select(l => new LineaAlbaranVentaDto(l.LineaPedidoId, l.ProductoId, l.Descripcion, l.Cantidad, l.Kit, l.ReferenciaCliente,
            l.Plastico.Count == 0 ? null : l.Plastico)).ToList(), a.MencionPlastico);
}

// ----------------------------------------------------------------------------- Puertos
public interface IRepositorioPedidosVenta
{
    Task<PedidoVenta?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Pedidos (con seguimiento) que facturó la factura indicada.</summary>
    Task<IReadOnlyList<PedidoVenta>> ListarPorFacturaAsync(Guid facturaId, CancellationToken ct = default);

    void Agregar(PedidoVenta pedido);
    Task<IReadOnlyList<PedidoVentaDto>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>Pedidos confirmados o en curso de la empresa (de un cliente, si se indica), para calcular su riesgo.</summary>
    Task<IReadOnlyList<PedidoVenta>> ListarAbiertosAsync(Guid empresaId, Guid? clienteId, CancellationToken ct = default);
    Task<PedidoVentaDto?> ObtenerDtoAsync(Guid id, CancellationToken ct = default);
    Task<int> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default);
}

public interface IRepositorioAlbaranesVenta
{
    void Agregar(AlbaranVenta albaran);
    Task<IReadOnlyList<AlbaranVentaDto>> ListarPorPedidoAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default);
    Task<int> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default);
}

/// <summary>Lectura de un pedido de venta por id (para generar su documento).</summary>
public interface IConsultaPedidosVenta
{
    Task<PedidoVentaDto?> ObtenerAsync(Guid id, CancellationToken ct = default);
}

/// <summary>Lectura de un albarán de venta por id (para generar su documento).</summary>
public interface IConsultaAlbaranesVenta
{
    Task<AlbaranVentaDto?> ObtenerAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default);
}

// ----------------------------------------------------------------------------- Comandos
/// <summary>Línea de un pedido de venta. Lo que se deja a null sale del artículo, y el precio y el descuento, de los que le tocan al cliente ese día (ver <see cref="LineaComando"/>).</summary>
public sealed record LineaPedidoVentaComando(string? Descripcion, decimal Cantidad, decimal? PrecioUnitario = null,
    string? CodigoIva = null, decimal? PorcentajeDescuento = null, Guid? ProductoId = null);

public sealed record CargoPedidoComando(string Concepto, decimal Valor, string? CodigoIva = "IVA21", bool Porcentaje = false, bool EsAbono = false);

/// <summary>
/// Alta de un pedido de venta. Lo que se deja a null lo pone la ficha del cliente: comercial,
/// transportista, Incoterm, portes y observaciones (las suyas para documentos). Para dejar a propósito
/// el pedido sin Incoterm u observaciones se envía cadena vacía.
/// </summary>
public sealed record CrearPedidoVentaComando(Guid ClienteId, IReadOnlyList<LineaPedidoVentaComando> Lineas, DateOnly? Fecha = null,
    Guid? ComercialId = null, string? ComercialNombre = null,
    Guid? AlmacenId = null, string? AlmacenNombre = null, string? DireccionEnvio = null,
    string? Incoterm = null, Guid? TransportistaId = null, string? TransportistaNombre = null, PortesFactura? Portes = null,
    Guid? CentroCosteId = null, string? Observaciones = null, IReadOnlyList<CargoPedidoComando>? Cargos = null);

public sealed record CrearPedidoDesdePresupuestoComando(Guid PresupuestoId, DateOnly? Fecha = null);

public sealed record EntregaLineaComando(Guid LineaPedidoId, decimal Cantidad);

public sealed record EntregarPedidoComando(IReadOnlyList<EntregaLineaComando> Lineas, DateOnly? Fecha = null, string? Referencia = null,
    Guid? ComercialId = null, string? ComercialNombre = null,
    Guid? AlmacenId = null, string? AlmacenNombre = null, string? DireccionEnvio = null,
    string? Incoterm = null, Guid? TransportistaId = null, string? TransportistaNombre = null, PortesFactura Portes = PortesFactura.NoAplica,
    string? Matricula = null, string? Conductor = null, DateOnly? FechaSalida = null, DateOnly? FechaLlegada = null,
    Guid? CentroCosteId = null, string? Observaciones = null);

public sealed record FacturarPedidoVentaComando(DateOnly? FechaEmision = null, int? DiasVencimiento = null, Guid? FormaPagoId = null);

// ----------------------------------------------------------------------------- Pedidos
public sealed class CrearPedidoVenta
{
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IRepositorioPresupuestos _presupuestos;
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
    private readonly AlxorCore.Catalogo.Aplicacion.IConsultaProductos? _productos;
    private readonly AlxorCore.Nucleo.Aplicacion.IConsultaAlmacenes _almacenes;

    private readonly AlxorCore.Nucleo.Aplicacion.ImputacionCentros? _centros;

    public CrearPedidoVenta(IRepositorioPedidosVenta pedidos, IRepositorioPresupuestos presupuestos, IConsultaClientes clientes,
        ControlBloqueosTercero bloqueos, IResolverSerie resolverSerie, IUnidadDeTrabajoFacturacion unidad, IReloj reloj,
        IRepositorioComerciales comerciales, IRepositorioTransportistas transportistas, PropuestaTransportista propuestaTransportista,
        AlxorCore.Catalogo.Aplicacion.IIvaPorClase ivaPorClase, AlxorCore.Catalogo.Aplicacion.IResolverIvaEmpresa resolverIva, LineasDeVenta lineasDeVenta,
        AlxorCore.Nucleo.Aplicacion.IConsultaAlmacenes almacenes, AlxorCore.Catalogo.Aplicacion.IConsultaProductos? productos = null, AlxorCore.Nucleo.Aplicacion.ImputacionCentros? centros = null)
    {
        _almacenes = almacenes;
        _centros = centros;
        _productos = productos;
        _propuestaTransportista = propuestaTransportista;
        _ivaPorClase = ivaPorClase;
        _resolverIva = resolverIva;
        _lineasDeVenta = lineasDeVenta;
        _pedidos = pedidos;
        _presupuestos = presupuestos;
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

        // Los cargos y abonos siguen el mismo régimen que las líneas (se reutiliza la misma conversión).
        var cargosRegimen = await AplicarRegimenAsync(empresaId, cliente, (comando.Cargos ?? Array.Empty<CargoPedidoComando>())
            .Select(c => ((Guid?)null, c.Concepto, c.Valor, 0m, 0m, string.IsNullOrWhiteSpace(c.CodigoIva) ? "IVA21" : c.CodigoIva.Trim())).ToList(), ct).ConfigureAwait(false);
        if (cargosRegimen.EsFallo)
        {
            return Resultado.Fallo<PedidoVentaDto>(cargosRegimen.Error);
        }

        var lineas = resueltas.Valor.ConvertAll(l => (l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento, l.CodigoIva));
        var cargos = (comando.Cargos ?? Array.Empty<CargoPedidoComando>())
            .Select((c, i) => (c.Concepto, c.Valor, (string?)cargosRegimen.Valor[i].Item6, c.Porcentaje, c.EsAbono)).ToList();
        var cabecera = await ResolverCabeceraAsync(cliente, comando.ComercialId, comando.ComercialNombre, comando.TransportistaId, comando.TransportistaNombre, ct).ConfigureAwait(false);
        if (cabecera.Fallo is { } falloCabecera)
        {
            return Resultado.Fallo<PedidoVentaDto>(falloCabecera);
        }

        return await CrearInternoAsync(empresaId, comando.ClienteId, cliente.Nombre, comando.Fecha, null, lineas, ct, p =>
        {
            p.EstablecerInstantaneas(resueltas.Valor.ConvertAll(l => l.Instantanea ?? new InstantaneaDeLinea()));
            p.EstablecerComercial(cabecera.ComercialId, cabecera.ComercialNombre);
            p.EstablecerEnvio(comando.AlmacenId, almacen?.Valor ?? comando.AlmacenNombre, comando.DireccionEnvio);
            p.EstablecerExpedicion(comando.Incoterm ?? cliente.Incoterm, cabecera.TransportistaId, cabecera.TransportistaNombre, comando.Portes ?? CondicionesVentaCliente.Portes(cliente));
            p.EstablecerCentroCoste(comando.CentroCosteId);
            p.EstablecerObservaciones(comando.Observaciones ?? cliente.ObservacionesDocumentos);
            return p.EstablecerCargos(cargos);
        }).ConfigureAwait(false);
    }

    public async Task<Resultado<PedidoVentaDto>> DesdePresupuestoAsync(Guid empresaId, CrearPedidoDesdePresupuestoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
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
                presupuesto.Estado == EstadoPresupuesto.Aceptado
                    ? "El presupuesto ya se convirtió en un pedido o en una factura."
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

                return presupuesto.MarcarConvertidoEnPedido(p.Id);
            }).ConfigureAwait(false);
    }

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
            var decision = await _controlRiesgo.ComprobarAsync(pedido.EmpresaId, pedido.ClienteId, cliente.LimiteRiesgo, importe, pedido.Id, DocumentoRiesgo.Pedido, ct)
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

// ----------------------------------------------------------------------------- Entrega (albarán de venta)
public sealed class EntregarPedido
{
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IResolverSerie _resolverSerie;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IReservasStock _reservas;
    private readonly EncolarSalida _encolarSalida;
    private readonly DespacharSalida _despacharSalida;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IReloj _reloj;
    private readonly IRepositorioTransportistas? _transportistas;
    private readonly IConsultaClientes _clientes;
    private readonly PlasticoEnVentas _plastico;
    private readonly AlxorCore.Nucleo.Aplicacion.IConsultaAlmacenes _almacenes;

    private readonly AlxorCore.Nucleo.Aplicacion.ImputacionCentros? _centros;

    public EntregarPedido(IRepositorioPedidosVenta pedidos, IRepositorioAlbaranesVenta albaranes, IResolverSerie resolverSerie,
        IUnidadDeTrabajoFacturacion unidad, IReservasStock reservas, EncolarSalida encolarSalida, DespacharSalida despacharSalida,
        ControlBloqueosTercero bloqueos, IReloj reloj, IConsultaClientes clientes, PlasticoEnVentas plastico, AlxorCore.Nucleo.Aplicacion.IConsultaAlmacenes almacenes,
        IRepositorioTransportistas? transportistas = null, AlxorCore.Nucleo.Aplicacion.ImputacionCentros? centros = null)
    {
        _almacenes = almacenes;
        _centros = centros;
        _transportistas = transportistas;
        _clientes = clientes;
        _plastico = plastico;
        _bloqueos = bloqueos;
        _pedidos = pedidos;
        _albaranes = albaranes;
        _resolverSerie = resolverSerie;
        _unidad = unidad;
        _reservas = reservas;
        _encolarSalida = encolarSalida;
        _despacharSalida = despacharSalida;
        _reloj = reloj;
    }

    public async Task<Resultado<AlbaranVentaDto>> EjecutarAsync(Guid empresaId, Guid pedidoId, EntregarPedidoComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var pedido = await _pedidos.ObtenerPorIdAsync(pedidoId, ct).ConfigureAwait(false);
        if (pedido is null)
        {
            return Resultado.Fallo<AlbaranVentaDto>(Error.NoEncontrado("pedidoventa.no_encontrado", "No se encontró el pedido."));
        }

        var entregas = (comando.Lineas ?? Array.Empty<EntregaLineaComando>()).Select(l => (l.LineaPedidoId, l.Cantidad)).ToList();
        if (entregas.Count == 0)
        {
            return Resultado.Fallo<AlbaranVentaDto>(Error.Validacion("albaranventa.sin_lineas", "Indica qué se ha entregado."));
        }

        // Cliente bloqueado para albaranes (o para ventas): no se le sirve hasta que se levante.
        if (await _bloqueos.ClienteAsync(pedido.ClienteId, ProcesoBloqueado.AlbaranesVenta, comando.Fecha, ct).ConfigureAwait(false) is { } bloqueo)
        {
            return Resultado.Fallo<AlbaranVentaDto>(bloqueo);
        }

        // Otro transportista que el del pedido no puede estar de baja (el del pedido sigue sirviéndolo).
        if (comando.TransportistaId is { } trEntrega && trEntrega != pedido.TransportistaId && _transportistas is not null
            && await _transportistas.ObtenerPorIdAsync(trEntrega, ct).ConfigureAwait(false) is { Activo: false } deBaja)
        {
            return Resultado.Fallo<AlbaranVentaDto>(Error.Validacion("albaranventa.transportista_de_baja",
                $"El transportista «{deBaja.Nombre}» está de baja: elige otro o deja el del pedido."));
        }

        if (_centros is not null && await _centros.ComprobarAsync(empresaId, comando.CentroCosteId, pedido.CentroCosteId, ct).ConfigureAwait(false) is { } centroNoValido)
        {
            return Resultado.Fallo<AlbaranVentaDto>(centroNoValido);
        }

        // El almacén se comprueba antes de guardar nada: el stock se descuenta después, y de un almacén bloqueado no saldría.
        var almacenId = comando.AlmacenId ?? pedido.AlmacenId;
        var almacen = almacenId is { } deSalida ? await _almacenes.ParaServirAsync(deSalida, ct).ConfigureAwait(false) : null;
        if (almacen is { EsFallo: true })
        {
            return Resultado.Fallo<AlbaranVentaDto>(almacen.Error);
        }

        var registro = pedido.RegistrarEntrega(entregas);
        if (registro.EsFallo)
        {
            return Resultado.Fallo<AlbaranVentaDto>(registro.Error);
        }

        var fecha = comando.Fecha ?? _reloj.Hoy;
        var numero = await _albaranes.SiguienteNumeroAsync(empresaId, fecha.Year, ct).ConfigureAwait(false);
        var serie = await _resolverSerie.ResolverPrefijoAsync(empresaId, TipoDocumento.AlbaranVenta, pedido.ClienteId, ct).ConfigureAwait(false);

        var lineasAlbaran = entregas.Select(e =>
        {
            var lp = pedido.Lineas.Single(l => l.Id == e.LineaPedidoId);
            return (e.LineaPedidoId, lp.ProductoId, lp.Descripcion, e.Cantidad);
        }).ToList();

        var albaran = AlbaranVenta.Crear(empresaId, pedidoId, pedido.ClienteId, pedido.ClienteNombre, numero, fecha, comando.Referencia, lineasAlbaran, _reloj, serie);
        if (albaran.EsFallo)
        {
            return Resultado.Fallo<AlbaranVentaDto>(albaran.Error);
        }

        albaran.Valor.TomarInstantaneas(pedido);
        var cliente = pedido.ClienteId is { } clienteId ? await _clientes.ObtenerAsync(clienteId, ct).ConfigureAwait(false) : null;
        var plasticoIncluido = await _plastico.FijarEnAlbaranAsync(albaran.Valor, cliente, ct).ConfigureAwait(false);

        // Cabecera de gestión y logística del albarán (dimensiones informativas; no alteran importes ni stock).
        // El albarán HEREDA del pedido cada campo que la entrega no indique expresamente.
        albaran.Valor.EstablecerComercial(comando.ComercialId ?? pedido.ComercialId, comando.ComercialNombre ?? pedido.ComercialNombre);
        albaran.Valor.EstablecerEnvio(almacenId, almacen?.Valor ?? comando.AlmacenNombre ?? pedido.AlmacenNombre, comando.DireccionEnvio ?? pedido.DireccionEnvio);
        albaran.Valor.EstablecerExpedicion(comando.Incoterm ?? pedido.Incoterm, comando.TransportistaId ?? pedido.TransportistaId,
            comando.TransportistaNombre ?? pedido.TransportistaNombre, comando.Portes == PortesFactura.NoAplica ? pedido.Portes : comando.Portes);
        albaran.Valor.EstablecerTransporte(comando.Matricula, comando.Conductor, comando.FechaSalida, comando.FechaLlegada);
        albaran.Valor.EstablecerCentroCoste(comando.CentroCosteId ?? pedido.CentroCosteId);
        albaran.Valor.EstablecerObservaciones(comando.Observaciones ?? pedido.Observaciones);

        _albaranes.Agregar(albaran.Valor);

        // Contabilización del albarán (devengo anticipado). Se encola SIEMPRE en la misma transacción
        // que el albarán; Contabilidad decide si lo contabiliza según el ajuste de la empresa
        // (ContabilizarAlbaranes). La base se valora con los precios del pedido de lo entregado.
        if (DocumentoContableVenta.DeAlbaran(albaran.Valor, pedido, plasticoIncluido, cliente?.Tipo) is { } contable)
        {
            _encolarSalida.Contabilizacion(empresaId, contable);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despacharSalida.EjecutarAsync(ct: ct).ConfigureAwait(false);

        // El albarán es la salida real de stock: descuenta el físico de lo entregado y consume la reserva.
        var entregadas = albaran.Valor.Lineas
            .SelectMany(l => l.Mercancia)
            .Select(m => new LineaAReservar(m.ProductoId, m.Cantidad))
            .ToList();
        if (entregadas.Count > 0)
        {
            await _reservas.ServirDeOrigenAsync(empresaId, DecidirPedidoVenta.OrigenReserva, pedidoId, entregadas,
                albaran.Valor.AlmacenId, albaran.Valor.NumeroCompleto, albaran.Valor.Fecha,
                new DocumentoOrigen(OrigenesMovimiento.AlbaranVenta, albaran.Valor.Id), ct: ct).ConfigureAwait(false);
        }

        return Resultado.Ok(AlbaranVentaDto.Desde(albaran.Valor));
    }
}

public sealed class ListarAlbaranesVenta
{
    private readonly IRepositorioAlbaranesVenta _repo;
    public ListarAlbaranesVenta(IRepositorioAlbaranesVenta repo) => _repo = repo;
    public Task<IReadOnlyList<AlbaranVentaDto>> EjecutarAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default) => _repo.ListarPorPedidoAsync(empresaId, pedidoId, ct);
}

// ----------------------------------------------------------------------------- Facturación del pedido
/// <summary>
/// Factura un pedido de venta: genera una <b>factura real</b> con toda su maquinaria (numeración
/// correlativa, VeriFactu, salida de existencias, vencimientos y contabilización) reutilizando
/// <see cref="EmitirFactura"/>, y la enlaza al pedido. Factura <b>lo entregado con albarán y aún no
/// facturado</b>; si no se entregó nada, todo el pedido (venta directa, la mercancía sale con la factura).
/// Un pedido puede facturarse en varias veces, a medida que se entrega.
/// </summary>
public sealed class FacturarPedidoVenta
{
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly EmitirFactura _emitir;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IReservasStock _reservas;

    public FacturarPedidoVenta(IRepositorioPedidosVenta pedidos, EmitirFactura emitir, IUnidadDeTrabajoFacturacion unidad, IReservasStock reservas)
    {
        _pedidos = pedidos;
        _emitir = emitir;
        _unidad = unidad;
        _reservas = reservas;
    }

    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, Guid pedidoId, FacturarPedidoVentaComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var pedido = await _pedidos.ObtenerPorIdAsync(pedidoId, ct).ConfigureAwait(false);
        if (pedido is null)
        {
            return Resultado.Fallo<FacturaDto>(Error.NoEncontrado("pedidoventa.no_encontrado", "No se encontró el pedido."));
        }

        // Qué se factura ahora: lo entregado con albarán y no facturado o, si no se entregó nada, todo
        // (venta directa). Lo ya servido con albarán salió entonces del almacén: la factura no lo vuelve a
        // sacar (CantidadEntregada); lo de una venta directa sale con la factura. Con esa cantidad, además, si la
        // empresa contabiliza albaranes la factura regulariza la 4309 en lugar de repetir el ingreso.
        var preparada = pedido.PrepararFactura();
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(preparada.Error);
        }

        var aFacturar = preparada.Valor;
        var lineas = aFacturar.Select(x => new LineaComando(
            x.Cantidad, x.Linea.Descripcion, x.Linea.PrecioUnitario, x.Linea.CodigoIva, x.Linea.PorcentajeDescuento, x.Linea.ProductoId,
            CantidadEntregada: x.CantidadEntregada) { Instantanea = x.Linea.Instantanea() }).ToList();

        // La factura HEREDA la cabecera de gestión del pedido (comercial, almacén, envío, expedición,
        // centro de coste, observaciones) y sus cargos/abonos de documento, que se suman a los cargos/abonos
        // por defecto de la empresa. Los de importe fijo (portes, suplidos) solo van en la primera factura
        // del pedido; los porcentuales, en cada una sobre lo que factura.
        var conCargosFijos = pedido.CargosFijosPendientes && pedido.Cargos.Any(c => !c.Porcentaje);
        var cargos = pedido.Cargos
            .Where(c => c.Porcentaje || pedido.CargosFijosPendientes)
            .Select(c => new CargoComando(c.Concepto, c.Valor, c.CodigoIva, c.Porcentaje, c.EsAbono)).ToList();

        var comandoFactura = new EmitirFacturaComando(
            pedido.ClienteId, lineas, comando.FechaEmision, null, null, null, comando.DiasVencimiento, false, comando.FormaPagoId,
            CentroCosteId: pedido.CentroCosteId,
            Observaciones: pedido.Observaciones ?? string.Empty,
            ComercialId: pedido.ComercialId,
            AlmacenId: pedido.AlmacenId,
            DireccionEnvio: pedido.DireccionEnvio,
            Incoterm: pedido.Incoterm ?? string.Empty,
            TransportistaId: pedido.TransportistaId,
            Portes: pedido.Portes,
            Cargos: cargos,
            PedidoOrigenId: pedido.Id);

        var factura = await _emitir.EjecutarAsync(empresaId, comandoFactura, ct).ConfigureAwait(false);
        if (factura.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(factura.Error);
        }

        var marcado = pedido.Facturar(factura.Valor.Id, aFacturar, conCargosFijos);
        if (marcado.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(marcado.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);

        // Si ya no queda nada por servir (venta directa o todo entregado), la reserva soft deja de tener
        // sentido: si no, el stock se restaría dos veces. Lo que siga pendiente de entregar conserva su reserva.
        if (pedido.Lineas.All(l => l.PendienteServir <= 0m))
        {
            await _reservas.LiberarPorOrigenAsync(empresaId, DecidirPedidoVenta.OrigenReserva, pedidoId, ct).ConfigureAwait(false);
        }

        return Resultado.Ok(factura.Valor);
    }
}
