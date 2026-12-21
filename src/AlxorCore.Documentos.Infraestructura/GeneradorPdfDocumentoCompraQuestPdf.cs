using System.Globalization;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera con QuestPDF el documento que la empresa expide por una compra:
/// <list type="bullet">
/// <item>El <b>recibo de compensación</b> del régimen especial de la agricultura, ganadería y pesca: serie y número,
/// datos de quien lo expide y del titular de la explotación (nombre, NIF y domicilio), descripción de la entrega con su
/// lugar y fecha, precio, porcentaje e importe de la compensación y firma del titular. Original para la empresa y
/// duplicado para el titular.</item>
/// <item>La <b>autofactura</b>: factura del proveedor expedida por la empresa, con la mención «Facturación por el
/// destinatario». Un ejemplar para el proveedor y otro para la empresa.</item>
/// </list>
/// </summary>
internal sealed class GeneradorPdfDocumentoCompraQuestPdf : IGeneradorPdfDocumentoCompra
{
    // Números a la española (miles con punto, decimales con coma) sin depender de las culturas instaladas.
    private static readonly NumberFormatInfo Es = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    private static readonly string[] Meses =
        ["enero", "febrero", "marzo", "abril", "mayo", "junio", "julio", "agosto", "septiembre", "octubre", "noviembre", "diciembre"];

    public byte[] Generar(DocumentoCompraImpresoDto documento, EmpresaDto empresa)
    {
        ArgumentNullException.ThrowIfNull(documento);
        ArgumentNullException.ThrowIfNull(empresa);

        var color = PlantillaImpreso.ColorMarca(empresa);
        var ejemplares = documento.Autofactura
            ? new[] { "Ejemplar para el proveedor", "Ejemplar para el destinatario" }
            : new[] { "Original para la empresa adquirente", "Duplicado para el titular de la explotación" };

        var pdf = Document.Create(contenedor =>
        {
            foreach (var ejemplar in ejemplares)
            {
                contenedor.Page(pagina =>
                {
                    pagina.Size(PageSizes.A4);
                    pagina.Margin(36);
                    pagina.DefaultTextStyle(x => PlantillaImpreso.Legible(x).FontSize(9.5f));

                    if (documento.Autofactura)
                    {
                        Autofactura(pagina, documento, empresa, color, ejemplar);
                    }
                    else
                    {
                        Recibo(pagina, documento, empresa, color, ejemplar);
                    }
                });
            }
        });

        return pdf.GeneratePdf();
    }

    private static void Recibo(PageDescriptor pagina, DocumentoCompraImpresoDto d, EmpresaDto empresa, Color color, string ejemplar)
    {
        pagina.Header().Row(fila =>
        {
            fila.RelativeItem().Column(col => PlantillaImpreso.EscribirEmisor(col, empresa, color));
            fila.ConstantItem(250).AlignRight().Column(col =>
            {
                col.Item().AlignRight().Text("RECIBO DE COMPENSACIÓN").Bold().FontSize(15).FontColor(color);
                col.Item().AlignRight().Text("Régimen especial de la agricultura, ganadería y pesca").FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                col.Item().AlignRight().Text($"Nº {d.Numero}").SemiBold();
                col.Item().AlignRight().Text($"Fecha: {d.Fecha:dd/MM/yyyy}");
                col.Item().AlignRight().Text(ejemplar).FontSize(8).Italic().FontColor(Colors.Grey.Darken2);
            });
        });

        pagina.Content().PaddingVertical(10).Column(col =>
        {
            col.Spacing(8);
            Anulado(col, d, "el recibo");

            col.Item().Row(fila =>
            {
                Caja(fila.RelativeItem(), "Expide (empresa adquirente)", color, c =>
                {
                    c.Item().Text(empresa.RazonSocial).SemiBold();
                    Dato(c, "NIF", empresa.Nif);
                    Linea(c, PlantillaImpreso.LineaDireccion(empresa));
                });
                fila.ConstantItem(8);
                Caja(fila.RelativeItem(), "Titular de la explotación", color, c =>
                {
                    c.Item().Text(d.TitularNombre).SemiBold();
                    Dato(c, "NIF", d.TitularNif);
                    Linea(c, d.TitularDomicilio);
                    Dato(c, "Nº de socio", d.NumeroSocio);
                });
            });

            Caja(col.Item(), "Entrega", color, c =>
            {
                c.Item().Text(d.Concepto);
                Dato(c, "Lugar", d.LugarOperacion);
                Dato(c, "Fecha de la operación", d.Fecha.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
            });

            col.Item().Table(tabla =>
            {
                tabla.ColumnsDefinition(cols =>
                {
                    cols.RelativeColumn();
                    cols.ConstantColumn(90);
                    cols.ConstantColumn(80);
                    cols.ConstantColumn(100);
                });

                tabla.Header(h =>
                {
                    Cabecera(h.Cell(), color).Text("Producto entregado").Bold();
                    Cabecera(h.Cell(), color).AlignRight().Text("Precio").Bold();
                    Cabecera(h.Cell(), color).AlignRight().Text("% compensación").Bold();
                    Cabecera(h.Cell(), color).AlignRight().Text("Compensación").Bold();
                });

                Celda(tabla.Cell()).Text(d.Concepto);
                Celda(tabla.Cell()).AlignRight().Text(Euros(d.BaseImponible));
                Celda(tabla.Cell()).AlignRight().Text(Porcentaje(d.PorcentajeIva));
                Celda(tabla.Cell()).AlignRight().Text(Euros(d.CuotaIva));
            });

            col.Item().AlignRight().Width(260).Column(t =>
            {
                Total(t, "Precio", Euros(d.BaseImponible));
                Total(t, $"Compensación ({Porcentaje(d.PorcentajeIva)})", Euros(d.CuotaIva));
                if (d.RetencionIrpf > 0m)
                {
                    Total(t, $"Retención IRPF ({Porcentaje(d.PorcentajeIrpf)}{(string.IsNullOrWhiteSpace(d.ClaveRetencion) ? string.Empty : $", clave {d.ClaveRetencion}")})",
                        $"−{Euros(d.RetencionIrpf)}");
                }

                Total(t, "Total a percibir", Euros(d.Total), fuerte: true, color: color);
            });

            col.Item().PaddingTop(4).Text(
                "Compensación a tanto alzado del régimen especial de la agricultura, ganadería y pesca (Ley 37/1992 del IVA, art. 130). " +
                "El titular declara estar acogido a este régimen especial y recibe la compensación indicada.")
                .FontSize(8.5f).FontColor(Colors.Grey.Darken2);

            col.Item().PaddingTop(16).Row(fila =>
            {
                fila.RelativeItem().AlignBottom().Text(LugarYFecha(empresa, d.Fecha));
                fila.ConstantItem(30);
                Firma(fila.RelativeItem(), "Firma del titular de la explotación",
                    d.FirmadoEn is { } f ? $"Firmado el {f:dd/MM/yyyy}" : null);
            });
        });

        pagina.Footer().Column(c =>
        {
            c.Item().AlignCenter().Text("El original lo conserva la empresa adquirente; el duplicado se entrega al titular de la explotación.")
                .FontSize(7.5f).FontColor(Colors.Grey.Darken1);
            c.Item().AlignCenter().Text(txt => PlantillaImpreso.EscribirPie(txt, empresa));
        });
    }

    private static void Autofactura(PageDescriptor pagina, DocumentoCompraImpresoDto d, EmpresaDto empresa, Color color, string ejemplar)
    {
        pagina.Header().Row(fila =>
        {
            fila.RelativeItem().Column(col =>
            {
                col.Item().Text(d.TitularNombre).Bold().FontSize(15).FontColor(color);
                Dato(col, "NIF", d.TitularNif);
                Linea(col, d.TitularDomicilio);
            });
            fila.ConstantItem(230).AlignRight().Column(col =>
            {
                col.Item().AlignRight().Text("FACTURA").Bold().FontSize(16).FontColor(color);
                col.Item().AlignRight().Text("Facturación por el destinatario").SemiBold().FontSize(9);
                col.Item().AlignRight().Text($"Nº {d.Numero}").SemiBold();
                col.Item().AlignRight().Text($"Fecha: {d.Fecha:dd/MM/yyyy}");
                col.Item().AlignRight().Text(ejemplar).FontSize(8).Italic().FontColor(Colors.Grey.Darken2);
            });
        });

        pagina.Content().PaddingVertical(10).Column(col =>
        {
            col.Spacing(8);
            Anulado(col, d, "la factura");

            col.Item().Row(fila =>
            {
                Caja(fila.RelativeItem(), "Proveedor (emisor de la factura)", color, c =>
                {
                    c.Item().Text(d.TitularNombre).SemiBold();
                    Dato(c, "NIF", d.TitularNif);
                    Linea(c, d.TitularDomicilio);
                    Dato(c, "Nº de socio", d.NumeroSocio);
                });
                fila.ConstantItem(8);
                Caja(fila.RelativeItem(), "Destinatario (la expide por cuenta del proveedor)", color, c =>
                {
                    c.Item().Text(empresa.RazonSocial).SemiBold();
                    Dato(c, "NIF", empresa.Nif);
                    Linea(c, PlantillaImpreso.LineaDireccion(empresa));
                });
            });

            col.Item().Table(tabla =>
            {
                tabla.ColumnsDefinition(cols =>
                {
                    cols.RelativeColumn();
                    cols.ConstantColumn(90);
                    cols.ConstantColumn(60);
                    cols.ConstantColumn(90);
                });

                tabla.Header(h =>
                {
                    Cabecera(h.Cell(), color).Text("Concepto").Bold();
                    Cabecera(h.Cell(), color).AlignRight().Text("Base imponible").Bold();
                    Cabecera(h.Cell(), color).AlignRight().Text(Impuesto.NombreDe([d.CodigoIva])).Bold();
                    Cabecera(h.Cell(), color).AlignRight().Text("Cuota").Bold();
                });

                Celda(tabla.Cell()).Text(d.Concepto);
                Celda(tabla.Cell()).AlignRight().Text(Euros(d.BaseImponible));
                Celda(tabla.Cell()).AlignRight().Text(Porcentaje(d.PorcentajeIva));
                Celda(tabla.Cell()).AlignRight().Text(Euros(d.CuotaIva));
            });

            col.Item().AlignRight().Width(260).Column(t =>
            {
                Total(t, "Base imponible", Euros(d.BaseImponible));
                Total(t, $"{Impuesto.NombreDe([d.CodigoIva])} ({Porcentaje(d.PorcentajeIva)})", Euros(d.CuotaIva));
                if (d.RetencionIrpf > 0m)
                {
                    Total(t, $"Retención IRPF ({Porcentaje(d.PorcentajeIrpf)}{(string.IsNullOrWhiteSpace(d.ClaveRetencion) ? string.Empty : $", clave {d.ClaveRetencion}")})",
                        $"−{Euros(d.RetencionIrpf)}");
                }

                Total(t, "Total factura", Euros(d.Total), fuerte: true, color: color);
            });

            if (!string.IsNullOrWhiteSpace(d.LugarOperacion))
            {
                col.Item().Text(t =>
                {
                    t.Span("Lugar de la operación: ").FontColor(Colors.Grey.Darken2);
                    t.Span(d.LugarOperacion);
                });
            }

            col.Item().PaddingTop(4).Text(
                "Factura expedida por el destinatario en nombre y por cuenta del proveedor, según el acuerdo de autofacturación entre ambos.")
                .FontSize(8.5f).FontColor(Colors.Grey.Darken2);

            col.Item().PaddingTop(16).Row(fila =>
            {
                fila.RelativeItem().AlignBottom().Text(LugarYFecha(empresa, d.Fecha));
                fila.ConstantItem(30);
                Firma(fila.RelativeItem(), "Conforme, el proveedor", d.FirmadoEn is { } f ? $"Aceptada el {f:dd/MM/yyyy}" : null);
            });
        });

        pagina.Footer().AlignCenter().Text(txt => PlantillaImpreso.EscribirPie(txt, empresa));
    }

    private static void Anulado(ColumnDescriptor col, DocumentoCompraImpresoDto d, string que)
    {
        if (d.Anulado)
        {
            col.Item().Border(1).BorderColor(Colors.Red.Lighten2).Background(Colors.Red.Lighten5).Padding(6)
                .Text($"ANULADO. La compra se anuló: {que} {d.Numero} no tiene efecto.").Bold().FontColor(Colors.Red.Darken2);
        }
    }

    /// <summary>«En Valencia, a 21 de diciembre de 2026» (la población de la empresa; sin ella, solo la fecha).</summary>
    internal static string LugarYFecha(EmpresaDto empresa, DateOnly fecha)
    {
        var cuando = $"{fecha.Day} de {Meses[fecha.Month - 1]} de {fecha.Year}";
        return string.IsNullOrWhiteSpace(empresa.Poblacion) ? $"A {cuando}" : $"En {empresa.Poblacion}, a {cuando}";
    }

    private static void Caja(IContainer contenedor, string titulo, Color color, Action<ColumnDescriptor> contenido) =>
        contenedor.Border(1).BorderColor(Colors.Grey.Lighten2).Padding(6).Column(c =>
        {
            c.Spacing(1);
            c.Item().Text(titulo).Bold().FontSize(8.5f).FontColor(color);
            contenido(c);
        });

    private static void Dato(ColumnDescriptor c, string etiqueta, string? valor)
    {
        if (!string.IsNullOrWhiteSpace(valor))
        {
            c.Item().Text(t =>
            {
                t.Span($"{etiqueta}: ").FontColor(Colors.Grey.Darken2);
                t.Span(valor);
            });
        }
    }

    private static void Linea(ColumnDescriptor c, string? valor)
    {
        if (!string.IsNullOrWhiteSpace(valor))
        {
            c.Item().Text(valor);
        }
    }

    private static void Total(ColumnDescriptor c, string etiqueta, string valor, bool fuerte = false, Color? color = null) =>
        c.Item().BorderTop(fuerte ? 1 : 0).BorderColor(Colors.Grey.Lighten1).PaddingVertical(3).Row(f =>
        {
            var e = f.RelativeItem().Text(etiqueta);
            var v = f.ConstantItem(100).AlignRight().Text(valor);
            if (fuerte)
            {
                e.Bold();
                v.Bold();
                if (color is { } c2)
                {
                    v.FontColor(c2);
                }
            }
        });

    private static string Euros(decimal importe) => importe.ToString("#,##0.00", Es) + " €";

    private static string Porcentaje(decimal porcentaje) => porcentaje.ToString("0.##", Es) + " %";

    private static IContainer Cabecera(IContainer celda, Color color) => celda.BorderBottom(1).BorderColor(color).Padding(4);

    private static IContainer Celda(IContainer celda) => celda.BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(4);

    private static void Firma(IContainer contenedor, string texto, string? constancia) =>
        contenedor.Column(c =>
        {
            c.Item().Text(texto).FontColor(Colors.Grey.Darken1);
            c.Item().PaddingTop(34).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);
            if (constancia is not null)
            {
                c.Item().PaddingTop(2).Text(constancia).FontSize(8.5f).FontColor(Colors.Green.Darken2);
            }
        });
}
