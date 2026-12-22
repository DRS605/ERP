using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Línea de un albarán de venta (referencia a la línea del pedido).</summary>
public sealed class LineaAlbaranVenta
{
    private LineaAlbaranVenta()
    {
        Descripcion = null!;
    }

    internal LineaAlbaranVenta(Guid id, int orden, Guid lineaPedidoId, Guid? productoId, string descripcion, decimal cantidad)
    {
        Id = id;
        Orden = orden;
        LineaPedidoId = lineaPedidoId;
        ProductoId = productoId;
        Descripcion = descripcion;
        Cantidad = cantidad;
    }

    public Guid Id { get; private set; }

    /// <summary>Puesto de la línea en el albarán, desde 1. Cero en los que se guardaron sin él.</summary>
    public int Orden { get; private set; }

    public Guid LineaPedidoId { get; private set; }

    public Guid? ProductoId { get; private set; }

    public string Descripcion { get; private set; }

    public decimal Cantidad { get; private set; }

    /// <summary>Lo que llevaba el kit al pedirlo, si el artículo es un kit: es lo que se ha entregado.</summary>
    public KitDeLinea? Kit { get; private set; }

    /// <summary>El código que le da el cliente al artículo.</summary>
    public string? ReferenciaCliente { get; private set; }

    public InstantaneaDeLinea Instantanea() => new(Kit, ReferenciaCliente);

    internal void Fijar(InstantaneaDeLinea instantanea) => (Kit, ReferenciaCliente) = instantanea;

    /// <summary>El plástico que lleva cada unidad, para el impuesto sobre los envases. Vacío si no lleva.</summary>
    public IReadOnlyList<PlasticoDeLinea> Plastico { get; private set; } = [];

    internal void FijarPlastico(IReadOnlyList<PlasticoDeLinea> plastico) => Plastico = plastico;

    /// <summary>Lo que ha salido del almacén: el artículo o, si es un kit, sus componentes.</summary>
    public IEnumerable<(Guid ProductoId, decimal Cantidad)> Mercancia => MercanciaDeLinea.De(ProductoId, Kit, Cantidad);
}

/// <summary>
/// Albarán de entrega de un pedido de venta. Documenta qué y cuánto se entregó al cliente; al crearse
/// actualiza las cantidades servidas del pedido. La salida de existencias del inventario la realiza la
/// factura al emitirse (para no duplicar el movimiento), por lo que el albarán es un documento de
/// entrega. Tercer eslabón de la cadena de ventas.
/// </summary>
public sealed class AlbaranVenta : RaizAgregadoEmpresa<Guid>
{
    private readonly List<LineaAlbaranVenta> _lineas = new();

    private AlbaranVenta(Guid id)
        : base(id, Guid.Empty)
    {
        ClienteNombre = null!;
    }

    private AlbaranVenta(Guid id, Guid empresaId, Guid pedidoId, Guid clienteId, string clienteNombre, int numero, DateOnly fecha, string? referencia, string? serie, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        PedidoId = pedidoId;
        ClienteId = clienteId;
        ClienteNombre = clienteNombre;
        Numero = numero;
        Fecha = fecha;
        Referencia = referencia;
        Serie = string.IsNullOrWhiteSpace(serie) ? null : serie.Trim().ToUpperInvariant();
        CreadoEn = ahora;
    }

    public Guid PedidoId { get; private set; }

    public Guid ClienteId { get; private set; }

    public string ClienteNombre { get; private set; }

    public int Numero { get; private set; }

    public DateOnly Fecha { get; private set; }

    public string? Serie { get; private set; }

    public string NumeroCompleto => Serie is { Length: > 0 } ? $"{Serie}{Fecha.Year}/{Numero:D5}" : Numero.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Referencia libre del albarán (opcional).</summary>
    public string? Referencia { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    // ----------------------------------------------------------------- Cabecera de gestión
    // El albarán es el documento de entrega: lleva su propia cabecera comercial y logística, que la
    // factura hereda al facturarse. Son dimensiones informativas (no alteran importes ni stock).
    public const int LongitudMaximaTexto = 120;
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

    public static Resultado<AlbaranVenta> Crear(Guid empresaId, Guid pedidoId, Guid clienteId, string clienteNombre, int numero, DateOnly fecha, string? referencia,
        IReadOnlyList<(Guid LineaPedidoId, Guid? ProductoId, string Descripcion, decimal Cantidad)> lineas, IReloj reloj, string? serie = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentNullException.ThrowIfNull(lineas);
        if (lineas.Count == 0)
        {
            return Resultado.Fallo<AlbaranVenta>(Error.Validacion("albaranventa.sin_lineas", "El albarán necesita al menos una línea entregada."));
        }

        var albaran = new AlbaranVenta(Guid.NewGuid(), empresaId, pedidoId, clienteId, clienteNombre?.Trim() ?? string.Empty, numero, fecha, referencia?.Trim(), serie, reloj.AhoraUtc);
        foreach (var l in lineas)
        {
            albaran._lineas.Add(new LineaAlbaranVenta(Guid.NewGuid(), albaran._lineas.Count + 1, l.LineaPedidoId, l.ProductoId, l.Descripcion?.Trim() ?? string.Empty, l.Cantidad));
        }

        return Resultado.Ok(albaran);
    }

    /// <summary>Toma del pedido lo que guarda cada línea entregada de su artículo.</summary>
    public void TomarInstantaneas(PedidoVenta pedido)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        foreach (var linea in _lineas)
        {
            linea.Fijar(pedido.Lineas.FirstOrDefault(l => l.Id == linea.LineaPedidoId)?.Instantanea() ?? new InstantaneaDeLinea());
        }
    }
}
