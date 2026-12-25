using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Compras.Dominio;

/// <summary>Condición de los portes de la recepción (quién paga el transporte). Informativa.</summary>
public enum PortesCompra
{
    /// <summary>No se indica condición de portes.</summary>
    NoAplica = 0,

    /// <summary>Portes pagados: el transporte lo paga el proveedor (origen).</summary>
    Pagados = 1,

    /// <summary>Portes debidos: el transporte lo paga el receptor a la entrega.</summary>
    Debidos = 2,
}

/// <summary>Un lote (o un número de serie) de lo recibido.</summary>
/// <param name="Cantidad">En la unidad en que se lleva el stock del artículo.</param>
/// <param name="LoteProveedor">El código que le da el proveedor, si aquí se usa otro.</param>
public sealed record LoteAlbaran(string Codigo, decimal Cantidad, DateOnly? Caducidad = null, DateOnly? FechaFabricacion = null, string? LoteProveedor = null);

/// <summary>El plástico de toda la cantidad recibida de una línea, según la ficha del artículo ese día: es lo que se declara si viene de otro país de la UE.</summary>
/// <param name="Kg">Kilos de plástico; de ellos, <paramref name="KgNoReciclado"/> no son reciclados.</param>
public sealed record PlasticoRecibido(string Articulo, ClavePlastico Clave, decimal Kg, decimal KgNoReciclado, RegimenPlastico Regimen);

/// <summary>Lo recibido de una línea del pedido.</summary>
/// <param name="Cantidad">En la unidad del pedido.</param>
/// <param name="Plastico">El que lleva, si es un envase de los que pagan impuesto.</param>
public sealed record LineaRecibida(Guid LineaPedidoId, Guid? ProductoId, string? Descripcion, decimal Cantidad, IReadOnlyList<LoteAlbaran>? Lotes = null, PlasticoRecibido? Plastico = null)
{
    /// <summary>En el que ha entrado, si no es el del albarán.</summary>
    public Guid? AlmacenId { get; init; }

    public string? AlmacenNombre { get; init; }
}

/// <summary>Línea de un albarán de recepción (referencia a la línea del pedido).</summary>
public sealed class LineaAlbaran
{
    private LineaAlbaran() { Descripcion = null!; }

    internal LineaAlbaran(Guid id, int orden, LineaRecibida datos)
    {
        Id = id;
        Orden = orden;
        LineaPedidoId = datos.LineaPedidoId;
        ProductoId = datos.ProductoId;
        Descripcion = datos.Descripcion?.Trim() ?? string.Empty;
        Cantidad = datos.Cantidad;
        Lotes = datos.Lotes ?? [];
        Plastico = datos.Plastico;
        AlmacenId = datos.AlmacenId;
        AlmacenNombre = datos.AlmacenNombre;
    }

    public Guid Id { get; private set; }

    /// <summary>Puesto de la línea en el documento (1, 2, 3…): el orden en que se escribió.</summary>
    public int Orden { get; private set; }

    public Guid LineaPedidoId { get; private set; }

    public Guid? ProductoId { get; private set; }

    public string Descripcion { get; private set; }

    public decimal Cantidad { get; private set; }

    /// <summary>Con qué lotes o números de serie entró. Vacío si no va por lote.</summary>
    public IReadOnlyList<LoteAlbaran> Lotes { get; private set; } = [];

    /// <summary>En el que ha entrado, si no es el del albarán.</summary>
    public Guid? AlmacenId { get; private set; }

    public string? AlmacenNombre { get; private set; }

    /// <summary>El plástico de lo recibido, para el impuesto sobre los envases. Null si no lleva.</summary>
    public PlasticoRecibido? Plastico { get; private set; }
}

/// <summary>
/// Albarán de recepción de mercancía contra un pedido de compra. Registra qué y cuánto se recibió;
/// al crearse actualiza las cantidades recibidas del pedido. Tercer eslabón de la cadena.
/// </summary>
public sealed class AlbaranCompra : RaizAgregadoEmpresa<Guid>
{
    private readonly List<LineaAlbaran> _lineas = new();

    private AlbaranCompra(Guid id) : base(id, Guid.Empty) { }

    private AlbaranCompra(Guid id, Guid empresaId, Guid pedidoId, int numero, DateOnly fecha, string? referencia, string? serie, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        PedidoId = pedidoId;
        Numero = numero;
        Fecha = fecha;
        Referencia = referencia;
        Serie = string.IsNullOrWhiteSpace(serie) ? null : serie.Trim().ToUpperInvariant();
        CreadoEn = ahora;
    }

    public Guid PedidoId { get; private set; }

    /// <summary>El que le tocó en su serie ese año.</summary>
    public int Numero { get; private set; }

    public DateOnly Fecha { get; private set; }

    /// <summary>Prefijo de serie asignado (opcional); si es nulo, el número se muestra sin prefijo.</summary>
    public string? Serie { get; private set; }

    /// <summary>Número mostrable: con prefijo de serie si lo hay, o el número correlativo a secas.</summary>
    public string NumeroCompleto => Serie is { Length: > 0 } ? $"{Serie}{Fecha.Year}/{Numero:D5}" : Numero.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Referencia del albarán del proveedor (opcional).</summary>
    public string? Referencia { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    // ----------------------------------------------------------------- Cabecera de gestión
    // El albarán de recepción lleva su propia cabecera logística (almacén de entrada, transporte,
    // centro de coste, observaciones). Son dimensiones informativas: no alteran importes ni stock.
    public const int LongitudMaximaTexto = 120;
    public const int LongitudMaximaObservaciones = 1000;

    /// <summary>Incoterms 2020 admitidos como condición de entrega.</summary>
    public static readonly IReadOnlySet<string> IncotermsValidos = AlxorCore.Nucleo.Comun.Incoterms.Codigos;

    /// <summary>Almacén de entrada de la mercancía recibida (dimensión logística). Null = sin almacén.</summary>
    public Guid? AlmacenId { get; private set; }

    /// <summary>Nombre del almacén de entrada (para el documento y los listados). Null = sin almacén.</summary>
    public string? AlmacenNombre { get; private set; }

    /// <summary>Condición de entrega (Incoterms 2020, p. ej. «EXW», «CIF»). Null = sin indicar.</summary>
    public string? Incoterm { get; private set; }

    /// <summary>Transportista de la recepción (snapshot). Null = sin transportista.</summary>
    public Guid? TransportistaId { get; private set; }

    /// <summary>Nombre del transportista (para el documento y los listados). Null = sin transportista.</summary>
    public string? TransportistaNombre { get; private set; }

    /// <summary>Condición de portes (quién paga el transporte). Informativa.</summary>
    public PortesCompra Portes { get; private set; }

    /// <summary>Matrícula del vehículo de la recepción. Null = sin indicar.</summary>
    public string? Matricula { get; private set; }

    /// <summary>Nombre del conductor de la recepción. Null = sin indicar.</summary>
    public string? Conductor { get; private set; }

    /// <summary>Fecha de salida de la mercancía del origen. Null = sin indicar.</summary>
    public DateOnly? FechaSalida { get; private set; }

    /// <summary>Fecha de llegada de la mercancía al almacén. Null = sin indicar.</summary>
    public DateOnly? FechaLlegada { get; private set; }

    /// <summary>Centro de coste al que se imputa la recepción (dimensión analítica). Null = sin centro.</summary>
    public Guid? CentroCosteId { get; private set; }

    /// <summary>Observaciones del albarán, que se imprimen en el documento. Opcional.</summary>
    public string? Observaciones { get; private set; }

    /// <summary>Fija el almacén de entrada (id y nombre). Null/vacío = sin almacén.</summary>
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

    /// <summary>Fija la condición de entrega: Incoterm, transportista de la recepción y condición de portes.</summary>
    public void EstablecerExpedicion(string? incoterm, Guid? transportistaId, string? transportistaNombre, PortesCompra portes)
    {
        var codigo = incoterm?.Trim().ToUpperInvariant();
        Incoterm = !string.IsNullOrWhiteSpace(codigo) && IncotermsValidos.Contains(codigo) ? codigo : null;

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

    /// <summary>Imputa la recepción a un centro de coste. Null/vacío = sin centro.</summary>
    public void EstablecerCentroCoste(Guid? centroCosteId) =>
        CentroCosteId = centroCosteId is { } c && c != Guid.Empty ? c : null;

    /// <summary>Fija las observaciones del albarán (se recortan a su longitud máxima).</summary>
    public void EstablecerObservaciones(string? observaciones) =>
        Observaciones = Recortar(observaciones, LongitudMaximaObservaciones);

    private static string? Recortar(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var limpio = valor.Trim();
        return limpio.Length > max ? limpio[..max] : limpio;
    }

    public IReadOnlyList<LineaAlbaran> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    public static Resultado<AlbaranCompra> Crear(Guid empresaId, Guid pedidoId, int numero, DateOnly fecha, string? referencia,
        IReadOnlyList<LineaRecibida> lineas, IReloj reloj, string? serie = null)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentNullException.ThrowIfNull(lineas);
        if (lineas.Count == 0)
        {
            return Resultado.Fallo<AlbaranCompra>(Error.Validacion("albaran.sin_lineas", "El albarán necesita al menos una línea recibida."));
        }

        var albaran = new AlbaranCompra(Guid.NewGuid(), empresaId, pedidoId, numero, fecha, referencia?.Trim(), serie, reloj.AhoraUtc);
        foreach (var l in lineas)
        {
            albaran._lineas.Add(new LineaAlbaran(Guid.NewGuid(), albaran._lineas.Count + 1, l));
        }

        return Resultado.Ok(albaran);
    }
}
