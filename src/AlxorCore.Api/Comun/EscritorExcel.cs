using System.Globalization;
using System.IO.Compression;
using System.Text;
using System.Xml;

namespace AlxorCore.Api.Comun;

/// <summary>Una columna de una hoja de Excel.</summary>
/// <param name="Ancho">En caracteres.</param>
/// <param name="EsTexto">Lo que se escriba en ella es texto: un código no pierde sus ceros de delante.</param>
/// <param name="Opciones">Lo que ofrece la lista de cada celda; no impide escribir otra cosa.</param>
/// <param name="Formato">Cómo se ven sus números.</param>
public sealed record ColumnaExcel(string Titulo, double Ancho = 14, bool EsTexto = true, IReadOnlyList<string>? Opciones = null, FormatoExcel Formato = FormatoExcel.General);

/// <summary>Cómo se ve un número en su celda. El valor es siempre el completo.</summary>
public enum FormatoExcel
{
    General,

    /// <summary>Sin decimales, con el separador de miles.</summary>
    Entero,

    /// <summary>Con el separador de miles y los decimales que tenga, hasta tres.</summary>
    Cantidad,

    /// <summary>Con dos decimales.</summary>
    Importe,

    /// <summary>Con dos decimales, o hasta cuatro si los tiene.</summary>
    Precio,

    /// <summary>12,5 → «12,50 %».</summary>
    Porcentaje,
}

/// <summary>Una hoja de Excel. Cada celda es un texto, un número, una fecha o un sí o no; null, vacía.</summary>
/// <param name="Total">La última fila, en negrita y fuera del filtro. Null = no lleva.</param>
public sealed record HojaExcel(string Nombre, IReadOnlyList<ColumnaExcel> Columnas, IReadOnlyList<IReadOnlyList<object?>> Filas, IReadOnlyList<object?>? Total = null);

/// <summary>
/// Escribe libros de Excel (.xlsx) sin dependencias: los títulos fijos arriba y con filtro, los números como números y los códigos como texto.
/// Un texto que empieza por «=» se queda en texto: nunca es una fórmula.
/// </summary>
public static class EscritorExcel
{
    public const string TipoMime = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private const string Principal = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
    private const string Relaciones = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
    private const string Tipos = "http://schemas.openxmlformats.org/package/2006/content-types";
    private const string Paquete = "http://schemas.openxmlformats.org/package/2006/relationships";
    private const int UltimaFila = 1_048_576;
    private const int MaximoTexto = 32_767;
    private const int MaximoLista = 255;

    // Los estilos de <c s="…">, en el orden de Estilos().
    private const int General = 0;
    private const int Texto = 1;
    private const int Titulo = 2;
    private const int Fecha = 3;

    // Desde aquí, el de cada formato de número, y después los mismos en negrita para la fila del total.
    private const int PrimerFormato = 4;
    private const int PrimerTotal = 9;

    public static byte[] Crear(params HojaExcel[] hojas)
    {
        ArgumentNullException.ThrowIfNull(hojas);
        using var flujo = new MemoryStream();
        using (var zip = new ZipArchive(flujo, ZipArchiveMode.Create, leaveOpen: true))
        {
            Parte(zip, "[Content_Types].xml", x =>
            {
                x.WriteStartElement("Types", Tipos);
                Elemento(x, Tipos, "Default", ("Extension", "rels"), ("ContentType", "application/vnd.openxmlformats-package.relationships+xml"));
                Elemento(x, Tipos, "Default", ("Extension", "xml"), ("ContentType", "application/xml"));
                Elemento(x, Tipos, "Override", ("PartName", "/xl/workbook.xml"), ("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"));
                Elemento(x, Tipos, "Override", ("PartName", "/xl/styles.xml"), ("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"));
                for (var i = 1; i <= hojas.Length; i++)
                {
                    Elemento(x, Tipos, "Override", ("PartName", $"/xl/worksheets/sheet{i}.xml"), ("ContentType", "application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"));
                }

                x.WriteEndElement();
            });
            Parte(zip, "_rels/.rels", x =>
            {
                x.WriteStartElement("Relationships", Paquete);
                Elemento(x, Paquete, "Relationship", ("Id", "rId1"), ("Type", Relaciones + "/officeDocument"), ("Target", "xl/workbook.xml"));
                x.WriteEndElement();
            });
            Parte(zip, "xl/_rels/workbook.xml.rels", x =>
            {
                x.WriteStartElement("Relationships", Paquete);
                for (var i = 1; i <= hojas.Length; i++)
                {
                    Elemento(x, Paquete, "Relationship", ("Id", $"rId{i}"), ("Type", Relaciones + "/worksheet"), ("Target", $"worksheets/sheet{i}.xml"));
                }

                Elemento(x, Paquete, "Relationship", ("Id", $"rId{hojas.Length + 1}"), ("Type", Relaciones + "/styles"), ("Target", "styles.xml"));
                x.WriteEndElement();
            });
            Parte(zip, "xl/workbook.xml", x =>
            {
                x.WriteStartElement("workbook", Principal);
                x.WriteStartElement("sheets", Principal);
                for (var i = 1; i <= hojas.Length; i++)
                {
                    x.WriteStartElement("sheet", Principal);
                    x.WriteAttributeString("name", NombreDeHoja(hojas[i - 1].Nombre));
                    x.WriteAttributeString("sheetId", Numero(i));
                    x.WriteAttributeString("r", "id", Relaciones, $"rId{i}");
                    x.WriteEndElement();
                }

                x.WriteEndElement();
                x.WriteEndElement();
            });
            Parte(zip, "xl/styles.xml", Estilos);
            for (var i = 1; i <= hojas.Length; i++)
            {
                var hoja = hojas[i - 1];
                Parte(zip, $"xl/worksheets/sheet{i}.xml", x => Hoja(x, hoja));
            }
        }

        return flujo.ToArray();
    }

    private static void Hoja(XmlWriter x, HojaExcel hoja)
    {
        var columnas = hoja.Columnas;
        x.WriteStartElement("worksheet", Principal);
        x.WriteStartElement("sheetViews", Principal);
        x.WriteStartElement("sheetView", Principal);
        x.WriteAttributeString("workbookViewId", "0");
        Elemento(x, Principal, "pane", ("ySplit", "1"), ("topLeftCell", "A2"), ("activePane", "bottomLeft"), ("state", "frozen"));
        x.WriteEndElement();
        x.WriteEndElement();

        x.WriteStartElement("cols", Principal);
        for (var i = 0; i < columnas.Count; i++)
        {
            Elemento(x, Principal, "col", ("min", Numero(i + 1)), ("max", Numero(i + 1)), ("width", columnas[i].Ancho.ToString("0.##", CultureInfo.InvariantCulture)), ("style", Numero(columnas[i].EsTexto ? Texto : General)),
                ("customWidth", "1"));
        }

        x.WriteEndElement();

        x.WriteStartElement("sheetData", Principal);
        Fila(x, 1, columnas.Select(c => (object?)c.Titulo).ToList(), Titulo);
        for (var i = 0; i < hoja.Filas.Count; i++)
        {
            Fila(x, i + 2, hoja.Filas[i], null, columnas);
        }

        if (hoja.Total is { } total)
        {
            Fila(x, hoja.Filas.Count + 2, total, null, columnas, esTotal: true);
        }

        x.WriteEndElement();
        if (columnas.Count > 0)
        {
            Elemento(x, Principal, "autoFilter", ("ref", $"A1:{Letra(columnas.Count - 1)}{Math.Max(2, hoja.Filas.Count + 1)}"));
        }

        // La lista va en la propia hoja, separada por comas: una opción que lleve una no se puede ofrecer.
        var listas = columnas.Select((c, i) => (Letra: Letra(i), c.Opciones)).Where(c => c.Opciones is { Count: > 0 } o && !o.Any(t => t.Contains(',', StringComparison.Ordinal)) && o.Sum(t => t.Length + 1) <= MaximoLista).ToList();
        if (listas.Count > 0)
        {
            x.WriteStartElement("dataValidations", Principal);
            x.WriteAttributeString("count", Numero(listas.Count));
            foreach (var (letra, opciones) in listas)
            {
                x.WriteStartElement("dataValidation", Principal);
                x.WriteAttributeString("type", "list");
                x.WriteAttributeString("allowBlank", "1");
                x.WriteAttributeString("sqref", $"{letra}2:{letra}{UltimaFila}");
                x.WriteElementString("formula1", Principal, $"\"{string.Join(',', opciones!)}\"");
                x.WriteEndElement();
            }

            x.WriteEndElement();
        }

        x.WriteEndElement();
    }

    private static void Fila(XmlWriter x, int numero, IReadOnlyList<object?> celdas, int? estilo, IReadOnlyList<ColumnaExcel>? columnas = null, bool esTotal = false)
    {
        x.WriteStartElement("row", Principal);
        x.WriteAttributeString("r", Numero(numero));
        for (var i = 0; i < celdas.Count; i++)
        {
            var valor = celdas[i] is bool si ? si ? "Sí" : "No" : celdas[i];
            if (valor is null or "")
            {
                continue;
            }

            x.WriteStartElement("c", Principal);
            x.WriteAttributeString("r", Letra(i) + Numero(numero));
            var (suyo, texto) = valor switch
            {
                decimal n => (DeNumero(n, i < columnas?.Count ? columnas[i].Formato : FormatoExcel.General, esTotal), n.ToString("0.############", CultureInfo.InvariantCulture)),
                int n => (DeNumero(n, i < columnas?.Count ? columnas[i].Formato : FormatoExcel.General, esTotal), Numero(n)),
                DateOnly d => (Fecha, Numero(d.DayNumber - new DateOnly(1899, 12, 30).DayNumber)),
                _ => (esTotal ? PrimerTotal : Texto, null),
            };
            x.WriteAttributeString("s", Numero(estilo ?? suyo));
            if (texto is not null)
            {
                x.WriteElementString("v", Principal, texto);
            }
            else
            {
                x.WriteAttributeString("t", "inlineStr");
                x.WriteStartElement("is", Principal);
                x.WriteStartElement("t", Principal);
                x.WriteAttributeString("xml", "space", null, "preserve");
                x.WriteString(Limpio(valor.ToString()!));
                x.WriteEndElement();
                x.WriteEndElement();
            }

            x.WriteEndElement();
        }

        x.WriteEndElement();
    }

    private static int DeNumero(decimal n, FormatoExcel formato, bool esTotal)
    {
        // Con los decimales opcionales, Excel deja la coma detrás de un número entero.
        var suyo = formato == FormatoExcel.Cantidad && n == decimal.Truncate(n) ? FormatoExcel.Entero : formato;
        return esTotal ? PrimerTotal + (int)suyo : suyo == FormatoExcel.General ? General : PrimerFormato + (int)suyo - 1;
    }

    private static void Estilos(XmlWriter x)
    {
        x.WriteStartElement("styleSheet", Principal);
        x.WriteRaw("""
            <numFmts count="3"><numFmt numFmtId="164" formatCode="#,##0.0##"/><numFmt numFmtId="165" formatCode="#,##0.00##"/><numFmt numFmtId="166" formatCode="#,##0.00&quot; %&quot;"/></numFmts>
            <fonts count="3"><font><sz val="11"/><name val="Calibri"/></font><font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/></font><font><b/><sz val="11"/><name val="Calibri"/></font></fonts>
            <fills count="3"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill><fill><patternFill patternType="solid"><fgColor rgb="FF16324F"/></patternFill></fill></fills>
            <borders count="2"><border><left/><right/><top/><bottom/><diagonal/></border><border><left/><right/><top style="thin"/><bottom/><diagonal/></border></borders>
            <cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>
            <cellXfs count="15"><xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/><xf numFmtId="49" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="49" fontId="1" fillId="2" borderId="0" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1"/><xf numFmtId="14" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
                <xf numFmtId="3" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="164" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="4" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="165" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/><xf numFmtId="166" fontId="0" fillId="0" borderId="0" xfId="0" applyNumberFormat="1"/>
                <xf numFmtId="0" fontId="2" fillId="0" borderId="1" xfId="0" applyFont="1" applyBorder="1"/><xf numFmtId="3" fontId="2" fillId="0" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyBorder="1"/><xf numFmtId="164" fontId="2" fillId="0" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyBorder="1"/><xf numFmtId="4" fontId="2" fillId="0" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyBorder="1"/><xf numFmtId="165" fontId="2" fillId="0" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyBorder="1"/><xf numFmtId="166" fontId="2" fillId="0" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyBorder="1"/></cellXfs>
            <cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>
            """);
        x.WriteEndElement();
    }

    private static void Parte(ZipArchive zip, string nombre, Action<XmlWriter> escribir)
    {
        using var flujo = zip.CreateEntry(nombre, CompressionLevel.Fastest).Open();
        using var x = XmlWriter.Create(flujo, new XmlWriterSettings { Encoding = new UTF8Encoding(false) });
        x.WriteStartDocument(standalone: true);
        escribir(x);
        x.WriteEndDocument();
    }

    private static void Elemento(XmlWriter x, string espacio, string nombre, params (string Nombre, string Valor)[] atributos)
    {
        x.WriteStartElement(nombre, espacio);
        foreach (var (atributo, valor) in atributos)
        {
            x.WriteAttributeString(atributo, valor);
        }

        x.WriteEndElement();
    }

    // Los caracteres de control no caben en el XML, y Excel no admite más texto en una celda.
    private static string Limpio(string texto)
    {
        var limpio = texto.All(c => XmlConvert.IsXmlChar(c) || char.IsSurrogate(c)) ? texto : string.Concat(texto.Where(c => XmlConvert.IsXmlChar(c) || char.IsSurrogate(c)));
        return limpio.Length <= MaximoTexto ? limpio : limpio[..MaximoTexto];
    }

    private static string NombreDeHoja(string nombre)
    {
        var limpio = string.Concat(nombre.Select(c => c is '[' or ']' or ':' or '*' or '?' or '/' or '\\' ? ' ' : c)).Trim();
        return limpio.Length <= 31 ? limpio : limpio[..31];
    }

    private static string Numero(int n) => n.ToString(CultureInfo.InvariantCulture);

    private static string Letra(int i) => i < 26 ? ((char)('A' + i)).ToString() : Letra((i / 26) - 1) + Letra(i % 26);
}
