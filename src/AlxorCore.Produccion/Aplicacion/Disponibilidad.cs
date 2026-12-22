using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Produccion.Aplicacion;

/// <summary>Disponibilidad de un componente de la orden: lo necesario, lo que hay sin caducar en el almacén de la orden y lo que falta.</summary>
public sealed record DisponibilidadComponenteDto(Guid ComponenteId, string Nombre, decimal Necesaria, decimal Fisico, decimal Falta);

/// <summary>Disponibilidad de componentes de una orden: si se puede fabricar ya y el detalle por componente.</summary>
/// <param name="Trazabilidad">Cómo se lleva lo que se fabrica: Ninguna, Lote o Serie. Es lo que hay que indicar al terminar.</param>
/// <param name="LotePropuesto">El lote que tomará si no se indica otro (solo si va por lote).</param>
public sealed record DisponibilidadOrdenDto(Guid OrdenId, bool Completa, IReadOnlyList<DisponibilidadComponenteDto> Componentes,
    string Trazabilidad, string? LotePropuesto, int? VidaUtilDias);

/// <summary>
/// Comprueba si hay stock suficiente de los componentes de una orden de fabricación en su almacén, sin contar lo caducado,
/// que es lo que se gastará al terminarla. Permite ver antes de iniciar/terminar qué falta por comprar o fabricar.
/// </summary>
public sealed class ComprobarDisponibilidadOrden
{
    private readonly IRepositorioOrdenes _ordenes;
    private readonly IMontajeProduccion _montaje;

    public ComprobarDisponibilidadOrden(IRepositorioOrdenes ordenes, IMontajeProduccion montaje)
    {
        _ordenes = ordenes;
        _montaje = montaje;
    }

    public async Task<Resultado<DisponibilidadOrdenDto>> EjecutarAsync(Guid empresaId, Guid ordenId, CancellationToken ct = default)
    {
        var orden = await _ordenes.ObtenerPorIdAsync(ordenId, ct).ConfigureAwait(false);
        if (orden is null)
        {
            return Resultado.Fallo<DisponibilidadOrdenDto>(Error.NoEncontrado("orden.no_encontrada", "No se encontró la orden."));
        }

        var ids = orden.Componentes.Select(c => c.ComponenteId).Distinct().ToList();
        var fisico = await _montaje.UtilizableAsync(empresaId, orden.AlmacenId, ids, ct).ConfigureAwait(false);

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

        var reglas = await _montaje.ReglasAsync(orden.ProductoId, ct).ConfigureAwait(false);
        return Resultado.Ok(new DisponibilidadOrdenDto(ordenId, detalle.All(d => d.Falta <= 0m), detalle,
            reglas.Trazabilidad, reglas.Trazabilidad == "Lote" ? orden.NumeroCompleto : null, reglas.VidaUtilDias));
    }
}
