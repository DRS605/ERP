using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Un código leído de un fichero con la nomenclatura.</summary>
/// <param name="Unidad">Lo que trae en la columna de la unidad suplementaria: «-» o vacío si no lleva. Se mira solo si el fichero tiene esa columna.</param>
public sealed record FilaMercancia(int Fila, string Codigo, string? Descripcion, string? Unidad);

/// <summary>Los códigos de un fichero y qué columnas trae.</summary>
public sealed record FicheroMercancias(IReadOnlyList<FilaMercancia> Filas, bool ConDescripcion, bool ConUnidad);

/// <summary>Cómo se importa.</summary>
/// <param name="AnadirNuevos">Da de alta los que no están. Si no, solo pone al día los que hay.</param>
/// <param name="Anio">El fichero es la nomenclatura completa de ese año: los que no vienen dejaron de valer el 31 de diciembre anterior. Null = no lo es.</param>
public sealed record OpcionesImportarMercancias(bool AnadirNuevos = true, int? Anio = null, bool Previsualizar = true);

/// <summary>Un código que cambia al importar.</summary>
/// <param name="Nuevo">No estaba; si no, cambia.</param>
/// <param name="UnidadAnterior">La que tenía, si cambia.</param>
public sealed record MercanciaImportadaDto(string Codigo, string? Descripcion, string? UnidadSuplementaria, bool Nuevo, string? UnidadAnterior, int Articulos);

/// <summary>Un código que se usa y no viene en la nomenclatura del año: hay que sustituirlo.</summary>
public sealed record MercanciaSinRelevoDto(Guid Id, string Codigo, string? Descripcion, int Articulos, int Familias);

/// <summary>Un código del fichero que no se ha podido leer.</summary>
public sealed record ErrorMercanciaDto(int Fila, string Mensaje);

/// <summary>Qué cambia, o ha cambiado, al importar.</summary>
/// <param name="Leidos">Códigos que trae el fichero.</param>
/// <param name="Terminan">Los del maestro que no vienen y dejan de valer.</param>
/// <param name="SinRelevo">De esos, los que se usan.</param>
/// <param name="Cambios">Los que son nuevos o cambian: los que se usan primero, y como mucho 200.</param>
public sealed record ImportacionMercanciasDto(int Leidos, int Nuevos, int Cambian, int Iguales, int NoEstan, int Terminan, IReadOnlyList<MercanciaSinRelevoDto> SinRelevo,
    IReadOnlyList<MercanciaImportadaDto> Cambios, int ConError, IReadOnlyList<ErrorMercanciaDto> Errores, bool Aplicado);

/// <summary>
/// Caso de uso: poner al día los códigos de mercancía con la nomenclatura combinada que se publica cada año: descripción y unidad
/// suplementaria de cada uno, cuáles son nuevos y cuáles han dejado de valer.
/// </summary>
public sealed class ImportarMercancias
{
    private const int MaximoCambios = 200;
    private const int MaximoErrores = 50;

    private readonly IRepositorioMercancias _repositorio;
    private readonly IUnidadDeTrabajoCatalogo _unidad;
    private readonly IReloj _reloj;

    public ImportarMercancias(IRepositorioMercancias repositorio, IUnidadDeTrabajoCatalogo unidad, IReloj reloj)
    {
        _repositorio = repositorio;
        _unidad = unidad;
        _reloj = reloj;
    }

    public async Task<Resultado<ImportacionMercanciasDto>> EjecutarAsync(Guid grupoId, FicheroMercancias fichero, OpcionesImportarMercancias opciones, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(fichero);
        ArgumentNullException.ThrowIfNull(opciones);
        if (opciones.Anio is { } anio && Math.Abs(anio - _reloj.Hoy.Year) > 20)
        {
            return Resultado.Fallo<ImportacionMercanciasDto>(Error.Validacion("mercancia.anio_no_valido", $"{anio} no parece el año de una nomenclatura."));
        }

        var usos = await _repositorio.UsosAsync(ct).ConfigureAwait(false);
        var maestro = (await _repositorio.ListarAsync(ct).ConfigureAwait(false)).ToDictionary(c => c.Codigo, StringComparer.Ordinal);
        var errores = new List<ErrorMercanciaDto>();
        var cambios = new List<MercanciaImportadaDto>();
        var vistos = new HashSet<string>(StringComparer.Ordinal);
        var otraUnidad = new List<string>();
        var (iguales, noEstan) = (0, 0);

        foreach (var fila in fichero.Filas)
        {
            if (!vistos.Add(fila.Codigo))
            {
                errores.Add(new ErrorMercanciaDto(fila.Fila, $"El código {fila.Codigo} está repetido en el fichero."));
                continue;
            }

            var unidad = UnidadesSuplementarias.Buscar(fila.Unidad, out var reconocida);
            if (!reconocida)
            {
                errores.Add(new ErrorMercanciaDto(fila.Fila, $"{fila.Codigo}: «{fila.Unidad!.Trim()}» no es una unidad suplementaria conocida."));
                continue;
            }

            var articulos = usos.GetValueOrDefault(fila.Codigo).Articulos;
            if (!maestro.TryGetValue(fila.Codigo, out var actual))
            {
                if (!opciones.AnadirNuevos)
                {
                    noEstan++;
                    continue;
                }

                var nuevo = CodigoMercancia.Crear(grupoId, new DatosCodigoMercancia(fila.Codigo, fila.Descripcion, unidad?.Codigo), _reloj);
                if (nuevo.EsFallo)
                {
                    errores.Add(new ErrorMercanciaDto(fila.Fila, nuevo.Error.Mensaje));
                    continue;
                }

                cambios.Add(new MercanciaImportadaDto(fila.Codigo, nuevo.Valor.Descripcion, unidad?.Codigo, true, null, articulos));
                if (!opciones.Previsualizar)
                {
                    _repositorio.Agregar(nuevo.Valor);
                }

                continue;
            }

            // Lo que el fichero no trae se conserva. Un código que vuelve a estar en la nomenclatura del año vuelve a valer.
            var datos = new DatosCodigoMercancia(actual.Codigo, fichero.ConDescripcion ? fila.Descripcion ?? actual.Descripcion : actual.Descripcion,
                fichero.ConUnidad ? unidad?.Codigo : actual.UnidadSuplementaria, opciones.Anio is { } a && actual.VigenteHasta?.Year < a ? null : actual.VigenteHasta, actual.Observaciones);
            if (Mismo(datos, actual))
            {
                iguales++;
                continue;
            }

            var otra = datos.UnidadSuplementaria != actual.UnidadSuplementaria;
            cambios.Add(new MercanciaImportadaDto(fila.Codigo, datos.Descripcion, datos.UnidadSuplementaria, false, otra ? actual.UnidadSuplementaria ?? "—" : null, articulos));
            if (opciones.Previsualizar)
            {
                continue;
            }

            if (otra && articulos > 0)
            {
                otraUnidad.Add(actual.Codigo);
            }

            var r = actual.Actualizar(datos, _reloj);
            if (r.EsFallo)
            {
                return Resultado.Fallo<ImportacionMercanciasDto>(r.Error);
            }
        }

        // Los TARIC son subdivisiones: valen mientras valga su código de 8 cifras, y la nomenclatura no los trae.
        var fin = opciones.Anio is { } delAnio ? new DateOnly(delAnio - 1, 12, 31) : (DateOnly?)null;
        var terminan = fin is not { } hasta || vistos.Count == 0 ? [] : maestro.Values
            .Where(c => !vistos.Contains(c.Codigo) && !(c.Codigo.Length == 10 && vistos.Contains(c.Codigo[..8])) && (c.VigenteHasta is null || c.VigenteHasta > hasta))
            .OrderBy(c => c.Codigo, StringComparer.Ordinal).ToList();
        var sinRelevo = terminan.Select(c => (Codigo: c, Uso: usos.GetValueOrDefault(c.Codigo))).Where(x => x.Uso.Articulos + x.Uso.Familias > 0)
            .Select(x => new MercanciaSinRelevoDto(x.Codigo.Id, x.Codigo.Codigo, x.Codigo.Descripcion, x.Uso.Articulos, x.Uso.Familias)).ToList();

        if (!opciones.Previsualizar)
        {
            terminan.ForEach(c => c.Terminar(fin!.Value, _reloj));
            if (otraUnidad.Count > 0)
            {
                await _repositorio.QuitarFactorAsync(otraUnidad, ct).ConfigureAwait(false);
            }

            await _unidad.GuardarCambiosAsync(ct).ConfigureAwait(false);
        }

        var nuevos = cambios.Count(c => c.Nuevo);
        return Resultado.Ok(new ImportacionMercanciasDto(vistos.Count, nuevos, cambios.Count - nuevos, iguales, noEstan, terminan.Count, sinRelevo,
            cambios.OrderByDescending(c => c.Articulos > 0).ThenBy(c => c.Nuevo).ThenBy(c => c.Codigo, StringComparer.Ordinal).Take(MaximoCambios).ToList(),
            errores.Count, errores.Take(MaximoErrores).ToList(), !opciones.Previsualizar));
    }

    private static bool Mismo(DatosCodigoMercancia datos, CodigoMercancia actual) =>
        (datos.Descripcion, datos.UnidadSuplementaria, datos.VigenteHasta) == (actual.Descripcion, actual.UnidadSuplementaria, actual.VigenteHasta);
}
