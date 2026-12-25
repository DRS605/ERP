using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using AlxorCore.Facturacion.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>Quién remite y en qué condiciones: la cabecera de un envío.</summary>
/// <param name="Fin">El 31 de diciembre en que la empresa deja de remitir. Null si sigue.</param>
/// <param name="Incidencia">Lleva registros que no se pudieron remitir en su momento.</param>
public sealed record CabeceraEnvio(string Nombre, string Nif, string? RepresentanteNombre = null, string? RepresentanteNif = null, DateOnly? Fin = null, bool Incidencia = false);

/// <summary>Lo que contesta la AEAT de un registro.</summary>
/// <param name="Referencia">La que llevaba el registro.</param>
/// <param name="Duplicado">Si lo rechaza porque ya tiene uno, cómo está ese.</param>
public sealed record RespuestaRegistro(string? Referencia, string Numero, bool EsAnulacion, EstadoRemision Estado, int? Codigo, string? Descripcion, RegistroYaPresentado? Duplicado);

/// <param name="Estado">«Correcta», «AceptadaConErrores» o «Anulada».</param>
public sealed record RegistroYaPresentado(string? Estado, int? Codigo, string? Descripcion);

/// <summary>La respuesta de la AEAT a un envío.</summary>
/// <param name="Espera">Los segundos que hay que esperar antes del siguiente.</param>
public sealed record RespuestaEnvio(string? Csv, DateTimeOffset? PresentadoEn, int? Espera, IReadOnlyList<RespuestaRegistro> Registros);

/// <summary>El error con el que la AEAT devuelve un envío entero, sin mirar los registros.</summary>
/// <param name="DelServicio">El fallo es suyo: basta con repetirlo.</param>
public sealed record FalloEnvio(bool DelServicio, int? Codigo, string Mensaje)
{
    /// <summary>Los errores de formato, que puede causar uno solo de los registros. Los demás son de la cabecera o del certificado.</summary>
    public bool DeFormato => !DelServicio && Codigo is 4102 or 4103 or 4106 or 4113 or 4114 or 4119 or 4136 or 4137 or 4138;
}

/// <summary>El mensaje con el que se remiten los registros al servicio de la AEAT («SuministroLR.xsd», SOAP 1.1) y su respuesta («RespuestaSuministro.xsd»).</summary>
public static partial class XmlEnvio
{
    private const string Sobre11 = "http://schemas.xmlsoap.org/soap/envelope/";
    private const string Base = "https://www2.agenciatributaria.gob.es/static_files/common/internet/dep/aplicaciones/es/aeat/tike/cont/ws/";

    public const string Suministro = Base + "SuministroLR.xsd";
    public const string Respuesta = Base + "RespuestaSuministro.xsd";

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly XNamespace S = Sobre11;
    private static readonly XNamespace R = Respuesta;
    private static readonly XNamespace Sf = XmlRegistro.Informacion;

    /// <param name="registros">Los registros tal como se guardaron.</param>
    public static string Escribir(CabeceraEnvio cabecera, IEnumerable<string> registros)
    {
        ArgumentNullException.ThrowIfNull(cabecera);
        ArgumentNullException.ThrowIfNull(registros);
        var texto = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>");
        using (var w = XmlWriter.Create(texto, new XmlWriterSettings { OmitXmlDeclaration = true }))
        {
            w.WriteStartElement("soapenv", "Envelope", Sobre11);
            w.WriteAttributeString("xmlns", "sum", null, Suministro);
            w.WriteAttributeString("xmlns", "sf", null, XmlRegistro.Informacion);
            w.WriteElementString("Header", Sobre11, string.Empty);
            w.WriteStartElement("Body", Sobre11);
            w.WriteStartElement("RegFactuSistemaFacturacion", Suministro);

            w.WriteStartElement("Cabecera", Suministro);
            Persona(w, "ObligadoEmision", cabecera.Nombre, cabecera.Nif);
            if (cabecera is { RepresentanteNif: { } nif, RepresentanteNombre: { } nombre })
            {
                Persona(w, "Representante", nombre, nif);
            }

            if (cabecera.Fin is not null || cabecera.Incidencia)
            {
                w.WriteStartElement("RemisionVoluntaria", XmlRegistro.Informacion);
                if (cabecera.Fin is { } fin)
                {
                    w.WriteElementString("FechaFinVeriFactu", XmlRegistro.Informacion, fin.ToString("dd-MM-yyyy", Inv));
                }

                if (cabecera.Incidencia)
                {
                    w.WriteElementString("Incidencia", XmlRegistro.Informacion, "S");
                }

                w.WriteEndElement();
            }

            w.WriteEndElement();
            foreach (var registro in registros)
            {
                // Va tal como se guardó: volver a escribirlo podría cambiar lo que dice.
                w.WriteStartElement("RegistroFactura", Suministro);
                w.WriteRaw(registro);
                w.WriteEndElement();
            }

            w.WriteEndDocument();
        }

        return texto.ToString();
    }

    /// <summary>Lee lo que ha contestado la AEAT. Los dos null si no es una respuesta suya.</summary>
    public static (RespuestaEnvio? Respuesta, FalloEnvio? Fallo) Leer(string? texto)
    {
        XElement? cuerpo;
        try
        {
            using var lector = XmlReader.Create(new StringReader(texto ?? string.Empty), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            cuerpo = XDocument.Load(lector).Root?.Element(S + "Body");
        }
        catch (XmlException)
        {
            return (null, null);
        }

        if (cuerpo?.Element(S + "Fault") is { } fallo)
        {
            var mensaje = fallo.Element("faultstring")?.Value.Trim() ?? "Error sin descripción.";
            var codigo = Codigo().Match(mensaje) is { Success: true } m ? int.Parse(m.Groups[1].ValueSpan, Inv) : (int?)null;
            return (null, new FalloEnvio(!(fallo.Element("faultcode")?.Value ?? string.Empty).Contains("Client", StringComparison.OrdinalIgnoreCase), codigo, Codigo().Replace(mensaje, string.Empty).Trim()));
        }

        if (cuerpo?.Element(R + "RespuestaRegFactuSistemaFacturacion") is not { } respuesta)
        {
            return (null, null);
        }

        return (new RespuestaEnvio(
            Texto(respuesta, "CSV"),
            DateTimeOffset.TryParse(Hijo(Hijo(respuesta, "DatosPresentacion"), "TimestampPresentacion")?.Value, Inv, DateTimeStyles.None, out var cuando) ? cuando : null,
            Entero(respuesta, "TiempoEsperaEnvio"),
            respuesta.Elements().Where(e => e.Name.LocalName == "RespuestaLinea").Select(Registro).ToList()), null);
    }

    private static RespuestaRegistro Registro(XElement linea) => new(
        Texto(linea, "RefExterna"),
        Texto(Hijo(linea, "IDFactura"), "NumSerieFactura") ?? string.Empty,
        Texto(Hijo(linea, "Operacion"), "TipoOperacion") == "Anulacion",
        Texto(linea, "EstadoRegistro") switch
        {
            "Correcto" => EstadoRemision.Aceptado,
            "AceptadoConErrores" => EstadoRemision.AceptadoConErrores,
            _ => EstadoRemision.Rechazado,
        },
        Entero(linea, "CodigoErrorRegistro"), Texto(linea, "DescripcionErrorRegistro"),
        Hijo(linea, "RegistroDuplicado") is { } otro ? new RegistroYaPresentado(Texto(otro, "EstadoRegistroDuplicado"), Entero(otro, "CodigoErrorRegistro"), Texto(otro, "DescripcionErrorRegistro")) : null);

    private static int? Entero(XElement de, string nombre) => int.TryParse(Texto(de, nombre), NumberStyles.None, Inv, out var n) ? n : null;

    /// <summary>La respuesta mezcla elementos de los dos esquemas.</summary>
    private static XElement? Hijo(XElement? de, string nombre) => de?.Element(R + nombre) ?? de?.Element(Sf + nombre);

    private static string? Texto(XElement? de, string nombre) => Hijo(de, nombre)?.Value.Trim() is { Length: > 0 } valor ? valor : null;

    private static void Persona(XmlWriter w, string papel, string nombre, string nif)
    {
        w.WriteStartElement(papel, XmlRegistro.Informacion);
        w.WriteElementString("NombreRazon", XmlRegistro.Informacion, ContenidoRegistro.Nombre(nombre));
        w.WriteElementString("NIF", XmlRegistro.Informacion, nif);
        w.WriteEndElement();
    }

    [GeneratedRegex(@"Codigo\[(\d+)\]\.?\s*", RegexOptions.IgnoreCase)]
    private static partial Regex Codigo();
}
