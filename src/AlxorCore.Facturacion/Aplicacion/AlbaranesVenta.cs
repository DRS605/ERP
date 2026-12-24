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

    public Guid? PresupuestoId { get; init; }

    public Guid? LineaPresupuestoId { get; init; }

    /// <summary>El lote que se eligió. Null = salió el que tocaba.</summary>
    public string? Lote { get; init; }

    /// <summary>Null = por fijar.</summary>
    public decimal? PrecioUnitario { get; init; }

    /// <summary>El precio sin los cargos y abonos del albarán que van dentro de él. Null = por fijar.</summary>
    public decimal? PrecioSinCargos { get; init; }

    /// <summary>Los cargos y abonos que lleva en su precio o en su coste, suyos o del documento del que sale.</summary>
    public IReadOnlyList<CargoDeLinea> Cargos { get; init; } = [];

    public decimal PorcentajeDescuento { get; init; }

    public string CodigoIva { get; init; } = "";

    public decimal Base { get; init; }

    /// <summary>Lo que cuesta cada unidad, en euros, con los cargos que solo son coste.</summary>
    public decimal? CosteUnitario { get; init; }

    public decimal CantidadFacturada { get; init; }

    /// <summary>Lo que ha devuelto el cliente.</summary>
    public decimal CantidadDevuelta { get; init; }

    public decimal PendienteFacturar { get; init; }

    /// <summary>De qué lotes salió. Solo en la ficha y en el impreso.</summary>
    public IReadOnlyList<LoteVendido> Lotes { get; init; } = [];
}

/// <summary>Un pedido o una factura relacionados con el albarán.</summary>
/// <param name="Referencia">El número que le da el cliente a ese pedido.</param>
public sealed record DocumentoVinculado(Guid Id, string Numero, string Estado, string? Referencia = null);

/// <summary>Lo que suma un documento de venta que aún no es una factura.</summary>
/// <param name="Total">Lo que se le pide al cliente, con los suplidos.</param>
public sealed record TotalesVenta(decimal Base, decimal Iva, decimal Recargo, decimal Total, IReadOnlyList<IvaDeTotal> Desglose)
{
    /// <summary>Lo que se ha pagado por cuenta del cliente: va sin IVA y fuera de la base.</summary>
    public decimal Suplidos { get; init; }

    internal static TotalesVenta De(IReadOnlyList<IvaDeTotal> desglose, decimal suplidos)
    {
        var (neto, cuota, recargo) = (desglose.Sum(i => i.Base), desglose.Sum(i => i.Cuota), desglose.Sum(i => i.Recargo));
        return new TotalesVenta(neto, cuota, recargo, neto + cuota + recargo + suplidos, desglose) { Suplidos = suplidos };
    }
}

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

    /// <summary>Cómo se cobra. Null = como diga la ficha del cliente.</summary>
    public Guid? FormaPagoId { get; init; }

    public string? FormaPagoNombre { get; init; }

    /// <summary>El cliente al que se factura, si no es el que lo recibe.</summary>
    public Guid? FacturarAId { get; init; }

    public string? FacturarANombre { get; init; }

    /// <summary>A quien se factura: al otro cliente o, si no lo hay, al que lo recibe.</summary>
    public Guid PagadorId => FacturarAId ?? ClienteId;

    /// <summary>El idioma en el que lo recibe el cliente. Null = en español. Solo al consultar uno.</summary>
    public string? Idioma { get; init; }

    /// <summary>Cómo paga el cliente al que se factura si el albarán no lo dice. Solo al consultar uno.</summary>
    public string? FormaPagoCliente { get; init; }

    public decimal Base { get; init; }

    public decimal BasePendiente { get; init; }

    public IReadOnlyList<DocumentoVinculado> Pedidos { get; init; } = [];

    /// <summary>Los presupuestos que se entregan con él sin pasar por un pedido.</summary>
    public IReadOnlyList<DocumentoVinculado> Presupuestos { get; init; } = [];

    public IReadOnlyList<DocumentoVinculado> Facturas { get; init; } = [];

    /// <summary>Las devoluciones de lo que se entregó con él, sin las anuladas.</summary>
    public IReadOnlyList<DocumentoVinculado> Devoluciones { get; init; } = [];

    /// <summary>El cliente ha pasado su límite de riesgo. Solo al hacerlo o al cambiarlo.</summary>
    public string? AvisoRiesgo { get; init; }

    /// <summary>Las cartas de porte emitidas con él, sin las anuladas. Solo en la ficha.</summary>
    public IReadOnlyList<CartaDeEntrega> Cartas { get; init; } = [];

    /// <summary>Sus cargos y abonos: los que van aparte, los que están en el precio de sus líneas y los que solo son coste. Los de sus pedidos no están aquí.</summary>
    public IReadOnlyList<CargoVentaDto> Cargos { get; init; } = [];

    /// <summary>Con su IVA y su recargo. Solo en la ficha y en el impreso.</summary>
    public TotalesVenta? Totales { get; init; }

    /// <summary>Lo que suma, sin IVA y en euros.</summary>
    public decimal BaseEuros { get; init; }

    /// <summary>Lo que queda por facturar, sin IVA y en euros.</summary>
    public decimal BasePendienteEuros { get; init; }

    /// <summary>En la que están todos sus importes.</summary>
    public string Divisa { get; init; } = Nucleo.Comun.DivisasConocidas.Euro;

    /// <summary>Las unidades de su moneda que se dan por un euro.</summary>
    public decimal Cambio { get; init; } = 1m;

    /// <summary>Se ha acordado ese cambio con el cliente: es también el de los documentos que salgan de él.</summary>
    public bool CambioPactado { get; init; }

    public static AlbaranVentaDto Desde(AlbaranVenta a) => new(a.Id, a.PedidoId, a.ClienteId, a.ClienteNombre, a.Numero, a.NumeroCompleto, a.Fecha, a.Referencia,
        a.ComercialId, a.ComercialNombre, a.AlmacenId, a.AlmacenNombre, a.DireccionEnvio,
        a.Incoterm, a.TransportistaId, a.TransportistaNombre, a.Portes,
        a.Matricula, a.Conductor, a.FechaSalida, a.FechaLlegada,
        a.CentroCosteId, a.Observaciones, a.CreadoEn,
        a.Lineas.Select(l => new LineaAlbaranVentaDto(l.LineaPedidoId, l.ProductoId, l.Descripcion, l.Cantidad, l.Kit, l.ReferenciaCliente, l.Plastico.Count == 0 ? null : l.Plastico)
        {
            Id = l.Id,
            PedidoId = l.PedidoId,
            PresupuestoId = l.PresupuestoId,
            LineaPresupuestoId = l.LineaPresupuestoId,
            Lote = l.Lote,
            PrecioUnitario = l.PrecioUnitario,
            PrecioSinCargos = l.PrecioSinCargos,
            Cargos = l.Cargos,
            PorcentajeDescuento = l.PorcentajeDescuento,
            CodigoIva = l.CodigoIva,
            Base = l.Base,
            CosteUnitario = l.CosteConCargos(a.Moneda),
            CantidadFacturada = l.CantidadFacturada,
            CantidadDevuelta = l.CantidadDevuelta,
            PendienteFacturar = a.AdmiteFactura ? l.PendienteFacturar : 0m,
        }).ToList(), a.MencionPlastico)
    {
        Estado = a.Estado.ToString(),
        NotasInternas = a.NotasInternas,
        Bultos = a.Bultos,
        PesoKg = a.PesoKg,
        MotivoCierre = a.MotivoCierre,
        CerradoEn = a.CerradoEn,
        FormaPagoId = a.FormaPagoId,
        FormaPagoNombre = a.FormaPagoNombre,
        FacturarAId = a.FacturarAId,
        FacturarANombre = a.FacturarANombre,
        Base = a.Base,
        BasePendiente = a.BasePendiente,
        BaseEuros = a.Moneda.AEuros(a.Base),
        BasePendienteEuros = a.Moneda.AEuros(a.BasePendiente),
        Divisa = a.Divisa,
        Cambio = a.Moneda.PorEuro,
        CambioPactado = a.CambioPactado,
        Cargos = CargoVentaDto.De(a, a.CargosAparte, a.Lineas.Select(l => (l.Cantidad, l.PorcentajeDescuento, l.Cargos))),
    };
}

/// <summary>Un albarán en la lista.</summary>
/// <param name="SinPrecio">Cuántas líneas tiene sin precio.</param>
/// <param name="FacturarAId">El cliente al que se factura, si no es el que lo recibe.</param>
/// <param name="Base">Lo que suma, sin IVA y en euros.</param>
/// <param name="BasePendiente">Lo que queda por facturar, sin IVA y en euros.</param>
/// <param name="BaseDivisa">Lo que suma en su moneda, si no es el euro.</param>
/// <param name="BasePendienteDivisa">Lo que queda por facturar en su moneda, si no es el euro.</param>
public sealed record AlbaranVentaResumen(Guid Id, string NumeroCompleto, DateOnly Fecha, Guid ClienteId, string ClienteNombre, string? Referencia, string Estado,
    string? ComercialNombre, string? AlmacenNombre, string? TransportistaNombre, string? DireccionEnvio, int Lineas, int SinPrecio, decimal Base, decimal BasePendiente,
    IReadOnlyList<DocumentoVinculado> Pedidos, IReadOnlyList<DocumentoVinculado> Facturas, string? FormaPagoNombre = null, Guid? FacturarAId = null,
    string? FacturarANombre = null, string Divisa = DivisasConocidas.Euro, decimal? BaseDivisa = null, decimal? BasePendienteDivisa = null)
{
    public Guid? CentroCosteId { get; init; }
}

/// <summary>Los albaranes que se buscan, los últimos primero.</summary>
/// <param name="HayMas">Hay más de los que se enseñan: conviene acotar la búsqueda.</param>
public sealed record ListaAlbaranesVenta(IReadOnlyList<AlbaranVentaResumen> Albaranes, bool HayMas);

/// <summary>Qué albaranes se buscan.</summary>
/// <param name="ClienteId">Los que recibe ese cliente y los que se le facturan.</param>
/// <param name="Pendientes">Solo los que tienen algo por facturar, con precio o sin él.</param>
/// <param name="Texto">En el número, la referencia, el cliente y los artículos.</param>
public sealed record FiltroAlbaranesVenta(DateOnly? Desde = null, DateOnly? Hasta = null, Guid? ClienteId = null, EstadoAlbaranVenta? Estado = null, bool Pendientes = false,
    Guid? PedidoId = null, Guid? AlmacenId = null, Guid? ComercialId = null, Guid? TransportistaId = null, string? Texto = null)
{
    public const int Maximo = 1000;

    /// <summary>Cuántos se devuelven como mucho.</summary>
    public int Limite { get; init; } = Maximo;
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

    /// <summary>Los que tienen algo por facturar, solo para leer.</summary>
    /// <param name="clienteId">Solo los de un cliente.</param>
    /// <param name="papel">Los que recibe ese cliente o los que se le facturan.</param>
    Task<IReadOnlyList<AlbaranVenta>> ListarPendientesAsync(Guid empresaId, Guid? clienteId, PapelCliente papel, CancellationToken ct = default);

    Task<IReadOnlyList<AlbaranVentaDto>> ListarPorPedidoAsync(Guid empresaId, Guid pedidoId, CancellationToken ct = default);

    /// <summary>El número que le toca al siguiente de la serie. Queda reservado hasta que se guarda, y si no se guarda lo lleva otro.</summary>
    Task<int> SiguienteNumeroAsync(Guid empresaId, NumeracionSerie serie, CancellationToken ct = default);
}

/// <summary>Lectura de los albaranes de venta.</summary>
public interface IConsultaAlbaranesVenta
{
    Task<AlbaranVentaDto?> ObtenerAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default);

    Task<ListaAlbaranesVenta> ListarAsync(Guid empresaId, FiltroAlbaranesVenta filtro, CancellationToken ct = default);
}

// ----------------------------------------------------------------------------- Lo que se pide

/// <summary>El precio que se le pone a una línea.</summary>
/// <param name="PrecioUnitario">Null = por fijar.</param>
/// <param name="PrecioUnitario">Sin los cargos y abonos del albarán que entran en él.</param>
/// <param name="CodigoIva">Null = el que tiene.</param>
public sealed record PrecioLineaAlbaranComando(Guid LineaId, decimal? PrecioUnitario, decimal PorcentajeDescuento = 0m, string? CodigoIva = null);

/// <summary>Los datos de cabecera de un albarán, enteros, y lo que cambia de lo entregado.</summary>
/// <param name="Precios">Los precios que cambian, si las líneas se dejan como están.</param>
/// <param name="Lineas">Las líneas enteras: las que no estén se quitan. Null = las que tiene.</param>
/// <param name="Fecha">Null = la que tiene.</param>
/// <param name="AlmacenId">Null = del que salió.</param>
/// <param name="Cargos">Null = los cargos y abonos que tiene.</param>
/// <param name="FormaPagoId">Null = como diga la ficha del cliente.</param>
/// <param name="FacturarAId">A quién se factura. Null = a quien se iba a facturar; vacío, al cliente que lo recibe. Con algo facturado ya no cambia.</param>
/// <param name="Divisa">En qué moneda van los precios, con su código ISO 4217. Null = la que tiene. Si cambia, lo que no se escriba de nuevo se pasa a la nueva. Con algo facturado ya no cambia.</param>
/// <param name="Cambio">Las unidades que se dan por un euro, si se ha acordado con el cliente. Null = el que tiene o, si no se había acordado y cambia de día, el de ese día; cero = el del día.</param>
public sealed record ModificarAlbaranVentaComando(string? Referencia = null, Guid? ComercialId = null, string? DireccionEnvio = null,
    string? Incoterm = null, Guid? TransportistaId = null, PortesFactura Portes = PortesFactura.NoAplica,
    string? Matricula = null, string? Conductor = null, DateOnly? FechaSalida = null, DateOnly? FechaLlegada = null,
    Guid? CentroCosteId = null, string? Observaciones = null, string? NotasInternas = null, int? Bultos = null, decimal? PesoKg = null,
    IReadOnlyList<PrecioLineaAlbaranComando>? Precios = null, IReadOnlyList<LineaAlbaranComando>? Lineas = null, DateOnly? Fecha = null, Guid? AlmacenId = null,
    IReadOnlyList<CargoComando>? Cargos = null, Guid? FormaPagoId = null, Guid? FacturarAId = null, string? Divisa = null, decimal? Cambio = null)
{
    internal MonedaPedida Moneda => new(Divisa, Cambio);
}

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
        var pagador = await _clientes.ObtenerAsync(albaran.PagadorId, ct).ConfigureAwait(false);
        if (DocumentoContableVenta.DeAlbaran(albaran, await _plastico.VaEnElPrecioAsync(albaran, ct).ConfigureAwait(false), pagador?.Tipo) is { } documento)
        {
            _encolar.Contabilizacion(albaran.EmpresaId, conAsiento ? documento with { FechaDocumento = _reloj.Hoy } : documento);
        }

        return anterior;
    }

    public Task DeshacerAsync(Guid empresaId, Guid anterior, CancellationToken ct = default) =>
        _reversion.RevertirAsync(empresaId, OrigenesContabilizacion.AlbaranVenta, anterior, ct);
}

/// <summary>
/// Lo que suma un presupuesto, un pedido o un albarán con el IVA de cada línea y de cada cargo o abono y, si el cliente al que se factura está en el régimen, con su recargo de equivalencia, redondeado como en la factura.
/// Recuerda los tipos y los artículos que ya ha mirado.
/// </summary>
public sealed class TotalesDeVenta
{
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProductos _productos;
    private readonly IResolverIvaEmpresa _resolverIva;
    private readonly Dictionary<string, (decimal Iva, decimal Recargo)> _tipos = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<Guid, bool> _conRecargo = [];

    public TotalesDeVenta(IConsultaClientes clientes, IConsultaProductos productos, IResolverIvaEmpresa resolverIva)
    {
        _clientes = clientes;
        _productos = productos;
        _resolverIva = resolverIva;
    }

    public Task<TotalesVenta> CalcularAsync(Guid empresaId, AlbaranVentaDto albaran, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(albaran);
        return CalcularAsync(empresaId, albaran.PagadorId, albaran.Lineas.Select(l => (l.Id, l.ProductoId, l.CodigoIva, l.Base)), albaran.Cargos, ct);
    }

    public Task<TotalesVenta> CalcularAsync(Guid empresaId, PedidoVentaDto pedido, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        return CalcularAsync(empresaId, pedido.PagadorId, pedido.Lineas.Select(l => (l.Id, l.ProductoId, l.CodigoIva, l.Base)), pedido.Cargos, ct);
    }

    public Task<TotalesVenta> CalcularAsync(Guid empresaId, PresupuestoDto presupuesto, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(presupuesto);
        return CalcularAsync(empresaId, presupuesto.PagadorId, presupuesto.Lineas.Select(l => (l.Id, l.ProductoId, l.CodigoIva, l.Base)), presupuesto.Cargos, ct);
    }

    private async Task<TotalesVenta> CalcularAsync(Guid empresaId, Guid pagadorId, IEnumerable<(Guid Id, Guid? ProductoId, string CodigoIva, decimal Base)> lineas, IReadOnlyList<CargoVentaDto> cargos, CancellationToken ct)
    {
        var cliente = await _clientes.ObtenerAsync(pagadorId, ct).ConfigureAwait(false);
        var importes = new List<IvaDeTotal>();
        var conRecargo = new HashSet<Guid>();
        foreach (var l in lineas)
        {
            var (iva, recargo) = await TipoAsync(empresaId, l.CodigoIva, ct).ConfigureAwait(false);
            var suRecargo = cliente?.RecargoEquivalencia == true && recargo > 0m && await LlevaRecargoAsync(l.ProductoId, ct).ConfigureAwait(false) ? recargo : 0m;
            importes.Add(new IvaDeTotal(l.CodigoIva, iva, l.Base, Redondeo.Dos(l.Base * iva / 100m), suRecargo, Redondeo.Dos(l.Base * suRecargo / 100m)));
            if (suRecargo > 0m)
            {
                conRecargo.Add(l.Id);
            }
        }

        foreach (var c in cargos.Where(c => c.Destino == DestinoCargo.Aparte && c.Importe != 0m))
        {
            var (iva, recargo) = await TipoAsync(empresaId, c.CodigoIva, ct).ConfigureAwait(false);
            var suRecargo = cliente?.RecargoEquivalencia == true && (c.LineaId is not { } linea || conRecargo.Contains(linea)) ? recargo : 0m;
            importes.Add(new IvaDeTotal(c.CodigoIva, iva, c.Importe, Redondeo.Dos(c.Importe * iva / 100m), suRecargo, Redondeo.Dos(c.Importe * suRecargo / 100m)));
        }

        var desglose = importes.GroupBy(i => (i.CodigoIva, i.PorcentajeRecargo))
            .Select(g => new IvaDeTotal(g.Key.CodigoIva, g.First().Porcentaje, g.Sum(i => i.Base), g.Sum(i => i.Cuota), g.Key.PorcentajeRecargo, g.Sum(i => i.Recargo)))
            .OrderByDescending(i => i.Porcentaje).ThenBy(i => i.CodigoIva, StringComparer.Ordinal).ToList();
        return TotalesVenta.De(desglose, cargos.Where(c => c.Destino == DestinoCargo.Suplido).Sum(c => c.Importe));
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
    private readonly TotalesDeVenta _totales;
    private readonly IStockVentas _stock;
    private readonly IConsultaCartasPorte _cartas;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly IReloj _reloj;

    public ObtenerAlbaranVenta(IConsultaAlbaranesVenta albaranes, TotalesDeVenta totales, IStockVentas stock, IConsultaCartasPorte cartas, CabecerasDeVenta cabeceras, IReloj reloj)
    {
        _cabeceras = cabeceras;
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
                Cartas = await _cartas.DeEntregasAsync(empresaId, [albaranId], [], ct).ConfigureAwait(false),
                Idioma = await _cabeceras.IdiomaAsync(albaran.ClienteId, ct).ConfigureAwait(false),
                FormaPagoCliente = await _cabeceras.NombreHabitualAsync(empresaId, albaran.PagadorId, ct).ConfigureAwait(false),
            }, ct).ConfigureAwait(false));

    /// <summary>
    /// Reparte entre las líneas los lotes que salieron: el movimiento dice el artículo, no la línea, así que si hay dos del mismo se llenan por su orden.
    /// </summary>
    internal async Task<AlbaranVentaDto> ConLotesAsync(Guid empresaId, AlbaranVentaDto a, CancellationToken ct)
    {
        var mercancia = a.Lineas.Select(l => MercanciaDeLinea.De(l.ProductoId, l.Kit, l.Cantidad).ToList()).ToList();
        var articulos = mercancia.SelectMany(m => m).Select(m => m.ProductoId).Distinct().ToList();
        if (articulos.Count == 0 || a.Estado == nameof(EstadoAlbaranVenta.Anulado))
        {
            return a;
        }

        var quedan = (await _stock.LotesVendidosAsync(empresaId, new EntregaAnterior(a.NumeroCompleto, _reloj.Zona.Dia(a.CreadoEn), a.Id), articulos, ct).ConfigureAwait(false)).ToList();
        if (quedan.Count == 0)
        {
            return a;
        }

        // Primero las que llevan un lote elegido: es el suyo.
        var lineas = a.Lineas.ToArray();
        foreach (var n in Enumerable.Range(0, lineas.Length).OrderBy(i => lineas[i].Lote is null ? 1 : 0))
        {
            var (linea, suya, lotes) = (lineas[n], mercancia[n], new List<LoteVendido>());
            foreach (var (producto, cantidad) in suya)
            {
                var falta = cantidad;
                for (var i = 0; i < quedan.Count && falta > 0m; i++)
                {
                    if (quedan[i].ProductoId != producto || quedan[i].Cantidad <= 0m || (linea.Lote is { } suyo && !string.Equals(suyo, quedan[i].Lote, StringComparison.Ordinal)))
                    {
                        continue;
                    }

                    var de = Math.Min(falta, quedan[i].Cantidad);
                    lotes.Add(quedan[i] with { Cantidad = de });
                    quedan[i] = quedan[i] with { Cantidad = quedan[i].Cantidad - de };
                    falta -= de;
                }
            }

            lineas[n] = lotes.Count == 0 ? linea : linea with { Lotes = lotes };
        }

        return a with { Lineas = lineas };
    }
}

// ----------------------------------------------------------------------------- Cambiar, cerrar y anular

/// <summary>Lo que se hace con un albarán ya entregado: corregir sus datos, sus líneas y sus precios, cerrarlo sin factura, abrirlo de nuevo y anularlo.</summary>
public sealed class GestionAlbaranesVenta
{
    private readonly IRepositorioAlbaranesVenta _albaranes;
    private readonly IRepositorioPedidosVenta _pedidos;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly DespacharSalida _despachar;
    private readonly ContabilidadAlbaranes _contabilidad;
    private readonly IRepositorioPresupuestos _presupuestos;
    private readonly PresupuestosEnPedidos _enPresupuestos;
    private readonly PreparacionAlbaranes _preparacion;
    private readonly PagadoresDeVenta _pagadores;
    private readonly CabecerasDeVenta _cabeceras;
    private readonly IConsultaClientes _clientes;
    private readonly ImputacionCentros _centros;
    private readonly IConsultaCartasPorte _cartas;
    private readonly IConsultaAlmacenes _almacenes;
    private readonly PlasticoEnVentas _plastico;
    private readonly IStockVentas _stock;
    private readonly ObtenerAlbaranVenta _obtener;
    private readonly DevolucionesDeAlbaran _devoluciones;
    private readonly CompensacionesDeReclamacion _reclamaciones;
    private readonly IControlBloqueoDocumentos _control;
    private readonly IReloj _reloj;

    public GestionAlbaranesVenta(IRepositorioAlbaranesVenta albaranes, IRepositorioPedidosVenta pedidos, IRepositorioPresupuestos presupuestos, PresupuestosEnPedidos enPresupuestos,
        PreparacionAlbaranes preparacion, PagadoresDeVenta pagadores, CabecerasDeVenta cabeceras,
        IUnidadDeTrabajoFacturacion unidad, DespacharSalida despachar, ContabilidadAlbaranes contabilidad, IConsultaClientes clientes, ImputacionCentros centros, IConsultaCartasPorte cartas,
        IConsultaAlmacenes almacenes, PlasticoEnVentas plastico, IStockVentas stock, ObtenerAlbaranVenta obtener,
        DevolucionesDeAlbaran devoluciones, CompensacionesDeReclamacion reclamaciones, IControlBloqueoDocumentos control, IReloj reloj)
    {
        _control = control;
        _devoluciones = devoluciones;
        _reclamaciones = reclamaciones;
        _albaranes = albaranes;
        _pedidos = pedidos;
        _unidad = unidad;
        _despachar = despachar;
        _contabilidad = contabilidad;
        _presupuestos = presupuestos;
        _enPresupuestos = enPresupuestos;
        _preparacion = preparacion;
        _pagadores = pagadores;
        _cabeceras = cabeceras;
        _clientes = clientes;
        _centros = centros;
        _cartas = cartas;
        _almacenes = almacenes;
        _plastico = plastico;
        _stock = stock;
        _obtener = obtener;
        _reloj = reloj;
    }

    /// <summary>
    /// Cambia lo que aún no se ha facturado: la cabecera, las líneas, el almacén o el día. Lo que se entrega de más sale del almacén y lo que se entrega de
    /// menos vuelve a su lote, y sus pedidos y presupuestos se quedan con lo que les falta por servir.
    /// </summary>
    public async Task<Resultado<AlbaranVentaDto>> ModificarAsync(Guid empresaId, Guid albaranId, ModificarAlbaranVentaComando d, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(d);
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        if (await _albaranes.ObtenerPorIdAsync(empresaId, albaranId, ct).ConfigureAwait(false) is not { } albaran)
        {
            return No(ObtenerAlbaranVenta.NoExiste());
        }

        if (albaran.PuedeCambiarse() is { EsFallo: true } cerrado)
        {
            return No(cerrado.Error);
        }

        if (PreparacionAlbaranes.FechasNoValidas(d.FechaSalida, d.FechaLlegada) is { } fechas)
        {
            return No(fechas);
        }

        var comercial = await _cabeceras.ComercialAsync(DocumentoConCabecera.Albaran, d.ComercialId, albaran.ComercialId, albaran.ComercialNombre, ct).ConfigureAwait(false);
        var transportista = await _cabeceras.TransportistaAsync(DocumentoConCabecera.Albaran, d.TransportistaId, albaran.TransportistaId, albaran.TransportistaNombre, ct).ConfigureAwait(false);
        var formaPago = await _cabeceras.FormaPagoAsync(d.FormaPagoId, albaran.FormaPagoId, albaran.FormaPagoNombre, ct).ConfigureAwait(false);
        if (comercial.EsFallo || transportista.EsFallo || formaPago.EsFallo)
        {
            return No(comercial.EsFallo ? comercial.Error : transportista.EsFallo ? transportista.Error : formaPago.Error);
        }

        if (await _centros.ComprobarAsync(empresaId, d.CentroCosteId, albaran.CentroCosteId, ct).ConfigureAwait(false) is { } centroNoValido)
        {
            return No(centroNoValido);
        }

        var otroAlmacen = d.AlmacenId is { } elegido && elegido != albaran.AlmacenId ? elegido : (Guid?)null;
        var almacen = albaran.AlmacenNombre;
        if (otroAlmacen is { } nuevo)
        {
            var suNombre = await _almacenes.ParaServirAsync(nuevo, ct).ConfigureAwait(false);
            if (suNombre.EsFallo)
            {
                return No(suNombre.Error);
            }

            almacen = suNombre.Valor;
        }

        var cliente = await _clientes.ObtenerAsync(albaran.ClienteId, ct).ConfigureAwait(false);
        var pedidas = d.Lineas ?? ConPrecios(albaran, d.Precios ?? []);
        var preparadas = await _preparacion.LineasAsync(empresaId, albaran.ClienteId, cliente, d.FacturarAId, d.Moneda, d.Fecha ?? albaran.Fecha, pedidas, d.Cargos, albaran, deSiempre: false, ct).ConfigureAwait(false);
        if (preparadas.EsFallo)
        {
            return No(preparadas.Error);
        }

        // Lo que llevaba, antes de tocarlo.
        var (lineasAntes, llevaba, fechaAntes) = (albaran.Lineas.Select(l => (l.Id, l.Cantidad)).ToDictionary(l => l.Id, l => l.Cantidad), PreparacionAlbaranes.Mercancia(albaran), albaran.Fecha);
        var ahora = preparadas.Valor.Lineas;
        var llevara = PreparacionAlbaranes.Mercancia(ahora.Select(l => l.Datos));
        var cambiaMercancia = otroAlmacen is not null || !Igual(llevaba, llevara);
        if (cambiaMercancia && await _cartas.DeEntregasAsync(empresaId, [albaranId], [], ct).ConfigureAwait(false) is [var carta, ..])
        {
            return No(Error.Conflicto("albaranventa.con_carta", $"El albarán está en la carta de porte {carta.NumeroCompleto}, que detalla la mercancía: {carta.ComoSeQuita}."));
        }

        // Con el periodo cerrado, lo que se entregó y cuándo ya no cambia. El precio y lo demás, sí: aún hay que facturarlo.
        var fecha = d.Fecha ?? fechaAntes;
        if ((cambiaMercancia || fecha != fechaAntes)
            && (await CerradoAsync(albaran, "solo se pueden modificar los precios y los datos que no afectan a la mercancía", ct).ConfigureAwait(false)
                ?? await _control.NoAdmiteAsync(empresaId, TipoDocumento.AlbaranVenta, fecha, "albaranventa", ct).ConfigureAwait(false)) is { } periodo)
        {
            return No(periodo);
        }

        // Entregarle algo más es como hacerle otro albarán.
        var masQueAntes = ahora.Where(l => l.LineaId is not { } id || l.Datos.Cantidad > lineasAntes[id]).ToList();
        if (masQueAntes.Count > 0 && await _preparacion.ClienteNoValidoAsync(albaran.ClienteId, cliente, masQueAntes.TrueForAll(l => l.Datos.PedidoId is not null), d.Fecha ?? albaran.Fecha, ct).ConfigureAwait(false) is { } noVale)
        {
            return No(noVale);
        }

        var pagador = preparadas.Valor.Pagador;
        var otroPagador = pagador.Id != albaran.PagadorId;
        if ((masQueAntes.Count > 0 || otroPagador) && await _pagadores.NoValidoAsync(pagador, cliente, albaran.ClienteNombre, ProcesoBloqueado.AlbaranesVenta, d.Fecha ?? albaran.Fecha,
                soloLoPedido: !otroPagador, ct).ConfigureAwait(false) is { } noSeLeFactura)
        {
            return No(noSeLeFactura);
        }

        // Lo que no se toca conserva los lotes con los que salió, salvo que ahora salga de otro almacén.
        var correccion = new CorreccionEntrega(EntregaDeAlbaran.De(albaran, _reloj), cambiaMercancia && otroAlmacen is null ? await ConSusLotesAsync(albaran, ahora, ct).ConfigureAwait(false) : llevara,
            llevaba.Select(m => m.ProductoId).Distinct().ToList(), otroAlmacen, d.Fecha ?? fechaAntes, fechaAntes);
        var falta = cambiaMercancia ? await _stock.FaltaPorSacarAsync(empresaId, correccion, ct).ConfigureAwait(false) : [];
        if (await _stock.LoteQueNoSirveAsync(empresaId, otroAlmacen ?? albaran.AlmacenId, falta, ct).ConfigureAwait(false) is { } lote)
        {
            return No(lote);
        }

        var cancelados = PresupuestosEnPedidos.DeCancelados(preparadas.Valor.Pedidos);
        var entrega = PreparacionAlbaranes.Entregar(albaran.Lineas, preparadas.Valor);
        if (entrega.EsFallo)
        {
            return No(entrega.Error);
        }

        var contaba = otroPagador ? 0m : await _preparacion.SinPedidoAsync(albaran, ct).ConfigureAwait(false);
        var otraFecha = albaran.CambiarFecha(d.Fecha ?? albaran.Fecha);
        if (otraFecha.EsFallo)
        {
            return No(otraFecha.Error);
        }

        var descontado = DevolucionesDeAlbaran.Descontado(albaran);
        var otraMoneda = albaran.Moneda != preparadas.Valor.Moneda;
        if (albaran.EstablecerMoneda(preparadas.Valor.Moneda) is { EsFallo: true } enOtra)
        {
            return No(enOtra.Error);
        }

        var cambian = albaran.CambiarLineas(ahora);
        if (cambian.EsFallo)
        {
            return No(cambian.Error);
        }

        await _devoluciones.PonerAlDiaAsync(albaran, descontado, ct).ConfigureAwait(false);
        if (albaran.EstablecerCargos(preparadas.Valor.Cargos) is { EsFallo: true } noCambian)
        {
            return No(noCambian.Error);
        }

        if (await _reclamaciones.CargosCambiadosAsync(albaran, ct).ConfigureAwait(false) is { } deReclamacion)
        {
            return No(deReclamacion);
        }

        if (albaran.EstablecerFacturarA(pagador.Id, pagador.Nombre) is { EsFallo: true } noAOtro)
        {
            return No(noAOtro.Error);
        }

        var riesgo = await _preparacion.RiesgoAsync(pagador, albaran, contaba, ct).ConfigureAwait(false);
        if (riesgo.EsFallo)
        {
            return No(riesgo.Error);
        }

        if (cambiaMercancia || otraFecha.Valor || otroPagador)
        {
            await _plastico.FijarEnAlbaranAsync(albaran, pagador.Ficha, ct).ConfigureAwait(false);
        }

        albaran.EstablecerReferencia(d.Referencia);
        albaran.EstablecerComercial(comercial.Valor.Id, comercial.Valor.Nombre);
        albaran.EstablecerEnvio(otroAlmacen ?? albaran.AlmacenId, almacen, d.DireccionEnvio);
        albaran.EstablecerExpedicion(d.Incoterm, transportista.Valor.Id, transportista.Valor.Nombre, d.Portes);
        albaran.EstablecerTransporte(d.Matricula, d.Conductor, d.FechaSalida, d.FechaLlegada);
        albaran.EstablecerCentroCoste(d.CentroCosteId);
        albaran.EstablecerFormaPago(formaPago.Valor.Id, formaPago.Valor.Nombre);
        albaran.EstablecerObservaciones(d.Observaciones);
        albaran.EstablecerNotasInternas(d.NotasInternas);
        albaran.EstablecerBultos(d.Bultos, d.PesoKg);
        return await GuardarAsync(albaran, cambian.Valor || otraFecha.Valor || otroPagador || otraMoneda, riesgo.Valor, cambiaMercancia || otraFecha.Valor ? async () =>
        {
            await _stock.DevolverLoQueSobraAsync(empresaId, correccion, $"Cambio del albarán {albaran.NumeroCompleto}", new DocumentoOrigen(OrigenesMovimiento.AlbaranVenta, albaran.Id), ct).ConfigureAwait(false);
            await _preparacion.SacarAsync(albaran, entrega.Valor, falta, ct).ConfigureAwait(false);
            await _preparacion.ReservarAsync(entrega.Valor, ct).ConfigureAwait(false);
        } : null, ct).ConfigureAwait(false);
    }

    private static Resultado<AlbaranVentaDto> No(Error error) => Resultado.Fallo<AlbaranVentaDto>(error);

    /// <summary>Si su periodo está cerrado, lo dice con lo que sí se puede hacer.</summary>
    private Task<Error?> CerradoAsync(AlbaranVenta albaran, string queHacer, CancellationToken ct) =>
        _control.NoDejaTocarAsync(albaran.EmpresaId, TipoDocumento.AlbaranVenta, albaran.Fecha, "albaranventa", $"El albarán {albaran.NumeroCompleto}", queHacer, ct);

    /// <summary>Las líneas del albarán tal como están, con los precios que se cambian.</summary>
    private static List<LineaAlbaranComando> ConPrecios(AlbaranVenta albaran, IReadOnlyList<PrecioLineaAlbaranComando> precios)
    {
        var cambian = precios.GroupBy(p => p.LineaId).ToDictionary(g => g.Key, g => g.Last());
        var lineas = albaran.Lineas.Select(l => cambian.Remove(l.Id, out var p)
            ? new LineaAlbaranComando(l.Cantidad, l.Id, PrecioUnitario: p.PrecioUnitario, PorcentajeDescuento: p.PorcentajeDescuento, CodigoIva: p.CodigoIva, Lote: l.Lote, SinPrecio: p.PrecioUnitario is null)
            : new LineaAlbaranComando(l.Cantidad, l.Id, Lote: l.Lote)).ToList();

        // Las que no son suyas se quedan, para que se diga.
        lineas.AddRange(cambian.Keys.Select(id => new LineaAlbaranComando(0m, id)));
        return lineas;
    }

    /// <summary>Lo que ha de llevar el albarán: las líneas en las que no se ha elegido lote siguen con los suyos hasta donde lleguen.</summary>
    private async Task<IReadOnlyList<LineaVenta>> ConSusLotesAsync(AlbaranVenta albaran, IReadOnlyList<LineaDeAlbaran> lineas, CancellationToken ct)
    {
        var salieron = (await _obtener.ConLotesAsync(albaran.EmpresaId, AlbaranVentaDto.Desde(albaran), ct).ConfigureAwait(false)).Lineas.ToDictionary(l => l.Id, l => l.Lotes);
        var llevan = new List<LineaVenta>();
        foreach (var (id, datos) in lineas)
        {
            var suyos = id is { } sigue && datos.Lote is null ? salieron[sigue].ToList() : [];
            foreach (var m in PreparacionAlbaranes.Mercancia([datos]))
            {
                var resto = m.Cantidad;
                foreach (var lote in suyos.Where(l => l.ProductoId == m.ProductoId))
                {
                    var de = Math.Min(resto, lote.Cantidad);
                    llevan.Add(m with { Cantidad = de, Lote = lote.Lote });
                    resto -= de;
                }

                llevan.Add(m with { Cantidad = resto });
            }
        }

        return llevan.FindAll(m => m.Cantidad > 0m);
    }

    private static bool Igual(IReadOnlyList<LineaVenta> antes, IReadOnlyList<LineaVenta> ahora) =>
        ahora.Concat(antes.Select(m => m with { Cantidad = -m.Cantidad })).GroupBy(m => (m.ProductoId, m.Lote)).All(g => g.Sum(m => m.Cantidad) == 0m);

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
        return await GuardarAsync(albaran, recontabilizar: true, null, null, ct).ConfigureAwait(false);
    }

    /// <summary>Vuelve a dejar pendiente de facturar lo que se había cerrado.</summary>
    public async Task<Resultado<AlbaranVentaDto>> ReabrirAsync(Guid empresaId, Guid albaranId, CancellationToken ct = default)
    {
        await _albaranes.BloquearAsync(empresaId, ct).ConfigureAwait(false);
        if (await _albaranes.ObtenerPorIdAsync(empresaId, albaranId, ct).ConfigureAwait(false) is not { } albaran)
        {
            return Resultado.Fallo<AlbaranVentaDto>(ObtenerAlbaranVenta.NoExiste());
        }

        if (await _reclamaciones.QueReponeAsync(empresaId, albaranId, ct).ConfigureAwait(false) is { } reclamacion)
        {
            return Resultado.Fallo<AlbaranVentaDto>(Error.Conflicto("albaranventa.de_reclamacion", $"Albarán de reposición de la reclamación {reclamacion}: no se factura."));
        }

        if (albaran.Reabrir() is { EsFallo: true } no)
        {
            return Resultado.Fallo<AlbaranVentaDto>(no.Error);
        }

        PedidosDeAlbaran.Reabrir(albaran, await _pedidos.ListarPorIdsAsync(empresaId, albaran.PedidoIds, ct).ConfigureAwait(false));
        return await GuardarAsync(albaran, recontabilizar: true, null, null, ct).ConfigureAwait(false);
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

        if (await _cartas.DeEntregasAsync(empresaId, [albaranId], [], ct).ConfigureAwait(false) is [var carta, ..])
        {
            return Resultado.Fallo<AlbaranVentaDto>(Error.Conflicto("albaranventa.con_carta", $"El albarán va en la carta de porte {carta.NumeroCompleto}: {carta.ComoSeQuita}."));
        }

        if (albaran.Estado is not EstadoAlbaranVenta.Anulado
            && await CerradoAsync(albaran, "si la mercancía ha vuelto, crea una devolución; si no se va a cobrar, ciérralo sin factura", ct).ConfigureAwait(false) is { } periodo)
        {
            return Resultado.Fallo<AlbaranVentaDto>(periodo);
        }

        var estabaCerrado = albaran.Estado is EstadoAlbaranVenta.SinFactura;
        if (albaran.Anular(motivo, _reloj.AhoraUtc) is { EsFallo: true } no)
        {
            return Resultado.Fallo<AlbaranVentaDto>(no.Error);
        }

        await _reclamaciones.QuitarAsync(empresaId, albaranId, ct).ConfigureAwait(false);
        foreach (var presupuesto in await _presupuestos.ListarPorIdsAsync(empresaId, albaran.PresupuestoIds, ct).ConfigureAwait(false))
        {
            presupuesto.DeshacerEntrega(albaran.Lineas.Where(l => l.PresupuestoId == presupuesto.Id && l.LineaPresupuestoId is not null).Select(l => (l.LineaPresupuestoId!.Value, l.Cantidad)).ToList());
        }

        var pedidos = await _pedidos.ListarPorIdsAsync(empresaId, albaran.PedidoIds, ct).ConfigureAwait(false);
        var cancelados = PresupuestosEnPedidos.DeCancelados(pedidos);
        if (estabaCerrado)
        {
            PedidosDeAlbaran.Reabrir(albaran, pedidos);
        }

        var vuelvenAServir = new EntregaDePedidos([], pedidos.Select(p => (p, (IReadOnlyList<LineaAReservar>)p.DeshacerEntrega(albaran.Lineas.Where(l => l.PedidoId == p.Id && l.LineaPedidoId is not null)
            .Select(l => (l.LineaPedidoId!.Value, l.Cantidad)).ToList()).SelectMany(x => x.Linea.Mercancia(x.Cantidad)).Select(m => new LineaAReservar(m.ProductoId, m.Cantidad)).ToList()))
            .Where(p => p.Item2.Count > 0).ToList());
        await _enPresupuestos.DevolverAsync(empresaId, cancelados, ct).ConfigureAwait(false);
        var guardado = await GuardarAsync(albaran, recontabilizar: true, null, null, ct).ConfigureAwait(false);

        var vuelve = PreparacionAlbaranes.Mercancia(albaran);
        if (vuelve.Count > 0)
        {
            await _stock.ReponerVentaAsync(empresaId, vuelve, $"Anulación del albarán {albaran.NumeroCompleto}", albaran.AlmacenId,
                entregas: [EntregaDeAlbaran.De(albaran, _reloj)],
                documento: new DocumentoOrigen(OrigenesMovimiento.AlbaranVenta, albaran.Id), ct: ct).ConfigureAwait(false);
        }

        await _preparacion.ReservarAsync(vuelvenAServir, ct).ConfigureAwait(false);
        return guardado;
    }

    /// <param name="mover">Lo que se mueve en el almacén, una vez guardado.</param>
    private async Task<Resultado<AlbaranVentaDto>> GuardarAsync(AlbaranVenta albaran, bool recontabilizar, string? avisoRiesgo, Func<Task>? mover, CancellationToken ct)
    {
        var anterior = recontabilizar ? await _contabilidad.RenovarAsync(albaran, ct).ConfigureAwait(false) : (Guid?)null;
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        if (anterior is { } deAntes)
        {
            await _despachar.EjecutarAsync(ct: ct).ConfigureAwait(false);
            await _contabilidad.DeshacerAsync(albaran.EmpresaId, deAntes, ct).ConfigureAwait(false);
        }

        if (mover is not null)
        {
            await mover().ConfigureAwait(false);
        }

        var ficha = await _obtener.EjecutarAsync(albaran.EmpresaId, albaran.Id, ct).ConfigureAwait(false);
        return ficha.EsFallo ? ficha : Resultado.Ok(ficha.Valor with { AvisoRiesgo = avisoRiesgo });
    }
}
