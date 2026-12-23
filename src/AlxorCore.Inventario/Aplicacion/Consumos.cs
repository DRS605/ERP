using System.Text.Json;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>
/// Consumo interno de material: sale del almacén y su coste va a un centro de coste y/o a un proyecto. Sin
/// <paramref name="CosteUnitario"/> se valora con el método de la empresa (PMP, FIFO, última compra o estándar). Sin
/// <paramref name="CentroCosteId"/> va al centro por defecto del artículo, salvo que se pida <paramref name="SinCentro"/>.
/// </summary>
public sealed record ConsumoComando(Guid ProductoId, Guid AlmacenId, decimal Cantidad, Guid? UbicacionId = null, string? Lote = null,
    DateOnly? Fecha = null, decimal? CosteUnitario = null, Guid? CentroCosteId = null, Guid? ProyectoId = null,
    string? Motivo = null, string? Referencia = null, bool SinCentro = false);

/// <summary>El consumo registrado: a qué coste salió, a qué centro fue y cuánto queda en ese sitio y lote (<paramref name="Cantidad"/>).</summary>
public sealed record ConsumoRegistradoDto(
    Guid MovimientoId, Guid ProductoId, Guid AlmacenId, Guid? UbicacionId, string? Lote, decimal Cantidad, decimal CosteUnitario, decimal Importe, Guid? CentroCosteId = null);

/// <summary>Qué consumos se listan. <paramref name="SinCentro"/>: solo los que no tienen centro de coste.</summary>
public sealed record FiltroConsumos(
    DateOnly? Desde = null, DateOnly? Hasta = null, Guid? CentroCosteId = null, bool SinCentro = false, Guid? ProyectoId = null, Guid? ProductoId = null, Guid? AlmacenId = null);

/// <summary>
/// Un consumo del listado. <paramref name="AnuladoEl"/> es el día en que se devolvió al almacén; null si sigue en pie. Con
/// <paramref name="DocumentoId"/>, salió con un documento de almacén y se anula desde él.
/// </summary>
public sealed record ConsumoDto(
    Guid Id, DateOnly Fecha, Guid ProductoId, string? ArticuloReferencia, string Articulo, string? Unidad, Guid AlmacenId, string Almacen, string? Lote,
    decimal Cantidad, decimal CosteUnitario, decimal Importe, Guid? CentroCosteId, string? CentroCoste, Guid? ProyectoId, string? Proyecto,
    string? Motivo, string? Referencia, DateOnly? AnuladoEl, Guid? DocumentoId = null);

/// <summary>
/// Coste de sacar una cantidad de un artículo con el método de valoración de la empresa, y el centro de coste al que iría su
/// consumo si no se indica otro.
/// </summary>
public sealed record CosteSalidaDto(Guid ProductoId, string Metodo, decimal Cantidad, decimal CosteUnitario, decimal Importe, Guid? CentroCosteId = null);

/// <summary>
/// Lo que los consumos de un periodo suman a un centro de coste (null = sin centro): lo que consume menos lo que otros
/// consumen de lo que él cargó al comprarse. Las anulaciones restan. Todos los centros juntos suman cero.
/// </summary>
public sealed record TotalCentroConsumo(Guid? CentroCosteId, decimal Importe);

/// <summary>Un consumo tal como está guardado, con el día en que se anuló si se anuló.</summary>
public sealed record FilaConsumo(MovimientoInventario Movimiento, string Almacen, DateOnly? AnuladoEl);

/// <summary>Lo que el almacén necesita saber de un artículo para enseñarlo.</summary>
public sealed record ArticuloInventario(Guid Id, string? Referencia, string Nombre, string? Unidad)
{
    /// <summary>Cómo se llevan sus lotes.</summary>
    public LotesArticulo Lotes { get; init; } = new();

    /// <summary>Uno que ya no existe: sin datos ni reglas, para que su stock se pueda seguir moviendo.</summary>
    public static ArticuloInventario Desconocido(Guid id) => new(id, null, "Artículo", null);

    /// <summary>Lo que pesa una unidad, en kilos. Null si no se sabe.</summary>
    public decimal? Kilos { get; init; }

    /// <summary>Los metros cúbicos que ocupa una unidad. Null si no se sabe.</summary>
    public decimal? Metros { get; init; }
}

/// <summary>Puerto: datos de los artículos, que son de Catálogo.</summary>
public interface IConsultaArticulosInventario
{
    /// <summary>Los artículos pedidos, también los de baja; los que no existen no salen.</summary>
    Task<IReadOnlyDictionary<Guid, ArticuloInventario>> PorIdsAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    /// <summary>Un artículo. Si ya no existe, uno sin datos ni reglas: su stock se sigue pudiendo mover.</summary>
    async Task<ArticuloInventario> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        (await PorIdsAsync([id], ct).ConfigureAwait(false)).GetValueOrDefault(id) ?? ArticuloInventario.Desconocido(id);

    /// <summary>Los artículos en cuyo nombre, código o alias está ese texto, también los de baja.</summary>
    Task<IReadOnlyList<Guid>> QueCoincidenAsync(string texto, CancellationToken ct = default);

    /// <summary>La familia de un artículo y las de encima, de la más cercana a la principal. Vacía si no tiene.</summary>
    Task<IReadOnlyList<Guid>> FamiliasDeArticuloAsync(Guid productoId, CancellationToken ct = default);

    /// <summary>Una familia y las de encima, de ella a la principal. Vacía si no existe.</summary>
    Task<IReadOnlyList<Guid>> FamiliasDesdeAsync(Guid familiaId, CancellationToken ct = default);

    /// <summary>Los artículos de esas familias y de sus subfamilias, y cómo se llaman las que existen.</summary>
    Task<(IReadOnlyList<Guid> Articulos, IReadOnlyList<string> Familias)> DeFamiliasAsync(IReadOnlyCollection<Guid> familias, CancellationToken ct = default);
}

/// <summary>Consultas de los consumos internos.</summary>
public interface IRepositorioConsumos
{
    Task<MovimientoInventario?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    Task<bool> EstaAnuladoAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>Los consumos (sin sus anulaciones, que van en cada uno), del más reciente al más antiguo.</summary>
    Task<IReadOnlyList<FilaConsumo>> ListarAsync(Guid empresaId, FiltroConsumos filtro, CancellationToken ct = default);

    /// <summary>Lo que los consumos entre dos fechas suman o quitan a cada centro. Lo que se anula resta en la fecha en que vuelve.</summary>
    Task<IReadOnlyList<TotalCentroConsumo>> TotalesPorCentroAsync(Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default);
}

/// <summary>
/// Consumo interno: registrar, anular y consultar. El movimiento y el encargo de contabilizarlo se guardan a la vez
/// (bandeja de salida); la imputación al proyecto va antes, para que si el proyecto no la admite no se consuma nada.
/// </summary>
public sealed class ConsumoInterno
{
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioConsumos _consumos;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly IValoracionArticulos _valoracion;
    private readonly IConfiguracionEmpresa _configuracion;
    private readonly IConsultaCentrosCoste _centros;
    private readonly ImputacionCentros _imputacion;
    private readonly IImputacionesProyecto _proyectos;
    private readonly EncolarSalidaInventario _salida;
    private readonly DespacharSalidaInventario _despachar;
    private readonly LugaresStock _lugares;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public ConsumoInterno(IRepositorioExistencias existencias, IRepositorioMovimientos movimientos, IRepositorioConsumos consumos, IConsultaArticulosInventario articulos,
        IValoracionArticulos valoracion, IConfiguracionEmpresa configuracion, IConsultaCentrosCoste centros, ImputacionCentros imputacion, IImputacionesProyecto proyectos,
        EncolarSalidaInventario salida, DespacharSalidaInventario despachar, LugaresStock lugares, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _lugares = lugares;
        _existencias = existencias;
        _movimientos = movimientos;
        _consumos = consumos;
        _articulos = articulos;
        _valoracion = valoracion;
        _configuracion = configuracion;
        _centros = centros;
        _imputacion = imputacion;
        _proyectos = proyectos;
        _salida = salida;
        _despachar = despachar;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<ConsumoRegistradoDto>> RegistrarAsync(Guid empresaId, ConsumoComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        var cantidad = Math.Round(c.Cantidad, 3, MidpointRounding.AwayFromZero);
        if (cantidad <= 0m)
        {
            return Fallo(Error.Validacion("inventario.cantidad_invalida", "La cantidad debe ser mayor que cero."));
        }

        if (c.CosteUnitario < 0m)
        {
            return Fallo(Error.Validacion("consumo.coste_invalido", "El coste unitario no puede ser negativo."));
        }

        if (c.Motivo?.Trim().Length > MovimientoInventario.LongitudMaximaMotivo || c.Referencia?.Trim().Length > MovimientoInventario.LongitudMaximaReferencia)
        {
            return Fallo(Error.Validacion("consumo.texto_largo",
                $"El motivo no puede superar {MovimientoInventario.LongitudMaximaMotivo} caracteres y la referencia, {MovimientoInventario.LongitudMaximaReferencia}."));
        }

        if (await _imputacion.ComprobarAsync(empresaId, c.CentroCosteId, ct: ct).ConfigureAwait(false) is { } centroNoValido)
        {
            return Fallo(centroNoValido);
        }

        var e = await _existencias.ObtenerAsync(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId, Limpio(c.Lote), ct).ConfigureAwait(false);
        if (e is null || e.Cantidad < cantidad)
        {
            return Fallo(Error.Validacion("existencia.insuficiente", $"No hay stock suficiente (disponible {e?.Cantidad ?? 0m})."));
        }

        var articulo = await _articulos.ObtenerAsync(c.ProductoId, ct).ConfigureAwait(false);
        var delArticulo = await _imputacion.DeArticuloAsync(empresaId, c.ProductoId, ct).ConfigureAwait(false);
        var centro = c.CentroCosteId is { } indicado && indicado != Guid.Empty ? indicado
            : c.SinCentro ? null
            : delArticulo ?? await _lugares.CentroAsync(empresaId, c.AlmacenId, ct).ConfigureAwait(false);
        var coste = Redondeo.Precio(c.CosteUnitario ?? await _valoracion.CosteDeSalidaAsync(empresaId, c.ProductoId, cantidad, ct).ConfigureAwait(false));
        var fecha = c.Fecha ?? _reloj.Hoy;

        // La imputación al proyecto va ANTES de descontar: si el proyecto no la admite, no se consume.
        Guid? imputacion = null;
        if (c.ProyectoId is { } proyectoId && proyectoId != Guid.Empty)
        {
            var imputada = await _proyectos.ImputarMaterialAsync(empresaId, proyectoId, c.ProductoId, articulo.Nombre, cantidad, coste, fecha, ct).ConfigureAwait(false);
            if (imputada.EsFallo)
            {
                return Fallo(imputada.Error);
            }

            imputacion = imputada.Valor;
        }

        // El stock ya se comprobó suficiente; este descuento no debe fallar.
        var descuento = e.Disminuir(cantidad);
        if (descuento.EsFallo)
        {
            return Fallo(descuento.Error);
        }

        var movimiento = MovimientoInventario.Registrar(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId, TipoMovimientoInventario.Consumo, -cantidad, fecha,
            string.IsNullOrWhiteSpace(c.Motivo) ? "Consumo" : c.Motivo, c.Referencia, _reloj, Limpio(c.Lote), coste, centro, c.ProyectoId, imputacion, delArticulo);
        _movimientos.Agregar(movimiento);
        if (movimiento.Importe != 0m)
        {
            _salida.Contabilizacion(empresaId, DocumentoContable(movimiento, articulo));
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despachar.EjecutarAsync(ct: ct).ConfigureAwait(false);
        return Resultado.Ok(Registrado(movimiento, e));
    }

    /// <summary>
    /// Anula un consumo: la mercancía vuelve a su sitio y lote al coste al que salió, se quita del proyecto y se deshace su
    /// contabilización (si estaba pendiente se cancela; si tenía asiento, se hace el contrario).
    /// </summary>
    public async Task<Resultado<ConsumoRegistradoDto>> AnularAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var consumo = await _consumos.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false);
        if (consumo is null)
        {
            return Fallo(Error.NoEncontrado("consumo.no_encontrado", "No se encuentra ese consumo."));
        }

        if (consumo.OrigenTipo == OrigenesMovimiento.DocumentoAlmacen)
        {
            return Fallo(Error.Conflicto("consumo.de_documento", $"Este consumo es del documento {consumo.Referencia}: anúlalo desde él."));
        }

        var anulacion = consumo.AnularConsumo(_reloj);
        if (anulacion.EsFallo)
        {
            return Fallo(anulacion.Error);
        }

        if (await _consumos.EstaAnuladoAsync(empresaId, id, ct).ConfigureAwait(false))
        {
            return Fallo(Error.Conflicto("consumo.ya_anulado", "Ese consumo ya está anulado."));
        }

        if (consumo is { ProyectoId: { } proyectoId, ImputacionId: { } imputacionId })
        {
            var retirada = await _proyectos.RetirarAsync(empresaId, proyectoId, imputacionId, ct).ConfigureAwait(false);
            if (retirada.EsFallo)
            {
                return Fallo(Error.Conflicto("consumo.proyecto_cerrado", "El proyecto de este consumo no está abierto: reábrelo para poder anularlo."));
            }
        }

        var e = await _existencias.ObtenerAsync(empresaId, consumo.ProductoId, consumo.AlmacenId, consumo.UbicacionId, consumo.Lote, ct).ConfigureAwait(false);
        if (e is null)
        {
            e = Existencia.Nueva(empresaId, consumo.ProductoId, consumo.AlmacenId, consumo.UbicacionId, consumo.Lote);
            _existencias.Agregar(e);
        }

        e.Aumentar(anulacion.Valor.Cantidad);
        _movimientos.Agregar(anulacion.Valor);
        _salida.Reversion(empresaId, consumo.Id);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        await _despachar.EjecutarAsync(ct: ct).ConfigureAwait(false);
        return Resultado.Ok(Registrado(anulacion.Valor, e));
    }

    public async Task<IReadOnlyList<ConsumoDto>> ListarAsync(Guid empresaId, FiltroConsumos filtro, CancellationToken ct = default)
    {
        var filas = await _consumos.ListarAsync(empresaId, filtro, ct).ConfigureAwait(false);
        if (filas.Count == 0)
        {
            return [];
        }

        var articulos = await _articulos.PorIdsAsync(filas.Select(f => f.Movimiento.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false);
        var centros = (await _centros.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToDictionary(c => c.Id, c => c.Texto);
        var proyectos = await _proyectos.NombresAsync(empresaId,
            filas.Where(f => f.Movimiento.ProyectoId is not null).Select(f => f.Movimiento.ProyectoId!.Value).Distinct().ToList(), ct).ConfigureAwait(false);
        return filas.Select(f =>
        {
            var m = f.Movimiento;
            var articulo = articulos.GetValueOrDefault(m.ProductoId);
            return new ConsumoDto(m.Id, m.Fecha, m.ProductoId, articulo?.Referencia, articulo?.Nombre ?? "(artículo)", articulo?.Unidad, m.AlmacenId, f.Almacen, m.Lote,
                -m.Cantidad, m.CosteUnitario ?? 0m, m.Importe, m.CentroCosteId, Nombre(centros, m.CentroCosteId), m.ProyectoId, Nombre(proyectos, m.ProyectoId),
                m.Motivo, m.Referencia, f.AnuladoEl, m.OrigenTipo == OrigenesMovimiento.DocumentoAlmacen ? m.OrigenId : null);
        }).ToList();
    }

    /// <summary>A qué coste saldría ahora una cantidad, para verlo antes de registrar el consumo.</summary>
    /// <param name="almacenId">De dónde se consume, para saber a qué centro iría si el artículo no tiene el suyo.</param>
    public async Task<CosteSalidaDto> CosteAsync(Guid empresaId, Guid productoId, decimal cantidad, Guid? almacenId = null, CancellationToken ct = default)
    {
        var metodo = await _configuracion.MetodoValoracionAsync(empresaId, ct).ConfigureAwait(false);
        var coste = Redondeo.Precio(await _valoracion.CosteDeSalidaAsync(empresaId, productoId, cantidad, ct).ConfigureAwait(false));
        return new CosteSalidaDto(productoId, metodo.ToString(), cantidad, coste, Redondeo.Dos(Math.Max(cantidad, 0m) * coste),
            await _imputacion.DeArticuloAsync(empresaId, productoId, ct).ConfigureAwait(false)
                ?? (almacenId is { } almacen ? await _lugares.CentroAsync(empresaId, almacen, ct).ConfigureAwait(false) : null));
    }

    // ------------------------------------------------------------------------------ Apoyo

    private static DocumentoContabilizable DocumentoContable(MovimientoInventario m, ArticuloInventario articulo) => new(
        SentidoContable.Interno, OrigenesContabilizacion.Consumo, m.Id, m.Referencia is null ? "Consumo interno" : $"Consumo {m.Referencia}", null, articulo.Nombre,
        m.Fecha, m.Importe, string.Empty, 0m, 0m, 0m, m.Importe, Lineas: [new LineaContabilizable(m.ProductoId, m.Importe)]);

    private static ConsumoRegistradoDto Registrado(MovimientoInventario m, Existencia e) =>
        new(m.Id, m.ProductoId, m.AlmacenId, m.UbicacionId, m.Lote, e.Cantidad, m.CosteUnitario ?? 0m, m.Importe, m.CentroCosteId);

    private static string? Nombre(IReadOnlyDictionary<Guid, string> nombres, Guid? id) => id is { } x ? nombres.GetValueOrDefault(x) : null;

    private static string? Limpio(string? lote) => string.IsNullOrWhiteSpace(lote) ? null : lote.Trim();

    private static Resultado<ConsumoRegistradoDto> Fallo(Error error) => Resultado.Fallo<ConsumoRegistradoDto>(error);
}

// ---------------------------------------------------------------------------- Bandeja de salida

/// <summary>Repositorio de la bandeja de salida (outbox) del módulo Inventario.</summary>
public interface IRepositorioSalidaInventario
{
    void Agregar(MensajeSalida mensaje);

    Task<IReadOnlyList<MensajeSalida>> PendientesAsync(int maximo, CancellationToken ct = default);
}

/// <summary>Encola en la bandeja de salida, dentro de la unidad de trabajo del movimiento, lo que ha de hacer Contabilidad.</summary>
public sealed class EncolarSalidaInventario
{
    private readonly IRepositorioSalidaInventario _salida;
    private readonly IReloj _reloj;

    public EncolarSalidaInventario(IRepositorioSalidaInventario salida, IReloj reloj)
    {
        _salida = salida;
        _reloj = reloj;
    }

    public void Contabilizacion(Guid empresaId, DocumentoContabilizable documento)
    {
        ArgumentNullException.ThrowIfNull(documento);
        _salida.Agregar(MensajeSalida.Crear(empresaId, MensajeSalida.TipoContabilizacion, SalidaJson.Serializar(documento), _reloj.AhoraUtc));
    }

    public void Reversion(Guid empresaId, Guid consumoId) =>
        _salida.Agregar(MensajeSalida.Crear(empresaId, MensajeSalida.TipoReversion, JsonSerializer.Serialize(new ConsumoRevertido(consumoId)), _reloj.AhoraUtc));

    internal sealed record ConsumoRevertido(Guid OrigenId);
}

/// <summary>
/// Despacha los mensajes pendientes de la bandeja de salida de Inventario por orden (idempotente, con reintento). Si no se
/// pudo contabilizar un consumo, su anulación espera: al revés, se quedaría contabilizado un consumo anulado.
/// </summary>
public sealed class DespacharSalidaInventario
{
    private readonly IRepositorioSalidaInventario _salida;
    private readonly IColaContabilizacion _cola;
    private readonly IReversionContable _reversion;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public DespacharSalidaInventario(IRepositorioSalidaInventario salida, IColaContabilizacion cola, IReversionContable reversion, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _salida = salida;
        _cola = cola;
        _reversion = reversion;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<int> EjecutarAsync(int maximo = 100, CancellationToken ct = default)
    {
        var fallidos = new HashSet<Guid>();
        var procesados = 0;
        foreach (var mensaje in await _salida.PendientesAsync(maximo, ct).ConfigureAwait(false))
        {
            var origen = Guid.Empty;
            try
            {
                if (mensaje.Tipo == MensajeSalida.TipoContabilizacion && SalidaJson.DeserializarContabilizacion(mensaje.Carga) is { } documento)
                {
                    origen = documento.OrigenId;
                    await _cola.EncolarAsync(mensaje.EmpresaId, documento, ct).ConfigureAwait(false);
                }
                else if (mensaje.Tipo == MensajeSalida.TipoReversion && JsonSerializer.Deserialize<EncolarSalidaInventario.ConsumoRevertido>(mensaje.Carga) is { } revertido)
                {
                    origen = revertido.OrigenId;
                    if (fallidos.Contains(origen))
                    {
                        continue;
                    }

                    await _reversion.RevertirAsync(mensaje.EmpresaId, OrigenesContabilizacion.Consumo, origen, ct).ConfigureAwait(false);
                }

                mensaje.MarcarProcesado(_reloj.AhoraUtc);
                procesados++;
            }
            catch (Exception ex)
            {
                fallidos.Add(origen);
                mensaje.RegistrarError(ex.Message);
            }
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return procesados;
    }
}
