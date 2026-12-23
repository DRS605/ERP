using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Inventario.Aplicacion;

namespace AlxorCore.Inventario.Infraestructura;

/// <summary>Implementa <see cref="IConsultaArticulosInventario"/> sobre el módulo Catálogo.</summary>
internal sealed class ConsultaArticulosInventario : IConsultaArticulosInventario
{
    private readonly IConsultaArticulosValorables _articulos;

    public ConsultaArticulosInventario(IConsultaArticulosValorables articulos) => _articulos = articulos;

    public async Task<IReadOnlyDictionary<Guid, ArticuloInventario>> PorIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
        (await _articulos.PorIdsAsync(ids, ct).ConfigureAwait(false))
            .ToDictionary(a => a.Key, a => new ArticuloInventario(a.Value.Id, a.Value.Referencia, a.Value.Nombre, a.Value.Unidad)
            {
                Lotes = Reglas(a.Value), Kilos = a.Value.Kilos, Metros = a.Value.Metros,
            });

    public Task<IReadOnlyList<Guid>> QueCoincidenAsync(string texto, CancellationToken ct = default) => _articulos.QueCoincidenAsync(texto, ct);

    public Task<IReadOnlyList<Guid>> FamiliasDeArticuloAsync(Guid productoId, CancellationToken ct = default) => _articulos.FamiliasDeArticuloAsync(productoId, ct);

    public Task<IReadOnlyList<Guid>> FamiliasDesdeAsync(Guid familiaId, CancellationToken ct = default) => _articulos.FamiliasDesdeAsync(familiaId, ct);

    public Task<(IReadOnlyList<Guid> Articulos, IReadOnlyList<string> Familias)> DeFamiliasAsync(IReadOnlyCollection<Guid> familias, CancellationToken ct = default) => _articulos.DeFamiliasAsync(familias, ct);

    private static LotesArticulo Reglas(ArticuloValorable a) => new(
        a.Seguimiento switch
        {
            SeguimientoArticulo.Lote => TrazabilidadArticulo.Lote,
            SeguimientoArticulo.Serie => TrazabilidadArticulo.Serie,
            _ => TrazabilidadArticulo.Ninguna,
        },
        a.Lotes.VidaUtilDias,
        a.Lotes.DiasMinimosVida,
        a.Lotes.Salida == OrdenSalidaLote.Antiguedad ? SalePrimero.ElMasAntiguo : SalePrimero.ElQueAntesCaduca);
}
