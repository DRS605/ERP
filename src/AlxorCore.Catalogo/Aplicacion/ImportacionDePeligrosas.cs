using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Una entrada leída de un fichero con la lista del ADR.</summary>
public sealed record FilaPeligrosa(int Fila, DatosMercanciaPeligrosa Datos);

/// <summary>Las entradas de un fichero.</summary>
/// <param name="NoTransportables">Las que el ADR prohíbe transportar o deja fuera: no se importan.</param>
public sealed record FicheroPeligrosas(IReadOnlyList<FilaPeligrosa> Filas, int NoTransportables);

/// <summary>Cómo se importa.</summary>
/// <param name="AnadirNuevas">Da de alta las que no están. Si no, solo pone al día las que hay.</param>
/// <param name="ListaCompleta">El fichero trae la lista entera del ADR: las que no vienen se dan de baja.</param>
public sealed record OpcionesImportarPeligrosas(bool AnadirNuevas = true, bool ListaCompleta = false, bool Previsualizar = true);

/// <summary>Una entrada que cambia al importar.</summary>
/// <param name="Nueva">No estaba; si no, cambia.</param>
/// <param name="Cambia">Qué cambia de ella: «categoría de transporte», «túneles»…</param>
public sealed record PeligrosaImportadaDto(string NumeroOnu, string Designacion, string Clase, GrupoEmbalaje? GrupoEmbalaje, bool Nueva, IReadOnlyList<string> Cambia, int Articulos);

/// <summary>Una entrada que llevan artículos y no viene en la lista completa.</summary>
public sealed record PeligrosaSinRelevoDto(Guid Id, string NumeroOnu, string Designacion, GrupoEmbalaje? GrupoEmbalaje, int Articulos);

/// <summary>Qué cambia, o ha cambiado, al importar.</summary>
/// <param name="Cambios">Las que son nuevas o cambian: las que se usan primero, y como mucho 200.</param>
public sealed record ImportacionPeligrosasDto(int Leidas, int Nuevas, int Cambian, int Iguales, int NoEstan, int NoTransportables, int DeBaja, IReadOnlyList<PeligrosaSinRelevoDto> SinRelevo,
    IReadOnlyList<PeligrosaImportadaDto> Cambios, int ConError, IReadOnlyList<ErrorMercanciaDto> Errores, bool Aplicado);

/// <summary>
/// Caso de uso: poner al día las mercancías peligrosas con la lista del ADR (la Tabla A de su capítulo 3.2), que cambia cada dos años.
/// </summary>
public sealed class ImportarPeligrosas
{
    private const int MaximoCambios = 200;
    private const int MaximoErrores = 50;

    private readonly IRepositorioPeligrosas _repositorio;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public ImportarPeligrosas(IRepositorioPeligrosas repositorio, IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<ImportacionPeligrosasDto>> EjecutarAsync(Guid grupoId, FicheroPeligrosas fichero, OpcionesImportarPeligrosas opciones, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(fichero);
        ArgumentNullException.ThrowIfNull(opciones);

        var usos = await _repositorio.UsosAsync(ct).ConfigureAwait(false);
        var maestro = await _repositorio.ListarAsync(ct).ConfigureAwait(false);
        var errores = new List<ErrorMercanciaDto>();
        var leidas = new Dictionary<string, (FilaPeligrosa Fila, MercanciaPeligrosa Entrada)>(StringComparer.Ordinal);
        foreach (var fila in fichero.Filas)
        {
            var m = MercanciaPeligrosa.Crear(grupoId, fila.Datos, _reloj);
            if (m.EsFallo)
            {
                errores.Add(new ErrorMercanciaDto(fila.Fila, MercanciaPeligrosa.LimpiarOnu(fila.Datos.NumeroOnu) is { } onu ? $"UN {onu}: {m.Error.Mensaje}" : m.Error.Mensaje));
            }
            else if (!leidas.TryAdd(m.Valor.Busqueda, (fila, m.Valor)))
            {
                errores.Add(new ErrorMercanciaDto(fila.Fila, $"{m.Valor.Nombre} está repetida en el fichero con la misma designación."));
            }
        }

        var parejas = Emparejar(leidas, maestro);
        var cambios = new List<PeligrosaImportadaDto>();
        var (iguales, noEstan) = (0, 0);
        foreach (var (clave, (fila, nueva)) in leidas)
        {
            if (!parejas.TryGetValue(clave, out var actual))
            {
                if (!opciones.AnadirNuevas)
                {
                    noEstan++;
                    continue;
                }

                cambios.Add(new PeligrosaImportadaDto(nueva.NumeroOnu, nueva.Designacion, nueva.Clase, nueva.GrupoEmbalaje, true, [], 0));
                if (!opciones.Previsualizar)
                {
                    _repositorio.Agregar(nueva);
                }

                continue;
            }

            // Lo que el fichero no trae se conserva. La que vuelve a estar en la lista completa vuelve a valer.
            var d = fila.Datos;
            var datos = new DatosMercanciaPeligrosa(nueva.NumeroOnu, nueva.Designacion, nueva.Clase, nueva.CodigoClasificacion ?? actual.CodigoClasificacion, nueva.GrupoEmbalaje,
                string.IsNullOrWhiteSpace(d.Etiquetas) ? actual.Etiquetas : nueva.Etiquetas, nueva.CategoriaTransporte ?? actual.CategoriaTransporte, nueva.CodigoTunel ?? actual.CodigoTunel,
                nueva.CantidadLimitada ?? actual.CantidadLimitada, nueva.DisposicionesEspeciales ?? actual.DisposicionesEspeciales, nueva.NumeroPeligro ?? actual.NumeroPeligro, actual.Medida, actual.Observaciones,
                actual.Activa || opciones.ListaCompleta);
            var cambia = QueCambia(datos, actual);
            if (cambia.Count == 0)
            {
                iguales++;
                continue;
            }

            cambios.Add(new PeligrosaImportadaDto(nueva.NumeroOnu, nueva.Designacion, nueva.Clase, nueva.GrupoEmbalaje, false, cambia, usos.GetValueOrDefault(actual.Id)));
            if (!opciones.Previsualizar && actual.Actualizar(datos, _reloj) is { EsFallo: true } r)
            {
                return Resultado.Fallo<ImportacionPeligrosasDto>(r.Error);
            }
        }

        var conPareja = parejas.Values.Select(m => m.Id).ToHashSet();
        var deBaja = !opciones.ListaCompleta || leidas.Count == 0 ? [] : maestro.Where(m => m.Activa && !conPareja.Contains(m.Id)).OrderBy(m => m.Busqueda, StringComparer.Ordinal).ToList();
        var sinRelevo = deBaja.Where(m => usos.GetValueOrDefault(m.Id) > 0).Select(m => new PeligrosaSinRelevoDto(m.Id, m.NumeroOnu, m.Designacion, m.GrupoEmbalaje, usos[m.Id])).ToList();
        if (!opciones.Previsualizar)
        {
            deBaja.ForEach(m => m.DarDeBaja(_reloj));
            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        var nuevas = cambios.Count(c => c.Nueva);
        return Resultado.Ok(new ImportacionPeligrosasDto(leidas.Count, nuevas, cambios.Count - nuevas, iguales, noEstan, fichero.NoTransportables, deBaja.Count, sinRelevo,
            cambios.OrderByDescending(c => c.Articulos > 0).ThenBy(c => c.Nueva).ThenBy(c => c.NumeroOnu, StringComparer.Ordinal).ThenBy(c => c.GrupoEmbalaje).Take(MaximoCambios).ToList(),
            errores.Count, errores.Take(MaximoErrores).ToList(), !opciones.Previsualizar));
    }

    // Cada entrada del fichero con la suya del maestro: la que se llama igual o, si a la designación le han cambiado la redacción, la
    // única que queda del mismo número, código de clasificación y grupo de embalaje.
    private static Dictionary<string, MercanciaPeligrosa> Emparejar(Dictionary<string, (FilaPeligrosa Fila, MercanciaPeligrosa Entrada)> leidas, IReadOnlyList<MercanciaPeligrosa> maestro)
    {
        var porClave = maestro.ToDictionary(m => m.Busqueda, StringComparer.Ordinal);
        var parejas = leidas.Keys.Where(porClave.ContainsKey).ToDictionary(c => c, c => porClave[c], StringComparer.Ordinal);
        static (string Onu, string? Codigo, GrupoEmbalaje? Grupo) Terna(MercanciaPeligrosa m) => (m.NumeroOnu, m.CodigoClasificacion, m.GrupoEmbalaje);
        var sueltas = maestro.Where(m => !leidas.ContainsKey(m.Busqueda)).ToLookup(Terna);
        foreach (var grupo in leidas.Where(l => !porClave.ContainsKey(l.Key)).GroupBy(l => Terna(l.Value.Entrada)))
        {
            if (grupo.Count() == 1 && sueltas[grupo.Key].Count() == 1)
            {
                parejas[grupo.First().Key] = sueltas[grupo.Key].First();
            }
        }

        return parejas;
    }

    private static List<string> QueCambia(DatosMercanciaPeligrosa d, MercanciaPeligrosa m)
    {
        string?[] cambia =
        [
            d.Designacion != m.Designacion ? "designación" : null,
            d.Clase != m.Clase ? "clase" : null,
            d.CodigoClasificacion != m.CodigoClasificacion ? "código de clasificación" : null,
            d.Etiquetas != m.Etiquetas ? "etiquetas" : null,
            d.CategoriaTransporte != m.CategoriaTransporte ? "categoría de transporte" : null,
            d.CodigoTunel != m.CodigoTunel ? "túneles" : null,
            d.CantidadLimitada != m.CantidadLimitada ? "cantidad limitada" : null,
            d.DisposicionesEspeciales != m.DisposicionesEspeciales ? "disposiciones especiales" : null,
            d.NumeroPeligro != m.NumeroPeligro ? "número de peligro" : null,
            d.Activa != m.Activa ? "vuelve a estar de alta" : null,
        ];
        return cambia.OfType<string>().ToList();
    }
}
