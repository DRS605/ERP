using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Un precio del proveedor en la ficha del artículo.</summary>
/// <param name="Neto">Con los dos descuentos, en la unidad y la cantidad del precio.</param>
/// <param name="Vigente">Es de la lista que vale hoy.</param>
public sealed record PrecioProveedorDto(DateOnly Desde, DateOnly? Hasta, decimal CantidadDesde, decimal Precio, decimal Descuento, decimal Descuento2, decimal? PvpRecomendado,
    decimal Neto, bool Vigente, OrigenPrecioCompra Origen, string? Documento, DateTimeOffset ActualizadoEn);

/// <summary>Condiciones de un proveedor en un artículo, con todos sus precios del último al primero.</summary>
/// <param name="Habitual">Es el proveedor habitual de la ficha del artículo.</param>
/// <param name="PrecioCompra">Lo que cuesta hoy una unidad base pidiendo lo mínimo, con descuentos y en su divisa. Null = hoy no tiene precio.</param>
/// <param name="PrecioCompraEuros">Lo mismo en euros. Null también si falta el tipo de cambio.</param>
/// <param name="UltimaCompra">La última mercancía que ha servido. Null = ninguna.</param>
public sealed record ProveedorArticuloDto(Guid ProveedorId, bool Habitual, bool Activo, string? ReferenciaProveedor, string? DescripcionProveedor, string UnidadPedido,
    decimal CantidadMinima, decimal Multiplo, int PlazoEntregaDias, string UnidadPrecio, decimal PrecioPor, string Divisa, string? Observaciones,
    IReadOnlyList<PrecioProveedorDto> Precios, decimal? PrecioCompra, decimal? PrecioCompraEuros, DateTimeOffset? CreadoEn, DateTimeOffset? ActualizadoEn,
    UltimaCompraDto? UltimaCompra = null);

/// <summary>La última compra de un artículo a un proveedor: lo recibido y lo que costó, por unidad base, en euros y con descuentos.</summary>
public sealed record UltimaCompraDto(DateOnly Fecha, decimal Cantidad, decimal Precio, string? Documento);

/// <summary>Condiciones de un proveedor al guardar el artículo.</summary>
/// <param name="Precios">Todos sus precios: los que no vengan se borran. Null = no se tocan.</param>
/// <param name="PrecioCompra">
/// Atajo para quien solo lleva un precio: lo que cuesta una unidad base desde hoy, en la divisa del proveedor. Solo cuenta sin
/// <paramref name="Precios"/>; null o 0 no cambia nada.
/// </param>
public sealed record DatosProveedorArticulo(Guid ProveedorId, string? ReferenciaProveedor = null, string? DescripcionProveedor = null, bool Activo = true, string? UnidadPedido = null,
    decimal CantidadMinima = 0m, decimal Multiplo = 0m, int PlazoEntregaDias = 0, string? UnidadPrecio = null, decimal PrecioPor = 1m, string? Divisa = null,
    string? Observaciones = null, IReadOnlyList<DatosPrecioProveedor>? Precios = null, decimal? PrecioCompra = null);

public interface IRepositorioProveedoresArticulo
{
    /// <summary>Las condiciones de todos los proveedores de esos artículos, con sus precios.</summary>
    Task<IReadOnlyList<ProveedorArticulo>> DeArticulosAsync(IReadOnlyCollection<Guid> productoIds, CancellationToken ct = default);

    /// <summary>Las condiciones de un proveedor en todos sus artículos, para cambiarlas.</summary>
    Task<IReadOnlyList<ProveedorArticulo>> DeProveedorAsync(Guid proveedorId, CancellationToken ct = default);

    /// <summary>Todas las del grupo, o las de un proveedor, solo para leerlas.</summary>
    Task<IReadOnlyList<ProveedorArticulo>> ListarAsync(Guid? proveedorId = null, CancellationToken ct = default);

    void Agregar(ProveedorArticulo condiciones);

    void Eliminar(ProveedorArticulo condiciones);
}

/// <summary>Los proveedores de un artículo con sus condiciones y precios de compra.</summary>
public sealed class ProveedoresDeArticulo
{
    private readonly IRepositorioProductos _productos;
    private readonly IRepositorioProveedoresArticulo _proveedores;
    private readonly MaestroUnidades _unidades;
    private readonly IConversorDivisa _divisas;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public ProveedoresDeArticulo(IRepositorioProductos productos, IRepositorioProveedoresArticulo proveedores, MaestroUnidades unidades, IConversorDivisa divisas,
        IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _productos = productos;
        _proveedores = proveedores;
        _unidades = unidades;
        _divisas = divisas;
        _unidad = unidad;
        _reloj = reloj;
    }

    private DateOnly Hoy => _reloj.Hoy;

    public async Task<Resultado<IReadOnlyList<ProveedorArticuloDto>>> ListarAsync(Guid empresaId, Guid productoId, CancellationToken ct = default)
    {
        var articulo = await _productos.ObtenerPorIdAsync(productoId, ct).ConfigureAwait(false);
        return articulo is null ? NoExiste() : Resultado.Ok(await VistaAsync(empresaId, articulo, await _proveedores.DeArticulosAsync([productoId], ct).ConfigureAwait(false), ct).ConfigureAwait(false));
    }

    /// <summary>Deja estos proveedores en el artículo y ninguno más.</summary>
    public async Task<Resultado<IReadOnlyList<ProveedorArticuloDto>>> GuardarAsync(Guid empresaId, Guid productoId, IReadOnlyList<DatosProveedorArticulo> datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        var articulo = await _productos.ObtenerPorIdAsync(productoId, ct).ConfigureAwait(false);
        if (articulo is null)
        {
            return NoExiste();
        }

        if (datos.Select(d => d.ProveedorId).Distinct().Count() != datos.Count)
        {
            return Fallo(Error.Validacion("proveedores.duplicado", "Un proveedor no puede repetirse en el artículo."));
        }

        var actuales = await _proveedores.DeArticulosAsync([productoId], ct).ConfigureAwait(false);
        var unidades = await _unidades.UnidadesAsync(articulo.GrupoId, ct).ConfigureAwait(false);
        string? DelMaestro(string? texto) => UnidadMedida.Buscar(unidades, texto)?.Codigo ?? texto; // «palet» es el palé
        var quedan = new List<ProveedorArticulo>();
        foreach (var d in datos)
        {
            var condiciones = new CondicionesProveedor(d.ReferenciaProveedor, d.DescripcionProveedor, d.Activo, DelMaestro(d.UnidadPedido), d.CantidadMinima, d.Multiplo, d.PlazoEntregaDias,
                DelMaestro(d.UnidadPrecio), d.PrecioPor, d.Divisa, d.Observaciones);
            var suyas = actuales.FirstOrDefault(a => a.ProveedorId == d.ProveedorId);
            if (suyas is null)
            {
                var nuevas = ProveedorArticulo.Crear(articulo, d.ProveedorId, condiciones, _reloj);
                if (nuevas.EsFallo)
                {
                    return Fallo(nuevas.Error);
                }

                suyas = nuevas.Valor;
                _proveedores.Agregar(suyas);
            }
            else if (suyas.Actualizar(articulo, condiciones, _reloj) is { EsFallo: true } r)
            {
                return Fallo(r.Error);
            }

            var precios = d.Precios is not null ? suyas.EstablecerPrecios(d.Precios, _reloj) : PonerPrecio(articulo, suyas, d.PrecioCompra);
            if (precios.EsFallo)
            {
                return Fallo(precios.Error);
            }

            quedan.Add(suyas);
        }

        foreach (var sobra in actuales.Except(quedan))
        {
            _proveedores.Eliminar(sobra);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await VistaAsync(empresaId, articulo, quedan, ct).ConfigureAwait(false));
    }

    private Resultado PonerPrecio(Producto articulo, ProveedorArticulo suyas, decimal? porBase)
    {
        if (porBase is null or 0m)
        {
            return Resultado.Ok();
        }

        if (porBase < 0m)
        {
            return Resultado.Fallo(Error.Validacion("proveedores.valores_negativos", "El precio del proveedor no puede ser negativo."));
        }

        var factor = articulo.FactorDe(suyas.UnidadPrecio) ?? 1m;
        var cantidad = suyas.CantidadAPedir(0m);
        if (suyas.PrecioPara(Hoy, cantidad) is { } hoy && Redondeo.Precio(suyas.NetoPorBase(hoy, factor)) == Redondeo.Precio(porBase.Value))
        {
            return Resultado.Ok();
        }

        var r = suyas.FijarPrecio(Hoy, cantidad, porBase.Value * factor * suyas.PrecioPor, 0m, 0m, OrigenPrecioCompra.Manual, null, _reloj);
        return r.EsFallo ? Resultado.Fallo(r.Error) : Resultado.Ok();
    }

    private async Task<IReadOnlyList<ProveedorArticuloDto>> VistaAsync(Guid empresaId, Producto articulo, IReadOnlyList<ProveedorArticulo> suyos, CancellationToken ct)
    {
        var vista = new List<ProveedorArticuloDto>();
        foreach (var p in suyos.OrderByDescending(p => p.ProveedorId == articulo.ProveedorHabitualId).ThenByDescending(p => p.Activo).ThenBy(p => p.CreadoEn))
        {
            var hoy = p.PrecioPara(Hoy, p.CantidadAPedir(0m));
            var neto = hoy is null ? (decimal?)null : p.NetoPorBase(hoy, articulo.FactorDe(p.UnidadPrecio) ?? 1m);
            var euros = neto is { } n ? await _divisas.AEurosAsync(empresaId, p.Divisa, n, Hoy, ct).ConfigureAwait(false) : null;
            vista.Add(new ProveedorArticuloDto(p.ProveedorId, p.ProveedorId == articulo.ProveedorHabitualId, p.Activo, p.Referencia, p.Descripcion, p.UnidadPedido, p.CantidadMinima, p.Multiplo,
                p.PlazoEntregaDias, p.UnidadPrecio, p.PrecioPor, p.Divisa, p.Observaciones,
                p.Precios.OrderByDescending(x => x.Desde).ThenBy(x => x.CantidadDesde)
                    .Select(x => new PrecioProveedorDto(x.Desde, x.Hasta, x.CantidadDesde, x.Precio, x.Descuento, x.Descuento2, x.PvpRecomendado, Redondeo.Precio(x.Neto),
                        x.Desde == hoy?.Desde, x.Origen, x.Documento, x.ActualizadoEn)).ToList(),
                neto is null ? null : Redondeo.Precio(neto.Value), euros is null ? null : Redondeo.Precio(euros.Value), p.CreadoEn, p.ActualizadoEn,
                p.UltimaCompraFecha is { } fecha ? new UltimaCompraDto(fecha, p.UltimaCompraCantidad ?? 0m, p.UltimaCompraPrecio ?? 0m, p.UltimaCompraDocumento) : null));
        }

        return vista;
    }

    private static Resultado<IReadOnlyList<ProveedorArticuloDto>> NoExiste() => Fallo(Error.NoEncontrado("producto.no_encontrado", "El producto no existe."));

    private static Resultado<IReadOnlyList<ProveedorArticuloDto>> Fallo(Error error) => Resultado.Fallo<IReadOnlyList<ProveedorArticuloDto>>(error);
}

/// <summary>Un artículo que hay que comprar y cuánto hace falta, en su unidad base.</summary>
/// <param name="ProveedorId">A quién se le quiere pedir además del habitual: sale entre las ofertas aunque no tenga condiciones propias.</param>
public sealed record NecesidadArticulo(ProductoDto Articulo, decimal Cantidad, Guid? ProveedorId = null);

/// <summary>Cómo quedaría un pedido de un artículo a uno de sus proveedores.</summary>
/// <param name="Cantidad">Lo que habría que pedirle, en su unidad de pedido, contando su mínimo y sus múltiplos.</param>
/// <param name="Factor">Unidades base de cada unidad de pedido.</param>
/// <param name="PrecioBase">Lo que cuesta cada unidad base, en euros y con descuentos. Null = no tiene precio ese día o falta el tipo de cambio.</param>
/// <param name="PlazoEntregaDias">El suyo en el artículo o, sin él, el de la ficha del proveedor. 0 = sin dato.</param>
/// <param name="DeFicha">Es el proveedor habitual sin condiciones propias: se le pide con las de la ficha del artículo.</param>
public sealed record OfertaProveedor(Guid ProductoId, Guid ProveedorId, bool Habitual, string? Referencia, string Unidad, decimal Factor, decimal Cantidad, decimal? PrecioBase, int PlazoEntregaDias,
    bool DeFicha = false);

/// <summary>Qué cuesta comprar un artículo a cada uno de sus proveedores un día, según lo que haga falta.</summary>
public sealed class CondicionesCompra
{
    private readonly IRepositorioProveedoresArticulo _proveedores;
    private readonly MaestroUnidades _unidades;
    private readonly IConversorDivisa _divisas;

    public CondicionesCompra(IRepositorioProveedoresArticulo proveedores, MaestroUnidades unidades, IConversorDivisa divisas)
    {
        _proveedores = proveedores;
        _unidades = unidades;
        _divisas = divisas;
    }

    /// <summary>
    /// Las ofertas de los proveedores activos de cada artículo, y las del habitual y el preferido aunque no tengan condiciones
    /// propias: se les pide con las de la ficha. <paramref name="proveedores"/> son los del maestro a los que se puede comprar, con el plazo de su
    /// ficha: los que no estén se saltan.
    /// </summary>
    public async Task<ILookup<Guid, OfertaProveedor>> OfertasAsync(Guid grupoId, Guid empresaId, IReadOnlyCollection<NecesidadArticulo> necesidades, DateOnly dia,
        IReadOnlyDictionary<Guid, int?> proveedores, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(necesidades);
        ArgumentNullException.ThrowIfNull(proveedores);
        var unidades = await _unidades.UnidadesAsync(grupoId, ct).ConfigureAwait(false);
        var condiciones = (await _proveedores.DeArticulosAsync(necesidades.Select(n => n.Articulo.Id).ToList(), ct).ConfigureAwait(false)).ToLookup(c => c.ProductoId);
        var tasas = new Dictionary<string, decimal?>(StringComparer.Ordinal);
        var ofertas = new List<OfertaProveedor>();
        foreach (var (articulo, necesaria, preferido) in necesidades)
        {
            foreach (var c in condiciones[articulo.Id].Where(c => c.Activo && proveedores.ContainsKey(c.ProveedorId)))
            {
                var factor = articulo.FactorDe(c.UnidadPedido);
                var cantidad = UnidadMedida.AlAlza(unidades, c.UnidadPedido, c.CantidadAPedir(UnidadMedida.AlAlza(unidades, c.UnidadPedido, necesaria / factor)));
                if (!tasas.TryGetValue(c.Divisa, out var tasa))
                {
                    tasas[c.Divisa] = tasa = await _divisas.TasaVigenteAsync(empresaId, c.Divisa, dia, ct).ConfigureAwait(false);
                }

                var precio = c.PrecioPara(dia, cantidad) is { } p ? c.NetoPorBase(p, articulo.FactorDe(c.UnidadPrecio)) * tasa : null;
                ofertas.Add(new OfertaProveedor(articulo.Id, c.ProveedorId, c.ProveedorId == articulo.ProveedorHabitualId, c.Referencia, c.UnidadPedido, factor, cantidad,
                    precio, c.PlazoEntregaDias > 0 ? c.PlazoEntregaDias : proveedores[c.ProveedorId] ?? 0));
            }

            foreach (var sinCondiciones in new[] { articulo.ProveedorHabitualId, preferido }.OfType<Guid>().Distinct())
            {
                if (!proveedores.TryGetValue(sinCondiciones, out var plazo) || condiciones[articulo.Id].Any(c => c.ProveedorId == sinCondiciones))
                {
                    continue;
                }

                var unidad = articulo.UnidadCompra ?? articulo.Unidad;
                ofertas.Add(new OfertaProveedor(articulo.Id, sinCondiciones, sinCondiciones == articulo.ProveedorHabitualId, null, unidad, articulo.FactorCompra, UnidadMedida.AlAlza(unidades, unidad, necesaria / articulo.FactorCompra),
                    articulo.PrecioCompra > 0m ? articulo.PrecioCompra : null, articulo.PlazoEntregaDias > 0 ? articulo.PlazoEntregaDias : plazo ?? 0, DeFicha: true));
            }
        }

        return ofertas.ToLookup(o => o.ProductoId);
    }

    /// <summary>
    /// La más barata o la más rápida; a igualdad, lo otro, y si siguen empatadas la del habitual. Las que no tienen precio o
    /// plazo van detrás: no se sabe si son mejores. Null si no hay ninguna.
    /// </summary>
    public static OfertaProveedor? Mejor(IEnumerable<OfertaProveedor> ofertas, CriterioProveedor criterio)
    {
        static decimal Precio(OfertaProveedor o) => o.PrecioBase is { } p ? Redondeo.Precio(p) : decimal.MaxValue;
        static int Plazo(OfertaProveedor o) => o.PlazoEntregaDias > 0 ? o.PlazoEntregaDias : int.MaxValue;
        var ordenadas = criterio == CriterioProveedor.Plazo
            ? ofertas.OrderBy(Plazo).ThenBy(Precio)
            : ofertas.OrderBy(Precio).ThenBy(Plazo);
        return ordenadas.ThenByDescending(o => o.Habitual).FirstOrDefault();
    }
}
