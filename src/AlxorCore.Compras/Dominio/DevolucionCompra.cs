using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Compras.Dominio;

/// <summary>Por dónde va una devolución a un proveedor.</summary>
public enum EstadoDevolucionCompra
{
    /// <summary>La mercancía sigue en el almacén: falta la autorización del proveedor o que la recojan. No cambia nada hasta que sale.</summary>
    Preparada = 1,

    /// <summary>Ha salido, y el proveedor tiene que abonar lo que ya había facturado.</summary>
    PorAbonar = 2,

    /// <summary>Ha salido, y el proveedor tiene que enviar otra mercancía en su lugar.</summary>
    PorReponer = 3,

    /// <summary>El proveedor ha abonado todo lo que había facturado.</summary>
    Abonada = 4,

    /// <summary>El proveedor ha enviado la mercancía que la sustituye.</summary>
    Repuesta = 5,

    /// <summary>El proveedor no la había facturado: se descuenta de lo que queda por facturar, y no hay nada que abonar.</summary>
    Descontada = 6,

    /// <summary>Se da por cerrada sin que el proveedor la compense, con su motivo. Se puede reabrir.</summary>
    Cerrada = 7,

    /// <summary>Al final no se devolvió. Conserva su número.</summary>
    Anulada = 8,
}

/// <summary>Qué se le pide al proveedor a cambio.</summary>
public enum CompensacionDevolucion
{
    /// <summary>Que abone lo devuelto o, si no lo ha facturado, que no lo facture.</summary>
    Abono = 1,

    /// <summary>Que envíe la misma cantidad de mercancía. Su factura no cambia.</summary>
    Reposicion = 2,
}

/// <summary>Por qué se devuelve.</summary>
public enum CausaDevolucionCompra
{
    Defectuosa = 1,
    Calidad = 2,
    Deteriorada = 3,
    Caducada = 4,
    ArticuloEquivocado = 5,
    Exceso = 6,
    FueraDePlazo = 7,
    Retirada = 8,
    Acordada = 9,
    Envases = 10,
    Otra = 11,
}

/// <summary>Un lote (o un número de serie) de lo devuelto.</summary>
/// <param name="Cantidad">En la unidad en que se lleva el stock del artículo.</param>
public sealed record LoteDevuelto(string Codigo, decimal Cantidad);

/// <summary>La línea del albarán con la que se recibió.</summary>
/// <param name="Referencia">El número que le dio el proveedor a ese albarán.</param>
public sealed record OrigenDeDevolucion(Guid AlbaranId, Guid LineaAlbaranId, string Numero, DateOnly Fecha, string? Referencia);

/// <summary>Una línea de una devolución a proveedor tal como ha de quedar.</summary>
/// <param name="Linea">Cantidad y precio, en la unidad en que se compró.</param>
/// <param name="Origen">Null = mercancía de la que no hay albarán.</param>
public sealed record DatosLineaDevolucion(DatosLineaCompra Linea, OrigenDeDevolucion? Origen = null)
{
    public IReadOnlyList<LoteDevuelto> Lotes { get; init; } = [];

    /// <summary>Se recibió sin precio y el proveedor aún no lo ha dicho.</summary>
    public bool SinValorar { get; init; }

    /// <summary>Si no es la de la devolución entera.</summary>
    public CausaDevolucionCompra? Causa { get; init; }
}

/// <summary>Lo que cambia en una línea de una devolución cuando cambia el albarán con el que se recibió.</summary>
/// <param name="Descontada">Lo que el proveedor ya no facturará.</param>
public sealed record LineaDevueltaAlDia(Guid LineaId, decimal Descontada, DatosLineaCompra Precio, bool SinValorar);

/// <summary>Una línea de una devolución a proveedor.</summary>
public sealed class LineaDevolucionCompra : LineaDeCompra
{
    private LineaDevolucionCompra()
    {
    }

    internal LineaDevolucionCompra(int orden, DatosLineaDevolucion datos)
        : base(orden, datos.Linea)
    {
        (AlbaranId, LineaAlbaranId, AlbaranNumero, AlbaranFecha, AlbaranReferencia) =
            (datos.Origen?.AlbaranId, datos.Origen?.LineaAlbaranId, datos.Origen?.Numero, datos.Origen?.Fecha, datos.Origen?.Referencia);
        (Lotes, SinValorar, Causa) = ([.. datos.Lotes], datos.SinValorar, datos.Causa);
    }

    /// <summary>El albarán con el que se recibió, y cuál de sus líneas. Null si no hay albarán.</summary>
    public Guid? AlbaranId { get; private set; }

    public Guid? LineaAlbaranId { get; private set; }

    public string? AlbaranNumero { get; private set; }

    public DateOnly? AlbaranFecha { get; private set; }

    /// <summary>El número de ese albarán según el proveedor.</summary>
    public string? AlbaranReferencia { get; private set; }

    /// <summary>Con qué lotes o números de serie sale. Vacío si no va por lote.</summary>
    public IReadOnlyList<LoteDevuelto> Lotes { get; private set; } = [];

    /// <summary>Aún no se sabe el precio.</summary>
    public bool SinValorar { get; private set; }

    /// <summary>Por qué se devuelve esto, si no es por lo mismo que lo demás.</summary>
    public CausaDevolucionCompra? Causa { get; private set; }

    /// <summary>De lo devuelto, lo que el proveedor no había facturado: no hace falta que lo abone.</summary>
    public decimal CantidadDescontada { get; private set; }

    /// <summary>Lo que ya ha abonado.</summary>
    public decimal CantidadAbonada { get; private set; }

    /// <summary>Lo que ya ha sustituido por otra mercancía.</summary>
    public decimal CantidadRepuesta { get; private set; }

    /// <summary>Lo que el proveedor tiene pendiente de abonar o de reponer, una vez que ha salido.</summary>
    public decimal PorCompensar => Math.Max(0m, Cantidad - CantidadDescontada - CantidadAbonada - CantidadRepuesta);

    /// <summary>Lo que vale sin IVA, en la moneda de la devolución.</summary>
    public decimal Importe => ImporteDe(Cantidad);

    internal void PonerAlDia(LineaDevueltaAlDia d)
    {
        Cambiar(Orden, d.Precio with { Cantidad = Cantidad });
        SinValorar = d.SinValorar;
        CantidadDescontada = Math.Clamp(Medida(d.Descontada), 0m, Cantidad - CantidadAbonada - CantidadRepuesta);
    }

    internal void Abonar(decimal cantidad) => CantidadAbonada = Medida(CantidadAbonada + cantidad);

    internal void Reponer(decimal cantidad) => CantidadRepuesta = Medida(CantidadRepuesta + cantidad);
}

/// <summary>Lo que una factura rectificativa del proveedor abona de una línea de la devolución.</summary>
public sealed class AbonoDevolucionCompra
{
    private AbonoDevolucionCompra() => FacturaNumero = null!;

    internal AbonoDevolucionCompra(Guid facturaId, string facturaNumero, Guid? lineaFacturaId, Guid lineaId, decimal cantidad) =>
        (Id, FacturaId, FacturaNumero, LineaFacturaId, LineaId, Cantidad) = (Guid.NewGuid(), facturaId, facturaNumero, lineaFacturaId, lineaId, cantidad);

    public Guid Id { get; private set; }

    public Guid FacturaId { get; private set; }

    public string FacturaNumero { get; private set; }

    /// <summary>La línea de la rectificativa que la abona. Null si se vinculó después de registrarla.</summary>
    public Guid? LineaFacturaId { get; private set; }

    public Guid LineaId { get; private set; }

    public decimal Cantidad { get; private set; }
}

/// <summary>Lo que un albarán posterior repone de una línea de la devolución.</summary>
public sealed class ReposicionDevolucionCompra
{
    private ReposicionDevolucionCompra() => AlbaranNumero = null!;

    internal ReposicionDevolucionCompra(Guid albaranId, string albaranNumero, Guid lineaId, decimal cantidad) =>
        (Id, AlbaranId, AlbaranNumero, LineaId, Cantidad) = (Guid.NewGuid(), albaranId, albaranNumero, lineaId, cantidad);

    public Guid Id { get; private set; }

    public Guid AlbaranId { get; private set; }

    public string AlbaranNumero { get; private set; }

    public Guid LineaId { get; private set; }

    public decimal Cantidad { get; private set; }
}

/// <summary>Los datos de gestión y de transporte de una devolución a proveedor.</summary>
/// <param name="Autorizacion">El número con el que el proveedor la autoriza (RMA).</param>
public sealed record CabeceraDevolucionCompra(CausaDevolucionCompra Causa, string? Explicacion, string? Autorizacion, string? Referencia, Guid? AlmacenId, string? AlmacenNombre, Guid? TransportistaId, string? TransportistaNombre,
    PortesCompra Portes, string? Matricula, int? Bultos, decimal? PesoKg, string? Observaciones, string? NotasInternas);

/// <summary>
/// Lo que se devuelve a un proveedor de lo que se recibió con uno o varios albaranes. Al salir del almacén, lo que el proveedor no había facturado se descuenta de lo que queda por
/// facturar; lo demás lo abona con una factura rectificativa o, si se le pide, lo repone con otra mercancía.
/// </summary>
public sealed class DevolucionCompra : RaizAgregadoEmpresa<Guid>
{
    public const string SeriePorDefecto = "DP";
    public const int LongitudMaximaTexto = 120;
    public const int LongitudMaximaReferencia = 60;
    public const int LongitudMaximaExplicacion = 500;
    public const int LongitudMaximaObservaciones = 1000;

    private readonly List<LineaDevolucionCompra> _lineas = [];
    private readonly List<AbonoDevolucionCompra> _abonos = [];
    private readonly List<ReposicionDevolucionCompra> _reposiciones = [];

    private DevolucionCompra(Guid id)
        : base(id, Guid.Empty)
    {
        ProveedorTexto = null!;
        Serie = null!;
    }

    private DevolucionCompra(Guid empresaId, ProveedorDelAlbaran proveedor, DateOnly fecha, string serie, int numero, MonedaDocumento moneda, DateTimeOffset ahora)
        : base(Guid.NewGuid(), empresaId)
    {
        (ProveedorId, ProveedorTexto, ProveedorNif, ProveedorDomicilio) = (proveedor.Id, proveedor.Nombre!.Trim(), proveedor.Nif, proveedor.Domicilio);
        (Fecha, Ejercicio, Serie, Numero) = (fecha, fecha.Year, serie.Trim().ToUpperInvariant(), numero);
        (Divisa, Cambio) = (moneda.Divisa, moneda.Tasa);
        CreadoEn = ahora;
    }

    public Guid? ProveedorId { get; private set; }

    public string ProveedorTexto { get; private set; }

    public string? ProveedorNif { get; private set; }

    public string? ProveedorDomicilio { get; private set; }

    public string Serie { get; private set; }

    /// <summary>El año de su fecha: la numeración empieza de nuevo cada año.</summary>
    public int Ejercicio { get; private set; }

    public int Numero { get; private set; }

    public string NumeroCompleto => PedidoCompra.NumeroDe(Serie, Ejercicio, Numero);

    public DateOnly Fecha { get; private set; }

    public DateTimeOffset CreadoEn { get; private set; }

    public EstadoDevolucionCompra Estado { get; private set; } = EstadoDevolucionCompra.Preparada;

    public CompensacionDevolucion Compensacion { get; private set; } = CompensacionDevolucion.Abono;

    /// <summary>El día que salió la mercancía. Null si sigue en el almacén.</summary>
    public DateOnly? FechaSalida { get; private set; }

    /// <summary>La moneda de sus importes, y los euros que vale una unidad.</summary>
    public string Divisa { get; private set; } = DivisasConocidas.Euro;

    public decimal Cambio { get; private set; } = 1m;

    public MonedaDocumento Moneda => new(Divisa, Cambio);

    public CausaDevolucionCompra Causa { get; private set; } = CausaDevolucionCompra.Defectuosa;

    /// <summary>Qué ha pasado, si hace falta decir más que la causa.</summary>
    public string? Explicacion { get; private set; }

    /// <summary>El número con el que el proveedor la autoriza (RMA).</summary>
    public string? Autorizacion { get; private set; }

    /// <summary>Otro número con el que la identifica el proveedor, como el de su parte de recogida.</summary>
    public string? Referencia { get; private set; }

    /// <summary>El almacén del que sale. Null = cada línea, de aquel en el que entró.</summary>
    public Guid? AlmacenId { get; private set; }

    public string? AlmacenNombre { get; private set; }

    public Guid? TransportistaId { get; private set; }

    public string? TransportistaNombre { get; private set; }

    /// <summary>Quién paga el transporte de vuelta. Informativa.</summary>
    public PortesCompra Portes { get; private set; }

    public string? Matricula { get; private set; }

    public int? Bultos { get; private set; }

    public decimal? PesoKg { get; private set; }

    /// <summary>Se imprimen en el documento.</summary>
    public string? Observaciones { get; private set; }

    /// <summary>Notas que no se imprimen.</summary>
    public string? NotasInternas { get; private set; }

    /// <summary>Por qué se anuló o por qué se cerró sin compensación.</summary>
    public string? MotivoCierre { get; private set; }

    public DateTimeOffset? CerradaEn { get; private set; }

    public IReadOnlyList<LineaDevolucionCompra> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    public IReadOnlyList<AbonoDevolucionCompra> Abonos => _abonos;

    public IReadOnlyList<ReposicionDevolucionCompra> Reposiciones => _reposiciones;

    /// <summary>Los albaranes con los que se recibió, en el orden de sus líneas.</summary>
    public IReadOnlyList<Guid> AlbaranIds => Lineas.Select(l => l.AlbaranId).OfType<Guid>().Distinct().ToList();

    /// <summary>Lo que vale lo devuelto, sin IVA y en su moneda.</summary>
    public decimal Total => Redondeo.Dos(_lineas.Sum(l => l.Importe));

    /// <summary>Lo que vale lo que el proveedor tiene pendiente de abonar o de reponer, sin IVA y en su moneda.</summary>
    public decimal PorCompensar => Pendiente ? Redondeo.Dos(_lineas.Sum(l => l.ImporteDe(l.PorCompensar))) : 0m;

    /// <summary>El proveedor aún tiene que abonar o reponer algo.</summary>
    public bool Pendiente => Estado is EstadoDevolucionCompra.PorAbonar or EstadoDevolucionCompra.PorReponer;

    /// <summary>Ha salido del almacén, y cuenta en sus albaranes.</summary>
    public bool HaSalido => Estado is not (EstadoDevolucionCompra.Preparada or EstadoDevolucionCompra.Anulada);

    /// <summary>De una línea, lo que el proveedor no debe facturar: lo que ha salido y no se repone.</summary>
    public decimal NoSeFactura(LineaDevolucionCompra linea)
    {
        ArgumentNullException.ThrowIfNull(linea);
        return HaSalido && Compensacion == CompensacionDevolucion.Abono ? linea.Cantidad - linea.CantidadRepuesta : 0m;
    }

    public static Resultado<DevolucionCompra> Crear(Guid empresaId, ProveedorDelAlbaran proveedor, DateOnly fecha, string? serie, int numero, MonedaDocumento moneda, CompensacionDevolucion compensacion,
        IReadOnlyList<DatosLineaDevolucion> lineas, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(proveedor);
        ArgumentNullException.ThrowIfNull(moneda);
        ArgumentNullException.ThrowIfNull(reloj);
        if (string.IsNullOrWhiteSpace(proveedor.Nombre))
        {
            return Resultado.Fallo<DevolucionCompra>(Error.Validacion("devolucion_compra.proveedor_vacio", "El proveedor es obligatorio."));
        }

        if (!Enum.IsDefined(compensacion))
        {
            return Resultado.Fallo<DevolucionCompra>(Error.Validacion("devolucion_compra.compensacion", "Indica si el proveedor abona o repone la mercancía."));
        }

        var devolucion = new DevolucionCompra(empresaId, proveedor, fecha, string.IsNullOrWhiteSpace(serie) ? SeriePorDefecto : serie, numero, moneda, reloj.AhoraUtc) { Compensacion = compensacion };
        return devolucion.CambiarLineas(lineas) is { EsFallo: true } no ? Resultado.Fallo<DevolucionCompra>(no.Error) : Resultado.Ok(devolucion);
    }

    /// <summary>Pone estas líneas en lugar de las que tenía. Solo mientras la mercancía sigue en el almacén.</summary>
    public Resultado CambiarLineas(IReadOnlyList<DatosLineaDevolucion> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (SinSalir("para modificar sus líneas, anúlala y crea otra") is { } yaSalio)
        {
            return Resultado.Fallo(yaSalio);
        }

        if ((lineas.Count == 0 ? Error.Validacion("devolucion_compra.sin_lineas", "Indica las líneas que se devuelven.") : lineas.Select(NoVale).FirstOrDefault(e => e is not null)) is { } noVale)
        {
            return Resultado.Fallo(noVale);
        }

        _lineas.Clear();
        _lineas.AddRange(lineas.Select((l, i) => new LineaDevolucionCompra(i + 1, l)));
        return Resultado.Ok();
    }

    private static Error? NoVale(DatosLineaDevolucion l) =>
        l.Linea.NoValida("devolucion_compra")
        ?? (l.Causa is { } causa && !Enum.IsDefined(causa) ? CausaNoValida() : null)
        ?? (l.Lotes.Any(x => string.IsNullOrWhiteSpace(x.Codigo) || x.Cantidad <= 0m) || l.Lotes.Select(x => x.Codigo).Distinct(StringComparer.Ordinal).Count() != l.Lotes.Count
            ? Error.Validacion("devolucion_compra.lotes", $"Los lotes de «{l.Linea.Descripcion}» no son válidos: cada uno va una sola vez, con su código y su cantidad.") : null);

    /// <summary>Cambia el día del documento. Su número es de un año: no puede pasar a otro.</summary>
    public Resultado CambiarFecha(DateOnly fecha)
    {
        if (fecha == Fecha)
        {
            return Resultado.Ok();
        }

        if (SinSalir("su fecha no se puede modificar") is { } yaSalio)
        {
            return Resultado.Fallo(yaSalio);
        }

        if (fecha.Year != Ejercicio)
        {
            return Resultado.Fallo(Error.Validacion("devolucion_compra.otro_anio", $"El número {NumeroCompleto} es de {Ejercicio}: para otro año, anúlala y crea una nueva."));
        }

        Fecha = fecha;
        return Resultado.Ok();
    }

    /// <summary>Los datos de gestión y de transporte. El almacén solo cambia mientras la mercancía sigue en él.</summary>
    public Resultado EstablecerCabecera(CabeceraDevolucionCompra c)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (Estado is EstadoDevolucionCompra.Anulada)
        {
            return Resultado.Fallo(EstaAnulada());
        }

        var noVale = (!Enum.IsDefined(c.Causa) ? CausaNoValida() : null)
            ?? (c.Causa == CausaDevolucionCompra.Otra && string.IsNullOrWhiteSpace(c.Explicacion) ? Error.Validacion("devolucion_compra.sin_explicacion", "La causa «Otra» requiere una explicación.") : null)
            ?? NoCabe(c.Explicacion, LongitudMaximaExplicacion, "La explicación no puede") ?? NoCabe(c.Autorizacion, LongitudMaximaReferencia, "El número de autorización no puede")
            ?? NoCabe(c.Referencia, LongitudMaximaReferencia, "La referencia del proveedor no puede") ?? NoCabe(c.Matricula, LongitudMaximaTexto, "La matrícula no puede")
            ?? NoCabe(c.Observaciones, LongitudMaximaObservaciones, "Las observaciones no pueden") ?? NoCabe(c.NotasInternas, LongitudMaximaObservaciones, "Las notas internas no pueden")
            ?? (c.Bultos < 0 || c.PesoKg < 0m ? Error.Validacion("devolucion_compra.bultos", "Los bultos y el peso no pueden ser negativos.") : null);
        if (noVale is not null)
        {
            return Resultado.Fallo(noVale);
        }

        var almacen = DeMaestro(c.AlmacenId, c.AlmacenNombre);
        if (almacen.Id != AlmacenId && SinSalir("su almacén no se puede modificar") is { } yaSalio)
        {
            return Resultado.Fallo(yaSalio);
        }

        (AlmacenId, AlmacenNombre) = almacen;
        (Causa, Explicacion, Autorizacion, Referencia) = (c.Causa, Limpio(c.Explicacion), Limpio(c.Autorizacion), Limpio(c.Referencia));
        (TransportistaId, TransportistaNombre) = DeMaestro(c.TransportistaId, c.TransportistaNombre);
        (Portes, Matricula) = (c.Portes, Limpio(c.Matricula));
        (Bultos, PesoKg) = (c.Bultos is > 0 ? c.Bultos : null, c.PesoKg is > 0m ? Math.Round(c.PesoKg.Value, 3, MidpointRounding.AwayFromZero) : null);
        (Observaciones, NotasInternas) = (Limpio(c.Observaciones), Limpio(c.NotasInternas));
        return Resultado.Ok();
    }

    /// <summary>La mercancía sale del almacén.</summary>
    public Resultado Enviar(DateOnly fecha)
    {
        if (SinSalir(null) is { } yaSalio)
        {
            return Resultado.Fallo(yaSalio);
        }

        if (fecha < Fecha)
        {
            return Resultado.Fallo(Error.Validacion("devolucion_compra.fecha_salida", "La salida no puede ser anterior a la fecha de la devolución."));
        }

        (FechaSalida, Estado) = (fecha, EstadoDevolucionCompra.PorAbonar);
        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>
    /// Cambia lo que se le pide al proveedor: que abone lo que aún no ha repuesto, o que reponga lo que no ha abonado.
    /// </summary>
    public Resultado CambiarCompensacion(CompensacionDevolucion compensacion)
    {
        if (!Enum.IsDefined(compensacion))
        {
            return Resultado.Fallo(Error.Validacion("devolucion_compra.compensacion", "Indica si el proveedor abona o repone la mercancía."));
        }

        if (compensacion == Compensacion)
        {
            return Resultado.Ok();
        }

        if (Estado is EstadoDevolucionCompra.Anulada or EstadoDevolucionCompra.Cerrada or EstadoDevolucionCompra.Abonada or EstadoDevolucionCompra.Repuesta)
        {
            return PuedeCompensarse(Compensacion);
        }

        if (_abonos.Count > 0)
        {
            return Resultado.Fallo(Error.Conflicto("devolucion_compra.con_abono", $"La devolución {NumeroCompleto} ya tiene una parte abonada con {_abonos[0].FacturaNumero}: el resto también se abona."));
        }

        Compensacion = compensacion;
        foreach (var linea in _lineas)
        {
            linea.PonerAlDia(new LineaDevueltaAlDia(linea.Id, 0m, DatosDe(linea), linea.SinValorar));
        }

        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>Pone al día lo que el proveedor ya no facturará y los precios de lo que se recibió sin ellos. Cambia cuando cambian sus albaranes.</summary>
    public void PonerAlDia(IReadOnlyCollection<LineaDevueltaAlDia> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        foreach (var suya in lineas)
        {
            _lineas.Find(l => l.Id == suya.LineaId)?.PonerAlDia(suya);
        }

        RecalcularEstado();
    }

    /// <summary>Anota lo que abona una factura rectificativa del proveedor.</summary>
    public Resultado Abonar(Guid facturaId, string facturaNumero, IReadOnlyList<(Guid LineaId, decimal Cantidad, Guid? LineaFacturaId)> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (PuedeAbonarse(lineas.Select(l => (l.LineaId, l.Cantidad)).ToList()) is { EsFallo: true } no)
        {
            return no;
        }

        foreach (var (lineaId, cantidad, lineaFacturaId) in lineas)
        {
            _lineas.Find(l => l.Id == lineaId)!.Abonar(cantidad);
            _abonos.Add(new AbonoDevolucionCompra(facturaId, facturaNumero, lineaFacturaId, lineaId, cantidad));
        }

        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>Deshace lo que abonó una rectificativa que se anula, se rechaza o se corrige.</summary>
    /// <returns>Lo que se ha deshecho. Vacío = no la abonaba.</returns>
    public IReadOnlyList<AbonoDevolucionCompra> DeshacerAbono(Guid facturaId)
    {
        var suyos = _abonos.Where(a => a.FacturaId == facturaId).ToList();
        foreach (var abono in suyos)
        {
            _lineas.Find(l => l.Id == abono.LineaId)?.Abonar(-abono.Cantidad);
            _abonos.Remove(abono);
        }

        VolverAAbrir(suyos.Count);
        return suyos;
    }

    /// <summary>Anota lo que repone un albarán.</summary>
    public Resultado Reponer(Guid albaranId, string albaranNumero, IReadOnlyList<(Guid LineaId, decimal Cantidad)> lineas)
    {
        if (PuedeReponerse(lineas) is { EsFallo: true } no)
        {
            return no;
        }

        foreach (var (lineaId, cantidad) in lineas)
        {
            _lineas.Find(l => l.Id == lineaId)!.Reponer(cantidad);
            _reposiciones.Add(new ReposicionDevolucionCompra(albaranId, albaranNumero, lineaId, cantidad));
        }

        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>Deshace lo que repuso un albarán que se anula.</summary>
    public void DeshacerReposicion(Guid albaranId)
    {
        var suyas = _reposiciones.Where(r => r.AlbaranId == albaranId).ToList();
        foreach (var reposicion in suyas)
        {
            _lineas.Find(l => l.Id == reposicion.LineaId)?.Reponer(-reposicion.Cantidad);
            _reposiciones.Remove(reposicion);
        }

        VolverAAbrir(suyas.Count);
    }

    /// <summary>¿Puede abonar el proveedor esas cantidades?</summary>
    public Resultado PuedeAbonarse(IReadOnlyList<(Guid LineaId, decimal Cantidad)> lineas) => PuedeCompensarse(CompensacionDevolucion.Abono, lineas, "abonar");

    /// <summary>¿Puede reponer el proveedor esas cantidades?</summary>
    public Resultado PuedeReponerse(IReadOnlyList<(Guid LineaId, decimal Cantidad)> lineas) => PuedeCompensarse(CompensacionDevolucion.Reposicion, lineas, "reponer");

    private Resultado PuedeCompensarse(CompensacionDevolucion como, IReadOnlyList<(Guid LineaId, decimal Cantidad)> lineas, string que)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        return PuedeCompensarse(como) is { EsFallo: true } no ? no
            : lineas.Count == 0 || lineas.Any(l => l.Cantidad <= 0m) || lineas.GroupBy(l => l.LineaId).Any(g => !_lineas.Exists(l => l.Id == g.Key && g.Sum(x => x.Cantidad) <= l.PorCompensar)) ? Resultado.Fallo(DeMas(que))
            : Resultado.Ok();
    }

    /// <summary>¿Tiene algo pendiente de compensar de esa manera?</summary>
    public Resultado PuedeCompensarse(CompensacionDevolucion como) => Estado switch
    {
        EstadoDevolucionCompra.PorAbonar or EstadoDevolucionCompra.PorReponer when Compensacion == como => Resultado.Ok(),
        EstadoDevolucionCompra.PorAbonar => Resultado.Fallo(Error.Conflicto("devolucion_compra.se_abona", $"La devolución {NumeroCompleto} está pendiente de abono: para recibir mercancía en su lugar, cambia su compensación.")),
        EstadoDevolucionCompra.PorReponer => Resultado.Fallo(Error.Conflicto("devolucion_compra.se_repone", $"La devolución {NumeroCompleto} está pendiente de reposición: para registrar un abono, cambia su compensación.")),
        EstadoDevolucionCompra.Preparada => Resultado.Fallo(Error.Conflicto("devolucion_compra.sin_salir", $"La mercancía de la devolución {NumeroCompleto} aún no ha salido del almacén.")),
        EstadoDevolucionCompra.Abonada => Resultado.Fallo(Error.Conflicto("devolucion_compra.abonada", $"La devolución {NumeroCompleto} ya está abonada.")),
        EstadoDevolucionCompra.Repuesta => Resultado.Fallo(Error.Conflicto("devolucion_compra.repuesta", $"La mercancía de la devolución {NumeroCompleto} ya está repuesta.")),
        EstadoDevolucionCompra.Descontada => Resultado.Fallo(Error.Conflicto("devolucion_compra.nada_que_abonar", $"La devolución {NumeroCompleto} corresponde a mercancía sin facturar: no procede abono.")),
        EstadoDevolucionCompra.Cerrada => Resultado.Fallo(Error.Conflicto("devolucion_compra.cerrada", $"La devolución {NumeroCompleto} está cerrada sin compensación: reábrela antes.")),
        _ => Resultado.Fallo(EstaAnulada()),
    };

    /// <summary>Da por perdido lo que falta: el proveedor no lo va a compensar.</summary>
    public Resultado Cerrar(string? motivo, DateTimeOffset ahora)
    {
        if (!Pendiente)
        {
            return PuedeCompensarse(Compensacion);
        }

        if ((SinMotivo(motivo, "Indica el motivo del cierre sin compensación.") ?? NoCabe(motivo, LongitudMaximaExplicacion, "El motivo no puede")) is { } noVale)
        {
            return Resultado.Fallo(noVale);
        }

        (Estado, MotivoCierre, CerradaEn) = (EstadoDevolucionCompra.Cerrada, Limpio(motivo), ahora);
        return Resultado.Ok();
    }

    /// <summary>Vuelve a dejar pendiente lo que se había dado por cerrado.</summary>
    public Resultado Reabrir()
    {
        if (Estado is not EstadoDevolucionCompra.Cerrada)
        {
            return Resultado.Fallo(Error.Conflicto("devolucion_compra.no_cerrada", $"La devolución {NumeroCompleto} no está cerrada."));
        }

        (Estado, MotivoCierre, CerradaEn) = (EstadoDevolucionCompra.PorAbonar, null, null);
        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>Al final no se devuelve: lo que hubiera salido vuelve al almacén. Si el proveedor ya ha compensado algo, no se puede.</summary>
    public Resultado Anular(string? motivo, DateTimeOffset ahora)
    {
        if ((Estado is EstadoDevolucionCompra.Anulada ? EstaAnulada()
            : _abonos.Count > 0 ? Error.Conflicto("devolucion_compra.con_abono", $"La devolución {NumeroCompleto} está abonada con {_abonos[0].FacturaNumero}: anula antes ese abono.")
            : _reposiciones.Count > 0 ? Error.Conflicto("devolucion_compra.con_reposicion", $"La mercancía de la devolución {NumeroCompleto} se ha repuesto con el albarán {_reposiciones[0].AlbaranNumero}: anúlalo antes.")
            : SinMotivo(motivo, "Indica el motivo de la anulación.") ?? NoCabe(motivo, LongitudMaximaExplicacion, "El motivo no puede")) is { } noVale)
        {
            return Resultado.Fallo(noVale);
        }

        (Estado, MotivoCierre, CerradaEn) = (EstadoDevolucionCompra.Anulada, Limpio(motivo), ahora);
        foreach (var linea in _lineas)
        {
            linea.PonerAlDia(new LineaDevueltaAlDia(linea.Id, 0m, DatosDe(linea), linea.SinValorar));
        }

        return Resultado.Ok();
    }

    /// <summary>Lo que ya tiene una línea, para volver a ponérselo.</summary>
    internal static DatosLineaCompra DatosDe(LineaDeCompra l) => new(l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.Unidad, l.FactorUnidad, l.Descuento, l.Descuento2, l.ReferenciaProveedor)
    {
        LineaId = l.Id, Medidas = l.Medidas, CodigoIva = l.CodigoIva, AlmacenId = l.AlmacenId, AlmacenNombre = l.AlmacenNombre,
    };

    // Una cerrada a la que se le quita lo que la compensaba vuelve a estar pendiente: el cierre era solo de lo que faltaba entonces.
    private void VolverAAbrir(int deshechos)
    {
        if (deshechos > 0 && Reabrir().EsFallo)
        {
            RecalcularEstado();
        }
    }

    private void RecalcularEstado()
    {
        if (Estado is EstadoDevolucionCompra.Preparada or EstadoDevolucionCompra.Cerrada or EstadoDevolucionCompra.Anulada)
        {
            return;
        }

        Estado = _lineas.Exists(l => l.PorCompensar > 0m) ? (Compensacion == CompensacionDevolucion.Abono ? EstadoDevolucionCompra.PorAbonar : EstadoDevolucionCompra.PorReponer)
            : _abonos.Count > 0 ? EstadoDevolucionCompra.Abonada
            : _reposiciones.Count > 0 ? EstadoDevolucionCompra.Repuesta
            : EstadoDevolucionCompra.Descontada;
    }

    /// <param name="queHacer">Lo que se le dice a quien quiere cambiarla. Null = que ya salió.</param>
    private Error? SinSalir(string? queHacer) => Estado switch
    {
        EstadoDevolucionCompra.Preparada => null,
        EstadoDevolucionCompra.Anulada => EstaAnulada(),
        _ => Error.Conflicto("devolucion_compra.ya_salio", $"La mercancía de la devolución {NumeroCompleto} ya ha salido del almacén{(queHacer is null ? string.Empty : ": " + queHacer)}."),
    };

    private Error DeMas(string que) => Error.Validacion("devolucion_compra.de_mas", $"La cantidad a {que} no corresponde a la pendiente de la devolución {NumeroCompleto}.");

    private Error EstaAnulada() => Error.Conflicto("devolucion_compra.anulada", $"La devolución {NumeroCompleto} está anulada.");

    private static Error CausaNoValida() => Error.Validacion("devolucion_compra.causa", "Indica la causa de la devolución.");

    private static Error? SinMotivo(string? motivo, string mensaje) => string.IsNullOrWhiteSpace(motivo) ? Error.Validacion("devolucion_compra.sin_motivo", mensaje) : null;

    private static Error? NoCabe(string? texto, int maximo, string que) =>
        texto?.Trim().Length > maximo ? Error.Validacion("devolucion_compra.texto_largo", $"{que} pasar de {maximo} caracteres.") : null;

    private static (Guid? Id, string? Nombre) DeMaestro(Guid? id, string? nombre) =>
        id is { } suyo && suyo != Guid.Empty ? (suyo, Limpio(nombre) is { } n ? n[..Math.Min(LongitudMaximaTexto, n.Length)] : null) : (null, null);

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
}
