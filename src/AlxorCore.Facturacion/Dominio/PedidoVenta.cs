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

    /// <summary>Lo que llevaba el kit al pedirlo, si el artículo es un kit: es lo que se sirve.</summary>
    public KitDeLinea? Kit { get; private set; }

    /// <summary>El código que le da el cliente al artículo.</summary>
    public string? ReferenciaCliente { get; private set; }

    public InstantaneaDeLinea Instantanea() => new(Kit, ReferenciaCliente);

    internal void Fijar(InstantaneaDeLinea instantanea) => (Kit, ReferenciaCliente) = instantanea;

    /// <summary>Lo que sale del almacén al servir esas unidades de la línea: el artículo o, si es un kit, sus componentes.</summary>
    public IEnumerable<(Guid ProductoId, decimal Cantidad)> Mercancia(decimal unidades) => MercanciaDeLinea.De(ProductoId, Kit, unidades);

    /// <summary>Base imponible de la línea (con descuento aplicado).</summary>
    public decimal Base => BaseDe(Cantidad);

    /// <summary>Base imponible de una parte de la línea.</summary>
    public decimal BaseDe(decimal unidades) => Redondeo.Dos(unidades * PrecioUnitario * (1m - PorcentajeDescuento / 100m));

    public decimal PendienteServir => Cantidad - CantidadServida;

    /// <summary>Lo que falta por facturar de la línea (pedido − facturado − lo que no se factura).</summary>
    public decimal PendienteFacturar => Math.Max(0m, Cantidad - CantidadFacturada - CantidadSinFactura);

    /// <summary>Lo entregado con albarán que aún hay que facturar.</summary>
    public decimal ServidoSinFacturar => Math.Max(0m, CantidadServida - CantidadFacturada - CantidadSinFactura);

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
/// Cargo o abono de documento de un pedido (portes, suplidos, comisión, descuento global…). Si
/// <see cref="Porcentaje"/> es true, <see cref="Valor"/> es un % sobre el neto de las líneas; si no, es
/// un importe fijo. Un abono (<see cref="EsAbono"/>) resta. Al facturar el pedido se traslada a la
/// factura, que lo expande a una línea con su propio IVA (misma maquinaria que los cargos de factura).
/// </summary>
public sealed class LineaCargoVenta
{
    private LineaCargoVenta()
    {
        Concepto = null!;
        CodigoIva = null!;
    }

    internal LineaCargoVenta(Guid id, int orden, string concepto, decimal valor, string codigoIva, bool porcentaje, bool esAbono)
    {
        Id = id;
        Orden = orden;
        Concepto = concepto;
        Valor = valor;
        CodigoIva = codigoIva;
        Porcentaje = porcentaje;
        EsAbono = esAbono;
    }

    public Guid Id { get; private set; }

    /// <summary>Puesto del cargo en el pedido (1, 2, 3…).</summary>
    public int Orden { get; private set; }

    /// <summary>Descripción del cargo/abono (p. ej. «Portes», «Descuento campaña»).</summary>
    public string Concepto { get; private set; }

    /// <summary>Importe fijo o porcentaje según <see cref="Porcentaje"/>. Siempre ≥ 0; el signo lo da <see cref="EsAbono"/>.</summary>
    public decimal Valor { get; private set; }

    /// <summary>Código de IVA que se aplicará al cargo en la factura.</summary>
    public string CodigoIva { get; private set; }

    /// <summary>Si <see cref="Valor"/> es un porcentaje sobre el neto de las líneas de producto.</summary>
    public bool Porcentaje { get; private set; }

    /// <summary>Si resta (abono) en vez de sumar (cargo).</summary>
    public bool EsAbono { get; private set; }

    /// <summary>Importe neto (con signo) del cargo/abono dado el neto de las líneas de producto.</summary>
    public decimal Importe(decimal netoLineas)
    {
        var bruto = Porcentaje ? Redondeo.Dos(Valor / 100m * netoLineas) : Valor;
        return EsAbono ? -bruto : bruto;
    }
}

/// <summary>
/// Pedido de venta a un cliente. Se confirma, se va sirviendo (albaranes de entrega) y finalmente se
/// factura (generando una factura real con toda su maquinaria fiscal). Congela el nombre del cliente.
/// Segundo eslabón de la cadena de ventas (presupuesto → pedido → albarán → factura).
/// </summary>
public sealed class PedidoVenta : RaizAgregadoEmpresa<Guid>
{
    public const int LongitudMaximaTexto = 200;
    public const int MaximoCargos = 50;
    private readonly List<LineaPedidoVenta> _lineas = new();
    private readonly List<LineaCargoVenta> _cargos = new();
    private readonly List<FacturacionPedidoVenta> _facturaciones = new();

    private PedidoVenta(Guid id)
        : base(id, Guid.Empty)
    {
        ClienteNombre = null!;
    }

    private PedidoVenta(Guid id, Guid empresaId, Guid clienteId, string clienteNombre, DateOnly fecha,
        int ejercicio, int numero, string? serie, Guid? presupuestoOrigenId, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        ClienteId = clienteId;
        ClienteNombre = clienteNombre;
        Fecha = fecha;
        Ejercicio = ejercicio;
        Numero = numero;
        Serie = string.IsNullOrWhiteSpace(serie) ? null : serie.Trim().ToUpperInvariant();
        PresupuestoOrigenId = presupuestoOrigenId;
        Estado = EstadoPedidoVenta.Borrador;
        CreadoEn = ahora;
    }

    public Guid ClienteId { get; private set; }

    public string ClienteNombre { get; private set; }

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

    public Guid? PresupuestoOrigenId { get; private set; }

    public EstadoPedidoVenta Estado { get; private set; }

    public Guid? FacturaId { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    // ----------------------------------------------------------------- Cabecera de gestión
    // El pedido es el origen del ciclo: lleva la cabecera comercial y logística que el albarán y la
    // factura heredan si no se indica otra cosa. Son dimensiones informativas (no alteran importes).
    public const int LongitudMaximaDireccionEnvio = 300;
    public const int LongitudMaximaObservaciones = 1000;
    public const int LongitudMaximaReferencia = Factura.LongitudMaximaReferencia;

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
            return Resultado.Fallo(Error.Validacion("pedidoventa.fecha_entrega", "La entrega no puede ser anterior al pedido."));
        }

        FechaEntrega = fecha;
        return Resultado.Ok();
    }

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

    /// <summary>Lo que cada factura del pedido facturó de cada línea (un pedido puede facturarse en varias veces).</summary>
    public IReadOnlyList<FacturacionPedidoVenta> Facturaciones => _facturaciones;

    /// <summary>
    /// Factura que llevó los cargos y abonos de importe fijo del pedido (portes, suplidos…), que solo se
    /// facturan una vez; los porcentuales van en cada factura sobre lo que factura. Null si aún no se han facturado.
    /// </summary>
    public Guid? FacturaCargosId { get; private set; }

    /// <summary>Facturas emitidas desde el pedido (sin repetir), en orden.</summary>
    public IReadOnlyList<Guid> FacturaIds => _facturaciones.OrderBy(f => f.Orden).Select(f => f.FacturaId).Distinct().ToList();

    /// <summary>Cargos y abonos de documento del pedido (portes, suplidos, descuentos globales…).</summary>
    public IReadOnlyList<LineaCargoVenta> Cargos => _cargos.OrderBy(c => c.Orden).ToList();

    /// <summary>Neto de las líneas de producto (base de los cargos porcentuales).</summary>
    public decimal NetoLineas => Redondeo.Dos(_lineas.Sum(l => l.Base));

    /// <summary>Importe neto (con signo) de todos los cargos/abonos del documento.</summary>
    public decimal TotalCargos => Redondeo.Dos(_cargos.Sum(c => c.Importe(NetoLineas)));

    /// <summary>Total (base) del pedido: neto de líneas más el neto de los cargos/abonos de documento.</summary>
    public decimal Total => Redondeo.Dos(NetoLineas + TotalCargos);

    public bool ServidoCompleto => _lineas.Count > 0 && _lineas.All(l => l.CantidadServida >= l.Cantidad);

    /// <summary>
    /// Reemplaza los cargos/abonos de documento del pedido. Cada cargo lleva concepto, valor (importe o %),
    /// código de IVA, y las marcas porcentaje/abono. Valida concepto, valor ≥ 0 y % ≤ 100.
    /// </summary>
    public Resultado EstablecerCargos(IReadOnlyList<(string Concepto, decimal Valor, string? CodigoIva, bool Porcentaje, bool EsAbono)> cargos)
    {
        ArgumentNullException.ThrowIfNull(cargos);
        if (cargos.Count > MaximoCargos)
        {
            return Resultado.Fallo(Error.Validacion("pedidoventa.cargos_exceso", $"No se admiten más de {MaximoCargos} cargos/abonos."));
        }

        var nuevos = new List<LineaCargoVenta>(cargos.Count);
        foreach (var c in cargos)
        {
            if (string.IsNullOrWhiteSpace(c.Concepto))
            {
                return Resultado.Fallo(Error.Validacion("pedidoventa.cargo_sin_concepto", "Cada cargo/abono necesita un concepto."));
            }

            if (c.Valor < 0m)
            {
                return Resultado.Fallo(Error.Validacion("pedidoventa.cargo_valor", "El valor del cargo/abono no puede ser negativo (usa «abono» para restar)."));
            }

            if (c.Porcentaje && c.Valor > 100m)
            {
                return Resultado.Fallo(Error.Validacion("pedidoventa.cargo_porcentaje", "Un cargo porcentual no puede superar el 100%."));
            }

            var codigoIva = string.IsNullOrWhiteSpace(c.CodigoIva) ? "IVA21" : c.CodigoIva.Trim();
            nuevos.Add(new LineaCargoVenta(Guid.NewGuid(), nuevos.Count + 1, c.Concepto.Trim(), c.Valor, codigoIva, c.Porcentaje, c.EsAbono));
        }

        _cargos.Clear();
        _cargos.AddRange(nuevos);
        return Resultado.Ok();
    }

    public static Resultado<PedidoVenta> Crear(Guid empresaId, Guid clienteId, string? clienteNombre, DateOnly fecha,
        int numero, Guid? presupuestoOrigenId,
        IReadOnlyList<(Guid? ProductoId, string Descripcion, decimal Cantidad, decimal Precio, decimal Descuento, string CodigoIva)> lineas,
        IReloj reloj, string? serie = null)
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
            if (string.IsNullOrWhiteSpace(l.Descripcion))
            {
                return Resultado.Fallo<PedidoVenta>(Error.Validacion("pedidoventa.descripcion_vacia", "Cada línea necesita una descripción."));
            }

            if (l.Cantidad <= 0m || l.Precio < 0m)
            {
                return Resultado.Fallo<PedidoVenta>(Error.Validacion("pedidoventa.linea_invalida", "Cantidad > 0 y precio ≥ 0."));
            }
        }

        var pedido = new PedidoVenta(Guid.NewGuid(), empresaId, clienteId, clienteNombre.Trim(), fecha, fecha.Year, numero, serie, presupuestoOrigenId, reloj.AhoraUtc);
        foreach (var l in lineas)
        {
            pedido._lineas.Add(new LineaPedidoVenta(Guid.NewGuid(), pedido._lineas.Count + 1, l.ProductoId, l.Descripcion.Trim(), l.Cantidad,
                Redondeo.PrecioLinea(l.Precio), l.Descuento, string.IsNullOrWhiteSpace(l.CodigoIva) ? "IVA21" : l.CodigoIva.Trim()));
        }

        return Resultado.Ok(pedido);
    }

    /// <summary>Fija lo que cada línea guarda de su artículo, en su orden.</summary>
    public void EstablecerInstantaneas(IReadOnlyList<InstantaneaDeLinea> instantaneas)
    {
        ArgumentNullException.ThrowIfNull(instantaneas);
        foreach (var (linea, instantanea) in Lineas.Zip(instantaneas))
        {
            linea.Fijar(instantanea);
        }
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

            if (linea.CantidadServida + cantidad > linea.Cantidad)
            {
                return Resultado.Fallo(Error.Validacion("pedidoventa.sobre_entrega", $"No puedes entregar más de lo pedido en «{linea.Descripcion}»."));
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
    /// Lo pedido y aún sin servir, sin IVA y por código, a su precio con descuento. Solo cuentan los pedidos confirmados o en curso. Los
    /// cargos y abonos porcentuales van sobre ello.
    /// </summary>
    /// <param name="conCargosFijos">Suma también los de importe fijo que aún no se han facturado. No, si van a ir en la factura de lo ya entregado.</param>
    public IReadOnlyList<BasePorIva> PendienteDeServir(bool conCargosFijos = true)
    {
        if (Estado is not (EstadoPedidoVenta.Confirmado or EstadoPedidoVenta.Servido))
        {
            return [];
        }

        var bases = new SumaPorIva();
        foreach (var l in _lineas.Where(l => l.PendienteServir > 0m))
        {
            bases.Sumar(l.CodigoIva, Redondeo.Dos(l.PendienteServir * l.PrecioUnitario * (1m - (l.PorcentajeDescuento / 100m))));
        }

        SumarCargos(bases, bases.Total, conCargosFijos && bases.Total != 0m);
        return bases.Bases();
    }

    /// <summary>Suma los cargos y abonos del pedido que le tocan a una parte de él: los porcentuales y, si se piden y no se han facturado, los fijos.</summary>
    internal void SumarCargos(SumaPorIva bases, decimal neto, bool conFijos)
    {
        foreach (var c in Cargos)
        {
            if (c.Porcentaje)
            {
                bases.Sumar(c.CodigoIva, c.Importe(neto));
            }
            else if (conFijos && CargosFijosPendientes)
            {
                bases.Sumar(c.CodigoIva, c.Importe(0m));
            }
        }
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
                "Todo lo entregado ya está facturado. Entrega con un albarán lo que falta para poder facturarlo."));
        }

        return Resultado.Ok(lineas);
    }

    /// <summary>¿Lleva la próxima factura los cargos y abonos de importe fijo? Solo la primera que se emita.</summary>
    public bool CargosFijosPendientes => FacturaCargosId is null;

    /// <summary>
    /// Registra la factura emitida con lo que facturó de cada línea. Lo que no tenía albarán (venta
    /// directa) queda servido por la propia factura. El pedido pasa a <c>Facturado</c> cuando ya no queda
    /// nada por facturar. A uno cancelado solo se le factura lo que se llegó a entregar, y sigue cancelado.
    /// </summary>
    public Resultado Facturar(Guid facturaId, IReadOnlyList<LineaAFacturarPedido> lineas, bool conCargosFijos)
    {
        ArgumentNullException.ThrowIfNull(lineas);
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
                return Resultado.Fallo(Error.Validacion("pedidoventa.factura_invalida", "Una línea a facturar no cuadra con el pedido."));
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

        if (conCargosFijos)
        {
            FacturaCargosId = facturaId;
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

        if (FacturaId == facturaId)
        {
            FacturaId = _facturaciones.Count > 0 ? _facturaciones.MaxBy(f => f.Orden)!.FacturaId : null;
        }

        if (Estado is not EstadoPedidoVenta.Cancelado)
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
    /// facturado). Un pedido facturado del todo no se cancela.
    /// </summary>
    public Resultado Cancelar()
    {
        if (Estado is EstadoPedidoVenta.Facturado)
        {
            return Resultado.Fallo(Error.Conflicto("pedidoventa.facturado", "No puedes cancelar un pedido facturado."));
        }

        Estado = EstadoPedidoVenta.Cancelado;
        return Resultado.Ok();
    }
}
