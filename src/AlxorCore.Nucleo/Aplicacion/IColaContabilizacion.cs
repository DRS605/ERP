namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Sentido contable de un documento: venta (ingreso) o compra (gasto).</summary>
public enum SentidoContable
{
    Venta = 1,
    Compra = 2,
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
}

/// <summary>
/// Datos de un documento que debe contabilizarse (factura emitida, gasto, factura recibida, factura
/// de compra). Los módulos de negocio los envían a la <see cref="IColaContabilizacion"/> sin conocer
/// el módulo de Contabilidad. <see cref="CuotaRecargo"/> es el recargo de equivalencia repercutido
/// (ventas a minoristas en ese régimen): forma parte de <see cref="Total"/> y va a su propia cuenta.
/// <see cref="CuentaResultado"/> es la cuenta de gasto o ingreso que fija el tercero (la cuenta de gasto de las
/// condiciones del proveedor en la empresa): si la trae, manda sobre las reglas de contabilización.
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
    string? CuentaResultado = null);

/// <summary>
/// Cola de contabilización: recibe los documentos contabilizables y los deja <b>pendientes</b> de que
/// el contable los revise y confirme. Si la empresa tiene activada la contabilización automática, los
/// contabiliza en el acto. La implementa el módulo Contabilidad; la consumen Facturación, Gastos,
/// Recepción y Compras.
/// </summary>
public interface IColaContabilizacion
{
    Task EncolarAsync(Guid empresaId, DocumentoContabilizable documento, CancellationToken ct = default);
}
