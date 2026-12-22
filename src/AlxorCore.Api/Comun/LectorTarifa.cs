using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Nucleo.Comun;

namespace AlxorCore.Api.Comun;

/// <summary>Lo que se puede leer de un fichero de precios.</summary>
public enum CampoTarifa
{
    /// <summary>La referencia del proveedor.</summary>
    Referencia,

    /// <summary>El código del artículo: nuestro.</summary>
    Codigo,
    CodigoBarras,
    Descripcion,
    Precio,
    Descuento,
    Descuento2,
    Unidad,
    PrecioPor,
    CantidadDesde,
    CantidadMinima,
    Multiplo,
    PlazoEntregaDias,
    PvpRecomendado,
    Divisa,
}

/// <summary>Una columna del fichero, con el primer valor que trae para reconocerla.</summary>
public sealed record ColumnaTarifa(int Indice, string Nombre, string? Ejemplo);

/// <summary>
/// Lee la tarifa que manda un proveedor, o los precios de una tarifa de venta, en Excel o en CSV y con las columnas que traiga: busca la
/// fila de títulos aunque lleve antes un membrete y reconoce las columnas por su nombre. Lo que no acierte se le puede indicar.
/// </summary>
public sealed partial class LectorTarifa
{
    public const int MaximoFilas = 50_000;

    private const int FilasDeMembrete = 30;

    // Los nombres habituales de cada columna, del más claro al más dudoso, sin tildes, signos ni mayúsculas.
    private static readonly Dictionary<CampoTarifa, string[]> NombresCompra = new()
    {
        [CampoTarifa.CodigoBarras] = ["codigo de barras", "codigo barras", "cod barras", "ean", "ean13", "ean 13", "gtin", "barcode"],
        [CampoTarifa.Codigo] = ["nuestro codigo", "nuestra referencia", "codigo cliente", "referencia cliente", "codigo propio", "codigo interno"],
        [CampoTarifa.Referencia] = ["referencia proveedor", "ref proveedor", "referencia", "ref", "su referencia", "codigo proveedor", "codigo articulo", "cod articulo", "codigo", "cod", "sku", "articulo",
            "reference", "part number", "item", "code"],
        [CampoTarifa.Descripcion] = ["descripcion", "denominacion", "nombre", "producto", "concepto", "articulo", "description"],
        [CampoTarifa.Precio] = ["precio", "precio tarifa", "precio de tarifa", "tarifa", "precio de compra", "precio compra", "precio unitario", "precio ud", "pvd", "coste", "importe", "precio neto", "neto", "price"],
        [CampoTarifa.Descuento] = ["dto 1", "dto1", "dto", "descuento 1", "descuento1", "descuento", "desc", "discount"],
        [CampoTarifa.Descuento2] = ["dto 2", "dto2", "descuento 2", "descuento2"],
        [CampoTarifa.PrecioPor] = ["precio por", "por", "cada", "base precio", "price unit"],
        [CampoTarifa.CantidadDesde] = ["cantidad desde", "desde cantidad", "a partir de", "escalado", "escala", "tramo", "desde"],
        [CampoTarifa.CantidadMinima] = ["cantidad minima", "pedido minimo", "minimo", "min", "moq"],
        [CampoTarifa.Multiplo] = ["multiplo", "multiplo de pedido", "embalaje", "unidades por caja", "uds caja", "ud caja"],
        [CampoTarifa.PlazoEntregaDias] = ["plazo", "plazo de entrega", "plazo entrega", "plazo dias", "dias", "lead time"],
        [CampoTarifa.PvpRecomendado] = ["pvp", "pvp recomendado", "pvpr", "p v p"],
        [CampoTarifa.Divisa] = ["divisa", "moneda", "currency"],
        [CampoTarifa.Unidad] = ["unidad", "unidad de medida", "unidad medida", "unidad precio", "ud", "uds", "um", "u m", "uom", "formato"],
    };

    // En una tarifa de venta no hay más códigos que los nuestros.
    private static readonly Dictionary<CampoTarifa, string[]> NombresVenta = new()
    {
        [CampoTarifa.CodigoBarras] = NombresCompra[CampoTarifa.CodigoBarras],
        [CampoTarifa.Codigo] = ["codigo", "codigo articulo", "cod articulo", "cod", "referencia", "ref", .. NombresCompra[CampoTarifa.Codigo], "sku", "articulo", "reference", "item", "code"],
        [CampoTarifa.Descripcion] = NombresCompra[CampoTarifa.Descripcion],
        [CampoTarifa.Precio] = ["precio", "precio venta", "precio de venta", "pvp", "p v p", "precio tarifa", "precio de tarifa", "tarifa", "precio sin iva", "pvp sin iva", "precio con iva", "pvp con iva",
            "precio unitario", "precio ud", "importe", "price"],
        [CampoTarifa.Descuento] = NombresCompra[CampoTarifa.Descuento],
        [CampoTarifa.PrecioPor] = NombresCompra[CampoTarifa.PrecioPor],
        [CampoTarifa.CantidadDesde] = [.. NombresCompra[CampoTarifa.CantidadDesde], "cantidad", "cantidad minima"],
        [CampoTarifa.Divisa] = NombresCompra[CampoTarifa.Divisa],
        [CampoTarifa.Unidad] = NombresCompra[CampoTarifa.Unidad],
    };

    private readonly List<(int Numero, IReadOnlyList<string> Celdas)> _filas;
    private readonly bool _comaDecimal;

    private LectorTarifa(List<(int Numero, IReadOnlyList<string> Celdas)> filas, IReadOnlyList<string> titulos, bool esTexto, Dictionary<CampoTarifa, string[]> nombres)
    {
        _filas = filas;
        // En un texto con comas decimales, «1.234» son mil doscientos treinta y cuatro; en Excel los números van siempre con punto.
        _comaDecimal = esTexto && filas.Exists(f => f.Celdas.Any(c => ComaDecimal().IsMatch(c)));
        var ancho = Math.Max(titulos.Count, filas.Count == 0 ? 0 : filas.Max(f => f.Celdas.Count));
        Columnas = Enumerable.Range(0, ancho).Select(i => new ColumnaTarifa(i, i < titulos.Count && titulos[i].Trim() is { Length: > 0 } t ? t : $"Columna {Letra(i)}",
                filas.Select(f => Celda(f.Celdas, i)).FirstOrDefault(v => v is not null)))
            .Where(c => c.Ejemplo is not null).ToList();
        Reconocidas = Reconocer(titulos, nombres).Where(m => Columnas.Any(c => c.Indice == m.Value)).ToDictionary(m => m.Key, m => m.Value);
    }

    /// <summary>Las columnas que traen algún dato.</summary>
    public IReadOnlyList<ColumnaTarifa> Columnas { get; }

    /// <summary>Las que se han reconocido por su nombre.</summary>
    public IReadOnlyDictionary<CampoTarifa, int> Reconocidas { get; }

    /// <param name="deVenta">Es una tarifa nuestra: su código es el del artículo. Si no, la de un proveedor, y es el suyo.</param>
    /// <exception cref="InvalidDataException">No es un Excel ni un texto.</exception>
    public static LectorTarifa Abrir(byte[] contenido, bool deVenta = false)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        var nombres = deVenta ? NombresVenta : NombresCompra;
        var esExcel = contenido is [0x50, 0x4B, ..];
        if (contenido is [0xD0, 0xCF, 0x11, 0xE0, ..] or [0x25, 0x50, 0x44, 0x46, ..])
        {
            throw new InvalidDataException("Guárdalo como libro de Excel (.xlsx) o como CSV.");
        }

        var todas = (esExcel ? LectorExcel.Filas(contenido) : LectorCsv.Filas(Texto(contenido))).Where(f => f.Celdas.Any(c => c.Trim().Length > 0)).ToList();
        if (todas.Count > MaximoFilas)
        {
            throw new InvalidDataException($"Tiene más de {MaximoFilas} filas.");
        }

        // La fila de títulos es, de las primeras, en la que se reconocen más columnas; si en ninguna, la primera con más de una celda.
        var titulos = todas.Take(FilasDeMembrete).Select((f, i) => (Indice: i, Cuantas: Reconocer(f.Celdas, nombres).Count)).Where(x => x.Cuantas > 1).OrderByDescending(x => x.Cuantas).ThenBy(x => x.Indice)
            .Select(x => x.Indice).FirstOrDefault(Math.Max(0, todas.FindIndex(f => f.Celdas.Count(c => c.Trim().Length > 0) > 1)));
        // Un rótulo («PAPELERÍA») ocupa una sola celda.
        var datos = todas.Skip(titulos + 1).Where(f => f.Celdas.Count(c => c.Trim().Length > 0) > 1).ToList();
        return new LectorTarifa(datos, todas.Count == 0 ? [] : todas[titulos].Celdas, !esExcel, nombres);
    }

    /// <summary>Las filas con esas columnas. Un valor que no es un número deja la fila con su motivo.</summary>
    public IReadOnlyList<FilaTarifa> Leer(IReadOnlyDictionary<CampoTarifa, int> mapa)
    {
        ArgumentNullException.ThrowIfNull(mapa);
        var filas = new List<FilaTarifa>();
        foreach (var (numero, celdas) in _filas)
        {
            string? Campo(CampoTarifa c) => mapa.TryGetValue(c, out var i) ? Celda(celdas, i) : null;
            string? error = null;
            decimal? Numero(CampoTarifa c, string nombre)
            {
                var texto = Campo(c);
                if (texto is null)
                {
                    return null;
                }

                var n = LeerNumero(texto);
                error ??= n is null ? $"«{texto}» no es un número ({nombre})." : null;
                return n;
            }

            var (descuento, descuento2) = LeerDescuentos(Campo(CampoTarifa.Descuento));
            if (descuento is null && Campo(CampoTarifa.Descuento) is { } malo)
            {
                error = $"«{malo}» no es un descuento.";
            }

            filas.Add(new FilaTarifa(numero, CodigoTexto(Campo(CampoTarifa.Referencia)), CodigoTexto(Campo(CampoTarifa.Codigo)), CodigoTexto(Campo(CampoTarifa.CodigoBarras)), Campo(CampoTarifa.Descripcion),
                Numero(CampoTarifa.Precio, "precio"), descuento, descuento2 ?? Numero(CampoTarifa.Descuento2, "segundo descuento"), Campo(CampoTarifa.Unidad), Numero(CampoTarifa.PrecioPor, "precio por"),
                Numero(CampoTarifa.CantidadDesde, "cantidad desde"), Numero(CampoTarifa.CantidadMinima, "mínimo"), Numero(CampoTarifa.Multiplo, "múltiplo"),
                Numero(CampoTarifa.PlazoEntregaDias, "plazo") is { } dias ? (int)Math.Clamp(Math.Ceiling(dias), int.MinValue, int.MaxValue) : null, Numero(CampoTarifa.PvpRecomendado, "PVP"),
                Moneda(Campo(CampoTarifa.Divisa)), error));
        }

        return filas;
    }

    private decimal? LeerNumero(string texto)
    {
        var limpio = Simbolos().Replace(texto, "");
        if (_comaDecimal && Miles().IsMatch(limpio))
        {
            limpio = limpio.Replace(".", "", StringComparison.Ordinal);
        }

        return ImportacionCsv.TryNumero(limpio, out var n) ? n : null;
    }

    // «40», «40 %» y «40+5».
    private (decimal?, decimal?) LeerDescuentos(string? texto)
    {
        var partes = texto?.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(LeerNumero).ToList();
        return partes is null or { Count: 0 or > 2 } || partes.Contains(null) ? (null, null) : (partes[0], partes.Count > 1 ? partes[1] : null);
    }

    private static Dictionary<CampoTarifa, int> Reconocer(IReadOnlyList<string> titulos, Dictionary<CampoTarifa, string[]> nombresDe)
    {
        var limpios = titulos.Select(Limpiar).ToList();
        var mapa = new Dictionary<CampoTarifa, int>();
        foreach (var (campo, nombres) in nombresDe)
        {
            foreach (var i in nombres.Select(n => limpios.FindIndex(t => t == n)).Where(i => i >= 0 && !mapa.ContainsValue(i)).Take(1))
            {
                mapa[campo] = i;
            }
        }

        return mapa;
    }

    private static string Limpiar(string titulo) => Signos().Replace(TextoPlano.SinAcentos(titulo.ToLowerInvariant()), " ").Trim();

    private static string? Celda(IReadOnlyList<string> celdas, int i) => i >= 0 && i < celdas.Count && celdas[i].Trim() is { Length: > 0 } v ? v : null;

    // Excel guarda algunos códigos largos como 8,41E+12.
    private static string? CodigoTexto(string? codigo) =>
        codigo is not null && Cientifico().IsMatch(codigo) && decimal.TryParse(codigo, NumberStyles.Float, CultureInfo.InvariantCulture, out var n) ? n.ToString("0", CultureInfo.InvariantCulture) : codigo;

    private static string? Moneda(string? divisa) => divisa switch
    {
        null => null,
        "€" => "EUR",
        "$" => "USD",
        "£" => "GBP",
        _ when TextoPlano.SinAcentos(divisa).StartsWith("euro", StringComparison.OrdinalIgnoreCase) => "EUR",
        _ => divisa.ToUpperInvariant(),
    };

    // Excel en español guarda los CSV en la codificación de Windows, no en UTF-8.
    private static string Texto(byte[] contenido)
    {
        try
        {
            return new UTF8Encoding(false, true).GetString(contenido).TrimStart('\uFEFF');
        }
        catch (DecoderFallbackException)
        {
            return Encoding.Latin1.GetString(contenido);
        }
    }

    private static string Letra(int i) => i < 26 ? ((char)('A' + i)).ToString() : Letra((i / 26) - 1) + Letra(i % 26);

    [GeneratedRegex(@"[^a-z0-9]+")]
    private static partial Regex Signos();

    // Moneda y porcentaje pegados al número («12,50 €», «EUR 3»). \x80 es el euro de Windows leído como Latin-1.
    [GeneratedRegex(@"[\s€$£%\x80\xA0]|EUR|USD", RegexOptions.IgnoreCase)]
    private static partial Regex Simbolos();

    [GeneratedRegex(@"^\D{0,4}[\d.]*\d,\d+\D{0,4}$")]
    private static partial Regex ComaDecimal();

    [GeneratedRegex(@"^-?[1-9]\d{0,2}(\.\d{3})+(,\d+)?$")]
    private static partial Regex Miles();

    [GeneratedRegex(@"^\d(\.\d+)?E\+?\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex Cientifico();
}
