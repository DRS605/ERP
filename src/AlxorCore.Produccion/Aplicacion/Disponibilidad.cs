using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Produccion.Aplicacion;

/// <summary>Disponibilidad de un componente de la orden: lo necesario, el físico y lo que falta.</summary>
public sealed record DisponibilidadComponenteDto(Guid ComponenteId, string Nombre, decimal Necesaria, decimal Fisico, decimal Falta);

/// <summary>Disponibilidad de componentes de una orden: si se puede fabricar ya y el detalle por componente.</summary>
public sealed record DisponibilidadOrdenDto(Guid OrdenId, bool Completa, IReadOnlyList<DisponibilidadComponenteDto> Componentes);

/// <summary>
/// Comprueba si hay stock físico suficiente de los componentes de una orden de fabricación. Permite ver
/// antes de iniciar/terminar qué falta por comprar o fabricar.
/// </summary>
public sealed class ComprobarDisponibilidadOrden
{
    private readonly IRepositorioOrdenes _ordenes;
    private readonly IExistenciasConsulta _existencias;

    public ComprobarDisponibilidadOrden(IRepositorioOrdenes ordenes, IExistenciasConsulta existencias)
    {
        _ordenes = ordenes;
        _existencias = existencias;
    }

    public async Task<Resultado<DisponibilidadOrdenDto>> EjecutarAsync(Guid empresaId, Guid ordenId, CancellationToken ct = default)
    {
        var orden = await _ordenes.ObtenerPorIdAsync(ordenId, ct).ConfigureAwait(false);
        if (orden is null)
        {
            return Resultado.Fallo<DisponibilidadOrdenDto>(Error.NoEncontrado("orden.no_encontrada", "No se encontró la orden."));
        }

        var ids = orden.Componentes.Select(c => c.ComponenteId).Distinct().ToList();
        var fisico = await _existencias.FisicoPorProductoAsync(empresaId, ids, ct).ConfigureAwait(false);

        var detalle = orden.Componentes
            .GroupBy(c => (c.ComponenteId, c.Nombre))
            .Select(g =>
            {
                var necesaria = Math.Round(g.Sum(x => x.CantidadTotal), 3, MidpointRounding.AwayFromZero);
                var f = fisico.GetValueOrDefault(g.Key.ComponenteId, 0m);
                var falta = Math.Round(Math.Max(0m, necesaria - f), 3, MidpointRounding.AwayFromZero);
                return new DisponibilidadComponenteDto(g.Key.ComponenteId, g.Key.Nombre, necesaria, f, falta);
            })
            .OrderByDescending(d => d.Falta).ThenBy(d => d.Nombre)
            .ToList();

        return Resultado.Ok(new DisponibilidadOrdenDto(ordenId, detalle.All(d => d.Falta <= 0m), detalle));
    }
}
