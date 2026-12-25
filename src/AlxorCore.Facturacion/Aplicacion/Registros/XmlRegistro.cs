using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using System.Xml.Schema;
using AlxorCore.Facturacion.Dominio;

namespace AlxorCore.Facturacion.Aplicacion;

/// <summary>
/// Los registros de facturación en el formato de la AEAT («SuministroInformacion.xsd»): cómo se escriben, cómo se vuelven a leer y si cumplen su esquema. El
/// orden de los elementos es el del esquema.
/// </summary>
public static class XmlRegistro
{
    private const string Base = "https://www2.agenciatributaria.gob.es/static_files/common/internet/dep/aplicaciones/es/aeat/tike/cont/ws/";

    /// <summary>El espacio de nombres de lo que va dentro de un registro.</summary>
    public const string Informacion = Base + "SuministroInformacion.xsd";

    private const decimal Macrodato = 100_000_000m;

    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly XNamespace Sf = Informacion;
    private static readonly Lazy<XmlSchemaSet> Esquema = new(CargarEsquema);

    /// <summary>El registro de alta, en un solo elemento y sin declaración: así va dentro del envío.</summary>
    public static string Alta(AltaRegistro a, CierreRegistro cierre)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(cierre);
        return Escribir("RegistroAlta", w =>
        {
            w.Bloque("IDFactura", () => w.Factura(a.Factura));
            w.Opcional("RefExterna", a.Referencia);
            w.Texto("NombreRazonEmisor", a.NombreEmisor);
            if (a.Subsanacion)
            {
                w.Texto("Subsanacion", "S");
                w.Opcional("RechazoPrevio", a.RechazoPrevio);
            }

            w.Texto("TipoFactura", a.TipoFactura);
            w.Opcional("TipoRectificativa", a.TipoRectificativa);
            w.Facturas("FacturasRectificadas", "IDFacturaRectificada", a.Rectificadas);
            w.Facturas("FacturasSustituidas", "IDFacturaSustituida", a.Sustituidas);
            if (a.Rectificado is { } r)
            {
                w.Bloque("ImporteRectificacion", () =>
                {
                    w.Importe("BaseRectificada", r.Base);
                    w.Importe("CuotaRectificada", r.Cuota);
                    w.Importe("CuotaRecargoRectificado", r.Recargo);
                });
            }

            w.Opcional("FechaOperacion", a.FechaOperacion is { } operacion ? Dia(operacion) : null);
            w.Texto("DescripcionOperacion", a.Descripcion);
            w.Opcional("FacturaSinIdentifDestinatarioArt61d", a.SinIdentificar ? "S" : null);
            w.Opcional("Macrodato", Math.Abs(a.ImporteTotal) >= Macrodato ? "S" : null);
            if (a.Destinatario is { } d)
            {
                w.Bloque("Destinatarios", () => w.Bloque("IDDestinatario", () => w.Persona(d.Nombre, d.Nif, d.Pais, d.TipoId, d.Numero)));
            }

            w.Bloque("Desglose", () =>
            {
                foreach (var x in a.Desglose)
                {
                    w.Bloque("DetalleDesglose", () =>
                    {
                        w.Texto("Impuesto", x.Impuesto);
                        w.Texto("ClaveRegimen", x.ClaveRegimen);
                        w.Texto(x.Exenta ? "OperacionExenta" : "CalificacionOperacion", x.Calificacion);
                        w.Importe("TipoImpositivo", x.Tipo);
                        w.Importe("BaseImponibleOimporteNoSujeto", x.Base);
                        w.Importe("CuotaRepercutida", x.Cuota);
                        w.Importe("TipoRecargoEquivalencia", x.TipoRecargo);
                        w.Importe("CuotaRecargoEquivalencia", x.CuotaRecargo);
                    });
                }
            });
            w.Importe("CuotaTotal", a.CuotaTotal);
            w.Importe("ImporteTotal", a.ImporteTotal);
            w.Cierre(cierre);
        });
    }

    /// <summary>El registro de anulación, en un solo elemento y sin declaración.</summary>
    public static string Anulacion(AnulacionRegistro a, CierreRegistro cierre)
    {
        ArgumentNullException.ThrowIfNull(a);
        ArgumentNullException.ThrowIfNull(cierre);
        return Escribir("RegistroAnulacion", w =>
        {
            w.Bloque("IDFactura", () => w.Factura(a.Factura, "Anulada"));
            w.Opcional("RefExterna", a.Referencia);
            w.Opcional("SinRegistroPrevio", a.SinRegistroPrevio ? "S" : null);
            w.Opcional("RechazoPrevio", a.RechazoPrevio ? "S" : null);
            w.Cierre(cierre);
        });
    }

    /// <summary>Lo primero que incumple del esquema de la AEAT. Null si lo cumple.</summary>
    public static string? Comprobar(string xml)
    {
        string? fallo = null;
        var ajustes = new XmlReaderSettings { ValidationType = ValidationType.Schema, Schemas = Esquema.Value, DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        ajustes.ValidationFlags |= XmlSchemaValidationFlags.ReportValidationWarnings;
        ajustes.ValidationEventHandler += (_, e) => fallo ??= e.Message;
        using var texto = new StringReader(xml);
        using var lector = XmlReader.Create(texto, ajustes);
        while (fallo is null && lector.Read())
        {
        }

        return fallo;
    }

    /// <summary>Vuelve a leer el contenido de un registro de alta.</summary>
    public static AltaRegistro LeerAlta(string xml)
    {
        var r = Raiz(xml, "RegistroAlta");
        var destinatario = r.Element(Sf + "Destinatarios")?.Element(Sf + "IDDestinatario");
        var otro = destinatario?.Element(Sf + "IDOtro");
        var rectificado = r.Element(Sf + "ImporteRectificacion");
        return new AltaRegistro(Factura(r.Element(Sf + "IDFactura")!), Texto(r, "NombreRazonEmisor")!, Texto(r, "TipoFactura")!, Texto(r, "DescripcionOperacion")!,
            r.Element(Sf + "Desglose")!.Elements(Sf + "DetalleDesglose").Select(d => new DetalleDesglose(
                Texto(d, "Impuesto") ?? "01", Texto(d, "ClaveRegimen")!, Texto(d, "OperacionExenta") ?? Texto(d, "CalificacionOperacion")!, Importe(d, "BaseImponibleOimporteNoSujeto") ?? 0m,
                Importe(d, "TipoImpositivo"), Importe(d, "CuotaRepercutida"), Importe(d, "TipoRecargoEquivalencia"), Importe(d, "CuotaRecargoEquivalencia"))).ToList(),
            Importe(r, "CuotaTotal") ?? 0m, Importe(r, "ImporteTotal") ?? 0m)
        {
            Referencia = Texto(r, "RefExterna"),
            Subsanacion = Texto(r, "Subsanacion") == "S",
            RechazoPrevio = Texto(r, "RechazoPrevio"),
            TipoRectificativa = Texto(r, "TipoRectificativa"),
            Rectificadas = Facturas(r, "FacturasRectificadas"),
            Sustituidas = Facturas(r, "FacturasSustituidas"),
            Rectificado = rectificado is null ? null
                : new ImporteRectificado(Importe(rectificado, "BaseRectificada") ?? 0m, Importe(rectificado, "CuotaRectificada") ?? 0m, Importe(rectificado, "CuotaRecargoRectificado")),
            FechaOperacion = Texto(r, "FechaOperacion") is { } dia ? Dia(dia) : null,
            SinIdentificar = Texto(r, "FacturaSinIdentifDestinatarioArt61d") == "S",
            Destinatario = destinatario is null ? null : new DestinatarioRegistro(Texto(destinatario, "NombreRazon")!, Texto(destinatario, "NIF"),
                otro is null ? null : Texto(otro, "CodigoPais"), otro is null ? null : Texto(otro, "IDType"), otro is null ? null : Texto(otro, "ID")),
        };
    }

    /// <summary>Vuelve a leer el contenido de un registro de anulación.</summary>
    public static AnulacionRegistro LeerAnulacion(string xml)
    {
        var r = Raiz(xml, "RegistroAnulacion");
        return new AnulacionRegistro(Factura(r.Element(Sf + "IDFactura")!, "Anulada"))
        {
            Referencia = Texto(r, "RefExterna"), SinRegistroPrevio = Texto(r, "SinRegistroPrevio") == "S", RechazoPrevio = Texto(r, "RechazoPrevio") == "S",
        };
    }

    private static XElement Raiz(string xml, string nombre)
    {
        var raiz = XElement.Parse(xml);
        return raiz.Name == Sf + nombre ? raiz : throw new XmlException($"Se esperaba un elemento {nombre}.");
    }

    private static string? Texto(XElement de, string nombre) => de.Element(Sf + nombre)?.Value;

    private static decimal? Importe(XElement de, string nombre) => Texto(de, nombre) is { } texto ? decimal.Parse(texto, NumberStyles.Number, Inv) : null;

    private static DateOnly Dia(string texto) => DateOnly.ParseExact(texto, "dd-MM-yyyy", Inv);

    private static string Dia(DateOnly dia) => dia.ToString("dd-MM-yyyy", Inv);

    private static IdFactura Factura(XElement de, string sufijo = "") =>
        new(Texto(de, "IDEmisorFactura" + sufijo)!, Texto(de, "NumSerieFactura" + sufijo)!, Dia(Texto(de, "FechaExpedicionFactura" + sufijo)!));

    private static List<IdFactura> Facturas(XElement de, string nombre) => de.Element(Sf + nombre)?.Elements().Select(f => Factura(f)).ToList() ?? [];

    private static string Escribir(string raiz, Action<Escritor> contenido)
    {
        var texto = new StringBuilder();
        using (var xml = XmlWriter.Create(texto, new XmlWriterSettings { OmitXmlDeclaration = true }))
        {
            xml.WriteStartElement("sf", raiz, Informacion);
            var w = new Escritor(xml);
            w.Texto("IDVersion", "1.0");
            contenido(w);
            xml.WriteEndElement();
        }

        return texto.ToString();
    }

    private static XmlSchemaSet CargarEsquema()
    {
        var esquema = new XmlSchemaSet { XmlResolver = null };
        foreach (var fichero in new[] { "xmldsig-core-schema.xsd", "SuministroInformacion.xsd" })
        {
            using var datos = typeof(XmlRegistro).Assembly.GetManifestResourceStream($"Verifactu.{fichero}")
                ?? throw new InvalidOperationException($"Falta el esquema {fichero}.");
            // El de la firma lleva una DTD con sus entidades dentro: se lee, pero sin salir a buscar nada fuera.
            using var lector = XmlReader.Create(datos, new XmlReaderSettings { DtdProcessing = DtdProcessing.Parse, XmlResolver = null });
            esquema.Add(null, lector);
        }

        esquema.Compile();
        return esquema;
    }

    private readonly struct Escritor(XmlWriter xml)
    {
        public void Texto(string nombre, string valor) => xml.WriteElementString(nombre, Informacion, valor);

        public void Opcional(string nombre, string? valor)
        {
            if (!string.IsNullOrEmpty(valor))
            {
                Texto(nombre, valor);
            }
        }

        public void Importe(string nombre, decimal? valor) => Opcional(nombre, valor?.ToString("F2", Inv));

        public void Bloque(string nombre, Action contenido)
        {
            xml.WriteStartElement(nombre, Informacion);
            contenido();
            xml.WriteEndElement();
        }

        public void Factura(IdFactura f, string sufijo = "")
        {
            Texto("IDEmisorFactura" + sufijo, f.Nif);
            Texto("NumSerieFactura" + sufijo, f.Numero);
            Texto("FechaExpedicionFactura" + sufijo, Dia(f.Fecha));
        }

        public void Facturas(string grupo, string nombre, IReadOnlyList<IdFactura> facturas)
        {
            if (facturas.Count == 0)
            {
                return;
            }

            xml.WriteStartElement(grupo, Informacion);
            foreach (var f in facturas)
            {
                xml.WriteStartElement(nombre, Informacion);
                Factura(f);
                xml.WriteEndElement();
            }

            xml.WriteEndElement();
        }

        public void Persona(string nombre, string? nif, string? pais, string? tipo, string? numero)
        {
            Texto("NombreRazon", nombre);
            if (nif is not null)
            {
                Texto("NIF", nif);
                return;
            }

            xml.WriteStartElement("IDOtro", Informacion);
            Opcional("CodigoPais", pais);
            Texto("IDType", tipo ?? "06");
            Texto("ID", numero ?? string.Empty);
            xml.WriteEndElement();
        }

        public void Cierre(CierreRegistro c)
        {
            xml.WriteStartElement("Encadenamiento", Informacion);
            if (c.HuellaAnterior is null)
            {
                Texto("PrimerRegistro", "S");
            }
            else
            {
                xml.WriteStartElement("RegistroAnterior", Informacion);
                if (c.Anterior is { } anterior)
                {
                    Factura(anterior);
                }

                Texto("Huella", c.HuellaAnterior);
                xml.WriteEndElement();
            }

            xml.WriteEndElement();

            var s = c.Sistema;
            xml.WriteStartElement("SistemaInformatico", Informacion);
            Texto("NombreRazon", s.Fabricante);
            Opcional("NIF", s.Nif);
            Texto("NombreSistemaInformatico", s.Nombre);
            Texto("IdSistemaInformatico", s.Codigo);
            Texto("Version", s.Version);
            Texto("NumeroInstalacion", s.Instalacion);
            Texto("TipoUsoPosibleSoloVerifactu", SiNo(s.SoloVerifactu));
            Texto("TipoUsoPosibleMultiOT", SiNo(s.AdmiteVariasEmpresas));
            Texto("IndicadorMultiplesOT", SiNo(s.VariasEmpresas));
            xml.WriteEndElement();

            Texto("FechaHoraHusoGenRegistro", c.GeneradoEn.ToString("yyyy-MM-ddTHH:mm:sszzz", Inv));
            Texto("TipoHuella", "01"); // SHA-256
            Texto("Huella", c.Huella);
        }

        private static string SiNo(bool valor) => valor ? "S" : "N";
    }
}
