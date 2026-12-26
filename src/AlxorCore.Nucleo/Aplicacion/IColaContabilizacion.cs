namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Sentido contable de un documento: venta (ingreso), compra (gasto), interno (sin tercero: un consumo de almacén) o tesorería (cobros, pagos y movimientos de caja y banco).</summary>
public enum SentidoContable
{
    Venta = 1,
    Compra = 2,
    Interno = 3,
    Tesoreria = 4,
}

/// <summary>Valores de <see cref="DocumentoContabilizable.OrigenTipo"/> que la contabilización reconoce explícitamente.</summary>
public static class OrigenesContabilizacion
{
    /// <summary>Factura de venta (asiento clásico 430/705/477, o regularización de 4309 si viene de albaranes contabilizados).</summary>
    public const string FacturaVenta = "FacturaVenta";

    /// <summary>Albarán de venta contabilizado (devengo anticipado del ingreso: 4309/705, sin IVA).</summary>
    public const string AlbaranVenta = "AlbaranVenta";

    /// <summary>Factura de compra (gasto). Regulariza 4009 si viene de albaranes de compra contabilizados.</summary>
    public const string Gasto = "Gasto";

    /// <summary>Albarán de compra contabilizado (devengo anticipado del gasto: 6xx/4009, sin IVA).</summary>
    public const string AlbaranCompra = "AlbaranCompra";

    /// <summary>
    /// Consumo interno de material: su coste pasa de la variación de existencias a la cuenta de consumo (6xx/61x). Solo se
    /// contabiliza si el artículo o sus familias tienen cuenta de consumo.
    /// </summary>
    public const string Consumo = "Consumo";

    /// <summary>Cobro, pago, traspaso o movimiento directo de una cuenta bancaria o de una caja. Sus apuntes vienen hechos.</summary>
    public const string Operacion = "Operacion";

    /// <summary>La diferencia de cambio que deja una compensación entre facturas en otra moneda.</summary>
    public const string Compensacion = "Compensacion";

    /// <summary>Lo que entra y sale de una caja sin ser de un cobro ni de un pago, y su diferencia al cerrarla.</summary>
    public const string CierreCaja = "CierreCaja";

    /// <summary>Un importe que se añade a la deuda sin factura: los gastos de una devolución o los intereses de una renovación.</summary>
    public const string CargoCliente = "CargoCliente";

    /// <summary>Un pagaré o una letra: la deuda pasa del cliente o del proveedor a sus efectos comerciales hasta que se cobra o se carga.</summary>
    public const string Efecto = "Efecto";

    /// <summary>Los de tesorería: solo se contabilizan si la empresa lo tiene activado.</summary>
    public static bool EsDeTesoreria(string origenTipo) => origenTipo is Operacion or Compensacion or CierreCaja or CargoCliente or Efecto;
}

/// <summary>Un apunte ya decidido por el módulo que envía el documento. Con importes negativos pasa a la otra columna.</summary>
/// <param name="Cuenta">La cuenta o, con <paramref name="TerceroId"/>, la raíz (430, 400…) que se usa si el tercero no tiene la suya.</param>
/// <param name="TerceroId">El cliente o el proveedor cuya subcuenta se mueve. Null = va a <paramref name="Cuenta"/>.</param>
/// <param name="Titular">El nombre con el que se da de alta la cuenta si falta en el plan.</param>
public sealed record ApunteContabilizable(string Cuenta, decimal Debe, decimal Haber, string Concepto, Guid? TerceroId = null, string? Titular = null);

/// <summary>
/// Datos de un documento que debe contabilizarse (factura emitida, gasto, factura recibida, factura
/// de compra). Los módulos de negocio los envían a la <see cref="IColaContabilizacion"/> sin conocer
/// el módulo de Contabilidad. <see cref="CuotaRecargo"/> es el recargo de equivalencia repercutido
/// (ventas a minoristas en ese régimen): forma parte de <see cref="Total"/> y va a su propia cuenta.
/// <see cref="CuentaResultado"/> es la cuenta de gasto o ingreso del tercero (la cuenta de gasto de las condiciones del
/// proveedor en la empresa): la llevan las líneas sin artículo o cuyo artículo y familias no tienen cuenta, por delante
/// de las reglas de contabilización.
/// <see cref="Lineas"/> reparte la base por artículos, para llevar cada línea a su cuenta; sin ellas, toda la base va a
/// la de <see cref="ProductoId"/> o <see cref="Familia"/>. <see cref="CuotaIgic"/> es la parte de <see cref="CuotaIva"/>
/// que es IGIC, que va a sus propias cuentas.
/// </summary>
public sealed record DocumentoContabilizable(
    SentidoContable Sentido,
    string OrigenTipo,
    Guid OrigenId,
    string Referencia,
    Guid? TerceroId,
    string TerceroNombre,
    DateOnly FechaDocumento,
    decimal BaseImponible,
    string CodigoIva,
    decimal CuotaIva,
    decimal PorcentajeIrpf,
    decimal RetencionIrpf,
    decimal Total,
    Guid? ProductoId = null,
    string? Familia = null,
    string? TipoTercero = null,
    decimal BaseReconocidaPendiente = 0m,
    decimal CuotaRecargo = 0m,
    string? CuentaResultado = null,
    IReadOnlyList<LineaContabilizable>? Lineas = null,
    decimal CuotaIgic = 0m)
{
    /// <summary>Lo pagado por cuenta del cliente que se le pide en el documento: está en el total, pero no en la base. No es un ingreso.</summary>
    public IReadOnlyList<SuplidoContabilizable> Suplidos { get; init; } = [];

    /// <summary>
    /// En una compra, la cuota que liquida la empresa y no cobra el proveedor (adquisiciones intracomunitarias, inversión del sujeto pasivo): está en
    /// <see cref="CuotaIva"/>, pero no en el total.
    /// </summary>
    public decimal CuotaAutoliquidada { get; init; }

    /// <summary>Los apuntes del asiento, cuando el módulo de origen los da hechos (tesorería). Con ellos, lo demás solo informa.</summary>
    public IReadOnlyList<ApunteContabilizable> Apuntes { get; init; } = [];
}

/// <summary>Un suplido de un documento de venta.</summary>
/// <param name="Cuenta">La cuenta en la que se apuntó al pagarlo, que ahora se salda. Null = la de siempre.</param>
/// <param name="Importe">Negativo si una rectificativa lo baja.</param>
public sealed record SuplidoContabilizable(string? Cuenta, string Concepto, decimal Importe)
{
    /// <summary>El concepto del apunte, si no es el de un suplido corriente.</summary>
    public string? Texto { get; init; }
}

/// <summary>
/// Una parte de la base imponible de un documento contabilizable. La suma de las bases es la base del documento.
/// </summary>
/// <param name="ProductoId">Artículo de la línea; null si es un concepto escrito a mano, un cargo o un descuento.</param>
/// <param name="Base">Base de la línea (negativa en devoluciones y descuentos).</param>
/// <param name="BaseReconocida">Parte de la base que ya se contabilizó con el albarán (4309/4009): la factura la regulariza.</param>
/// <param name="Descuento">
/// Descuento, abono o pronto pago de todo el documento: no tiene cuenta propia, rebaja las de las demás líneas en
/// proporción a su base (un descuento incluido en factura es menor importe de la venta o de la compra).
/// </param>
/// <param name="Impuesto">
/// Impuesto especial sobre los envases de plástico que se repercute al cliente: no es ingreso, se debe a Hacienda, y ningún descuento lo rebaja.
/// </param>
public sealed record LineaContabilizable(Guid? ProductoId, decimal Base, decimal BaseReconocida = 0m, bool Descuento = false, bool Impuesto = false)
{
    /// <summary>La cuenta que se le puso en el documento (la de un cargo o abono). Null = la que digan el artículo, su familia o las reglas.</summary>
    public string? Cuenta { get; init; }

    /// <summary>El centro de coste que se le puso en el documento. Null = el del documento o el del artículo.</summary>
    public Guid? CentroCosteId { get; init; }

    /// <summary>En una compra, la cuota y el recargo que no se deducen: son más gasto de la misma cuenta. No están en la base.</summary>
    public decimal CuotaNoDeducible { get; init; }
}

/// <summary>Reparto de la base de un documento por artículos.</summary>
public static class RepartoContable
{
    /// <summary>
    /// Junta las líneas del mismo artículo y del mismo signo (las devoluciones van aparte: pueden tener su cuenta) y quita
    /// las que no llevan importe. Así un documento de cien líneas de tres artículos guarda tres.
    /// </summary>
    public static IReadOnlyList<LineaContabilizable> Agrupar(IEnumerable<LineaContabilizable> lineas)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        return lineas
            .Where(l => l.Base != 0m || l.BaseReconocida != 0m || l.CuotaNoDeducible != 0m)
            .GroupBy(l => (l.ProductoId, l.Descuento, l.Impuesto, l.Cuenta, l.CentroCosteId, Negativa: l.Base < 0m))
            .Select(g => new LineaContabilizable(g.Key.ProductoId, g.Sum(l => l.Base), g.Sum(l => l.BaseReconocida), g.Key.Descuento, g.Key.Impuesto)
            {
                Cuenta = g.Key.Cuenta, CentroCosteId = g.Key.CentroCosteId, CuotaNoDeducible = g.Sum(l => l.CuotaNoDeducible),
            })
            .ToList();
    }

    /// <summary>
    /// La diferencia entre dos repartos, artículo a artículo (lo que cambia una rectificativa sobre la factura que
    /// corrige); los que no cambian no salen. Las devoluciones se netean con las ventas del mismo artículo.
    /// </summary>
    public static IReadOnlyList<LineaContabilizable> Diferencia(IEnumerable<LineaContabilizable> nuevas, IEnumerable<LineaContabilizable> anteriores)
    {
        ArgumentNullException.ThrowIfNull(nuevas);
        ArgumentNullException.ThrowIfNull(anteriores);
        return nuevas.Select(l => l with { BaseReconocida = 0m })
            .Concat(anteriores.Select(l => l with { Base = -l.Base, BaseReconocida = 0m }))
            .GroupBy(l => (l.ProductoId, l.Descuento, l.Impuesto, l.Cuenta))
            .Select(g => new LineaContabilizable(g.Key.ProductoId, g.Sum(l => l.Base), 0m, g.Key.Descuento, g.Key.Impuesto) { Cuenta = g.Key.Cuenta })
            .Where(l => l.Base != 0m)
            .ToList();
    }
}

/// <summary>
/// Cola de contabilización: recibe los documentos contabilizables y los deja <b>pendientes</b> de que
/// el contable los revise y confirme. Si la empresa tiene activada la contabilización automática, los
/// contabiliza en el acto. La implementa el módulo Contabilidad; la consumen Facturación, Gastos,
/// Recepción, Compras e Inventario.
/// </summary>
public interface IColaContabilizacion
{
    Task EncolarAsync(Guid empresaId, DocumentoContabilizable documento, CancellationToken ct = default);
}
