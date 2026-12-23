using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using static AlxorCore.Informes.Aplicacion.FormatoPrecios;

namespace AlxorCore.Informes.Aplicacion;

/// <summary>De qué artículos y de qué almacén es un informe.</summary>
/// <param name="AlmacenId">Null = la empresa entera.</param>
/// <param name="FamiliaId">Con sus subfamilias. <see cref="Guid.Empty"/> = los que no tienen familia.</param>
/// <param name="Texto">En el código, el nombre o el código de barras.</param>
public sealed record FiltroInformeAlmacen(Guid? AlmacenId = null, Guid? FamiliaId = null, string? Texto = null);

// ---------------------------------------------------------------------------- Valoración

/// <summary>Cómo se reparte el valor de las existencias.</summary>
public enum DetalleValoracion
{
    /// <summary>Un renglón por artículo.</summary>
    Articulo,

    /// <summary>Un renglón por artículo y almacén.</summary>
    ArticuloAlmacen,

    /// <summary>Un renglón por cada ubicación y lote.</summary>
    Sitio,

    Familia,
    Almacen,
}

/// <summary>Un renglón de la valoración: un artículo, un sitio suyo, una familia o un almacén.</summary>
/// <param name="Nombre">El del artículo, la familia o el almacén.</param>
/// <param name="Cantidad">Null al agrupar por familia o por almacén: cada artículo lleva su unidad.</param>
/// <param name="Coste">Por unidad, con el método de la empresa.</param>
/// <param name="Articulos">De cuántos artículos es.</param>
public sealed record RenglonValoracionDto(Guid? ProductoId, string? Codigo, string Nombre, string? Familia, string? Unidad, decimal? Cantidad, decimal? Coste, decimal Valor, int Articulos)
{
    public string? Almacen { get; init; }

    public string? Ubicacion { get; init; }

    public string? Lote { get; init; }

    public Guid? LoteId { get; init; }

    public DateOnly? Caducidad { get; init; }

    /// <summary>A cuánto entró ese lote. Null si no se sabe.</summary>
    public decimal? CosteLote { get; init; }

    /// <summary>Qué parte es del total, en %.</summary>
    public decimal Porcentaje { get; init; }
}

/// <param name="Fecha">Lo que había al acabar ese día.</param>
/// <param name="Filtros">Lo que se ha elegido, escrito.</param>
/// <param name="Negativos">Cuántos artículos están en negativo en algún sitio: restan valor.</param>
/// <param name="SinCoste">Cuántos tienen existencias y no se sabe lo que cuestan: valen 0.</param>
public sealed record ValoracionAlmacenDto(DateOnly Fecha, MetodoValoracion Metodo, DetalleValoracion Detalle, IReadOnlyList<string> Filtros, IReadOnlyList<RenglonValoracionDto> Filas, decimal Valor, int Articulos, int Negativos,
    int SinCoste);

// ---------------------------------------------------------------------------- Entradas y salidas

/// <summary>Lo que se ha movido de un artículo, o de una familia, entre dos fechas. Lo que sale va en negativo.</summary>
/// <param name="ProductoId">Null = el renglón es de una familia: solo valen los importes.</param>
/// <param name="CambioDeValor">Lo que ha cambiado el valor de lo que ya había, porque se compró a otro precio.</param>
public sealed record RenglonMovimientosDto(Guid? ProductoId, string? Codigo, string Nombre, string? Familia, string? Unidad, int Articulos, Movido Inicial, Movido Compras, Movido Fabricado, Movido OtrasEntradas, Movido Ventas,
    Movido Componentes, Movido Consumos, Movido Bajas, Movido Regularizaciones, Movido Traspasos, decimal CambioDeValor, Movido Final);

public sealed record MovimientosDePeriodoDto(DateOnly Desde, DateOnly Hasta, MetodoValoracion Metodo, IReadOnlyList<string> Filtros, IReadOnlyList<RenglonMovimientosDto> Filas, RenglonMovimientosDto Total);

// ---------------------------------------------------------------------------- Rotación

/// <summary>Lo que se mueve un artículo.</summary>
/// <param name="Medio">Lo que ha habido de media cada día del periodo, desde el primero en que lo hubo.</param>
/// <param name="Salidas">Lo vendido, lo consumido y lo gastado en fabricar; de un almacén, también lo que se lleva a otros. Las mermas no cuentan.</param>
/// <param name="Rotacion">Cuántas veces al año se renueva. Null si no ha habido existencias o se han contado menos de <see cref="InformesDeAlmacen.DiasMinimos"/> días.</param>
/// <param name="Cobertura">Para cuántos días hay, al ritmo al que ha ido saliendo. Null si no ha salido nada o se han contado pocos días.</param>
/// <param name="DiasParado">Los que lleva sin salir; si nunca ha salido, desde que entró. Null si no consta ningún movimiento.</param>
public sealed record RenglonRotacionDto(Guid ProductoId, string? Codigo, string Articulo, string? Familia, string Unidad, decimal Hay, decimal Valor, decimal Medio, decimal ValorMedio, decimal Salidas, decimal CosteSalidas,
    decimal? Rotacion, decimal? Cobertura, DateOnly? UltimaEntrada, DateOnly? UltimaSalida, int? DiasParado)
{
    /// <summary>Los días del periodo en que se ha medido: desde el primero en que lo hubo.</summary>
    public int Dias { get; init; }
}

/// <param name="Rotacion">La de todo el almacén, por su valor.</param>
/// <param name="SinSalidas">Lo que vale lo que hay y no se ha movido en el periodo.</param>
public sealed record RotacionAlmacenDto(DateOnly Desde, DateOnly Hasta, MetodoValoracion Metodo, IReadOnlyList<string> Filtros, IReadOnlyList<RenglonRotacionDto> Filas, decimal Valor, decimal ValorMedio, decimal CosteSalidas,
    decimal? Rotacion, decimal SinSalidas);

/// <summary>Lo que valen las existencias a una fecha, lo que ha entrado y salido en un periodo y lo que rotan.</summary>
public sealed class InformesDeAlmacen
{
    private readonly ILibroAlmacen _libro;
    private readonly IConsultaProductos _productos;
    private readonly IConsultaFamilias _familias;
    private readonly IRepositorioAlmacenes _almacenes;
    private readonly IReloj _reloj;

    public InformesDeAlmacen(ILibroAlmacen libro, IConsultaProductos productos, IConsultaFamilias familias, IRepositorioAlmacenes almacenes, IReloj reloj)
    {
        _libro = libro;
        _productos = productos;
        _familias = familias;
        _almacenes = almacenes;
        _reloj = reloj;
    }

    private sealed record Elegidos(IReadOnlyDictionary<Guid, ProductoDto> Articulos, IReadOnlyDictionary<Guid, string> Ramas, IReadOnlyDictionary<Guid, string> Almacenes, List<string> Filtros)
    {
        public string? Familia(ProductoDto p) => p.FamiliaId is { } f ? Ramas.GetValueOrDefault(f) : null;
    }

    /// <param name="fecha">Null = lo que hay ahora.</param>
    /// <param name="actividades">Actividades de los artículos que puede ver el usuario. Null = todos.</param>
    public async Task<ValoracionAlmacenDto> ValoracionAsync(Guid empresaId, Guid grupoId, DateOnly? fecha, DetalleValoracion detalle, FiltroInformeAlmacen f, IReadOnlyCollection<Guid>? actividades = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(f);
        var e = await ElegirAsync(grupoId, f, actividades, ct).ConfigureAwait(false);
        var (metodo, todos) = await _libro.SitiosAsync(empresaId, fecha is { } d && d < _reloj.Hoy ? fecha : null, ct).ConfigureAwait(false);
        var sitios = todos.Where(s => (f.AlmacenId is null || s.AlmacenId == f.AlmacenId) && e.Articulos.ContainsKey(s.ProductoId)).ToList();
        var total = Redondeo.Dos(sitios.Sum(s => s.Valor));

        RenglonValoracionDto DeArticulo(IEnumerable<SitioValorado> suyos)
        {
            var lista = suyos.ToList();
            var p = e.Articulos[lista[0].ProductoId];
            return new RenglonValoracionDto(p.Id, p.Referencia, ConVariante(p), e.Familia(p), p.Unidad, ReglaReparto.Redondear(lista.Sum(s => s.Cantidad)), lista[0].Coste, Redondeo.Dos(lista.Sum(s => s.Valor)), 1);
        }

        RenglonValoracionDto DeVarios(string nombre, IEnumerable<SitioValorado> suyos)
        {
            var lista = suyos.ToList();
            return new RenglonValoracionDto(null, null, nombre, null, null, null, null, Redondeo.Dos(lista.Sum(s => s.Valor)), lista.Select(s => s.ProductoId).Distinct().Count());
        }

        string Almacen(Guid id) => e.Almacenes.GetValueOrDefault(id, "(almacén)");
        var filas = detalle switch
        {
            DetalleValoracion.ArticuloAlmacen => sitios.GroupBy(s => (s.ProductoId, s.AlmacenId)).Select(g => DeArticulo(g) with { Almacen = Almacen(g.Key.AlmacenId) }),
            DetalleValoracion.Sitio => sitios.Select(s => DeArticulo([s]) with { Almacen = Almacen(s.AlmacenId), Ubicacion = s.Ubicacion, Lote = s.Lote, LoteId = s.LoteId, Caducidad = s.Caducidad, CosteLote = s.CosteLote }),
            DetalleValoracion.Familia => sitios.GroupBy(s => e.Familia(e.Articulos[s.ProductoId]) ?? SinFamilia).Select(g => DeVarios(g.Key, g)),
            DetalleValoracion.Almacen => sitios.GroupBy(s => s.AlmacenId).Select(g => DeVarios(Almacen(g.Key), g)),
            _ => sitios.GroupBy(s => s.ProductoId).Select(DeArticulo),
        };
        var ordenadas = filas.Where(r => r.Cantidad is null or not 0m || r.Valor != 0m).Select(r => r with { Porcentaje = total == 0m ? 0m : Redondeo.Dos(r.Valor * 100m / total) })
            .OrderBy(r => Plano(r.Nombre), StringComparer.Ordinal).ThenBy(r => r.Codigo, StringComparer.Ordinal).ThenBy(r => r.Almacen, StringComparer.CurrentCultureIgnoreCase).ThenBy(r => r.Ubicacion, StringComparer.Ordinal)
            .ThenBy(r => r.Caducidad ?? DateOnly.MaxValue).ThenBy(r => r.Lote, StringComparer.Ordinal).ToList();
        return new ValoracionAlmacenDto(fecha ?? _reloj.Hoy, metodo, detalle, e.Filtros, ordenadas, total, sitios.Select(s => s.ProductoId).Distinct().Count(),
            sitios.Where(s => s.Cantidad < 0m).Select(s => s.ProductoId).Distinct().Count(), sitios.Where(s => s is { Cantidad: > 0m, Coste: 0m }).Select(s => s.ProductoId).Distinct().Count());
    }

    /// <param name="porFamilia">Un renglón por familia, solo con importes.</param>
    public async Task<MovimientosDePeriodoDto> MovimientosAsync(Guid empresaId, Guid grupoId, DateOnly desde, DateOnly hasta, bool porFamilia, FiltroInformeAlmacen f, IReadOnlyCollection<Guid>? actividades = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(f);
        var e = await ElegirAsync(grupoId, f, actividades, ct).ConfigureAwait(false);
        var (metodo, resumenes) = await _libro.ResumirAsync(empresaId, desde, hasta, f.AlmacenId, ct).ConfigureAwait(false);
        var filas = resumenes.Where(r => e.Articulos.ContainsKey(r.ProductoId)).Select(r =>
        {
            var p = e.Articulos[r.ProductoId];
            return new RenglonMovimientosDto(p.Id, p.Referencia, ConVariante(p), e.Familia(p), p.Unidad, 1, r.Inicial, r.De(ClaseMovimiento.Compra), r.De(ClaseMovimiento.Fabricado), r.De(ClaseMovimiento.OtraEntrada),
                r.De(ClaseMovimiento.Venta), r.De(ClaseMovimiento.Componente), r.De(ClaseMovimiento.Consumo), r.De(ClaseMovimiento.Baja), r.De(ClaseMovimiento.Regularizacion),
                r.De(ClaseMovimiento.TraspasoEntrada) + r.De(ClaseMovimiento.TraspasoSalida), r.CambioDeValor, r.Final);
        }).ToList();
        var total = Sumar("Total", filas);
        var salen = porFamilia ? filas.GroupBy(r => r.Familia ?? SinFamilia).Select(g => Sumar(g.Key, g.ToList())) : filas;
        return new MovimientosDePeriodoDto(desde, hasta, metodo, e.Filtros, salen.OrderBy(r => Plano(r.Nombre), StringComparer.Ordinal).ThenBy(r => r.Codigo, StringComparer.Ordinal).ToList(), total);
    }

    /// <param name="paradosDias">Solo lo que hay y lleva al menos esos días sin salir. Null = todo.</param>
    public async Task<RotacionAlmacenDto> RotacionAsync(Guid empresaId, Guid grupoId, DateOnly desde, DateOnly hasta, int? paradosDias, FiltroInformeAlmacen f, IReadOnlyCollection<Guid>? actividades = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(f);
        var e = await ElegirAsync(grupoId, f, actividades, ct).ConfigureAwait(false);
        var (metodo, resumenes) = await _libro.ResumirAsync(empresaId, desde, hasta, f.AlmacenId, ct).ConfigureAwait(false);
        decimal dias = hasta.DayNumber - desde.DayNumber + 1;
        var filas = resumenes.Where(r => e.Articulos.ContainsKey(r.ProductoId)).Select(r =>
        {
            var p = e.Articulos[r.ProductoId];
            var fuera = r.De(ClaseMovimiento.Venta) + r.De(ClaseMovimiento.Componente) + r.De(ClaseMovimiento.Consumo) + r.De(ClaseMovimiento.TraspasoSalida);
            var (salidas, coste) = (Math.Max(0m, -fuera.Cantidad), Math.Max(0m, -fuera.Importe));
            return new RenglonRotacionDto(p.Id, p.Referencia, ConVariante(p), e.Familia(p), p.Unidad, r.Final.Cantidad, r.Final.Importe, r.Medio.Cantidad, r.Medio.Importe, salidas, coste, Rotacion(salidas, r.Medio.Cantidad, r.Dias),
                salidas > 0m && r.Final.Cantidad >= 0m && r.Dias >= DiasMinimos ? Math.Round(r.Final.Cantidad * r.Dias / salidas, 0, MidpointRounding.AwayFromZero) : null, r.UltimaEntrada, r.UltimaSalida,
                (r.UltimaSalida ?? r.UltimaEntrada) is { } ultima ? hasta.DayNumber - ultima.DayNumber : null) { Dias = r.Dias };
        }).Where(r => r.Hay != 0m || r.Salidas != 0m).Where(r => paradosDias is not { } n || (r.Hay > 0m && (r.DiasParado is null || r.DiasParado >= n)))
            .OrderByDescending(r => paradosDias is null ? 0 : r.DiasParado ?? int.MaxValue).ThenBy(r => Plano(r.Articulo), StringComparer.Ordinal).ThenBy(r => r.Codigo, StringComparer.Ordinal).ToList();
        if (paradosDias is { } parados)
        {
            e.Filtros.Add($"Sin salidas desde hace {parados} días o más");
        }

        var (medio, gastado) = (Redondeo.Dos(filas.Sum(r => r.ValorMedio * r.Dias) / dias), Redondeo.Dos(filas.Sum(r => r.CosteSalidas)));
        return new RotacionAlmacenDto(desde, hasta, metodo, e.Filtros, filas, Redondeo.Dos(filas.Sum(r => r.Valor)), medio, gastado, Rotacion(gastado, medio, dias),
            Redondeo.Dos(filas.Where(r => r is { Salidas: 0m, Hay: > 0m }).Sum(r => r.Valor)));
    }

    /// <summary>Con menos días contados no se saca lo que rotaría en un año: lo que entró ayer y hoy ha salido daría cientos de vueltas.</summary>
    public const int DiasMinimos = 15;

    /// <summary>Las veces al año que se renueva lo que hay de media.</summary>
    private static decimal? Rotacion(decimal salidas, decimal medio, decimal dias) => medio <= 0m || dias < DiasMinimos ? null : Redondeo.Dos(salidas / medio * 365m / dias);

    /// <summary>De varios artículos solo se suman los importes: cada uno lleva su unidad.</summary>
    private static RenglonMovimientosDto Sumar(string nombre, List<RenglonMovimientosDto> filas)
    {
        Movido De(Func<RenglonMovimientosDto, Movido> que) => new(0m, Redondeo.Dos(filas.Sum(r => que(r).Importe)));
        return new RenglonMovimientosDto(null, null, nombre, null, null, filas.Count, De(r => r.Inicial), De(r => r.Compras), De(r => r.Fabricado), De(r => r.OtrasEntradas), De(r => r.Ventas), De(r => r.Componentes),
            De(r => r.Consumos), De(r => r.Bajas), De(r => r.Regularizaciones), De(r => r.Traspasos), Redondeo.Dos(filas.Sum(r => r.CambioDeValor)), De(r => r.Final));
    }

    private async Task<Elegidos> ElegirAsync(Guid grupoId, FiltroInformeAlmacen f, IReadOnlyCollection<Guid>? actividades, CancellationToken ct)
    {
        var familias = await _familias.ListarAsync(ct).ConfigureAwait(false);
        var ramas = familias.ToDictionary(x => x.Id, x => x.RutaCompleta);
        var almacenes = (await _almacenes.ListarAsync(ct).ConfigureAwait(false)).ToDictionary(a => a.Id, a => a.Nombre);
        var subfamilias = f.FamiliaId is { } fam && fam != Guid.Empty ? ConSubfamilias(fam, familias) : null;
        var texto = string.IsNullOrWhiteSpace(f.Texto) ? null : Plano(f.Texto);
        bool Contiene(params string?[] donde) => texto is null || donde.Any(x => x is not null && Plano(x).Contains(texto, StringComparison.Ordinal));
        var elegidos = (await _productos.ListarAsync(grupoId, true, actividades, ct).ConfigureAwait(false))
            .Where(p => f.FamiliaId is null || (subfamilias is null ? p.FamiliaId is null : p.FamiliaId is { } id && subfamilias.Contains(id)))
            .Where(p => Contiene(p.Referencia, ConVariante(p), p.CodigoBarras)).ToDictionary(p => p.Id);
        var filtros = new List<string>();
        if (f.AlmacenId is { } almacen)
        {
            filtros.Add(almacenes.GetValueOrDefault(almacen, "(almacén)"));
        }

        if (f.FamiliaId is { } familia)
        {
            filtros.Add(familia == Guid.Empty ? SinFamilia : ramas.GetValueOrDefault(familia, "(familia)"));
        }

        if (texto is not null)
        {
            filtros.Add($"«{f.Texto!.Trim()}»");
        }

        return new Elegidos(elegidos, ramas, almacenes, filtros);
    }
}
