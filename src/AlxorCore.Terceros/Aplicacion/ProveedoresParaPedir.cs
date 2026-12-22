using AlxorCore.Terceros.Dominio;

namespace AlxorCore.Terceros.Aplicacion;

/// <summary>Los proveedores del grupo, separados en los que hoy admiten un pedido y los que no.</summary>
/// <param name="Vetados">Por qué no se les puede pedir a los que están de baja o bloqueados.</param>
public sealed record ProveedoresPorDisponibilidad(IReadOnlyDictionary<Guid, ProveedorDto> Disponibles, IReadOnlyDictionary<Guid, string> Vetados)
{
    /// <summary>Los días que tarda cada uno de los disponibles, según su ficha.</summary>
    public IReadOnlyDictionary<Guid, int?> Plazos => Disponibles.ToDictionary(p => p.Key, p => p.Value.PlazoEntregaDias);
}

/// <summary>A qué proveedores se puede pedir hoy: los que están de alta y sin bloqueo para pedidos de compra en la empresa.</summary>
public sealed class ProveedoresParaPedir
{
    private readonly IConsultaProveedores _proveedores;
    private readonly ControlBloqueosTercero _bloqueos;

    public ProveedoresParaPedir(IConsultaProveedores proveedores, ControlBloqueosTercero bloqueos)
    {
        _proveedores = proveedores;
        _bloqueos = bloqueos;
    }

    public async Task<ProveedoresPorDisponibilidad> ListarAsync(Guid grupoId, CancellationToken ct = default)
    {
        var todos = await _proveedores.ListarAsync(grupoId, incluirInactivos: true, ct: ct).ConfigureAwait(false);
        var bloqueados = await _bloqueos.VetadosAsync(todos.Where(p => p.Activo).Select(TerceroControlado.De), ProcesoBloqueado.PedidosCompra, null, soloConsulta: true, ct).ConfigureAwait(false);
        var vetados = new Dictionary<Guid, string>();
        foreach (var p in todos)
        {
            if (!p.Activo)
            {
                vetados[p.Id] = TerceroDeBaja.Proveedor(p.Nombre).Mensaje;
            }
            else if (p.SujetoId is { } sujeto && bloqueados.TryGetValue(sujeto, out var motivo))
            {
                vetados[p.Id] = motivo;
            }
        }

        return new ProveedoresPorDisponibilidad(todos.Where(p => !vetados.ContainsKey(p.Id)).ToDictionary(p => p.Id), vetados);
    }
}
