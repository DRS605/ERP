using System.Globalization;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Formulas;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura.Impresos;

/// <summary>Un renglón de un aviso.</summary>
internal sealed record RenglonAviso(string Texto, bool Destacado = false, bool Pequeno = false);

/// <summary>Lo que no puede pasar por alto quien lo recibe: que rectifica a otra, que está anulada.</summary>
internal sealed record AvisoVisto(Color Tono, IReadOnlyList<RenglonAviso> Renglones);

/// <summary>Un documento listo para dibujar con cualquier diseño: sus bloques, y el valor de cada campo en el idioma y la moneda en los que lo ve el cliente.</summary>
internal sealed class DocumentoVisto : IDatosFormula
{
    private readonly Dictionary<string, object?> _valores;
    private readonly Dictionary<string, IReadOnlyList<FilaVista>> _tablas = new(StringComparer.Ordinal);

    public DocumentoVisto(TipoImpreso tipo, TextosImpreso textos, EmpresaDto emisor, TituloImpreso titulo, DestinatarioImpreso cliente, Dictionary<string, object?> valores)
    {
        (Tipo, Textos, Emisor, Titulo, Cliente, _valores) = (tipo, textos, emisor, titulo, cliente, valores);
    }

    public TipoImpreso Tipo { get; }

    public TextosImpreso Textos { get; }

    /// <summary>Con el número con el que se identifica en este documento.</summary>
    public EmpresaDto Emisor { get; }

    public TituloImpreso Titulo { get; }

    /// <summary>A quién se dirige: el cliente o, en un documento de compra, el proveedor.</summary>
    public DestinatarioImpreso Cliente { get; }

    /// <summary>El rótulo de a quién se dirige. Null = «Cliente».</summary>
    public string? EtiquetaCliente { get; init; }

    /// <summary>El rótulo de dónde se entrega. Null = «Se envía a» o «Entregado a».</summary>
    public string? EtiquetaEnvio { get; init; }

    public DestinatarioImpreso? FacturarA { get; init; }

    public string? Envio { get; init; }

    /// <summary>En una factura, el nombre del cliente al que se ha entregado; en un pedido de compra, el del almacén.</summary>
    public string? Recibe { get; init; }

    public QrImpreso? Qr { get; init; }

    public IReadOnlyList<AvisoVisto> Avisos { get; init; } = [];

    /// <summary>Null = sin precios: ni cuadro de impuestos ni totales.</summary>
    public decimal? Total { get; init; }

    public string EtiquetaTotal { get; init; } = string.Empty;

    public IReadOnlyList<(string Etiqueta, decimal Importe)> Sumas { get; init; } = [];

    public IReadOnlyList<LineaCuadroImpuestos> Cuadro { get; init; } = [];

    /// <summary>«IVA», «IGIC», en el idioma del documento.</summary>
    public string Impuesto { get; init; } = string.Empty;

    public string Divisa { get; init; } = DivisasConocidas.Euro;

    /// <summary>La factura con sus importes en euros, si está en otra moneda.</summary>
    public FacturaDto? EnEuros { get; init; }

    public IReadOnlyList<VencimientoFacturaDto> Plazos { get; init; } = [];

    public CuentaCobroDto? Cuenta { get; init; }

    public IReadOnlyList<string> Menciones { get; init; } = [];

    public void Poner(string tabla, IEnumerable<FilaVista> filas) => _tablas[tabla] = filas.Select((f, i) => f.De(this, i + 1)).ToList();

    public IReadOnlyList<FilaVista> FilasDe(string tabla) => _tablas.GetValueOrDefault(tabla) ?? [];

    public object? Leer(CampoFormula campo) => _valores.GetValueOrDefault(campo.Clave);

    IReadOnlyList<IDatosFormula> IDatosFormula.Filas(string tabla) => FilasDe(tabla);

    /// <summary>Los campos a los que da valor, para comprobar que no falta ninguno.</summary>
    public IEnumerable<string> Campos => _valores.Keys.Concat(_tablas.Values.SelectMany(t => t).SelectMany(f => f.Campos)).Distinct();
}

/// <summary>Una fila de una tabla del documento.</summary>
internal sealed class FilaVista(Dictionary<string, object?> valores) : IDatosFormula
{
    private DocumentoVisto? _documento;

    /// <summary>Es un concepto adicional de la línea de encima: va con ella, sin raya entre las dos.</summary>
    public bool DeLaDeEncima { get; init; }

    public IEnumerable<string> Campos => valores.Keys;

    public FilaVista De(DocumentoVisto documento, int puesto)
    {
        _documento = documento;
        foreach (var numero in valores.Keys.Where(k => k == "Linea.Numero").ToList())
        {
            valores[numero] = (decimal)puesto;
        }

        return this;
    }

    public object? Leer(CampoFormula campo) => campo.Fila is null ? _documento?.Leer(campo) : valores.GetValueOrDefault(campo.Clave);

    public IReadOnlyList<IDatosFormula> Filas(string tabla) => _documento?.FilasDe(tabla) ?? [];
}

/// <summary>Los números, las fechas y los nombres de los meses en el idioma del documento.</summary>
internal sealed class IdiomaImpreso(TextosImpreso textos, string divisa, DateOnly hoy) : IIdiomaFormula
{
    // En el orden de los idiomas, y de domingo a sábado.
    private static readonly string[][] Dias =
    [
        ["domingo", "lunes", "martes", "miércoles", "jueves", "viernes", "sábado"],
        ["Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"],
        ["dimanche", "lundi", "mardi", "mercredi", "jeudi", "vendredi", "samedi"],
        ["Sonntag", "Montag", "Dienstag", "Mittwoch", "Donnerstag", "Freitag", "Samstag"],
        ["domenica", "lunedì", "martedì", "mercoledì", "giovedì", "venerdì", "sabato"],
        ["domingo", "segunda-feira", "terça-feira", "quarta-feira", "quinta-feira", "sexta-feira", "sábado"],
    ];

    public NumberFormatInfo Numeros => textos.Formato;

    public DateOnly Hoy => hoy;

    public string Mes(int mes) => TextoPeriodico.NombreMes(mes, textos.Codigo);

    public string Dia(DayOfWeek dia) => Dias[Idiomas.Posicion(textos.Codigo)][(int)dia];

    public string Escribir(object? valor, FormatoValor formato) => valor switch
    {
        null => string.Empty,
        bool si => textos[si ? "Sí" : "No"],
        DateOnly dia => textos.Dia(dia),
        decimal n => formato switch
        {
            FormatoValor.Importe => textos.Importe(n, divisa),
            FormatoValor.Precio => textos.Precio(n),
            FormatoValor.Cantidad => textos.Cantidad(n),
            FormatoValor.Porcentaje => textos.Porcentaje(n),
            FormatoValor.Entero => decimal.Round(n).ToString("#,##0", textos.Formato),
            FormatoValor.Decimales => textos.Numero(n),
            _ => n.ToString("#,##0.####", textos.Formato),
        },
        _ => Convert.ToString(valor, CultureInfo.InvariantCulture) ?? string.Empty,
    };
}
