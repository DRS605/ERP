using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Inventario.Aplicacion;

namespace AlxorCore.Inventario.Infraestructura;

/// <summary>Implementa <see cref="IConsultaArticulosInventario"/> sobre el módulo Catálogo.</summary>
internal sealed class ConsultaArticulosInventario : IConsultaArticulosInventario
{
    private readonly IConsultaArticulosValorables _articulos;

    public ConsultaArticulosInventario(IConsultaArticulosValorables articulos) => _articulos = articulos;

    public async Task<IReadOnlyDictionary<Guid, ArticuloInventario>> PorIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        (await _articulos.PorIdsAsync(ids, ct).ConfigureAwait(false))
            .ToDictionary(a => a.Key, a => new ArticuloInventario(a.Value.Id, a.Value.Referencia, a.Value.Nombre, a.Value.Unidad));
}
