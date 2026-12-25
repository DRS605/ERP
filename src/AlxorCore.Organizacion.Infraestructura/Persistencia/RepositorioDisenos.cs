using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Organizacion.Infraestructura.Persistencia;

internal sealed class RepositorioDisenos(OrganizacionDbContext contexto) : IRepositorioDisenos
{
    public void Agregar(DisenoImpreso diseno) => contexto.Disenos.Add(diseno);

    public void Eliminar(DisenoImpreso diseno) => contexto.Disenos.Remove(diseno);

    public Task<DisenoImpreso?> ObtenerAsync(Guid id, CancellationToken ct = default) => contexto.Disenos.SingleOrDefaultAsync(d => d.Id == id, ct);

    public async Task<IReadOnlyList<DisenoResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
        await contexto.Disenos.AsNoTracking().Where(d => d.EmpresaId == empresaId).OrderBy(d => d.Nombre)
            .Select(d => new DisenoResumen(d.Id, d.Documento, d.Nombre, d.Correcto, d.Version, d.CambiadoPor, d.ActualizadoEn)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<bool> HayOtroAsync(Guid empresaId, TipoDocumento documento, string nombre, Guid? exceptoId, CancellationToken ct = default) =>
        (await contexto.Disenos.Where(d => d.EmpresaId == empresaId && d.Documento == documento && d.Id != exceptoId).Select(d => d.Nombre).ToListAsync(ct).ConfigureAwait(false))
            .Exists(n => n.Equals(nombre, StringComparison.OrdinalIgnoreCase));

    public void Agregar(VersionDiseno version) => contexto.VersionesDiseno.Add(version);

    public async Task<IReadOnlyList<VersionDisenoResumen>> VersionesAsync(Guid disenoId, CancellationToken ct = default) =>
        await contexto.VersionesDiseno.AsNoTracking().Where(v => v.DisenoId == disenoId).OrderByDescending(v => v.Numero)
            .Select(v => new VersionDisenoResumen(v.Numero, v.Nota, v.GuardadoPor, v.GuardadoEn)).ToListAsync(ct).ConfigureAwait(false);

    public Task<VersionDiseno?> VersionAsync(Guid disenoId, int numero, CancellationToken ct = default) =>
        contexto.VersionesDiseno.AsNoTracking().SingleOrDefaultAsync(v => v.DisenoId == disenoId && v.Numero == numero, ct);

    public Task PodarVersionesAsync(Guid disenoId, int anterioresA, CancellationToken ct = default) =>
        contexto.VersionesDiseno.Where(v => v.DisenoId == disenoId && v.Numero < anterioresA).ExecuteDeleteAsync(ct);

    public void Agregar(AsignacionDiseno asignacion) => contexto.AsignacionesDiseno.Add(asignacion);

    public void Eliminar(AsignacionDiseno asignacion) => contexto.AsignacionesDiseno.Remove(asignacion);

    public async Task<IReadOnlyList<AsignacionDiseno>> AsignacionesAsync(Guid empresaId, TipoDocumento? documento = null, CancellationToken ct = default) =>
        await contexto.AsignacionesDiseno.Where(a => a.EmpresaId == empresaId && (documento == null || a.Documento == documento)).OrderBy(a => a.CreadoEn).ToListAsync(ct).ConfigureAwait(false);

    public void Agregar(ImagenImpreso imagen) => contexto.ImagenesImpreso.Add(imagen);

    public void Eliminar(ImagenImpreso imagen) => contexto.ImagenesImpreso.Remove(imagen);

    public Task<ImagenImpreso?> ImagenAsync(Guid id, CancellationToken ct = default) => contexto.ImagenesImpreso.SingleOrDefaultAsync(i => i.Id == id, ct);

    public async Task<IReadOnlyList<ImagenImpresoResumen>> ImagenesAsync(Guid empresaId, CancellationToken ct = default) =>
        await contexto.ImagenesImpreso.AsNoTracking().Where(i => i.EmpresaId == empresaId).OrderBy(i => i.Nombre)
            .Select(i => new ImagenImpresoResumen(i.Id, i.Nombre, i.Tipo, i.Tamano, i.Ancho, i.Alto, i.CreadoEn)).ToListAsync(ct).ConfigureAwait(false);

    public async Task<IReadOnlyDictionary<Guid, byte[]>> ContenidosAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        ids.Count == 0 ? new Dictionary<Guid, byte[]>()
            : await contexto.ImagenesImpreso.AsNoTracking().Where(i => i.EmpresaId == empresaId && ids.Contains(i.Id)).ToDictionaryAsync(i => i.Id, i => i.Contenido, ct).ConfigureAwait(false);

    public async Task<IReadOnlyList<string>> DisenosConImagenAsync(Guid empresaId, Guid imagenId, CancellationToken ct = default)
    {
        var id = imagenId.ToString("D");
        return await contexto.Disenos.AsNoTracking().Where(d => d.EmpresaId == empresaId && d.Contenido.Contains(id)).OrderBy(d => d.Nombre).Select(d => d.Nombre).ToListAsync(ct).ConfigureAwait(false);
    }
}
