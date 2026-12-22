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

/// <summary>
/// Línea de un pedido de compra al crearlo: cantidad y precio van en <paramref name="Unidad"/>, que contiene <paramref name="Factor"/>
/// unidades base. El segundo descuento se aplica a lo que queda tras el primero.
/// </summary>
public sealed record DatosLineaPedidoCompra(Guid? ProductoId, string Descripcion, decimal Cantidad, decimal Precio, string? Unidad = null, decimal Factor = 1m,
    decimal Descuento = 0m, decimal Descuento2 = 0m, string? ReferenciaProveedor = null);

/// <summary>Línea de un pedido de compra, con seguimiento de lo recibido y lo facturado.</summary>
public sealed class LineaPedido
{
    private LineaPedido() { Descripcion = null!; }

    internal LineaPedido(int orden, DatosLineaPedidoCompra datos)
    {
        Id = Guid.NewGuid();
        Orden = orden;
        ProductoId = datos.ProductoId;
        ReferenciaProveedor = string.IsNullOrWhiteSpace(datos.ReferenciaProveedor) ? null : datos.ReferenciaProveedor.Trim();
        Descripcion = datos.Descripcion.Trim();
        Cantidad = datos.Cantidad;
        Unidad = string.IsNullOrWhiteSpace(datos.Unidad) ? null : datos.Unidad.Trim();
        FactorUnidad = datos.Factor;
        PrecioUnitario = Math.Round(datos.Precio, PedidoCompra.DecimalesPrecio, MidpointRounding.AwayFromZero);
        Descuento = Redondeo.Dos(datos.Descuento);
        Descuento2 = Redondeo.Dos(datos.Descuento2);
    }

    public Guid Id { get; private set; }

    /// <summary>Puesto de la línea en el documento (1, 2, 3…): el orden en que se escribió.</summary>
    public int Orden { get; private set; }

    /// <summary>Artículo del catálogo (opcional; permite la entrada automática en inventario).</summary>
    public Guid? ProductoId { get; private set; }

    /// <summary>Código con el que el proveedor conoce el artículo.</summary>
    public string? ReferenciaProveedor { get; private set; }

    public string Descripcion { get; private set; }

    /// <summary>Cantidad pedida, en <see cref="Unidad"/> (3 cajas).</summary>
    public decimal Cantidad { get; private set; }

    /// <summary>Unidad en la que se pide y se factura (la de compra del artículo u otra de las suyas). Null = sin indicar.</summary>
    public string? Unidad { get; private set; }

    /// <summary>
    /// Unidades base del artículo que hay en una <see cref="Unidad"/>, tal como era al hacer el pedido: si después cambia
    /// el envase en la ficha, lo que se reciba de este pedido entra con el que se pidió.
    /// </summary>
    public decimal FactorUnidad { get; private set; } = 1m;

    /// <summary>Precio de una <see cref="Unidad"/>, antes de los descuentos.</summary>
    public decimal PrecioUnitario { get; private set; }

    /// <summary>Descuento en %.</summary>
    public decimal Descuento { get; private set; }

    /// <summary>Segundo descuento en %, sobre lo que queda tras el primero (40 + 5).</summary>
    public decimal Descuento2 { get; private set; }

    /// <summary>Lo que cuesta una <see cref="Unidad"/> con los descuentos, sin redondear.</summary>
    public decimal PrecioNeto => PrecioUnitario * (1m - (Descuento / 100m)) * (1m - (Descuento2 / 100m));

    public decimal CantidadRecibida { get; private set; }

    public decimal CantidadFacturada { get; private set; }

    public decimal Importe => ImporteDe(Cantidad);

    public decimal PendienteRecibir => Cantidad - CantidadRecibida;

    /// <summary>Lo que falta por facturar de la línea (pedido − facturado).</summary>
    public decimal PendienteFacturar => Math.Max(0m, Cantidad - CantidadFacturada);

    /// <summary>Lo que valen, con los descuentos, <paramref name="cantidad"/> unidades de la línea.</summary>
    public decimal ImporteDe(decimal cantidad) => Redondeo.Dos(cantidad * PrecioNeto);

    internal void Recibir(decimal cantidad) => CantidadRecibida = Math.Round(CantidadRecibida + cantidad, 3, MidpointRounding.AwayFromZero);

    internal void Facturar(decimal cantidad) => CantidadFacturada = Math.Round(CantidadFacturada + cantidad, 3, MidpointRounding.AwayFromZero);

    internal void Desfacturar(decimal cantidad) => CantidadFacturada = Math.Max(0m, Math.Round(CantidadFacturada - cantidad, 3, MidpointRounding.AwayFromZero));
}

/// <summary>
/// Lo que un pedido de compra abierto tiene pendiente, sin IVA: lo <b>recibido sin facturar</b>, lo que falta
/// por <b>recibir</b> y lo que falta por <b>facturar</b> (que incluye lo recibido sin facturar).
/// </summary>
public sealed record PendienteCompraPedido(decimal RecibidoSinFacturar, decimal PendienteRecibir, decimal PendienteFacturar)
{
    public static readonly PendienteCompraPedido Vacio = new(0m, 0m, 0m);

    public bool EstaVacio => RecibidoSinFacturar == 0m && PendienteRecibir == 0m && PendienteFacturar == 0m;
}

/// <summary>Una línea a facturar de un pedido de compra: cuánto se factura y cuánto de ello ya se recibió.</summary>
public sealed record LineaAFacturarCompra(LineaPedido Linea, decimal Cantidad, decimal CantidadRecibida)
{
    public decimal Importe => Linea.ImporteDe(Cantidad);
}

/// <summary>
/// Lo que una factura de compra (registrada como gasto) facturó de una línea del pedido. Si el gasto se
/// anula, el pedido deshace exactamente esto.
/// </summary>
public sealed class FacturacionPedidoCompra
{
    private FacturacionPedidoCompra()
    {
    }

    internal FacturacionPedidoCompra(Guid id, int orden, Guid gastoId, Guid lineaPedidoId, decimal cantidad)
    {
        Id = id;
        Orden = orden;
        GastoId = gastoId;
        LineaPedidoId = lineaPedidoId;
        Cantidad = cantidad;
    }

    public Guid Id { get; private set; }

    /// <summary>Número de orden de la factura dentro del pedido (1 = la primera); igual en todas sus líneas.</summary>
    public int Orden { get; private set; }

    /// <summary>Gasto (factura de compra) que facturó la línea.</summary>
    public Guid GastoId { get; private set; }

    public Guid LineaPedidoId { get; private set; }

    public decimal Cantidad { get; private set; }
}

/// <summary>
/// Pedido de compra a un proveedor. Se confirma, se va recibiendo (albaranes) y finalmente se
/// factura. Congela el nombre del proveedor. Segundo eslabón de la cadena de compras.
/// </summary>
public sealed class PedidoCompra : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaUnidad = 20;
    public const int LongitudMaximaReferencia = 60;

    /// <summary>
    /// Decimales del precio de una línea. Son más que los de un precio de venta porque el proveedor puede ponerlo por cientos o
    /// por miles: 12,35 € cada 1.000 son 0,01235 € la unidad.
    /// </summary>
    public const int DecimalesPrecio = 6;
    public const int LongitudMaximaTexto = 200;
    private readonly List<LineaPedido> _lineas = new();
    private readonly List<FacturacionPedidoCompra> _facturaciones = new();

    private PedidoCompra(Guid id) : base(id, Guid.Empty) { ProveedorTexto = null!; }

    private PedidoCompra(Guid id, Guid empresaId, Guid? proveedorId, string proveedorTexto, DateOnly fecha,
        int ejercicio, int numero, string? serie, Guid? solicitudOrigenId, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        ProveedorId = proveedorId;
        ProveedorTexto = proveedorTexto;
        Fecha = fecha;
        Ejercicio = ejercicio;
        Numero = numero;
        Serie = string.IsNullOrWhiteSpace(serie) ? null : serie.Trim().ToUpperInvariant();
        SolicitudOrigenId = solicitudOrigenId;
        Estado = EstadoPedido.Borrador;
        CreadoEn = ahora;
    }

    public Guid? ProveedorId { get; private set; }

    public string ProveedorTexto { get; private set; }

    public DateOnly Fecha { get; private set; }

    /// <summary>Ejercicio (año) del pedido.</summary>
    public int Ejercicio { get; private set; }

    /// <summary>Número correlativo del pedido, por empresa · ejercicio · proveedor (serie por proveedor y año).</summary>
    public int Numero { get; private set; }

    /// <summary>Prefijo de serie asignado (opcional); si es nulo, el número se muestra sin prefijo.</summary>
    public string? Serie { get; private set; }

    /// <summary>Número mostrable: con prefijo de serie si lo hay, o el número correlativo a secas.</summary>
    public string NumeroCompleto => Serie is { Length: > 0 } ? $"{Serie}{Ejercicio}/{Numero:D5}" : Numero.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public Guid? SolicitudOrigenId { get; private set; }

    public EstadoPedido Estado { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    // ----------------------------------------------------------------- Cabecera de gestión
    // El pedido de compra es el origen del ciclo de aprovisionamiento: lleva la cabecera logística que
    // el albarán de recepción (y la factura de compra) heredan si no se indica otra cosa. Son
    // dimensiones informativas: no alteran importes ni stock.
    public const int LongitudMaximaObservaciones = 1000;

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

    /// <summary>Fija las observaciones del pedido (se recortan a su longitud máxima).</summary>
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

    public IReadOnlyList<LineaPedido> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    /// <summary>Lo que cada factura de compra (gasto) facturó de cada línea: un pedido puede facturarse en varias veces.</summary>
    public IReadOnlyList<FacturacionPedidoCompra> Facturaciones => _facturaciones;

    /// <summary>Gastos (facturas de compra) generados desde el pedido, sin repetir y en orden.</summary>
    public IReadOnlyList<Guid> GastoIds => _facturaciones.OrderBy(f => f.Orden).Select(f => f.GastoId).Distinct().ToList();

    public decimal Total => Redondeo.Dos(_lineas.Sum(l => l.Importe));

    /// <summary>Todas las líneas se han recibido por completo.</summary>
    public bool RecibidoCompleto => _lineas.Count > 0 && _lineas.All(l => l.CantidadRecibida >= l.Cantidad);

    /// <summary>Si el pedido sigue abierto con el proveedor: confirmado, en curso o pendiente de aprobación.</summary>
    public bool EstaAbierto => Estado is EstadoPedido.Confirmado or EstadoPedido.Recibido or EstadoPedido.PendienteAprobacion;

    /// <summary>
    /// Lo que el pedido tiene pendiente, sin IVA y a su precio: de cada línea, lo recibido y aún sin facturar,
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
            recibido += l.ImporteDe(RecibidoSinFacturar(l));
            porRecibir += l.ImporteDe(Math.Max(0m, l.PendienteRecibir));
            porFacturar += l.ImporteDe(l.PendienteFacturar);
        }

        return new PendienteCompraPedido(Redondeo.Dos(recibido), Redondeo.Dos(porRecibir), Redondeo.Dos(porFacturar));
    }

    /// <summary>
    /// Lo recibido con cada albarán y aún sin facturar, sin IVA. Solo en los pedidos abiertos. De cada línea, lo
    /// recibido sin facturar se atribuye a sus albaranes más recientes (ver <see cref="RepartoPendienteAlbaranes"/>).
    /// </summary>
    public IReadOnlyDictionary<Guid, decimal> PendienteAlbaranes(IEnumerable<AlbaranReparto> albaranes)
    {
        ArgumentNullException.ThrowIfNull(albaranes);
        var resultado = new Dictionary<Guid, decimal>();
        if (!EstaAbierto)
        {
            return resultado;
        }

        var sinFacturar = _lineas
            .Where(l => l.Cantidad > 0m)
            .Select(l => (l.Id, Cantidad: RecibidoSinFacturar(l)))
            .Where(x => x.Cantidad > 0m)
            .ToDictionary(x => x.Id, x => x.Cantidad);
        if (sinFacturar.Count == 0)
        {
            return resultado;
        }

        var lineas = _lineas.ToDictionary(l => l.Id);
        foreach (var (albaranId, cantidades) in RepartoPendienteAlbaranes.Repartir(sinFacturar, albaranes))
        {
            var importe = cantidades.Sum(c => lineas[c.Key].ImporteDe(c.Value));
            if (importe != 0m)
            {
                resultado[albaranId] = Redondeo.Dos(importe);
            }
        }

        return resultado;
    }

    private static decimal RecibidoSinFacturar(LineaPedido l) => Math.Min(l.PendienteFacturar, Math.Max(0m, l.CantidadRecibida - l.CantidadFacturada));

    public static Resultado<PedidoCompra> Crear(Guid empresaId, Guid? proveedorId, string? proveedorTexto,
        DateOnly fecha, int numero, Guid? solicitudOrigenId, IReadOnlyList<(Guid? ProductoId, string Descripcion, decimal Cantidad, decimal Precio)> lineas, IReloj reloj, string? serie = null)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        return Crear(empresaId, proveedorId, proveedorTexto, fecha, numero, solicitudOrigenId,
            lineas.Select(l => new DatosLineaPedidoCompra(l.ProductoId, l.Descripcion, l.Cantidad, l.Precio)).ToList(), reloj, serie);
    }

    public static Resultado<PedidoCompra> Crear(Guid empresaId, Guid? proveedorId, string? proveedorTexto,
        DateOnly fecha, int numero, Guid? solicitudOrigenId, IReadOnlyList<DatosLineaPedidoCompra> lineas, IReloj reloj, string? serie = null)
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

        foreach (var l in lineas)
        {
            if (string.IsNullOrWhiteSpace(l.Descripcion))
            {
                return Resultado.Fallo<PedidoCompra>(Error.Validacion("pedido.descripcion_vacia", "Cada línea necesita una descripción."));
            }

            if (l.Cantidad <= 0m || l.Precio < 0m)
            {
                return Resultado.Fallo<PedidoCompra>(Error.Validacion("pedido.linea_invalida", "Cantidad > 0 y precio ≥ 0."));
            }

            if (l.Descuento is < 0m or > 100m || l.Descuento2 is < 0m or > 100m)
            {
                return Resultado.Fallo<PedidoCompra>(Error.Validacion("pedido.descuento_no_valido", $"Los descuentos de «{l.Descripcion}» van de 0 a 100."));
            }

            if (l.ReferenciaProveedor?.Trim().Length > LongitudMaximaReferencia)
            {
                return Resultado.Fallo<PedidoCompra>(Error.Validacion("pedido.referencia_larga",
                    $"La referencia del proveedor en «{l.Descripcion}» no puede tener más de {LongitudMaximaReferencia} caracteres."));
            }

            if (l.Factor <= 0m || l.Unidad is { Length: > LongitudMaximaUnidad })
            {
                return Resultado.Fallo<PedidoCompra>(Error.Validacion("pedido.unidad_invalida", $"La unidad de «{l.Descripcion}» no es válida."));
            }
        }

        var pedido = new PedidoCompra(Guid.NewGuid(), empresaId, proveedorId, proveedorTexto.Trim(), fecha, fecha.Year, numero, serie, solicitudOrigenId, reloj.AhoraUtc);
        pedido._lineas.AddRange(lineas.Select((l, i) => new LineaPedido(i + 1, l)));

        return Resultado.Ok(pedido);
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
    /// Marca el pedido como pendiente de aprobación (al confirmarlo supera el umbral configurado). El
    /// pedido queda retenido: no puede recibirse ni facturarse hasta que un aprobador lo valide.
    /// </summary>
    public Resultado MarcarPendienteAprobacion()
    {
        if (Estado is not EstadoPedido.Borrador)
        {
            return Resultado.Fallo(Error.Conflicto("pedido.estado", "Solo se envía a aprobación un pedido en borrador."));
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
    public Resultado RegistrarRecepcion(IReadOnlyList<(Guid LineaId, decimal Cantidad)> recepciones)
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

            if (linea.CantidadRecibida + cantidad > linea.Cantidad)
            {
                return Resultado.Fallo(Error.Validacion("pedido.sobre_recepcion", $"No puedes recibir más de lo pedido en «{linea.Descripcion}»."));
            }
        }

        foreach (var (lineaId, cantidad) in recepciones)
        {
            _lineas.Single(l => l.Id == lineaId).Recibir(cantidad);
        }

        RecalcularEstado();
        return Resultado.Ok();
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
                ? new LineaAFacturarCompra(l, Math.Max(0m, l.CantidadRecibida - l.CantidadFacturada), Math.Max(0m, l.CantidadRecibida - l.CantidadFacturada))
                : new LineaAFacturarCompra(l, l.PendienteFacturar, 0m))
            .Where(x => x.Cantidad > 0m)
            .ToList();
    }

    /// <summary>Comprueba que el pedido se puede facturar ahora y devuelve lo que se facturaría.</summary>
    public Resultado<IReadOnlyList<LineaAFacturarCompra>> PrepararFactura()
    {
        if (Estado is EstadoPedido.Facturado)
        {
            return Resultado.Fallo<IReadOnlyList<LineaAFacturarCompra>>(Error.Conflicto("pedido.ya_facturado", "El pedido ya está facturado."));
        }

        if (Estado is not (EstadoPedido.Confirmado or EstadoPedido.Recibido))
        {
            return Resultado.Fallo<IReadOnlyList<LineaAFacturarCompra>>(Error.Conflicto("pedido.no_confirmado", "Confirma el pedido antes de facturarlo."));
        }

        var lineas = PendienteDeFacturar();
        if (lineas.Count == 0)
        {
            return Resultado.Fallo<IReadOnlyList<LineaAFacturarCompra>>(Error.Conflicto("pedido.nada_que_facturar",
                "Todo lo recibido ya está facturado. Registra la recepción de lo que falta para poder facturarlo."));
        }

        return Resultado.Ok(lineas);
    }

    /// <summary>
    /// Registra la factura de compra (gasto) con lo que facturó de cada línea. El pedido pasa a
    /// <c>Facturado</c> cuando ya no queda nada por facturar.
    /// </summary>
    public Resultado Facturar(Guid gastoId, IReadOnlyList<LineaAFacturarCompra> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (Estado is not (EstadoPedido.Confirmado or EstadoPedido.Recibido))
        {
            return Resultado.Fallo(Error.Conflicto("pedido.no_confirmado", "El pedido no admite facturas en su estado actual."));
        }

        foreach (var l in lineas)
        {
            var linea = _lineas.SingleOrDefault(x => x.Id == l.Linea.Id);
            if (linea is null || l.Cantidad <= 0m || l.Cantidad > linea.PendienteFacturar)
            {
                return Resultado.Fallo(Error.Validacion("pedido.factura_invalida", "Una línea a facturar no cuadra con el pedido."));
            }
        }

        var orden = _facturaciones.Count == 0 ? 1 : _facturaciones.Max(f => f.Orden) + 1;
        foreach (var l in lineas)
        {
            _lineas.Single(x => x.Id == l.Linea.Id).Facturar(l.Cantidad);
            _facturaciones.Add(new FacturacionPedidoCompra(Guid.NewGuid(), orden, gastoId, l.Linea.Id, l.Cantidad));
        }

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
        if (_lineas.All(l => l.CantidadFacturada >= l.Cantidad))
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

    public Resultado Cancelar()
    {
        if (Estado is EstadoPedido.Facturado)
        {
            return Resultado.Fallo(Error.Conflicto("pedido.facturado", "No puedes cancelar un pedido facturado."));
        }

        Estado = EstadoPedido.Cancelado;
        return Resultado.Ok();
    }
}
