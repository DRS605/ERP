using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using Microsoft.EntityFrameworkCore;

namespace AlxorCore.Inventario.Infraestructura;

/// <summary>
/// Los envases que fabrica la empresa según el almacén: lo que había al empezar el periodo, lo que entró sin ser una compra y lo que queda. Los
/// kilos salen de la ficha del artículo.
/// </summary>
internal sealed class FabricacionPlasticoInventario : IFabricacionPlastico
{
    private readonly InventarioDbContext _contexto;
    private readonly IArticulosPlastico _articulos;

    public FabricacionPlasticoInventario(InventarioDbContext contexto, IArticulosPlastico articulos)
    {
        _contexto = contexto;
        _articulos = articulos;
    }

    public async Task<FabricacionPlastico> DelPeriodoAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default)
    {
        var fabricados = await _articulos.FabricadosAsync(ct).ConfigureAwait(false);
        var conStock = fabricados.Where(f => f.ControlarStock).ToDictionary(f => f.Articulo.ProductoId, f => f.Articulo);
        var ids = conStock.Keys.ToList();
        var sinStock = fabricados.Where(f => !f.ControlarStock).Select(f => f.Articulo.Nombre).ToList();
        if (ids.Count == 0)
        {
            return new FabricacionPlastico([], [], [], sinStock);
        }

        // La cantidad manda de las existencias de ahora: hacia atrás se quita lo que se movió después.
        var ahora = await _contexto.Existencias.AsNoTracking().Where(e => e.EmpresaId == empresaId && ids.Contains(e.ProductoId))
            .GroupBy(e => e.ProductoId).Select(g => new { g.Key, Cantidad = g.Sum(e => e.Cantidad) })
            .ToDictionaryAsync(g => g.Key, g => g.Cantidad, ct).ConfigureAwait(false);
        var movimientos = _contexto.Movimientos.AsNoTracking().Where(m => m.EmpresaId == empresaId && ids.Contains(m.ProductoId) && m.Fecha >= desde
            && m.Tipo != TipoMovimientoInventario.TraspasoEntrada && m.Tipo != TipoMovimientoInventario.TraspasoSalida);
        var sumas = await movimientos.GroupBy(m => new { m.ProductoId, Despues = m.Fecha > hasta })
            .Select(g => new { g.Key.ProductoId, g.Key.Despues, Cantidad = g.Sum(m => m.Cantidad) }).ToListAsync(ct).ConfigureAwait(false);
        var compras = MotivosEntrada.Compras.ToList();
        var entradas = await movimientos
            .Where(m => m.Tipo == TipoMovimientoInventario.Entrada && m.Cantidad > 0m && m.Fecha <= hasta && (m.Motivo == null || !compras.Contains(m.Motivo))
                && !_contexto.Movimientos.Any(x => x.AnulaMovimientoId == m.Id && x.Fecha <= hasta)
                // Las existencias con las que se empieza a usar el programa no se han fabricado en el periodo.
                && !_contexto.DocumentosAlmacen.Any(d => d.Id == m.OrigenId && _contexto.MotivosAlmacen.Any(x => x.Id == d.MotivoId && x.Clase == ClaseMotivoAlmacen.Inicial)))
            .OrderBy(m => m.Fecha).ThenBy(m => m.CreadoEn)
            .Select(m => new { m.Id, m.ProductoId, m.Fecha, m.Cantidad, m.Motivo, m.Referencia, m.Lote }).ToListAsync(ct).ConfigureAwait(false);

        decimal Despues(Guid id) => sumas.Where(s => s.ProductoId == id && s.Despues).Sum(s => s.Cantidad);
        decimal Dentro(Guid id) => sumas.Where(s => s.ProductoId == id && !s.Despues).Sum(s => s.Cantidad);
        var finales = ids.ToDictionary(id => id, id => ahora.GetValueOrDefault(id) - Despues(id));
        return new FabricacionPlastico(
            Existencias(id => finales[id] - Dentro(id)),
            entradas.ConvertAll(e => Operacion(conStock[e.ProductoId], e.Id, e.Fecha, e.Cantidad, e.Referencia ?? (e.Lote is { Length: > 0 } lote ? $"Lote {lote}" : e.Motivo ?? "Entrada en almacén"))),
            Existencias(id => finales[id]), sinStock);

        List<ExistenciaPlastico> Existencias(Func<Guid, decimal> cantidad) => fabricados.Where(f => f.ControlarStock)
            .Select(f => (f.Articulo, Cantidad: cantidad(f.Articulo.ProductoId))).Where(x => x.Cantidad != 0m)
            .Select(x => new ExistenciaPlastico(x.Articulo.ProductoId, x.Articulo.Nombre, x.Articulo.Plastico.Clave, x.Cantidad * x.Articulo.Plastico.Kg,
                x.Cantidad * x.Articulo.Plastico.KgNoReciclado, x.Articulo.Plastico.Regimen)).ToList();
    }

    private static OperacionPlastico Operacion(PlasticoDeArticulo articulo, Guid movimientoId, DateOnly fecha, decimal cantidad, string documento) =>
        new(DocumentoPlastico.Almacen, movimientoId, documento, fecha, articulo.ProductoId, articulo.Nombre, articulo.Plastico.Clave, cantidad * articulo.Plastico.Kg,
            cantidad * articulo.Plastico.KgNoReciclado, articulo.Plastico.Regimen, Fabricado: true);
}
