using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;

namespace AlxorCore.Organizacion.Aplicacion.CasosDeUso;

/// <summary>Lo que se dice de una serie.</summary>
/// <param name="Nombre">Vacío = el de sus documentos.</param>
/// <param name="General">Que sea la de la empresa para esos documentos. La que ya lo es no deja de serlo hasta que lo es otra.</param>
/// <param name="Inicios">Null = los que tiene.</param>
public sealed record DatosSerie(TipoDocumento TipoDocumento, string? Prefijo, string? Nombre = null, bool ReiniciaCadaAnio = true, bool SeElige = true, bool Activa = true, bool General = false,
    IReadOnlyList<InicioSerie>? Inicios = null);

/// <summary>Con qué serie se numeran unos documentos de la empresa, de un cliente, de un proveedor o de un centro.</summary>
/// <param name="TerceroId">El cliente, el proveedor o el centro.</param>
/// <param name="Prefijo">El de la serie. Si no hay ninguna con ese, se crea.</param>
public sealed record AsignarSerieComando(TipoDocumento TipoDocumento, AmbitoSerie Ambito, Guid? TerceroId, string? Prefijo);

/// <summary>Alta, cambio y baja de las series, de quién es cada una y el repaso de sus números.</summary>
public sealed class GestionSeries
{
    private readonly IRepositorioSeries _series;
    private readonly IRepositorioAsignacionesSerie _asignaciones;
    private readonly IReadOnlyList<INumerosUsados> _numeros;
    private readonly IReadOnlyList<IUsosDeSerie> _usos;
    private readonly IUnidadDeTrabajoOrganizacion _unidad;
    private readonly IReloj _reloj;

    public GestionSeries(IRepositorioSeries series, IRepositorioAsignacionesSerie asignaciones, IEnumerable<INumerosUsados> numeros, IEnumerable<IUsosDeSerie> usos,
        IUnidadDeTrabajoOrganizacion unidad, IReloj reloj)
    {
        _series = series;
        _asignaciones = asignaciones;
        _numeros = numeros.ToList();
        _usos = usos.ToList();
        _unidad = unidad;
        _reloj = reloj;
    }

    // ---------------------------------------------------------------------------- Consulta

    public async Task<IReadOnlyList<SerieDto>> ListarAsync(Guid empresaId, CancellationToken ct = default)
    {
        var series = await _series.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var asignaciones = await _asignaciones.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var numeros = await ResumenAsync(empresaId, ct).ConfigureAwait(false);
        var orden = DocumentosDeSerie.Todos.Select((d, i) => (d.Tipo, i)).ToDictionary(x => x.Tipo, x => x.i);
        return series.Select(s => Vista(s, series, asignaciones, numeros)).OrderBy(s => orden[s.TipoDocumento]).ThenByDescending(s => s.General).ThenByDescending(s => s.Activa)
            .ThenBy(s => s.Prefijo, StringComparer.Ordinal).ToList();
    }

    public async Task<Resultado<FichaSerieDto>> ObtenerAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        var series = await _series.ListarAsync(empresaId, ct).ConfigureAwait(false);
        if (series.FirstOrDefault(s => s.Id == id) is not { } serie)
        {
            return Resultado.Fallo<FichaSerieDto>(NoEsta);
        }

        var asignaciones = await _asignaciones.ListarAsync(empresaId, ct).ConfigureAwait(false);
        return Resultado.Ok(new FichaSerieDto(Vista(serie, series, asignaciones, await ResumenAsync(empresaId, ct).ConfigureAwait(false)),
            asignaciones.Where(a => EsDe(a, serie) && a.Ambito != AmbitoSerie.Empresa).Select(AsignacionSerieDto.Desde).ToList(),
            await UsosAsync(empresaId, serie, ct).ConfigureAwait(false)));
    }

    /// <summary>Sus números año por año, del último al primero, con los que faltan, los que se repiten y los que van con una fecha desordenada.</summary>
    public async Task<Resultado<IReadOnlyList<EjercicioDeSerie>>> RepasarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        if (await _series.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } serie)
        {
            return Resultado.Fallo<IReadOnlyList<EjercicioDeSerie>>(NoEsta);
        }

        var contador = DocumentosDeSerie.De(serie.TipoDocumento).Contador;
        var repasados = new List<EjercicioDeSerie>();
        foreach (var ejercicio in SuyosDe(serie, await ResumenAsync(empresaId, ct).ConfigureAwait(false)).Select(n => n.Ejercicio).OrderDescending())
        {
            foreach (var modulo in _numeros)
            {
                if (await modulo.NumerosAsync(empresaId, contador, serie.Prefijo, ejercicio, ct).ConfigureAwait(false) is { Count: > 0 } usados)
                {
                    repasados.Add(Repasar(serie, ejercicio, usados));
                }
            }
        }

        return Resultado.Ok<IReadOnlyList<EjercicioDeSerie>>(repasados);
    }

    /// <summary>Los números de un año uno detrás de otro.</summary>
    internal static EjercicioDeSerie Repasar(SerieNumeracion serie, int ejercicio, IReadOnlyList<NumeroUsado> usados)
    {
        var enOrden = usados.OrderBy(n => n.Numero).ThenBy(n => n.Fecha).ToList();
        var inicio = serie.Numeracion(ejercicio).PrimerNumero;
        var esperado = inicio ?? (serie.ReiniciaCadaAnio ? 1 : enOrden[0].Numero);
        var (huecos, desordenados, repetidos) = (new List<HuecoDeSerie>(), new List<FechaDesordenada>(), new List<string>());
        var (faltan, totalDesordenados) = (0L, 0);
        NumeroUsado? masTarde = null;
        long? anterior = null;
        foreach (var n in enOrden)
        {
            if (n.Numero > esperado)
            {
                faltan += n.Numero - esperado;
                Anotar(huecos, new HuecoDeSerie(serie.Numero(ejercicio, esperado), serie.Numero(ejercicio, n.Numero - 1), n.Numero - esperado));
            }
            else if (n.Numero == anterior && !repetidos.Contains(serie.Numero(ejercicio, n.Numero)))
            {
                Anotar(repetidos, serie.Numero(ejercicio, n.Numero));
            }

            (anterior, esperado) = (n.Numero, Math.Max(esperado, n.Numero + 1));
            if (masTarde is not null && n.Fecha < masTarde.Fecha)
            {
                totalDesordenados++;
                Anotar(desordenados, new FechaDesordenada(serie.Numero(ejercicio, n.Numero), n.Fecha, serie.Numero(ejercicio, masTarde.Numero), masTarde.Fecha));
            }
            else
            {
                masTarde = n;
            }
        }

        return new EjercicioDeSerie(ejercicio, inicio, serie.Numero(ejercicio, enOrden[0].Numero), serie.Numero(ejercicio, enOrden[^1].Numero), enOrden.Count,
            enOrden.Min(n => n.Fecha), enOrden.Max(n => n.Fecha), huecos, faltan, repetidos, desordenados, totalDesordenados);

        static void Anotar<T>(List<T> lista, T algo)
        {
            if (lista.Count < EjercicioDeSerie.MaximoDeLista)
            {
                lista.Add(algo);
            }
        }
    }

    // ---------------------------------------------------------------------------- Alta, cambio y baja

    public async Task<Resultado<SerieDto>> CrearAsync(Guid empresaId, DatosSerie datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        await BloquearAsync(empresaId, ct).ConfigureAwait(false);
        var series = await _series.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var creada = SerieNumeracion.Crear(empresaId, datos.TipoDocumento, datos.Prefijo, datos.Nombre, _reloj);
        if (creada.EsFallo)
        {
            return Resultado.Fallo<SerieDto>(creada.Error);
        }

        var serie = creada.Valor;
        if (YaEsta(series, serie, serie.TipoDocumento, serie.Prefijo) is { } no)
        {
            return Resultado.Fallo<SerieDto>(no);
        }

        // De otra vez puede haber documentos con ese prefijo: la que se borró, o los de antes de que hubiera series.
        var numeros = await ResumenAsync(empresaId, ct).ConfigureAwait(false);
        if (serie.EstablecerInicios(datos.Inicios ?? [], Primeros(serie, numeros)) is { EsFallo: true } noEmpieza)
        {
            return Resultado.Fallo<SerieDto>(noEmpieza.Error);
        }

        serie.Configurar(datos.ReiniciaCadaAnio, datos.SeElige, activa: true);
        _series.Agregar(serie);
        var asignaciones = (await _asignaciones.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToList();
        if (datos.General)
        {
            HacerGeneral(serie, asignaciones);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(Vista(serie, [.. series, serie], asignaciones, numeros));
    }

    public async Task<Resultado<SerieDto>> ModificarAsync(Guid empresaId, Guid id, DatosSerie datos, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(datos);
        await BloquearAsync(empresaId, ct).ConfigureAwait(false);
        var series = await _series.ListarAsync(empresaId, ct).ConfigureAwait(false);
        if (series.FirstOrDefault(s => s.Id == id) is not { } serie)
        {
            return Resultado.Fallo<SerieDto>(NoEsta);
        }

        var asignaciones = (await _asignaciones.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToList();
        var numeros = await ResumenAsync(empresaId, ct).ConfigureAwait(false);
        var general = EsGeneral(serie, series, asignaciones);
        var prefijo = SerieNumeracion.Limpiar(datos.Prefijo);
        if (datos.TipoDocumento != serie.TipoDocumento || prefijo != serie.Prefijo)
        {
            if (await NoCambiaDePrefijoAsync(empresaId, serie, datos.TipoDocumento, numeros, general, asignaciones, ct).ConfigureAwait(false) is { } no)
            {
                return Resultado.Fallo<SerieDto>(no);
            }

            if (YaEsta(series, serie, datos.TipoDocumento, prefijo) is { } ya)
            {
                return Resultado.Fallo<SerieDto>(ya);
            }

            var suyas = asignaciones.Where(a => EsDe(a, serie)).ToList();
            if (serie.CambiarPrefijo(datos.TipoDocumento, prefijo) is { EsFallo: true } noVale)
            {
                return Resultado.Fallo<SerieDto>(noVale.Error);
            }

            suyas.ForEach(a => a.PasarA(serie));
            if (general)
            {
                HacerGeneral(serie, asignaciones);
            }
        }

        if (!datos.Activa && serie.Activa && await NoPuedeIrseAsync(empresaId, serie, general, asignaciones, ct).ConfigureAwait(false) is { } seUsa)
        {
            return Resultado.Fallo<SerieDto>(seUsa);
        }

        if (datos.General && !datos.Activa)
        {
            return Resultado.Fallo<SerieDto>(Error.Validacion("serie.general_de_baja", "La serie general tiene que estar activa."));
        }

        var cambios = new[] { serie.CambiarNombre(datos.Nombre), datos.Inicios is null ? Resultado.Ok() : serie.EstablecerInicios(datos.Inicios, Primeros(serie, numeros)) };
        if (cambios.FirstOrDefault(c => c.EsFallo) is { } fallo)
        {
            return Resultado.Fallo<SerieDto>(fallo.Error);
        }

        serie.Configurar(datos.ReiniciaCadaAnio, datos.SeElige, datos.Activa);
        if (datos.General && !general)
        {
            HacerGeneral(serie, asignaciones);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(Vista(serie, series, asignaciones, numeros));
    }

    public async Task<Resultado> EliminarAsync(Guid empresaId, Guid id, CancellationToken ct = default)
    {
        await BloquearAsync(empresaId, ct).ConfigureAwait(false);
        var series = await _series.ListarAsync(empresaId, ct).ConfigureAwait(false);
        if (series.FirstOrDefault(s => s.Id == id) is not { } serie)
        {
            return Resultado.Fallo(NoEsta);
        }

        if (SuyosDe(serie, await ResumenAsync(empresaId, ct).ConfigureAwait(false)).Any())
        {
            return Resultado.Fallo(Error.Conflicto("serie.con_documentos", $"Existen {DocumentosDeSerie.De(serie.TipoDocumento).EnPlural} con la serie {ComoSeDice(serie)}: no se puede eliminar. Dala de baja."));
        }

        var asignaciones = await _asignaciones.ListarAsync(empresaId, ct).ConfigureAwait(false);
        if (await NoPuedeIrseAsync(empresaId, serie, EsGeneral(serie, series, asignaciones), asignaciones, ct).ConfigureAwait(false) is { } seUsa)
        {
            return Resultado.Fallo(seUsa);
        }

        _series.Eliminar(serie);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    // ---------------------------------------------------------------------------- De quién es

    public async Task<IReadOnlyList<AsignacionSerieDto>> AsignacionesAsync(Guid empresaId, CancellationToken ct = default) =>
        (await _asignaciones.ListarAsync(empresaId, ct).ConfigureAwait(false)).Select(AsignacionSerieDto.Desde).ToList();

    /// <param name="cambiar">Si ya tenía otra, se le pone esta. Si no, falla.</param>
    /// <returns>Null si se le ha quitado la que tenía.</returns>
    public async Task<Resultado<AsignacionSerieDto?>> AsignarAsync(Guid empresaId, AsignarSerieComando comando, bool cambiar, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(comando);
        if (!Enum.IsDefined(comando.TipoDocumento))
        {
            return No(Error.Validacion("serie.tipo_no_valido", "Indica el tipo de documento de la serie."));
        }

        await BloquearAsync(empresaId, ct).ConfigureAwait(false);
        var quien = comando.Ambito == AmbitoSerie.Empresa ? Guid.Empty : comando.TerceroId ?? Guid.Empty;
        var tenia = (await _asignaciones.ListarAsync(empresaId, ct).ConfigureAwait(false))
            .FirstOrDefault(a => a.TipoDocumento == comando.TipoDocumento && a.Ambito == comando.Ambito && a.TerceroId == quien);
        if (tenia is not null && !cambiar)
        {
            return No(Error.Conflicto("serie.asignacion_duplicada", "Ya existe una serie asignada para ese documento y ámbito."));
        }

        if (string.IsNullOrWhiteSpace(comando.Prefijo) && cambiar && comando.Ambito != AmbitoSerie.Empresa)
        {
            if (tenia is not null)
            {
                _asignaciones.Eliminar(tenia);
                await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
            }

            return Resultado.Ok<AsignacionSerieDto?>(null);
        }

        // Con qué serie, antes de guardar nada: el turno de las series sigue siendo nuestro.
        var series = await _series.ListarAsync(empresaId, ct).ConfigureAwait(false);
        var prefijo = SerieNumeracion.Limpiar(comando.Prefijo);
        var serie = ResolverSerie.Buscar(series, comando.TipoDocumento, prefijo);
        if (serie.EsFallo && serie.Error.Codigo == ResolverSerie.NoExiste)
        {
            serie = SerieNumeracion.Crear(empresaId, comando.TipoDocumento, prefijo, null, _reloj);
            if (serie.EsCorrecto)
            {
                _series.Agregar(serie.Valor);
            }
        }

        if (serie.EsFallo)
        {
            return No(serie.Error);
        }

        var asignacion = AsignacionSerie.Crear(serie.Valor, comando.Ambito, comando.TerceroId, _reloj);
        if (asignacion.EsFallo)
        {
            return No(asignacion.Error);
        }

        if (tenia is null)
        {
            _asignaciones.Agregar(tenia = asignacion.Valor);
        }
        else
        {
            tenia.PasarA(serie.Valor);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok<AsignacionSerieDto?>(AsignacionSerieDto.Desde(tenia));

        static Resultado<AsignacionSerieDto?> No(Error error) => Resultado.Fallo<AsignacionSerieDto?>(error);
    }

    public async Task<Resultado> QuitarAsignacionAsync(Guid id, CancellationToken ct = default)
    {
        if (await _asignaciones.ObtenerAsync(id, ct).ConfigureAwait(false) is not { } asignacion)
        {
            return Resultado.Fallo(Error.NoEncontrado("serie.asignacion_no_encontrada", "No se encontró la asignación de serie."));
        }

        _asignaciones.Eliminar(asignacion);
        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok();
    }

    /// <summary>Pone otra serie a todos los que numeran con esta, y a la empresa si es la general. Los números que ya han dado no cambian.</summary>
    /// <returns>A cuántos.</returns>
    public async Task<Resultado<int>> PasarAsync(Guid empresaId, Guid id, Guid aId, CancellationToken ct = default)
    {
        await BloquearAsync(empresaId, ct).ConfigureAwait(false);
        var series = await _series.ListarAsync(empresaId, ct).ConfigureAwait(false);
        if (series.FirstOrDefault(s => s.Id == id) is not { } serie || series.FirstOrDefault(s => s.Id == aId) is not { } otra)
        {
            return Resultado.Fallo<int>(NoEsta);
        }

        if (serie.Id == otra.Id || otra.TipoDocumento != serie.TipoDocumento || !otra.Activa)
        {
            return Resultado.Fallo<int>(Error.Validacion("serie.destino_no_valido", $"Selecciona otra serie de {DocumentosDeSerie.De(serie.TipoDocumento).EnPlural} que esté activa."));
        }

        var asignaciones = (await _asignaciones.ListarAsync(empresaId, ct).ConfigureAwait(false)).ToList();
        var general = EsGeneral(serie, series, asignaciones);
        var suyas = asignaciones.Where(a => EsDe(a, serie) && a.Ambito != AmbitoSerie.Empresa).ToList();
        suyas.ForEach(a => a.PasarA(otra));
        if (general)
        {
            HacerGeneral(otra, asignaciones);
        }

        await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        return Resultado.Ok(suyas.Count + (general ? 1 : 0));
    }

    // ---------------------------------------------------------------------------- Reglas

    private static Error NoEsta => Error.NoEncontrado("serie.no_encontrada", "La serie no existe.");

    private Task BloquearAsync(Guid empresaId, CancellationToken ct) => _unidad.BloquearAsync(Turnos.De("series", empresaId), ct);

    private static bool EsDe(AsignacionSerie a, SerieNumeracion s) => a.TipoDocumento == s.TipoDocumento && a.Prefijo == s.Prefijo;

    /// <summary>La general es la que tiene puesta la empresa y, si no tiene ninguna, la que nació con ella.</summary>
    private static bool EsGeneral(SerieNumeracion s, IReadOnlyList<SerieNumeracion> series, IReadOnlyList<AsignacionSerie> asignaciones)
    {
        if (!s.Activa)
        {
            return false;
        }

        var suyas = series.Where(x => x.TipoDocumento == s.TipoDocumento && x.Activa).ToList();
        var puesta = asignaciones.FirstOrDefault(a => a.Ambito == AmbitoSerie.Empresa && a.TipoDocumento == s.TipoDocumento)?.Prefijo;
        var general = new[] { puesta, DocumentosDeSerie.PrefijoDe(s.TipoDocumento) }.OfType<string>().Select(p => suyas.Find(x => x.Prefijo == p)).FirstOrDefault(x => x is not null)
            ?? suyas.MinBy(x => x.CreadoEn);
        return general?.Id == s.Id;
    }

    private void HacerGeneral(SerieNumeracion serie, List<AsignacionSerie> asignaciones)
    {
        if (asignaciones.Find(a => a.Ambito == AmbitoSerie.Empresa && a.TipoDocumento == serie.TipoDocumento) is { } puesta)
        {
            puesta.PasarA(serie);
            return;
        }

        var nueva = AsignacionSerie.Crear(serie, AmbitoSerie.Empresa, null, _reloj).Valor;
        _asignaciones.Agregar(nueva);
        asignaciones.Add(nueva);
    }

    private static Error? YaEsta(IReadOnlyList<SerieNumeracion> series, SerieNumeracion esta, TipoDocumento tipo, string prefijo) =>
        series.Any(s => s.Id != esta.Id && s.TipoDocumento == tipo && s.Prefijo == prefijo)
            ? Error.Conflicto("serie.duplicada", $"Ya hay una serie de {DocumentosDeSerie.De(tipo).EnPlural} {(prefijo.Length == 0 ? "sin prefijo" : $"«{prefijo}»")}.")
            : ResolverSerie.DeOtros(series.Where(s => s.Id != esta.Id).ToList(), tipo, prefijo) is { } otra ? ResolverSerie.NoSeMezclan(otra) : null;

    private async Task<Error?> NoCambiaDePrefijoAsync(Guid empresaId, SerieNumeracion serie, TipoDocumento aTipo, IReadOnlyList<UsoDeNumeros> numeros, bool general,
        IReadOnlyList<AsignacionSerie> asignaciones, CancellationToken ct)
    {
        if (SuyosDe(serie, numeros).Any())
        {
            return Error.Conflicto("serie.con_documentos", $"La serie {ComoSeDice(serie)} ya ha numerado documentos: su prefijo no se cambia. Para otro prefijo, crea una serie nueva.");
        }

        if (aTipo != serie.TipoDocumento && (general || asignaciones.Any(a => EsDe(a, serie))))
        {
            return Error.Conflicto("serie.en_uso", $"Con la serie {ComoSeDice(serie)} se numeran {DocumentosDeSerie.De(serie.TipoDocumento).EnPlural}: para otros documentos, crea una serie nueva.");
        }

        return Puesta(serie, await UsosAsync(empresaId, serie, ct).ConfigureAwait(false));
    }

    private async Task<Error?> NoPuedeIrseAsync(Guid empresaId, SerieNumeracion serie, bool general, IReadOnlyList<AsignacionSerie> asignaciones, CancellationToken ct)
    {
        if (general)
        {
            return Error.Conflicto("serie.es_la_general", $"La serie {ComoSeDice(serie)} es la general de la empresa para {DocumentosDeSerie.De(serie.TipoDocumento).EnPlural}: asigna antes otra.");
        }

        var suyas = asignaciones.Count(a => EsDe(a, serie) && a.Ambito != AmbitoSerie.Empresa);
        return suyas > 0
            ? Error.Conflicto("serie.en_uso", $"La serie {ComoSeDice(serie)} la {(suyas == 1 ? "tiene uno" : $"tienen {suyas}")} entre clientes, proveedores y centros: pásalos antes a otra.")
            : Puesta(serie, await UsosAsync(empresaId, serie, ct).ConfigureAwait(false));
    }

    private static Error? Puesta(SerieNumeracion serie, IReadOnlyList<UsoDeSerie> usos) => usos.Count == 0 ? null
        : Error.Conflicto("serie.en_uso", $"La serie {ComoSeDice(serie)} está puesta en {string.Join(", ", usos.Take(3).Select(u => $"{u.Que.ToLowerInvariant()} «{u.Nombre}»"))}{(usos.Count > 3 ? $" y {usos.Count - 3} más" : "")}: cámbiala antes ahí.");

    private static string ComoSeDice(SerieNumeracion serie) => serie.Prefijo.Length == 0 ? "sin prefijo" : $"«{serie.Prefijo}»";

    // ---------------------------------------------------------------------------- Números

    private async Task<IReadOnlyList<UsoDeNumeros>> ResumenAsync(Guid empresaId, CancellationToken ct)
    {
        var todos = new List<UsoDeNumeros>();
        foreach (var modulo in _numeros)
        {
            todos.AddRange(await modulo.ResumenAsync(empresaId, ct).ConfigureAwait(false));
        }

        return todos;
    }

    private async Task<IReadOnlyList<UsoDeSerie>> UsosAsync(Guid empresaId, SerieNumeracion serie, CancellationToken ct)
    {
        var todos = new List<UsoDeSerie>();
        foreach (var quien in _usos)
        {
            todos.AddRange(await quien.DeAsync(empresaId, serie.TipoDocumento, serie.Prefijo, ct).ConfigureAwait(false));
        }

        return todos;
    }

    private static IEnumerable<UsoDeNumeros> SuyosDe(SerieNumeracion serie, IReadOnlyList<UsoDeNumeros> numeros) =>
        numeros.Where(n => n.Tipo == DocumentosDeSerie.De(serie.TipoDocumento).Contador && n.Prefijo == serie.Prefijo);

    private static Dictionary<int, long> Primeros(SerieNumeracion serie, IReadOnlyList<UsoDeNumeros> numeros) =>
        SuyosDe(serie, numeros).ToDictionary(n => n.Ejercicio, n => n.Primero);

    private SerieDto Vista(SerieNumeracion serie, IReadOnlyList<SerieNumeracion> series, IReadOnlyList<AsignacionSerie> asignaciones, IReadOnlyList<UsoDeNumeros> numeros)
    {
        var suyos = SuyosDe(serie, numeros).ToList();
        var anio = _reloj.Hoy.Year;
        var este = suyos.Find(n => n.Ejercicio == anio);
        var numeracion = serie.Numeracion(anio);
        var siguiente = numeracion.Siguiente(este?.Ultimo, suyos.Where(n => n.Ejercicio < anio).MaxBy(n => n.Ejercicio)?.Ultimo);
        var primero = numeracion.PrimerNumero ?? (serie.ReiniciaCadaAnio ? 1 : este?.Primero ?? 1);
        return new SerieDto(serie.Id, serie.TipoDocumento, anio, serie.Prefijo, siguiente)
        {
            Nombre = serie.Nombre,
            Siguiente = serie.Numero(anio, siguiente),
            ReiniciaCadaAnio = serie.ReiniciaCadaAnio,
            SeElige = serie.SeElige,
            Activa = serie.Activa,
            General = EsGeneral(serie, series, asignaciones),
            Inicios = serie.Inicios,
            Documentos = este?.Documentos ?? 0,
            UltimaFecha = este?.UltimaFecha,
            Faltan = este is null ? 0 : Math.Max(0, este.Ultimo - Math.Min(primero, este.Primero) + 1 - este.Distintos),
            Numerada = suyos.Count > 0,
            Asignaciones = asignaciones.Count(a => EsDe(a, serie) && a.Ambito != AmbitoSerie.Empresa),
        };
    }
}
