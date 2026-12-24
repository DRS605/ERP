using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Inventario.Infraestructura;

/// <summary>Implementación del puerto <see cref="IConsultaAlmacenes"/>: los almacenes de la empresa y los que comparte el grupo.</summary>
internal sealed class ConsultaAlmacenes : IConsultaAlmacenes
{
    private readonly IRepositorioAlmacenes _almacenes;

    public ConsultaAlmacenes(IRepositorioAlmacenes almacenes) => _almacenes = almacenes;

    public async Task<string?> NombreAsync(Guid almacenId, CancellationToken ct = default) => (await _almacenes.ObtenerAsync(almacenId, ct).ConfigureAwait(false))?.Nombre;

    public async Task<Direccion?> DireccionAsync(Guid almacenId, CancellationToken ct = default) =>
        (await _almacenes.ObtenerAsync(almacenId, ct).ConfigureAwait(false))?.Direccion is { } d && (d.Calle.Length > 0 || d.Poblacion.Length > 0) ? d : null;

    public async Task<Resultado<string>> ParaServirAsync(Guid almacenId, CancellationToken ct = default)
    {
        if (await _almacenes.ObtenerAsync(almacenId, ct).ConfigureAwait(false) is not { } almacen)
        {
            return Resultado.Fallo<string>(Error.Validacion("almacen.no_encontrado", "El almacén no existe."));
        }

        return almacen switch
        {
            { Activo: false } => No("almacen.inactivo", "está de baja"),
            { Bloqueado: true } => No("almacen.bloqueado", $"está bloqueado ({almacen.MotivoBloqueo})"),
            { Tipo: TipoAlmacen.Transito } => No("almacen.transito", "es de tránsito: la mercancía está de camino"),
            { ParaVentas: false } => No("almacen.no_sirve_ventas", "no sirve ventas"),
            _ => Resultado.Ok(almacen.Nombre),
        };

        Resultado<string> No(string codigo, string porque) =>
            Resultado.Fallo<string>(Error.Validacion(codigo, $"No se puede servir desde {almacen.Nombre} porque {porque}. Selecciona otro almacén."));
    }
}
