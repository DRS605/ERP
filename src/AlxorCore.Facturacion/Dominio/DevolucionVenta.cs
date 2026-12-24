using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Por dónde va una devolución.</summary>
public enum EstadoDevolucionVenta
{
    /// <summary>Se le ha dicho al cliente que lo devuelva, y aún no ha llegado. No cambia nada hasta entonces.</summary>
    PorRecibir = 1,

    /// <summary>Ha llegado, y falta abonarle al cliente lo que ya se le había facturado.</summary>
    PorAbonar = 2,

    /// <summary>Se le ha abonado todo lo que se le había facturado.</summary>
    Abonada = 3,

    /// <summary>No se le había facturado: se descuenta de lo que queda por facturar, y no hay nada que abonar.</summary>
    Descontada = 4,

    /// <summary>Se ha decidido no abonarla, con su motivo. Se puede reabrir.</summary>
    SinAbono = 5,

    /// <summary>Al final no se devolvió. Conserva su número.</summary>
    Anulada = 6,
}

/// <summary>Los datos de una línea nueva: lo que se devuelve, de dónde viene y a qué precio se vendió.</summary>
/// <param name="AlbaranId">El albarán con el que se entregó. Null si salió con una factura o un ticket.</param>
/// <param name="FacturaId">La factura con la que salió. Con albarán, aquella de la que se quiere abonar antes, si se ha dicho.</param>
/// <param name="Lote">El que devuelve. Null = el que salió.</param>
/// <param name="PrecioUnitario">Al que se vendió, en la moneda de la devolución y sin IVA. Null = se entregó sin precio.</param>
/// <param name="MotivoId">Si no es el de la devolución entera.</param>
public sealed record NuevaLineaDevolucion(Guid? AlbaranId, Guid? LineaAlbaranId, string? AlbaranNumero, DateOnly? AlbaranFecha, Guid? FacturaId, Guid? LineaFacturaId, string? FacturaNumero, DateOnly? FacturaFecha,
    Guid? ProductoId, string Descripcion, decimal Cantidad, DestinoDevolucion Destino, string? Lote, decimal? PrecioUnitario, decimal PorcentajeDescuento, string CodigoIva,
    InstantaneaDeLinea? Instantanea = null, IReadOnlyList<PlasticoDeLinea>? Plastico = null, Guid? MotivoId = null, string? MotivoNombre = null);

/// <summary>Una línea de una devolución: cuánto se devuelve de una línea de un albarán, de una factura o de un ticket.</summary>
public sealed class LineaDevolucionVenta
{
    private LineaDevolucionVenta()
    {
        Descripcion = null!;
        CodigoIva = null!;
    }

    internal LineaDevolucionVenta(Guid id, int orden, NuevaLineaDevolucion d)
    {
        Id = id;
        Orden = orden;
        (AlbaranId, LineaAlbaranId, AlbaranNumero, AlbaranFecha) = (d.AlbaranId, d.LineaAlbaranId, d.AlbaranNumero, d.AlbaranFecha);
        (FacturaId, LineaFacturaId, FacturaNumero, FacturaFecha) = (d.FacturaId, d.LineaFacturaId, d.FacturaNumero, d.FacturaFecha);
        ProductoId = d.ProductoId;
        Descripcion = d.Descripcion.Trim();
        Cantidad = d.Cantidad;
        Destino = d.Destino;
        Lote = string.IsNullOrWhiteSpace(d.Lote) ? null : d.Lote.Trim();
        CodigoIva = d.CodigoIva;
        FijarPrecio(d.PrecioUnitario, d.PorcentajeDescuento, d.CodigoIva);
        (Kit, ReferenciaCliente, Medidas) = (d.Instantanea?.Kit, d.Instantanea?.ReferenciaCliente, d.Instantanea?.Medidas is { } m ? m with { } : null);
        Plastico = d.Plastico ?? [];
        (MotivoId, MotivoNombre) = (d.MotivoId, d.MotivoNombre);
    }

    public Guid Id { get; private set; }

    public int Orden { get; private set; }

    /// <summary>El albarán con el que se entregó, y cuál de sus líneas. Null si salió con una factura o un ticket.</summary>
    public Guid? AlbaranId { get; private set; }

    public Guid? LineaAlbaranId { get; private set; }

    public string? AlbaranNumero { get; private set; }

    public DateOnly? AlbaranFecha { get; private set; }

    /// <summary>La factura o el ticket con el que salió. Con albarán, la factura de la que se abona antes, si se ha dicho.</summary>
    public Guid? FacturaId { get; private set; }

    public Guid? LineaFacturaId { get; private set; }

    public string? FacturaNumero { get; private set; }

    public DateOnly? FacturaFecha { get; private set; }

    public Guid? ProductoId { get; private set; }

    public string Descripcion { get; private set; }

    public decimal Cantidad { get; private set; }

    public DestinoDevolucion Destino { get; private set; }

    /// <summary>El lote que devuelve. Null = el que salió.</summary>
    public string? Lote { get; private set; }

    /// <summary>Al que se vendió, sin IVA. Null = se entregó sin precio y aún no lo tiene.</summary>
    public decimal? PrecioUnitario { get; private set; }

    public decimal PorcentajeDescuento { get; private set; }

    public string CodigoIva { get; private set; }

    public KitDeLinea? Kit { get; private set; }

    /// <summary>El código que le da el cliente al artículo.</summary>
    public string? ReferenciaCliente { get; private set; }

    public MedidasDeLinea? Medidas { get; private set; }

    /// <summary>El plástico que lleva cada unidad, para el impuesto sobre los envases. Vacío si no lleva.</summary>
    public IReadOnlyList<PlasticoDeLinea> Plastico { get; private set; } = [];

    /// <summary>Por qué se devuelve esto, si no es por lo mismo que lo demás.</summary>
    public Guid? MotivoId { get; private set; }

    public string? MotivoNombre { get; private set; }

    /// <summary>Lo que se descuenta de lo que quedaba por facturar del albarán: no hace falta abonarlo.</summary>
    public decimal CantidadDescontada { get; private set; }

    /// <summary>Lo que ya se le ha abonado al cliente.</summary>
    public decimal CantidadAbonada { get; private set; }

    /// <summary>Lo que falta por abonarle, una vez recibido.</summary>
    public decimal PorAbonar => Math.Max(0m, Cantidad - CantidadDescontada - CantidadAbonada);

    /// <summary>Lo que valía sin IVA. Cero si se entregó sin precio.</summary>
    public decimal Base => BaseDe(Cantidad);

    public decimal BaseDe(decimal unidades) => Redondeo.Dos(unidades * (PrecioUnitario ?? 0m) * (1m - (PorcentajeDescuento / 100m)));

    /// <summary>Lo que vuelve: el artículo o, si es un kit, sus componentes.</summary>
    public IEnumerable<(Guid ProductoId, decimal Cantidad)> Mercancia => MercanciaDeLinea.De(ProductoId, Kit, Cantidad);

    internal void FijarPrecio(decimal? precio, decimal descuento, string codigoIva) => (PrecioUnitario, PorcentajeDescuento, CodigoIva) = (precio, descuento, codigoIva);

    internal void AnotarDescontada(decimal cantidad) => CantidadDescontada = Math.Clamp(cantidad, 0m, Cantidad - CantidadAbonada);

    internal void Abonar(decimal cantidad) => CantidadAbonada += cantidad;
}

/// <summary>Lo que una rectificativa ha abonado de una línea de la devolución.</summary>
public sealed class AbonoDevolucionVenta
{
    private AbonoDevolucionVenta() => FacturaNumero = null!;

    internal AbonoDevolucionVenta(Guid facturaId, string facturaNumero, Guid lineaDevolucionId, decimal cantidad) =>
        (Id, FacturaId, FacturaNumero, LineaDevolucionId, Cantidad) = (Guid.NewGuid(), facturaId, facturaNumero, lineaDevolucionId, cantidad);

    public Guid Id { get; private set; }

    public Guid FacturaId { get; private set; }

    public string FacturaNumero { get; private set; }

    public Guid LineaDevolucionId { get; private set; }

    public decimal Cantidad { get; private set; }
}

/// <summary>
/// Lo que devuelve un cliente de lo que se le entregó con uno o varios albaranes, facturas o tickets. Es la entrada real en el almacén: lo que se haga después
/// para abonárselo ya no lo mueve. Lo que aún no se le había facturado se descuenta de lo pendiente; lo demás se le abona con una rectificativa.
/// </summary>
public sealed class DevolucionVenta : RaizAgregadoEmpresa<Guid>
{
    public const string SeriePorDefecto = "DV";
    public const int LongitudMaximaTexto = 120;
    public const int LongitudMaximaReferencia = 60;
    public const int LongitudMaximaExplicacion = 500;
    public const int LongitudMaximaObservaciones = 1000;
    public const int LongitudMaximaMatricula = 40;

    private readonly List<LineaDevolucionVenta> _lineas = [];
    private readonly List<AbonoDevolucionVenta> _abonos = [];

    private DevolucionVenta(Guid id)
        : base(id, Guid.Empty)
    {
        ClienteNombre = null!;
        Serie = null!;
        MotivoNombre = null!;
    }

    private DevolucionVenta(Guid empresaId, Guid? clienteId, string clienteNombre, DateOnly fecha, string serie, int numero, DateTimeOffset ahora)
        : base(Guid.NewGuid(), empresaId)
    {
        (ClienteId, ClienteNombre) = (clienteId, clienteNombre.Trim());
        (Fecha, Ejercicio, Serie, Numero) = (fecha, fecha.Year, serie.Trim().ToUpperInvariant(), numero);
        MotivoNombre = null!;
        CreadoEn = ahora;
    }

    /// <summary>El que lo recibió y lo devuelve. Null si es de un ticket sin cliente.</summary>
    public Guid? ClienteId { get; private set; }

    public string ClienteNombre { get; private set; }

    /// <summary>El cliente al que se le factura, y al que se le abona, si es otro.</summary>
    public Guid? FacturarAId { get; private set; }

    public string? FacturarANombre { get; private set; }

    public string Serie { get; private set; }

    /// <summary>El año de su fecha: la numeración empieza de nuevo cada año.</summary>
    public int Ejercicio { get; private set; }

    public int Numero { get; private set; }

    public string NumeroCompleto => NumeroDe(Serie, Fecha, Numero);

    public static string NumeroDe(string serie, DateOnly fecha, int numero) => $"{serie}{fecha.Year}/{numero:D5}";

    public DateOnly Fecha { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public EstadoDevolucionVenta Estado { get; private set; } = EstadoDevolucionVenta.PorRecibir;

    /// <summary>El día que entró la mercancía. Null si aún no ha llegado.</summary>
    public DateOnly? FechaRecepcion { get; private set; }

    /// <summary>La moneda de sus importes, y los euros que vale una unidad.</summary>
    public string Divisa { get; private set; } = DivisasConocidas.Euro;

    public decimal Cambio { get; private set; } = 1m;

    public MonedaDocumento Moneda => new(Divisa, Cambio);

    public Guid MotivoId { get; private set; }

    public string MotivoNombre { get; private set; }

    /// <summary>Devuelve envases o embalajes, no mercancía.</summary>
    public bool EsDeEnvases { get; private set; }

    /// <summary>No devuelve nada: es algo que se le facturó o se le apuntó en el albarán y no le llegó.</summary>
    public bool EsFalta { get; private set; }

    /// <summary>La reclamación que compensa. Null si no viene de ninguna.</summary>
    public Guid? ReclamacionId { get; private set; }

    public string? ReclamacionNumero { get; private set; }

    /// <summary>Qué ha pasado, si hace falta decir más que el motivo.</summary>
    public string? Explicacion { get; private set; }

    /// <summary>El número con el que la identifica el cliente.</summary>
    public string? Referencia { get; private set; }

    /// <summary>El almacén en el que entra. Null = cada cosa, en el que salió.</summary>
    public Guid? AlmacenId { get; private set; }

    public string? AlmacenNombre { get; private set; }

    /// <summary>Quien la trae. Null = la trae el cliente, o la hemos recogido nosotros.</summary>
    public Guid? TransportistaId { get; private set; }

    public string? TransportistaNombre { get; private set; }

    public string? Matricula { get; private set; }

    public int? Bultos { get; private set; }

    /// <summary>Se imprimen en el documento.</summary>
    public string? Observaciones { get; private set; }

    /// <summary>Notas para la casa: no se imprimen ni las ve el cliente.</summary>
    public string? NotasInternas { get; private set; }

    /// <summary>Por qué se anuló o por qué no se abona.</summary>
    public string? MotivoCierre { get; private set; }

    public DateTimeOffset? CerradaEn { get; private set; }

    public IReadOnlyList<LineaDevolucionVenta> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    public IReadOnlyList<AbonoDevolucionVenta> Abonos => _abonos;

    /// <summary>Lo que valía lo devuelto, sin IVA y en su moneda.</summary>
    public decimal Base => _lineas.Sum(l => l.Base);

    /// <summary>Lo que vale lo que falta por abonar, sin IVA y en su moneda.</summary>
    public decimal BasePorAbonar => Estado is EstadoDevolucionVenta.PorAbonar ? _lineas.Sum(l => l.BaseDe(l.PorAbonar)) : 0m;

    /// <summary>Ha entrado, y cuenta en los albaranes y en las facturas de las que sale.</summary>
    public bool Recibida => Estado is not (EstadoDevolucionVenta.PorRecibir or EstadoDevolucionVenta.Anulada);

    /// <summary>Los albaranes de los que sale, en el orden de sus líneas.</summary>
    public IReadOnlyList<Guid> AlbaranIds => Lineas.Select(l => l.AlbaranId).OfType<Guid>().Distinct().ToList();

    public static Resultado<DevolucionVenta> Crear(Guid empresaId, Guid? clienteId, string clienteNombre, DateOnly fecha, string? serie, int numero, MonedaDocumento moneda,
        IReadOnlyList<NuevaLineaDevolucion> lineas, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        ArgumentNullException.ThrowIfNull(moneda);
        ArgumentNullException.ThrowIfNull(clienteNombre);
        var devolucion = new DevolucionVenta(empresaId, clienteId, clienteNombre, fecha, string.IsNullOrWhiteSpace(serie) ? SeriePorDefecto : serie, numero, reloj.AhoraUtc)
        {
            Divisa = moneda.Divisa,
            Cambio = moneda.Tasa,
        };
        return devolucion.CambiarLineas(lineas) is { EsFallo: true } no ? Resultado.Fallo<DevolucionVenta>(no.Error) : Resultado.Ok(devolucion);
    }

    /// <summary>Pone estas líneas en lugar de las que tenía. Solo mientras no ha llegado.</summary>
    public Resultado CambiarLineas(IReadOnlyList<NuevaLineaDevolucion> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (Estado is not EstadoDevolucionVenta.PorRecibir)
        {
            return Resultado.Fallo(Error.Conflicto("devolucion.ya_recibida", $"La devolución {NumeroCompleto} ya ha entrado en almacén: para modificar sus líneas, anúlala y crea otra."));
        }

        if (lineas.Count == 0)
        {
            return Resultado.Fallo(Error.Validacion("devolucion.sin_lineas", "Indica las líneas a devolver."));
        }

        foreach (var l in lineas)
        {
            if (l.Cantidad <= 0m)
            {
                return Resultado.Fallo(Error.Validacion("devolucion.cantidad", $"La cantidad de «{l.Descripcion}» debe ser mayor que cero."));
            }

            if (l.LineaAlbaranId is null && l.LineaFacturaId is null)
            {
                return Resultado.Fallo(Error.Validacion("devolucion.sin_origen", $"Indica el albarán, la factura o el ticket de «{l.Descripcion}»."));
            }

            if (!Enum.IsDefined(l.Destino))
            {
                return Resultado.Fallo(Error.Validacion("devolucion.destino", $"Indica el destino de «{l.Descripcion}»."));
            }

            if (l.Lote?.Trim().Length > LineaAlbaranVenta.LongitudMaximaLote)
            {
                return Resultado.Fallo(Error.Validacion("devolucion.lote", $"El lote no puede pasar de {LineaAlbaranVenta.LongitudMaximaLote} caracteres."));
            }
        }

        _lineas.Clear();
        _lineas.AddRange(lineas.Select((l, i) => new LineaDevolucionVenta(Guid.NewGuid(), i + 1, l)));
        return Resultado.Ok();
    }

    public void EstablecerFacturarA(Guid? pagadorId, string? nombre) => (FacturarAId, FacturarANombre) = OtroPagador.De(ClienteId ?? Guid.Empty, pagadorId, nombre);

    /// <summary>Por qué lo devuelve.</summary>
    public Resultado EstablecerMotivo(MotivoIncidencia motivo, string? explicacion)
    {
        ArgumentNullException.ThrowIfNull(motivo);
        var texto = Recortar(explicacion, LongitudMaximaExplicacion);
        if (motivo.PideExplicacion && texto is null)
        {
            return Resultado.Fallo(Error.Validacion("devolucion.sin_explicacion", $"El motivo «{motivo.Nombre}» requiere una explicación."));
        }

        (MotivoId, MotivoNombre, EsDeEnvases, EsFalta, Explicacion) = (motivo.Id, motivo.Nombre, motivo.EsDeEnvases, motivo.EsFalta, texto);
        return Resultado.Ok();
    }

    /// <summary>De qué reclamación viene.</summary>
    public void EstablecerReclamacion(ReclamacionVenta reclamacion)
    {
        ArgumentNullException.ThrowIfNull(reclamacion);
        (ReclamacionId, ReclamacionNumero) = (reclamacion.Id, reclamacion.NumeroCompleto);
    }

    /// <summary>El almacén en el que entra. Null = cada cosa, en el que salió. Una vez dentro ya no cambia.</summary>
    public void EstablecerAlmacen(Guid? almacenId, string? nombre)
    {
        if (Estado is EstadoDevolucionVenta.PorRecibir)
        {
            (AlmacenId, AlmacenNombre) = almacenId is { } id && id != Guid.Empty ? ((Guid?)id, Recortar(nombre, LongitudMaximaTexto)) : (null, null);
        }
    }

    public void EstablecerTransporte(Guid? transportistaId, string? nombre, string? matricula, int? bultos)
    {
        (TransportistaId, TransportistaNombre) = transportistaId is { } id && id != Guid.Empty ? ((Guid?)id, Recortar(nombre, LongitudMaximaTexto)) : (null, null);
        Matricula = Recortar(matricula, LongitudMaximaMatricula);
        Bultos = bultos > 0 ? bultos : null;
    }

    public void EstablecerTextos(string? referencia, string? observaciones, string? notasInternas)
    {
        Referencia = Recortar(referencia, LongitudMaximaReferencia);
        Observaciones = Recortar(observaciones, LongitudMaximaObservaciones);
        NotasInternas = Recortar(notasInternas, LongitudMaximaObservaciones);
    }

    /// <summary>La mercancía ha llegado.</summary>
    public Resultado Recibir(DateOnly fecha)
    {
        if (Estado is not EstadoDevolucionVenta.PorRecibir)
        {
            return Resultado.Fallo(Estado is EstadoDevolucionVenta.Anulada ? EstaAnulada() : Error.Conflicto("devolucion.ya_recibida", $"La devolución {NumeroCompleto} ya ha entrado en el almacén."));
        }

        if (fecha < Fecha)
        {
            return Resultado.Fallo(Error.Validacion("devolucion.fecha_recepcion", "No puede haber llegado antes del día de la devolución."));
        }

        FechaRecepcion = fecha;
        Estado = EstadoDevolucionVenta.PorAbonar;
        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>
    /// Pone al día lo que se descuenta de lo que faltaba por facturar, y los precios de lo que se entregó sin ellos. Cambia cuando cambian sus albaranes.
    /// </summary>
    public void PonerAlDia(IReadOnlyCollection<LineaDevueltaDeAlbaran> suyas)
    {
        ArgumentNullException.ThrowIfNull(suyas);
        foreach (var linea in _lineas)
        {
            if (suyas.FirstOrDefault(s => s.LineaDevolucionId == linea.Id) is not { } suya)
            {
                continue;
            }

            linea.FijarPrecio(suya.PrecioUnitario, suya.PorcentajeDescuento, suya.CodigoIva);
            if (Recibida)
            {
                linea.AnotarDescontada(suya.Descontada);
            }
        }

        RecalcularEstado();
    }

    /// <summary>Anota lo que le abona una rectificativa.</summary>
    public Resultado Abonar(Guid facturaId, string facturaNumero, IReadOnlyList<(Guid LineaId, decimal Cantidad)> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (PuedeAbonarse() is { EsFallo: true } no)
        {
            return no;
        }

        foreach (var (lineaId, cantidad) in lineas)
        {
            if (_lineas.Find(l => l.Id == lineaId) is not { } linea || cantidad <= 0m || cantidad > linea.PorAbonar)
            {
                return Resultado.Fallo(Error.Validacion("devolucion.abono_de_mas", $"La cantidad a abonar supera la pendiente de la devolución {NumeroCompleto}."));
            }

            linea.Abonar(cantidad);
            _abonos.Add(new AbonoDevolucionVenta(facturaId, facturaNumero, lineaId, cantidad));
        }

        RecalcularEstado();
        return Resultado.Ok();
    }

    public Resultado PuedeAbonarse() => Estado switch
    {
        EstadoDevolucionVenta.PorAbonar => Resultado.Ok(),
        EstadoDevolucionVenta.PorRecibir => Resultado.Fallo(Error.Conflicto("devolucion.sin_recibir", $"La devolución {NumeroCompleto} aún no ha llegado: recíbela antes de abonarla.")),
        EstadoDevolucionVenta.SinAbono => Resultado.Fallo(Error.Conflicto("devolucion.sin_abono", $"Se decidió no abonar la devolución {NumeroCompleto}: ábrela de nuevo para abonarla.")),
        EstadoDevolucionVenta.Descontada => Resultado.Fallo(Error.Conflicto("devolucion.nada_que_abonar", $"La devolución {NumeroCompleto} corresponde a entregas sin facturar: no procede abono.")),
        EstadoDevolucionVenta.Abonada => Resultado.Fallo(Error.Conflicto("devolucion.abonada", $"La devolución {NumeroCompleto} ya está abonada.")),
        _ => Resultado.Fallo(EstaAnulada()),
    };

    /// <summary>Decide que lo que falta no se le abona al cliente.</summary>
    public Resultado CerrarSinAbono(string? motivo, DateTimeOffset ahora)
    {
        if (PuedeAbonarse() is { EsFallo: true } no)
        {
            return no;
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            return Resultado.Fallo(Error.Validacion("devolucion.sin_motivo", "Indica el motivo del cierre sin abono."));
        }

        Estado = EstadoDevolucionVenta.SinAbono;
        (MotivoCierre, CerradaEn) = (Recortar(motivo, LongitudMaximaExplicacion), ahora);
        return Resultado.Ok();
    }

    /// <summary>Al final sí se le abona.</summary>
    public Resultado Reabrir()
    {
        if (Estado is not EstadoDevolucionVenta.SinAbono)
        {
            return Resultado.Fallo(Error.Conflicto("devolucion.no_cerrada", "La devolución no está cerrada sin abono."));
        }

        Estado = EstadoDevolucionVenta.PorAbonar;
        (MotivoCierre, CerradaEn) = (null, null);
        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>Al final no se devuelve: lo que hubiera entrado sale otra vez. Si ya se ha abonado algo, no se puede.</summary>
    public Resultado Anular(string? motivo, DateTimeOffset ahora)
    {
        if (Estado is EstadoDevolucionVenta.Anulada)
        {
            return Resultado.Fallo(EstaAnulada());
        }

        if (_abonos.Count > 0)
        {
            return Resultado.Fallo(Error.Conflicto("devolucion.con_abono", $"La devolución {NumeroCompleto} ya está abonada con la {_abonos[0].FacturaNumero}, que no se puede anular."));
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            return Resultado.Fallo(Error.Validacion("devolucion.sin_motivo", "Indica el motivo de la anulación."));
        }

        Estado = EstadoDevolucionVenta.Anulada;
        (MotivoCierre, CerradaEn) = (Recortar(motivo, LongitudMaximaExplicacion), ahora);
        foreach (var linea in _lineas)
        {
            linea.AnotarDescontada(0m);
        }

        return Resultado.Ok();
    }

    private Error EstaAnulada() => Error.Conflicto("devolucion.anulada", $"La devolución {NumeroCompleto} está anulada.");

    private void RecalcularEstado()
    {
        if (Estado is EstadoDevolucionVenta.PorAbonar or EstadoDevolucionVenta.Abonada or EstadoDevolucionVenta.Descontada)
        {
            Estado = _lineas.Exists(l => l.PorAbonar > 0m) ? EstadoDevolucionVenta.PorAbonar
                : _abonos.Count > 0 ? EstadoDevolucionVenta.Abonada
                : EstadoDevolucionVenta.Descontada;
        }
    }

    private static string? Recortar(string? valor, int maximo) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim() is var limpio && limpio.Length > maximo ? limpio[..maximo] : limpio;
}
