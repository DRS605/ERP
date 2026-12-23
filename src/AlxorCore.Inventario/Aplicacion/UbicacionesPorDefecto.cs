using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Inventario.Aplicacion;

/// <param name="FamiliaId">La familia que la pone. Null si es del artículo.</param>
public sealed record UbicacionDefectoDto(Guid Id, Guid? ProductoId, Guid AlmacenId, string AlmacenNombre, Guid? ProveedorId, Guid UbicacionId, string UbicacionCodigo,
    Guid? FamiliaId = null, string? UbicacionNombre = null);

/// <summary>Las ubicaciones por defecto de un artículo o una familia.</summary>
/// <param name="Heredadas">Las de sus familias de encima que se le aplican, porque no tiene una suya que mande más.</param>
public sealed record UbicacionesDefectoDto(IReadOnlyList<UbicacionDefectoDto> Propias, IReadOnlyList<UbicacionDefectoDto> Heredadas);

/// <param name="ProveedorId">Solo para lo que sirve ese proveedor. Null = venga de quien venga.</param>
public sealed record ReglaUbicacion(Guid AlmacenId, Guid UbicacionId, Guid? ProveedorId = null);

public sealed record UbicacionDefectoComando(Guid ProductoId, Guid AlmacenId, Guid UbicacionId, Guid? ProveedorId = null);

public interface IRepositorioUbicacionesDefecto
{
    void Agregar(UbicacionDefecto regla);

    void Quitar(UbicacionDefecto regla);

    /// <summary>Las reglas propias de un artículo o de una familia, para cambiarlas.</summary>
    Task<IReadOnlyList<UbicacionDefecto>> CargarAsync(Guid empresaId, Guid? productoId, Guid? familiaId, CancellationToken ct = default);

    /// <summary>Las de un almacén que pueden tocarle a un artículo: las suyas y las de cualquier familia.</summary>
    Task<IReadOnlyList<UbicacionDefecto>> DeAlmacenAsync(Guid empresaId, Guid almacenId, Guid productoId, CancellationToken ct = default);

    /// <summary>Las reglas de un artículo (si se indica) y de unas familias, con los nombres de su almacén y su ubicación.</summary>
    Task<IReadOnlyList<UbicacionDefectoDto>> ListarAsync(Guid empresaId, Guid? productoId, IReadOnlyCollection<Guid> familiaIds, CancellationToken ct = default);
}

/// <summary>Resuelve en qué ubicación se guarda lo que entra sin decir dónde.</summary>
public sealed class UbicacionHabitual
{
    private readonly IRepositorioUbicacionesDefecto _reglas;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly LugaresStock _lugares;

    public UbicacionHabitual(IRepositorioUbicacionesDefecto reglas, IConsultaArticulosInventario articulos, LugaresStock lugares)
    {
        _reglas = reglas;
        _articulos = articulos;
        _lugares = lugares;
    }

    /// <summary>La del artículo o la de su familia y, si no tienen o está bloqueada o de baja, la de entrada del almacén.</summary>
    /// <returns>Null si no hay ninguna.</returns>
    public async Task<Guid?> ResolverAsync(Guid empresaId, Guid productoId, Guid almacenId, Guid? proveedorId = null, CancellationToken ct = default)
    {
        var reglas = await _reglas.DeAlmacenAsync(empresaId, almacenId, productoId, ct).ConfigureAwait(false);
        if (reglas.Count > 0)
        {
            var enUso = await _lugares.EnUsoAsync(reglas.Select(r => r.UbicacionId).Distinct().ToList(), ct).ConfigureAwait(false);
            reglas = reglas.Where(r => enUso.Contains(r.UbicacionId)).ToList();
        }

        var familias = reglas.Any(r => r.FamiliaId is not null) ? await _articulos.FamiliasDeArticuloAsync(productoId, ct).ConfigureAwait(false) : [];
        return UbicacionDefecto.Elegir(reglas, productoId, familias, proveedorId)?.UbicacionId ?? await _lugares.EntradaDeAsync(almacenId, ct).ConfigureAwait(false);
    }
}

/// <summary>Las ubicaciones por defecto de artículos y familias, en la empresa activa.</summary>
public sealed class UbicacionesPorDefecto
{
    private readonly IRepositorioUbicacionesDefecto _reglas;
    private readonly IRepositorioAlmacenes _almacenes;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly IUnidadDeTrabajoInventario _unidad;

    public UbicacionesPorDefecto(IRepositorioUbicacionesDefecto reglas, IRepositorioAlmacenes almacenes, IConsultaArticulosInventario articulos, IUnidadDeTrabajoInventario unidad)
    {
        _reglas = reglas;
        _almacenes = almacenes;
        _articulos = articulos;
        _unidad = unidad;
    }

    public async Task<UbicacionesDefectoDto> DeArticuloAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) =>
        await ConHeredadasAsync(empresaId, productoId, null, await _articulos.FamiliasDeArticuloAsync(productoId, ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    public async Task<UbicacionesDefectoDto> DeFamiliaAsync(Guid empresaId, Guid familiaId, CancellationToken ct = default) =>
        await ConHeredadasAsync(empresaId, null, familiaId, await _articulos.FamiliasDesdeAsync(familiaId, ct).ConfigureAwait(false), ct).ConfigureAwait(false);

    /// <summary>Deja como ubicaciones del artículo exactamente las indicadas.</summary>
    public async Task<Resultado<UbicacionesDefectoDto>> GuardarDeArticuloAsync(Guid empresaId, Guid productoId, IReadOnlyList<ReglaUbicacion> reglas, CancellationToken ct = default)
    {
        if (!(await _articulos.PorIdsAsync([productoId], ct).ConfigureAwait(false)).ContainsKey(productoId))
        {
            return Resultado.Fallo<UbicacionesDefectoDto>(Error.NoEncontrado("producto.no_encontrado", "El artículo no existe."));
        }

        var guardadas = await GuardarAsync(empresaId, productoId, null, reglas, ct).ConfigureAwait(false);
        return guardadas.EsFallo ? Resultado.Fallo<UbicacionesDefectoDto>(guardadas.Error) : Resultado.Ok(await DeArticuloAsync(empresaId, productoId, ct).ConfigureAwait(false));
    }

    /// <summary>Deja como ubicaciones de la familia exactamente las indicadas.</summary>
    public async Task<Resultado<UbicacionesDefectoDto>> GuardarDeFamiliaAsync(Guid empresaId, Guid familiaId, IReadOnlyList<ReglaUbicacion> reglas, CancellationToken ct = default)
    {
        if ((await _articulos.FamiliasDesdeAsync(familiaId, ct).ConfigureAwait(false)).Count == 0)
        {
            return Resultado.Fallo<UbicacionesDefectoDto>(Error.NoEncontrado("familia.no_encontrada", "La familia no existe."));
        }

        var guardadas = await GuardarAsync(empresaId, null, familiaId, reglas, ct).ConfigureAwait(false);
        return guardadas.EsFallo ? Resultado.Fallo<UbicacionesDefectoDto>(guardadas.Error) : Resultado.Ok(await DeFamiliaAsync(empresaId, familiaId, ct).ConfigureAwait(false));
    }

    /// <summary>Pone o cambia una sola de las ubicaciones de un artículo, sin tocar las demás.</summary>
    public async Task<Resultado> FijarAsync(Guid empresaId, UbicacionDefectoComando c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        var suyas = await _reglas.CargarAsync(empresaId, c.ProductoId, null, ct).ConfigureAwait(false);
        var otras = suyas.Where(r => !(r.AlmacenId == c.AlmacenId && r.ProveedorId == c.ProveedorId)).Select(r => new ReglaUbicacion(r.AlmacenId, r.UbicacionId, r.ProveedorId));
        return await GuardarAsync(empresaId, c.ProductoId, null, [.. otras, new ReglaUbicacion(c.AlmacenId, c.UbicacionId, c.ProveedorId)], ct).ConfigureAwait(false);
    }

    public Task<IReadOnlyList<UbicacionDefectoDto>> ListarAsync(Guid empresaId, Guid productoId, CancellationToken ct = default) =>
        _reglas.ListarAsync(empresaId, productoId, [], ct);

    private async Task<Resultado> GuardarAsync(Guid empresaId, Guid? productoId, Guid? familiaId, IReadOnlyList<ReglaUbicacion> reglas, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(reglas);
        var almacenes = (await _almacenes.ListarAsync(ct).ConfigureAwait(false)).ToDictionary(a => a.Id);
        var ubicaciones = (await _almacenes.ListarUbicacionesAsync(null, ct).ConfigureAwait(false)).ToDictionary(u => u.Id);
        foreach (var r in reglas)
        {
            if (!almacenes.TryGetValue(r.AlmacenId, out var almacen))
            {
                return Resultado.Fallo(Error.NoEncontrado("almacen.no_encontrado", "No se encontró el almacén."));
            }

            if (!ubicaciones.TryGetValue(r.UbicacionId, out var ubicacion) || ubicacion.AlmacenId != r.AlmacenId)
            {
                return Resultado.Fallo(Error.Validacion("ubicacion_defecto.otro_almacen", $"La ubicación{(ubicacion is null ? string.Empty : $" {ubicacion.Codigo}")} no es del almacén {almacen.Nombre}."));
            }
        }

        if (reglas.GroupBy(r => (r.AlmacenId, r.ProveedorId)).FirstOrDefault(g => g.Skip(1).Any()) is { } repetida)
        {
            return Resultado.Fallo(Error.Validacion("ubicacion_defecto.repetida",
                $"Hay dos ubicaciones para el almacén {almacenes[repetida.Key.AlmacenId].Nombre}{(repetida.Key.ProveedorId is null ? string.Empty : " y el mismo proveedor")}: deja solo una."));
        }

        var suyas = (await _reglas.CargarAsync(empresaId, productoId, familiaId, ct).ConfigureAwait(false)).ToDictionary(r => (r.AlmacenId, r.ProveedorId));
        foreach (var r in reglas)
        {
            if (suyas.Remove((r.AlmacenId, r.ProveedorId), out var existente))
            {
                existente.CambiarUbicacion(r.UbicacionId);
            }
            else
            {
                _reglas.Agregar(productoId is { } p
                    ? UbicacionDefecto.DeArticulo(empresaId, p, r.AlmacenId, r.ProveedorId, r.UbicacionId)
                    : UbicacionDefecto.DeFamilia(empresaId, familiaId!.Value, r.AlmacenId, r.ProveedorId, r.UbicacionId));
            }
        }

        foreach (var sobra in suyas.Values)
        {
            _reglas.Quitar(sobra);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    private async Task<UbicacionesDefectoDto> ConHeredadasAsync(Guid empresaId, Guid? productoId, Guid? familiaId, IReadOnlyList<Guid> familias, CancellationToken ct)
    {
        var todas = await _reglas.ListarAsync(empresaId, productoId, familias, ct).ConfigureAwait(false);
        var propias = todas.Where(r => familiaId is { } f ? r.FamiliaId == f : r.FamiliaId is null).ToList();

        // De abajo arriba: una regla general tapa todas las del almacén que hay por encima; una de un proveedor, solo las suyas.
        var tapadas = propias.Select(r => (r.AlmacenId, r.ProveedorId)).ToHashSet();
        var heredadas = new List<UbicacionDefectoDto>();
        foreach (var familia in familias.Where(f => f != familiaId))
        {
            var suyas = todas.Where(r => r.FamiliaId == familia && !tapadas.Contains((r.AlmacenId, null)) && !tapadas.Contains((r.AlmacenId, r.ProveedorId))).ToList();
            heredadas.AddRange(suyas);
            tapadas.UnionWith(suyas.Select(r => (r.AlmacenId, r.ProveedorId)));
        }

        return new UbicacionesDefectoDto(propias, heredadas);
    }
}
