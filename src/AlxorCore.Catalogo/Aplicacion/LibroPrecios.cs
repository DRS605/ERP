using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>De dónde sale un precio de venta.</summary>
public enum OrigenPrecioVenta
{
    /// <summary>De la ficha del artículo.</summary>
    Catalogo = 1,

    /// <summary>De la tarifa indicada (la del cliente).</summary>
    Tarifa = 2,

    /// <summary>De la tarifa por defecto.</summary>
    TarifaDefecto = 3,
}

/// <summary>El precio de venta de una unidad base de un artículo, en euros, y de dónde sale.</summary>
/// <param name="Precio">Sin IVA y sin el descuento.</param>
/// <param name="Descuento">En %, para la línea del documento.</param>
/// <param name="Neto">Sin IVA y con el descuento.</param>
/// <param name="NetoConIva">Con el descuento y con el IVA de venta del artículo.</param>
/// <param name="Ambito">Si la línea aplicada es del artículo, de su familia o de todos. Null = el precio de la ficha.</param>
/// <param name="CantidadDesde">Unidades base desde las que vale. 0 = desde la primera.</param>
/// <param name="Hasta">Último día en que vale, si es una oferta.</param>
/// <param name="PermiteCambiar">La tarifa deja poner otro precio en el documento.</param>
/// <param name="FaltaCambio">Divisa de una tarifa que tiene precio para él pero no se ha podido aplicar: ese día no hay tipo de cambio.</param>
public sealed record PrecioVentaResuelto(Guid ProductoId, decimal Precio, decimal Descuento, decimal Neto, decimal NetoConIva, OrigenPrecioVenta Origen, Guid? TarifaId = null,
    string? TarifaNombre = null, AmbitoPrecio? Ambito = null, decimal CantidadDesde = 0m, DateOnly? Hasta = null, bool PermiteCambiar = true, string? FaltaCambio = null);

/// <summary>
/// Los precios de venta de un día: las tarifas que se aplican, por orden, con sus líneas. En cada tarifa manda la línea más
/// cercana al artículo —la suya, la de su artículo plantilla, la de su familia, las de las familias de las que cuelga y la de
/// todos— que tenga precio ese día para la cantidad. Si en una tarifa no hay, se mira la siguiente y al final la ficha.
/// </summary>
public sealed class LibroPrecios
{
    /// <summary>Decimales del precio de una unidad: los de un precio por miles repartido entre sus unidades.</summary>
    public const int Decimales = 6;

    private readonly IReadOnlyList<Hoja> _hojas;
    private readonly IReadOnlyDictionary<Guid, Guid?> _padreDeFamilia;
    private readonly DateOnly _dia;

    internal LibroPrecios(IReadOnlyList<Hoja> hojas, IReadOnlyDictionary<Guid, Guid?> padreDeFamilia, DateOnly dia)
    {
        _hojas = hojas;
        _padreDeFamilia = padreDeFamilia;
        _dia = dia;
    }

    /// <summary>El precio de una unidad base al vender una cantidad, también en unidades base.</summary>
    public PrecioVentaResuelto Precio(ProductoDto articulo, decimal cantidad)
    {
        ArgumentNullException.ThrowIfNull(articulo);
        string? faltaCambio = null;
        foreach (var hoja in _hojas)
        {
            var (precio, falta) = EnHoja(hoja, articulo, cantidad);
            faltaCambio ??= falta;
            if (precio is not null)
            {
                return precio with { FaltaCambio = faltaCambio };
            }
        }

        return Resuelto(articulo, articulo.PrecioUnitario, 0m, OrigenPrecioVenta.Catalogo) with { FaltaCambio = faltaCambio };
    }

    /// <summary>El precio de un artículo en una de las tarifas del libro, sin mirar las demás. Null = no lo tiene.</summary>
    internal (PrecioVentaResuelto? Precio, string? FaltaCambio) EnTarifa(Guid tarifaId, ProductoDto articulo, decimal cantidad) =>
        _hojas.FirstOrDefault(h => h.Tarifa.Id == tarifaId) is { } hoja ? EnHoja(hoja, articulo, cantidad) : (null, null);

    private (PrecioVentaResuelto? Precio, string? FaltaCambio) EnHoja(Hoja hoja, ProductoDto articulo, decimal cantidad)
    {
        foreach (var linea in hoja.Candidatas(articulo, _padreDeFamilia))
        {
            var factor = linea.Unidad.Length == 0 ? 1m : articulo.FactorDe(linea.Unidad);
            if (linea.PrecioPara(_dia, cantidad / factor) is not { } precio)
            {
                continue;
            }

            if (Aplicar(hoja.Tarifa, hoja.Tasa, linea, precio, articulo, factor) is not { } aplicado)
            {
                return (null, hoja.Tarifa.Divisa);
            }

            return (Resuelto(articulo, aplicado.Precio, aplicado.Descuento, hoja.Origen) with
            {
                TarifaId = hoja.Tarifa.Id,
                TarifaNombre = hoja.Tarifa.Nombre,
                Ambito = linea.Ambito,
                CantidadDesde = precio.CantidadDesde * factor,
                Hasta = precio.Hasta,
                PermiteCambiar = hoja.Tarifa.PermiteCambiarPrecio,
            }, null);
        }

        return (null, null);
    }

    /// <summary>
    /// El precio de una unidad base sin IVA y en euros, y su descuento. Null si hace falta un tipo de cambio que no hay: un precio
    /// que sale solo del descuento sobre la ficha no lo necesita.
    /// </summary>
    internal static (decimal Precio, decimal Descuento)? Aplicar(Tarifa tarifa, decimal? tasa, LineaPrecioVenta linea, PrecioVenta precio, ProductoDto articulo, decimal factor)
    {
        if (precio.Precio is null && precio.Variacion == 0m)
        {
            return precio.Aplicar(articulo.PrecioUnitario);
        }

        if (tasa is not > 0m)
        {
            return null;
        }

        var unidades = linea.PrecioPor * factor;
        var iva = tarifa.PreciosConIva ? 1m + (articulo.PorcentajeIva / 100m) : 1m;
        var (enSuUnidad, descuento) = precio.Aplicar(articulo.PrecioUnitario * unidades * iva / tasa.Value);
        return (enSuUnidad / unidades / iva * tasa.Value, descuento);
    }

    private static PrecioVentaResuelto Resuelto(ProductoDto articulo, decimal precio, decimal descuento, OrigenPrecioVenta origen)
    {
        var redondo = Redondear(precio);
        var neto = Redondear(redondo * (1m - (descuento / 100m)));
        return new PrecioVentaResuelto(articulo.Id, redondo, descuento, neto, Redondeo.Precio(precio * (1m - (descuento / 100m)) * (1m + (articulo.PorcentajeIva / 100m))), origen);
    }

    private static decimal Redondear(decimal precio) => Math.Round(precio, Decimales, MidpointRounding.AwayFromZero);

    /// <summary>Una tarifa con sus líneas y lo que vale su divisa en euros ese día. <c>Tasa</c> null = falta el tipo de cambio.</summary>
    internal sealed class Hoja
    {
        private readonly Dictionary<Guid, LineaPrecioVenta> _porArticulo;
        private readonly Dictionary<Guid, LineaPrecioVenta> _porFamilia;
        private readonly LineaPrecioVenta? _deTodos;

        public Hoja(Tarifa tarifa, OrigenPrecioVenta origen, decimal? tasa, IEnumerable<LineaPrecioVenta> lineas)
        {
            Tarifa = tarifa;
            Origen = origen;
            Tasa = tasa;
            var suyas = lineas.ToList();
            _porArticulo = suyas.Where(l => l.ProductoId is not null).ToDictionary(l => l.ProductoId!.Value);
            _porFamilia = suyas.Where(l => l.FamiliaId is not null).ToDictionary(l => l.FamiliaId!.Value);
            _deTodos = suyas.Find(l => l.Ambito == AmbitoPrecio.Todos);
        }

        public Tarifa Tarifa { get; }

        public OrigenPrecioVenta Origen { get; }

        public decimal? Tasa { get; }

        /// <summary>Las líneas que le tocan a un artículo, de la más cercana a la más general.</summary>
        public IEnumerable<LineaPrecioVenta> Candidatas(ProductoDto articulo, IReadOnlyDictionary<Guid, Guid?> padreDeFamilia)
        {
            if (_porArticulo.TryGetValue(articulo.Id, out var suya))
            {
                yield return suya;
            }

            if (articulo.ProductoPadreId is { } plantilla && _porArticulo.TryGetValue(plantilla, out var deSuPlantilla))
            {
                yield return deSuPlantilla;
            }

            var familia = articulo.FamiliaId;
            for (var nivel = 0; familia is { } f && nivel < 20; nivel++)
            {
                if (_porFamilia.TryGetValue(f, out var deSuFamilia))
                {
                    yield return deSuFamilia;
                }

                familia = padreDeFamilia.GetValueOrDefault(f);
            }

            if (_deTodos is not null)
            {
                yield return _deTodos;
            }
        }
    }
}

/// <summary>Prepara los precios de venta de un día para calcular los de uno o de muchos artículos.</summary>
public sealed class PreciosDeVenta
{
    private readonly IRepositorioTarifas _tarifas;
    private readonly IRepositorioFamilias _familias;
    private readonly IConversorDivisa _divisas;
    private readonly IReloj _reloj;

    public PreciosDeVenta(IRepositorioTarifas tarifas, IRepositorioFamilias familias, IConversorDivisa divisas, IReloj reloj)
    {
        _tarifas = tarifas;
        _familias = familias;
        _divisas = divisas;
        _reloj = reloj;
    }

    /// <summary>
    /// Los precios de un cliente un día (hoy): los de su tarifa, los de la tarifa por defecto de la empresa y los de la del grupo,
    /// por ese orden. Las tarifas de baja, fuera de fechas o de otra empresa no cuentan. <paramref name="articulos"/> null = todos.
    /// </summary>
    public async Task<LibroPrecios> AbrirAsync(Guid empresaId, Guid? tarifaId, DateOnly? dia, IReadOnlyCollection<ProductoDto>? articulos, CancellationToken ct = default)
    {
        var fecha = dia ?? DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);
        var vigentes = (await _tarifas.ListarAsync(ct).ConfigureAwait(false)).Where(t => t.LaUsa(empresaId) && t.EstaVigente(fecha)).ToList();
        var orden = vigentes.Where(t => t.Id == tarifaId).Select(t => (t, OrigenPrecioVenta.Tarifa))
            .Concat(vigentes.Where(t => t.EsDefecto && t.Id != tarifaId).OrderByDescending(t => t.EmpresaId is not null).Select(t => (t, OrigenPrecioVenta.TarifaDefecto)))
            .ToList();
        return await AbrirAsync(empresaId, orden, fecha, articulos, ct).ConfigureAwait(false);
    }

    /// <summary>El precio de un artículo al vender una cantidad (en su unidad base) con una tarifa.</summary>
    public async Task<PrecioVentaResuelto> ResolverAsync(Guid empresaId, ProductoDto articulo, Guid? tarifaId, decimal cantidad, DateOnly? dia, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(articulo);
        return (await AbrirAsync(empresaId, tarifaId, dia, [articulo], ct).ConfigureAwait(false)).Precio(articulo, cantidad);
    }

    internal async Task<LibroPrecios> AbrirAsync(Guid empresaId, IReadOnlyList<(Tarifa Tarifa, OrigenPrecioVenta Origen)> orden, DateOnly dia, IReadOnlyCollection<ProductoDto>? articulos,
        CancellationToken ct)
    {
        var ids = articulos?.SelectMany(a => a.ProductoPadreId is { } p ? new[] { a.Id, p } : [a.Id]).Distinct().ToList();
        var lineas = (await _tarifas.LineasParaAsync(orden.Select(o => o.Tarifa.Id).ToList(), ids, ct).ConfigureAwait(false)).ToLookup(l => l.TarifaId);
        var tasas = await TasasAsync(empresaId, orden.Select(o => o.Tarifa.Divisa), dia, ct).ConfigureAwait(false);
        var hojas = orden.Select(o => new LibroPrecios.Hoja(o.Tarifa, o.Origen, tasas[o.Tarifa.Divisa], lineas[o.Tarifa.Id])).ToList();
        var familias = lineas.Any(g => g.Any(l => l.FamiliaId is not null)) ? await _familias.ListarTodasAsync(orden[0].Tarifa.GrupoId, ct).ConfigureAwait(false) : [];
        return new LibroPrecios(hojas, familias.ToDictionary(f => f.Id, f => f.PadreId), dia);
    }

    internal async Task<IReadOnlyDictionary<string, decimal?>> TasasAsync(Guid empresaId, IEnumerable<string> divisas, DateOnly dia, CancellationToken ct)
    {
        var tasas = new Dictionary<string, decimal?>(StringComparer.Ordinal);
        foreach (var divisa in divisas.Distinct(StringComparer.Ordinal))
        {
            tasas[divisa] = await _divisas.TasaVigenteAsync(empresaId, divisa, dia, ct).ConfigureAwait(false);
        }

        return tasas;
    }
}
