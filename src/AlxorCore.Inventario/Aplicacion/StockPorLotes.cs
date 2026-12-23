using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>Las existencias de un artículo, hueco a hueco, con lo que se puede servir de ellas a un cliente hoy.</summary>
public sealed record StockArticulo(ArticuloInventario Articulo, IReadOnlyList<HuecoStock> Huecos, IReadOnlyDictionary<Guid, string> Almacenes, CriterioSalida ParaServir)
{
    /// <summary>Las reservas que hoy apartan mercancía.</summary>
    public IReadOnlyList<ReservaStock> Reservas { get; init; } = [];

    /// <summary>Lo que no hay para cada reserva.</summary>
    public IReadOnlyDictionary<Guid, decimal> SinCubrir { get; init; } = new Dictionary<Guid, decimal>();

    /// <param name="menos">Una reserva que no se cuenta: la que se está cambiando.</param>
    public decimal ReservadoEn(Guid almacenId, Guid? menos = null) =>
        ReglaReparto.Redondear(Reservas.Where(r => r.AlmacenId == almacenId && r.Id != menos).Sum(r => r.Cantidad));

    /// <summary>Lo que se puede prometer de un almacén: lo que se sirve menos lo reservado.</summary>
    public decimal DisponibleEn(Guid almacenId, Guid? menos = null) =>
        ReglaReparto.Redondear(Math.Max(0m, FisicoEn(almacenId) - NoServibleEn(almacenId) - ReservadoEn(almacenId, menos)));

    public decimal FisicoEn(Guid almacenId) => ReglaReparto.Redondear(Huecos.Where(h => h.AlmacenId == almacenId).Sum(h => h.Cantidad));

    /// <summary>Lo del almacén que no se sirve a un cliente: caducado, con poca vida, en un sitio bloqueado o en un almacén que no sirve ventas.</summary>
    /// <param name="lotePedido">Un lote que se pide expresamente: ese se sirve aunque esté caducado, si no está retenido.</param>
    public StockFuera FueraEn(Guid almacenId, string? lotePedido = null)
    {
        var suyos = Huecos.Where(h => h.AlmacenId == almacenId).ToList();
        if (lotePedido is null)
        {
            return ReglaReparto.Fuera(suyos, ParaServir);
        }

        var pedidos = suyos.ToLookup(h => string.Equals(h.Lote, lotePedido, StringComparison.Ordinal));
        var delLote = ReglaReparto.Fuera(pedidos[true], ParaServir.ParaLotePedido());
        var demas = ReglaReparto.Fuera(pedidos[false], ParaServir);
        return demas with { Retenido = demas.Retenido + delLote.Retenido, FueraDeVentas = demas.FueraDeVentas + delLote.FueraDeVentas };
    }

    public decimal NoServibleEn(Guid almacenId) => FueraEn(almacenId).Total;
}

/// <summary>Lee las existencias de un artículo con las fechas de sus lotes, lo que se puede hacer donde están y las reglas de su ficha.</summary>
public sealed class StockPorLotes
{
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioLotes _lotes;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly LugaresStock _lugares;
    private readonly IRepositorioReservas _reservas;
    private readonly IReloj _reloj;

    public StockPorLotes(IRepositorioExistencias existencias, IRepositorioLotes lotes, IConsultaArticulosInventario articulos, LugaresStock lugares, IRepositorioReservas reservas, IReloj reloj)
    {
        _reservas = reservas;
        _lugares = lugares;
        _existencias = existencias;
        _lotes = lotes;
        _articulos = articulos;
        _reloj = reloj;
    }

    public async Task<StockArticulo> ObtenerAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) =>
        (await ObtenerVariosAsync(empresaId, [productoId], ct).ConfigureAwait(false))[productoId];

    /// <summary>El de varios artículos, con las mismas consultas que el de uno.</summary>
    public async Task<IReadOnlyDictionary<Guid, StockArticulo>> ObtenerVariosAsync(Guid empresaId, IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(productoIds);
        var ids = productoIds.Distinct().ToList();
        if (ids.Count == 0)
        {
            return new Dictionary<Guid, StockArticulo>();
        }

        var existencias = await _existencias.ListarPorProductosAsync(empresaId, ids, ct).ConfigureAwait(false);
        var conLote = existencias.Where(e => e.Lote is not null).Select(e => e.ProductoId).Distinct().ToList();
        var fechas = conLote.Count > 0
            ? await _lotes.FechasDeVariosAsync(empresaId, conLote, _reloj.Hoy, ct).ConfigureAwait(false)
            : new Dictionary<(Guid, string), FechasLote>();
        var articulos = await _articulos.PorIdsAsync(ids, ct).ConfigureAwait(false);
        var lugar = await _lugares.DeAsync(existencias.Select(e => (e.AlmacenId, e.UbicacionId)), ct).ConfigureAwait(false);
        var reservas = (await _reservas.VivasDeVariosAsync(empresaId, ids, ct).ConfigureAwait(false)).ToLookup(r => r.ProductoId);
        var porArticulo = existencias.ToLookup(e => e.ProductoId);
        return ids.ToDictionary(id => id, id =>
        {
            var articulo = articulos.GetValueOrDefault(id) ?? ArticuloInventario.Desconocido(id);
            var huecos = porArticulo[id].Select(e => HuecoStock.En(lugar(e.AlmacenId, e.UbicacionId), e.AlmacenId, e.UbicacionId, e.Lote,
                e.Lote is { } l ? fechas.GetValueOrDefault((id, l)) : null, e.Cantidad)).ToList();
            var almacenes = new Dictionary<Guid, string>();
            foreach (var e in porArticulo[id])
            {
                almacenes[e.AlmacenId] = e.AlmacenNombre;
            }

            var paraServir = CriterioSalida.De(articulo.Lotes, QueLotes.ParaServir, _reloj.Hoy);
            var suyas = reservas[id].ToList();
            var (conApartado, falta) = ReglaReparto.Apartar(huecos, suyas, paraServir);
            return new StockArticulo(articulo, conApartado, almacenes, paraServir) { Reservas = suyas, SinCubrir = falta };
        });
    }

    /// <summary>
    /// Un movimiento a mano sale de un hueco concreto (almacén, ubicación y lote). Si ahí no hay bastante, el mensaje dice
    /// dónde lo hay: casi siempre es que falta indicar el lote o la ubicación.
    /// </summary>
    public async Task<Error> FaltaAsync(Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId, string? lote, Existencia? e, CancellationToken ct = default)
    {
        const int Maximo = 5;
        var stock = await ObtenerAsync(empresaId, productoId, ct).ConfigureAwait(false);
        var otros = stock.Huecos.Where(h => h.AlmacenId == almacenId && h.Cantidad > 0m
            && !(h.UbicacionId == ubicacionId && string.Equals(h.Lote, lote, StringComparison.Ordinal))).ToList();
        var texto = $"No hay stock suficiente de «{stock.Articulo.Nombre}»{(lote is null ? string.Empty : $" del lote «{lote}»")} (disponible {(e?.Cantidad ?? 0m).EnEspanol()}).";
        if (otros.Count > 0)
        {
            texto += " En ese almacén hay " + string.Join(", ", ReglaReparto.Ordenar(otros, stock.Articulo.Lotes.SalePrimero).Take(Maximo).Select(Hueco))
                + (otros.Count > Maximo ? $" y {otros.Count - Maximo} más" : string.Empty) + ".";
        }

        return Error.Validacion("existencia.insuficiente", texto);

        static string Hueco(HuecoStock h) => h.Cantidad.EnEspanol() + (h.Lote, h.UbicacionCodigo) switch
        {
            ({ } l, { } u) => $" del lote «{l}» en {u}",
            ({ } l, null) => $" del lote «{l}»",
            (null, { } u) => $" en {u}",
            _ => " sin lote ni ubicación",
        };
    }

    internal static readonly IReadOnlyDictionary<string, FechasLote> SinFechas = new Dictionary<string, FechasLote>();
}
