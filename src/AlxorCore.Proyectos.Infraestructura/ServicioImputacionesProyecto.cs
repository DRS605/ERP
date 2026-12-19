using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Proyectos.Aplicacion;

namespace AlxorCore.Proyectos.Infraestructura;

/// <summary>
/// Implementación del puerto <see cref="IImputacionesProyecto"/>: imputa material a un proyecto desde otro
/// módulo (el consumo de almacén). Guarda en su propia unidad de trabajo y falla si el proyecto no existe,
/// no pertenece a la empresa o no está abierto (para que el origen pueda abortar).
/// </summary>
internal sealed class ServicioImputacionesProyecto : IImputacionesProyecto
{
    private readonly IRepositorioProyectos _proyectos;
    private readonly IUnidadDeTrabajoProyectos _unidad;
    private readonly IReloj _reloj;

    public ServicioImputacionesProyecto(IRepositorioProyectos proyectos, IUnidadDeTrabajoProyectos unidad, IReloj reloj)
    {
        _proyectos = proyectos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado> ImputarMaterialAsync(Guid empresaId, Guid proyectoId, Guid productoId, string? nombreArticulo,
        decimal cantidad, decimal costeUnitario, DateOnly fecha, CancellationToken ct = default)
    {
        var p = await _proyectos.ObtenerPorIdAsync(proyectoId, ct).ConfigureAwait(false);
        if (p is null || p.EmpresaId != empresaId)
        {
            return Resultado.Fallo(Error.NoEncontrado("proyecto.no_encontrado", "El proyecto no existe."));
        }

        var r = p.ImputarMaterial(productoId, nombreArticulo, cantidad, costeUnitario, fecha, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }
}
