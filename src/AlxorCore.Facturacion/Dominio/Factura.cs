using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Número correlativo de una factura (prefijo + ejercicio + número).</summary>
public sealed record NumeroFactura(string Prefijo, int Ejercicio, long Numero)
{
    public string Completo => $"{Prefijo}{Ejercicio}/{Numero:D6}";
}

/// <summary>
/// Factura emitida. Es el agregado central de la fiscalidad de ALXOR Core. Una vez emitida es
/// <b>inmutable</b> (invariante F2): no se edita ni se borra; su corrección se hará mediante una
/// factura rectificativa. Los datos del cliente y de las líneas se "congelan" al emitir (F4). Lo que no es
/// de la factura sino de cómo se gestiona sí cambia después: cuándo y cómo se cobra, en qué cuenta, la referencia
/// del cliente, las notas internas y a quién se ha enviado.
/// </summary>
public sealed class Factura : RaizAgregadoEmpresa<Guid>, IDocumentoConMoneda
{
    public const decimal IrpfMaximo = 60m;

    /// <summary>
    /// Importe total máximo de una factura simplificada (ticket). Se usa el límite de 3.000 € que la
    /// normativa (art. 4 RD 1619/2012) permite en sectores como comercio minorista y hostelería, que
    /// son el caso de uso del TPV. Por encima de ese importe debe emitirse factura ordinaria.
    /// </summary>
    public const decimal TicketImporteMaximo = 3000m;

    /// <summary>
    /// Lo más que puede sumar un ticket, con IVA, si quien compra es una empresa o un profesional: para vender al por menor hasta <see cref="TicketImporteMaximo"/>
    /// ha de ser el consumidor final (Reglamento de facturación, art. 4.1.a y 4.2.a).
    /// </summary>
    public const decimal TicketImporteMaximoEmpresa = 400m;

    private readonly List<LineaFactura> _lineas = [];
    private readonly List<SuplidoFactura> _suplidos = [];
    private readonly List<VencimientoFactura> _vencimientos = [];

    private Factura(Guid id)
        : base(id, Guid.Empty)
    {
        Prefijo = null!;
        NumeroCompleto = null!;
        ClienteNombre = null!;
        Pais = null!;
    }

    private Factura(Guid id, Guid empresaId, NumeroFactura numero, DateOnly fechaEmision, DateOnly fechaOperacion, DateOnly fechaVencimiento, ClienteFacturado cliente, decimal porcentajeIrpf, DateTimeOffset ahora, MonedaDocumento? moneda = null)
        : base(id, empresaId)
    {
        Prefijo = numero.Prefijo;
        Ejercicio = numero.Ejercicio;
        Numero = numero.Numero;
        NumeroCompleto = numero.Completo;
        FechaEmision = fechaEmision;
        FechaOperacion = fechaOperacion;
        FechaDevengo = fechaOperacion;
        FechaVencimiento = fechaVencimiento;
        ClienteId = cliente.ClienteId;
        ClienteNombre = cliente.Nombre;
        ClienteNif = cliente.Nif;
        ClienteCalle = cliente.Calle;
        ClienteCodigoPostal = cliente.CodigoPostal;
        ClientePoblacion = cliente.Poblacion;
        ClienteProvincia = cliente.Provincia;
        Pais = cliente.Pais;
        ActividadNegocioId = cliente.ActividadNegocioId;
        PorcentajeIrpf = porcentajeIrpf;
        (Divisa, Cambio, CambioPactado) = moneda ?? MonedaDocumento.Euro;
        Estado = EstadoFactura.Emitida;
        TipoFactura = TipoFactura.Ordinaria;
        CreadoEn = ahora;
    }

    // --- Numeración ---
    public string Prefijo { get; private set; }
    public int Ejercicio { get; private set; }
    public long Numero { get; private set; }
    public string NumeroCompleto { get; private set; }

    // --- Fechas fiscales ---
    public DateOnly FechaEmision { get; private set; }
    public DateOnly FechaOperacion { get; private set; }

    /// <summary>Cuándo se devenga su IVA: en la declaración de ese día va. Ver <see cref="DevengoIva"/>. Una rectificativa va por la fecha en que se hace.</summary>
    public DateOnly FechaDevengo { get; private set; }

    /// <summary>Fecha de vencimiento del cobro (plazo de pago). Por defecto, la de emisión (contado).</summary>
    public DateOnly FechaVencimiento { get; private set; }

    /// <summary>El periodo que factura, los dos días incluidos: el mes de una cuota, el trimestre de un alquiler… Null si no es de ninguno en particular.</summary>
    public DateOnly? PeriodoDesde { get; private set; }

    public DateOnly? PeriodoHasta { get; private set; }

    /// <summary>La factura periódica de la que sale. Null si no sale de ninguna.</summary>
    public Guid? FacturaRecurrenteId { get; private set; }

    /// <summary>Dice qué periodo factura. Se dicen los dos días o ninguno.</summary>
    public Resultado EstablecerPeriodo(DateOnly? desde, DateOnly? hasta)
    {
        if (ComprobarPeriodo(desde, hasta) is { } error)
        {
            return Resultado.Fallo(error);
        }

        (PeriodoDesde, PeriodoHasta) = (desde, hasta);
        return Resultado.Ok();
    }

    /// <summary>Por qué no puede ser un periodo. Null si puede.</summary>
    public static Error? ComprobarPeriodo(DateOnly? desde, DateOnly? hasta) =>
        desde is null != hasta is null ? Error.Validacion("factura.periodo_a_medias", "Indica las dos fechas del periodo facturado, o ninguna.")
        : hasta < desde ? Error.Validacion("factura.periodo_al_reves", "El periodo facturado no puede terminar antes de empezar.") : null;

    /// <summary>
    /// Se ha vendido a precio de etiqueta, con el IVA dentro: la base de cada línea sale de lo que paga el cliente, y no al revés. Es así en los tickets, en las
    /// facturas que se dan en el mostrador y en lo que las corrige.
    /// </summary>
    public bool PreciosConIvaIncluido { get; private set; }

    /// <summary>A qué hora se vendió en el mostrador, quién atendió y cómo se pagó. Null si no se ha hecho en él.</summary>
    public VentaMostrador? Mostrador { get; private set; }

    /// <summary>El turno de la caja en la que se vendió. Null si no fue en una caja.</summary>
    public Guid? TurnoCajaId { get; private set; }

    /// <summary>Anota cómo se ha vendido en el mostrador.</summary>
    public void VendidaEnMostrador(VentaMostrador venta)
    {
        ArgumentNullException.ThrowIfNull(venta);
        Mostrador = venta;
        TurnoCajaId = venta.TurnoCajaId;
    }

    /// <summary>Anota la factura periódica de la que sale.</summary>
    public void VieneDePeriodica(Guid recurrenteId) => FacturaRecurrenteId = recurrenteId;

    // --- Cliente (snapshot congelado); nulo en tickets sin cliente identificado ---
    public Guid? ClienteId { get; private set; }
    public string ClienteNombre { get; private set; }
    public string? ClienteNif { get; private set; }
    public string ClienteCalle { get; private set; } = string.Empty;
    public string ClienteCodigoPostal { get; private set; } = string.Empty;
    public string ClientePoblacion { get; private set; } = string.Empty;
    public string ClienteProvincia { get; private set; } = string.Empty;
    public string Pais { get; private set; }

    /// <summary>
    /// Actividad de negocio del cliente en el momento de emitir (snapshot). Permite segmentar las
    /// ventas por línea/división de negocio en los informes. Null = sin actividad.
    /// </summary>
    public Guid? ActividadNegocioId { get; private set; }

    /// <summary>
    /// Centro de coste al que se imputa la factura (dimensión analítica, no fiscal). No interviene en el
    /// cálculo de importes ni en el registro VeriFactu. Null = sin centro.
    /// </summary>
    public Guid? CentroCosteId { get; private set; }

    /// <summary>
    /// Sin un centro para toda la factura, lo que va a cada uno según sus artículos; suma la base imponible. Vacío si va
    /// entera a <see cref="CentroCosteId"/> o si ningún artículo tenía centro al emitirla.
    /// </summary>
    public IReadOnlyList<AlxorCore.Nucleo.Aplicacion.ImporteCentro> RepartoCentros { get; private set; } = [];

    /// <summary>Imputa la factura a un centro de coste. Null/vacío = sin centro.</summary>
    public void EstablecerCentroCoste(Guid? centroCosteId) => EstablecerCentros(new(centroCosteId, []));

    /// <summary>Imputa la factura a un centro de coste o la reparte entre los de sus artículos.</summary>
    public void EstablecerCentros(AlxorCore.Nucleo.Aplicacion.CentrosDeDocumento centros)
    {
        ArgumentNullException.ThrowIfNull(centros);
        CentroCosteId = centros.CentroCosteId is { } c && c != Guid.Empty ? c : null;
        RepartoCentros = CentroCosteId is null ? centros.Reparto : [];
    }

    public const int LongitudMaximaReferencia = 60;
    public const int LongitudMaximaObservaciones = 1000;

    /// <summary>Referencia del cliente para esta factura (p. ej. su nº de pedido o contrato). Opcional.</summary>
    public string? Referencia { get; private set; }

    /// <summary>Observaciones o notas de la factura, que se imprimen en el documento. Opcional.</summary>
    public string? Observaciones { get; private set; }

    /// <summary>El presupuesto que el cliente aceptó con esta factura, sin pasar por un pedido. Queda aunque después se anule.</summary>
    public Guid? PresupuestoId { get; private set; }

    /// <summary>Anota el presupuesto del que sale.</summary>
    public void VieneDePresupuesto(Guid presupuestoId) => PresupuestoId = presupuestoId;

    /// <summary>Fija la referencia y las observaciones de la factura (se recortan a su longitud máxima).</summary>
    public void EstablecerReferenciaObservaciones(string? referencia, string? observaciones)
    {
        Referencia = Recortar(referencia, LongitudMaximaReferencia);
        Observaciones = Recortar(observaciones, LongitudMaximaObservaciones);
    }

    /// <summary>Lo que anota la oficina: no se imprime ni sale al cliente.</summary>
    public string? NotasInternas { get; private set; }

    public void EstablecerNotasInternas(string? notas) => NotasInternas = Recortar(notas, LongitudMaximaObservaciones);

    /// <summary>
    /// Pone o corrige el número de pedido o la referencia que pide el cliente. No es un dato de la factura ante Hacienda ni va en su registro,
    /// así que puede completarse mientras la factura valga.
    /// </summary>
    public Resultado CambiarReferencia(string? referencia)
    {
        var nueva = Recortar(referencia, LongitudMaximaReferencia);
        if (nueva == Referencia)
        {
            return Resultado.Ok();
        }

        if (Estado != EstadoFactura.Emitida)
        {
            return Resultado.Fallo(YaNoCambia());
        }

        Referencia = nueva;
        return Resultado.Ok();
    }

    private Error YaNoCambia() => Error.Conflicto("factura.no_cambia",
        $"La factura está {(Estado == EstadoFactura.Anulada ? "anulada" : "rectificada")}: solo se pueden cambiar sus notas internas.");

    /// <summary>Cuándo se le mandó al cliente por última vez. Null = no se le ha mandado.</summary>
    public DateTimeOffset? EnviadaEn { get; private set; }

    /// <summary>A qué correos se le mandó la última vez.</summary>
    public string? EnviadaA { get; private set; }

    public void AnotarEnvio(string destinatarios, DateTimeOffset cuando) =>
        (EnviadaEn, EnviadaA) = (cuando.ToUniversalTime(), Recortar(destinatarios, Presupuesto.LongitudMaximaDestinatarios));

    private static string? Recortar(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            return null;
        }

        var limpio = valor.Trim();
        return limpio.Length > max ? limpio[..max] : limpio;
    }

    public const int LongitudMaximaComercial = 120;

    /// <summary>
    /// Comercial/agente al que se atribuye la venta, congelado al emitir (snapshot). Al fijarse en la
    /// factura, la liquidación de comisiones se atribuye al comercial que la realizó aunque después
    /// cambie el comercial habitual del cliente. Null = sin comercial.
    /// </summary>
    public Guid? ComercialId { get; private set; }

    /// <summary>Nombre del comercial en el momento de emitir (para el documento y los listados). Null = sin comercial.</summary>
    public string? ComercialNombre { get; private set; }

    /// <summary>Fija el comercial de la factura (id y nombre congelados). Null/vacío = sin comercial.</summary>
    /// <summary>
    /// Congela en cada línea el % de comisión del comercial de la factura (sin comercial, ninguna lleva comisión).
    /// Se llama al emitir, después de fijar el comercial.
    /// </summary>
    public void FijarComisiones(Func<LineaFactura, decimal?> porcentaje)
    {
        ArgumentNullException.ThrowIfNull(porcentaje);
        foreach (var linea in _lineas)
        {
            // El impuesto repercutido no es una venta del comercial.
            linea.FijarComision(ComercialId is null || linea.EsImpuestoPlastico || linea.SinComision ? null : porcentaje(linea));
        }

        ComisionCongelada = true;
    }

    /// <summary>Comisión del comercial por la factura: la suma de la de sus líneas (con el % congelado al emitir).</summary>
    public decimal ImporteComision => Redondeo.Dos(_lineas.Sum(l => l.ImporteComision));

    /// <summary>
    /// ¿Se congeló la comisión al emitir? (con comercial o sin él). Las facturas anteriores a las comisiones por línea
    /// no la tienen: su comercial y su comisión se deducen como antes (el comercial del cliente y su % general).
    /// </summary>
    public bool ComisionCongelada { get; private set; }

    public void EstablecerComercial(Guid? comercialId, string? nombre)
    {
        if (comercialId is { } c && c != Guid.Empty)
        {
            ComercialId = c;
            ComercialNombre = Recortar(nombre, LongitudMaximaComercial);
        }
        else
        {
            ComercialId = null;
            ComercialNombre = null;
        }
    }

    public const int LongitudMaximaFormaPago = 80;

    /// <summary>Forma de pago con la que se emitió (la indicada, la de las condiciones o la habitual del cliente). Null = sin forma.</summary>
    public Guid? FormaPagoId { get; private set; }

    /// <summary>Nombre de la forma de pago al emitir, congelado para el impreso. Null = sin forma de pago.</summary>
    public string? FormaPagoNombre { get; private set; }

    /// <summary>Fija la forma de pago de la factura (id y nombre congelados). Sin id, solo el texto (p. ej. un contado forzado).</summary>
    public void EstablecerFormaPago(Guid? formaPagoId, string? nombre)
    {
        FormaPagoId = formaPagoId is { } f && f != Guid.Empty ? f : null;
        FormaPagoNombre = Recortar(nombre, LongitudMaximaFormaPago);
    }

    /// <summary>
    /// La cuenta de la empresa en la que el cliente tiene que ingresar, tal como se imprime. Null si no se le pide que ingrese en ninguna: se le
    /// carga un recibo, paga en efectivo, con tarjeta…
    /// </summary>
    public CuentaDeCobro? CuentaCobro { get; private set; }

    public void EstablecerCuentaCobro(CuentaDeCobro? cuenta) => CuentaCobro = cuenta;

    /// <summary>Cambia la forma de pago y la cuenta en la que se cobra una factura ya emitida.</summary>
    public Resultado CambiarFormaDeCobro(Guid? formaPagoId, string? formaPagoNombre, CuentaDeCobro? cuenta)
    {
        var id = formaPagoId is { } f && f != Guid.Empty ? f : (Guid?)null;
        if (id == FormaPagoId && cuenta == CuentaCobro)
        {
            return Resultado.Ok();
        }

        if (Estado != EstadoFactura.Emitida)
        {
            return Resultado.Fallo(YaNoCambia());
        }

        if (id != FormaPagoId)
        {
            EstablecerFormaPago(id, formaPagoNombre);
        }

        CuentaCobro = cuenta;
        return Resultado.Ok();
    }

    public const int LongitudMaximaDireccionEnvio = 300;

    /// <summary>Almacén de salida de la mercancía de esta factura (dimensión logística). Null = sin almacén.</summary>
    public Guid? AlmacenId { get; private set; }

    /// <summary>Nombre del almacén de salida congelado al emitir (para el documento y los listados). Null = sin almacén.</summary>
    public string? AlmacenNombre { get; private set; }

    /// <summary>
    /// Dirección de envío (lugar de entrega) cuando difiere de la dirección fiscal del cliente. Texto libre
    /// congelado en la factura; si está vacío, la entrega se hace en la dirección fiscal. Se imprime en el
    /// documento y es la base del albarán.
    /// </summary>
    public string? DireccionEnvio { get; private set; }

    /// <summary>Fija el almacén de salida (id y nombre) y la dirección de envío de la factura.</summary>
    public void EstablecerEnvio(Guid? almacenId, string? almacenNombre, string? direccionEnvio)
    {
        if (almacenId is { } a && a != Guid.Empty)
        {
            AlmacenId = a;
            AlmacenNombre = Recortar(almacenNombre, LongitudMaximaComercial);
        }
        else
        {
            AlmacenId = null;
            AlmacenNombre = null;
        }

        DireccionEnvio = Recortar(direccionEnvio, LongitudMaximaDireccionEnvio);
    }

    /// <summary>Incoterms 2020 admitidos como condición de entrega.</summary>
    public static readonly IReadOnlySet<string> IncotermsValidos = AlxorCore.Nucleo.Comun.Incoterms.Codigos;

    /// <summary>Condición de entrega (Incoterms 2020, p. ej. «EXW», «CIF»). Null = sin indicar.</summary>
    public string? Incoterm { get; private set; }

    /// <summary>Transportista de la expedición (snapshot al emitir). Null = sin transportista.</summary>
    public Guid? TransportistaId { get; private set; }

    /// <summary>Nombre del transportista congelado al emitir. Null = sin transportista.</summary>
    public string? TransportistaNombre { get; private set; }

    /// <summary>Condición de portes (quién paga el transporte). Informativa.</summary>
    public PortesFactura Portes { get; private set; }

    /// <summary>Fija la condición de entrega: Incoterm, transportista de la expedición y condición de portes.</summary>
    public void EstablecerExpedicion(string? incoterm, Guid? transportistaId, string? transportistaNombre, PortesFactura portes)
    {
        var codigo = incoterm?.Trim().ToUpperInvariant();
        Incoterm = !string.IsNullOrWhiteSpace(codigo) && IncotermsValidos.Contains(codigo) ? codigo : null;

        if (transportistaId is { } t && t != Guid.Empty)
        {
            TransportistaId = t;
            TransportistaNombre = Recortar(transportistaNombre, LongitudMaximaComercial);
        }
        else
        {
            TransportistaId = null;
            TransportistaNombre = null;
        }

        Portes = portes;
    }

    /// <summary>
    /// Descuento por pronto pago aplicado a la factura (0–100 %). Es un descuento comercial que se aplica
    /// en la emisión (reduce base, IVA y total mediante una línea de abono); el porcentaje se conserva en
    /// la cabecera para el documento. 0 = sin descuento por pronto pago.
    /// </summary>
    public decimal DescuentoProntoPago { get; private set; }

    /// <summary>Fija el porcentaje de descuento por pronto pago (se acota a 0–100).</summary>
    public void EstablecerProntoPago(decimal porcentaje) =>
        DescuentoProntoPago = Math.Clamp(porcentaje, 0m, 100m);

    /// <summary>
    /// Mención(es) legal(es) que deben figurar en la factura por la naturaleza del IVA de sus líneas
    /// (exención, no sujeción, inversión del sujeto pasivo, operación intracomunitaria…). Null = ninguna.
    /// </summary>
    public string? MencionFiscal { get; private set; }

    /// <summary>Fija la mención fiscal de la factura (se establece al emitir a partir de los tipos de IVA).</summary>
    public void EstablecerMencionFiscal(string? mencion) =>
        MencionFiscal = string.IsNullOrWhiteSpace(mencion) ? null : mencion.Trim();

    public const int LongitudMaximaMencionPlastico = 1000;

    /// <summary>
    /// Lo que la factura dice del impuesto sobre los envases de plástico además de su línea: lo incluido en el precio, lo exento o no sujeto
    /// y lo ya pagado por los envases comprados. Null = nada que decir.
    /// </summary>
    public string? MencionPlastico { get; private set; }

    public void EstablecerMencionPlastico(string? mencion) => MencionPlastico = Recortar(mencion, LongitudMaximaMencionPlastico);

    /// <summary>El impuesto de los envases de plástico va en su propia línea. Si no, el que se repercuta está dentro del precio.</summary>
    public bool ImpuestoPlasticoAparte => _lineas.Exists(l => l.EsImpuestoPlastico);

    // --- Importes ---
    /// <summary>El idioma en el que la recibe el cliente (ISO 639-1). Null = en español.</summary>
    public string? Idioma { get; private set; }

    /// <summary>Los nombres que lleva en ese idioma, como estaban al emitirla. Null = en español.</summary>
    public GlosarioDocumento? Glosario { get; private set; }

    public void EstablecerIdioma(string idioma, GlosarioDocumento glosario)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(idioma);
        ArgumentNullException.ThrowIfNull(glosario);
        (Idioma, Glosario) = (idioma, glosario);
    }

    /// <summary>La moneda en la que se le factura al cliente (código ISO 4217). Los importes de aquí debajo son en euros, en los que se declara y se contabiliza.</summary>
    public string Divisa { get; private set; } = DivisasConocidas.Euro;

    /// <summary>Los euros que vale una unidad de esa moneda.</summary>
    public decimal Cambio { get; private set; } = 1m;

    /// <summary>Se acordó ese cambio con el cliente. Si no, es el del día en que se devenga.</summary>
    public bool CambioPactado { get; private set; }

    public MonedaDocumento Moneda => new(Divisa, Cambio, CambioPactado);

    public decimal BaseImponible { get; private set; }
    public decimal CuotaIva { get; private set; }
    public decimal PorcentajeIrpf { get; private set; }
    public decimal RetencionIrpf { get; private set; }

    /// <summary>Indica si la factura lleva recargo de equivalencia (cliente minorista en ese régimen).</summary>
    public bool RecargoEquivalencia { get; private set; }

    /// <summary>Cuota total de recargo de equivalencia (0 si no aplica).</summary>
    public decimal RecargoTotal { get; private set; }

    public decimal Total { get; private set; }

    /// <summary>Lo que se le factura al cliente, en su moneda. Null si es en euros.</summary>
    public decimal? BaseDivisa { get; private set; }

    public decimal? CuotaIvaDivisa { get; private set; }

    public decimal? RecargoDivisa { get; private set; }

    public decimal? RetencionDivisa { get; private set; }

    public decimal? TotalDivisa { get; private set; }

    /// <summary>Lo que ha de pagar el cliente, en la moneda de la factura.</summary>
    public decimal TotalDocumento => TotalDivisa ?? Total;

    /// <summary>
    /// Lo que se ha pagado por cuenta del cliente y se le pide aquí. Está en el total, que es lo que debe, pero no en la base ni en lo que se declara.
    /// </summary>
    public IReadOnlyList<SuplidoFactura> Suplidos => _suplidos.OrderBy(s => s.Orden).ToList();

    /// <summary>Lo que suman, en euros.</summary>
    public decimal TotalSuplidos { get; private set; }

    public decimal? SuplidosDivisa { get; private set; }

    /// <summary>Pone las líneas y suma la factura.</summary>
    private void PonerLineas(IReadOnlyList<NuevaLinea> lineas, IReadOnlyList<NuevoSuplido>? suplidos = null)
    {
        var moneda = Moneda;
        foreach (var datos in lineas)
        {
            _lineas.Add(new LineaFactura(EmpresaId, _lineas.Count + 1, datos, moneda));
        }

        foreach (var suplido in suplidos ?? [])
        {
            _suplidos.Add(new SuplidoFactura(EmpresaId, _suplidos.Count + 1, suplido, moneda));
        }

        PreciosConIvaIncluido = lineas.Any(l => l.PreciosConIvaIncluido);
        Sumar();
    }

    private void Sumar()
    {
        var moneda = Moneda;
        BaseImponible = Redondeo.Dos(_lineas.Sum(l => l.Base));
        CuotaIva = Redondeo.Dos(_lineas.Sum(l => l.CuotaIva));
        RecargoTotal = Redondeo.Dos(_lineas.Sum(l => l.CuotaRecargo));
        RecargoEquivalencia = RecargoTotal != 0m;
        RetencionIrpf = Redondeo.Dos(BaseImponible * PorcentajeIrpf / 100m);
        TotalSuplidos = _suplidos.Sum(s => s.Importe);
        Total = Redondeo.Dos(BaseImponible + CuotaIva + RecargoTotal - RetencionIrpf + TotalSuplidos);
        if (!moneda.EsEuro)
        {
            BaseDivisa = Redondeo.Dos(_lineas.Sum(l => l.BaseDocumento));
            CuotaIvaDivisa = Redondeo.Dos(_lineas.Sum(l => l.CuotaIvaDocumento));
            RecargoDivisa = Redondeo.Dos(_lineas.Sum(l => l.CuotaRecargoDocumento));
            RetencionDivisa = Redondeo.Dos(BaseDivisa.Value * PorcentajeIrpf / 100m);
            SuplidosDivisa = _suplidos.Sum(s => s.ImporteDocumento);
            TotalDivisa = Redondeo.Dos(BaseDivisa.Value + CuotaIvaDivisa.Value + RecargoDivisa.Value - RetencionDivisa.Value + SuplidosDivisa.Value);
        }
    }

    /// <summary>Pone los vencimientos, en la moneda de la factura. Si no es el euro, el último se queda con los céntimos que falten para sumar lo mismo en euros.</summary>
    /// <param name="quedan">Lo que han de sumar en euros y en la moneda de la factura.</param>
    private void PonerVencimientos(IReadOnlyList<(int Numero, DateOnly Fecha, decimal Importe)> plazos, (decimal Euros, decimal Documento) quedan)
    {
        var asignado = 0m;
        for (var i = 0; i < plazos.Count; i++)
        {
            var (numero, fecha, importe) = plazos[i];
            if (TotalDivisa is null)
            {
                _vencimientos.Add(new VencimientoFactura(EmpresaId, numero, fecha, importe));
                continue;
            }

            var euros = i == plazos.Count - 1 || quedan.Documento == 0m ? quedan.Euros - asignado : Redondeo.Dos(quedan.Euros * importe / quedan.Documento);
            asignado += euros;
            _vencimientos.Add(new VencimientoFactura(EmpresaId, numero, fecha, euros, importe));
        }
    }

    // --- Estado y tipo ---
    public EstadoFactura Estado { get; private set; }
    public TipoFactura TipoFactura { get; private set; }
    public Guid? RectificaFacturaId { get; private set; }

    public const int LongitudMaximaMotivoRectificacion = 300;

    /// <summary>La explicación de por qué rectifica a otra, si hace falta más que la causa.</summary>
    public string? MotivoRectificacion { get; private set; }

    /// <summary>Por qué rectifica a otra. Null si no es una rectificativa o si es anterior a que se guardara.</summary>
    public CausaRectificacion? CausaRectificacion { get; private set; }

    /// <summary>La clave con la que se declara si es una rectificativa.</summary>
    public TipoRectificativa? TipoRectificativa { get; private set; }

    /// <summary>Si es una rectificativa, si lleva la factura entera como debe quedar o solo lo que cambia.</summary>
    public MetodoRectificacion? MetodoRectificacion { get; private set; }

    /// <summary>Las facturas que corrige, como estaban entonces. Vacía si no es una rectificativa.</summary>
    public IReadOnlyList<FacturaRectificada> Rectificadas { get; private set; } = [];

    /// <summary>
    /// Si es una rectificativa que quita mercancía, si volvió al almacén. Null si no quita ninguna o si es anterior a que se guardara (volvía siempre).
    /// </summary>
    public bool? VuelveMercancia { get; private set; }

    public void AnotarSiVuelveMercancia(bool vuelve) => VuelveMercancia = vuelve;

    /// <summary>La devolución que abona, y su número. La mercancía entró con ella. Null si no abona ninguna.</summary>
    public Guid? DevolucionVentaId { get; private set; }

    public string? DevolucionVentaNumero { get; private set; }

    internal void AnotarDevolucion(DevolucionVenta devolucion) => (DevolucionVentaId, DevolucionVentaNumero) = (devolucion.Id, devolucion.NumeroCompleto);

    /// <summary>La factura cuyo lugar ocupa: en las ventas y en los impuestos cuenta solo por la diferencia con ella.</summary>
    public Guid? SustituyeA => MetodoRectificacion == Dominio.MetodoRectificacion.Sustitucion ? RectificaFacturaId : null;

    /// <summary>Recupera el IVA de lo que el cliente no paga, o lo vuelve a repercutir. No cambia la venta: no toca las existencias, las comisiones ni las ventas.</summary>
    public bool EsDeImpago => TipoRectificativa is Dominio.TipoRectificativa.R2 or Dominio.TipoRectificativa.R3;

    /// <summary>La rectificativa con la que se recuperó el IVA que esta vuelve a repercutir. Null si no es eso.</summary>
    public Guid? VuelveARepercutirId { get; private set; }

    /// <summary>Lo que se ha hecho para cobrarla: hace falta para recuperar su IVA. Null si no se ha anotado nada.</summary>
    public SeguimientoImpago? Impago { get; private set; }

    /// <summary>Cuándo se le comunicó a Hacienda esta rectificativa por impago. Null si no se ha hecho.</summary>
    public ComunicacionAeat? ComunicacionAeat { get; private set; }

    /// <summary>La clave con la que se declara: F1, F2 (simplificada) o de R1 a R5.</summary>
    public string CodigoTipo => TipoRectificativa?.ToString() ?? (EsCanje ? Verifactu.TipoCanje : Verifactu.TipoCodigo(TipoFactura));

    /// <summary>
    /// Se hizo a cambio de uno o varios tickets, para quien necesita una factura completa. No es otra venta: la venta, su IVA, sus cobros y su mercancía siguen
    /// siendo los de los tickets.
    /// </summary>
    public bool EsCanje { get; private set; }

    /// <summary>Los tickets a cambio de los que se hizo, y las rectificativas que ya los corregían.</summary>
    public IReadOnlyList<TicketCanjeado> Canjeados { get; private set; } = [];

    /// <summary>De un ticket, o de una rectificativa que lo corrige, la factura por la que se cambió. Null si no se ha cambiado.</summary>
    public Guid? CanjeadaEnId { get; private set; }

    public string? CanjeadaEnNumero { get; private set; }

    /// <summary>Anota la factura por la que se cambia este ticket.</summary>
    public Resultado CambiarPor(Factura factura)
    {
        ArgumentNullException.ThrowIfNull(factura);
        if (ReglasCanje.SePuedeCanjear(this) is { } no)
        {
            return Resultado.Fallo(no);
        }

        (CanjeadaEnId, CanjeadaEnNumero) = (factura.Id, factura.NumeroCompleto);
        return Resultado.Ok();
    }

    /// <summary>Se ha anulado la factura por la que se cambió: se puede volver a cambiar por otra.</summary>
    public void DeshacerCanje() => (CanjeadaEnId, CanjeadaEnNumero) = (null, null);

    /// <summary>Lo que suma, en euros.</summary>
    public ImportesFactura Importes => new(BaseImponible, CuotaIva, RecargoTotal, RetencionIrpf, Total) { Suplidos = TotalSuplidos };

    /// <summary>Lo que suma en su moneda. Null si es el euro.</summary>
    public ImportesFactura? ImportesDivisa => Moneda.EsEuro ? null
        : new ImportesFactura(BaseDivisa ?? 0m, CuotaIvaDivisa ?? 0m, RecargoDivisa ?? 0m, RetencionDivisa ?? 0m, TotalDocumento) { Suplidos = SuplidosDivisa ?? 0m };

    public DateTimeOffset CreadoEn { get; private set; }

    // --- Campos VeriFactu/SII ---
    public string? Huella { get; private set; }
    public string? HuellaAnterior { get; private set; }
    public string? TipoOperacion { get; private set; }

    /// <summary>Cómo facturaba la empresa al expedirla: decide el código QR que lleva, también si se reimprime después de cambiar. Null en las anteriores a que se guardara.</summary>
    public ModalidadFacturacion? ModalidadRegistro { get; private set; }

    /// <summary>Su registro se remite al servicio de pruebas de la AEAT: su código QR se comprueba allí.</summary>
    public bool RegistroDePruebas { get; private set; }

    /// <summary>
    /// El importe total que lleva su registro VeriFactu: la base con el IVA y el recargo que se declaran. La retención de IRPF no lo baja, porque es solo cómo se
    /// paga. Null en los registros anteriores a que se guardara, que llevan el total de la factura.
    /// </summary>
    public decimal? ImporteRegistrado { get; private set; }

    /// <summary>La cuota total que lleva su registro VeriFactu: el IVA y el recargo. Null en los anteriores a que se guardara, que llevan solo el IVA.</summary>
    public decimal? CuotaRegistrada { get; private set; }

    /// <summary>Instante de generación del registro VeriFactu, parte de la huella.</summary>
    public DateTimeOffset? FechaHoraGenRegistro { get; private set; }

    /// <summary>
    /// Minutos de diferencia con UTC del reloj de la empresa al generar el registro. La huella se calcula con la hora y el huso escritos,
    /// así que hay que conservarlo para volver a escribirlos igual. Los registros anteriores a guardarlo iban en UTC.
    /// </summary>
    public int HusoGenRegistro { get; private set; }

    /// <summary>La fecha y la hora del registro de alta tal como se declaran, con su huso.</summary>
    public DateTimeOffset? GeneracionRegistro => FechaHoraGenRegistro?.ToOffset(TimeSpan.FromMinutes(HusoGenRegistro));

    /// <summary>Motivo de la anulación (obligatorio al anular). Nulo si la factura no está anulada.</summary>
    public string? MotivoAnulacion { get; private set; }

    /// <summary>Huella del registro de anulación VeriFactu (encadenada). Nula si no se ha anulado.</summary>
    public string? HuellaAnulacion { get; private set; }

    /// <summary>
    /// Huella del registro que precede al de anulación en la cadena de la empresa (el «registro anterior»
    /// del registro de anulación). Nula si no se ha anulado, si la anulación fue el primer registro o si se
    /// anuló antes de guardarse este dato.
    /// </summary>
    public string? HuellaAnteriorAnulacion { get; private set; }

    /// <summary>Instante del registro de anulación.</summary>
    public DateTimeOffset? FechaHoraAnulacion { get; private set; }

    /// <summary>Lo mismo que <see cref="HusoGenRegistro"/>, del registro de anulación.</summary>
    public int HusoAnulacion { get; private set; }

    /// <summary>La fecha y la hora del registro de anulación tal como se declaran, con su huso.</summary>
    public DateTimeOffset? GeneracionAnulacion => FechaHoraAnulacion?.ToOffset(TimeSpan.FromMinutes(HusoAnulacion));

    public const int LongitudMaximaMotivoAnulacion = 300;

    /// <summary>Anota su registro de facturación de alta, que se genera una sola vez, al emitirla.</summary>
    public void Registrar(RegistroFacturacion alta)
    {
        ArgumentNullException.ThrowIfNull(alta);
        (Huella, HuellaAnterior, RegistroDePruebas) = (alta.Huella, alta.HuellaAnterior, alta.Entorno == EntornoAeat.Pruebas);
        (FechaHoraGenRegistro, HusoGenRegistro) = (alta.GeneradoEn, alta.Huso);
        (CuotaRegistrada, ImporteRegistrado, ModalidadRegistro) = (alta.CuotaTotal, alta.ImporteTotal, alta.Modalidad);
    }

    public IReadOnlyList<LineaFactura> Lineas => _lineas.OrderBy(l => l.Orden).ToList();

    /// <summary>Vencimientos (plazos de cobro) de la factura. Su suma es el total. Un único vencimiento = pago en un plazo.</summary>
    public IReadOnlyList<VencimientoFactura> Vencimientos => _vencimientos.AsReadOnly();

    /// <summary>
    /// Genera los vencimientos repartiendo el total de la factura según la forma de pago (días al primer
    /// plazo, número de plazos y días entre plazos) y los días de pago del cliente (cada plazo se mueve al
    /// siguiente de esos días). Se llama tras emitir, con el total ya calculado; deja también
    /// <see cref="FechaVencimiento"/> en la fecha del último plazo.
    /// </summary>
    public void GenerarVencimientos(bool generaVencimiento, int diasPrimerPlazo, int numeroPlazos, int diasEntrePlazos, IReadOnlyCollection<int>? diasPago,
        bool finDeMes = false, IReadOnlyList<TramoVencimiento>? tramos = null)
    {
        _vencimientos.Clear();
        var calc = CalendarioVencimientos.CalcularConDiasPago(TotalDocumento, FechaEmision, generaVencimiento, diasPrimerPlazo, numeroPlazos, diasEntrePlazos, diasPago, finDeMes, tramos);
        PonerVencimientos(calc.Select((v, i) => (i + 1, v.Fecha, v.Importe)).ToList(), (Total, TotalDocumento));
        FechaVencimiento = _vencimientos[^1].Fecha;
    }

    public const int VencimientosMaximos = 60;

    /// <summary>
    /// Cambia cuándo se cobra una factura ya emitida: otras fechas, otros importes, más o menos plazos. Entre todos suman lo mismo que ella.
    /// Los que ya se han mandado al banco (<paramref name="enRemesa"/>, por su número) se quedan como están.
    /// </summary>
    public Resultado CambiarVencimientos(IReadOnlyList<NuevoVencimiento> plazos, IReadOnlyCollection<int> enRemesa)
    {
        ArgumentNullException.ThrowIfNull(plazos);
        ArgumentNullException.ThrowIfNull(enRemesa);
        var nuevos = plazos.Select(p => p with { Importe = Redondeo.Dos(p.Importe) }).OrderBy(p => p.Fecha).ThenBy(p => p.Importe).ToList();
        var antes = _vencimientos.Count > 0 ? _vencimientos.Select(v => new NuevoVencimiento(v.Fecha, v.ImporteDocumento)) : [new NuevoVencimiento(FechaVencimiento, TotalDocumento)];
        if (nuevos.SequenceEqual(antes.OrderBy(p => p.Fecha).ThenBy(p => p.Importe)))
        {
            return Resultado.Ok();
        }

        if (Estado != EstadoFactura.Emitida)
        {
            return Resultado.Fallo(YaNoCambia());
        }

        if (nuevos.Count == 0)
        {
            return Resultado.Fallo(Error.Validacion("factura.sin_vencimientos", "La factura necesita al menos un vencimiento."));
        }

        if (nuevos.Count > VencimientosMaximos)
        {
            return Resultado.Fallo(Error.Validacion("factura.demasiados_vencimientos", $"Una factura no puede tener más de {VencimientosMaximos} vencimientos."));
        }

        if (nuevos[0].Fecha < FechaEmision)
        {
            return Resultado.Fallo(Error.Validacion("factura.vencimiento", $"El vencimiento del {nuevos[0].Fecha:dd/MM/yyyy} es anterior a la factura, del {FechaEmision:dd/MM/yyyy}."));
        }

        if (TotalDocumento != 0m && nuevos.Exists(p => Math.Sign(p.Importe) != Math.Sign(TotalDocumento)))
        {
            return Resultado.Fallo(Error.Validacion("factura.vencimiento_sin_importe", "Cada vencimiento necesita su importe."));
        }

        var suma = nuevos.Sum(p => p.Importe);
        if (suma != TotalDocumento)
        {
            return Resultado.Fallo(Error.Validacion("factura.vencimientos_no_suman",
                $"Los vencimientos suman {Moneda.Formatear(suma)} y la factura es de {Moneda.Formatear(TotalDocumento)}."));
        }

        // Los que van en una remesa o en un pagaré conservan su número, que es por el que se les busca; los demás se numeran por fecha con los que quedan libres.
        var quietos = _vencimientos.Where(v => enRemesa.Contains(v.Numero)).ToList();
        var libres = nuevos.ToList();
        foreach (var quieto in quietos)
        {
            if (!libres.Remove(new NuevoVencimiento(quieto.Fecha, quieto.ImporteDocumento)))
            {
                return Resultado.Fallo(Error.Conflicto("factura.vencimiento_en_remesa",
                    $"El vencimiento del {quieto.Fecha:dd/MM/yyyy} ({Moneda.Formatear(quieto.ImporteDocumento)}) está en una remesa o documentado en un pagaré, un cheque o una letra. Anula antes la remesa o el documento, o registra su devolución."));
            }
        }

        _vencimientos.RemoveAll(v => !quietos.Contains(v));
        var numeros = Enumerable.Range(1, nuevos.Count + quietos.Count).Where(n => !quietos.Exists(q => q.Numero == n));
        PonerVencimientos(libres.Zip(numeros, (plazo, numero) => (numero, plazo.Fecha, plazo.Importe)).ToList(),
            (Total - quietos.Sum(v => v.Importe), TotalDocumento - quietos.Sum(v => v.ImporteDocumento)));

        FechaVencimiento = nuevos[^1].Fecha;
        return Resultado.Ok();
    }

    /// <summary>
    /// Vencimientos de una rectificativa por sustitución: los mismos plazos que la factura que sustituye,
    /// con su total repartido en la misma proporción (el último plazo absorbe el redondeo). Un plazo ya
    /// vencido pasa a la fecha de la rectificativa. Sin plazos que copiar, o si el total no es positivo,
    /// queda un único vencimiento en la fecha de emisión.
    /// </summary>
    public void GenerarVencimientosComo(IReadOnlyList<VencimientoFactura> plazosOriginal, decimal totalOriginal)
    {
        ArgumentNullException.ThrowIfNull(plazosOriginal);
        _vencimientos.Clear();
        var plazos = plazosOriginal.OrderBy(v => v.Numero).ToList();
        if (plazos.Count == 0 || totalOriginal <= 0m || Total <= 0m)
        {
            PonerVencimientos([(1, FechaEmision, TotalDocumento)], (Total, TotalDocumento));
        }
        else
        {
            var (asignado, nuevos) = (0m, new List<(int Numero, DateOnly Fecha, decimal Importe)>());
            for (var i = 0; i < plazos.Count; i++)
            {
                var importe = i == plazos.Count - 1
                    ? TotalDocumento - asignado
                    : Redondeo.Dos(TotalDocumento * plazos[i].Importe / totalOriginal);
                asignado += importe;
                var fecha = plazos[i].Fecha < FechaEmision ? FechaEmision : plazos[i].Fecha;
                nuevos.Add((i + 1, fecha, importe));
            }

            PonerVencimientos(nuevos, (Total, TotalDocumento));
        }

        FechaVencimiento = _vencimientos[^1].Fecha;
    }

    /// <summary>
    /// Emite una factura ordinaria, calculando sus importes (IVA por línea + retención de IRPF) y
    /// congelando los datos. El número debe haberse asignado antes de forma atómica y correlativa.
    /// </summary>
    public static Resultado<Factura> Emitir(
        Guid empresaId,
        NumeroFactura numero,
        DateOnly fechaEmision,
        DateOnly fechaOperacion,
        ClienteFacturado cliente,
        IReadOnlyList<NuevaLinea> lineas,
        decimal porcentajeIrpf,
        IReloj reloj,
        DateOnly? fechaVencimiento = null,
        bool entregaIntracomunitaria = false,
        MonedaDocumento? moneda = null,
        Guid? id = null,
        IReadOnlyList<NuevoSuplido>? suplidos = null)
    {
        ArgumentNullException.ThrowIfNull(numero);
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(reloj);

        if (lineas.Count == 0)
        {
            return Resultado.Fallo<Factura>(Error.Validacion("factura.sin_lineas", "La factura debe tener al menos una línea."));
        }

        if (fechaOperacion > fechaEmision)
        {
            return Resultado.Fallo<Factura>(Error.Validacion("factura.fechas", "La fecha de operación no puede ser posterior a la de emisión."));
        }

        if (fechaVencimiento is not null && fechaVencimiento < fechaEmision)
        {
            return Resultado.Fallo<Factura>(Error.Validacion("factura.vencimiento", "El vencimiento no puede ser anterior a la emisión."));
        }

        if (porcentajeIrpf is < 0 or > IrpfMaximo)
        {
            return Resultado.Fallo<Factura>(Error.Validacion("factura.irpf_invalido", "El porcentaje de IRPF no es válido."));
        }

        foreach (var linea in lineas)
        {
            var error = ValidarLinea(linea);
            if (error is not null)
            {
                return Resultado.Fallo<Factura>(error);
            }
        }

        if (suplidos?.Select(s => s.Comprobar()).FirstOrDefault(e => e is not null) is { } noValeSuplido)
        {
            return Resultado.Fallo<Factura>(noValeSuplido);
        }

        var factura = new Factura(id ?? Guid.NewGuid(), empresaId, numero, fechaEmision, fechaOperacion, fechaVencimiento ?? fechaEmision, cliente, porcentajeIrpf, reloj.AhoraUtc, moneda)
        {
            FechaDevengo = DevengoIva.Fecha(fechaEmision, fechaOperacion, entregaIntracomunitaria),
        };
        factura.PonerLineas(lineas, suplidos);

        factura.RegistrarEvento(new FacturaEmitida(factura.Id, empresaId, factura.NumeroCompleto, factura.Total, reloj.AhoraUtc));
        return Resultado.Ok(factura);
    }

    /// <summary>
    /// Emite una <b>factura simplificada</b> (ticket): igual que una ordinaria pero sin retención de
    /// IRPF, admitiendo un destinatario sin identificar y con el tope de importe
    /// <see cref="TicketImporteMaximo"/>. Comparte el cálculo de importes y el congelado de datos.
    /// </summary>
    /// <param name="id">El suyo, si ya lo trae. Null = uno nuevo.</param>
    /// <param name="soloCalcular">Para saber lo que suma antes de emitirlo: puede pasar del tope.</param>
    public static Resultado<Factura> EmitirSimplificada(
        Guid empresaId,
        NumeroFactura numero,
        DateOnly fecha,
        ClienteFacturado cliente,
        IReadOnlyList<NuevaLinea> lineas,
        IReloj reloj,
        Guid? id = null,
        bool soloCalcular = false)
    {
        ArgumentNullException.ThrowIfNull(numero);
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(reloj);

        if (lineas.Count == 0)
        {
            return Resultado.Fallo<Factura>(Error.Validacion("factura.sin_lineas", "El ticket debe tener al menos una línea."));
        }

        foreach (var linea in lineas)
        {
            var error = ValidarLinea(linea);
            if (error is not null)
            {
                return Resultado.Fallo<Factura>(error);
            }
        }

        var factura = new Factura(id ?? Guid.NewGuid(), empresaId, numero, fecha, fecha, fecha, cliente, 0m, reloj.AhoraUtc)
        {
            TipoFactura = TipoFactura.Simplificada,
        };
        factura.PonerLineas(lineas);

        if (!soloCalcular && factura.Total > TicketImporteMaximo)
        {
            return Resultado.Fallo<Factura>(Error.Validacion(
                "ticket.importe_excedido",
                $"Un ticket (factura simplificada) no puede superar {TicketImporteMaximo:0} €. Emite una factura ordinaria."));
        }

        factura.RegistrarEvento(new FacturaEmitida(factura.Id, empresaId, factura.NumeroCompleto, factura.Total, reloj.AhoraUtc));
        return Resultado.Ok(factura);
    }

    /// <summary>
    /// Emite la <b>factura completa</b> que se da a cambio de uno o varios tickets (clave F3). Lleva sus líneas tal cual, con los mismos importes al céntimo, y las de las
    /// rectificativas que ya los corrigen. La operación y el impuesto son los de los tickets, que se han de anotar aparte con <see cref="CambiarPor"/>.
    /// </summary>
    /// <param name="cliente">Quien la pide. Ha de llevar su NIF.</param>
    /// <param name="tickets">En el orden en que van en ella.</param>
    public static Resultado<Factura> EmitirCanje(Guid empresaId, NumeroFactura numero, DateOnly fechaEmision, ClienteFacturado cliente, IReadOnlyList<Factura> tickets, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(numero);
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(tickets);
        ArgumentNullException.ThrowIfNull(reloj);
        if (ReglasCanje.SePuedenCanjear(tickets) is { } noSePuede)
        {
            return Resultado.Fallo<Factura>(noSePuede);
        }

        if (string.IsNullOrWhiteSpace(cliente.Nif))
        {
            return Resultado.Fallo<Factura>(Error.Validacion("canje.sin_nif", $"La factura requiere el NIF de {cliente.Nombre}: indícalo en su ficha."));
        }

        if (tickets.MaxBy(t => t.FechaEmision) is { } ultimo && fechaEmision < ultimo.FechaEmision)
        {
            return Resultado.Fallo<Factura>(Error.Validacion("canje.fecha", $"La factura no puede ser anterior al ticket {ultimo.NumeroCompleto}, del {ultimo.FechaEmision:dd/MM/yyyy}."));
        }

        var vence = tickets.Max(t => t.FechaVencimiento);
        var factura = new Factura(Guid.NewGuid(), empresaId, numero, fechaEmision, tickets.Max(t => t.FechaOperacion), vence > fechaEmision ? vence : fechaEmision, cliente, 0m, reloj.AhoraUtc)
        {
            FechaDevengo = tickets.Max(t => t.FechaDevengo),
            EsCanje = true,
            Canjeados = tickets.Select(TicketCanjeado.De).ToList(),
            PreciosConIvaIncluido = tickets.Any(t => t.PreciosConIvaIncluido),
        };
        foreach (var (ticket, linea) in tickets.SelectMany(t => t.Lineas.Select(l => (t, l))))
        {
            factura._lineas.Add(linea.EnCanje(factura._lineas.Count + 1, ticket.Id));
        }

        factura.Sumar();
        var formas = tickets.Select(t => t.FormaPagoNombre).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        factura.EstablecerFormaPago(tickets.Select(t => t.FormaPagoId).Distinct().ToList() is [{ } una] ? una : null, formas.Count == 0 ? null : string.Join(", ", formas));
        factura.RegistrarEvento(new FacturaEmitida(factura.Id, empresaId, factura.NumeroCompleto, factura.Total, reloj.AhoraUtc));
        return Resultado.Ok(factura);
    }

    /// <summary>
    /// Emite una <b>factura rectificativa</b> por sustitución: lleva la factura entera como debe quedar y guarda lo que sumaba la
    /// original, porque ha de decir en cuánto la corrige. Calcula sus importes como una factura ordinaria. La operación es la de la original,
    /// con su fecha; el impuesto que cambia, del periodo en que se rectifica.
    /// La factura original debe marcarse aparte con <see cref="MarcarRectificada"/> (invariante F6).
    /// </summary>
    public static Resultado<Factura> EmitirRectificativa(
        Guid empresaId,
        NumeroFactura numero,
        DateOnly fechaEmision,
        ClienteFacturado cliente,
        IReadOnlyList<NuevaLinea> lineas,
        decimal porcentajeIrpf,
        Factura original,
        DatosRectificacion datos,
        IReloj reloj,
        IReadOnlyList<NuevoSuplido>? suplidos = null)
    {
        ArgumentNullException.ThrowIfNull(numero);
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(original);
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);

        var deTicket = ReglasRectificacion.EsDeTicket(original);
        if ((ReglasRectificacion.Comprobar(datos, deTicket) ?? FechaAnterior(fechaEmision, original)) is { } noValen)
        {
            return Resultado.Fallo<Factura>(noValen);
        }

        if (lineas.Count == 0)
        {
            return Resultado.Fallo<Factura>(Error.Validacion("factura.sin_lineas", "La factura debe tener al menos una línea."));
        }

        if (porcentajeIrpf is < 0 or > IrpfMaximo)
        {
            return Resultado.Fallo<Factura>(Error.Validacion("factura.irpf_invalido", "El porcentaje de IRPF no es válido."));
        }

        foreach (var linea in lineas)
        {
            var error = ValidarLinea(linea);
            if (error is not null)
            {
                return Resultado.Fallo<Factura>(error);
            }
        }

        if (suplidos?.Select(s => s.Comprobar()).FirstOrDefault(e => e is not null) is { } noValeSuplido)
        {
            return Resultado.Fallo<Factura>(noValeSuplido);
        }

        var factura = new Factura(Guid.NewGuid(), empresaId, numero, fechaEmision, original.FechaOperacion, fechaEmision, cliente, porcentajeIrpf, reloj.AhoraUtc, original.Moneda)
        {
            FechaDevengo = fechaEmision,
            TipoFactura = TipoFactura.Rectificativa,
            RectificaFacturaId = original.Id,
            MotivoRectificacion = string.IsNullOrWhiteSpace(datos.Motivo) ? null : datos.Motivo.Trim(),
            CausaRectificacion = datos.Causa,
            TipoRectificativa = datos.Tipo ?? ReglasRectificacion.TipoDe(datos.Causa, deTicket),
            MetodoRectificacion = Dominio.MetodoRectificacion.Sustitucion,
            Rectificadas = [FacturaRectificada.De(original)],
            PeriodoDesde = original.PeriodoDesde,
            PeriodoHasta = original.PeriodoHasta,
        };
        factura.PonerLineas(lineas, suplidos);

        // Lo que se cobró de menos por un error de hecho es impuesto del periodo de la original, no del de hoy (LIVA art. 89.Cinco).
        if (!ReglasRectificacion.ModificaLaBase(datos.Causa) && factura.CuotaIva + factura.RecargoTotal > original.CuotaIva + original.RecargoTotal)
        {
            factura.FechaDevengo = original.FechaDevengo;
        }

        factura.RegistrarEvento(new FacturaEmitida(factura.Id, empresaId, factura.NumeroCompleto, factura.Total, reloj.AhoraUtc));
        return Resultado.Ok(factura);
    }

    /// <summary>
    /// Emite la rectificativa con la que se recupera el IVA de lo que el cliente no ha pagado de una o varias facturas (LIVA art. 80, apartados Tres y Cuatro).
    /// Baja la base y la cuota de lo que debe; ni la venta ni lo que él debe de ella cambian.
    /// </summary>
    /// <param name="creditos">De cada factura, lo que se debe, de la más antigua a la más reciente.</param>
    /// <param name="porConcurso">Porque el cliente está en concurso. Si no, porque es incobrable.</param>
    public static Resultado<Factura> EmitirPorImpago(
        Guid empresaId, NumeroFactura numero, DateOnly fechaEmision, ClienteFacturado cliente, IReadOnlyList<CreditoImpagado> creditos, bool porConcurso, string? motivo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(creditos);
        if (creditos.Any(c => c.Credito <= 0m) || creditos.Count == 0)
        {
            return Resultado.Fallo<Factura>(Error.Validacion("impago.sin_importe", "Sin IVA pendiente de cobro recuperable."));
        }

        var facturas = creditos.Select(c => c.Factura).ToList();
        var lineas = new List<NuevaLinea>();
        foreach (var credito in creditos)
        {
            var suyas = credito.Lineas();
            const decimal Centimos = 0.05m;
            var conIva = credito.Factura.Bases().Where(b => b.ConIva).Sum(b => b.Base);
            if (suyas.Count == 0 || credito.Factura.BaseRecuperada - suyas.Sum(l => l.Cantidad * l.PrecioUnitario) > conIva + Centimos)
            {
                return Resultado.Fallo<Factura>(Error.Conflicto("impago.ya_recuperado", $"De la {credito.Factura.Factura.NumeroCompleto} no queda IVA por recuperar."));
            }

            lineas.AddRange(suyas);
        }

        return DeImpago(empresaId, numero, fechaEmision, cliente, facturas, lineas, porConcurso ? Dominio.CausaRectificacion.Concurso : Dominio.CausaRectificacion.Impago, motivo, null,
            creditos.ToDictionary(c => c.Factura.Factura.Id, c => c.Credito), reloj);
    }

    /// <summary>
    /// Emite la que vuelve a repercutir el IVA que se recuperó con otra: se ha llegado a un acuerdo con el cliente, se ha desistido de cobrarle, ha pagado siendo
    /// un particular o su concurso se ha concluido sin que haga falta (LIVA art. 80.Tres y 80.Cuatro.C).
    /// </summary>
    /// <param name="facturas">Las que corregía, como están hoy.</param>
    /// <param name="cobrado">Lo que ha pagado, con el IVA. Null = se vuelve a repercutir todo.</param>
    public static Resultado<Factura> EmitirDeNuevo(
        Guid empresaId, NumeroFactura numero, DateOnly fechaEmision, Factura recuperacion, IReadOnlyList<FacturaVigente> facturas, decimal? cobrado, string? motivo, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(recuperacion);
        ArgumentNullException.ThrowIfNull(facturas);
        if (!recuperacion.EsDeImpago || recuperacion.VuelveARepercutirId is not null || recuperacion.Estado != EstadoFactura.Emitida)
        {
            return Resultado.Fallo<Factura>(Error.Conflicto("impago.no_recuperado", $"Con la {recuperacion.NumeroCompleto} no se ha recuperado el IVA de ningún impago."));
        }

        if (cobrado is <= 0m)
        {
            return Resultado.Fallo<Factura>(Error.Validacion("impago.cobrado", "El importe pagado por el cliente debe ser mayor que cero."));
        }

        var queda = recuperacion.LoQueQuedaRecuperado(facturas);
        var credito = queda.Sum(q => q.Credito);
        if (queda.Count == 0 || credito <= 0m)
        {
            return Resultado.Fallo<Factura>(Error.Conflicto("impago.ya_repercutido", $"El IVA recuperado con la {recuperacion.NumeroCompleto} ya se ha repercutido de nuevo."));
        }

        var parte = cobrado is { } c ? Math.Min(1m, c / credito) : 1m;
        var lineas = queda.SelectMany(q => q.Bases.Select(b => CreditoImpagado.Linea(q.Factura, b, Redondeo.Dos(b.Base * parte)))).Where(l => l.Cantidad != 0m).ToList();
        if (lineas.Count == 0)
        {
            return Resultado.Fallo<Factura>(Error.Validacion("impago.cobrado", "El importe pagado por el cliente no alcanza un céntimo de IVA."));
        }

        var cliente = new ClienteFacturado(recuperacion.ClienteId, recuperacion.ClienteNombre, recuperacion.ClienteNif, recuperacion.ClienteCalle, recuperacion.ClienteCodigoPostal,
            recuperacion.ClientePoblacion, recuperacion.ClienteProvincia, recuperacion.Pais, recuperacion.ActividadNegocioId);
        return DeImpago(empresaId, numero, fechaEmision, cliente, facturas, lineas, recuperacion.CausaRectificacion!.Value, motivo, recuperacion,
            queda.ToDictionary(q => q.Factura.Id, q => -Redondeo.Dos(q.Credito * parte)), reloj);
    }

    /// <summary>De una rectificativa por impago, lo que no se ha vuelto a repercutir: por factura y por tipo de IVA.</summary>
    /// <param name="facturas">Las que corrige, como están hoy.</param>
    internal IReadOnlyList<RecuperadoDeFactura> LoQueQuedaRecuperado(IReadOnlyList<FacturaVigente> facturas)
    {
        var devueltas = facturas.SelectMany(f => f.DeImpago).Where(r => r.VuelveARepercutirId == Id).DistinctBy(r => r.Id).ToList();
        return facturas.Select(f =>
        {
            var suya = f.Factura.Id;
            var bases = devueltas.Prepend(this).SelectMany(r => r.Lineas).Where(l => l.RectificaFacturaId == suya)
                .GroupBy(l => (l.CodigoIva, l.PorcentajeIva, l.PorcentajeRecargo))
                .Select(g => new BaseDeIva(g.Key.CodigoIva, g.Key.PorcentajeIva, g.Key.PorcentajeRecargo, -g.Sum(l => l.BaseDocumento))).Where(b => b.Base > 0m).ToList();
            return new RecuperadoDeFactura(f.Factura, devueltas.Prepend(this).Sum(r => r.Rectificadas.FirstOrDefault(x => x.Id == suya)?.Credito ?? 0m), bases);
        }).Where(q => q.Bases.Count > 0).ToList();
    }

    private static Resultado<Factura> DeImpago(Guid empresaId, NumeroFactura numero, DateOnly fechaEmision, ClienteFacturado cliente, IReadOnlyList<FacturaVigente> facturas, List<NuevaLinea> lineas,
        CausaRectificacion causa, string? motivo, Factura? recuperacion, Dictionary<Guid, decimal> creditos, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(numero);
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(reloj);
        var corrige = facturas.Select(f => f.Factura).ToList();
        if ((corrige.Select(ReglasRectificacion.SePuedeCorregir).FirstOrDefault(e => e is not null) ?? ReglasRectificacion.MotivoLargo(motivo)
            ?? (recuperacion is null ? corrige : [.. corrige, recuperacion]).Select(f => FechaAnterior(fechaEmision, f)).FirstOrDefault(e => e is not null)) is { } noValen)
        {
            return Resultado.Fallo<Factura>(noValen);
        }

        var ultima = corrige[^1];
        if (corrige.Any(f => f.ClienteId is null || f.ClienteId != ultima.ClienteId))
        {
            return Resultado.Fallo<Factura>(Error.Validacion("rectificativa.varios_clientes", "Una rectificativa solo puede corregir varias facturas si son del mismo cliente."));
        }

        if (corrige.Any(f => f.Divisa != ultima.Divisa || f.Cambio != ultima.Cambio))
        {
            return Resultado.Fallo<Factura>(Error.Validacion("rectificativa.varias_monedas", "Las facturas están en monedas o con cambios distintos: corrígelas por separado."));
        }

        if (corrige.Exists(ReglasRectificacion.EsDeTicket))
        {
            return Resultado.Fallo<Factura>(Error.Validacion("impago.ticket", "Una factura simplificada no permite recuperar el IVA: no identifica al cliente."));
        }

        // Lo que se le retiene al pagar no lo ha retenido, y eso no cambia: va sin retención.
        var factura = new Factura(Guid.NewGuid(), empresaId, numero, fechaEmision, corrige.Max(f => f.FechaOperacion), fechaEmision, cliente, 0m, reloj.AhoraUtc, ultima.Moneda)
        {
            FechaDevengo = fechaEmision,
            TipoFactura = TipoFactura.Rectificativa,
            RectificaFacturaId = corrige.Count == 1 ? ultima.Id : null,
            MotivoRectificacion = string.IsNullOrWhiteSpace(motivo) ? null : motivo.Trim(),
            CausaRectificacion = causa,
            TipoRectificativa = ReglasRectificacion.TipoDe(causa, false),
            MetodoRectificacion = Dominio.MetodoRectificacion.Diferencias,
            VuelveARepercutirId = recuperacion?.Id,
        };
        factura.PonerLineas(lineas);
        factura.Rectificadas = RepartoRectificacion.Repartir(factura, facturas).Select(r => r with { Credito = creditos.GetValueOrDefault(r.Id) }).ToList();
        factura.RegistrarEvento(new FacturaEmitida(factura.Id, empresaId, factura.NumeroCompleto, factura.Total, reloj.AhoraUtc));
        return Resultado.Ok(factura);
    }

    /// <summary>Anota que se le ha reclamado el cobro al cliente.</summary>
    public Resultado<ReclamacionCobro> AnotarReclamacion(DateOnly fecha, MedioReclamacion medio, string? referencia, string? notas, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (Estado != EstadoFactura.Emitida || TipoFactura == TipoFactura.Rectificativa && MetodoRectificacion == Dominio.MetodoRectificacion.Diferencias)
        {
            return Resultado.Fallo<ReclamacionCobro>(Error.Conflicto("impago.no_reclamable", $"La {NumeroCompleto} no está pendiente de cobro."));
        }

        static string? Texto(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();
        var reclamacion = new ReclamacionCobro(Guid.NewGuid(), fecha, medio, Texto(referencia), Texto(notas));
        if (ReglasIvaImpagado.Comprobar(reclamacion, reloj.Hoy) is { } noVale)
        {
            return Resultado.Fallo<ReclamacionCobro>(noVale);
        }

        if (fecha < FechaEmision)
        {
            return Resultado.Fallo<ReclamacionCobro>(Error.Validacion("impago.fecha_reclamacion", "La reclamación no puede ser anterior a la factura."));
        }

        Impago = new SeguimientoImpago([.. (Impago?.Reclamaciones ?? []).Append(reclamacion).OrderBy(r => r.Fecha)], Impago?.Garantizado ?? 0m);
        return Resultado.Ok(reclamacion);
    }

    public Resultado QuitarReclamacion(Guid reclamacionId)
    {
        if (Impago is not { } hecho || !hecho.Reclamaciones.Any(r => r.Id == reclamacionId))
        {
            return Resultado.Fallo(Error.NoEncontrado("impago.reclamacion_no_encontrada", "La reclamación no existe."));
        }

        Impago = hecho with { Reclamaciones = hecho.Reclamaciones.Where(r => r.Id != reclamacionId).ToList() };
        return Resultado.Ok();
    }

    /// <summary>Dice qué parte de lo que se debe está avalada o asegurada, en su moneda.</summary>
    public Resultado EstablecerGarantizado(decimal importe)
    {
        if (importe < 0m || importe > Math.Max(0m, TotalDocumento))
        {
            return Resultado.Fallo(Error.Validacion("impago.garantizado", $"El importe garantizado debe estar entre 0 y el total de la factura ({Moneda.Formatear(Math.Max(0m, TotalDocumento))})."));
        }

        Impago = new SeguimientoImpago(Impago?.Reclamaciones ?? [], Redondeo.Dos(importe));
        return Resultado.Ok();
    }

    /// <summary>Anota que se le ha comunicado a Hacienda esta rectificativa por impago.</summary>
    public Resultado AnotarComunicacion(DateOnly? fecha, string? justificante, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(reloj);
        if (!EsDeImpago || VuelveARepercutirId is not null)
        {
            return Resultado.Fallo(Error.Conflicto("impago.no_recuperado", $"Con la {NumeroCompleto} no se ha recuperado el IVA de ningún impago."));
        }

        if (fecha is not { } dia)
        {
            ComunicacionAeat = null;
            return Resultado.Ok();
        }

        if (dia < FechaEmision || dia > reloj.Hoy)
        {
            return Resultado.Fallo(Error.Validacion("impago.fecha_comunicacion", "La fecha de la comunicación a la AEAT debe estar entre la de la rectificativa y hoy."));
        }

        var registro = string.IsNullOrWhiteSpace(justificante) ? null : justificante.Trim();
        if (registro?.Length > Dominio.ComunicacionAeat.LongitudMaximaJustificante)
        {
            return Resultado.Fallo(Error.Validacion("impago.justificante", $"El justificante admite hasta {Dominio.ComunicacionAeat.LongitudMaximaJustificante} caracteres."));
        }

        ComunicacionAeat = new ComunicacionAeat(dia, registro);
        return Resultado.Ok();
    }

    private static Error? FechaAnterior(DateOnly fechaEmision, Factura original) => fechaEmision >= original.FechaEmision ? null
        : Error.Validacion("rectificativa.fecha_anterior",
            $"La fecha de la rectificativa no puede ser anterior a la de la factura rectificada ({original.FechaEmision.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture)}).");

    /// <summary>
    /// Emite una <b>factura rectificativa por diferencias</b>: lleva solo lo que cambia, en negativo si baja, de una o de varias facturas del mismo cliente.
    /// Las corregidas siguen valiendo. La operación es la de la más reciente; el impuesto que cambia, del periodo en que se rectifica.
    /// </summary>
    /// <param name="lineas">Las diferencias, cada una con lo que corrige.</param>
    /// <param name="vigentes">Las facturas que corrige como están hoy, de la más antigua a la más reciente.</param>
    /// <param name="suplidos">Lo que cambian los suplidos, cada uno con el que corrige.</param>
    public static Resultado<Factura> EmitirPorDiferencias(
        Guid empresaId,
        NumeroFactura numero,
        DateOnly fechaEmision,
        ClienteFacturado cliente,
        IReadOnlyList<NuevaLinea> lineas,
        IReadOnlyList<FacturaVigente> vigentes,
        DatosRectificacion datos,
        IReloj reloj,
        IReadOnlyList<NuevoSuplido>? suplidos = null)
    {
        ArgumentNullException.ThrowIfNull(numero);
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(vigentes);
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(reloj);

        var corrige = vigentes.Select(f => f.Factura).ToList();
        if ((ReglasRectificacion.SePuedenCorregirJuntas(corrige) ?? ReglasRectificacion.Comprobar(datos, corrige.Count > 0 && ReglasRectificacion.EsDeTicket(corrige[0]))
            ?? corrige.Select(f => FechaAnterior(fechaEmision, f)).FirstOrDefault(e => e is not null)) is { } noValen)
        {
            return Resultado.Fallo<Factura>(noValen);
        }

        if (datos.Causa == Dominio.CausaRectificacion.ErrorDatosCliente)
        {
            return Resultado.Fallo<Factura>(Error.Validacion("rectificativa.datos_cliente", "Para corregir los datos del cliente, emite una rectificativa por sustitución con los datos correctos."));
        }

        var cambian = lineas.Where(l => l.Cantidad != 0m).ToList();
        var conSuplidos = (suplidos ?? []).Where(s => s.Importe != 0m).ToList();
        if (cambian.Count == 0 && conSuplidos.Count > 0)
        {
            // Lo que se declara de una factura es su base y su impuesto: una que no los cambia no se puede declarar.
            return Resultado.Fallo<Factura>(Error.Validacion("rectificativa.solo_suplidos",
                "Los suplidos no forman parte de la base ni llevan IVA. Si solo cambian ellos, emite la rectificativa por sustitución, con los importes correctos."));
        }

        if (cambian.Count == 0)
        {
            return Resultado.Fallo<Factura>(Error.Validacion("rectificativa.sin_cambios", "Sin cambios: indica los valores corregidos de cada línea."));
        }

        foreach (var linea in cambian)
        {
            // Una diferencia puede ir en negativo; lo demás, como en cualquier factura.
            if (ValidarLinea(linea with { Cantidad = Math.Abs(linea.Cantidad) }) is { } error)
            {
                return Resultado.Fallo<Factura>(error);
            }
        }

        if (conSuplidos.Select(s => s.Comprobar() ?? QuitaDeMas(s, vigentes)).FirstOrDefault(e => e is not null) is { } noValeSuplido)
        {
            return Resultado.Fallo<Factura>(noValeSuplido);
        }

        var ultima = corrige[^1];
        var factura = new Factura(Guid.NewGuid(), empresaId, numero, fechaEmision, corrige.Max(f => f.FechaOperacion), fechaEmision, cliente, ultima.PorcentajeIrpf, reloj.AhoraUtc, ultima.Moneda)
        {
            FechaDevengo = fechaEmision,
            TipoFactura = TipoFactura.Rectificativa,
            RectificaFacturaId = corrige.Count == 1 ? ultima.Id : null,
            MotivoRectificacion = string.IsNullOrWhiteSpace(datos.Motivo) ? null : datos.Motivo.Trim(),
            CausaRectificacion = datos.Causa,
            TipoRectificativa = datos.Tipo ?? ReglasRectificacion.TipoDe(datos.Causa, ReglasRectificacion.EsDeTicket(ultima)),
            MetodoRectificacion = Dominio.MetodoRectificacion.Diferencias,
        };
        factura.PonerLineas(cambian, conSuplidos);
        factura.Rectificadas = RepartoRectificacion.Repartir(factura, vigentes);
        (factura.PeriodoDesde, factura.PeriodoHasta) = vigentes is [var unica] ? (unica.Factura.PeriodoDesde, unica.Factura.PeriodoHasta) : (null, null);
        if (RepartoRectificacion.QuitaDeMas(factura, vigentes) is { } deMas)
        {
            return Resultado.Fallo<Factura>(deMas);
        }

        // Lo que se cobró de menos por un error de hecho es impuesto del periodo de la original, no del de hoy (LIVA art. 89.Cinco).
        if (!ReglasRectificacion.ModificaLaBase(datos.Causa) && factura.CuotaIva + factura.RecargoTotal > 0m)
        {
            if (corrige.DistinctBy(f => (f.FechaDevengo.Year, DevengoIva.Trimestre(f.FechaDevengo))).Count() > 1)
            {
                return Resultado.Fallo<Factura>(Error.Validacion("rectificativa.varios_periodos",
                    "El defecto de cuota por error se declara en el periodo de cada factura, y estas son de trimestres distintos: crea una rectificativa para cada trimestre."));
            }

            factura.FechaDevengo = ultima.FechaDevengo;
        }

        factura.RegistrarEvento(new FacturaEmitida(factura.Id, empresaId, factura.NumeroCompleto, factura.Total, reloj.AhoraUtc));
        return Resultado.Ok(factura);
    }

    /// <summary>Un suplido se puede bajar hasta dejarlo a cero.</summary>
    private static Error? QuitaDeMas(NuevoSuplido suplido, IReadOnlyList<FacturaVigente> vigentes)
    {
        var suyo = vigentes.FirstOrDefault(f => f.Factura.Id == suplido.Rectifica?.FacturaId)?.Suplidos.FirstOrDefault(s => s.Suplido.Id == suplido.Rectifica?.LineaId);
        return suyo is null ? Error.NoEncontrado("rectificativa.suplido_no_encontrado", $"«{suplido.Concepto}» no figura en ninguna de las facturas rectificadas.")
            : suyo.Importe + suplido.Importe < 0m ? Error.Validacion("cargo.valor_invalido", $"De «{suplido.Concepto}» solo quedan {vigentes[0].Factura.Moneda.Formatear(suyo.Importe)} facturados.")
            : null;
    }

    /// <summary>Marca esta factura como rectificada por otra. Solo una factura emitida puede rectificarse.</summary>
    public Resultado MarcarRectificada()
    {
        if (Estado != EstadoFactura.Emitida)
        {
            return Resultado.Fallo(Error.Conflicto("factura.no_rectificable", "Solo una factura emitida puede rectificarse."));
        }

        Estado = EstadoFactura.Rectificada;
        return Resultado.Ok();
    }

    /// <summary>
    /// Anula la factura conforme a la ley antifraude: <b>no la borra</b> ni la modifica en sus
    /// importes; cambia su estado a <see cref="EstadoFactura.Anulada"/>, guarda el motivo y genera un
    /// <b>registro de anulación</b> VeriFactu con su propia huella encadenada. Solo una factura
    /// emitida puede anularse (una rectificada o ya anulada, no).
    /// </summary>
    /// <param name="registro">Su registro de facturación de anulación.</param>
    public Resultado Anular(string? motivo, RegistroFacturacion registro)
    {
        ArgumentNullException.ThrowIfNull(registro);
        if (Estado != EstadoFactura.Emitida)
        {
            return Resultado.Fallo(Error.Conflicto("factura.no_anulable", "Solo una factura emitida puede anularse."));
        }

        if (string.IsNullOrWhiteSpace(motivo))
        {
            return Resultado.Fallo(Error.Validacion("factura.motivo_anulacion", "El motivo de la anulación es obligatorio."));
        }

        if (motivo.Trim().Length > LongitudMaximaMotivoAnulacion)
        {
            return Resultado.Fallo(Error.Validacion("factura.motivo_anulacion_largo", $"El motivo de la anulación no puede superar los {LongitudMaximaMotivoAnulacion} caracteres."));
        }

        Estado = EstadoFactura.Anulada;
        MotivoAnulacion = motivo.Trim();
        (FechaHoraAnulacion, HusoAnulacion) = (registro.GeneradoEn, registro.Huso);
        (HuellaAnulacion, HuellaAnteriorAnulacion) = (registro.Huella, registro.HuellaAnterior);
        return Resultado.Ok();
    }

    private static Error? ValidarLinea(NuevaLinea linea)
    {
        if (string.IsNullOrWhiteSpace(linea.Descripcion))
        {
            return Error.Validacion("factura.linea_sin_descripcion", "Cada línea necesita una descripción.");
        }

        if (linea.Cantidad <= 0)
        {
            return Error.Validacion("factura.linea_cantidad", "La cantidad debe ser mayor que cero.");
        }

        if (linea.PrecioUnitario < 0 && !linea.PermiteImporteNegativo)
        {
            return Error.Validacion("factura.linea_precio", "El precio no puede ser negativo.");
        }

        if (linea.PorcentajeDescuento is < 0 or > 100)
        {
            return Error.Validacion("factura.linea_descuento", "El descuento debe estar entre 0 y 100.");
        }

        if (linea.PorcentajeIva < 0)
        {
            return Error.Validacion("factura.linea_iva", "El IVA no puede ser negativo.");
        }

        return null;
    }
}
