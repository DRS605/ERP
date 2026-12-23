using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QRCoder;
using ModalidadFacturacion = AlxorCore.Organizacion.Dominio.ModalidadFacturacion;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>Genera el PDF de una factura con QuestPDF. Diseño limpio y sobrio (español).</summary>
internal sealed class GeneradorPdfFacturaQuestPdf : IGeneradorPdfFactura
{
    public byte[] Generar(FacturaDto factura, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(factura);
        ArgumentNullException.ThrowIfNull(emisor);
        return Documento(factura, emisor).GeneratePdf();
    }

    public byte[] GenerarVarias(IReadOnlyList<FacturaDto> facturas, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(facturas);
        ArgumentNullException.ThrowIfNull(emisor);
        return Document.Merge(facturas.Select(f => Documento(f, emisor))).UseOriginalPageNumbers().GeneratePdf();
    }

    // Un ticket (factura simplificada) se imprime en formato rollo de 80 mm; el resto en A4.
    private static Document Documento(FacturaDto factura, EmpresaDto emisor) =>
        string.Equals(factura.Tipo, "Simplificada", StringComparison.OrdinalIgnoreCase)
            ? Ticket(factura, emisor)
            : FacturaA4(factura, emisor);

    /// <summary>
    /// Genera el PNG del QR de cotejo de la AEAT, o null si la factura aún no tiene registro (huella) o si la
    /// empresa está en el SII (fuera del reglamento de sistemas de facturación). El servicio de cotejo
    /// depende de la modalidad: VERI*FACTU o no VERI*FACTU.
    /// </summary>
    private static byte[]? GenerarQr(FacturaDto factura, EmpresaDto emisor)
    {
        if (string.IsNullOrEmpty(factura.Huella) || emisor.ModalidadFacturacion == ModalidadFacturacion.Sii)
        {
            return null;
        }

        var url = Verifactu.UrlCotejo(emisor.Nif, factura.NumeroCompleto, factura.FechaEmision, factura.Total,
            verifactu: emisor.ModalidadFacturacion == ModalidadFacturacion.Verifactu);
        using var generador = new QRCodeGenerator();
        var datos = generador.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
        return new PngByteQRCode(datos).GetGraphic(12);
    }

    private static Document FacturaA4(FacturaDto factura, EmpresaDto emisor)
    {
        var titulo = ContenidoLegalFactura.Titulo(factura);
        var hayDescuentos = ContenidoLegalFactura.HayDescuentos(factura);
        var cuadro = ContenidoLegalFactura.CuadroImpuestos(factura);
        var impuesto = ContenidoLegalFactura.NombreImpuesto(factura);
        var mezcla = cuadro.Any(c => c.EsIgic) && cuadro.Any(c => !c.EsIgic);
        var hayRecargo = cuadro.Any(c => c.CuotaRecargo != 0m);

        return Document.Create(contenedor =>
        {
            contenedor.Page(pagina =>
            {
                pagina.Size(PageSizes.A4);
                pagina.Margin(40);
                pagina.DefaultTextStyle(x => PlantillaImpreso.Legible(x).FontSize(10));

                var color = PlantillaImpreso.ColorMarca(emisor);
                pagina.Header().Row(fila =>
                {
                    fila.RelativeItem().Column(col => PlantillaImpreso.EscribirEmisor(col, emisor, color));
                    fila.ConstantItem(220).AlignRight().Column(col =>
                    {
                        col.Item().AlignRight().Text(titulo).Bold().FontSize(titulo.Length > 10 ? 13 : 16).FontColor(color);
                        if (ContenidoLegalFactura.EsAnulada(factura))
                        {
                            col.Item().AlignRight().Text("ANULADA").Bold().FontSize(12).FontColor(Colors.Red.Darken2);
                        }

                        col.Item().AlignRight().Text(factura.NumeroCompleto).SemiBold();
                        col.Item().AlignRight().Text($"Fecha: {factura.FechaEmision:dd/MM/yyyy}");
                        if (ContenidoLegalFactura.FechaOperacionDistinta(factura))
                        {
                            col.Item().AlignRight().Text($"Fecha de la operación: {factura.FechaOperacion:dd/MM/yyyy}");
                        }

                        col.Item().AlignRight().Text($"Vencimiento: {factura.FechaVencimiento:dd/MM/yyyy}");
                        if (!string.IsNullOrWhiteSpace(factura.FormaPagoNombre))
                        {
                            col.Item().AlignRight().Text($"Forma de pago: {factura.FormaPagoNombre}");
                        }

                        if (!string.IsNullOrWhiteSpace(factura.Referencia))
                        {
                            col.Item().AlignRight().Text($"Ref.: {factura.Referencia}");
                        }

                        if (!string.IsNullOrWhiteSpace(factura.ComercialNombre))
                        {
                            col.Item().AlignRight().Text($"Comercial: {factura.ComercialNombre}");
                        }

                        if (!string.IsNullOrWhiteSpace(factura.AlmacenNombre))
                        {
                            col.Item().AlignRight().Text($"Almacén: {factura.AlmacenNombre}");
                        }

                        if (!string.IsNullOrWhiteSpace(factura.Incoterm))
                        {
                            col.Item().AlignRight().Text($"Entrega: {factura.Incoterm}");
                        }

                        if (!string.IsNullOrWhiteSpace(factura.TransportistaNombre))
                        {
                            col.Item().AlignRight().Text($"Transportista: {factura.TransportistaNombre}");
                        }

                        if (factura.Portes != PortesFactura.NoAplica)
                        {
                            col.Item().AlignRight().Text($"Portes: {(factura.Portes == PortesFactura.Pagados ? "pagados" : "debidos")}");
                        }

                        if (factura.DescuentoProntoPago > 0m)
                        {
                            col.Item().AlignRight().Text($"Pronto pago: {ContenidoLegalFactura.Porcentaje(factura.DescuentoProntoPago)}");
                        }
                    });
                });

                pagina.Content().PaddingVertical(15).Column(col =>
                {
                    // Destinatario: nombre, NIF y domicilio (art. 6.1 d y e del RD 1619/2012).
                    col.Item().PaddingBottom(10).Row(fila =>
                    {
                        fila.RelativeItem().Column(cliente =>
                        {
                            cliente.Item().Text("Cliente").Bold().FontSize(9).FontColor(color);
                            cliente.Item().Text(factura.ClienteNombre).SemiBold();
                            if (!string.IsNullOrWhiteSpace(factura.ClienteNif))
                            {
                                cliente.Item().Text($"NIF: {factura.ClienteNif}");
                            }

                            foreach (var linea in ContenidoLegalFactura.DomicilioDestinatario(factura))
                            {
                                cliente.Item().Text(linea);
                            }
                        });

                        if (!string.IsNullOrWhiteSpace(factura.DireccionEnvio))
                        {
                            fila.ConstantItem(20);
                            fila.RelativeItem().Column(envio =>
                            {
                                envio.Item().Text("Enviar a").Bold().FontSize(9).FontColor(color);
                                envio.Item().Text(factura.DireccionEnvio);
                            });
                        }
                    });

                    // Rectificativa: su condición, la factura que rectifica y la causa (art. 15 del RD 1619/2012).
                    if (ContenidoLegalFactura.EsRectificativa(factura))
                    {
                        col.Item().PaddingBottom(10).Border(0.75f).BorderColor(color).Padding(6).Column(rect =>
                        {
                            rect.Item().Text(ContenidoLegalFactura.FacturaRectificada(factura)!).SemiBold();
                            if (!string.IsNullOrWhiteSpace(factura.MotivoRectificacion))
                            {
                                rect.Item().Text($"Motivo: {factura.MotivoRectificacion}");
                            }

                            rect.Item().Text(ContenidoLegalFactura.ModalidadRectificacion(factura)!).FontSize(8);
                        });
                    }

                    if (ContenidoLegalFactura.EsAnulada(factura) && !string.IsNullOrWhiteSpace(factura.MotivoAnulacion))
                    {
                        col.Item().PaddingBottom(10).Text($"Motivo de la anulación: {factura.MotivoAnulacion}").FontColor(Colors.Red.Darken2);
                    }

                    col.Item().Table(tabla =>
                    {
                        tabla.ColumnsDefinition(columnas =>
                        {
                            columnas.RelativeColumn(4);
                            columnas.RelativeColumn(1);
                            columnas.RelativeColumn(1);
                            if (hayDescuentos)
                            {
                                columnas.RelativeColumn(1);
                            }

                            columnas.RelativeColumn(1);
                            columnas.RelativeColumn(1);
                        });

                        tabla.Header(encabezado =>
                        {
                            static IContainer Celda(IContainer c, Color color) => c.BorderBottom(1.5f).BorderColor(color).PaddingBottom(3);
                            Celda(encabezado.Cell(), color).Text("Descripción").Bold().FontColor(color);
                            Celda(encabezado.Cell(), color).AlignRight().Text("Cantidad").Bold().FontColor(color);
                            Celda(encabezado.Cell(), color).AlignRight().Text("Precio").Bold().FontColor(color);
                            if (hayDescuentos)
                            {
                                Celda(encabezado.Cell(), color).AlignRight().Text("Dto.").Bold().FontColor(color);
                            }

                            Celda(encabezado.Cell(), color).AlignRight().Text(impuesto).Bold().FontColor(color);
                            Celda(encabezado.Cell(), color).AlignRight().Text("Base").Bold().FontColor(color);
                        });

                        string? albaran = null;
                        foreach (var linea in factura.Lineas)
                        {
                            // Lo entregado, debajo de su albarán; los cargos y el impuesto de los envases, que no son de ninguno, detrás de una raya.
                            if (linea.AlbaranNumero != albaran)
                            {
                                var titulo = tabla.Cell().ColumnSpan(hayDescuentos ? 6u : 5u);
                                if (linea.AlbaranNumero is null)
                                {
                                    titulo.PaddingVertical(4).LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten1);
                                }
                                else
                                {
                                    titulo.PaddingTop(5).PaddingBottom(1).Text($"Albarán {linea.AlbaranNumero}{(linea.AlbaranFecha is { } dia ? $" del {dia:dd/MM/yyyy}" : "")}").SemiBold().FontSize(9);
                                }

                                albaran = linea.AlbaranNumero;
                            }

                            PlantillaImpreso.EscribirDescripcion(tabla.Cell().PaddingVertical(2), linea.Descripcion, linea.ReferenciaCliente, linea.Kit, linea.Cantidad);
                            // Los kilos de plástico se declaran con tres decimales.
                            tabla.Cell().PaddingVertical(2).AlignRight().Text(linea.EsImpuestoPlastico ? linea.Cantidad.EnEspanol() : Redondeo.Formatear(linea.Cantidad));
                            tabla.Cell().PaddingVertical(2).AlignRight().Text(Redondeo.FormatearPrecio(linea.PrecioUnitario));
                            if (hayDescuentos)
                            {
                                tabla.Cell().PaddingVertical(2).AlignRight().Text(linea.PorcentajeDescuento != 0m ? ContenidoLegalFactura.Porcentaje(linea.PorcentajeDescuento) : string.Empty);
                            }

                            tabla.Cell().PaddingVertical(2).AlignRight().Text(ContenidoLegalFactura.Porcentaje(linea.PorcentajeIva));
                            tabla.Cell().PaddingVertical(2).AlignRight().Text(Redondeo.Formatear(linea.Base));
                        }
                    });

                    // Cuadro de impuestos (base y cuota de cada tipo, art. 6.2) a la izquierda; totales a la derecha.
                    col.Item().PaddingTop(15).Row(fila =>
                    {
                        fila.RelativeItem(3).Table(tabla =>
                        {
                            tabla.ColumnsDefinition(columnas =>
                            {
                                columnas.RelativeColumn(2);
                                columnas.RelativeColumn(1);
                                columnas.RelativeColumn(2);
                                if (hayRecargo)
                                {
                                    columnas.RelativeColumn(1);
                                    columnas.RelativeColumn(2);
                                }
                            });

                            tabla.Header(encabezado =>
                            {
                                static IContainer Celda(IContainer c) => c.BorderBottom(0.75f).BorderColor(Colors.Grey.Lighten1).PaddingBottom(2);
                                Celda(encabezado.Cell()).AlignRight().Text("Base").SemiBold().FontSize(9);
                                Celda(encabezado.Cell()).AlignRight().Text(mezcla ? "Tipo" : $"% {impuesto}").SemiBold().FontSize(9);
                                Celda(encabezado.Cell()).AlignRight().Text(mezcla ? "Cuota" : $"Cuota {impuesto}").SemiBold().FontSize(9);
                                if (hayRecargo)
                                {
                                    Celda(encabezado.Cell()).AlignRight().Text("% RE").SemiBold().FontSize(9);
                                    Celda(encabezado.Cell()).AlignRight().Text("Cuota RE").SemiBold().FontSize(9);
                                }
                            });

                            foreach (var tipo in cuadro)
                            {
                                tabla.Cell().AlignRight().Text(Redondeo.Formatear(tipo.Base)).FontSize(9);
                                tabla.Cell().AlignRight().Text(mezcla ? $"{(tipo.EsIgic ? "IGIC" : "IVA")} {ContenidoLegalFactura.Porcentaje(tipo.PorcentajeIva)}" : ContenidoLegalFactura.Porcentaje(tipo.PorcentajeIva)).FontSize(9);
                                tabla.Cell().AlignRight().Text(Redondeo.Formatear(tipo.CuotaIva)).FontSize(9);
                                if (hayRecargo)
                                {
                                    tabla.Cell().AlignRight().Text(tipo.CuotaRecargo != 0m ? ContenidoLegalFactura.Porcentaje(tipo.PorcentajeRecargo) : string.Empty).FontSize(9);
                                    tabla.Cell().AlignRight().Text(tipo.CuotaRecargo != 0m ? Redondeo.Formatear(tipo.CuotaRecargo) : string.Empty).FontSize(9);
                                }
                            }
                        });

                        fila.ConstantItem(24);
                        fila.RelativeItem(2).AlignRight().Column(totales =>
                        {
                            totales.Item().AlignRight().Text($"Base imponible: {Redondeo.Formatear(factura.BaseImponible)} €");
                            totales.Item().AlignRight().Text($"{impuesto}: {Redondeo.Formatear(factura.CuotaIva)} €");
                            if (factura.RecargoTotal != 0m)
                            {
                                totales.Item().AlignRight().Text($"Recargo de equivalencia: {Redondeo.Formatear(factura.RecargoTotal)} €");
                            }

                            if (factura.RetencionIrpf != 0m)
                            {
                                totales.Item().AlignRight().Text($"Retención IRPF ({ContenidoLegalFactura.Porcentaje(factura.PorcentajeIrpf)}): -{Redondeo.Formatear(factura.RetencionIrpf)} €");
                            }

                            totales.Item().AlignRight().Text($"TOTAL: {Redondeo.Formatear(factura.Total)} €").Bold().FontSize(13).FontColor(color);
                        });
                    });

                    // Plazos de cobro cuando son varios: fecha e importe de cada vencimiento (la cabecera dice el último).
                    if (factura.Vencimientos is { Count: > 1 } plazos)
                    {
                        col.Item().PaddingTop(12).Column(venc =>
                        {
                            venc.Item().Text("Vencimientos").Bold().FontSize(9);
                            foreach (var plazo in plazos)
                            {
                                venc.Item().Text($"{plazo.Numero}. {plazo.Fecha:dd/MM/yyyy}: {Redondeo.Formatear(plazo.Importe)} €").FontSize(9);
                            }
                        });
                    }

                    // Observaciones de la factura (notas visibles para el cliente).
                    if (!string.IsNullOrWhiteSpace(factura.Observaciones))
                    {
                        col.Item().PaddingTop(12).Column(obs =>
                        {
                            obs.Item().Text("Observaciones").Bold().FontSize(9);
                            obs.Item().Text(factura.Observaciones).FontSize(9);
                        });
                    }

                    // Mención fiscal obligatoria (exención, inversión del sujeto pasivo, no sujeto,
                    // operación intracomunitaria, etc.) cuando alguna línea la requiere.
                    if (!string.IsNullOrWhiteSpace(factura.MencionFiscal))
                    {
                        col.Item().PaddingTop(12).BorderTop(0.75f).BorderColor(Colors.Grey.Lighten1).PaddingTop(6)
                            .Text(factura.MencionFiscal).FontSize(8).Italic();
                    }

                    // Lo que la ley del impuesto sobre los envases de plástico manda decir (art. 82.9).
                    if (!string.IsNullOrWhiteSpace(factura.MencionPlastico))
                    {
                        col.Item().PaddingTop(string.IsNullOrWhiteSpace(factura.MencionFiscal) ? 12 : 4).Text(factura.MencionPlastico).FontSize(8).Italic();
                    }

                    var qr = GenerarQr(factura, emisor);
                    if (qr is not null)
                    {
                        col.Item().PaddingTop(20).Row(fila =>
                        {
                            fila.ConstantItem(90).Image(qr);
                            fila.RelativeItem().PaddingLeft(12).AlignBottom().Column(vf =>
                            {
                                // La leyenda solo la lleva un sistema VERI*FACTU (art. 20 de la Orden HAC/1177/2024).
                                if (emisor.ModalidadFacturacion == ModalidadFacturacion.Verifactu)
                                {
                                    vf.Item().Text("Factura verificable en la sede electrónica de la AEAT").FontSize(8).FontColor(Colors.Grey.Darken1);
                                    vf.Item().Text("VERI*FACTU").Bold().FontSize(9);
                                }

                                vf.Item().Text($"Huella: {factura.Huella![..16]}…").FontSize(7).FontColor(Colors.Grey.Medium);
                            });
                        });
                    }
                });

                pagina.Footer().AlignCenter().Text(texto => PlantillaImpreso.EscribirPie(texto, emisor));
            });
        });
    }

    /// <summary>Genera el PDF de un ticket (factura simplificada) en formato rollo de 80 mm.</summary>
    private static Document Ticket(FacturaDto factura, EmpresaDto emisor)
    {
        var impuesto = ContenidoLegalFactura.NombreImpuesto(factura);
        return Document.Create(contenedor =>
        {
            contenedor.Page(pagina =>
            {
                pagina.ContinuousSize(72, Unit.Millimetre);
                pagina.Margin(6, Unit.Millimetre);
                // Todo el texto del ticket en NEGRO: el gris no imprime bien en impresora térmica.
                pagina.DefaultTextStyle(x => PlantillaImpreso.Legible(x).FontSize(8).FontFamily(Fonts.Calibri).FontColor(Colors.Black));

                pagina.Content().Column(col =>
                {
                    col.Spacing(2);

                    // Emblema: el logo de la empresa si lo hay; si no, la cesta por defecto.
                    var emblema = emisor.LogoPng is { Length: > 0 } ? emisor.LogoPng : EmblemaTicket.Cesta;
                    col.Item().AlignCenter().Height(38).Image(emblema).FitHeight();

                    // Nombre completo, en una sola tipografía/tamaño, en negrita.
                    col.Item().AlignCenter().PaddingTop(2).Text(emisor.RazonSocial).Bold().FontSize(13);
                    var dirTicket = PlantillaImpreso.LineaDireccion(emisor);
                    var cabecera = dirTicket is not null ? $"NIF {emisor.Nif} · {dirTicket}" : $"NIF {emisor.Nif}";
                    col.Item().AlignCenter().Text(cabecera).FontSize(7);
                    var contactoTicket = PlantillaImpreso.LineaContacto(emisor);
                    if (contactoTicket is not null) col.Item().AlignCenter().Text(contactoTicket).FontSize(7);
                    col.Item().PaddingVertical(3).LineHorizontal(0.5f).LineColor(Colors.Black);

                    col.Item().AlignCenter().Text($"Ticket {factura.NumeroCompleto} · {factura.FechaEmision:dd/MM/yyyy}").FontSize(8);
                    if (factura.ClienteId is not null)
                    {
                        col.Item().AlignCenter().Text(string.IsNullOrWhiteSpace(factura.ClienteNif) ? factura.ClienteNombre : $"{factura.ClienteNombre} · NIF {factura.ClienteNif}").FontSize(7);
                    }

                    col.Item().PaddingVertical(3).LineHorizontal(0.5f).LineColor(Colors.Black);

                    foreach (var linea in factura.Lineas)
                    {
                        // Nombre + importe final (negrita) y, debajo, cantidad × precio con IVA y el % de IVA.
                        var precioFinalUnidad = linea.PrecioUnitario * (1 + (linea.PorcentajeIva / 100m));
                        var descuento = linea.PorcentajeDescuento != 0m ? $" · dto. {ContenidoLegalFactura.Porcentaje(linea.PorcentajeDescuento)}" : string.Empty;
                        col.Item().Row(fila =>
                        {
                            fila.RelativeItem().Text(linea.Descripcion).Bold();
                            fila.ConstantItem(70).AlignRight().Text($"{Redondeo.Formatear(linea.Base + linea.CuotaIva)} €").Bold();
                        });
                        col.Item().Row(fila =>
                        {
                            fila.RelativeItem().Text($"{Redondeo.Formatear(linea.Cantidad)} × {Redondeo.Formatear(precioFinalUnidad)} €{descuento}").FontSize(7);
                            fila.ConstantItem(70).AlignRight().Text($"{Impuesto.NombreDe([linea.CodigoIva])} {ContenidoLegalFactura.Porcentaje(linea.PorcentajeIva)}").FontSize(7);
                        });
                        if (PlantillaImpreso.SuReferencia(linea.ReferenciaCliente) is { } suya)
                        {
                            col.Item().Text(suya).FontSize(7);
                        }

                        foreach (var componente in PlantillaImpreso.Desglose(linea.Kit, linea.Cantidad))
                        {
                            col.Item().PaddingLeft(6).Text(componente).FontSize(7);
                        }
                    }

                    col.Item().PaddingVertical(3).LineHorizontal(0.5f).LineColor(Colors.Black);

                    col.Item().Row(f => { f.RelativeItem().Text("Base imponible").FontSize(7); f.ConstantItem(70).AlignRight().Text($"{Redondeo.Formatear(factura.BaseImponible)} €").FontSize(7); });
                    col.Item().Row(f => { f.RelativeItem().Text($"Cuota {impuesto}").FontSize(7); f.ConstantItem(70).AlignRight().Text($"{Redondeo.Formatear(factura.CuotaIva)} €").FontSize(7); });
                    if (factura.RecargoTotal > 0m)
                    {
                        col.Item().Row(f => { f.RelativeItem().Text("Recargo de equivalencia").FontSize(7); f.ConstantItem(70).AlignRight().Text($"{Redondeo.Formatear(factura.RecargoTotal)} €").FontSize(7); });
                    }

                    col.Item().PaddingTop(3).BorderTop(1.4f).BorderColor(Colors.Black).PaddingTop(3).Row(f =>
                    {
                        f.RelativeItem().Text("TOTAL").Bold().FontSize(13);
                        f.ConstantItem(80).AlignRight().Text($"{Redondeo.Formatear(factura.Total)} €").Bold().FontSize(13);
                    });
                    col.Item().AlignCenter().Text($"{impuesto} incluido{(impuesto == "Impuestos" ? "s" : string.Empty)}").FontSize(7);

                    if (!string.IsNullOrWhiteSpace(factura.MencionFiscal))
                    {
                        col.Item().PaddingTop(3).AlignCenter().Text(factura.MencionFiscal).FontSize(7).Italic();
                    }

                    if (!string.IsNullOrWhiteSpace(factura.MencionPlastico))
                    {
                        col.Item().PaddingTop(3).AlignCenter().Text(factura.MencionPlastico).FontSize(7).Italic();
                    }

                    // QR de cotejo (no en el SII) y, solo en VERI*FACTU, la leyenda; 30 mm, el mínimo que fija la Orden.
                    var qrTicket = GenerarQr(factura, emisor);
                    if (qrTicket is not null)
                    {
                        col.Item().PaddingTop(6).AlignCenter().Width(30, Unit.Millimetre).Image(qrTicket);
                        if (emisor.ModalidadFacturacion == ModalidadFacturacion.Verifactu)
                        {
                            col.Item().AlignCenter().Text("Factura verificable en la sede electrónica de la AEAT").FontSize(7);
                            col.Item().AlignCenter().Text("VERI*FACTU").Bold().FontSize(8);
                        }
                    }

                    col.Item().PaddingVertical(4).LineHorizontal(0.5f).LineColor(Colors.Black);
                    col.Item().AlignCenter().Text(string.IsNullOrWhiteSpace(emisor.TextoPie) ? "Gracias por su compra" : emisor.TextoPie).Bold().FontSize(11);
                    col.Item().AlignCenter().PaddingTop(4).Text("Emitido con Core Evolution · Map Technology").FontSize(7);
                });
            });
        });
    }
}
