namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>
/// Condiciones de un cliente o proveedor en una empresa del grupo (el <i>overlay</i> por empresa): forma de
/// cobro/pago, días hasta el vencimiento, días de pago del mes, la cuenta del tercero por la que se le cobra
/// o se le paga, el banco propio por el que se gira o se paga y, en proveedores, la cuenta de gasto. Las
/// publica Terceros y las consumen Facturación, Gastos, Tesorería y Contabilidad.
/// </summary>
/// <param name="FormaPagoId">Forma de cobro/pago en esta empresa (null = la habitual del tercero).</param>
/// <param name="DiasVencimiento">Días hasta el vencimiento cuando no hay forma de pago (0 = al contado).</param>
/// <param name="DiasPago">Días de pago del mes (hasta tres, ordenados; vacío = sin ajuste).</param>
/// <param name="CuentaBancariaSujetoId">Cuenta bancaria del tercero que se usa en esta empresa (null = su predeterminada).</param>
/// <param name="CuentaBancariaEmpresaId">Banco propio de la empresa por el que se cobra o se paga (null = el predeterminado).</param>
/// <param name="CuentaGasto">Cuenta de gasto por defecto (solo proveedores; null = la de las reglas contables).</param>
public sealed record CondicionesTerceroEnEmpresa(
    Guid? FormaPagoId,
    int DiasVencimiento,
    IReadOnlyList<int> DiasPago,
    Guid? CuentaBancariaSujetoId,
    Guid? CuentaBancariaEmpresaId,
    string? CuentaGasto);

/// <summary>Puerto: condiciones por empresa de clientes y proveedores (null o ausentes si no tienen overlay).</summary>
public interface ICondicionesTerceros
{
    Task<CondicionesTerceroEnEmpresa?> ClienteAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default);

    Task<CondicionesTerceroEnEmpresa?> ProveedorAsync(Guid empresaId, Guid proveedorId, CancellationToken ct = default);

    Task<IReadOnlyDictionary<Guid, CondicionesTerceroEnEmpresa>> ClientesAsync(Guid empresaId, IReadOnlyCollection<Guid> clienteIds, CancellationToken ct = default);

    Task<IReadOnlyDictionary<Guid, CondicionesTerceroEnEmpresa>> ProveedoresAsync(Guid empresaId, IReadOnlyCollection<Guid> proveedorIds, CancellationToken ct = default);
}

/// <summary>
/// Puerto: comprueba las referencias de las condiciones por empresa que viven en otros módulos (la forma de
/// pago en Organización, el banco propio en Tesorería y la cuenta de gasto en Contabilidad). Lo implementa el host.
/// </summary>
public interface IReferenciasCondicionesTercero
{
    /// <summary>Para qué vale la forma de cobro/pago en la empresa (cobros, pagos o ambos), o null si no existe en ella.</summary>
    Task<AlxorCore.Nucleo.Comun.UsoFormaPago?> UsoFormaPagoAsync(Guid empresaId, Guid formaPagoId, CancellationToken ct = default);

    /// <summary>Si la cuenta bancaria es de la empresa y está activa.</summary>
    Task<bool> CuentaBancariaEmpresaActivaAsync(Guid empresaId, Guid cuentaId, CancellationToken ct = default);

    /// <summary>Si la tarifa de venta existe y la usa la empresa.</summary>
    Task<bool> TarifaDeEmpresaAsync(Guid empresaId, Guid tarifaId, CancellationToken ct = default);

    /// <summary>
    /// Por qué la cuenta de gasto no sirve en el plan contable de la empresa, o null si existe o cuelga de una
    /// cuenta suya (en ese caso la subcuenta se da de alta al contabilizar el primer documento).
    /// </summary>
    Task<string?> RevisarCuentaGastoAsync(Guid empresaId, string codigo, CancellationToken ct = default);
}
