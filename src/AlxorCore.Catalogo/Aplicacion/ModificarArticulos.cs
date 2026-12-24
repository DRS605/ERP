using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Catalogo.Aplicacion;

/// <summary>Cómo se llaman las copias.</summary>
/// <param name="Buscar">Lo que se cambia en el nombre de cada uno; el que no lo lleva se queda en «… (copia)».</param>
/// <param name="Por">Lo que se pone en su lugar.</param>
public sealed record NombreDeCopia(string? Buscar = null, string? Por = null)
{
    public string De(string nombre)
    {
        ArgumentNullException.ThrowIfNull(nombre);
        const string Copia = " (copia)";
        return !string.IsNullOrWhiteSpace(Buscar) && nombre.Contains(Buscar.Trim(), StringComparison.OrdinalIgnoreCase)
            ? string.Join(' ', nombre.Replace(Buscar.Trim(), Por?.Trim() ?? "", StringComparison.OrdinalIgnoreCase).Split(' ', StringSplitOptions.RemoveEmptyEntries))
            : (nombre.Length + Copia.Length <= Producto.LongitudMaximaNombre ? nombre : nombre[..(Producto.LongitudMaximaNombre - Copia.Length)]) + Copia;
    }
}

/// <summary>Pone los mismos datos en muchos artículos a la vez, y copia muchos a la vez cambiándoles los que se diga.</summary>
public sealed class ModificarArticulos
{
    private const int Maximo = 50_000;

    // Lo que es de un solo artículo: una copia tiene el suyo.
    private static readonly HashSet<string> Suyos = new(StringComparer.Ordinal) { CamposArticulo.Codigo, CamposArticulo.CodigoDeBarras, "codigosBarras", "activo" };

    private readonly EditorDeFichas _editor;

    public ModificarArticulos(EditorDeFichas editor) => _editor = editor;

    /// <param name="valores">El valor de cada dato por su clave; vacío o null lo quita.</param>
    public async Task<Resultado<ResultadoImportacionArticulos>> EjecutarAsync(Guid grupoId, Guid empresaId, IReadOnlyCollection<Guid> articulos, IReadOnlyDictionary<string, string?> valores, bool previsualizar,
        CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(articulos);
        ArgumentNullException.ThrowIfNull(valores);
        var libro = await _editor.AbrirAsync(grupoId, empresaId, !previsualizar, ct).ConfigureAwait(false);
        if (Revisar(libro, articulos, valores, exigeAlguno: true) is { } error)
        {
            return Resultado.Fallo<ResultadoImportacionArticulos>(error);
        }

        var fichas = articulos.Distinct().Select((id, i) => new FichaEscrita(i + 1, id, valores)).ToList();
        return Resultado.Ok(ResultadoImportacionArticulos.De(await _editor.EscribirAsync(grupoId, empresaId, libro, fichas,
            new OpcionesDeEscritura(previsualizar, VaciosBorran: true, Proceso: ProcesoPrecio.Modificacion), ct).ConfigureAwait(false), previsualizar));
    }

    /// <summary>Da de alta una copia de cada uno, con el siguiente código de su familia y sin códigos de barras. Los componentes, los proveedores y las variantes no se copian.</summary>
    /// <param name="valores">Lo que cambia en todas las copias.</param>
    public async Task<Resultado<ResultadoImportacionArticulos>> CopiarAsync(Guid grupoId, Guid empresaId, IReadOnlyCollection<Guid> articulos, NombreDeCopia nombre, IReadOnlyDictionary<string, string?> valores,
        bool previsualizar, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(articulos);
        ArgumentNullException.ThrowIfNull(nombre);
        ArgumentNullException.ThrowIfNull(valores);
        var libro = await _editor.AbrirAsync(grupoId, empresaId, !previsualizar, ct).ConfigureAwait(false);
        if (Revisar(libro, articulos, valores, exigeAlguno: false) is { } error)
        {
            return Resultado.Fallo<ResultadoImportacionArticulos>(error);
        }

        var fichas = articulos.Distinct().Where(libro.Articulos.ContainsKey).Select((id, i) =>
        {
            var original = libro.Ficha(libro.Articulos[id]);
            var suyos = libro.Campos.Where(c => c.Exportable && !Suyos.Contains(c.Clave)).ToDictionary(c => c.Clave, c => CamposArticulo.Escrito(c.Leer(original, libro.Maestros)), StringComparer.Ordinal);
            suyos[CamposArticulo.Codigo] = null;
            suyos["nombre"] = nombre.De(original.Articulo.Nombre);
            foreach (var (clave, valor) in valores)
            {
                suyos[clave] = valor;
            }

            return new FichaEscrita(i + 1, null, suyos);
        }).ToList();
        return Resultado.Ok(ResultadoImportacionArticulos.De(await _editor.EscribirAsync(grupoId, empresaId, libro, fichas, new OpcionesDeEscritura(previsualizar, Proceso: ProcesoPrecio.Copia), ct).ConfigureAwait(false),
            previsualizar));
    }

    private static Error? Revisar(LibroDeFichas libro, IReadOnlyCollection<Guid> articulos, IReadOnlyDictionary<string, string?> valores, bool exigeAlguno)
    {
        if (articulos.Count == 0)
        {
            return Error.Validacion("articulos.ninguno", "Selecciona al menos un artículo.");
        }

        if (articulos.Count > Maximo)
        {
            return Error.Validacion("articulos.demasiados", $"Selecciona {Maximo} artículos como máximo.");
        }

        if (exigeAlguno && valores.Count == 0)
        {
            return Error.Validacion("articulos.sin_cambios", "Selecciona el dato a modificar.");
        }

        return valores.Keys.FirstOrDefault(clave => libro.Campos.FirstOrDefault(c => c.Clave == clave) is not { EnBloque: true }) is { } mal
            ? Error.Validacion("articulos.campo_no_valido", libro.Campos.FirstOrDefault(c => c.Clave == mal) is { } campo ? $"«{campo.Nombre}» es distinto en cada artículo: cámbialo en su ficha." : $"El dato «{mal}» no existe.")
            : null;
    }
}
