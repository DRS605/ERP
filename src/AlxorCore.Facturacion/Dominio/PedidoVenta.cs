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

    /// <summary>Se ha entregado mercancía (parcial o total; ver <see cref="PedidoVenta.ServidoCompleto"/>).</summary>
    Servido = 3,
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

    internal LineaPedidoVenta(Guid id, Guid? productoId, string descripcion, decimal cantidad, decimal precioUnitario, decimal porcentajeDescuento, string codigoIva)
    {
        Id = id;
        ProductoId = productoId;
        Descripcion = descripcion;
        Cantidad = cantidad;
        PrecioUnitario = precioUnitario;
        PorcentajeDescuento = porcentajeDescuento;
        CodigoIva = codigoIva;
    }

    public Guid Id { get; private set; }

    public Guid? ProductoId { get; private set; }

    public string Descripcion { get; private set; }

    public decimal Cantidad { get; private set; }

    public decimal PrecioUnitario { get; private set; }

    public decimal PorcentajeDescuento { get; private set; }

    public string CodigoIva { get; private set; }

    public decimal CantidadServida { get; private set; }

    public decimal CantidadFacturada { get; private set; }

    /// <summary>Base imponible de la línea (con descuento aplicado).</summary>
    public decimal Base => Redondeo.Dos(Cantidad * PrecioUnitario * (1m - PorcentajeDescuento / 100m));

    public decimal PendienteServir => Cantidad - CantidadServida;

    internal void Servir(decimal cantidad) => CantidadServida = Math.Round(CantidadServida + cantidad, 3, MidpointRounding.AwayFromZero);

    internal void Facturar() => CantidadFacturada = Cantidad;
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

    internal LineaCargoVenta(Guid id, string concepto, decimal valor, string codigoIva, bool porcentaje, bool esAbono)
    {
        Id = id;
        Concepto = concepto;
        Valor = valor;
        CodigoIva = codigoIva;
        Porcentaje = porcentaje;
        EsAbono = esAbono;
    }

    public Guid Id { get; private set; }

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

    public int Ejercicio { get; private set; }

    public int Numero { get; private set; }

    public string? Serie { get; private set; }

    public string NumeroCompleto => Serie is { Length: > 0 } ? $"{Serie}{Ejercicio}/{Numero:D5}" : Numero.ToString(System.Globalization.CultureInfo.InvariantCulture);

    public Guid? PresupuestoOrigenId { get; private set; }

    public EstadoPedidoVenta Estado { get; private set; }

    public Guid? FacturaId { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    // ----------------------------------------------------------------- Cabecera de gestión
    // El pedido es el origen del ciclo: lleva la cabecera comercial y logística que el albarán y la
    // factura heredan si no se indica otra cosa. Son dimensiones informativas (no alteran importes).
    public const int LongitudMaximaDireccionEnvio = 300;
    public const int LongitudMaximaObservaciones = 1000;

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

    public IReadOnlyList<LineaPedidoVenta> Lineas => _lineas;

    /// <summary>Cargos y abonos de documento del pedido (portes, suplidos, descuentos globales…).</summary>
    public IReadOnlyList<LineaCargoVenta> Cargos => _cargos;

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
            nuevos.Add(new LineaCargoVenta(Guid.NewGuid(), c.Concepto.Trim(), c.Valor, codigoIva, c.Porcentaje, c.EsAbono));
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
            pedido._lineas.Add(new LineaPedidoVenta(Guid.NewGuid(), l.ProductoId, l.Descripcion.Trim(), l.Cantidad,
                Redondeo.Dos(l.Precio), l.Descuento, string.IsNullOrWhiteSpace(l.CodigoIva) ? "IVA21" : l.CodigoIva.Trim()));
        }

        return Resultado.Ok(pedido);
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

    /// <summary>Marca el pedido como facturado, enlazando la factura generada.</summary>
    public Resultado Facturar(Guid facturaId)
    {
        if (Estado is EstadoPedidoVenta.Facturado)
        {
            return Resultado.Fallo(Error.Conflicto("pedidoventa.ya_facturado", "El pedido ya está facturado."));
        }

        if (Estado is EstadoPedidoVenta.Cancelado)
        {
            return Resultado.Fallo(Error.Conflicto("pedidoventa.cancelado", "El pedido está cancelado."));
        }

        if (Estado is EstadoPedidoVenta.Borrador)
        {
            return Resultado.Fallo(Error.Conflicto("pedidoventa.no_confirmado", "Confirma el pedido antes de facturarlo."));
        }

        foreach (var l in _lineas)
        {
            l.Facturar();
        }

        Estado = EstadoPedidoVenta.Facturado;
        FacturaId = facturaId;
        return Resultado.Ok();
    }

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
