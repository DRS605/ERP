using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>De qué documento sale un movimiento de plástico, para poder abrirlo.</summary>
public enum DocumentoPlastico
{
    /// <summary>Un apunte hecho a mano en el libro.</summary>
    Apunte = 1,

    Factura = 2,

    AlbaranVenta = 3,

    AlbaranCompra = 4,

    /// <summary>Una entrada en el almacén: producción o alta de existencias.</summary>
    Almacen = 5,

    DevolucionCompra = 6,
}

/// <summary>Plástico que se mueve con un documento de la empresa: una venta, una compra a otro país de la UE o lo que se fabrica.</summary>
/// <param name="DocumentoId">La factura, el albarán o el pedido de compra que se abre; vacío en las entradas de almacén.</param>
/// <param name="Kg">Kilos de plástico de toda la cantidad; de ellos, <paramref name="KgNoReciclado"/> no son reciclados.</param>
/// <param name="FueraDeEspana">Una venta o una devolución al proveedor que sale de España.</param>
/// <param name="FechaFactura">En una compra, la de la factura del proveedor, si ya está.</param>
public sealed record OperacionPlastico(DocumentoPlastico Origen, Guid DocumentoId, string Documento, DateOnly Fecha, Guid ProductoId, string Articulo, ClavePlastico Clave,
    decimal Kg, decimal KgNoReciclado, RegimenPlastico Regimen, string? Tercero = null, string? Nif = null, bool Fabricado = false, bool FueraDeEspana = false, DateOnly? FechaFactura = null);

/// <summary>
/// Plástico que una factura rectificativa quita de la que corrige: mercancía devuelta o que no se llegó a entregar. Para el impuesto no es lo
/// mismo, y el documento no lo dice.
/// </summary>
/// <param name="Corrige">El número de la factura que corrige.</param>
public sealed record RectificacionPlastico(Guid DocumentoId, string Documento, DateOnly Fecha, string Corrige, Guid ProductoId, string Articulo, ClavePlastico Clave,
    decimal Kg, decimal KgNoReciclado, string? Tercero, string? Nif);

/// <summary>Puerto: el plástico de lo que se vende. Lo implementa Facturación.</summary>
public interface IVentasPlastico
{
    /// <summary>
    /// Lo entregado en esas fechas: los albaranes, y las facturas y tickets de lo que no llevaba albarán. Una factura anulada no entregó nada.
    /// </summary>
    /// <param name="soloFuera">Solo lo que sale de España.</param>
    Task<IReadOnlyList<OperacionPlastico>> EntregasAsync(Guid empresaId, DateOnly desde, DateOnly hasta, bool soloFuera = false, CancellationToken ct = default);

    /// <summary>Lo que quitan las rectificativas de esas fechas en los envases que fabrica la empresa y por los que tributó.</summary>
    Task<IReadOnlyList<RectificacionPlastico>> RectificacionesAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default);
}

/// <summary>Puerto: el plástico de lo que se compra en otros países de la UE. Lo implementa Compras.</summary>
public interface IComprasPlastico
{
    /// <summary>Lo que salió o se facturó hasta esa fecha de proveedores de otro Estado miembro, desde que existe el impuesto.</summary>
    Task<IReadOnlyList<OperacionPlastico>> AdquisicionesAsync(Guid empresaId, DateOnly hasta, CancellationToken ct = default);

    /// <summary>Lo devuelto en esas fechas a proveedores de otro Estado miembro: sale de España igual que una venta fuera.</summary>
    Task<IReadOnlyList<OperacionPlastico>> DevolucionesAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default);
}

/// <summary>Kilos de plástico de un artículo que hay en el almacén a una fecha.</summary>
public sealed record ExistenciaPlastico(Guid ProductoId, string Articulo, ClavePlastico Clave, decimal Kg, decimal KgNoReciclado, RegimenPlastico Regimen);

/// <summary>Los envases que fabrica la empresa, en un periodo: lo que había al empezar, lo que se fabricó y lo que queda.</summary>
/// <param name="Iniciales">Al cierre del día anterior.</param>
/// <param name="SinStock">Artículos que fabrica la empresa y no llevan control de stock: su fabricación no se puede saber.</param>
public sealed record FabricacionPlastico(IReadOnlyList<ExistenciaPlastico> Iniciales, IReadOnlyList<OperacionPlastico> Fabricado, IReadOnlyList<ExistenciaPlastico> Finales,
    IReadOnlyList<string> SinStock);

/// <summary>Puerto: el plástico de lo que fabrica la empresa, según su almacén. Lo implementa Inventario.</summary>
public interface IFabricacionPlastico
{
    Task<FabricacionPlastico> DelPeriodoAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default);
}
