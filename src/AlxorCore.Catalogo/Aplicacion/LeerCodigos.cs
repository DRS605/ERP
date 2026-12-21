using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>
/// Artículo al que corresponde una lectura: en qué unidad se ha leído (la caja), cuántas unidades base son y, si era una
/// etiqueta GS1, su lote y su caducidad.
/// </summary>
/// <param name="Producto">El artículo.</param>
/// <param name="Codigo">El código que lo ha identificado.</param>
/// <param name="Unidad">Unidad a la que pertenece el código (la base si no es de otra).</param>
/// <param name="Factor">Unidades base que hay en una de esa unidad.</param>
/// <param name="Cantidad">Unidades base leídas: el factor por las que diga la etiqueta (o su peso, si el artículo va por peso).</param>
public sealed record ArticuloLeidoDto(
    ProductoDto Producto,
    string Codigo,
    string Unidad,
    decimal Factor,
    decimal Cantidad,
    string? Lote = null,
    DateOnly? Caducidad = null,
    DateOnly? ConsumoPreferente = null,
    DateOnly? Produccion = null,
    string? Serie = null,
    decimal? PesoNeto = null);

/// <summary>
/// Caso de uso: encontrar el artículo de un código leído o tecleado. Busca primero entre los códigos de barras (de la
/// unidad o de sus envases) y después el código exacto del artículo. Interpreta las etiquetas GS1.
/// </summary>
public sealed class LeerCodigoArticulo
{
    private readonly IConsultaProductos _productos;
    private readonly MaestroUnidades _unidades;
    private readonly IReloj _reloj;

    public LeerCodigoArticulo(IConsultaProductos productos, MaestroUnidades unidades, IReloj reloj)
    {
        _productos = productos;
        _unidades = unidades;
        _reloj = reloj;
    }

    /// <summary>
    /// Con <paramref name="uso"/>, el artículo tiene que poder venderse o comprarse (activo y con el uso marcado).
    /// <paramref name="actividades"/> limita los artículos visibles (null = todos).
    /// </summary>
    public async Task<Resultado<ArticuloLeidoDto>> EjecutarAsync(Guid grupoId, string? codigo, UsoArticulo? uso, IReadOnlyCollection<Guid>? actividades, CancellationToken ct = default)
    {
        var lectura = LectorCodigos.Interpretar(codigo, DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime));
        if (lectura is null)
        {
            return Fallo(Error.Validacion("producto.codigo_vacio", "Lee o escribe un código."));
        }

        if (lectura.Sscc is not null)
        {
            return Fallo(Error.Validacion("producto.codigo_sscc", $"{lectura.Sscc} es el código de un palé (SSCC), no el de un artículo."));
        }

        var producto = await _productos.PorCodigoBarrasAsync(CodigosBarras.Claves(lectura.Codigo), ct).ConfigureAwait(false)
            ?? await _productos.PorReferenciaAsync(lectura.Codigo, ct).ConfigureAwait(false);
        if (producto is null || (actividades is not null && producto.ActividadNegocioId is { } a && !actividades.Contains(a)))
        {
            return Fallo(Error.NoEncontrado("producto.codigo_no_encontrado", $"Ningún artículo tiene el código «{lectura.Codigo}»."));
        }

        if (uso switch { UsoArticulo.Venta => ArticuloEnDocumento.ParaVender(producto), UsoArticulo.Compra => ArticuloEnDocumento.ParaComprar(producto), _ => null } is { } error)
        {
            return Fallo(error);
        }

        var claves = CodigosBarras.Claves(lectura.Codigo);
        var leido = producto.CodigosBarras?.FirstOrDefault(c => CodigosBarras.Claves(c.Codigo).Any(claves.Contains));
        var factor = leido?.Factor ?? 1m;
        var cantidad = factor * (lectura.Cantidad ?? 1m);
        if (lectura.PesoNeto is { } peso)
        {
            // Una etiqueta con peso de un artículo que va por peso: la cantidad es ese peso en su unidad.
            var unidades = await _unidades.UnidadesAsync(grupoId, ct).ConfigureAwait(false);
            if (UnidadMedida.Buscar(unidades, producto.Unidad) is { Magnitud: MagnitudUnidad.Peso, Equivalencia: { } kilos })
            {
                cantidad = peso / kilos;
            }
        }

        return Resultado.Ok(new ArticuloLeidoDto(producto, lectura.Codigo, leido?.Unidad ?? producto.Unidad, factor,
            Math.Round(cantidad, 3, MidpointRounding.AwayFromZero), lectura.Lote, lectura.Caducidad, lectura.ConsumoPreferente, lectura.Produccion, lectura.Serie, lectura.PesoNeto));
    }

    private static Resultado<ArticuloLeidoDto> Fallo(Error error) => Resultado.Fallo<ArticuloLeidoDto>(error);
}
