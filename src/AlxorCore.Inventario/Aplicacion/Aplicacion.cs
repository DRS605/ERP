using System.Text.Json.Serialization;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

// ---------------------------------------------------------------------------- DTOs
public sealed record ExistenciaDto(Guid ProductoId, Guid AlmacenId, string AlmacenNombre, Guid? UbicacionId, string? UbicacionCodigo, decimal Cantidad, string? Lote = null);

/// <param name="Fecha">El día en que se movió la mercancía: el del documento.</param>
/// <param name="CreadoEn">Cuándo se apuntó.</param>
/// <param name="AnulaMovimientoId">El movimiento que deshace, si es una anulación.</param>
public sealed record MovimientoDto(Guid Id, Guid ProductoId, Guid AlmacenId, Guid? UbicacionId, string Tipo, decimal Cantidad, DateOnly Fecha, string? Motivo, string? Referencia, string? Lote = null,
    DateTimeOffset CreadoEn = default, Guid? OperacionId = null, string? OrigenTipo = null, Guid? OrigenId = null, Guid? AnulaMovimientoId = null);

// ---------------------------------------------------------------------------- Puertos
public interface IRepositorioExistencias
{
    /// <summary>Existencia exacta (almacén, ubicación y lote), incluida la recién añadida y aún sin guardar.</summary>
    Task<Existencia?> ObtenerAsync(Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId, string? lote, CancellationToken ct = default);
    void Agregar(Existencia existencia);

    /// <summary>
    /// Carga con seguimiento todas las existencias de un artículo (de un almacén, si se indica), incluidas
    /// las añadidas en esta unidad de trabajo, para repartir una salida sobre sus valores actuales.
    /// </summary>
    Task<IReadOnlyList<Existencia>> CargarPorProductoAsync(Guid empresaId, Guid productoId, Guid? almacenId, CancellationToken ct = default);
    Task<IReadOnlyList<ExistenciaDto>> ListarPorProductoAsync(Guid empresaId, Guid productoId, CancellationToken ct = default);
    Task<IReadOnlyList<ExistenciaDto>> ListarPorAlmacenAsync(Guid empresaId, Guid almacenId, CancellationToken ct = default);
    Task<IReadOnlyList<ExistenciaDto>> ListarPorLoteAsync(Guid empresaId, Guid productoId, string lote, CancellationToken ct = default);
}

public interface IRepositorioMovimientos
{
    void Agregar(MovimientoInventario movimiento);
    Task<IReadOnlyList<MovimientoDto>> ListarPorProductoAsync(Guid empresaId, Guid productoId, CancellationToken ct = default);
    Task<IReadOnlyList<MovimientoDto>> ListarPorLoteAsync(Guid empresaId, Guid productoId, string lote, CancellationToken ct = default);

    /// <summary>Los movimientos que se hicieron juntos en esas operaciones: lo que se gastó y lo que salió.</summary>
    Task<IReadOnlyList<MovimientoDto>> ListarPorOperacionesAsync(Guid empresaId, IReadOnlyCollection<Guid> operaciones, CancellationToken ct = default);

    /// <summary>Movimientos de un artículo (opcional por almacén/lote) en orden cronológico ASC, para el kardex.</summary>
    Task<IReadOnlyList<MovimientoDto>> ListarParaKardexAsync(Guid empresaId, Guid productoId, Guid? almacenId, string? lote, CancellationToken ct = default);

    /// <summary>
    /// Ventas y devoluciones de venta de un artículo con una referencia de documento (p. ej. el número de
    /// la factura), en orden cronológico ASC. Sirve para devolver la mercancía a donde salió.
    /// </summary>
    Task<IReadOnlyList<MovimientoDto>> ListarVentasPorReferenciaAsync(Guid empresaId, Guid productoId, string referencia, CancellationToken ct = default);

    /// <summary>Lo que movió un documento, sin sus anulaciones, en el orden en que se hizo.</summary>
    Task<IReadOnlyList<MovimientoInventario>> DelDocumentoAsync(Guid empresaId, DocumentoOrigen documento, CancellationToken ct = default) =>
        Task.FromResult<IReadOnlyList<MovimientoInventario>>([]);
}

public interface IUnidadDeTrabajoInventario : IUnidadDeTrabajo;

// ---------------------------------------------------------------------------- Comandos
/// <param name="Lote">Lote (o número de serie) del movimiento.</param>
/// <param name="Lotes">En una entrada, varios lotes en vez de uno: tienen que sumar la cantidad. Con números de serie, uno por unidad.</param>
/// <param name="UbicacionId">En una entrada, null = la ubicación por defecto del artículo.</param>
/// <param name="Repartir">En una salida, coger de los huecos del almacén según las reglas del artículo (sin lo caducado) en vez de uno solo.</param>
public sealed record MovimientoComando(Guid ProductoId, Guid AlmacenId, decimal Cantidad, Guid? UbicacionId = null, DateOnly? Fecha = null, string? Motivo = null, string? Referencia = null, string? Lote = null, decimal? CosteUnitario = null, DateOnly? Caducidad = null, string? Origen = null, Guid? PartidaId = null,
    DateOnly? FechaFabricacion = null, string? LoteProveedor = null, Guid? ProveedorId = null, IReadOnlyList<LoteEntrada>? Lotes = null,
    bool Repartir = false)
{
    /// <summary>El documento del que sale. Lo pone quien llama desde dentro: nunca llega de fuera.</summary>
    [JsonIgnore]
    public DocumentoOrigen? Documento { get; init; }
}

/// <param name="UbicacionDestinoId">Null, a otro almacén = la ubicación por defecto del artículo en él.</param>
/// <param name="Repartir">Coger de los huecos del almacén de origen según las reglas del artículo (sin lo caducado) en vez de uno solo.</param>
public sealed record TraspasoComando(Guid ProductoId, decimal Cantidad, Guid AlmacenOrigenId, Guid AlmacenDestinoId, Guid? UbicacionOrigenId = null, Guid? UbicacionDestinoId = null, DateOnly? Fecha = null, string? Lote = null,
    string? Motivo = null, string? Referencia = null, bool Repartir = false);

// ---------------------------------------------------------------------------- Movimientos de stock
public sealed class MovimientosInventario
{
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly EntradasStock _entradas;
    private readonly SalidasStock _salidas;
    private readonly StockPorLotes _stock;
    private readonly UbicacionHabitual _ubicaciones;
    private readonly LugaresStock _lugares;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public MovimientosInventario(IRepositorioExistencias existencias, IRepositorioMovimientos movimientos, EntradasStock entradas, SalidasStock salidas, StockPorLotes stock,
        UbicacionHabitual ubicaciones, LugaresStock lugares, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _lugares = lugares;
        _existencias = existencias; _movimientos = movimientos; _entradas = entradas; _salidas = salidas; _stock = stock; _ubicaciones = ubicaciones; _unidad = unidad; _reloj = reloj;
    }

    private async Task<Existencia> ObtenerOCrearAsync(Guid empresaId, Guid productoId, Guid almacenId, Guid? ubicacionId, string? lote, CancellationToken ct)
    {
        var e = await _existencias.ObtenerAsync(empresaId, productoId, almacenId, ubicacionId, lote, ct).ConfigureAwait(false);
        if (e is null)
        {
            e = Existencia.Nueva(empresaId, productoId, almacenId, ubicacionId, lote);
            _existencias.Agregar(e);
        }

        return e;
    }

    /// <summary>
    /// Entrada de mercancía, con uno o varios lotes. Un artículo que va por lote no entra sin él, y la caducidad que no se
    /// indica sale de su vida útil (véase <see cref="EntradasStock"/>).
    /// </summary>
    public async Task<Resultado<ExistenciaDto>> EntradaAsync(Guid empresaId, MovimientoComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        IReadOnlyList<LoteEntrada>? lotes = c.Lotes is { Count: > 0 } ? c.Lotes
            : Limpio(c.Lote) is { } unico ? [new LoteEntrada(unico, null, c.Caducidad, c.FechaFabricacion, c.LoteProveedor)] : null;
        var entrada = await _entradas.EntrarAsync(empresaId, new OrdenEntrada(c.ProductoId, c.AlmacenId, c.Cantidad, TipoMovimientoInventario.Entrada, c.Fecha ?? Hoy(),
            c.Motivo, c.Referencia, c.UbicacionId, lotes, c.CosteUnitario, c.Origen, c.PartidaId, c.ProveedorId, Documento: c.Documento), ct).ConfigureAwait(false);
        if (entrada.EsFallo)
        {
            return Resultado.Fallo<ExistenciaDto>(entrada.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        var tocadas = entrada.Valor;
        return Resultado.Ok(new ExistenciaDto(c.ProductoId, c.AlmacenId, string.Empty, tocadas[0].UbicacionId, null, tocadas.Sum(e => e.Cantidad),
            tocadas is [var sola] ? sola.Lote : null));
    }

    public async Task<Resultado<ExistenciaDto>> SalidaAsync(Guid empresaId, MovimientoComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.Cantidad <= 0m)
        {
            return Resultado.Fallo<ExistenciaDto>(Error.Validacion("inventario.cantidad_invalida", "La cantidad debe ser mayor que cero."));
        }

        c = c with { Lote = Limpio(c.Lote) };
        if (c.Repartir)
        {
            return await SalidaRepartidaAsync(empresaId, c, ct).ConfigureAwait(false);
        }

        var e = await _existencias.ObtenerAsync(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId, c.Lote, ct).ConfigureAwait(false);
        if (e is null || e.Disminuir(c.Cantidad).EsFallo)
        {
            return Resultado.Fallo<ExistenciaDto>(await _stock.FaltaAsync(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId, c.Lote, e, ct).ConfigureAwait(false));
        }

        _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId,
            TipoMovimientoInventario.Salida, -c.Cantidad, c.Fecha ?? Hoy(), c.Motivo, c.Referencia, _reloj, c.Lote));
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new ExistenciaDto(e.ProductoId, e.AlmacenId, string.Empty, e.UbicacionId, null, e.Cantidad, e.Lote));
    }

    /// <returns>Lo que queda del artículo en el almacén.</returns>
    private async Task<Resultado<ExistenciaDto>> SalidaRepartidaAsync(Guid empresaId, MovimientoComando c, CancellationToken ct)
    {
        var salida = await _salidas.SacarAsync(empresaId, new OrdenSalida(c.ProductoId, c.Cantidad, TipoMovimientoInventario.Salida,
            string.IsNullOrWhiteSpace(c.Motivo) ? "Salida" : c.Motivo.Trim(), c.Referencia, c.AlmacenId, c.UbicacionId, c.Lote, Fecha: c.Fecha, Lotes: QueLotes.SinCaducar), ct).ConfigureAwait(false);
        if (salida.EsFallo)
        {
            return Resultado.Fallo<ExistenciaDto>(salida.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        var queda = (await _existencias.ListarPorProductoAsync(empresaId, c.ProductoId, ct).ConfigureAwait(false)).Where(e => e.AlmacenId == c.AlmacenId).Sum(e => e.Cantidad);
        return Resultado.Ok(new ExistenciaDto(c.ProductoId, c.AlmacenId, string.Empty, c.UbicacionId, null, queda, c.Lote));
    }

    /// <summary>Ajuste por recuento: fija la cantidad contada y registra el movimiento por la diferencia.</summary>
    public async Task<Resultado<ExistenciaDto>> AjustarAsync(Guid empresaId, MovimientoComando c, CancellationToken ct = default)
    {
        var fijada = await FijarAsync(empresaId, c, ct).ConfigureAwait(false);
        if (fijada.EsFallo)
        {
            return Resultado.Fallo<ExistenciaDto>(fijada.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        var e = fijada.Valor.Existencia;
        return Resultado.Ok(new ExistenciaDto(e.ProductoId, e.AlmacenId, string.Empty, e.UbicacionId, null, e.Cantidad, e.Lote));
    }

    /// <summary>Lo mismo que <see cref="AjustarAsync"/>, sin guardar. Si ya había eso, no hay movimiento.</summary>
    internal async Task<Resultado<AjusteHecho>> FijarAsync(Guid empresaId, MovimientoComando c, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.Cantidad < 0m)
        {
            return Resultado.Fallo<AjusteHecho>(Error.Validacion("inventario.cantidad_invalida", "La cantidad contada no puede ser negativa."));
        }

        c = c with { Lote = Limpio(c.Lote) };
        if (await _lugares.ExisteAsync(c.AlmacenId, c.UbicacionId, ct).ConfigureAwait(false) is { } sinSitio)
        {
            return Resultado.Fallo<AjusteHecho>(sinSitio);
        }

        var fecha = c.Fecha ?? Hoy();
        var habia = await _existencias.ObtenerAsync(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId, c.Lote, ct).ConfigureAwait(false);
        if (await _entradas.AdmitirRecuentoAsync(empresaId, c.ProductoId, c.Lote, c.Cantidad, habia?.Cantidad ?? 0m, fecha, ct).ConfigureAwait(false) is { } noAdmitido)
        {
            return Resultado.Fallo<AjusteHecho>(noAdmitido);
        }

        var e = habia ?? await ObtenerOCrearAsync(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId, c.Lote, ct).ConfigureAwait(false);
        var antes = e.Cantidad;
        var diferencia = ReglaReparto.Redondear(c.Cantidad - antes);
        e.Fijar(c.Cantidad);
        MovimientoInventario? movimiento = null;
        if (diferencia != 0m)
        {
            movimiento = MovimientoInventario.Registrar(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId,
                TipoMovimientoInventario.Ajuste, diferencia, fecha, c.Motivo ?? "Recuento", c.Referencia, _reloj, c.Lote, origen: c.Documento);
            _movimientos.Agregar(movimiento);
        }

        return Resultado.Ok(new AjusteHecho(e, antes, movimiento));
    }

    public async Task<Resultado> TraspasarAsync(Guid empresaId, TraspasoComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.Cantidad <= 0m)
        {
            return Resultado.Fallo(Error.Validacion("inventario.cantidad_invalida", "La cantidad debe ser mayor que cero."));
        }

        c = c with { Lote = Limpio(c.Lote) };
        var fecha = c.Fecha ?? Hoy();
        var motivo = string.IsNullOrWhiteSpace(c.Motivo) ? "Traspaso" : c.Motivo.Trim();
        var destinoId = c.UbicacionDestinoId;
        if (destinoId is null && c.AlmacenDestinoId != c.AlmacenOrigenId)
        {
            destinoId = await _ubicaciones.ResolverAsync(empresaId, c.ProductoId, c.AlmacenDestinoId, ct: ct).ConfigureAwait(false);
        }

        if (await _lugares.AdmiteEntradaAsync(c.AlmacenDestinoId, destinoId, deFuera: false, ct: ct).ConfigureAwait(false) is { } noEntra)
        {
            return Resultado.Fallo(noEntra);
        }

        List<(Guid? UbicacionId, string? Lote, decimal Cantidad)> tramos;
        if (c.Repartir)
        {
            var salida = await _salidas.SacarTramosAsync(empresaId, new OrdenSalida(c.ProductoId, c.Cantidad, TipoMovimientoInventario.TraspasoSalida, motivo, c.Referencia,
                c.AlmacenOrigenId, c.UbicacionOrigenId, c.Lote, Fecha: fecha, Lotes: QueLotes.SinCaducar), ct).ConfigureAwait(false);
            if (salida.EsFallo)
            {
                return Resultado.Fallo(salida.Error);
            }

            tramos = salida.Valor.Tramos.Select(t => (t.Hueco.UbicacionId, t.Hueco.Lote, t.Cantidad)).ToList();
        }
        else
        {
            var origen = await _existencias.ObtenerAsync(empresaId, c.ProductoId, c.AlmacenOrigenId, c.UbicacionOrigenId, c.Lote, ct).ConfigureAwait(false);
            if (origen is null || origen.Disminuir(c.Cantidad).EsFallo)
            {
                return Resultado.Fallo(await _stock.FaltaAsync(empresaId, c.ProductoId, c.AlmacenOrigenId, c.UbicacionOrigenId, c.Lote, origen, ct).ConfigureAwait(false));
            }

            _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, c.ProductoId, c.AlmacenOrigenId, c.UbicacionOrigenId, TipoMovimientoInventario.TraspasoSalida, -c.Cantidad, fecha, motivo, c.Referencia, _reloj, c.Lote));
            tramos = [(c.UbicacionOrigenId, c.Lote, c.Cantidad)];
        }

        if (c.AlmacenOrigenId == c.AlmacenDestinoId && tramos.Exists(t => t.UbicacionId == destinoId))
        {
            return Resultado.Fallo(Error.Validacion("inventario.mismo_sitio", "La mercancía ya está en ese sitio: elige otro almacén u otra ubicación de destino."));
        }

        foreach (var lote in tramos.GroupBy(t => t.Lote, StringComparer.Ordinal))
        {
            var cantidad = ReglaReparto.Redondear(lote.Sum(t => t.Cantidad));
            var destino = await ObtenerOCrearAsync(empresaId, c.ProductoId, c.AlmacenDestinoId, destinoId, lote.Key, ct).ConfigureAwait(false);
            destino.Aumentar(cantidad);
            _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, c.ProductoId, c.AlmacenDestinoId, destinoId, TipoMovimientoInventario.TraspasoEntrada, cantidad, fecha, motivo, c.Referencia, _reloj, lote.Key));
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    private static string? Limpio(string? lote) => string.IsNullOrWhiteSpace(lote) ? null : lote.Trim();

    private DateOnly Hoy() => _reloj.Hoy;
}

/// <summary>Una existencia puesta en lo que hay de verdad: lo que decía antes y el movimiento por la diferencia, si la había.</summary>
internal sealed record AjusteHecho(Existencia Existencia, decimal Habia, MovimientoInventario? Movimiento);

/// <summary>Una fila del kardex (cardex): un movimiento con el saldo acumulado tras aplicarlo.</summary>
public sealed record KardexLineaDto(DateOnly Fecha, string Tipo, decimal Cantidad, decimal Saldo, Guid AlmacenId, string? Lote, string? Motivo, string? Referencia);

/// <summary>Kardex de un artículo: saldo inicial, movimientos con saldo acumulado y saldo final.</summary>
public sealed record KardexDto(Guid ProductoId, Guid? AlmacenId, string? Lote, DateOnly? Desde, DateOnly? Hasta,
    decimal SaldoInicial, decimal SaldoFinal, IReadOnlyList<KardexLineaDto> Lineas);

public sealed class ConsultasInventario
{
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMovimientos _movimientos;

    public ConsultasInventario(IRepositorioExistencias existencias, IRepositorioMovimientos movimientos)
    {
        _existencias = existencias; _movimientos = movimientos;
    }

    public Task<IReadOnlyList<ExistenciaDto>> StockDeProductoAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) => _existencias.ListarPorProductoAsync(empresaId, productoId, ct);
    public Task<IReadOnlyList<ExistenciaDto>> StockDeAlmacenAsync(Guid empresaId, Guid almacenId, CancellationToken ct = default) => _existencias.ListarPorAlmacenAsync(empresaId, almacenId, ct);
    public Task<IReadOnlyList<MovimientoDto>> MovimientosDeProductoAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) => _movimientos.ListarPorProductoAsync(empresaId, productoId, ct);

    /// <summary>
    /// Kardex (cardex) de un artículo: los movimientos en orden cronológico con el saldo que va dejando
    /// cada uno. El saldo inicial es el acumulado de todo lo anterior a <paramref name="desde"/> (para
    /// que el periodo mostrado cuadre con el stock real), y se puede acotar por almacén y lote.
    /// </summary>
    public async Task<KardexDto> KardexAsync(Guid empresaId, Guid productoId, Guid? almacenId, string? lote, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default)
    {
        var movs = await _movimientos.ListarParaKardexAsync(empresaId, productoId, almacenId, string.IsNullOrWhiteSpace(lote) ? null : lote, ct).ConfigureAwait(false);
        decimal saldo = 0m, inicial = 0m;
        var lineas = new List<KardexLineaDto>();
        foreach (var m in movs)
        {
            if (desde is { } d && m.Fecha < d)
            {
                saldo = Math.Round(saldo + m.Cantidad, 3, MidpointRounding.AwayFromZero);
                inicial = saldo;
                continue;
            }

            if (hasta is { } h && m.Fecha > h)
            {
                continue;
            }

            saldo = Math.Round(saldo + m.Cantidad, 3, MidpointRounding.AwayFromZero);
            lineas.Add(new KardexLineaDto(m.Fecha, m.Tipo, m.Cantidad, saldo, m.AlmacenId, m.Lote, m.Motivo, m.Referencia));
        }

        var final = lineas.Count > 0 ? lineas[^1].Saldo : inicial;
        return new KardexDto(productoId, almacenId, lote, desde, hasta, inicial, final, lineas);
    }
}

/// <summary>Línea del informe de valoración de existencias.</summary>
public sealed record ValoracionLineaDto(Guid ProductoId, string Nombre, decimal Cantidad, decimal CosteUnitario, decimal Valor, string? Referencia = null);

/// <summary>Informe de valoración de existencias según el método de la empresa.</summary>
public sealed record ValoracionInventarioDto(string Metodo, decimal ValorTotal, IReadOnlyList<ValoracionLineaDto> Lineas, DateOnly Fecha);

/// <summary>Calcula la valoración del inventario con el método de la empresa (lo implementa la infraestructura).</summary>
public interface IInformeValoracion
{
    /// <summary>La valoración a esa fecha; sin fecha, la de las existencias de ahora.</summary>
    Task<ValoracionInventarioDto> EjecutarAsync(Guid empresaId, DateOnly? fecha = null, CancellationToken ct = default);
}

/// <summary>
/// Puerto para conocer la lista de materiales de un artículo compuesto (la implementa la
/// infraestructura sobre el módulo Catálogo). Devuelve null si el artículo no es compuesto.
/// </summary>
public interface IConsultaComposicion
{
    Task<IReadOnlyList<(Guid ComponenteId, decimal Cantidad)>?> ObtenerComponentesAsync(Guid productoId, CancellationToken ct = default);
}

/// <param name="Lote">Lote en que entra lo fabricado. Obligatorio si el artículo va por lote.</param>
/// <param name="Lotes">Varios lotes en vez de uno, o los números de serie de las unidades.</param>
/// <param name="Referencia">Número de la orden de fabricación, si la hay: va en los movimientos.</param>
public sealed record MontajeComando(Guid ProductoId, decimal Cantidad, Guid AlmacenId, Guid? UbicacionId = null, string? Lote = null, DateOnly? Fecha = null,
    DateOnly? Caducidad = null, IReadOnlyList<LoteEntrada>? Lotes = null, string? Referencia = null)
{
    /// <summary>La orden de fabricación, si la hay. Nunca llega de fuera.</summary>
    [JsonIgnore]
    public DocumentoOrigen? Documento { get; init; }
}

/// <summary>
/// Monta (fabrica) unidades de un artículo compuesto: consume del almacén los componentes de su lista
/// de materiales y da entrada del artículo compuesto. Operación atómica (una sola unidad de trabajo).
/// Los componentes salen de donde estén (ubicación y lote) según las reglas de cada uno, sin gastar lo caducado.
/// </summary>
public sealed class MontajeArticulo
{
    private readonly SalidasStock _salidas;
    private readonly EntradasStock _entradas;
    private readonly IConsultaComposicion _composicion;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public MontajeArticulo(SalidasStock salidas, EntradasStock entradas, IConsultaComposicion composicion, IConsultaArticulosInventario articulos,
        IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _salidas = salidas; _entradas = entradas; _composicion = composicion; _articulos = articulos; _unidad = unidad; _reloj = reloj;
    }

    public async Task<Resultado<ExistenciaDto>> EjecutarAsync(Guid empresaId, MontajeComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.Cantidad <= 0m)
        {
            return Resultado.Fallo<ExistenciaDto>(Error.Validacion("montaje.cantidad", "La cantidad a montar debe ser mayor que cero."));
        }

        var componentes = await _composicion.ObtenerComponentesAsync(c.ProductoId, ct).ConfigureAwait(false);
        if (componentes is null || componentes.Count == 0)
        {
            return Resultado.Fallo<ExistenciaDto>(Error.Validacion("montaje.no_compuesto", "El artículo no se fabrica: no tiene lista de materiales o es un kit, que se vende por sus componentes."));
        }

        // 1) Consumir los componentes del almacén (sin guardar hasta validarlos todos).
        var fecha = c.Fecha ?? _reloj.Hoy;
        var operacion = Guid.NewGuid();
        foreach (var (componenteId, cantidadPorUnidad) in componentes)
        {
            var consumo = await _salidas.SacarAsync(empresaId, new OrdenSalida(componenteId, cantidadPorUnidad * c.Cantidad, TipoMovimientoInventario.Salida,
                "Montaje", c.Referencia, c.AlmacenId, Fecha: fecha, Lotes: QueLotes.SinCaducar, OperacionId: operacion, Documento: c.Documento), ct).ConfigureAwait(false);
            if (consumo.EsFallo)
            {
                var componente = await _articulos.ObtenerAsync(componenteId, ct).ConfigureAwait(false);
                return Resultado.Fallo<ExistenciaDto>(Error.Validacion("montaje.sin_componente", $"Falta «{componente.Nombre}» en el almacén. {consumo.Error.Mensaje}"));
            }
        }

        // 2) Producir el artículo compuesto, fabricado ese día.
        IReadOnlyList<LoteEntrada>? lotes = c.Lotes is { Count: > 0 } ? c.Lotes
            : string.IsNullOrWhiteSpace(c.Lote) ? null : [new LoteEntrada(c.Lote, null, c.Caducidad)];
        lotes = lotes?.Select(l => l.FechaFabricacion is null ? l with { FechaFabricacion = fecha } : l).ToList();
        var entrada = await _entradas.EntrarAsync(empresaId, new OrdenEntrada(c.ProductoId, c.AlmacenId, c.Cantidad, TipoMovimientoInventario.Entrada, fecha,
            "Montaje", c.Referencia, c.UbicacionId, lotes, Origen: c.Referencia is null ? "Fabricación propia" : $"Fabricación {c.Referencia}", OperacionId: operacion, Documento: c.Documento), ct).ConfigureAwait(false);
        if (entrada.EsFallo)
        {
            return Resultado.Fallo<ExistenciaDto>(entrada.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        var tocadas = entrada.Valor;
        return Resultado.Ok(new ExistenciaDto(c.ProductoId, c.AlmacenId, string.Empty, tocadas[0].UbicacionId, null, tocadas.Sum(e => e.Cantidad),
            tocadas is [var sola] ? sola.Lote : null));
    }
}

// ============================================================================ Agro: fincas y partidas de campo
public sealed record FincaDto(Guid Id, string Codigo, string Nombre, string? Provincia, string? ReferenciaSigpac, decimal? SuperficieHa, bool Activa)
{
    public static FincaDto Desde(Finca f) => new(f.Id, f.Codigo, f.Nombre, f.Provincia, f.ReferenciaSigpac, f.SuperficieHa, f.Activa);
}

public sealed record PartidaDto(Guid Id, string Codigo, Guid? ProductoId, Guid? FincaId, string? FincaNombre, string? Cultivo, DateOnly? FechaRecoleccion, int? Campania, string? Observaciones)
{
    public static PartidaDto Desde(Partida p, string? fincaNombre = null) =>
        new(p.Id, p.Codigo, p.ProductoId, p.FincaId, fincaNombre, p.Cultivo, p.FechaRecoleccion, p.Campania, p.Observaciones);
}

public sealed record CrearFincaComando(string Codigo, string Nombre, string? Provincia = null, string? ReferenciaSigpac = null, decimal? SuperficieHa = null);
public sealed record CrearPartidaComando(string Codigo, Guid? ProductoId = null, Guid? FincaId = null, string? Cultivo = null, DateOnly? FechaRecoleccion = null, int? Campania = null, string? Observaciones = null);

public interface IRepositorioFincas
{
    void Agregar(Finca finca);
    Task<Finca?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);
    Task<bool> ExisteCodigoAsync(Guid empresaId, string codigo, CancellationToken ct = default);
    Task<IReadOnlyList<FincaDto>> ListarAsync(Guid empresaId, CancellationToken ct = default);
}

public interface IRepositorioPartidas
{
    void Agregar(Partida partida);
    Task<bool> ExisteCodigoAsync(Guid empresaId, string codigo, CancellationToken ct = default);
    Task<PartidaDto?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<PartidaDto>> ListarAsync(Guid empresaId, Guid? fincaId, CancellationToken ct = default);
}

/// <summary>Gestión de fincas (parcelas de cultivo), origen físico de la mercancía agrícola.</summary>
public sealed class GestionFincas
{
    private readonly IRepositorioFincas _repo;
    private readonly IUnidadDeTrabajoInventario _unidad;

    public GestionFincas(IRepositorioFincas repo, IUnidadDeTrabajoInventario unidad)
    {
        _repo = repo; _unidad = unidad;
    }

    public async Task<Resultado<FincaDto>> CrearAsync(Guid empresaId, CrearFincaComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (await _repo.ExisteCodigoAsync(empresaId, (c.Codigo ?? string.Empty).Trim(), ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<FincaDto>(Error.Validacion("finca.codigo_duplicado", $"Ya existe una finca con el código «{c.Codigo}»."));
        }

        var finca = Finca.Crear(empresaId, c.Codigo, c.Nombre, c.Provincia, c.ReferenciaSigpac, c.SuperficieHa);
        if (finca.EsFallo)
        {
            return Resultado.Fallo<FincaDto>(finca.Error);
        }

        _repo.Agregar(finca.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(FincaDto.Desde(finca.Valor));
    }

    public Task<IReadOnlyList<FincaDto>> ListarAsync(Guid empresaId, CancellationToken ct = default) => _repo.ListarAsync(empresaId, ct);
}

/// <summary>Gestión de partidas de campo: una recolección de un artículo en una finca.</summary>
public sealed class GestionPartidas
{
    private readonly IRepositorioPartidas _repo;
    private readonly IRepositorioFincas _fincas;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public GestionPartidas(IRepositorioPartidas repo, IRepositorioFincas fincas, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _repo = repo; _fincas = fincas; _unidad = unidad; _reloj = reloj;
    }

    public async Task<Resultado<PartidaDto>> CrearAsync(Guid empresaId, CrearPartidaComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (await _repo.ExisteCodigoAsync(empresaId, (c.Codigo ?? string.Empty).Trim(), ct).ConfigureAwait(false))
        {
            return Resultado.Fallo<PartidaDto>(Error.Validacion("partida.codigo_duplicado", $"Ya existe una partida con el código «{c.Codigo}»."));
        }

        if (c.FincaId is { } fid && await _fincas.ObtenerAsync(empresaId, fid, ct).ConfigureAwait(false) is null)
        {
            return Resultado.Fallo<PartidaDto>(Error.NoEncontrado("finca.no_encontrada", "La finca indicada no existe."));
        }

        var partida = Partida.Crear(empresaId, c.Codigo, c.ProductoId, c.FincaId, c.Cultivo, c.FechaRecoleccion, c.Campania, c.Observaciones, _reloj);
        if (partida.EsFallo)
        {
            return Resultado.Fallo<PartidaDto>(partida.Error);
        }

        _repo.Agregar(partida.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(PartidaDto.Desde(partida.Valor));
    }

    public Task<IReadOnlyList<PartidaDto>> ListarAsync(Guid empresaId, Guid? fincaId, CancellationToken ct = default) => _repo.ListarAsync(empresaId, fincaId, ct);
    public Task<PartidaDto?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) => _repo.ObtenerAsync(empresaId, id, ct);
}

// ============================================================================ Agro: clasificación / calibrado
public sealed record LineaClasificacionDto(Guid ProductoDestinoId, string? Categoria, decimal Cantidad, string? LoteDestino);
public sealed record ClasificacionDto(Guid Id, Guid PartidaId, Guid ProductoOrigenId, Guid AlmacenId, decimal CantidadOrigen, decimal Merma, DateOnly Fecha, IReadOnlyList<LineaClasificacionDto> Lineas)
{
    public static ClasificacionDto Desde(Clasificacion c) => new(
        c.Id, c.PartidaId, c.ProductoOrigenId, c.AlmacenId, c.CantidadOrigen, c.Merma, c.Fecha,
        c.Lineas.Select(l => new LineaClasificacionDto(l.ProductoDestinoId, l.Categoria, l.Cantidad, l.LoteDestino)).ToList());
}

public sealed record ClasificarComando(Guid PartidaId, Guid ProductoOrigenId, Guid AlmacenId, decimal CantidadOrigen, IReadOnlyList<SalidaClasificacion> Salidas, string? LoteOrigen = null, DateOnly? Fecha = null);

public interface IRepositorioClasificaciones
{
    void Agregar(Clasificacion clasificacion);
    Task<IReadOnlyList<ClasificacionDto>> ListarPorPartidaAsync(Guid empresaId, Guid partidaId, CancellationToken ct = default);
}

/// <summary>
/// Clasifica (calibra) una partida de campo: consume la materia bruta y da de alta las categorías
/// comerciales, conservando la trazabilidad (cada salida hereda la partida de origen). La diferencia
/// que no sale a ninguna categoría es la merma (destrío).
/// </summary>
public sealed class ClasificarPartida
{
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly EntradasStock _entradas;
    private readonly IRepositorioPartidas _partidas;
    private readonly IRepositorioClasificaciones _clasificaciones;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public ClasificarPartida(IRepositorioExistencias existencias, IRepositorioMovimientos movimientos, EntradasStock entradas,
        IRepositorioPartidas partidas, IRepositorioClasificaciones clasificaciones, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _existencias = existencias; _movimientos = movimientos; _entradas = entradas;
        _partidas = partidas; _clasificaciones = clasificaciones; _unidad = unidad; _reloj = reloj;
    }

    public async Task<Resultado<ClasificacionDto>> EjecutarAsync(Guid empresaId, ClasificarComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);

        var partida = await _partidas.ObtenerAsync(empresaId, c.PartidaId, ct).ConfigureAwait(false);
        if (partida is null)
        {
            return Resultado.Fallo<ClasificacionDto>(Error.NoEncontrado("partida.no_encontrada", "La partida a clasificar no existe."));
        }

        var fecha = c.Fecha ?? _reloj.Hoy;
        var clasificacion = Clasificacion.Crear(empresaId, c.PartidaId, c.ProductoOrigenId, c.AlmacenId, c.CantidadOrigen, fecha, c.Salidas, _reloj);
        if (clasificacion.EsFallo)
        {
            return Resultado.Fallo<ClasificacionDto>(clasificacion.Error);
        }

        // 1) Consumir la materia bruta del origen.
        var operacion = clasificacion.Valor.Id;
        var documento = new DocumentoOrigen(OrigenesMovimiento.Clasificacion, operacion);
        var origen = await _existencias.ObtenerAsync(empresaId, c.ProductoOrigenId, c.AlmacenId, null, c.LoteOrigen, ct).ConfigureAwait(false);
        if (origen is null)
        {
            return Resultado.Fallo<ClasificacionDto>(Error.Validacion("existencia.insuficiente", "No hay materia bruta de ese artículo en el almacén."));
        }

        var dis = origen.Disminuir(c.CantidadOrigen);
        if (dis.EsFallo)
        {
            return Resultado.Fallo<ClasificacionDto>(dis.Error);
        }

        _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, c.ProductoOrigenId, c.AlmacenId, null,
            TipoMovimientoInventario.Salida, -c.CantidadOrigen, fecha, "Clasificación", partida.Codigo, _reloj, c.LoteOrigen, operacionId: operacion, origen: documento));

        // 2) Dar de alta cada categoría comercial, enlazada a la partida (trazabilidad).
        foreach (var s in c.Salidas)
        {
            var almacenDestino = s.AlmacenDestinoId ?? c.AlmacenId;
            var lote = string.IsNullOrWhiteSpace(s.LoteDestino) ? partida.Codigo : s.LoteDestino.Trim();

            var entrada = await _entradas.EntrarAsync(empresaId, new OrdenEntrada(s.ProductoDestinoId, almacenDestino, s.Cantidad, TipoMovimientoInventario.Entrada, fecha,
                "Clasificación" + (s.Categoria is null ? null : " · " + s.Categoria), partida.Codigo, Lotes: [new LoteEntrada(lote)],
                Origen: $"Clasificación partida {partida.Codigo}", PartidaId: c.PartidaId, OperacionId: operacion, Documento: documento), ct).ConfigureAwait(false);
            if (entrada.EsFallo)
            {
                return Resultado.Fallo<ClasificacionDto>(entrada.Error);
            }
        }

        _clasificaciones.Agregar(clasificacion.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(ClasificacionDto.Desde(clasificacion.Valor));
    }

    public Task<IReadOnlyList<ClasificacionDto>> ListarPorPartidaAsync(Guid empresaId, Guid partidaId, CancellationToken ct = default) =>
        _clasificaciones.ListarPorPartidaAsync(empresaId, partidaId, ct);
}

// ============================================================================ Recuento de inventario
/// <param name="StockTeorico">Stock del hueco en la foto, al abrir el recuento.</param>
/// <param name="Diferencia">Contado − foto: es el ajuste que se aplicará.</param>
/// <param name="StockActual">Stock del hueco ahora (solo con el recuento abierto). Si difiere de la foto, hubo
/// movimientos después de abrirlo y el ajuste se suma a lo que haya al aplicar, sin pisarlos.</param>
public sealed record LineaRecuentoDto(Guid Id, Guid ProductoId, Guid? UbicacionId, string? UbicacionCodigo, string? Lote,
    decimal StockTeorico, decimal? CantidadContada, bool Contada, decimal Diferencia, decimal? StockActual = null)
{
    public static LineaRecuentoDto Desde(LineaRecuento l, string? ubicacionCodigo, decimal? stockActual = null) =>
        new(l.Id, l.ProductoId, l.UbicacionId, ubicacionCodigo, l.Lote, l.StockTeorico, l.CantidadContada, l.Contada, l.Diferencia, stockActual);
}

public sealed record RecuentoDto(Guid Id, Guid AlmacenId, string AlmacenNombre, string? Descripcion, DateOnly Fecha,
    string Estado, DateTimeOffset CreadoEn, DateTimeOffset? AplicadoEn, int Lineas, int Contadas, decimal DiferenciaNeta,
    IReadOnlyList<LineaRecuentoDto>? Detalle = null);

public sealed record AbrirRecuentoComando(Guid AlmacenId, string? Descripcion = null, bool IncluirSinStock = false);
public sealed record ConteoLineaComando(Guid LineaId, decimal Cantidad);
public sealed record RegistrarConteoComando(IReadOnlyList<ConteoLineaComando> Lineas);

public interface IRepositorioRecuentos
{
    void Agregar(Recuento recuento);
    Task<Recuento?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);
    Task<IReadOnlyList<Recuento>> ListarAsync(Guid empresaId, Guid? almacenId, CancellationToken ct = default);
}

/// <summary>Casos de uso del recuento de inventario (inventario físico / recuento cíclico).</summary>
public sealed class GestionRecuentos
{
    private readonly IRepositorioRecuentos _recuentos;
    private readonly IRepositorioAlmacenes _almacenes;
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public GestionRecuentos(IRepositorioRecuentos recuentos, IRepositorioAlmacenes almacenes, IRepositorioExistencias existencias,
        IRepositorioMovimientos movimientos, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _recuentos = recuentos; _almacenes = almacenes; _existencias = existencias; _movimientos = movimientos; _unidad = unidad; _reloj = reloj;
    }

    private DateOnly Hoy() => _reloj.Hoy;

    public async Task<Resultado<RecuentoDto>> AbrirAsync(Guid empresaId, AbrirRecuentoComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        var almacen = await _almacenes.ObtenerAsync(c.AlmacenId, ct).ConfigureAwait(false);
        if (almacen is null)
        {
            return Resultado.Fallo<RecuentoDto>(Error.NoEncontrado("almacen.no_encontrado", "El almacén no existe."));
        }

        // La hoja va por ubicación (sin ubicar, al final) para contar recorriendo el almacén, con los lotes de un artículo seguidos.
        var codigos = (await _almacenes.ListarUbicacionesAsync(c.AlmacenId, ct).ConfigureAwait(false)).ToDictionary(u => u.Id, u => u.Codigo);
        var existencias = await _existencias.ListarPorAlmacenAsync(empresaId, c.AlmacenId, ct).ConfigureAwait(false);
        var fotos = existencias
            .Where(e => c.IncluirSinStock || e.Cantidad != 0m)
            .Select(e => (Existencia: e, Ubicacion: e.UbicacionId is { } u ? codigos.GetValueOrDefault(u) : null))
            .OrderBy(x => x.Ubicacion is null).ThenBy(x => x.Ubicacion, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Existencia.ProductoId).ThenBy(x => x.Existencia.Lote, StringComparer.OrdinalIgnoreCase)
            .Select(x => x.Existencia)
            .Select(e => new Recuento.ExistenciaTeorica(e.ProductoId, e.UbicacionId, e.Lote, e.Cantidad))
            .ToList();

        var recuento = Recuento.Abrir(empresaId, c.AlmacenId, c.Descripcion, Hoy(), fotos, _reloj);
        if (recuento.EsFallo)
        {
            return Resultado.Fallo<RecuentoDto>(recuento.Error);
        }

        _recuentos.Agregar(recuento.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await ComponerAsync(empresaId, recuento.Valor, almacen.Nombre, detalle: true, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<RecuentoDto>> RegistrarConteoAsync(Guid empresaId, Guid id, RegistrarConteoComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        var recuento = await _recuentos.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (recuento is null)
        {
            return Resultado.Fallo<RecuentoDto>(Error.NoEncontrado("recuento.no_encontrado", "El recuento no existe."));
        }

        foreach (var l in c.Lineas ?? [])
        {
            var r = recuento.Contar(l.LineaId, l.Cantidad);
            if (r.EsFallo)
            {
                return Resultado.Fallo<RecuentoDto>(r.Error);
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await ComponerAsync(empresaId, recuento, null, detalle: true, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<RecuentoDto>> AplicarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var recuento = await _recuentos.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (recuento is null)
        {
            return Resultado.Fallo<RecuentoDto>(Error.NoEncontrado("recuento.no_encontrado", "El recuento no existe."));
        }

        var ajustes = recuento.Aplicar(_reloj);
        if (ajustes.EsFallo)
        {
            return Resultado.Fallo<RecuentoDto>(ajustes.Error);
        }

        // El ajuste es lo contado menos la foto (lo que faltaba o sobraba al contar) y se suma al stock de
        // ahora: las entradas y salidas registradas después de abrir el recuento se respetan, no se pisan.
        var referencia = $"Recuento {recuento.Fecha:yyyy-MM-dd}";
        foreach (var linea in ajustes.Valor)
        {
            var e = await _existencias.ObtenerAsync(empresaId, linea.ProductoId, recuento.AlmacenId, linea.UbicacionId, linea.Lote, ct).ConfigureAwait(false);
            if (e is null)
            {
                e = Existencia.Nueva(empresaId, linea.ProductoId, recuento.AlmacenId, linea.UbicacionId, linea.Lote);
                _existencias.Agregar(e);
            }

            var diferencia = linea.Diferencia;
            e.Fijar(e.Cantidad + diferencia);
            _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, linea.ProductoId, recuento.AlmacenId, linea.UbicacionId,
                TipoMovimientoInventario.Ajuste, diferencia, Hoy(), "Recuento", referencia, _reloj, linea.Lote, origen: new DocumentoOrigen(OrigenesMovimiento.Recuento, recuento.Id)));
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await ComponerAsync(empresaId, recuento, null, detalle: true, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<RecuentoDto>> AnularAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var recuento = await _recuentos.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (recuento is null)
        {
            return Resultado.Fallo<RecuentoDto>(Error.NoEncontrado("recuento.no_encontrado", "El recuento no existe."));
        }

        var r = recuento.Anular();
        if (r.EsFallo)
        {
            return Resultado.Fallo<RecuentoDto>(r.Error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await ComponerAsync(empresaId, recuento, null, detalle: false, ct).ConfigureAwait(false));
    }

    public async Task<Resultado<RecuentoDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var recuento = await _recuentos.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (recuento is null)
        {
            return Resultado.Fallo<RecuentoDto>(Error.NoEncontrado("recuento.no_encontrado", "El recuento no existe."));
        }

        return Resultado.Ok(await ComponerAsync(empresaId, recuento, null, detalle: true, ct).ConfigureAwait(false));
    }

    public async Task<IReadOnlyList<RecuentoDto>> ListarAsync(Guid empresaId, Guid? almacenId, CancellationToken ct = default)
    {
        var recuentos = await _recuentos.ListarAsync(empresaId, almacenId, ct).ConfigureAwait(false);
        var nombres = (await _almacenes.ListarAsync(ct).ConfigureAwait(false)).ToDictionary(a => a.Id, a => a.Nombre);
        return recuentos.Select(r => Componer(r, nombres.GetValueOrDefault(r.AlmacenId, ""), null)).ToList();
    }

    private async Task<RecuentoDto> ComponerAsync(Guid empresaId, Recuento r, string? almacenNombre, bool detalle, CancellationToken ct)
    {
        if (almacenNombre is null)
        {
            var almacen = await _almacenes.ObtenerAsync(r.AlmacenId, ct).ConfigureAwait(false);
            almacenNombre = almacen?.Nombre ?? "";
        }

        IReadOnlyList<LineaRecuentoDto>? lineas = null;
        if (detalle)
        {
            var ubicaciones = (await _almacenes.ListarUbicacionesAsync(r.AlmacenId, ct).ConfigureAwait(false)).ToDictionary(u => u.Id, u => u.Codigo);

            // Con el recuento abierto, el stock de ahora de cada hueco (para avisar de lo movido desde la foto).
            Dictionary<(Guid, Guid?, string?), decimal>? actual = null;
            if (r.Estado == EstadoRecuento.Abierto)
            {
                actual = (await _existencias.ListarPorAlmacenAsync(empresaId, r.AlmacenId, ct).ConfigureAwait(false))
                    .GroupBy(e => (e.ProductoId, e.UbicacionId, e.Lote))
                    .ToDictionary(g => g.Key, g => g.Sum(e => e.Cantidad));
            }

            lineas = r.Lineas.Select(l => LineaRecuentoDto.Desde(l, l.UbicacionId is { } uid ? ubicaciones.GetValueOrDefault(uid) : null,
                actual is null ? null : actual.GetValueOrDefault((l.ProductoId, l.UbicacionId, l.Lote), 0m))).ToList();
        }

        return Componer(r, almacenNombre, lineas);
    }

    private static RecuentoDto Componer(Recuento r, string almacenNombre, IReadOnlyList<LineaRecuentoDto>? detalle) =>
        new(r.Id, r.AlmacenId, almacenNombre, r.Descripcion, r.Fecha, r.Estado.ToString(), r.CreadoEn, r.AplicadoEn,
            r.Lineas.Count, r.Lineas.Count(l => l.Contada), Math.Round(r.Lineas.Sum(l => l.Diferencia), 3, MidpointRounding.AwayFromZero), detalle);
}

// ============================================================================ Picking por ubicación y lote
public sealed record LineaPickingDto(Guid? UbicacionId, string? UbicacionCodigo, string? Lote, DateOnly? Caducidad, decimal Cantidad);

/// <param name="Caducado">Stock del almacén en lotes caducados: el plan no lo usa.</param>
/// <param name="ConPocaVida">Stock en lotes a los que les quedan menos días de los que hay que servir: el plan tampoco lo usa.</param>
/// <param name="Retenido">Stock en ubicaciones bloqueadas o en cuarentena, o de un almacén bloqueado.</param>
/// <param name="FueraDeVentas">Todo el stock, si el almacén no sirve ventas.</param>
public sealed record PickingPlanDto(Guid ProductoId, Guid AlmacenId, decimal Solicitado, decimal Asignado, decimal Falta,
    bool Ejecutado, IReadOnlyList<LineaPickingDto> Lineas, decimal Caducado = 0m, decimal ConPocaVida = 0m, decimal Retenido = 0m, decimal FueraDeVentas = 0m);

public sealed record PickingComando(Guid ProductoId, Guid AlmacenId, decimal Cantidad, string? Referencia = null);

/// <summary>
/// Planifica y ejecuta el picking de un artículo en un almacén según sus reglas (sale antes lo que antes caduca o lo que
/// antes entró). Dice de qué ubicación y lote coger cada unidad, repartiendo la cantidad pedida entre las existencias que se
/// pueden servir. Evita que el operario busque a mano y que salga mercancía nueva dejando caducar la vieja.
/// </summary>
public sealed class PlanificacionPicking
{
    private readonly IRepositorioExistencias _existencias;
    private readonly StockPorLotes _stock;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public PlanificacionPicking(IRepositorioExistencias existencias, StockPorLotes stock, IRepositorioMovimientos movimientos,
        IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _existencias = existencias; _stock = stock; _movimientos = movimientos; _unidad = unidad; _reloj = reloj;
    }

    private DateOnly Hoy() => _reloj.Hoy;

    /// <summary>Calcula el plan de picking (sin tocar el stock).</summary>
    public async Task<Resultado<PickingPlanDto>> PlanificarAsync(Guid empresaId, Guid productoId, Guid almacenId, decimal cantidad, CancellationToken ct = default)
    {
        if (cantidad <= 0m)
        {
            return Resultado.Fallo<PickingPlanDto>(Error.Validacion("picking.cantidad_invalida", "La cantidad a preparar debe ser mayor que cero."));
        }

        var (lineas, fuera) = await ConstruirAsync(empresaId, productoId, almacenId, cantidad, ct).ConfigureAwait(false);
        var asignado = Math.Round(lineas.Sum(l => l.Cantidad), 3, MidpointRounding.AwayFromZero);
        var falta = Math.Round(Math.Max(0m, cantidad - asignado), 3, MidpointRounding.AwayFromZero);
        return Resultado.Ok(new PickingPlanDto(productoId, almacenId, cantidad, asignado, falta, false, lineas, fuera.Caducado, fuera.ConPocaVida, fuera.Retenido, fuera.FueraDeVentas));
    }

    /// <summary>Ejecuta el picking: genera la salida de stock de cada ubicación/lote del plan.</summary>
    public async Task<Resultado<PickingPlanDto>> EjecutarAsync(Guid empresaId, PickingComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.Cantidad <= 0m)
        {
            return Resultado.Fallo<PickingPlanDto>(Error.Validacion("picking.cantidad_invalida", "La cantidad a preparar debe ser mayor que cero."));
        }

        var (lineas, fuera) = await ConstruirAsync(empresaId, c.ProductoId, c.AlmacenId, c.Cantidad, ct).ConfigureAwait(false);
        var asignado = Math.Round(lineas.Sum(l => l.Cantidad), 3, MidpointRounding.AwayFromZero);
        if (asignado < c.Cantidad)
        {
            return Resultado.Fallo<PickingPlanDto>(Error.Validacion("picking.stock_insuficiente",
                $"No hay stock suficiente en el almacén: se piden {c.Cantidad.EnEspanol()} (disponible {asignado.EnEspanol()}{fuera.Nota})."));
        }

        foreach (var l in lineas)
        {
            var e = await _existencias.ObtenerAsync(empresaId, c.ProductoId, c.AlmacenId, l.UbicacionId, l.Lote, ct).ConfigureAwait(false);
            if (e is null || e.Disminuir(l.Cantidad).EsFallo)
            {
                return Resultado.Fallo<PickingPlanDto>(Error.Validacion("picking.stock_insuficiente", "El stock ha cambiado; vuelve a planificar el picking."));
            }

            _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, c.ProductoId, c.AlmacenId, l.UbicacionId,
                TipoMovimientoInventario.Salida, -l.Cantidad, Hoy(), "Picking", c.Referencia, _reloj, l.Lote));
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new PickingPlanDto(c.ProductoId, c.AlmacenId, c.Cantidad, asignado, 0m, true, lineas, fuera.Caducado, fuera.ConPocaVida, fuera.Retenido, fuera.FueraDeVentas));
    }

    private async Task<(IReadOnlyList<LineaPickingDto> Lineas, StockFuera Fuera)> ConstruirAsync(Guid empresaId, Guid productoId, Guid almacenId, decimal cantidad, CancellationToken ct)
    {
        // Lo que no se sirve (caducado, con poca vida, bloqueado) no se prepara: se informa aparte.
        var stock = await _stock.ObtenerAsync(empresaId, productoId, ct).ConfigureAwait(false);
        var huecos = stock.Huecos.Where(h => h.AlmacenId == almacenId).ToList();
        var lineas = ReglaReparto.Repartir(huecos, cantidad, stock.ParaServir, almacenId)
            .OrderBy(t => t.Hueco.Orden).ThenBy(t => t.Hueco.UbicacionCodigo ?? "\uffff", StringComparer.Ordinal) // en el orden en que se recorre el almacén
            .Select(t => new LineaPickingDto(t.Hueco.UbicacionId, t.Hueco.UbicacionCodigo, t.Hueco.Lote, t.Hueco.Caducidad, t.Cantidad))
            .ToList();
        return (lineas, ReglaReparto.Fuera(huecos, stock.ParaServir));
    }
}
