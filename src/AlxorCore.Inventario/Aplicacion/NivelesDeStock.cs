using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>Un nivel de stock de un artículo. Los datos, como en <see cref="DatosNivelStock"/>.</summary>
public sealed record NivelStockDto(
    Guid Id, Guid ProductoId, Guid? AlmacenId, string? AlmacenNombre, int? DesdeMes, int? HastaMes, decimal Minimo, decimal Maximo, decimal StockSeguridad, decimal? PuntoPedido,
    int? PlazoEntregaDias, decimal Multiplo, string Reponer, Guid? AlmacenOrigenId, string? AlmacenOrigenNombre, Guid? ProveedorId);

public interface IRepositorioNivelesStock
{
    void Agregar(NivelStock nivel);

    void Quitar(NivelStock nivel);

    /// <summary>Los de un artículo, para cambiarlos.</summary>
    Task<IReadOnlyList<NivelStock>> CargarAsync(Guid empresaId, Guid productoId, CancellationToken ct = default);

    /// <summary>Los de un artículo, sin seguimiento. Sin artículo, los de todos.</summary>
    Task<IReadOnlyList<NivelStock>> ListarAsync(Guid empresaId, Guid? productoId = null, CancellationToken ct = default);
}

/// <summary>Los niveles de stock de los artículos por almacén y temporada, en la empresa activa.</summary>
public sealed class NivelesDeStock
{
    private readonly IRepositorioNivelesStock _niveles;
    private readonly IRepositorioAlmacenes _almacenes;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly IUnidadDeTrabajoInventario _unidad;

    public NivelesDeStock(IRepositorioNivelesStock niveles, IRepositorioAlmacenes almacenes, IConsultaArticulosInventario articulos, IUnidadDeTrabajoInventario unidad)
    {
        _niveles = niveles;
        _almacenes = almacenes;
        _articulos = articulos;
        _unidad = unidad;
    }

    public async Task<IReadOnlyList<NivelStockDto>> DeArticuloAsync(Guid empresaId, Guid productoId, CancellationToken ct = default)
    {
        var almacenes = (await _almacenes.ListarAsync(ct).ConfigureAwait(false)).ToDictionary(a => a.Id, a => a.Nombre);
        string? Nombre(Guid? id) => id is { } a ? almacenes.GetValueOrDefault(a) : null;
        return (await _niveles.ListarAsync(empresaId, productoId, ct).ConfigureAwait(false))
            .Select(n => new NivelStockDto(n.Id, n.ProductoId, n.AlmacenId, Nombre(n.AlmacenId), n.DesdeMes, n.HastaMes, n.Minimo, n.Maximo, n.StockSeguridad, n.PuntoPedido,
                n.PlazoEntregaDias, n.Multiplo, n.Reponer.ToString(), n.AlmacenOrigenId, Nombre(n.AlmacenOrigenId), n.ProveedorId))
            .OrderBy(n => n.AlmacenId is null ? 0 : 1).ThenBy(n => n.AlmacenNombre, StringComparer.CurrentCultureIgnoreCase).ThenBy(n => n.DesdeMes ?? 0)
            .ToList();
    }

    /// <summary>Deja como niveles del artículo exactamente los indicados.</summary>
    public async Task<Resultado<IReadOnlyList<NivelStockDto>>> GuardarAsync(Guid empresaId, Guid productoId, IReadOnlyList<DatosNivelStock> datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (!(await _articulos.PorIdsAsync([productoId], ct).ConfigureAwait(false)).ContainsKey(productoId))
        {
            return Fallo(Error.NoEncontrado("producto.no_encontrado", "El artículo no existe."));
        }

        var almacenes = (await _almacenes.ListarAsync(ct).ConfigureAwait(false)).ToDictionary(a => a.Id, a => a.Nombre);
        if (datos.SelectMany(d => new[] { d.AlmacenId, d.AlmacenOrigenId }).Any(a => a is { } id && !almacenes.ContainsKey(id)))
        {
            return Fallo(Error.NoEncontrado("almacen.no_encontrado", "No se encontró el almacén."));
        }

        var nuevos = new List<NivelStock>();
        foreach (var d in datos)
        {
            var nivel = NivelStock.Crear(empresaId, productoId, d);
            if (nivel.EsFallo)
            {
                return Fallo(nivel.Error);
            }

            nuevos.Add(nivel.Valor);
        }

        var comprobados = NivelStock.Comprobar(nuevos, id => id is { } a ? almacenes[a] : "toda la empresa");
        if (comprobados.EsFallo)
        {
            return Fallo(comprobados.Error);
        }

        // El que ya estaba para ese almacén y esa temporada se cambia; así no chocan el que se va y el que entra.
        var guardados = (await _niveles.CargarAsync(empresaId, productoId, ct).ConfigureAwait(false)).ToDictionary(n => (n.AlmacenId, n.DesdeMes));
        for (var i = 0; i < datos.Count; i++)
        {
            if (guardados.Remove((datos[i].AlmacenId, datos[i].DesdeMes), out var existente))
            {
                existente.Cambiar(datos[i]);
            }
            else
            {
                _niveles.Agregar(nuevos[i]);
            }
        }

        foreach (var sobra in guardados.Values)
        {
            _niveles.Quitar(sobra);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await DeArticuloAsync(empresaId, productoId, ct).ConfigureAwait(false));
    }

    private static Resultado<IReadOnlyList<NivelStockDto>> Fallo(Error error) => Resultado.Fallo<IReadOnlyList<NivelStockDto>>(error);
}
