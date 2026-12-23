using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Las existencias de un artículo a una fecha, sumando almacenes, ubicaciones y lotes. Lo que hay en almacenes con su propia cuenta va aparte.</summary>
/// <param name="CuentaPorClase">Cuenta de existencias de su clase (300 mercaderías, 310 materias primas…), por si ni él ni su familia tienen una.</param>
public sealed record ExistenciaValorada(
    Guid ProductoId, string? Referencia, string Nombre, decimal Cantidad, decimal CosteUnitario, decimal Valor, string CuentaPorClase)
{
    /// <summary>La cuenta de existencias del almacén en el que están: manda sobre la del artículo. Null si no tiene.</summary>
    public string? CuentaDeAlmacen { get; init; }
}

/// <summary>Una entrada en el almacén con lo que costó cada unidad.</summary>
/// <param name="Documento">El albarán o la factura. Null = no se anotó.</param>
public sealed record EntradaConCoste(DateOnly Fecha, decimal Cantidad, decimal Coste, string? Motivo, string? Documento);

/// <summary>Lo que hay ahora de un artículo y lo que cuesta cada unidad según sus entradas en el almacén.</summary>
/// <param name="Metodo">El de la empresa, con el que está calculado el valor.</param>
/// <param name="Medio">Coste medio ponderado. Null = nunca ha entrado con un coste.</param>
/// <param name="Fifo">El de la entrada más antigua que queda.</param>
/// <param name="Ultima">La última entrada con coste. Lo que vuelve al anular un consumo no cuenta.</param>
public sealed record CostesDeAlmacen(MetodoValoracion Metodo, decimal Cantidad, decimal Valor, decimal? Medio, decimal? Fifo, EntradaConCoste? Ultima);

/// <summary>
/// Puerto: las existencias de la empresa a una fecha, valoradas con su método (estándar, última compra, PMP o FIFO). Lo
/// implementa Inventario y lo usa Contabilidad para regularizar existencias. Trae también los artículos con stock negativo.
/// </summary>
public interface IValoracionExistencias
{
    Task<(MetodoValoracion Metodo, IReadOnlyList<ExistenciaValorada> Existencias)> ValorarAsync(Guid empresaId, DateOnly fecha, CancellationToken ct = default);

    /// <summary>
    /// Lo que cuesta hoy una unidad de cada artículo según sus entradas en el almacén, con el método que se diga (la última compra, el
    /// medio…). No salen los que nunca han entrado con un coste.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, decimal>> CostesAsync(Guid empresaId, MetodoValoracion metodo, CancellationToken ct = default);

    /// <summary>Los costes de un artículo con cada método, para compararlos.</summary>
    Task<CostesDeAlmacen> DeArticuloAsync(Guid empresaId, Guid productoId, CancellationToken ct = default);
}
