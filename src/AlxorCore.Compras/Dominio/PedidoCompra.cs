using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Compras.Dominio;

/// <summary>Estado de un pedido de compra a proveedor.</summary>
public enum EstadoPedido
{
    Borrador = 1,
    Confirmado = 2,

    /// <summary>
    /// En curso: se ha recibido o facturado una parte (ver <see cref="PedidoCompra.RecibidoCompleto"/> y lo
    /// facturado de cada línea). Admite más recepciones y más facturas.
    /// </summary>
    Recibido = 3,

    /// <summary>Facturado del todo: no queda nada por facturar.</summary>
    Facturado = 4,
    Cancelado = 5,

    /// <summary>
    /// Pendiente de aprobación: se ha intentado confirmar un pedido cuyo importe supera el umbral
    /// configurado. No avanza (no se recibe ni se factura) hasta que un aprobador lo valide.
    /// </summary>
    PendienteAprobacion = 6,
}

/// <summary>Por dónde se le ha hecho llegar un pedido al proveedor.</summary>
public enum ViaEnvioPedido
{
    Email = 1,
    Telefono = 2,
    WhatsApp = 3,

    /// <summary>Se ha hecho en su tienda o en su portal.</summary>
    Web = 4,

    /// <summary>Se le ha dado a su comercial.</summary>
    Comercial = 5,
    Otra = 6,
}

/// <summary>El proveedor tal como era al hacerle el pedido.</summary>
/// <param name="Domicilio">En líneas, como se imprime.</param>
public sealed record ProveedorDelPedido(string? Nif, string? Domicilio);

/// <summary>Quién lo compra, a quién se dirige y cómo lo llama el proveedor.</summary>
/// <param name="AtencionDe">La persona del proveedor.</param>
/// <param name="Referencia">El número de su oferta o de su pedido.</param>
public sealed record GestionDelPedido(Guid? CompradorId, string? CompradorNombre, string? AtencionDe, string? Referencia);

/// <summary>
/// Lo que un pedido de compra abierto tiene pendiente, sin IVA: lo <b>recibido sin facturar</b>, lo que falta
/// por <b>recibir</b> y lo que falta por <b>facturar</b> (que incluye lo recibido sin facturar). Siempre en euros.
/// </summary>
public sealed record PendienteCompraPedido(decimal RecibidoSinFacturar, decimal PendienteRecibir, decimal PendienteFacturar)
{
    public static readonly PendienteCompraPedido Vacio = new(0m, 0m, 0m);

    public bool EstaVacio => RecibidoSinFacturar == 0m && PendienteRecibir == 0m && PendienteFacturar == 0m;
}

/// <summary>Una línea a facturar de un pedido de compra: cuánto se factura y cuánto de ello ya se recibió.</summary>
public sealed record LineaAFacturarCompra(LineaPedido Linea, decimal Cantidad, decimal CantidadRecibida)
{
    /// <summary>De qué líneas de qué albaranes es lo recibido: con el precio que tiene en ellos.</summary>
    public IReadOnlyList<LineaDeAlbaranAFacturar> Recibido { get; init; } = [];

    /// <summary>Si todo entró al precio del pedido, el de la cantidad entera: como lo calcula el proveedor.</summary>
    public decimal Importe => AlPrecioDelPedido ? Linea.ImporteDe(Cantidad) : Recibido.Sum(r => r.Importe) + Linea.ImporteDe(Cantidad - EnAlbaranes);

    /// <summary>El del albarán, si ya se ha recibido. Null solo en los pedidos anteriores a que se guardara.</summary>
    public string? CodigoIva => Recibido.Count > 0 ? Recibido[0].Linea.CodigoIva : Linea.CodigoIva;

    private decimal EnAlbaranes => Recibido.Sum(r => r.Cantidad);

    private bool AlPrecioDelPedido => Recibido.All(r => r.Linea.PrecioUnitario == Linea.PrecioUnitario && r.Linea.Descuento == Linea.Descuento && r.Linea.Descuento2 == Linea.Descuento2);

    /// <summary>La cantidad con su precio definitivo, para calcular sobre ella los conceptos adicionales que van aparte.</summary>
    internal LineaParaCargos ParaConceptos()
    {
        var suya = Linea.ParaConceptos(Cantidad);
        if (AlPrecioDelPedido)
        {
            return suya;
        }

        // En algún albarán entró a otro precio: el medio de todo lo que se factura.
        var resto = Cantidad - EnAlbaranes;
        var bruto = Recibido.Sum(r => r.Cantidad * r.Linea.PrecioUnitario) + (resto * Linea.PrecioUnitario);
        var neto = Recibido.Sum(r => r.Cantidad * r.Linea.PrecioNeto) + (resto * Linea.PrecioNeto);
        return suya with { Precio = bruto / Cantidad, Descuento = bruto == 0m ? 0m : 100m * (1m - (neto / bruto)) };
    }
}

/// <summary>
/// Lo que una factura de compra (registrada como gasto) facturó de una línea del pedido, o de uno de los conceptos adicionales que van aparte. Si el
/// gasto se anula, el pedido deshace exactamente esto.
/// </summary>
public sealed class FacturacionPedidoCompra
{
    private FacturacionPedidoCompra()
    {
    }

    internal FacturacionPedidoCompra(int orden, Guid gastoId, LineaAFacturarCompra linea)
        : this(orden, gastoId) => (LineaPedidoId, Cantidad) = (linea.Linea.Id, linea.Cantidad);

    internal FacturacionPedidoCompra(int orden, Guid gastoId, ConceptoAFacturarCompra concepto)
        : this(orden, gastoId) => (ConceptoId, Cantidad, Importe) = (concepto.Concepto.Id, concepto.Calculado.Cantidad, concepto.Importe);

    private FacturacionPedidoCompra(int orden, Guid gastoId)
    {
        Id = Guid.NewGuid();
        Orden = orden;
        GastoId = gastoId;
    }

    public Guid Id { get; private set; }

    /// <summary>Número de orden de la factura dentro del pedido (1 = la primera); igual en todas sus líneas.</summary>
    public int Orden { get; private set; }

    /// <summary>Gasto (factura de compra) que lo facturó.</summary>
    public Guid GastoId { get; private set; }

    /// <summary>Null si es de un concepto adicional.</summary>
    public Guid? LineaPedidoId { get; private set; }

    /// <summary>Null si es de una línea.</summary>
    public Guid? ConceptoId { get; private set; }

    /// <summary>De un concepto, los kilos, unidades, bultos o palés por los que se cobró; uno si es un importe o un tanto por ciento.</summary>
    public decimal Cantidad { get; private set; }

    /// <summary>De un concepto, lo que se facturó por él en la moneda del pedido.</summary>
    public decimal? Importe { get; private set; }
}

/// <summary>
/// Pedido de compra a un proveedor. Se confirma, se va recibiendo (albaranes) y finalmente se
/// factura. Congela el nombre del proveedor. Segundo eslabón de la cadena de compras. Sus importes van en su moneda.
/// </summary>
public sealed class PedidoCompra : RaizAgregadoEmpresa<Guid>, IDocumentoConMoneda
{
    public const int LongitudMaximaUnidad = 20;
    public const int LongitudMaximaReferencia = 60;

    /// <summary>
    /// Decimales del precio de una línea. Son más que los de un precio de venta porque el proveedor puede ponerlo por cientos o
    /// por miles: 12,35 € cada 1.000 son 0,01235 € la unidad.
    /// </summary>
    public const int DecimalesPrecio = 6;
    public const int LongitudMaximaTexto = 200;
    public const int LongitudMaximaDomicilio = 400;
    public const int LongitudMaximaDireccionEntrega = 300;

    /// <summary>De la referencia que da el proveedor al pedido entero.</summary>
    public const int LongitudMaximaReferenciaPedido = 60;
    public const int LongitudMaximaPersona = 120;
    public const int LongitudMaximaMotivo = 200;
    public const int LongitudMaximaDestinatarios = 300;
    private readonly List<LineaPedido> _lineas = new();
    private readonly List<FacturacionPedidoCompra> _facturaciones = new();
    private readonly List<ConceptoDeCompra> _conceptos = new();

    private PedidoCompra(Guid id) : base(id, Guid.Empty) { ProveedorTexto = null!; }

    private PedidoCompra(Guid id, Guid empresaId, Guid? proveedorId, string proveedorTexto, DateOnly fecha,
        int ejercicio, int numero, string? serie, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        ProveedorId = proveedorId;
        ProveedorTexto = proveedorTexto;
        Fecha = fecha;
        Ejercicio = ejercicio;
        Numero = numero;
        Serie = string.IsNullOrWhiteSpace(serie) ? null : serie.Trim().ToUpperInvariant();
        Estado = EstadoPedido.Borrador;
        CreadoEn = ahora;
    }

    public Guid? ProveedorId { get; private set; }

    public string ProveedorTexto { get; private set; }

    public DateOnly Fecha { get; private set; }

    /// <summary>Ejercicio (año) del pedido.</summary>
    public int Ejercicio { get; private set; }

    /// <summary>El que le tocó en su serie ese año.</summary>
    public int Numero { get; private set; }

    /// <summary>Prefijo de serie asignado (opcional); si es nulo, el número se muestra sin prefijo.</summary>
    public string? Serie { get; private set; }

    /// <summary>Número mostrable: con prefijo de serie si lo hay, o el número correlativo a secas.</summary>
    public string NumeroCompleto => NumeroDe(Serie, Ejercicio, Numero);

    public static string NumeroDe(string? serie, int ejercicio, int numero) =>
        serie is { Length: > 0 } ? $"{serie}{ejercicio}/{numero:D5}" : numero.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public EstadoPedido Estado { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    // ----------------------------------------------------------------- Cabecera de gestión
    // El pedido de compra es el origen del ciclo de aprovisionamiento: lleva la cabecera logística que
    // el albarán de recepción (y la factura de compra) heredan si no se indica otra cosa.
    public const int LongitudMaximaObservaciones = 1000;

    /// <summary>NIF del proveedor al hacer el pedido. Null en los anteriores a que se guardara.</summary>
    public string? ProveedorNif { get; private set; }

    /// <summary>Domicilio del proveedor al hacer el pedido, en líneas.</summary>
    public string? ProveedorDomicilio { get; private set; }

    /// <summary>Cuándo se espera la mercancía. Null = sin fecha.</summary>
    public DateOnly? FechaPrevista { get; private set; }

    /// <summary>A dónde se ha de llevar, si no es al almacén.</summary>
    public string? DireccionEntrega { get; private set; }

    /// <summary>Quién lo compra: un usuario de la empresa.</summary>
    public Guid? CompradorId { get; private set; }

    public string? CompradorNombre { get; private set; }

    /// <summary>A qué persona del proveedor se dirige.</summary>
    public string? AtencionDe { get; private set; }

    /// <summary>El número de la oferta o del pedido en el proveedor.</summary>
    public string? Referencia { get; private set; }

    /// <summary>Cómo se paga este pedido. Null = como diga la ficha del proveedor.</summary>
    public Guid? FormaPagoId { get; private set; }

    public string? FormaPagoNombre { get; private set; }

    /// <summary>Notas que no salen de la empresa.</summary>
    public string? NotasInternas { get; private set; }

    public string Divisa { get; private set; } = DivisasConocidas.Euro;

    /// <summary>Euros que vale una unidad de la divisa.</summary>
    public decimal Cambio { get; private set; } = 1m;

    /// <summary>El cambio se ha acordado con el proveedor: es también el de lo que se reciba y se facture de este pedido.</summary>
    public bool CambioPactado { get; private set; }

    public MonedaDocumento Moneda => new(Divisa, Cambio, CambioPactado);

    /// <summary>Cuándo se le mandó al proveedor la última vez. Null = no se le ha mandado.</summary>
    public DateTimeOffset? EnviadoEn { get; private set; }

    /// <summary>A qué direcciones o a quién.</summary>
    public string? EnviadoA { get; private set; }

    public ViaEnvioPedido? EnviadoPor { get; private set; }

    /// <summary>Cuándo cambió por última vez algo de lo que ve el proveedor.</summary>
    public DateTimeOffset? ModificadoEn { get; private set; }

    /// <summary>El proveedor tiene un pedido que ya no es este: ha cambiado desde que se le mandó.</summary>
    public bool CambiadoTrasEnviar => EnviadoEn is { } envio && ModificadoEn > envio;

    /// <summary>Almacén previsto de entrada de la mercancía. Null = sin almacén.</summary>
    public Guid? AlmacenId { get; private set; }

    /// <summary>Nombre del almacén previsto de entrada. Null = sin almacén.</summary>
    public string? AlmacenNombre { get; private set; }

    /// <summary>Condición de entrega (Incoterms 2020). Null = sin indicar.</summary>
    public string? Incoterm { get; private set; }

    /// <summary>Transportista previsto de la recepción (snapshot). Null = sin transportista.</summary>
    public Guid? TransportistaId { get; private set; }

    /// <summary>Nombre del transportista previsto. Null = sin transportista.</summary>
    public string? TransportistaNombre { get; private set; }

    /// <summary>Condición de portes (quién paga el transporte). Informativa.</summary>
    public PortesCompra Portes { get; private set; }

    /// <summary>Centro de coste al que se imputa el pedido (dimensión analítica). Null = sin centro.</summary>
    public Guid? CentroCosteId { get; private set; }

    /// <summary>Observaciones del pedido, que se imprimen en el documento. Opcional.</summary>
    public string? Observaciones { get; private set; }

    /// <summary>Fija el almacén previsto de entrada (id y nombre). Null/vacío = sin almacén.</summary>
    public void EstablecerAlmacen(Guid? almacenId, string? almacenNombre)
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
    }

    /// <summary>Fija la condición de entrega: Incoterm, transportista previsto y condición de portes.</summary>
    public void EstablecerExpedicion(string? incoterm, Guid? transportistaId, string? transportistaNombre, PortesCompra portes)
    {
        var codigo = incoterm?.Trim().ToUpperInvariant();
        Incoterm = !string.IsNullOrWhiteSpace(codigo) && AlbaranCompra.IncotermsValidos.Contains(codigo) ? codigo : null;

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

    /// <summary>Pone las observaciones, que se imprimen, y las notas internas, que no.</summary>
    public Resultado EstablecerNotas(string? observaciones, string? internas)
    {
        if (NoCabe(observaciones, LongitudMaximaObservaciones, "Las observaciones no pueden") is { } observadas)
        {
            return Resultado.Fallo(observadas);
        }

        if (NoCabe(internas, LongitudMaximaObservaciones, "Las notas internas no pueden") is { } notas)
        {
            return Resultado.Fallo(notas);
        }

        (Observaciones, NotasInternas) = (Limpio(observaciones), Limpio(internas));
        return Resultado.Ok();
    }

    /// <summary>Fija quién era el proveedor: su NIF y su domicilio de hoy no cambian los del pedido.</summary>
    public void EstablecerProveedor(ProveedorDelPedido proveedor)
    {
        ArgumentNullException.ThrowIfNull(proveedor);
        (ProveedorNif, ProveedorDomicilio) = (Recortar(proveedor.Nif, 20), Recortar(proveedor.Domicilio, LongitudMaximaDomicilio));
    }

    /// <summary>Dice cuándo se espera y a dónde se ha de llevar. Sin dirección, al almacén.</summary>
    public Resultado EstablecerEntrega(DateOnly? fechaPrevista, string? direccion)
    {
        if (NoCabe(direccion, LongitudMaximaDireccionEntrega, "La dirección de entrega no puede") is { } larga)
        {
            return Resultado.Fallo(larga);
        }

        if (fechaPrevista < Fecha)
        {
            return Resultado.Fallo(Error.Validacion("pedido.entrega_anterior", "La fecha de entrega no puede ser anterior a la del pedido."));
        }

        (FechaPrevista, DireccionEntrega) = (fechaPrevista, Limpio(direccion));
        return Resultado.Ok();
    }

    public Resultado EstablecerGestion(GestionDelPedido gestion)
    {
        ArgumentNullException.ThrowIfNull(gestion);
        if (NoCabe(gestion.AtencionDe, LongitudMaximaPersona, "El nombre del contacto no puede") is { } persona)
        {
            return Resultado.Fallo(persona);
        }

        if (NoCabe(gestion.Referencia, LongitudMaximaReferenciaPedido, "La referencia del proveedor no puede") is { } referencia)
        {
            return Resultado.Fallo(referencia);
        }

        (CompradorId, CompradorNombre) = gestion.CompradorId is { } c && c != Guid.Empty ? ((Guid?)c, Recortar(gestion.CompradorNombre, Autor.LongitudMaximaNombre)) : (null, null);
        (AtencionDe, Referencia) = (Limpio(gestion.AtencionDe), Limpio(gestion.Referencia));
        return Resultado.Ok();
    }

    /// <summary>Fija cómo se paga este pedido. Null/vacío = como diga la ficha del proveedor.</summary>
    public void EstablecerFormaPago(Guid? formaPagoId, string? nombre) =>
        (FormaPagoId, FormaPagoNombre) = formaPagoId is { } f && f != Guid.Empty ? ((Guid?)f, Recortar(nombre, LongitudMaximaTexto)) : (null, null);

    /// <summary>Dice en qué moneda está. Sus importes ya han de estar en ella. Con algo recibido o facturado ya no pasa a otra ni cambia de tipo.</summary>
    public Resultado EstablecerMoneda(MonedaDocumento moneda)
    {
        ArgumentNullException.ThrowIfNull(moneda);
        if (moneda == Moneda)
        {
            return Resultado.Ok();
        }

        if (ConMovimiento)
        {
            return Resultado.Fallo(Error.Conflicto("pedido.divisa_con_recepciones", $"El pedido {NumeroCompleto} ya tiene recepciones o facturas en {Divisa}: no se pueden cambiar su divisa ni su cambio."));
        }

        (Divisa, Cambio, CambioPactado) = moneda;
        return Resultado.Ok();
    }

    /// <summary>Anota que se le ha mandado al proveedor.</summary>
    public Resultado MarcarEnviado(ViaEnvioPedido via, string? destinatarios, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        return MarcarEnviado(via, destinatarios, reloj.AhoraUtc);
    }

    /// <param name="cuando">El momento en el que se leyó lo que se le ha mandado: lo que haya cambiado desde entonces, no lo tiene.</param>
    public Resultado MarcarEnviado(ViaEnvioPedido via, string? destinatarios, DateTimeOffset cuando)
    {
        if (PorQueNoSeEnvia(Estado) is { } no)
        {
            return Resultado.Fallo(no);
        }

        (EnviadoEn, EnviadoA, EnviadoPor) = (cuando, Recortar(destinatarios, LongitudMaximaDestinatarios), via);
        return Resultado.Ok();
    }

    /// <summary>Por qué no se le puede mandar al proveedor un pedido en ese estado. Null = se puede.</summary>
    public static Error? PorQueNoSeEnvia(EstadoPedido estado) => estado switch
    {
        EstadoPedido.Cancelado => Error.Conflicto("pedido.sin_confirmar", "El pedido está cancelado."),
        EstadoPedido.Borrador => Error.Conflicto("pedido.sin_confirmar", "Confirma el pedido antes de enviarlo."),
        EstadoPedido.PendienteAprobacion => Error.Conflicto("pedido.sin_confirmar", "El pedido está pendiente de aprobación: todavía no se puede enviar."),
        _ => null,
    };

    /// <summary>Cuándo se le reclamó al proveedor por última vez lo que falta por entregar. Null = nunca.</summary>
    public DateTimeOffset? ReclamadoEn { get; private set; }

    /// <summary>Anota que se le ha reclamado al proveedor lo que falta por entregar.</summary>
    public Resultado Reclamar(DateTimeOffset cuando)
    {
        if (PorQueNoSeEnvia(Estado) is { } no)
        {
            return Resultado.Fallo(no);
        }

        if (!_lineas.Any(SeEspera))
        {
            return Resultado.Fallo(SinPendiente(NumeroCompleto));
        }

        ReclamadoEn = cuando;
        return Resultado.Ok();
    }

    public static Error SinPendiente(string pedido) => Error.Conflicto("pedido.sin_pendiente", $"El pedido {pedido} no tiene mercancía pendiente de recibir.");

    /// <summary>Lo que se marcó como enviado no se había enviado.</summary>
    public void DesmarcarEnviado() => (EnviadoEn, EnviadoA, EnviadoPor) = (null, null, null);

    /// <summary>Todo lo que ve el proveedor, en un texto: si no cambia, no hay que volver a mandárselo.</summary>
    public string LoQueVeElProveedor() => string.Join('\u001f', new object?[]
    {
        Fecha, FechaPrevista, DireccionEntrega, AlmacenNombre, AtencionDe, Referencia, FormaPagoNombre, Observaciones, Divisa, Incoterm, TransportistaNombre, Portes,
    }.Concat(Lineas.SelectMany(l => new object?[]
    {
        l.ProductoId, l.ReferenciaProveedor, l.Descripcion, l.CantidadEnPie, l.Unidad, l.PrecioUnitario, l.Descuento, l.Descuento2, l.CodigoIva, l.AlmacenNombre, l.FechaPrevista,
    })).Concat(ConceptosAparte.SelectMany(c => new object?[] { c.Cargo.Concepto, c.Cantidad, c.Precio, c.Cargo.CodigoIva, c.Cargo.LineaId })).Select(v => Convert.ToString(v, System.Globalization.CultureInfo.InvariantCulture)));

    public void AnotarCambio(IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        ModificadoEn = reloj.AhoraUtc;
    }

    private static Error? NoCabe(string? texto, int maximo, string que) =>
        texto?.Trim().Length > maximo ? Error.Validacion("pedido.texto_largo", $"{que} pasar de {maximo} caracteres.") : null;

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static string? Recortar(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var limpio = valor.Trim();
        return limpio.Length > max ? limpio[..max] : limpio;
    }

    public IReadOnlyList<LineaPedido> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    /// <summary>Lo que cada factura de compra (gasto) facturó de cada línea: un pedido puede facturarse en varias veces.</summary>
    public IReadOnlyList<FacturacionPedidoCompra> Facturaciones => _facturaciones;

    /// <summary>¿Lo ha facturado ya el proveedor? Uno de importe fijo no se vuelve a facturar.</summary>
    public bool ConceptoFacturado(Guid conceptoId) => _facturaciones.Exists(f => f.ConceptoId == conceptoId);

    /// <summary>Gastos (facturas de compra) generados desde el pedido, sin repetir y en orden.</summary>
    public IReadOnlyList<Guid> GastoIds => _facturaciones.OrderBy(f => f.Orden).Select(f => f.GastoId).Distinct().ToList();

    /// <summary>Todos sus conceptos adicionales, en el orden en que se aplican: los que van aparte y los que ya van en el precio o en el coste de sus líneas.</summary>
    public IReadOnlyList<ConceptoDeCompra> Conceptos => _conceptos.OrderBy(c => c.Orden).ToList();

    /// <summary>Los que van aparte, calculados sobre todo el pedido sin lo que se ha cerrado.</summary>
    public IReadOnlyList<CargoAparte> ConceptosAparte => CalculoCargos.Aparte(Conceptos.Select(c => c.Datos()).ToList(), Lineas.Select(l => l.ParaConceptos(l.CantidadEnPie)).ToList());

    /// <summary>Lo que suman las líneas, sin lo que se ha cerrado, en su moneda.</summary>
    public decimal NetoLineas => Redondeo.Dos(_lineas.Sum(l => l.Importe));

    /// <summary>Lo que suma el pedido sin IVA y en su moneda: las líneas y los conceptos adicionales que van aparte.</summary>
    public decimal Total => Redondeo.Dos(NetoLineas + ConceptosAparte.Sum(c => c.Importe));

    /// <summary>Lo mismo en euros: con lo que se mide si necesita aprobación.</summary>
    public decimal TotalEnEuros => Moneda.AEuros(Total);

    /// <summary>No queda nada por recibir: todo ha entrado o se ha cerrado.</summary>
    public bool RecibidoCompleto => _lineas.Count > 0 && _lineas.All(l => l.PendienteRecibir <= 0m);

    /// <summary>¿Se ha recibido, facturado o cerrado algo? Entonces su fecha y su moneda ya no cambian.</summary>
    public bool ConMovimiento => _lineas.Any(l => l.ConMovimiento);

    public bool HayRecepciones => _lineas.Any(l => l.CantidadRecibida > 0m);

    /// <summary>Está en firme y falta por recibir algo de esa línea. Si ya se ha facturado del todo, solo se esperan los artículos: un servicio no llega.</summary>
    public bool SeEspera(LineaPedido linea)
    {
        ArgumentNullException.ThrowIfNull(linea);
        return linea.PendienteRecibir > 0m && (Estado is EstadoPedido.Confirmado or EstadoPedido.Recibido || (Estado is EstadoPedido.Facturado && linea.ProductoId is not null));
    }

    public const string RecibidoParcial = "RecibidoParcial";
    public const string FacturadoParcial = "FacturadoParcial";
    public const string SinFactura = "SinFactura";

    /// <summary>No le queda nada por facturar, pero porque todo lo recibido se ha cerrado sin factura.</summary>
    private bool CerradoSinFactura => Estado is EstadoPedido.Facturado && _lineas.TrueForAll(l => l.CantidadFacturada <= 0m);

    /// <summary>
    /// En qué está. Como <see cref="Estado"/>, pero «Recibido» solo lo es del todo: a medias dice si se ha recibido o facturado una parte. Tampoco dice
    /// facturado lo que se ha cerrado sin factura.
    /// </summary>
    public string Situacion => CerradoSinFactura ? SinFactura : Estado is not EstadoPedido.Recibido || RecibidoCompleto ? Estado.ToString() : HayRecepciones ? RecibidoParcial : FacturadoParcial;

    /// <summary>El día en que se espera una línea: el suyo o el del pedido.</summary>
    public DateOnly? FechaPrevistaDe(LineaPedido linea)
    {
        ArgumentNullException.ThrowIfNull(linea);
        return linea.FechaPrevista ?? FechaPrevista;
    }

    /// <summary>El almacén en el que ha de entrar una línea: el suyo o el del pedido.</summary>
    public Guid? AlmacenDe(LineaPedido linea)
    {
        ArgumentNullException.ThrowIfNull(linea);
        return linea.AlmacenId ?? AlmacenId;
    }

    /// <summary>Si el pedido sigue abierto con el proveedor: confirmado, en curso o pendiente de aprobación.</summary>
    public bool EstaAbierto => Estado is EstadoPedido.Confirmado or EstadoPedido.Recibido or EstadoPedido.PendienteAprobacion;

    /// <summary>
    /// Lo que el pedido tiene pendiente, sin IVA, a su precio y en euros: de cada línea, lo recibido y aún sin facturar,
    /// lo que falta por recibir y lo que falta por facturar. Vacío si el pedido no está abierto.
    /// </summary>
    public PendienteCompraPedido Pendiente()
    {
        if (!EstaAbierto)
        {
            return PendienteCompraPedido.Vacio;
        }

        decimal recibido = 0m, porRecibir = 0m, porFacturar = 0m;
        foreach (var l in _lineas.Where(l => l.Cantidad > 0m))
        {
            recibido += l.ImporteDe(l.RecibidoSinFacturar);
            porRecibir += l.ImporteDe(l.PendienteRecibir);
            porFacturar += l.ImporteDe(l.PendienteFacturar);
        }

        porFacturar += CalcularConceptos(Lineas.Where(l => l.PendienteFacturar > 0m).Select(l => l.ParaConceptos(l.PendienteFacturar))).Sum(c => c.Importe);
        return new PendienteCompraPedido(Moneda.AEuros(recibido), Moneda.AEuros(porRecibir), Moneda.AEuros(porFacturar));
    }

    public static Resultado<PedidoCompra> Crear(Guid empresaId, Guid? proveedorId, string? proveedorTexto,
        DateOnly fecha, int numero, IReadOnlyList<(Guid? ProductoId, string Descripcion, decimal Cantidad, decimal Precio)> lineas, IReloj reloj, string? serie = null)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        return Crear(empresaId, proveedorId, proveedorTexto, fecha, numero,
            lineas.Select(l => new DatosLineaCompra(l.ProductoId, l.Descripcion, l.Cantidad, l.Precio)).ToList(), reloj, serie);
    }

    public static Resultado<PedidoCompra> Crear(Guid empresaId, Guid? proveedorId, string? proveedorTexto,
        DateOnly fecha, int numero, IReadOnlyList<DatosLineaCompra> lineas, IReloj reloj, string? serie = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentNullException.ThrowIfNull(lineas);
        if (string.IsNullOrWhiteSpace(proveedorTexto))
        {
            return Resultado.Fallo<PedidoCompra>(Error.Validacion("pedido.proveedor_vacio", "El proveedor es obligatorio."));
        }

        if (lineas.Count == 0)
        {
            return Resultado.Fallo<PedidoCompra>(Error.Validacion("pedido.sin_lineas", "El pedido necesita al menos una línea."));
        }

        if (lineas.Select(l => l.NoValida()).FirstOrDefault(e => e is not null) is { } noVale)
        {
            return Resultado.Fallo<PedidoCompra>(noVale);
        }

        var pedido = new PedidoCompra(Guid.NewGuid(), empresaId, proveedorId, proveedorTexto.Trim(), fecha, fecha.Year, numero, serie, reloj.AhoraUtc);
        pedido._lineas.AddRange(lineas.Select((l, i) => new LineaPedido(i + 1, l)));

        return Resultado.Ok(pedido);
    }

    /// <summary>Mientras no se haya facturado del todo se le puede cambiar todo menos lo que ya se ha recibido o facturado.</summary>
    public Resultado PuedeCambiarse() => Estado switch
    {
        EstadoPedido.Cancelado => Resultado.Fallo(Error.Conflicto("pedido.cerrado", "El pedido está cancelado.")),
        EstadoPedido.Facturado => Resultado.Fallo(Error.Conflicto("pedido.cerrado", "El pedido ya está facturado.")),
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
            return Resultado.Fallo(Error.Validacion("pedido.otro_anio", $"El número {NumeroCompleto} es de {Ejercicio}: para otro año, cancélalo y crea uno nuevo."));
        }

        if (ConMovimiento)
        {
            return Resultado.Fallo(Error.Conflicto("pedido.fecha_con_recepciones", "El pedido ya tiene recepciones o facturas: su fecha no se puede cambiar."));
        }

        Fecha = fecha;
        return Resultado.Ok();
    }

    /// <summary>
    /// Deja el pedido con esas líneas: las que no estén se quitan. De lo que ya se ha recibido, facturado o cerrado solo cambian el texto, el almacén, el día y
    /// cuánto se pide, y no puede quedar por debajo de lo que ha entrado.
    /// </summary>
    public Resultado CambiarLineas(IReadOnlyList<DatosLineaCompra> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (PuedeCambiarse() is { EsFallo: true } no)
        {
            return no;
        }

        if (lineas.Count == 0)
        {
            return Resultado.Fallo(Error.Validacion("pedido.sin_lineas", "El pedido necesita al menos una línea: si no procede, cancélalo."));
        }

        var suyas = _lineas.ToDictionary(l => l.Id);
        var siguen = lineas.Select(l => l.LineaId).OfType<Guid>().ToList();
        if (siguen.Distinct().Count() != siguen.Count || siguen.Exists(id => !suyas.ContainsKey(id)))
        {
            return Resultado.Fallo(Error.Validacion("pedido.linea_desconocida", "Una de las líneas no es de este pedido."));
        }

        if (lineas.Select(l => l.NoValida() ?? (l.LineaId is { } id ? suyas[id].NoVaConLoRecibido(l) : null)).FirstOrDefault(e => e is not null) is { } noVale)
        {
            return Resultado.Fallo(noVale);
        }

        var fuera = _lineas.Where(l => !siguen.Contains(l.Id)).ToList();
        if (fuera.Find(l => l.ConMovimiento) is { } recibida)
        {
            return Resultado.Fallo(Error.Conflicto("pedido.linea_recibida",
                $"«{recibida.Descripcion}» tiene cantidades recibidas o facturadas: no se puede eliminar. Si no se va a recibir más, cierra su pendiente."));
        }

        fuera.ForEach(l => _lineas.Remove(l));
        for (var i = 0; i < lineas.Count; i++)
        {
            var l = lineas[i];
            if (l.LineaId is { } sigue)
            {
                suyas[sigue].Cambiar(i + 1, l);
            }
            else
            {
                _lineas.Add(new LineaPedido(i + 1, l));
            }
        }

        if (Estado is EstadoPedido.Confirmado or EstadoPedido.Recibido)
        {
            RecalcularEstado();
        }

        return Resultado.Ok();
    }

    /// <summary>
    /// Pone los conceptos adicionales del pedido en lugar de los que tenía. Los que entran en el precio o en el coste han de estar ya repartidos en sus líneas
    /// (<see cref="ConceptosDePedido.Repartir"/>).
    /// </summary>
    public Resultado EstablecerConceptos(IReadOnlyList<DatosConceptoCompra> conceptos)
    {
        ArgumentNullException.ThrowIfNull(conceptos);
        if (PuedeCambiarse() is { EsFallo: true } no)
        {
            return no;
        }

        if ((DatosCargo.NoCaben(conceptos.Select(c => c.Datos).ToList(), _lineas.Select(l => l.Id)) ?? NoAdmiteConceptos(conceptos)) is { } noVale)
        {
            return Resultado.Fallo(noVale);
        }

        var suyos = _conceptos.ToDictionary(c => c.Id);
        _conceptos.RemoveAll(c => !conceptos.Any(x => x.Id == c.Id));
        for (var i = 0; i < conceptos.Count; i++)
        {
            if (conceptos[i].Id is { } id)
            {
                suyos[id].Cambiar(i + 1, conceptos[i].Datos);
            }
            else
            {
                _conceptos.Add(new ConceptoDeCompra(i + 1, conceptos[i].Datos));
            }
        }

        return Resultado.Ok();
    }

    /// <summary>
    /// Por qué no puede quedarse con esos conceptos adicionales. Los que ya se han facturado, y los repartidos en mercancía que se ha recibido o facturado, no
    /// cambian; ni se puede repartir otro en ella.
    /// </summary>
    internal Error? NoAdmiteConceptos(IReadOnlyList<DatosConceptoCompra> conceptos)
    {
        var quedan = conceptos.Where(c => c.Id is not null).Select(c => c.Id!.Value).ToList();
        if (quedan.Distinct().Count() != quedan.Count || quedan.Exists(id => !_conceptos.Exists(c => c.Id == id)))
        {
            return Error.Validacion("pedido.concepto_desconocido", "Uno de los conceptos adicionales no es de este pedido.");
        }

        var facturados = _facturaciones.Where(f => f.ConceptoId is not null).Select(f => f.ConceptoId!.Value).ToHashSet();
        foreach (var antes in _conceptos)
        {
            var ahora = conceptos.FirstOrDefault(c => c.Id == antes.Id)?.Datos;
            if (ahora is not null && Igual(antes.Datos(), ahora))
            {
                continue;
            }

            if (facturados.Contains(antes.Id))
            {
                return Error.Conflicto("pedido.concepto_facturado", $"«{antes.Concepto}» ya está facturado: no se puede modificar ni eliminar.");
            }

            if (YaEnMercancia(antes.Datos()))
            {
                return Error.Conflicto("pedido.concepto_repartido", $"«{antes.Concepto}» ya está repercutido en mercancía recibida o facturada: no se puede modificar ni eliminar.");
            }
        }

        // Uno que se añade, o que hasta ahora no iba en la mercancía.
        return conceptos.FirstOrDefault(c => YaEnMercancia(c.Datos) && (c.Id is not { } id || !YaEnMercancia(_conceptos.Find(x => x.Id == id)!.Datos())))?.Datos is { } tarde
            ? Error.Conflicto("pedido.concepto_tardio", $"El pedido ya tiene recepciones o facturas: «{tarde.Concepto}» no se puede repercutir en el precio ni en el coste de esa mercancía.") : null;
    }

    /// <summary>¿Va en el precio o en el coste de mercancía que ya se ha recibido, facturado o cerrado?</summary>
    internal bool YaEnMercancia(DatosCargo concepto) =>
        concepto.VaEnLaMercancia && (concepto.LineaId is { } id ? _lineas.Exists(l => l.Id == id && l.ConMovimiento) : ConMovimiento);

    /// <summary>Lo mismo en lo que cuenta para el pedido: a qué cuenta va y quién lo factura se pueden cambiar siempre.</summary>
    private static bool Igual(DatosCargo a, DatosCargo b)
    {
        return Esencial(a) == Esencial(b);

        static DatosCargo Esencial(DatosCargo c) => c with { PorDefecto = false, CodigoIva = c.VaAparte ? c.CodigoIva : string.Empty, Detalle = new DetalleCargo { EnCoste = c.Detalle.EnCoste } };
    }

    /// <summary>
    /// Lo que falta por recibir de esas líneas ya no se recibe: ni se espera, ni se cuenta para reponer, ni se factura. Si del pedido no ha entrado ni se ha
    /// facturado nada, lo que toca es cancelarlo.
    /// </summary>
    /// <param name="lineaIds">Null = todas las que tengan algo por recibir.</param>
    public Resultado CerrarPendiente(IReadOnlyCollection<Guid>? lineaIds, string? motivo)
    {
        if (Estado is not (EstadoPedido.Confirmado or EstadoPedido.Recibido or EstadoPedido.Facturado))
        {
            return Resultado.Fallo(Error.Conflicto("pedido.estado", Estado is EstadoPedido.Cancelado ? "El pedido está cancelado." : "El pedido no está confirmado: elimina la línea y guárdalo."));
        }

        if (lineaIds?.All(id => _lineas.Exists(l => l.Id == id)) == false)
        {
            return Resultado.Fallo(Error.Validacion("pedido.linea_desconocida", "Una de las líneas no es de este pedido."));
        }

        if (NoCabe(motivo, LongitudMaximaMotivo, "El motivo no puede") is { } largo)
        {
            return Resultado.Fallo(largo);
        }

        var suyas = _lineas.Where(l => l.PendienteRecibir > 0m && lineaIds?.Contains(l.Id) != false).ToList();
        if (suyas.Count == 0)
        {
            return Resultado.Fallo(Error.Conflicto("pedido.nada_por_recibir", "No quedan cantidades pendientes de recibir."));
        }

        if (_lineas.TrueForAll(l => l.CantidadRecibida == 0m && l.CantidadFacturada == 0m && (l.PendienteRecibir == 0m || suyas.Contains(l))))
        {
            return Resultado.Fallo(Error.Conflicto("pedido.nada_recibido", "El pedido no tiene recepciones: si no se va a servir, cancélalo."));
        }

        suyas.ForEach(l => l.Cerrar(Limpio(motivo)));
        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>Lo que se cerró vuelve a esperarse.</summary>
    /// <param name="lineaIds">Null = todas.</param>
    public Resultado ReabrirPendiente(IReadOnlyCollection<Guid>? lineaIds)
    {
        if (Estado is EstadoPedido.Cancelado)
        {
            return Resultado.Fallo(Error.Conflicto("pedido.cerrado", "El pedido está cancelado."));
        }

        var suyas = _lineas.Where(l => l.CantidadAnulada > 0m && lineaIds?.Contains(l.Id) != false).ToList();
        if (suyas.Count == 0)
        {
            return Resultado.Fallo(Error.Conflicto("pedido.nada_que_abrir", "Sin líneas con el pendiente cerrado."));
        }

        suyas.ForEach(l => l.Reabrir());
        RecalcularEstado();
        return Resultado.Ok();
    }

    public Resultado Confirmar()
    {
        if (Estado is not EstadoPedido.Borrador)
        {
            return Resultado.Fallo(Error.Conflicto("pedido.estado", "Solo se confirma un pedido en borrador."));
        }

        Estado = EstadoPedido.Confirmado;
        return Resultado.Ok();
    }

    /// <summary>
    /// Marca el pedido como pendiente de aprobación (al confirmarlo, o al ampliar uno confirmado, supera el umbral configurado). El
    /// pedido queda retenido: no puede recibirse ni facturarse hasta que un aprobador lo valide.
    /// </summary>
    public Resultado MarcarPendienteAprobacion()
    {
        if (Estado is not (EstadoPedido.Borrador or EstadoPedido.Confirmado) || ConMovimiento)
        {
            return Resultado.Fallo(Error.Conflicto("pedido.estado", "Solo se envía a aprobación un pedido sin recepciones ni facturas."));
        }

        Estado = EstadoPedido.PendienteAprobacion;
        return Resultado.Ok();
    }

    /// <summary>Aprueba un pedido pendiente: pasa a confirmado y sigue el curso normal (recibir, facturar).</summary>
    public Resultado Aprobar()
    {
        if (Estado is not EstadoPedido.PendienteAprobacion)
        {
            return Resultado.Fallo(Error.Conflicto("pedido.no_pendiente", "El pedido no está pendiente de aprobación."));
        }

        Estado = EstadoPedido.Confirmado;
        return Resultado.Ok();
    }

    /// <summary>Rechaza un pedido pendiente de aprobación: queda cancelado.</summary>
    public Resultado RechazarAprobacion()
    {
        if (Estado is not EstadoPedido.PendienteAprobacion)
        {
            return Resultado.Fallo(Error.Conflicto("pedido.no_pendiente", "El pedido no está pendiente de aprobación."));
        }

        Estado = EstadoPedido.Cancelado;
        return Resultado.Ok();
    }

    /// <summary>Registra la recepción de cantidades (desde un albarán).</summary>
    /// <param name="exceso">El tanto por ciento sobre lo pedido que se admite de más.</param>
    public Resultado RegistrarRecepcion(IReadOnlyList<(Guid LineaId, decimal Cantidad)> recepciones, decimal exceso = 0m)
    {
        ArgumentNullException.ThrowIfNull(recepciones);
        // Una factura puede llegar antes que la mercancía: un pedido ya facturado sigue admitiendo la
        // recepción de lo que falta por recibir.
        if (Estado is not (EstadoPedido.Confirmado or EstadoPedido.Recibido or EstadoPedido.Facturado))
        {
            return Resultado.Fallo(Error.Conflicto("pedido.no_confirmado", "Confirma el pedido antes de recibir mercancía."));
        }

        foreach (var (lineaId, cantidad) in recepciones)
        {
            var linea = _lineas.SingleOrDefault(l => l.Id == lineaId);
            if (linea is null)
            {
                return Resultado.Fallo(Error.Validacion("pedido.linea_desconocida", "Una línea recibida no pertenece al pedido."));
            }

            if (cantidad <= 0m)
            {
                return Resultado.Fallo(Error.Validacion("pedido.recepcion_invalida", "La cantidad recibida debe ser mayor que cero."));
            }

            // La misma línea puede venir repartida entre varios almacenes.
            var margen = linea.CantidadAnulada > 0m ? 0m : Math.Round(linea.Cantidad * exceso / 100m, 3, MidpointRounding.AwayFromZero);
            if (recepciones.Where(r => r.LineaId == lineaId).Sum(r => r.Cantidad) > Math.Max(0m, linea.CantidadEnPie + margen - linea.CantidadRecibida))
            {
                return Resultado.Fallo(Error.Validacion("pedido.sobre_recepcion", linea.CantidadAnulada > 0m
                    ? $"El pendiente de «{linea.Descripcion}» se cerró en el pedido {NumeroCompleto}: vuelve a abrirlo para recibir más."
                    : exceso > 0m ? $"De «{linea.Descripcion}» quedan {linea.PendienteRecibir.EnEspanol()} por recibir en el pedido {NumeroCompleto} y el exceso admitido es del {exceso.EnEspanol()} %."
                    : $"No puedes recibir más de lo pedido en «{linea.Descripcion}»."));
            }
        }

        foreach (var (lineaId, cantidad) in recepciones)
        {
            _lineas.Single(l => l.Id == lineaId).Recibir(cantidad);
        }

        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>Lo que se había recibido con un albarán vuelve a esperarse: se ha anulado o trae otra cantidad.</summary>
    public void DeshacerRecepcion(IEnumerable<(Guid LineaId, decimal Cantidad)> recepciones)
    {
        ArgumentNullException.ThrowIfNull(recepciones);
        foreach (var (lineaId, cantidad) in recepciones)
        {
            _lineas.Find(l => l.Id == lineaId)?.Desrecibir(cantidad);
        }

        if (Estado is EstadoPedido.Recibido or EstadoPedido.Facturado)
        {
            RecalcularEstado();
        }
    }

    /// <summary>Lo recibido en un albarán que se cierra sin factura ya no se va a facturar.</summary>
    /// <param name="cantidades">Negativas si el albarán se vuelve a abrir.</param>
    public void AnotarSinFactura(IEnumerable<(Guid LineaId, decimal Cantidad)> cantidades)
    {
        ArgumentNullException.ThrowIfNull(cantidades);
        foreach (var (lineaId, cantidad) in cantidades)
        {
            _lineas.Find(l => l.Id == lineaId)?.AnotarSinFactura(cantidad);
        }

        if (Estado is EstadoPedido.Recibido or EstadoPedido.Facturado)
        {
            RecalcularEstado();
        }
    }

    /// <summary>De lo próximo que se reciba de una línea, lo que ya llevan facturas anteriores a la mercancía, de la más antigua a la más reciente.</summary>
    public IReadOnlyList<(Guid GastoId, decimal Cantidad)> FacturadoSinRecibir(Guid lineaId, decimal cantidad)
    {
        var linea = _lineas.Find(l => l.Id == lineaId);
        var queda = linea is null ? 0m : Math.Min(cantidad, linea.CantidadFacturada + linea.CantidadSinFactura - linea.CantidadRecibida);
        var resultado = new List<(Guid, decimal)>();

        // Lo ya recibido lo llevan las primeras facturas.
        var saltar = (linea?.CantidadRecibida ?? 0m) - (linea?.CantidadSinFactura ?? 0m);
        foreach (var f in _facturaciones.Where(f => f.LineaPedidoId == lineaId).OrderBy(f => f.Orden))
        {
            var libre = Math.Max(0m, f.Cantidad - Math.Max(0m, saltar));
            saltar -= f.Cantidad;
            if (Math.Min(libre, queda) is > 0m and var suya)
            {
                resultado.Add((f.GastoId, suya));
                queda -= suya;
            }
        }

        return resultado;
    }

    /// <summary>
    /// Lo que se factura ahora del pedido. Si se recibió algo, se factura <b>lo recibido y aún no
    /// facturado</b> (lo que falte se facturará cuando llegue). Si no se recibió nada (servicios, o la factura
    /// llega antes que la mercancía), se factura todo lo pendiente.
    /// </summary>
    public IReadOnlyList<LineaAFacturarCompra> PendienteDeFacturar()
    {
        var conRecepciones = _lineas.Any(l => l.CantidadRecibida > 0m);
        return Lineas
            .Select(l => conRecepciones
                ? new LineaAFacturarCompra(l, l.RecibidoSinFacturar, l.RecibidoSinFacturar)
                : new LineaAFacturarCompra(l, l.PendienteFacturar, 0m))
            .Where(x => x.Cantidad > 0m)
            .ToList();
    }

    /// <summary>Comprueba que el pedido se puede facturar ahora y devuelve lo que se facturaría.</summary>
    public Resultado<IReadOnlyList<LineaAFacturarCompra>> PrepararFactura()
    {
        if (Estado is EstadoPedido.Facturado)
        {
            return Resultado.Fallo<IReadOnlyList<LineaAFacturarCompra>>(CerradoSinFactura
                ? Error.Conflicto("pedido.nada_que_facturar", "La mercancía del pedido se ha cerrado sin factura: para facturarla, reabre su albarán.")
                : Error.Conflicto("pedido.ya_facturado", "El pedido ya está facturado."));
        }

        if (Estado is not (EstadoPedido.Confirmado or EstadoPedido.Recibido))
        {
            return Resultado.Fallo<IReadOnlyList<LineaAFacturarCompra>>(Error.Conflicto("pedido.no_confirmado", "Confirma el pedido antes de facturarlo."));
        }

        var lineas = PendienteDeFacturar();
        if (lineas.Count == 0)
        {
            return Resultado.Fallo<IReadOnlyList<LineaAFacturarCompra>>(Error.Conflicto("pedido.nada_que_facturar",
                "Las recepciones ya están facturadas. Registra la recepción del resto para facturarlo."));
        }

        return Resultado.Ok(lineas);
    }

    /// <summary>
    /// Los conceptos adicionales que van aparte y le tocan a una factura con esas líneas: los que dependen de la mercancía, calculados sobre ella; los de importe
    /// fijo, una sola vez.
    /// </summary>
    /// <param name="sinFacturar">De los de importe fijo, los que esa factura no trae. Null = trae todos los que falten.</param>
    public IReadOnlyList<ConceptoAFacturarCompra> ConceptosAFacturar(IReadOnlyList<LineaAFacturarCompra> lineas, IReadOnlyCollection<Guid>? sinFacturar = null)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        return CalcularConceptos(lineas.Where(l => l.Cantidad > 0m).Select(l => l.ParaConceptos()), sinFacturar).Where(c => c.Importe != 0m).ToList();
    }

    /// <summary>Por qué una factura no puede dejar fuera esos conceptos adicionales: solo se elige con los de importe fijo; los demás van con su mercancía.</summary>
    internal Error? NoPuedenQuedarFuera(IEnumerable<Guid>? conceptos)
    {
        foreach (var id in conceptos ?? [])
        {
            if (_conceptos.Find(c => c.Id == id) is not { Destino: DestinoCargo.Aparte } suyo)
            {
                return Error.Validacion("pedido.concepto_desconocido", "Uno de los conceptos adicionales no es de este pedido.");
            }

            if (suyo.Calculo != CalculoCargo.Importe)
            {
                return Error.Validacion("pedido.concepto_con_su_mercancia", $"«{suyo.Concepto}» se factura con la mercancía sobre la que se calcula: no se puede dejar pendiente.");
            }
        }

        return null;
    }

    private List<ConceptoAFacturarCompra> CalcularConceptos(IEnumerable<LineaParaCargos> lineas, IReadOnlyCollection<Guid>? sinFacturar = null)
    {
        var suyos = Conceptos;
        var suyas = lineas.ToList();
        return suyas.Count == 0 ? [] : CalculoCargos.Aparte(suyos.Select(c => c.Datos()).ToList(), suyas, i => !_facturaciones.Exists(f => f.ConceptoId == suyos[i].Id) && sinFacturar?.Contains(suyos[i].Id) != true)
            .Select(c => new ConceptoAFacturarCompra(suyos[c.Orden - 1], c)).ToList();
    }

    /// <summary>
    /// Registra la factura de compra (gasto) con lo que facturó de cada línea y de los conceptos adicionales que van aparte. El pedido pasa a
    /// <c>Facturado</c> cuando ya no queda nada por facturar de sus líneas.
    /// </summary>
    public Resultado Facturar(Guid gastoId, IReadOnlyList<LineaAFacturarCompra> lineas, IReadOnlyList<ConceptoAFacturarCompra>? conceptos = null)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        // De la misma factura, los conceptos con otro IVA van detrás de la última línea, que ya lo ha dejado facturado.
        if (Estado is not (EstadoPedido.Confirmado or EstadoPedido.Recibido) && !(Estado == EstadoPedido.Facturado && lineas.Count == 0 && conceptos?.Count > 0))
        {
            return Resultado.Fallo(Error.Conflicto("pedido.no_confirmado", "El pedido no admite facturas en su estado actual."));
        }

        foreach (var l in lineas)
        {
            var linea = _lineas.SingleOrDefault(x => x.Id == l.Linea.Id);
            if (linea is null || l.Cantidad <= 0m || l.Cantidad > linea.PendienteFacturar)
            {
                return Resultado.Fallo(Error.Validacion("pedido.factura_invalida", "Una línea a facturar no corresponde al pedido."));
            }
        }

        var orden = _facturaciones.Count == 0 ? 1 : _facturaciones.Max(f => f.Orden) + 1;
        foreach (var l in lineas)
        {
            _lineas.Single(x => x.Id == l.Linea.Id).Facturar(l.Cantidad);
            _facturaciones.Add(new FacturacionPedidoCompra(orden, gastoId, l));
        }

        _facturaciones.AddRange((conceptos ?? []).Select(c => new FacturacionPedidoCompra(orden, gastoId, c)));
        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>
    /// Deshace un gasto anulado: lo que facturó vuelve a estar pendiente de facturar. Devuelve si el
    /// pedido tenía facturaciones de ese gasto.
    /// </summary>
    public bool LiberarGasto(Guid gastoId)
    {
        var deshechas = _facturaciones.Where(f => f.GastoId == gastoId).ToList();
        if (deshechas.Count == 0)
        {
            return false;
        }

        foreach (var f in deshechas)
        {
            _lineas.SingleOrDefault(l => l.Id == f.LineaPedidoId)?.Desfacturar(f.Cantidad);
            _facturaciones.Remove(f);
        }

        if (Estado is not EstadoPedido.Cancelado)
        {
            RecalcularEstado();
        }

        return true;
    }

    private void RecalcularEstado()
    {
        if (_lineas.All(l => l.PendienteFacturar <= 0m))
        {
            Estado = EstadoPedido.Facturado;
        }
        else if (_lineas.Any(l => l.CantidadRecibida > 0m || l.CantidadFacturada > 0m))
        {
            Estado = EstadoPedido.Recibido;
        }
        else
        {
            Estado = EstadoPedido.Confirmado;
        }
    }

    /// <summary>Lo deja sin efecto. Con algo recibido o facturado no: lo que se cierra es lo que falta por recibir.</summary>
    public Resultado Cancelar()
    {
        if (Estado is EstadoPedido.Cancelado)
        {
            return Resultado.Fallo(Error.Conflicto("pedido.cerrado", "El pedido ya está cancelado."));
        }

        if (Estado is EstadoPedido.Facturado)
        {
            return Resultado.Fallo(Error.Conflicto("pedido.facturado", "No puedes cancelar un pedido facturado."));
        }

        if (_lineas.Exists(l => l.CantidadRecibida > 0m || l.CantidadFacturada > 0m))
        {
            return Resultado.Fallo(Error.Conflicto("pedido.con_recepciones", "El pedido tiene recepciones o facturas: cierra su pendiente en lugar de cancelarlo."));
        }

        Estado = EstadoPedido.Cancelado;
        return Resultado.Ok();
    }
}
