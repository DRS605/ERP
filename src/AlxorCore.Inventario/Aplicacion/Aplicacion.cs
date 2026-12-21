using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

// ---------------------------------------------------------------------------- DTOs
public sealed record AlmacenDto(Guid Id, string Codigo, string Nombre, bool Activo, bool EsCompartido)
{
    public static AlmacenDto Desde(Almacen a) => new(a.Id, a.Codigo, a.Nombre, a.Activo, a.EsCompartido);
}

public sealed record UbicacionDto(Guid Id, Guid AlmacenId, string Codigo, string Nombre)
{
    public static UbicacionDto Desde(Ubicacion u) => new(u.Id, u.AlmacenId, u.Codigo, u.Nombre);
}

public sealed record ExistenciaDto(Guid ProductoId, Guid AlmacenId, string AlmacenNombre, Guid? UbicacionId, string? UbicacionCodigo, decimal Cantidad, string? Lote = null);

public sealed record MovimientoDto(Guid Id, Guid ProductoId, Guid AlmacenId, Guid? UbicacionId, string Tipo, decimal Cantidad, DateOnly Fecha, string? Motivo, string? Referencia, string? Lote = null);

public sealed record UbicacionDefectoDto(Guid Id, Guid ProductoId, Guid AlmacenId, string AlmacenNombre, Guid? ProveedorId, Guid UbicacionId, string UbicacionCodigo);

// ---------------------------------------------------------------------------- Puertos
public interface IRepositorioAlmacenes
{
    void Agregar(Almacen almacen);
    Task<Almacen?> ObtenerAsync(Guid id, CancellationToken ct = default);

    /// <summary>Lista los almacenes visibles para el contexto (los propios de la empresa y los compartidos del grupo). El aislamiento lo garantiza el filtro global.</summary>
    Task<IReadOnlyList<AlmacenDto>> ListarAsync(CancellationToken ct = default);
    void AgregarUbicacion(Ubicacion ubicacion);
    Task<IReadOnlyList<UbicacionDto>> ListarUbicacionesAsync(Guid? almacenId = null, CancellationToken ct = default);

    /// <summary>Carga (con seguimiento) las ubicaciones de un almacén para actualizarlas, p. ej. al alternar el compartido.</summary>
    Task<IReadOnlyList<Ubicacion>> CargarUbicacionesAsync(Guid almacenId, CancellationToken ct = default);

    /// <summary>
    /// Almacén por defecto de la empresa: el primero (por código) de sus almacenes propios activos o, si
    /// no tiene, de los compartidos del grupo que ve. Null si no hay ninguno activo.
    /// </summary>
    Task<Almacen?> ObtenerPorDefectoAsync(Guid empresaId, CancellationToken ct = default);
}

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

    /// <summary>Movimientos de un artículo (opcional por almacén/lote) en orden cronológico ASC, para el kardex.</summary>
    Task<IReadOnlyList<MovimientoDto>> ListarParaKardexAsync(Guid empresaId, Guid productoId, Guid? almacenId, string? lote, CancellationToken ct = default);

    /// <summary>
    /// Ventas y devoluciones de venta de un artículo con una referencia de documento (p. ej. el número de
    /// la factura), en orden cronológico ASC. Sirve para devolver la mercancía a donde salió.
    /// </summary>
    Task<IReadOnlyList<MovimientoDto>> ListarVentasPorReferenciaAsync(Guid empresaId, Guid productoId, string referencia, CancellationToken ct = default);
}

public interface IRepositorioUbicacionesDefecto
{
    void Agregar(UbicacionDefecto regla);
    Task<UbicacionDefecto?> ObtenerAsync(Guid empresaId, Guid productoId, Guid almacenId, Guid? proveedorId, CancellationToken ct = default);
    Task<IReadOnlyList<UbicacionDefectoDto>> ListarPorProductoAsync(Guid empresaId, Guid productoId, CancellationToken ct = default);
}

/// <summary>Stock de un lote (suma de existencias) con su caducidad, para avisos y FEFO.</summary>
public sealed record LoteStockDto(Guid ProductoId, string Lote, DateOnly? Caducidad, decimal Stock);

public interface IRepositorioLotes
{
    void Agregar(Lote lote);
    Task<Lote?> ObtenerAsync(Guid empresaId, Guid productoId, string codigo, CancellationToken ct = default);

    /// <summary>
    /// Lotes con existencias (stock &gt; 0), ordenados por caducidad ascendente (los sin caducidad al final).
    /// Filtra por artículo y almacén si se indican, y por caducidad máxima si <paramref name="caducaHasta"/> no es null
    /// (en ese caso solo los que tienen caducidad y caducan en o antes de esa fecha).
    /// </summary>
    Task<IReadOnlyList<LoteStockDto>> ListarConStockAsync(Guid empresaId, Guid? productoId, Guid? almacenId, DateOnly? caducaHasta, CancellationToken ct = default);

    /// <summary>Caducidad de cada lote de un artículo (por código de lote; null si el lote no caduca).</summary>
    Task<IReadOnlyDictionary<string, DateOnly?>> CaducidadesAsync(Guid empresaId, Guid productoId, CancellationToken ct = default);
}

public interface IUnidadDeTrabajoInventario : IUnidadDeTrabajo;

// ---------------------------------------------------------------------------- Comandos
public sealed record CrearAlmacenComando(string Codigo, string Nombre, bool EsCompartido = false);
public sealed record CompartirAlmacenComando(bool Compartido);
public sealed record CrearUbicacionComando(Guid AlmacenId, string Codigo, string? Nombre = null);
public sealed record MovimientoComando(Guid ProductoId, Guid AlmacenId, decimal Cantidad, Guid? UbicacionId = null, DateOnly? Fecha = null, string? Motivo = null, string? Referencia = null, string? Lote = null, decimal? CosteUnitario = null, DateOnly? Caducidad = null, string? Origen = null, Guid? PartidaId = null);
public sealed record TraspasoComando(Guid ProductoId, decimal Cantidad, Guid AlmacenOrigenId, Guid AlmacenDestinoId, Guid? UbicacionOrigenId = null, Guid? UbicacionDestinoId = null, DateOnly? Fecha = null, string? Lote = null);

/// <summary>
/// Consumo de material con destino analítico: descuenta stock e imputa su coste a un proyecto (si se
/// indica <see cref="ProyectoId"/>) y/o lo etiqueta con un centro de coste (<see cref="CentroCosteId"/>).
/// </summary>
public sealed record ConsumoComando(Guid ProductoId, Guid AlmacenId, decimal Cantidad, Guid? UbicacionId = null, string? Lote = null,
    DateOnly? Fecha = null, decimal CosteUnitario = 0m, string? NombreArticulo = null, Guid? CentroCosteId = null, Guid? ProyectoId = null,
    string? Motivo = null, string? Referencia = null);
public sealed record UbicacionDefectoComando(Guid ProductoId, Guid AlmacenId, Guid UbicacionId, Guid? ProveedorId = null);

// ---------------------------------------------------------------------------- Almacenes y ubicaciones
public sealed class GestionAlmacenes
{
    private readonly IRepositorioAlmacenes _repo;
    private readonly IUnidadDeTrabajoInventario _unidad;

    public GestionAlmacenes(IRepositorioAlmacenes repo, IUnidadDeTrabajoInventario unidad) { _repo = repo; _unidad = unidad; }

    public async Task<Resultado<AlmacenDto>> CrearAlmacenAsync(Guid empresaId, Guid grupoId, CrearAlmacenComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var almacen = Almacen.Crear(empresaId, grupoId, comando.Codigo, comando.Nombre, comando.EsCompartido);
        if (almacen.EsFallo)
        {
            return Resultado.Fallo<AlmacenDto>(almacen.Error);
        }

        _repo.Agregar(almacen.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(AlmacenDto.Desde(almacen.Valor));
    }

    public Task<IReadOnlyList<AlmacenDto>> ListarAlmacenesAsync(CancellationToken ct = default) => _repo.ListarAsync(ct);

    public async Task<Resultado<UbicacionDto>> CrearUbicacionAsync(Guid empresaId, CrearUbicacionComando comando, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        var almacen = await _repo.ObtenerAsync(comando.AlmacenId, ct).ConfigureAwait(false);
        if (almacen is null)
        {
            return Resultado.Fallo<UbicacionDto>(Error.NoEncontrado("almacen.no_encontrado", "No se encontró el almacén."));
        }

        // La ubicación hereda el ámbito (grupo/compartido) de su almacén: si el almacén es común al
        // grupo, sus ubicaciones también lo son.
        var ubicacion = Ubicacion.Crear(empresaId, almacen.GrupoId, comando.AlmacenId, comando.Codigo, comando.Nombre, almacen.EsCompartido);
        if (ubicacion.EsFallo)
        {
            return Resultado.Fallo<UbicacionDto>(ubicacion.Error);
        }

        _repo.AgregarUbicacion(ubicacion.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(UbicacionDto.Desde(ubicacion.Valor));
    }

    public Task<IReadOnlyList<UbicacionDto>> ListarUbicacionesAsync(Guid? almacenId, CancellationToken ct = default) => _repo.ListarUbicacionesAsync(almacenId, ct);

    /// <summary>Comparte o deja de compartir un almacén con el grupo; alinea sus ubicaciones con el mismo ámbito.</summary>
    public async Task<Resultado<AlmacenDto>> FijarCompartidoAsync(Guid almacenId, bool compartido, CancellationToken ct = default)
    {
        var almacen = await _repo.ObtenerAsync(almacenId, ct).ConfigureAwait(false);
        if (almacen is null)
        {
            return Resultado.Fallo<AlmacenDto>(Error.NoEncontrado("almacen.no_encontrado", "No se encontró el almacén."));
        }

        if (compartido)
        {
            almacen.Compartir();
        }
        else
        {
            almacen.DejarDeCompartir();
        }

        var ubicaciones = await _repo.CargarUbicacionesAsync(almacenId, ct).ConfigureAwait(false);
        foreach (var u in ubicaciones)
        {
            u.FijarCompartido(compartido);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(AlmacenDto.Desde(almacen));
    }
}

// ---------------------------------------------------------------------------- Movimientos de stock
public sealed class MovimientosInventario
{
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioLotes _lotes;
    private readonly IImputacionesProyecto _imputaciones;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public MovimientosInventario(IRepositorioExistencias existencias, IRepositorioMovimientos movimientos, IRepositorioLotes lotes, IImputacionesProyecto imputaciones, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _existencias = existencias; _movimientos = movimientos; _lotes = lotes; _imputaciones = imputaciones; _unidad = unidad; _reloj = reloj;
    }

    /// <summary>Da de alta el lote (o completa su caducidad/origen) cuando una entrada trae lote.</summary>
    private async Task RegistrarLoteAsync(Guid empresaId, Guid productoId, string? lote, DateOnly? caducidad, string? origen, Guid? partidaId, DateOnly fecha, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(lote))
        {
            return;
        }

        var existente = await _lotes.ObtenerAsync(empresaId, productoId, lote.Trim(), ct).ConfigureAwait(false);
        if (existente is null)
        {
            _lotes.Agregar(Lote.Nuevo(empresaId, productoId, lote.Trim(), caducidad, origen, fecha, _reloj, partidaId));
        }
        else
        {
            existente.Completar(caducidad, origen, partidaId);
        }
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

    public async Task<Resultado<ExistenciaDto>> EntradaAsync(Guid empresaId, MovimientoComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.Cantidad <= 0m)
        {
            return Resultado.Fallo<ExistenciaDto>(Error.Validacion("inventario.cantidad_invalida", "La cantidad debe ser mayor que cero."));
        }

        var e = await ObtenerOCrearAsync(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId, c.Lote, ct).ConfigureAwait(false);
        e.Aumentar(c.Cantidad);
        var fecha = c.Fecha ?? Hoy();
        _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId,
            TipoMovimientoInventario.Entrada, c.Cantidad, fecha, c.Motivo, c.Referencia, _reloj, c.Lote, c.CosteUnitario));
        await RegistrarLoteAsync(empresaId, c.ProductoId, c.Lote, c.Caducidad, c.Origen, c.PartidaId, fecha, ct).ConfigureAwait(false);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new ExistenciaDto(e.ProductoId, e.AlmacenId, string.Empty, e.UbicacionId, null, e.Cantidad, e.Lote));
    }

    public async Task<Resultado<ExistenciaDto>> SalidaAsync(Guid empresaId, MovimientoComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.Cantidad <= 0m)
        {
            return Resultado.Fallo<ExistenciaDto>(Error.Validacion("inventario.cantidad_invalida", "La cantidad debe ser mayor que cero."));
        }

        var e = await _existencias.ObtenerAsync(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId, c.Lote, ct).ConfigureAwait(false);
        if (e is null)
        {
            return Resultado.Fallo<ExistenciaDto>(Error.Validacion("existencia.insuficiente", "No hay stock de ese artículo en el almacén."));
        }

        var dis = e.Disminuir(c.Cantidad);
        if (dis.EsFallo)
        {
            return Resultado.Fallo<ExistenciaDto>(dis.Error);
        }

        _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId,
            TipoMovimientoInventario.Salida, -c.Cantidad, c.Fecha ?? Hoy(), c.Motivo, c.Referencia, _reloj, c.Lote));
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new ExistenciaDto(e.ProductoId, e.AlmacenId, string.Empty, e.UbicacionId, null, e.Cantidad, e.Lote));
    }

    /// <summary>
    /// Consumo de material con destino analítico: descuenta stock, registra un movimiento de tipo
    /// <see cref="TipoMovimientoInventario.Consumo"/> (con centro de coste y/o proyecto) e imputa el
    /// material al proyecto. Se valida el stock y se imputa <b>antes</b> de descontar, de modo que si el
    /// proyecto no admite la imputación no se consume nada (sin imputaciones huérfanas).
    /// </summary>
    public async Task<Resultado<ExistenciaDto>> ConsumoAsync(Guid empresaId, ConsumoComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.Cantidad <= 0m)
        {
            return Resultado.Fallo<ExistenciaDto>(Error.Validacion("inventario.cantidad_invalida", "La cantidad debe ser mayor que cero."));
        }

        if (c.CosteUnitario < 0m)
        {
            return Resultado.Fallo<ExistenciaDto>(Error.Validacion("consumo.coste_invalido", "El coste unitario no puede ser negativo."));
        }

        var e = await _existencias.ObtenerAsync(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId, c.Lote, ct).ConfigureAwait(false);
        if (e is null || e.Cantidad < c.Cantidad)
        {
            return Resultado.Fallo<ExistenciaDto>(Error.Validacion("existencia.insuficiente", $"No hay stock suficiente (disponible {e?.Cantidad ?? 0m})."));
        }

        var fecha = c.Fecha ?? Hoy();

        // Imputación analítica al proyecto ANTES de descontar: si el proyecto no la admite, no se consume.
        if (c.ProyectoId is { } proyectoId)
        {
            var imp = await _imputaciones.ImputarMaterialAsync(empresaId, proyectoId, c.ProductoId, c.NombreArticulo, c.Cantidad, c.CosteUnitario, fecha, ct).ConfigureAwait(false);
            if (imp.EsFallo)
            {
                return Resultado.Fallo<ExistenciaDto>(imp.Error);
            }
        }

        // El stock ya se comprobó suficiente; este descuento no debe fallar.
        var dis = e.Disminuir(c.Cantidad);
        if (dis.EsFallo)
        {
            return Resultado.Fallo<ExistenciaDto>(dis.Error);
        }

        _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId,
            TipoMovimientoInventario.Consumo, -c.Cantidad, fecha, string.IsNullOrWhiteSpace(c.Motivo) ? "Consumo" : c.Motivo, c.Referencia, _reloj,
            c.Lote, c.CosteUnitario, c.CentroCosteId, c.ProyectoId));
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new ExistenciaDto(e.ProductoId, e.AlmacenId, string.Empty, e.UbicacionId, null, e.Cantidad, e.Lote));
    }

    /// <summary>Ajuste por recuento: fija la cantidad contada y registra el movimiento por la diferencia.</summary>
    public async Task<Resultado<ExistenciaDto>> AjustarAsync(Guid empresaId, MovimientoComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.Cantidad < 0m)
        {
            return Resultado.Fallo<ExistenciaDto>(Error.Validacion("inventario.cantidad_invalida", "La cantidad contada no puede ser negativa."));
        }

        var e = await ObtenerOCrearAsync(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId, c.Lote, ct).ConfigureAwait(false);
        var diferencia = Math.Round(c.Cantidad - e.Cantidad, 3, MidpointRounding.AwayFromZero);
        e.Fijar(c.Cantidad);
        if (diferencia != 0m)
        {
            _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId,
                TipoMovimientoInventario.Ajuste, diferencia, c.Fecha ?? Hoy(), c.Motivo ?? "Recuento", c.Referencia, _reloj, c.Lote));
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new ExistenciaDto(e.ProductoId, e.AlmacenId, string.Empty, e.UbicacionId, null, e.Cantidad, e.Lote));
    }

    public async Task<Resultado> TraspasarAsync(Guid empresaId, TraspasoComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.Cantidad <= 0m)
        {
            return Resultado.Fallo(Error.Validacion("inventario.cantidad_invalida", "La cantidad debe ser mayor que cero."));
        }

        var origen = await _existencias.ObtenerAsync(empresaId, c.ProductoId, c.AlmacenOrigenId, c.UbicacionOrigenId, c.Lote, ct).ConfigureAwait(false);
        if (origen is null)
        {
            return Resultado.Fallo(Error.Validacion("existencia.insuficiente", "No hay stock en el origen."));
        }

        var dis = origen.Disminuir(c.Cantidad);
        if (dis.EsFallo)
        {
            return Resultado.Fallo(dis.Error);
        }

        var destino = await ObtenerOCrearAsync(empresaId, c.ProductoId, c.AlmacenDestinoId, c.UbicacionDestinoId, c.Lote, ct).ConfigureAwait(false);
        destino.Aumentar(c.Cantidad);

        var fecha = c.Fecha ?? Hoy();
        _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, c.ProductoId, c.AlmacenOrigenId, c.UbicacionOrigenId, TipoMovimientoInventario.TraspasoSalida, -c.Cantidad, fecha, "Traspaso", null, _reloj, c.Lote));
        _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, c.ProductoId, c.AlmacenDestinoId, c.UbicacionDestinoId, TipoMovimientoInventario.TraspasoEntrada, c.Cantidad, fecha, "Traspaso", null, _reloj, c.Lote));
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    private DateOnly Hoy() => DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);
}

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

/// <summary>Trazabilidad por lote o número de serie: dónde está y su historial de movimientos.</summary>
public sealed class TrazabilidadLote
{
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IRepositorioLotes _lotes;

    public TrazabilidadLote(IRepositorioExistencias existencias, IRepositorioMovimientos movimientos, IRepositorioLotes lotes)
    {
        _existencias = existencias; _movimientos = movimientos; _lotes = lotes;
    }

    public async Task<TrazabilidadDto> ConsultarAsync(Guid empresaId, Guid productoId, string lote, CancellationToken ct = default)
    {
        var existencias = await _existencias.ListarPorLoteAsync(empresaId, productoId, lote, ct).ConfigureAwait(false);
        var movimientos = await _movimientos.ListarPorLoteAsync(empresaId, productoId, lote, ct).ConfigureAwait(false);
        var ficha = await _lotes.ObtenerAsync(empresaId, productoId, lote, ct).ConfigureAwait(false);
        var detalle = ficha is null ? null : new LoteDetalleDto(ficha.ProductoId, ficha.Codigo, ficha.Caducidad, ficha.Origen, ficha.PartidaId, ficha.FechaAlta);
        return new TrazabilidadDto(lote, detalle, existencias, movimientos);
    }
}

/// <summary>Ficha de un lote: caducidad, origen y partida de campo (paso atrás de la trazabilidad).</summary>
public sealed record LoteDetalleDto(Guid ProductoId, string Codigo, DateOnly? Caducidad, string? Origen, Guid? PartidaId, DateOnly FechaAlta);

/// <summary>Resultado de una consulta de trazabilidad: ficha del lote, existencias actuales e historial.</summary>
public sealed record TrazabilidadDto(string Lote, LoteDetalleDto? Detalle, IReadOnlyList<ExistenciaDto> Existencias, IReadOnlyList<MovimientoDto> Movimientos);

/// <summary>Un lote próximo a caducar (o ya caducado) con existencias.</summary>
public sealed record CaducidadDto(Guid ProductoId, string Lote, DateOnly? Caducidad, int? DiasParaCaducar, bool Caducado, decimal Stock);

/// <summary>Lote recomendado para servir según FEFO (First Expired, First Out).</summary>
/// <param name="Caducado">El lote ya caducó: no se sirve y va al final de la lista.</param>
public sealed record FefoDto(Guid ProductoId, string Lote, DateOnly? Caducidad, decimal Stock, bool Caducado = false);

/// <summary>
/// Gestión de lotes: avisos de caducidad y selección FEFO (antes sale lo que antes caduca). Reproduce,
/// en limpio, lo que un ERP agroalimentario necesita para cumplir la trazabilidad y no tirar género.
/// </summary>
public sealed class GestionLotes
{
    private readonly IRepositorioLotes _lotes;
    private readonly IReloj _reloj;

    public GestionLotes(IRepositorioLotes lotes, IReloj reloj)
    {
        _lotes = lotes; _reloj = reloj;
    }

    private DateOnly Hoy() => DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);

    /// <summary>Lotes con stock que caducan en los próximos <paramref name="dias"/> días (incluye los ya caducados).</summary>
    public async Task<IReadOnlyList<CaducidadDto>> CaducidadesAsync(Guid empresaId, int dias, CancellationToken ct = default)
    {
        var hoy = Hoy();
        var hasta = hoy.AddDays(Math.Max(0, dias));
        var filas = await _lotes.ListarConStockAsync(empresaId, null, null, hasta, ct).ConfigureAwait(false);
        return filas
            .Select(f => new CaducidadDto(
                f.ProductoId, f.Lote, f.Caducidad,
                f.Caducidad is { } c ? c.DayNumber - hoy.DayNumber : null,
                f.Caducidad is { } cad && cad < hoy,
                f.Stock))
            .ToList();
    }

    /// <summary>
    /// Lotes con stock de un artículo ordenados por caducidad (FEFO). El primero es el que debe salir.
    /// Los ya caducados van al final, marcados: no se sirven.
    /// </summary>
    public async Task<IReadOnlyList<FefoDto>> FefoAsync(Guid empresaId, Guid productoId, Guid? almacenId, CancellationToken ct = default)
    {
        var hoy = Hoy();
        var filas = await _lotes.ListarConStockAsync(empresaId, productoId, almacenId, null, ct).ConfigureAwait(false);
        return filas
            .Select(f => new FefoDto(f.ProductoId, f.Lote, f.Caducidad, f.Stock, f.Caducidad is { } c && c < hoy))
            .OrderBy(f => f.Caducado) // estable: dentro de cada grupo se mantiene el orden por caducidad
            .ToList();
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

public sealed record MontajeComando(Guid ProductoId, decimal Cantidad, Guid AlmacenId, Guid? UbicacionId = null, string? Lote = null, DateOnly? Fecha = null);

/// <summary>
/// Monta (fabrica) unidades de un artículo compuesto: consume del almacén los componentes de su lista
/// de materiales y da entrada del artículo compuesto. Operación atómica (una sola unidad de trabajo).
/// Es el germen del futuro módulo de producción.
/// </summary>
public sealed class MontajeArticulo
{
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IConsultaComposicion _composicion;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public MontajeArticulo(IRepositorioExistencias existencias, IRepositorioMovimientos movimientos, IConsultaComposicion composicion, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _existencias = existencias; _movimientos = movimientos; _composicion = composicion; _unidad = unidad; _reloj = reloj;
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
            return Resultado.Fallo<ExistenciaDto>(Error.Validacion("montaje.no_compuesto", "El artículo no tiene lista de materiales (no es compuesto)."));
        }

        var fecha = c.Fecha ?? DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);

        // 1) Consumir los componentes del almacén (sin guardar hasta validarlos todos).
        foreach (var (componenteId, cantidadPorUnidad) in componentes)
        {
            var requerido = Math.Round(cantidadPorUnidad * c.Cantidad, 3, MidpointRounding.AwayFromZero);
            var existencia = await _existencias.ObtenerAsync(empresaId, componenteId, c.AlmacenId, null, null, ct).ConfigureAwait(false);
            if (existencia is null)
            {
                return Resultado.Fallo<ExistenciaDto>(Error.Validacion("montaje.sin_componente", "No hay stock suficiente de algún componente en el almacén."));
            }

            var dis = existencia.Disminuir(requerido);
            if (dis.EsFallo)
            {
                return Resultado.Fallo<ExistenciaDto>(dis.Error);
            }

            _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, componenteId, c.AlmacenId, null,
                TipoMovimientoInventario.Salida, -requerido, fecha, "Montaje", null, _reloj));
        }

        // 2) Producir el artículo compuesto.
        var destino = await _existencias.ObtenerAsync(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId, c.Lote, ct).ConfigureAwait(false);
        if (destino is null)
        {
            destino = Existencia.Nueva(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId, c.Lote);
            _existencias.Agregar(destino);
        }

        destino.Aumentar(c.Cantidad);
        _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, c.ProductoId, c.AlmacenId, c.UbicacionId,
            TipoMovimientoInventario.Entrada, c.Cantidad, fecha, "Montaje", null, _reloj, c.Lote));

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(new ExistenciaDto(destino.ProductoId, destino.AlmacenId, string.Empty, destino.UbicacionId, null, destino.Cantidad, destino.Lote));
    }
}

// ---------------------------------------------------------------------------- Ubicación por defecto
public sealed class UbicacionesPorDefecto
{
    private readonly IRepositorioUbicacionesDefecto _repo;
    private readonly IUnidadDeTrabajoInventario _unidad;

    public UbicacionesPorDefecto(IRepositorioUbicacionesDefecto repo, IUnidadDeTrabajoInventario unidad) { _repo = repo; _unidad = unidad; }

    public async Task<Resultado> FijarAsync(Guid empresaId, UbicacionDefectoComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        var existente = await _repo.ObtenerAsync(empresaId, c.ProductoId, c.AlmacenId, c.ProveedorId, ct).ConfigureAwait(false);
        if (existente is null)
        {
            _repo.Agregar(new UbicacionDefecto(empresaId, c.ProductoId, c.AlmacenId, c.ProveedorId, c.UbicacionId));
        }
        else
        {
            existente.CambiarUbicacion(c.UbicacionId);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    public Task<IReadOnlyList<UbicacionDefectoDto>> ListarAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) => _repo.ListarPorProductoAsync(empresaId, productoId, ct);

    /// <summary>Resuelve la ubicación por defecto: primero la regla del proveedor y, si no, la general del almacén.</summary>
    public async Task<Guid?> ResolverAsync(Guid empresaId, Guid productoId, Guid almacenId, Guid? proveedorId, CancellationToken ct = default)
    {
        if (proveedorId is not null)
        {
            var especifica = await _repo.ObtenerAsync(empresaId, productoId, almacenId, proveedorId, ct).ConfigureAwait(false);
            if (especifica is not null)
            {
                return especifica.UbicacionId;
            }
        }

        var general = await _repo.ObtenerAsync(empresaId, productoId, almacenId, null, ct).ConfigureAwait(false);
        return general?.UbicacionId;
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
    private readonly IRepositorioLotes _lotes;
    private readonly IRepositorioPartidas _partidas;
    private readonly IRepositorioClasificaciones _clasificaciones;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public ClasificarPartida(IRepositorioExistencias existencias, IRepositorioMovimientos movimientos, IRepositorioLotes lotes,
        IRepositorioPartidas partidas, IRepositorioClasificaciones clasificaciones, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _existencias = existencias; _movimientos = movimientos; _lotes = lotes;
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

        var fecha = c.Fecha ?? DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);
        var clasificacion = Clasificacion.Crear(empresaId, c.PartidaId, c.ProductoOrigenId, c.AlmacenId, c.CantidadOrigen, fecha, c.Salidas, _reloj);
        if (clasificacion.EsFallo)
        {
            return Resultado.Fallo<ClasificacionDto>(clasificacion.Error);
        }

        // 1) Consumir la materia bruta del origen.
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
            TipoMovimientoInventario.Salida, -c.CantidadOrigen, fecha, "Clasificación", partida.Codigo, _reloj, c.LoteOrigen));

        // 2) Dar de alta cada categoría comercial, enlazada a la partida (trazabilidad).
        foreach (var s in c.Salidas)
        {
            var almacenDestino = s.AlmacenDestinoId ?? c.AlmacenId;
            var lote = string.IsNullOrWhiteSpace(s.LoteDestino) ? partida.Codigo : s.LoteDestino.Trim();

            var destino = await _existencias.ObtenerAsync(empresaId, s.ProductoDestinoId, almacenDestino, null, lote, ct).ConfigureAwait(false);
            if (destino is null)
            {
                destino = Existencia.Nueva(empresaId, s.ProductoDestinoId, almacenDestino, null, lote);
                _existencias.Agregar(destino);
            }

            destino.Aumentar(s.Cantidad);
            _movimientos.Agregar(MovimientoInventario.Registrar(empresaId, s.ProductoDestinoId, almacenDestino, null,
                TipoMovimientoInventario.Entrada, s.Cantidad, fecha, "Clasificación" + (s.Categoria is null ? null : " · " + s.Categoria), partida.Codigo, _reloj, lote));

            var fichaLote = await _lotes.ObtenerAsync(empresaId, s.ProductoDestinoId, lote, ct).ConfigureAwait(false);
            if (fichaLote is null)
            {
                _lotes.Agregar(Lote.Nuevo(empresaId, s.ProductoDestinoId, lote, null, $"Clasificación partida {partida.Codigo}", fecha, _reloj, c.PartidaId));
            }
            else
            {
                fichaLote.Completar(null, $"Clasificación partida {partida.Codigo}", c.PartidaId);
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

    private DateOnly Hoy() => DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);

    public async Task<Resultado<RecuentoDto>> AbrirAsync(Guid empresaId, AbrirRecuentoComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        var almacen = await _almacenes.ObtenerAsync(c.AlmacenId, ct).ConfigureAwait(false);
        if (almacen is null || almacen.EmpresaId != empresaId)
        {
            return Resultado.Fallo<RecuentoDto>(Error.NoEncontrado("almacen.no_encontrado", "El almacén no existe."));
        }

        var existencias = await _existencias.ListarPorAlmacenAsync(empresaId, c.AlmacenId, ct).ConfigureAwait(false);
        var fotos = existencias
            .Where(e => c.IncluirSinStock || e.Cantidad != 0m)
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
                TipoMovimientoInventario.Ajuste, diferencia, Hoy(), "Recuento", referencia, _reloj, linea.Lote));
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

// ============================================================================ Picking por ubicación (FEFO)
public sealed record LineaPickingDto(Guid? UbicacionId, string? UbicacionCodigo, string? Lote, DateOnly? Caducidad, decimal Cantidad);

/// <param name="Caducado">Stock del almacén en lotes caducados: el plan no lo usa.</param>
public sealed record PickingPlanDto(Guid ProductoId, Guid AlmacenId, decimal Solicitado, decimal Asignado, decimal Falta,
    bool Ejecutado, IReadOnlyList<LineaPickingDto> Lineas, decimal Caducado = 0m);

public sealed record PickingComando(Guid ProductoId, Guid AlmacenId, decimal Cantidad, string? Referencia = null);

/// <summary>
/// Planifica y ejecuta el picking de un artículo en un almacén siguiendo FEFO (sale antes lo que antes
/// caduca). Dice de qué ubicación y lote coger cada unidad, repartiendo la cantidad pedida entre las
/// existencias disponibles por orden de caducidad (y luego de ubicación). Evita que el operario busque
/// a mano y que salga mercancía nueva dejando caducar la vieja.
/// </summary>
public sealed class PlanificacionPicking
{
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioLotes _lotes;
    private readonly IRepositorioMovimientos _movimientos;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public PlanificacionPicking(IRepositorioExistencias existencias, IRepositorioLotes lotes, IRepositorioMovimientos movimientos,
        IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _existencias = existencias; _lotes = lotes; _movimientos = movimientos; _unidad = unidad; _reloj = reloj;
    }

    private DateOnly Hoy() => DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);

    /// <summary>Calcula el plan de picking (sin tocar el stock).</summary>
    public async Task<Resultado<PickingPlanDto>> PlanificarAsync(Guid empresaId, Guid productoId, Guid almacenId, decimal cantidad, CancellationToken ct = default)
    {
        if (cantidad <= 0m)
        {
            return Resultado.Fallo<PickingPlanDto>(Error.Validacion("picking.cantidad_invalida", "La cantidad a preparar debe ser mayor que cero."));
        }

        var (lineas, caducado) = await ConstruirAsync(empresaId, productoId, almacenId, cantidad, ct).ConfigureAwait(false);
        var asignado = Math.Round(lineas.Sum(l => l.Cantidad), 3, MidpointRounding.AwayFromZero);
        var falta = Math.Round(Math.Max(0m, cantidad - asignado), 3, MidpointRounding.AwayFromZero);
        return Resultado.Ok(new PickingPlanDto(productoId, almacenId, cantidad, asignado, falta, false, lineas, caducado));
    }

    /// <summary>Ejecuta el picking: genera la salida de stock de cada ubicación/lote del plan.</summary>
    public async Task<Resultado<PickingPlanDto>> EjecutarAsync(Guid empresaId, PickingComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (c.Cantidad <= 0m)
        {
            return Resultado.Fallo<PickingPlanDto>(Error.Validacion("picking.cantidad_invalida", "La cantidad a preparar debe ser mayor que cero."));
        }

        var (lineas, caducado) = await ConstruirAsync(empresaId, c.ProductoId, c.AlmacenId, c.Cantidad, ct).ConfigureAwait(false);
        var asignado = Math.Round(lineas.Sum(l => l.Cantidad), 3, MidpointRounding.AwayFromZero);
        if (asignado < c.Cantidad)
        {
            var nota = caducado > 0m ? $" (más {caducado} en lotes caducados, que no se sirven)" : "";
            return Resultado.Fallo<PickingPlanDto>(Error.Validacion("picking.stock_insuficiente",
                $"No hay stock suficiente: se piden {c.Cantidad} y solo hay {asignado} disponibles en el almacén{nota}."));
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
        return Resultado.Ok(new PickingPlanDto(c.ProductoId, c.AlmacenId, c.Cantidad, asignado, 0m, true, lineas, caducado));
    }

    private async Task<(IReadOnlyList<LineaPickingDto> Lineas, decimal Caducado)> ConstruirAsync(Guid empresaId, Guid productoId, Guid almacenId, decimal cantidad, CancellationToken ct)
    {
        var existencias = (await _existencias.ListarPorProductoAsync(empresaId, productoId, ct).ConfigureAwait(false))
            .Where(e => e.AlmacenId == almacenId && e.Cantidad > 0m)
            .ToList();

        // Caducidad por lote (para ordenar FEFO), desde la ficha maestra del lote.
        var caducidades = await _lotes.CaducidadesAsync(empresaId, productoId, ct).ConfigureAwait(false);
        DateOnly? CaducidadDe(string? lote) => lote is not null && caducidades.TryGetValue(lote, out var cad) ? cad : null;

        // Los lotes caducados hoy no se preparan: se informan aparte.
        var hoy = Hoy();
        var huecos = existencias.Select(e => new HuecoStock(e.AlmacenId, e.UbicacionId, e.UbicacionCodigo, e.Lote, CaducidadDe(e.Lote), e.Cantidad)).ToList();
        var lineas = ReglaFefo.Repartir(huecos, cantidad, almacenId, hoy)
            .Select(t => new LineaPickingDto(t.Hueco.UbicacionId, t.Hueco.UbicacionCodigo, t.Hueco.Lote, t.Hueco.Caducidad, t.Cantidad))
            .ToList();

        return (lineas, ReglaFefo.CantidadCaducada(huecos, hoy));
    }
}
