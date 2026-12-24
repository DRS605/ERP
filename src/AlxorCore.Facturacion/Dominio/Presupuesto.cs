using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Estado de un presupuesto.</summary>
public enum EstadoPresupuesto
{
    /// <summary>Se está preparando: aún no lo tiene el cliente y se puede cambiar entero.</summary>
    Borrador = 1,

    /// <summary>Aceptado: se ha facturado entero, o se ha empezado a pasar a pedidos o a entregar con albaranes.</summary>
    Aceptado = 2,

    /// <summary>Rechazado por el cliente.</summary>
    Rechazado = 3,

    /// <summary>El cliente ya lo tiene y se espera su respuesta. Lo que dice no cambia: para ofrecerle otra cosa se hace una versión nueva.</summary>
    Enviado = 4,

    /// <summary>Hay una versión más nueva: queda para consultarlo.</summary>
    Sustituido = 5,
}

/// <summary>Lo que dice la cabecera de un presupuesto, además de para quién es, de qué día y hasta cuándo vale. Pasa al pedido, al albarán o a la factura que salga de él.</summary>
public sealed record CabeceraPresupuesto
{
    public const int LongitudMaximaPlazoEntrega = 200;

    /// <summary>Con lo que identifica el cliente lo que ha pedido.</summary>
    public string? Referencia { get; init; }

    /// <summary>A quién se dirige en casa del cliente.</summary>
    public string? AtencionDe { get; init; }

    /// <summary>Cuándo se le entregaría, con palabras: «10 días desde que lo confirme».</summary>
    public string? PlazoEntrega { get; init; }

    public Guid? ComercialId { get; init; }

    public string? ComercialNombre { get; init; }

    /// <summary>De dónde saldría la mercancía.</summary>
    public Guid? AlmacenId { get; init; }

    public string? AlmacenNombre { get; init; }

    /// <summary>Dónde se entregaría. Null = en el domicilio fiscal del cliente.</summary>
    public string? DireccionEnvio { get; init; }

    public string? Incoterm { get; init; }

    public Guid? TransportistaId { get; init; }

    public string? TransportistaNombre { get; init; }

    public PortesFactura Portes { get; init; }

    public Guid? CentroCosteId { get; init; }

    /// <summary>Cómo se pagaría. Null = como diga la ficha del cliente.</summary>
    public Guid? FormaPagoId { get; init; }

    public string? FormaPagoNombre { get; init; }

    /// <summary>Se imprimen.</summary>
    public string? Observaciones { get; init; }

    /// <summary>Solo se leen dentro.</summary>
    public string? NotasInternas { get; init; }

    /// <summary>La de un documento que sale de varios presupuestos: de cada cosa, lo del primero que la diga. Las referencias del cliente van todas, si caben.</summary>
    internal static CabeceraPresupuesto Juntar(IReadOnlyList<CabeceraPresupuesto> suyas)
    {
        var referencias = suyas.Select(c => c.Referencia).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var (comercial, almacen, transportista, formaPago) = (suyas.FirstOrDefault(c => c.ComercialId is not null), suyas.FirstOrDefault(c => c.AlmacenId is not null),
            suyas.FirstOrDefault(c => c.TransportistaId is not null), suyas.FirstOrDefault(c => c.FormaPagoId is not null));
        return new CabeceraPresupuesto
        {
            Referencia = string.Join(", ", referencias) is { Length: > 0 and <= PedidoVenta.LongitudMaximaReferencia } todas ? todas : referencias.FirstOrDefault(),
            AtencionDe = Primero(c => c.AtencionDe),
            PlazoEntrega = Primero(c => c.PlazoEntrega),
            ComercialId = comercial?.ComercialId,
            ComercialNombre = comercial?.ComercialNombre,
            AlmacenId = almacen?.AlmacenId,
            AlmacenNombre = almacen?.AlmacenNombre,
            DireccionEnvio = Primero(c => c.DireccionEnvio),
            Incoterm = Primero(c => c.Incoterm),
            TransportistaId = transportista?.TransportistaId,
            TransportistaNombre = transportista?.TransportistaNombre,
            Portes = suyas.Select(c => c.Portes).FirstOrDefault(p => p != PortesFactura.NoAplica, PortesFactura.NoAplica),
            CentroCosteId = suyas.Select(c => c.CentroCosteId).FirstOrDefault(c => c is not null),
            FormaPagoId = formaPago?.FormaPagoId,
            FormaPagoNombre = formaPago?.FormaPagoNombre,
            Observaciones = Primero(c => c.Observaciones),
            NotasInternas = Primero(c => c.NotasInternas),
        };

        string? Primero(Func<CabeceraPresupuesto, string?> que) => suyas.Select(que).FirstOrDefault(t => t is not null);
    }

    /// <summary>Sin espacios sobrantes, sin pasarse de lo que cabe y sin nombres de lo que no se ha elegido.</summary>
    internal CabeceraPresupuesto Limpia()
    {
        var (comercial, almacen, transportista, formaPago) = (Elegido(ComercialId), Elegido(AlmacenId), Elegido(TransportistaId), Elegido(FormaPagoId));
        var incoterm = Incoterm?.Trim().ToUpperInvariant();
        return new CabeceraPresupuesto
        {
            Referencia = Recortar(Referencia, PedidoVenta.LongitudMaximaReferencia),
            AtencionDe = Recortar(AtencionDe, PedidoVenta.LongitudMaximaSolicitante),
            PlazoEntrega = Recortar(PlazoEntrega, LongitudMaximaPlazoEntrega),
            ComercialId = comercial,
            ComercialNombre = comercial is null ? null : Recortar(ComercialNombre, PedidoVenta.LongitudMaximaTexto),
            AlmacenId = almacen,
            AlmacenNombre = almacen is null ? null : Recortar(AlmacenNombre, PedidoVenta.LongitudMaximaTexto),
            DireccionEnvio = Recortar(DireccionEnvio, PedidoVenta.LongitudMaximaDireccionEnvio),
            Incoterm = incoterm is not null && Factura.IncotermsValidos.Contains(incoterm) ? incoterm : null,
            TransportistaId = transportista,
            TransportistaNombre = transportista is null ? null : Recortar(TransportistaNombre, PedidoVenta.LongitudMaximaTexto),
            Portes = Portes,
            CentroCosteId = Elegido(CentroCosteId),
            FormaPagoId = formaPago,
            FormaPagoNombre = formaPago is null ? null : Recortar(FormaPagoNombre, PedidoVenta.LongitudMaximaTexto),
            Observaciones = Recortar(Observaciones, PedidoVenta.LongitudMaximaObservaciones),
            NotasInternas = Recortar(NotasInternas, PedidoVenta.LongitudMaximaObservaciones),
        };
    }

    private static Guid? Elegido(Guid? id) => id is { } suyo && suyo != Guid.Empty ? suyo : null;

    internal static string? Recortar(string? texto, int maximo) => texto?.Trim() is { Length: > 0 } suyo ? suyo.Length > maximo ? suyo[..maximo] : suyo : null;
}

/// <summary>Línea de un presupuesto (no fiscal; se recalcula al editar).</summary>
public sealed class LineaPresupuesto : EntidadBase<Guid>
{
    private LineaPresupuesto(Guid id)
        : base(id)
    {
        Descripcion = null!;
        CodigoIva = null!;
    }

    internal LineaPresupuesto(Guid empresaId, int orden, NuevaLinea datos)
        : base(datos.Id ?? Guid.NewGuid())
    {
        EmpresaId = empresaId;
        Orden = orden;
        ProductoId = datos.ProductoId;
        Descripcion = datos.Descripcion.Trim();
        Cantidad = datos.Cantidad;
        PrecioUnitario = Redondeo.PrecioLinea(datos.PrecioUnitario);
        PorcentajeDescuento = datos.PorcentajeDescuento;
        CodigoIva = datos.CodigoIva;
        PorcentajeIva = datos.PorcentajeIva;
        Base = Redondeo.Dos(Cantidad * PrecioUnitario * (1 - (PorcentajeDescuento / 100m)));
        CuotaIva = Redondeo.Dos(Base * PorcentajeIva / 100m);
        Fijar(datos.Instantanea);
    }

    /// <summary>Lo que llevaba el kit al ponerlo en el presupuesto, si el artículo es un kit.</summary>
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

    private void Fijar(InstantaneaDeLinea? instantanea) =>
        (Kit, ReferenciaCliente, Medidas, Cargos) = (instantanea?.Kit, instantanea?.ReferenciaCliente, instantanea?.Medidas is { } m ? m with { } : null, instantanea?.Cargos ?? []);

    /// <summary>Esas unidades de la línea, a su precio, para los cargos y abonos que van aparte.</summary>
    internal LineaParaCargos ParaCargos(decimal unidades) => new(Descripcion, unidades, PrecioUnitario, PorcentajeDescuento, Medidas) { Id = Id };

    public Guid EmpresaId { get; private set; }

    /// <summary>Puesto de la línea en el documento (1, 2, 3…): el orden en que se escribió.</summary>
    public int Orden { get; private set; }

    public Guid? ProductoId { get; private set; }

    public string Descripcion { get; private set; }

    public decimal Cantidad { get; private set; }

    public decimal PrecioUnitario { get; private set; }

    public decimal PorcentajeDescuento { get; private set; }

    public string CodigoIva { get; private set; }

    public decimal PorcentajeIva { get; private set; }

    public decimal Base { get; private set; }

    public decimal CuotaIva { get; private set; }

    /// <summary>Lo que ya se ha entregado con albaranes hechos directamente del presupuesto.</summary>
    public decimal CantidadServida { get; private set; }

    /// <summary>Lo que está en pedidos: se entrega y se factura desde ellos.</summary>
    public decimal CantidadPedida { get; private set; }

    /// <summary>Lo que se ofreció y el cliente ya no quiere.</summary>
    public decimal CantidadCerrada { get; private set; }

    /// <summary>Por qué no lo quiere. Null si no se ha dicho o no se ha cerrado nada.</summary>
    public string? MotivoCerrada { get; private set; }

    /// <summary>Lo que aún puede pasar a un pedido o a un albarán.</summary>
    public decimal Pendiente => Math.Max(0m, Cantidad - CantidadServida - CantidadPedida - CantidadCerrada);

    internal void Servir(decimal cantidad) => CantidadServida = Sumar(CantidadServida, cantidad);

    internal void Pedir(decimal cantidad) => CantidadPedida = Sumar(CantidadPedida, cantidad);

    /// <summary>Lo que falta ya no se espera.</summary>
    internal void Cerrar(string? motivo) => (CantidadCerrada, MotivoCerrada) = (CantidadCerrada + Pendiente, motivo);

    internal void Abrir() => (CantidadCerrada, MotivoCerrada) = (0m, null);

    private static decimal Sumar(decimal tenia, decimal cantidad) => Math.Max(0m, Math.Round(tenia + cantidad, 3, MidpointRounding.AwayFromZero));
}

/// <summary>
/// Presupuesto (oferta) a un cliente. <b>No es un documento fiscal</b>: no lleva numeración correlativa legal ni VeriFactu. Se cambia mientras es un borrador;
/// cuando el cliente ya lo tiene, lo que se le ofrece de más o de menos va en una versión nueva con el mismo número. Al aceptarlo se factura entero, o pasa a
/// pedidos o se entrega con albaranes, de una vez o por partes.
/// </summary>
public sealed class Presupuesto : RaizAgregadoEmpresa<Guid>, IDocumentoConCargos, IDocumentoConPagador, IDocumentoConMoneda
{
    private readonly List<LineaPresupuesto> _lineas = [];
    private readonly List<LineaCargoVenta> _cargos = [];

    private Presupuesto(Guid id)
        : base(id, Guid.Empty)
    {
        Serie = null!;
        NumeroCompleto = null!;
        ClienteNombre = null!;
    }

    private Presupuesto(Guid id, Guid empresaId, string serie, int ejercicio, int numero, int version, Guid clienteId, string clienteNombre, DateOnly fecha, DateOnly validez, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        (Serie, Ejercicio, Numero, Version) = (serie, ejercicio, numero, version);
        NumeroCompleto = $"{serie}{ejercicio}/{numero:D6}{(version == 1 ? null : $" v{version}")}";
        ClienteId = clienteId;
        ClienteNombre = clienteNombre;
        Fecha = fecha;
        Validez = validez;
        Estado = EstadoPresupuesto.Borrador;
        CreadoEn = ahora;
        Cabecera = new CabeceraPresupuesto();
    }

    public const int LongitudMaximaMotivo = 300;
    public const int LongitudMaximaDestinatarios = 500;

    /// <summary>El número con el que lo conoce el cliente: «P2026/000012», o «P2026/000012 v2» en su segunda versión.</summary>
    public string NumeroCompleto { get; private set; }

    public string Serie { get; private set; }

    /// <summary>El año con el que se numeró.</summary>
    public int Ejercicio { get; private set; }

    /// <summary>El mismo en todas sus versiones.</summary>
    public int Numero { get; private set; }

    /// <summary>1 el primero que se hizo; las siguientes son otras ofertas de lo mismo.</summary>
    public int Version { get; private set; }

    /// <summary>La primera versión, en las que vienen después. Null en la primera.</summary>
    public Guid? OriginalId { get; private set; }

    /// <summary>Quién lo lleva, dónde se entregaría, cómo se pagaría y lo que se le dice al cliente. Null en los anteriores a que la llevaran: vale la habitual del cliente.</summary>
    public CabeceraPresupuesto? Cabecera { get; private set; }

    /// <summary>Cuándo se le mandó al cliente por última vez. Null = aún no.</summary>
    public DateTimeOffset? EnviadoEn { get; private set; }

    /// <summary>A qué correo se le mandó. Null si se le dio de otra manera.</summary>
    public string? EnviadoA { get; private set; }

    public DateTimeOffset? RechazadoEn { get; private set; }

    /// <summary>Por qué dijo que no.</summary>
    public string? MotivoRechazo { get; private set; }

    /// <summary>Se espera la respuesta del cliente, o que se le mande.</summary>
    public bool Abierto => Estado is EstadoPresupuesto.Borrador or EstadoPresupuesto.Enviado;

    /// <summary>Se ha pasado el día hasta el que valía sin que el cliente diga nada.</summary>
    public bool Caducado(DateOnly hoy) => Abierto && Validez < hoy;

    /// <summary>En qué está: como el estado, pero dice si ha caducado y, una vez aceptado, en qué acabó y si se ha entregado entero.</summary>
    public string Situacion(DateOnly hoy) =>
        Caducado(hoy) ? "Caducado"
        : Estado != EstadoPresupuesto.Aceptado ? Estado.ToString()
        : FacturaId is not null ? "Facturado"
        : ConPendiente ? ConPedidos ? "PedidoParcial" : "EntregadoParcial"
        : ConEntregas && !ConPedidos ? "Entregado" : "EnPedido";

    public Guid ClienteId { get; private set; }

    public string ClienteNombre { get; private set; }

    public Guid? FacturarAId { get; private set; }

    public string? FacturarANombre { get; private set; }

    public Guid PagadorId => FacturarAId ?? ClienteId;

    public string PagadorNombre => FacturarANombre ?? ClienteNombre;

    /// <summary>Dice a quién se facturaría. Null, vacío o el propio cliente = al que lo recibe.</summary>
    public void EstablecerFacturarA(Guid? pagadorId, string? nombre) => (FacturarAId, FacturarANombre) = OtroPagador.De(ClienteId, pagadorId, nombre);

    /// <summary>La moneda en la que están todos sus importes (código ISO 4217).</summary>
    public string Divisa { get; private set; } = DivisasConocidas.Euro;

    /// <summary>Los euros que vale una unidad de su moneda.</summary>
    public decimal Cambio { get; private set; } = 1m;

    /// <summary>El cambio se ha acordado con el cliente: es también el de los documentos que salgan de este.</summary>
    public bool CambioPactado { get; private set; }

    public MonedaDocumento Moneda => new(Divisa, Cambio, CambioPactado);

    /// <summary>Dice en qué moneda está. Sus importes ya han de estar en ella.</summary>
    public void EstablecerMoneda(MonedaDocumento moneda)
    {
        ArgumentNullException.ThrowIfNull(moneda);
        (Divisa, Cambio, CambioPactado) = moneda;
    }

    public DateOnly Fecha { get; private set; }

    /// <summary>Fecha hasta la que es válido el presupuesto.</summary>
    public DateOnly Validez { get; private set; }

    public EstadoPresupuesto Estado { get; private set; }

    public decimal BaseImponible { get; private set; }

    public decimal CuotaIva { get; private set; }

    /// <summary>El recargo de equivalencia, si el cliente está en ese régimen.</summary>
    public decimal CuotaRecargo { get; private set; }

    public decimal Total { get; private set; }

    /// <summary>Lo que suma por cada tipo de IVA, como se le ofreció. Vacío en los anteriores a que se guardara.</summary>
    public IReadOnlyList<IvaDeTotal> Impuestos { get; private set; } = [];

    /// <summary>Factura resultante si se aceptó facturándolo, o null.</summary>
    public Guid? FacturaId { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    /// <summary>Se ha entregado algo de él con albaranes, sin pasar por un pedido.</summary>
    public bool ConEntregas => _lineas.Any(l => l.CantidadServida > 0m);

    /// <summary>Algo de él está en pedidos.</summary>
    public bool ConPedidos => _lineas.Any(l => l.CantidadPedida > 0m);

    /// <summary>Queda algo que no está ni entregado ni en un pedido, y que el cliente no ha dicho que ya no quiere.</summary>
    public bool ConPendiente => _lineas.Any(l => l.Pendiente > 0m);

    /// <summary>Lo que falta por pedir o entregar, sin impuestos: todo mientras el cliente no contesta.</summary>
    public decimal BasePendiente => Abierto ? BaseImponible
        : Recuperable ? Redondeo.Dos(_lineas.Sum(l => Redondeo.Dos(l.Pendiente * l.PrecioUnitario * (1m - (l.PorcentajeDescuento / 100m))))) : 0m;

    /// <summary>Lo que quede de él se puede pasar a un pedido o a un albarán: está abierto, o aceptado sin facturarlo entero.</summary>
    public bool Recuperable => Abierto || (Estado == EstadoPresupuesto.Aceptado && FacturaId is null);

    public IReadOnlyList<LineaPresupuesto> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    /// <summary>Todos sus cargos y abonos: los que van aparte y los que ya van en el precio o en el coste de sus líneas.</summary>
    public IReadOnlyList<LineaCargoVenta> Cargos => _cargos.OrderBy(c => c.Orden).ToList();

    /// <summary>La factura que llevó los de importe fijo de todo el presupuesto, si se factura lo entregado con albaranes: solo se cobran una vez. Los de una línea lo guardan ellos.</summary>
    public Guid? FacturaCargosId { get; private set; }

    /// <summary>El pedido que lleva los de importe fijo de todo el presupuesto: se cobran con él. Los de una línea lo guardan ellos.</summary>
    public Guid? PedidoCargosId { get; private set; }

    public bool CargosFijosCobrados => FacturaCargosId is not null || PedidoCargosId is not null;

    /// <summary>Lo que suman las líneas, sin los cargos y abonos que van aparte.</summary>
    public decimal NetoLineas => Redondeo.Dos(_lineas.Sum(l => l.Base));

    /// <summary>Los cargos y abonos que van aparte, calculados sobre todas sus líneas.</summary>
    public IReadOnlyList<CargoAparte> CargosAparte => CalculoCargos.Aparte(Cargos.Select(c => c.Datos()).ToList(), Lineas.Select(l => l.ParaCargos(l.Cantidad)).ToList());

    /// <summary>Lo que se le pide al cliente por lo que se ha pagado en su nombre: está en el total, pero no en la base.</summary>
    public decimal TotalSuplidos => CargosAparte.Where(c => c.EsSuplido).Sum(c => c.Importe);

    /// <summary>Lo que se factura ahora de él ya lleva esos de importe fijo: no se vuelven a cobrar.</summary>
    internal void AnotarCargosFijos(Guid facturaId, IReadOnlySet<Guid> cuales)
    {
        if (_cargos.CobrarFijos(cuales, facturaId))
        {
            FacturaCargosId ??= facturaId;
        }
    }

    /// <summary>Se ha anulado esa factura: sus cargos de importe fijo vuelven a estar por cobrar.</summary>
    public void LiberarCargosFijos(Guid facturaId)
    {
        FacturaCargosId = FacturaCargosId == facturaId ? null : FacturaCargosId;
        _cargos.ForEach(c => c.Liberar(facturaId));
    }

    /// <summary>Un pedido que toma algo de él lleva los de importe fijo, o ya no los lleva: entonces vuelven a estar por cobrar.</summary>
    /// <param name="losLleva">Los de todo el presupuesto.</param>
    /// <param name="deLinea">De los que son de una línea, los que lleva.</param>
    public void CargosFijosEnPedido(Guid pedidoId, bool losLleva, IReadOnlySet<Guid>? deLinea = null)
    {
        foreach (var c in _cargos.Where(c => c is { SeCobraUnaVez: true, LineaId: not null }))
        {
            if (deLinea?.Contains(c.Id) == true)
            {
                c.Cobrar(pedidoId);
            }
            else
            {
                c.Liberar(pedidoId);
            }
        }

        if (losLleva && !CargosFijosCobrados)
        {
            PedidoCargosId = pedidoId;
        }
        else if (!losLleva && PedidoCargosId == pedidoId)
        {
            PedidoCargosId = null;
        }
    }

    public static Resultado<Presupuesto> Crear(
        Guid empresaId, string serie, int numero, Guid clienteId, string clienteNombre, DateOnly fecha, DateOnly validez, IReadOnlyList<NuevaLinea> lineas, IReloj reloj,
        IReadOnlyList<CargoConIva>? cargos = null) => Crear(empresaId, serie, fecha.Year, numero, 1, clienteId, clienteNombre, fecha, validez, lineas, reloj, cargos);

    private static Resultado<Presupuesto> Crear(Guid empresaId, string serie, int ejercicio, int numero, int version, Guid clienteId, string clienteNombre, DateOnly fecha, DateOnly validez,
        IReadOnlyList<NuevaLinea> lineas, IReloj reloj, IReadOnlyList<CargoConIva>? cargos)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(reloj);

        if (lineas.Count == 0)
        {
            return Resultado.Fallo<Presupuesto>(Error.Validacion("presupuesto.sin_lineas", "El presupuesto debe tener al menos una línea."));
        }

        if (validez < fecha)
        {
            return Resultado.Fallo<Presupuesto>(CaducaAntes());
        }

        var presupuesto = new Presupuesto(Guid.NewGuid(), empresaId, serie, ejercicio, numero, version, clienteId, clienteNombre, fecha, validez, reloj.AhoraUtc);
        return presupuesto.EstablecerLineas(lineas, cargos ?? []) is { EsFallo: true } no ? Resultado.Fallo<Presupuesto>(no.Error) : Resultado.Ok(presupuesto);
    }

    private static Error CaducaAntes() => Error.Validacion("presupuesto.validez", "El presupuesto no puede dejar de valer antes de su fecha.");

    /// <summary>Se puede cambiar entero: el cliente aún no lo tiene.</summary>
    public Resultado PuedeCambiarse() => Estado switch
    {
        EstadoPresupuesto.Borrador => Resultado.Ok(),
        EstadoPresupuesto.Enviado => Resultado.Fallo(Error.Conflicto("presupuesto.no_editable", $"El presupuesto {NumeroCompleto} ya se ha enviado: para modificarlo, crea una versión nueva.")),
        EstadoPresupuesto.Rechazado => Resultado.Fallo(Error.Conflicto("presupuesto.no_editable", $"El presupuesto {NumeroCompleto} está rechazado: crea una versión nueva o vuelve a abrirlo.")),
        EstadoPresupuesto.Sustituido => Resultado.Fallo(Error.Conflicto("presupuesto.no_editable", $"Del presupuesto {NumeroCompleto} ya hay una versión más nueva.")),
        _ => Resultado.Fallo(Error.Conflicto("presupuesto.no_editable", $"El presupuesto {NumeroCompleto} ya está aceptado y no se puede cambiar.")),
    };

    public Resultado Actualizar(Guid clienteId, string clienteNombre, DateOnly fecha, DateOnly validez, IReadOnlyList<NuevaLinea> lineas, IReadOnlyList<CargoConIva>? cargos = null)
    {
        ArgumentNullException.ThrowIfNull(lineas);

        if (PuedeCambiarse() is { EsFallo: true } cerrado)
        {
            return cerrado;
        }

        if (fecha.Year != Fecha.Year)
        {
            return Resultado.Fallo(Error.Validacion("presupuesto.otro_anio", $"El número {NumeroCompleto} es de {Fecha.Year}: para otro año, crea uno nuevo."));
        }

        if (validez < fecha)
        {
            return Resultado.Fallo(CaducaAntes());
        }

        if (lineas.Count == 0)
        {
            return Resultado.Fallo(Error.Validacion("presupuesto.sin_lineas", "El presupuesto debe tener al menos una línea."));
        }

        if (EstablecerLineas(lineas, cargos ?? []) is { EsFallo: true } no)
        {
            return no;
        }

        ClienteId = clienteId;
        ClienteNombre = clienteNombre;
        Fecha = fecha;
        Validez = validez;
        return Resultado.Ok();
    }

    public void EstablecerCabecera(CabeceraPresupuesto cabecera)
    {
        ArgumentNullException.ThrowIfNull(cabecera);
        Cabecera = cabecera.Limpia();
    }

    /// <summary>Pone lo que suma por cada tipo de IVA, con su recargo de equivalencia: lo mismo que sumará la factura.</summary>
    public void EstablecerImpuestos(IReadOnlyList<IvaDeTotal> impuestos)
    {
        ArgumentNullException.ThrowIfNull(impuestos);
        Impuestos = impuestos.ToList();
        (BaseImponible, CuotaIva, CuotaRecargo) = (impuestos.Sum(i => i.Base), impuestos.Sum(i => i.Cuota), impuestos.Sum(i => i.Recargo));
        Total = BaseImponible + CuotaIva + CuotaRecargo + TotalSuplidos;
    }

    /// <summary>
    /// Lo que se puede cambiar aunque el cliente ya lo tenga: darle más días mientras no conteste, y apuntar lo que se habla con él, que solo se lee dentro.
    /// </summary>
    public Resultado Seguir(DateOnly validez, string? notasInternas)
    {
        if (validez != Validez)
        {
            if (!Abierto)
            {
                return Resultado.Fallo(Error.Conflicto("presupuesto.no_abierto", $"El presupuesto {NumeroCompleto} no está pendiente: su validez no se modifica."));
            }

            if (validez < Fecha)
            {
                return Resultado.Fallo(CaducaAntes());
            }

            Validez = validez;
        }

        EstablecerCabecera((Cabecera ?? new CabeceraPresupuesto()) with { NotasInternas = notasInternas });
        return Resultado.Ok();
    }

    // ------------------------------------------------------------------------- El cliente ya lo tiene

    /// <summary>Se le ha mandado al cliente. Los que ya no están pendientes se le pueden volver a mandar sin que cambien.</summary>
    /// <param name="destinatarios">A qué correo. Null si se le ha dado de otra manera.</param>
    public void AnotarEnvio(DateTimeOffset cuando, string? destinatarios)
    {
        if (Abierto)
        {
            (Estado, EnviadoEn, EnviadoA) = (EstadoPresupuesto.Enviado, cuando, CabeceraPresupuesto.Recortar(destinatarios, LongitudMaximaDestinatarios));
        }
    }

    /// <summary>El cliente no lo tenía: se puede volver a cambiar.</summary>
    public Resultado VolverABorrador()
    {
        if (Estado != EstadoPresupuesto.Enviado)
        {
            return Resultado.Fallo(Error.Conflicto("presupuesto.no_enviado", $"El presupuesto {NumeroCompleto} no está pendiente de respuesta del cliente."));
        }

        (Estado, EnviadoEn, EnviadoA) = (EstadoPresupuesto.Borrador, null, null);
        return Resultado.Ok();
    }

    /// <summary>
    /// Otra oferta de lo mismo, con el mismo número y la versión siguiente. Empieza como un borrador igual que este, con los precios que se ofrecieron, y este
    /// queda sustituido.
    /// </summary>
    /// <param name="version">La que le toca: una más que la última.</param>
    public Resultado<Presupuesto> NuevaVersion(int version, DateOnly fecha, DateOnly validez, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado is not (EstadoPresupuesto.Enviado or EstadoPresupuesto.Rechazado))
        {
            return Resultado.Fallo<Presupuesto>(Error.Conflicto("presupuesto.sin_version", Estado switch
            {
                EstadoPresupuesto.Borrador => $"El presupuesto {NumeroCompleto} aún es un borrador: cámbialo directamente.",
                EstadoPresupuesto.Sustituido => $"El presupuesto {NumeroCompleto} tiene una versión posterior: crea la nueva a partir de la última.",
                _ => $"El presupuesto {NumeroCompleto} ya está aceptado: para una nueva oferta, crea otro.",
            }));
        }

        var ids = Lineas.ToDictionary(l => l.Id, _ => Guid.NewGuid());
        var lineas = Lineas.Select(l => new NuevaLinea(l.Descripcion, l.Cantidad, l.PrecioUnitario, l.CodigoIva, l.PorcentajeIva, l.PorcentajeDescuento, l.ProductoId,
            Instantanea: new InstantaneaDeLinea(l.Kit, l.ReferenciaCliente, l.Medidas, l.Cargos)) { Id = ids[l.Id] }).ToList();
        var nueva = Crear(EmpresaId, Serie, Ejercicio, Numero, version, ClienteId, ClienteNombre, fecha, validez, lineas, reloj,
            Cargos.Select(c => new CargoConIva(c.Datos().EnOtra(ids), c.PorcentajeIva ?? 0m)).ToList());
        if (nueva.EsFallo)
        {
            return nueva;
        }

        nueva.Valor.OriginalId = OriginalId ?? Id;
        nueva.Valor.EstablecerCabecera(Cabecera ?? new CabeceraPresupuesto());
        nueva.Valor.EstablecerFacturarA(FacturarAId, FacturarANombre);
        nueva.Valor.EstablecerMoneda(Moneda);
        if (Impuestos.Count > 0)
        {
            nueva.Valor.EstablecerImpuestos(Impuestos);
        }

        Estado = EstadoPresupuesto.Sustituido;
        return nueva;
    }

    /// <summary>Se ha borrado la versión que lo sustituía: vuelve a estar como estaba.</summary>
    public void Restaurar()
    {
        if (Estado == EstadoPresupuesto.Sustituido)
        {
            Estado = RechazadoEn is null ? Pendiente() : EstadoPresupuesto.Rechazado;
        }
    }

    /// <summary>Se puede borrar: es un borrador que el cliente no ha visto.</summary>
    public Resultado PuedeBorrarse() => Estado == EstadoPresupuesto.Borrador ? Resultado.Ok()
        : Resultado.Fallo(Error.Conflicto("presupuesto.no_borrable", $"El presupuesto {NumeroCompleto} no es un borrador: si no procede, recházalo."));

    /// <summary>Como estaba antes de aceptarlo o rechazarlo.</summary>
    private EstadoPresupuesto Pendiente() => EnviadoEn is null ? EstadoPresupuesto.Borrador : EstadoPresupuesto.Enviado;

    // ------------------------------------------------------------------------- Lo que contesta

    /// <summary>Se puede facturar entero: nada de él se ha pedido ni entregado.</summary>
    public Resultado PuedeAceptarse() => Abierto ? Resultado.Ok() : Resultado.Fallo(Error.Conflicto("presupuesto.no_borrador",
        ConPedidos ? $"El presupuesto {NumeroCompleto} ya está en un pedido: se factura desde él."
        : ConEntregas ? $"El presupuesto {NumeroCompleto} ya tiene albaranes: el resto se entrega con otro albarán y la factura se emite desde ellos."
        : NoRecuperable()));

    /// <summary>Lo que queda de él puede pasar a un pedido.</summary>
    public Resultado PuedePedirse() => !Recuperable ? Resultado.Fallo(Error.Conflicto("presupuesto.no_borrador", NoRecuperable()))
        : ConPendiente ? Resultado.Ok()
        : Resultado.Fallo(Error.Conflicto("presupuesto.nada_pendiente", $"El presupuesto {NumeroCompleto} no tiene cantidades pendientes: está todo en pedidos, entregado o cerrado."));

    private string NoRecuperable() => Estado switch
    {
        EstadoPresupuesto.Sustituido => $"Del presupuesto {NumeroCompleto} hay una versión más nueva: usa esa.",
        EstadoPresupuesto.Rechazado => $"El presupuesto {NumeroCompleto} está rechazado: si el cliente ha cambiado de idea, vuelve a abrirlo.",
        _ => $"El presupuesto {NumeroCompleto} ya está facturado.",
    };

    public Resultado MarcarAceptado(Guid facturaId)
    {
        if (PuedeAceptarse() is { EsFallo: true } no)
        {
            return no;
        }

        Estado = EstadoPresupuesto.Aceptado;
        FacturaId = facturaId;
        return Resultado.Ok();
    }

    /// <summary>Vuelve a dejar el presupuesto pendiente, como estaba, porque se ha anulado la factura con la que se aceptó. Solo si es la suya.</summary>
    public bool Reabrir(Guid facturaId)
    {
        if (Estado != EstadoPresupuesto.Aceptado || FacturaId != facturaId)
        {
            return false;
        }

        (Estado, FacturaId) = (Pendiente(), null);
        return true;
    }

    /// <summary>Anota lo que se entrega de él con un albarán, sin pasar por un pedido. Entregar algo es aceptarlo.</summary>
    public Resultado RegistrarEntrega(IReadOnlyList<(Guid LineaId, decimal Cantidad)> entregas) => Tomar(entregas, "por entregar", (l, cantidad) => l.Servir(cantidad));

    /// <summary>Anota lo que toma de él un pedido. Pedir algo es aceptarlo.</summary>
    public Resultado RegistrarPedido(IReadOnlyList<(Guid LineaId, decimal Cantidad)> pedidas) => Tomar(pedidas, "por pedir", (l, cantidad) => l.Pedir(cantidad));

    private Resultado Tomar(IReadOnlyList<(Guid LineaId, decimal Cantidad)> lineas, string que, Action<LineaPresupuesto, decimal> anotar)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (!Recuperable)
        {
            return Resultado.Fallo(Error.Conflicto("presupuesto.no_entregable", NoRecuperable()));
        }

        foreach (var suyas in lineas.GroupBy(e => e.LineaId))
        {
            var linea = _lineas.SingleOrDefault(l => l.Id == suyas.Key);
            if (linea is null)
            {
                return Resultado.Fallo(Error.Validacion("presupuesto.linea_desconocida", $"Una de las líneas no es del presupuesto {NumeroCompleto}."));
            }

            if (suyas.Any(e => e.Cantidad <= 0m))
            {
                return Resultado.Fallo(Error.Validacion("presupuesto.entrega_invalida", "La cantidad debe ser mayor que cero."));
            }

            if (suyas.Sum(e => e.Cantidad) > linea.Pendiente)
            {
                return Resultado.Fallo(Error.Validacion("presupuesto.entrega_excede", linea.Pendiente > 0m || linea.CantidadPedida == 0m
                    ? $"«{linea.Descripcion}»: quedan {linea.Pendiente.EnEspanol()} {que} en el presupuesto {NumeroCompleto}."
                    : $"«{linea.Descripcion}» del presupuesto {NumeroCompleto} ya está en un pedido."));
            }
        }

        foreach (var (lineaId, cantidad) in lineas)
        {
            anotar(_lineas.Single(l => l.Id == lineaId), cantidad);
        }

        Estado = EstadoPresupuesto.Aceptado;
        return Resultado.Ok();
    }

    /// <summary>Deshace lo entregado con un albarán que se anula o se cambia. Si ya no queda nada tomado de él, vuelve a estar pendiente, como antes.</summary>
    public void DeshacerEntrega(IReadOnlyList<(Guid LineaId, decimal Cantidad)> entregas) => Devolver(entregas, (l, cantidad) => l.Servir(-cantidad));

    /// <summary>Un pedido ya no toma eso de él, porque se ha cancelado o cambiado. Si ya no queda nada tomado, vuelve a estar pendiente, como antes.</summary>
    public void DeshacerPedido(IReadOnlyList<(Guid LineaId, decimal Cantidad)> pedidas) => Devolver(pedidas, (l, cantidad) => l.Pedir(-cantidad));

    private void Devolver(IReadOnlyList<(Guid LineaId, decimal Cantidad)> lineas, Action<LineaPresupuesto, decimal> anotar)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        foreach (var (lineaId, cantidad) in lineas)
        {
            if (_lineas.SingleOrDefault(l => l.Id == lineaId) is { } linea)
            {
                anotar(linea, cantidad);
            }
        }

        if (lineas.Count > 0)
        {
            VolverSiNoTieneNada();
        }
    }

    /// <summary>Sin nada pedido ni entregado, no está aceptado: vuelve a estar como antes de aceptarlo, con todo lo que se ofreció.</summary>
    private void VolverSiNoTieneNada()
    {
        if (Estado == EstadoPresupuesto.Aceptado && FacturaId is null && !ConEntregas && !ConPedidos)
        {
            Estado = Pendiente();
            _lineas.ForEach(l => l.Abrir());
        }
    }

    /// <summary>El cliente ya no quiere lo que falta de esas líneas: ni se espera ni se ofrece al hacer otro documento. Si no ha querido nada, lo que toca es rechazarlo.</summary>
    /// <param name="lineaIds">Null = todas las que tengan algo pendiente.</param>
    public Resultado DarPorCerrado(IReadOnlyCollection<Guid>? lineaIds, string? motivo)
    {
        if (Abierto)
        {
            return Resultado.Fallo(Error.Conflicto("presupuesto.nada_pedido", $"El presupuesto {NumeroCompleto} no tiene pedidos ni entregas: si el cliente no lo acepta, recházalo."));
        }

        if (!Recuperable)
        {
            return Resultado.Fallo(Error.Conflicto("presupuesto.no_abierto", NoRecuperable()));
        }

        if (lineaIds?.All(id => _lineas.Exists(l => l.Id == id)) == false)
        {
            return Resultado.Fallo(Error.Validacion("presupuesto.linea_desconocida", $"Una de las líneas no es del presupuesto {NumeroCompleto}."));
        }

        var suyas = _lineas.Where(l => l.Pendiente > 0m && lineaIds?.Contains(l.Id) != false).ToList();
        if (suyas.Count == 0)
        {
            return Resultado.Fallo(Error.Conflicto("presupuesto.nada_pendiente", lineaIds is null ? $"El presupuesto {NumeroCompleto} no tiene cantidades pendientes." : "No quedan cantidades pendientes."));
        }

        suyas.ForEach(l => l.Cerrar(CabeceraPresupuesto.Recortar(motivo, LongitudMaximaMotivo)));
        return Resultado.Ok();
    }

    /// <summary>El cliente ha dicho que no.</summary>
    public Resultado Rechazar(string? motivo, DateTimeOffset cuando)
    {
        if (!Abierto)
        {
            return Resultado.Fallo(Error.Conflicto("presupuesto.no_borrador", $"El presupuesto {NumeroCompleto} no está pendiente: no se puede rechazar."));
        }

        (Estado, RechazadoEn, MotivoRechazo) = (EstadoPresupuesto.Rechazado, cuando, CabeceraPresupuesto.Recortar(motivo, LongitudMaximaMotivo));
        return Resultado.Ok();
    }

    /// <summary>El cliente ha cambiado de idea: vuelve a estar pendiente, como antes de rechazarlo, o vuelve a estarlo lo que se dio por cerrado.</summary>
    public Resultado VolverAAbrir()
    {
        if (Estado == EstadoPresupuesto.Rechazado)
        {
            (Estado, RechazadoEn, MotivoRechazo) = (Pendiente(), null, null);
            return Resultado.Ok();
        }

        if (!_lineas.Exists(l => l.CantidadCerrada > 0m))
        {
            return Resultado.Fallo(Error.Conflicto("presupuesto.no_rechazado", $"El presupuesto {NumeroCompleto} no está rechazado ni tiene cantidades cerradas."));
        }

        _lineas.ForEach(l => l.Abrir());
        VolverSiNoTieneNada();
        return Resultado.Ok();
    }

    private Resultado EstablecerLineas(IReadOnlyList<NuevaLinea> lineas, IReadOnlyList<CargoConIva> cargos)
    {
        if (DatosCargo.NoCaben(cargos.Select(c => c.Datos).ToList(), lineas.Select(l => l.Id).OfType<Guid>()) is { } noCaben)
        {
            return Resultado.Fallo(noCaben);
        }

        _cargos.Clear();
        _cargos.AddRange(cargos.Select((c, i) => new LineaCargoVenta(Guid.NewGuid(), i + 1, c.Datos, c.PorcentajeIva)));
        _lineas.Clear();
        foreach (var datos in lineas)
        {
            _lineas.Add(new LineaPresupuesto(EmpresaId, _lineas.Count + 1, datos));
        }

        // Los que van aparte llevan cada uno su IVA, como en la factura; los suplidos, ninguno.
        var suyos = Cargos;
        var aparte = CargosAparte.Where(c => !c.EsSuplido).Select(c => (c.Importe, Cuota: Redondeo.Dos(c.Importe * (suyos[c.Orden - 1].PorcentajeIva ?? 0m) / 100m))).ToList();
        BaseImponible = Redondeo.Dos(NetoLineas + aparte.Sum(c => c.Importe));
        CuotaIva = Redondeo.Dos(_lineas.Sum(l => l.CuotaIva) + aparte.Sum(c => c.Cuota));
        (CuotaRecargo, Impuestos) = (0m, []);
        Total = Redondeo.Dos(BaseImponible + CuotaIva + TotalSuplidos);
        return Resultado.Ok();
    }
}
