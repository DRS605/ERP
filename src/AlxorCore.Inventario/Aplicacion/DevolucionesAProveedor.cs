using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>Lo que se devuelve a un proveedor con una línea de un documento, en unidades del stock.</summary>
/// <param name="LineaId">La línea del documento: con ella se encuentran después sus movimientos.</param>
/// <param name="Lotes">De qué lotes sale, con lo de cada uno. Vacío = el artículo no va por lote.</param>
/// <param name="AlmacenId">Del que sale. Null = de aquel en el que entró y, si no se sabe, del de por defecto.</param>
/// <param name="EntroCon">El documento con el que entró. Null = no se sabe.</param>
/// <param name="Coste">A cuánto entró cada unidad, en euros. Null = sale a lo que vale el artículo.</param>
public sealed record SalidaAProveedor(Guid LineaId, Guid ProductoId, decimal Cantidad, IReadOnlyList<(string Codigo, decimal Cantidad)> Lotes, Guid? AlmacenId, DocumentoOrigen? EntroCon, decimal? Coste,
    string Motivo, string Referencia, DateOnly Fecha, DocumentoOrigen Documento);

/// <summary>
/// Lo que se devuelve a los proveedores. Sale justo el lote que se devuelve, aunque esté bloqueado o caducado, antes de donde entró que de otra ubicación, y al coste con el que entró:
/// lo que queda en el almacén vale como si no se hubiera comprado. Nunca deja existencias en negativo.
/// </summary>
public sealed class DevolucionesAProveedor
{
    private readonly SalidasStock _salidas;
    private readonly StockPorLotes _stock;
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioAlmacenes _almacenes;
    private readonly AlmacenPorDefecto _porDefecto;
    private readonly IValoracionArticulos _valoracion;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public DevolucionesAProveedor(SalidasStock salidas, StockPorLotes stock, IRepositorioExistencias existencias, IRepositorioMovimientos movimientos, IRepositorioAlmacenes almacenes, AlmacenPorDefecto porDefecto,
        IValoracionArticulos valoracion, IUnidadDeTrabajoInventario unidad, IReloj reloj) =>
        (_salidas, _stock, _existencias, _movimientos, _almacenes, _porDefecto, _valoracion, _unidad, _reloj) = (salidas, stock, existencias, movimientos, almacenes, porDefecto, valoracion, unidad, reloj);

    /// <summary>Saca del almacén lo que se devuelve y lo guarda. Si de algo no hay bastante, falla sin tocar nada.</summary>
    /// <returns>Los artículos cuya existencia ha cambiado. No están los que entraron sin pasar por el almacén.</returns>
    public async Task<Resultado<IReadOnlyCollection<Guid>>> SacarAsync(Guid empresaId, IReadOnlyList<SalidaAProveedor> lineas, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(lineas);
        var entradas = new Dictionary<DocumentoOrigen, IReadOnlyList<MovimientoInventario>>();
        var tocados = new HashSet<Guid>();
        foreach (var linea in lineas)
        {
            if (linea.EntroCon is { } documento && !entradas.ContainsKey(documento))
            {
                entradas[documento] = await _movimientos.VigentesDelDocumentoAsync(empresaId, documento, ct).ConfigureAwait(false);
            }

            var entro = linea.EntroCon is { } suyo ? entradas[suyo].Where(m => m.ProductoId == linea.ProductoId && m.Cantidad > 0m).ToList() : [];
            if (linea.EntroCon is not null && entro.Count == 0)
            {
                continue;
            }

            // Si entró en varios almacenes, sale del primero que lo tenga todo.
            var posibles = linea.AlmacenId is { } indicado ? [indicado]
                : entro.Count > 0 ? entro.Select(m => m.AlmacenId).Distinct().ToList()
                : new List<Guid> { await _porDefecto.ResolverAsync(empresaId, ct).ConfigureAwait(false) };
            var partes = linea.Lotes.Count == 0 ? [((string?)null, ReglaReparto.Redondear(linea.Cantidad))] : linea.Lotes.Select(l => ((string?)l.Codigo, ReglaReparto.Redondear(l.Cantidad))).ToList();
            foreach (var (lote, cantidad) in partes)
            {
                if (await SacarParteAsync(empresaId, linea, lote, cantidad, posibles, entro, ct).ConfigureAwait(false) is { } falta)
                {
                    return Resultado.Fallo<IReadOnlyCollection<Guid>>(falta);
                }
            }

            tocados.Add(linea.ProductoId);
        }

        if (tocados.Count > 0)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return Resultado.Ok<IReadOnlyCollection<Guid>>(tocados);
    }

    private async Task<Error?> SacarParteAsync(Guid empresaId, SalidaAProveedor linea, string? lote, decimal cantidad, IReadOnlyList<Guid> posibles, List<MovimientoInventario> entro, CancellationToken ct)
    {
        var hay = (await _existencias.CargarPorProductoAsync(empresaId, linea.ProductoId, linea.AlmacenId, ct).ConfigureAwait(false))
            .Where(e => e.Cantidad > 0m && string.Equals(e.Lote, lote, StringComparison.Ordinal) && posibles.Contains(e.AlmacenId)).ToList();
        var almacen = posibles.FirstOrDefault(a => ReglaReparto.Redondear(hay.Where(e => e.AlmacenId == a).Sum(e => e.Cantidad)) >= cantidad, posibles[0]);
        var suyas = hay.Where(e => e.AlmacenId == almacen).ToList();
        var disponible = ReglaReparto.Redondear(suyas.Sum(e => e.Cantidad));
        if (disponible < cantidad)
        {
            var articulo = (await _stock.ObtenerAsync(empresaId, linea.ProductoId, ct).ConfigureAwait(false)).Articulo;
            var nombre = (await _almacenes.ObtenerAsync(almacen, ct).ConfigureAwait(false))?.Nombre;
            return Error.Conflicto("devolucion_compra.sin_existencias",
                $"«{articulo.Nombre}»{(lote is null ? string.Empty : $", lote {lote}")}: en {nombre ?? "el almacén"} quedan {disponible.EnEspanol()} {articulo.Unidad} y se devuelven {cantidad.EnEspanol()}.");
        }

        var ubicaciones = entro.Where(m => m.AlmacenId == almacen && string.Equals(m.Lote, lote, StringComparison.Ordinal)).Select(m => m.UbicacionId).ToHashSet();
        var restante = cantidad;
        foreach (var existencia in suyas.OrderBy(e => ubicaciones.Contains(e.UbicacionId) ? 0 : 1).ThenByDescending(e => e.Cantidad))
        {
            var sale = Math.Min(restante, existencia.Cantidad);
            if (sale <= 0m)
            {
                break;
            }

            var movimiento = await _salidas.SacarDeAsync(empresaId, almacen, new OrdenSalida(linea.ProductoId, sale, TipoMovimientoInventario.DevolucionCompra, linea.Motivo, linea.Referencia, almacen,
                existencia.UbicacionId, lote, Fecha: linea.Fecha, OperacionId: linea.LineaId, Documento: linea.Documento), ct).ConfigureAwait(false);
            if (linea.Coste is { } coste)
            {
                movimiento?.CorregirCoste(coste, estimado: false);
            }

            restante = ReglaReparto.Redondear(restante - sale);
        }

        return null;
    }

    /// <summary>Vuelve a meter en su sitio lo que salió con una devolución que se anula.</summary>
    /// <returns>Los artículos cuya existencia ha cambiado.</returns>
    public async Task<IReadOnlyCollection<Guid>> DeshacerAsync(Guid empresaId, DocumentoOrigen documento, CancellationToken ct = default)
    {
        var tocados = new HashSet<Guid>();
        foreach (var m in (await _movimientos.VigentesDelDocumentoAsync(empresaId, documento, ct).ConfigureAwait(false)).Where(m => m.Cantidad < 0m))
        {
            (await _salidas.ObtenerOCrearAsync(empresaId, m.ProductoId, m.AlmacenId, m.UbicacionId, m.Lote, ct).ConfigureAwait(false)).Aumentar(-m.Cantidad);
            _movimientos.Agregar(m.Anular(_reloj));
            tocados.Add(m.ProductoId);
        }

        if (tocados.Count > 0)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return tocados;
    }

    /// <summary>Corrige a cuánto salió cada línea de una devolución, al cambiar lo que costó con lo que entró.</summary>
    /// <param name="costes">De cada línea, lo que cuesta la unidad del stock. Null = no se sabe: a lo que vale el artículo.</param>
    /// <returns>Los artículos cuyo coste ha cambiado.</returns>
    public async Task<IReadOnlyCollection<Guid>> CorregirCostesAsync(Guid empresaId, DocumentoOrigen documento, IReadOnlyDictionary<Guid, decimal?> costes, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(costes);
        var tocados = new HashSet<Guid>();
        foreach (var m in (await _movimientos.VigentesDelDocumentoAsync(empresaId, documento, ct).ConfigureAwait(false)).Where(m => m.Cantidad < 0m))
        {
            if (m.OperacionId is not { } linea || !costes.TryGetValue(linea, out var coste)
                || (coste is { } c ? !m.CosteEstimado && m.CosteUnitario == Redondeo.Precio(c) : m.CosteEstimado || m.CosteUnitario is null))
            {
                continue;
            }

            m.CorregirCoste(coste ?? await _valoracion.ValorUnitarioAsync(empresaId, m.ProductoId, ct: ct).ConfigureAwait(false), estimado: coste is null);
            tocados.Add(m.ProductoId);
        }

        if (tocados.Count > 0)
        {
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return tocados;
    }
}
