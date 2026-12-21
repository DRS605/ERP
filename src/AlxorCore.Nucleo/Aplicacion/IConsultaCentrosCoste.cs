namespace AlxorCore.Nucleo.Aplicacion;

/// <summary>Un centro de coste de la empresa.</summary>
public sealed record CentroCosteRef(Guid Id, string Codigo, string Nombre, bool Activo)
{
    /// <summary>Cómo se enseña: «CC01 · Oficina».</summary>
    public string Texto => $"{Codigo} · {Nombre}";
}

/// <summary>Puerto: los centros de coste de una empresa, para los módulos que imputan a ellos sin depender de Analítica.</summary>
public interface IConsultaCentrosCoste
{
    /// <summary>Todos, también los inactivos (pueden tener importes), por código.</summary>
    Task<IReadOnlyList<CentroCosteRef>> ListarAsync(Guid empresaId, CancellationToken ct = default);

    /// <summary>El centro pedido, o null si no existe en la empresa.</summary>
    Task<CentroCosteRef?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);
}
