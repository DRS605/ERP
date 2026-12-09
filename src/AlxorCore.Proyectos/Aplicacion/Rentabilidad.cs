using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Proyectos.Aplicacion;

/// <summary>Rentabilidad de un proyecto: coste real, lo facturado y el margen (ingreso − coste).</summary>
public sealed record RentabilidadProyectoDto(
    Guid Id, int Ejercicio, int Numero, string Nombre, string? ClienteNombre, string Estado,
    decimal CosteReal, decimal ImporteFacturado, decimal? Margen, bool Facturado);

/// <summary>Rentabilidad de la cartera de proyectos: totales y detalle por proyecto.</summary>
public sealed record RentabilidadProyectosDto(
    decimal TotalCoste, decimal TotalFacturado, decimal TotalMargen, decimal MargenPorcentaje,
    IReadOnlyList<RentabilidadProyectoDto> Proyectos);

/// <summary>
/// Caso de uso: rentabilidad de los proyectos (coste vs. facturado vs. margen), para el cuadro de mando.
/// Excluye los cancelados y los proyectos sin coste ni facturación (vacíos).
/// </summary>
public sealed class RentabilidadProyectos
{
    private readonly IRepositorioProyectos _repo;

    public RentabilidadProyectos(IRepositorioProyectos repo) => _repo = repo;

    public async Task<RentabilidadProyectosDto> EjecutarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var proyectos = (await _repo.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .Where(p => p.Estado != "Cancelado" && (p.CosteReal > 0m || p.ImporteFacturado > 0m))
            .Select(p => new RentabilidadProyectoDto(p.Id, p.Ejercicio, p.Numero, p.Nombre, p.ClienteNombre, p.Estado,
                p.CosteReal, p.ImporteFacturado, p.Margen, p.FacturaId is not null))
            .OrderByDescending(p => p.Margen ?? decimal.MinValue).ThenByDescending(p => p.CosteReal)
            .ToList();

        var totalCoste = Redondeo.Dos(proyectos.Sum(p => p.CosteReal));
        var totalFacturado = Redondeo.Dos(proyectos.Sum(p => p.ImporteFacturado));
        var totalMargen = Redondeo.Dos(proyectos.Where(p => p.Facturado).Sum(p => p.Margen ?? 0m));
        var margenPct = totalFacturado > 0m ? Redondeo.Dos(totalMargen / totalFacturado * 100m) : 0m;

        return new RentabilidadProyectosDto(totalCoste, totalFacturado, totalMargen, margenPct, proyectos);
    }
}
