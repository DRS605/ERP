using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Una tarifa de venta.</summary>
/// <param name="NumeroLineas">Líneas de precio que tiene: de artículos, de familias y la de todos.</param>
/// <param name="EmpresaId">La única empresa del grupo que la usa. Null = todas.</param>
public sealed record TarifaDto(Guid Id, string Nombre, string? Codigo, string? Descripcion, bool EsDefecto, DateOnly? FechaInicio, DateOnly? FechaFin, string Divisa, bool PreciosConIva,
    bool PermiteCambiarPrecio, Guid? EmpresaId, bool Activa, int NumeroLineas, int Articulos, int Familias, DateTimeOffset CreadoEn, DateTimeOffset ActualizadoEn)
{
    public static TarifaDto Desde(Tarifa t, NumeroLineas lineas)
    {
        ArgumentNullException.ThrowIfNull(t);
        return new TarifaDto(t.Id, t.Nombre, t.Codigo, t.Descripcion, t.EsDefecto, t.FechaInicio, t.FechaFin, t.Divisa, t.PreciosConIva, t.PermiteCambiarPrecio, t.EmpresaId, t.Activa,
            lineas.Total, lineas.Articulos, lineas.Familias, t.CreadoEn, t.ActualizadoEn);
    }
}

/// <summary>Cuántas líneas de precio tiene una tarifa, y cuántas son de un artículo o de una familia.</summary>
public readonly record struct NumeroLineas(int Total, int Articulos, int Familias);

/// <summary>Datos para crear o editar una tarifa. Los que van a null al editar se quedan como estaban, salvo código, fechas, descripción y empresa.</summary>
public sealed record DatosTarifa(string? Nombre, string? Codigo = null, bool EsDefecto = false, DateOnly? FechaInicio = null, DateOnly? FechaFin = null, bool Activa = true, string? Descripcion = null,
    string? Divisa = null, bool? PreciosConIva = null, bool? PermiteCambiarPrecio = null, Guid? EmpresaId = null);

/// <summary>Nombre y código de la tarifa que sale de copiar otra.</summary>
public sealed record CopiarTarifaComando(string? Nombre, string? Codigo = null);

/// <summary>Repositorio de tarifas, de sus líneas de precio y de su histórico.</summary>
public interface IRepositorioTarifas
{
    Task<Tarifa?> ObtenerPorIdAsync(Guid id, CancellationToken ct = default);

    /// <summary>Todas las del grupo, sin los precios especiales de clientes y de tipos de cliente.</summary>
    Task<IReadOnlyList<Tarifa>> ListarAsync(CancellationToken ct = default);

    /// <summary>Todas las que ve la empresa, también los precios especiales, solo para leerlas.</summary>
    Task<IReadOnlyList<Tarifa>> TodasAsync(CancellationToken ct = default);

    /// <summary>Los precios especiales de un cliente y los de un tipo de cliente que ve la empresa.</summary>
    Task<IReadOnlyList<Tarifa>> EspecialesAsync(Guid? clienteId, Guid? tipoClienteId, CancellationToken ct = default);

    /// <summary>Los precios especiales con esos identificadores, solo para leerlos. Los que son tarifas no salen.</summary>
    Task<IReadOnlyList<Tarifa>> EspecialesPorIdAsync(IReadOnlyCollection<Guid> ids, CancellationToken ct = default);

    void Agregar(Tarifa tarifa);

    /// <summary>La elimina con sus líneas y su histórico.</summary>
    void Eliminar(Tarifa tarifa);

    /// <summary>Las líneas que tiene cada tarifa. Las que no tienen ninguna no salen.</summary>
    Task<IReadOnlyDictionary<Guid, NumeroLineas>> ContarLineasAsync(CancellationToken ct = default);

    /// <summary>Todas las líneas de una tarifa, solo para leerlas.</summary>
    Task<IReadOnlyList<LineaPrecioVenta>> LineasAsync(Guid tarifaId, CancellationToken ct = default);

    /// <summary>
    /// Las líneas de esas tarifas que le pueden tocar a unos artículos —las suyas, las de familias y las de todos—, solo para
    /// leerlas. <paramref name="productoIds"/> null = todas.
    /// </summary>
    Task<IReadOnlyList<LineaPrecioVenta>> LineasParaAsync(IReadOnlyCollection<Guid> tarifaIds, IReadOnlyCollection<Guid>? productoIds, CancellationToken ct = default);

    /// <summary>Todas las líneas de una tarifa, para cambiarlas.</summary>
    Task<IReadOnlyList<LineaPrecioVenta>> LineasParaCambiarAsync(Guid tarifaId, CancellationToken ct = default);

    /// <summary>La línea de un artículo, de una familia o, sin decir ninguno, la de todos, para cambiarla.</summary>
    Task<LineaPrecioVenta?> LineaAsync(Guid tarifaId, Guid? productoId, Guid? familiaId, CancellationToken ct = default);

    Task<LineaPrecioVenta?> LineaPorIdAsync(Guid lineaId, CancellationToken ct = default);

    /// <summary>Las líneas de precios especiales de esos artículos, de esas familias y de todos los artículos, solo para leerlas.</summary>
    Task<IReadOnlyList<LineaPrecioVenta>> LineasEspecialesAsync(IReadOnlyCollection<Guid> productoIds, IReadOnlyCollection<Guid> familiaIds, CancellationToken ct = default);

    /// <summary>Las líneas de esos artículos en todas las tarifas, para cambiarlas.</summary>
    Task<IReadOnlyList<LineaPrecioVenta>> LineasDeArticulosAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default);

    void AgregarLinea(LineaPrecioVenta linea);

    void EliminarLinea(LineaPrecioVenta linea);

    void Registrar(IEnumerable<CambioPrecioVenta> cambios);

    /// <summary>Los cambios de precio de esas tarifas, del último al primero, y cuántos hay en total.</summary>
    Task<(IReadOnlyList<CambioPrecioVenta> Cambios, int Total)> HistoricoAsync(IReadOnlyCollection<Guid> tarifaIds, FiltroHistoricoTarifa filtro, CancellationToken ct = default);
}

/// <summary>Qué cambios de precio se piden. Las fechas son las del cambio.</summary>
public sealed record FiltroHistoricoTarifa(Guid? ProductoId = null, Guid? FamiliaId = null, DateOnly? Desde = null, DateOnly? Hasta = null, int Limite = 200)
{
    /// <summary>Más cambios no se leen de una vez.</summary>
    public const int LimiteMaximo = 10_000;
}

/// <summary>Las tarifas de venta del grupo: alta, cambios, copia y eliminación.</summary>
public sealed class MaestroTarifas
{
    private readonly IRepositorioTarifas _tarifas;
    private readonly IComprobadorUso _uso;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public MaestroTarifas(IRepositorioTarifas tarifas, IComprobadorUso uso, IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _tarifas = tarifas;
        _uso = uso;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>Las tarifas que usa una empresa: las del grupo y las suyas.</summary>
    public async Task<IReadOnlyList<TarifaDto>> ListarAsync(Guid empresaId, bool soloActivas = false, CancellationToken ct = default)
    {
        var lineas = await _tarifas.ContarLineasAsync(ct).ConfigureAwait(false);
        return (await _tarifas.ListarAsync(ct).ConfigureAwait(false))
            .Where(t => t.LaUsa(empresaId) && (t.Activa || !soloActivas))
            .OrderBy(t => t.Nombre, StringComparer.OrdinalIgnoreCase)
            .Select(t => TarifaDto.Desde(t, lineas.GetValueOrDefault(t.Id)))
            .ToList();
    }

    public async Task<Resultado<TarifaDto>> ObtenerAsync(Guid id, CancellationToken ct = default) =>
        await _tarifas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is { EsEspecial: false } t ? Resultado.Ok(await VistaAsync(t, ct).ConfigureAwait(false)) : NoExiste();

    public async Task<Resultado<TarifaDto>> CrearAsync(Guid grupoId, Guid empresaId, DatosTarifa datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var nueva = Tarifa.Crear(grupoId, Ficha(datos, null), _reloj);
        if (nueva.EsFallo)
        {
            return Resultado.Fallo<TarifaDto>(nueva.Error);
        }

        if (await ComprobarAsync(nueva.Valor, empresaId, ct).ConfigureAwait(false) is { } error)
        {
            return Resultado.Fallo<TarifaDto>(error);
        }

        if (!datos.Activa)
        {
            nueva.Valor.Actualizar(Ficha(datos, null), activa: false, _reloj);
        }

        _tarifas.Agregar(nueva.Valor);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(TarifaDto.Desde(nueva.Valor, default));
    }

    public async Task<Resultado<TarifaDto>> ActualizarAsync(Guid id, Guid empresaId, DatosTarifa datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (await _tarifas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { EsEspecial: false } tarifa)
        {
            return NoExiste();
        }

        var empresaAnterior = tarifa.EmpresaId;
        var r = tarifa.Actualizar(Ficha(datos, tarifa), datos.Activa, _reloj);
        if (r.EsFallo)
        {
            return Resultado.Fallo<TarifaDto>(r.Error);
        }

        if (await ComprobarAsync(tarifa, empresaAnterior == tarifa.EmpresaId ? null : empresaId, ct).ConfigureAwait(false) is { } error)
        {
            return Resultado.Fallo<TarifaDto>(error);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(tarifa, ct).ConfigureAwait(false));
    }

    /// <summary>La elimina con sus precios, si ningún cliente la tiene.</summary>
    public async Task<Resultado> EliminarAsync(Guid id, CancellationToken ct = default)
    {
        if (await _tarifas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { EsEspecial: false } tarifa)
        {
            return Resultado.Fallo(NoExiste().Error);
        }

        if (await _uso.BuscarUsoAsync(TiposRegistro.Tarifa, id, ct).ConfigureAwait(false) is { } uso)
        {
            return Resultado.Fallo(Error.Conflicto("tarifa" + Bajas.SufijoEnUso,
                $"No se puede eliminar la tarifa «{tarifa.Nombre}» porque la tienen {uso}. Pásalos antes a otra o desactívala: deja de aplicarse y se conservan sus precios."));
        }

        _tarifas.Eliminar(tarifa);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Una tarifa nueva con los mismos datos y los precios que aún valen de otra. No es la de por defecto.</summary>
    public async Task<Resultado<TarifaDto>> CopiarAsync(Guid id, CopiarTarifaComando comando, AutorCambio autor, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        ArgumentNullException.ThrowIfNull(autor);
        if (await _tarifas.ObtenerPorIdAsync(id, ct).ConfigureAwait(false) is not { EsEspecial: false } origen)
        {
            return NoExiste();
        }

        var copia = Tarifa.Crear(origen.GrupoId, new FichaTarifa(comando.Nombre, comando.Codigo, false, origen.FechaInicio, origen.FechaFin, origen.Descripcion, origen.Divisa, origen.PreciosConIva,
            origen.PermiteCambiarPrecio, origen.EmpresaId), _reloj);
        if (copia.EsFallo)
        {
            return Resultado.Fallo<TarifaDto>(copia.Error);
        }

        if (await ComprobarAsync(copia.Valor, null, ct).ConfigureAwait(false) is { } error)
        {
            return Resultado.Fallo<TarifaDto>(error);
        }

        _tarifas.Agregar(copia.Valor);
        var hoy = DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);
        var lineas = (await _tarifas.LineasAsync(id, ct).ConfigureAwait(false)).Select(l => l.ParaTarifa(copia.Valor, hoy, _reloj)).OfType<LineaPrecioVenta>().ToList();
        foreach (var linea in lineas)
        {
            _tarifas.AgregarLinea(linea);
            _tarifas.Registrar(CambioPrecioVenta.Entre(linea, FotoPrecios.Vacia, FotoPrecios.De(linea), ProcesoPrecio.Copia, autor, _reloj.AhoraUtc));
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(TarifaDto.Desde(copia.Valor,
            new NumeroLineas(lineas.Count, lineas.Count(l => l.Ambito == AmbitoPrecio.Articulo), lineas.Count(l => l.Ambito == AmbitoPrecio.Familia))));
    }

    // El nombre y el código no se repiten; la de por defecto es una por empresa y otra del grupo. Con empresaActual, la única
    // empresa que se puede poner es esa: las demás no se ven desde aquí.
    private async Task<Error?> ComprobarAsync(Tarifa tarifa, Guid? empresaActual, CancellationToken ct)
    {
        if (empresaActual is { } actual && tarifa.EmpresaId is { } suya && suya != actual)
        {
            return Error.Validacion("tarifa.otra_empresa", "Una tarifa solo se puede limitar a la empresa en la que estás.");
        }

        var otras = (await _tarifas.ListarAsync(ct).ConfigureAwait(false)).Where(t => t.Id != tarifa.Id).ToList();
        if (otras.Exists(t => string.Equals(t.Nombre, tarifa.Nombre, StringComparison.OrdinalIgnoreCase)))
        {
            return Error.Validacion("tarifa.nombre_duplicado", $"Ya existe una tarifa «{tarifa.Nombre}».");
        }

        if (tarifa.Codigo is not null && otras.Exists(t => t.Codigo == tarifa.Codigo))
        {
            return Error.Validacion("tarifa.codigo_duplicado", $"Ya existe una tarifa con el código «{tarifa.Codigo}».");
        }

        if (tarifa.EsDefecto)
        {
            foreach (var otra in otras.Where(t => t.EsDefecto && t.EmpresaId == tarifa.EmpresaId))
            {
                otra.DejarDeSerDefecto(_reloj);
            }
        }

        return null;
    }

    private static FichaTarifa Ficha(DatosTarifa d, Tarifa? actual) => new(d.Nombre, d.Codigo, d.EsDefecto, d.FechaInicio, d.FechaFin, d.Descripcion, d.Divisa ?? actual?.Divisa,
        d.PreciosConIva ?? actual?.PreciosConIva ?? false, d.PermiteCambiarPrecio ?? actual?.PermiteCambiarPrecio ?? true, d.EmpresaId);

    private async Task<TarifaDto> VistaAsync(Tarifa t, CancellationToken ct) => TarifaDto.Desde(t, (await _tarifas.ContarLineasAsync(ct).ConfigureAwait(false)).GetValueOrDefault(t.Id));

    private static Resultado<TarifaDto> NoExiste() => Resultado.Fallo<TarifaDto>(Error.NoEncontrado("tarifa.no_encontrada", "La tarifa no existe."));
}
