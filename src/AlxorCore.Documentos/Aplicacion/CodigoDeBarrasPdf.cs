namespace AlxorCore.Documentos.Aplicacion;

/// <summary>Cómo se dibuja un código de barras.</summary>
public enum SimbologiaBarras
{
    /// <summary>EAN-13, y UPC-A con un cero delante.</summary>
    Ean13 = 1,
    Ean8 = 2,

    /// <summary>ITF-14: el de las cajas.</summary>
    Itf14 = 3,

    /// <summary>Code 128: letras y cifras. También el GS1-128, que lleva lote y caducidad.</summary>
    Code128 = 4,
}

/// <summary>
/// Un código de barras listo para dibujar: el ancho de cada barra y de cada hueco, alternados y empezando por una barra, en módulos.
/// </summary>
/// <param name="Texto">Lo que se lee debajo.</param>
/// <param name="ModulosPorUnidad">En cuántas partes se mide el módulo: el ITF-14 tiene barras de dos veces y media.</param>
/// <param name="Izquierda">Hueco en blanco que necesita el lector a la izquierda, en las mismas partes.</param>
public sealed record CodigoDeBarrasPdf(SimbologiaBarras Simbologia, string Texto, IReadOnlyList<int> Anchos, int Izquierda, int Derecha, int ModulosPorUnidad = 1)
{
    // Módulo más estrecho que se lee bien impreso con una impresora normal, en milímetros.
    private const float ModuloMinimo = 0.25f;

    /// <summary>Separa en un Code 128 los datos de longitud variable y, al principio, dice que es un GS1-128.</summary>
    public const char Fnc1 = '\u001d';

    /// <summary>Lo que ocupa con sus huecos, en partes de módulo.</summary>
    public int Ancho => Izquierda + Anchos.Sum() + Derecha;

    /// <summary>Ancho mínimo con el que se lee, en milímetros.</summary>
    public float AnchoMinimo => Ancho * ModuloMinimo / ModulosPorUnidad;

    // Juegos A (cifras impares) y B; el C es el inverso del A. Huecos y barras de cada cifra.
    private static readonly string[] EanA = ["3211", "2221", "2122", "1411", "1132", "1231", "1114", "1312", "1213", "3112"];

    // Qué juego lleva cada una de las seis cifras de la izquierda según la primera, que no se dibuja.
    private static readonly string[] EanPrimera = ["AAAAAA", "AABABB", "AABBAB", "AABBBA", "ABAABB", "ABBAAB", "ABBBAA", "ABABAB", "ABABBA", "ABBABA"];

    // Barras anchas (1) y estrechas (0) de cada cifra del entrelazado 2 de 5.
    private static readonly string[] Itf = ["00110", "10001", "01001", "11000", "00101", "10100", "01100", "00011", "10010", "01010"];

    // Los 107 símbolos del Code 128 (ISO/IEC 15417, tabla 1).
    private static readonly string[] C128 =
    [
        "212222", "222122", "222221", "121223", "121322", "131222", "122213", "122312", "132212", "221213", "221312", "231212", "112232", "122132", "122231", "113222", "123122", "123221", "223211",
        "221132", "221231", "213212", "223112", "312131", "311222", "321122", "321221", "312212", "322112", "322211", "212123", "212321", "232121", "111323", "131123", "131321", "112313", "132113",
        "132311", "211313", "231113", "231311", "112133", "112331", "132131", "113123", "113321", "133121", "313121", "211331", "231131", "213113", "213311", "213131", "311123", "311321", "331121",
        "312113", "312311", "332111", "314111", "221411", "431111", "111224", "111422", "121124", "121421", "141122", "141221", "112214", "112412", "122114", "122411", "142112", "142211", "241211",
        "221114", "413111", "241112", "134111", "111242", "121142", "121241", "114212", "124112", "124211", "411212", "421112", "421211", "212141", "214121", "412121", "111143", "111341", "131141",
        "114113", "114311", "411113", "411311", "113141", "114131", "311141", "411131", "211412", "211214", "211232", "2331112",
    ];

    private const int CambioC = 99;
    private const int CambioB = 100;
    private const int SimboloFnc1 = 102;
    private const int InicioB = 104;
    private const int InicioC = 105;
    private const int Fin = 106;

    /// <summary>De 13 cifras; con 12 se dibuja como UPC-A. Null si no lo son.</summary>
    public static CodigoDeBarrasPdf? Ean13(string cifras)
    {
        ArgumentNullException.ThrowIfNull(cifras);
        if (cifras.Length is not (12 or 13) || !cifras.All(char.IsAsciiDigit))
        {
            return null;
        }

        var c = cifras.PadLeft(13, '0');
        var juegos = EanPrimera[c[0] - '0'];
        var anchos = new List<int> { 1, 1, 1 };
        for (var i = 0; i < 6; i++)
        {
            anchos.AddRange(Ean(c[i + 1], juegos[i] == 'B'));
        }

        anchos.AddRange([1, 1, 1, 1, 1]);
        for (var i = 7; i < 13; i++)
        {
            anchos.AddRange(Ean(c[i], false));
        }

        anchos.AddRange([1, 1, 1]);
        return new CodigoDeBarrasPdf(SimbologiaBarras.Ean13, cifras, anchos, 11, 7);
    }

    /// <summary>De 8 cifras. Null si no lo son.</summary>
    public static CodigoDeBarrasPdf? Ean8(string cifras)
    {
        ArgumentNullException.ThrowIfNull(cifras);
        if (cifras.Length != 8 || !cifras.All(char.IsAsciiDigit))
        {
            return null;
        }

        var anchos = new List<int> { 1, 1, 1 };
        anchos.AddRange(cifras.Take(4).SelectMany(c => Ean(c, false)));
        anchos.AddRange([1, 1, 1, 1, 1]);
        anchos.AddRange(cifras.Skip(4).SelectMany(c => Ean(c, false)));
        anchos.AddRange([1, 1, 1]);
        return new CodigoDeBarrasPdf(SimbologiaBarras.Ean8, cifras, anchos, 7, 7);
    }

    /// <summary>De 14 cifras. Null si no lo son.</summary>
    public static CodigoDeBarrasPdf? Itf14(string cifras)
    {
        ArgumentNullException.ThrowIfNull(cifras);
        if (cifras.Length != 14 || !cifras.All(char.IsAsciiDigit))
        {
            return null;
        }

        static int Parte(char ancha) => ancha == '1' ? 5 : 2;
        var anchos = new List<int> { 2, 2, 2, 2 };
        for (var i = 0; i < 14; i += 2)
        {
            // Una cifra va en las barras y la siguiente en los huecos que quedan entre ellas.
            var (barras, huecos) = (Itf[cifras[i] - '0'], Itf[cifras[i + 1] - '0']);
            for (var j = 0; j < 5; j++)
            {
                anchos.Add(Parte(barras[j]));
                anchos.Add(Parte(huecos[j]));
            }
        }

        anchos.AddRange([5, 2, 2]);
        return new CodigoDeBarrasPdf(SimbologiaBarras.Itf14, cifras, anchos, 20, 20, 2);
    }

    /// <summary>Letras sin tilde, cifras y signos corrientes. Null si lleva algo que un Code 128 no puede llevar o es demasiado largo.</summary>
    /// <param name="datos">Con <see cref="Fnc1"/> delante es un GS1-128.</param>
    /// <param name="texto">Lo que se lee debajo; null = los datos.</param>
    public static CodigoDeBarrasPdf? Code128(string datos, string? texto = null)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (datos.Length is 0 or > 80 || datos.Any(c => c != Fnc1 && c is < ' ' or > '~'))
        {
            return null;
        }

        // Las cifras van de dos en dos (juego C) si hay bastantes seguidas para que compense cambiar de juego.
        int Cifras(int desde)
        {
            var n = 0;
            while (desde + n < datos.Length && char.IsAsciiDigit(datos[desde + n]))
            {
                n++;
            }

            return n;
        }

        var simbolos = new List<int>();
        var enC = false;
        var i = 0;
        var primero = datos.TakeWhile(c => c == Fnc1).Count();
        enC = Cifras(primero) >= 4 || (Cifras(primero) == 2 && primero + 2 == datos.Length);
        simbolos.Add(enC ? InicioC : InicioB);
        while (i < datos.Length)
        {
            if (datos[i] == Fnc1)
            {
                simbolos.Add(SimboloFnc1);
                i++;
                continue;
            }

            var seguidas = Cifras(i);
            if (enC && seguidas < 2)
            {
                simbolos.Add(CambioB);
                enC = false;
            }
            else if (!enC && seguidas >= (i + seguidas == datos.Length ? 4 : 6) && seguidas % 2 == 0)
            {
                simbolos.Add(CambioC);
                enC = true;
            }

            if (enC)
            {
                simbolos.Add(((datos[i] - '0') * 10) + (datos[i + 1] - '0'));
                i += 2;
            }
            else
            {
                simbolos.Add(datos[i] - ' ');
                i++;
            }
        }

        simbolos.Add((simbolos[0] + simbolos.Skip(1).Select((s, n) => s * (n + 1)).Sum()) % 103);
        simbolos.Add(Fin);
        return new CodigoDeBarrasPdf(SimbologiaBarras.Code128, texto ?? datos, simbolos.SelectMany(s => C128[s]).Select(c => c - '0').ToList(), 10, 10);
    }

    // El juego B es el A leído al revés; en barras y huecos, el C es igual que el A pero empezando por una barra.
    private static IEnumerable<int> Ean(char cifra, bool juegoB) => (juegoB ? EanA[cifra - '0'].Reverse() : EanA[cifra - '0']).Select(c => c - '0');
}
