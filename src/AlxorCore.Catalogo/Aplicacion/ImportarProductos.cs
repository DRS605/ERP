using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Aplicacion;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Una fila de un fichero de artículos: el valor de cada dato por su clave (<see cref="CampoArticulo.Clave"/>).</summary>
public sealed record FilaDeArticulo(int Fila, IReadOnlyDictionary<string, string?> Valores);

/// <summary>Qué se hace con una fila cuyo código, o cuyo código de barras si no trae código, ya es de un artículo.</summary>
public enum SiYaExiste
{
    /// <summary>Es un error: el fichero solo trae artículos nuevos.</summary>
    Rechazar = 1,

    /// <summary>Se cambia el artículo con lo que trae.</summary>
    Actualizar = 2,

    /// <summary>Se deja como está.</summary>
    Omitir = 3,
}

/// <param name="SoloExistentes">Lo que no está en el catálogo no se da de alta.</param>
/// <param name="VaciosBorran">Una celda vacía quita ese dato a los artículos que ya existen. Si no, se queda como estaba.</param>
public sealed record OpcionesImportacionArticulos(SiYaExiste SiYaExiste = SiYaExiste.Rechazar, bool SoloExistentes = false, bool VaciosBorran = false, bool PuntoDeMillares = false, string? Fichero = null);

/// <summary>Qué ha pasado, o pasaría, con un fichero de artículos.</summary>
/// <param name="Correctas">Las filas que se han entendido y no se han omitido.</param>
/// <param name="Importadas">Los artículos dados de alta o cambiados.</param>
/// <param name="Filas">Las primeras de cada clase.</param>
public sealed record ResultadoImportacionArticulos(int Total, int Correctas, int Importadas, bool Previsualizacion, IReadOnlyList<ErrorFila> Errores, int Nuevos, int Cambian, int Iguales, int Omitidos,
    IReadOnlyList<FichaTratada> Filas)
{
    /// <summary>Las filas de cada clase que se detallan: un fichero puede traer miles.</summary>
    public const int FilasPorClase = 500;

    public static ResultadoImportacionArticulos De(IReadOnlyList<FichaTratada> fichas, bool previsualizacion)
    {
        ArgumentNullException.ThrowIfNull(fichas);
        int Son(EstadoFicha estado) => fichas.Count(f => f.Estado == estado);
        var (nuevas, cambian, iguales, omitidas) = (Son(EstadoFicha.Nueva), Son(EstadoFicha.Cambia), Son(EstadoFicha.Igual), Son(EstadoFicha.Omitida));
        return new ResultadoImportacionArticulos(fichas.Count, nuevas + cambian + iguales, previsualizacion ? 0 : nuevas + cambian, previsualizacion,
            fichas.Where(f => f.Error is not null).Select(f => new ErrorFila(f.Fila, f.Error!)).ToList(), nuevas, cambian, iguales, omitidas,
            fichas.GroupBy(f => f.Estado).SelectMany(g => g.Take(FilasPorClase)).OrderBy(f => f.Fila).ToList());
    }
}

/// <summary>
/// Da de alta y cambia artículos con lo que trae un fichero. Cada fila es de un artículo: el de su código o, si no trae código, el de su
/// código de barras. Primero se mira qué haría cada una; al importar se guardan juntas las que están bien y se dice qué les pasa a las demás.
/// </summary>
public sealed class ImportarProductos
{
    private readonly EditorDeFichas _editor;

    public ImportarProductos(EditorDeFichas editor) => _editor = editor;

    /// <param name="actividades">Las que ve quien importa; null = todas.</param>
    public async Task<ResultadoImportacionArticulos> EjecutarAsync(Guid grupoId, Guid empresaId, IReadOnlyList<FilaDeArticulo> filas, OpcionesImportacionArticulos opciones, bool previsualizar,
        IReadOnlyCollection<Guid>? actividades = null, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(filas);
        ArgumentNullException.ThrowIfNull(opciones);
        var libro = await _editor.AbrirAsync(grupoId, empresaId, ct).ConfigureAwait(false);
        var codigos = new CodigosEnMemoria(libro.Articulos.Values);
        var vistas = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var fichas = new List<FichaEscrita>();
        var resueltas = new List<FichaTratada>();
        foreach (var fila in filas)
        {
            string? Valor(string clave) => fila.Valores.GetValueOrDefault(clave)?.Trim() is { Length: > 0 } v ? v : null;
            var (codigo, barras) = (Valor(CamposArticulo.Codigo), Valor(CamposArticulo.CodigoDeBarras));
            var actual = codigos.Con(codigo, codigo is null ? barras : null) is { } id ? libro.Articulos.GetValueOrDefault(id) : null;
            FichaTratada Resuelta(EstadoFicha estado, string? aviso, string? error) =>
                new(fila.Fila, estado, actual?.Id, actual?.Referencia ?? codigo ?? barras, actual?.Nombre ?? Valor("nombre") ?? "", [], aviso is null ? [] : [aviso], error);

            // Dos filas del mismo artículo: no se sabe cuál manda.
            var clave = actual?.Id.ToString() ?? (codigo is not null ? "c:" + codigo : barras is not null ? "b:" + CodigosBarras.Claves(barras)[0] : null);
            if (clave is not null && !vistas.TryAdd(clave, fila.Fila))
            {
                resueltas.Add(Resuelta(EstadoFicha.Error, null, $"El código «{codigo ?? barras}» está repetido: ya viene en la fila {vistas[clave]}."));
            }
            else if (actual is not null && opciones.SiYaExiste == SiYaExiste.Omitir)
            {
                resueltas.Add(Resuelta(EstadoFicha.Omitida, "Ya existe.", null));
            }
            else if (actual is null && opciones.SoloExistentes)
            {
                resueltas.Add(Resuelta(EstadoFicha.Omitida, "No está en el catálogo.", null));
            }
            else if (actual is not null && opciones.SiYaExiste == SiYaExiste.Actualizar && actividades is not null && actual.ActividadNegocioId is { } actividad && !actividades.Contains(actividad))
            {
                resueltas.Add(Resuelta(EstadoFicha.Error, null, "Es de una actividad de negocio que no tienes asignada."));
            }
            else
            {
                // Sin actualizar, uno que ya existe se trata como nuevo: al comprobar su código se dice de quién es.
                fichas.Add(new FichaEscrita(fila.Fila, opciones.SiYaExiste == SiYaExiste.Actualizar ? actual?.Id : null, fila.Valores));
            }
        }

        resueltas.AddRange(await _editor.EscribirAsync(grupoId, empresaId, libro, fichas,
            new OpcionesDeEscritura(previsualizar, opciones.VaciosBorran, opciones.PuntoDeMillares, ProcesoPrecio.Importacion, opciones.Fichero), ct).ConfigureAwait(false));
        return ResultadoImportacionArticulos.De(resueltas.OrderBy(f => f.Fila).ToList(), previsualizar);
    }
}
