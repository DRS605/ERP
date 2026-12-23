using System.Globalization;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Calcula a la vez los precios de muchos artículos en una tarifa.</summary>
/// <param name="Valor">El porcentaje, el importe, el descuento o el margen.</param>
/// <param name="Desde">Primer día de los precios nuevos. Si hay una oferta en curso, empiezan cuando acaba.</param>
/// <param name="Hasta">Con fecha de fin son una oferta: al acabar vuelven los de antes.</param>
/// <param name="TarifaBaseId">La tarifa de la que se parte con <see cref="PartidaPrecio.OtraTarifa"/>.</param>
/// <param name="LineaIds">Solo estas líneas de la tarifa. Null = las de sus artículos.</param>
/// <param name="FamiliaId">Solo los artículos de esa familia y de sus subfamilias.</param>
/// <param name="MarcaId">Solo los artículos de esa marca.</param>
/// <param name="AnadirNuevos">También los artículos que se venden y no tienen precio en la tarifa.</param>
/// <param name="Multiplo">A múltiplos de cuánto se redondea (0,05…). 0 = cuatro decimales.</param>
/// <param name="Menos">Lo que se quita al múltiplo: 1 menos 0,01 termina en ,99.</param>
public sealed record CalcularPreciosComando(PartidaPrecio Partida, ModoCalculoPrecio Modo, decimal Valor, DateOnly Desde, DateOnly? Hasta = null, Guid? TarifaBaseId = null,
    IReadOnlyList<Guid>? LineaIds = null, Guid? FamiliaId = null, bool AnadirNuevos = false, decimal Multiplo = 0m, decimal Menos = 0m, bool HaciaArriba = false, bool Previsualizar = true, Guid? MarcaId = null);

/// <summary>Un precio antes o después del cálculo.</summary>
/// <param name="Precio">Null = el de la ficha del artículo, con la variación y el descuento.</param>
/// <param name="Neto">Lo que cuesta con todo. Null = depende de cada artículo, o falta el tipo de cambio.</param>
public sealed record PrecioCalculadoDto(decimal? Precio, decimal Variacion, decimal Descuento, decimal? Neto);

/// <summary>Un tramo por cantidad antes y después.</summary>
/// <param name="Antes">Null = no tenía precio.</param>
/// <param name="Margen">El que deja el precio nuevo sobre la venta, en %. Null = no se sabe el coste.</param>
public sealed record TramoCalculadoDto(decimal CantidadDesde, PrecioCalculadoDto? Antes, PrecioCalculadoDto Despues, decimal? Margen);

/// <summary>Cómo quedan los precios de un artículo, de una familia o de todos en la tarifa.</summary>
/// <param name="Partida">El precio o el coste del que se parte, en la divisa y la unidad de los precios. Null = cada tramo parte del suyo.</param>
/// <param name="Desde">Día en el que empiezan. Null = no cambian.</param>
/// <param name="Nueva">No tenía precio en la tarifa.</param>
/// <param name="Error">Por qué no se han podido calcular. Null = se han podido.</param>
public sealed record LineaCalculadaDto(AmbitoPrecio Ambito, Guid? ProductoId, Guid? FamiliaId, string Nombre, string? Codigo, string Unidad, decimal PrecioPor, decimal? Partida, DateOnly? Desde,
    bool Nueva, IReadOnlyList<TramoCalculadoDto> Tramos, IReadOnlyList<string> Avisos, string? Error);

/// <param name="Cambian">Líneas a las que cambia el precio, contando las nuevas.</param>
/// <param name="ConError">Las que no se han podido calcular: se quedan como están.</param>
public sealed record PreciosCalculadosDto(IReadOnlyList<LineaCalculadaDto> Lineas, int Cambian, int Nuevas, int ConError, bool Aplicado);

/// <summary>
/// Calcula en bloque los precios de una tarifa, o los especiales de un cliente: a partir de los que tienen, de la ficha, de otra tarifa
/// o del coste, con un porcentaje, un importe o el margen que se quiere. Los que no se pueden calcular se quedan como están y se dice por qué.
/// </summary>
public sealed class CalculoDeTarifa
{
    /// <summary>A partir de este tanto por ciento se avisa: suele ser un error al escribir el cambio.</summary>
    public const decimal VariacionLlamativa = 50m;

    private readonly IRepositorioTarifas _tarifas;
    private readonly IConsultaProductos _articulos;
    private readonly IRepositorioFamilias _familias;
    private readonly PreciosDeVenta _precios;
    private readonly IValoracionExistencias _costes;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public CalculoDeTarifa(IRepositorioTarifas tarifas, IConsultaProductos articulos, IRepositorioFamilias familias, PreciosDeVenta precios, IValoracionExistencias costes,
        IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _tarifas = tarifas;
        _articulos = articulos;
        _familias = familias;
        _precios = precios;
        _costes = costes;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>Calcula los precios y, si no es una previsualización, los pone y los anota en el histórico.</summary>
    public async Task<Resultado<PreciosCalculadosDto>> EjecutarAsync(Guid empresaId, Guid tarifaId, CalcularPreciosComando c, AutorCambio autor, CancellationToken ct = default) =>
        await _tarifas.ObtenerPorIdAsync(tarifaId, ct).ConfigureAwait(false) is { } tarifa ? await EjecutarAsync(empresaId, tarifa, c, autor, ct).ConfigureAwait(false)
            : Resultado.Fallo<PreciosCalculadosDto>(NoExisteTarifa);

    internal async Task<Resultado<PreciosCalculadosDto>> EjecutarAsync(Guid empresaId, Tarifa tarifa, CalcularPreciosComando c, AutorCambio autor, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(autor);
        if (Comprobar(c, tarifa) is { } error)
        {
            return Resultado.Fallo<PreciosCalculadosDto>(error);
        }

        var otra = c.Partida == PartidaPrecio.OtraTarifa ? await _tarifas.ObtenerPorIdAsync(c.TarifaBaseId!.Value, ct).ConfigureAwait(false) : null;
        if (c.Partida == PartidaPrecio.OtraTarifa && otra is not { EsEspecial: false })
        {
            return Resultado.Fallo<PreciosCalculadosDto>(NoExisteTarifa);
        }

        var familias = await FamiliasAsync(tarifa.GrupoId, ct).ConfigureAwait(false);
        var articulos = (await _articulos.ListarAsync(tarifa.GrupoId, incluirInactivos: true, ct: ct).ConfigureAwait(false)).ToDictionary(a => a.Id);
        var deLaOtra = otra is null ? null
            : (await _tarifas.LineasAsync(otra.Id, ct).ConfigureAwait(false)).Where(l => l.ProductoId is not null).ToDictionary(l => l.ProductoId!.Value);
        var (lineas, nuevas) = Elegir(tarifa, await _tarifas.LineasParaCambiarAsync(tarifa.Id, ct).ConfigureAwait(false), deLaOtra, c, articulos, familias);
        var suyos = lineas.Concat(nuevas).Select(l => l.ProductoId is { } p ? articulos.GetValueOrDefault(p) : null).OfType<ProductoDto>().ToList();
        var partida = await PartidaAsync(empresaId, tarifa, otra, deLaOtra, c, suyos, ct).ConfigureAwait(false);
        if (c.Partida != PartidaPrecio.Suyo && partida.Tasa is not > 0m)
        {
            return Resultado.Fallo<PreciosCalculadosDto>(Error.Validacion("precio_venta.falta_cambio", $"Falta el tipo de cambio de {tarifa.Divisa} el {c.Desde:dd/MM/yyyy}."));
        }

        var vistas = new List<LineaCalculadaDto>();
        var cambios = new List<CambioPrecioVenta>();
        var detalle = Explicar(c, otra);
        foreach (var (linea, nueva) in lineas.Select(l => (l, false)).Concat(nuevas.Select(l => (l, true))))
        {
            var articulo = linea.ProductoId is { } p ? articulos.GetValueOrDefault(p) : null;
            var antes = FotoPrecios.De(linea);
            var vista = Calcular(tarifa, linea, nueva, articulo, familias, partida, c);
            vistas.Add(vista);
            if (vista.Desde is null)
            {
                continue;
            }

            if (nueva)
            {
                _tarifas.AgregarLinea(linea);
            }

            cambios.AddRange(CambioPrecioVenta.Entre(linea, antes, FotoPrecios.De(linea), ProcesoPrecio.Modificacion, autor, _reloj.AhoraUtc, detalle));
        }

        if (!c.Previsualizar && vistas.Exists(v => v.Desde is not null))
        {
            _tarifas.Registrar(cambios);
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return Resultado.Ok(new PreciosCalculadosDto(vistas.OrderByDescending(v => v.Ambito).ThenBy(v => v.Nombre, StringComparer.OrdinalIgnoreCase).ToList(),
            vistas.Count(v => v.Desde is not null), vistas.Count(v => v.Nueva && v.Desde is not null), vistas.Count(v => v.Error is not null), !c.Previsualizar));
    }

    private static Error? Comprobar(CalcularPreciosComando c, Tarifa tarifa)
    {
        var deCoste = c.Partida is PartidaPrecio.Coste or PartidaPrecio.CosteMedio or PartidaPrecio.UltimaCompra;
        return !Enum.IsDefined(c.Partida) || !Enum.IsDefined(c.Modo) ? No("precios.modo_no_valido", "Indica cómo se calculan los precios.")
            : c.LineaIds is { Count: 0 } ? No("precios.sin_articulos", "Elige al menos un precio.")
            : c.Hasta < c.Desde ? No("precio_venta.vigencia_no_valida", "La fecha de fin es anterior a la de inicio.")
            : c.Modo is ModoCalculoPrecio.Margen or ModoCalculoPrecio.MargenFamilia && !deCoste ? No("precios.margen_sin_coste", "El margen se calcula sobre un coste.")
            : c.Modo == ModoCalculoPrecio.Margen && c.Valor is >= 100m or <= -1000m ? No("precios.margen_no_valido", "El margen sobre la venta tiene que ser menor que el 100 %.")
            : c.Modo == ModoCalculoPrecio.Descuento && c.Partida != PartidaPrecio.Suyo ? No("precios.descuento_sin_precio", "El descuento se cambia a los precios que ya tiene la tarifa.")
            : c.Modo == ModoCalculoPrecio.Descuento && c.Valor is < 0m or > 100m ? No("precio_venta.descuento_no_valido", "El descuento va de 0 a 100.")
            : c.Modo == ModoCalculoPrecio.Porcentaje && c.Valor <= -100m ? No("precios.porcentaje_no_valido", "Un precio no puede bajar un 100 % o más.")
            : !new RedondeoComercial(c.Multiplo, c.Menos).EsValido ? No("precios.redondeo_no_valido", "El redondeo no es válido.")
            : c.Partida == PartidaPrecio.Suyo && c.AnadirNuevos ? No("precios.partida_sin_precio", "Los artículos nuevos no tienen precio en la tarifa: parte de la ficha, del coste o de otra tarifa.")
            : c is { Partida: PartidaPrecio.Suyo, Modo: ModoCalculoPrecio.Porcentaje or ModoCalculoPrecio.Importe, Valor: 0m, Multiplo: 0m }
                ? No("precios.sin_cambio", "Indica cuánto cambian los precios.")
            : c.Partida == PartidaPrecio.OtraTarifa && c.TarifaBaseId is null ? No("precios.sin_tarifa", "Elige la tarifa de la que se parte.")
            : c.TarifaBaseId == tarifa.Id && c.Partida == PartidaPrecio.OtraTarifa ? No("precios.misma_tarifa", "Para partir de sus propios precios, elige «El que tienen».")
            : null;
    }

    /// <summary>Las líneas de la tarifa que se calculan y otras nuevas, aún sin precio, para los artículos que no la tienen.</summary>
    private (List<LineaPrecioVenta> Lineas, List<LineaPrecioVenta> Nuevas) Elegir(Tarifa tarifa, IReadOnlyList<LineaPrecioVenta> todas, Dictionary<Guid, LineaPrecioVenta>? deLaOtra, CalcularPreciosComando c,
        Dictionary<Guid, ProductoDto> articulos, IReadOnlyDictionary<Guid, FamiliaDto> familias)
    {
        if (c.LineaIds is { } elegidas)
        {
            var ids = elegidas.ToHashSet();
            return (todas.Where(l => ids.Contains(l.Id)).ToList(), []);
        }

        // Un descuento se puede cambiar también en los precios de una familia o de todos, si no se pide una marca. Lo demás se calcula artículo por artículo.
        bool Suyo(ProductoDto a) => (c.MarcaId is null || a.MarcaId == c.MarcaId) && EnFamilia(a.FamiliaId, c.FamiliaId, familias);
        bool Entra(LineaPrecioVenta l) => l.ProductoId is { } p ? articulos.TryGetValue(p, out var a) && a.Activo && Suyo(a)
            : c.Modo == ModoCalculoPrecio.Descuento && c.MarcaId is null && (c.FamiliaId is null || (l.FamiliaId is not null && EnFamilia(l.FamiliaId, c.FamiliaId, familias)));
        var conPrecio = todas.Select(l => l.ProductoId).OfType<Guid>().ToHashSet();
        var nuevas = !c.AnadirNuevos ? [] : JuntarVariantes(articulos.Values
            // Las variantes toman el precio de su artículo si lo tiene; el artículo con variantes no se vende él mismo.
            .Where(a => a is { Activo: true, SeVende: true, EsPlantilla: false } && !conPrecio.Contains(a.Id) && !(a.ProductoPadreId is { } padre && conPrecio.Contains(padre))
                && Suyo(a)), articulos, deLaOtra, c.Partida)
            .Select(a => LineaPrecioVenta.DeArticulo(tarifa, a.Id, a.Unidad, 1m, _reloj)).ToList();
        return (todas.Where(Entra).ToList(), nuevas);
    }

    // Las variantes que parten todas de lo mismo llevan un solo precio: el de su artículo.
    private static IEnumerable<ProductoDto> JuntarVariantes(IEnumerable<ProductoDto> sueltos, Dictionary<Guid, ProductoDto> articulos, Dictionary<Guid, LineaPrecioVenta>? deLaOtra, PartidaPrecio partida) =>
        sueltos.GroupBy(a => a.ProductoPadreId).SelectMany(g => g.Key is { } id && articulos.GetValueOrDefault(id) is { Activo: true } padre
            && g.All(v => v.Unidad == padre.Unidad && v.FamiliaId == padre.FamiliaId && v.PorcentajeIva == padre.PorcentajeIva && partida switch
            {
                PartidaPrecio.OtraTarifa => !deLaOtra!.ContainsKey(v.Id) && (deLaOtra.ContainsKey(padre.Id) || v.PrecioUnitario == padre.PrecioUnitario),
                PartidaPrecio.Ficha => v.PrecioUnitario == padre.PrecioUnitario,
                PartidaPrecio.Coste => v.PrecioCompra == padre.PrecioCompra,
                _ => false, // en el almacén cada una tiene su coste
            }) ? [padre] : g.AsEnumerable());

    private static bool EnFamilia(Guid? familia, Guid? buscada, IReadOnlyDictionary<Guid, FamiliaDto> familias)
    {
        for (var nivel = 0; buscada is not null && familia != buscada; nivel++)
        {
            if (familia is not { } f || nivel > 20)
            {
                return false;
            }

            familia = familias.GetValueOrDefault(f)?.PadreId;
        }

        return true;
    }

    /// <summary>De dónde salen los precios de partida.</summary>
    /// <param name="Tasa">Lo que vale en euros la divisa de la tarifa. Null = falta el tipo de cambio.</param>
    /// <param name="Costes">Los del almacén, si se parte de ellos.</param>
    /// <param name="Otra">Los precios de la otra tarifa y en qué unidad los lleva cada artículo.</param>
    private sealed record Partidas(decimal? Tasa, IReadOnlyDictionary<Guid, decimal>? Costes, LibroPrecios? Otra, IReadOnlyDictionary<Guid, LineaPrecioVenta>? LineasOtra);

    private async Task<Partidas> PartidaAsync(Guid empresaId, Tarifa tarifa, Tarifa? otra, Dictionary<Guid, LineaPrecioVenta>? deLaOtra, CalcularPreciosComando c, IReadOnlyList<ProductoDto> articulos,
        CancellationToken ct)
    {
        var tasa = (await _precios.TasasAsync(empresaId, [tarifa.Divisa], c.Desde, ct).ConfigureAwait(false))[tarifa.Divisa];
        var costes = c.Partida is PartidaPrecio.CosteMedio or PartidaPrecio.UltimaCompra
            ? await _costes.CostesAsync(empresaId, c.Partida == PartidaPrecio.CosteMedio ? MetodoValoracion.Pmp : MetodoValoracion.UltimaCompra, ct).ConfigureAwait(false) : null;
        if (otra is null)
        {
            return new Partidas(tasa, costes, null, null);
        }

        // Todos los artículos y no solo los elegidos: una tarifa grande no cabe en los parámetros de una consulta.
        var libro = await _precios.AbrirAsync(empresaId, [(otra, OrigenPrecioVenta.Tarifa)], c.Desde, articulos.Count > 500 ? null : articulos, ct).ConfigureAwait(false);
        return new Partidas(tasa, null, libro, deLaOtra);
    }

    private LineaCalculadaDto Calcular(Tarifa tarifa, LineaPrecioVenta linea, bool nueva, ProductoDto? articulo, IReadOnlyDictionary<Guid, FamiliaDto> familias, Partidas partidas, CalcularPreciosComando c)
    {
        var familia = linea.FamiliaId is { } fid ? familias.GetValueOrDefault(fid) : null;
        LineaCalculadaDto Vista(IReadOnlyList<TramoCalculadoDto> tramos, decimal? partida = null, DateOnly? desde = null, IReadOnlyList<string>? avisos = null, string? error = null) =>
            new(linea.Ambito, linea.ProductoId, linea.FamiliaId, articulo?.Nombre ?? familia?.RutaCompleta ?? (linea.Ambito == AmbitoPrecio.Todos ? "Todos los artículos" : "(eliminado)"),
                articulo?.Referencia ?? familia?.Codigo, linea.Unidad, linea.PrecioPor, partida, desde, nueva, tramos, avisos ?? [], error);

        if (nueva && partidas.LineasOtra?.GetValueOrDefault(articulo!.Id) is { } deBase)
        {
            // Los precios nuevos van en la unidad de la tarifa de partida: 3,15 € cada 1.000 no caben en el de una unidad.
            linea.AmpliarUnidad(deBase.Unidad, articulo.FactorDe(deBase.Unidad), deBase.PrecioPor, 1m, _reloj);
        }

        var (inicio, anterior) = linea.ListaAnterior(c.Desde, c.Hasta);
        var antes = anterior.Select(p => p.Datos).ToList();
        var avisos = new List<string>();
        var (tramos, partida, error) = c.Partida == PartidaPrecio.Suyo ? DelSuyo(antes, c)
            : articulo is null ? ([], null, "Los precios de una familia o de todos no salen de un coste ni de otra tarifa: ponlos en su línea.")
            : Tramos(tarifa, linea, articulo, familias, partidas, c, avisos);
        if (error is not null)
        {
            return Vista([], partida, error: error);
        }

        var suyos = antes.Count;
        var posteriores = linea.SiguienteLista(inicio);
        var puesta = linea.PonerLista(c.Desde, c.Hasta, tramos, ProcesoPrecio.Modificacion, _reloj);
        if (puesta.EsFallo)
        {
            return Vista([], partida, error: puesta.Error.Mensaje);
        }

        decimal? coste = articulo is null ? null : partidas.Costes?.TryGetValue(articulo.Id, out var delAlmacen) == true ? delAlmacen : articulo.PrecioCompra;
        var vistos = tramos.Select(t => Tramo(tarifa, linea, articulo, partidas.Tasa, antes, t, coste)).ToList();
        if (puesta.Valor is null)
        {
            return Vista(vistos, partida);
        }

        avisos.InsertRange(0, AvisosDeFechas(c.Desde, inicio, c.Hasta, posteriores));
        if (suyos > tramos.Count)
        {
            avisos.Add($"Tenía {suyos} precios por cantidad.");
        }

        if (vistos.Exists(t => t.Margen < 0m))
        {
            avisos.Add("Queda por debajo del coste.");
        }

        if (vistos.Exists(t => t.Antes?.Neto > 0m && t.Despues.Neto is { } n && Math.Abs((n / t.Antes.Neto.Value) - 1m) * 100m > VariacionLlamativa))
        {
            avisos.Add("Cambia mucho: compruébalo.");
        }

        return Vista(vistos, partida, puesta.Valor, avisos);
    }

    internal static List<string> AvisosDeFechas(DateOnly pedido, DateOnly inicio, DateOnly? hasta, DateOnly? siguiente)
    {
        var avisos = new List<string>();
        if (inicio > pedido)
        {
            avisos.Add($"Está de oferta hasta el {inicio.AddDays(-1):dd/MM/yyyy}: el precio nuevo empieza después.");
        }

        if (hasta is null && siguiente is { } otra)
        {
            avisos.Add($"Ya tiene puesto otro precio desde el {otra:dd/MM/yyyy}.");
        }

        return avisos;
    }

    /// <summary>Los tramos que ya tiene, cada uno con su cambio.</summary>
    private static (List<DatosPrecioVenta> Tramos, decimal? Partida, string? Error) DelSuyo(List<DatosPrecioVenta> antes, CalcularPreciosComando c)
    {
        if (antes.Count == 0)
        {
            return ([], null, "No tiene ningún precio que cambiar.");
        }

        if (c.Modo == ModoCalculoPrecio.Descuento)
        {
            return (antes.ConvertAll(p => p with { Descuento = c.Valor }), null, null);
        }

        if (antes.Exists(p => p.Precio is null))
        {
            return ([], null, "No es un precio fijo: cambia solo cuando cambia el de partida.");
        }

        var tramos = new List<DatosPrecioVenta>();
        foreach (var p in antes)
        {
            if (CalculoPrecioVenta.Calcular(p.Precio!.Value, c.Modo, c.Valor, Comercial(c)) is not { } precio)
            {
                return ([], null, "El precio quedaría por debajo de cero.");
            }

            tramos.Add(p with { Precio = precio });
        }

        return (tramos, null, null);
    }

    /// <summary>Los tramos que salen de la ficha, del coste o de otra tarifa, en la divisa y la unidad de la línea.</summary>
    private static (List<DatosPrecioVenta> Tramos, decimal? Partida, string? Error) Tramos(Tarifa tarifa, LineaPrecioVenta linea, ProductoDto articulo, IReadOnlyDictionary<Guid, FamiliaDto> familias,
        Partidas partidas, CalcularPreciosComando c, List<string> avisos)
    {
        var factor = articulo.FactorDe(linea.Unidad);
        // De euros y sin IVA por unidad base a como van escritos los precios de la línea.
        decimal EnLinea(decimal euros) => euros * linea.PrecioPor * factor * (tarifa.PreciosConIva ? 1m + (articulo.PorcentajeIva / 100m) : 1m) / partidas.Tasa!.Value;
        var valor = c.Modo != ModoCalculoPrecio.MargenFamilia ? c.Valor
            : articulo.FamiliaId is { } f ? familias.GetValueOrDefault(f)?.Efectivos.MargenObjetivo : null;
        if (valor is null)
        {
            return ([], null, articulo.FamiliaId is null ? "No tiene familia." : "Su familia no dice qué margen se quiere.");
        }

        if (partidas.Otra is { } otra)
        {
            // Donde la otra tarifa no llega sale el precio de la ficha: eso no es su precio.
            var escala = otra.Escala(articulo).Where(t => t.Precio.TarifaId is not null).ToList();
            if (escala.Count == 0)
            {
                return ([], null, otra.Precio(articulo, 1m).FaltaCambio is { } divisa ? $"Falta el tipo de cambio de {divisa}." : "No tiene precio en la tarifa de la que se parte.");
            }

            if (escala.Select(t => t.Precio.Hasta).Min() is { } fin && (c.Hasta is null || c.Hasta > fin))
            {
                avisos.Add($"En la tarifa de la que se parte es una oferta hasta el {fin:dd/MM/yyyy}.");
            }

            var suyos = escala.Select(t => (t.Desde, t.Precio.Descuento, Precio: CalculoPrecioVenta.Calcular(EnLinea(t.Precio.Precio), c.Modo, valor.Value, Comercial(c)))).ToList();
            return suyos.Exists(t => t.Precio is null) ? ([], null, "El precio quedaría por debajo de cero.")
                : (suyos.ConvertAll(t => new DatosPrecioVenta(t.Precio, t.Descuento, CantidadDesde: Math.Round(t.Desde / factor, 3, MidpointRounding.AwayFromZero))), escala.Count == 1 ? Redondeo.Precio(EnLinea(escala[0].Precio.Neto)) : null, null);
        }

        var deCoste = c.Partida != PartidaPrecio.Ficha;
        var euros = deCoste ? articulo.PrecioCompra : articulo.PrecioUnitario;
        if (partidas.Costes is { } costes)
        {
            if (costes.TryGetValue(articulo.Id, out var delAlmacen))
            {
                euros = delAlmacen;
            }
            else if (euros > 0m)
            {
                avisos.Add("Aún no ha entrado en el almacén: se parte del coste de su ficha.");
            }
        }

        if (euros <= 0m)
        {
            return ([], null, deCoste ? "No tiene coste." : "No tiene precio en su ficha.");
        }

        var partida = EnLinea(euros);
        return CalculoPrecioVenta.Calcular(partida, c.Modo, valor.Value, Comercial(c)) is { } precio
            ? ([new DatosPrecioVenta(precio)], Redondeo.Precio(partida), null) : ([], Redondeo.Precio(partida), "El precio quedaría por debajo de cero.");
    }

    private static RedondeoComercial Comercial(CalcularPreciosComando c) => new(c.Multiplo, c.Menos, c.HaciaArriba);

    private static TramoCalculadoDto Tramo(Tarifa tarifa, LineaPrecioVenta linea, ProductoDto? articulo, decimal? tasa, List<DatosPrecioVenta> antes, DatosPrecioVenta nuevo, decimal? coste)
    {
        var previo = antes.FindLast(p => p.CantidadDesde <= nuevo.CantidadDesde) ?? antes.FirstOrDefault();
        var despues = Con(nuevo);
        decimal? margen = null;
        if (articulo is not null && coste > 0m && tasa > 0m && despues.Neto > 0m)
        {
            var euros = despues.Neto.Value / linea.PrecioPor / articulo.FactorDe(linea.Unidad) / (tarifa.PreciosConIva ? 1m + (articulo.PorcentajeIva / 100m) : 1m) * tasa.Value;
            margen = Redondeo.Dos((euros - coste.Value) / euros * 100m);
        }

        return new TramoCalculadoDto(nuevo.CantidadDesde, previo is null ? null : Con(previo), despues, margen);

        PrecioCalculadoDto Con(DatosPrecioVenta p) => new(p.Precio, p.Variacion, p.Descuento, p.Precio is { } v ? Redondeo.Precio(v * (1m - (p.Descuento / 100m))) : null);
    }

    /// <summary>Cómo se han calculado, para el histórico: «Coste con un margen del 30 %, hasta 31/12/2026».</summary>
    private static string Explicar(CalcularPreciosComando c, Tarifa? otra)
    {
        var de = c.Partida switch
        {
            PartidaPrecio.Ficha => "Precio de la ficha",
            PartidaPrecio.OtraTarifa => $"Tarifa {otra!.Nombre}",
            PartidaPrecio.Coste => "Coste de la ficha",
            PartidaPrecio.CosteMedio => "Coste medio",
            PartidaPrecio.UltimaCompra => "Última compra",
            _ => "",
        };
        return Explicar(de, c.Modo, c.Valor, Comercial(c));
    }

    /// <summary>«Coste medio con un margen del 30 %, terminado en ,99».</summary>
    /// <param name="de">De qué se parte. Vacío = del precio que había.</param>
    internal static string Explicar(string de, ModoCalculoPrecio modo, decimal cuanto, RedondeoComercial comercial)
    {
        var signo = cuanto < 0m ? "−" : "+";
        var valor = Numero(Math.Abs(cuanto));
        var cambio = modo switch
        {
            ModoCalculoPrecio.Porcentaje => cuanto == 0m ? "" : $"{signo}{valor} %",
            ModoCalculoPrecio.Importe => cuanto == 0m ? "" : $"{signo}{valor}",
            ModoCalculoPrecio.Descuento => $"Descuento del {valor} %",
            ModoCalculoPrecio.Margen => $"con un margen del {Numero(cuanto)} %",
            _ => "con el margen de su familia",
        };
        var redondeo = comercial.Multiplo == 0m ? "" : comercial.Menos == 0m ? $", a múltiplos de {Numero(comercial.Multiplo)}" : $", terminado en {Numero(comercial.Multiplo - comercial.Menos).TrimStart('0')}";
        return $"{$"{de} {cambio}".Trim()}{redondeo}".TrimStart(',', ' ') is { Length: > 0 } texto ? char.ToUpperInvariant(texto[0]) + texto[1..] : "Sin cambios";
    }

    private static string Numero(decimal n) => n.ToString("0.####", CultureInfo.InvariantCulture).Replace('.', ',');

    private async Task<IReadOnlyDictionary<Guid, FamiliaDto>> FamiliasAsync(Guid grupoId, CancellationToken ct)
    {
        var porId = (await _familias.ListarTodasAsync(grupoId, ct).ConfigureAwait(false)).ToDictionary(f => f.Id);
        return porId.Values.ToDictionary(f => f.Id, f => FamiliaDto.Desde(f, porId));
    }

    private static Error No(string codigo, string mensaje) => Error.Validacion(codigo, mensaje);

    private static Error NoExisteTarifa => Error.NoEncontrado("tarifa.no_encontrada", "La tarifa no existe.");
}
