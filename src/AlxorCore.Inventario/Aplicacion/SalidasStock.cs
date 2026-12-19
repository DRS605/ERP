using AlxorCore.Inventario.Dominio;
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

/// <summary>Lo que hay de un artículo en un almacén, ubicación y lote, con la caducidad del lote.</summary>
public sealed record HuecoStock(Guid AlmacenId, Guid? UbicacionId, string? UbicacionCodigo, string? Lote, DateOnly? Caducidad, decimal Cantidad);

/// <summary>Un tramo de una salida: cuánto sale de un hueco.</summary>
public sealed record TramoSalida(HuecoStock Hueco, decimal Cantidad);

/// <summary>
/// Regla FEFO (<i>First Expired, First Out</i>) para repartir una salida entre los huecos con stock:
/// sale antes lo que antes caduca, y los lotes sin caducidad y el stock sin lote, al final. A igual
/// caducidad sale primero el almacén preferente (el del documento o el por defecto) y después por
/// código de ubicación y de lote. Es la misma regla para el picking, las entregas y las ventas.
/// Con fecha de salida, los lotes <b>caducados</b> (caducidad anterior a esa fecha) no entran en el
/// reparto: es lo que se usa en lo que se sirve a un cliente (ventas, albaranes, reservas, picking).
/// </summary>
public static class ReglaFefo
{
    private const string AlFinal = "\uffff";

    /// <summary>
    /// Reparte la cantidad entre los huecos. <paramref name="fechaSalida"/>: si se indica, se saltan los
    /// huecos con un lote ya caducado en esa fecha (un lote que caduca ese mismo día aún sale).
    /// </summary>
    public static IReadOnlyList<TramoSalida> Repartir(IEnumerable<HuecoStock> huecos, decimal cantidad, Guid? almacenPreferente = null, DateOnly? fechaSalida = null)
    {
        ArgumentNullException.ThrowIfNull(huecos);
        var tramos = new List<TramoSalida>();
        var restante = Redondear(cantidad);
        if (restante <= 0m)
        {
            return tramos;
        }

        var ordenados = huecos
            .Where(h => h.Cantidad > 0m && !Caducado(h, fechaSalida))
            .OrderBy(h => h.Caducidad ?? DateOnly.MaxValue)
            .ThenBy(h => almacenPreferente is { } p && h.AlmacenId == p ? 0 : 1)
            .ThenBy(h => h.UbicacionCodigo ?? AlFinal, StringComparer.Ordinal)
            .ThenBy(h => h.Lote ?? AlFinal, StringComparer.Ordinal);

        foreach (var hueco in ordenados)
        {
            if (restante <= 0m)
            {
                break;
            }

            var coger = Redondear(Math.Min(restante, hueco.Cantidad));
            tramos.Add(new TramoSalida(hueco, coger));
            restante = Redondear(restante - coger);
        }

        return tramos;
    }

    /// <summary>¿El hueco es de un lote caducado en la fecha indicada? Sin fecha, nunca.</summary>
    public static bool Caducado(HuecoStock hueco, DateOnly? fecha)
    {
        ArgumentNullException.ThrowIfNull(hueco);
        return fecha is { } f && hueco.Caducidad is { } c && c < f;
    }

    /// <summary>Cantidad en lotes caducados en la fecha indicada (la que el reparto deja fuera).</summary>
    public static decimal CantidadCaducada(IEnumerable<HuecoStock> huecos, DateOnly fecha)
    {
        ArgumentNullException.ThrowIfNull(huecos);
        return Redondear(huecos.Where(h => h.Cantidad > 0m && Caducado(h, fecha)).Sum(h => h.Cantidad));
    }

    public static decimal Redondear(decimal valor) => Math.Round(valor, 3, MidpointRounding.AwayFromZero);
}

/// <summary>
/// Almacén por defecto de la empresa: adonde van los movimientos que no indican almacén (stock inicial y
/// movimientos de la ficha del artículo, ventas sin almacén, recepciones sin almacén). Es el primero, por
/// código, de sus almacenes activos; si la empresa aún no tiene ninguno se da de alta el «Almacén
/// general», que se guarda con la unidad de trabajo de quien lo pide.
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
        var nuevo = Almacen.Crear(empresaId, grupo, CodigoGeneral(empresaId), NombreGeneral).Valor;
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
/// <param name="ExcluirCaducados">
/// Si el reparto FEFO se salta los lotes caducados en la fecha de salida. Por defecto, sí en las ventas
/// (lo que se sirve a un cliente) y no en mermas ni ajustes, que suelen ser justo lo caducado. Con un
/// lote pedido expresamente no se excluye nada.
/// </param>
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
    bool? ExcluirCaducados = null);

/// <summary>
/// Salidas, devoluciones y entradas del libro de existencias que no eligen a mano ubicación ni lote:
/// ventas (factura, ticket, albarán), movimientos de la ficha del artículo y servicio de reservas.
/// Reparte cada salida con <see cref="ReglaFefo"/> sobre las existencias reales del artículo y registra
/// un movimiento por tramo. No guarda: lo hace quien la usa, con su unidad de trabajo.
/// </summary>
public sealed class SalidasStock
{
    private static readonly IReadOnlyDictionary<string, DateOnly?> SinCaducidades = new Dictionary<string, DateOnly?>();

    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioLotes _lotes;
    private readonly IRepositorioAlmacenes _almacenes;
    private readonly AlmacenPorDefecto _porDefecto;
    private readonly IReloj _reloj;

    public SalidasStock(IRepositorioExistencias existencias, IRepositorioMovimientos movimientos, IRepositorioLotes lotes,
        IRepositorioAlmacenes almacenes, AlmacenPorDefecto porDefecto, IReloj reloj)
    {
        _existencias = existencias;
        _movimientos = movimientos;
        _lotes = lotes;
        _almacenes = almacenes;
        _porDefecto = porDefecto;
        _reloj = reloj;
    }

    /// <summary>
    /// Saca la cantidad de la orden repartida por FEFO. Devuelve lo que quedó sin sacar: siempre 0 salvo
    /// con <see cref="SiFaltaStock.SacarLoQueHaya"/>. Con <see cref="SiFaltaStock.Fallar"/> no toca nada si
    /// no hay bastante.
    /// </summary>
    public async Task<Resultado<decimal>> SacarAsync(Guid empresaId, OrdenSalida orden, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(orden);
        var cantidad = ReglaFefo.Redondear(orden.Cantidad);
        if (cantidad <= 0m)
        {
            return Resultado.Fallo<decimal>(Error.Validacion("inventario.cantidad_invalida", "La cantidad debe ser mayor que cero."));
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

        // Lo que se sirve a un cliente no sale de lotes caducados, salvo que se pida ese lote expresamente.
        // Una merma o un ajuste sí los da de baja: suele ser justo lo caducado lo que se tira.
        var excluir = orden.Lote is null && (orden.ExcluirCaducados ?? orden.Tipo == TipoMovimientoInventario.Venta);
        DateOnly? excluirCaducadosA = excluir ? fecha : null;
        var tramos = ReglaFefo.Repartir(huecos.Keys, cantidad, preferente, excluirCaducadosA);
        var asignado = ReglaFefo.Redondear(tramos.Sum(t => t.Cantidad));
        if (asignado < cantidad && orden.SiFalta == SiFaltaStock.Fallar)
        {
            var caducado = excluirCaducadosA is { } f ? ReglaFefo.CantidadCaducada(huecos.Keys, f) : 0m;
            var nota = caducado > 0m ? $"; hay {caducado} en lotes caducados, que no se sirven" : "";
            return Resultado.Fallo<decimal>(Error.Validacion("existencia.insuficiente", $"No hay stock suficiente (disponible {asignado}{nota})."));
        }

        foreach (var tramo in tramos)
        {
            // Cada tramo cabe en su hueco: la existencia no queda en negativo.
            huecos[tramo.Hueco].Sacar(tramo.Cantidad);
            Registrar(empresaId, orden.ProductoId, tramo.Hueco.AlmacenId, tramo.Hueco.UbicacionId, tramo.Hueco.Lote,
                orden.Tipo, -tramo.Cantidad, fecha, orden.Motivo, orden.Referencia);
        }

        var resto = ReglaFefo.Redondear(cantidad - asignado);
        if (resto > 0m && orden.SiFalta == SiFaltaStock.DejarEnNegativo)
        {
            var almacen = orden.AlmacenId ?? await _porDefecto.ResolverAsync(empresaId, ct).ConfigureAwait(false);
            var general = await ObtenerOCrearAsync(empresaId, orden.ProductoId, almacen, null, null, ct).ConfigureAwait(false);
            general.Sacar(resto);
            Registrar(empresaId, orden.ProductoId, almacen, null, null, orden.Tipo, -resto, fecha, orden.Motivo, orden.Referencia);
            resto = 0m;
        }

        return Resultado.Ok(resto);
    }

    /// <summary>
    /// Entrada sin ubicación ni lote en el almacén indicado o en el por defecto: stock inicial y entradas
    /// de la ficha del artículo.
    /// </summary>
    public async Task<Resultado> EntrarAsync(Guid empresaId, Guid productoId, decimal cantidad, TipoMovimientoInventario tipo,
        string motivo, string? referencia = null, Guid? almacenId = null, CancellationToken ct = default)
    {
        cantidad = ReglaFefo.Redondear(cantidad);
        if (cantidad <= 0m)
        {
            return Resultado.Fallo(Error.Validacion("inventario.cantidad_invalida", "La cantidad debe ser mayor que cero."));
        }

        var almacen = almacenId ?? await _porDefecto.ResolverAsync(empresaId, ct).ConfigureAwait(false);
        var existencia = await ObtenerOCrearAsync(empresaId, productoId, almacen, null, null, ct).ConfigureAwait(false);
        existencia.Aumentar(cantidad);
        Registrar(empresaId, productoId, almacen, null, null, tipo, cantidad, Hoy(), motivo, referencia);
        return Resultado.Ok();
    }

    /// <summary>
    /// Devuelve al almacén lo vendido con una referencia (anulación o rectificativa a la baja): vuelve a
    /// la misma ubicación y lote de donde salió, sin pasar de lo que salió y no se ha devuelto ya. Lo que
    /// no se encuentre (venta anterior al libro único o sin referencia) entra en la existencia general del
    /// almacén indicado o del por defecto. Los movimientos llevan la referencia de la venta original.
    /// </summary>
    public async Task DevolverVentaAsync(Guid empresaId, Guid productoId, decimal cantidad, string motivo,
        string? referencia, Guid? almacenId = null, CancellationToken ct = default)
    {
        var restante = ReglaFefo.Redondear(cantidad);
        if (restante <= 0m)
        {
            return;
        }

        var fecha = Hoy();
        var refVenta = string.IsNullOrWhiteSpace(referencia) ? null : referencia.Trim();
        if (refVenta is not null)
        {
            var movimientos = await _movimientos.ListarVentasPorReferenciaAsync(empresaId, productoId, refVenta, ct).ConfigureAwait(false);

            // Pendiente de volver por hueco: lo vendido menos lo ya devuelto. Se devuelve antes lo último que salió.
            var pendientes = movimientos
                .GroupBy(m => (m.AlmacenId, m.UbicacionId, m.Lote))
                .Select(g => (Hueco: g.Key, Pendiente: ReglaFefo.Redondear(-g.Sum(m => m.Cantidad))))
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
                Registrar(empresaId, productoId, hueco.AlmacenId, hueco.UbicacionId, hueco.Lote,
                    TipoMovimientoInventario.DevolucionVenta, volver, fecha, motivo, refVenta);
                restante = ReglaFefo.Redondear(restante - volver);
            }
        }

        if (restante > 0m)
        {
            var almacen = almacenId ?? await _porDefecto.ResolverAsync(empresaId, ct).ConfigureAwait(false);
            var general = await ObtenerOCrearAsync(empresaId, productoId, almacen, null, null, ct).ConfigureAwait(false);
            general.Aumentar(restante);
            Registrar(empresaId, productoId, almacen, null, null, TipoMovimientoInventario.DevolucionVenta, restante, fecha, motivo, refVenta);
        }
    }

    /// <summary>Stock total del artículo en la empresa (todos los almacenes), con lo que lleve esta unidad de trabajo.</summary>
    public async Task<decimal> TotalAsync(Guid empresaId, Guid productoId, CancellationToken ct = default)
    {
        var existencias = await _existencias.CargarPorProductoAsync(empresaId, productoId, null, ct).ConfigureAwait(false);
        return ReglaFefo.Redondear(existencias.Sum(e => e.Cantidad));
    }

    private async Task<Dictionary<HuecoStock, Existencia>> HuecosAsync(Guid empresaId, Guid productoId, IReadOnlyList<Existencia> existencias, CancellationToken ct)
    {
        var huecos = new Dictionary<HuecoStock, Existencia>(ReferenceEqualityComparer.Instance);
        if (existencias.Count == 0)
        {
            return huecos;
        }

        var caducidades = SinCaducidades;
        if (existencias.Any(e => e.Lote is not null))
        {
            caducidades = await _lotes.CaducidadesAsync(empresaId, productoId, ct).ConfigureAwait(false);
        }

        var codigos = new Dictionary<Guid, string>();
        if (existencias.Any(e => e.UbicacionId is not null))
        {
            foreach (var u in await _almacenes.ListarUbicacionesAsync(null, ct).ConfigureAwait(false))
            {
                codigos[u.Id] = u.Codigo;
            }
        }

        foreach (var e in existencias)
        {
            var codigo = e.UbicacionId is { } u && codigos.TryGetValue(u, out var c) ? c : null;
            var caducidad = e.Lote is { } l && caducidades.TryGetValue(l, out var cad) ? cad : null;
            huecos[new HuecoStock(e.AlmacenId, e.UbicacionId, codigo, e.Lote, caducidad, e.Cantidad)] = e;
        }

        return huecos;
    }

    private async Task<Existencia> ObtenerOCrearAsync(Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId, string? lote, CancellationToken ct)
    {
        var existencia = await _existencias.ObtenerAsync(empresaId, productoId, almacenId, ubicacionId, lote, ct).ConfigureAwait(false);
        if (existencia is null)
        {
            existencia = Existencia.Nueva(empresaId, productoId, almacenId, ubicacionId, lote);
            _existencias.Agregar(existencia);
        }

        return existencia;
    }

    private void Registrar(Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId, string? lote,
        TipoMovimientoInventario tipo, decimal cantidadConSigno, DateOnly fecha, string motivo, string? referencia) =>
        _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, productoId, almacenId, ubicacionId, tipo,
            cantidadConSigno, fecha, motivo, referencia, _reloj, lote));

    private DateOnly Hoy() => DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);
}
