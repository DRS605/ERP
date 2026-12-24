using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Catalogo.Dominio;

/// <summary>Tipo de un código de barras.</summary>
public enum TipoCodigoBarras
{
    /// <summary>EAN-13 (GTIN-13): el de la unidad de venta en Europa.</summary>
    Ean13 = 1,

    /// <summary>EAN-8 (GTIN-8): envases pequeños.</summary>
    Ean8 = 2,

    /// <summary>UPC-A (GTIN-12): el de Estados Unidos y Canadá.</summary>
    UpcA = 3,

    /// <summary>DUN-14 / ITF-14 (GTIN-14): el de la caja o agrupación.</summary>
    Dun14 = 4,

    /// <summary>Código propio de la empresa o de otro sistema (Code 128, Code 39, QR): sin dígito de control que comprobar.</summary>
    Interno = 5,
}

/// <summary>
/// Código de barras de un artículo: la botella y la caja llevan códigos distintos, y un mismo artículo puede tener
/// varios (cambio de envase, distintos fabricantes). Leerlo da el artículo y cuántas unidades base son.
/// </summary>
public sealed class CodigoBarrasArticulo
{
    private CodigoBarrasArticulo()
    {
        Codigo = null!;
        Clave = null!;
    }

    internal CodigoBarrasArticulo(Guid grupoId, CodigoBarrasValido codigo, string? unidad, bool principal)
    {
        Id = Guid.NewGuid();
        GrupoId = grupoId;
        Codigo = codigo.Codigo;
        Clave = codigo.Clave;
        Tipo = codigo.Tipo;
        Unidad = unidad;
        Principal = principal;
    }

    public Guid Id { get; private set; }

    /// <summary>Grupo del artículo (el código es único en él).</summary>
    public Guid GrupoId { get; private set; }

    /// <summary>El código, sin espacios ni guiones.</summary>
    public string Codigo { get; private set; }

    /// <summary>Forma por la que se busca: un GTIN, a 14 cifras; uno propio, en mayúsculas.</summary>
    public string Clave { get; private set; }

    public TipoCodigoBarras Tipo { get; private set; }

    /// <summary>Unidad del artículo que lleva este código (la caja). Null = la base.</summary>
    public string? Unidad { get; private set; }

    /// <summary>El que sale en los listados, las etiquetas y la factura electrónica.</summary>
    public bool Principal { get; private set; }

    internal void Fijar(string? unidad, bool principal)
    {
        Unidad = unidad;
        Principal = principal;
    }
}

/// <summary>Un código comprobado: limpio, con su tipo y su clave de búsqueda.</summary>
public sealed record CodigoBarrasValido(string Codigo, string Clave, TipoCodigoBarras Tipo);

/// <summary>Reglas de los códigos de barras: dígito de control, tipo y clave de búsqueda.</summary>
public static class CodigosBarras
{
    public const int LongitudMaxima = 48;

    /// <summary>
    /// Limpia y comprueba un código. Con 8, 12, 13 o 14 cifras se comprueba el dígito de control, salvo que se diga que es
    /// <see cref="TipoCodigoBarras.Interno"/>; cualquier otro texto es un código propio.
    /// </summary>
    public static Resultado<CodigoBarrasValido> Validar(string? codigo, TipoCodigoBarras? tipo = null)
    {
        var limpio = Limpiar(codigo);
        if (limpio.Length == 0)
        {
            return Fallo("producto.codigo_barras_vacio", "Falta el código de barras.");
        }

        if (limpio.Length > LongitudMaxima)
        {
            return Fallo("producto.codigo_barras_largo", $"El código de barras admite {LongitudMaxima} caracteres como máximo.");
        }

        if (limpio.Any(char.IsControl))
        {
            return Fallo("producto.codigo_barras_invalido", "El código de barras no puede tener saltos de línea ni tabuladores.");
        }

        if (TipoGtin(limpio) is { } gtin)
        {
            var esperado = DigitoControl(limpio[..^1]);
            if (limpio[^1] == esperado)
            {
                return Resultado.Ok(new CodigoBarrasValido(limpio, limpio.PadLeft(14, '0'), gtin));
            }

            if (tipo != TipoCodigoBarras.Interno)
            {
                return Fallo("producto.codigo_barras_control",
                    $"El dígito de control de {limpio} no es correcto: sería {limpio[..^1]}{esperado}. Si es un código propio, selecciona el tipo «Interno».");
            }
        }
        else if (tipo is { } t && t != TipoCodigoBarras.Interno)
        {
            return Fallo("producto.codigo_barras_tipo", $"«{limpio}» no es un código {Nombre(t)} válido: requiere {Cifras(t)} cifras.");
        }

        return Resultado.Ok(new CodigoBarrasValido(limpio, limpio.ToUpperInvariant(), TipoCodigoBarras.Interno));
    }

    /// <summary>Un código sin comprobar (datos anteriores): si su dígito de control no cuadra, queda como propio.</summary>
    public static CodigoBarrasValido? Aceptar(string? codigo)
    {
        var r = Validar(codigo, TipoCodigoBarras.Interno);
        return r.EsCorrecto ? r.Valor : null;
    }

    /// <summary>Claves por las que buscar un código leído: la de su GTIN, si lo es, y la del texto tal cual.</summary>
    public static IReadOnlyList<string> Claves(string? codigo)
    {
        var limpio = Limpiar(codigo);
        if (limpio.Length == 0)
        {
            return [];
        }

        var texto = limpio.ToUpperInvariant();
        return EsGtin(limpio) ? [limpio.PadLeft(14, '0'), texto] : [texto];
    }

    /// <summary>¿Son 8, 12, 13 o 14 cifras con su dígito de control?</summary>
    public static bool EsGtin(string? codigo)
    {
        var limpio = Limpiar(codigo);
        return TipoGtin(limpio) is not null && limpio[^1] == DigitoControl(limpio[..^1]);
    }

    /// <summary>
    /// Dígito de control GS1 (el mismo en EAN-8, UPC-A, EAN-13, DUN-14 y SSCC): de derecha a izquierda, las cifras pesan 3 y
    /// 1 alternas, y el dígito completa la suma hasta la siguiente decena.
    /// </summary>
    public static char DigitoControl(string cifras)
    {
        ArgumentNullException.ThrowIfNull(cifras);
        var suma = 0;
        for (var i = 0; i < cifras.Length; i++)
        {
            var peso = (cifras.Length - i) % 2 == 1 ? 3 : 1;
            suma += (cifras[i] - '0') * peso;
        }

        return (char)('0' + ((10 - (suma % 10)) % 10));
    }

    /// <summary>
    /// DUN-14 que corresponde a la caja de un artículo con este EAN: indicador de agrupación (1 a 8) + las cifras del EAN
    /// sin su control + el control nuevo.
    /// </summary>
    public static string? Dun14(string? ean, int indicador)
    {
        var limpio = Limpiar(ean);
        if (indicador is < 1 or > 8 || !EsGtin(limpio) || limpio.Length > 13)
        {
            return null;
        }

        var cuerpo = $"{indicador}{limpio[..^1].PadLeft(12, '0')}";
        return cuerpo + DigitoControl(cuerpo);
    }

    /// <summary>Quita los espacios y guiones de separación de un GTIN («84-1234567890-5»). Un código propio se queda como está.</summary>
    public static string Limpiar(string? codigo)
    {
        if (string.IsNullOrWhiteSpace(codigo))
        {
            return "";
        }

        var limpio = codigo.Trim();
        var sinSeparar = new string(limpio.Where(c => !char.IsWhiteSpace(c) && c != '-').ToArray());
        return TipoGtin(sinSeparar) is null ? limpio : sinSeparar;
    }

    public static string Nombre(TipoCodigoBarras tipo) => tipo switch
    {
        TipoCodigoBarras.Ean13 => "EAN-13",
        TipoCodigoBarras.Ean8 => "EAN-8",
        TipoCodigoBarras.UpcA => "UPC-A",
        TipoCodigoBarras.Dun14 => "DUN-14",
        _ => "interno",
    };

    private static int Cifras(TipoCodigoBarras tipo) => tipo switch
    {
        TipoCodigoBarras.Ean13 => 13,
        TipoCodigoBarras.Ean8 => 8,
        TipoCodigoBarras.UpcA => 12,
        _ => 14,
    };

    private static TipoCodigoBarras? TipoGtin(string limpio) => !limpio.All(char.IsAsciiDigit) ? null : limpio.Length switch
    {
        8 => TipoCodigoBarras.Ean8,
        12 => TipoCodigoBarras.UpcA,
        13 => TipoCodigoBarras.Ean13,
        14 => TipoCodigoBarras.Dun14,
        _ => null,
    };

    private static Resultado<CodigoBarrasValido> Fallo(string codigo, string mensaje) =>
        Resultado.Fallo<CodigoBarrasValido>(Error.Validacion(codigo, mensaje));
}
