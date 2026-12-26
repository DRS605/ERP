using System.Globalization;
using System.Text;
using System.Xml.Linq;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Tesoreria.Dominio;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>Los textos de los ficheros SEPA: solo letras sin acentos, cifras y los signos que admiten todas las entidades (EPC217-08).</summary>
internal static class TextoSepa
{
    private const string Signos = "/-?:().,'+ ";

    public static string Limpio(string? texto, int maximo)
    {
        var limpio = new StringBuilder();
        foreach (var c in TextoPlano.SinAcentos(texto ?? string.Empty))
        {
            var valida = c switch { '&' => '+', 'ñ' => 'n', 'Ñ' => 'N', 'ç' => 'c', 'Ç' => 'C', '«' or '»' or '"' => '\'', '_' or '–' or '—' => '-', _ => c };
            limpio.Append(char.IsAsciiLetterOrDigit(valida) || Signos.Contains(valida, StringComparison.Ordinal) ? valida : ' ');
        }

        // No puede empezar ni terminar con una barra, ni llevar dos seguidas.
        var suyo = string.Join(' ', limpio.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)).Replace("//", "/", StringComparison.Ordinal).Trim('/', ' ');
        return suyo.Length <= maximo ? suyo : suyo[..maximo].TrimEnd('/', ' ');
    }
}

/// <summary>Quien ordena los pagos y desde qué cuenta.</summary>
/// <param name="Identificacion">Con lo que le reconoce su entidad: el NIF y el sufijo.</param>
internal sealed record OrdenanteDePagos(string Nombre, string Identificacion, string Iban, string? Bic, VersionSepa Version);

/// <summary>El fichero de transferencias SEPA (<c>pain.001</c>, el antiguo Cuaderno 34.14).</summary>
internal static class FicheroTransferencias
{
    private static readonly XNamespace Ns = "urn:iso:std:iso:20022:tech:xsd:pain.001.001.03";

    /// <summary>El identificador del mensaje (MsgId): el que trae el banco en los rechazos.</summary>
    public static string Identificador(int numero, DateTimeOffset ahora) => string.Create(CultureInfo.InvariantCulture, $"PAG{numero:D5}-{ahora:yyyyMMddHHmmss}");

    public static string Construir(RemesaPago remesa, OrdenanteDePagos ordenante, string mensajeId, DateTimeOffset ahora)
    {
        var transferencias = remesa.Transferencias;
        var numero = transferencias.Count.ToString(CultureInfo.InvariantCulture);
        var total = Importe(transferencias.Sum(t => t.Importe));
        var nombre = TextoSepa.Limpio(ordenante.Nombre, 70);
        var documento = new XDocument(
            new XDeclaration("1.0", "UTF-8", null),
            new XElement(
                Ns + "Document",
                new XElement(
                    Ns + "CstmrCdtTrfInitn",
                    new XElement(
                        Ns + "GrpHdr",
                        new XElement(Ns + "MsgId", mensajeId),
                        new XElement(Ns + "CreDtTm", ahora.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture)),
                        new XElement(Ns + "NbOfTxs", numero),
                        new XElement(Ns + "CtrlSum", total),
                        new XElement(Ns + "InitgPty", new XElement(Ns + "Nm", nombre),
                            new XElement(Ns + "Id", new XElement(Ns + "OrgId", new XElement(Ns + "Othr", new XElement(Ns + "Id", ordenante.Identificacion)))))),
                    new XElement(
                        Ns + "PmtInf",
                        new XElement(Ns + "PmtInfId", mensajeId),
                        new XElement(Ns + "PmtMtd", "TRF"),
                        new XElement(Ns + "BtchBookg", remesa.CargoUnico ? "true" : "false"),
                        new XElement(Ns + "NbOfTxs", numero),
                        new XElement(Ns + "CtrlSum", total),
                        new XElement(Ns + "PmtTpInf", new XElement(Ns + "SvcLvl", new XElement(Ns + "Cd", "SEPA")),
                            remesa.Inmediata ? new XElement(Ns + "LclInstrm", new XElement(Ns + "Cd", "INST")) : null),
                        new XElement(Ns + "ReqdExctnDt", remesa.FechaEjecucion.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)),
                        new XElement(Ns + "Dbtr", new XElement(Ns + "Nm", nombre)),
                        new XElement(Ns + "DbtrAcct", new XElement(Ns + "Id", new XElement(Ns + "IBAN", ordenante.Iban))),
                        Entidad("DbtrAgt", ordenante.Bic),
                        new XElement(Ns + "ChrgBr", "SLEV"),
                        transferencias.Select(Transferencia)))));
        return VersionesSepa.Escribir(documento, ordenante.Version);
    }

    private static XElement Transferencia(TransferenciaDeRemesa t) => new(
        Ns + "CdtTrfTxInf",
        new XElement(Ns + "PmtId", new XElement(Ns + "EndToEndId", t.Identificador)),
        new XElement(Ns + "Amt", new XElement(Ns + "InstdAmt", new XAttribute("Ccy", "EUR"), Importe(t.Importe))),
        Entidad("CdtrAgt", t.Primera.Bic),
        new XElement(Ns + "Cdtr", new XElement(Ns + "Nm", TextoSepa.Limpio(t.Primera.Beneficiario, 70))),
        new XElement(Ns + "CdtrAcct", new XElement(Ns + "Id", new XElement(Ns + "IBAN", t.Primera.Iban!))),
        new XElement(Ns + "RmtInf", new XElement(Ns + "Ustrd", TextoSepa.Limpio(t.Concepto, 140))));

    private static XElement Entidad(string elemento, string? bic) => new(
        Ns + elemento, new XElement(Ns + "FinInstnId", string.IsNullOrWhiteSpace(bic) ? new XElement(Ns + "Othr", new XElement(Ns + "Id", "NOTPROVIDED")) : new XElement(Ns + "BIC", bic)));

    private static string Importe(decimal v) => Redondeo.Dos(v).ToString("F2", CultureInfo.InvariantCulture);
}

/// <summary>
/// Las dos versiones de la ISO 20022 con las que trabajan las entidades. Los ficheros se construyen con la de 2009; la de 2019 cambia el espacio de nombres, el nombre del BIC y la fecha de ejecución.
/// </summary>
internal static class VersionesSepa
{
    private static readonly Dictionary<string, string> De2019 = new(StringComparer.Ordinal)
    {
        ["urn:iso:std:iso:20022:tech:xsd:pain.001.001.03"] = "urn:iso:std:iso:20022:tech:xsd:pain.001.001.09",
        ["urn:iso:std:iso:20022:tech:xsd:pain.008.001.02"] = "urn:iso:std:iso:20022:tech:xsd:pain.008.001.08",
    };

    /// <summary>El fichero, con su declaración, en la versión que admite la entidad.</summary>
    public static string Escribir(XDocument documento, VersionSepa version)
    {
        if (version == VersionSepa.V2019)
        {
            Cambiar(documento, De2019, ("BIC", "BICFI"));
            foreach (var fecha in documento.Descendants().Where(e => e.Name.LocalName == "ReqdExctnDt").ToList())
            {
                fecha.ReplaceNodes(new XElement(fecha.Name.Namespace + "Dt", fecha.Value));
            }
        }

        return new XDeclaration("1.0", "UTF-8", null) + Environment.NewLine + documento;
    }

    /// <summary>Lee un fichero ya generado como si fuera de la versión de 2009.</summary>
    public static (XDocument Documento, VersionSepa Version) Leer(string fichero)
    {
        var documento = XDocument.Parse(fichero);
        if (!De2019.ContainsValue(documento.Root!.Name.NamespaceName))
        {
            return (documento, VersionSepa.V2009);
        }

        Cambiar(documento, De2019.ToDictionary(v => v.Value, v => v.Key, StringComparer.Ordinal), ("BICFI", "BIC"));
        foreach (var fecha in documento.Descendants().Where(e => e.Name.LocalName == "ReqdExctnDt").ToList())
        {
            fecha.Value = fecha.Value;
        }

        return (documento, VersionSepa.V2019);
    }

    private static void Cambiar(XDocument documento, Dictionary<string, string> espacios, (string Antes, string Ahora) bic)
    {
        foreach (var e in documento.Descendants())
        {
            XNamespace espacio = espacios.GetValueOrDefault(e.Name.NamespaceName, e.Name.NamespaceName);
            e.Name = espacio + (e.Name.LocalName == bic.Antes ? bic.Ahora : e.Name.LocalName);
        }

        documento.Root!.Attributes("xmlns").Remove();
    }
}
