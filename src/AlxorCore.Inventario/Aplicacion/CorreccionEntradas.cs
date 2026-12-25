using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>
/// Corrige lo que entró con un documento que después cambia (otra cantidad, otro lote, otro almacén, otro precio) o se anula. Lo que no cambia se queda como
/// está; si solo cambia el precio, se corrige el coste de su movimiento; lo demás se deshace y vuelve a entrar. No se puede quitar lo que ya no está donde entró.
/// </summary>
public sealed class CorreccionEntradas
{
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly EntradasStock _entradas;
    private readonly StockPorLotes _stock;
    private readonly IValoracionArticulos _valoracion;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public CorreccionEntradas(IRepositorioExistencias existencias, IRepositorioMovimientos movimientos, EntradasStock entradas, StockPorLotes stock, IValoracionArticulos valoracion,
        IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _existencias = existencias;
        _movimientos = movimientos;
        _entradas = entradas;
        _stock = stock;
        _valoracion = valoracion;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>Los números de serie que están en el almacén porque entraron con ese documento.</summary>
    public async Task<IReadOnlySet<(Guid ProductoId, string Serie)>> YaDentroAsync(Guid empresaId, DocumentoOrigen documento, CancellationToken ct = default) =>
        YaDentro(await _movimientos.VigentesDelDocumentoAsync(empresaId, documento, ct).ConfigureAwait(false));

    /// <summary>Deshace todo lo que entró con el documento, con fecha de hoy.</summary>
    /// <returns>Los artículos que han cambiado.</returns>
    public Task<Resultado<IReadOnlyCollection<Guid>>> AnularAsync(Guid empresaId, DocumentoOrigen documento, CancellationToken ct = default) =>
        CambiarAsync(empresaId, documento, [], m => m.Anular(_reloj), ct);

    /// <summary>Deja lo que entró con el documento como dice ahora. Lo que se deshace lleva la fecha con la que se apuntó: nunca fue así.</summary>
    /// <param name="ahora">Todas sus entradas, con la cantidad de cada lote.</param>
    /// <returns>Los artículos que han cambiado.</returns>
    public Task<Resultado<IReadOnlyCollection<Guid>>> RehacerAsync(Guid empresaId, DocumentoOrigen documento, IReadOnlyList<OrdenEntrada> ahora, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ahora);
        return CambiarAsync(empresaId, documento, ahora, m => m.Corregir(_reloj), ct);
    }

    /// <summary>
    /// Corrige lo que cuesta lo que entró con el documento, sin mover nada: ha llegado una factura con otro importe. Cada entrada se busca por su artículo, su lote y su cantidad.
    /// </summary>
    /// <param name="ahora">Todas sus entradas, con el coste que han de tener.</param>
    /// <returns>Los artículos cuyo coste ha cambiado.</returns>
    public async Task<IReadOnlyCollection<Guid>> CorregirCostesAsync(Guid empresaId, DocumentoOrigen documento, IReadOnlyList<OrdenEntrada> ahora, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(ahora);
        var quedan = (await _movimientos.VigentesDelDocumentoAsync(empresaId, documento, ct).ConfigureAwait(false)).Where(m => m.Cantidad > 0m).ToList();
        var tocados = new HashSet<Guid>();
        foreach (var orden in ahora.SelectMany(PorLotes))
        {
            var suyos = quedan.Where(m => m.ProductoId == orden.ProductoId && m.Cantidad == ReglaReparto.Redondear(orden.Cantidad) && string.Equals(m.Lote, orden.Lotes?[0].Codigo, StringComparison.Ordinal)).ToList();
            if ((suyos.Find(m => m.AlmacenId == orden.AlmacenId) ?? suyos.FirstOrDefault()) is not { } suyo)
            {
                continue;
            }

            quedan.Remove(suyo);
            if (await CorregirCosteAsync(empresaId, suyo, orden, ct).ConfigureAwait(false))
            {
                tocados.Add(orden.ProductoId);
            }
        }

        if (tocados.Count > 0)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return tocados;
    }

    private async Task<Resultado<IReadOnlyCollection<Guid>>> CambiarAsync(Guid empresaId, DocumentoOrigen documento, IReadOnlyList<OrdenEntrada> ahora, Func<MovimientoInventario, MovimientoInventario> deshacer, CancellationToken ct)
    {
        var sobran = (await _movimientos.VigentesDelDocumentoAsync(empresaId, documento, ct).ConfigureAwait(false)).Where(m => m.Cantidad > 0m).ToList();
        var yaDentro = YaDentro(sobran);
        var tocados = new HashSet<Guid>();
        var faltan = new List<OrdenEntrada>();
        foreach (var orden in ahora.SelectMany(PorLotes))
        {
            var igual = sobran.Find(m => m.ProductoId == orden.ProductoId && m.AlmacenId == orden.AlmacenId && m.Cantidad == ReglaReparto.Redondear(orden.Cantidad) && m.Fecha == orden.Fecha
                && string.Equals(m.Lote, orden.Lotes?[0].Codigo, StringComparison.Ordinal));
            if (igual is null)
            {
                faltan.Add(orden);
                continue;
            }

            sobran.Remove(igual);
            if (await CorregirCosteAsync(empresaId, igual, orden, ct).ConfigureAwait(false))
            {
                tocados.Add(orden.ProductoId);
            }
        }

        // Primero entra lo nuevo y después sale lo de antes: si ya se ha gastado una parte, solo importa la diferencia.
        foreach (var orden in faltan)
        {
            var sitio = sobran.Find(m => m.ProductoId == orden.ProductoId && m.AlmacenId == orden.AlmacenId)?.UbicacionId;
            var estimado = orden.CosteUnitario is null ? await _valoracion.ValorUnitarioAsync(empresaId, orden.ProductoId, ct: ct).ConfigureAwait(false) : (decimal?)null;
            var entrada = await _entradas.EntrarAsync(empresaId, orden with { UbicacionId = orden.UbicacionId ?? sitio, CosteEstimado = estimado, Documento = documento }, yaDentro, ct).ConfigureAwait(false);
            if (entrada.EsFallo)
            {
                return Resultado.Fallo<IReadOnlyCollection<Guid>>(entrada.Error);
            }

            tocados.Add(orden.ProductoId);
        }

        foreach (var m in sobran)
        {
            var e = await _existencias.ObtenerAsync(empresaId, m.ProductoId, m.AlmacenId, m.UbicacionId, m.Lote, ct).ConfigureAwait(false);
            if (e is null || e.Disminuir(m.Cantidad).EsFallo)
            {
                var falta = await _stock.FaltaAsync(empresaId, m.ProductoId, m.AlmacenId, m.UbicacionId, m.Lote, e, ct).ConfigureAwait(false);
                return Resultado.Fallo<IReadOnlyCollection<Guid>>(Error.Conflicto("inventario.ya_no_esta", $"Parte de la mercancía recibida ya no está en su ubicación. {falta.Mensaje}"));
            }

            _movimientos.Agregar(deshacer(m));
            tocados.Add(m.ProductoId);
        }

        if (tocados.Count > 0)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return Resultado.Ok<IReadOnlyCollection<Guid>>(tocados);
    }

    /// <returns>Si ha cambiado.</returns>
    private async Task<bool> CorregirCosteAsync(Guid empresaId, MovimientoInventario m, OrdenEntrada orden, CancellationToken ct)
    {
        if (orden.CosteUnitario is { } coste ? !m.CosteEstimado && m.CosteUnitario == Redondeo.Precio(coste) : m.CosteEstimado || m.CosteUnitario is null)
        {
            return false;
        }

        m.CorregirCoste(orden.CosteUnitario ?? await _valoracion.ValorUnitarioAsync(empresaId, orden.ProductoId, ct: ct).ConfigureAwait(false), estimado: orden.CosteUnitario is null);
        return true;
    }

    private static IEnumerable<OrdenEntrada> PorLotes(OrdenEntrada orden) =>
        orden.Lotes is not { Count: > 0 } lotes ? [orden with { Lotes = null }] : lotes.Select(l => orden with { Cantidad = l.Cantidad ?? (lotes.Count == 1 ? orden.Cantidad : 1m), Lotes = [l] });

    private static HashSet<(Guid ProductoId, string Serie)> YaDentro(IEnumerable<MovimientoInventario> movimientos) =>
        movimientos.Where(m => m is { Lote: not null, Cantidad: > 0m }).Select(m => (m.ProductoId, m.Lote!)).ToHashSet();
}
