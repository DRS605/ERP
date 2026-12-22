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
            .ToDictionary(a => a.Key, a => new ArticuloInventario(a.Value.Id, a.Value.Referencia, a.Value.Nombre, a.Value.Unidad) { Lotes = Reglas(a.Value) });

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
