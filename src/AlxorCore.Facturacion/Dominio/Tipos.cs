using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Dominio;

namespace AlxorCore.Facturacion.Dominio;

/// <summary>Estado (fiscal) de una factura. El estado de cobro lo gestiona el módulo Tesorería.</summary>
public enum EstadoFactura
{
    /// <summary>Emitida: inmutable, con número asignado.</summary>
    Emitida = 1,

    /// <summary>Anulada mediante una factura rectificativa total.</summary>
    Anulada = 2,

    /// <summary>Corregida por una factura rectificativa (por sustitución).</summary>
    Rectificada = 3,
}

/// <summary>Tipo de factura.</summary>
public enum TipoFactura
{
    Ordinaria = 1,
    Rectificativa = 2,

    /// <summary>Factura simplificada (ticket): sin datos completos del destinatario y con tope de importe.</summary>
    Simplificada = 3,
}

/// <summary>Condición de los portes (quién paga el transporte): es informativa en el documento.</summary>
public enum PortesFactura
{
    /// <summary>No se indica condición de portes.</summary>
    NoAplica = 0,

    /// <summary>Portes pagados: el transporte lo paga el emisor (destino).</summary>
    Pagados = 1,

    /// <summary>Portes debidos: el transporte lo paga el destinatario a la entrega.</summary>
    Debidos = 2,
}

/// <summary>
/// Datos del cliente que se "congelan" en la factura al emitirla (invariante fiscal F4). En una
/// factura simplificada (ticket) el destinatario puede no estar identificado; en ese caso
/// <see cref="ClienteId"/> es nulo y el nombre es genérico ("Cliente de contado").
/// </summary>
public sealed record ClienteFacturado(
    Guid? ClienteId,
    string Nombre,
    string? Nif,
    string Calle,
    string CodigoPostal,
    string Poblacion,
    string Provincia,
    string Pais,
    Guid? ActividadNegocioId = null)
{
    /// <summary>Destinatario genérico para tickets sin cliente identificado.</summary>
    public static ClienteFacturado Contado { get; } =
        new(null, "Cliente de contado", null, string.Empty, string.Empty, string.Empty, string.Empty, "ES");
}

/// <summary>Una base imponible con sus cuotas.</summary>
public sealed record IvaDeTotal(string CodigoIva, decimal Porcentaje, decimal Base, decimal Cuota, decimal PorcentajeRecargo, decimal Recargo);

/// <summary>Datos de una línea nueva al emitir (entrada del caso de uso). El precio y los cargos van en la moneda del documento; el coste, en euros.</summary>
/// <param name="EnEuros">El precio está en euros aunque el documento esté en otra moneda: es un impuesto que se ingresa en euros.</param>
/// <param name="Rectifica">Si va en una rectificativa, lo que corrige.</param>
public sealed record NuevaLinea(
    string Descripcion,
    decimal Cantidad,
    decimal PrecioUnitario,
    string CodigoIva,
    decimal PorcentajeIva,
    decimal PorcentajeDescuento = 0m,
    Guid? ProductoId = null,
    decimal CosteUnitario = 0m,
    decimal PorcentajeRecargo = 0m,
    bool PreciosConIvaIncluido = false,
    string? UnidadPrecio = null,
    decimal? PrecioEnUnidadPrecio = null,
    decimal FactorPrecio = 1m,
    bool PermiteImporteNegativo = false,
    decimal CantidadEntregada = 0m,
    InstantaneaDeLinea? Instantanea = null,
    IReadOnlyList<PlasticoDeLinea>? Plastico = null,
    bool ImpuestoPlastico = false,
    OrigenDeLinea? Origen = null,
    bool EnEuros = false,
    LineaRectificada? Rectifica = null)
{
    /// <summary>Si la línea es de un cargo o abono que va aparte, lo que tiene de puertas adentro.</summary>
    public DetalleCargo? Cargo { get; init; }

    /// <summary>Si es de un cargo o abono, cómo se ha calculado.</summary>
    public CalculoCargo? Calculo { get; init; }

    /// <summary>El identificador que ha de llevar. Null = uno nuevo.</summary>
    public Guid? Id { get; init; }

    /// <summary>Si es de un cargo o abono de una sola línea, cuál es la suya.</summary>
    public Guid? CargoDeLineaId { get; init; }

    /// <summary>Es la prestación de un servicio y no la entrega de un bien.</summary>
    public bool Servicio { get; init; }
}

/// <summary>De dónde sale lo que factura una línea.</summary>
/// <param name="Albaran">Con el que se entregó. Null si la mercancía sale con la factura.</param>
/// <param name="Pedido">Null si no se pidió con un pedido.</param>
/// <param name="SuReferencia">Con la que lo identifica el cliente: el número de su pedido o, si no lo dijo, la referencia del albarán.</param>
/// <param name="Presupuesto">El que se factura sin haber pasado por un pedido ni por un albarán.</param>
/// <param name="Entregado">El cliente que lo recibe, si se factura a otro.</param>
public sealed record OrigenDeLinea(AlbaranDeLinea? Albaran, PedidoDeLinea? Pedido, string? SuReferencia, PresupuestoDeLinea? Presupuesto = null, ReceptorDeLinea? Entregado = null)
{
    /// <summary>Ya se comprobó al pedirlo o al entregarlo: se factura aunque después se haya dado de baja el cliente, el artículo…</summary>
    public bool YaVendido => Albaran is not null || Pedido is not null;
}

/// <summary>El cliente que recibe lo que se factura a otro.</summary>
public sealed record ReceptorDeLinea(Guid Id, string Nombre)
{
    /// <summary>Quién recibe lo de un documento, si no es el mismo que lo paga.</summary>
    public static ReceptorDeLinea? De(IDocumentoConPagador documento)
    {
        ArgumentNullException.ThrowIfNull(documento);
        return documento.FacturarAId is null ? null : new ReceptorDeLinea(documento.ClienteId, documento.ClienteNombre);
    }
}

/// <summary>El albarán con el que se entregó lo que factura una línea.</summary>
/// <param name="Tasa">Los euros por unidad con los que se contó al entregarlo, si no estaba en euros: la factura puede llevar otro cambio.</param>
/// <param name="LineaId">Cuál de sus líneas.</param>
public sealed record AlbaranDeLinea(Guid Id, string Numero, DateOnly Fecha, decimal? Tasa = null, Guid? LineaId = null);

/// <summary>El pedido con el que se pidió lo que factura una línea.</summary>
public sealed record PedidoDeLinea(Guid Id, string Numero);

/// <summary>La línea del presupuesto en el que se ofreció lo que factura otra.</summary>
public sealed record PresupuestoDeLinea(Guid Id, string Numero, Guid LineaId);

/// <summary>Se ha emitido una factura.</summary>
public sealed record FacturaEmitida(
    Guid FacturaId,
    Guid EmpresaId,
    string NumeroCompleto,
    decimal Total,
    DateTimeOffset OcurridoEn) : IEventoDominio;
