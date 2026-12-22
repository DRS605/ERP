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
/// <param name="DelCliente">Cómo lo llama el cliente al que se le vende, si se ha dicho cuál y le da referencia.</param>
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
    decimal? PesoNeto = null,
    ReferenciaVendida? DelCliente = null);

/// <summary>
/// Caso de uso: encontrar el artículo de un código leído o tecleado. Busca primero entre los códigos de barras (de la
/// unidad o de sus envases) y después el código exacto del artículo y el que le da el cliente. Interpreta las etiquetas GS1.
/// </summary>
public sealed class LeerCodigoArticulo
{
    private readonly IConsultaProductos _productos;
    private readonly MaestroUnidades _unidades;
    private readonly ReferenciasParaVender _referencias;
    private readonly IReloj _reloj;

    public LeerCodigoArticulo(IConsultaProductos productos, MaestroUnidades unidades, ReferenciasParaVender referencias, IReloj reloj)
    {
        _productos = productos;
        _unidades = unidades;
        _referencias = referencias;
        _reloj = reloj;
    }

    /// <summary>
    /// Con <paramref name="uso"/>, el artículo tiene que poder venderse o comprarse (activo y con el uso marcado).
    /// <paramref name="actividades"/> limita los artículos visibles (null = todos). Con <paramref name="clienteId"/>, vale también el
    /// código o el código de barras que ese cliente le da a un artículo.
    /// </summary>
    public async Task<Resultado<ArticuloLeidoDto>> EjecutarAsync(Guid grupoId, string? codigo, UsoArticulo? uso, IReadOnlyCollection<Guid>? actividades, Guid? empresaId = null, Guid? clienteId = null,
        CancellationToken ct = default)
    {
        var lectura = LectorCodigos.Interpretar(codigo, _reloj.Hoy);
        if (lectura is null)
        {
            return Fallo(Error.Validacion("producto.codigo_vacio", "Lee o escribe un código."));
        }

        if (lectura.Sscc is not null)
        {
            return Fallo(Error.Validacion("producto.codigo_sscc", $"{lectura.Sscc} es el código de un palé (SSCC), no el de un artículo."));
        }

        var producto = await _productos.PorCodigoBarrasAsync(CodigosBarras.Claves(lectura.Codigo), ct).ConfigureAwait(false);
        if (producto is null)
        {
            producto = await _productos.PorReferenciaAsync(lectura.Codigo, ct).ConfigureAwait(false);
            // El mismo código puede ser nuestro para un artículo y del cliente para otro: no se elige por quien lo lee.
            var delCliente = empresaId is { } empresa && clienteId is { } cliente ? await _referencias.PorCodigoAsync(empresa, cliente, lectura.Codigo, ct).ConfigureAwait(false) : [];
            var otros = new List<ProductoDto>();
            foreach (var id in delCliente.Where(id => id != producto?.Id))
            {
                if (await _productos.ObtenerAsync(id, ct).ConfigureAwait(false) is { Activo: true } otro)
                {
                    otros.Add(otro);
                }
            }

            if (otros.Count + (producto is null ? 0 : 1) > 1)
            {
                return Fallo(Error.Conflicto("producto.codigo_de_varios", (producto is null ? "" : $"«{lectura.Codigo}» es nuestro código de «{producto.Nombre}», pero ")
                    + $"{(producto is null ? $"el cliente llama «{lectura.Codigo}»" : "el cliente llama así")} a {string.Join(" y a ", otros.Select(o => $"«{o.Nombre}» ({o.Referencia})"))}: búscalo por el nombre."));
            }

            producto ??= otros.FirstOrDefault();
        }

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
            Math.Round(cantidad, 3, MidpointRounding.AwayFromZero), lectura.Lote, lectura.Caducidad, lectura.ConsumoPreferente, lectura.Produccion, lectura.Serie, lectura.PesoNeto,
            empresaId is { } deEmpresa ? (await _referencias.DelDiaAsync(deEmpresa, clienteId, null, [producto.Id], ct).ConfigureAwait(false)).GetValueOrDefault(producto.Id) : null));
    }

    private static Resultado<ArticuloLeidoDto> Fallo(Error error) => Resultado.Fallo<ArticuloLeidoDto>(error);
}
