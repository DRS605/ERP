using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Las existencias de un artículo a una fecha, sumando almacenes, ubicaciones y lotes.</summary>
/// <param name="CuentaPorClase">Cuenta de existencias de su clase (300 mercaderías, 310 materias primas…), por si ni él ni su familia tienen una.</param>
public sealed record ExistenciaValorada(
    Guid ProductoId, string? Referencia, string Nombre, decimal Cantidad, decimal CosteUnitario, decimal Valor, string CuentaPorClase);

/// <summary>
/// Puerto: las existencias de la empresa a una fecha, valoradas con su método (estándar, última compra, PMP o FIFO). Lo
/// implementa Inventario y lo usa Contabilidad para regularizar existencias. Trae también los artículos con stock negativo.
/// </summary>
public interface IValoracionExistencias
{
    Task<(MetodoValoracion Metodo, IReadOnlyList<ExistenciaValorada> Existencias)> ValorarAsync(Guid empresaId, DateOnly fecha, CancellationToken ct = default);
}
