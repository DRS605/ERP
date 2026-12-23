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

// ----------------------------------------------------------------------------- Lo que se enseña

/// <param name="LineaPedidoId">La línea del pedido del que sale. Null si no sale de ninguno.</param>
public sealed record LineaAlbaranVentaDto(Guid? LineaPedidoId, Guid? ProductoId, string Descripcion, decimal Cantidad, KitDeLinea? Kit = null, string? ReferenciaCliente = null,
    IReadOnlyList<PlasticoDeLinea>? Plastico = null)
{
    public Guid Id { get; init; }

    public Guid? PedidoId { get; init; }

    /// <summary>Null = por fijar.</summary>
    public decimal? PrecioUnitario { get; init; }

    public decimal PorcentajeDescuento { get; init; }

    public string CodigoIva { get; init; } = "";

    public decimal Base { get; init; }

    public decimal? CosteUnitario { get; init; }

    public decimal CantidadFacturada { get; init; }

    public decimal PendienteFacturar { get; init; }

    /// <summary>De qué lotes salió. Solo en la ficha y en el impreso.</summary>
    public IReadOnlyList<LoteVendido> Lotes { get; init; } = [];
}

/// <summary>Un pedido o una factura relacionados con el albarán.</summary>
public sealed record DocumentoVinculado(Guid Id, string Numero, string Estado);

/// <summary>Una base imponible con sus cuotas.</summary>
public sealed record IvaDeTotal(string CodigoIva, decimal Porcentaje, decimal Base, decimal Cuota, decimal PorcentajeRecargo, decimal Recargo);

/// <summary>Lo que suma un documento de venta que aún no es una factura.</summary>
public sealed record TotalesVenta(decimal Base, decimal Iva, decimal Recargo, decimal Total, IReadOnlyList<IvaDeTotal> Desglose);

public sealed record AlbaranVentaDto(Guid Id, Guid? PedidoId, Guid ClienteId, string ClienteNombre, int Numero, string NumeroCompleto, DateOnly Fecha, string? Referencia,
    Guid? ComercialId, string? ComercialNombre, Guid? AlmacenId, string? AlmacenNombre, string? DireccionEnvio,
    string? Incoterm, Guid? TransportistaId, string? TransportistaNombre, PortesFactura Portes,
    string? Matricula, string? Conductor, DateOnly? FechaSalida, DateOnly? FechaLlegada,
    Guid? CentroCosteId, string? Observaciones, DateTimeOffset CreadoEn, IReadOnlyList<LineaAlbaranVentaDto> Lineas,
    string? MencionPlastico = null)
{
    public string Estado { get; init; } = nameof(EstadoAlbaranVenta.PendienteFacturar);

    public string? NotasInternas { get; init; }

    public int? Bultos { get; init; }

    public decimal? PesoKg { get; init; }

    public string? MotivoCierre { get; init; }

    public DateTimeOffset? CerradoEn { get; init; }

    public decimal Base { get; init; }

    public decimal BasePendiente { get; init; }

    public IReadOnlyList<DocumentoVinculado> Pedidos { get; init; } = [];

    public IReadOnlyList<DocumentoVinculado> Facturas { get; init; } = [];

    /// <summary>Las cartas de porte emitidas con él, sin las anuladas. Solo en la ficha.</summary>
    public IReadOnlyList<CartaDeAlbaran> Cartas { get; init; } = [];

    /// <summary>Con su IVA y su recargo. Solo en la ficha y en el impreso.</summary>
    public TotalesVenta? Totales { get; init; }

    public static AlbaranVentaDto Desde(AlbaranVenta a) => new(a.Id, a.PedidoId, a.ClienteId, a.ClienteNombre, a.Numero, a.NumeroCompleto, a.Fecha, a.Referencia,
        a.ComercialId, a.ComercialNombre, a.AlmacenId, a.AlmacenNombre, a.DireccionEnvio,
        a.Incoterm, a.TransportistaId, a.TransportistaNombre, a.Portes,
        a.Matricula, a.Conductor, a.FechaSalida, a.FechaLlegada,
        a.CentroCosteId, a.Observaciones, a.CreadoEn,
        a.Lineas.Select(l => new LineaAlbaranVentaDto(l.LineaPedidoId, l.ProductoId, l.Descripcion, l.Cantidad, l.Kit, l.ReferenciaCliente, l.Plastico.Count == 0 ? null : l.Plastico)
        {
            Id = l.Id,
            PedidoId = l.PedidoId,
            PrecioUnitario = l.PrecioUnitario,
            PorcentajeDescuento = l.PorcentajeDescuento,
            CodigoIva = l.CodigoIva,
            Base = l.Base,
            CosteUnitario = l.CosteUnitario,
            CantidadFacturada = l.CantidadFacturada,
            PendienteFacturar = a.AdmiteFactura ? l.PendienteFacturar : 0m,
        }).ToList(), a.MencionPlastico)
    {
        Estado = a.Estado.ToString(),
        NotasInternas = a.NotasInternas,
        Bultos = a.Bultos,
        PesoKg = a.PesoKg,
        MotivoCierre = a.MotivoCierre,
        CerradoEn = a.CerradoEn,
        Base = a.Base,
        BasePendiente = a.BasePendiente,
    };
}

/// <summary>Un albarán en la lista.</summary>
/// <param name="SinPrecio">Cuántas líneas tiene sin precio.</param>
public sealed record AlbaranVentaResumen(Guid Id, string NumeroCompleto, DateOnly Fecha, Guid ClienteId, string ClienteNombre, string? Referencia, string Estado,
    string? ComercialNombre, string? AlmacenNombre, string? TransportistaNombre, string? DireccionEnvio, int Lineas, int SinPrecio, decimal Base, decimal BasePendiente,
    IReadOnlyList<DocumentoVinculado> Pedidos, IReadOnlyList<DocumentoVinculado> Facturas);

/// <summary>Los albaranes que se buscan, los últimos primero.</summary>
/// <param name="HayMas">Hay más de los que se enseñan: conviene acotar la búsqueda.</param>
public sealed record ListaAlbaranesVenta(IReadOnlyList<AlbaranVentaResumen> Albaranes, bool HayMas);

/// <summary>Qué albaranes se buscan.</summary>
/// <param name="Pendientes">Solo los que tienen algo por facturar, con precio o sin él.</param>
/// <param name="Texto">En el número, la referencia, el cliente y los artículos.</param>
public sealed record FiltroAlbaranesVenta(DateOnly? Desde = null, DateOnly? Hasta = null, Guid? ClienteId = null, EstadoAlbaranVenta? Estado = null, bool Pendientes = false,
    Guid? PedidoId = null, Guid? AlmacenId = null, Guid? ComercialId = null, Guid? TransportistaId = null, string? Texto = null)
{
    public const int Maximo = 1000;
}

// ----------------------------------------------------------------------------- Puertos

public interface IRepositorioAlbaranesVenta
{
    /// <summary>
    /// Espera a que termine quien esté entregando, facturando o anulando albaranes de la empresa, y no deja empezar a otro hasta que se guarde. Va antes
    /// de leer nada: dos a la vez facturarían lo mismo o repetirían el número.
    /// </summary>
    Task BloquearAsync(Guid empresaId, CancellationToken ct = default);

    void Agregar(AlbaranVenta albaran);

    Task<AlbaranVenta?> ObtenerPorIdAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default);

    /// <summary>Esos albaranes, para cambiarlos, del más antiguo al más reciente.</summary>
    Task<IReadOnlyList<AlbaranVenta>> ListarPorIdsAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>Los que llevan algo de ese pedido, para cambiarlos, del más antiguo al más reciente.</summary>
    Task<IReadOnlyList<AlbaranVenta>> DePedidoAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default);

    /// <summary>Los que facturó esa factura, para cambiarlos.</summary>
    Task<IReadOnlyList<AlbaranVenta>> ListarPorFacturaAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default);

    /// <summary>Los que tienen algo por facturar, de un cliente o de todos, solo para leer.</summary>
    Task<IReadOnlyList<AlbaranVenta>> ListarPendientesAsync(Guid empresaId, Guid? clienteId, CancellationToken ct = default);

    Task<IReadOnlyList<AlbaranVentaDto>> ListarPorPedidoAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default);

    Task<int> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default);
}

/// <summary>Lectura de los albaranes de venta.</summary>
public interface IConsultaAlbaranesVenta
{
    Task<AlbaranVentaDto?> ObtenerAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default);

    Task<ListaAlbaranesVenta> ListarAsync(Guid empresaId, FiltroAlbaranesVenta filtro, CancellationToken ct = default);
}

// ----------------------------------------------------------------------------- Lo que se pide

public sealed record EntregaLineaComando(Guid LineaPedidoId, decimal Cantidad);

/// <summary>Entrega de un pedido. Lo que se deja a null lo pone el pedido.</summary>
public sealed record EntregarPedidoComando(IReadOnlyList<EntregaLineaComando> Lineas, DateOnly? Fecha = null, string? Referencia = null,
    Guid? ComercialId = null, string? ComercialNombre = null,
    Guid? AlmacenId = null, string? AlmacenNombre = null, string? DireccionEnvio = null,
    string? Incoterm = null, Guid? TransportistaId = null, string? TransportistaNombre = null, PortesFactura Portes = PortesFactura.NoAplica,
    string? Matricula = null, string? Conductor = null, DateOnly? FechaSalida = null, DateOnly? FechaLlegada = null,
    Guid? CentroCosteId = null, string? Observaciones = null, string? NotasInternas = null, int? Bultos = null, decimal? PesoKg = null);

/// <summary>El precio que se le pone a una línea.</summary>
/// <param name="PrecioUnitario">Null = por fijar.</param>
/// <param name="CodigoIva">Null = el que tiene.</param>
public sealed record PrecioLineaAlbaranComando(Guid LineaId, decimal? PrecioUnitario, decimal PorcentajeDescuento = 0m, string? CodigoIva = null);

/// <summary>Los datos de cabecera de un albarán, enteros, y los precios que cambian.</summary>
public sealed record ModificarAlbaranVentaComando(string? Referencia = null, Guid? ComercialId = null, string? DireccionEnvio = null,
    string? Incoterm = null, Guid? TransportistaId = null, PortesFactura Portes = PortesFactura.NoAplica,
    string? Matricula = null, string? Conductor = null, DateOnly? FechaSalida = null, DateOnly? FechaLlegada = null,
    Guid? CentroCosteId = null, string? Observaciones = null, string? NotasInternas = null, int? Bultos = null, decimal? PesoKg = null,
    IReadOnlyList<PrecioLineaAlbaranComando>? Precios = null);

// ----------------------------------------------------------------------------- Lo que comparten

/// <summary>Lo que cambia en los pedidos cuando cambia un albarán suyo.</summary>
internal static class PedidosDeAlbaran
{
    /// <summary>Lo pendiente de facturar del albarán, línea a línea del pedido.</summary>
    private static List<(Guid LineaId, decimal Cantidad)> Pendiente(AlbaranVenta albaran, Guid pedidoId) => albaran.Lineas
        .Where(l => l.PedidoId == pedidoId && l.LineaPedidoId is not null && l.PendienteFacturar > 0m)
        .Select(l => (l.LineaPedidoId!.Value, l.PendienteFacturar)).ToList();

    /// <summary>Lo que quedaba por facturar del albarán ya no se factura.</summary>
    public static void Cerrar(AlbaranVenta albaran, IEnumerable<PedidoVenta> pedidos)
    {
        foreach (var pedido in pedidos)
        {
            pedido.AnotarSinFactura(Pendiente(albaran, pedido.Id));
        }
    }

    /// <summary>Lo que se había dejado sin facturar al final se factura.</summary>
    public static void Reabrir(AlbaranVenta albaran, IEnumerable<PedidoVenta> pedidos)
    {
        foreach (var pedido in pedidos)
        {
            pedido.AnotarSinFactura(Pendiente(albaran, pedido.Id).ConvertAll(l => (l.LineaId, -l.Cantidad)));
        }
    }
}

/// <summary>Contabiliza de nuevo un albarán que ya se había contabilizado, cuando cambia lo que vale.</summary>
public sealed class ContabilidadAlbaranes
{
    private readonly EncolarSalida _encolar;
    private readonly IReversionContable _reversion;
    private readonly PlasticoEnVentas _plastico;
    private readonly IConsultaClientes _clientes;
    private readonly IReloj _reloj;

    public ContabilidadAlbaranes(EncolarSalida encolar, IReversionContable reversion, PlasticoEnVentas plastico, IConsultaClientes clientes, IReloj reloj)
    {
        _encolar = encolar;
        _reversion = reversion;
        _plastico = plastico;
        _clientes = clientes;
        _reloj = reloj;
    }

    /// <summary>
    /// Prepara el asiento con lo que el albarán vale ahora, que se guarda con él. Si ya tenía asiento, el nuevo lleva la fecha de hoy, como el que
    /// deshace el anterior: así no cambian los meses pasados.
    /// </summary>
    /// <returns>Lo que hay que deshacer después de guardar, con <see cref="DeshacerAsync"/>.</returns>
    public async Task<Guid> RenovarAsync(AlbaranVenta albaran, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(albaran);
        var conAsiento = await _reversion.TieneAsientoAsync(albaran.EmpresaId, OrigenesContabilizacion.AlbaranVenta, albaran.ContableId, ct).ConfigureAwait(false);
        var anterior = albaran.RenovarContable();
        var cliente = await _clientes.ObtenerAsync(albaran.ClienteId, ct).ConfigureAwait(false);
        if (DocumentoContableVenta.DeAlbaran(albaran, await _plastico.VaEnElPrecioAsync(albaran, ct).ConfigureAwait(false), cliente?.Tipo) is { } documento)
        {
            _encolar.Contabilizacion(albaran.EmpresaId, conAsiento ? documento with { FechaDocumento = _reloj.Hoy } : documento);
        }

        return anterior;
    }

    public Task DeshacerAsync(Guid empresaId, Guid anterior, CancellationToken ct = default) =>
        _reversion.RevertirAsync(empresaId, OrigenesContabilizacion.AlbaranVenta, anterior, ct);
}

/// <summary>
/// Lo que suma un albarán con el IVA de cada línea y, si el cliente está en el régimen, con su recargo de equivalencia, redondeado como en la factura.
/// Recuerda los tipos y los artículos que ya ha mirado.
/// </summary>
public sealed class TotalesDeAlbaran
{
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProductos _productos;
    private readonly IResolverIvaEmpresa _resolverIva;
    private readonly Dictionary<string, (decimal Iva, decimal Recargo)> _tipos = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Guid, bool> _conRecargo = [];

    public TotalesDeAlbaran(IConsultaClientes clientes, IConsultaProductos productos, IResolverIvaEmpresa resolverIva)
    {
        _clientes = clientes;
        _productos = productos;
        _resolverIva = resolverIva;
    }

    public async Task<TotalesVenta> CalcularAsync(Guid empresaId, AlbaranVentaDto albaran, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(albaran);
        var cliente = await _clientes.ObtenerAsync(albaran.ClienteId, ct).ConfigureAwait(false);
        var importes = new List<IvaDeTotal>();
        foreach (var l in albaran.Lineas)
        {
            var (iva, recargo) = await TipoAsync(empresaId, l.CodigoIva, ct).ConfigureAwait(false);
            var suRecargo = cliente?.RecargoEquivalencia == true && recargo > 0m && await LlevaRecargoAsync(l.ProductoId, ct).ConfigureAwait(false) ? recargo : 0m;
            importes.Add(new IvaDeTotal(l.CodigoIva, iva, l.Base, Redondeo.Dos(l.Base * iva / 100m), suRecargo, Redondeo.Dos(l.Base * suRecargo / 100m)));
        }

        var desglose = importes.GroupBy(i => (i.CodigoIva, i.PorcentajeRecargo))
            .Select(g => new IvaDeTotal(g.Key.CodigoIva, g.First().Porcentaje, g.Sum(i => i.Base), g.Sum(i => i.Cuota), g.Key.PorcentajeRecargo, g.Sum(i => i.Recargo)))
            .OrderByDescending(i => i.Porcentaje).ThenBy(i => i.CodigoIva, StringComparer.Ordinal).ToList();
        var (neto, cuota, equivalencia) = (desglose.Sum(i => i.Base), desglose.Sum(i => i.Cuota), desglose.Sum(i => i.Recargo));
        return new TotalesVenta(neto, cuota, equivalencia, neto + cuota + equivalencia, desglose);
    }

    private async Task<(decimal Iva, decimal Recargo)> TipoAsync(Guid empresaId, string codigo, CancellationToken ct)
    {
        if (!_tipos.TryGetValue(codigo, out var tipo))
        {
            tipo = await _resolverIva.ResolverAsync(empresaId, codigo, ct).ConfigureAwait(false) is { } suyo
                ? (suyo.PorcentajeRepercutido, suyo.PorcentajeRepercutido > 0m ? suyo.RecargoEquivalencia : 0m)
                : Impuesto.PorCodigoImpuesto(codigo) is { EsCorrecto: true, Valor: var estatal } ? (estatal.Porcentaje, Impuesto.RecargoEquivalencia(estatal.Porcentaje))
                : default;
            _tipos[codigo] = tipo;
        }

        return tipo;
    }

    /// <summary>El recargo solo va en los bienes, y no en los artículos que su ficha excluye. Igual que en la factura.</summary>
    private async Task<bool> LlevaRecargoAsync(Guid? productoId, CancellationToken ct)
    {
        if (productoId is not { } id)
        {
            return true;
        }

        if (!_conRecargo.TryGetValue(id, out var lleva))
        {
            _conRecargo[id] = lleva = await _productos.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } p || (p.Tipo != AlxorCore.Catalogo.Dominio.TipoProducto.Servicio && !p.SinRecargo);
        }

        return lleva;
    }
}

// ----------------------------------------------------------------------------- Consultas

public sealed class ListarAlbaranesVenta
{
    private readonly IRepositorioAlbaranesVenta _repo;
    private readonly IConsultaAlbaranesVenta _consulta;

    public ListarAlbaranesVenta(IRepositorioAlbaranesVenta repo, IConsultaAlbaranesVenta consulta)
    {
        _repo = repo;
        _consulta = consulta;
    }

    /// <summary>Los de un pedido, por su número.</summary>
    public Task<IReadOnlyList<AlbaranVentaDto>> EjecutarAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default) => _repo.ListarPorPedidoAsync(empresaId, pedidoId, ct);

    public Task<ListaAlbaranesVenta> BuscarAsync(Guid empresaId, FiltroAlbaranesVenta filtro, CancellationToken ct = default) => _consulta.ListarAsync(empresaId, filtro, ct);
}

/// <summary>Un albarán con todo: sus totales con IVA y los lotes que salieron con él.</summary>
public sealed class ObtenerAlbaranVenta
{
    private readonly IConsultaAlbaranesVenta _albaranes;
    private readonly TotalesDeAlbaran _totales;
    private readonly IStockVentas _stock;
    private readonly IConsultaCartasPorte _cartas;
    private readonly IReloj _reloj;

    public ObtenerAlbaranVenta(IConsultaAlbaranesVenta albaranes, TotalesDeAlbaran totales, IStockVentas stock, IConsultaCartasPorte cartas, IReloj reloj)
    {
        _albaranes = albaranes;
        _totales = totales;
        _stock = stock;
        _cartas = cartas;
        _reloj = reloj;
    }

    internal static Error NoExiste() => Error.NoEncontrado("albaranventa.no_encontrado", "El albarán no existe.");

    public async Task<Resultado<AlbaranVentaDto>> EjecutarAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default) =>
        await _albaranes.ObtenerAsync(empresaId, albaranId, ct).ConfigureAwait(false) is not { } albaran
            ? Resultado.Fallo<AlbaranVentaDto>(NoExiste())
            : Resultado.Ok(await ConLotesAsync(empresaId, albaran with
            {
                Totales = await _totales.CalcularAsync(empresaId, albaran, ct).ConfigureAwait(false),
                Cartas = await _cartas.DeAlbaranAsync(empresaId, albaranId, ct).ConfigureAwait(false),
            }, ct).ConfigureAwait(false));

    /// <summary>
    /// Reparte entre las líneas los lotes que salieron: el movimiento dice el artículo, no la línea, así que si hay dos del mismo se llenan por su orden.
    /// </summary>
    private async Task<AlbaranVentaDto> ConLotesAsync(Guid empresaId, AlbaranVentaDto a, CancellationToken ct)
    {
        var mercancia = a.Lineas.Select(l => MercanciaDeLinea.De(l.ProductoId, l.Kit, l.Cantidad).ToList()).ToList();
        var articulos = mercancia.SelectMany(m => m).Select(m => m.ProductoId).Distinct().ToList();
        if (articulos.Count == 0 || a.Estado == nameof(EstadoAlbaranVenta.Anulado))
        {
            return a;
        }

        var quedan = (await _stock.LotesVendidosAsync(empresaId, a.NumeroCompleto, _reloj.Zona.Dia(a.CreadoEn), articulos, ct).ConfigureAwait(false)).ToList();
        if (quedan.Count == 0)
        {
            return a;
        }

        var lineas = a.Lineas.Zip(mercancia, (linea, suya) =>
        {
            var lotes = new List<LoteVendido>();
            foreach (var (producto, cantidad) in suya)
            {
                var falta = cantidad;
                for (var i = 0; i < quedan.Count && falta > 0m; i++)
                {
                    if (quedan[i].ProductoId != producto || quedan[i].Cantidad <= 0m)
                    {
                        continue;
                    }

                    var de = Math.Min(falta, quedan[i].Cantidad);
                    lotes.Add(quedan[i] with { Cantidad = de });
                    quedan[i] = quedan[i] with { Cantidad = quedan[i].Cantidad - de };
                    falta -= de;
                }
            }

            return lotes.Count == 0 ? linea : linea with { Lotes = lotes };
        }).ToList();
        return a with { Lineas = lineas };
    }
}

// ----------------------------------------------------------------------------- Entrega de un pedido

/// <summary>
/// Entrega un pedido, entero o en parte, con un albarán. El albarán toma del pedido sus precios y cada dato que la entrega no indique, saca la mercancía
/// del almacén consumiendo lo reservado y, si la empresa contabiliza los albaranes, adelanta el ingreso.
/// </summary>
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
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProductos _productos;
    private readonly PlasticoEnVentas _plastico;
    private readonly IConsultaAlmacenes _almacenes;
    private readonly IRepositorioTransportistas _transportistas;
    private readonly ImputacionCentros _centros;

    public EntregarPedido(IRepositorioPedidosVenta pedidos, IRepositorioAlbaranesVenta albaranes, IResolverSerie resolverSerie,
        IUnidadDeTrabajoFacturacion unidad, IReservasStock reservas, EncolarSalida encolarSalida, DespacharSalida despacharSalida,
        ControlBloqueosTercero bloqueos, IReloj reloj, IConsultaClientes clientes, IConsultaProductos productos, PlasticoEnVentas plastico, IConsultaAlmacenes almacenes,
        IRepositorioTransportistas transportistas, ImputacionCentros centros)
    {
        _almacenes = almacenes;
        _centros = centros;
        _transportistas = transportistas;
        _clientes = clientes;
        _productos = productos;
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
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        var pedido = await _pedidos.ObtenerPorIdAsync(pedidoId, ct).ConfigureAwait(false);
        if (pedido is null)
        {
            return Resultado.Fallo<AlbaranVentaDto>(Error.NoEncontrado("pedidoventa.no_encontrado", "No se encontró el pedido."));
        }

        var entregas = (comando.Lineas ?? []).Select(l => (l.LineaPedidoId, l.Cantidad)).ToList();
        if (entregas.Count == 0)
        {
            return Resultado.Fallo<AlbaranVentaDto>(Error.Validacion("albaranventa.sin_lineas", "Indica qué se ha entregado."));
        }

        if (DatosDeAlbaran.FechasNoValidas(comando.FechaSalida, comando.FechaLlegada) is { } fechas)
        {
            return Resultado.Fallo<AlbaranVentaDto>(fechas);
        }

        // Cliente bloqueado para albaranes (o para ventas): no se le sirve hasta que se levante.
        if (await _bloqueos.ClienteAsync(pedido.ClienteId, ProcesoBloqueado.AlbaranesVenta, comando.Fecha, ct).ConfigureAwait(false) is { } bloqueo)
        {
            return Resultado.Fallo<AlbaranVentaDto>(bloqueo);
        }

        // Otro transportista que el del pedido no puede estar de baja (el del pedido sigue sirviéndolo).
        if (comando.TransportistaId is { } suyo && suyo != pedido.TransportistaId
            && await _transportistas.ObtenerPorIdAsync(suyo, ct).ConfigureAwait(false) is { Activo: false } deBaja)
        {
            return Resultado.Fallo<AlbaranVentaDto>(DatosDeAlbaran.TransportistaDeBaja(deBaja.Nombre));
        }

        if (await _centros.ComprobarAsync(empresaId, comando.CentroCosteId, pedido.CentroCosteId, ct).ConfigureAwait(false) is { } centroNoValido)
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
        var lineas = new List<NuevaLineaAlbaran>();
        foreach (var (lineaId, cantidad) in entregas)
        {
            var l = pedido.Lineas.Single(x => x.Id == lineaId);
            var articulo = l.ProductoId is { } id ? await _productos.ObtenerAsync(id, ct).ConfigureAwait(false) : null;
            lineas.Add(new NuevaLineaAlbaran(l.ProductoId, l.Descripcion, cantidad, l.PrecioUnitario, l.PorcentajeDescuento, l.CodigoIva, articulo?.PrecioCompra, pedido.Id, l.Id, l.Instantanea()));
        }

        var numero = await _albaranes.SiguienteNumeroAsync(empresaId, fecha.Year, ct).ConfigureAwait(false);
        var serie = await _resolverSerie.ResolverPrefijoAsync(empresaId, TipoDocumento.AlbaranVenta, pedido.ClienteId, ct).ConfigureAwait(false);
        var hecho = AlbaranVenta.Crear(empresaId, pedido.ClienteId, pedido.ClienteNombre, numero, fecha, comando.Referencia, lineas, _reloj, serie);
        if (hecho.EsFallo)
        {
            return Resultado.Fallo<AlbaranVentaDto>(hecho.Error);
        }

        var albaran = hecho.Valor;
        var cliente = await _clientes.ObtenerAsync(pedido.ClienteId, ct).ConfigureAwait(false);
        var plasticoIncluido = await _plastico.FijarEnAlbaranAsync(albaran, cliente, ct).ConfigureAwait(false);

        albaran.EstablecerComercial(comando.ComercialId ?? pedido.ComercialId, comando.ComercialNombre ?? pedido.ComercialNombre);
        albaran.EstablecerEnvio(almacenId, almacen?.Valor ?? comando.AlmacenNombre ?? pedido.AlmacenNombre, comando.DireccionEnvio ?? pedido.DireccionEnvio);
        albaran.EstablecerExpedicion(comando.Incoterm ?? pedido.Incoterm, comando.TransportistaId ?? pedido.TransportistaId,
            comando.TransportistaNombre ?? pedido.TransportistaNombre, comando.Portes == PortesFactura.NoAplica ? pedido.Portes : comando.Portes);
        albaran.EstablecerTransporte(comando.Matricula, comando.Conductor, comando.FechaSalida, comando.FechaLlegada);
        albaran.EstablecerCentroCoste(comando.CentroCosteId ?? pedido.CentroCosteId);
        albaran.EstablecerObservaciones(comando.Observaciones ?? pedido.Observaciones);
        albaran.EstablecerNotasInternas(comando.NotasInternas);
        albaran.EstablecerBultos(comando.Bultos, comando.PesoKg);
        _albaranes.Agregar(albaran);

        // Se encola siempre, en la misma transacción que el albarán: Contabilidad decide si lo contabiliza según el ajuste de la empresa.
        if (DocumentoContableVenta.DeAlbaran(albaran, plasticoIncluido, cliente?.Tipo) is { } contable)
        {
            _encolarSalida.Contabilizacion(empresaId, contable);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despacharSalida.EjecutarAsync(ct: ct).ConfigureAwait(false);

        // El albarán es la salida real de stock: descuenta el físico de lo entregado y consume la reserva.
        var entregadas = albaran.Lineas.SelectMany(l => l.Mercancia).Select(m => new LineaAReservar(m.ProductoId, m.Cantidad)).ToList();
        if (entregadas.Count > 0)
        {
            await _reservas.ServirDeOrigenAsync(empresaId, DecidirPedidoVenta.OrigenReserva, pedidoId, entregadas, albaran.AlmacenId, albaran.NumeroCompleto, albaran.Fecha,
                new DocumentoOrigen(OrigenesMovimiento.AlbaranVenta, albaran.Id), ct: ct).ConfigureAwait(false);
        }

        return Resultado.Ok(AlbaranVentaDto.Desde(albaran) with { Pedidos = [new DocumentoVinculado(pedido.Id, pedido.NumeroCompleto, pedido.Estado.ToString())] });
    }
}

/// <summary>Lo que se comprueba igual al hacer un albarán y al cambiarlo.</summary>
internal static class DatosDeAlbaran
{
    public static Error? FechasNoValidas(DateOnly? salida, DateOnly? llegada) =>
        salida is { } s && llegada is { } l && l < s ? Error.Validacion("albaranventa.fechas", "La llegada no puede ser anterior a la salida.") : null;

    public static Error TransportistaDeBaja(string nombre) =>
        Error.Validacion("albaranventa.transportista_de_baja", $"El transportista «{nombre}» está de baja: elige otro o deja el albarán sin transportista.");
}

// ----------------------------------------------------------------------------- Cambiar, cerrar y anular

/// <summary>Lo que se hace con un albarán ya entregado: corregir sus datos y sus precios, cerrarlo sin factura, abrirlo de nuevo y anularlo.</summary>
public sealed class GestionAlbaranesVenta
{
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly DespacharSalida _despachar;
    private readonly ContabilidadAlbaranes _contabilidad;
    private readonly LineasDeVenta _lineasDeVenta;
    private readonly IConsultaClientes _clientes;
    private readonly IIvaPorClase _ivaPorClase;
    private readonly IRepositorioComerciales _comerciales;
    private readonly IRepositorioTransportistas _transportistas;
    private readonly ImputacionCentros _centros;
    private readonly IConsultaCartasPorte _cartas;
    private readonly IStockVentas _stock;
    private readonly IReservasStock _reservas;
    private readonly ObtenerAlbaranVenta _obtener;
    private readonly IReloj _reloj;

    public GestionAlbaranesVenta(IRepositorioAlbaranesVenta albaranes, IRepositorioPedidosVenta pedidos, IUnidadDeTrabajoFacturacion unidad, DespacharSalida despachar,
        ContabilidadAlbaranes contabilidad, LineasDeVenta lineasDeVenta, IConsultaClientes clientes, IIvaPorClase ivaPorClase, IRepositorioComerciales comerciales,
        IRepositorioTransportistas transportistas, ImputacionCentros centros, IConsultaCartasPorte cartas, IStockVentas stock, IReservasStock reservas, ObtenerAlbaranVenta obtener, IReloj reloj)
    {
        _albaranes = albaranes;
        _pedidos = pedidos;
        _unidad = unidad;
        _despachar = despachar;
        _contabilidad = contabilidad;
        _lineasDeVenta = lineasDeVenta;
        _clientes = clientes;
        _ivaPorClase = ivaPorClase;
        _comerciales = comerciales;
        _transportistas = transportistas;
        _centros = centros;
        _cartas = cartas;
        _stock = stock;
        _reservas = reservas;
        _obtener = obtener;
        _reloj = reloj;
    }

    /// <summary>Cambia la cabecera y los precios de lo que aún no se ha facturado. Las cantidades no: ya han salido del almacén.</summary>
    public async Task<Resultado<AlbaranVentaDto>> ModificarAsync(Guid empresaId, Guid albaranId, ModificarAlbaranVentaComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        if (await _albaranes.ObtenerPorIdAsync(empresaId, albaranId, ct).ConfigureAwait(false) is not { } albaran)
        {
            return Resultado.Fallo<AlbaranVentaDto>(ObtenerAlbaranVenta.NoExiste());
        }

        if (albaran.PuedeCambiarse() is { EsFallo: true } no)
        {
            return Resultado.Fallo<AlbaranVentaDto>(no.Error);
        }

        if (DatosDeAlbaran.FechasNoValidas(d.FechaSalida, d.FechaLlegada) is { } fechas)
        {
            return Resultado.Fallo<AlbaranVentaDto>(fechas);
        }

        // Lo que ya llevaba se respeta, aunque ahora esté de baja: tal y como se entregó.
        var (comercialId, comercial) = (albaran.ComercialId, albaran.ComercialNombre);
        if (d.ComercialId != albaran.ComercialId)
        {
            var otro = d.ComercialId is { } id ? await _comerciales.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) : null;
            if (d.ComercialId is not null && otro is null)
            {
                return Resultado.Fallo<AlbaranVentaDto>(Error.Validacion("albaranventa.comercial", "No existe ese comercial."));
            }

            if (otro is { Activo: false })
            {
                return Resultado.Fallo<AlbaranVentaDto>(Error.Validacion("albaranventa.comercial_de_baja", $"El comercial «{otro.Nombre}» está de baja: elige otro o deja el albarán sin comercial."));
            }

            (comercialId, comercial) = (otro?.Id, otro?.Nombre);
        }

        var (transportistaId, transportista) = (albaran.TransportistaId, albaran.TransportistaNombre);
        if (d.TransportistaId != albaran.TransportistaId)
        {
            var otro = d.TransportistaId is { } id ? await _transportistas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) : null;
            if (d.TransportistaId is not null && otro is null)
            {
                return Resultado.Fallo<AlbaranVentaDto>(Error.Validacion("albaranventa.transportista", "No existe ese transportista."));
            }

            if (otro is { Activo: false })
            {
                return Resultado.Fallo<AlbaranVentaDto>(DatosDeAlbaran.TransportistaDeBaja(otro.Nombre));
            }

            (transportistaId, transportista) = (otro?.Id, otro?.Nombre);
        }

        if (await _centros.ComprobarAsync(empresaId, d.CentroCosteId, albaran.CentroCosteId, ct).ConfigureAwait(false) is { } centroNoValido)
        {
            return Resultado.Fallo<AlbaranVentaDto>(centroNoValido);
        }

        var precios = await PreciosAsync(empresaId, albaran, d.Precios ?? [], ct).ConfigureAwait(false);
        if (precios.EsFallo)
        {
            return Resultado.Fallo<AlbaranVentaDto>(precios.Error);
        }

        var cambian = albaran.CambiarPrecios(precios.Valor);
        if (cambian.EsFallo)
        {
            return Resultado.Fallo<AlbaranVentaDto>(cambian.Error);
        }

        albaran.EstablecerReferencia(d.Referencia);
        albaran.EstablecerComercial(comercialId, comercial);
        albaran.EstablecerEnvio(albaran.AlmacenId, albaran.AlmacenNombre, d.DireccionEnvio);
        albaran.EstablecerExpedicion(d.Incoterm, transportistaId, transportista, d.Portes);
        albaran.EstablecerTransporte(d.Matricula, d.Conductor, d.FechaSalida, d.FechaLlegada);
        albaran.EstablecerCentroCoste(d.CentroCosteId);
        albaran.EstablecerObservaciones(d.Observaciones);
        albaran.EstablecerNotasInternas(d.NotasInternas);
        albaran.EstablecerBultos(d.Bultos, d.PesoKg);
        return await GuardarAsync(albaran, cambian.Valor, ct).ConfigureAwait(false);
    }

    /// <summary>Cierra lo que queda por facturar: no se va a cobrar (muestras, garantía, una avería…).</summary>
    public async Task<Resultado<AlbaranVentaDto>> CerrarAsync(Guid empresaId, Guid albaranId, string? motivo, CancellationToken ct = default)
    {
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        if (await _albaranes.ObtenerPorIdAsync(empresaId, albaranId, ct).ConfigureAwait(false) is not { } albaran)
        {
            return Resultado.Fallo<AlbaranVentaDto>(ObtenerAlbaranVenta.NoExiste());
        }

        if (albaran.CerrarSinFactura(motivo, _reloj.AhoraUtc) is { EsFallo: true } no)
        {
            return Resultado.Fallo<AlbaranVentaDto>(no.Error);
        }

        PedidosDeAlbaran.Cerrar(albaran, await _pedidos.ListarPorIdsAsync(empresaId, albaran.PedidoIds, ct).ConfigureAwait(false));
        return await GuardarAsync(albaran, recontabilizar: true, ct).ConfigureAwait(false);
    }

    /// <summary>Vuelve a dejar pendiente de facturar lo que se había cerrado.</summary>
    public async Task<Resultado<AlbaranVentaDto>> ReabrirAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default)
    {
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        if (await _albaranes.ObtenerPorIdAsync(empresaId, albaranId, ct).ConfigureAwait(false) is not { } albaran)
        {
            return Resultado.Fallo<AlbaranVentaDto>(ObtenerAlbaranVenta.NoExiste());
        }

        if (albaran.Reabrir() is { EsFallo: true } no)
        {
            return Resultado.Fallo<AlbaranVentaDto>(no.Error);
        }

        PedidosDeAlbaran.Reabrir(albaran, await _pedidos.ListarPorIdsAsync(empresaId, albaran.PedidoIds, ct).ConfigureAwait(false));
        return await GuardarAsync(albaran, recontabilizar: true, ct).ConfigureAwait(false);
    }

    /// <summary>
    /// Anula un albarán que no se ha facturado: la mercancía vuelve al almacén y al lote de donde salió, lo entregado vuelve a estar pendiente de servir en su
    /// pedido —reservado otra vez— y se deshace su asiento. El número no se reutiliza.
    /// </summary>
    public async Task<Resultado<AlbaranVentaDto>> AnularAsync(Guid empresaId, Guid albaranId, string? motivo, CancellationToken ct = default)
    {
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        if (await _albaranes.ObtenerPorIdAsync(empresaId, albaranId, ct).ConfigureAwait(false) is not { } albaran)
        {
            return Resultado.Fallo<AlbaranVentaDto>(ObtenerAlbaranVenta.NoExiste());
        }

        if (await _cartas.DeAlbaranAsync(empresaId, albaranId, ct).ConfigureAwait(false) is [var carta, ..])
        {
            return Resultado.Fallo<AlbaranVentaDto>(Error.Conflicto("albaranventa.con_carta", $"El albarán va en la carta de porte {carta.NumeroCompleto}: anúlala antes."));
        }

        var estabaCerrado = albaran.Estado is EstadoAlbaranVenta.SinFactura;
        if (albaran.Anular(motivo, _reloj.AhoraUtc) is { EsFallo: true } no)
        {
            return Resultado.Fallo<AlbaranVentaDto>(no.Error);
        }

        var pedidos = await _pedidos.ListarPorIdsAsync(empresaId, albaran.PedidoIds, ct).ConfigureAwait(false);
        if (estabaCerrado)
        {
            PedidosDeAlbaran.Reabrir(albaran, pedidos);
        }

        var aReservar = pedidos.Select(p => (Pedido: p, Lineas: p.DeshacerEntrega(albaran.Lineas.Where(l => l.PedidoId == p.Id && l.LineaPedidoId is not null)
            .Select(l => (l.LineaPedidoId!.Value, l.Cantidad)).ToList()))).ToList();
        var guardado = await GuardarAsync(albaran, recontabilizar: true, ct).ConfigureAwait(false);

        var vuelve = albaran.Lineas.SelectMany(l => l.Mercancia).Select(m => new LineaVenta(m.ProductoId, m.Cantidad)).ToList();
        if (vuelve.Count > 0)
        {
            // Un albarán sin serie repite número cada año: lo que salió con él se busca por el número y el día en que se hizo.
            await _stock.ReponerVentaAsync(empresaId, vuelve, $"Anulación del albarán {albaran.NumeroCompleto}", albaran.AlmacenId,
                entregas: [new EntregaAnterior(albaran.NumeroCompleto, _reloj.Zona.Dia(albaran.CreadoEn))],
                documento: new DocumentoOrigen(OrigenesMovimiento.AlbaranVenta, albaran.Id), ct: ct).ConfigureAwait(false);
        }

        foreach (var (pedido, lineas) in aReservar)
        {
            var reservas = lineas.SelectMany(x => x.Linea.Mercancia(x.Cantidad)).Select(m => new LineaAReservar(m.ProductoId, m.Cantidad)).ToList();
            if (reservas.Count > 0)
            {
                await _reservas.ReservarParaOrigenAsync(empresaId, DecidirPedidoVenta.OrigenReserva, pedido.Id, pedido.NumeroCompleto, reservas, pedido.ClienteId, pedido.AlmacenId, ct).ConfigureAwait(false);
            }
        }

        return guardado;
    }

    /// <summary>
    /// Los precios que se piden, ya resueltos: el IVA con el régimen del cliente, y rechazados los que su tarifa no deja cambiar a mano. El que ya tenía la
    /// línea y el de su pedido siempre valen.
    /// </summary>
    private async Task<Resultado<List<PrecioDeLineaAlbaran>>> PreciosAsync(Guid empresaId, AlbaranVenta albaran, IReadOnlyList<PrecioLineaAlbaranComando> pedidos, CancellationToken ct)
    {
        var lineas = albaran.Lineas.ToDictionary(l => l.Id);
        var resueltos = pedidos.Select(p => new PrecioDeLineaAlbaran(p.LineaId, p.PrecioUnitario, p.PorcentajeDescuento, p.CodigoIva ?? "")).ToList();
        var cambian = Enumerable.Range(0, resueltos.Count).Where(i => resueltos[i].PrecioUnitario is not null && lineas.TryGetValue(resueltos[i].LineaId, out var l) && Cambia(l, resueltos[i])).ToList();
        if (cambian.Count == 0)
        {
            return Resultado.Ok(resueltos);
        }

        var suyas = cambian.ConvertAll(i => lineas[resueltos[i].LineaId]);
        var delPedido = (await _pedidos.ListarPorIdsAsync(empresaId, albaran.PedidoIds, ct).ConfigureAwait(false)).SelectMany(p => p.Lineas).ToDictionary(l => l.Id);
        var acordados = suyas.Where(l => l.ProductoId is not null).SelectMany(l => new[]
        {
            l.PrecioUnitario is { } precio ? new PrecioAcordado(l.ProductoId!.Value, precio, l.PorcentajeDescuento) : null,
            l.LineaPedidoId is { } id && delPedido.TryGetValue(id, out var pedida) ? new PrecioAcordado(l.ProductoId!.Value, pedida.PrecioUnitario, pedida.PorcentajeDescuento) : null,
        }).OfType<PrecioAcordado>().ToList();

        IvaResuelto? regimen = null;
        if (await _clientes.ObtenerAsync(albaran.ClienteId, ct).ConfigureAwait(false) is { } cliente)
        {
            var suyo = await RegimenIvaVenta.ResolverAsync(empresaId, cliente, _ivaPorClase, ct).ConfigureAwait(false);
            if (suyo.EsFallo)
            {
                return Resultado.Fallo<List<PrecioDeLineaAlbaran>>(suyo.Error);
            }

            regimen = suyo.Valor;
        }

        var pedidas = cambian.Select((i, n) => new LineaComando(suyas[n].Cantidad, suyas[n].Descripcion, resueltos[i].PrecioUnitario,
            string.IsNullOrWhiteSpace(resueltos[i].CodigoIva) ? suyas[n].CodigoIva : resueltos[i].CodigoIva.Trim(), resueltos[i].PorcentajeDescuento, suyas[n].ProductoId)).ToList();
        var resolucion = await _lineasDeVenta.ResolverAsync(empresaId, pedidas, _lineasDeVenta.Venta(albaran.ClienteId, albaran.Fecha, aMano: true, acordados), regimen, ct: ct).ConfigureAwait(false);
        if (resolucion.EsFallo)
        {
            return Resultado.Fallo<List<PrecioDeLineaAlbaran>>(resolucion.Error);
        }

        for (var n = 0; n < cambian.Count; n++)
        {
            resueltos[cambian[n]] = resueltos[cambian[n]] with { CodigoIva = resolucion.Valor[n].CodigoIva };
        }

        return Resultado.Ok(resueltos);

        static bool Cambia(LineaAlbaranVenta l, PrecioDeLineaAlbaran p) => l.PrecioUnitario != Redondeo.PrecioLinea(p.PrecioUnitario!.Value) || l.PorcentajeDescuento != p.PorcentajeDescuento
            || (!string.IsNullOrWhiteSpace(p.CodigoIva) && !string.Equals(p.CodigoIva.Trim(), l.CodigoIva, StringComparison.OrdinalIgnoreCase));
    }

    private async Task<Resultado<AlbaranVentaDto>> GuardarAsync(AlbaranVenta albaran, bool recontabilizar, CancellationToken ct)
    {
        var anterior = recontabilizar ? await _contabilidad.RenovarAsync(albaran, ct).ConfigureAwait(false) : (Guid?)null;
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (anterior is { } deAntes)
        {
            await _despachar.EjecutarAsync(ct: ct).ConfigureAwait(false);
            await _contabilidad.DeshacerAsync(albaran.EmpresaId, deAntes, ct).ConfigureAwait(false);
        }

        return await _obtener.EjecutarAsync(albaran.EmpresaId, albaran.Id, ct).ConfigureAwait(false);
    }
}
