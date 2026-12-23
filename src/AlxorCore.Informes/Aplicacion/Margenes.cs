using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>Con qué coste se mira el margen.</summary>
public enum CosteMargen
{
    Ficha,
    Medio,
    UltimaCompra,
}

/// <summary>Cómo está el precio de un artículo. Cada uno tiene una sola.</summary>
public enum SituacionMargen
{
    Todas,

    /// <summary>Vale cero.</summary>
    SinPrecio,

    /// <summary>No se sabe lo que cuesta.</summary>
    SinCoste,

    /// <summary>Se vende por menos de lo que cuesta.</summary>
    BajoCoste,

    /// <summary>Gana, pero menos de lo que se quiere en su familia.</summary>
    BajoObjetivo,

    EnObjetivo,

    /// <summary>Gana, y su familia no dice cuánto se quiere.</summary>
    SinObjetivo,
}

public enum AgrupacionMargenes
{
    Familia,
    Marca,
    Ninguna,
}

public enum OrdenMargenes
{
    Articulo,
    Codigo,

    /// <summary>Los que menos dejan, primero.</summary>
    Margen,
}

/// <param name="TarifaId">Los precios de esa tarifa, hoy; donde no llega, los que se cobrarían. Null = los de la ficha.</param>
/// <param name="FamiliaId">Con sus subfamilias. <see cref="Guid.Empty"/> = los que no tienen familia.</param>
public sealed record FiltroMargenes(CosteMargen Coste = CosteMargen.Ficha, Guid? TarifaId = null, Guid? FamiliaId = null, Guid? MarcaId = null, string? Texto = null,
    SituacionMargen Situacion = SituacionMargen.Todas, AgrupacionMargenes Agrupar = AgrupacionMargenes.Familia, OrdenMargenes Orden = OrdenMargenes.Articulo);

/// <summary>Lo que deja un artículo, por unidad base y en euros.</summary>
/// <param name="Precio">Sin IVA y con los descuentos de la tarifa.</param>
/// <param name="PrecioConIva">Con su IVA de venta.</param>
/// <param name="Coste">Null = no se sabe.</param>
/// <param name="CosteDeFicha">Se ha pedido uno del almacén, pero nunca ha entrado con coste: es el de su ficha.</param>
/// <param name="MargenPorcentaje">Sobre el precio de venta sin IVA.</param>
/// <param name="Objetivo">El margen que se quiere en su familia.</param>
/// <param name="PrecioObjetivo">El que dejaría ese margen, a céntimos.</param>
/// <param name="SegunComponentes">Su precio de la ficha sale de sus componentes: no se puede cambiar.</param>
public sealed record MargenArticuloDto(Guid ProductoId, string? Referencia, string Articulo, string Unidad, Guid? FamiliaId, string? Familia, Guid? MarcaId, string? Marca, decimal Precio,
    decimal PrecioConIva, decimal? Coste, bool CosteDeFicha, decimal? Margen, decimal? MargenPorcentaje, decimal? Objetivo, decimal? PrecioObjetivo, SituacionMargen Situacion, bool SegunComponentes);

public sealed record GrupoMargenesDto(string Clave, string Nombre, IReadOnlyList<MargenArticuloDto> Articulos);

/// <summary>Cuántos artículos hay en cada situación entre los que cumplen los demás filtros.</summary>
public sealed record ResumenMargenesDto(int Articulos, int SinPrecio, int SinCoste, int BajoCoste, int BajoObjetivo, int EnObjetivo, int SinObjetivo);

/// <param name="Tarifa">Nombre de la tarifa. Null = los precios de la ficha.</param>
public sealed record MargenesDto(DateOnly Dia, CosteMargen Coste, string? Tarifa, AgrupacionMargenes Agrupacion, IReadOnlyList<string> Filtros, IReadOnlyList<GrupoMargenesDto> Grupos,
    ResumenMargenesDto Resumen);

/// <summary>Lo que se gana con cada artículo que se vende, comparado con lo que se quiere ganar en su familia.</summary>
public sealed class ConsultarMargenes
{
    private readonly IConsultaProductos _productos;
    private readonly IConsultaFamilias _familias;
    private readonly IRepositorioTarifas _tarifas;
    private readonly PreciosDeVenta _precios;
    private readonly IValoracionExistencias _costes;
    private readonly IReloj _reloj;

    public ConsultarMargenes(IConsultaProductos productos, IConsultaFamilias familias, IRepositorioTarifas tarifas, PreciosDeVenta precios, IValoracionExistencias costes, IReloj reloj)
    {
        _productos = productos;
        _familias = familias;
        _tarifas = tarifas;
        _precios = precios;
        _costes = costes;
        _reloj = reloj;
    }

    /// <param name="actividades">Actividades de los artículos que puede ver el usuario. Null = todos.</param>
    public async Task<Resultado<MargenesDto>> EjecutarAsync(Guid empresaId, Guid grupoId, FiltroMargenes f, IReadOnlyCollection<Guid>? actividades = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(f);
        var tarifa = f.TarifaId is { } t ? await _tarifas.ObtenerPorIdAsync(t, ct).ConfigureAwait(false) : null;
        if (f.TarifaId is not null && tarifa is not { EsEspecial: false })
        {
            return Resultado.Fallo<MargenesDto>(Error.NoEncontrado("tarifa.no_encontrada", "La tarifa no existe."));
        }

        var familias = await _familias.ListarAsync(ct).ConfigureAwait(false);
        var porFamilia = familias.ToDictionary(x => x.Id);
        // La plantilla no se vende: se venden sus variantes.
        var articulos = (await _productos.ListarAsync(grupoId, false, actividades, ct).ConfigureAwait(false)).Where(p => p is { SeVende: true, EsPlantilla: false }).ToList();
        var libro = tarifa is null ? null : await _precios.AbrirAsync(empresaId, tarifa.Id, _reloj.Hoy, null, ct).ConfigureAwait(false);
        var almacen = f.Coste == CosteMargen.Ficha ? null
            : await _costes.CostesAsync(empresaId, f.Coste == CosteMargen.Medio ? MetodoValoracion.Pmp : MetodoValoracion.UltimaCompra, ct).ConfigureAwait(false);

        var subfamilias = f.FamiliaId is { } fam && fam != Guid.Empty ? ConSubfamilias(fam, familias) : null;
        var texto = string.IsNullOrWhiteSpace(f.Texto) ? null : Plano(f.Texto);
        var elegidos = articulos
            .Where(a => (f.FamiliaId is null || (subfamilias is null ? a.FamiliaId is null : a.FamiliaId is { } id && subfamilias.Contains(id)))
                && (f.MarcaId is null || a.MarcaId == f.MarcaId)
                && (texto is null || new[] { ConVariante(a), a.Referencia, a.CodigoBarras, a.Marca }.Any(x => x is not null && Plano(x).Contains(texto, StringComparison.Ordinal))))
            .Select(a => Medir(a, a.FamiliaId is { } id ? porFamilia.GetValueOrDefault(id) : null, libro, almacen)).ToList();

        int Cuantos(SituacionMargen s) => elegidos.Count(a => a.Situacion == s);
        var resumen = new ResumenMargenesDto(elegidos.Count, Cuantos(SituacionMargen.SinPrecio), Cuantos(SituacionMargen.SinCoste), Cuantos(SituacionMargen.BajoCoste),
            Cuantos(SituacionMargen.BajoObjetivo), Cuantos(SituacionMargen.EnObjetivo), Cuantos(SituacionMargen.SinObjetivo));
        return Resultado.Ok(new MargenesDto(_reloj.Hoy, f.Coste, tarifa?.Nombre, f.Agrupar, Filtros(f, porFamilia, articulos),
            Agrupar(elegidos.Where(a => f.Situacion == SituacionMargen.Todas || a.Situacion == f.Situacion), f), resumen));
    }

    private static MargenArticuloDto Medir(ProductoDto a, FamiliaDto? familia, LibroPrecios? libro, IReadOnlyDictionary<Guid, decimal>? almacen)
    {
        var precio = libro is null ? a.PrecioUnitario : libro.Precio(a, 1m).Neto;
        var delAlmacen = almacen is not null && almacen.TryGetValue(a.Id, out var c) ? c : (decimal?)null;
        var coste = delAlmacen ?? (a.PrecioCompra > 0m ? a.PrecioCompra : null);
        var objetivo = familia?.Efectivos.MargenObjetivo;
        var margen = coste is { } k && precio > 0m ? precio - k : (decimal?)null;
        var porcentaje = margen is { } m ? Redondeo.Dos(m / precio * 100m) : (decimal?)null;
        var situacion = precio <= 0m ? SituacionMargen.SinPrecio
            : porcentaje is not { } p ? SituacionMargen.SinCoste
            : margen < 0m ? SituacionMargen.BajoCoste
            : objetivo is not { } o ? SituacionMargen.SinObjetivo
            : p < o ? SituacionMargen.BajoObjetivo : SituacionMargen.EnObjetivo;
        return new MargenArticuloDto(a.Id, a.Referencia, ConVariante(a), a.Unidad, a.FamiliaId, familia?.RutaCompleta, a.MarcaId, a.Marca, Redondeo.Precio(precio),
            Redondeo.Dos(precio * (1m + (a.PorcentajeIva / 100m))), coste is { } x ? Redondeo.Precio(x) : null, almacen is not null && delAlmacen is null && coste is not null,
            margen is { } e ? Redondeo.Precio(e) : null, porcentaje, objetivo,
            objetivo is { } ob && coste is { } z ? PrecioConMargen(z, ob) : null, situacion, a.PrecioSegunComponentes);
    }

    /// <summary>El precio que deja al menos ese margen: a céntimos hacia arriba y, por debajo de 1 €, con cuatro decimales. Es el que propone la ficha.</summary>
    public static decimal? PrecioConMargen(decimal coste, decimal margen)
    {
        var exacto = CalculoPrecioVenta.Calcular(coste, ModoCalculoPrecio.Margen, margen, default);
        return exacto is { } p && p >= 1m ? Math.Ceiling(p * 100m) / 100m : exacto;
    }

    private static List<GrupoMargenesDto> Agrupar(IEnumerable<MargenArticuloDto> articulos, FiltroMargenes f)
    {
        var grupos = f.Agrupar switch
        {
            AgrupacionMargenes.Familia => articulos.GroupBy(a => (Clave: a.FamiliaId?.ToString() ?? "", Nombre: a.Familia ?? SinFamilia)),
            AgrupacionMargenes.Marca => articulos.GroupBy(a => (Clave: a.MarcaId?.ToString() ?? a.Marca ?? "", Nombre: a.Marca ?? "Sin marca")),
            _ => articulos.GroupBy(_ => (Clave: "", Nombre: "")),
        };
        return grupos.OrderBy(g => g.Key.Clave.Length == 0).ThenBy(g => Plano(g.Key.Nombre), StringComparer.Ordinal)
            .Select(g => new GrupoMargenesDto(g.Key.Clave, g.Key.Nombre, Ordenar(g, f.Orden).ToList())).ToList();
    }

    private static IEnumerable<MargenArticuloDto> Ordenar(IEnumerable<MargenArticuloDto> articulos, OrdenMargenes orden) => (orden switch
    {
        OrdenMargenes.Codigo => articulos.OrderBy(a => a.Referencia is null).ThenBy(a => a.Referencia, StringComparer.OrdinalIgnoreCase),
        OrdenMargenes.Margen => articulos.OrderBy(a => a.MargenPorcentaje is null).ThenBy(a => a.MargenPorcentaje),
        _ => articulos.OrderBy(a => Plano(a.Articulo), StringComparer.Ordinal),
    }).ThenBy(a => Plano(a.Articulo), StringComparer.Ordinal);

    private static List<string> Filtros(FiltroMargenes f, Dictionary<Guid, FamiliaDto> familias, List<ProductoDto> articulos)
    {
        var filtros = new List<string>();
        if (f.FamiliaId is { } fam)
        {
            filtros.Add(fam == Guid.Empty ? SinFamilia : $"Familia: {familias.GetValueOrDefault(fam)?.RutaCompleta ?? "?"}");
        }

        if (f.MarcaId is { } marca)
        {
            filtros.Add($"Marca: {articulos.Find(a => a.MarcaId == marca)?.Marca ?? "?"}");
        }

        if (!string.IsNullOrWhiteSpace(f.Texto))
        {
            filtros.Add($"Contiene: {f.Texto.Trim()}");
        }

        if (f.Situacion != SituacionMargen.Todas)
        {
            filtros.Add(NombreSituacion(f.Situacion));
        }

        return filtros;
    }

    internal static string NombreSituacion(SituacionMargen s) => s switch
    {
        SituacionMargen.SinPrecio => "Sin precio",
        SituacionMargen.SinCoste => "Sin coste",
        SituacionMargen.BajoCoste => "Por debajo del coste",
        SituacionMargen.BajoObjetivo => "Por debajo del objetivo",
        SituacionMargen.EnObjetivo => "En su objetivo",
        SituacionMargen.SinObjetivo => "Sin objetivo",
        _ => "Todos",
    };
}
