namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Tipo de IVA resuelto en su forma básica: código normalizado, porcentaje aplicable y, si procede,
/// recargo de equivalencia. Es la proyección que necesitan los módulos distintos de la factura de venta
/// (gastos, recepción, facturas recurrentes, contabilización), que no manejan las casuísticas de
/// repercusión/mención propias de la emisión.
/// </summary>
public readonly record struct IvaBasico(string Codigo, decimal Porcentaje, decimal RecargoEquivalencia);

/// <summary>
/// Puerto: resuelve un código de IVA en el <b>catálogo editable de la empresa</b> y devuelve su
/// porcentaje aplicable. Lo publica Catálogo a partir de sus tipos de IVA. Devuelve <c>null</c> si la
/// empresa no tiene ese código configurado, para que el llamante recurra al catálogo estatal fijo
/// (<see cref="AlxorCore.Nucleo.Comun.Impuesto"/>). A diferencia del puerto rico que consume Facturación,
/// no expone clase ni mención: solo el número, que es lo que necesitan los demás módulos.
/// </summary>
public interface IResolverIvaBasico
{
    Task<IvaBasico?> ResolverAsync(Guid empresaId, string codigo, CancellationToken ct = default);
}
