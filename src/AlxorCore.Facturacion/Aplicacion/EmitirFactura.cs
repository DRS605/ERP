using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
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
/// Línea de un documento de venta. Si se indica <see cref="ProductoId"/>, se toman sus datos por defecto; sin precio ni descuento, los
/// que le tocan al cliente ese día por esa cantidad (sus precios especiales, los de su tipo, los de su tarifa o el de la ficha). Un
/// precio sin <see cref="PorcentajeDescuento"/> va sin descuento, y un descuento sin precio se aplica al de su tarifa.
/// <see cref="Servicio"/> marca una línea de texto libre como prestación de servicios: el recargo de
/// equivalencia solo grava entregas de bienes, así que esas líneas (y las de artículos de tipo
/// servicio) no lo llevan aunque el cliente esté en el régimen. <see cref="CantidadEntregada"/> es la
/// parte ya entregada con albarán (factura de un pedido servido): no vuelve a salir del almacén.
/// </summary>
public sealed record LineaComando(
    decimal Cantidad,
    string? Descripcion = null,
    decimal? PrecioUnitario = null,
    string? CodigoIva = null,
    decimal? PorcentajeDescuento = null,
    Guid? ProductoId = null,
    decimal? CosteUnitario = null,
    string? UnidadPrecio = null,
    decimal? PrecioEnUnidadPrecio = null,
    decimal FactorPrecio = 1m,
    bool Servicio = false,
    decimal CantidadEntregada = 0m)
{
    /// <summary>La línea del albarán que se factura: con su precio y su IVA. Lo entregado no vuelve a salir del almacén.</summary>
    public Guid? AlbaranId { get; init; }

    public Guid? LineaAlbaranId { get; init; }

    /// <summary>La línea del pedido que se factura sin haberla entregado: la mercancía sale con la factura.</summary>
    public Guid? PedidoId { get; init; }

    public Guid? LineaPedidoId { get; init; }

    /// <summary>La línea del presupuesto que se factura sin pasar por un pedido ni un albarán.</summary>
    public Guid? PresupuestoId { get; init; }

    public Guid? LineaPresupuestoId { get; init; }

    /// <summary>En una rectificativa, la línea de la factura original que corrige: conserva su coste, su comisión y quién lo recibió.</summary>
    public Guid? LineaFacturaId { get; init; }

    /// <summary>El identificador que ha de llevar la línea en el documento. Null = uno cualquiera. No se admite de fuera.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public Guid? Id { get; init; }

    /// <summary>Lo que guardaba de su artículo la línea del documento del que sale esta. Null = lo que diga ahora el catálogo. No se admite de fuera.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public InstantaneaDeLinea? Instantanea { get; init; }

    /// <summary>Si corrige la línea de un cargo o abono, lo que tenía de puertas adentro. No se admite de fuera.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public DetalleCargo? Cargo { get; init; }

    /// <summary>El albarán, el pedido o el presupuesto de los que sale. No se admite de fuera.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public OrigenDeLinea? Origen { get; init; }

    /// <summary>Lo que corrige, si va en una rectificativa. No se admite de fuera.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public LineaRectificada? Rectifica { get; init; }

    internal bool SaleDeOtroDocumento => LineaAlbaranId is not null || LineaPedidoId is not null || LineaPresupuestoId is not null;

    /// <summary>Ya se comprobó al pedirla o al entregarla.</summary>
    internal bool YaVendida => Origen?.YaVendido == true;
}

/// <summary>Lo que hace falta para facturar otros documentos sin contarlos ni comprobarlos dos veces.</summary>
/// <param name="YaContado">Lo que ya sumaban, con IVA, en lo servido sin facturar del riesgo del cliente.</param>
/// <param name="AlGuardar">Lo que se anota en ellos: se guarda a la vez que la factura.</param>
/// <param name="PedidoId">El pedido que se factura entero sin albarán: no cuenta en el riesgo.</param>
/// <param name="TotalPrevisto">El total con el que se dio por buena. Si ahora saldría otro, no se emite.</param>
/// <param name="Cargos">Los cargos y abonos de esos documentos que van aparte, ya calculados.</param>
internal sealed record OrigenFactura(decimal YaContado, Func<Factura, Resultado> AlGuardar, Guid? PedidoId = null, decimal? TotalPrevisto = null, IReadOnlyList<CargoAparte>? Cargos = null)
{
    /// <summary>Lo que ya sumaban, con IVA, en lo pedido sin servir.</summary>
    public decimal YaPedido { get; init; }

    /// <summary>Los documentos de los que salen las líneas: la factura va en su moneda, y al cambio que se haya acordado en ellos.</summary>
    public IReadOnlyCollection<IDocumentoConMoneda> Vienen { get; init; } = [];

    /// <summary>Los cargos de importe fijo de esos documentos que cobra la factura.</summary>
    public IReadOnlyCollection<Guid> Fijos { get; init; } = [];

    /// <summary>Los precios de esos documentos: valen aunque la tarifa no deje cambiarlos.</summary>
    public IReadOnlyCollection<PrecioAcordado>? Acordados { get; init; }

    /// <summary>
    /// El comercial, el transportista, el almacén, la forma de pago y el centro de esos documentos: valen aunque después se hayan dado de baja. Null si la
    /// cabecera sale entera de ellos y no la elige nadie.
    /// </summary>
    public IReadOnlySet<Guid>? Suyos { get; init; }

    public bool EsSuyo(Guid id) => Suyos?.Contains(id) != false;

    /// <summary>Se hace en el mostrador: sus precios llevan el IVA dentro y se cobra al darla. Null si no.</summary>
    public CobroAlDarla? Mostrador { get; init; }

    /// <summary>El identificador que ha de llevar. Null = uno nuevo.</summary>
    public Guid? Id { get; init; }
}

/// <summary>Lo que se cobra al dar una factura en el mostrador.</summary>
/// <param name="Cobrado">Null = entera.</param>
/// <param name="Metodos">Con qué se paga.</param>
internal sealed record CobroAlDarla(decimal? Cobrado = null, string? Metodos = null)
{
    public decimal Pendiente(decimal total) => Cobrado is { } dado ? total - dado : 0m;
}

/// <summary>Cómo saldría una factura si se emitiera ahora, en euros. No tiene número ni se guarda.</summary>
/// <param name="AvisoIva">Si su IVA es de un trimestre que ya se ha tenido que declarar.</param>
/// <param name="TotalDivisa">Lo que pagaría el cliente en su moneda, si no es el euro.</param>
/// <param name="AvisoNif">Si al cliente le falta el NIF.</param>
public sealed record FacturaPrevista(string Serie, decimal Base, decimal Iva, decimal Recargo, decimal Retencion, decimal Total, string? FormaPago,
    IReadOnlyList<VencimientoFacturaDto> Vencimientos, string? AvisoRiesgo, string? AvisoIva = null, string Divisa = DivisasConocidas.Euro, decimal? TotalDivisa = null,
    string? AvisoNif = null)
{
    /// <summary>Lo pagado por cuenta del cliente, que está en el total y no en la base. En euros.</summary>
    public decimal Suplidos { get; init; }

    /// <summary>Los cargos de importe fijo que cobra: no van en las demás del bloque.</summary>
    internal IReadOnlyCollection<Guid> Fijos { get; init; } = [];
}

/// <summary>Una línea que la factura lleva además de las escritas: un cargo o abono, el descuento por pronto pago o el impuesto de los envases de plástico.</summary>
public sealed record LineaAnadida(string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal Base, string CodigoIva, decimal PorcentajeIva)
{
    /// <summary>Si es de un cargo o abono de una sola línea, el número de la suya entre las escritas, desde 1.</summary>
    public int? DeLinea { get; init; }

    /// <summary>Es de un albarán, un pedido o un presupuesto de los que se facturan, y no de los escritos en la factura.</summary>
    public bool DeSuDocumento { get; init; }
}

/// <summary>Cómo quedaría la factura que se está escribiendo, en su moneda.</summary>
/// <param name="NetoLineas">Lo que suman las líneas escritas.</param>
/// <param name="CuentaCobro">En cuál se le pide que ingrese. Null si no paga ingresando.</param>
/// <param name="Impedimento">Por qué no se podría emitir tal como está: el cliente pasaría de su límite de riesgo.</param>
/// <param name="NecesitaAprobacion">Por su importe no se emitiría hasta que la aprobara otra persona.</param>
public sealed record FacturaNuevaPrevista(string Serie, DateOnly FechaEmision, DateOnly FechaOperacion, decimal NetoLineas, decimal Base, decimal Iva, decimal Recargo, decimal PorcentajeIrpf, decimal Retencion,
    decimal Total, IReadOnlyList<LineaCuadroImpuestos> Impuestos, IReadOnlyList<LineaAnadida> Anadidas, string? FormaPago, IReadOnlyList<VencimientoFacturaDto> Vencimientos, CuentaCobroDto? CuentaCobro,
    string? MencionFiscal, string? Impedimento, bool NecesitaAprobacion, IReadOnlyList<string> Avisos)
{
    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>Las unidades de su moneda que se dan por un euro.</summary>
    public decimal Cambio { get; init; } = 1m;

    /// <summary>Es un cambio acordado con el cliente. Si no, el del día de la operación.</summary>
    public bool CambioPactado { get; init; }

    /// <summary>Lo que suma en euros, que es como se declara y se contabiliza.</summary>
    public ImportesFactura? EnEuros { get; init; }

    /// <summary>Los cargos y abonos de importe fijo de los documentos de los que sale, y si se cobran en esta.</summary>
    public IReadOnlyList<CargosFijosDeDocumento> CargosFijos { get; init; } = [];

    /// <summary>Lo pagado por cuenta del cliente, que está en el total y no en la base ni entre las líneas añadidas.</summary>
    public IReadOnlyList<SuplidoDto> Suplidos { get; init; } = [];
}

/// <summary>
/// Datos para emitir una factura. <c>DiasVencimiento</c> es el plazo de pago (0 = contado).
/// Las condiciones de venta que se dejan a null las pone la ficha del cliente: <c>Incoterm</c>,
/// <c>Portes</c>, <c>DescuentoProntoPago</c> y <c>Observaciones</c> (sus observaciones para
/// documentos). Para dejar a propósito una factura sin Incoterm u observaciones se envía cadena vacía.
/// </summary>
public sealed record EmitirFacturaComando(
    Guid ClienteId,
    IReadOnlyList<LineaComando> Lineas,
    DateOnly? FechaEmision = null,
    DateOnly? FechaOperacion = null,
    decimal? PorcentajeIrpf = null,
    string? Serie = null,
    int? DiasVencimiento = null,
    bool RecargoEquivalencia = false,
    Guid? FormaPagoId = null,
    Guid? ActividadNegocioId = null,
    Guid? CentroCosteId = null,
    IReadOnlyList<CargoComando>? Cargos = null,
    string? Referencia = null,
    string? Observaciones = null,
    Guid? ComercialId = null,
    Guid? AlmacenId = null,
    string? DireccionEnvio = null,
    string? Incoterm = null,
    Guid? TransportistaId = null,
    PortesFactura? Portes = null,
    decimal? DescuentoProntoPago = null,
    bool OmitirCargosDefecto = false)
{
    /// <summary>Cuándo se cobra, si se elige a mano: entre todos suman la factura. Null o vacío = como diga la forma de pago.</summary>
    public IReadOnlyList<VencimientoComando>? Vencimientos { get; init; }

    /// <summary>En qué cuenta de la empresa se le pide que ingrese. Null = la que le toque.</summary>
    public CuentaCobroComando? CuentaCobro { get; init; }

    /// <summary>No se le dice ninguna cuenta.</summary>
    public bool SinCuentaCobro { get; init; }

    /// <summary>Lo que anota la oficina: no se imprime.</summary>
    public string? NotasInternas { get; init; }

    /// <summary>El periodo que se factura, con sus dos días incluidos: el mes de una cuota, el trimestre de un alquiler… Null = ninguno en particular.</summary>
    public DateOnly? PeriodoDesde { get; init; }

    public DateOnly? PeriodoHasta { get; init; }

    /// <summary>Los pedidos, presupuestos y albaranes de los que sale algo cuyos cargos de importe fijo se cobrarán en otra factura.</summary>
    public IReadOnlyList<Guid>? SinCargosFijosDe { get; init; }

    /// <summary>El total que se ha enseñado antes de emitirla, en su moneda. Si ya no saldría ese, no se emite.</summary>
    public decimal? TotalPrevisto { get; init; }

    /// <summary>En qué moneda van sus precios, con el código ISO 4217. Null = la de los documentos de los que sale o, si no sale de ninguno, la del cliente.</summary>
    public string? Divisa { get; init; }

    /// <summary>Las unidades que se dan por un euro, si se ha acordado con el cliente. Null = el que se acordara en esos documentos o el del día de la operación; cero = el de ese día.</summary>
    public decimal? Cambio { get; init; }

    internal MonedaPedida Moneda => new(Divisa, Cambio);
}

/// <summary>
/// Caso de uso estrella: emitir una factura. Compone cliente (Terceros), productos/impuestos
/// (Catálogo) y numeración correlativa (Organización). El número se asigna de forma atómica
/// <b>después</b> de validar todo, para minimizar el riesgo de huecos (invariante F1).
/// </summary>
public sealed class EmitirFactura
{
    private readonly IConsultaClientes _clientes;
    private readonly IConsultaProductos _productos;
    private readonly NumeracionFacturas _numeracion;
    private readonly IRepositorioFacturas _facturas;
    private readonly IConsultaEmpresas _empresas;
    private readonly IUnidadDeTrabajoFacturacion _unidadDeTrabajo;
    private readonly IStockVentas _stock;
    private readonly EncolarSalida _encolarSalida;
    private readonly DespacharSalida _despacharSalida;
    private readonly IConsultaFormasPago _formasPago;
    private readonly IPagosAutomaticos _pagos;
    private readonly ControlRiesgoVenta _controlRiesgo;
    private readonly IResolverIvaEmpresa _resolverIva;
    private readonly AlxorCore.Nucleo.Aplicacion.ICondicionesTerceros _condicionesTerceros;
    private readonly CuentasDeCobro _cuentasDeCobro;
    private readonly LineasDeVenta _lineasDeVenta;
    private readonly MonedasDeVenta _monedas;
    private readonly PlasticoEnVentas _plastico;
    private readonly IRepositorioComerciales _comerciales;
    private readonly AlxorCore.Catalogo.Aplicacion.IConsultaFamilias? _familias;
    private readonly IRepositorioTransportistas _transportistas;
    private readonly PropuestaTransportista _propuestaTransportista;
    private readonly AlxorCore.Nucleo.Aplicacion.IConsultaAlmacenes _almacenes;
    private readonly IControlBloqueoDocumentos _control;
    private readonly CargosDeVenta _cargos;
    private readonly AlxorCore.Nucleo.Aplicacion.IFlujoAprobaciones _aprobaciones;
    private readonly IRepositorioSolicitudFactura _solicitudesFactura;
    private readonly IIvaPorClase _ivaPorClase;
    private readonly ControlBloqueosTercero _bloqueos;
    private readonly IAvisosPeticion _avisos;
    private readonly IReloj _reloj;

    /// <summary>Código de tipo de documento usado en las reglas de aprobación de facturas de venta.</summary>
    public const string TipoDocumentoAprobacion = "Factura";

    private readonly AlxorCore.Nucleo.Aplicacion.ImputacionCentros? _centros;
    private readonly TraduccionDocumentos? _traduccion;

    public EmitirFactura(
        IConsultaClientes clientes,
        IConsultaProductos productos,
        NumeracionFacturas numeracion,
        IRepositorioFacturas facturas,
        IConsultaEmpresas empresas,
        IUnidadDeTrabajoFacturacion unidadDeTrabajo,
        IStockVentas stock,
        EncolarSalida encolarSalida,
        DespacharSalida despacharSalida,
        IConsultaFormasPago formasPago,
        IPagosAutomaticos pagos,
        ControlRiesgoVenta controlRiesgo,
        IResolverIvaEmpresa resolverIva,
        AlxorCore.Nucleo.Aplicacion.ICondicionesTerceros condicionesTerceros,
        CuentasDeCobro cuentasDeCobro,
        LineasDeVenta lineasDeVenta,
        MonedasDeVenta monedas,
        PlasticoEnVentas plastico,
        IRepositorioComerciales comerciales,
        IRepositorioTransportistas transportistas,
        PropuestaTransportista propuestaTransportista,
        AlxorCore.Nucleo.Aplicacion.IConsultaAlmacenes almacenes,
        IControlBloqueoDocumentos control,
        CargosDeVenta cargos,
        AlxorCore.Nucleo.Aplicacion.IFlujoAprobaciones aprobaciones,
        IRepositorioSolicitudFactura solicitudesFactura,
        IIvaPorClase ivaPorClase,
        ControlBloqueosTercero bloqueos,
        IAvisosPeticion avisos,
        IReloj reloj,
        AlxorCore.Catalogo.Aplicacion.IConsultaFamilias? familias = null,
        AlxorCore.Nucleo.Aplicacion.ImputacionCentros? centros = null,
        TraduccionDocumentos? traduccion = null)
    {
        _traduccion = traduccion;
        _centros = centros;
        _familias = familias;
        _ivaPorClase = ivaPorClase;
        _bloqueos = bloqueos;
        _avisos = avisos;
        _control = control;
        _cargos = cargos;
        _aprobaciones = aprobaciones;
        _solicitudesFactura = solicitudesFactura;
        _resolverIva = resolverIva;
        _condicionesTerceros = condicionesTerceros;
        _cuentasDeCobro = cuentasDeCobro;
        _lineasDeVenta = lineasDeVenta;
        _monedas = monedas;
        _plastico = plastico;
        _comerciales = comerciales;
        _transportistas = transportistas;
        _propuestaTransportista = propuestaTransportista;
        _almacenes = almacenes;
        _clientes = clientes;
        _productos = productos;
        _numeracion = numeracion;
        _facturas = facturas;
        _empresas = empresas;
        _unidadDeTrabajo = unidadDeTrabajo;
        _stock = stock;
        _encolarSalida = encolarSalida;
        _despacharSalida = despacharSalida;
        _formasPago = formasPago;
        _pagos = pagos;
        _controlRiesgo = controlRiesgo;
        _reloj = reloj;
    }

    /// <summary>
    /// Calcula la fecha de vencimiento: <paramref name="fechaEmision"/> + <paramref name="dias"/>, y si
    /// hay <paramref name="diaFijo"/> (1-31) la traslada a ese día del mes (el de ese mes si aún no ha
    /// pasado, o el del mes siguiente), ajustando los meses más cortos. Habitual en domiciliaciones.
    /// </summary>
    public static DateOnly CalcularVencimiento(DateOnly fechaEmision, int dias, int diaFijo) =>
        CalcularVencimiento(fechaEmision, dias, diaFijo is >= 1 and <= 31 ? [diaFijo] : null);

    /// <summary>
    /// Fecha de vencimiento: <paramref name="fechaEmision"/> + <paramref name="dias"/>, llevada al siguiente de
    /// los <paramref name="diasPago"/> del mes (el mismo día si lo es; si ya pasaron todos, el primero del mes
    /// siguiente). Sin días de pago, la fecha queda tal cual.
    /// </summary>
    public static DateOnly CalcularVencimiento(DateOnly fechaEmision, int dias, IReadOnlyCollection<int>? diasPago) =>
        CalendarioVencimientos.AjustarADiasPago(fechaEmision.AddDays(Math.Max(0, dias)), diasPago);

    /// <summary>
    /// Método con el que se registra el cobro o pago automático de una forma «ya pagada»: el medio de la forma
    /// (efectivo, tarjeta…), para que el cierre de caja lo desglose; sin medio, «Contado».
    /// </summary>
    public static string MetodoPagoAutomatico(FormaPagoDto? forma) =>
        forma is null || forma.Medio == MedioPago.NoIndicado ? "Contado" : MediosPago.Etiqueta(forma.Medio);

    public Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, EmitirFacturaComando comando, CancellationToken ct = default)
        => EjecutarAsync(empresaId, comando, Guid.Empty, ct);

    /// <summary>
    /// Emite una factura. Si la emisión la inicia un usuario (<paramref name="solicitanteUsuarioId"/> no
    /// vacío) y el total supera el umbral de aprobación configurado, la factura <b>no se emite</b>: una
    /// factura es inmutable al sellarse con VeriFactu, así que se guarda la petición y se abre una
    /// solicitud; al aprobarla se emite de verdad. Los flujos internos (ciclo de venta, recurrentes,
    /// facturar proyecto) pasan <c>Guid.Empty</c> y no pasan por el control.
    /// </summary>
    public Task<Resultado<FacturaDto>> EjecutarAsync(Guid empresaId, EmitirFacturaComando comando, Guid solicitanteUsuarioId, CancellationToken ct = default)
        => EmitirAsync(empresaId, comando, solicitanteUsuarioId, null, ct);

    /// <summary>Factura un pedido sin entregar: la mercancía sale con la factura.</summary>
    internal Task<Resultado<FacturaDto>> DePedidoAsync(Guid empresaId, EmitirFacturaComando comando, PedidoVenta pedido, IReadOnlyList<CargoAparte> cargos, Func<Factura, Resultado> alGuardar, CancellationToken ct = default)
        => EmitirAsync(empresaId, comando, Guid.Empty, new OrigenFactura(0m, alGuardar, pedido.Id, Cargos: cargos) { Vienen = [pedido] }, ct);

    /// <summary>Factura lo entregado con albaranes.</summary>
    internal Task<Resultado<FacturaDto>> DeAlbaranesAsync(Guid empresaId, EmitirFacturaComando comando, OrigenFactura origen, CancellationToken ct = default)
        => EmitirAsync(empresaId, comando, Guid.Empty, origen, ct);

    /// <summary>Emite la que toca de una factura periódica: lo que se anota en ella se guarda a la vez.</summary>
    internal Task<Resultado<FacturaDto>> DePeriodicaAsync(Guid empresaId, EmitirFacturaComando comando, Func<Factura, Resultado> alGuardar, CancellationToken ct = default)
        => EmitirAsync(empresaId, comando, Guid.Empty, new OrigenFactura(0m, alGuardar), ct);

    /// <summary>Emite la factura que ha escrito alguien con líneas de otros documentos.</summary>
    /// <param name="solicitanteUsuarioId">Vacío si ya se ha aprobado.</param>
    internal Task<Resultado<FacturaDto>> DeDocumentosAsync(Guid empresaId, EmitirFacturaComando comando, Guid solicitanteUsuarioId, OrigenFactura origen, CancellationToken ct = default)
        => EmitirAsync(empresaId, comando, solicitanteUsuarioId, origen, ct);

    /// <summary>Emite la factura completa que pide un cliente en el mostrador, en vez del ticket.</summary>
    internal Task<Resultado<FacturaDto>> EnMostradorAsync(Guid empresaId, EmitirFacturaComando comando, Guid usuarioId, OrigenFactura origen, CancellationToken ct = default)
        => EmitirAsync(empresaId, comando, usuarioId, origen, ct);

    /// <summary>Calcula esa factura sin numerarla ni guardar nada.</summary>
    internal async Task<Resultado<(Factura Factura, string Serie, IReadOnlyList<string> Avisos)>> PreverEnMostradorAsync(Guid empresaId, EmitirFacturaComando comando, Guid usuarioId, OrigenFactura origen,
        CancellationToken ct = default)
    {
        var preparada = await PrepararAsync(empresaId, comando, usuarioId, origen, ct).ConfigureAwait(false);
        var provisional = preparada.EsFallo ? Resultado.Fallo<Factura>(preparada.Error) : preparada.Valor.Provisional(empresaId, _reloj);
        return provisional.EsFallo ? Resultado.Fallo<(Factura, string, IReadOnlyList<string>)>(provisional.Error)
            : Resultado.Ok<(Factura, string, IReadOnlyList<string>)>((provisional.Valor, preparada.Valor.Serie.Prefijo, new[] { AvisoIva(provisional.Valor), AvisoSinNif(provisional.Valor) }.OfType<string>().ToList()));
    }

    /// <summary>Factura un presupuesto que se acepta: la mercancía sale con la factura.</summary>
    internal Task<Resultado<FacturaDto>> DePresupuestoAsync(Guid empresaId, EmitirFacturaComando comando, Presupuesto presupuesto, CancellationToken ct = default)
        => EmitirAsync(empresaId, comando, Guid.Empty, new OrigenFactura(0m, f =>
        {
            f.VieneDePresupuesto(presupuesto.Id);
            return presupuesto.MarcarAceptado(f.Id);
        }) { Vienen = [presupuesto] }, ct);

    /// <summary>Calcula la factura de unos albaranes con las mismas comprobaciones que al emitirla, sin numerarla ni guardar nada.</summary>
    internal async Task<Resultado<FacturaPrevista>> PreverAsync(Guid empresaId, EmitirFacturaComando comando, OrigenFactura origen, CancellationToken ct = default)
    {
        var preparada = await PrepararAsync(empresaId, comando, Guid.Empty, origen, ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<FacturaPrevista>(preparada.Error);
        }

        var p = preparada.Valor;
        var provisional = p.Provisional(empresaId, _reloj);
        if (provisional.EsFallo)
        {
            return Resultado.Fallo<FacturaPrevista>(provisional.Error);
        }

        var f = provisional.Valor;
        var riesgo = await ComprobarRiesgoAsync(empresaId, p, f.Total, origen, ct).ConfigureAwait(false);
        if (riesgo.EsFallo)
        {
            return Resultado.Fallo<FacturaPrevista>(riesgo.Error);
        }

        var cobro = riesgo.Valor.Cobro;
        return cobro.GenerarVencimientos(f) is { EsFallo: true } noVencen ? Resultado.Fallo<FacturaPrevista>(noVencen.Error)
            : Resultado.Ok(new FacturaPrevista(p.Serie.Prefijo, f.BaseImponible, f.CuotaIva, f.RecargoTotal, f.RetencionIrpf, f.Total, cobro.FormaPagoNombre, Vencimientos(f), riesgo.Valor.Aviso, AvisoIva(f),
                f.Divisa, f.TotalDivisa, AvisoSinNif(f)) { Suplidos = f.TotalSuplidos });
    }

    /// <summary>Calcula la factura que alguien está escribiendo, con las mismas comprobaciones que al emitirla, sin numerarla ni guardar nada.</summary>
    internal async Task<Resultado<FacturaNuevaPrevista>> PreverNuevaAsync(Guid empresaId, EmitirFacturaComando comando, Guid solicitanteUsuarioId, OrigenFactura? origen, CancellationToken ct = default)
    {
        var preparada = await PrepararAsync(empresaId, comando, solicitanteUsuarioId, origen, ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<FacturaNuevaPrevista>(preparada.Error);
        }

        var p = preparada.Valor;
        var provisional = p.Provisional(empresaId, _reloj);
        if (provisional.EsFallo)
        {
            return Resultado.Fallo<FacturaNuevaPrevista>(provisional.Error);
        }

        // Pasarse del límite de riesgo no impide ver lo que suma: lo mismo se emite con permiso para forzarlo.
        var f = provisional.Valor;
        var riesgo = await ComprobarRiesgoAsync(empresaId, p, f.Total, origen, ct).ConfigureAwait(false);
        var cobro = riesgo.EsCorrecto ? riesgo.Valor.Cobro : p.Cobro;
        if (cobro.GenerarVencimientos(f) is { EsFallo: true } noVencen)
        {
            return Resultado.Fallo<FacturaNuevaPrevista>(noVencen.Error);
        }

        var avisos = new[] { riesgo.EsCorrecto ? riesgo.Valor.Aviso : null, AvisoIva(f), AvisoSinNif(f), await _numeracion.AvisoAsync(empresaId, p.Serie, f.FechaEmision, ct).ConfigureAwait(false) }
            .OfType<string>().ToList();
        var (escritas, vista) = (p.Escritas.Select((id, i) => (id, Puesto: i + 1)).ToDictionary(l => l.id, l => l.Puesto), FacturaDto.Desde(f).EnSuMoneda());
        return Resultado.Ok(new FacturaNuevaPrevista(p.Serie.Prefijo, f.FechaEmision, f.FechaOperacion, vista.Lineas.Where(l => escritas.ContainsKey(l.Id)).Sum(l => l.Base), vista.BaseImponible, vista.CuotaIva, vista.RecargoTotal, f.PorcentajeIrpf,
            vista.RetencionIrpf, vista.Total, vista.Impuestos, vista.Lineas.Where(l => !escritas.ContainsKey(l.Id)).Select(l => new LineaAnadida(l.Descripcion, l.Cantidad, l.PrecioUnitario, l.Base, l.CodigoIva, l.PorcentajeIva)
            {
                DeLinea = l.CargoDeLineaId is { } suya ? escritas[suya] : null,
                DeSuDocumento = p.DeDocumentos.Contains(l.Id),
            }).ToList(), cobro.FormaPagoNombre,
            vista.Vencimientos ?? [], CuentaCobroDto.De(await CuentaCobroAsync(empresaId, p, cobro, ct).ConfigureAwait(false)), p.MencionFiscal, riesgo.EsFallo ? riesgo.Error.Mensaje : null,
            solicitanteUsuarioId != Guid.Empty && await _aprobaciones.RequiereAprobacionAsync(empresaId, TipoDocumentoAprobacion, f.Total, ct).ConfigureAwait(false), avisos)
        {
            Divisa = f.Divisa,
            Cambio = f.Moneda.PorEuro,
            CambioPactado = f.CambioPactado,
            EnEuros = f.Moneda.EsEuro ? null : f.Importes,
            Suplidos = vista.Suplidos,
        });
    }

    private static List<VencimientoFacturaDto> Vencimientos(Factura f) => f.Vencimientos.OrderBy(v => v.Numero).Select(VencimientoFacturaDto.De).ToList();

    /// <summary>En qué cuenta se le pide que ingrese: la elegida o la que le toque según cómo pague.</summary>
    private async Task<CuentaDeCobro?> CuentaCobroAsync(Guid empresaId, FacturaPreparada p, CobroFactura cobro, CancellationToken ct) =>
        p.Comando.SinCuentaCobro ? null : p.CuentaElegida ?? await _cuentasDeCobro.ParaAsync(empresaId, FormaDe(p, cobro), p.CuentaCobroId, ct).ConfigureAwait(false);

    /// <summary>La forma de pago con la que se cobra. Null si el riesgo obliga a cobrarla al contado.</summary>
    private static FormaPagoDto? FormaDe(FacturaPreparada p, CobroFactura cobro) => cobro.FormaPagoNombre == p.FormaPago?.Nombre ? p.FormaPago : null;

    private string? AvisoIva(Factura f)
    {
        var igic = f.Lineas.Where(l => Impuesto.EsIgic(l.CodigoIva)).Sum(l => l.CuotaIva);
        return DevengoIva.AvisoFueraDePlazo(f.FechaDevengo, f.CuotaIva - igic, igic, _reloj.Hoy);
    }

    /// <summary>Una factura completa lleva el NIF de quien la recibe (Reglamento de facturación, art. 6.1.d).</summary>
    private static string? AvisoSinNif(Factura f) =>
        string.IsNullOrWhiteSpace(f.ClienteNif) ? $"«{f.ClienteNombre}» no tiene NIF en su ficha, obligatorio en la factura." : null;

    /// <summary>Cuándo y cómo se cobra.</summary>
    /// <param name="Elegidos">Los vencimientos que se han puesto a mano. Null = los que salen de los plazos.</param>
    private sealed record CobroFactura(PlazosPago Plazos, string? FormaPagoNombre, IReadOnlyList<NuevoVencimiento>? Elegidos = null)
    {
        public Resultado GenerarVencimientos(Factura f)
        {
            f.GenerarVencimientos(Plazos.GeneraVencimiento, Plazos.DiasPrimerPlazo, Plazos.NumeroPlazos, Plazos.DiasEntrePlazos, Plazos.DiasPago, Plazos.FinDeMes, Plazos.Tramos);
            return Elegidos is null ? Resultado.Ok() : f.CambiarVencimientos(Elegidos, []);
        }
    }

    /// <summary>Una factura con todo resuelto y comprobado, a falta de su número.</summary>
    private sealed record FacturaPreparada(EmitirFacturaComando Comando, ClienteDto Cliente, AlxorCore.Terceros.Dominio.Comercial? Comercial, ClienteFacturado Facturado,
        List<NuevaLinea> Lineas, IReadOnlyList<(decimal PrecioUnitario, decimal PorcentajeDescuento)> Precios, IReadOnlyList<CargoComando> Cargos, decimal ProntoPago, string? MencionPlastico, string? MencionFiscal,
        DateOnly FechaEmision, DateOnly FechaOperacion, decimal PorcentajeIrpf, NumeracionSerie Serie, FormaPagoDto? FormaPago, CobroFactura Cobro, Guid? CuentaCobroId, CuentaDeCobro? CuentaElegida, Transportista? Transportista,
        bool EntregaIntracomunitaria, MonedaDocumento Moneda, IReadOnlyList<NuevoSuplido> Suplidos, IReadOnlyList<Guid> Escritas, IReadOnlySet<Guid> DeDocumentos)
    {
        /// <summary>La factura con el número 0: para saber lo que suma antes de pedir el suyo.</summary>
        public Resultado<Factura> Provisional(Guid empresaId, IReloj reloj) => ConNumero(empresaId, new NumeroFactura(Serie.Prefijo, Serie.Ejercicio, 0), Cobro, reloj);

        public Resultado<Factura> ConNumero(Guid empresaId, NumeroFactura numero, CobroFactura cobro, IReloj reloj, Guid? id = null) =>
            Factura.Emitir(empresaId, numero, FechaEmision, FechaOperacion, Facturado, Lineas, PorcentajeIrpf, reloj, cobro.Plazos.UltimoVencimiento(FechaEmision), EntregaIntracomunitaria, Moneda, id, Suplidos);
    }

    /// <summary>
    /// Control de riesgo del cliente. Lo que sale de un pedido o de un albarán no cuenta en el riesgo: lo que se factura deja de estar pendiente de
    /// facturar para pasar a estar pendiente de cobro.
    /// </summary>
    private async Task<Resultado<(string? Aviso, CobroFactura Cobro)>> ComprobarRiesgoAsync(Guid empresaId, FacturaPreparada p, decimal total, OrigenFactura? origen, CancellationToken ct)
    {
        // Lo que se paga en el mostrador no se debe: solo cuenta lo que quede pendiente.
        if (origen?.Mostrador is { } alDarla && (total = alDarla.Pendiente(total)) <= 0m)
        {
            return Resultado.Ok<(string?, CobroFactura)>((null, new CobroFactura(PlazosPago.Contado, alDarla.Metodos)));
        }

        if (p.Cliente.LimiteRiesgo is not > 0m)
        {
            return Resultado.Ok<(string?, CobroFactura)>((null, p.Cobro));
        }

        var decision = await _controlRiesgo.ComprobarAsync(empresaId, p.Cliente.Id, p.Cliente.LimiteRiesgo, total, origen?.PedidoId, DocumentoRiesgo.Factura, origen?.YaContado ?? 0m, origen?.YaPedido ?? 0m, ct: ct)
            .ConfigureAwait(false);
        if (decision.EsFallo)
        {
            return Resultado.Fallo<(string?, CobroFactura)>(decision.Error);
        }

        if (decision.Valor.ForzarContado && origen?.Mostrador is not null)
        {
            return Resultado.Fallo<(string?, CobroFactura)>(EmitirTicket.HayQueCobrarlo(p.Cliente.Nombre, total));
        }

        // Se emite, pero puede forzarse el cobro al contado: un único vencimiento en la fecha de emisión.
        return Resultado.Ok<(string?, CobroFactura)>((decision.Valor.Aviso, decision.Valor.ForzarContado
            ? new CobroFactura(PlazosPago.Contado, "Contado (límite de riesgo superado)")
            : p.Cobro));
    }

    // Lo que viene de un pedido o de un albarán ya se comprobó al hacerlo: que después se haya dado de baja el cliente, un artículo, el comercial o el
    // transportista, o se haya bloqueado el almacén, no impide facturar lo que ya se sirvió.
    private async Task<Resultado<FacturaPreparada>> PrepararAsync(Guid empresaId, EmitirFacturaComando comando, Guid solicitanteUsuarioId, OrigenFactura? origen, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(comando);
        comando = comando with
        {
            Lineas = PlasticoEnVentas.SinImpuesto(comando.Lineas ?? []),
            AlmacenId = comando.AlmacenId == Guid.Empty ? null : comando.AlmacenId,
            CentroCosteId = comando.CentroCosteId == Guid.Empty ? null : comando.CentroCosteId,
        };
        if (comando.Lineas.Count == 0)
        {
            return Resultado.Fallo<FacturaPreparada>(Error.Validacion("factura.sin_lineas", "La factura debe tener al menos una línea."));
        }

        if (Factura.ComprobarPeriodo(comando.PeriodoDesde, comando.PeriodoHasta) is { } periodoNoValido)
        {
            return Resultado.Fallo<FacturaPreparada>(periodoNoValido);
        }

        var cliente = await _clientes.ObtenerAsync(comando.ClienteId, ct).ConfigureAwait(false);
        if (cliente is null)
        {
            return Resultado.Fallo<FacturaPreparada>(Error.NoEncontrado("cliente.no_encontrado", "El cliente no existe."));
        }

        // Dado de baja: no se le vende nada nuevo, pero lo ya pedido o entregado se le puede facturar.
        var todoVendido = comando.Lineas.All(l => l.YaVendida);
        if (!cliente.Activo && !todoVendido)
        {
            return Resultado.Fallo<FacturaPreparada>(TerceroDeBaja.Cliente(cliente.Nombre));
        }

        // Igual con los artículos: en una factura nueva solo los que se venden y no están de baja.
        if (await AlxorCore.Catalogo.Aplicacion.ArticuloEnDocumento.ComprobarVentaAsync(_productos, comando.Lineas.Where(l => !l.YaVendida).Select(l => l.ProductoId), ct).ConfigureAwait(false) is { } articulo)
        {
            return Resultado.Fallo<FacturaPreparada>(articulo);
        }

        if (cliente.EsPotencial)
        {
            return Resultado.Fallo<FacturaPreparada>(CondicionesVentaCliente.ErrorPotencial(cliente));
        }

        // El centro que elige quien factura ha de existir y estar activo. El de un pedido o el de una factura que ya se
        // aprobó se comprobó en su momento.
        if (_centros is not null && solicitanteUsuarioId != Guid.Empty && !(comando.CentroCosteId is { } centro && origen?.EsSuyo(centro) == true)
            && await _centros.ComprobarAsync(empresaId, comando.CentroCosteId, ct: ct).ConfigureAwait(false) is { } centroNoValido)
        {
            return Resultado.Fallo<FacturaPreparada>(centroNoValido);
        }

        // La fecha de emisión se necesita ya para resolver el precio de tarifa (su vigencia).
        var hoy = _reloj.Hoy;
        var fechaEmision = comando.FechaEmision ?? hoy;

        // Cliente bloqueado para facturas (o para ventas) en esa fecha: también la de un pedido o recurrente.
        if (await _bloqueos.ClienteAsync(cliente, ProcesoBloqueado.FacturasVenta, fechaEmision, ct).ConfigureAwait(false) is { } bloqueo)
        {
            return Resultado.Fallo<FacturaPreparada>(bloqueo);
        }

        // Cierre de periodo: no se emiten facturas con fecha dentro de un periodo bloqueado.
        if (await _control.NoAdmiteAsync(empresaId, TipoDocumento.Factura, fechaEmision, "factura", ct).ConfigureAwait(false) is { } cerrado)
        {
            return Resultado.Fallo<FacturaPreparada>(cerrado);
        }

        // Comercial de la venta: el indicado en el comando o, por defecto, el comercial habitual del cliente; si el id
        // no corresponde a un comercial, la factura queda sin él. Un comercial de baja no se pone en una venta nueva:
        // el habitual del cliente se omite y uno indicado se rechaza, salvo al facturar un pedido que se hizo con él.
        AlxorCore.Terceros.Dominio.Comercial? comercial = null;
        if ((comando.ComercialId ?? cliente.ComercialId) is { } cmid)
        {
            comercial = await _comerciales.ObtenerPorIdAsync(cmid, ct).ConfigureAwait(false);
            if (comercial is { Activo: false } && origen?.EsSuyo(comercial.Id) != true)
            {
                if (comando.ComercialId is not null)
                {
                    return Resultado.Fallo<FacturaPreparada>(Error.Validacion("factura.comercial_de_baja", $"El comercial «{comercial.Nombre}» está de baja: selecciona otro o déjala sin comercial."));
                }

                comercial = null;
            }
        }

        // Recargo de equivalencia: lo fija la ficha del cliente (régimen del comerciante minorista), no
        // quien emite. Así lo heredan todos los caminos que facturan (pedido, albarán, presupuesto,
        // recurrente, proyecto) aunque no lo indiquen; el comando solo puede añadirlo.
        var recargoEquivalencia = comando.RecargoEquivalencia || cliente.RecargoEquivalencia;

        // Régimen de IVA de la ficha (intracomunitario, exportación, exento, ISP): fija el IVA de las
        // líneas sujetas, de los cargos y del abono por pronto pago, venga la factura de donde venga.
        var regimen = await RegimenIvaVenta.ResolverAsync(empresaId, cliente, _ivaPorClase, ct).ConfigureAwait(false);
        if (regimen.EsFallo)
        {
            return Resultado.Fallo<FacturaPreparada>(regimen.Error);
        }

        var ivaRegimen = regimen.Valor;
        // En qué moneda se le factura. El cambio es el del día en que se devenga, que es con el que se declara.
        var fechaOperacion = comando.FechaOperacion ?? fechaEmision;
        var enQue = await _monedas.ResolverAsync(DocumentoConCabecera.Factura, empresaId, comando.Moneda, cliente, fechaOperacion, null, origen?.Vienen ?? [], ct).ConfigureAwait(false);
        if (enQue.EsFallo)
        {
            return Resultado.Fallo<FacturaPreparada>(enQue.Error);
        }

        var moneda = enQue.Valor;

        // Quien la escribe no puede cambiar un precio que la tarifa deja fijo; lo que viene de un pedido, un presupuesto, un
        // proyecto o una periódica lleva el precio que se acordó.
        var venta = _lineasDeVenta.Venta(cliente.Id, fechaEmision, aMano: solicitanteUsuarioId != Guid.Empty, moneda, origen?.Acordados);
        var resolucion = await _lineasDeVenta.ResolverAsync(empresaId, comando.Lineas, venta, ivaRegimen, recargoEquivalencia, preciosConIvaIncluido: origen?.Mostrador is not null, ct: ct).ConfigureAwait(false);
        if (resolucion.EsFallo)
        {
            return Resultado.Fallo<FacturaPreparada>(resolucion.Error);
        }

        var precios = resolucion.Valor.ConvertAll(l => (l.PrecioUnitario, l.PorcentajeDescuento));

        // Los cargos y abonos que se indican y los que la empresa aplica siempre, salvo que se omitan. Los que entran en el precio van dentro de cada línea.
        var puestos = await _cargos.PonerAsync(empresaId, cliente, resolucion.Valor, comando.Lineas.Select(l => l is { Origen: null, Instantanea: null }).ToList(), comando.Cargos, !comando.OmitirCargosDefecto, esFactura: true,
            ivaRegimen, moneda, ct).ConfigureAwait(false);
        if (puestos.EsFallo)
        {
            return Resultado.Fallo<FacturaPreparada>(puestos.Error);
        }

        var lineas = puestos.Valor.Lineas;
        var escritas = lineas.ConvertAll(l => l.Id!.Value);

        // Los que van aparte: primero los de los documentos que se facturan, que ya vienen calculados sobre lo suyo.
        var paraCargos = lineas.ConvertAll(l => CargosDeVenta.ParaCargos(l));
        var aparte = new List<CargoAparte>(origen?.Cargos ?? []);
        aparte.AddRange(CalculoCargos.Aparte(puestos.Valor.Cargos.Select(c => c.Datos).ToList(), paraCargos, yaCobrado: aparte.Where(c => !c.EsSuplido).Sum(c => c.Importe)));

        // Lo que se ha pagado por cuenta del cliente no es de la venta: ni es una línea ni entra en la base.
        var suplidos = aparte.Where(c => c.EsSuplido).Select(NuevoSuplido.De).ToList();
        aparte.RemoveAll(c => c.EsSuplido);

        // El descuento por pronto pago, sobre lo que suman las líneas y con el IVA de la primera.
        var prontoPago = Math.Clamp(comando.DescuentoProntoPago ?? cliente.DescuentoProntoPago, 0m, 100m);
        if (prontoPago > 0m && lineas.Count > 0)
        {
            aparte.AddRange(CalculoCargos.Aparte([new DatosCargo($"Descuento por pronto pago ({prontoPago.EnEspanol()}%)", prontoPago, lineas[0].CodigoIva, CalculoCargo.Porcentaje, EsAbono: true)], paraCargos));
        }

        // Cada uno es una línea más, con su propio IVA: el de una línea, detrás de ella; los demás, al final.
        aparte.RemoveAll(c => c.Importe == 0m);
        var cuantosDeDocumentos = origen?.Cargos?.Count(c => !c.EsSuplido && c.Importe != 0m) ?? 0;
        var deDocumentos = new HashSet<Guid>();
        var lineasDeCargos = aparte.ConvertAll(c => CargosDeVenta.ComoLinea(c, lineas));
        if (lineasDeCargos.Count > 0)
        {
            var resCargos = await ResolucionLineasFactura.ResolverAsync(lineasDeCargos, _productos, ct, recargoEquivalencia, empresaId, _resolverIva, ivaRegimen: ivaRegimen).ConfigureAwait(false);
            if (resCargos.EsFallo)
            {
                return Resultado.Fallo<FacturaPreparada>(resCargos.Error);
            }

            var puestas = resCargos.Valor.Zip(aparte, (nl, c) => nl with { Id = Guid.NewGuid(), PermiteImporteNegativo = true, Cargo = c.Cargo.Detalle, Calculo = c.Cargo.Calculo, CargoDeLineaId = c.Cargo.LineaId }).ToList();
            deDocumentos.UnionWith(puestas.Take(cuantosDeDocumentos).Select(l => l.Id!.Value));
            var deCargos = puestas.ToLookup(l => l.CargoDeLineaId);
            lineas = [.. lineas.SelectMany(l => deCargos[l.Id].Prepend(l)), .. deCargos[null]];
        }

        // El impuesto de los envases de plástico, tras los cargos y descuentos: no se rebaja con ellos.
        // En el mostrador va dentro del precio, como en un ticket.
        var conPlastico = await _plastico.EnFacturaAsync(empresaId, lineas, cliente, fechaEmision, aparte: origen?.Mostrador is null ? null : false, ct: ct).ConfigureAwait(false);
        lineas = conPlastico.Lineas;

        var mencionFiscal = await ResolucionLineasFactura.MencionFiscalAsync(empresaId, lineas, _resolverIva, ct).ConfigureAwait(false);
        // Forma de pago: la indicada, la de las condiciones del cliente en esta empresa, o su habitual.
        // Las condiciones por empresa (overlay de Terceros) también aportan el plazo y los días de pago del
        // mes. Determina el vencimiento y si el cobro se registra en el acto («ya pagado»).
        var condiciones = await _condicionesTerceros.ClienteAsync(empresaId, cliente.Id, ct).ConfigureAwait(false);
        var formaElegida = comando.FormaPagoId == Guid.Empty ? null : comando.FormaPagoId;
        var formaPagoId = formaElegida ?? condiciones?.FormaPagoId ?? cliente.FormaPagoDefectoId;
        FormaPagoDto? formaPago = formaPagoId is { } fpid
            ? await _formasPago.ObtenerAsync(fpid, ct).ConfigureAwait(false)
            : null;
        // Una forma de pago solo para pagos a proveedores no se puede indicar en una factura emitida; si viene de la
        // ficha o de las condiciones del cliente (cambió después), se ignora y la factura queda sin forma.
        if (formaPago is not null && !MediosPago.ValeParaCobros(formaPago.Uso))
        {
            if (formaElegida is not null)
            {
                return Resultado.Fallo<FacturaPreparada>(Error.Validacion("forma_pago.uso_incompatible",
                    $"La forma de pago «{formaPago.Nombre}» es solo para pagos a proveedores; selecciona una de cobro."));
            }

            formaPago = null;
        }

        if (formaPago is { Activo: false } && formaElegida is not null && solicitanteUsuarioId != Guid.Empty && origen?.EsSuyo(formaPago.Id) != true)
        {
            return Resultado.Fallo<FacturaPreparada>(Error.Validacion("forma_pago.de_baja", $"La forma de pago «{formaPago.Nombre}» está de baja: selecciona otra o deja la del cliente."));
        }

        // Plazos (los mismos que en los gastos, ver PlazosPago.Resolver): días, plazos y separación de la forma
        // de pago; sin forma, los días de las condiciones o los del comando. Los días de pago del cliente en
        // esta empresa mandan sobre el día fijo de la forma; una forma al contado no se mueve. Cada plazo de la
        // cartera multiplazo se lleva a los mismos días de pago.
        // Los vencimientos puestos a mano sustituyen a los que salgan de ahí; si la factura ha esperado a que se apruebe, los que ya han pasado son el día en que se emite.
        var elegidos = comando.Vencimientos is { Count: > 0 } aMano
            ? aMano.Select(v => new NuevoVencimiento(solicitanteUsuarioId == Guid.Empty && v.Fecha < fechaEmision ? fechaEmision : v.Fecha, v.Importe)).ToList() : null;
        var cobro = new CobroFactura(PlazosPago.Resolver(formaPago, condiciones, comando.DiasVencimiento ?? 0), formaPago?.Nombre, elegidos);
        var cuentaElegida = comando is { SinCuentaCobro: false, CuentaCobro: { } pedida } ? await _cuentasDeCobro.ElegidaAsync(empresaId, pedida.CuentaId, ct).ConfigureAwait(false) : null;
        if (comando is { SinCuentaCobro: false, CuentaCobro: not null } && cuentaElegida is null)
        {
            return Resultado.Fallo<FacturaPreparada>(GestionFacturas.CuentaNoValida());
        }

        var porcentajeIrpf = comando.PorcentajeIrpf ?? cliente.PorcentajeIrpfDefecto;

        // La actividad de negocio se hereda del cliente, salvo que se indique una en el comando
        // (el acceso del usuario a esa actividad lo valida la capa de API antes de llegar aquí).
        var clienteFacturado = new ClienteFacturado(
            cliente.Id, cliente.Nombre, cliente.NifEnDocumentos(),
            cliente.Calle, cliente.CodigoPostal, cliente.Poblacion, cliente.Provincia, cliente.Pais,
            comando.ActividadNegocioId ?? cliente.ActividadNegocioId);

        var serie = await _numeracion.SerieAsync(empresaId, TipoDocumento.Factura, fechaEmision, comando.Serie, cliente.Id, comando.CentroCosteId, ct).ConfigureAwait(false);
        if (serie.EsFallo)
        {
            return Resultado.Fallo<FacturaPreparada>(serie.Error);
        }

        // De qué almacén sale: el de lo que ya se pidió o se entregó vale aunque después se haya bloqueado.
        if (comando.AlmacenId is { } almacen && !(todoVendido && origen?.EsSuyo(almacen) == true)
            && await _almacenes.ParaServirAsync(almacen, ct).ConfigureAwait(false) is { EsFallo: true } noSirve)
        {
            return Resultado.Fallo<FacturaPreparada>(noSirve.Error);
        }

        // El transportista: el indicado o, si no se dice, el habitual del cliente o el de la ruta de su zona. Uno de baja no se elige para una venta nueva.
        var transportista = comando.TransportistaId is { } trid
            ? await _transportistas.ObtenerPorIdAsync(trid, ct).ConfigureAwait(false)
            : await _propuestaTransportista.ParaClienteAsync(cliente, ct).ConfigureAwait(false);
        if (comando.TransportistaId is not null && transportista is { Activo: false } && origen?.EsSuyo(transportista.Id) != true)
        {
            return Resultado.Fallo<FacturaPreparada>(Error.Validacion("factura.transportista_de_baja",
                $"El transportista «{transportista.Nombre}» está de baja: selecciona otro o deja la factura sin transportista."));
        }

        var intracomunitaria = await ResolucionLineasFactura.EsEntregaIntracomunitariaAsync(empresaId, lineas, _resolverIva, ct).ConfigureAwait(false);
        return Resultado.Ok(new FacturaPreparada(comando, cliente, comercial, clienteFacturado, lineas, precios, puestos.Valor.Cargos.Select(c => CargoComando.ConSuPuesto(c.Datos, escritas)).ToList(), prontoPago, conPlastico.Mencion, mencionFiscal,
            fechaEmision, fechaOperacion, porcentajeIrpf, serie.Valor, formaPago, cobro, condiciones?.CuentaBancariaEmpresaId, cuentaElegida, transportista, intracomunitaria, moneda, suplidos, escritas, deDocumentos));
    }

    /// <summary>Dónde está el cliente que lo ha recibido, si se factura a otro. Null si es el mismo o si son varios.</summary>
    private async Task<string?> DomicilioDelReceptorAsync(Factura factura, CancellationToken ct) =>
        factura.Lineas.Where(l => l.AlbaranId is not null || l.PedidoId is not null || l.PresupuestoId is not null).Select(l => l.EntregadoAId).Distinct().ToList() is [{ } id]
            && await _clientes.ObtenerAsync(id, ct).ConfigureAwait(false) is { } recibe
            && DomicilioEnLineas.De(recibe.Calle, recibe.CodigoPostal, recibe.Poblacion, recibe.Provincia, recibe.Pais) is { Count: > 0 } domicilio
            ? string.Join('\n', domicilio) : null;

    private async Task<Resultado<FacturaDto>> EmitirAsync(Guid empresaId, EmitirFacturaComando peticion, Guid solicitanteUsuarioId, OrigenFactura? origen, CancellationToken ct)
    {
        var preparada = await PrepararAsync(empresaId, peticion, solicitanteUsuarioId, origen, ct).ConfigureAwait(false);
        if (preparada.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(preparada.Error);
        }

        var p = preparada.Valor;
        var (comando, cliente, comercial, lineas, fechaEmision) = (p.Comando, p.Cliente, p.Comercial, p.Lineas, p.FechaEmision);

        // Control de aprobación por umbral (solo en emisiones iniciadas por un usuario). El total se
        // proyecta con una factura provisional (número 0) que se descarta. Si supera el umbral, NO se
        // emite: se guarda el comando y se abre una solicitud; al aprobarla se emitirá de verdad.
        var provisional = p.Provisional(empresaId, _reloj);
        if (provisional.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(provisional.Error);
        }

        var (total, aPagar) = (provisional.Valor.Total, provisional.Valor.TotalDocumento);
        if ((origen?.TotalPrevisto ?? comando.TotalPrevisto) is { } previsto && previsto != aPagar)
        {
            return Resultado.Fallo<FacturaDto>(Error.Conflicto("factura.total_distinto",
                $"El importe ha cambiado desde la preparación: de {p.Moneda.Formatear(previsto)} a {p.Moneda.Formatear(aPagar)}. Vuelve a prepararla."));
        }

        if (solicitanteUsuarioId != Guid.Empty && await _aprobaciones.RequiereAprobacionAsync(empresaId, TipoDocumentoAprobacion, total, ct).ConfigureAwait(false))
        {
            if (origen?.Mostrador is not null)
            {
                return Resultado.Fallo<FacturaDto>(Error.Conflicto("ticket.factura_con_aprobacion",
                    $"Una factura de {Redondeo.Formatear(total)} € requiere aprobación: créala en «Facturas» y cóbrala una vez aprobada."));
            }

            // Se guarda con los precios y los cargos de hoy: es lo que se aprueba, aunque al emitirla la tarifa haya cambiado.
            var comandoJson = System.Text.Json.JsonSerializer.Serialize(comando with
            {
                Lineas = comando.Lineas.Select((l, i) => l with
                {
                    PrecioUnitario = l.PrecioEnUnidadPrecio is > 0m ? l.PrecioUnitario : p.Precios[i].PrecioUnitario,
                    PorcentajeDescuento = p.Precios[i].PorcentajeDescuento,
                }).ToList(),
                Divisa = p.Moneda.Divisa,
                Cargos = p.Cargos,
                OmitirCargosDefecto = true,
                DescuentoProntoPago = p.ProntoPago,
                TotalPrevisto = null,
            });
            var solicitud = Dominio.SolicitudFacturaPendiente.Crear(empresaId, comandoJson, cliente.Nombre, total, solicitanteUsuarioId, _reloj.AhoraUtc);
            _solicitudesFactura.Agregar(solicitud);
            await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);
            await _aprobaciones.AbrirSolicitudAsync(empresaId, TipoDocumentoAprobacion, solicitud.Id, $"Factura a {cliente.Nombre}", total, solicitanteUsuarioId, ct).ConfigureAwait(false);
            return Resultado.Ok(FacturaDto.Pendiente(solicitud.Id, cliente.Nombre, total, fechaEmision));
        }

        // El riesgo se comprueba ANTES de numerar, para no gastar un número si se bloquea.
        var riesgo = await ComprobarRiesgoAsync(empresaId, p, total, origen, ct).ConfigureAwait(false);
        if (riesgo.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(riesgo.Error);
        }

        var (avisoRiesgo, cobro) = riesgo.Valor;
        if (cobro.GenerarVencimientos(provisional.Valor) is { EsFallo: true } noVencen)
        {
            return Resultado.Fallo<FacturaDto>(noVencen.Error);
        }

        var factura = p.ConNumero(empresaId, await _numeracion.SiguienteAsync(empresaId, p.Serie, fechaEmision, ct).ConfigureAwait(false), cobro, _reloj, origen?.Id);
        if (factura.EsFallo)
        {
            return Resultado.Fallo<FacturaDto>(factura.Error);
        }

        factura.Valor.EstablecerMencionFiscal(p.MencionFiscal);
        factura.Valor.EstablecerMencionPlastico(p.MencionPlastico);
        await CentrosFactura.FijarAsync(empresaId, factura.Valor, comando.CentroCosteId, _centros, ct).ConfigureAwait(false);
        factura.Valor.EstablecerReferenciaObservaciones(comando.Referencia, comando.Observaciones ?? cliente.ObservacionesDocumentos);

        // Comercial de la venta (resuelto arriba): se congela su nombre.
        if (comercial is not null)
        {
            factura.Valor.EstablecerComercial(comercial.Id, comercial.Nombre);
        }

        // La comisión de cada línea se congela ahora, con las reglas del comercial de hoy.
        await ComisionesFactura.FijarAsync(factura.Valor, comercial, _productos, _familias, ct).ConfigureAwait(false);

        // Almacén de salida, con su nombre congelado, y dirección de envío.
        var nombreAlmacen = comando.AlmacenId is { } suyo ? await _almacenes.NombreAsync(suyo, ct).ConfigureAwait(false) : null;
        factura.Valor.EstablecerEnvio(nombreAlmacen is null ? null : comando.AlmacenId, nombreAlmacen,
            string.IsNullOrWhiteSpace(comando.DireccionEnvio) ? await DomicilioDelReceptorAsync(factura.Valor, ct).ConfigureAwait(false) : comando.DireccionEnvio);

        // Condición de entrega: Incoterm, transportista de la expedición (se congela su nombre) y condición de portes; lo que el
        // comando no indica lo pone la ficha del cliente.
        factura.Valor.EstablecerExpedicion(comando.Incoterm ?? cliente.Incoterm, p.Transportista?.Id, p.Transportista?.Nombre, comando.Portes ?? CondicionesVentaCliente.Portes(cliente));
        factura.Valor.EstablecerProntoPago(p.ProntoPago);
        factura.Valor.EstablecerFormaPago(FormaDe(p, cobro)?.Id, cobro.FormaPagoNombre);
        factura.Valor.EstablecerCuentaCobro(await CuentaCobroAsync(empresaId, p, cobro, ct).ConfigureAwait(false));
        factura.Valor.EstablecerNotasInternas(comando.NotasInternas);
        factura.Valor.EstablecerPeriodo(comando.PeriodoDesde, comando.PeriodoHasta);
        cobro.GenerarVencimientos(factura.Valor);
        if (_traduccion is not null)
        {
            await _traduccion.FijarAsync(factura.Valor, cliente.Idioma, ct).ConfigureAwait(false);
        }

        if (origen?.AlGuardar(factura.Valor) is { EsFallo: true } noAnotada)
        {
            return Resultado.Fallo<FacturaDto>(noAnotada.Error);
        }

        await RegistroVerifactu.AplicarAsync(empresaId, factura.Valor, _empresas, _facturas, _reloj, ct).ConfigureAwait(false);
        _facturas.Agregar(factura.Valor);

        // Bandeja de salida (outbox): el documento a contabilizar se encola en la MISMA transacción que
        // la factura, de modo que "emitir factura" y "encolar su contabilización" son atómicos (ninguna
        // factura queda sin su documento a contabilizar, ni al revés). Va repartida por artículos, para que
        // cada línea entre en la cuenta del suyo, y con lo que ya se reconoció al entregarla.
        var f = factura.Valor;
        _encolarSalida.Contabilizacion(empresaId, DocumentoContableVenta.DeFactura(f, OrigenesContabilizacion.FacturaVenta, f.ClienteId, cliente.Tipo, lineas));

        await _unidadDeTrabajo.GuardarCambiosAsync(ct).ConfigureAwait(false);

        // Ya confirmada la factura, despacha la bandeja de salida (encola la contabilización). Si fallara,
        // el mensaje queda pendiente y se reintenta; la factura ya está a salvo.
        await _despacharSalida.EjecutarAsync(ct: ct).ConfigureAwait(false);

        // Salida del almacén de lo vendido que no se había entregado ya con albarán (mejor esfuerzo; la
        // factura ya está emitida y es la verdad fiscal). Sale del almacén de la factura, si lo indica.
        // Lo de cada pedido, de lo que tenía reservado; después, lo demás.
        foreach (var suyas in f.Lineas.GroupBy(l => l.PedidoId).OrderBy(g => g.Key is null))
        {
            var salen = suyas.SelectMany(l => l.MercanciaQueMueve).Select(m => new LineaVenta(m.ProductoId, m.Cantidad)).ToList();
            if (salen.Count > 0)
            {
                await _stock.DescontarVentaAsync(empresaId, salen, f.AlmacenId, f.NumeroCompleto, f.FechaOperacion, new DocumentoOrigen(OrigenesMovimiento.Factura, f.Id), suyas.Key, ct).ConfigureAwait(false);
            }
        }

        // Si la forma de pago registra el pago automáticamente, se cobra el total en el acto (queda
        // saldada, fuera de la cartera). Se omite si el pago se registra aparte.
        if (p.FormaPago?.RegistrarPagoAutomatico == true && origen?.Mostrador is null)
        {
            await _pagos.RegistrarCobroTotalAsync(empresaId, f.Id, f.Total, f.FechaEmision, MetodoPagoAutomatico(p.FormaPago), ct).ConfigureAwait(false);
        }

        foreach (var aviso in new[] { AvisoIva(f), AvisoSinNif(f) }.OfType<string>())
        {
            _avisos.Avisar(aviso);
        }

        return Resultado.Ok(FacturaDto.Desde(f) with { AvisoRiesgo = avisoRiesgo });
    }
}

/// <summary>
/// Genera el registro VeriFactu de una factura recién emitida: obtiene la huella del registro
/// anterior de la empresa (encadenamiento) y el NIF del emisor, y calcula la huella. Lo comparten la
/// emisión de facturas y de tickets.
/// </summary>
/// <remarks>
/// Leer la huella anterior reserva la cadena de la empresa hasta que el caso de uso guarda: una emisión
/// simultánea espera y se encadena con esta, sin bifurcar la cadena.
/// </remarks>
internal static class RegistroVerifactu
{
    public static async Task AplicarAsync(
        Guid empresaId, Factura factura, IConsultaEmpresas empresas, IRepositorioFacturas facturas, IReloj reloj, CancellationToken ct)
    {
        var emisor = await empresas.ObtenerAsync(empresaId, ct).ConfigureAwait(false);
        var huellaAnterior = await facturas.UltimaHuellaAsync(empresaId, ct).ConfigureAwait(false);
        factura.RegistrarVerifactu(emisor?.Nif ?? string.Empty, huellaAnterior, reloj.Ahora);
    }
}

/// <summary>
/// Resuelve las líneas de comando a líneas de dominio (<see cref="NuevaLinea"/>), tomando los datos
/// por defecto del producto cuando se indica <c>ProductoId</c>. Lo comparten la emisión de facturas
/// y de tickets.
/// </summary>
internal static class ResolucionLineasFactura
{
    public static async Task<Resultado<List<NuevaLinea>>> ResolverAsync(
        IReadOnlyList<LineaComando> lineas, IConsultaProductos productos, CancellationToken ct, bool recargoEquivalencia = false,
        Guid? empresaId = null, IResolverIvaEmpresa? resolverIva = null, bool preciosConIvaIncluido = false,
        VentaConTarifa? venta = null, string? ivaDefecto = null, IvaResuelto? ivaRegimen = null)
    {
        var articulos = await productos.ObtenerVariosAsync(lineas.Select(l => l.ProductoId).OfType<Guid>().Distinct().ToList(), ct).ConfigureAwait(false);

        var kits = await productos.KitsAsync(articulos.Values.Where(a => a.Composicion == AlxorCore.Catalogo.Dominio.TipoComposicion.Kit).Select(a => a.Id).ToList(), ct).ConfigureAwait(false);
        var medidas = await productos.MedidasAsync(articulos.Values.Where(a => a.Tipo != AlxorCore.Catalogo.Dominio.TipoProducto.Servicio).Select(a => a.Id).ToList(), ct).ConfigureAwait(false);
        var referencias = venta is null || empresaId is not { } deEmpresa ? new Dictionary<Guid, ReferenciaVendida>()
            : await venta.Referencias.DelDiaAsync(deEmpresa, venta.ClienteId, venta.Fecha, articulos.Keys.ToList(), ct).ConfigureAwait(false);
        var precios = await PreciosDeLineas.AbrirAsync(empresaId, venta, articulos.Values.ToList(), lineas.Any(l => l.ProductoId is not null && l.PrecioUnitario is null), ct).ConfigureAwait(false);
        var resueltas = new List<NuevaLinea>(lineas.Count);
        foreach (var linea in lineas)
        {
            string? descripcion = linea.Descripcion;
            // El precio por unidad pactada (p. ej. €/kg) sustituye al precio unitario si se indica.
            decimal? precio = linea.PrecioEnUnidadPrecio is > 0m and var pactado ? pactado * linea.FactorPrecio : linea.PrecioUnitario;
            var descuento = linea.PorcentajeDescuento ?? 0m;
            string? codigoIva = linea.CodigoIva;
            decimal? coste = linea.CosteUnitario;
            var esServicio = linea.Servicio;
            var sinRecargo = false;

            if (linea.ProductoId is { } productoId)
            {
                if (!articulos.TryGetValue(productoId, out var producto))
                {
                    return Resultado.Fallo<List<NuevaLinea>>(Error.NoEncontrado("producto.no_encontrado", "El producto de una línea no existe."));
                }

                esServicio |= producto.Tipo == AlxorCore.Catalogo.Dominio.TipoProducto.Servicio;
                sinRecargo = producto.SinRecargo;

                // Como lo llama el cliente, si le tiene puesto nombre.
                descripcion ??= referencias.GetValueOrDefault(productoId)?.Nombre ?? producto.Nombre;
                var suyo = precios.DeLinea(producto, linea.Cantidad, precio, linea.PorcentajeDescuento);
                if (suyo.EsFallo)
                {
                    return Resultado.Fallo<List<NuevaLinea>>(suyo.Error);
                }

                (precio, descuento) = suyo.Valor;
                codigoIva ??= producto.CodigoIva;
                coste ??= producto.PrecioCompra;
            }

            if (string.IsNullOrWhiteSpace(descripcion))
            {
                return Resultado.Fallo<List<NuevaLinea>>(Error.Validacion("factura.linea_sin_descripcion", "Cada línea necesita una descripción."));
            }

            if (precio is null)
            {
                return Resultado.Fallo<List<NuevaLinea>>(Error.Validacion("factura.linea_sin_precio", "Cada línea necesita un precio."));
            }

            // Preferimos el catálogo de IVA de la empresa (con todas las casuísticas: exención, ISP, no
            // sujeto, importación, intracomunitario). Si no está configurado, se usa el catálogo estatal.
            var codigo = codigoIva ?? (string.IsNullOrWhiteSpace(ivaDefecto) ? Impuesto.IvaGeneral.Codigo : ivaDefecto!);

            // El recargo solo grava entregas de bienes sujetas y no exentas (art. 156 LIVA): ni servicios
            // ni líneas sin cuota de IVA (exentas, ISP, no sujetas) lo llevan, ni los artículos que su ficha
            // excluye (no son objeto del comercio habitual del cliente).
            var aplicaRecargo = recargoEquivalencia && !esServicio && !sinRecargo;
            string codigoResuelto;
            decimal porcentaje;
            decimal porcentajeRecargo;
            if (empresaId is { } emp && resolverIva is not null &&
                await resolverIva.ResolverAsync(emp, codigo, ct).ConfigureAwait(false) is { } iva)
            {
                codigoResuelto = iva.Codigo;
                porcentaje = iva.PorcentajeRepercutido; // 0 en clases sin repercusión (exento, ISP, no sujeto…)
                porcentajeRecargo = aplicaRecargo && porcentaje > 0m ? iva.RecargoEquivalencia : 0m;
            }
            else
            {
                var impuesto = Impuesto.PorCodigoImpuesto(codigo);
                if (impuesto.EsFallo)
                {
                    return Resultado.Fallo<List<NuevaLinea>>(impuesto.Error);
                }

                codigoResuelto = impuesto.Valor.Codigo;
                porcentaje = impuesto.Valor.Porcentaje;
                porcentajeRecargo = aplicaRecargo && porcentaje > 0m ? Impuesto.RecargoEquivalencia(impuesto.Valor.Porcentaje) : 0m;
            }

            // Régimen de IVA del cliente (intracomunitario, exportación, exento, ISP): las líneas que
            // llevarían cuota pasan al tipo del régimen; las ya exentas o no sujetas se quedan como están.
            if (ivaRegimen is not null && porcentaje > 0m)
            {
                codigoResuelto = ivaRegimen.Codigo;
                porcentaje = ivaRegimen.PorcentajeRepercutido;
                porcentajeRecargo = aplicaRecargo && porcentaje > 0m ? ivaRegimen.RecargoEquivalencia : 0m;
            }

            resueltas.Add(new NuevaLinea(
                descripcion, linea.Cantidad, precio.Value, codigoResuelto, porcentaje, descuento, linea.ProductoId, coste ?? 0m, porcentajeRecargo, preciosConIvaIncluido,
                linea.UnidadPrecio, linea.PrecioEnUnidadPrecio, linea.FactorPrecio, CantidadEntregada: linea.CantidadEntregada,
                Instantanea: linea.ProductoId is { } id ? DeArticulo(id, linea.Instantanea) : linea.Instantanea, Origen: linea.Origen, Rectifica: linea.Rectifica) { Cargo = linea.Cargo, Id = linea.Id });
        }

        return Resultado.Ok(resueltas);

        // Lo que traiga del documento anterior; lo que no traiga, como está ahora.
        InstantaneaDeLinea DeArticulo(Guid id, InstantaneaDeLinea? anterior) =>
            new(anterior?.Kit ?? (kits.TryGetValue(id, out var kit) ? DeCatalogo(kit) : null), anterior?.ReferenciaCliente ?? referencias.GetValueOrDefault(id)?.Codigo,
                anterior?.Medidas ?? DeCatalogo(medidas.GetValueOrDefault(id)), anterior?.Cargos);
    }

    internal static MedidasDeLinea? DeCatalogo(MedidasDeArticulo? medidas) => medidas is null ? null : new(medidas.KilosPorUnidad, medidas.UnidadesPorBulto, medidas.UnidadesPorPale);

    internal static KitDeLinea DeCatalogo(KitVendido kit) =>
        new(kit.Desglosar, kit.Componentes.Select(c => new ComponenteDeLinea(c.ProductoId, c.Referencia, c.Nombre, c.Cantidad, c.Unidad)).ToList());

    /// <summary>
    /// Reúne las menciones legales de los tipos de IVA usados en las líneas (exención, ISP, no sujeto,
    /// intracomunitario…) para estamparlas en la factura. Devuelve null si ninguna línea las requiere.
    /// </summary>
    public static async Task<string?> MencionFiscalAsync(
        Guid empresaId, IEnumerable<NuevaLinea> lineas, IResolverIvaEmpresa resolverIva, CancellationToken ct)
    {
        var menciones = new List<string>();
        foreach (var codigo in lineas.Select(l => l.CodigoIva).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var iva = await resolverIva.ResolverAsync(empresaId, codigo, ct).ConfigureAwait(false);
            if (iva?.MencionFactura is { Length: > 0 } m && !menciones.Contains(m, StringComparer.Ordinal))
            {
                menciones.Add(m);
            }
        }

        return menciones.Count == 0 ? null : string.Join(" · ", menciones);
    }

    /// <summary>Si lleva alguna entrega exenta a otro país de la Unión: su IVA se devenga con otra regla.</summary>
    public static async Task<bool> EsEntregaIntracomunitariaAsync(Guid empresaId, IEnumerable<NuevaLinea> lineas, IResolverIvaEmpresa resolverIva, CancellationToken ct)
    {
        foreach (var codigo in lineas.Select(l => l.CodigoIva).Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if ((await resolverIva.ResolverAsync(empresaId, codigo, ct).ConfigureAwait(false))?.Clase == ClaseIva.Intracomunitario)
            {
                return true;
            }
        }

        return false;
    }
}

/// <summary>Caso de uso: listar las facturas de la empresa activa.</summary>
public sealed class ListarFacturas
{
    private readonly IConsultaFacturas _consulta;

    public ListarFacturas(IConsultaFacturas consulta) => _consulta = consulta;

    public Task<IReadOnlyList<FacturaResumen>> EjecutarAsync(Guid empresaId, CancellationToken ct = default) =>
        _consulta.ListarAsync(empresaId, ct);
}

/// <summary>Caso de uso: buscar facturas con filtros y paginación (en servidor).</summary>
public sealed class BuscarFacturas
{
    private readonly IConsultaFacturas _consulta;

    public BuscarFacturas(IConsultaFacturas consulta) => _consulta = consulta;

    public Task<Nucleo.Consultas.PaginaResultado<FacturaResumen>> EjecutarAsync(Guid empresaId, FiltroFacturas filtro, Nucleo.Consultas.Paginacion paginacion, CancellationToken ct = default) =>
        _consulta.BuscarAsync(empresaId, filtro, paginacion, ct);
}

/// <summary>Caso de uso: obtener una factura por su identificador.</summary>
public sealed class ObtenerFactura
{
    private readonly IConsultaFacturas _consulta;
    private readonly AlxorCore.Nucleo.Aplicacion.ImputacionCentros? _centros;
    private readonly AlxorCore.Nucleo.Multiempresa.IContextoEmpresa? _contexto;

    public ObtenerFactura(IConsultaFacturas consulta, AlxorCore.Nucleo.Aplicacion.ImputacionCentros? centros = null, AlxorCore.Nucleo.Multiempresa.IContextoEmpresa? contexto = null)
    {
        _consulta = consulta;
        _centros = centros;
        _contexto = contexto;
    }

    public async Task<Resultado<FacturaDto>> EjecutarAsync(Guid facturaId, CancellationToken ct = default)
    {
        var factura = await _consulta.ObtenerAsync(facturaId, ct).ConfigureAwait(false);
        if (factura is null)
        {
            return Resultado.Fallo<FacturaDto>(Error.NoEncontrado("factura.no_encontrada", "La factura no existe."));
        }

        return Resultado.Ok(_centros is not null && _contexto?.EmpresaId is { } empresaId
            ? factura with { CentrosCoste = await _centros.ConNombresAsync(empresaId, factura.CentrosCoste, ct).ConfigureAwait(false) }
            : factura);
    }
}

/// <summary>
/// Aplica la resolución de una solicitud de aprobación de factura: al aprobar, emite la factura de
/// verdad (deserializando el comando guardado) y marca la solicitud como emitida; al rechazar, la
/// descarta sin emitir nada. Es idempotente. Lo invoca el módulo Aprobaciones a través del puerto
/// <see cref="AlxorCore.Nucleo.Aplicacion.IAplicadorResolucionAprobacion"/>.
/// </summary>
public sealed class AplicadorResolucionFacturas : AlxorCore.Nucleo.Aplicacion.IAplicadorResolucionAprobacion
{
    private readonly IRepositorioSolicitudFactura _solicitudes;
    private readonly NuevaFactura _emitir;
    private readonly IUnidadDeTrabajoFacturacion _unidad;
    private readonly IAvisosPeticion _avisos;

    public AplicadorResolucionFacturas(IRepositorioSolicitudFactura solicitudes, NuevaFactura emitir, IUnidadDeTrabajoFacturacion unidad, IAvisosPeticion avisos)
    {
        _solicitudes = solicitudes;
        _emitir = emitir;
        _unidad = unidad;
        _avisos = avisos;
    }

    public async Task AplicarAsync(Guid empresaId, string tipoDocumento, Guid documentoId, bool aprobada, CancellationToken ct = default)
    {
        if (!string.Equals(tipoDocumento, EmitirFactura.TipoDocumentoAprobacion, StringComparison.OrdinalIgnoreCase) || documentoId == Guid.Empty)
        {
            return;
        }

        var solicitud = await _solicitudes.ObtenerAsync(documentoId, ct).ConfigureAwait(false);
        if (solicitud is null || solicitud.Estado != Dominio.EstadoSolicitudFactura.Pendiente)
        {
            return;
        }

        if (!aprobada)
        {
            solicitud.Descartar();
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
            return;
        }

        var comando = System.Text.Json.JsonSerializer.Deserialize<EmitirFacturaComando>(solicitud.ComandoJson);
        if (comando is null)
        {
            return;
        }

        // Emisión real (sin control de aprobación: solicitante vacío).
        var resultado = await _emitir.EmitirAsync(empresaId, comando, Guid.Empty, ct).ConfigureAwait(false);
        if (resultado.EsFallo)
        {
            // Se deja pendiente; no se pierde la petición. Quien la aprueba ha de saber que no ha salido.
            _avisos.Avisar($"La factura de {solicitud.ClienteNombre} está aprobada pero no se ha podido emitir: {resultado.Error.Mensaje}");
            return;
        }

        solicitud.MarcarEmitida(resultado.Valor.Id);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
    }
}
