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

    /// <summary>El código que le da un cliente.</summary>
    CodigoCliente,

    /// <summary>El nombre que le da un cliente.</summary>
    NombreCliente,

    /// <summary>El código de barras que le pone un cliente.</summary>
    CodigoBarrasCliente,
}

/// <summary>Qué trae el fichero: de ello depende de quién es cada código.</summary>
public enum ClaseFicheroArticulos
{
    /// <summary>La tarifa de un proveedor: su código es el suyo.</summary>
    TarifaCompra,

    /// <summary>Una tarifa nuestra: su código es el del artículo.</summary>
    TarifaVenta,

    /// <summary>Las referencias de un cliente: para él, los proveedores somos nosotros.</summary>
    ReferenciasCliente,
}

/// <summary>
/// Lee la tarifa que manda un proveedor, los precios de una tarifa de venta o las referencias de un cliente, en Excel o en CSV y con las
/// columnas que traiga: busca la fila de títulos aunque lleve antes un membrete y reconoce las columnas por su nombre. Lo que no acierte
/// se le puede indicar.
/// </summary>
public sealed class LectorTarifa
{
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

    private static readonly Dictionary<CampoTarifa, string[]> NombresReferencias = new()
    {
        [CampoTarifa.CodigoBarrasCliente] = ["su codigo de barras", "codigo de barras del cliente", "codigo de barras cliente", "codigo barras cliente", "ean cliente", "gtin cliente", "su ean"],
        [CampoTarifa.CodigoBarras] = NombresCompra[CampoTarifa.CodigoBarras],
        [CampoTarifa.CodigoCliente] = ["su referencia", "su codigo", "su ref", "referencia cliente", "referencia del cliente", "ref cliente", "codigo cliente", "codigo del cliente", "cod cliente",
            "codigo de cliente", "customer code", "customer reference"],
        [CampoTarifa.Codigo] = ["nuestro codigo", "nuestra referencia", "referencia proveedor", "ref proveedor", "codigo proveedor", "cod proveedor", "codigo del proveedor", "referencia del proveedor", "codigo articulo",
            "cod articulo", "codigo propio", "codigo interno", "supplier code", "sku", "referencia", "ref", "codigo", "cod"],
        [CampoTarifa.NombreCliente] = ["su nombre", "su descripcion", "nombre cliente", "descripcion cliente", "descripcion del cliente", "denominacion cliente", "descripcion", "denominacion", "nombre", "description"],
    };

    // En un fichero del cliente que trae aparte el código del proveedor, «Código» a secas es el suyo.
    private static readonly string[] CodigoClienteSiSobra = ["codigo", "cod", "referencia", "ref", "articulo", "item", "code"];

    private readonly HojaDeDatos _hoja;

    private LectorTarifa(HojaDeDatos hoja, Dictionary<CampoTarifa, string[]> nombres)
    {
        _hoja = hoja;
        Reconocidas = Reconocer(hoja.Titulos, nombres).Where(m => Columnas.Any(c => c.Indice == m.Value)).ToDictionary(m => m.Key, m => m.Value);
    }

    /// <summary>Las columnas que traen algún dato.</summary>
    public IReadOnlyList<ColumnaTarifa> Columnas => _hoja.Columnas;

    /// <summary>Las que se han reconocido por su nombre.</summary>
    public IReadOnlyDictionary<CampoTarifa, int> Reconocidas { get; }

    /// <exception cref="InvalidDataException">No es un Excel ni un texto.</exception>
    public static LectorTarifa Abrir(byte[] contenido, ClaseFicheroArticulos clase = ClaseFicheroArticulos.TarifaCompra)
    {
        var nombres = clase switch { ClaseFicheroArticulos.TarifaVenta => NombresVenta, ClaseFicheroArticulos.ReferenciasCliente => NombresReferencias, _ => NombresCompra };
        return new LectorTarifa(HojaDeDatos.Abrir(contenido, titulos => Reconocer(titulos, nombres).Count), nombres);
    }

    /// <summary>Las filas con esas columnas. Un valor que no es un número deja la fila con su motivo.</summary>
    public IReadOnlyList<FilaTarifa> Leer(IReadOnlyDictionary<CampoTarifa, int> mapa)
    {
        ArgumentNullException.ThrowIfNull(mapa);
        var filas = new List<FilaTarifa>();
        foreach (var (numero, celdas) in _hoja.Filas)
        {
            string? Campo(CampoTarifa c) => mapa.TryGetValue(c, out var i) ? HojaDeDatos.Celda(celdas, i) : null;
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

            filas.Add(new FilaTarifa(numero, HojaDeDatos.Codigo(Campo(CampoTarifa.Referencia)), HojaDeDatos.Codigo(Campo(CampoTarifa.Codigo)), HojaDeDatos.Codigo(Campo(CampoTarifa.CodigoBarras)), Campo(CampoTarifa.Descripcion),
                Numero(CampoTarifa.Precio, "precio"), descuento, descuento2 ?? Numero(CampoTarifa.Descuento2, "segundo descuento"), Campo(CampoTarifa.Unidad), Numero(CampoTarifa.PrecioPor, "precio por"),
                Numero(CampoTarifa.CantidadDesde, "cantidad desde"), Numero(CampoTarifa.CantidadMinima, "mínimo"), Numero(CampoTarifa.Multiplo, "múltiplo"),
                Numero(CampoTarifa.PlazoEntregaDias, "plazo") is { } dias ? (int)Math.Clamp(Math.Ceiling(dias), int.MinValue, int.MaxValue) : null, Numero(CampoTarifa.PvpRecomendado, "PVP"),
                Moneda(Campo(CampoTarifa.Divisa)), error));
        }

        return filas;
    }

    /// <summary>Las filas de un fichero de referencias, con esas columnas.</summary>
    public IReadOnlyList<FilaReferencia> LeerReferencias(IReadOnlyDictionary<CampoTarifa, int> mapa)
    {
        ArgumentNullException.ThrowIfNull(mapa);
        return _hoja.Filas.Select(f =>
        {
            string? Campo(CampoTarifa c) => mapa.TryGetValue(c, out var i) ? HojaDeDatos.Celda(f.Celdas, i) : null;
            return new FilaReferencia(f.Numero, HojaDeDatos.Codigo(Campo(CampoTarifa.Codigo)), HojaDeDatos.Codigo(Campo(CampoTarifa.CodigoBarras)), HojaDeDatos.Codigo(Campo(CampoTarifa.CodigoCliente)),
                Campo(CampoTarifa.NombreCliente), HojaDeDatos.Codigo(Campo(CampoTarifa.CodigoBarrasCliente)));
        }).ToList();
    }

    private decimal? LeerNumero(string texto) => NumeroEscrito.TryLeer(texto, out var n, _hoja.PuntoDeMillares) ? n : null;

    // «40», «40 %» y «40+5».
    private (decimal?, decimal?) LeerDescuentos(string? texto)
    {
        var partes = texto?.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).Select(LeerNumero).ToList();
        return partes is null or { Count: 0 or > 2 } || partes.Contains(null) ? (null, null) : (partes[0], partes.Count > 1 ? partes[1] : null);
    }

    private static Dictionary<CampoTarifa, int> Reconocer(IReadOnlyList<string> titulos, Dictionary<CampoTarifa, string[]> nombresDe)
    {
        var limpios = titulos.Select(CamposArticulo.Titulo).ToList();
        var mapa = new Dictionary<CampoTarifa, int>();
        foreach (var (campo, nombres) in nombresDe)
        {
            foreach (var i in nombres.Select(n => limpios.FindIndex(t => t == n)).Where(i => i >= 0 && !mapa.ContainsValue(i)).Take(1))
            {
                mapa[campo] = i;
            }
        }

        if (ReferenceEquals(nombresDe, NombresReferencias) && mapa.ContainsKey(CampoTarifa.Codigo) && !mapa.ContainsKey(CampoTarifa.CodigoCliente)
            && CodigoClienteSiSobra.Select(n => limpios.FindIndex(t => t == n)).FirstOrDefault(i => i >= 0 && !mapa.ContainsValue(i), -1) is >= 0 and var suyo)
        {
            mapa[CampoTarifa.CodigoCliente] = suyo;
        }

        return mapa;
    }

    private static string? Moneda(string? divisa) => divisa switch
    {
        null => null,
        "€" => "EUR",
        "$" => "USD",
        "£" => "GBP",
        _ when TextoPlano.SinAcentos(divisa).StartsWith("euro", StringComparison.OrdinalIgnoreCase) => "EUR",
        _ => divisa.ToUpperInvariant(),
    };
}
