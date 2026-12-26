using System.Globalization;
using System.Xml;
using System.Xml.Linq;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;

namespace AlxorCore.Tesoreria.Aplicacion;

/// <summary>El fichero de adeudos SEPA (<c>pain.008.001.02</c>) después de generarlo.</summary>
internal static class FicheroAdeudos
{
    private static readonly XNamespace Ns = "urn:iso:std:iso:20022:tech:xsd:pain.008.001.02";

    /// <summary>El identificador del mensaje (MsgId): el que trae el banco en las devoluciones.</summary>
    public static string Identificador(int numero, DateTimeOffset ahora) => string.Create(CultureInfo.InvariantCulture, $"REM{numero:D5}-{ahora:yyyyMMddHHmmss}");

    /// <summary>
    /// Quita unos adeudos. Si se quita el primero de un mandato, el siguiente pasa a serlo: hereda su secuencia y, si comunicaba un cambio del mandato, también esa comunicación.
    /// </summary>
    /// <param name="identificadores">Los de los adeudos que se quitan (EndToEndId).</param>
    /// <returns>El fichero y la secuencia con la que queda cada adeudo.</returns>
    public static (string Fichero, IReadOnlyDictionary<string, string> Secuencias) Quitar(string fichero, IReadOnlySet<string> identificadores, string mensajeId, DateTimeOffset ahora)
    {
        var (documento, version) = VersionesSepa.Leer(fichero);
        var raiz = documento.Root!.Element(Ns + "CstmrDrctDbtInitn")!;
        var bloques = raiz.Elements(Ns + "PmtInf").ToList();
        var adeudos = bloques.SelectMany(b => b.Elements(Ns + "DrctDbtTxInf").Select(x => new Adeudo(x, b.Element(Ns + "ReqdColltnDt")!.Value, Secuencia(b).Value))).ToList();
        foreach (var mandato in adeudos.Where(a => a.Mandato is not null).GroupBy(a => a.Mandato!.Element(Ns + "MndtId")!.Value))
        {
            var quitados = mandato.Where(a => identificadores.Contains(a.Identificador)).ToList();
            var siguiente = mandato.Where(a => !identificadores.Contains(a.Identificador)).OrderBy(a => a.Fecha, StringComparer.Ordinal).FirstOrDefault();
            if (siguiente is null)
            {
                continue;
            }

            if (quitados.Exists(a => a.Secuencia == "FRST"))
            {
                siguiente.Secuencia = "FRST";
            }

            if (quitados.Select(a => a.Mandato!.Element(Ns + "AmdmntInd")).FirstOrDefault(x => x is not null) is { } cambio && siguiente.Mandato!.Element(Ns + "AmdmntInd") is null)
            {
                siguiente.Mandato.Add(new XElement(cambio), cambio.Parent!.Element(Ns + "AmdmntInfDtls") is { } detalle ? new XElement(detalle) : null);
            }
        }

        // La cabecera de todos los bloques es la misma: solo cambian la fecha de cargo y la secuencia.
        var modelo = new XElement(bloques[0]);
        modelo.Elements(Ns + "DrctDbtTxInf").Remove();
        bloques.ForEach(b => b.Remove());
        var quedan = adeudos.Where(a => !identificadores.Contains(a.Identificador)).ToList();
        var orden = 0;
        foreach (var grupo in quedan.GroupBy(a => (a.Fecha, a.Secuencia)).OrderBy(g => g.Key.Fecha, StringComparer.Ordinal).ThenBy(g => g.Key.Secuencia, StringComparer.Ordinal))
        {
            var bloque = new XElement(modelo);
            bloque.Element(Ns + "PmtInfId")!.Value = $"{mensajeId}-{(++orden).ToString(CultureInfo.InvariantCulture)}";
            bloque.Element(Ns + "ReqdColltnDt")!.Value = grupo.Key.Fecha;
            Secuencia(bloque).Value = grupo.Key.Secuencia;
            Sumar(bloque, grupo.ToList());
            bloque.Add(grupo.Select(a => new XElement(a.Elemento)));
            raiz.Add(bloque);
        }

        var cabecera = raiz.Element(Ns + "GrpHdr")!;
        cabecera.Element(Ns + "MsgId")!.Value = mensajeId;
        cabecera.Element(Ns + "CreDtTm")!.Value = ahora.ToString("yyyy-MM-ddTHH:mm:ss", CultureInfo.InvariantCulture);
        Sumar(cabecera, quedan);
        return (VersionesSepa.Escribir(documento, version), quedan.ToDictionary(a => a.Identificador, a => a.Secuencia, StringComparer.Ordinal));
    }

    /// <summary>Los adeudos de un bloque de pago, por el identificador del bloque.</summary>
    public static ILookup<string, string> PorBloque(string fichero) => VersionesSepa.Leer(fichero).Documento.Descendants(Ns + "PmtInf")
        .SelectMany(b => b.Descendants(Ns + "EndToEndId").Select(e => (Bloque: b.Element(Ns + "PmtInfId")!.Value, Adeudo: e.Value))).ToLookup(x => x.Bloque, x => x.Adeudo, StringComparer.Ordinal);

    private static XElement Secuencia(XElement bloque) => bloque.Element(Ns + "PmtTpInf")!.Element(Ns + "SeqTp")!;

    private static void Sumar(XElement donde, IReadOnlyCollection<Adeudo> adeudos)
    {
        donde.Element(Ns + "NbOfTxs")!.Value = adeudos.Count.ToString(CultureInfo.InvariantCulture);
        donde.Element(Ns + "CtrlSum")!.Value = adeudos.Sum(a => decimal.Parse(a.Elemento.Element(Ns + "InstdAmt")!.Value, CultureInfo.InvariantCulture)).ToString("F2", CultureInfo.InvariantCulture);
    }

    private sealed class Adeudo(XElement elemento, string fecha, string secuencia)
    {
        public XElement Elemento => elemento;

        public string Fecha => fecha;

        public string Secuencia { get; set; } = secuencia;

        public string Identificador { get; } = elemento.Descendants(Ns + "EndToEndId").First().Value;

        public XElement? Mandato { get; } = elemento.Descendants(Ns + "MndtRltdInf").FirstOrDefault();
    }
}

/// <summary>Una devolución o un rechazo tal como viene en el fichero del banco.</summary>
/// <param name="Mensaje">El identificador del fichero de adeudos que se presentó.</param>
/// <param name="Bloque">El de su bloque de pago.</param>
/// <param name="Adeudo">El del adeudo. Null = se devuelve el bloque o el fichero entero.</param>
internal sealed record DevolucionDelBanco(string Mensaje, string? Bloque, string? Adeudo, string? Codigo, string? Detalle, decimal? Importe, string? Deudor, string? Iban, string? Mandato)
{
    /// <summary>A quién se pagaba, si es de una remesa de pagos.</summary>
    public string? Beneficiario { get; init; }
}

/// <summary>El fichero con las devoluciones y los rechazos (<c>pain.002</c>), de adeudos (Cuaderno 19.14 y 19.44) o de transferencias (34.14).</summary>
/// <param name="Fecha">La del fichero.</param>
internal sealed record DevolucionesDelBanco(DateOnly? Fecha, IReadOnlyList<DevolucionDelBanco> Devoluciones)
{
    private static readonly Error NoValido = Error.Validacion("remesa.fichero_no_valido", "El fichero no es de devoluciones SEPA (pain.002): solicítalo al banco en su formato XML.");

    public static Resultado<DevolucionesDelBanco> Leer(string? contenido)
    {
        XDocument documento;
        try
        {
            using var texto = new StringReader((contenido ?? string.Empty).Trim().TrimStart('\uFEFF'));
            using var lector = XmlReader.Create(texto, new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null });
            documento = XDocument.Load(lector);
        }
        catch (XmlException)
        {
            return Resultado.Fallo<DevolucionesDelBanco>(NoValido);
        }

        // Cada entidad usa su versión del mensaje: se lee por el nombre de los elementos, sin mirar el espacio de nombres.
        if (documento.Root is not { } raiz || Hijo(raiz, "CstmrPmtStsRpt") is not { } informe)
        {
            return Resultado.Fallo<DevolucionesDelBanco>(NoValido);
        }

        var leidas = new List<DevolucionDelBanco>();
        var fecha = Texto(Hijo(informe, "GrpHdr"), "CreDtTm") is { Length: >= 10 } creado && DateOnly.TryParseExact(creado[..10], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var dia) ? dia : (DateOnly?)null;
        string? mensaje = null;
        foreach (var parte in informe.Elements())
        {
            if (parte.Name.LocalName == "OrgnlGrpInfAndSts")
            {
                mensaje = Texto(parte, "OrgnlMsgId");
                if (mensaje is not null && Texto(parte, "GrpSts") == "RJCT")
                {
                    var (codigo, detalle) = Motivo(parte);
                    leidas.Add(new DevolucionDelBanco(mensaje, null, null, codigo, detalle, null, null, null, null));
                }
            }
            else if (parte.Name.LocalName == "OrgnlPmtInfAndSts")
            {
                Bloque(parte, mensaje, leidas);
            }
        }

        // Si vienen los adeudos uno a uno, el estado del fichero o del bloque solo los resume.
        var sueltas = leidas.Where(d => d.Adeudo is not null).ToList();
        var enteras = leidas.Where(d => d.Adeudo is null && !sueltas.Exists(s => s.Mensaje == d.Mensaje && (d.Bloque is null || s.Bloque == d.Bloque))
            && !(d.Bloque is null && leidas.Exists(o => o.Bloque is not null && o.Mensaje == d.Mensaje)));
        return Resultado.Ok(new DevolucionesDelBanco(fecha, [.. sueltas, .. enteras]));
    }

    private static void Bloque(XElement parte, string? mensaje, List<DevolucionDelBanco> leidas)
    {
        var bloque = Texto(parte, "OrgnlPmtInfId");
        var (codigoBloque, detalleBloque) = Motivo(parte);
        if (mensaje is not null && Texto(parte, "PmtInfSts") == "RJCT")
        {
            leidas.Add(new DevolucionDelBanco(mensaje, bloque, null, codigoBloque, detalleBloque, null, null, null, null));
        }

        foreach (var adeudo in parte.Elements().Where(e => e.Name.LocalName == "TxInfAndSts"))
        {
            if (Texto(adeudo, "OrgnlEndToEndId") is not { } suyo || (Texto(adeudo, "TxSts") ?? "RJCT") != "RJCT")
            {
                continue;
            }

            var (codigo, detalle) = Motivo(adeudo);
            var datos = Hijo(adeudo, "OrgnlTxRef");
            var importe = Hijo(datos, "Amt")?.Descendants().FirstOrDefault(e => e.Name.LocalName == "InstdAmt")?.Value ?? Texto(datos, "IntrBkSttlmAmt");
            leidas.Add(new DevolucionDelBanco(mensaje ?? string.Empty, bloque, suyo, codigo ?? codigoBloque, detalle ?? detalleBloque,
                decimal.TryParse(importe, NumberStyles.Number, CultureInfo.InvariantCulture, out var euros) ? Redondeo.Dos(euros) : null,
                Texto(Hijo(datos, "Dbtr"), "Nm"), Hijo(datos, "DbtrAcct")?.Descendants().FirstOrDefault(e => e.Name.LocalName == "IBAN")?.Value, Texto(Hijo(datos, "MndtRltdInf"), "MndtId")) { Beneficiario = Texto(Hijo(datos, "Cdtr"), "Nm") });
        }
    }

    private static (string? Codigo, string? Detalle) Motivo(XElement parte)
    {
        var motivo = Hijo(parte, "StsRsnInf");
        var razon = Hijo(motivo, "Rsn");
        return (Texto(razon, "Cd") ?? Texto(razon, "Prtry"), Texto(motivo, "AddtlInf"));
    }

    private static XElement? Hijo(XElement? de, string nombre) => de?.Elements().FirstOrDefault(e => e.Name.LocalName == nombre);

    private static string? Texto(XElement? de, string nombre) => Hijo(de, nombre)?.Value.Trim() is { Length: > 0 } valor ? valor : null;
}
