using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Estado de un pedido de venta a cliente.</summary>
public enum EstadoPedidoVenta
{
    Borrador = 1,
    Confirmado = 2,

    /// <summary>
    /// En curso: se ha entregado o facturado una parte (ver <see cref="PedidoVenta.ServidoCompleto"/> y lo
    /// facturado de cada línea). Admite más albaranes y más facturas.
    /// </summary>
    Servido = 3,

    /// <summary>Facturado del todo: no queda nada por facturar.</summary>
    Facturado = 4,
    Cancelado = 5,
}

/// <summary>Por dónde ha llegado un pedido.</summary>
public enum ViaPedido
{
    Telefono = 1,
    Email = 2,
    WhatsApp = 3,

    /// <summary>Lo ha hecho el cliente en su portal.</summary>
    Portal = 4,

    /// <summary>Lo ha traído el comercial.</summary>
    Comercial = 5,
    Mostrador = 6,
    Otra = 7,
}

/// <summary>Una línea de un pedido tal como ha de quedar.</summary>
/// <param name="LineaId">La que ya tenía el pedido. Null = se añade.</param>
/// <param name="Precio">Con los cargos y abonos que van dentro de él.</param>
/// <param name="Presupuesto">De qué línea de qué presupuesto sale, si sale de alguna.</param>
public sealed record LineaDePedido(Guid? LineaId, Guid? ProductoId, string Descripcion, decimal Cantidad, decimal Precio, decimal Descuento, string CodigoIva, InstantaneaDeLinea? Instantanea = null,
    LineaDePresupuesto? Presupuesto = null)
{
    /// <summary>Si se añade, el identificador que ha de llevar. Null = uno cualquiera.</summary>
    public Guid? NuevoId { get; init; }
}

/// <summary>Lo que un pedido toma de una línea de un presupuesto.</summary>
/// <param name="Cantidad">Nunca más de lo que quedaba de ella: lo que se pide de más no sale del presupuesto.</param>
public sealed record LineaDePresupuesto(Guid PresupuestoId, Guid LineaId, decimal Cantidad);

/// <summary>Línea de un pedido de venta, con seguimiento de lo servido y lo facturado.</summary>
public sealed class LineaPedidoVenta
{
    private LineaPedidoVenta()
    {
        Descripcion = null!;
        CodigoIva = null!;
    }

    internal LineaPedidoVenta(Guid id, int orden, Guid? productoId, string descripcion, decimal cantidad, decimal precioUnitario, decimal porcentajeDescuento, string codigoIva)
    {
        Id = id;
        Orden = orden;
        ProductoId = productoId;
        Descripcion = descripcion;
        Cantidad = cantidad;
        PrecioUnitario = precioUnitario;
        PorcentajeDescuento = porcentajeDescuento;
        CodigoIva = codigoIva;
    }

    public Guid Id { get; private set; }

    /// <summary>Puesto de la línea en el documento (1, 2, 3…): el orden en que se escribió.</summary>
    public int Orden { get; private set; }

    public Guid? ProductoId { get; private set; }

    public string Descripcion { get; private set; }

    public decimal Cantidad { get; private set; }

    public decimal PrecioUnitario { get; private set; }

    public decimal PorcentajeDescuento { get; private set; }

    public string CodigoIva { get; private set; }

    public decimal CantidadServida { get; private set; }

    public decimal CantidadFacturada { get; private set; }

    /// <summary>Parte de lo servido que no se va a facturar: su albarán se cerró sin factura (muestras, garantía…).</summary>
    public decimal CantidadSinFactura { get; private set; }

    /// <summary>Lo que ya no se va a entregar: la línea se ha dado por servida con lo que había salido.</summary>
    public decimal CantidadAnulada { get; private set; }

    /// <summary>Por qué se dio por servida. Null si no se ha dicho o sigue abierta.</summary>
    public string? MotivoAnulada { get; private set; }

    /// <summary>El presupuesto del que sale. Null si no sale de ninguno.</summary>
    public Guid? PresupuestoId { get; private set; }

    /// <summary>La línea de él. Null en los pedidos anteriores a que se guardara de los que no se ha podido saber.</summary>
    public Guid? LineaPresupuestoId { get; private set; }

    /// <summary>Lo que toma de lo que se ofreció en ella. Lo que se pide de más no cuenta.</summary>
    public decimal CantidadPresupuesto { get; private set; }

    /// <summary>¿Se ha entregado, facturado o dado por servido algo de ella? Entonces solo cambia cuánto se pide.</summary>
    public bool ConMovimiento => CantidadServida > 0m || CantidadFacturada > 0m || CantidadSinFactura > 0m || CantidadAnulada > 0m;

    /// <summary>Lo que llevaba el kit al pedirlo, si el artículo es un kit: es lo que se sirve.</summary>
    public KitDeLinea? Kit { get; private set; }

    /// <summary>El código que le da el cliente al artículo.</summary>
    public string? ReferenciaCliente { get; private set; }

    /// <summary>Lo que pesa y abulta cada unidad. Null si no es mercancía o el documento es anterior a que se guardara.</summary>
    public MedidasDeLinea? Medidas { get; private set; }

    /// <summary>Los cargos y abonos que van dentro de su precio o cuentan como coste suyo.</summary>
    public IReadOnlyList<CargoDeLinea> Cargos { get; private set; } = [];

    /// <summary>El precio de una unidad sin los cargos de este documento.</summary>
    public decimal PrecioSinCargos => PrecioUnitario - CalculoCargos.EnElPrecio(Cargos, propios: true);

    public InstantaneaDeLinea Instantanea() => InstantaneaDeLinea.Pasar(Kit, ReferenciaCliente, Medidas, Cargos);

    internal void Fijar(InstantaneaDeLinea instantanea) => (Kit, ReferenciaCliente, Medidas, Cargos) =
        (instantanea.Kit, instantanea.ReferenciaCliente, instantanea.Medidas is { } m ? m with { } : null, instantanea.Cargos ?? []);

    /// <summary>Esas unidades de la línea, a su precio, para los cargos y abonos que van aparte.</summary>
    internal LineaParaCargos ParaCargos(decimal unidades) => new(Descripcion, unidades, PrecioUnitario, PorcentajeDescuento, Medidas) { Id = Id };

    /// <summary>Lo que sale del almacén al servir esas unidades de la línea: el artículo o, si es un kit, sus componentes.</summary>
    public IEnumerable<(Guid ProductoId, decimal Cantidad)> Mercancia(decimal unidades) => MercanciaDeLinea.De(ProductoId, Kit, unidades);

    /// <summary>Lo pedido menos lo que ya no se va a entregar: es lo que se cobra.</summary>
    public decimal CantidadEnPie => Cantidad - CantidadAnulada;

    /// <summary>Base imponible de la línea (con descuento aplicado), sin lo que ya no se va a entregar.</summary>
    public decimal Base => BaseDe(CantidadEnPie);

    /// <summary>Base imponible de una parte de la línea.</summary>
    public decimal BaseDe(decimal unidades) => Redondeo.Dos(unidades * PrecioUnitario * (1m - PorcentajeDescuento / 100m));

    /// <summary>Lo que falta por entregar (pedido − servido − lo que ya no se va a entregar).</summary>
    public decimal PendienteServir => Math.Max(0m, Cantidad - CantidadServida - CantidadAnulada);

    /// <summary>Lo que falta por facturar de la línea (pedido − lo que ya no se entrega − facturado − lo que no se factura).</summary>
    public decimal PendienteFacturar => Math.Max(0m, Cantidad - CantidadAnulada - CantidadFacturada - CantidadSinFactura);

    /// <summary>Lo entregado con albarán que aún hay que facturar.</summary>
    public decimal ServidoSinFacturar => Math.Max(0m, CantidadServida - CantidadFacturada - CantidadSinFactura);

    /// <summary>Los cargos y abonos de este pedido que lleva dentro, sin los que venían del presupuesto.</summary>
    internal IReadOnlyList<CargoDeLinea> CargosPropios => Cargos.Where(c => !c.Heredado).ToList();

    /// <summary>Lo que guarda de su artículo, sin los cargos de este pedido.</summary>
    internal InstantaneaDeLinea SinSusCargos() => new(Kit, ReferenciaCliente, Medidas, Cargos.Where(c => c.Heredado).ToList());

    internal void DelPresupuesto(LineaDePresupuesto? origen) => (PresupuestoId, LineaPresupuestoId, CantidadPresupuesto) = (origen?.PresupuestoId, origen?.LineaId, origen?.Cantidad ?? 0m);

    /// <summary>El pedido se ha cancelado: del presupuesto solo se queda con lo que ya había salido.</summary>
    internal void SoltarPresupuesto() => CantidadPresupuesto = Math.Min(CantidadPresupuesto, Math.Max(CantidadServida, CantidadFacturada + CantidadSinFactura));

    internal void Cambiar(int orden, LineaDePedido datos)
    {
        if (datos.Presupuesto is not null || LineaPresupuestoId is not null)
        {
            DelPresupuesto(datos.Presupuesto);
        }

        Orden = orden;
        ProductoId = datos.ProductoId;
        Descripcion = datos.Descripcion.Trim();
        Cantidad = datos.Cantidad;
        PrecioUnitario = Redondeo.PrecioLinea(datos.Precio);
        PorcentajeDescuento = datos.Descuento;
        CodigoIva = datos.CodigoIva.Trim();
        Fijar(datos.Instantanea ?? new InstantaneaDeLinea());
    }

    /// <summary>Lo que falta por entregar ya no se entrega.</summary>
    internal void DarPorServida(string? motivo) => (CantidadAnulada, MotivoAnulada) = (CantidadAnulada + PendienteServir, motivo);

    /// <summary>Lo que no se iba a entregar vuelve a estar por servir.</summary>
    internal void Reabrir() => (CantidadAnulada, MotivoAnulada) = (0m, null);

    internal void Servir(decimal cantidad) => CantidadServida = Math.Max(0m, Math.Round(CantidadServida + cantidad, 3, MidpointRounding.AwayFromZero));

    internal void NoFacturar(decimal cantidad) => CantidadSinFactura = Math.Max(0m, Math.Round(CantidadSinFactura + cantidad, 3, MidpointRounding.AwayFromZero));

    internal void Facturar(decimal cantidad) => CantidadFacturada = Math.Round(CantidadFacturada + cantidad, 3, MidpointRounding.AwayFromZero);

    /// <summary>Deshace lo facturado (y lo servido con la propia factura) por una factura anulada.</summary>
    internal void Desfacturar(decimal cantidad, decimal servidaConFactura)
    {
        CantidadFacturada = Math.Max(0m, Math.Round(CantidadFacturada - cantidad, 3, MidpointRounding.AwayFromZero));
        CantidadServida = Math.Max(0m, Math.Round(CantidadServida - servidaConFactura, 3, MidpointRounding.AwayFromZero));
    }
}

/// <summary>Una línea a facturar de un pedido: cuánto se factura y cuánto de ello ya se entregó con albarán.</summary>
public sealed record LineaAFacturarPedido(LineaPedidoVenta Linea, decimal Cantidad, decimal CantidadEntregada);

/// <summary>Una base imponible con su código de IVA.</summary>
public sealed record BasePorIva(string CodigoIva, decimal Base);

/// <summary>
/// Lo que una factura del pedido facturó de una de sus líneas. Si la factura se anula, el pedido
/// deshace exactamente esto: lo facturado y, en una venta directa, lo que salió con la propia factura.
/// </summary>
public sealed class FacturacionPedidoVenta
{
    private FacturacionPedidoVenta()
    {
    }

    internal FacturacionPedidoVenta(Guid id, int orden, Guid facturaId, Guid lineaPedidoId, decimal cantidad, decimal cantidadServidaConFactura)
    {
        Id = id;
        Orden = orden;
        FacturaId = facturaId;
        LineaPedidoId = lineaPedidoId;
        Cantidad = cantidad;
        CantidadServidaConFactura = cantidadServidaConFactura;
    }

    public Guid Id { get; private set; }

    /// <summary>Número de orden de la factura dentro del pedido (1 = la primera); igual en todas sus líneas.</summary>
    public int Orden { get; private set; }

    public Guid FacturaId { get; private set; }

    public Guid LineaPedidoId { get; private set; }

    /// <summary>Cantidad facturada de la línea.</summary>
    public decimal Cantidad { get; private set; }

    /// <summary>Parte de <see cref="Cantidad"/> que no tenía albarán: salió del almacén con la factura (venta directa).</summary>
    public decimal CantidadServidaConFactura { get; private set; }
}

/// <summary>
/// Pedido de venta a un cliente. Se confirma, se va sirviendo (albaranes de entrega) y finalmente se
/// factura (generando una factura real con toda su maquinaria fiscal). Congela el nombre del cliente.
/// Segundo eslabón de la cadena de ventas (presupuesto → pedido → albarán → factura).
/// </summary>
public sealed class PedidoVenta : RaizAgregadoEmpresa<Guid>, IDocumentoConCargos, IDocumentoConPagador, IDocumentoConMoneda
{
    public const int LongitudMaximaTexto = 200;
    private readonly List<LineaPedidoVenta> _lineas = new();
    private readonly List<LineaCargoVenta> _cargos = new();
    private readonly List<FacturacionPedidoVenta> _facturaciones = new();

    private PedidoVenta(Guid id)
        : base(id, Guid.Empty)
    {
        ClienteNombre = null!;
    }

    private PedidoVenta(Guid id, Guid empresaId, Guid clienteId, string clienteNombre, DateOnly fecha,
        int ejercicio, int numero, string? serie, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        ClienteId = clienteId;
        ClienteNombre = clienteNombre;
        Fecha = fecha;
        Ejercicio = ejercicio;
        Numero = numero;
        Serie = string.IsNullOrWhiteSpace(serie) ? null : serie.Trim().ToUpperInvariant();
        Estado = EstadoPedidoVenta.Borrador;
        CreadoEn = ahora;
    }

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

    public DateOnly Fecha { get; private set; }

    /// <summary>El día en que el cliente lo quiere. Null = no se ha acordado ninguno.</summary>
    public DateOnly? FechaEntrega { get; private set; }

    /// <summary>Desde cuándo hay que entregarlo: el día acordado o, si no lo hay, el del pedido.</summary>
    public DateOnly ParaCuando => FechaEntrega ?? Fecha;

    public int Ejercicio { get; private set; }

    public int Numero { get; private set; }

    public string? Serie { get; private set; }

    public string NumeroCompleto => NumeroDe(Serie, Ejercicio, Numero);

    public static string NumeroDe(string? serie, int ejercicio, int numero) =>
        serie is { Length: > 0 } ? $"{serie}{ejercicio}/{numero:D5}" : numero.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public EstadoPedidoVenta Estado { get; private set; }

    public Guid? FacturaId { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    // ----------------------------------------------------------------- Cabecera de gestión
    // El pedido es el origen del ciclo: lleva la cabecera comercial y logística que el albarán y la
    // factura heredan si no se indica otra cosa. Son dimensiones informativas (no alteran importes).
    public const int LongitudMaximaDireccionEnvio = 300;
    public const int LongitudMaximaObservaciones = 1000;
    public const int LongitudMaximaReferencia = Factura.LongitudMaximaReferencia;
    public const int LongitudMaximaSolicitante = 120;
    public const int LongitudMaximaMotivo = 200;

    /// <summary>Con lo que identifica el cliente este pedido: el número que le da él. Null = no lo ha dicho.</summary>
    public string? Referencia { get; private set; }

    /// <summary>Comercial/agente al que se atribuye el pedido (snapshot). Null = sin comercial.</summary>
    public Guid? ComercialId { get; private set; }

    /// <summary>Nombre del comercial (para el documento y los listados). Null = sin comercial.</summary>
    public string? ComercialNombre { get; private set; }

    /// <summary>Almacén previsto de salida de la mercancía. Null = sin almacén.</summary>
    public Guid? AlmacenId { get; private set; }

    /// <summary>Nombre del almacén previsto de salida. Null = sin almacén.</summary>
    public string? AlmacenNombre { get; private set; }

    /// <summary>Dirección de envío cuando difiere de la dirección fiscal del cliente. Null = dirección fiscal.</summary>
    public string? DireccionEnvio { get; private set; }

    /// <summary>Condición de entrega (Incoterms 2020). Null = sin indicar.</summary>
    public string? Incoterm { get; private set; }

    /// <summary>Transportista previsto de la expedición (snapshot). Null = sin transportista.</summary>
    public Guid? TransportistaId { get; private set; }

    /// <summary>Nombre del transportista previsto. Null = sin transportista.</summary>
    public string? TransportistaNombre { get; private set; }

    /// <summary>Condición de portes (quién paga el transporte). Informativa.</summary>
    public PortesFactura Portes { get; private set; }

    /// <summary>Centro de coste al que se imputa el pedido (dimensión analítica). Null = sin centro.</summary>
    public Guid? CentroCosteId { get; private set; }

    /// <summary>Observaciones del pedido, que se imprimen en el documento. Opcional.</summary>
    public string? Observaciones { get; private set; }

    /// <summary>Lo que solo se lee dentro: no se imprime ni pasa a otros documentos.</summary>
    public string? NotasInternas { get; private set; }

    /// <summary>Cómo paga este pedido. Null = como diga la ficha del cliente cuando se facture.</summary>
    public Guid? FormaPagoId { get; private set; }

    public string? FormaPagoNombre { get; private set; }

    /// <summary>Quién lo ha pedido en casa del cliente. Null = no se ha dicho.</summary>
    public string? SolicitadoPor { get; private set; }

    /// <summary>Por dónde ha llegado. Null = no se ha dicho.</summary>
    public ViaPedido? Via { get; private set; }

    /// <summary>Va antes que los demás al repartir la mercancía.</summary>
    public bool Urgente { get; private set; }

    /// <summary>Apunta el número que le da el cliente, o lo quita. Se puede hasta que se factura, porque va en la factura.</summary>
    public Resultado EstablecerReferencia(string? referencia)
    {
        var nueva = string.IsNullOrWhiteSpace(referencia) ? null : referencia.Trim();
        if (nueva == Referencia)
        {
            return Resultado.Ok();
        }

        if (Estado is EstadoPedidoVenta.Cancelado or EstadoPedidoVenta.Facturado)
        {
            return Resultado.Fallo(Error.Conflicto("pedidoventa.cerrado", Estado is EstadoPedidoVenta.Cancelado ? "El pedido está cancelado." : "El pedido ya está facturado."));
        }

        // No se recorta: medio número de pedido no le sirve a nadie.
        if (nueva?.Length > LongitudMaximaReferencia)
        {
            return Resultado.Fallo(Error.Validacion("pedidoventa.referencia_larga", $"La referencia del cliente no puede pasar de {LongitudMaximaReferencia} caracteres."));
        }

        Referencia = nueva;
        return Resultado.Ok();
    }

    /// <summary>Acuerda el día de la entrega, o lo quita. Se puede cambiar mientras quede algo por entregar.</summary>
    public Resultado EstablecerFechaEntrega(DateOnly? fecha)
    {
        if (fecha == FechaEntrega)
        {
            return Resultado.Ok();
        }

        if (Estado is EstadoPedidoVenta.Cancelado or EstadoPedidoVenta.Facturado || ServidoCompleto)
        {
            return Resultado.Fallo(Error.Conflicto("pedidoventa.nada_por_entregar", Estado is EstadoPedidoVenta.Cancelado ? "El pedido está cancelado." : "El pedido ya está entregado."));
        }

        if (fecha < Fecha)
        {
            return Resultado.Fallo(EntregaAntesDelPedido());
        }

        FechaEntrega = fecha;
        return Resultado.Ok();
    }

    internal static Error EntregaAntesDelPedido() => Error.Validacion("pedidoventa.fecha_entrega", "La entrega no puede ser anterior al pedido.");

    internal static Error CargosYaEntregados() => Error.Conflicto("pedidoventa.cargos_entregados",
        "El pedido ya tiene entregas: sus conceptos adicionales no se pueden modificar. Los pendientes se añaden al facturar.");

    /// <summary>Fija el comercial del pedido (id y nombre). Null/vacío = sin comercial.</summary>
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

    /// <summary>Fija el almacén previsto de salida (id y nombre) y la dirección de envío del pedido.</summary>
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

    /// <summary>Fija la condición de entrega: Incoterm, transportista previsto y condición de portes.</summary>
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

    /// <summary>Imputa el pedido a un centro de coste. Null/vacío = sin centro.</summary>
    public void EstablecerCentroCoste(Guid? centroCosteId) =>
        CentroCosteId = centroCosteId is { } c && c != Guid.Empty ? c : null;

    /// <summary>Fija las observaciones del pedido (se recortan a su longitud máxima).</summary>
    public void EstablecerObservaciones(string? observaciones) =>
        Observaciones = Recortar(observaciones, LongitudMaximaObservaciones);

    public void EstablecerNotasInternas(string? notas) => NotasInternas = Recortar(notas, LongitudMaximaObservaciones);

    /// <summary>Dice a quién se factura. Null, vacío o el propio cliente = al que lo recibe. Con algo entregado o facturado ya no cambia.</summary>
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

    public Resultado PuedeFacturarseA(Guid pagadorId) => pagadorId == PagadorId || !ConMovimiento ? Resultado.Ok()
        : Resultado.Fallo(Error.Conflicto("pedidoventa.pagador_con_entregas", $"El pedido {NumeroCompleto} ya tiene entregas o facturas: se factura a {PagadorNombre}."));

    /// <summary>Dice en qué moneda está. Sus importes ya han de estar en ella. Con algo entregado o facturado ya no pasa a otra, pero su cambio sí se puede corregir.</summary>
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

    public Resultado PuedeEstarEn(MonedaDocumento moneda) => Moneda.MismaDivisa(moneda) || !ConMovimiento ? Resultado.Ok()
        : Resultado.Fallo(Error.Conflicto("pedidoventa.divisa_con_entregas", $"El pedido {NumeroCompleto} ya tiene entregas o facturas en {Divisa}: no puede pasar a {moneda.Divisa}."));

    /// <summary>Fija cómo paga este pedido. Null/vacío = como diga la ficha del cliente.</summary>
    public void EstablecerFormaPago(Guid? formaPagoId, string? nombre) =>
        (FormaPagoId, FormaPagoNombre) = formaPagoId is { } f && f != Guid.Empty ? ((Guid?)f, Recortar(nombre, LongitudMaximaTexto)) : (null, null);

    /// <summary>Apunta quién lo ha pedido, por dónde ha llegado y si corre prisa.</summary>
    public void EstablecerSolicitud(string? solicitadoPor, ViaPedido? via, bool urgente) =>
        (SolicitadoPor, Via, Urgente) = (Recortar(solicitadoPor, LongitudMaximaSolicitante), via, urgente);

    private static string? Recortar(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var limpio = valor.Trim();
        return limpio.Length > max ? limpio[..max] : limpio;
    }

    public IReadOnlyList<LineaPedidoVenta> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    /// <summary>Los presupuestos de los que salen sus líneas, en el orden en que aparecen.</summary>
    public IReadOnlyList<Guid> PresupuestoIds => Lineas.Select(l => l.PresupuestoId).OfType<Guid>().Distinct().ToList();

    /// <summary>Lo que toma de cada línea de sus presupuestos.</summary>
    public IReadOnlyList<LineaDePresupuesto> Tomado() =>
        _lineas.Where(l => l is { PresupuestoId: not null, LineaPresupuestoId: not null, CantidadPresupuesto: > 0m }).GroupBy(l => (l.PresupuestoId, l.LineaPresupuestoId))
            .Select(g => new LineaDePresupuesto(g.Key.PresupuestoId!.Value, g.Key.LineaPresupuestoId!.Value, g.Sum(l => l.CantidadPresupuesto))).ToList();

    /// <summary>De un pedido cancelado, lo que ya no sale vuelve a su presupuesto.</summary>
    private void SoltarPresupuestos()
    {
        if (Estado is EstadoPedidoVenta.Cancelado)
        {
            _lineas.ForEach(l => l.SoltarPresupuesto());
        }
    }

    /// <summary>Lo que cada factura del pedido facturó de cada línea (un pedido puede facturarse en varias veces).</summary>
    public IReadOnlyList<FacturacionPedidoVenta> Facturaciones => _facturaciones;

    /// <summary>
    /// Factura que llevó los cargos y abonos de importe fijo de todo el pedido (portes, suplidos…), que solo se
    /// facturan una vez; los porcentuales van en cada factura sobre lo que factura. Null si aún no se han facturado.
    /// Los de una sola línea van con la primera factura en la que esté: lo guarda cada uno.
    /// </summary>
    public Guid? FacturaCargosId { get; private set; }

    public bool CargosFijosCobrados => FacturaCargosId is not null;

    /// <summary>Facturas emitidas desde el pedido (sin repetir), en orden.</summary>
    public IReadOnlyList<Guid> FacturaIds => _facturaciones.OrderBy(f => f.Orden).Select(f => f.FacturaId).Distinct().ToList();

    /// <summary>Todos sus cargos y abonos: los que van aparte y los que ya van en el precio o en el coste de sus líneas.</summary>
    public IReadOnlyList<LineaCargoVenta> Cargos => _cargos.OrderBy(c => c.Orden).ToList();

    /// <summary>Lo que suman las líneas, sin los cargos y abonos que van aparte.</summary>
    public decimal NetoLineas => Redondeo.Dos(_lineas.Sum(l => l.Base));

    /// <summary>Los cargos y abonos que van aparte, calculados sobre todo el pedido.</summary>
    public IReadOnlyList<CargoAparte> CargosAparte => CalculoCargos.Aparte(Cargos.Select(c => c.Datos()).ToList(), Lineas.Select(l => l.ParaCargos(l.CantidadEnPie)).ToList());

    /// <summary>Lo que suman, con su signo, los que van aparte. Los suplidos no están: no son de la venta.</summary>
    public decimal TotalCargos => CargosAparte.Where(c => !c.EsSuplido).Sum(c => c.Importe);

    /// <summary>Total (base) del pedido: neto de líneas más el neto de los cargos/abonos de documento.</summary>
    public decimal Total => Redondeo.Dos(NetoLineas + TotalCargos);

    /// <summary>No queda nada por entregar: todo ha salido o se ha dado por servido.</summary>
    public bool ServidoCompleto => _lineas.Count > 0 && _lineas.All(l => l.PendienteServir <= 0m);

    /// <summary>En qué está. Como <see cref="Estado"/>, pero «Servido» solo lo es del todo: a medias dice si se ha entregado o facturado una parte.</summary>
    public string Situacion => Estado is not EstadoPedidoVenta.Servido || ServidoCompleto ? Estado.ToString() : HayEntregas ? ServidoParcial : FacturadoParcial;

    public const string ServidoParcial = "ServidoParcial";
    public const string FacturadoParcial = "FacturadoParcial";

    /// <summary>¿Se ha entregado, facturado o dado por servido algo? Entonces sus cargos y abonos y su fecha ya no cambian.</summary>
    public bool ConMovimiento => _lineas.Any(l => l.ConMovimiento);

    /// <summary>Lo que pesa y abulta lo pedido, sin lo que ya no se va a entregar.</summary>
    public CargaDeVenta Carga => CargaDeVenta.De(_lineas.Select(l => (l.ProductoId, l.Medidas, l.Cantidad - l.CantidadAnulada)));

    /// <summary>Pone los cargos y abonos del pedido en lugar de los que tenía. Los que van en el precio o en el coste han de estar ya en sus líneas.</summary>
    public Resultado EstablecerCargos(IReadOnlyList<DatosCargo> cargos)
    {
        ArgumentNullException.ThrowIfNull(cargos);
        if (DatosCargo.NoCaben(cargos, _lineas.Select(l => l.Id)) is { } noCaben)
        {
            return Resultado.Fallo(noCaben);
        }

        _cargos.Clear();
        _cargos.AddRange(cargos.Select((c, i) => new LineaCargoVenta(Guid.NewGuid(), i + 1, c)));
        return Resultado.Ok();
    }

    public static Resultado<PedidoVenta> Crear(Guid empresaId, Guid clienteId, string? clienteNombre, DateOnly fecha, int numero, IReadOnlyList<LineaDePedido> lineas, IReloj reloj, string? serie = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentNullException.ThrowIfNull(lineas);
        if (clienteId == Guid.Empty || string.IsNullOrWhiteSpace(clienteNombre))
        {
            return Resultado.Fallo<PedidoVenta>(Error.Validacion("pedidoventa.cliente_vacio", "El cliente es obligatorio."));
        }

        if (lineas.Count == 0)
        {
            return Resultado.Fallo<PedidoVenta>(Error.Validacion("pedidoventa.sin_lineas", "El pedido necesita al menos una línea."));
        }

        foreach (var l in lineas)
        {
            if (NoValida(l.Descripcion, l.Cantidad, l.Precio) is { } noVale)
            {
                return Resultado.Fallo<PedidoVenta>(noVale);
            }
        }

        var pedido = new PedidoVenta(Guid.NewGuid(), empresaId, clienteId, clienteNombre.Trim(), fecha, fecha.Year, numero, serie, reloj.AhoraUtc);
        foreach (var l in lineas)
        {
            pedido.Anadir(l, pedido._lineas.Count + 1);
        }

        return Resultado.Ok(pedido);
    }

    private void Anadir(LineaDePedido l, int orden)
    {
        var nueva = new LineaPedidoVenta(l.NuevoId ?? Guid.NewGuid(), orden, l.ProductoId, l.Descripcion.Trim(), l.Cantidad, Redondeo.PrecioLinea(l.Precio), l.Descuento,
            string.IsNullOrWhiteSpace(l.CodigoIva) ? "IVA21" : l.CodigoIva.Trim());
        nueva.Fijar(l.Instantanea ?? new InstantaneaDeLinea());
        nueva.DelPresupuesto(l.Presupuesto);
        _lineas.Add(nueva);
    }

    private static Error? NoValida(string? descripcion, decimal cantidad, decimal precio) =>
        string.IsNullOrWhiteSpace(descripcion) ? Error.Validacion("pedidoventa.descripcion_vacia", "Cada línea necesita una descripción.")
        : descripcion.Trim().Length > LineaAlbaranVenta.LongitudMaximaDescripcion ? Error.Validacion("pedidoventa.descripcion_larga", $"La descripción de una línea no puede pasar de {LineaAlbaranVenta.LongitudMaximaDescripcion} caracteres.")
        : cantidad <= 0m || precio < 0m ? Error.Validacion("pedidoventa.linea_invalida", "Cantidad > 0 y precio ≥ 0.")
        : null;

    /// <summary>Mientras quede algo por facturar se le puede cambiar todo menos lo que ya se ha entregado o facturado.</summary>
    public Resultado PuedeCambiarse() => Estado switch
    {
        EstadoPedidoVenta.Cancelado => Resultado.Fallo(Error.Conflicto("pedidoventa.cerrado", "El pedido está cancelado.")),
        EstadoPedidoVenta.Facturado => Resultado.Fallo(Error.Conflicto("pedidoventa.cerrado", "El pedido ya está facturado.")),
        _ => Resultado.Ok(),
    };

    /// <summary>Cambia el día del pedido. Su número es de un año: no puede pasar a otro.</summary>
    public Resultado CambiarFecha(DateOnly fecha)
    {
        if (fecha == Fecha)
        {
            return Resultado.Ok();
        }

        if (PuedeCambiarse() is { EsFallo: true } no)
        {
            return no;
        }

        if (fecha.Year != Ejercicio)
        {
            return Resultado.Fallo(Error.Validacion("pedidoventa.otro_anio", $"El número {NumeroCompleto} es de {Ejercicio}: para otro año, cancélalo y crea uno nuevo."));
        }

        if (ConMovimiento)
        {
            return Resultado.Fallo(Error.Conflicto("pedidoventa.fecha_con_entregas", "El pedido ya se está entregando: su fecha no se puede cambiar."));
        }

        Fecha = fecha;
        return Resultado.Ok();
    }

    /// <summary>
    /// Deja el pedido con esas líneas: las que no estén se quitan. De lo que ya se ha entregado, facturado o dado por servido solo cambian el texto y cuánto se
    /// pide, y no puede quedar por debajo de lo que ha salido.
    /// </summary>
    public Resultado CambiarLineas(IReadOnlyList<LineaDePedido> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (PuedeCambiarse() is { EsFallo: true } no)
        {
            return no;
        }

        if (lineas.Count == 0)
        {
            return Resultado.Fallo(Error.Validacion("pedidoventa.sin_lineas", "El pedido necesita al menos una línea: si no procede, cancélalo."));
        }

        var suyas = _lineas.ToDictionary(l => l.Id);
        var siguen = lineas.Select(l => l.LineaId).OfType<Guid>().ToList();
        if (siguen.Distinct().Count() != siguen.Count || siguen.Exists(id => !suyas.ContainsKey(id)))
        {
            return Resultado.Fallo(Error.Validacion("pedidoventa.linea_desconocida", "Una de las líneas no es de este pedido."));
        }

        foreach (var l in lineas)
        {
            if (NoValida(l.Descripcion, l.Cantidad, l.Precio) is { } noVale)
            {
                return Resultado.Fallo(noVale);
            }

            if (l.LineaId is { } id && suyas[id] is { ConMovimiento: true } conMovimiento && NoVaConLoServido(conMovimiento, l) is { } servido)
            {
                return Resultado.Fallo(servido);
            }
        }

        var fuera = _lineas.Where(l => !siguen.Contains(l.Id)).ToList();
        if (fuera.Find(l => l.ConMovimiento) is { } yaServida)
        {
            return Resultado.Fallo(Error.Conflicto("pedidoventa.linea_servida", $"«{yaServida.Descripcion}» tiene cantidades entregadas o facturadas: no se puede eliminar. Si no se va a entregar más, márcala como servida."));
        }

        fuera.ForEach(l => _lineas.Remove(l));
        _cargos.RemoveAll(c => fuera.Exists(l => l.Id == c.LineaId));
        for (var i = 0; i < lineas.Count; i++)
        {
            var l = lineas[i];
            if (l.LineaId is { } sigue)
            {
                suyas[sigue].Cambiar(i + 1, l);
            }
            else
            {
                Anadir(l, i + 1);
            }
        }

        if (Estado is not EstadoPedidoVenta.Borrador)
        {
            RecalcularEstado();
        }

        return Resultado.Ok();
    }

    private static Error? NoVaConLoServido(LineaPedidoVenta suya, LineaDePedido l)
    {
        if (l.ProductoId != suya.ProductoId || Redondeo.PrecioLinea(l.Precio) != suya.PrecioUnitario || l.Descuento != suya.PorcentajeDescuento || !string.Equals(l.CodigoIva.Trim(), suya.CodigoIva, StringComparison.OrdinalIgnoreCase))
        {
            return Error.Conflicto("pedidoventa.linea_servida",
                $"«{suya.Descripcion}» tiene cantidades entregadas o facturadas: no se pueden cambiar el artículo, el precio ni el IVA. Para el resto, reduce su cantidad y añade otra línea.");
        }

        if (l.Cantidad != suya.Cantidad && suya.CantidadAnulada > 0m)
        {
            return Error.Conflicto("pedidoventa.linea_cerrada", $"«{suya.Descripcion}» está marcada como servida: reábrela para modificar la cantidad.");
        }

        var minimo = Math.Max(suya.CantidadServida, suya.CantidadFacturada + suya.CantidadSinFactura);
        return l.Cantidad < minimo ? Error.Validacion("pedidoventa.menos_que_lo_servido", $"De «{suya.Descripcion}» ya han salido {minimo.EnEspanol()}: no se pueden pedir menos.") : null;
    }

    /// <summary>
    /// Lo que falta por entregar de esas líneas ya no se entrega: ni se espera, ni se reserva, ni se factura. Si de todo el pedido no ha salido nada, lo que toca
    /// es cancelarlo.
    /// </summary>
    /// <param name="lineaIds">Null = todas las que tengan algo por servir.</param>
    public Resultado DarPorServido(IReadOnlyCollection<Guid>? lineaIds, string? motivo)
    {
        if (Estado is not (EstadoPedidoVenta.Confirmado or EstadoPedidoVenta.Servido))
        {
            return Resultado.Fallo(Error.Conflicto("pedidoventa.estado", Estado is EstadoPedidoVenta.Borrador ? "El pedido está en borrador: elimina la línea y guárdalo." : "El pedido ya está cerrado."));
        }

        if (lineaIds?.All(id => _lineas.Exists(l => l.Id == id)) == false)
        {
            return Resultado.Fallo(Error.Validacion("pedidoventa.linea_desconocida", "Una de las líneas no es de este pedido."));
        }

        var suyas = _lineas.Where(l => l.PendienteServir > 0m && lineaIds?.Contains(l.Id) != false).ToList();
        if (suyas.Count == 0)
        {
            return Resultado.Fallo(Error.Conflicto("pedidoventa.nada_por_entregar", lineaIds is null ? "El pedido no tiene cantidades pendientes de entregar." : "No quedan cantidades pendientes de entregar."));
        }

        if (_lineas.TrueForAll(l => l.CantidadServida == 0m && l.CantidadFacturada == 0m && (l.PendienteServir == 0m || suyas.Contains(l))))
        {
            return Resultado.Fallo(Error.Conflicto("pedidoventa.nada_servido", "El pedido no tiene entregas: si no se va a servir, cancélalo."));
        }

        suyas.ForEach(l => l.DarPorServida(Recortar(motivo, LongitudMaximaMotivo)));
        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>Lo que se dio por servido vuelve a estar por entregar.</summary>
    /// <param name="lineaIds">Null = todas.</param>
    public Resultado VolverAAbrir(IReadOnlyCollection<Guid>? lineaIds)
    {
        if (Estado is EstadoPedidoVenta.Cancelado)
        {
            return Resultado.Fallo(Error.Conflicto("pedidoventa.cerrado", "El pedido está cancelado."));
        }

        var suyas = _lineas.Where(l => l.CantidadAnulada > 0m && lineaIds?.Contains(l.Id) != false).ToList();
        if (suyas.Count == 0)
        {
            return Resultado.Fallo(Error.Conflicto("pedidoventa.nada_que_abrir", "Sin líneas marcadas como servidas."));
        }

        suyas.ForEach(l => l.Reabrir());
        RecalcularEstado();
        return Resultado.Ok();
    }

    public Resultado Confirmar()
    {
        if (Estado is not EstadoPedidoVenta.Borrador)
        {
            return Resultado.Fallo(Error.Conflicto("pedidoventa.estado", "Solo se confirma un pedido en borrador."));
        }

        Estado = EstadoPedidoVenta.Confirmado;
        return Resultado.Ok();
    }

    /// <summary>Registra la entrega de cantidades (desde un albarán de venta).</summary>
    public Resultado RegistrarEntrega(IReadOnlyList<(Guid LineaId, decimal Cantidad)> entregas)
    {
        ArgumentNullException.ThrowIfNull(entregas);
        if (Estado is not (EstadoPedidoVenta.Confirmado or EstadoPedidoVenta.Servido))
        {
            return Resultado.Fallo(Error.Conflicto("pedidoventa.no_confirmado", "Confirma el pedido antes de entregar mercancía."));
        }

        foreach (var (lineaId, cantidad) in entregas)
        {
            var linea = _lineas.SingleOrDefault(l => l.Id == lineaId);
            if (linea is null)
            {
                return Resultado.Fallo(Error.Validacion("pedidoventa.linea_desconocida", "Una línea entregada no pertenece al pedido."));
            }

            if (cantidad <= 0m)
            {
                return Resultado.Fallo(Error.Validacion("pedidoventa.entrega_invalida", "La cantidad entregada debe ser mayor que cero."));
            }

            if (cantidad > linea.PendienteServir)
            {
                return Resultado.Fallo(Error.Validacion("pedidoventa.sobre_entrega", linea.CantidadAnulada > 0m
                    ? $"«{linea.Descripcion}» se dio por servida en el pedido {NumeroCompleto}: vuelve a abrirla para entregar más."
                    : $"No puedes entregar más de lo pedido en «{linea.Descripcion}»."));
            }
        }

        foreach (var (lineaId, cantidad) in entregas)
        {
            _lineas.Single(l => l.Id == lineaId).Servir(cantidad);
        }

        Estado = EstadoPedidoVenta.Servido;
        return Resultado.Ok();
    }

    /// <summary>
    /// Deshace lo entregado con un albarán que se anula: vuelve a estar pendiente de servir. Un pedido cancelado sigue cancelado.
    /// </summary>
    /// <returns>Lo que vuelve a quedar por servir de cada línea, para reservarlo de nuevo. Nada si el pedido está cancelado.</returns>
    public IReadOnlyList<(LineaPedidoVenta Linea, decimal Cantidad)> DeshacerEntrega(IReadOnlyList<(Guid LineaId, decimal Cantidad)> entregas)
    {
        ArgumentNullException.ThrowIfNull(entregas);
        var vuelven = new List<(LineaPedidoVenta, decimal)>();
        foreach (var (lineaId, cantidad) in entregas)
        {
            if (_lineas.SingleOrDefault(l => l.Id == lineaId) is { } linea)
            {
                linea.Servir(-cantidad);
                vuelven.Add((linea, cantidad));
            }
        }

        if (Estado is EstadoPedidoVenta.Cancelado)
        {
            SoltarPresupuestos();
            return [];
        }

        RecalcularEstado();
        return vuelven;
    }

    /// <summary>Anota lo entregado que no se va a facturar o, con cantidades negativas, lo que al final sí.</summary>
    public void AnotarSinFactura(IReadOnlyList<(Guid LineaId, decimal Cantidad)> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        foreach (var (lineaId, cantidad) in lineas)
        {
            _lineas.SingleOrDefault(l => l.Id == lineaId)?.NoFacturar(cantidad);
        }

        if (Estado is not (EstadoPedidoVenta.Cancelado or EstadoPedidoVenta.Borrador))
        {
            RecalcularEstado();
        }
    }

    /// <summary>
    /// Lo pedido y aún sin servir, en euros, sin IVA y por código, a su precio con descuento. Solo cuentan los pedidos confirmados o en curso. Los
    /// cargos y abonos porcentuales van sobre ello.
    /// </summary>
    public IReadOnlyList<BasePorIva> PendienteDeServir() => PendienteDeServir(_ => true);

    /// <param name="seCobra">De cada uno de importe fijo que aún no se ha facturado, si se suma. No, si va a ir en la factura de lo ya entregado.</param>
    internal IReadOnlyList<BasePorIva> PendienteDeServir(Func<LineaCargoVenta, bool> seCobra)
    {
        if (Estado is not (EstadoPedidoVenta.Confirmado or EstadoPedidoVenta.Servido))
        {
            return [];
        }

        var bases = new SumaPorIva();
        foreach (var l in _lineas.Where(l => l.PendienteServir > 0m))
        {
            bases.Sumar(l.CodigoIva, l.BaseDe(l.PendienteServir));
        }

        bases.Sumar(this.CargosDe(Lineas.Where(l => l.PendienteServir > 0m).Select(l => l.ParaCargos(l.PendienteServir)).ToList(), c => bases.Total != 0m && seCobra(c)));
        return bases.Bases(Moneda);
    }

    /// <summary>Se ha entregado algo: se factura lo entregado, no el pedido.</summary>
    public bool HayEntregas => _lineas.Any(l => l.CantidadServida > 0m);

    /// <summary>
    /// Lo que se factura ahora del pedido. Si se entregó algo con albarán, se factura <b>lo entregado y
    /// aún no facturado</b> (lo que quede por entregar se facturará con su albarán). Si no se entregó
    /// nada, es una venta directa: se factura todo lo pendiente y la mercancía sale con la propia factura.
    /// </summary>
    public IReadOnlyList<LineaAFacturarPedido> PendienteDeFacturar()
    {
        var conAlbaranes = HayEntregas;
        return Lineas
            .Select(l => conAlbaranes
                ? new LineaAFacturarPedido(l, l.ServidoSinFacturar, l.ServidoSinFacturar)
                : new LineaAFacturarPedido(l, l.PendienteFacturar, 0m))
            .Where(x => x.Cantidad > 0m)
            .ToList();
    }

    /// <summary>Comprueba que el pedido se puede facturar ahora y devuelve lo que se facturaría.</summary>
    public Resultado<IReadOnlyList<LineaAFacturarPedido>> PrepararFactura()
    {
        if (Estado is EstadoPedidoVenta.Facturado)
        {
            return Resultado.Fallo<IReadOnlyList<LineaAFacturarPedido>>(Error.Conflicto("pedidoventa.ya_facturado", "El pedido ya está facturado."));
        }

        if (Estado is EstadoPedidoVenta.Cancelado)
        {
            return Resultado.Fallo<IReadOnlyList<LineaAFacturarPedido>>(Error.Conflicto("pedidoventa.cancelado", "El pedido está cancelado."));
        }

        if (Estado is EstadoPedidoVenta.Borrador)
        {
            return Resultado.Fallo<IReadOnlyList<LineaAFacturarPedido>>(Error.Conflicto("pedidoventa.no_confirmado", "Confirma el pedido antes de facturarlo."));
        }

        var lineas = PendienteDeFacturar();
        if (lineas.Count == 0)
        {
            return Resultado.Fallo<IReadOnlyList<LineaAFacturarPedido>>(Error.Conflicto("pedidoventa.nada_que_facturar",
                "Las entregas ya están facturadas. Entrega el resto con un albarán para facturarlo."));
        }

        return Resultado.Ok(lineas);
    }

    /// <summary>¿Se puede facturar algo que aún no se ha entregado? La mercancía sale con la factura.</summary>
    public Resultado PuedeFacturarseSinEntregar() => Estado switch
    {
        EstadoPedidoVenta.Confirmado or EstadoPedidoVenta.Servido => Resultado.Ok(),
        EstadoPedidoVenta.Borrador => Resultado.Fallo(Error.Conflicto("pedidoventa.no_confirmado", $"Confirma el pedido {NumeroCompleto} antes de facturarlo.")),
        EstadoPedidoVenta.Cancelado => Resultado.Fallo(Error.Conflicto("pedidoventa.cancelado", $"El pedido {NumeroCompleto} está cancelado.")),
        _ => Resultado.Fallo(Error.Conflicto("pedidoventa.ya_facturado", $"El pedido {NumeroCompleto} ya está facturado.")),
    };

    /// <summary>
    /// Registra la factura emitida con lo que facturó de cada línea. Lo que no tenía albarán (venta
    /// directa) queda servido por la propia factura. El pedido pasa a <c>Facturado</c> cuando ya no queda
    /// nada por facturar. A uno cancelado solo se le factura lo que se llegó a entregar, y sigue cancelado.
    /// </summary>
    /// <param name="conCargosFijos">Cobra también los cargos y abonos de importe fijo que le tocan.</param>
    public Resultado Facturar(Guid facturaId, IReadOnlyList<LineaAFacturarPedido> lineas, bool conCargosFijos)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        return Facturar(facturaId, lineas, this.FijosDe(lineas.Select(l => l.Linea.Id), conCargosFijos));
    }

    /// <param name="cargosFijos">Los de importe fijo que cobra.</param>
    internal Resultado Facturar(Guid facturaId, IReadOnlyList<LineaAFacturarPedido> lineas, IReadOnlySet<Guid> cargosFijos)
    {
        if (Estado is EstadoPedidoVenta.Facturado or EstadoPedidoVenta.Borrador
            || (Estado is EstadoPedidoVenta.Cancelado && lineas.Any(l => l.CantidadEntregada < l.Cantidad)))
        {
            return Resultado.Fallo(Error.Conflicto("pedidoventa.estado", "El pedido no admite facturas en su estado actual."));
        }

        foreach (var l in lineas)
        {
            var linea = _lineas.SingleOrDefault(x => x.Id == l.Linea.Id);
            if (linea is null || l.Cantidad <= 0m || l.Cantidad > linea.PendienteFacturar)
            {
                return Resultado.Fallo(Error.Validacion("pedidoventa.factura_invalida", "Una línea a facturar no corresponde al pedido."));
            }
        }

        var orden = _facturaciones.Count == 0 ? 1 : _facturaciones.Max(f => f.Orden) + 1;
        foreach (var l in lineas)
        {
            var linea = _lineas.Single(x => x.Id == l.Linea.Id);
            var servidaConFactura = Math.Max(0m, l.Cantidad - l.CantidadEntregada);
            linea.Facturar(l.Cantidad);
            if (servidaConFactura > 0m)
            {
                linea.Servir(servidaConFactura);
            }

            _facturaciones.Add(new FacturacionPedidoVenta(Guid.NewGuid(), orden, facturaId, linea.Id, l.Cantidad, servidaConFactura));
        }

        if (_cargos.CobrarFijos(cargosFijos, facturaId))
        {
            FacturaCargosId ??= facturaId;
        }

        FacturaId = facturaId;
        if (Estado is not EstadoPedidoVenta.Cancelado)
        {
            RecalcularEstado();
        }

        return Resultado.Ok();
    }

    /// <summary>
    /// Deshace una factura anulada: devuelve a pendiente de facturar lo que facturó y, en una venta
    /// directa, a pendiente de servir lo que salió con ella. Devuelve lo que vuelve a quedar por servir
    /// por línea (para reservar de nuevo el stock). Sin facturaciones de esa factura no hace nada.
    /// </summary>
    public IReadOnlyList<(LineaPedidoVenta Linea, decimal Cantidad)> LiberarFactura(Guid facturaId)
    {
        var deshechas = _facturaciones.Where(f => f.FacturaId == facturaId).ToList();
        var porServir = new List<(LineaPedidoVenta, decimal)>();
        if (deshechas.Count == 0)
        {
            return porServir;
        }

        foreach (var f in deshechas)
        {
            var linea = _lineas.SingleOrDefault(l => l.Id == f.LineaPedidoId);
            if (linea is not null)
            {
                linea.Desfacturar(f.Cantidad, f.CantidadServidaConFactura);
                if (f.CantidadServidaConFactura > 0m)
                {
                    porServir.Add((linea, f.CantidadServidaConFactura));
                }
            }

            _facturaciones.Remove(f);
        }

        if (FacturaCargosId == facturaId)
        {
            FacturaCargosId = null;
        }

        _cargos.ForEach(c => c.Liberar(facturaId));

        if (FacturaId == facturaId)
        {
            FacturaId = _facturaciones.Count > 0 ? _facturaciones.MaxBy(f => f.Orden)!.FacturaId : null;
        }

        if (Estado is EstadoPedidoVenta.Cancelado)
        {
            SoltarPresupuestos();
        }
        else
        {
            RecalcularEstado();
        }

        return porServir;
    }

    private void RecalcularEstado()
    {
        if (_lineas.All(l => l.PendienteFacturar <= 0m) && _lineas.Any(l => l.CantidadFacturada > 0m))
        {
            Estado = EstadoPedidoVenta.Facturado;
        }
        else if (_lineas.Any(l => l.CantidadServida > 0m || l.CantidadFacturada > 0m))
        {
            Estado = EstadoPedidoVenta.Servido;
        }
        else
        {
            Estado = EstadoPedidoVenta.Confirmado;
        }
    }

    /// <summary>
    /// Cancela el pedido. Si ya tiene facturas, cancela lo que queda pendiente (lo facturado sigue
    /// facturado). Un pedido facturado del todo no se cancela. Lo que no ha salido deja de tomarse de su presupuesto.
    /// </summary>
    public Resultado Cancelar()
    {
        if (Estado is EstadoPedidoVenta.Facturado)
        {
            return Resultado.Fallo(Error.Conflicto("pedidoventa.facturado", "No puedes cancelar un pedido facturado."));
        }

        Estado = EstadoPedidoVenta.Cancelado;
        SoltarPresupuestos();
        return Resultado.Ok();
    }
}
