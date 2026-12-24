using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>Stock de un lote (suma de existencias) con los datos de su ficha, para avisos y para saber cuál sale antes.</summary>
/// <param name="LoteId">Null en lotes antiguos que no tienen ficha.</param>
/// <param name="Retenido">Por qué no se sirve hoy, si está bloqueado o en cuarentena.</param>
public sealed record LoteStockDto(Guid ProductoId, string Lote, DateOnly? Caducidad, decimal Stock, Guid? LoteId = null, DateOnly? Entrada = null,
    DateOnly? FechaFabricacion = null, string? Origen = null, string? LoteProveedor = null, string? Observaciones = null, string? Retenido = null);

/// <summary>Lo que decide si sale un lote y cuándo.</summary>
/// <param name="Retenido">Por qué no se sirve, si está bloqueado o en cuarentena.</param>
public sealed record FechasLote(DateOnly? Caducidad, DateOnly Entrada, string? Retenido = null)
{
    /// <summary>Su ficha. Null si el lote no tiene.</summary>
    public Guid? LoteId { get; init; }
}

/// <summary>Qué lotes se buscan.</summary>
/// <param name="Texto">En su código, el del proveedor, su procedencia, sus observaciones o su artículo.</param>
/// <param name="Agotados">También los que ya no tienen existencias.</param>
/// <param name="Bloqueados">Solo los que están bloqueados, en cuarentena o retirados.</param>
public sealed record FiltroLotes(string? Texto = null, Guid? ProductoId = null, Guid? AlmacenId = null, Guid? ProveedorId = null, DateOnly? CaducaDesde = null,
    DateOnly? CaducaHasta = null, bool Agotados = false, bool Bloqueados = false)
{
    /// <summary>Los artículos a los que se refiere el texto.</summary>
    public IReadOnlyList<Guid> ArticulosDelTexto { get; init; } = [];
}

/// <summary>Un lote con lo que hay de él y lo que tiene reservado con su nombre.</summary>
public sealed record FilaLote(Lote Lote, decimal Stock, decimal Reservado);

public interface IRepositorioLotes
{
    void Agregar(Lote lote);

    Task<Lote?> ObtenerAsync(Guid empresaId, Guid productoId, string codigo, CancellationToken ct = default);

    /// <summary>
    /// Lotes con existencias (stock &gt; 0), ordenados por caducidad ascendente (los sin caducidad al final).
    /// Filtra por artículo y almacén si se indican, y por caducidad máxima si <paramref name="caducaHasta"/> no es null
    /// (en ese caso solo los que tienen caducidad y caducan en o antes de esa fecha).
    /// </summary>
    /// <param name="hoy">El día para el que se mira si está bloqueado.</param>
    Task<IReadOnlyList<LoteStockDto>> ListarConStockAsync(Guid empresaId, Guid? productoId, Guid? almacenId, DateOnly? caducaHasta, DateOnly hoy, CancellationToken ct = default);

    /// <summary>Los lotes que cumplen el filtro, los últimos que entraron primero, y si hay más de los que se piden.</summary>
    Task<(IReadOnlyList<FilaLote> Lotes, bool HayMas)> BuscarAsync(Guid empresaId, FiltroLotes filtro, DateOnly hoy, int maximo, CancellationToken ct = default);

    /// <summary>Lo que hay de cada lote y lo que tiene reservado.</summary>
    Task<IReadOnlyList<FilaLote>> ConStockAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>Caducidad, entrada y bloqueo de cada lote de un artículo ese día, por código de lote.</summary>
    Task<IReadOnlyDictionary<string, FechasLote>> FechasAsync(Guid empresaId, Guid productoId, DateOnly hoy, CancellationToken ct = default);

    /// <summary>Lo mismo de varios artículos a la vez.</summary>
    Task<IReadOnlyDictionary<(Guid ProductoId, string Lote), FechasLote>> FechasDeVariosAsync(Guid empresaId, IReadOnlyCollection<Guid> productoIds, DateOnly hoy, CancellationToken ct = default);

    /// <summary>La ficha de un lote por su identificador, para corregirla.</summary>
    Task<Lote?> ObtenerPorIdAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    Task<IReadOnlyList<Lote>> PorIdsAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>La ficha de cada lote por su artículo y su código.</summary>
    Task<IReadOnlyDictionary<(Guid ProductoId, string Codigo), Lote>> PorCodigosAsync(Guid empresaId, IReadOnlyCollection<(Guid ProductoId, string Codigo)> lotes, CancellationToken ct = default);
}

// ---------------------------------------------------------------------------- Ficha y lista

/// <summary>Un bloqueo del lote. «Vigente» es el que manda hoy.</summary>
public sealed record BloqueoLoteDto(Guid Id, string Tipo, string Motivo, DateOnly Desde, DateOnly? Hasta, bool Vigente, Guid? UsuarioId, DateTimeOffset CreadoEn,
    DateTimeOffset? LevantadoEn, Guid? LevantadoPor, string? Resultado, string? Usuario = null, string? LevantadoPorNombre = null)
{
    internal static BloqueoLoteDto De(BloqueoLote b, DateOnly hoy) =>
        new(b.Id, b.Tipo.ToString(), b.Motivo, b.Desde, b.Hasta, b.Vigente(hoy), b.UsuarioId, b.CreadoEn, b.LevantadoEn, b.LevantadoPor, b.Resultado);
}

/// <summary>Un lote (o un número de serie) con lo que hay de él, lo que vale y si se puede servir.</summary>
/// <param name="Situacion">«Servible», «PocaVida», «Caducado», «Cuarentena», «Bloqueado» o «Retirada».</param>
/// <param name="DiasMinimosVida">Días que le tienen que quedar para servirlo, según la ficha del artículo.</param>
/// <param name="CosteUnitario">Lo que cuesta una unidad con el método de valoración de la empresa.</param>
public sealed record LoteDto(Guid Id, Guid ProductoId, string? Referencia, string Articulo, string? Unidad, string Codigo, DateOnly? Caducidad, int? DiasParaCaducar,
    DateOnly? FechaFabricacion, DateOnly FechaAlta, string? Origen, Guid? ProveedorId, string? LoteProveedor, Guid? PartidaId, string? Observaciones, string Situacion,
    BloqueoLoteDto? Bloqueo, int? DiasMinimosVida, decimal Stock, decimal Reservado, decimal CosteUnitario, decimal Valor);

/// <summary>La lista de lotes.</summary>
/// <param name="HayMas">No están todos: hay que acotar la búsqueda.</param>
public sealed record ListaLotesDto(IReadOnlyList<LoteDto> Lotes, bool HayMas);

/// <summary>Dónde hay existencias de un lote.</summary>
/// <param name="Retenido">Por qué no se sirve lo de ese sitio, si está bloqueado.</param>
public sealed record SitioLoteDto(Guid AlmacenId, string Almacen, Guid? UbicacionId, string? Ubicacion, decimal Cantidad, string? Retenido);

/// <summary>Un movimiento del lote con el nombre de su almacén y lo que queda de él después.</summary>
public sealed record MovimientoLoteDto(Guid Id, DateOnly Fecha, DateTimeOffset CreadoEn, string Tipo, decimal Cantidad, decimal Queda, Guid AlmacenId, string? Almacen, string? Ubicacion,
    string? Motivo, string? Referencia);

/// <summary>Todo lo de un lote: su ficha, dónde está, lo reservado, por dónde ha pasado y las veces que se ha bloqueado.</summary>
public sealed record FichaLoteDto(LoteDto Lote, IReadOnlyList<SitioLoteDto> Existencias, IReadOnlyList<ReservaStockDto> Reservas, IReadOnlyList<MovimientoLoteDto> Movimientos,
    IReadOnlyList<BloqueoLoteDto> Bloqueos);

/// <summary>Ficha de un lote: caducidad, origen y partida de campo (paso atrás de la trazabilidad).</summary>
public sealed record LoteDetalleDto(Guid ProductoId, string Codigo, DateOnly? Caducidad, string? Origen, Guid? PartidaId, DateOnly FechaAlta,
    Guid Id, DateOnly? FechaFabricacion, Guid? ProveedorId, string? LoteProveedor, string? Observaciones)
{
    public static LoteDetalleDto Desde(Lote l)
    {
        ArgumentNullException.ThrowIfNull(l);
        return new LoteDetalleDto(l.ProductoId, l.Codigo, l.Caducidad, l.Origen, l.PartidaId, l.FechaAlta, l.Id, l.FechaFabricacion, l.ProveedorId, l.LoteProveedor, l.Observaciones);
    }
}

/// <summary>Los datos de un lote que se corrigen a mano. Lo que llega vacío se queda vacío.</summary>
public sealed record CorregirLoteComando(DateOnly? Caducidad, DateOnly? FechaFabricacion = null, string? LoteProveedor = null, string? Observaciones = null);

/// <summary>Pone en cuarentena, bloquea o retira del mercado uno o varios lotes.</summary>
/// <param name="Hasta">El último día bloqueados. Null = hasta que alguien lo levante.</param>
public sealed record BloquearLotesComando(IReadOnlyList<Guid>? Lotes, TipoBloqueoLote Tipo, string? Motivo, DateOnly? Hasta = null);

/// <param name="Resultado">Con qué se levanta: el análisis, el visto bueno.</param>
public sealed record DesbloquearLotesComando(IReadOnlyList<Guid>? Lotes, string? Resultado = null);

// ---------------------------------------------------------------------------- Caducidades y orden de salida

/// <summary>Un lote con existencias que caduca pronto, ya ha caducado o ya no se puede servir.</summary>
/// <param name="DiasMinimosVida">Días que le tienen que quedar para servirlo, según la ficha del artículo.</param>
/// <param name="Servible">Si se le puede servir hoy a un cliente. Un lote puede no servirse ya aunque le falten semanas para caducar.</param>
/// <param name="LoteId">Para corregir sus datos. Null en lotes antiguos que no tienen ficha.</param>
/// <param name="Retenido">Por qué no se sirve, si está bloqueado o en cuarentena.</param>
/// <param name="Valor">Lo que vale lo que queda de él: lo que se pierde si no se vende.</param>
public sealed record CaducidadDto(Guid ProductoId, string Lote, DateOnly? Caducidad, int? DiasParaCaducar, bool Caducado, decimal Stock,
    Guid? LoteId = null, int? DiasMinimosVida = null, bool Servible = true, DateOnly? FechaFabricacion = null, string? Origen = null,
    string? LoteProveedor = null, string? Observaciones = null, string? Retenido = null, decimal Valor = 0m);

/// <summary>Un lote de un artículo, en el orden en que sale.</summary>
/// <param name="Caducado">El lote ya caducó: no se sirve y va al final de la lista.</param>
/// <param name="Servible">Si se le puede servir hoy a un cliente: ni caducado, ni bloqueado, ni con menos vida de la que pide la ficha del artículo.</param>
public sealed record FefoDto(Guid ProductoId, string Lote, DateOnly? Caducidad, decimal Stock, bool Caducado = false, bool Servible = true, DateOnly? Entrada = null, string? Retenido = null);

/// <summary>
/// Gestión de lotes: la lista y la ficha, los bloqueos y cuarentenas, los avisos de caducidad, qué lote sale antes y la corrección
/// de sus datos. Es lo que hace falta para cumplir la trazabilidad y no tirar género.
/// </summary>
public sealed class GestionLotes
{
    /// <summary>Los que se enseñan de una vez.</summary>
    public const int MaximoLista = 2000;

    /// <summary>Los que se bloquean de una vez.</summary>
    public const int MaximoAccion = 500;

    private readonly IRepositorioLotes _lotes;
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly ListarReservas _reservas;
    private readonly IRepositorioAlmacenes _almacenes;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly IInformeValoracion _valoracion;
    private readonly LugaresStock _lugares;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public GestionLotes(IRepositorioLotes lotes, IRepositorioExistencias existencias, IRepositorioMovimientos movimientos, ListarReservas reservas, IRepositorioAlmacenes almacenes,
        IConsultaArticulosInventario articulos, IInformeValoracion valoracion, LugaresStock lugares, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _lotes = lotes;
        _existencias = existencias;
        _movimientos = movimientos;
        _reservas = reservas;
        _almacenes = almacenes;
        _articulos = articulos;
        _valoracion = valoracion;
        _lugares = lugares;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<ListaLotesDto> ListarAsync(Guid empresaId, FiltroLotes filtro, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filtro);
        if (!string.IsNullOrWhiteSpace(filtro.Texto))
        {
            filtro = filtro with { ArticulosDelTexto = await _articulos.QueCoincidenAsync(filtro.Texto, ct).ConfigureAwait(false) };
        }

        var (filas, hayMas) = await _lotes.BuscarAsync(empresaId, filtro, _reloj.Hoy, MaximoLista, ct).ConfigureAwait(false);
        return new ListaLotesDto(await DescribirAsync(empresaId, filas, ct).ConfigureAwait(false), hayMas);
    }

    public async Task<Resultado<FichaLoteDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _lotes.ConStockAsync(empresaId, [id], ct).ConfigureAwait(false) is not [var fila])
        {
            return Resultado.Fallo<FichaLoteDto>(NoEncontrado);
        }

        var lote = fila.Lote;
        var dto = (await DescribirAsync(empresaId, [fila], ct).ConfigureAwait(false))[0];
        var existencias = (await _existencias.ListarPorLoteAsync(empresaId, lote.ProductoId, lote.Codigo, ct).ConfigureAwait(false)).Where(e => e.Cantidad != 0m).ToList();
        var movimientos = await _movimientos.ListarPorLoteAsync(empresaId, lote.ProductoId, lote.Codigo, ct).ConfigureAwait(false);
        var lugar = await _lugares.DeAsync(existencias.Select(e => (e.AlmacenId, e.UbicacionId)).Concat(movimientos.Select(m => (m.AlmacenId, m.UbicacionId))), ct).ConfigureAwait(false);
        var almacenes = (await _almacenes.ListarAsync(ct).ConfigureAwait(false)).ToDictionary(a => a.Id, a => a.Nombre);
        var reservas = (await _reservas.EjecutarAsync(empresaId, new FiltroReservas(FiltroReservas.Pendiente, lote.ProductoId), ct).ConfigureAwait(false)).Reservas
            .Where(r => string.Equals(r.Lote, lote.Codigo, StringComparison.Ordinal)).ToList();

        // Van del último al primero: lo que queda hoy, y hacia atrás.
        var queda = fila.Stock;
        var filas = new List<MovimientoLoteDto>(movimientos.Count);
        foreach (var m in movimientos.OrderByDescending(m => m.Fecha).ThenByDescending(m => m.CreadoEn))
        {
            filas.Add(new MovimientoLoteDto(m.Id, m.Fecha, m.CreadoEn, m.Tipo, m.Cantidad, queda, m.AlmacenId, almacenes.GetValueOrDefault(m.AlmacenId), lugar(m.AlmacenId, m.UbicacionId).UbicacionCodigo,
                m.Motivo, m.Referencia));
            queda = ReglaReparto.Redondear(queda - m.Cantidad);
        }

        return Resultado.Ok(new FichaLoteDto(dto,
            existencias.Select(e => new SitioLoteDto(e.AlmacenId, e.AlmacenNombre, e.UbicacionId, e.UbicacionCodigo, e.Cantidad, lugar(e.AlmacenId, e.UbicacionId).Retenido)).ToList(),
            reservas, filas, lote.Bloqueos.OrderByDescending(b => b.CreadoEn).Select(b => BloqueoLoteDto.De(b, _reloj.Hoy)).ToList()));
    }

    /// <summary>Pone en cuarentena, bloquea o retira varios lotes: todos o ninguno.</summary>
    /// <returns>Cuántos.</returns>
    public Task<Resultado<int>> BloquearAsync(Guid empresaId, BloquearLotesComando c, Guid? usuarioId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        return AVariosAsync(empresaId, c.Lotes, l => l.Bloquear(c.Tipo, c.Motivo, c.Hasta, usuarioId, _reloj), ct);
    }

    public Task<Resultado<int>> DesbloquearAsync(Guid empresaId, DesbloquearLotesComando c, Guid? usuarioId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        return AVariosAsync(empresaId, c.Lotes, l => l.Desbloquear(c.Resultado, usuarioId, _reloj), ct);
    }

    private async Task<Resultado<int>> AVariosAsync(Guid empresaId, IReadOnlyList<Guid>? ids, Func<Lote, Resultado> accion, CancellationToken ct)
    {
        var elegidos = (ids ?? []).Distinct().ToList();
        if (elegidos.Count is 0 or > MaximoAccion)
        {
            return Resultado.Fallo<int>(Error.Validacion("lote.sin_elegir", elegidos.Count == 0 ? "Selecciona algún lote." : $"{MaximoAccion} lotes como máximo por operación."));
        }

        var lotes = await _lotes.PorIdsAsync(empresaId, elegidos, ct).ConfigureAwait(false);
        if (lotes.Count != elegidos.Count)
        {
            return Resultado.Fallo<int>(NoEncontrado);
        }

        foreach (var lote in lotes)
        {
            if (accion(lote) is { EsFallo: true } fallo)
            {
                return Resultado.Fallo<int>(fallo.Error);
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(lotes.Count);
    }

    /// <summary>
    /// Lotes con stock que caducan en los próximos <paramref name="dias"/> días, los ya caducados y los que, sin llegar a esa
    /// fecha, tienen menos vida de la que hay que servir o están bloqueados.
    /// </summary>
    public async Task<IReadOnlyList<CaducidadDto>> CaducidadesAsync(Guid empresaId, int dias, CancellationToken ct = default)
    {
        var hoy = _reloj.Hoy;
        var hasta = hoy.AddDays(Math.Clamp(dias, 0, 36500));
        var filas = await _lotes.ListarConStockAsync(empresaId, null, null, DateOnly.MaxValue, hoy, ct).ConfigureAwait(false);
        var articulos = await _articulos.PorIdsAsync(filas.Select(f => f.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false);
        var costes = filas.Count == 0 ? SinCostes : await CostesAsync(empresaId, ct).ConfigureAwait(false);
        return filas
            .Select(f =>
            {
                var reglas = articulos.GetValueOrDefault(f.ProductoId)?.Lotes ?? new LotesArticulo();
                var criterio = CriterioSalida.De(reglas, QueLotes.ParaServir, hoy);
                var hueco = Hueco(f);
                return new CaducidadDto(f.ProductoId, f.Lote, f.Caducidad, f.Caducidad is { } c ? c.DayNumber - hoy.DayNumber : null, criterio.Caducado(hueco), f.Stock,
                    f.LoteId, reglas.DiasMinimosVida, criterio.Sale(hueco), f.FechaFabricacion, f.Origen, f.LoteProveedor, f.Observaciones, f.Retenido,
                    Redondeo.Dos(f.Stock * costes.GetValueOrDefault(f.ProductoId)));
            })
            .Where(f => f.Caducidad <= hasta || !f.Servible)
            .ToList();
    }

    /// <summary>
    /// Lotes con stock de un artículo en el orden en que salen (por caducidad o por antigüedad, según su ficha). El primero es
    /// el que debe salir. Los que ya no se sirven, por caducados, bloqueados o por quedarles poca vida, van al final.
    /// </summary>
    public async Task<IReadOnlyList<FefoDto>> FefoAsync(Guid empresaId, Guid productoId, Guid? almacenId, CancellationToken ct = default)
    {
        var filas = await _lotes.ListarConStockAsync(empresaId, productoId, almacenId, null, _reloj.Hoy, ct).ConfigureAwait(false);
        var articulo = await _articulos.ObtenerAsync(productoId, ct).ConfigureAwait(false);
        var criterio = CriterioSalida.De(articulo.Lotes, QueLotes.ParaServir, _reloj.Hoy);
        return ReglaReparto.Ordenar(filas.Select(Hueco), criterio.SalePrimero)
            .Select(h => new FefoDto(productoId, h.Lote!, h.Caducidad, h.Cantidad, criterio.Caducado(h), criterio.Sale(h), h.Entrada, h.Retenido))
            .OrderBy(f => f.Servible ? 0 : f.Caducado ? 2 : 1) // estable: dentro de cada grupo se mantiene el orden de salida
            .ToList();
    }

    /// <summary>Corrige la caducidad y los demás datos de un lote que se registraron mal.</summary>
    public async Task<Resultado<LoteDetalleDto>> CorregirAsync(Guid empresaId, Guid id, CorregirLoteComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        var lote = await _lotes.ObtenerPorIdAsync(empresaId, id, ct).ConfigureAwait(false);
        if (lote is null)
        {
            return Resultado.Fallo<LoteDetalleDto>(NoEncontrado);
        }

        var corregido = lote.Corregir(c.Caducidad, c.FechaFabricacion, c.LoteProveedor, c.Observaciones);
        if (corregido.EsFallo)
        {
            return Resultado.Fallo<LoteDetalleDto>(corregido.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(LoteDetalleDto.Desde(lote));
    }

    private async Task<List<LoteDto>> DescribirAsync(Guid empresaId, IReadOnlyList<FilaLote> filas, CancellationToken ct)
    {
        if (filas.Count == 0)
        {
            return [];
        }

        var hoy = _reloj.Hoy;
        var articulos = await _articulos.PorIdsAsync(filas.Select(f => f.Lote.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false);
        var costes = await CostesAsync(empresaId, ct).ConfigureAwait(false);
        return filas.Select(f =>
        {
            var (l, articulo) = (f.Lote, articulos.GetValueOrDefault(f.Lote.ProductoId));
            var reglas = articulo?.Lotes ?? new LotesArticulo();
            var bloqueo = l.BloqueoVigente(hoy);
            var coste = costes.GetValueOrDefault(l.ProductoId);
            var criterio = CriterioSalida.De(reglas, QueLotes.ParaServir, hoy);
            var hueco = new HuecoStock(Guid.Empty, null, null, l.Codigo, l.Caducidad, f.Stock, l.FechaAlta);
            return new LoteDto(l.Id, l.ProductoId, articulo?.Referencia, articulo?.Nombre ?? "(artículo)", articulo?.Unidad, l.Codigo, l.Caducidad, l.DiasParaCaducar(hoy), l.FechaFabricacion,
                l.FechaAlta, l.Origen, l.ProveedorId, l.LoteProveedor, l.PartidaId, l.Observaciones, bloqueo?.Tipo.ToString() ?? criterio.PorQueNo(hueco)?.ToString() ?? "Servible",
                bloqueo is null ? null : BloqueoLoteDto.De(bloqueo, hoy), reglas.DiasMinimosVida, f.Stock, f.Reservado, coste, Redondeo.Dos(f.Stock * coste));
        }).ToList();
    }

    private async Task<IReadOnlyDictionary<Guid, decimal>> CostesAsync(Guid empresaId, CancellationToken ct) =>
        (await _valoracion.EjecutarAsync(empresaId, null, ct).ConfigureAwait(false)).Lineas.ToDictionary(l => l.ProductoId, l => l.CosteUnitario);

    private static readonly Error NoEncontrado = Error.NoEncontrado("lote.no_encontrado", "El lote no existe.");

    private static readonly IReadOnlyDictionary<Guid, decimal> SinCostes = new Dictionary<Guid, decimal>();

    private static HuecoStock Hueco(LoteStockDto f) => new(Guid.Empty, null, null, f.Lote, f.Caducidad, f.Stock, f.Entrada) { Retenido = f.Retenido };
}
