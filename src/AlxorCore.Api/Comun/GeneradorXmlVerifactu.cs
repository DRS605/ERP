using System.Globalization;
using System.Text;
using System.Xml;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;

namespace AlxorCore.Api.Comun;

/// <summary>
/// Genera el <b>registro de alta VeriFactu</b> de una factura en XML, con la estructura y los campos
/// que exige la AEAT (IDFactura, TipoFactura, desglose de IVA, importes, encadenamiento con la huella
/// anterior, sistema informático, huella…). Es el documento que se remitiría al servicio web de la
/// AEAT; aquí se genera y se puede inspeccionar. El envío en vivo (SOAP + certificado) es el paso
/// posterior, que solo requiere conectar el certificado sin rehacer este registro.
/// </summary>
public static class GeneradorXmlVerifactu
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string Generar(FacturaDto factura, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(factura);
        ArgumentNullException.ThrowIfNull(emisor);

        using var texto = new TextoXmlUtf8();
        using var w = XmlWriter.Create(texto, new XmlWriterSettings { Indent = true });

        w.WriteStartDocument();
        w.WriteStartElement("RegistroAlta");
        w.WriteElementString("IDVersion", "1.0");

        w.WriteStartElement("IDFactura");
        w.WriteElementString("IDEmisorFactura", emisor.Nif);
        w.WriteElementString("NumSerieFactura", factura.NumeroCompleto);
        w.WriteElementString("FechaExpedicionFactura", factura.FechaEmision.ToString("dd-MM-yyyy", Inv));
        w.WriteEndElement();

        w.WriteElementString("NombreRazonEmisor", emisor.RazonSocial);
        w.WriteElementString("TipoFactura", TipoFactura(factura));
        EscribirRectificacion(w, factura, emisor);
        EscribirSustituidas(w, factura, emisor);
        if (factura.FechaOperacion != factura.FechaEmision)
        {
            w.WriteElementString("FechaOperacion", factura.FechaOperacion.ToString("dd-MM-yyyy", Inv));
        }

        w.WriteElementString("DescripcionOperacion", DescripcionOperacion(factura));

        // Destinatario: una factura simplificada, y la que la corrige, se declaran sin él.
        if (TipoFactura(factura) is not ("F2" or "R5") && (factura.ClienteId is not null || !string.IsNullOrWhiteSpace(factura.ClienteNif)))
        {
            w.WriteStartElement("Destinatarios");
            w.WriteStartElement("IDDestinatario");
            w.WriteElementString("NombreRazon", factura.ClienteNombre);
            if (IdentificacionDocumento.De(factura.ClienteNif, factura.ClientePais) is { } id)
            {
                EscribirIdentificacion(w, id);
            }

            w.WriteEndElement();
            w.WriteEndElement();
        }

        // Desglose por impuesto (01 = IVA, 03 = IGIC) y tipo.
        w.WriteStartElement("Desglose");
        foreach (var grupo in factura.Lineas.GroupBy(l => (Porcentaje: l.PorcentajeIva, Igic: Impuesto.EsIgic(l.CodigoIva))))
        {
            var baseImp = Redondear(grupo.Sum(l => l.Base));
            var cuota = Redondear(grupo.Sum(l => l.CuotaIva));
            w.WriteStartElement("DetalleDesglose");
            w.WriteElementString("Impuesto", grupo.Key.Igic ? "03" : "01");
            w.WriteElementString("ClaveRegimen", "01"); // régimen general
            w.WriteElementString("CalificacionOperacion", "S1"); // sujeta y no exenta
            w.WriteElementString("TipoImpositivo", grupo.Key.Porcentaje.ToString("F2", Inv));
            w.WriteElementString("BaseImponibleOimporteNoSujeto", baseImp.ToString("F2", Inv));
            w.WriteElementString("CuotaRepercutida", cuota.ToString("F2", Inv));

            var recargo = Redondear(grupo.Sum(l => l.CuotaRecargo));
            if (recargo != 0m)
            {
                w.WriteElementString("TipoRecargoEquivalencia", grupo.First().PorcentajeRecargo.ToString("F2", Inv));
                w.WriteElementString("CuotaRecargoEquivalencia", recargo.ToString("F2", Inv));
            }

            w.WriteEndElement();
        }

        w.WriteEndElement();

        w.WriteElementString("CuotaTotal", (factura.CuotaRegistrada ?? factura.CuotaIva).ToString("F2", Inv));
        w.WriteElementString("ImporteTotal", (factura.ImporteRegistrado ?? factura.Total).ToString("F2", Inv));

        // Encadenamiento: primer registro o huella del anterior.
        w.WriteStartElement("Encadenamiento");
        if (string.IsNullOrEmpty(factura.HuellaAnterior))
        {
            w.WriteElementString("PrimerRegistro", "S");
        }
        else
        {
            w.WriteStartElement("RegistroAnterior");
            w.WriteElementString("Huella", factura.HuellaAnterior);
            w.WriteEndElement();
        }

        w.WriteEndElement();

        w.WriteStartElement("SistemaInformatico");
        w.WriteElementString("NombreRazon", "Map Technology");
        w.WriteElementString("NombreSistemaInformatico", "Core Evolution");
        w.WriteElementString("Version", "1.0");
        w.WriteEndElement();

        var generado = factura.FechaHoraGenRegistro ?? ZonaHoraria.Peninsula.Hora(ZonaHoraria.Peninsula.Inicio(factura.FechaEmision));
        w.WriteElementString("FechaHoraHusoGenRegistro", generado.ToString("yyyy-MM-ddTHH:mm:sszzz", Inv));
        w.WriteElementString("TipoHuella", "01"); // 01 = SHA-256
        w.WriteElementString("Huella", factura.Huella ?? string.Empty);

        w.WriteEndElement();
        w.WriteEndDocument();
        w.Flush();
        return texto.ToString();
    }

    /// <summary>NIF español o, si es de otro país, IDOtro: el país que lo ha dado y el tipo (02, NIF-IVA; 04, documento de su país).</summary>
    private static void EscribirIdentificacion(XmlWriter w, IdentificacionDocumento id)
    {
        if (id.Pais is null)
        {
            w.WriteElementString("NIF", id.Numero);
            return;
        }

        w.WriteStartElement("IDOtro");
        w.WriteElementString("CodigoPais", id.Pais);
        w.WriteElementString("IDType", id.ClaveAeat);
        w.WriteElementString("ID", id.Numero);
        w.WriteEndElement();
    }

    private static string TipoFactura(FacturaDto factura) => factura.CodigoTipo ?? Verifactu.TipoCodigo(factura.Tipo switch
    {
        "Simplificada" => Facturacion.Dominio.TipoFactura.Simplificada,
        "Rectificativa" => Facturacion.Dominio.TipoFactura.Rectificativa,
        _ => Facturacion.Dominio.TipoFactura.Ordinaria,
    });

    /// <summary>De la que se hizo a cambio de tickets, a cuáles sustituye.</summary>
    private static void EscribirSustituidas(XmlWriter w, FacturaDto factura, EmpresaDto emisor)
    {
        if (factura.Canjeados.Count == 0)
        {
            return;
        }

        w.WriteStartElement("FacturasSustituidas");
        foreach (var t in factura.Canjeados)
        {
            w.WriteStartElement("IDFacturaSustituida");
            w.WriteElementString("IDEmisorFactura", emisor.Nif);
            w.WriteElementString("NumSerieFactura", t.Numero);
            w.WriteElementString("FechaExpedicionFactura", t.Fecha.ToString("dd-MM-yyyy", Inv));
            w.WriteEndElement();
        }

        w.WriteEndElement();
    }

    /// <summary>Cómo corrige (por sustitución o por diferencias), a qué facturas y, si las sustituye, lo que sumaban.</summary>
    private static void EscribirRectificacion(XmlWriter w, FacturaDto factura, EmpresaDto emisor)
    {
        if (factura.Rectificacion is not { } r)
        {
            return;
        }

        var sustituye = r.Metodo == MetodoRectificacion.Sustitucion;
        w.WriteElementString("TipoRectificativa", sustituye ? "S" : "I");
        w.WriteStartElement("FacturasRectificadas");
        foreach (var f in r.Facturas)
        {
            w.WriteStartElement("IDFacturaRectificada");
            w.WriteElementString("IDEmisorFactura", emisor.Nif);
            w.WriteElementString("NumSerieFactura", f.Numero);
            w.WriteElementString("FechaExpedicionFactura", f.Fecha.ToString("dd-MM-yyyy", Inv));
            w.WriteEndElement();
        }

        w.WriteEndElement();
        if (!sustituye)
        {
            return;
        }

        w.WriteStartElement("ImporteRectificacion");
        w.WriteElementString("BaseRectificada", r.Antes.Base.ToString("F2", Inv));
        w.WriteElementString("CuotaRectificada", r.Antes.Iva.ToString("F2", Inv));
        if (r.Antes.Recargo != 0m)
        {
            w.WriteElementString("CuotaRecargoRectificado", r.Antes.Recargo.ToString("F2", Inv));
        }

        w.WriteEndElement();
    }

    private static string DescripcionOperacion(FacturaDto factura) =>
        factura.Lineas.Count > 0 ? factura.Lineas[0].Descripcion : "Operación";

    private static decimal Redondear(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);
}
