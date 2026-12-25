using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Facturacion.Dominio;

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
