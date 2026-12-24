using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Cómo se calcula un cargo o abono.</summary>
public enum CalculoCargo
{
    /// <summary>Un importe fijo para todo el documento.</summary>
    Importe = 1,

    /// <summary>Un tanto por ciento.</summary>
    Porcentaje = 2,

    /// <summary>Un tanto por kilo neto de la mercancía.</summary>
    PorKilo = 3,

    /// <summary>Un tanto por unidad vendida.</summary>
    PorUnidad = 4,

    /// <summary>Un tanto por bulto.</summary>
    PorBulto = 5,

    /// <summary>Un tanto por palé.</summary>
    PorPale = 6,
}

/// <summary>A dónde va un cargo o abono.</summary>
public enum DestinoCargo
{
    /// <summary>Es una línea más del documento, con su IVA.</summary>
    Aparte = 1,

    /// <summary>Entra en el precio de la mercancía: el cliente ve el precio ya con él.</summary>
    EnElPrecio = 2,

    /// <summary>No lo paga el cliente: cuenta como coste de la mercancía, para el margen.</summary>
    SoloCoste = 3,

    /// <summary>
    /// Lo que la empresa ha pagado en nombre y por cuenta del cliente: unas tasas, un visado, un timbre… Se le pide tal cual, sin IVA y fuera de la base
    /// imponible (LIVA art. 78.Tres.3.º). No es una venta.
    /// </summary>
    Suplido = 4,
}

/// <summary>Entre qué se reparte un importe fijo que entra en el precio o en el coste de la mercancía.</summary>
public enum RepartoCargo
{
    PorImporte = 1,
    PorKilos = 2,
    PorUnidades = 3,
    PorBultos = 4,
}

/// <summary>Sobre qué se calcula un tanto por ciento.</summary>
public enum BaseCargo
{
    /// <summary>Con los descuentos de cada línea ya quitados.</summary>
    Neto = 1,

    /// <summary>Antes de los descuentos de cada línea.</summary>
    Bruto = 2,

    /// <summary>El neto y, encima, los cargos y abonos anteriores: unos sobre otros.</summary>
    Acumulado = 3,
}

/// <summary>A quién le paga la empresa un cargo: el transportista, la aseguradora, un agente… Es un proveedor, con el nombre que tenía al ponerlo.</summary>
public sealed record AcreedorCargo(Guid Id, string Nombre)
{
    public const int LongitudMaximaNombre = 200;
}

/// <summary>Lo que un cargo o abono tiene de puertas adentro: el cliente no lo ve.</summary>
/// <param name="Cuenta">La cuenta contable de su línea, si va aparte. Null = la que digan las reglas de contabilización.</param>
/// <param name="Acreedor">A quién se lo paga la empresa. Null = a nadie.</param>
/// <param name="SinComision">No cuenta para la comisión del comercial: ni la sube si es un cargo, ni la baja si es un abono.</param>
public sealed record DetalleCargo(string? Cuenta = null, AcreedorCargo? Acreedor = null, bool SinComision = false)
{
    public const int LongitudMinimaCuenta = 3;
    public const int LongitudMaximaCuenta = 12;
    public const int LongitudMaximaJustificante = 60;

    /// <summary>La factura o el recibo que está a nombre del cliente, si es un suplido. Es lo único de aquí que él ve.</summary>
    public string? Justificante { get; init; }

    public static DetalleCargo Ninguno { get; } = new();
}

/// <summary>Un cargo o abono de un documento de venta: portes, seguro, envases, comisión, descuento de campaña…</summary>
/// <param name="Valor">El importe, el tanto por ciento o lo que se cobra por cada kilo, unidad, bulto o palé. Nunca negativo: el signo lo da <paramref name="EsAbono"/>.</param>
/// <param name="CodigoIva">El IVA de su línea, si va aparte. Dentro del precio lleva el de cada artículo.</param>
/// <param name="EsAbono">Resta en lugar de sumar.</param>
/// <param name="Reparto">Solo para un importe fijo que entra en el precio o en el coste.</param>
/// <param name="Base">Solo para un tanto por ciento.</param>
/// <param name="PorDefecto">Es de los que la empresa aplica siempre: solo entra en las líneas escritas en este documento, y si a un artículo no se le puede aplicar, se avisa y se sigue.</param>
public sealed record DatosCargo(string Concepto, decimal Valor, string CodigoIva, CalculoCargo Calculo = CalculoCargo.Importe, bool EsAbono = false,
    DestinoCargo Destino = DestinoCargo.Aparte, RepartoCargo Reparto = RepartoCargo.PorImporte, BaseCargo Base = BaseCargo.Neto, bool PorDefecto = false)
{
    public const int LongitudConcepto = 200;

    /// <summary>Los que caben en un documento.</summary>
    public const int Maximo = 50;

    public DetalleCargo Detalle { get; init; } = DetalleCargo.Ninguno;

    /// <summary>La línea de su documento sobre la que se calcula. Null = todo el documento.</summary>
    public Guid? LineaId { get; init; }

    /// <summary>El mismo, solo para una línea. No hay entre qué repartirlo, y lo que se paga por cuenta del cliente no es de ninguna.</summary>
    public Resultado<DatosCargo> EnLinea(Guid lineaId) => EsSuplido
        ? Fallo("cargo.suplido_linea", $"«{Concepto}» es un suplido: corresponde al documento, no a una de sus líneas.")
        : Resultado.Ok(this with { LineaId = lineaId, Reparto = RepartoCargo.PorImporte, PorDefecto = false });

    /// <summary>El mismo en otro documento: si es de una línea, de la que es la suya allí.</summary>
    internal DatosCargo EnOtra(IReadOnlyDictionary<Guid, Guid> lineas) => LineaId is { } id ? this with { LineaId = lineas[id] } : this;

    /// <summary>
    /// El mismo con lo que tiene de puertas adentro. La cuenta es solo de los que van aparte: dentro del precio va a la de cada artículo, y el que es solo
    /// coste no se vende. La comisión tampoco mira ese último, ni un suplido.
    /// </summary>
    public Resultado<DatosCargo> Con(DetalleCargo detalle)
    {
        ArgumentNullException.ThrowIfNull(detalle);
        var cuenta = VaAparte && !string.IsNullOrWhiteSpace(detalle.Cuenta) ? detalle.Cuenta.Trim() : null;
        var justificante = EsSuplido && !string.IsNullOrWhiteSpace(detalle.Justificante) ? detalle.Justificante.Trim() : null;
        return justificante?.Length > DetalleCargo.LongitudMaximaJustificante
            ? Fallo("cargo.justificante_largo", $"El justificante de «{Concepto}» admite {DetalleCargo.LongitudMaximaJustificante} caracteres como máximo.")
            : cuenta is not null && (cuenta.Length is < DetalleCargo.LongitudMinimaCuenta or > DetalleCargo.LongitudMaximaCuenta || !cuenta.All(char.IsAsciiDigit))
            ? Fallo("cargo.cuenta_invalida", $"La cuenta «{cuenta}» de «{Concepto}» no es válida: han de ser de {DetalleCargo.LongitudMinimaCuenta} a {DetalleCargo.LongitudMaximaCuenta} dígitos.")
            : Resultado.Ok(this with { Detalle = new DetalleCargo(cuenta, detalle.Acreedor, detalle.SinComision && Destino is not (DestinoCargo.SoloCoste or DestinoCargo.Suplido)) { Justificante = justificante } });
    }

    /// <summary>Se ha pagado por cuenta del cliente: se le pide sin IVA y fuera de la base imponible.</summary>
    public bool EsSuplido => Destino == DestinoCargo.Suplido;

    /// <summary>Lo paga el cliente además de la mercancía: en su línea o, si es un suplido, fuera de la base.</summary>
    public bool VaAparte => Destino is DestinoCargo.Aparte or DestinoCargo.Suplido;

    /// <summary>Se factura una sola vez aunque el documento se facture en varias. Los demás van con cada parte.</summary>
    public bool EsFijo => Calculo == CalculoCargo.Importe;

    public static Resultado<DatosCargo> Crear(string? concepto, decimal valor, string? codigoIva, CalculoCargo calculo, bool esAbono,
        DestinoCargo destino = DestinoCargo.Aparte, RepartoCargo reparto = RepartoCargo.PorImporte, BaseCargo @base = BaseCargo.Neto, bool porDefecto = false)
    {
        var texto = (concepto ?? string.Empty).Trim();
        return texto.Length == 0 ? Fallo("cargo.concepto_obligatorio", "Indica la descripción de cada concepto adicional.")
            : texto.Length > LongitudConcepto ? Fallo("cargo.concepto_largo", $"La descripción de un concepto adicional admite {LongitudConcepto} caracteres como máximo.")
            : !Enum.IsDefined(calculo) || !Enum.IsDefined(destino) || !Enum.IsDefined(reparto) || !Enum.IsDefined(@base) ? Fallo("cargo.no_valido", $"«{texto}» no indica correctamente su base de cálculo o su repercusión.")
            : valor < 0m ? Fallo("cargo.valor_invalido", $"El valor de «{texto}» no puede ser negativo: para restar, indícalo como descuento.")
            : calculo == CalculoCargo.Porcentaje && valor > 100m ? Fallo("cargo.porcentaje_invalido", $"«{texto}» no puede pasar del 100 %.")
            : destino == DestinoCargo.Suplido && calculo != CalculoCargo.Importe ? Fallo("cargo.suplido_importe", $"«{texto}» es un suplido: indica el importe exacto pagado por cuenta del cliente.")
            : destino == DestinoCargo.Suplido && esAbono ? Fallo("cargo.suplido_abono", $"«{texto}» es un suplido y no puede ser un descuento: si se cobró de más, rectifica esa factura.")
            : destino == DestinoCargo.Suplido ? Resultado.Ok(new DatosCargo(texto, Redondeo.Dos(valor), Impuesto.CodigoNoSujeto, Destino: destino, PorDefecto: porDefecto))
            : Resultado.Ok(new DatosCargo(texto, Math.Round(valor, 4, MidpointRounding.AwayFromZero), string.IsNullOrWhiteSpace(codigoIva) ? Impuesto.IvaGeneral.Codigo : codigoIva.Trim(),
                calculo, esAbono, destino, reparto, @base, porDefecto));
    }

    /// <summary>El mismo en otra moneda. Un tanto por ciento es igual en todas.</summary>
    public DatosCargo Pasar(MonedaDocumento de, MonedaDocumento a)
    {
        ArgumentNullException.ThrowIfNull(a);
        return Calculo switch
        {
            CalculoCargo.Porcentaje => this,
            CalculoCargo.Importe => this with { Valor = a.Desde(Valor, de) },
            _ => this with { Valor = Redondeo.Precio(a.PrecioDesde(Valor, de)) },
        };
    }

    /// <summary>Comprueba que caben en un documento.</summary>
    public static Error? Demasiados(int cuantos) =>
        cuantos > Maximo ? Error.Validacion("cargo.demasiados", $"Un documento admite {Maximo} conceptos adicionales como máximo.") : null;

    /// <summary>Comprueba que caben en un documento y que los de una línea son de una de las suyas.</summary>
    internal static Error? NoCaben(IReadOnlyCollection<DatosCargo> cargos, IEnumerable<Guid> lineas)
    {
        if (Demasiados(cargos.Count) is { } demasiados)
        {
            return demasiados;
        }

        var suyas = lineas.ToHashSet();
        return cargos.FirstOrDefault(c => c.LineaId is { } id && !suyas.Contains(id)) is { } suelto ? SinSuLinea(suelto.Concepto) : null;
    }

    internal static Error SinSuLinea(string? concepto) => Error.Validacion("cargo.linea_inexistente", $"«{concepto?.Trim()}» indica una línea que no está en el documento.");

    private static Resultado<DatosCargo> Fallo(string codigo, string mensaje) => Resultado.Fallo<DatosCargo>(Error.Validacion(codigo, mensaje));
}

/// <summary>Un cargo o abono con el porcentaje de IVA que le toca.</summary>
public sealed record CargoConIva(DatosCargo Datos, decimal PorcentajeIva);

/// <summary>
/// Un cargo o abono de un presupuesto, de un pedido o de un albarán. Los que entran en el precio o en el coste ya están repartidos en las líneas; los que
/// van aparte pasan a la factura como una línea con su propio IVA.
/// </summary>
public sealed class LineaCargoVenta
{
    private LineaCargoVenta()
    {
        Concepto = null!;
        CodigoIva = null!;
    }

    internal LineaCargoVenta(Guid id, int orden, DatosCargo datos, decimal? porcentajeIva = null)
    {
        Id = id;
        Orden = orden;
        (Concepto, Valor, CodigoIva, Calculo, EsAbono, Destino, Reparto, Base, PorDefecto) = datos;
        (CuentaContable, AcreedorId, AcreedorNombre, SinComision) = (datos.Detalle.Cuenta, datos.Detalle.Acreedor?.Id, datos.Detalle.Acreedor?.Nombre, datos.Detalle.SinComision);
        Justificante = datos.Detalle.Justificante;
        LineaId = datos.LineaId;
        PorcentajeIva = porcentajeIva;
    }

    public Guid Id { get; private set; }

    /// <summary>Puesto del cargo en el documento (1, 2, 3…): el orden en que se aplican.</summary>
    public int Orden { get; private set; }

    public string Concepto { get; private set; }

    public decimal Valor { get; private set; }

    public string CodigoIva { get; private set; }

    /// <summary>El de su IVA. Null si el documento no lo guarda: se mira al facturar.</summary>
    public decimal? PorcentajeIva { get; private set; }

    public CalculoCargo Calculo { get; private set; }

    public bool EsAbono { get; private set; }

    public DestinoCargo Destino { get; private set; }

    public RepartoCargo Reparto { get; private set; }

    public BaseCargo Base { get; private set; }

    /// <summary>Lo puso la empresa, no quien hizo el documento.</summary>
    public bool PorDefecto { get; private set; }

    /// <summary>La de su línea en la factura. Null = la que digan las reglas de contabilización.</summary>
    public string? CuentaContable { get; private set; }

    /// <summary>El proveedor al que se lo paga la empresa.</summary>
    public Guid? AcreedorId { get; private set; }

    public string? AcreedorNombre { get; private set; }

    /// <summary>No cuenta para la comisión del comercial.</summary>
    public bool SinComision { get; private set; }

    /// <summary>Si es un suplido, la factura o el recibo a nombre del cliente.</summary>
    public string? Justificante { get; private set; }

    /// <summary>La línea del documento sobre la que se calcula. Null = todo el documento.</summary>
    public Guid? LineaId { get; private set; }

    /// <summary>Si es de una línea, va aparte y es de importe fijo, la factura (o el pedido, si es de un presupuesto) que ya lo cobra. Los del documento lo guardan juntos en él.</summary>
    public Guid? CobradoEnId { get; private set; }

    /// <summary>Va aparte y se cobra una sola vez, aunque su documento se facture en varias.</summary>
    internal bool SeCobraUnaVez => Calculo == CalculoCargo.Importe && Destino is DestinoCargo.Aparte or DestinoCargo.Suplido;

    internal void Cobrar(Guid enQue) => CobradoEnId ??= enQue;

    internal void Liberar(Guid deQue) => CobradoEnId = CobradoEnId == deQue ? null : CobradoEnId;

    public DatosCargo Datos() => new(Concepto, Valor, CodigoIva, Calculo, EsAbono, Destino, Reparto, Base, PorDefecto)
    {
        LineaId = LineaId,
        Detalle = new DetalleCargo(CuentaContable, AcreedorId is { } id ? new AcreedorCargo(id, AcreedorNombre ?? string.Empty) : null, SinComision) { Justificante = Justificante },
    };
}

/// <summary>Un presupuesto, un pedido o un albarán, con sus cargos y abonos.</summary>
public interface IDocumentoConCargos
{
    Guid Id { get; }

    string NumeroCompleto { get; }

    IReadOnlyList<LineaCargoVenta> Cargos { get; }

    /// <summary>Los de importe fijo de todo el documento ya se han cobrado, o se cobran con otro: no van más. Cada uno de los de una línea lo dice él.</summary>
    bool CargosFijosCobrados { get; }
}

public static class DocumentoConCargos
{
    /// <summary>Los que van aparte y le tocan a una parte del documento: los de una línea, si está; los de importe fijo, solo si aún no se han cobrado.</summary>
    public static IReadOnlyList<CargoAparte> CargosDe(this IDocumentoConCargos documento, IReadOnlyList<LineaParaCargos> lineas, bool conFijos = true) =>
        documento.CargosDe(lineas, _ => conFijos);

    /// <param name="seCobra">De cada uno de importe fijo por cobrar que le tocaría a esa parte, si va con ella.</param>
    internal static IReadOnlyList<CargoAparte> CargosDe(this IDocumentoConCargos documento, IReadOnlyList<LineaParaCargos> lineas, Func<LineaCargoVenta, bool> seCobra)
    {
        ArgumentNullException.ThrowIfNull(documento);
        var cargos = documento.Cargos;
        return CalculoCargos.Aparte(cargos.Select(c => c.Datos()).ToList(), lineas, i => !documento.Cobrado(cargos[i]) && seCobra(cargos[i]));
    }

    /// <summary>Uno de importe fijo ya se ha cobrado, o se cobra con otro documento.</summary>
    internal static bool Cobrado(this IDocumentoConCargos documento, LineaCargoVenta cargo) => cargo.LineaId is null ? documento.CargosFijosCobrados : cargo.CobradoEnId is not null;

    /// <summary>Los que van aparte, de importe fijo, que aún no se han cobrado.</summary>
    /// <param name="deEsasLineas">De los que son de una línea, solo los de estas. Null = los de todas.</param>
    internal static IReadOnlyList<LineaCargoVenta> FijosPorCobrar(this IDocumentoConCargos documento, IReadOnlySet<Guid>? deEsasLineas = null) =>
        documento.Cargos.Where(c => c.SeCobraUnaVez && !documento.Cobrado(c) && (deEsasLineas is null || c.LineaId is not { } linea || deEsasLineas.Contains(linea))).ToList();

    /// <summary>Apunta quién cobra esos cargos de importe fijo: ya no van más.</summary>
    /// <returns>Si entre ellos hay alguno de todo el documento, que lo guarda él.</returns>
    internal static bool CobrarFijos(this IEnumerable<LineaCargoVenta> cargos, IReadOnlySet<Guid> cuales, Guid enQue)
    {
        var suyos = cargos.Where(c => c.SeCobraUnaVez && cuales.Contains(c.Id)).ToList();
        suyos.FindAll(c => c.LineaId is not null).ForEach(c => c.Cobrar(enQue));
        return suyos.Exists(c => c.LineaId is null);
    }

    /// <summary>Los que se cobran al facturar esas líneas, o ninguno.</summary>
    internal static IReadOnlySet<Guid> FijosDe(this IDocumentoConCargos documento, IEnumerable<Guid> lineas, bool conFijos) =>
        conFijos ? documento.FijosPorCobrar(lineas.ToHashSet()).Select(c => c.Id).ToHashSet() : new HashSet<Guid>();

    /// <summary>Tiene cargos o abonos de importe fijo que aún no se han cobrado.</summary>
    public static bool CargosFijosPendientes(this IDocumentoConCargos documento)
    {
        ArgumentNullException.ThrowIfNull(documento);
        return documento.FijosPorCobrar().Count > 0;
    }
}

/// <summary>Lo que pesa y abulta cada unidad de una línea, tal como lo decía la ficha del artículo al ponerlo en el documento. Una línea sin mercancía no lo lleva.</summary>
/// <param name="KilosPorUnidad">Kilos netos. Null = la ficha no lo dice.</param>
/// <param name="UnidadesPorBulto">Las que lleva el bulto en el que se transporta.</param>
/// <param name="UnidadesPorPale">Null = la ficha no lo dice.</param>
public sealed record MedidasDeLinea(decimal? KilosPorUnidad, decimal UnidadesPorBulto, decimal? UnidadesPorPale)
{
    public decimal? Kilos(decimal cantidad) => KilosPorUnidad is { } k ? Math.Round(k * cantidad, 3, MidpointRounding.AwayFromZero) : null;

    /// <summary>Los bultos, contando entero el que no va lleno.</summary>
    public decimal Bultos(decimal cantidad) => Math.Ceiling(Math.Round(cantidad / UnidadesPorBulto, 6));

    /// <summary>Los palés, con decimales: en uno pueden ir varios artículos.</summary>
    public decimal? Pales(decimal cantidad) => UnidadesPorPale is { } p ? cantidad / p : null;
}

/// <summary>Lo que pesa y abulta la mercancía de un documento de venta.</summary>
/// <param name="Kilos">Los netos. Null = no se sabe de ningún artículo.</param>
/// <param name="Pales">Null = no se sabe de ningún artículo.</param>
/// <param name="SinPeso">Cuántas líneas de artículos no dicen lo que pesan: los kilos no las cuentan.</param>
public sealed record CargaDeVenta(decimal? Kilos, decimal Bultos, decimal? Pales, int SinPeso)
{
    public static CargaDeVenta De(IEnumerable<(Guid? ProductoId, MedidasDeLinea? Medidas, decimal Cantidad)> lineas)
    {
        // Una línea sin medidas no lleva mercancía: es un servicio o algo escrito a mano.
        var mercancia = lineas.Where(l => l is { ProductoId: not null, Medidas: not null, Cantidad: > 0m }).Select(l => (Medidas: l.Medidas!, l.Cantidad)).ToList();
        var kilos = mercancia.Select(l => l.Medidas.Kilos(l.Cantidad)).ToList();
        var pales = mercancia.Select(l => l.Medidas.Pales(l.Cantidad)).ToList();
        return new CargaDeVenta(kilos.Exists(k => k is not null) ? kilos.Sum() : null, mercancia.Sum(l => l.Medidas.Bultos(l.Cantidad)),
            pales.Exists(p => p is not null) ? Math.Round(pales.Sum()!.Value, 2, MidpointRounding.AwayFromZero) : null, kilos.Count(k => k is null));
    }
}

/// <summary>Un cargo o abono que ha entrado en una línea: en su precio o en su coste.</summary>
/// <param name="PorUnidad">Lo que suma (o resta) a cada unidad: al precio antes de su descuento, o al coste.</param>
/// <param name="Orden">El puesto de ese cargo entre los de su documento.</param>
/// <param name="Heredado">Viene en el precio del documento anterior; no es de este.</param>
public sealed record CargoDeLinea(string Concepto, DestinoCargo Destino, decimal PorUnidad, int Orden = 0, bool Heredado = false)
{
    /// <summary>A quién se lo paga la empresa. Null = a nadie.</summary>
    public AcreedorCargo? Acreedor { get; init; }

    /// <summary>Lo que suma al precio no cuenta para la comisión del comercial.</summary>
    public bool SinComision { get; init; }
}

/// <summary>Una línea en la que se reparten los cargos y abonos de su documento.</summary>
/// <param name="Precio">El de una unidad, sin los cargos que se van a repartir. Null = por fijar.</param>
/// <param name="Medidas">Null si la línea no lleva mercancía: los cargos no entran en su precio.</param>
/// <param name="DeAqui">Se ha escrito en este documento; no viene de otro. Los cargos por defecto solo entran en estas.</param>
/// <param name="FactorPrecio">Si el precio se pactó en otra unidad, cuántas de ellas tiene cada una de la línea.</param>
/// <param name="PrecioFijo">Ya se entregó a ese precio: ningún cargo entra en él.</param>
public sealed record LineaParaCargos(string Descripcion, decimal Cantidad, decimal? Precio, decimal Descuento, MedidasDeLinea? Medidas, bool DeAqui = true, decimal? FactorPrecio = null,
    bool PrecioFijo = false)
{
    /// <summary>Cuál es: la que dicen los cargos y abonos de una sola línea.</summary>
    public Guid? Id { get; init; }

    public decimal Neto => Redondeo.Dos(Cantidad * (Precio ?? 0m) * (1m - (Descuento / 100m)));

    public decimal Bruto => Redondeo.Dos(Cantidad * (Precio ?? 0m));
}

/// <param name="PorLinea">Los que han entrado en cada línea, en el orden de las líneas.</param>
/// <param name="Avisos">Lo que no se ha podido aplicar.</param>
public sealed record CargosRepartidos(IReadOnlyList<IReadOnlyList<CargoDeLinea>> PorLinea, IReadOnlyList<string> Avisos);

/// <summary>Un cargo o abono que va aparte, ya calculado.</summary>
/// <param name="Cantidad">Los kilos, unidades, bultos o palés por los que se cobra. Uno si es un importe o un tanto por ciento.</param>
/// <param name="Precio">Lo que se cobra por cada uno; negativo si es un abono.</param>
public sealed record CargoAparte(DatosCargo Cargo, decimal Cantidad, decimal Precio)
{
    /// <summary>Su puesto entre los del documento, desde 1.</summary>
    public int Orden { get; init; }

    public decimal Importe => Redondeo.Dos(Cantidad * Precio);

    /// <summary>Se ha pagado por cuenta del cliente: va fuera de la base imponible.</summary>
    public bool EsSuplido => Cargo.EsSuplido;

    /// <summary>Lo que dice su línea en la factura: el concepto y, si se cobra por kilos, bultos…, por qué.</summary>
    public string ConceptoConMedida => Cargo.Calculo switch
    {
        CalculoCargo.PorKilo => $"{Cargo.Concepto} (por kilo)",
        CalculoCargo.PorUnidad => $"{Cargo.Concepto} (por unidad)",
        CalculoCargo.PorBulto => $"{Cargo.Concepto} (por bulto)",
        CalculoCargo.PorPale => $"{Cargo.Concepto} (por palé)",
        _ => Cargo.Concepto,
    };
}

/// <summary>
/// Reparte los cargos y abonos de un documento de venta. Primero los que entran en el precio, sobre el precio sin ellos; después los que solo cuentan
/// como coste, y al final los que van aparte, sobre lo que suman las líneas ya con su precio definitivo.
/// </summary>
public static class CalculoCargos
{
    /// <summary>Lo que suman al precio de una unidad los cargos de una línea.</summary>
    /// <param name="propios">Solo los de su documento, no los que ya venían en el precio.</param>
    public static decimal EnElPrecio(IEnumerable<CargoDeLinea>? cargos, bool propios = false) =>
        (cargos ?? []).Where(c => c.Destino == DestinoCargo.EnElPrecio && (!propios || !c.Heredado)).Sum(c => c.PorUnidad);

    /// <summary>Lo que suma a cada unidad de una línea un cargo de su documento.</summary>
    public static decimal DeUnCargo(IEnumerable<CargoDeLinea> cargos, int orden) => cargos.Where(c => !c.Heredado && c.Orden == orden).Sum(c => c.PorUnidad);

    /// <summary>Lo que suman al coste de una unidad los cargos de una línea.</summary>
    public static decimal EnElCoste(IEnumerable<CargoDeLinea>? cargos) => (cargos ?? []).Where(c => c.Destino == DestinoCargo.SoloCoste).Sum(c => c.PorUnidad);

    /// <summary>Calcula lo que cada línea lleva de los cargos y abonos que entran en su precio o en su coste.</summary>
    public static Resultado<CargosRepartidos> Repartir(IReadOnlyList<LineaParaCargos> lineas, IReadOnlyList<DatosCargo> cargos)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        ArgumentNullException.ThrowIfNull(cargos);
        var reparto = new Reparto(lineas);
        foreach (var destino in (DestinoCargo[])[DestinoCargo.EnElPrecio, DestinoCargo.SoloCoste])
        {
            foreach (var (cargo, orden) in cargos.Select((c, i) => (Cargo: c, Orden: i + 1)).Where(c => c.Cargo.Destino == destino && c.Cargo.Valor > 0m))
            {
                if (reparto.Aplicar(cargo, orden) is { } error)
                {
                    return Resultado.Fallo<CargosRepartidos>(error);
                }
            }

            reparto.AjustarPreciosPactados();
        }

        return Resultado.Ok(new CargosRepartidos(reparto.PorLinea, reparto.Avisos));
    }

    /// <summary>Calcula los que van aparte y los suplidos, en su orden. Un suplido no es de la venta: ningún tanto por ciento se calcula sobre él.</summary>
    /// <param name="lineas">Lo que se cobra ahora, con su precio definitivo. Un tanto por ciento va sobre todas; los demás, sobre las de mercancía.</param>
    /// <param name="seCobra">De los de importe fijo, que solo se cobran una vez, si va el que ocupa ese puesto, desde 0. Null = van todos.</param>
    /// <param name="yaCobrado">Lo que suman otros cargos anteriores, para los que van sobre el acumulado.</param>
    public static IReadOnlyList<CargoAparte> Aparte(IReadOnlyList<DatosCargo> cargos, IReadOnlyList<LineaParaCargos> lineas, Func<int, bool>? seCobra = null, decimal yaCobrado = 0m)
    {
        ArgumentNullException.ThrowIfNull(cargos);
        ArgumentNullException.ThrowIfNull(lineas);
        var acumulado = lineas.Sum(l => l.Neto) + yaCobrado;
        var deLinea = new Dictionary<Guid, decimal>();
        var aparte = new List<CargoAparte>();
        for (var i = 0; i < cargos.Count; i++)
        {
            var c = cargos[i];
            var suyas = c.LineaId is { } id ? lineas.Where(l => l.Id == id).ToList() : lineas;
            if (!c.VaAparte || (c.LineaId is not null && suyas.Count == 0) || (c.EsFijo && seCobra?.Invoke(i) == false))
            {
                continue;
            }

            var neto = suyas.Sum(l => l.Neto);
            var sobre = c.LineaId is { } suya ? neto + deLinea.GetValueOrDefault(suya) : acumulado;
            var (cantidad, precio) = c.Calculo switch
            {
                CalculoCargo.Importe => (1m, Redondeo.Dos(c.Valor)),
                CalculoCargo.Porcentaje => (1m, Redondeo.Dos(c.Valor / 100m * (c.Base switch { BaseCargo.Bruto => suyas.Sum(l => l.Bruto), BaseCargo.Acumulado => sobre, _ => neto }))),
                _ => (Medida(c, suyas), c.Valor),
            };
            var calculado = new CargoAparte(c, cantidad, c.EsAbono ? -precio : precio) { Orden = i + 1 };
            var suma = calculado.EsSuplido ? 0m : calculado.Importe;
            acumulado += suma;
            if (c.LineaId is { } linea)
            {
                deLinea[linea] = deLinea.GetValueOrDefault(linea) + suma;
            }

            aparte.Add(calculado);
        }

        return aparte;
    }

    /// <summary>El primer artículo cuya ficha no dice lo que hace falta para calcular un cargo que va aparte. Null si están todos.</summary>
    public static string? FaltaParaAparte(DatosCargo cargo, IEnumerable<LineaParaCargos> lineas)
    {
        ArgumentNullException.ThrowIfNull(cargo);
        ArgumentNullException.ThrowIfNull(lineas);
        return cargo.Destino != DestinoCargo.Aparte ? null
            : lineas.Where(l => l.Cantidad > 0m && LeToca(cargo, l)).Select(l => LoQueFalta(cargo, l)).FirstOrDefault(f => f is not null);
    }

    /// <summary>Uno del documento va con la mercancía; el que se le pone a una línea, con ella, sea lo que sea.</summary>
    private static bool LeToca(DatosCargo cargo, LineaParaCargos linea) => cargo.LineaId is { } suya ? linea.Id == suya : linea.Medidas is not null;

    private static decimal Medida(DatosCargo cargo, IEnumerable<LineaParaCargos> lineas)
    {
        if (cargo.Calculo == CalculoCargo.PorUnidad)
        {
            return lineas.Where(l => l.Cantidad > 0m && LeToca(cargo, l)).Sum(l => l.Cantidad);
        }

        var mercancia = lineas.Where(l => l.Medidas is not null && l.Cantidad > 0m);
        return cargo.Calculo switch
        {
            CalculoCargo.PorKilo => mercancia.Sum(l => l.Medidas!.Kilos(l.Cantidad) ?? 0m),
            CalculoCargo.PorBulto => mercancia.Sum(l => l.Medidas!.Bultos(l.Cantidad)),
            // En un palé van varios artículos: se redondea al final.
            _ => Math.Ceiling(Math.Round(mercancia.Sum(l => l.Medidas!.Pales(l.Cantidad) ?? 0m), 6)),
        };
    }

    /// <summary>Lo que la ficha del artículo no dice y ese cargo necesita. Null si no falta nada.</summary>
    private static string? LoQueFalta(DatosCargo cargo, LineaParaCargos linea)
    {
        if (linea.Medidas is null)
        {
            return cargo.Calculo is CalculoCargo.PorKilo or CalculoCargo.PorBulto or CalculoCargo.PorPale
                ? $"«{linea.Descripcion}» no es un artículo con peso ni envases: «{cargo.Concepto}» no se puede calcular {cargo.Calculo switch { CalculoCargo.PorKilo => "por kilo", CalculoCargo.PorBulto => "por bulto", _ => "por palé" }}." : null;
        }

        var falta = (cargo.Calculo == CalculoCargo.PorKilo || (cargo is { Calculo: CalculoCargo.Importe, LineaId: null, Reparto: RepartoCargo.PorKilos, Destino: DestinoCargo.EnElPrecio or DestinoCargo.SoloCoste })) && linea.Medidas.KilosPorUnidad is null
            ? "lo que pesa"
            : cargo.Calculo == CalculoCargo.PorPale && linea.Medidas.UnidadesPorPale is null ? "las unidades por palé" : null;
        return falta is null ? null : $"La ficha de «{linea.Descripcion}» no indica {falta}, necesario para «{cargo.Concepto}».";
    }

    private sealed class Reparto
    {
        private readonly IReadOnlyList<LineaParaCargos> _lineas;
        private readonly List<CargoDeLinea>[] _cargos;
        private readonly decimal[] _precios;
        private readonly decimal[] _costes;
        private readonly List<string> _avisos = [];

        public Reparto(IReadOnlyList<LineaParaCargos> lineas)
        {
            _lineas = lineas;
            _cargos = lineas.Select(_ => new List<CargoDeLinea>()).ToArray();
            _precios = lineas.Select(l => l.Precio ?? 0m).ToArray();
            _costes = new decimal[lineas.Count];
        }

        public IReadOnlyList<IReadOnlyList<CargoDeLinea>> PorLinea => _cargos;

        public IReadOnlyList<string> Avisos => _avisos;

        public Error? Aplicar(DatosCargo d, int orden)
        {
            var enElPrecio = d.Destino == DestinoCargo.EnElPrecio;
            var elegibles = new List<int>();
            for (var i = 0; i < _lineas.Count; i++)
            {
                var l = _lineas[i];
                if (!LeToca(d, l) || l.Cantidad <= 0m || l.Precio < 0m || (d.PorDefecto && !l.DeAqui) || (enElPrecio && (l.Precio is null || l.PrecioFijo || l.Descuento >= 100m)))
                {
                    continue;
                }

                if (LoQueFalta(d, l) is { } falta)
                {
                    if (!d.PorDefecto)
                    {
                        return Error.Validacion("cargo.falta_medida", falta);
                    }

                    _avisos.Add($"{falta} No se ha aplicado.");
                    continue;
                }

                elegibles.Add(i);
            }

            if (elegibles.Count == 0 && d.LineaId is { } linea)
            {
                return NoEntraEnSuLinea(d, _lineas.Where(l => l.Id == linea).ToList(), enElPrecio);
            }

            if (elegibles.Count == 0)
            {
                return d.PorDefecto || (enElPrecio && _lineas.Any(l => l is { Medidas: not null, Cantidad: > 0m, Precio: null })) ? null
                    : Error.Validacion("cargo.sin_mercancia", $"Sin mercancía entre la que repartir «{d.Concepto}»: indícalo en línea aparte.");
            }

            var importes = d.EsFijo ? Partes(d, elegibles) : null;
            foreach (var i in elegibles)
            {
                var l = _lineas[i];
                var neto = importes?[i] ?? PorUnidad(d, i);
                var suma = Redondeo.PrecioLinea(enElPrecio ? neto / (1m - (l.Descuento / 100m)) : neto) * (d.EsAbono ? -1m : 1m);
                if (suma == 0m)
                {
                    continue;
                }

                if (enElPrecio && _precios[i] + suma < 0m)
                {
                    var negativo = $"«{d.Concepto}» deja el precio de «{l.Descripcion}» por debajo de cero.";
                    if (!d.PorDefecto)
                    {
                        return Error.Validacion("cargo.precio_negativo", negativo);
                    }

                    _avisos.Add($"{negativo} No se ha aplicado.");
                    continue;
                }

                _cargos[i].Add(new CargoDeLinea(d.Concepto, d.Destino, suma, orden) { Acreedor = d.Detalle.Acreedor, SinComision = d.Detalle.SinComision });
                (enElPrecio ? _precios : _costes)[i] += suma;
            }

            return null;
        }

        /// <summary>Por qué no se le puede poner a su línea. Null si le falta el precio: entrará cuando lo tenga.</summary>
        private static Error? NoEntraEnSuLinea(DatosCargo d, List<LineaParaCargos> suyas, bool enElPrecio) => suyas switch
        {
            [] => DatosCargo.SinSuLinea(d.Concepto),
            _ when enElPrecio && suyas.Exists(l => l.Precio is null) => null,
            [var l, ..] when enElPrecio && l.PrecioFijo => Error.Validacion("cargo.linea_entregada", $"«{l.Descripcion}» procede de un albarán y su precio ya está fijado: indica «{d.Concepto}» en línea aparte."),
            [var l, ..] => Error.Validacion("cargo.linea_no_valida", $"«{d.Concepto}» no se puede incluir en «{l.Descripcion}»: revisa su cantidad, su precio y su descuento, o indícalo en línea aparte."),
        };

        /// <summary>
        /// Un precio pactado en otra unidad (1,20 €/kg) se guarda en ella: al volver a la de la línea puede quedar en una millonésima de más o de menos,
        /// que se apunta en el último cargo para que el precio sin cargos siga siendo el que era.
        /// </summary>
        public void AjustarPreciosPactados()
        {
            for (var i = 0; i < _lineas.Count; i++)
            {
                if (_lineas[i].FactorPrecio is not { } factor || factor <= 0m || _cargos[i].FindLastIndex(c => c.Destino == DestinoCargo.EnElPrecio) is not (>= 0 and var ultimo))
                {
                    continue;
                }

                var precio = Redondeo.PrecioLinea(Redondeo.PrecioLinea(_precios[i] / factor) * factor);
                _cargos[i][ultimo] = _cargos[i][ultimo] with { PorUnidad = _cargos[i][ultimo].PorUnidad + precio - _precios[i] };
                _precios[i] = precio;
            }
        }

        /// <summary>Lo que cobra a cada unidad de una línea, con su descuento ya quitado, un cargo que no es de importe fijo.</summary>
        private decimal PorUnidad(DatosCargo d, int i)
        {
            var (l, medidas) = (_lineas[i], _lineas[i].Medidas);
            var neto = 1m - (l.Descuento / 100m);
            // El que entra en el precio va sobre el precio sin cargos; el que es solo coste, sobre el que paga el cliente.
            var precio = d.Destino == DestinoCargo.EnElPrecio ? l.Precio ?? 0m : _precios[i];
            return d.Calculo switch
            {
                CalculoCargo.PorKilo => d.Valor * medidas!.KilosPorUnidad!.Value,
                CalculoCargo.PorBulto => d.Valor / medidas!.UnidadesPorBulto,
                CalculoCargo.PorPale => d.Valor / medidas!.UnidadesPorPale!.Value,
                CalculoCargo.Porcentaje => d.Valor / 100m * (d.Base switch
                {
                    BaseCargo.Bruto => precio,
                    BaseCargo.Acumulado => (_precios[i] * neto) + _costes[i],
                    _ => precio * neto,
                }),
                _ => d.Valor,
            };
        }

        /// <summary>Lo que le toca a cada unidad de cada línea de un importe fijo, repartido al céntimo.</summary>
        private Dictionary<int, decimal> Partes(DatosCargo d, List<int> elegibles)
        {
            decimal Peso(int i) => d.Reparto switch
            {
                RepartoCargo.PorKilos => _lineas[i].Medidas!.KilosPorUnidad!.Value * _lineas[i].Cantidad,
                RepartoCargo.PorBultos => _lineas[i].Cantidad / _lineas[i].Medidas!.UnidadesPorBulto,
                RepartoCargo.PorUnidades => _lineas[i].Cantidad,
                _ => _lineas[i].Neto,
            };

            var pesos = elegibles.ConvertAll(Peso);
            if (pesos.Sum() <= 0m)
            {
                pesos = elegibles.ConvertAll(i => _lineas[i].Cantidad); // todo a precio cero: por unidades
            }

            var (total, suma) = (Redondeo.Dos(d.Valor) * 100m, pesos.Sum());
            var exactos = pesos.ConvertAll(p => total * p / suma);
            var centimos = exactos.ConvertAll(Math.Floor);
            var sobran = (int)(total - centimos.Sum());
            foreach (var k in Enumerable.Range(0, exactos.Count).OrderByDescending(k => exactos[k] - centimos[k]).ThenBy(k => k).Take(sobran))
            {
                centimos[k]++;
            }

            return Enumerable.Range(0, elegibles.Count).ToDictionary(k => elegibles[k], k => centimos[k] / 100m / _lineas[elegibles[k]].Cantidad);
        }
    }
}
