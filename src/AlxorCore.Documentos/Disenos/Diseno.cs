using System.Text.Json;
using System.Text.Json.Serialization;
using AlxorCore.Nucleo.Formulas;

namespace AlxorCore.Documentos.Disenos;

/// <summary>Los documentos que se pueden diseñar.</summary>
public enum TipoImpreso
{
    Presupuesto = 1,
    PedidoVenta = 2,
    AlbaranVenta = 3,

    /// <summary>También las rectificativas.</summary>
    Factura = 4,

    DevolucionVenta = 5,

    PedidoCompra = 6,

    AlbaranCompra = 7,

    DevolucionCompra = 8,
    PeticionOferta = 9,
}

public enum TamanoHoja
{
    A4 = 1,
    A5 = 2,
    Carta = 3,
}

/// <summary>En qué páginas sale una franja de la cabecera o del pie.</summary>
public enum EnPaginas
{
    Todas = 1,
    Primera = 2,
    Siguientes = 3,
}

public enum Alineacion
{
    Izquierda = 1,
    Centro = 2,
    Derecha = 3,
    Justificado = 4,
}

public enum TipoElemento
{
    /// <summary>Un texto con campos y fórmulas entre llaves.</summary>
    Texto = 1,

    /// <summary>Varios datos, cada uno con su rótulo.</summary>
    Datos = 2,

    /// <summary>El logotipo de la empresa o una imagen propia.</summary>
    Imagen = 3,

    /// <summary>Un código de barras o un QR con el dato que se elija.</summary>
    Codigo = 4,

    Raya = 5,

    Espacio = 6,

    SaltoPagina = 7,

    /// <summary>Nombre, NIF, domicilio y contacto de la empresa.</summary>
    Emisor = 8,

    /// <summary>Clase de documento, número y fecha.</summary>
    Titulo = 9,

    /// <summary>El cliente, a quién se factura y dónde se entrega.</summary>
    Cliente = 10,

    /// <summary>Las líneas del documento, sus vencimientos o su cuadro de impuestos, con las columnas que se elijan.</summary>
    Tabla = 11,

    /// <summary>El cuadro de impuestos.</summary>
    Impuestos = 12,

    /// <summary>Las sumas y el total.</summary>
    Totales = 13,

    /// <summary>Los importes en euros de una factura en otra moneda.</summary>
    Contravalor = 14,

    Vencimientos = 15,

    /// <summary>La cuenta en la que ingresa el cliente.</summary>
    CuentaCobro = 16,

    /// <summary>El hueco para firmar.</summary>
    Firma = 17,

    /// <summary>El código QR de la AEAT.</summary>
    QrTributario = 18,

    /// <summary>Lo que dice una rectificativa, una factura anulada o la que se hace a cambio de tickets.</summary>
    Avisos = 19,

    /// <summary>Lo que obliga a decir la ley.</summary>
    Menciones = 20,
}

public enum DisposicionDatos
{
    /// <summary>En columnas, con el rótulo encima, entre dos rayas.</summary>
    Recuadro = 1,

    /// <summary>Uno debajo de otro: «Rótulo: valor».</summary>
    Renglones = 2,

    /// <summary>Uno debajo de otro, con el valor a la derecha, como los totales.</summary>
    Sumas = 3,
}

public enum ClaseCodigo
{
    Qr = 1,
    Code128 = 2,
    Ean13 = 3,
}

public enum RayadoTabla
{
    /// <summary>Una raya fina entre filas.</summary>
    Rayas = 1,

    /// <summary>Una fila de cada dos, con fondo.</summary>
    Alterno = 2,

    /// <summary>Todas las celdas, con su borde.</summary>
    Rejilla = 3,

    Ninguno = 4,
}

/// <summary>Cómo se imprime un documento: la hoja y lo que lleva en la cabecera, en el cuerpo y en el pie.</summary>
public sealed record Diseno
{
    /// <summary>Todo lo que puede llevar entre cabecera, cuerpo y pie.</summary>
    public const int MaximoElementos = 150;

    public HojaDiseno Hoja { get; init; } = new();

    public IReadOnlyList<Franja> Cabecera { get; init; } = [];

    public IReadOnlyList<Franja> Cuerpo { get; init; } = [];

    public IReadOnlyList<Franja> Pie { get; init; } = [];

    /// <summary>Los textos propios en otros idiomas: por el texto en español, el de cada idioma («en», «fr»…).</summary>
    public IReadOnlyDictionary<string, IReadOnlyDictionary<string, string>> Traducciones { get; init; } = new Dictionary<string, IReadOnlyDictionary<string, string>>();

    [JsonIgnore]
    public IEnumerable<Franja> Franjas => Cabecera.Concat(Cuerpo).Concat(Pie);

    [JsonIgnore]
    public IEnumerable<Elemento> Elementos => Franjas.SelectMany(f => f.Columnas).SelectMany(c => c.Elementos);

    internal static JsonSerializerOptions Opciones { get; } = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        Converters = { new JsonStringEnumConverter() },
        MaxDepth = 16,
    };

    public string EnJson() => JsonSerializer.Serialize(this, Opciones);

    /// <summary>Null si no es un diseño.</summary>
    public static Diseno? DeJson(string? json)
    {
        try
        {
            return string.IsNullOrWhiteSpace(json) ? null : JsonSerializer.Deserialize<Diseno>(json, Opciones)?.SinNulos();
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Un fichero escrito a mano puede traer nulos donde va una lista: se quitan aquí para no comprobarlo en cada sitio.</summary>
    public Diseno SinNulos()
    {
        static IReadOnlyList<Franja> Limpias(IReadOnlyList<Franja>? franjas) => (franjas ?? []).Where(f => f is not null).Select(f => f with
        {
            Columnas = (f.Columnas ?? []).Where(c => c is not null).Select(c => c with
            {
                Elementos = (c.Elementos ?? []).Where(e => e is not null).Select(e => e with
                {
                    Id = string.IsNullOrWhiteSpace(e.Id) ? Guid.NewGuid().ToString("N")[..8] : e.Id,
                    Estilo = e.Estilo ?? new EstiloDiseno(),
                    Datos = (e.Datos ?? []).Where(d => d is not null).ToList(),
                    Columnas = (e.Columnas ?? []).Where(k => k is not null).ToList(),
                }).ToList(),
            }).ToList(),
        }).ToList();

        return this with
        {
            Hoja = Hoja ?? new HojaDiseno(), Cabecera = Limpias(Cabecera), Cuerpo = Limpias(Cuerpo), Pie = Limpias(Pie),
            Traducciones = Traducciones ?? new Dictionary<string, IReadOnlyDictionary<string, string>>(),
        };
    }
}

/// <summary>El papel. Los márgenes, en milímetros; la letra y las separaciones, en puntos.</summary>
public sealed record HojaDiseno
{
    public TamanoHoja Tamano { get; init; } = TamanoHoja.A4;

    public bool Apaisada { get; init; }

    public decimal MargenArriba { get; init; } = 14;

    public decimal MargenAbajo { get; init; } = 14;

    public decimal MargenIzquierda { get; init; } = 14;

    public decimal MargenDerecha { get; init; } = 14;

    public decimal Letra { get; init; } = 9.5m;

    /// <summary>El color de lo destacado: «#1A2B3C». Null = el de la empresa.</summary>
    public string? Color { get; init; }

    /// <summary>Entre una franja del cuerpo y la siguiente.</summary>
    public decimal Separacion { get; init; } = 14;

    /// <summary>Un texto grande y claro detrás de todo: «COPIA». Admite campos y fórmulas.</summary>
    public string? MarcaDeAgua { get; init; }
}

/// <summary>Un trozo de la página, de lado a lado, con una o varias columnas.</summary>
public sealed record Franja
{
    public IReadOnlyList<ColumnaFranja> Columnas { get; init; } = [];

    /// <summary>Solo se imprime si se cumple. Null = siempre.</summary>
    public string? Condicion { get; init; }

    /// <summary>En la cabecera y en el pie.</summary>
    public EnPaginas EnPaginas { get; init; } = EnPaginas.Todas;

    /// <summary>No se parte entre dos páginas.</summary>
    public bool Junta { get; init; }

    /// <summary>Entre columnas, en puntos.</summary>
    public decimal Hueco { get; init; } = 20;

    /// <summary>Más espacio por encima, en puntos.</summary>
    public decimal Antes { get; init; }

    public static Franja De(params ColumnaFranja[] columnas) => new() { Columnas = columnas };

    public static Franja De(params Elemento[] elementos) => new() { Columnas = [new ColumnaFranja { Elementos = elementos }] };
}

public sealed record ColumnaFranja
{
    /// <summary>Su parte del ancho que queda libre.</summary>
    public decimal Ancho { get; init; } = 1;

    /// <summary>En milímetros. Null = la parte que le toque.</summary>
    public decimal? AnchoFijo { get; init; }

    /// <summary>Si no hay nada que escribir en ella, las demás ocupan su sitio.</summary>
    public bool SeQuitaVacia { get; init; }

    /// <summary>Lo suyo se apoya en el borde de abajo de la franja.</summary>
    public bool Abajo { get; init; }

    public IReadOnlyList<Elemento> Elementos { get; init; } = [];

    public static ColumnaFranja Con(params Elemento[] elementos) => new() { Elementos = elementos };
}

/// <summary>Cómo se escribe un elemento. Lo que es null, como en el resto del documento.</summary>
public sealed record EstiloDiseno
{
    /// <summary>En puntos.</summary>
    public decimal? Letra { get; init; }

    public bool Negrita { get; init; }

    public bool Cursiva { get; init; }

    /// <summary>«tinta», «gris», «marca» (el de la empresa), «rojo» o «#1A2B3C».</summary>
    public string? Color { get; init; }

    public Alineacion Alineacion { get; init; } = Alineacion.Izquierda;

    public string? Fondo { get; init; }

    /// <summary>El grosor del borde, en puntos.</summary>
    public decimal Borde { get; init; }

    public string? ColorBorde { get; init; }

    /// <summary>Entre el borde y lo que hay dentro, en puntos.</summary>
    public decimal Relleno { get; init; }
}

/// <summary>Una pieza del impreso. Cada clase usa sus propiedades; las demás no cuentan.</summary>
public sealed record Elemento
{
    /// <summary>No se repite dentro del diseño.</summary>
    public string Id { get; init; } = Guid.NewGuid().ToString("N")[..8];

    public TipoElemento Tipo { get; init; }

    /// <summary>Solo se imprime si se cumple. Null = siempre.</summary>
    public string? Condicion { get; init; }

    public EstiloDiseno Estilo { get; init; } = new();

    /// <summary>El de un texto, la raya de firma, el dato de un código o el rótulo de una tabla.</summary>
    public string? Texto { get; init; }

    /// <summary>En pequeño, encima.</summary>
    public string? Rotulo { get; init; }

    /// <summary>De una imagen, un código, un espacio o el hueco de una firma: en milímetros. Null = el suyo.</summary>
    public decimal? Alto { get; init; }

    /// <summary>De una imagen o de un código, en milímetros. Null = lo que pida el alto.</summary>
    public decimal? Ancho { get; init; }

    /// <summary>La imagen propia. Null = el logotipo de la empresa.</summary>
    public Guid? ImagenId { get; init; }

    public ClaseCodigo Codigo { get; init; } = ClaseCodigo.Qr;

    /// <summary>El grosor de una raya, en puntos.</summary>
    public decimal Grosor { get; init; } = 0.75m;

    public DisposicionDatos Disposicion { get; init; } = DisposicionDatos.Recuadro;

    /// <summary>Cuántos datos van en cada fila del recuadro.</summary>
    public int PorFila { get; init; } = 4;

    public IReadOnlyList<DatoDiseno> Datos { get; init; } = [];

    // --- Emisor, título y cliente

    /// <summary>El logotipo encima del nombre de la empresa.</summary>
    public bool ConLogo { get; init; } = true;

    /// <summary>El teléfono, la web y el correo.</summary>
    public bool ConContacto { get; init; } = true;

    /// <summary>Dónde se entrega y a quién se factura, además del cliente.</summary>
    public bool ConEntrega { get; init; } = true;

    // --- Tabla

    /// <summary>De dónde salen las filas: «Linea», «Vencimiento» o «Impuesto».</summary>
    public string Origen { get; init; } = Funciones.TablaPorDefecto;

    public IReadOnlyList<ColumnaDiseno> Columnas { get; init; } = [];

    /// <summary>Encima de las filas seguidas que tienen el mismo: «{Linea.Documento}». Null = sin grupos.</summary>
    public string? Grupo { get; init; }

    /// <summary>Reúne las filas de cada grupo, aunque no estén seguidas.</summary>
    public bool ReunirGrupos { get; init; }

    /// <summary>Al final de cada grupo, lo que suman las columnas con suma.</summary>
    public bool Subtotales { get; init; }

    /// <summary>Solo las filas que la cumplen. Null = todas.</summary>
    public string? Filtro { get; init; }

    public bool ConTitulos { get; init; } = true;

    public RayadoTabla Rayado { get; init; } = RayadoTabla.Rayas;
}

/// <summary>Un dato con su rótulo.</summary>
/// <param name="Valor">Un texto con campos entre llaves. Si queda vacío, el dato no sale.</param>
public sealed record DatoDiseno(string Rotulo, string Valor)
{
    public string? Condicion { get; init; }
}

/// <summary>Una columna de una tabla.</summary>
/// <param name="Titulo">Admite campos del documento.</param>
/// <param name="Valor">Un texto con campos y fórmulas entre llaves.</param>
public sealed record ColumnaDiseno(string Titulo, string Valor)
{
    /// <summary>Debajo del valor, en pequeño y en gris. Los renglones vacíos no salen.</summary>
    public string? Detalle { get; init; }

    /// <summary>En puntos. Null = lo que dejen las demás.</summary>
    public decimal? Ancho { get; init; }

    public Alineacion Alineacion { get; init; } = Alineacion.Izquierda;

    /// <summary>Null = el del campo o el de la fórmula.</summary>
    public FormatoValor? Formato { get; init; }

    /// <summary>La columna entera solo sale si se cumple, con los datos del documento. Null = siempre.</summary>
    public string? Condicion { get; init; }

    public bool Negrita { get; init; }

    /// <summary>Suma sus filas al final de la tabla. Su valor tiene que ser un solo número.</summary>
    public bool Suma { get; init; }
}
