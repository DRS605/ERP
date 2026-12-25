using System.Globalization;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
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
                    PlantillaImpreso.Hoja(pagina);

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
        pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, empresa, color, new TituloImpreso(d.Rectificacion is null ? "Recibo de compensación" : "Recibo de compensación rectificativo", d.Numero, $"{d.Fecha:dd/MM/yyyy}")
        {
            Anulado = d.Anulado ? "Anulado" : null,
            Notas = ["Régimen especial de la agricultura, ganadería y pesca", ejemplar],
        }));

        pagina.Content().PaddingTop(14).Column(col =>
        {
            col.Spacing(10);
            Anulado(col, d, "el recibo");

            col.Item().Row(fila =>
            {
                fila.RelativeItem().Element(c => Titular(c, "Titular de la explotación", d));
                fila.ConstantItem(20);
                fila.RelativeItem().Element(c => Empresa(c, "Expide (empresa adquirente)", empresa));
            });

            PlantillaImpreso.EscribirDatos(col, color, [("Fecha de la entrega", PlantillaImpreso.Dia(d.Fecha)), ("Lugar de la entrega", d.LugarOperacion)], porFila: 2);
            Rectificacion(col, d, color);

            Lineas(col, d, "Producto entregado", "Precio", "% compensación", "Compensación");

            col.Item().AlignRight().Width(260).Column(t =>
            {
                Total(t, "Precio", Euros(d.BaseImponible));
                Impuestos(t, d, "Compensación");
                if (d.RetencionIrpf != 0m)
                {
                    Total(t, $"Retención IRPF ({Porcentaje(d.PorcentajeIrpf)}{(string.IsNullOrWhiteSpace(d.ClaveRetencion) ? string.Empty : $", clave {d.ClaveRetencion}")})",
                        (d.RetencionIrpf > 0m ? "−" : string.Empty) + Euros(Math.Abs(d.RetencionIrpf)));
                }

                Total(t, "Total a percibir", Euros(d.Total), fuerte: true, color: color);
            });

            col.Item().PaddingTop(4).Text(
                "Compensación a tanto alzado del régimen especial de la agricultura, ganadería y pesca (Ley 37/1992 del IVA, art. 130). " +
                "El titular declara estar acogido a este régimen especial y recibe la compensación indicada.")
                .FontSize(8.5f).FontColor(PlantillaImpreso.Gris);

            col.Item().PaddingTop(16).Row(fila =>
            {
                fila.RelativeItem().AlignBottom().Text(LugarYFecha(empresa, d.Fecha));
                fila.ConstantItem(30);
                PlantillaImpreso.EscribirFirma(fila.RelativeItem(), "Firma del titular de la explotación",
                    d.FirmadoEn is { } f ? $"Firmado el {f:dd/MM/yyyy}" : null);
            });
        });

        pagina.Footer().Column(c =>
        {
            c.Item().Text("El original lo conserva la empresa adquirente; el duplicado se entrega al titular de la explotación.").FontSize(8).FontColor(PlantillaImpreso.Gris);
            c.Item().Element(p => PlantillaImpreso.EscribirPie(p, empresa, numerar: false));
        });
    }

    private static void Autofactura(PageDescriptor pagina, DocumentoCompraImpresoDto d, EmpresaDto empresa, Color color, string ejemplar)
    {
        pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, quien =>
        {
            quien.Item().PaddingBottom(2).Text(d.TitularNombre).Bold().FontSize(14).FontColor(color);
            PlantillaImpreso.Renglon(quien, string.IsNullOrWhiteSpace(d.TitularNif) ? null : $"NIF {d.TitularNif}");
            PlantillaImpreso.Renglon(quien, d.TitularDomicilio);
        }, d.TitularNombre, color, new TituloImpreso(d.Rectificacion is null ? "Factura" : "Factura rectificativa", d.Numero, $"{d.Fecha:dd/MM/yyyy}")
        {
            Anulado = d.Anulado ? "Anulada" : null,
            Notas = ["Facturación por el destinatario", ejemplar],
        }));

        pagina.Content().PaddingTop(14).Column(col =>
        {
            col.Spacing(10);
            Anulado(col, d, "la factura");

            col.Item().Row(fila =>
            {
                fila.RelativeItem().Element(c => Titular(c, "Proveedor (emisor de la factura)", d));
                fila.ConstantItem(20);
                fila.RelativeItem().Element(c => Empresa(c, "Destinatario (la expide por cuenta del proveedor)", empresa));
            });

            PlantillaImpreso.EscribirDatos(col, color, [("Fecha de la operación", PlantillaImpreso.Dia(d.Fecha)), ("Lugar de la operación", d.LugarOperacion)], porFila: 2);
            Rectificacion(col, d, color);

            Lineas(col, d, "Concepto", "Base imponible", Impuesto.NombreDe([d.CodigoIva]), "Cuota");

            col.Item().AlignRight().Width(260).Column(t =>
            {
                Total(t, "Base imponible", Euros(d.BaseImponible));
                Impuestos(t, d, Impuesto.NombreDe([d.CodigoIva]));
                if (d.RetencionIrpf != 0m)
                {
                    Total(t, $"Retención IRPF ({Porcentaje(d.PorcentajeIrpf)}{(string.IsNullOrWhiteSpace(d.ClaveRetencion) ? string.Empty : $", clave {d.ClaveRetencion}")})",
                        (d.RetencionIrpf > 0m ? "−" : string.Empty) + Euros(Math.Abs(d.RetencionIrpf)));
                }

                Total(t, "Total factura", Euros(d.Total), fuerte: true, color: color);
            });

            col.Item().PaddingTop(4).Text(
                "Factura expedida por el destinatario en nombre y por cuenta del proveedor, según el acuerdo de autofacturación entre ambos.")
                .FontSize(8.5f).FontColor(PlantillaImpreso.Gris);

            col.Item().PaddingTop(16).Row(fila =>
            {
                fila.RelativeItem().AlignBottom().Text(LugarYFecha(empresa, d.Fecha));
                fila.ConstantItem(30);
                PlantillaImpreso.EscribirFirma(fila.RelativeItem(), "Conforme, el proveedor", d.FirmadoEn is { } f ? $"Aceptada el {f:dd/MM/yyyy}" : null);
            });
        });

        pagina.Footer().Element(c => PlantillaImpreso.EscribirPie(c, empresa, numerar: false));
    }

    /// <summary>Qué facturas rectifica, cómo y por qué. Si las sustituye, también lo que sumaban.</summary>
    private static void Rectificacion(ColumnDescriptor col, DocumentoCompraImpresoDto d, Color color)
    {
        if (d.Rectificacion is not { } r)
        {
            return;
        }

        PlantillaImpreso.EscribirDatos(col, color,
        [
            ("Rectificación", r.Sustituye ? "Por sustitución" : "Por diferencias"),
            ("Causa", r.Causa),
            (r.Facturas.Count == 1 ? "Factura rectificada" : "Facturas rectificadas", r.Facturas.Count == 0 ? null : string.Join(", ", r.Facturas.Select(f => $"{f.Numero} de {f.Fecha:dd/MM/yyyy}"))),
            ("Periodo", r.Desde is { } desde && r.Hasta is { } hasta ? $"Del {desde:dd/MM/yyyy} al {hasta:dd/MM/yyyy}" : null),
            ("Base rectificada", r.Base is { } rectificada ? Euros(rectificada) : null),
            ("Cuota rectificada", r.Cuota is { } cuota ? Euros(cuota) : null),
        ], porFila: 2);
    }

    /// <summary>Las líneas con su cantidad y su precio o, si es un solo importe, el concepto con su base y su cuota.</summary>
    private static void Lineas(ColumnDescriptor col, DocumentoCompraImpresoDto d, string concepto, string importe, string porcentaje, string cuota) =>
        col.Item().Table(tabla =>
        {
            var conLineas = d.Lineas.Count > 0;
            tabla.ColumnsDefinition(cols =>
            {
                cols.RelativeColumn();
                if (conLineas)
                {
                    cols.ConstantColumn(80);
                    cols.ConstantColumn(75);
                }

                cols.ConstantColumn(conLineas ? 80 : 90);
                cols.ConstantColumn(90);
                if (!conLineas)
                {
                    cols.ConstantColumn(90);
                }
            });

            string[] titulos = conLineas ? ["Cantidad", "Precio unitario", porcentaje, importe] : [importe, porcentaje, cuota];
            tabla.Header(h =>
            {
                PlantillaImpreso.CeldaTitulo(h.Cell()).Text(concepto);
                foreach (var titulo in titulos)
                {
                    PlantillaImpreso.CeldaTitulo(h.Cell()).AlignRight().Text(titulo);
                }
            });

            var filas = conLineas
                ? d.Lineas.Select(l => new[] { l.Descripcion, $"{l.Cantidad.ToString("#,##0.###", Es)} {l.Unidad}".Trim(), Redondeo.FormatearPrecio(l.Precio), Porcentaje(l.Porcentaje), Euros(l.Importe) })
                : [[d.Concepto, Euros(d.BaseImponible), Porcentaje(d.PorcentajeIva), Euros(d.CuotaIva)]];
            foreach (var fila in filas)
            {
                PlantillaImpreso.Celda(tabla.Cell()).Text(fila[0]);
                foreach (var valor in fila.Skip(1))
                {
                    PlantillaImpreso.Celda(tabla.Cell()).AlignRight().Text(valor);
                }
            }
        });

    private static void Impuestos(ColumnDescriptor col, DocumentoCompraImpresoDto d, string nombre)
    {
        if (d.Impuestos.Count < 2)
        {
            Total(col, $"{nombre} ({Porcentaje(d.PorcentajeIva)})", Euros(d.CuotaIva));
            return;
        }

        foreach (var (tipo, suma, cuota) in d.Impuestos)
        {
            Total(col, $"{nombre} ({Porcentaje(tipo)} de {Euros(suma)})", Euros(cuota));
        }
    }

    private static void Titular(IContainer hueco, string rotulo, DocumentoCompraImpresoDto d) =>
        PlantillaImpreso.EscribirParte(hueco, rotulo, d.TitularNombre,
            [string.IsNullOrWhiteSpace(d.TitularNif) ? null : $"NIF {d.TitularNif}", d.TitularDomicilio, string.IsNullOrWhiteSpace(d.NumeroSocio) ? null : $"Nº de socio {d.NumeroSocio}"]);

    private static void Empresa(IContainer hueco, string rotulo, EmpresaDto empresa) =>
        PlantillaImpreso.EscribirParte(hueco, rotulo, empresa.RazonSocial, [$"NIF {empresa.Nif}", PlantillaImpreso.LineaDireccion(empresa)]);

    private static void Anulado(ColumnDescriptor col, DocumentoCompraImpresoDto d, string que)
    {
        if (d.Anulado)
        {
            PlantillaImpreso.EscribirAviso(col, PlantillaImpreso.Rojo, t => t.Span($"La compra se anuló: {que} {d.Numero} no tiene efecto.").SemiBold().FontColor(PlantillaImpreso.Rojo));
        }
    }

    /// <summary>«En Valencia, a 21 de diciembre de 2026» (la población de la empresa; sin ella, solo la fecha).</summary>
    internal static string LugarYFecha(EmpresaDto empresa, DateOnly fecha)
    {
        var cuando = $"{fecha.Day} de {Meses[fecha.Month - 1]} de {fecha.Year}";
        return string.IsNullOrWhiteSpace(empresa.Poblacion) ? $"A {cuando}" : $"En {empresa.Poblacion}, a {cuando}";
    }

    private static void Total(ColumnDescriptor c, string etiqueta, string valor, bool fuerte = false, Color? color = null) =>
        c.Item().PaddingTop(fuerte ? 4 : 0).BorderTop(fuerte ? 1.2f : 0).BorderColor(color ?? PlantillaImpreso.Tinta).PaddingHorizontal(5).PaddingVertical(fuerte ? 4 : 1.5f).Row(f =>
        {
            var e = f.RelativeItem().Text(etiqueta);
            var v = f.AutoItem().PaddingLeft(8).Text(valor);
            if (fuerte)
            {
                e.Bold().FontSize(12).FontColor(color ?? PlantillaImpreso.Tinta);
                v.Bold().FontSize(12).FontColor(color ?? PlantillaImpreso.Tinta);
            }
        });

    private static string Euros(decimal importe) => importe.ToString("#,##0.00", Es) + " €";

    private static string Porcentaje(decimal porcentaje) => porcentaje.ToString("0.##", Es) + " %";
}
