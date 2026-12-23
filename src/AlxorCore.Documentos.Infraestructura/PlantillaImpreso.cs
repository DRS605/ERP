using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Utilidades compartidas para pintar la <b>plantilla de documentos</b> de la empresa (logo, color
/// corporativo, dirección, contacto y texto de pie) en los PDF de factura, ticket y presupuesto.
/// </summary>
internal static class PlantillaImpreso
{
    /// <summary>Cian de Core Evolution usado cuando la empresa no ha fijado un color propio.</summary>
    public const string ColorPorDefecto = "#0EA5B7";

    public static Color ColorMarca(EmpresaDto emisor) =>
        string.IsNullOrWhiteSpace(emisor.ColorPrincipal) ? Color.FromHex(ColorPorDefecto) : Color.FromHex(emisor.ColorPrincipal);

    /// <summary>
    /// Estilo base de todo impreso: sin ligaduras tipográficas. Con ellas «fi» o «ti» se dibujan como un
    /// solo glifo y el texto copiado o leído del PDF sale partido («Rec ﬁca» en vez de «Rectifica»), lo
    /// que estropea la búsqueda, el copiar y pegar y la lectura automática de la factura por el cliente.
    /// </summary>
    public static TextStyle Legible(TextStyle estilo) => estilo.DisableFontFeature(FontFeatures.StandardLigatures);

    /// <summary>Dirección en una línea («Calle, 28001 Madrid (Madrid)»), o null si no hay dirección.</summary>
    public static string? LineaDireccion(EmpresaDto e)
    {
        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(e.Calle)) partes.Add(e.Calle);
        var loc = string.Join(" ", new[] { e.CodigoPostal, e.Poblacion }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (!string.IsNullOrWhiteSpace(e.Provincia) && !string.IsNullOrWhiteSpace(loc)) loc += $" ({e.Provincia})";
        if (!string.IsNullOrWhiteSpace(loc)) partes.Add(loc);
        return partes.Count == 0 ? null : string.Join(", ", partes);
    }

    /// <summary>Contacto en una línea (teléfono · web · correo), o null si no hay ninguno.</summary>
    public static string? LineaContacto(EmpresaDto e)
    {
        var partes = new[] { e.Telefono, e.Web, e.EmailContacto }.Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        return partes.Count == 0 ? null : string.Join(" · ", partes);
    }

    /// <summary>Pinta la identidad del emisor en la cabecera A4 (logo o razón social, NIF, dirección y contacto).</summary>
    public static void EscribirEmisor(ColumnDescriptor col, EmpresaDto e, Color color)
    {
        if (e.LogoPng is { Length: > 0 })
        {
            col.Item().Height(52).AlignLeft().Image(e.LogoPng).FitHeight();
            col.Item().PaddingTop(4).Text(e.RazonSocial).SemiBold().FontSize(11);
        }
        else
        {
            col.Item().Text(e.RazonSocial).Bold().FontSize(16).FontColor(color);
        }

        col.Item().Text($"NIF: {e.Nif}").FontSize(9);
        var dir = LineaDireccion(e);
        if (dir is not null) col.Item().Text(dir).FontSize(9);
        var contacto = LineaContacto(e);
        if (contacto is not null) col.Item().Text(contacto).FontSize(9).FontColor(Colors.Grey.Darken1);
    }

    /// <summary>Lo que lleva un kit, si se desglosa: «2 kg · Naranja navel», una línea por componente. Vacío si no.</summary>
    public static IEnumerable<string> Desglose(KitDeLinea? kit, decimal unidades) =>
        kit is { Desglosar: true } ? kit.Componentes.Select(c => $"{CantidadEscrita.Con(c.Para(unidades), c.Unidad)} · {c.Descripcion}") : [];

    /// <summary>El código que le da el cliente al artículo, como se imprime. Null = no le da ninguno.</summary>
    public static string? SuReferencia(string? referencia) => string.IsNullOrWhiteSpace(referencia) ? null : $"Su ref.: {referencia}";

    /// <summary>La descripción de la línea de un documento y, debajo, el código que le da el cliente y lo que lleva el kit.</summary>
    public static void EscribirDescripcion(IContainer celda, string descripcion, string? referenciaCliente, KitDeLinea? kit, decimal unidades) =>
        celda.Column(col =>
        {
            col.Item().Text(descripcion);
            if (SuReferencia(referenciaCliente) is { } suya)
            {
                col.Item().Text(suya).FontSize(8).FontColor(Colors.Grey.Darken2);
            }

            foreach (var componente in Desglose(kit, unidades))
            {
                col.Item().PaddingLeft(8).Text(componente).FontSize(8).FontColor(Colors.Grey.Darken2);
            }
        });

    /// <summary>De dónde sale lo de una línea: «Albarán ALB2026/00012 del 03/12/2026 · Pedido PV2026/00031 · Su ref.: 4500123». Null = de ningún documento.</summary>
    public static string? Origen(LineaFacturaDto l)
    {
        if (l.AlbaranNumero is null && l.PedidoNumero is null)
        {
            return null;
        }

        var partes = new[]
        {
            l.AlbaranNumero is null ? null : $"Albarán {l.AlbaranNumero}{(l.AlbaranFecha is { } dia ? $" del {dia:dd/MM/yyyy}" : "")}",
            l.PedidoNumero is null ? null : $"Pedido {l.PedidoNumero}",
            SuReferencia(l.SuReferencia),
        };
        return string.Join(" · ", partes.OfType<string>());
    }

    /// <summary>Pie de página: el texto configurado por la empresa, o el pie por defecto de Core Evolution.</summary>
    public static void EscribirPie(TextDescriptor texto, EmpresaDto e)
    {
        if (!string.IsNullOrWhiteSpace(e.TextoPie))
        {
            texto.Span(e.TextoPie).FontColor(Colors.Grey.Darken1).FontSize(8);
        }
        else
        {
            texto.Span("Core Evolution · ").FontColor(Colors.Grey.Medium);
            texto.Span(e.RazonSocial).FontColor(Colors.Grey.Medium);
        }
    }
}
