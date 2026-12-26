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

/// <summary>En qué está un albarán de compra.</summary>
public enum EstadoAlbaranCompra
{
    /// <summary>Tiene líneas sin precio.</summary>
    PendienteValorar = 1,

    PendienteFacturar = 2,

    FacturadoParcial = 3,

    Facturado = 4,

    /// <summary>Cerrado: el proveedor no lo va a facturar.</summary>
    SinFactura = 5,

    Anulado = 6,

    /// <summary>Se ha devuelto todo al proveedor antes de que lo facturara.</summary>
    Devuelto = 7,
}

/// <summary>El proveedor de un albarán, como era ese día.</summary>
/// <param name="Id">Null = sin ficha.</param>
public sealed record ProveedorDelAlbaran(Guid? Id, string? Nombre, string? Nif = null, string? Domicilio = null);

/// <summary>Los datos de gestión y de transporte de un albarán de compra, ya comprobados.</summary>
/// <param name="Referencia">El número del albarán del proveedor.</param>
public sealed record CabeceraAlbaranCompra(string? Referencia = null, Guid? AlmacenId = null, string? AlmacenNombre = null, string? Incoterm = null, Guid? TransportistaId = null, string? TransportistaNombre = null,
    PortesCompra Portes = PortesCompra.NoAplica, string? Matricula = null, string? Conductor = null, DateOnly? FechaSalida = null, DateOnly? FechaLlegada = null, Guid? CentroCosteId = null,
    string? Observaciones = null)
{
    /// <summary>Cómo se paga. Null = como diga la ficha del proveedor.</summary>
    public Guid? FormaPagoId { get; init; }

    public string? FormaPagoNombre { get; init; }

    public int? Bultos { get; init; }

    /// <summary>Lo que pesa todo, en kilos, según el transporte.</summary>
    public decimal? PesoKg { get; init; }

    public string? NotasInternas { get; init; }

    /// <summary>Si viene de otro país. Null = no se indica.</summary>
    public TransporteInternacional? Internacional { get; init; }
}

/// <summary>
/// Albarán de compra: lo que ha entrado de un proveedor, de uno o de varios pedidos o sin pedido, con el precio al que se compra. Al crearse actualiza las
/// cantidades recibidas de sus pedidos y entra en el almacén; después se factura. Tercer eslabón de la cadena. Sus importes van en su moneda.
/// </summary>
public sealed class AlbaranCompra : RaizAgregadoEmpresa<Guid>, IDocumentoConMoneda
{
    public const int LongitudMaximaTexto = 120;
    public const int LongitudMaximaObservaciones = 1000;
    public const int LongitudMaximaMotivo = 300;

    /// <summary>Incoterms 2020 admitidos como condición de entrega.</summary>
    public static readonly IReadOnlySet<string> IncotermsValidos = AlxorCore.Nucleo.Comun.Incoterms.Codigos;

    private readonly List<LineaAlbaran> _lineas = [];
    private readonly List<ConceptoDeCompra> _conceptos = [];
    private readonly List<FacturacionAlbaranCompra> _facturaciones = [];

    private AlbaranCompra(Guid id) : base(id, Guid.Empty) => ProveedorTexto = null!;

    private AlbaranCompra(Guid id, Guid empresaId, ProveedorDelAlbaran proveedor, int numero, DateOnly fecha, string? serie, MonedaDocumento moneda, DateTimeOffset ahora)
        : base(id, empresaId)
    {
        ProveedorId = proveedor.Id;
        ProveedorTexto = Recortar(proveedor.Nombre, PedidoCompra.LongitudMaximaTexto)!;
        (ProveedorNif, ProveedorDomicilio) = (Recortar(proveedor.Nif, 20), Recortar(proveedor.Domicilio, PedidoCompra.LongitudMaximaDomicilio));
        Numero = numero;
        Fecha = fecha;
        Ejercicio = fecha.Year;
        Serie = string.IsNullOrWhiteSpace(serie) ? null : serie.Trim().ToUpperInvariant();
        (Divisa, Cambio, CambioPactado) = moneda;
        ContableId = id;
        CreadoEn = ahora;
    }

    /// <summary>Null = sin ficha.</summary>
    public Guid? ProveedorId { get; private set; }

    public string ProveedorTexto { get; private set; }

    /// <summary>NIF del proveedor al recibir la mercancía.</summary>
    public string? ProveedorNif { get; private set; }

    /// <summary>Domicilio del proveedor al recibir la mercancía, en líneas.</summary>
    public string? ProveedorDomicilio { get; private set; }

    /// <summary>El que le tocó en su serie ese año.</summary>
    public int Numero { get; private set; }

    /// <summary>El año de su número.</summary>
    public int Ejercicio { get; private set; }

    /// <summary>Cuándo se recibe.</summary>
    public DateOnly Fecha { get; private set; }

    /// <summary>Prefijo de serie asignado (opcional); si es nulo, el número se muestra sin prefijo.</summary>
    public string? Serie { get; private set; }

    /// <summary>Número mostrable: con prefijo de serie si lo hay, o el número correlativo a secas.</summary>
    public string NumeroCompleto => PedidoCompra.NumeroDe(Serie, Ejercicio, Numero);

    public DateTimeOffset CreadoEn { get; private set; }

    public EstadoAlbaranCompra Estado { get; private set; }

    /// <summary>Por qué se anuló o se cerró sin factura.</summary>
    public string? MotivoCierre { get; private set; }

    public DateTimeOffset? CerradoEn { get; private set; }

    /// <summary>La devolución al proveedor cuya mercancía repone, y su número. Null si no es una reposición.</summary>
    public Guid? DevolucionId { get; private set; }

    public string? DevolucionNumero { get; private set; }

    /// <summary>Con qué identificador está contabilizado: cambia cada vez que hay que volver a contabilizarlo.</summary>
    public Guid ContableId { get; private set; }

    public string Divisa { get; private set; } = DivisasConocidas.Euro;

    /// <summary>Euros que vale una unidad de la divisa.</summary>
    public decimal Cambio { get; private set; } = 1m;

    /// <summary>El cambio se ha acordado con el proveedor: es también el de su factura.</summary>
    public bool CambioPactado { get; private set; }

    public MonedaDocumento Moneda => new(Divisa, Cambio, CambioPactado);

    /// <summary>El número del albarán del proveedor.</summary>
    public string? Referencia { get; private set; }

    /// <summary>Almacén en el que entra. Null = sin indicar.</summary>
    public Guid? AlmacenId { get; private set; }

    public string? AlmacenNombre { get; private set; }

    /// <summary>Condición de entrega (Incoterms 2020, p. ej. «EXW», «CIF»). Null = sin indicar.</summary>
    public string? Incoterm { get; private set; }

    /// <summary>Quién lo trajo. Null = sin transportista.</summary>
    public Guid? TransportistaId { get; private set; }

    public string? TransportistaNombre { get; private set; }

    /// <summary>Condición de portes (quién paga el transporte). Informativa.</summary>
    public PortesCompra Portes { get; private set; }

    public string? Matricula { get; private set; }

    public string? Conductor { get; private set; }

    /// <summary>Cuándo salió la mercancía del origen.</summary>
    public DateOnly? FechaSalida { get; private set; }

    /// <summary>Cuándo llegó la mercancía al almacén.</summary>
    public DateOnly? FechaLlegada { get; private set; }

    public int? Bultos { get; private set; }

    /// <summary>Lo que pesa todo, en kilos, según el transporte.</summary>
    public decimal? PesoKg { get; private set; }

    /// <summary>Cómo viaja, si viene de otro país. Null = no se indica.</summary>
    public TransporteInternacional? Internacional { get; private set; }

    /// <summary>Centro de coste al que se imputa la recepción (dimensión analítica). Null = sin centro.</summary>
    public Guid? CentroCosteId { get; private set; }

    /// <summary>Cómo se paga. Null = como diga la ficha del proveedor.</summary>
    public Guid? FormaPagoId { get; private set; }

    public string? FormaPagoNombre { get; private set; }

    /// <summary>Observaciones del albarán, que se imprimen en el documento.</summary>
    public string? Observaciones { get; private set; }

    /// <summary>Notas que no se imprimen.</summary>
    public string? NotasInternas { get; private set; }

    public IReadOnlyList<LineaAlbaran> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    /// <summary>Todos los conceptos adicionales del albarán, en el orden en que se aplican. Los de sus pedidos siguen siendo de ellos.</summary>
    public IReadOnlyList<ConceptoDeCompra> Conceptos => _conceptos.OrderBy(c => c.Orden).ToList();

    /// <summary>Lo que cada factura de compra facturó de él.</summary>
    public IReadOnlyList<FacturacionAlbaranCompra> Facturaciones => _facturaciones;

    /// <summary>Lo que cada factura de compra suma o resta al coste previsto de sus líneas.</summary>
    public IReadOnlyList<AjusteDeCoste> AjustesDeCoste { get; private set; } = [];

    /// <summary>Los pedidos de los que trae mercancía, en el orden de sus líneas.</summary>
    public IReadOnlyList<Guid> PedidoIds => Lineas.Select(l => l.PedidoId).OfType<Guid>().Distinct().ToList();

    /// <summary>Gastos (facturas de compra) que lo facturan, sin repetir y en orden.</summary>
    public IReadOnlyList<Guid> GastoIds => _facturaciones.OrderBy(f => f.Orden).Select(f => f.GastoId).Distinct().ToList();

    /// <summary>Los conceptos que van aparte, calculados sobre todo el albarán.</summary>
    public IReadOnlyList<CargoAparte> ConceptosAparte => CalculoCargos.Aparte(Conceptos.Select(c => c.Datos()).ToList(), Lineas.Select(l => l.ParaConceptos(l.Cantidad)).ToList());

    /// <summary>Lo que suman las líneas, en su moneda.</summary>
    public decimal NetoLineas => Redondeo.Dos(_lineas.Sum(l => l.Importe));

    /// <summary>Lo que suma sin IVA y en su moneda: las líneas y los conceptos adicionales que van aparte.</summary>
    public decimal Total => Redondeo.Dos(NetoLineas + ConceptosAparte.Sum(c => c.Importe));

    /// <summary>Lo que cuesta cada unidad de una línea, en euros: lo previsto al recibirla y lo que han traído después las facturas. Null = aún no se sabe el precio.</summary>
    public decimal? CosteDeEntrada(LineaAlbaran linea)
    {
        ArgumentNullException.ThrowIfNull(linea);
        if (linea.SinValorar)
        {
            return null;
        }

        // Lo que traen las facturas es de lo que se queda: lo devuelto sin facturar no lo lleva ninguna.
        var seQueda = linea.Cantidad - linea.CantidadDescontada is > 0m and var queda ? queda : linea.Cantidad;
        return Math.Max(0m, (linea.CosteRepuesto ?? (linea.CosteUnitario * Cambio)) + (AjustesDeCoste.Where(a => a.LineaId == linea.Id).Sum(a => a.Importe) / seQueda));
    }

    /// <summary>De una línea, lo que no se espera en ninguna factura: lo devuelto que no estaba facturado o, si se ha cerrado, todo lo que faltaba.</summary>
    public decimal NoSeEspera(LineaAlbaran linea)
    {
        ArgumentNullException.ThrowIfNull(linea);
        return Estado switch
        {
            EstadoAlbaranCompra.Anulado => 0m,
            EstadoAlbaranCompra.SinFactura => linea.SinFacturar,
            _ => linea.CantidadDescontada,
        };
    }

    /// <summary>Anota lo que se ha devuelto de cada línea al proveedor y no repone.</summary>
    public void AnotarDevuelto(IReadOnlyDictionary<Guid, decimal> devuelto)
    {
        ArgumentNullException.ThrowIfNull(devuelto);
        _lineas.ForEach(l => l.AnotarDevuelta(devuelto.GetValueOrDefault(l.Id)));
        RecalcularEstado();
    }

    /// <summary>Dice que su mercancía repone la de una devolución: el proveedor no la factura.</summary>
    internal void Reponer(Guid devolucionId, string numero, DateTimeOffset ahora)
    {
        (DevolucionId, DevolucionNumero) = (devolucionId, numero);
        (Estado, MotivoCierre, CerradoEn) = (EstadoAlbaranCompra.SinFactura, $"Reposición de la devolución {numero}", ahora);
    }

    /// <summary>Pone los ajustes de coste que tiene ahora en lugar de los de antes.</summary>
    /// <returns>Si han cambiado.</returns>
    public bool AjustarCoste(IReadOnlyList<AjusteDeCoste> ajustes)
    {
        ArgumentNullException.ThrowIfNull(ajustes);
        if (ajustes.SequenceEqual(AjustesDeCoste))
        {
            return false;
        }

        AjustesDeCoste = [.. ajustes];
        return true;
    }

    /// <summary>¿Lo ha facturado ya el proveedor? Uno de importe fijo no se vuelve a facturar.</summary>
    public bool ConceptoFacturado(Guid conceptoId) => _facturaciones.Exists(f => f.ConceptoId == conceptoId);

    /// <param name="conceptos">Los que entran en el precio o en el coste han de estar ya repartidos en las líneas (<see cref="ConceptosDePedido.Repartir"/>).</param>
    public static Resultado<AlbaranCompra> Crear(Guid empresaId, ProveedorDelAlbaran proveedor, DateOnly fecha, int numero, MonedaDocumento moneda, IReadOnlyList<DatosLineaAlbaran> lineas, IReloj reloj,
        string? serie = null, IReadOnlyList<DatosConceptoCompra>? conceptos = null)
    {
        ArgumentNullException.ThrowIfNull(proveedor);
        ArgumentNullException.ThrowIfNull(moneda);
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(reloj);
        if (string.IsNullOrWhiteSpace(proveedor.Nombre))
        {
            return Resultado.Fallo<AlbaranCompra>(Error.Validacion("albaran.proveedor_vacio", "El proveedor es obligatorio."));
        }

        var albaran = new AlbaranCompra(Guid.NewGuid(), empresaId, proveedor, numero, fecha, serie, moneda, reloj.AhoraUtc);
        if (NoValen(lineas) is { } noVale)
        {
            return Resultado.Fallo<AlbaranCompra>(noVale);
        }

        albaran._lineas.AddRange(lineas.Select((l, i) => new LineaAlbaran(i + 1, l)));
        albaran.RecalcularEstado();
        return albaran.EstablecerConceptos(conceptos ?? []) is { EsFallo: true } no ? Resultado.Fallo<AlbaranCompra>(no.Error) : Resultado.Ok(albaran);
    }

    private static Error? NoValen(IReadOnlyList<DatosLineaAlbaran> lineas) =>
        lineas.Count == 0 ? Error.Validacion("albaran.sin_lineas", "El albarán necesita al menos una línea recibida.")
        : lineas.Select(l => l.NoValida()).FirstOrDefault(e => e is not null);

    /// <summary>¿Se pueden cambiar sus datos? Lo facturado, lo anulado y lo cerrado sin factura ya no se tocan.</summary>
    public Resultado PuedeCambiarse() => Estado switch
    {
        EstadoAlbaranCompra.Facturado => Resultado.Fallo(Error.Conflicto("albaran.facturado", $"El albarán {NumeroCompleto} ya está facturado: para modificarlo, anula antes su factura.")),
        EstadoAlbaranCompra.Anulado => Resultado.Fallo(Error.Conflicto("albaran.anulado", $"El albarán {NumeroCompleto} está anulado.")),
        EstadoAlbaranCompra.SinFactura when DevolucionNumero is not null => Resultado.Fallo(EsReposicion("para corregirlo, anúlalo y regístralo de nuevo")),
        EstadoAlbaranCompra.SinFactura => Resultado.Fallo(Error.Conflicto("albaran.cerrado", $"El albarán {NumeroCompleto} está cerrado sin factura: reábrelo para modificarlo.")),
        _ => Resultado.Ok(),
    };

    /// <summary>Los datos de gestión y de transporte. El centro de coste y la forma de pago pasan a su factura.</summary>
    public Resultado EstablecerCabecera(CabeceraAlbaranCompra c)
    {
        ArgumentNullException.ThrowIfNull(c);
        var codigo = Limpio(c.Incoterm)?.ToUpperInvariant();
        if ((NoCabe(c.Referencia, LongitudMaximaTexto, "El número de albarán del proveedor no puede") ?? NoCabe(c.Matricula, LongitudMaximaTexto, "La matrícula no puede")
            ?? NoCabe(c.Conductor, LongitudMaximaTexto, "El nombre del conductor no puede") ?? NoCabe(c.Observaciones, LongitudMaximaObservaciones, "Las observaciones no pueden")
            ?? NoCabe(c.NotasInternas, LongitudMaximaObservaciones, "Las notas internas no pueden")
            ?? (codigo is not null && !IncotermsValidos.Contains(codigo) ? Error.Validacion("albaran.incoterm", $"«{codigo}» no es un Incoterm 2020.") : null)
            ?? (c.FechaLlegada < c.FechaSalida ? Error.Validacion("albaran.fechas_transporte", "La fecha de llegada no puede ser anterior a la de salida.") : null)
            ?? (c.Bultos < 0 || c.PesoKg < 0m ? Error.Validacion("albaran.bultos", "Los bultos y el peso no pueden ser negativos.") : null)) is { } noVale)
        {
            return Resultado.Fallo(noVale);
        }

        var internacional = TransporteInternacional.Comprobar(c.Internacional);
        if (internacional.EsFallo)
        {
            return Resultado.Fallo(internacional.Error);
        }

        Internacional = internacional.Valor;
        Referencia = Limpio(c.Referencia);
        (AlmacenId, AlmacenNombre) = DeMaestro(c.AlmacenId, c.AlmacenNombre);
        (TransportistaId, TransportistaNombre) = DeMaestro(c.TransportistaId, c.TransportistaNombre);
        (FormaPagoId, FormaPagoNombre) = DeMaestro(c.FormaPagoId, c.FormaPagoNombre);
        (Incoterm, Portes, Matricula, Conductor) = (codigo, c.Portes, Limpio(c.Matricula), Limpio(c.Conductor));
        (FechaSalida, FechaLlegada, Bultos, PesoKg) = (c.FechaSalida, c.FechaLlegada, c.Bultos is > 0 ? c.Bultos : null, c.PesoKg is > 0m ? Math.Round(c.PesoKg.Value, 3, MidpointRounding.AwayFromZero) : null);
        CentroCosteId = c.CentroCosteId is { } centro && centro != Guid.Empty ? centro : null;
        (Observaciones, NotasInternas) = (Limpio(c.Observaciones), Limpio(c.NotasInternas));
        return Resultado.Ok();
    }

    /// <summary>Cambia el día de la recepción. Su número es de un año: no puede pasar a otro.</summary>
    /// <returns>Si ha cambiado.</returns>
    public Resultado<bool> CambiarFecha(DateOnly fecha)
    {
        if (fecha == Fecha)
        {
            return Resultado.Ok(false);
        }

        if (PuedeCambiarse() is { EsFallo: true } no)
        {
            return Resultado.Fallo<bool>(no.Error);
        }

        if (fecha.Year != Ejercicio)
        {
            return Resultado.Fallo<bool>(Error.Validacion("albaran.otro_anio", $"El número {NumeroCompleto} es de {Ejercicio}: para otro año, anúlalo y crea uno nuevo."));
        }

        if (_facturaciones.Count > 0)
        {
            return Resultado.Fallo<bool>(Error.Conflicto("albaran.fecha_facturado", "El albarán ya está en una factura: su fecha no se puede cambiar."));
        }

        Fecha = fecha;
        return Resultado.Ok(true);
    }

    /// <summary>Dice en qué moneda está. Sus importes ya han de estar en ella.</summary>
    public Resultado EstablecerMoneda(MonedaDocumento moneda)
    {
        ArgumentNullException.ThrowIfNull(moneda);
        if (moneda == Moneda)
        {
            return Resultado.Ok();
        }

        if (_facturaciones.Count > 0)
        {
            return Resultado.Fallo(Error.Conflicto("albaran.divisa_facturado", $"El albarán {NumeroCompleto} ya está en una factura en {Divisa}: no se pueden cambiar su divisa ni su cambio."));
        }

        (Divisa, Cambio, CambioPactado) = moneda;
        return Resultado.Ok();
    }

    /// <summary>
    /// Deja el albarán con esas líneas: las que no estén se quitan. Si ya hay algo facturado, las líneas facturadas se quedan como están y de las demás solo
    /// cambian los textos, el precio y los descuentos.
    /// </summary>
    public Resultado CambiarLineas(IReadOnlyList<DatosLineaAlbaran> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (PuedeCambiarse() is { EsFallo: true } no)
        {
            return no;
        }

        if (NoValen(lineas) is { } noVale)
        {
            return Resultado.Fallo(noVale);
        }

        var suyas = _lineas.ToDictionary(l => l.Id);
        var siguen = lineas.Select(l => l.Linea.LineaId).OfType<Guid>().ToList();
        if (siguen.Distinct().Count() != siguen.Count || siguen.Exists(id => !suyas.ContainsKey(id)))
        {
            return Resultado.Fallo(Error.Validacion("albaran.linea_desconocida", "Una de las líneas no es de este albarán."));
        }

        if (_facturaciones.Count > 0 && NoVaConLoFacturado(lineas, suyas) is { } facturado)
        {
            return Resultado.Fallo(facturado);
        }

        _lineas.RemoveAll(l => !siguen.Contains(l.Id));
        for (var i = 0; i < lineas.Count; i++)
        {
            if (lineas[i].Linea.LineaId is { } sigue)
            {
                suyas[sigue].Cambiar(i + 1, lineas[i]);
            }
            else
            {
                _lineas.Add(new LineaAlbaran(i + 1, lineas[i]));
            }
        }

        RecalcularEstado();
        return Resultado.Ok();
    }

    private Error? NoVaConLoFacturado(IReadOnlyList<DatosLineaAlbaran> lineas, Dictionary<Guid, LineaAlbaran> suyas)
    {
        if (lineas.Count != suyas.Count || lineas.Any(l => l.Linea.LineaId is null))
        {
            return Error.Conflicto("albaran.facturado", $"El albarán {NumeroCompleto} está facturado en parte: no se pueden añadir ni eliminar líneas.");
        }

        return lineas.Select(l => (Antes: suyas[l.Linea.LineaId!.Value], Ahora: l)).Select(l =>
            l.Antes.CantidadFacturada > 0m && l.Antes.CambiaLoFacturado(l.Ahora) ? Error.Conflicto("albaran.facturado", $"«{l.Antes.Descripcion}» ya está facturado: no se puede modificar.")
            : l.Antes.CambiaLaMercancia(l.Ahora) ? Error.Conflicto("albaran.facturado", $"El albarán {NumeroCompleto} está facturado en parte: de «{l.Antes.Descripcion}» solo se puede modificar el precio.")
            : null).FirstOrDefault(e => e is not null);
    }

    /// <summary>Pone los conceptos adicionales del albarán en lugar de los que tenía, ya repartidos en sus líneas. Con algo facturado, los de antes no cambian.</summary>
    public Resultado EstablecerConceptos(IReadOnlyList<DatosConceptoCompra> conceptos)
    {
        ArgumentNullException.ThrowIfNull(conceptos);
        var suyos = Conceptos;
        if (conceptos.Count == suyos.Count && conceptos.Zip(suyos).All(c => c.First.Id == c.Second.Id && c.First.Datos == c.Second.Datos()))
        {
            return Resultado.Ok();
        }

        if (PuedeCambiarse() is { EsFallo: true } no)
        {
            return no;
        }

        if (_facturaciones.Count > 0)
        {
            return Resultado.Fallo(Error.Conflicto("albaran.concepto_facturado", $"El albarán {NumeroCompleto} está facturado en parte: sus conceptos adicionales no se pueden modificar."));
        }

        if (DatosCargo.NoCaben(conceptos.Select(c => c.Datos).ToList(), _lineas.Select(l => l.Id)) is { } noCaben)
        {
            return Resultado.Fallo(noCaben);
        }

        var quedan = conceptos.Select(c => c.Id).OfType<Guid>().ToList();
        if (quedan.Distinct().Count() != quedan.Count || quedan.Exists(id => !_conceptos.Exists(c => c.Id == id)))
        {
            return Resultado.Fallo(Error.Validacion("albaran.concepto_desconocido", "Uno de los conceptos adicionales no es de este albarán."));
        }

        _conceptos.RemoveAll(c => !quedan.Contains(c.Id));
        for (var i = 0; i < conceptos.Count; i++)
        {
            if (conceptos[i].Id is { } id)
            {
                _conceptos.Single(c => c.Id == id).Cambiar(i + 1, conceptos[i].Datos);
            }
            else
            {
                _conceptos.Add(new ConceptoDeCompra(i + 1, conceptos[i].Datos));
            }
        }

        return Resultado.Ok();
    }

    /// <summary>Anota lo que ya llevaba la factura de su pedido, que llegó antes que la mercancía.</summary>
    internal void AnotarAnticipado(Guid gastoId, Guid lineaId, decimal cantidad)
    {
        _lineas.Single(l => l.Id == lineaId).Facturar(cantidad);
        _facturaciones.Add(new FacturacionAlbaranCompra(OrdenDe(gastoId), gastoId, lineaId, null, cantidad, null, anticipada: true));
        RecalcularEstado();
    }

    /// <summary>Registra lo que una factura de compra ha facturado de sus líneas y de sus conceptos adicionales que van aparte.</summary>
    public Resultado Facturar(Guid gastoId, IReadOnlyList<LineaDeAlbaranAFacturar> lineas, IReadOnlyList<ConceptoAFacturarCompra>? conceptos = null)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        if (Estado is EstadoAlbaranCompra.Anulado or EstadoAlbaranCompra.SinFactura)
        {
            return PuedeCambiarse();
        }

        foreach (var l in lineas)
        {
            if (_lineas.Find(x => x.Id == l.Linea.Id) is not { } linea || l.Cantidad <= 0m || l.Cantidad > linea.SinFacturar)
            {
                return Resultado.Fallo(Error.Validacion("albaran.factura_invalida", "Una línea a facturar no corresponde al albarán."));
            }

            if (linea.SinValorar)
            {
                return Resultado.Fallo(Error.Conflicto("albaran.sin_valorar", $"«{linea.Descripcion}» no tiene precio en el albarán {NumeroCompleto}: indícalo antes de facturarlo."));
            }
        }

        var orden = OrdenDe(gastoId);
        foreach (var l in lineas)
        {
            _lineas.Single(x => x.Id == l.Linea.Id).Facturar(l.Cantidad);
            _facturaciones.Add(new FacturacionAlbaranCompra(orden, gastoId, l.Linea.Id, null, l.Cantidad, null, anticipada: false));
        }

        _facturaciones.AddRange((conceptos ?? []).Select(c => new FacturacionAlbaranCompra(orden, gastoId, null, c.Concepto.Id, c.Calculado.Cantidad, c.Importe, anticipada: false)));
        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>Deshace un gasto anulado: lo que facturó vuelve a estar pendiente de facturar. Si se había cerrado sin factura, se reabre.</summary>
    /// <returns>Lo que se ha deshecho. Vacío = no estaba en él.</returns>
    public IReadOnlyList<FacturacionAlbaranCompra> LiberarGasto(Guid gastoId)
    {
        var deshechas = _facturaciones.Where(f => f.GastoId == gastoId).ToList();
        foreach (var f in deshechas)
        {
            _lineas.Find(l => l.Id == f.LineaId)?.Desfacturar(f.Cantidad);
            _facturaciones.Remove(f);
        }

        if (deshechas.Count == 0 || Reabrir().EsFallo)
        {
            RecalcularEstado();
        }

        return deshechas;
    }

    /// <summary>Da por cerrado lo que queda sin facturar: el proveedor no lo va a cobrar.</summary>
    public Resultado CerrarSinFactura(string? motivo, DateTimeOffset ahora)
    {
        if (PuedeCambiarse() is { EsFallo: true } no)
        {
            return no;
        }

        if (Estado is EstadoAlbaranCompra.Devuelto)
        {
            return Resultado.Fallo(Error.Conflicto("albaran.devuelto", $"La mercancía del albarán {NumeroCompleto} se ha devuelto al proveedor: no tiene nada pendiente de facturar."));
        }

        if ((SinMotivo(motivo, "Indica el motivo del cierre sin factura.") ?? NoCabe(motivo, LongitudMaximaMotivo, "El motivo no puede")) is { } noVale)
        {
            return Resultado.Fallo(noVale);
        }

        (Estado, MotivoCierre, CerradoEn) = (EstadoAlbaranCompra.SinFactura, Limpio(motivo), ahora);
        return Resultado.Ok();
    }

    /// <summary>Vuelve a dejar pendiente de facturar lo que se había cerrado sin factura.</summary>
    public Resultado Reabrir()
    {
        if (Estado is not EstadoAlbaranCompra.SinFactura)
        {
            return Resultado.Fallo(Error.Conflicto("albaran.no_cerrado", $"El albarán {NumeroCompleto} no está cerrado sin factura."));
        }

        if (DevolucionId is not null)
        {
            return Resultado.Fallo(EsReposicion("no se factura"));
        }

        (Estado, MotivoCierre, CerradoEn) = (EstadoAlbaranCompra.PendienteFacturar, null, null);
        RecalcularEstado();
        return Resultado.Ok();
    }

    /// <summary>¿Se puede anular? No, si alguna de sus líneas está en una factura registrada después de recibirla.</summary>
    public Resultado PuedeAnularse() =>
        Estado is EstadoAlbaranCompra.Anulado ? Resultado.Fallo(Error.Conflicto("albaran.anulado", $"El albarán {NumeroCompleto} ya está anulado."))
        : _facturaciones.Exists(f => !f.Anticipada) ? Resultado.Fallo(Error.Conflicto("albaran.facturado", $"El albarán {NumeroCompleto} tiene líneas facturadas: anula antes su factura."))
        : Resultado.Ok();

    /// <summary>Lo deja sin efecto. Lo que ya llevaba la factura de su pedido vuelve a estar facturado sin recibir.</summary>
    public Resultado Anular(string? motivo, DateTimeOffset ahora)
    {
        if (PuedeAnularse() is { EsFallo: true } no)
        {
            return no;
        }

        if ((SinMotivo(motivo, "Indica el motivo de la anulación.") ?? NoCabe(motivo, LongitudMaximaMotivo, "El motivo no puede")) is { } noVale)
        {
            return Resultado.Fallo(noVale);
        }

        foreach (var f in _facturaciones)
        {
            _lineas.Find(l => l.Id == f.LineaId)?.Desfacturar(f.Cantidad);
        }

        _facturaciones.Clear();
        AjustesDeCoste = [];
        (Estado, MotivoCierre, CerradoEn) = (EstadoAlbaranCompra.Anulado, Limpio(motivo), ahora);
        return Resultado.Ok();
    }

    /// <summary>Le da otro identificador contable, para volver a contabilizarlo con lo que vale ahora.</summary>
    /// <returns>El que tenía: el asiento que hay que deshacer.</returns>
    public Guid RenovarContable()
    {
        var anterior = ContableId;
        ContableId = Guid.NewGuid();
        return anterior;
    }

    /// <summary>
    /// En euros: lo que se contabilizó al recibir de la cantidad que ahora se factura de una línea. En varias facturas, entre todas suman lo mismo que la línea entera.
    /// </summary>
    /// <param name="antes">Lo que otra línea de la misma factura ya factura de ella.</param>
    internal decimal Reconocido(LineaAlbaran linea, decimal cantidad, decimal antes = 0m)
    {
        var ya = linea.CantidadFacturada - Anticipado(linea) + antes;
        return Moneda.AEuros(linea.ImporteDe(ya + cantidad)) - Moneda.AEuros(linea.ImporteDe(ya));
    }

    /// <summary>En euros: lo que se contabiliza al recibirlo y aún no ha regularizado ninguna factura. Sin los conceptos adicionales que van aparte, que se contabilizan con ella.</summary>
    public decimal ReconocidoSinFactura => Estado == EstadoAlbaranCompra.Anulado ? 0m
        : Redondeo.Dos(_lineas.Sum(l => Math.Max(0m, Reconocido(l, l.Cantidad - NoSeEspera(l) - l.CantidadFacturada))));

    /// <summary>
    /// Sus conceptos adicionales que van aparte y le tocan a una factura con esas líneas: los que dependen de la mercancía, calculados sobre ella; los de importe fijo, una sola
    /// vez. Los de sus pedidos son de ellos.
    /// </summary>
    public IReadOnlyList<ConceptoAFacturarCompra> ConceptosAFacturar(IReadOnlyList<LineaDeAlbaranAFacturar> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        var suyos = Conceptos;
        return lineas.Count == 0 ? []
            : CalculoCargos.Aparte(suyos.Select(c => c.Datos()).ToList(), lineas.Select(l => l.Linea.ParaConceptos(l.Cantidad)).ToList(), i => !ConceptoFacturado(suyos[i].Id))
                .Select(c => new ConceptoAFacturarCompra(suyos[c.Orden - 1], c)).Where(c => c.Importe != 0m).ToList();
    }

    /// <summary>Lo que ya llevaba una factura anterior a la recepción de una línea.</summary>
    internal decimal Anticipado(LineaAlbaran linea) => _facturaciones.Where(f => f.Anticipada && f.LineaId == linea.Id).Sum(f => f.Cantidad);

    private int OrdenDe(Guid gastoId) =>
        _facturaciones.Find(f => f.GastoId == gastoId)?.Orden ?? (_facturaciones.Count == 0 ? 1 : _facturaciones.Max(f => f.Orden) + 1);

    private void RecalcularEstado()
    {
        if (Estado is EstadoAlbaranCompra.Anulado or EstadoAlbaranCompra.SinFactura)
        {
            return;
        }

        var facturado = _lineas.Exists(l => l.CantidadFacturada > 0m);
        Estado = _lineas.TrueForAll(l => l.PendienteFacturar <= 0m) ? (facturado ? EstadoAlbaranCompra.Facturado : EstadoAlbaranCompra.Devuelto)
            : facturado ? EstadoAlbaranCompra.FacturadoParcial
            : _lineas.Exists(l => l is { SinValorar: true, PendienteFacturar: > 0m }) ? EstadoAlbaranCompra.PendienteValorar
            : EstadoAlbaranCompra.PendienteFacturar;
    }

    private Error EsReposicion(string queHacer) => Error.Conflicto("albaran.reposicion", $"El albarán {NumeroCompleto} repone la mercancía de la devolución {DevolucionNumero}: {queHacer}.");

    private static (Guid? Id, string? Nombre) DeMaestro(Guid? id, string? nombre) => id is { } suyo && suyo != Guid.Empty ? (suyo, Recortar(nombre, PedidoCompra.LongitudMaximaTexto)) : (null, null);

    private static Error? SinMotivo(string? motivo, string mensaje) => string.IsNullOrWhiteSpace(motivo) ? Error.Validacion("albaran.sin_motivo", mensaje) : null;

    private static Error? NoCabe(string? texto, int maximo, string que) =>
        texto?.Trim().Length > maximo ? Error.Validacion("albaran.texto_largo", $"{que} pasar de {maximo} caracteres.") : null;

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static string? Recortar(string? valor, int max) => Limpio(valor) is { } limpio ? limpio[..Math.Min(max, limpio.Length)] : null;
}
