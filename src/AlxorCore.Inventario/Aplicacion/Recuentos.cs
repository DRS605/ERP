using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Inventario.Aplicacion;

/// <summary>Una línea de un recuento, con su artículo.</summary>
/// <param name="StockTeorico">Lo que decía el programa. Null si se cuenta a ciegas y no se ha dado por contado.</param>
/// <param name="Diferencia">Contado − teórico: lo que se suma o se quita al regularizar.</param>
/// <param name="StockActual">Lo que hay ahora en ese sitio (mientras el recuento está en curso). Si no es lo de la foto, se ha movido después y la diferencia se suma a esto.</param>
/// <param name="ConteoAnterior">Lo que se contó la vez anterior, si se ha mandado contar otra vez.</param>
/// <param name="Anadida">No estaba en la hoja: ha aparecido al contar.</param>
/// <param name="CosteUnitario">Lo que vale cada unidad: ahora o, ya regularizado, entonces.</param>
/// <param name="Trazabilidad">«Ninguna», «Lote» o «Serie».</param>
public sealed record LineaRecuentoDto(Guid Id, Guid ProductoId, Guid? UbicacionId, string? UbicacionCodigo, string? Lote, decimal? StockTeorico, decimal? CantidadContada, bool Contada, decimal Diferencia,
    decimal? StockActual = null, int Orden = 0, string? Codigo = null, string Articulo = "", string? Unidad = null, string? Zona = null, bool Anadida = false, decimal? ConteoAnterior = null,
    Guid? ContadoPor = null, DateTimeOffset? ContadoEn = null, string? Observaciones = null, decimal? CosteUnitario = null, decimal? Importe = null, string Trazabilidad = "Ninguna", DateOnly? Caducidad = null)
{
    public string? ContadoPorNombre { get; init; }
}

/// <param name="Alcance">Qué se cuenta, si no es todo el almacén.</param>
/// <param name="Lineas">Cuántas líneas tiene.</param>
/// <param name="DiferenciaNeta">Unidades de más menos unidades de menos.</param>
/// <param name="ConDiferencia">Cuántas líneas contadas no cuadran.</param>
/// <param name="Falta">Lo que vale lo que falta (en positivo).</param>
/// <param name="Sobra">Lo que vale lo que sobra.</param>
/// <param name="SinVerTeorico">Es a ciegas y aún se está contando: lo que dice el programa y las diferencias no salen.</param>
public sealed record RecuentoDto(Guid Id, string Numero, Guid AlmacenId, string AlmacenNombre, string? Descripcion, string? Alcance, DateOnly Fecha, string Estado, bool Ciego, bool AlmacenEnMarcha, bool SinVerTeorico,
    Guid? CreadoPor, DateTimeOffset CreadoEn, Guid? AplicadoPor, DateTimeOffset? AplicadoEn, bool SinContarACero, Guid? RegularizacionId, string? RegularizacionNumero, bool RegularizacionAnulada,
    int Lineas, int Contadas, int ConDiferencia, decimal DiferenciaNeta, decimal Falta, decimal Sobra, IReadOnlyList<LineaRecuentoDto>? Detalle = null)
{
    public string? CreadoPorNombre { get; init; }

    public string? AplicadoPorNombre { get; init; }
}

/// <summary>Qué se va a contar. Lo que no se dice no filtra: sin nada, todo el almacén.</summary>
/// <param name="Fecha">De qué día es la foto. Null = hoy; si ya ha pasado, lo que había al acabar ese día.</param>
/// <param name="IncluirSinStock">También los sitios en los que ha habido y ahora no queda nada.</param>
/// <param name="Zona">Solo las ubicaciones de esa zona.</param>
/// <param name="UbicacionDesde">Solo desde esa ubicación, por código.</param>
/// <param name="Familias">Con sus subfamilias.</param>
/// <param name="SinContarDesde">Solo lo que no se ha contado desde ese día.</param>
/// <param name="Cuantos">Solo estos artículos: los que hace más que no se cuentan.</param>
/// <param name="Ciego">Quien cuenta no ve lo que dice el programa.</param>
/// <param name="AlmacenEnMarcha">Se cuenta con el almacén trabajando: cada línea se compara con lo que hay al anotarla.</param>
public sealed record AbrirRecuento(Guid AlmacenId, string? Descripcion = null, bool IncluirSinStock = false, DateOnly? Fecha = null, string? Zona = null, string? UbicacionDesde = null, string? UbicacionHasta = null,
    IReadOnlyList<Guid>? Familias = null, IReadOnlyList<Guid>? Articulos = null, DateOnly? SinContarDesde = null, int? Cuantos = null, bool Ciego = false, bool AlmacenEnMarcha = false);

/// <summary>Lo que saldría en el recuento, antes de abrirlo.</summary>
/// <param name="NuncaContados">Artículos que no se han contado nunca en ese almacén.</param>
public sealed record AlcanceRecuentoDto(int Lineas, int Articulos, int Ubicaciones, int NuncaContados, string? Alcance);

/// <param name="Cantidad">Null = borrar lo anotado.</param>
public sealed record ConteoLineaComando(Guid LineaId, decimal? Cantidad, string? Observaciones = null);

public sealed record RegistrarConteoComando(IReadOnlyList<ConteoLineaComando>? Lineas);

/// <summary>Algo que ha aparecido al contar y no estaba en la hoja.</summary>
/// <param name="Caducidad">De un lote que no tenía ficha.</param>
public sealed record AnadirLineaRecuento(Guid ProductoId, decimal Cantidad, Guid? UbicacionId = null, string? Lote = null, DateOnly? Caducidad = null, string? Observaciones = null);

/// <param name="SinContarACero">Lo que no se ha contado no está: se da por perdido. Si no, se queda como estaba.</param>
public sealed record AplicarRecuento(bool SinContarACero = false);

/// <param name="Lineas">Las que hay que contar otra vez. Vacía = solo seguir contando.</param>
public sealed record VolverAContarRecuento(IReadOnlyList<Guid>? Lineas = null);

/// <summary>Filtros de la lista de recuentos.</summary>
public sealed record FiltroRecuentos(Guid? AlmacenId = null, EstadoRecuento? Estado = null, DateOnly? Desde = null, DateOnly? Hasta = null);

/// <summary>La cabecera de un recuento.</summary>
public sealed record CabeceraRecuento(Guid Id, string Numero, Guid AlmacenId, string? Descripcion, string? Alcance, DateOnly Fecha, EstadoRecuento Estado, bool Ciego, bool AlmacenEnMarcha, Guid? CreadoPor,
    DateTimeOffset CreadoEn, Guid? AplicadoPor, DateTimeOffset? AplicadoEn, bool SinContarACero, Guid? RegularizacionId);

/// <summary>Lo que suman las líneas de un recuento. Lo que falta y lo que sobra, en dinero y en positivo.</summary>
public sealed record SumasRecuento(int Lineas, int Contadas, int ConDiferencia, decimal DiferenciaNeta, decimal Falta, decimal Sobra, string? RegularizacionNumero, bool RegularizacionAnulada);

public interface IRepositorioRecuentos
{
    void Agregar(Recuento recuento);

    /// <summary>Con sus líneas.</summary>
    Task<Recuento?> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default);

    /// <summary>Los últimos primero, sin sus líneas. El dinero sale en los regularizados: hasta entonces no hay coste escrito.</summary>
    Task<IReadOnlyList<(CabeceraRecuento Cabecera, SumasRecuento Sumas)>> ListarAsync(Guid empresaId, FiltroRecuentos filtro, int maximo, CancellationToken ct = default);

    /// <summary>El número que toca en ese año. Espera a que nadie más lo esté cogiendo, hasta que se guarde.</summary>
    Task<int> SiguienteNumeroAsync(Guid empresaId, int ejercicio, CancellationToken ct = default);

    /// <summary>Espera a que nadie más esté cambiando ese recuento, hasta que se guarde.</summary>
    Task BloquearAsync(Guid id, CancellationToken ct = default);

    /// <summary>Cuándo se contó por última vez cada sitio de un almacén, en los recuentos regularizados.</summary>
    Task<IReadOnlyDictionary<SitioContado, DateTimeOffset>> UltimosConteosAsync(Guid empresaId, Guid almacenId, CancellationToken ct = default);

    /// <summary>El número de una regularización y si está anulada.</summary>
    Task<(string? Numero, bool Anulada)> RegularizacionAsync(Guid empresaId, Guid documentoId, CancellationToken ct = default);

    /// <summary>El recuento del que salió esa regularización, si salió de uno.</summary>
    Task<Guid?> DeRegularizacionAsync(Guid empresaId, Guid documentoId, CancellationToken ct = default);
}

/// <summary>Un artículo en una ubicación y un lote.</summary>
public readonly record struct SitioContado(Guid ProductoId, Guid? UbicacionId, string? Lote);

/// <summary>Los recuentos de inventario: el anual, el de una zona o una familia, y el cíclico (los que hace más que no se cuentan).</summary>
public sealed class GestionRecuentos
{
    public const int MaximoLista = 1000;

    internal const string MotivoInventario = "INVENTARIO";

    private readonly IRepositorioRecuentos _recuentos;
    private readonly IRepositorioAlmacenes _almacenes;
    private readonly IRepositorioExistencias _existencias;
    private readonly IRepositorioMotivosAlmacen _motivos;
    private readonly GestionMotivosAlmacen _habituales;
    private readonly IConsultaArticulosInventario _articulos;
    private readonly LugaresStock _lugares;
    private readonly RegistroAlmacen _registro;
    private readonly IValoracionArticulos _valoracion;
    private readonly IUnidadDeTrabajoInventario _unidad;
    private readonly IReloj _reloj;

    public GestionRecuentos(IRepositorioRecuentos recuentos, IRepositorioAlmacenes almacenes, IRepositorioExistencias existencias, IRepositorioMotivosAlmacen motivos,
        GestionMotivosAlmacen habituales, IConsultaArticulosInventario articulos, LugaresStock lugares, RegistroAlmacen registro, IValoracionArticulos valoracion, IUnidadDeTrabajoInventario unidad, IReloj reloj)
    {
        _recuentos = recuentos;
        _almacenes = almacenes;
        _existencias = existencias;
        _motivos = motivos;
        _habituales = habituales;
        _articulos = articulos;
        _lugares = lugares;
        _registro = registro;
        _valoracion = valoracion;
        _unidad = unidad;
        _reloj = reloj;
    }

    /// <summary>Cuántas líneas saldrían, para decidirlo antes de abrirlo.</summary>
    public async Task<Resultado<AlcanceRecuentoDto>> CalcularAsync(Guid empresaId, AbrirRecuento c, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        var eleccion = await ElegirAsync(empresaId, c, ct).ConfigureAwait(false);
        if (eleccion.EsFallo)
        {
            return Resultado.Fallo<AlcanceRecuentoDto>(eleccion.Error);
        }

        var (foto, alcance, conteos) = eleccion.Valor;
        var contados = conteos.Keys.Select(k => k.ProductoId).ToHashSet();
        var articulos = foto.Select(f => f.ProductoId).Distinct().ToList();
        return Resultado.Ok(new AlcanceRecuentoDto(foto.Count, articulos.Count, foto.Select(f => f.UbicacionId).Distinct().Count(u => u is not null), articulos.Count(a => !contados.Contains(a)), alcance));
    }

    public async Task<Resultado<RecuentoDto>> AbrirAsync(Guid empresaId, AbrirRecuento c, Guid? usuarioId, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(c);
        var eleccion = await ElegirAsync(empresaId, c, ct).ConfigureAwait(false);
        if (eleccion.EsFallo)
        {
            return Fallo(eleccion.Error);
        }

        var fecha = c.Fecha ?? _reloj.Hoy;
        var numero = await _recuentos.SiguienteNumeroAsync(empresaId, fecha.Year, ct).ConfigureAwait(false);
        var recuento = Recuento.Abrir(empresaId, new DatosRecuento(c.AlmacenId, fecha, c.Descripcion, eleccion.Valor.Alcance, c.Ciego, c.AlmacenEnMarcha), numero, eleccion.Valor.Foto, usuarioId, _reloj);
        if (recuento.EsFallo)
        {
            return Fallo(recuento.Error);
        }

        _recuentos.Agregar(recuento.Valor);
        return await GuardarAsync(recuento.Valor, ct).ConfigureAwait(false);
    }

    /// <summary>Anota lo contado, línea a línea.</summary>
    public Task<Resultado<RecuentoDto>> RegistrarConteoAsync(Guid empresaId, Guid id, RegistrarConteoComando c, Guid? usuarioId, CancellationToken ct = default) => CambiarAsync(empresaId, id, async r =>
    {
        ArgumentNullException.ThrowIfNull(c);
        var ahora = r.AlmacenEnMarcha ? await StockAsync(r, r.AlmacenEnMarcha, ct).ConfigureAwait(false) : null;
        var sitios = r.Lineas.ToDictionary(l => l.Id, Sitio);
        var conteos = (c.Lineas ?? []).Select(l => new ConteoRecuento(l.LineaId, l.Cantidad, l.Observaciones, ahora is null || !sitios.TryGetValue(l.LineaId, out var sitio) ? null : ahora.GetValueOrDefault(sitio))).ToList();

        // De un número de serie solo puede haber uno, y se dice al anotarlo y no al final.
        var articulos = await _articulos.PorIdsAsync(sitios.Values.Select(s => s.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false);
        foreach (var conteo in conteos)
        {
            if (conteo.Cantidad > 1m && sitios.TryGetValue(conteo.LineaId, out var sitio) && sitio.Lote is not null && articulos.GetValueOrDefault(sitio.ProductoId) is { Lotes.Trazabilidad: TrazabilidadArticulo.Serie } serie)
            {
                return EntradasStock.PorQueNoSeCuenta(serie, sitio.Lote, conteo.Cantidad.Value);
            }
        }

        return Si(r.Contar(conteos, usuarioId, _reloj));
    }, ct);

    /// <summary>Añade algo que ha aparecido y no estaba en la hoja.</summary>
    public Task<Resultado<RecuentoDto>> AnadirAsync(Guid empresaId, Guid id, AnadirLineaRecuento c, Guid? usuarioId, CancellationToken ct = default) => CambiarAsync(empresaId, id, async r =>
    {
        ArgumentNullException.ThrowIfNull(c);
        if ((await _articulos.PorIdsAsync([c.ProductoId], ct).ConfigureAwait(false)).GetValueOrDefault(c.ProductoId) is not { } articulo)
        {
            return Error.Validacion("recuento.sin_articulo", "Elige el artículo.");
        }

        var lote = string.IsNullOrWhiteSpace(c.Lote) ? null : c.Lote.Trim();
        if ((EntradasStock.PorQueNoSeCuenta(articulo, lote, c.Cantidad) ?? LoteLargo(lote)) is { } noVale)
        {
            return noVale;
        }

        if (await _lugares.ExisteAsync(r.AlmacenId, c.UbicacionId, ct).ConfigureAwait(false) is { } sinSitio)
        {
            return sinSitio;
        }

        // Lo que aparece se compara con lo que hay ahora en ese sitio; si la foto es de un día pasado, con lo que había entonces.
        var stock = await StockAsync(r, ahora: r.AlmacenEnMarcha || r.Fecha >= _reloj.Zona.Dia(r.CreadoEn), ct).ConfigureAwait(false);
        var sitio = new SitioContado(c.ProductoId, c.UbicacionId, lote);
        return Si(r.Anadir(new Recuento.ExistenciaTeorica(c.ProductoId, c.UbicacionId, lote, stock.GetValueOrDefault(sitio)), c.Cantidad, c.Caducidad, c.Observaciones, usuarioId, _reloj));
    }, ct);

    public Task<Resultado<RecuentoDto>> QuitarAsync(Guid empresaId, Guid id, Guid lineaId, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, r => Task.FromResult(Si(r.Quitar(lineaId))), ct);

    /// <summary>Se ha terminado de contar: salen las diferencias.</summary>
    public Task<Resultado<RecuentoDto>> DarPorContadoAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, r => Task.FromResult(Si(r.DarPorContado())), ct);

    public Task<Resultado<RecuentoDto>> VolverAContarAsync(Guid empresaId, Guid id, VolverAContarRecuento? c, CancellationToken ct = default) =>
        CambiarAsync(empresaId, id, r => Task.FromResult(Si(r.VolverAContar(c?.Lineas ?? []))), ct);

    /// <summary>
    /// Lleva las diferencias al stock con un documento de regularización y cierra el recuento. La diferencia se suma a lo que hay ahora: lo que ha entrado y salido
    /// desde que se contó no se pierde.
    /// </summary>
    public async Task<Resultado<RecuentoDto>> AplicarAsync(Guid empresaId, Guid id, AplicarRecuento? c, Guid? usuarioId, CancellationToken ct = default)
    {
        // Los motivos habituales se crean, si faltan, antes de empezar: al guardarlos se soltaría el recuento.
        await _habituales.ListarAsync(ct).ConfigureAwait(false);
        return await CambiarAsync(empresaId, id, r => RegularizarAsync(r, c?.SinContarACero == true, usuarioId, ct), ct).ConfigureAwait(false);
    }

    private async Task<Error?> RegularizarAsync(Recuento r, bool sinContarACero, Guid? usuarioId, CancellationToken ct)
    {
        var correcciones = r.Correcciones(sinContarACero);
        if (correcciones.EsFallo)
        {
            return correcciones.Error;
        }

        if (!sinContarACero && !r.Lineas.Any(l => l.Contada))
        {
            return Error.Validacion("recuento.nada_contado", "Todavía no se ha contado nada.");
        }

        var costes = await _valoracion.CostesDeSalidaAsync(r.EmpresaId, r.Lineas.Select(l => l.ProductoId).Distinct().ToDictionary(p => p, _ => 0m), ct).ConfigureAwait(false);
        Guid? regularizacion = null;
        if (correcciones.Valor.Count > 0)
        {
            var motivo = (await _motivos.ListarAsync(ct).ConfigureAwait(false)).Where(m => m is { Activo: true, ParaRegularizaciones: true })
                .OrderBy(m => m.Codigo == MotivoInventario ? 0 : m.Clase == ClaseMotivoAlmacen.Inventario ? 1 : 2).FirstOrDefault();
            if (motivo is null)
            {
                return Error.Validacion("recuento.sin_motivo", "No hay ningún motivo de almacén para regularizar: da de alta uno o reactiva «Diferencia de inventario».");
            }

            var hecha = await _registro.RegularizarRecuentoAsync(r, correcciones.Valor, motivo, r.AlmacenEnMarcha ? _reloj.Hoy : r.Fecha, usuarioId, ct).ConfigureAwait(false);
            if (hecha.EsFallo)
            {
                return hecha.Error;
            }

            if (await SerieRepetidaAsync(r.EmpresaId, correcciones.Valor, ct).ConfigureAwait(false) is { } repetida)
            {
                return repetida;
            }

            regularizacion = hecha.Valor.Id;
        }

        return Si(r.Aplicar(regularizacion, sinContarACero, costes, usuarioId, _reloj));
    }

    public Task<Resultado<RecuentoDto>> AnularAsync(Guid empresaId, Guid id, CancellationToken ct = default) => CambiarAsync(empresaId, id, r => Task.FromResult(Si(r.Anular())), ct);

    public async Task<Resultado<RecuentoDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default) =>
        await _recuentos.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is { } recuento
            ? Resultado.Ok(await ComponerAsync(recuento, ct).ConfigureAwait(false))
            : Fallo(NoExiste);

    /// <summary>Los últimos primero, sin sus líneas.</summary>
    public async Task<IReadOnlyList<RecuentoDto>> ListarAsync(Guid empresaId, FiltroRecuentos filtro, CancellationToken ct = default)
    {
        var recuentos = await _recuentos.ListarAsync(empresaId, filtro, MaximoLista, ct).ConfigureAwait(false);
        var nombres = (await _almacenes.ListarAsync(ct).ConfigureAwait(false)).ToDictionary(a => a.Id, a => a.Nombre);
        return recuentos.Select(x => Componer(x.Cabecera, nombres.GetValueOrDefault(x.Cabecera.AlmacenId, ""), x.Sumas, null)).ToList();
    }

    // ------------------------------------------------------------------------------ Qué se cuenta

    private sealed record Eleccion(IReadOnlyList<Recuento.ExistenciaTeorica> Foto, string? Alcance, IReadOnlyDictionary<SitioContado, DateTimeOffset> Conteos);

    private async Task<Resultado<Eleccion>> ElegirAsync(Guid empresaId, AbrirRecuento c, CancellationToken ct)
    {
        if (await _almacenes.ObtenerAsync(c.AlmacenId, ct).ConfigureAwait(false) is null)
        {
            return Resultado.Fallo<Eleccion>(Error.NoEncontrado("almacen.no_encontrado", "El almacén no existe."));
        }

        if (c.Cuantos is < 1)
        {
            return Resultado.Fallo<Eleccion>(Error.Validacion("recuento.cuantos", "Di cuántos artículos quieres contar."));
        }

        var hoy = _reloj.Hoy;
        if (c.Fecha > hoy)
        {
            return Resultado.Fallo<Eleccion>(Error.Validacion("recuento.fecha_futura", "La fecha no puede ser posterior a hoy."));
        }

        var partes = new List<string>();
        var existencias = (c.Fecha is { } dia && dia < hoy
            ? await _existencias.ListarPorAlmacenEnFechaAsync(empresaId, c.AlmacenId, dia, ct).ConfigureAwait(false)
            : await _existencias.ListarPorAlmacenAsync(empresaId, c.AlmacenId, ct).ConfigureAwait(false)).Where(e => c.IncluirSinStock || e.Cantidad != 0m);

        var ubicaciones = (await _almacenes.ListarUbicacionesAsync(c.AlmacenId, ct).ConfigureAwait(false)).ToDictionary(u => u.Id);
        if (Limpio(c.Zona) is { } zona)
        {
            partes.Add($"Zona {zona}");
            existencias = existencias.Where(e => e.UbicacionId is { } u && string.Equals(ubicaciones.GetValueOrDefault(u)?.Zona, zona, StringComparison.OrdinalIgnoreCase));
        }

        var (desde, hasta) = (Limpio(c.UbicacionDesde), Limpio(c.UbicacionHasta));
        if (desde is not null || hasta is not null)
        {
            partes.Add(desde is null ? $"Hasta la {hasta}" : hasta is null ? $"Desde la {desde}" : desde == hasta ? $"Ubicación {desde}" : $"De la {desde} a la {hasta}");
            existencias = existencias.Where(e => e.UbicacionId is { } u && ubicaciones.GetValueOrDefault(u)?.Codigo is { } codigo
                && (desde is null || string.Compare(codigo, desde, StringComparison.OrdinalIgnoreCase) >= 0) && (hasta is null || string.Compare(codigo, hasta, StringComparison.OrdinalIgnoreCase) <= 0));
        }

        if (c.Familias is { Count: > 0 } familias)
        {
            var (suyos, nombres) = await _articulos.DeFamiliasAsync(familias, ct).ConfigureAwait(false);
            if (nombres.Count != familias.Distinct().Count())
            {
                return Resultado.Fallo<Eleccion>(Error.Validacion("recuento.familia", "No existe una de las familias."));
            }

            partes.Add(string.Join(", ", nombres));
            var deFamilia = suyos.ToHashSet();
            existencias = existencias.Where(e => deFamilia.Contains(e.ProductoId));
        }

        if (c.Articulos is { Count: > 0 } sueltos)
        {
            var elegidos = sueltos.ToHashSet();
            var nombres = (await _articulos.PorIdsAsync(elegidos, ct).ConfigureAwait(false)).Values.Select(a => a.Nombre).Order(StringComparer.OrdinalIgnoreCase).ToList();
            partes.Add(nombres.Count > 3 ? $"{nombres.Count} artículos" : string.Join(", ", nombres));
            existencias = existencias.Where(e => elegidos.Contains(e.ProductoId));
        }

        var lista = existencias.Select(e => (Sitio: new SitioContado(e.ProductoId, e.UbicacionId, e.Lote), e.Cantidad)).ToList();
        var conteos = await _recuentos.UltimosConteosAsync(empresaId, c.AlmacenId, ct).ConfigureAwait(false);
        DateTimeOffset? Contado(SitioContado s) => conteos.TryGetValue(s, out var cuando) ? cuando : null;
        if (c.SinContarDesde is { } limite)
        {
            partes.Add($"Sin contar desde el {limite:dd/MM/yyyy}");
            lista = lista.Where(x => Contado(x.Sitio) is not { } cuando || _reloj.Zona.Dia(cuando) < limite).ToList();
        }

        var fichas = await _articulos.PorIdsAsync(lista.Select(x => x.Sitio.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false);
        string Codigo(Guid producto) => fichas.GetValueOrDefault(producto) is { } a ? a.Referencia ?? a.Nombre : string.Empty;
        if (c.Cuantos is { } cuantos)
        {
            // Primero los que no se han contado nunca y, de los demás, los que hace más.
            var toca = lista.GroupBy(x => x.Sitio.ProductoId).Select(g => (Producto: g.Key, Ultimo: g.Min(x => Contado(x.Sitio) ?? DateTimeOffset.MinValue)))
                .OrderBy(x => x.Ultimo).ThenBy(x => Codigo(x.Producto), StringComparer.OrdinalIgnoreCase).Take(cuantos).Select(x => x.Producto).ToHashSet();
            partes.Add(toca.Count == 1 ? "El artículo que hace más que no se cuenta" : $"Los {toca.Count} artículos que hace más que no se cuentan");
            lista = lista.Where(x => toca.Contains(x.Sitio.ProductoId)).ToList();
        }

        // La hoja sigue el recorrido del almacén (lo que no tiene ubicación, al final), con los lotes de un artículo seguidos.
        var foto = lista.Select(x => (x.Sitio, x.Cantidad, Ubicacion: x.Sitio.UbicacionId is { } u ? ubicaciones.GetValueOrDefault(u) : null))
            .OrderBy(x => x.Ubicacion is null).ThenBy(x => x.Ubicacion?.OrdenPicking ?? int.MaxValue).ThenBy(x => x.Ubicacion?.Codigo, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => Codigo(x.Sitio.ProductoId), StringComparer.OrdinalIgnoreCase).ThenBy(x => x.Sitio.ProductoId).ThenBy(x => x.Sitio.Lote, StringComparer.OrdinalIgnoreCase)
            .Select(x => new Recuento.ExistenciaTeorica(x.Sitio.ProductoId, x.Sitio.UbicacionId, x.Sitio.Lote, x.Cantidad)).ToList();
        return Resultado.Ok(new Eleccion(foto, partes.Count == 0 ? null : string.Join(" · ", partes), conteos));
    }

    // ------------------------------------------------------------------------------ Apoyo

    private async Task<Resultado<RecuentoDto>> CambiarAsync(Guid empresaId, Guid id, Func<Recuento, Task<Error?>> cambio, CancellationToken ct)
    {
        await _recuentos.BloquearAsync(id, ct).ConfigureAwait(false);
        if (await _recuentos.ObtenerAsync(empresaId, id, ct).ConfigureAwait(false) is not { } recuento)
        {
            return Fallo(NoExiste);
        }

        return await cambio(recuento).ConfigureAwait(false) is { } error ? Fallo(error) : await GuardarAsync(recuento, ct).ConfigureAwait(false);
    }

    private async Task<Resultado<RecuentoDto>> GuardarAsync(Recuento recuento, CancellationToken ct)
    {
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(await ComponerAsync(recuento, ct).ConfigureAwait(false));
    }

    /// <summary>Si con lo contado un número de serie queda en dos sitios, es que se ha cambiado de sitio y aún consta en el otro.</summary>
    private async Task<Error?> SerieRepetidaAsync(Guid empresaId, IReadOnlyList<(LineaRecuento Linea, decimal Diferencia)> correcciones, CancellationToken ct)
    {
        var suben = correcciones.Where(c => c.Diferencia > 0m && c.Linea.Lote is not null).ToList();
        var articulos = await _articulos.PorIdsAsync(suben.Select(c => c.Linea.ProductoId).Distinct().ToList(), ct).ConfigureAwait(false);
        foreach (var (linea, _) in suben)
        {
            if (articulos.GetValueOrDefault(linea.ProductoId) is not { Lotes.Trazabilidad: TrazabilidadArticulo.Serie } articulo)
            {
                continue;
            }

            var otro = (await _existencias.CargarPorProductoAsync(empresaId, linea.ProductoId, null, ct).ConfigureAwait(false)).Where(e => e.Cantidad > 0m && string.Equals(e.Lote, linea.Lote, StringComparison.Ordinal)).Skip(1).Any();
            if (otro)
            {
                return Error.Conflicto("recuento.serie_repetida", $"Línea {linea.Orden}: el número de serie «{linea.Lote}» de «{articulo.Nombre}» consta también en otro sitio. Cuéntalo allí a cero o haz un traspaso.");
            }
        }

        return null;
    }

    private async Task<Dictionary<SitioContado, decimal>> StockAsync(Recuento r, bool ahora, CancellationToken ct) =>
        (ahora ? await _existencias.ListarPorAlmacenAsync(r.EmpresaId, r.AlmacenId, ct).ConfigureAwait(false)
            : await _existencias.ListarPorAlmacenEnFechaAsync(r.EmpresaId, r.AlmacenId, r.Fecha, ct).ConfigureAwait(false))
        .GroupBy(e => new SitioContado(e.ProductoId, e.UbicacionId, e.Lote)).ToDictionary(g => g.Key, g => g.Sum(e => e.Cantidad));

    private async Task<RecuentoDto> ComponerAsync(Recuento r, CancellationToken ct)
    {
        var almacen = (await _almacenes.ObtenerAsync(r.AlmacenId, ct).ConfigureAwait(false))?.Nombre ?? string.Empty;
        var ubicaciones = (await _almacenes.ListarUbicacionesAsync(r.AlmacenId, ct).ConfigureAwait(false)).ToDictionary(u => u.Id);
        var productos = r.Lineas.Select(l => l.ProductoId).Distinct().ToList();
        var articulos = await _articulos.PorIdsAsync(productos, ct).ConfigureAwait(false);
        var ciego = r.SinVerTeorico;

        // Mientras se cuenta, lo que hay ahora en cada sitio, para avisar de lo que se ha movido desde la foto; y lo que vale cada cosa hoy.
        var actual = r.EnCurso && !ciego ? await StockAsync(r, true, ct).ConfigureAwait(false) : null;
        var costes = r.EnCurso && !ciego ? await _valoracion.CostesDeSalidaAsync(r.EmpresaId, productos.ToDictionary(p => p, _ => 0m), ct).ConfigureAwait(false) : null;
        var lineas = r.Lineas.Select(l =>
        {
            var a = articulos.GetValueOrDefault(l.ProductoId);
            var u = l.UbicacionId is { } uid ? ubicaciones.GetValueOrDefault(uid) : null;
            var coste = l.CosteUnitario ?? (costes is null ? null : costes.GetValueOrDefault(l.ProductoId));
            var diferencia = ciego ? 0m : l.Diferencia;
            return new LineaRecuentoDto(l.Id, l.ProductoId, l.UbicacionId, u?.Codigo, l.Lote, ciego ? null : l.StockTeorico, l.CantidadContada, l.Contada, diferencia, actual?.GetValueOrDefault(Sitio(l)),
                l.Orden, a?.Referencia, a?.Nombre ?? "(artículo)", a?.Unidad, u?.Zona, l.Anadida, ciego ? null : l.ConteoAnterior, l.ContadoPor, l.ContadoEn, l.Observaciones, coste,
                coste is { } vale && !ciego ? Redondeo.Dos(diferencia * vale) : null, (a?.Lotes.Trazabilidad ?? TrazabilidadArticulo.Ninguna).ToString(), l.Caducidad);
        }).ToList();

        var (numero, anulada) = r.RegularizacionId is { } doc ? await _recuentos.RegularizacionAsync(r.EmpresaId, doc, ct).ConfigureAwait(false) : default;
        var cabecera = new CabeceraRecuento(r.Id, r.NumeroCompleto, r.AlmacenId, r.Descripcion, r.Alcance, r.Fecha, r.Estado, r.Ciego, r.AlmacenEnMarcha, r.CreadoPor, r.CreadoEn, r.AplicadoPor, r.AplicadoEn,
            r.SinContarACero, r.RegularizacionId);
        return Componer(cabecera, almacen, new SumasRecuento(lineas.Count, lineas.Count(l => l.Contada), lineas.Count(l => l.Diferencia != 0m), ReglaReparto.Redondear(lineas.Sum(l => l.Diferencia)),
            -lineas.Where(l => l.Diferencia < 0m).Sum(l => l.Importe ?? 0m), lineas.Where(l => l.Diferencia > 0m).Sum(l => l.Importe ?? 0m), numero, anulada), lineas);
    }

    private static RecuentoDto Componer(CabeceraRecuento r, string almacen, SumasRecuento x, IReadOnlyList<LineaRecuentoDto>? detalle)
    {
        var ciego = r is { Ciego: true, Estado: EstadoRecuento.Abierto };
        return new RecuentoDto(r.Id, r.Numero, r.AlmacenId, almacen, r.Descripcion, r.Alcance, r.Fecha, r.Estado.ToString(), r.Ciego, r.AlmacenEnMarcha, ciego, r.CreadoPor, r.CreadoEn, r.AplicadoPor, r.AplicadoEn,
            r.SinContarACero, r.RegularizacionId, x.RegularizacionNumero, x.RegularizacionAnulada, x.Lineas, x.Contadas, ciego ? 0 : x.ConDiferencia, ciego ? 0m : x.DiferenciaNeta, ciego ? 0m : x.Falta,
            ciego ? 0m : x.Sobra, detalle);
    }

    private static SitioContado Sitio(LineaRecuento l) => new(l.ProductoId, l.UbicacionId, l.Lote);

    private static Error? LoteLargo(string? lote) => lote?.Length > Lote.LongitudMaximaCodigo
        ? Error.Validacion("recuento.lote_largo", $"El lote no puede pasar de {Lote.LongitudMaximaCodigo} caracteres.") : null;

    private static Error? Si(Resultado r) => r.EsFallo ? r.Error : null;

    private static string? Limpio(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static readonly Error NoExiste = Error.NoEncontrado("recuento.no_encontrado", "El recuento no existe.");

    private static Resultado<RecuentoDto> Fallo(Error e) => Resultado.Fallo<RecuentoDto>(e);
}
