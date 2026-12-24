using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>Qué hacer cuando no hay stock bastante para una salida.</summary>
public enum SiFaltaStock
{
    /// <summary>No sacar nada y fallar: movimientos de almacén, que el operario corrige antes de repetir.</summary>
    Fallar = 1,

    /// <summary>Sacar lo que haya y devolver lo que falta, para que lo intente otro paso.</summary>
    SacarLoQueHaya = 2,

    /// <summary>
    /// Sacar todo: lo que falte deja en negativo la existencia general del almacén. Para ventas y entregas,
    /// que ya son un hecho y no pueden fallar por falta de stock.
    /// </summary>
    DejarEnNegativo = 3,
}

/// <summary>
/// Almacén por defecto de la empresa: adonde van los movimientos que no indican almacén (stock inicial y
/// movimientos de la ficha del artículo, ventas sin almacén, recepciones sin almacén). Es el que ha elegido
/// como principal o, si no lo ha hecho, el primero por código de los suyos en uso; si la empresa aún no tiene
/// ninguno se da de alta el «Almacén general», que se guarda con la unidad de trabajo de quien lo pide.
/// </summary>
public sealed class AlmacenPorDefecto
{
    public const string NombreGeneral = "Almacén general";

    private readonly IRepositorioAlmacenes _almacenes;
    private readonly IContextoEmpresa _contexto;
    private readonly Dictionary<Guid, Guid> _resueltos = [];

    public AlmacenPorDefecto(IRepositorioAlmacenes almacenes, IContextoEmpresa contexto)
    {
        _almacenes = almacenes;
        _contexto = contexto;
    }

    public async Task<Guid> ResolverAsync(Guid empresaId, CancellationToken ct = default)
    {
        if (_resueltos.TryGetValue(empresaId, out var resuelto))
        {
            return resuelto;
        }

        var existente = await _almacenes.ObtenerPorDefectoAsync(empresaId, ct).ConfigureAwait(false);
        if (existente is not null)
        {
            _resueltos[empresaId] = existente.Id;
            return existente.Id;
        }

        // Sin grupo en el contexto (un proceso en segundo plano que solo fija la empresa) se usa la propia
        // empresa: el almacén nace privado y la RLS lo aísla por empresa.
        var grupo = _contexto.GrupoId ?? empresaId;
        var codigo = CodigoGeneral(empresaId);
        if (_contexto.GrupoId is not null && await _almacenes.ExisteCodigoAsync(codigo, null, ct).ConfigureAwait(false))
        {
            // Ya tuvo uno y está de baja: el código es único.
            codigo = "GEN-" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
        }

        var nuevo = Almacen.Crear(empresaId, grupo, codigo, NombreGeneral).Valor;
        _almacenes.Agregar(nuevo);
        _resueltos[empresaId] = nuevo.Id;
        return nuevo.Id;
    }

    /// <summary>Código del almacén general: único en el grupo aunque lo creen varias empresas.</summary>
    public static string CodigoGeneral(Guid empresaId) => "GEN-" + empresaId.ToString("N")[..6].ToUpperInvariant();
}

/// <summary>Una salida de stock de un artículo.</summary>
/// <param name="AlmacenId">Almacén del que sale; null = de cualquiera, empezando por el por defecto.</param>
/// <param name="UbicacionId">Si se indica, solo sale de esa ubicación.</param>
/// <param name="Lote">Si se indica, solo sale de ese lote.</param>
/// <param name="Lotes">
/// Qué puede salir. Por defecto, en las ventas lo que se puede servir a un cliente, y todo en mermas y ajustes, que suelen
/// ser justo de lo caducado. Un lote pedido expresamente sale aunque esté caducado, pero no si él o el sitio están bloqueados.
/// </param>
/// <param name="OperacionId">Lo que se mueve junto (véase <see cref="MovimientoInventario.OperacionId"/>).</param>
public sealed record OrdenSalida(
    Guid ProductoId,
    decimal Cantidad,
    TipoMovimientoInventario Tipo,
    string Motivo,
    string? Referencia = null,
    Guid? AlmacenId = null,
    Guid? UbicacionId = null,
    string? Lote = null,
    SiFaltaStock SiFalta = SiFaltaStock.Fallar,
    DateOnly? Fecha = null,
    QueLotes? Lotes = null,
    Guid? OperacionId = null,
    DocumentoOrigen? Documento = null);

/// <summary>De dónde ha salido una cantidad.</summary>
/// <param name="Resto">Lo que quedó sin sacar.</param>
/// <param name="Movimientos">Los movimientos que ha dejado: uno por tramo y, si se dejó en negativo, otro por lo que faltaba.</param>
public sealed record SalidaRepartida(IReadOnlyList<TramoSalida> Tramos, decimal Resto, IReadOnlyList<MovimientoInventario> Movimientos);

/// <summary>Un albarán con el que salió mercancía.</summary>
/// <param name="Hecho">El día que se apuntó: sin serie, el número se repite cada año.</param>
/// <param name="DocumentoId">El albarán. Los movimientos antiguos no lo dicen: se encuentran por el número y el día.</param>
public sealed record EntregaConAlbaran(string Referencia, DateOnly Hecho, Guid? DocumentoId = null)
{
    /// <summary>¿Es de esta entrega? Lo que salió se apuntó con el albarán, o después al corregirlo; lo devuelto, después.</summary>
    internal bool Es(MovimientoDto m, IReloj reloj)
    {
        if (DocumentoId is { } id && m.OrigenTipo == OrigenesMovimiento.AlbaranVenta)
        {
            return m.OrigenId == id;
        }

        var dia = reloj.Zona.Dia(m.CreadoEn);
        return dia >= Hecho && (m.Cantidad > 0m || dia <= Hecho.AddDays(1));
    }

    /// <summary>¿Salió con ella o volvió al corregirla? Lo que se devolvió con otro documento, como una rectificativa, no cuenta.</summary>
    public bool EsSuyo(MovimientoDto m, IReloj reloj)
    {
        ArgumentNullException.ThrowIfNull(m);
        ArgumentNullException.ThrowIfNull(reloj);
        return Es(m, reloj) && m.OrigenTipo is null or OrigenesMovimiento.AlbaranVenta;
    }
}

/// <summary>De dónde salió algo: el almacén, la ubicación y el lote.</summary>
public sealed record SitioSalida(Guid AlmacenId, Guid? UbicacionId, string? Lote);

/// <summary>Lo que hay que mover para que lo que salió de un artículo quede como se pide.</summary>
/// <param name="SeQueda">Lo que ya salió bien.</param>
/// <param name="Vuelve">Lo que salió de más, empezando por lo último que salió.</param>
/// <param name="Falta">Lo que queda por sacar, con su lote si se ha elegido uno.</param>
public sealed record PlanDeCorreccion(IReadOnlyList<(SitioSalida Sitio, decimal Cantidad)> SeQueda, IReadOnlyList<(SitioSalida Sitio, decimal Cantidad)> Vuelve,
    IReadOnlyList<(string? Lote, decimal Cantidad)> Falta)
{
    /// <summary>
    /// Compara lo que salió con lo que ha de haber salido. Primero se asegura lo de los lotes elegidos; con lo demás se cubre lo que va sin lote, de lo
    /// primero que salió a lo último. Así solo se mueve la diferencia.
    /// </summary>
    /// <param name="salio">Lo que salió de cada sitio y no ha vuelto, en el orden en que salió.</param>
    /// <param name="queda">Lo que ha de haber salido, por lote elegido (null = del que tocara).</param>
    /// <param name="soloDe">El almacén del que ha de haber salido todo. Null = vale cualquiera.</param>
    public static PlanDeCorreccion Hacer(IReadOnlyList<(SitioSalida Sitio, decimal Cantidad)> salio, IEnumerable<(string? Lote, decimal Cantidad)> queda, Guid? soloDe = null)
    {
        ArgumentNullException.ThrowIfNull(salio);
        ArgumentNullException.ThrowIfNull(queda);
        var bien = new decimal[salio.Count];
        var falta = new List<(string?, decimal)>();
        foreach (var pedido in queda.GroupBy(q => q.Lote, StringComparer.Ordinal).OrderBy(g => g.Key is null ? 1 : 0))
        {
            var resto = ReglaReparto.Redondear(pedido.Sum(q => q.Cantidad));
            for (var i = 0; i < salio.Count && resto > 0m; i++)
            {
                var (sitio, cantidad) = salio[i];
                if ((soloDe is null || sitio.AlmacenId == soloDe) && (pedido.Key is null || string.Equals(pedido.Key, sitio.Lote, StringComparison.Ordinal)))
                {
                    var coger = Math.Min(resto, ReglaReparto.Redondear(cantidad - bien[i]));
                    bien[i] += coger;
                    resto = ReglaReparto.Redondear(resto - coger);
                }
            }

            if (resto > 0m)
            {
                falta.Add((pedido.Key, resto));
            }
        }

        return new PlanDeCorreccion(
            salio.Select((s, i) => (s.Sitio, bien[i])).Where(s => s.Item2 > 0m).ToList(),
            salio.Select((s, i) => (s.Sitio, ReglaReparto.Redondear(s.Cantidad - bien[i]))).Where(s => s.Item2 > 0m).Reverse().ToList(),
            falta);
    }
}

/// <summary>
/// Salidas y devoluciones del libro de existencias que no eligen a mano ubicación ni lote: ventas (factura, ticket,
/// albarán), movimientos de la ficha del artículo, fabricaciones y servicio de reservas.
/// Reparte cada salida con <see cref="ReglaReparto"/> sobre las existencias reales del artículo y registra
/// un movimiento por tramo. No guarda: lo hace quien la usa, con su unidad de trabajo.
/// </summary>
public sealed class SalidasStock
{
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioLotes _lotes;
    private readonly AlmacenPorDefecto _porDefecto;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly UbicacionHabitual _ubicaciones;
    private readonly LugaresStock _lugares;
    private readonly IRepositorioReservas _reservas;
    private readonly IReloj _reloj;

    public SalidasStock(IRepositorioExistencias existencias, IRepositorioMovimientos movimientos, IRepositorioLotes lotes,
        AlmacenPorDefecto porDefecto, IConsultaArticulosInventario articulos, UbicacionHabitual ubicaciones, LugaresStock lugares, IRepositorioReservas reservas, IReloj reloj)
    {
        _reservas = reservas;
        _lugares = lugares;
        _ubicaciones = ubicaciones;
        _existencias = existencias;
        _movimientos = movimientos;
        _lotes = lotes;
        _porDefecto = porDefecto;
        _articulos = articulos;
        _reloj = reloj;
    }

    /// <summary>
    /// Saca la cantidad de la orden, repartida según las reglas del artículo. Devuelve lo que quedó sin sacar: siempre 0 salvo
    /// con <see cref="SiFaltaStock.SacarLoQueHaya"/>. Con <see cref="SiFaltaStock.Fallar"/> no toca nada si
    /// no hay bastante.
    /// </summary>
    public async Task<Resultado<decimal>> SacarAsync(Guid empresaId, OrdenSalida orden, CancellationToken ct = default)
    {
        var salida = await SacarTramosAsync(empresaId, orden, ct).ConfigureAwait(false);
        return salida.EsFallo ? Resultado.Fallo<decimal>(salida.Error) : Resultado.Ok(salida.Valor.Resto);
    }

    /// <summary>Lo mismo que <see cref="SacarAsync"/>, diciendo además de dónde ha salido cada parte.</summary>
    public async Task<Resultado<SalidaRepartida>> SacarTramosAsync(Guid empresaId, OrdenSalida orden, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(orden);
        var cantidad = ReglaReparto.Redondear(orden.Cantidad);
        if (cantidad <= 0m)
        {
            return Resultado.Fallo<SalidaRepartida>(Error.Validacion("inventario.cantidad_invalida", "La cantidad debe ser mayor que cero."));
        }

        var candidatas = (await _existencias.CargarPorProductoAsync(empresaId, orden.ProductoId, orden.AlmacenId, ct).ConfigureAwait(false))
            .Where(e => (orden.UbicacionId is null || e.UbicacionId == orden.UbicacionId)
                && (orden.Lote is null || string.Equals(e.Lote, orden.Lote, StringComparison.Ordinal)))
            .ToList();

        // Sin almacén en la orden se prefiere el por defecto cuando el stock está repartido en varios.
        var preferente = orden.AlmacenId;
        if (preferente is null && candidatas.Where(e => e.Cantidad > 0m).Select(e => e.AlmacenId).Distinct().Skip(1).Any())
        {
            preferente = await _porDefecto.ResolverAsync(empresaId, ct).ConfigureAwait(false);
        }

        var huecos = await HuecosAsync(empresaId, orden.ProductoId, candidatas, ct).ConfigureAwait(false);
        var fecha = orden.Fecha ?? Hoy();

        // Lo que se sirve a un cliente no sale de lotes caducados ni con poca vida, salvo que se pida ese lote
        // expresamente. Una merma o un ajuste sí los da de baja: suele ser justo lo caducado lo que se tira.
        var lotes = orden.Lotes ?? (orden.Tipo == TipoMovimientoInventario.Venta ? QueLotes.ParaServir : QueLotes.Todos);
        var articulo = await _articulos.ObtenerAsync(orden.ProductoId, ct).ConfigureAwait(false);
        var criterio = CriterioSalida.De(articulo.Lotes, lotes, fecha);
        if (orden.Lote is not null)
        {
            criterio = criterio.ParaLotePedido();
        }

        // Quien dice de qué ubicación se saca a mano ya sabe que está bloqueada.
        if (orden.UbicacionId is not null && lotes != QueLotes.ParaServir)
        {
            criterio = criterio with { ConRetenido = true };
        }

        var tramos = ReglaReparto.Repartir(huecos.Keys, cantidad, criterio, preferente).ToList();
        var asignado = ReglaReparto.Redondear(tramos.Sum(t => t.Cantidad));
        if (asignado < cantidad && orden.SiFalta == SiFaltaStock.Fallar)
        {
            return Resultado.Fallo<SalidaRepartida>(Error.Validacion("existencia.insuficiente",
                $"No hay stock suficiente (disponible {asignado.EnEspanol()}{ReglaReparto.Fuera(huecos.Keys, criterio).Nota})."));
        }

        // Una entrega ya es un hecho: antes de dejar el almacén en negativo, sale de lo que tiene poca vida. De lo caducado o lo
        // que está bloqueado, nunca.
        if (asignado < cantidad && orden.SiFalta == SiFaltaStock.DejarEnNegativo && criterio.Lotes == QueLotes.ParaServir)
        {
            tramos.AddRange(ReglaReparto.Repartir(huecos.Keys.Where(h => !criterio.Sale(h)), cantidad - asignado, criterio with { Lotes = QueLotes.SinCaducar }, preferente));
            asignado = ReglaReparto.Redondear(tramos.Sum(t => t.Cantidad));
        }

        var hechos = new List<MovimientoInventario>(tramos.Count);
        foreach (var tramo in tramos)
        {
            // Cada tramo cabe en su hueco: la existencia no queda en negativo.
            huecos[tramo.Hueco].Sacar(tramo.Cantidad);
            hechos.Add(Registrar(empresaId, orden, tramo.Hueco.AlmacenId, tramo.Hueco.UbicacionId, tramo.Hueco.Lote, tramo.Cantidad, fecha));
        }

        var resto = ReglaReparto.Redondear(cantidad - asignado);
        if (resto > 0m && orden.SiFalta == SiFaltaStock.DejarEnNegativo)
        {
            var almacen = orden.AlmacenId ?? await _porDefecto.ResolverAsync(empresaId, ct).ConfigureAwait(false);
            var general = await ObtenerOCrearAsync(empresaId, orden.ProductoId, almacen, null, null, ct).ConfigureAwait(false);
            general.Sacar(resto);
            hechos.Add(Registrar(empresaId, orden, almacen, null, null, resto, fecha));
            resto = 0m;
        }

        return Resultado.Ok(new SalidaRepartida(tramos, resto, hechos));
    }

    /// <summary>
    /// Saca la cantidad justo del sitio y el lote de la orden (sin ubicación, de lo que está sin ubicar), aunque esté bloqueado o caducado: lo ha
    /// elegido quien lo saca. Null si ahí no hay bastante.
    /// </summary>
    public async Task<MovimientoInventario?> SacarDeAsync(Guid empresaId, Guid almacenId, OrdenSalida orden, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(orden);
        var cantidad = ReglaReparto.Redondear(orden.Cantidad);
        var hay = await _existencias.ObtenerAsync(empresaId, orden.ProductoId, almacenId, orden.UbicacionId, orden.Lote, ct).ConfigureAwait(false);
        return hay is null || hay.Disminuir(cantidad).EsFallo ? null : Registrar(empresaId, orden, almacenId, orden.UbicacionId, orden.Lote, cantidad, orden.Fecha ?? Hoy());
    }

    /// <summary>
    /// Devuelve al almacén lo vendido con una referencia (anulación o rectificativa a la baja): vuelve a
    /// la misma ubicación y lote de donde salió, sin pasar de lo que salió y no se ha devuelto ya. Lo que
    /// no se encuentre (venta anterior al libro único o sin referencia) entra en el almacén indicado o en el por
    /// defecto, en la ubicación habitual del artículo. Los movimientos llevan la referencia de la venta original.
    /// </summary>
    /// <param name="entregas">Los albaranes con los que salió, si la factura se hizo de lo ya entregado: se miran después de la referencia.</param>
    /// <param name="documento">El documento por el que vuelve.</param>
    /// <param name="soloLoQueSalio">Lo que no se encuentre no entra en ningún sitio: es de un artículo sin control de stock, que pudo no salir del almacén.</param>
    public async Task DevolverVentaAsync(Guid empresaId, Guid productoId, decimal cantidad, string motivo,
        string? referencia, Guid? almacenId = null, DateOnly? fechaDevolucion = null, IReadOnlyList<EntregaConAlbaran>? entregas = null,
        DocumentoOrigen? documento = null, bool soloLoQueSalio = false, CancellationToken ct = default)
    {
        var restante = ReglaReparto.Redondear(cantidad);
        if (restante <= 0m)
        {
            return;
        }

        var fecha = _reloj.NoFutura(fechaDevolucion);
        var refVenta = string.IsNullOrWhiteSpace(referencia) ? null : referencia.Trim();
        var salidas = new List<EntregaConAlbaran?>(entregas ?? []);
        salidas.Insert(0, null);
        foreach (var entrega in salidas)
        {
            if (restante <= 0m)
            {
                break;
            }

            if ((entrega?.Referencia ?? refVenta) is not { } salioCon)
            {
                continue;
            }

            var movimientos = (await _movimientos.ListarVentasPorReferenciaAsync(empresaId, productoId, salioCon, ct).ConfigureAwait(false))
                .Where(m => entrega is null || entrega.Es(m, _reloj)).ToList();

            // Pendiente de volver por hueco: lo vendido menos lo ya devuelto. Se devuelve antes lo último que salió.
            var pendientes = movimientos
                .GroupBy(m => (m.AlmacenId, m.UbicacionId, m.Lote))
                .Select(g => (Hueco: g.Key, Pendiente: ReglaReparto.Redondear(-g.Sum(m => m.Cantidad))))
                .Where(p => p.Pendiente > 0m)
                .Reverse()
                .ToList();

            foreach (var (hueco, pendiente) in pendientes)
            {
                if (restante <= 0m)
                {
                    break;
                }

                var volver = Math.Min(restante, pendiente);
                var existencia = await ObtenerOCrearAsync(empresaId, productoId, hueco.AlmacenId, hueco.UbicacionId, hueco.Lote, ct).ConfigureAwait(false);
                existencia.Aumentar(volver);
                Devolver(empresaId, productoId, hueco.AlmacenId, hueco.UbicacionId, hueco.Lote,
                    volver, fecha, motivo, salioCon, documento);
                restante = ReglaReparto.Redondear(restante - volver);
            }
        }

        if (restante > 0m && !soloLoQueSalio)
        {
            var almacen = almacenId ?? await _porDefecto.ResolverAsync(empresaId, ct).ConfigureAwait(false);
            var ubicacion = await _ubicaciones.ResolverAsync(empresaId, productoId, almacen, ct: ct).ConfigureAwait(false);
            var general = await ObtenerOCrearAsync(empresaId, productoId, almacen, ubicacion, null, ct).ConfigureAwait(false);
            general.Aumentar(restante);
            Devolver(empresaId, productoId, almacen, ubicacion, null, restante, fecha, motivo, refVenta, documento);
        }
    }

    /// <summary>Qué hay que mover para que lo que salió de un artículo con un albarán quede como se pide. No mueve nada.</summary>
    /// <param name="queda">Lo que ha de haber salido, por lote elegido (null = del que tocara). Vacío = nada.</param>
    /// <param name="soloDe">El almacén del que ha de haber salido todo. Null = vale cualquiera.</param>
    public async Task<PlanDeCorreccion> PlanDeCorreccionAsync(Guid empresaId, Guid productoId, EntregaConAlbaran entrega, IEnumerable<(string? Lote, decimal Cantidad)> queda, Guid? soloDe,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(entrega);
        // Lo que se devolvió con una rectificativa no lo dejó de entregar el albarán: ni falta ni sobra.
        var salio = (await _movimientos.ListarVentasPorReferenciaAsync(empresaId, productoId, entrega.Referencia, ct).ConfigureAwait(false))
            .Where(m => entrega.EsSuyo(m, _reloj))
            .GroupBy(m => new SitioSalida(m.AlmacenId, m.UbicacionId, m.Lote))
            .Select(g => (g.Key, ReglaReparto.Redondear(-g.Sum(m => m.Cantidad)))).Where(s => s.Item2 > 0m).ToList();
        return PlanDeCorreccion.Hacer(salio, queda, soloDe);
    }

    /// <summary>Devuelve a su sitio lo que sobra según el plan y, si la entrega es de otro día, pasa a él lo que se queda.</summary>
    /// <param name="fechaAnterior">El día que decía antes, si se ha cambiado: con él vuelve lo que sobra.</param>
    public async Task CorregirAsync(Guid empresaId, Guid productoId, PlanDeCorreccion plan, EntregaConAlbaran entrega, DateOnly fecha, DateOnly? fechaAnterior, string motivo, string motivoSalida,
        DocumentoOrigen documento, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(entrega);
        var (antes, ahora) = (_reloj.NoFutura(fechaAnterior ?? fecha), _reloj.NoFutura(fecha));
        foreach (var (sitio, cantidad) in plan.Vuelve)
        {
            (await ObtenerOCrearAsync(empresaId, productoId, sitio.AlmacenId, sitio.UbicacionId, sitio.Lote, ct).ConfigureAwait(false)).Aumentar(cantidad);
            Devolver(empresaId, productoId, sitio.AlmacenId, sitio.UbicacionId, sitio.Lote, cantidad, antes, motivo, entrega.Referencia, documento);
        }

        if (antes == ahora)
        {
            return;
        }

        // Las existencias de hoy no cambian; las de los días de en medio, sí.
        foreach (var (sitio, cantidad) in plan.SeQueda)
        {
            Devolver(empresaId, productoId, sitio.AlmacenId, sitio.UbicacionId, sitio.Lote, cantidad, antes, motivo, entrega.Referencia, documento);
            Registrar(empresaId, new OrdenSalida(productoId, cantidad, TipoMovimientoInventario.Venta, motivoSalida, entrega.Referencia, Documento: documento),
                sitio.AlmacenId, sitio.UbicacionId, sitio.Lote, cantidad, ahora);
        }
    }

    /// <summary>¿Ha entrado alguna vez en el almacén? Aunque ya no quede nada.</summary>
    public async Task<bool> HaEntradoAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) =>
        (await _existencias.CargarPorProductoAsync(empresaId, productoId, null, ct).ConfigureAwait(false)).Count > 0;

    /// <summary>Stock total del artículo (o de uno de sus lotes) en la empresa, en todos los almacenes, con lo que lleve esta unidad de trabajo.</summary>
    public async Task<decimal> TotalAsync(Guid empresaId, Guid productoId, string? lote = null, CancellationToken ct = default)
    {
        var existencias = await _existencias.CargarPorProductoAsync(empresaId, productoId, null, ct).ConfigureAwait(false);
        return ReglaReparto.Redondear(existencias.Where(e => lote is null || string.Equals(e.Lote, lote, StringComparison.Ordinal)).Sum(e => e.Cantidad));
    }

    private async Task<Dictionary<HuecoStock, Existencia>> HuecosAsync(Guid empresaId, Guid productoId, IReadOnlyList<Existencia> existencias, CancellationToken ct)
    {
        var huecos = new Dictionary<HuecoStock, Existencia>(ReferenceEqualityComparer.Instance);
        if (existencias.Count == 0)
        {
            return huecos;
        }

        var fechas = StockPorLotes.SinFechas;
        if (existencias.Any(e => e.Lote is not null))
        {
            fechas = await _lotes.FechasAsync(empresaId, productoId, Hoy(), ct).ConfigureAwait(false);
        }

        var lugar = await _lugares.DeAsync(existencias.Select(e => (e.AlmacenId, e.UbicacionId)), ct).ConfigureAwait(false);
        IReadOnlyList<HuecoStock> leidos = existencias.Select(e =>
            HuecoStock.En(lugar(e.AlmacenId, e.UbicacionId), e.AlmacenId, e.UbicacionId, e.Lote, e.Lote is { } l ? fechas.GetValueOrDefault(l) : null, e.Cantidad)).ToList();

        // Solo se aparta en un hueco lo reservado con su lote o su ubicación.
        if (existencias.Any(e => e.Lote is not null || e.UbicacionId is not null)
            && (await _reservas.VivasAsync(empresaId, productoId, ct).ConfigureAwait(false)).Where(r => r.Concreta).ToList() is { Count: > 0 } concretas)
        {
            leidos = ReglaReparto.Apartar(leidos, concretas, new CriterioSalida(Hoy())).Huecos;
        }

        for (var i = 0; i < existencias.Count; i++)
        {
            huecos[leidos[i]] = existencias[i];
        }

        return huecos;
    }

    internal async Task<Existencia> ObtenerOCrearAsync(Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId, string? lote, CancellationToken ct)
    {
        var existencia = await _existencias.ObtenerAsync(empresaId, productoId, almacenId, ubicacionId, lote, ct).ConfigureAwait(false);
        if (existencia is null)
        {
            existencia = Existencia.Nueva(empresaId, productoId, almacenId, ubicacionId, lote);
            _existencias.Agregar(existencia);
        }

        return existencia;
    }

    private MovimientoInventario Registrar(Guid empresaId, OrdenSalida orden, Guid almacenId, Guid? ubicacionId, string? lote, decimal cantidad, DateOnly fecha)
    {
        var movimiento = MovimientoInventario.Registrar(empresaId, orden.ProductoId, almacenId, ubicacionId, orden.Tipo, -cantidad, fecha, orden.Motivo, orden.Referencia, _reloj, lote,
            operacionId: orden.OperacionId, origen: orden.Documento);
        _movimientos.Agregar(movimiento);
        return movimiento;
    }

    private void Devolver(Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId, string? lote, decimal cantidad, DateOnly fecha, string motivo, string? referencia,
        DocumentoOrigen? documento) =>
        _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, productoId, almacenId, ubicacionId, TipoMovimientoInventario.DevolucionVenta,
            cantidad, fecha, motivo, referencia, _reloj, lote, origen: documento));

    private DateOnly Hoy() => _reloj.Hoy;
}
