using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Informes.Aplicacion;

// ---------------------------------------------------------------------------
// Precios de compra (A5c): a cuánto sirve cada proveedor cada artículo un día, cuánto ha cambiado respecto a su
// precio anterior, si otro lo da más barato, hasta cuándo vale y qué se le compró la última vez.
// ---------------------------------------------------------------------------

/// <summary>Cómo se agrupan los precios.</summary>
public enum AgrupacionPreciosCompra
{
    Proveedor,

    /// <summary>Un artículo con todos los proveedores que lo sirven, para compararlos.</summary>
    Articulo,
    Familia,
    Ninguna,
}

/// <summary>Orden dentro de cada grupo.</summary>
public enum OrdenPreciosCompra
{
    Articulo,
    Codigo,
    Precio,

    /// <summary>Los que más suben, primero.</summary>
    Variacion,

    /// <summary>Los que hace más que no cambian, primero.</summary>
    Antiguedad,
}

/// <summary>Qué precios interesan.</summary>
public enum SituacionPrecioCompra
{
    Todas,
    Suben,
    Bajan,

    /// <summary>Otro proveedor lo da más barato.</summary>
    HayMasBarato,

    /// <summary>Terminan en los próximos 30 días.</summary>
    Terminan,

    /// <summary>Llevan más de un año sin cambiar.</summary>
    Antiguos,

    /// <summary>Ese día no tienen precio, o falta el tipo de cambio.</summary>
    SinPrecio,

    /// <summary>Tienen puesto otro precio para más adelante.</summary>
    ConPrecioFuturo,
}

/// <summary>Filtros de los precios de compra.</summary>
/// <param name="Dia">El día del que se quieren los precios. Null = hoy.</param>
/// <param name="FamiliaId">Con sus subfamilias. <see cref="Guid.Empty"/> = los que no tienen familia.</param>
/// <param name="SoloHabituales">Solo lo que se compra al proveedor habitual de cada artículo.</param>
/// <param name="IncluirBajas">También artículos y proveedores de baja, y los que ya no se le compran.</param>
public sealed record FiltroPreciosCompra(DateOnly? Dia = null, Guid? ProveedorId = null, Guid? FamiliaId = null, string? Texto = null,
    SituacionPrecioCompra Situacion = SituacionPrecioCompra.Todas, bool SoloHabituales = false, bool IncluirBajas = false,
    AgrupacionPreciosCompra Agrupar = AgrupacionPreciosCompra.Proveedor, OrdenPreciosCompra Orden = OrdenPreciosCompra.Articulo);

/// <summary>Un tramo por cantidad: desde cuántas unidades de pedido vale y a cuánto sale, en la divisa, la unidad y la cantidad de las condiciones.</summary>
public sealed record TramoPrecioCompraDto(decimal CantidadDesde, decimal Precio, decimal Descuento, decimal Descuento2, decimal Neto);

/// <summary>Las condiciones de un proveedor en un artículo ese día.</summary>
/// <param name="Vigente">Se le puede comprar: ni el artículo, ni el proveedor ni sus condiciones están de baja.</param>
/// <param name="PrecioBase">Lo que cuesta una unidad base pidiéndole lo mínimo, en euros y con descuentos. Null = sin precio ese día o sin tipo de cambio.</param>
/// <param name="AnteriorBase">Lo que costaba antes de este precio. Null = no tenía otro.</param>
/// <param name="Variacion">Tanto por ciento entre los dos.</param>
/// <param name="FaltaCambio">Tiene precio, pero en una divisa sin tipo de cambio.</param>
/// <param name="Mejor">Es el más barato de los que lo sirven. Solo se dice si hay más de uno con precio.</param>
/// <param name="MasBarato">Quién lo da más barato, si no es él.</param>
/// <param name="Diferencia">Tanto por ciento que cuesta de más que el más barato.</param>
/// <param name="ProximoDesde">Día en el que empieza otro precio ya puesto.</param>
/// <param name="ProximoNeto">El de esa lista para lo mínimo, como los tramos.</param>
public sealed record PrecioCompraDto(Guid ProductoId, string? Referencia, string Articulo, string UnidadBase, Guid? FamiliaId, string? Familia, string? CodigoBarras,
    Guid ProveedorId, string? CodigoProveedor, string Proveedor, bool Habitual, bool Vigente, string? ReferenciaProveedor, string UnidadPedido, decimal CantidadMinima, decimal Multiplo,
    int PlazoEntregaDias, string UnidadPrecio, decimal PrecioPor, string Divisa, IReadOnlyList<TramoPrecioCompraDto> Tramos, DateOnly? Desde, DateOnly? Hasta,
    OrigenPrecioCompra? Origen, string? Documento, decimal? PrecioBase, decimal? AnteriorBase, decimal? Variacion, bool FaltaCambio, bool Mejor, string? MasBarato, decimal? Diferencia,
    DateOnly? ProximoDesde, decimal? ProximoNeto, UltimaCompraDto? UltimaCompra);

public sealed record GrupoPreciosCompraDto(string Clave, string Nombre, IReadOnlyList<PrecioCompraDto> Precios);

/// <summary>Cuántos precios hay de cada situación entre los que cumplen los demás filtros.</summary>
public sealed record ResumenPreciosCompraDto(int Precios, int Articulos, int Proveedores, int Suben, int Bajan, int HayMasBarato, int Terminan, int Antiguos, int SinPrecio, int ConPrecioFuturo);

public sealed record PreciosCompraDto(DateOnly Dia, AgrupacionPreciosCompra Agrupacion, OrdenPreciosCompra Orden, IReadOnlyList<string> Filtros,
    IReadOnlyList<GrupoPreciosCompraDto> Grupos, ResumenPreciosCompraDto Resumen);

/// <summary>Consulta los precios de compra de los artículos.</summary>
public sealed class ConsultarPreciosCompra
{
    private const string SinFamilia = "Sin familia";

    private readonly IConsultaProductos _productos;
    private readonly IConsultaFamilias _familias;
    private readonly IRepositorioProveedoresArticulo _condiciones;
    private readonly IConsultaProveedores _proveedores;
    private readonly IConversorDivisa _divisas;
    private readonly IReloj _reloj;

    public ConsultarPreciosCompra(IConsultaProductos productos, IConsultaFamilias familias, IRepositorioProveedoresArticulo condiciones, IConsultaProveedores proveedores,
        IConversorDivisa divisas, IReloj reloj)
    {
        _productos = productos;
        _familias = familias;
        _condiciones = condiciones;
        _proveedores = proveedores;
        _divisas = divisas;
        _reloj = reloj;
    }

    /// <param name="actividadesArticulos">Actividades de los artículos que puede ver el usuario. Null = todos.</param>
    /// <param name="actividadesProveedores">Lo mismo de los proveedores.</param>
    public async Task<Resultado<PreciosCompraDto>> EjecutarAsync(Guid empresaId, Guid grupoId, FiltroPreciosCompra f, IReadOnlyCollection<Guid>? actividadesArticulos = null,
        IReadOnlyCollection<Guid>? actividadesProveedores = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(f);
        var dia = f.Dia ?? DateOnly.FromDateTime(_reloj.AhoraUtc.UtcDateTime);
        var articulos = (await _productos.ListarAsync(grupoId, f.IncluirBajas, actividadesArticulos, ct).ConfigureAwait(false)).ToDictionary(p => p.Id);
        var proveedores = (await _proveedores.ListarAsync(grupoId, f.IncluirBajas, actividadesProveedores, ct).ConfigureAwait(false)).ToDictionary(p => p.Id);
        var familias = await _familias.ListarAsync(ct).ConfigureAwait(false);
        var nombresFamilia = familias.ToDictionary(x => x.Id, x => x.Nombre);
        if (f.ProveedorId is { } pedido && !proveedores.ContainsKey(pedido))
        {
            return Resultado.Fallo<PreciosCompraDto>(Error.NoEncontrado("proveedor.no_encontrado", "El proveedor no existe o está de baja."));
        }

        // Para saber si otro lo da más barato hacen falta las de todos, aunque se pidan las de uno.
        var tasas = new Dictionary<string, decimal?>(StringComparer.Ordinal);
        var leidas = new List<Leida>();
        foreach (var c in await _condiciones.ListarAsync(ct: ct).ConfigureAwait(false))
        {
            if (!articulos.TryGetValue(c.ProductoId, out var articulo) || !proveedores.TryGetValue(c.ProveedorId, out var proveedor) || (!c.Activo && !f.IncluirBajas))
            {
                continue;
            }

            if (!tasas.TryGetValue(c.Divisa, out var tasa))
            {
                tasas[c.Divisa] = tasa = await _divisas.TasaVigenteAsync(empresaId, c.Divisa, dia, ct).ConfigureAwait(false);
            }

            leidas.Add(Leer(c, articulo, proveedor, dia, tasa));
        }

        var baratos = leidas.Where(l => l.Vigente && l.PrecioBase is not null).GroupBy(l => l.Articulo.Id).Where(g => g.Count() > 1)
            .ToDictionary(g => g.Key, g => g.OrderBy(l => Redondeo.Precio(l.PrecioBase!.Value)).ThenByDescending(l => l.Habitual).First());
        var subfamilias = f.FamiliaId is { } fam && fam != Guid.Empty ? ConSubfamilias(fam, familias) : null;
        var texto = string.IsNullOrWhiteSpace(f.Texto) ? null : Plano(f.Texto);
        var elegidas = leidas
            .Where(l => (f.ProveedorId is null || l.Condiciones.ProveedorId == f.ProveedorId)
                && (f.FamiliaId is null || (subfamilias is null ? l.Articulo.FamiliaId is null : l.Articulo.FamiliaId is { } id && subfamilias.Contains(id)))
                && (!f.SoloHabituales || l.Habitual)
                && (texto is null || new[] { l.Articulo.Nombre, l.Articulo.Referencia, l.Articulo.CodigoBarras, l.Condiciones.Referencia, l.Condiciones.Descripcion }.Any(t => t is not null && Plano(t).Contains(texto, StringComparison.Ordinal))))
            .Select(l => Vista(l, baratos.GetValueOrDefault(l.Articulo.Id), nombresFamilia)).ToList();

        var hoyMasUnMes = dia.AddDays(30);
        var haceUnAno = dia.AddYears(-1);
        bool Es(PrecioCompraDto p, SituacionPrecioCompra s) => s switch
        {
            SituacionPrecioCompra.Suben => p.Variacion > 0m,
            SituacionPrecioCompra.Bajan => p.Variacion < 0m,
            SituacionPrecioCompra.HayMasBarato => p.MasBarato is not null,
            SituacionPrecioCompra.Terminan => p.Hasta <= hoyMasUnMes,
            SituacionPrecioCompra.Antiguos => p.Desde <= haceUnAno,
            SituacionPrecioCompra.SinPrecio => p.PrecioBase is null,
            SituacionPrecioCompra.ConPrecioFuturo => p.ProximoDesde is not null,
            _ => true,
        };
        int Cuantos(SituacionPrecioCompra s) => elegidas.Count(p => Es(p, s));
        var resumen = new ResumenPreciosCompraDto(elegidas.Count, elegidas.Select(p => p.ProductoId).Distinct().Count(), elegidas.Select(p => p.ProveedorId).Distinct().Count(),
            Cuantos(SituacionPrecioCompra.Suben), Cuantos(SituacionPrecioCompra.Bajan), Cuantos(SituacionPrecioCompra.HayMasBarato), Cuantos(SituacionPrecioCompra.Terminan),
            Cuantos(SituacionPrecioCompra.Antiguos), Cuantos(SituacionPrecioCompra.SinPrecio), Cuantos(SituacionPrecioCompra.ConPrecioFuturo));

        return Resultado.Ok(new PreciosCompraDto(dia, f.Agrupar, f.Orden, Filtros(f, proveedores, nombresFamilia), Agrupar(elegidas.Where(p => Es(p, f.Situacion)), f), resumen));
    }

    /// <summary>Una condición con lo que cuesta hoy y lo que costaba.</summary>
    private sealed record Leida(ProveedorArticulo Condiciones, ProductoDto Articulo, ProveedorDto Proveedor, bool Habitual, bool Vigente, List<PrecioProveedor> Lista, decimal? PrecioBase,
        decimal? AnteriorBase, bool FaltaCambio, DateOnly? ProximoDesde, decimal? ProximoNeto);

    private static Leida Leer(ProveedorArticulo c, ProductoDto articulo, ProveedorDto proveedor, DateOnly dia, decimal? tasa)
    {
        var cantidad = c.CantidadAPedir(0m);
        var factor = articulo.FactorDe(c.UnidadPrecio);
        var hoy = c.PrecioPara(dia, cantidad);
        var antes = hoy is null ? null : c.PrecioPara(hoy.Desde.AddDays(-1), cantidad);
        var proximo = c.SiguienteLista(dia);
        return new Leida(c, articulo, proveedor, articulo.ProveedorHabitualId == c.ProveedorId, articulo.Activo && proveedor.Activo && c.Activo, c.ListaDe(dia),
            hoy is null ? null : c.NetoPorBase(hoy, factor) * tasa, antes is null ? null : c.NetoPorBase(antes, factor) * tasa, hoy is not null && tasa is null, proximo,
            proximo is { } d && c.PrecioPara(d, cantidad) is { } p ? Redondeo.Precio(p.Neto) : null);
    }

    private static PrecioCompraDto Vista(Leida l, Leida? barata, Dictionary<Guid, string> familias)
    {
        var (c, a) = (l.Condiciones, l.Articulo);
        var primero = l.Lista.FirstOrDefault();
        // Se comparan ya redondeados: una diferencia que no se ve no es más barata.
        var (precio, mejor) = (l.PrecioBase is { } p ? Redondeo.Precio(p) : (decimal?)null, barata?.PrecioBase is { } b ? Redondeo.Precio(b) : (decimal?)null);
        var hayMejor = precio > mejor;
        return new PrecioCompraDto(a.Id, a.Referencia, a.Nombre, a.Unidad, a.FamiliaId, a.FamiliaId is { } fam ? familias.GetValueOrDefault(fam) : null, a.CodigoBarras,
            c.ProveedorId, l.Proveedor.Codigo, l.Proveedor.Nombre, l.Habitual, l.Vigente, c.Referencia, c.UnidadPedido, c.CantidadMinima, c.Multiplo,
            c.PlazoEntregaDias > 0 ? c.PlazoEntregaDias : l.Proveedor.PlazoEntregaDias ?? 0, c.UnidadPrecio, c.PrecioPor, c.Divisa,
            l.Lista.ConvertAll(t => new TramoPrecioCompraDto(t.CantidadDesde, t.Precio, t.Descuento, t.Descuento2, Redondeo.Precio(t.Neto))), primero?.Desde, primero?.Hasta,
            primero?.Origen, primero?.Documento, precio, l.AnteriorBase is { } ant ? Redondeo.Precio(ant) : null, Porcentaje(l.PrecioBase, l.AnteriorBase), l.FaltaCambio,
            ReferenceEquals(barata, l) || (barata is not null && precio == mejor && l.Vigente), hayMejor ? barata!.Proveedor.Nombre : null, hayMejor ? Porcentaje(precio, mejor) : null,
            l.ProximoDesde, l.ProximoNeto,
            c.UltimaCompraFecha is { } fecha ? new UltimaCompraDto(fecha, c.UltimaCompraCantidad ?? 0m, c.UltimaCompraPrecio ?? 0m, c.UltimaCompraDocumento) : null);
    }

    private static decimal? Porcentaje(decimal? nuevo, decimal? viejo) =>
        nuevo is null || viejo is null or 0m ? null : Math.Round((nuevo.Value / viejo.Value - 1m) * 100m, 2, MidpointRounding.AwayFromZero);

    private static List<GrupoPreciosCompraDto> Agrupar(IEnumerable<PrecioCompraDto> precios, FiltroPreciosCompra f)
    {
        var grupos = f.Agrupar switch
        {
            AgrupacionPreciosCompra.Proveedor => precios.GroupBy(p => (Clave: p.ProveedorId.ToString(), Nombre: p.Proveedor)),
            AgrupacionPreciosCompra.Articulo => precios.GroupBy(p => (Clave: p.ProductoId.ToString(), Nombre: p.Referencia is null ? p.Articulo : $"{p.Referencia} · {p.Articulo}")),
            AgrupacionPreciosCompra.Familia => precios.GroupBy(p => (Clave: p.FamiliaId?.ToString() ?? "", Nombre: p.Familia ?? SinFamilia)),
            _ => precios.GroupBy(_ => (Clave: "", Nombre: "")),
        };
        return grupos.OrderBy(g => g.Key.Clave.Length == 0).ThenBy(g => Plano(g.Key.Nombre), StringComparer.Ordinal)
            .Select(g => new GrupoPreciosCompraDto(g.Key.Clave, g.Key.Nombre, Ordenar(g, f).ToList())).ToList();
    }

    private static IEnumerable<PrecioCompraDto> Ordenar(IEnumerable<PrecioCompraDto> precios, FiltroPreciosCompra f)
    {
        // Comparando proveedores de un artículo, el orden natural es del más barato al más caro.
        var orden = f is { Agrupar: AgrupacionPreciosCompra.Articulo, Orden: OrdenPreciosCompra.Articulo or OrdenPreciosCompra.Codigo } ? OrdenPreciosCompra.Precio : f.Orden;
        var ordenados = orden switch
        {
            OrdenPreciosCompra.Codigo => precios.OrderBy(p => p.Referencia is null).ThenBy(p => p.Referencia, StringComparer.OrdinalIgnoreCase),
            OrdenPreciosCompra.Precio => precios.OrderBy(p => p.PrecioBase is null).ThenBy(p => p.PrecioBase),
            OrdenPreciosCompra.Variacion => precios.OrderBy(p => p.Variacion is null).ThenByDescending(p => p.Variacion),
            OrdenPreciosCompra.Antiguedad => precios.OrderBy(p => p.Desde is null).ThenBy(p => p.Desde),
            _ => precios.OrderBy(p => Plano(p.Articulo), StringComparer.Ordinal),
        };
        return ordenados.ThenBy(p => Plano(p.Articulo), StringComparer.Ordinal).ThenByDescending(p => p.Habitual).ThenBy(p => Plano(p.Proveedor), StringComparer.Ordinal);
    }

    private static List<string> Filtros(FiltroPreciosCompra f, Dictionary<Guid, ProveedorDto> proveedores, Dictionary<Guid, string> familias)
    {
        var filtros = new List<string>();
        if (f.ProveedorId is { } p)
        {
            filtros.Add($"Proveedor: {proveedores[p].Nombre}");
        }

        if (f.FamiliaId is { } fam)
        {
            filtros.Add(fam == Guid.Empty ? SinFamilia : $"Familia: {familias.GetValueOrDefault(fam) ?? "?"}");
        }

        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            filtros.Add($"Contiene: {f.Texto.Trim()}");
        }

        if (f.Situacion != SituacionPrecioCompra.Todas)
        {
            filtros.Add(NombreSituacion(f.Situacion));
        }

        if (f.SoloHabituales)
        {
            filtros.Add("Solo del proveedor habitual");
        }

        if (f.IncluirBajas)
        {
            filtros.Add("Con las bajas");
        }

        return filtros;
    }

    private static string NombreSituacion(SituacionPrecioCompra s) => s switch
    {
        SituacionPrecioCompra.Suben => "Han subido",
        SituacionPrecioCompra.Bajan => "Han bajado",
        SituacionPrecioCompra.HayMasBarato => "Otro proveedor lo da más barato",
        SituacionPrecioCompra.Terminan => "Terminan en 30 días",
        SituacionPrecioCompra.Antiguos => "Más de un año sin cambiar",
        SituacionPrecioCompra.SinPrecio => "Sin precio",
        _ => "Con otro precio ya puesto",
    };

    private static HashSet<Guid> ConSubfamilias(Guid raiz, IReadOnlyList<FamiliaDto> familias)
    {
        var hijas = familias.ToLookup(x => x.PadreId);
        var todas = new HashSet<Guid>();
        var pendientes = new Queue<Guid>([raiz]);
        while (pendientes.TryDequeue(out var id))
        {
            if (todas.Add(id))
            {
                foreach (var hija in hijas[id])
                {
                    pendientes.Enqueue(hija.Id);
                }
            }
        }

        return todas;
    }

    private static string Plano(string texto) => TextoPlano.SinAcentos(texto.Trim().ToLowerInvariant());
}
