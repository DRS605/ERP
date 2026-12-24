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

    /// <summary>De los precios especiales del cliente.</summary>
    Cliente = 4,

    /// <summary>De los precios especiales de su tipo de cliente.</summary>
    TipoCliente = 5,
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
/// <param name="Sobre">En un precio especial que sale de aplicar un descuento o un importe: la tarifa sobre la que se aplica. Null = no es así o es sobre la ficha.</param>
/// <param name="Unidad">La unidad en la que está puesto. Null = la base del artículo.</param>
/// <param name="PrecioPor">Cuántas de esas unidades cuestan el precio que está puesto.</param>
public sealed record PrecioVentaResuelto(Guid ProductoId, decimal Precio, decimal Descuento, decimal Neto, decimal NetoConIva, OrigenPrecioVenta Origen, Guid? TarifaId = null,
    string? TarifaNombre = null, AmbitoPrecio? Ambito = null, decimal CantidadDesde = 0m, DateOnly? Hasta = null, bool PermiteCambiar = true, string? FaltaCambio = null, string? Sobre = null,
    string? Unidad = null, decimal PrecioPor = 1m)
{
    // Sin redondear: el de una unidad base sale de repartir el que está puesto, y al volver a su unidad tiene que dar el mismo.
    internal decimal Exacto { get; init; }

    /// <summary>Lo que cuestan esas unidades base, sin el descuento y con él.</summary>
    /// <param name="unidades">Unidades base.</param>
    /// <param name="iva">El IVA que se añade, en %.</param>
    /// <param name="tasa">Lo que vale en euros la divisa en la que se quiere.</param>
    public (decimal Precio, decimal Neto) Por(decimal unidades, decimal iva = 0m, decimal tasa = 1m)
    {
        var precio = Exacto * unidades * (1m + (iva / 100m)) / tasa;
        return (Redondeo.Precio(precio), Redondeo.Precio(precio * (1m - (Descuento / 100m))));
    }

    /// <summary>El mismo precio en otra moneda, para un documento que está en ella.</summary>
    /// <param name="tasa">Los euros que vale una unidad.</param>
    public PrecioVentaResuelto En(decimal tasa)
    {
        if (tasa == 1m)
        {
            return this;
        }

        var (exacto, neto) = (Exacto / tasa, 1m - (Descuento / 100m));
        var precio = TasaDeCambio.PrecioConvertido(exacto);
        return this with { Precio = precio, Neto = Redondeo.PrecioLinea(precio * neto), NetoConIva = Redondeo.Precio(NetoConIva / tasa), Exacto = exacto };
    }
}

/// <summary>
/// Los precios de venta de un día: primero los especiales del cliente y los de su tipo, y después las tarifas que se aplican, por
/// orden. En cada uno manda la línea más cercana al artículo —la suya, la de su artículo plantilla, la de su familia, las de las
/// familias de las que cuelga y la de todos— que tenga precio ese día para la cantidad. Si en uno no hay, se mira el siguiente y al
/// final la ficha. Un precio especial que es un descuento, un recargo o un importe se aplica sobre lo que digan las tarifas.
/// </summary>
public sealed class LibroPrecios
{
    /// <summary>Decimales del precio de una unidad: los de un precio por miles repartido entre sus unidades.</summary>
    public const int Decimales = 6;

    private readonly IReadOnlyList<Hoja> _especiales;
    private readonly IReadOnlyList<Hoja> _hojas;
    private readonly IReadOnlyDictionary<Guid, Guid?> _padreDeFamilia;
    private readonly DateOnly _dia;

    internal LibroPrecios(IReadOnlyList<Hoja> hojas, IReadOnlyDictionary<Guid, Guid?> padreDeFamilia, DateOnly dia, IReadOnlyList<Hoja>? especiales = null)
    {
        _especiales = especiales ?? [];
        _hojas = hojas;
        _padreDeFamilia = padreDeFamilia;
        _dia = dia;
    }

    /// <summary>El precio de una unidad base al vender una cantidad, también en unidades base.</summary>
    public PrecioVentaResuelto Precio(ProductoDto articulo, decimal cantidad)
    {
        ArgumentNullException.ThrowIfNull(articulo);
        string? faltaCambio = null;
        foreach (var hoja in _especiales)
        {
            if (LineaPara(hoja, articulo, cantidad) is not { } suya)
            {
                continue;
            }

            if (Especial(hoja, suya.Linea, suya.Precio, articulo, cantidad) is { } especial)
            {
                return especial with { FaltaCambio = faltaCambio ?? especial.FaltaCambio };
            }

            faltaCambio ??= hoja.Tarifa.Divisa;
        }

        var deTarifa = DeTarifas(articulo, cantidad);
        return deTarifa with { FaltaCambio = faltaCambio ?? deTarifa.FaltaCambio };
    }

    /// <summary>
    /// Los precios de un artículo por cantidad: el de la primera unidad y el de cada cantidad (en unidades base) desde la que cambia, de
    /// menor a mayor.
    /// </summary>
    public IReadOnlyList<(decimal Desde, PrecioVentaResuelto Precio)> Escala(ProductoDto articulo)
    {
        ArgumentNullException.ThrowIfNull(articulo);
        var cortes = _especiales.Concat(_hojas).SelectMany(h => h.Candidatas(articulo, _padreDeFamilia))
            .SelectMany(l => l.ListaDe(_dia).Select(p => p.CantidadDesde * Factor(l, articulo)));
        var escala = new List<(decimal Desde, PrecioVentaResuelto Precio)>();
        foreach (var corte in cortes.Append(0m).Distinct().Order())
        {
            var precio = Precio(articulo, corte);
            if (escala.Count == 0 || Distinto(escala[^1].Precio, precio))
            {
                escala.Add((corte, precio));
            }
        }

        return escala;
    }

    private static bool Distinto(PrecioVentaResuelto a, PrecioVentaResuelto b) => a.Precio != b.Precio || a.Descuento != b.Descuento || a.TarifaId != b.TarifaId || a.FaltaCambio != b.FaltaCambio;

    /// <summary>
    /// El precio de una unidad base con un precio especial. Uno fijo sale tal cual; un descuento, un recargo o un importe se aplican
    /// sobre el precio de las tarifas a esa cantidad. Null si hace falta un tipo de cambio que no hay.
    /// </summary>
    internal PrecioVentaResuelto? Especial(Hoja hoja, LineaPrecioVenta linea, PrecioVenta precio, ProductoDto articulo, decimal cantidad)
    {
        var tarifa = hoja.Tarifa;
        var factor = Factor(linea, articulo);
        PrecioVentaResuelto resuelto;
        if (precio.Precio is not null)
        {
            if (Aplicar(tarifa, hoja.Tasa, linea, precio, articulo, factor) is not { } fijo)
            {
                return null;
            }

            resuelto = Resuelto(articulo, fijo.Precio, fijo.Descuento, hoja.Origen);
        }
        else
        {
            if (precio.Variacion != 0m && hoja.Tasa is not > 0m)
            {
                return null;
            }

            var partida = DeTarifas(articulo, cantidad);
            var importe = precio.Variacion == 0m ? 0m : precio.Variacion / (linea.PrecioPor * factor) / ConIva(tarifa, articulo) * hoja.Tasa!.Value;
            var sinDescuento = Math.Max(0m, partida.Exacto + importe) * (precio.Descuento < 0m ? 1m - (precio.Descuento / 100m) : 1m);
            var suyo = Math.Max(0m, precio.Descuento);
            var descuento = tarifa.SumaDescuentos ? Redondeo.Dos(100m - ((100m - partida.Descuento) * (100m - suyo) / 100m)) : suyo;
            resuelto = Resuelto(articulo, sinDescuento, descuento, hoja.Origen) with { Sobre = partida.TarifaNombre, FaltaCambio = partida.FaltaCambio };
            if (precio.Variacion == 0m)
            {
                // «Tarifa menos 5 %» no tiene unidad propia: la de la tarifa.
                return ConLinea(resuelto, hoja, linea, precio, factor) with { Unidad = partida.Unidad, PrecioPor = partida.PrecioPor };
            }
        }

        return ConLinea(resuelto, hoja, linea, precio, factor);
    }

    private PrecioVentaResuelto DeTarifas(ProductoDto articulo, decimal cantidad)
    {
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
        if (LineaPara(hoja, articulo, cantidad) is not { } suya)
        {
            return (null, null);
        }

        var factor = Factor(suya.Linea, articulo);
        return Aplicar(hoja.Tarifa, hoja.Tasa, suya.Linea, suya.Precio, articulo, factor) is { } aplicado
            ? (ConLinea(Resuelto(articulo, aplicado.Precio, aplicado.Descuento, hoja.Origen), hoja, suya.Linea, suya.Precio, factor), null)
            : (null, hoja.Tarifa.Divisa);
    }

    // La línea más cercana al artículo que tiene precio ese día para la cantidad.
    private (LineaPrecioVenta Linea, PrecioVenta Precio)? LineaPara(Hoja hoja, ProductoDto articulo, decimal cantidad)
    {
        foreach (var linea in hoja.Candidatas(articulo, _padreDeFamilia))
        {
            if (linea.PrecioPara(_dia, cantidad / Factor(linea, articulo)) is { } precio)
            {
                return (linea, precio);
            }
        }

        return null;
    }

    private static decimal Factor(LineaPrecioVenta linea, ProductoDto articulo) => linea.Unidad.Length == 0 ? 1m : articulo.FactorDe(linea.Unidad);

    private static decimal ConIva(Tarifa tarifa, ProductoDto articulo) => tarifa.PreciosConIva ? 1m + (articulo.PorcentajeIva / 100m) : 1m;

    private static PrecioVentaResuelto ConLinea(PrecioVentaResuelto resuelto, Hoja hoja, LineaPrecioVenta linea, PrecioVenta precio, decimal factor) => resuelto with
    {
        TarifaId = hoja.Tarifa.Id,
        TarifaNombre = hoja.Tarifa.Nombre,
        Ambito = linea.Ambito,
        CantidadDesde = precio.CantidadDesde * factor,
        Hasta = precio.Hasta,
        PermiteCambiar = hoja.Tarifa.PermiteCambiarPrecio,
        Unidad = linea.Unidad.Length == 0 ? null : linea.Unidad,
        PrecioPor = linea.PrecioPor,
    };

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
        var iva = ConIva(tarifa, articulo);
        var (enSuUnidad, descuento) = precio.Aplicar(articulo.PrecioUnitario * unidades * iva / tasa.Value);
        return (enSuUnidad / unidades / iva * tasa.Value, descuento);
    }

    private static PrecioVentaResuelto Resuelto(ProductoDto articulo, decimal precio, decimal descuento, OrigenPrecioVenta origen)
    {
        var redondo = Redondear(precio);
        var neto = Redondear(redondo * (1m - (descuento / 100m)));
        return new PrecioVentaResuelto(articulo.Id, redondo, descuento, neto, Redondeo.Precio(precio * (1m - (descuento / 100m)) * (1m + (articulo.PorcentajeIva / 100m))), origen) { Exacto = precio };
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
    private readonly IClientesDeVenta _clientes;
    private readonly IReloj _reloj;

    public PreciosDeVenta(IRepositorioTarifas tarifas, IRepositorioFamilias familias, IConversorDivisa divisas, IClientesDeVenta clientes, IReloj reloj)
    {
        _tarifas = tarifas;
        _clientes = clientes;
        _familias = familias;
        _divisas = divisas;
        _reloj = reloj;
    }

    /// <summary>
    /// Los precios de un cliente un día (hoy): sus precios especiales, los de su tipo de cliente, los de su tarifa y los de la tarifa
    /// por defecto, por ese orden, y los de la empresa por delante de los del grupo. <paramref name="clienteId"/> null = sin cliente:
    /// la tarifa por defecto. <paramref name="articulos"/> null = todos.
    /// </summary>
    public Task<LibroPrecios> DeClienteAsync(Guid empresaId, Guid? clienteId, DateOnly? dia, IReadOnlyCollection<ProductoDto>? articulos, CancellationToken ct = default) =>
        DeClienteAsync(empresaId, clienteId, dia, articulos, null, ct);

    /// <inheritdoc cref="DeClienteAsync(Guid, Guid?, DateOnly?, IReadOnlyCollection{ProductoDto}?, CancellationToken)"/>
    /// <param name="cambio">El de un documento que está en otra moneda: con él se leen las tarifas que están en ella, para que su precio sea justo el de la tarifa.</param>
    public async Task<LibroPrecios> DeClienteAsync(Guid empresaId, Guid? clienteId, DateOnly? dia, IReadOnlyCollection<ProductoDto>? articulos, (string Divisa, decimal Tasa)? cambio,
        CancellationToken ct = default)
    {
        var fecha = dia ?? Hoy;
        if (clienteId is not { } id || await _clientes.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } cliente)
        {
            return await AbrirAsync(empresaId, await OrdenAsync(empresaId, null, fecha, ct).ConfigureAwait(false), fecha, articulos, ct, cambio: cambio).ConfigureAwait(false);
        }

        return await AbrirAsync(empresaId, await OrdenAsync(empresaId, cliente.TarifaId, fecha, ct).ConfigureAwait(false), fecha, articulos, ct,
            await EspecialesAsync(empresaId, id, cliente.TipoId, fecha, ct).ConfigureAwait(false), cambio).ConfigureAwait(false);
    }

    /// <summary>Los precios un día (hoy) de los clientes de un tipo sin tarifa ni precios propios: los especiales del tipo y los de la tarifa por defecto.</summary>
    public async Task<LibroPrecios> DeTipoClienteAsync(Guid empresaId, Guid tipoClienteId, DateOnly? dia, IReadOnlyCollection<ProductoDto>? articulos, CancellationToken ct = default)
    {
        var fecha = dia ?? Hoy;
        return await AbrirAsync(empresaId, await OrdenAsync(empresaId, null, fecha, ct).ConfigureAwait(false), fecha, articulos, ct,
            await EspecialesAsync(empresaId, null, tipoClienteId, fecha, ct).ConfigureAwait(false)).ConfigureAwait(false);
    }

    // Antes los del cliente que los de su tipo, y los de la empresa que los del grupo.
    private async Task<List<(Tarifa Tarifa, OrigenPrecioVenta Origen)>> EspecialesAsync(Guid empresaId, Guid? clienteId, Guid? tipoClienteId, DateOnly fecha, CancellationToken ct) =>
        (await _tarifas.EspecialesAsync(clienteId, tipoClienteId, ct).ConfigureAwait(false)).Where(t => t.LaUsa(empresaId) && t.EstaVigente(fecha))
            .OrderByDescending(t => t.ClienteId is not null).ThenByDescending(t => t.EmpresaId is not null)
            .Select(t => (t, t.ClienteId is not null ? OrigenPrecioVenta.Cliente : OrigenPrecioVenta.TipoCliente)).ToList();

    /// <summary>
    /// Los precios de una tarifa un día (hoy) y, para lo que no tenga, los de la tarifa por defecto de la empresa y los de la del
    /// grupo. Las tarifas de baja, fuera de fechas o de otra empresa no cuentan. <paramref name="articulos"/> null = todos.
    /// </summary>
    public async Task<LibroPrecios> AbrirAsync(Guid empresaId, Guid? tarifaId, DateOnly? dia, IReadOnlyCollection<ProductoDto>? articulos, CancellationToken ct = default)
    {
        var fecha = dia ?? Hoy;
        return await AbrirAsync(empresaId, await OrdenAsync(empresaId, tarifaId, fecha, ct).ConfigureAwait(false), fecha, articulos, ct).ConfigureAwait(false);
    }

    /// <summary>Los precios sobre los que se aplican unos especiales: los de la tarifa de su cliente o los de la tarifa por defecto.</summary>
    internal async Task<LibroPrecios> SobreAsync(Guid empresaId, Tarifa especial, DateOnly dia, IReadOnlyCollection<ProductoDto> articulos, CancellationToken ct)
    {
        var cliente = especial.ClienteId is { } id ? await _clientes.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) : null;
        return await AbrirAsync(empresaId, cliente?.TarifaId, dia, articulos, ct).ConfigureAwait(false);
    }

    private DateOnly Hoy => _reloj.Hoy;

    private async Task<List<(Tarifa Tarifa, OrigenPrecioVenta Origen)>> OrdenAsync(Guid empresaId, Guid? tarifaId, DateOnly fecha, CancellationToken ct)
    {
        var vigentes = (await _tarifas.ListarAsync(ct).ConfigureAwait(false)).Where(t => t.LaUsa(empresaId) && t.EstaVigente(fecha)).ToList();
        return vigentes.Where(t => t.Id == tarifaId).Select(t => (t, OrigenPrecioVenta.Tarifa))
            .Concat(vigentes.Where(t => t.EsDefecto && t.Id != tarifaId).OrderByDescending(t => t.EmpresaId is not null).Select(t => (t, OrigenPrecioVenta.TarifaDefecto)))
            .ToList();
    }

    /// <summary>El precio de un artículo al vender una cantidad (en su unidad base) con una tarifa.</summary>
    public async Task<PrecioVentaResuelto> ResolverAsync(Guid empresaId, ProductoDto articulo, Guid? tarifaId, decimal cantidad, DateOnly? dia, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(articulo);
        return (await AbrirAsync(empresaId, tarifaId, dia, [articulo], ct).ConfigureAwait(false)).Precio(articulo, cantidad);
    }

    internal async Task<LibroPrecios> AbrirAsync(Guid empresaId, IReadOnlyList<(Tarifa Tarifa, OrigenPrecioVenta Origen)> orden, DateOnly dia, IReadOnlyCollection<ProductoDto>? articulos,
        CancellationToken ct, IReadOnlyList<(Tarifa Tarifa, OrigenPrecioVenta Origen)>? especiales = null, (string Divisa, decimal Tasa)? cambio = null)
    {
        var todas = orden.Concat(especiales ?? []).ToList();
        var ids = articulos?.SelectMany(a => a.ProductoPadreId is { } p ? new[] { a.Id, p } : [a.Id]).Distinct().ToList();
        var lineas = (await _tarifas.LineasParaAsync(todas.Select(o => o.Tarifa.Id).ToList(), ids, ct).ConfigureAwait(false)).ToLookup(l => l.TarifaId);
        var tasas = await TasasAsync(empresaId, todas.Select(o => o.Tarifa.Divisa).Where(d => cambio is not { } suyo || !DivisasConocidas.EsLaMisma(d, suyo.Divisa)), dia, ct).ConfigureAwait(false);
        LibroPrecios.Hoja Hoja((Tarifa Tarifa, OrigenPrecioVenta Origen) o) => new(o.Tarifa, o.Origen, tasas.TryGetValue(o.Tarifa.Divisa, out var tasa) ? tasa : cambio!.Value.Tasa, lineas[o.Tarifa.Id]);
        var familias = lineas.Any(g => g.Any(l => l.FamiliaId is not null)) ? await _familias.ListarTodasAsync(todas[0].Tarifa.GrupoId, ct).ConfigureAwait(false) : [];
        return new LibroPrecios(orden.Select(Hoja).ToList(), familias.ToDictionary(f => f.Id, f => f.PadreId), dia, especiales?.Select(Hoja).ToList());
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
