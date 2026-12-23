using AlxorCore.Catalogo.Aplicacion;

namespace AlxorCore.Api.Comun;

/// <summary>Lee un fichero de artículos, en Excel o en CSV y con las columnas que traiga: las reconoce por su título, y la que no se le puede indicar.</summary>
public sealed class LectorArticulos
{
    // Los que son una fila de cifras, aunque la hoja de cálculo los guarde como un número.
    private static readonly HashSet<string> Codigos = [CamposArticulo.Codigo, CamposArticulo.CodigoNuevo, CamposArticulo.CodigoDeBarras, "codigoMercancia", "onu", "codigosBarras"];

    private readonly HojaDeDatos _hoja;

    private LectorArticulos(HojaDeDatos hoja, IReadOnlyList<CampoArticulo> campos)
    {
        _hoja = hoja;
        Reconocidas = Reconocer(hoja.Titulos, campos);
        // Una columna reconocida cuenta aunque venga vacía entera: puede ser que se quiera quitar ese dato a todos.
        Columnas = hoja.Columnas.Concat(Reconocidas.Values.Except(hoja.Columnas.Select(c => c.Indice)).Select(i => new ColumnaTarifa(i, hoja.Titulos[i].Trim(), null))).OrderBy(c => c.Indice).ToList();
    }

    /// <summary>Las columnas que traen algún dato y las que se reconocen por su título.</summary>
    public IReadOnlyList<ColumnaTarifa> Columnas { get; }

    /// <summary>En qué columna está cada dato, por su clave.</summary>
    public IReadOnlyDictionary<string, int> Reconocidas { get; }

    /// <summary>Los puntos de sus números separan millares.</summary>
    public bool PuntoDeMillares => _hoja.PuntoDeMillares;

    /// <exception cref="InvalidDataException">No es un Excel ni un texto.</exception>
    public static LectorArticulos Abrir(byte[] contenido, IReadOnlyList<CampoArticulo> campos)
    {
        ArgumentNullException.ThrowIfNull(campos);
        return new LectorArticulos(HojaDeDatos.Abrir(contenido, titulos => Reconocer(titulos, campos).Count, conRotulos: false), campos);
    }

    public IReadOnlyList<FilaDeArticulo> Leer(IReadOnlyDictionary<string, int> mapa)
    {
        ArgumentNullException.ThrowIfNull(mapa);
        return _hoja.Filas.Select(f => new FilaDeArticulo(f.Numero, mapa.ToDictionary(m => m.Key, m =>
        {
            var valor = HojaDeDatos.Celda(f.Celdas, m.Value);
            return Codigos.Contains(m.Key) ? HojaDeDatos.Codigo(valor) : valor;
        }, StringComparer.Ordinal))).ToList();
    }

    private static Dictionary<string, int> Reconocer(IReadOnlyList<string> titulos, IReadOnlyList<CampoArticulo> campos)
    {
        var limpios = titulos.Select(CamposArticulo.Titulo).ToList();
        var mapa = new Dictionary<string, int>(StringComparer.Ordinal);
        void Buscar(CampoArticulo campo, IEnumerable<string> nombres)
        {
            if (!mapa.ContainsKey(campo.Clave) && nombres.Select(n => limpios.IndexOf(n)).FirstOrDefault(i => i >= 0 && !mapa.ContainsValue(i), -1) is >= 0 and var i)
            {
                mapa[campo.Clave] = i;
            }
        }

        // Primero los que se titulan como la ficha: así una exportación vuelve a entrar tal cual.
        foreach (var campo in campos)
        {
            Buscar(campo, [CamposArticulo.Titulo(campo.Nombre)]);
        }

        foreach (var campo in campos)
        {
            Buscar(campo, campo.Titulos);
        }

        return mapa;
    }
}
