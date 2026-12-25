using System.Text.Json;
using System.Text.Json.Serialization;
using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Formulas;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Terceros.Aplicacion;

namespace AlxorCore.Documentos.Infraestructura.Impresos;

/// <summary>Un documento ficticio de cada clase, con casi todo lo que puede llevar, para ver y comprobar un diseño.</summary>
internal static class EjemplosDeImpreso
{
    private static readonly JsonSerializerOptions Opciones = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private static readonly DestinatarioImpreso Cliente = new("Distribuciones Ejemplo SL", "B00000000", ["Calle Mayor 1", "44001 Teruel"]);

    /// <summary>Quien lo expide cuando no se ve con los datos de la empresa.</summary>
    public static EmpresaDto Empresa { get; } = Deserializar<EmpresaDto>("""
        { "nif": "B00000001", "razonSocial": "Empresa de Ejemplo SL", "calle": "Avenida de la Industria 25", "codigoPostal": "44003", "poblacion": "Teruel", "provincia": "Teruel", "pais": "ES", "moneda": "EUR",
          "telefono": "978 000 000", "web": "www.ejemplo.es", "emailContacto": "info@ejemplo.es" }
        """);

    /// <param name="veces">Repite las líneas, para que ocupe varias páginas.</param>
    public static DocumentoParaVer De(TipoImpreso tipo, EmpresaDto emisor, int veces = 1)
    {
        DocumentoParaVer Con<T>(Func<T, DocumentoParaVer> hacer) => hacer(Deserializar<T>(Leer(tipo.ToString()))) with { EsEjemplo = true };
        return tipo switch
        {
            TipoImpreso.Presupuesto => Con<PresupuestoDto>(p => DocumentoParaVer.De(new PresupuestoImpreso(p with { Lineas = Repetir(p.Lineas, veces) }, Cliente), emisor)),
            TipoImpreso.PedidoVenta => Con<PedidoVentaDto>(p => DocumentoParaVer.De(new PedidoImpreso(p with { Lineas = Repetir(p.Lineas, veces) }, Cliente), emisor)),
            TipoImpreso.AlbaranVenta => Con<AlbaranVentaDto>(a => DocumentoParaVer.De(new AlbaranImpreso(a with { Lineas = Repetir(a.Lineas, veces) }, Cliente, Valorado: true), emisor)),
            TipoImpreso.DevolucionVenta => Con<DevolucionVentaDto>(d => DocumentoParaVer.De(new DevolucionImpresa(d with { Lineas = Repetir(d.Lineas, veces) }, Cliente), emisor)),
            _ => Con<FacturaDto>(f => DocumentoParaVer.De(f with { Lineas = Repetir(f.Lineas, veces) }, emisor)),
        };
    }

    /// <summary>Los datos ficticios del cliente y de los artículos, también en los campos personalizados.</summary>
    public static DatosDeApoyo Fichas(IReadOnlyList<CampoPropio> propios)
    {
        var fichas = Deserializar<FichasDeEjemplo>(Leer("Fichas"));
        IReadOnlyDictionary<string, object?> Valores(string entidad) => propios.Where(p => p.Entidad == entidad).ToDictionary(p => p.Clave, p => (object?)(Formatos.TipoDe(p.Formato) switch
        {
            TipoValor.Numero => 125m,
            TipoValor.Fecha => new DateOnly(2026, 3, 10),
            TipoValor.Logico => true,
            _ => p.Nombre,
        }));
        var suyos = fichas.Articulos.ToDictionary(a => a.Id, _ => Valores("articulo"));
        suyos[fichas.Cliente.Id] = Valores("cliente");
        suyos[Deserializar<FacturaDto>(Leer(nameof(TipoImpreso.Factura))).Id] = Valores("factura");
        return new DatosDeApoyo { Cliente = fichas.Cliente, Articulos = fichas.Articulos.ToDictionary(a => a.Id), CamposPropios = propios, Valores = suyos };
    }

    private static List<T> Repetir<T>(IReadOnlyList<T> lineas, int veces) => Enumerable.Repeat(lineas, veces).SelectMany(l => l).ToList();

    private static T Deserializar<T>(string json) => JsonSerializer.Deserialize<T>(json, Opciones) ?? throw new InvalidOperationException($"El ejemplo de {typeof(T).Name} está vacío.");

    private static string Leer(string nombre)
    {
        using var recurso = typeof(EjemplosDeImpreso).Assembly.GetManifestResourceStream($"Ejemplos.{nombre}.json") ?? throw new InvalidOperationException($"Falta el ejemplo {nombre}.");
        using var lector = new StreamReader(recurso);
        return lector.ReadToEnd();
    }

    private sealed record FichasDeEjemplo(ClienteDto Cliente, IReadOnlyList<ProductoDto> Articulos);
}
