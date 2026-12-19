using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Proyectos.Aplicacion;

namespace AlxorCore.Proyectos.Infraestructura;

/// <summary>
/// Implementación del puerto <see cref="IProyectosFacturacion"/>: expone los datos facturables de un
/// proyecto y enlaza la factura emitida (registrando el ingreso para el margen). Guarda en su propia
/// unidad de trabajo.
/// </summary>
internal sealed class ServicioProyectosFacturacion : IProyectosFacturacion
{
    private readonly IRepositorioProyectos _proyectos;
    private readonly IUnidadDeTrabajoProyectos _unidad;
    private readonly IReloj _reloj;

    public ServicioProyectosFacturacion(IRepositorioProyectos proyectos, IUnidadDeTrabajoProyectos unidad, IReloj reloj)
    {
        _proyectos = proyectos;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<ProyectoFacturableDto?> ObtenerFacturableAsync(Guid empresaId, Guid proyectoId, CancellationToken ct = default)
    {
        var p = await _proyectos.ObtenerPorIdAsync(proyectoId, ct).ConfigureAwait(false);
        if (p is null || p.EmpresaId != empresaId)
        {
            return null;
        }

        return new ProyectoFacturableDto(p.ClienteId, p.Nombre, p.Estado.ToString(), p.FacturaId is not null,
            p.CosteManoObra, p.CosteMateriales, p.CosteGastos);
    }

    public async Task<Resultado> MarcarFacturadoAsync(Guid empresaId, Guid proyectoId, Guid facturaId, decimal importeBase, CancellationToken ct = default)
    {
        var p = await _proyectos.ObtenerPorIdAsync(proyectoId, ct).ConfigureAwait(false);
        if (p is null || p.EmpresaId != empresaId)
        {
            return Resultado.Fallo(Error.NoEncontrado("proyecto.no_encontrado", "El proyecto no existe."));
        }

        var r = p.Facturar(facturaId, importeBase, _reloj);
        if (r.EsFallo)
        {
            return r;
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    public async Task LiberarFacturaAsync(Guid empresaId, Guid facturaId, CancellationToken ct = default)
    {
        var proyectos = await _proyectos.ListarPorFacturaAsync(empresaId, facturaId, ct).ConfigureAwait(false);
        var liberados = proyectos.Count(p => p.DesenlazarFactura(facturaId, _reloj));
        if (liberados > 0)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }
    }
}
