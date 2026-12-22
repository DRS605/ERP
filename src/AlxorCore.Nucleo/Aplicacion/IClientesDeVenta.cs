namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Lo que hace falta saber de un cliente para ponerle precio en una empresa.</summary>
/// <param name="TarifaId">Su tarifa en la empresa: la que tiene solo en ella o, si no, la de su ficha. Null = la de por defecto.</param>
/// <param name="TipoId">Su tipo de cliente en el maestro. Null = sin tipo.</param>
public sealed record ClienteDeVenta(Guid Id, string Nombre, Guid? TarifaId, Guid? TipoId, string? Tipo);

/// <summary>Puerto: los clientes y sus tipos, para los precios de venta de Catálogo. Lo implementa Terceros.</summary>
public interface IClientesDeVenta
{
    Task<ClienteDeVenta?> ObtenerAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default);

    /// <summary>Código y nombre de esos clientes. Los que no existen no salen.</summary>
    Task<IReadOnlyDictionary<Guid, (string? Codigo, string Nombre)>> ClientesAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>El nombre de esos tipos, si se aplican a clientes.</summary>
    Task<IReadOnlyDictionary<Guid, string>> TiposAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);
}
