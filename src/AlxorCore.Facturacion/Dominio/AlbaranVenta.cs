using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Por dónde va un albarán de venta.</summary>
public enum EstadoAlbaranVenta
{
    /// <summary>Entregado con alguna línea sin precio: hasta fijarlo no se puede facturar.</summary>
    PendienteValorar = 1,

    /// <summary>Entregado y con todos sus precios: falta facturarlo.</summary>
    PendienteFacturar = 2,

    /// <summary>Se ha facturado una parte.</summary>
    FacturadoParcial = 3,

    /// <summary>Facturado del todo.</summary>
    Facturado = 4,

    /// <summary>Cerrado sin facturar lo que quedaba (muestras, garantía…), con su motivo. Se puede reabrir.</summary>
    SinFactura = 5,

    /// <summary>Anulado: la mercancía volvió al almacén. Conserva su número.</summary>
    Anulado = 6,

    /// <summary>El cliente lo devolvió todo antes de facturárselo: no queda nada que facturar.</summary>
    Devuelto = 7,
}

/// <summary>Los datos de una línea nueva de albarán.</summary>
/// <param name="PrecioUnitario">Null = por fijar: se entrega ahora y se valora después.</param>
/// <param name="CosteUnitario">El coste del artículo el día de la entrega, para el margen. Null = no se conoce.</param>
/// <param name="PedidoId">El pedido del que sale, si sale de uno.</param>
/// <param name="LineaPedidoId">La línea de ese pedido.</param>
/// <param name="PresupuestoId">El presupuesto del que sale, si se entrega sin pasar por un pedido.</param>
/// <param name="LineaPresupuestoId">La línea de ese presupuesto.</param>
/// <param name="Lote">El lote que se ha elegido. Null = el que toque.</param>
public sealed record NuevaLineaAlbaran(Guid? ProductoId, string Descripcion, decimal Cantidad, decimal? PrecioUnitario, decimal PorcentajeDescuento, string CodigoIva,
    decimal? CosteUnitario = null, Guid? PedidoId = null, Guid? LineaPedidoId = null, InstantaneaDeLinea? Instantanea = null,
    Guid? PresupuestoId = null, Guid? LineaPresupuestoId = null, string? Lote = null)
{
    /// <summary>El identificador que ha de llevar la línea si se añade. Null = uno cualquiera.</summary>
    public Guid? Id { get; init; }
}

/// <summary>Una línea del albarán como ha de quedar.</summary>
/// <param name="LineaId">La que ya tenía. Null = se añade.</param>
public sealed record LineaDeAlbaran(Guid? LineaId, NuevaLineaAlbaran Datos);

/// <summary>Línea de un albarán de venta: lo entregado, a qué precio y cuánto de ello se ha facturado ya.</summary>
public sealed class LineaAlbaranVenta
{
    public const int LongitudMaximaLote = 80;
    public const int LongitudMaximaDescripcion = 300;

    private LineaAlbaranVenta()
    {
        Descripcion = null!;
        CodigoIva = null!;
    }

    internal LineaAlbaranVenta(Guid id, int orden, NuevaLineaAlbaran datos)
    {
        Id = id;
        Orden = orden;
        PedidoId = datos.PedidoId;
        LineaPedidoId = datos.LineaPedidoId;
        PresupuestoId = datos.PresupuestoId;
        LineaPresupuestoId = datos.LineaPresupuestoId;
        ProductoId = datos.ProductoId;
        Descripcion = datos.Descripcion?.Trim() ?? string.Empty;
        Cantidad = datos.Cantidad;
        CosteUnitario = datos.CosteUnitario;
        Lote = LoteDe(datos.Lote);
        CodigoIva = null!;
        FijarPrecio(datos.PrecioUnitario, datos.PorcentajeDescuento, datos.CodigoIva);
        var i = datos.Instantanea;
        (Kit, ReferenciaCliente, Medidas, Cargos) = (i?.Kit, i?.ReferenciaCliente, i?.Medidas is { } m ? m with { } : null, i?.Cargos ?? []);
    }

    public Guid Id { get; private set; }

    /// <summary>Puesto de la línea en el albarán, desde 1. Cero en los que se guardaron sin él.</summary>
    public int Orden { get; private set; }

    /// <summary>El pedido del que sale la línea. Null si no sale de ninguno.</summary>
    public Guid? PedidoId { get; private set; }

    public Guid? LineaPedidoId { get; private set; }

    /// <summary>El presupuesto del que sale la línea, cuando se entrega sin pasar por un pedido.</summary>
    public Guid? PresupuestoId { get; private set; }

    public Guid? LineaPresupuestoId { get; private set; }

    /// <summary>El lote que se eligió al hacer el albarán. Null = salió el que tocaba.</summary>
    public string? Lote { get; private set; }

    public Guid? ProductoId { get; private set; }

    public string Descripcion { get; private set; }

    public decimal Cantidad { get; private set; }

    /// <summary>Precio de una unidad, sin IVA. Null = por fijar.</summary>
    public decimal? PrecioUnitario { get; private set; }

    public decimal PorcentajeDescuento { get; private set; }

    public string CodigoIva { get; private set; }

    /// <summary>El coste del artículo el día de la entrega. Null si no se conoce.</summary>
    public decimal? CosteUnitario { get; private set; }

    public decimal CantidadFacturada { get; private set; }

    /// <summary>Lo que ha devuelto el cliente de lo entregado.</summary>
    public decimal CantidadDevuelta { get; private set; }

    /// <summary>Lo devuelto que ya se le ha abonado con una rectificativa.</summary>
    public decimal CantidadAbonada { get; private set; }

    /// <summary>Lo devuelto que no se le ha abonado: se descuenta de lo que quede por facturar.</summary>
    private decimal DevueltaSinAbonar => CantidadDevuelta - CantidadAbonada;

    /// <summary>Lo devuelto que no hace falta abonar, porque aún no se había facturado.</summary>
    public decimal CantidadDescontada => Math.Clamp(DevueltaSinAbonar, 0m, Math.Max(0m, Cantidad - CantidadFacturada));

    /// <summary>Lo entregado que aún no se ha facturado y el cliente no ha devuelto.</summary>
    public decimal PendienteFacturar => Math.Max(0m, Cantidad - CantidadFacturada - DevueltaSinAbonar);

    /// <summary>Lo menos en que se puede dejar: lo que ya va en una factura y lo que el cliente ha devuelto.</summary>
    internal decimal CantidadMinima => Math.Min(Cantidad, CantidadFacturada + DevueltaSinAbonar);

    /// <summary>Lo que vale la línea sin IVA, con su descuento. Cero si le falta el precio.</summary>
    public decimal Base => BaseDe(Cantidad);

    /// <summary>Lo que valen esas unidades, redondeado como en la factura.</summary>
    public decimal BaseDe(decimal unidades) => Redondeo.Dos(unidades * (PrecioUnitario ?? 0m) * (1m - (PorcentajeDescuento / 100m)));

    /// <summary>Lo que llevaba el kit al pedirlo, si el artículo es un kit: es lo que se ha entregado.</summary>
    public KitDeLinea? Kit { get; private set; }

    /// <summary>El código que le da el cliente al artículo.</summary>
    public string? ReferenciaCliente { get; private set; }

    /// <summary>Lo que pesa y abulta cada unidad. Null si no es mercancía o el documento es anterior a que se guardara.</summary>
    public MedidasDeLinea? Medidas { get; private set; }

    /// <summary>Los cargos y abonos que van dentro de su precio o cuentan como coste suyo.</summary>
    public IReadOnlyList<CargoDeLinea> Cargos { get; private set; } = [];

    /// <summary>El precio de una unidad sin los cargos de este albarán. Null = por fijar.</summary>
    public decimal? PrecioSinCargos => PrecioUnitario - CalculoCargos.EnElPrecio(Cargos, propios: true);

    public InstantaneaDeLinea Instantanea() => InstantaneaDeLinea.Pasar(Kit, ReferenciaCliente, Medidas, Cargos);

    /// <summary>Para cambiar la línea: los cargos con los que llegó, sin los de este albarán, que se vuelven a repartir.</summary>
    internal InstantaneaDeLinea SinSusCargos() => new(Kit, ReferenciaCliente, Medidas, Cargos.Where(c => c.Heredado).ToList());

    /// <summary>Los que le ha puesto este albarán.</summary>
    internal IReadOnlyList<CargoDeLinea> CargosPropios => Cargos.Where(c => !c.Heredado).ToList();

    /// <summary>Lo que cuesta en euros una unidad: el artículo y lo que se le suma sin cobrarlo aparte. Null si no se conoce.</summary>
    /// <param name="moneda">La del albarán, en la que están sus cargos.</param>
    public decimal? CosteConCargos(MonedaDocumento moneda)
    {
        ArgumentNullException.ThrowIfNull(moneda);
        return CosteUnitario is null && !Cargos.Any(c => c.Destino == DestinoCargo.SoloCoste) ? null : (CosteUnitario ?? 0m) + moneda.PrecioAEuros(CalculoCargos.EnElCoste(Cargos));
    }

    /// <summary>Esas unidades de la línea, a su precio, para los cargos y abonos que van aparte.</summary>
    internal LineaParaCargos ParaCargos(decimal unidades) => new(Descripcion, unidades, PrecioUnitario, PorcentajeDescuento, Medidas) { Id = Id };

    /// <summary>El plástico que lleva cada unidad, para el impuesto sobre los envases. Vacío si no lleva.</summary>
    public IReadOnlyList<PlasticoDeLinea> Plastico { get; private set; } = [];

    internal void FijarPlastico(IReadOnlyList<PlasticoDeLinea> plastico) => Plastico = plastico;

    internal void FijarPrecio(decimal? precio, decimal descuento, string? codigoIva)
    {
        PrecioUnitario = precio is { } p ? Redondeo.PrecioLinea(p) : null;
        PorcentajeDescuento = descuento;
        CodigoIva = string.IsNullOrWhiteSpace(codigoIva) ? Impuesto.IvaGeneral.Codigo : codigoIva.Trim();
    }

    /// <summary>Deja la línea como se pide, en su sitio. El artículo y el documento del que sale no cambian: para eso se quita y se pone otra.</summary>
    internal void Cambiar(int orden, NuevaLineaAlbaran datos)
    {
        Orden = orden;
        Descripcion = datos.Descripcion?.Trim() ?? string.Empty;
        Cantidad = datos.Cantidad;
        Lote = LoteDe(datos.Lote);
        FijarPrecio(datos.PrecioUnitario, datos.PorcentajeDescuento, string.IsNullOrWhiteSpace(datos.CodigoIva) ? CodigoIva : datos.CodigoIva);
        Cargos = datos.Instantanea?.Cargos is { } cargos ? cargos : [];
        Medidas ??= datos.Instantanea?.Medidas is { } medidas ? medidas with { } : null;
    }

    private static string? LoteDe(string? lote) => string.IsNullOrWhiteSpace(lote) ? null : lote.Trim();

    internal void Facturar(decimal cantidad) => CantidadFacturada = Math.Max(0m, Math.Round(CantidadFacturada + cantidad, 3, MidpointRounding.AwayFromZero));

    internal void Devolver(decimal cantidad) => CantidadDevuelta = Math.Max(0m, Math.Round(CantidadDevuelta + cantidad, 3, MidpointRounding.AwayFromZero));

    internal void Abonar(decimal cantidad) => CantidadAbonada = Math.Max(0m, Math.Round(CantidadAbonada + cantidad, 3, MidpointRounding.AwayFromZero));

    /// <summary>Lo que ha salido del almacén: el artículo o, si es un kit, sus componentes.</summary>
    public IEnumerable<(Guid ProductoId, decimal Cantidad)> Mercancia => MercanciaDeLinea.De(ProductoId, Kit, Cantidad);
}

/// <summary>Lo que una factura facturó de una línea del albarán. Si se anula, el albarán deshace exactamente esto.</summary>
public sealed class FacturacionAlbaranVenta
{
    private FacturacionAlbaranVenta()
    {
    }

    internal FacturacionAlbaranVenta(Guid id, int orden, Guid facturaId, Guid lineaAlbaranId, decimal cantidad)
    {
        Id = id;
        Orden = orden;
        FacturaId = facturaId;
        LineaAlbaranId = lineaAlbaranId;
        Cantidad = cantidad;
    }

    public Guid Id { get; private set; }

    /// <summary>Número de orden de la factura dentro del albarán (1 = la primera); igual en todas sus líneas.</summary>
    public int Orden { get; private set; }

    public Guid FacturaId { get; private set; }

    public Guid LineaAlbaranId { get; private set; }

    public decimal Cantidad { get; private set; }
}

/// <summary>Lo que el cliente ha devuelto de una línea del albarán con una devolución.</summary>
public sealed class DevolucionAlbaranVenta
{
    private DevolucionAlbaranVenta()
    {
    }

    internal DevolucionAlbaranVenta(int orden, Guid devolucionId, Guid lineaDevolucionId, Guid lineaAlbaranId, decimal cantidad) =>
        (Id, Orden, DevolucionId, LineaDevolucionId, LineaAlbaranId, Cantidad) = (Guid.NewGuid(), orden, devolucionId, lineaDevolucionId, lineaAlbaranId, cantidad);

    public Guid Id { get; private set; }

    /// <summary>En qué orden llegaron, desde 1.</summary>
    public int Orden { get; private set; }

    public Guid DevolucionId { get; private set; }

    public Guid LineaDevolucionId { get; private set; }

    public Guid LineaAlbaranId { get; private set; }

    public decimal Cantidad { get; private set; }

    /// <summary>Lo que ya se le ha abonado al cliente.</summary>
    public decimal Abonada { get; private set; }

    internal void Abonar(decimal cantidad) => Abonada += cantidad;
}

/// <summary>Cómo queda en el albarán una línea de una devolución.</summary>
/// <param name="Descontada">Lo que se quita de lo que quedaba por facturar. Lo demás hay que abonarlo.</param>
public sealed record LineaDevueltaDeAlbaran(Guid LineaDevolucionId, decimal Descontada, decimal? PrecioUnitario, decimal PorcentajeDescuento, string CodigoIva);

/// <summary>
/// Albarán de venta: lo que se ha entregado a un cliente, a qué precio y qué falta por facturar. Es la salida real del almacén
/// —la factura que se haga de él ya no lo descuenta— y de él, solo o con otros del mismo cliente, sale la factura.
/// </summary>
public sealed class AlbaranVenta : RaizAgregadoEmpresa<Guid>, IDocumentoConCargos, IDocumentoConPagador, IDocumentoConMoneda
{
    private readonly List<LineaAlbaranVenta> _lineas = new();
    private readonly List<LineaCargoVenta> _cargos = new();
    private readonly List<FacturacionAlbaranVenta> _facturaciones = new();
    private readonly List<DevolucionAlbaranVenta> _devoluciones = new();

    private AlbaranVenta(Guid id)
        : base(id, Guid.Empty)
    {
        ClienteNombre = null!;
    }

    private AlbaranVenta(Guid id, Guid empresaId, Guid clienteId, string clienteNombre, int numero, DateOnly fecha, string? referencia, string? serie, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        ContableId = id;
        ClienteId = clienteId;
        ClienteNombre = clienteNombre;
        Numero = numero;
        Fecha = fecha;
        Referencia = Recortar(referencia, LongitudMaximaReferencia);
        Serie = string.IsNullOrWhiteSpace(serie) ? null : serie.Trim().ToUpperInvariant();
        CreadoEn = ahora;
    }

    /// <summary>El pedido del que sale, cuando sale de uno solo. Null si es de varios o de ninguno.</summary>
    public Guid? PedidoId { get; private set; }

    public Guid ClienteId { get; private set; }

    public string ClienteNombre { get; private set; }

    public Guid? FacturarAId { get; private set; }

    public string? FacturarANombre { get; private set; }

    public Guid PagadorId => FacturarAId ?? ClienteId;

    public string PagadorNombre => FacturarANombre ?? ClienteNombre;

    /// <summary>La moneda en la que están todos sus importes (código ISO 4217).</summary>
    public string Divisa { get; private set; } = DivisasConocidas.Euro;

    /// <summary>Los euros que vale una unidad de su moneda.</summary>
    public decimal Cambio { get; private set; } = 1m;

    /// <summary>El cambio se ha acordado con el cliente: es también el de los documentos que salgan de este.</summary>
    public bool CambioPactado { get; private set; }

    public MonedaDocumento Moneda => new(Divisa, Cambio, CambioPactado);

    public int Numero { get; private set; }

    public DateOnly Fecha { get; private set; }

    public string? Serie { get; private set; }

    public string NumeroCompleto => NumeroDe(Serie, Fecha, Numero);

    public static string NumeroDe(string? serie, DateOnly fecha, int numero) =>
        serie is { Length: > 0 } ? $"{serie}{fecha.Year}/{numero:D5}" : numero.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Referencia libre del albarán: el número de pedido que da el cliente, por ejemplo.</summary>
    public string? Referencia { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public EstadoAlbaranVenta Estado { get; private set; } = EstadoAlbaranVenta.PendienteFacturar;

    /// <summary>Por qué se anuló o por qué no se factura lo que quedaba.</summary>
    public string? MotivoCierre { get; private set; }

    /// <summary>Cuándo se anuló o se cerró sin factura.</summary>
    public DateTimeOffset? CerradoEn { get; private set; }

    /// <summary>
    /// Con qué identificador va a Contabilidad. Empieza siendo el del albarán y cambia cada vez que hay que contabilizarlo de nuevo, porque
    /// Contabilidad admite cada documento una sola vez.
    /// </summary>
    public Guid ContableId { get; private set; }

    // ----------------------------------------------------------------- Cabecera de gestión
    // El albarán es el documento de entrega: lleva su propia cabecera comercial y logística, que la
    // factura hereda al facturarse. Son dimensiones informativas (no alteran importes ni stock).
    public const int LongitudMaximaTexto = 120;
    public const int LongitudMaximaReferencia = 200;
    public const int LongitudMaximaMotivo = 300;
    public const int LongitudMaximaDireccionEnvio = 300;
    public const int LongitudMaximaObservaciones = 1000;

    /// <summary>Comercial/agente al que se atribuye la entrega (snapshot). Null = sin comercial.</summary>
    public Guid? ComercialId { get; private set; }

    /// <summary>Nombre del comercial en el momento de la entrega (para el documento y los listados).</summary>
    public string? ComercialNombre { get; private set; }

    /// <summary>Almacén de salida de la mercancía entregada (dimensión logística). Null = sin almacén.</summary>
    public Guid? AlmacenId { get; private set; }

    /// <summary>Nombre del almacén de salida (para el documento y los listados). Null = sin almacén.</summary>
    public string? AlmacenNombre { get; private set; }

    /// <summary>
    /// Dirección de envío (lugar de entrega) cuando difiere de la dirección fiscal del cliente. Texto libre;
    /// si está vacío, la entrega se hace en la dirección fiscal.
    /// </summary>
    public string? DireccionEnvio { get; private set; }

    /// <summary>Condición de entrega (Incoterms 2020, p. ej. «EXW», «CIF»). Null = sin indicar.</summary>
    public string? Incoterm { get; private set; }

    /// <summary>Transportista de la expedición (snapshot). Null = sin transportista.</summary>
    public Guid? TransportistaId { get; private set; }

    /// <summary>Nombre del transportista (para el documento y los listados). Null = sin transportista.</summary>
    public string? TransportistaNombre { get; private set; }

    /// <summary>Condición de portes (quién paga el transporte). Informativa.</summary>
    public PortesFactura Portes { get; private set; }

    /// <summary>Matrícula del vehículo de la expedición. Null = sin indicar.</summary>
    public string? Matricula { get; private set; }

    /// <summary>Nombre del conductor de la expedición. Null = sin indicar.</summary>
    public string? Conductor { get; private set; }

    /// <summary>Fecha de salida de la mercancía del almacén. Null = sin indicar.</summary>
    public DateOnly? FechaSalida { get; private set; }

    /// <summary>Fecha de llegada prevista/real al destino. Null = sin indicar.</summary>
    public DateOnly? FechaLlegada { get; private set; }

    /// <summary>Centro de coste al que se imputa la entrega (dimensión analítica). Null = sin centro.</summary>
    public Guid? CentroCosteId { get; private set; }

    /// <summary>Observaciones del albarán, que se imprimen en el documento. Opcional.</summary>
    public string? Observaciones { get; private set; }

    /// <summary>Notas para la casa: no se imprimen ni las ve el cliente.</summary>
    public string? NotasInternas { get; private set; }

    /// <summary>Bultos de la expedición. Null = sin indicar.</summary>
    public int? Bultos { get; private set; }

    /// <summary>Peso bruto de la expedición, en kilos. Null = sin indicar.</summary>
    public decimal? PesoKg { get; private set; }

    /// <summary>Fija el comercial de la entrega (id y nombre). Null/vacío = sin comercial.</summary>
    public void EstablecerComercial(Guid? comercialId, string? nombre)
    {
        if (comercialId is { } c && c != Guid.Empty)
        {
            ComercialId = c;
            ComercialNombre = Recortar(nombre, LongitudMaximaTexto);
        }
        else
        {
            ComercialId = null;
            ComercialNombre = null;
        }
    }

    /// <summary>Fija el almacén de salida (id y nombre) y la dirección de envío de la entrega.</summary>
    public void EstablecerEnvio(Guid? almacenId, string? almacenNombre, string? direccionEnvio)
    {
        if (almacenId is { } a && a != Guid.Empty)
        {
            AlmacenId = a;
            AlmacenNombre = Recortar(almacenNombre, LongitudMaximaTexto);
        }
        else
        {
            AlmacenId = null;
            AlmacenNombre = null;
        }

        DireccionEnvio = Recortar(direccionEnvio, LongitudMaximaDireccionEnvio);
    }

    /// <summary>Fija la condición de entrega: Incoterm, transportista de la expedición y condición de portes.</summary>
    public void EstablecerExpedicion(string? incoterm, Guid? transportistaId, string? transportistaNombre, PortesFactura portes)
    {
        var codigo = incoterm?.Trim().ToUpperInvariant();
        Incoterm = !string.IsNullOrWhiteSpace(codigo) && Factura.IncotermsValidos.Contains(codigo) ? codigo : null;

        if (transportistaId is { } t && t != Guid.Empty)
        {
            TransportistaId = t;
            TransportistaNombre = Recortar(transportistaNombre, LongitudMaximaTexto);
        }
        else
        {
            TransportistaId = null;
            TransportistaNombre = null;
        }

        Portes = portes;
    }

    /// <summary>Fija los datos físicos del transporte: matrícula, conductor y fechas de salida/llegada.</summary>
    public void EstablecerTransporte(string? matricula, string? conductor, DateOnly? fechaSalida, DateOnly? fechaLlegada)
    {
        Matricula = Recortar(matricula, LongitudMaximaTexto);
        Conductor = Recortar(conductor, LongitudMaximaTexto);
        FechaSalida = fechaSalida;
        FechaLlegada = fechaLlegada;
    }

    /// <summary>Imputa la entrega a un centro de coste. Null/vacío = sin centro.</summary>
    public void EstablecerCentroCoste(Guid? centroCosteId) =>
        CentroCosteId = centroCosteId is { } c && c != Guid.Empty ? c : null;

    /// <summary>Fija las observaciones del albarán (se recortan a su longitud máxima).</summary>
    public void EstablecerObservaciones(string? observaciones) =>
        Observaciones = Recortar(observaciones, LongitudMaximaObservaciones);

    public void EstablecerNotasInternas(string? notas) => NotasInternas = Recortar(notas, LongitudMaximaObservaciones);

    /// <summary>Cómo se cobra lo entregado. Null = como diga la ficha del cliente cuando se facture.</summary>
    public Guid? FormaPagoId { get; private set; }

    public string? FormaPagoNombre { get; private set; }

    /// <summary>Dice a quién se factura. Null, vacío o el propio cliente = al que lo recibe. Con algo facturado ya no cambia.</summary>
    public Resultado EstablecerFacturarA(Guid? pagadorId, string? nombre)
    {
        var otro = OtroPagador.De(ClienteId, pagadorId, nombre);
        if (PuedeFacturarseA(otro.Id ?? ClienteId) is { EsFallo: true } no)
        {
            return no;
        }

        if (otro.Id != FacturarAId)
        {
            (FacturarAId, FacturarANombre) = otro;
        }

        return Resultado.Ok();
    }

    public Resultado PuedeFacturarseA(Guid pagadorId) => pagadorId == PagadorId || !ConAlgoFacturado ? Resultado.Ok()
        : Resultado.Fallo(Error.Conflicto("albaranventa.pagador_facturado", $"El albarán {NumeroCompleto} está facturado en parte: el resto se factura también a {PagadorNombre}."));

    /// <summary>Dice en qué moneda está. Sus importes ya han de estar en ella. Con algo facturado ya no pasa a otra, pero su cambio sí se puede corregir.</summary>
    public Resultado EstablecerMoneda(MonedaDocumento moneda)
    {
        ArgumentNullException.ThrowIfNull(moneda);
        if (PuedeEstarEn(moneda) is { EsFallo: true } no)
        {
            return no;
        }

        (Divisa, Cambio, CambioPactado) = moneda;
        return Resultado.Ok();
    }

    public Resultado PuedeEstarEn(MonedaDocumento moneda) => Moneda.MismaDivisa(moneda) || !ConAlgoFacturado ? Resultado.Ok()
        : Resultado.Fallo(Error.Conflicto("albaranventa.divisa_facturado", $"El albarán {NumeroCompleto} está facturado en parte en {Divisa}: no puede pasar a {moneda.Divisa}."));

    /// <summary>Fija cómo se cobra lo entregado. Null/vacío = como diga la ficha del cliente.</summary>
    public void EstablecerFormaPago(Guid? formaPagoId, string? nombre) =>
        (FormaPagoId, FormaPagoNombre) = formaPagoId is { } f && f != Guid.Empty ? ((Guid?)f, Recortar(nombre, LongitudMaximaTexto)) : (null, null);

    public void EstablecerReferencia(string? referencia) => Referencia = Recortar(referencia, LongitudMaximaReferencia);

    /// <summary>Fija los bultos y el peso bruto de la expedición. Cero o menos = sin indicar.</summary>
    public void EstablecerBultos(int? bultos, decimal? pesoKg)
    {
        Bultos = bultos > 0 ? bultos : null;
        PesoKg = pesoKg > 0m ? Math.Round(pesoKg.Value, 3, MidpointRounding.AwayFromZero) : null;
    }

    /// <summary>Lo que el albarán dice del impuesto sobre los envases de plástico. Null = nada que decir.</summary>
    public string? MencionPlastico { get; private set; }

    /// <summary>Fija el plástico de cada línea, en su orden, y lo que se dice de él.</summary>
    public void EstablecerPlastico(IReadOnlyList<IReadOnlyList<PlasticoDeLinea>> plastico, string? mencion)
    {
        ArgumentNullException.ThrowIfNull(plastico);
        foreach (var (linea, suyo) in Lineas.Zip(plastico))
        {
            linea.FijarPlastico(suyo);
        }

        MencionPlastico = Recortar(mencion, Factura.LongitudMaximaMencionPlastico);
    }

    private static string? Recortar(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var limpio = valor.Trim();
        return limpio.Length > max ? limpio[..max] : limpio;
    }

    public IReadOnlyList<LineaAlbaranVenta> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    /// <summary>Lo que cada factura facturó de cada línea (un albarán puede facturarse en varias veces).</summary>
    public IReadOnlyList<FacturacionAlbaranVenta> Facturaciones => _facturaciones;

    /// <summary>Las facturas en las que va, sin repetir y en orden.</summary>
    public IReadOnlyList<Guid> FacturaIds => _facturaciones.OrderBy(f => f.Orden).Select(f => f.FacturaId).Distinct().ToList();

    /// <summary>Lo que el cliente ha devuelto de cada línea, en el orden en que ha llegado.</summary>
    public IReadOnlyList<DevolucionAlbaranVenta> Devoluciones => _devoluciones.OrderBy(d => d.Orden).ToList();

    /// <summary>Las devoluciones que lleva, sin repetir y en orden.</summary>
    public IReadOnlyList<Guid> DevolucionIds => Devoluciones.Select(d => d.DevolucionId).Distinct().ToList();

    /// <summary>Los pedidos de los que sale, en el orden de sus líneas.</summary>
    public IReadOnlyList<Guid> PedidoIds => Lineas.Select(l => l.PedidoId).OfType<Guid>().Distinct().ToList();

    /// <summary>Los presupuestos de los que sale sin pasar por un pedido, en el orden de sus líneas.</summary>
    public IReadOnlyList<Guid> PresupuestoIds => Lineas.Select(l => l.PresupuestoId).OfType<Guid>().Distinct().ToList();

    /// <summary>Todos sus cargos y abonos: los que van aparte y los que ya van en el precio o en el coste de sus líneas. Los de sus pedidos no están aquí.</summary>
    public IReadOnlyList<LineaCargoVenta> Cargos => _cargos.OrderBy(c => c.Orden).ToList();

    /// <summary>La factura que llevó los de importe fijo de todo el albarán: solo se cobran una vez. Los de una línea lo guardan ellos.</summary>
    public Guid? FacturaCargosId { get; private set; }

    public bool CargosFijosCobrados => FacturaCargosId is not null;

    /// <summary>Los cargos y abonos que van aparte, calculados sobre todo el albarán.</summary>
    public IReadOnlyList<CargoAparte> CargosAparte => CalculoCargos.Aparte(Cargos.Select(c => c.Datos()).ToList(), Lineas.Select(l => l.ParaCargos(l.Cantidad)).ToList());

    /// <summary>Lo que vale, sin IVA: lo entregado y los cargos y abonos que van aparte. Los suplidos no son de la venta y no están.</summary>
    public decimal Base => Redondeo.Dos(_lineas.Sum(l => l.Base) + CargosAparte.Where(c => !c.EsSuplido).Sum(c => c.Importe));

    /// <summary>Lo que vale lo que falta por facturar, sin IVA ni suplidos. Cero si ya no se va a facturar.</summary>
    public decimal BasePendiente => AdmiteFactura ? Redondeo.Dos(_lineas.Sum(l => l.BaseDe(l.PendienteFacturar)) + this.CargosDe(ParaCargosPendientes()).Where(c => !c.EsSuplido).Sum(c => c.Importe)) : 0m;

    /// <summary>Lo que falta por facturar de cada línea, para los cargos y abonos que van aparte.</summary>
    internal IReadOnlyList<LineaParaCargos> ParaCargosPendientes() => Lineas.Where(l => l.PendienteFacturar > 0m).Select(l => l.ParaCargos(l.PendienteFacturar)).ToList();

    /// <summary>
    /// Pone los cargos y abonos del albarán en lugar de los que tenía. Los que van en el precio o en el coste han de estar ya en sus líneas. Con algo
    /// facturado ya no se cambian: una parte se cobró con ellos.
    /// </summary>
    /// <returns>Si ha cambiado alguno de los que van aparte.</returns>
    public Resultado<bool> EstablecerCargos(IReadOnlyList<DatosCargo> cargos)
    {
        ArgumentNullException.ThrowIfNull(cargos);
        var suyos = Cargos.Select(c => c.Datos()).ToList();
        if (suyos.SequenceEqual(cargos))
        {
            return Resultado.Ok(false);
        }

        if (PuedeCambiarse() is { EsFallo: true } no)
        {
            return Resultado.Fallo<bool>(no.Error);
        }

        if (ConAlgoFacturado)
        {
            return Resultado.Fallo<bool>(CargosYaFacturados());
        }

        if (DatosCargo.NoCaben(cargos, _lineas.Select(l => l.Id)) is { } noCaben)
        {
            return Resultado.Fallo<bool>(noCaben);
        }

        _cargos.Clear();
        _cargos.AddRange(cargos.Select((c, i) => new LineaCargoVenta(Guid.NewGuid(), i + 1, c)));
        return Resultado.Ok(!suyos.Where(c => c.VaAparte).SequenceEqual(cargos.Where(c => c.VaAparte)));
    }

    internal static Error CargosYaFacturados() =>
        Error.Conflicto("albaranventa.cargos_facturados", "El albarán está facturado en parte: sus conceptos adicionales no se pueden modificar.");

    /// <summary>Una parte ya va en una factura.</summary>
    public bool ConAlgoFacturado => _lineas.Any(l => l.CantidadFacturada > 0m);

    /// <summary>Le queda algo por facturar, tenga o no todos sus precios.</summary>
    public bool AdmiteFactura => Estado is EstadoAlbaranVenta.PendienteValorar or EstadoAlbaranVenta.PendienteFacturar or EstadoAlbaranVenta.FacturadoParcial;

    public static Resultado<AlbaranVenta> Crear(Guid empresaId, Guid clienteId, string clienteNombre, int numero, DateOnly fecha, string? referencia,
        IReadOnlyList<NuevaLineaAlbaran> lineas, IReloj reloj, string? serie = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentNullException.ThrowIfNull(lineas);
        if (lineas.Count == 0)
        {
            return Resultado.Fallo<AlbaranVenta>(Error.Validacion("albaranventa.sin_lineas", "El albarán necesita al menos una línea entregada."));
        }

        if (lineas.Select(NoValida).FirstOrDefault(e => e is not null) is { } noVale)
        {
            return Resultado.Fallo<AlbaranVenta>(noVale);
        }

        var albaran = new AlbaranVenta(Guid.NewGuid(), empresaId, clienteId, clienteNombre?.Trim() ?? string.Empty, numero, fecha, referencia, serie, reloj.AhoraUtc);
        foreach (var l in lineas)
        {
            albaran._lineas.Add(new LineaAlbaranVenta(l.Id ?? Guid.NewGuid(), albaran._lineas.Count + 1, l));
        }

        albaran.AlCambiarLineas();
        return Resultado.Ok(albaran);
    }

    private void AlCambiarLineas()
    {
        PedidoId = PedidoIds is [var unico] && _lineas.All(l => l.PedidoId is not null) ? unico : null;
        RecalcularEstado();
    }

    private static Error? NoValida(NuevaLineaAlbaran l) =>
        l.Cantidad <= 0m ? Error.Validacion("albaranventa.cantidad", $"La cantidad de «{l.Descripcion}» debe ser mayor que cero.")
        : l.ProductoId is null && string.IsNullOrWhiteSpace(l.Descripcion) ? Error.Validacion("albaranventa.descripcion", "Cada línea sin artículo necesita una descripción.")
        : (l.Descripcion ?? "").Trim().Length > LineaAlbaranVenta.LongitudMaximaDescripcion ? Error.Validacion("albaranventa.descripcion", $"La descripción de cada línea no puede pasar de {LineaAlbaranVenta.LongitudMaximaDescripcion} caracteres.")
        : l.Lote?.Trim().Length > LineaAlbaranVenta.LongitudMaximaLote ? Error.Validacion("albaranventa.lote", $"El lote no puede pasar de {LineaAlbaranVenta.LongitudMaximaLote} caracteres.")
        : PrecioNoValido(l.PrecioUnitario, l.PorcentajeDescuento, l.Descripcion ?? "");

    /// <summary>
    /// Deja las líneas como se piden, en ese orden: las que siguen conservan su identificador, las nuevas se añaden y las que no están se quitan. De lo que
    /// ya va en una factura no se puede quitar nada ni cambiar el precio. O valen todas o no cambia ninguna.
    /// </summary>
    /// <returns>Si ha cambiado algo de lo que se entregó o de lo que vale.</returns>
    public Resultado<bool> CambiarLineas(IReadOnlyList<LineaDeAlbaran> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (PuedeCambiarse() is { EsFallo: true } no)
        {
            return Resultado.Fallo<bool>(no.Error);
        }

        if (lineas.Count == 0)
        {
            return Resultado.Fallo<bool>(Error.Validacion("albaranventa.sin_lineas", "El albarán necesita al menos una línea entregada: si no hay entrega, anúlalo."));
        }

        var suyas = _lineas.ToDictionary(l => l.Id);
        var siguen = lineas.Select(l => l.LineaId).OfType<Guid>().ToList();
        if (siguen.Distinct().Count() != siguen.Count || siguen.Exists(id => !suyas.ContainsKey(id)))
        {
            return Resultado.Fallo<bool>(Error.Validacion("albaranventa.linea_desconocida", "Una de las líneas no es de este albarán."));
        }

        foreach (var l in lineas)
        {
            if (NoValida(l.Datos) is { } noVale)
            {
                return Resultado.Fallo<bool>(noVale);
            }

            if (l.LineaId is { } id && (NoVaConLoFacturado(suyas[id], l.Datos) ?? NoVaConLoDevuelto(suyas[id], l.Datos)) is { } noVa)
            {
                return Resultado.Fallo<bool>(noVa);
            }
        }

        var fuera = _lineas.Where(l => !siguen.Contains(l.Id)).ToList();
        if (fuera.Find(l => l.CantidadFacturada > 0m) is { } conFactura)
        {
            return Resultado.Fallo<bool>(Error.Conflicto("albaranventa.linea_facturada", $"«{conFactura.Descripcion}» ya está en una factura: no se puede eliminar."));
        }

        if (fuera.Find(l => l.CantidadDevuelta > 0m) is { } devuelta)
        {
            return Resultado.Fallo<bool>(Error.Conflicto("albaranventa.linea_devuelta", $"«{devuelta.Descripcion}» tiene {devuelta.CantidadDevuelta.EnEspanol()} devueltas: no se puede eliminar."));
        }

        var cambia = fuera.Count > 0 || lineas.Any(l => l.LineaId is not { } id || EsOtra(suyas[id], l.Datos));
        fuera.ForEach(l => _lineas.Remove(l));
        _cargos.RemoveAll(c => fuera.Exists(l => l.Id == c.LineaId));
        for (var i = 0; i < lineas.Count; i++)
        {
            var (id, datos) = lineas[i];
            if (id is { } sigue)
            {
                suyas[sigue].Cambiar(i + 1, datos);
            }
            else
            {
                _lineas.Add(new LineaAlbaranVenta(datos.Id ?? Guid.NewGuid(), i + 1, datos));
            }
        }

        AlCambiarLineas();
        return Resultado.Ok(cambia);
    }

    private static Error? NoVaConLoDevuelto(LineaAlbaranVenta linea, NuevaLineaAlbaran datos) => linea.CantidadDevuelta <= 0m ? null
        : datos.Cantidad < linea.CantidadMinima
            ? Error.Conflicto("albaranventa.linea_devuelta", $"De «{linea.Descripcion}» el cliente ha devuelto {linea.CantidadDevuelta.EnEspanol()}: no se puede dejar en menos de {linea.CantidadMinima.EnEspanol()}.")
        : MismoLote(linea, datos) ? null
        : Error.Conflicto("albaranventa.linea_devuelta", $"De «{linea.Descripcion}» el cliente ha devuelto {linea.CantidadDevuelta.EnEspanol()}: su lote no se puede cambiar.");

    private static Error? NoVaConLoFacturado(LineaAlbaranVenta linea, NuevaLineaAlbaran datos) => linea.CantidadFacturada <= 0m ? null
        : datos.Cantidad < linea.CantidadFacturada
            ? Error.Conflicto("albaranventa.linea_facturada", $"De «{linea.Descripcion}» ya se han facturado {linea.CantidadFacturada.EnEspanol()}: no se puede dejar en menos.")
        : MismoPrecio(linea, datos.PrecioUnitario, datos.PorcentajeDescuento, datos.CodigoIva) ? null
        : Error.Conflicto("albaranventa.linea_facturada", $"«{linea.Descripcion}» ya se ha facturado en parte: su precio no se puede cambiar.");

    private static bool EsOtra(LineaAlbaranVenta linea, NuevaLineaAlbaran datos) =>
        linea.Cantidad != datos.Cantidad || !MismoPrecio(linea, datos.PrecioUnitario, datos.PorcentajeDescuento, datos.CodigoIva) || !MismoLote(linea, datos);

    private static bool MismoLote(LineaAlbaranVenta linea, NuevaLineaAlbaran datos) => string.Equals(linea.Lote ?? "", datos.Lote?.Trim() ?? "", StringComparison.OrdinalIgnoreCase);

    /// <summary>¿Es el precio que ya tiene la línea? Sin código de IVA, se entiende el suyo.</summary>
    private static bool MismoPrecio(LineaAlbaranVenta linea, decimal? precio, decimal descuento, string? codigoIva) =>
        (precio is { } x ? Redondeo.PrecioLinea(x) : (decimal?)null) == linea.PrecioUnitario && descuento == linea.PorcentajeDescuento
        && (string.IsNullOrWhiteSpace(codigoIva) || string.Equals(codigoIva.Trim(), linea.CodigoIva, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// Cambia el día de la entrega. El número es de su año, así que no puede pasar a otro.
    /// </summary>
    /// <returns>Si ha cambiado.</returns>
    public Resultado<bool> CambiarFecha(DateOnly fecha)
    {
        if (fecha == Fecha)
        {
            return Resultado.Ok(false);
        }

        if (PuedeCambiarse() is { EsFallo: true } no)
        {
            return Resultado.Fallo<bool>(no.Error);
        }

        if (fecha.Year != Fecha.Year)
        {
            return Resultado.Fallo<bool>(Error.Validacion("albaranventa.otro_anio", $"El número {NumeroCompleto} es de {Fecha.Year}: para otro año, anúlalo y crea uno nuevo."));
        }

        if (_facturaciones.Count > 0)
        {
            return Resultado.Fallo<bool>(Error.Conflicto("albaranventa.facturado", "El albarán está en una factura que indica su fecha de entrega: la fecha no se puede cambiar."));
        }

        if (_devoluciones.Count > 0)
        {
            return Resultado.Fallo<bool>(Error.Conflicto("albaranventa.con_devolucion", "El albarán tiene devoluciones: su fecha no se puede cambiar."));
        }

        Fecha = fecha;
        return Resultado.Ok(true);
    }

    private static Error? PrecioNoValido(decimal? precio, decimal descuento, string descripcion) =>
        precio < 0m ? Error.Validacion("albaranventa.precio", $"El precio de «{descripcion}» no puede ser negativo.")
        : descuento is < 0m or > 100m ? Error.Validacion("albaranventa.descuento", $"El descuento de «{descripcion}» ha de estar entre 0 y 100.")
        : null;

    /// <summary>¿Se pueden cambiar sus datos? Lo facturado, lo anulado y lo cerrado sin factura ya no se tocan.</summary>
    public Resultado PuedeCambiarse() => Estado switch
    {
        EstadoAlbaranVenta.Facturado => Resultado.Fallo(Error.Conflicto("albaranventa.facturado", "El albarán ya está facturado: para modificarlo, anula antes su factura.")),
        EstadoAlbaranVenta.Anulado => Resultado.Fallo(Error.Conflicto("albaranventa.anulado", "El albarán está anulado.")),
        EstadoAlbaranVenta.SinFactura => Resultado.Fallo(Error.Conflicto("albaranventa.cerrado", "El albarán está cerrado sin factura: ábrelo antes de cambiarlo.")),
        EstadoAlbaranVenta.Devuelto => Resultado.Fallo(Error.Conflicto("albaranventa.devuelto", "El albarán está devuelto por completo: para modificarlo, anula antes la devolución.")),
        _ => Resultado.Ok(),
    };

    /// <summary>Comprueba que se puede facturar: que le queda algo y que ya tiene todos sus precios.</summary>
    public Resultado PuedeFacturarse() => Estado switch
    {
        EstadoAlbaranVenta.PendienteFacturar or EstadoAlbaranVenta.FacturadoParcial when !FaltanPrecios => Resultado.Ok(),
        EstadoAlbaranVenta.Facturado => Resultado.Fallo(Error.Conflicto("albaranventa.facturado", $"El albarán {NumeroCompleto} ya está facturado.")),
        EstadoAlbaranVenta.Anulado => Resultado.Fallo(Error.Conflicto("albaranventa.anulado", $"El albarán {NumeroCompleto} está anulado.")),
        EstadoAlbaranVenta.SinFactura => Resultado.Fallo(Error.Conflicto("albaranventa.cerrado", $"El albarán {NumeroCompleto} está cerrado sin factura: reábrelo para facturarlo.")),
        EstadoAlbaranVenta.Devuelto => Resultado.Fallo(Error.Conflicto("albaranventa.devuelto", $"El albarán {NumeroCompleto} está devuelto por completo: no queda nada que facturar.")),
        _ => Resultado.Fallo(Error.Conflicto("albaranventa.sin_valorar", $"El albarán {NumeroCompleto} tiene líneas sin precio: indica los precios antes de facturarlo.")),
    };

    /// <summary>Anota lo que una factura ha facturado de sus líneas.</summary>
    /// <param name="conCargosFijos">Lleva también sus cargos y abonos de importe fijo.</param>
    public Resultado Facturar(Guid facturaId, IReadOnlyList<(Guid LineaId, decimal Cantidad)> lineas, bool conCargosFijos = false)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        return Facturar(facturaId, lineas, this.FijosDe(lineas.Select(l => l.LineaId), conCargosFijos));
    }

    /// <param name="cargosFijos">Los de importe fijo que cobra.</param>
    internal Resultado Facturar(Guid facturaId, IReadOnlyList<(Guid LineaId, decimal Cantidad)> lineas, IReadOnlySet<Guid> cargosFijos)
    {
        if (PuedeFacturarse() is { EsFallo: true } no)
        {
            return no;
        }

        foreach (var (lineaId, cantidad) in lineas)
        {
            var linea = _lineas.SingleOrDefault(l => l.Id == lineaId);
            if (linea is null || cantidad <= 0m || cantidad > linea.PendienteFacturar)
            {
                return Resultado.Fallo(Error.Validacion("albaranventa.factura_invalida", $"Las cantidades a facturar no coinciden con las pendientes del albarán {NumeroCompleto}."));
            }
        }

        var orden = _facturaciones.Count == 0 ? 1 : _facturaciones.Max(f => f.Orden) + 1;
        foreach (var (lineaId, cantidad) in lineas)
        {
            _lineas.Single(l => l.Id == lineaId).Facturar(cantidad);
            _facturaciones.Add(new FacturacionAlbaranVenta(Guid.NewGuid(), orden, facturaId, lineaId, cantidad));
        }

        if (_cargos.CobrarFijos(cargosFijos, facturaId))
        {
            FacturaCargosId ??= facturaId;
        }

        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>
    /// Deshace una factura anulada: lo que facturó vuelve a estar pendiente. Si el resto se había cerrado sin factura, hay que reabrirlo antes.
    /// </summary>
    public bool LiberarFactura(Guid facturaId)
    {
        var suyas = _facturaciones.Where(f => f.FacturaId == facturaId).ToList();
        foreach (var f in suyas)
        {
            _lineas.SingleOrDefault(l => l.Id == f.LineaAlbaranId)?.Facturar(-f.Cantidad);
            _facturaciones.Remove(f);
        }

        if (FacturaCargosId == facturaId)
        {
            FacturaCargosId = null;
        }

        _cargos.ForEach(c => c.Liberar(facturaId));

        if (suyas.Count > 0)
        {
            RecalcularEstado();
        }

        return suyas.Count > 0;
    }

    /// <summary>Anota lo que ha devuelto el cliente de sus líneas. Cuánto puede devolver lo dice también lo que se haya rectificado de sus facturas.</summary>
    public Resultado Devolver(Guid devolucionId, IReadOnlyList<(Guid LineaDevolucionId, Guid LineaId, decimal Cantidad)> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (Estado is EstadoAlbaranVenta.Anulado)
        {
            return Resultado.Fallo(Error.Conflicto("devolucion.albaran_anulado", $"El albarán {NumeroCompleto} está anulado."));
        }

        foreach (var suyas in lineas.GroupBy(l => l.LineaId))
        {
            if (_lineas.Find(l => l.Id == suyas.Key) is not { } linea)
            {
                return Resultado.Fallo(Error.Validacion("devolucion.linea_desconocida", $"Una de las líneas no es del albarán {NumeroCompleto}."));
            }

            if (suyas.Any(l => l.Cantidad <= 0m) || suyas.Sum(l => l.Cantidad) > linea.Cantidad - linea.CantidadDevuelta)
            {
                return Resultado.Fallo(Error.Conflicto("devolucion.excede", $"De «{linea.Descripcion}» se entregaron {linea.Cantidad.EnEspanol()} con el albarán {NumeroCompleto}"
                    + (linea.CantidadDevuelta > 0m ? $" y ya se han devuelto {linea.CantidadDevuelta.EnEspanol()}" : "") + ": no puede devolver más."));
            }
        }

        foreach (var (lineaDevolucionId, lineaId, cantidad) in lineas)
        {
            _lineas.Single(l => l.Id == lineaId).Devolver(cantidad);
            _devoluciones.Add(new DevolucionAlbaranVenta(_devoluciones.Select(d => d.Orden).DefaultIfEmpty().Max() + 1, devolucionId, lineaDevolucionId, lineaId, cantidad));
        }

        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>Quita lo que se devolvió con una devolución que se anula.</summary>
    public void QuitarDevolucion(Guid devolucionId)
    {
        foreach (var d in _devoluciones.Where(d => d.DevolucionId == devolucionId).ToList())
        {
            _lineas.Find(l => l.Id == d.LineaAlbaranId)?.Devolver(-d.Cantidad);
            _devoluciones.Remove(d);
        }

        RecalcularEstado();
    }

    /// <summary>Anota lo que se le ha abonado al cliente de una devolución.</summary>
    public void AbonarDevolucion(IReadOnlyCollection<(Guid LineaDevolucionId, decimal Cantidad)> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        foreach (var (lineaDevolucionId, cantidad) in lineas)
        {
            if (_devoluciones.Find(d => d.LineaDevolucionId == lineaDevolucionId) is { } suya)
            {
                suya.Abonar(cantidad);
                _lineas.Find(l => l.Id == suya.LineaAlbaranId)?.Abonar(cantidad);
            }
        }

        RecalcularEstado();
    }

    /// <summary>Cómo queda lo devuelto: lo que llegó antes se descuenta antes de lo que quedaba por facturar.</summary>
    public IReadOnlyList<LineaDevueltaDeAlbaran> LoDevuelto()
    {
        var quedan = _lineas.ToDictionary(l => l.Id, l => l.CantidadDescontada);
        return Devoluciones.Where(d => quedan.ContainsKey(d.LineaAlbaranId)).Select(d =>
        {
            var linea = _lineas.Single(l => l.Id == d.LineaAlbaranId);
            var descontada = Math.Min(quedan[linea.Id], d.Cantidad - d.Abonada);
            quedan[linea.Id] -= descontada;
            return new LineaDevueltaDeAlbaran(d.LineaDevolucionId, descontada, linea.PrecioUnitario, linea.PorcentajeDescuento, linea.CodigoIva);
        }).ToList();
    }

    /// <summary>Da por cerrado lo que queda sin facturar: no se va a cobrar.</summary>
    public Resultado CerrarSinFactura(string? motivo, DateTimeOffset ahora)
    {
        if (PuedeCambiarse() is { EsFallo: true } no)
        {
            return no;
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            return Resultado.Fallo(Error.Validacion("albaranventa.sin_motivo", "Indica el motivo del cierre sin factura."));
        }

        Estado = EstadoAlbaranVenta.SinFactura;
        MotivoCierre = Recortar(motivo, LongitudMaximaMotivo);
        CerradoEn = ahora;
        return Resultado.Ok();
    }

    /// <summary>Vuelve a dejar pendiente de facturar lo que se había cerrado sin factura.</summary>
    public Resultado Reabrir()
    {
        if (Estado is not EstadoAlbaranVenta.SinFactura)
        {
            return Resultado.Fallo(Error.Conflicto("albaranventa.no_cerrado", "El albarán no está cerrado sin factura."));
        }

        Estado = EstadoAlbaranVenta.PendienteFacturar;
        MotivoCierre = null;
        CerradoEn = null;
        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>Anula el albarán. No se puede si alguna de sus líneas ya va en una factura.</summary>
    public Resultado Anular(string? motivo, DateTimeOffset ahora)
    {
        if (Estado is EstadoAlbaranVenta.Anulado)
        {
            return Resultado.Fallo(Error.Conflicto("albaranventa.anulado", "El albarán ya está anulado."));
        }

        if (_lineas.Any(l => l.CantidadFacturada > 0m))
        {
            return Resultado.Fallo(Error.Conflicto("albaranventa.facturado", "El albarán tiene líneas facturadas: anula antes su factura."));
        }

        if (_devoluciones.Count > 0)
        {
            return Resultado.Fallo(Error.Conflicto("albaranventa.con_devolucion", "El albarán tiene devoluciones: anúlalas antes."));
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            return Resultado.Fallo(Error.Validacion("albaranventa.sin_motivo", "Indica el motivo de la anulación."));
        }

        Estado = EstadoAlbaranVenta.Anulado;
        MotivoCierre = Recortar(motivo, LongitudMaximaMotivo);
        CerradoEn = ahora;
        return Resultado.Ok();
    }

    /// <summary>Le da otro identificador contable, para volver a contabilizarlo con lo que vale ahora.</summary>
    /// <returns>El que tenía: el asiento que hay que deshacer.</returns>
    public Guid RenovarContable()
    {
        var anterior = ContableId;
        ContableId = Guid.NewGuid();
        return anterior;
    }

    /// <summary>Queda por facturar algo que aún no tiene precio.</summary>
    private bool FaltanPrecios => _lineas.Any(l => l is { PrecioUnitario: null, PendienteFacturar: > 0m });

    private void RecalcularEstado()
    {
        if (Estado is EstadoAlbaranVenta.Anulado or EstadoAlbaranVenta.SinFactura)
        {
            return;
        }

        Estado = _lineas.All(l => l.PendienteFacturar <= 0m) ? (ConAlgoFacturado ? EstadoAlbaranVenta.Facturado : EstadoAlbaranVenta.Devuelto)
            : FaltanPrecios ? EstadoAlbaranVenta.PendienteValorar
            : _lineas.Any(l => l.CantidadFacturada > 0m) ? EstadoAlbaranVenta.FacturadoParcial
            : EstadoAlbaranVenta.PendienteFacturar;
    }
}
