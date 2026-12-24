using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.CasosDeUso;

/// <summary>Con qué serie se numera cada documento.</summary>
public sealed class ResolverSerie : IResolverSerie
{
    private readonly IRepositorioSeries _series;
    private readonly IRepositorioAsignacionesSerie _asignaciones;
    private readonly IUnidadDeTrabajoOrganizacion _unidad;
    private readonly IReloj _reloj;

    public ResolverSerie(IRepositorioSeries series, IRepositorioAsignacionesSerie asignaciones, IUnidadDeTrabajoOrganizacion unidad, IReloj reloj)
    {
        _series = series;
        _asignaciones = asignaciones;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<NumeracionSerie>> ParaAsync(Guid empresaId, TipoDocumento tipo, int ejercicio, string? pedida = null, Guid? terceroId = null, Guid? centroId = null,
        CancellationToken ct = default)
    {
        var series = await _series.ListarAsync(empresaId, ct).ConfigureAwait(false);
        if (!string.IsNullOrWhiteSpace(pedida))
        {
            var elegida = Buscar(series, tipo, SerieNumeracion.Limpiar(pedida));
            return elegida.EsFallo ? Resultado.Fallo<NumeracionSerie>(elegida.Error) : Resultado.Ok(elegida.Valor.Numeracion(ejercicio));
        }

        return await LaSuyaAsync(empresaId, series, tipo, terceroId, centroId, ct).ConfigureAwait(false) is { } serie ? Resultado.Ok(serie.Numeracion(ejercicio))
            : Resultado.Fallo<NumeracionSerie>(Error.Conflicto("serie.ninguna", $"No hay ninguna serie activa para numerar {DocumentosDeSerie.De(tipo).EnPlural}: crea una en «Series y numeración»."));
    }

    public async Task<SeriesParaElegir> ParaElegirAsync(Guid empresaId, TipoDocumento tipo, Guid? terceroId = null, Guid? centroId = null, CancellationToken ct = default)
    {
        var series = await _series.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var suya = await LaSuyaAsync(empresaId, series, tipo, terceroId, centroId, ct).ConfigureAwait(false);
        return new SeriesParaElegir(suya?.Prefijo, series.Where(s => s.TipoDocumento == tipo && s.Activa && (s.SeElige || s.Id == suya?.Id)).OrderBy(s => s.Prefijo, StringComparer.Ordinal)
            .Select(s => new SerieParaElegir(s.Prefijo, s.Nombre)).ToList());
    }

    /// <summary>La del cliente o proveedor; si no tiene, la del centro, y si tampoco, la general de la empresa.</summary>
    private async Task<SerieNumeracion?> LaSuyaAsync(Guid empresaId, IReadOnlyList<SerieNumeracion> series, TipoDocumento tipo, Guid? terceroId, Guid? centroId, CancellationToken ct)
    {
        var quienes = new[] { terceroId, centroId }.OfType<Guid>().Where(id => id != Guid.Empty).ToList();
        var suyas = await _asignaciones.DeAsync(empresaId, tipo, quienes, ct).ConfigureAwait(false);
        var activas = series.Where(s => s.TipoDocumento == tipo && s.Activa).ToList();
        var prefijos = suyas.OrderBy(a => a.Ambito switch { AmbitoSerie.Cliente or AmbitoSerie.Proveedor => 0, AmbitoSerie.Centro => 1, _ => 2 }).Select(a => a.Prefijo)
            .Append(DocumentosDeSerie.PrefijoDe(tipo));
        return prefijos.Select(p => activas.Find(s => s.Prefijo == p)).FirstOrDefault(s => s is not null) ?? activas.MinBy(s => s.CreadoEn);
    }

    public async Task<Resultado<SerieNumeracion>> AsegurarAsync(Guid empresaId, TipoDocumento tipo, string prefijo, CancellationToken ct = default)
    {
        var limpio = SerieNumeracion.Limpiar(prefijo);
        var hay = Buscar(await _series.ListarAsync(empresaId, ct).ConfigureAwait(false), tipo, limpio);
        if (Esta(hay))
        {
            return hay;
        }

        // Por si la está creando otro: se espera y se vuelve a mirar.
        await _unidad.BloquearAsync(Turnos.De("series", empresaId), ct).ConfigureAwait(false);
        hay = Buscar(await _series.ListarAsync(empresaId, ct).ConfigureAwait(false), tipo, limpio);
        if (Esta(hay))
        {
            return hay;
        }

        var nueva = SerieNumeracion.Crear(empresaId, tipo, limpio, null, _reloj);
        if (nueva.EsCorrecto)
        {
            _series.Agregar(nueva.Valor);
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        return nueva;

        static bool Esta(Resultado<SerieNumeracion> hay) => hay.EsCorrecto || hay.Error.Codigo != NoExiste;
    }

    internal const string NoExiste = "serie.no_existe";

    /// <summary>La serie con ese prefijo, si vale para numerar esos documentos.</summary>
    internal static Resultado<SerieNumeracion> Buscar(IReadOnlyList<SerieNumeracion> series, TipoDocumento tipo, string prefijo)
    {
        var documento = DocumentosDeSerie.De(tipo);
        if (series.FirstOrDefault(s => s.TipoDocumento == tipo && s.Prefijo == prefijo) is { } suya)
        {
            return suya.Activa ? Resultado.Ok(suya) : Resultado.Fallo<SerieNumeracion>(Error.Conflicto("serie.de_baja", $"La serie «{prefijo}» está de baja: selecciona otra."));
        }

        return Resultado.Fallo<SerieNumeracion>(DeOtros(series, tipo, prefijo) is { } otra ? NoSeMezclan(otra)
            : Error.Validacion(NoExiste, $"No hay ninguna serie «{prefijo}» de {documento.EnPlural}: créala antes en «Series y numeración»."));
    }

    /// <summary>La que ya tiene ese prefijo para otros documentos que se guardan con esos: sus números se mezclarían.</summary>
    internal static SerieNumeracion? DeOtros(IReadOnlyList<SerieNumeracion> series, TipoDocumento tipo, string prefijo) =>
        series.FirstOrDefault(s => s.TipoDocumento != tipo && s.Prefijo == prefijo && DocumentosDeSerie.De(s.TipoDocumento).Contador == DocumentosDeSerie.De(tipo).Contador);

    /// <summary>Tickets, facturas y rectificativas van en series distintas (Reglamento de facturación, arts. 6.1.a y 7.1.a).</summary>
    internal static Error NoSeMezclan(SerieNumeracion otra) => Error.Conflicto("serie.de_otro_documento",
        $"La serie «{otra.Prefijo}» es de {DocumentosDeSerie.De(otra.TipoDocumento).EnPlural}: las facturas, los tickets y las rectificativas van cada uno en la suya.");
}
