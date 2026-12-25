using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;

namespace AlxorCore.IntegrationTests;

/// <summary>Un envío recibido por la AEAT simulada.</summary>
internal sealed record EnvioRecibido(EntornoAeat Entorno, string Nif, XElement Cabecera, IReadOnlyList<XElement> Registros);

/// <summary>
/// El servicio VERI*FACTU de la AEAT, para las pruebas: comprueba el mensaje con su esquema, lleva la cuenta de los registros de cada emisor (no admite dos altas de la misma factura ni
/// anular la que no tiene) y contesta con una respuesta que también cumple el suyo. Se le puede pedir que rechace una factura o que falle.
/// </summary>
internal sealed class AeatSimulada : IServicioAeat
{
    private const string Base = "https://www2.agenciatributaria.gob.es/static_files/common/internet/dep/aplicaciones/es/aeat/tike/cont/ws/";

    private static readonly XNamespace S = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace Lr = Base + "SuministroLR.xsd";
    private static readonly XNamespace Sf = Base + "SuministroInformacion.xsd";
    private static readonly XNamespace R = Base + "RespuestaSuministro.xsd";
    private static readonly Lazy<XmlSchemaSet> Esquemas = new(Cargar);

    private readonly ConcurrentDictionary<string, Emisor> _emisores = new(StringComparer.Ordinal);

    private sealed class Emisor
    {
        /// <summary>Por factura: «Correcta», «AceptadaConErrores» o «Anulada».</summary>
        public Dictionary<string, string> Facturas { get; } = new(StringComparer.Ordinal);

        public List<EnvioRecibido> Envios { get; } = [];

        public Queue<Func<RespuestaServicio?>> Fallos { get; } = new();

        public Dictionary<string, (string Estado, int Codigo, string Descripcion)> Veredictos { get; } = new(StringComparer.Ordinal);

        /// <summary>La respuesta del próximo envío se pierde después de anotarlo.</summary>
        public bool PierdeRespuesta { get; set; }

        public int Espera { get; set; }
    }

    private Emisor De(string nif) => _emisores.GetOrAdd(nif, _ => new Emisor());

    /// <summary>Lo que ha recibido de un emisor, en orden.</summary>
    public IReadOnlyList<EnvioRecibido> Envios(string nif) => De(nif).Envios;

    /// <summary>La próxima vez que reciba esa factura contesta eso. «Incorrecto» la rechaza y «AceptadoConErrores» la anota.</summary>
    public void Contestara(string nif, string numero, string estado, int codigo, string descripcion) => De(nif).Veredictos[numero] = (estado, codigo, descripcion);

    public void NoContestara(string nif, int veces = 1)
    {
        for (var i = 0; i < veces; i++)
        {
            De(nif).Fallos.Enqueue(() => new RespuestaServicio(null, null, "No se puede conectar con la AEAT."));
        }
    }

    /// <summary>Devuelve el envío entero con ese error.</summary>
    public void Devolvera(string nif, int codigo, string mensaje, bool delServicio = false) => De(nif).Fallos.Enqueue(() => new RespuestaServicio(500, Sobre(new XElement(S + "Fault",
        new XElement("faultcode", delServicio ? "soapenv:Server" : "soapenv:Client"), new XElement("faultstring", $"Codigo[{codigo}].{mensaje}"))).ToString()));

    public void PerderaLaRespuesta(string nif) => De(nif).PierdeRespuesta = true;

    /// <summary>Los segundos que pide esperar hasta el siguiente envío.</summary>
    public void PediraEspera(string nif, int segundos) => De(nif).Espera = segundos;

    public Task<RespuestaServicio> EnviarAsync(EntornoAeat entorno, byte[] pfx, bool deSello, string mensaje, CancellationToken ct = default)
    {
        // Como el servicio de verdad, identifica a quien envía por su certificado.
        using var certificado = new X509Certificate2(pfx, (string?)null, CertificadoCargado.Almacen);
        if (!certificado.HasPrivateKey)
        {
            throw new InvalidOperationException("El certificado llega sin su clave privada.");
        }

        var peticion = XDocument.Parse(mensaje).Root!.Element(S + "Body")!.Elements().Single();
        Validar(peticion);
        var cabecera = peticion.Element(Lr + "Cabecera")!;
        var nif = cabecera.Element(Sf + "ObligadoEmision")!.Element(Sf + "NIF")!.Value;
        var emisor = De(nif);
        lock (emisor)
        {
            if (emisor.Fallos.TryDequeue(out var fallo) && fallo() is { } respuesta)
            {
                return Task.FromResult(respuesta);
            }

            var registros = peticion.Elements(Lr + "RegistroFactura").Select(r => r.Elements().Single()).ToList();
            emisor.Envios.Add(new EnvioRecibido(entorno, nif, cabecera, registros));
            var lineas = registros.Select(r => Atender(emisor, r)).ToList();
            var buenos = lineas.Count(l => l.Element(R + "EstadoRegistro")!.Value != "Incorrecto");
            var contesta = new XElement(R + "RespuestaRegFactuSistemaFacturacion",
                buenos == 0 ? null : new XElement(R + "CSV", $"A-{nif}-{emisor.Envios.Count:0000}"),
                buenos == 0 ? null : new XElement(R + "DatosPresentacion", new XElement(Sf + "NIFPresentador", nif), new XElement(Sf + "TimestampPresentacion", DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture))),
                new XElement(R + "Cabecera", cabecera.Elements()),
                new XElement(R + "TiempoEsperaEnvio", emisor.Espera),
                new XElement(R + "EstadoEnvio", lineas.TrueForAll(l => l.Element(R + "EstadoRegistro")!.Value == "Correcto") ? "Correcto" : buenos == 0 ? "Incorrecto" : "ParcialmenteCorrecto"),
                lineas);
            Validar(contesta);
            var pierde = emisor.PierdeRespuesta;
            emisor.PierdeRespuesta = false;
            return Task.FromResult(pierde ? new RespuestaServicio(null, null, "Se agotó la espera de la respuesta.") : new RespuestaServicio(200, Sobre(contesta).ToString()));
        }
    }

    private static XElement Atender(Emisor emisor, XElement r)
    {
        var alta = r.Name.LocalName == "RegistroAlta";
        var sufijo = alta ? string.Empty : "Anulada";
        var id = r.Element(Sf + "IDFactura")!;
        string Dato(string nombre) => id.Element(Sf + (nombre + sufijo))!.Value;
        bool Dice(string nombre, string valor) => r.Element(Sf + nombre)?.Value == valor;
        var numero = Dato("NumSerieFactura");
        var clave = $"{numero}|{Dato("FechaExpedicionFactura")}";
        var tiene = emisor.Facturas.GetValueOrDefault(clave);

        (string Estado, int? Codigo, string? Descripcion) fin = ("Correcto", null, null);
        XElement? duplicado = null;
        if (emisor.Veredictos.Remove(numero, out var veredicto))
        {
            fin = (veredicto.Estado, veredicto.Codigo, veredicto.Descripcion);
        }
        else if (alta && tiene is not null && (!Dice("Subsanacion", "S") || Dice("RechazoPrevio", "X")))
        {
            fin = ("Incorrecto", 3000, "Registro de facturación duplicado.");
            duplicado = new XElement(R + "RegistroDuplicado", new XElement(Sf + "IdPeticionRegistroDuplicado", "20260101000000000001"), new XElement(Sf + "EstadoRegistroDuplicado", tiene));
        }
        else if ((alta && tiene is null && Dice("Subsanacion", "S") && !Dice("RechazoPrevio", "X")) || (!alta && tiene is null && !Dice("SinRegistroPrevio", "S")))
        {
            fin = ("Incorrecto", 3002, "No existe el registro de facturación.");
        }
        else if (!alta && tiene == "Anulada")
        {
            fin = ("Incorrecto", 3001, "El registro de facturación ya ha sido dado de baja.");
        }

        if (fin.Estado != "Incorrecto")
        {
            emisor.Facturas[clave] = !alta ? "Anulada" : fin.Estado == "Correcto" ? "Correcta" : "AceptadaConErrores";
        }

        return new XElement(R + "RespuestaLinea",
            new XElement(R + "IDFactura", new XElement(Sf + "IDEmisorFactura", Dato("IDEmisorFactura")), new XElement(Sf + "NumSerieFactura", numero), new XElement(Sf + "FechaExpedicionFactura", Dato("FechaExpedicionFactura"))),
            new XElement(R + "Operacion", new XElement(Sf + "TipoOperacion", alta ? "Alta" : "Anulacion"), r.Element(Sf + "Subsanacion"), r.Element(Sf + "RechazoPrevio"), r.Element(Sf + "SinRegistroPrevio")),
            r.Element(Sf + "RefExterna") is { } referencia ? new XElement(R + "RefExterna", referencia.Value) : null,
            new XElement(R + "EstadoRegistro", fin.Estado),
            fin.Codigo is { } codigo ? new XElement(R + "CodigoErrorRegistro", codigo) : null,
            fin.Descripcion is { } descripcion ? new XElement(R + "DescripcionErrorRegistro", descripcion) : null,
            duplicado);
    }

    private static XElement Sobre(XElement contenido) => new(S + "Envelope", new XAttribute(XNamespace.Xmlns + "soapenv", S.NamespaceName), new XElement(S + "Body", contenido));

    private static void Validar(XElement elemento) => new XDocument(elemento).Validate(Esquemas.Value, (_, e) => throw new InvalidOperationException($"No cumple el esquema de la AEAT: {e.Message}"));

    private static XmlSchemaSet Cargar()
    {
        var esquemas = new XmlSchemaSet { XmlResolver = null };
        foreach (var (ensamblado, nombre) in new[]
        {
            (typeof(XmlRegistro).Assembly, "Verifactu.xmldsig-core-schema.xsd"), (typeof(XmlRegistro).Assembly, "Verifactu.SuministroInformacion.xsd"),
            (typeof(AeatSimulada).Assembly, "Aeat.SuministroLR.xsd"), (typeof(AeatSimulada).Assembly, "Aeat.RespuestaSuministro.xsd"),
        })
        {
            using var datos = ensamblado.GetManifestResourceStream(nombre)!;
            using var lector = XmlReader.Create(datos, new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null });
            esquemas.Add(null, lector);
        }

        esquemas.Compile();
        return esquemas;
    }
}

/// <summary>Certificados electrónicos para las pruebas, con los datos que llevan los de verdad.</summary>
internal static class CertificadosDePrueba
{
    public const string Clave = "clave-pfx";

    private static readonly Lazy<string> Comun = new(() => Pfx("B12345674"));

    /// <summary>Uno cualquiera, siempre el mismo.</summary>
    public static string Pfx() => Comun.Value;

    /// <summary>El de un representante de esa entidad, en base 64.</summary>
    public static string Pfx(string nif, int dias = 365)
    {
        using var rsa = RSA.Create(2048);
        var titular = new X500DistinguishedNameBuilder();
        titular.AddCommonName($"12345678Z ANA PRUEBA (R: {nif})");
        titular.Add("2.5.4.42", "ANA");
        titular.AddOrganizationName("Empresa de Pruebas SL");
        titular.Add("2.5.4.97", $"VATES-{nif}");
        var solicitud = new CertificateRequest(titular.Build(), rsa, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        using var certificado = solicitud.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-400), DateTimeOffset.UtcNow.AddDays(dias));
        return Convert.ToBase64String(certificado.Export(X509ContentType.Pfx, Clave));
    }
}
