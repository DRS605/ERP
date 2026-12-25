namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Puerto con el que lo que abona un proveedor se descuenta de lo que se le debe de las facturas que rectifica. Lo implementa Tesorería. Lo que ya estaba pagado, o va en una remesa,
/// queda a favor de la empresa.
/// </summary>
public interface IAbonosDeProveedor
{
    /// <param name="rectificadas">Las facturas con lo que se abona de cada una, en positivo y en su moneda.</param>
    /// <returns>Lo descontado, en la moneda de las facturas.</returns>
    Task<decimal> DescontarAsync(Guid empresaId, Guid abonoId, IReadOnlyList<ParteDeAbono> rectificadas, CancellationToken ct = default);

    /// <summary>Deshace las compensaciones de un abono que se anula: las facturas de las que se descontó vuelven a deberse.</summary>
    /// <returns>False si el proveedor ya ha devuelto dinero: entonces no deshace nada.</returns>
    Task<bool> DeshacerAsync(Guid empresaId, Guid abonoId, CancellationToken ct = default);
}
