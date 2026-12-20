using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Api.Comun;

/// <summary>
/// Nombres de las familias de artículos (Catálogo) para las comisiones particulares de los comerciales (Terceros, que
/// solo conoce el núcleo). Se muestra la ruta completa («Fruta › Cítricos») para distinguir subfamilias homónimas.
/// </summary>
internal sealed class FamiliasArticulo : IFamiliasArticulo
{
    private readonly IConsultaFamilias _familias;

    public FamiliasArticulo(IConsultaFamilias familias) => _familias = familias;

    public async Task<IReadOnlyDictionary<Guid, string>> NombresAsync(IReadOnlyCollection<Guid> familiaIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(familiaIds);
        var nombres = new Dictionary<Guid, string>();
        foreach (var id in familiaIds.Distinct())
        {
            if (await _familias.ObtenerAsync(id, ct).ConfigureAwait(false) is { } f)
            {
                nombres[id] = string.IsNullOrWhiteSpace(f.RutaCompleta) ? f.Nombre : f.RutaCompleta;
            }
        }

        return nombres;
    }
}
