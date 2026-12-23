using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera el PDF de un albarán de venta con QuestPDF: lo entregado con sus lotes y el transporte. Sin importes o, si se pide valorado, con los
/// precios y los totales con IVA. No es una factura.
/// </summary>
internal sealed class GeneradorPdfAlbaranVentaQuestPdf : IGeneradorPdfAlbaranVenta
{
    public byte[] Generar(IReadOnlyList<AlbaranImpreso> albaranes, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(albaranes);
        ArgumentNullException.ThrowIfNull(emisor);
        return albaranes.Count == 1
            ? Documento(albaranes[0], emisor).GeneratePdf()
            : Document.Merge(albaranes.Select(a => Documento(a, emisor))).UseOriginalPageNumbers().GeneratePdf();
    }

    private static Document Documento(AlbaranImpreso impreso, EmpresaDto emisor)
    {
        var (albaran, cliente, valorado) = impreso;
        var hayDescuentos = valorado && albaran.Lineas.Any(l => l.PorcentajeDescuento != 0m);
        var porcentajes = albaran.Totales?.Desglose.GroupBy(d => d.CodigoIva, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Porcentaje, StringComparer.OrdinalIgnoreCase) ?? [];
        var impuesto = albaran.Lineas.Any(l => Impuesto.EsIgic(l.CodigoIva)) ? "IGIC" : "IVA";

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
                    fila.ConstantItem(200).AlignRight().Column(col =>
                    {
                        col.Item().AlignRight().Text("ALBARÁN").Bold().FontSize(16).FontColor(color);
                        if (albaran.Estado == nameof(EstadoAlbaranVenta.Anulado))
                        {
                            col.Item().AlignRight().Text("ANULADO").Bold().FontSize(12).FontColor(Colors.Red.Darken2);
                        }

                        col.Item().AlignRight().Text(albaran.NumeroCompleto).SemiBold();
                        col.Item().AlignRight().Text($"Fecha: {albaran.Fecha:dd/MM/yyyy}");
                        if (albaran.Pedidos.Count > 0)
                        {
                            col.Item().AlignRight().Text($"{(albaran.Pedidos.Count == 1 ? "Pedido" : "Pedidos")}: {string.Join(", ", albaran.Pedidos.Select(p => p.Numero))}");
                        }

                        if (!string.IsNullOrWhiteSpace(albaran.Referencia))
                        {
                            col.Item().AlignRight().Text($"Ref.: {albaran.Referencia}");
                        }

                        if (!string.IsNullOrWhiteSpace(albaran.ComercialNombre))
                        {
                            col.Item().AlignRight().Text($"Comercial: {albaran.ComercialNombre}");
                        }
                    });
                });

                pagina.Content().PaddingVertical(15).Column(col =>
                {
                    col.Item().PaddingBottom(10).Row(fila =>
                    {
                        fila.RelativeItem().Column(datos =>
                        {
                            datos.Item().Text("Cliente").Bold().FontSize(9).FontColor(color);
                            datos.Item().Text(cliente.Nombre).SemiBold();
                            if (!string.IsNullOrWhiteSpace(cliente.Nif))
                            {
                                datos.Item().Text($"NIF: {cliente.Nif}");
                            }

                            foreach (var linea in cliente.Domicilio)
                            {
                                datos.Item().Text(linea);
                            }
                        });

                        if (!string.IsNullOrWhiteSpace(albaran.DireccionEnvio))
                        {
                            fila.ConstantItem(20);
                            fila.RelativeItem().Column(envio =>
                            {
                                envio.Item().Text("Enviar a").Bold().FontSize(9).FontColor(color);
                                envio.Item().Text(albaran.DireccionEnvio);
                            });
                        }
                    });

                    var transporte = DatosTransporte(albaran);
                    if (transporte.Count > 0)
                    {
                        col.Item().PaddingBottom(10).Column(bloque =>
                        {
                            bloque.Item().Text("Transporte").Bold().FontSize(9).FontColor(color);
                            bloque.Item().Text(texto =>
                            {
                                for (var i = 0; i < transporte.Count; i++)
                                {
                                    texto.Span($"{(i == 0 ? "" : " · ")}{transporte[i].Etiqueta}: ").SemiBold();
                                    texto.Span(transporte[i].Valor);
                                }
                            });
                        });
                    }

                    col.Item().Table(tabla =>
                    {
                        tabla.ColumnsDefinition(columnas =>
                        {
                            columnas.RelativeColumn(valorado ? 4 : 5);
                            columnas.RelativeColumn(1);
                            if (valorado)
                            {
                                columnas.RelativeColumn(1);
                                if (hayDescuentos)
                                {
                                    columnas.RelativeColumn(1);
                                }

                                columnas.RelativeColumn(1);
                                columnas.RelativeColumn(1);
                            }
                        });

                        tabla.Header(encabezado =>
                        {
                            IContainer Celda() => encabezado.Cell().BorderBottom(1.5f).BorderColor(color).PaddingBottom(3);
                            void Cifra(string titulo) => Celda().AlignRight().Text(titulo).Bold().FontColor(color);
                            Celda().Text("Descripción").Bold().FontColor(color);
                            Cifra("Cantidad");
                            if (valorado)
                            {
                                Cifra("Precio");
                                if (hayDescuentos)
                                {
                                    Cifra("Dto.");
                                }

                                Cifra(impuesto);
                                Cifra("Base");
                            }
                        });

                        // Con lo de varios pedidos, lo de cada uno debajo de su número.
                        var pedidos = albaran.Pedidos.ToDictionary(p => p.Id);
                        var porPedidos = pedidos.Count > 1;
                        Guid? anterior = null;
                        foreach (var linea in porPedidos ? albaran.Lineas.GroupBy(l => l.PedidoId).SelectMany(g => g) : albaran.Lineas)
                        {
                            if (porPedidos && linea.PedidoId != anterior)
                            {
                                var titulo = tabla.Cell().ColumnSpan(!valorado ? 2u : hayDescuentos ? 6u : 5u);
                                if (linea.PedidoId is { } id && pedidos.TryGetValue(id, out var suyo))
                                {
                                    titulo.PaddingTop(5).PaddingBottom(1).Text(PlantillaImpreso.SuReferencia(suyo.Referencia) is { } suya ? $"Pedido {suyo.Numero} · {suya}" : $"Pedido {suyo.Numero}").SemiBold().FontSize(9);
                                }
                                else
                                {
                                    titulo.PaddingVertical(4).LineHorizontal(0.5f).LineColor(Colors.Grey.Lighten1);
                                }

                                anterior = linea.PedidoId;
                            }

                            void Cifra(string valor) => tabla.Cell().PaddingVertical(2).AlignRight().Text(valor);
                            tabla.Cell().PaddingVertical(2).Column(celda =>
                            {
                                PlantillaImpreso.EscribirDescripcion(celda.Item(), linea.Descripcion, linea.ReferenciaCliente, linea.Kit, linea.Cantidad);
                                foreach (var lote in linea.Lotes)
                                {
                                    celda.Item().Text($"Lote {lote.Lote}: {lote.Cantidad.EnEspanol()}").FontSize(8).FontColor(Colors.Grey.Darken2);
                                }
                            });
                            Cifra(linea.Cantidad.EnEspanol());
                            if (valorado)
                            {
                                var conPrecio = linea.PrecioUnitario is not null;
                                Cifra(linea.PrecioUnitario is { } precio ? Redondeo.FormatearPrecio(precio) : "Por fijar");
                                if (hayDescuentos)
                                {
                                    Cifra(linea.PorcentajeDescuento != 0m ? ContenidoLegalFactura.Porcentaje(linea.PorcentajeDescuento) : string.Empty);
                                }

                                Cifra(conPrecio && porcentajes.TryGetValue(linea.CodigoIva, out var iva) ? ContenidoLegalFactura.Porcentaje(iva) : string.Empty);
                                Cifra(conPrecio ? Redondeo.Formatear(linea.Base) : string.Empty);
                            }
                        }
                    });

                    if (valorado && albaran.Totales is { } totales)
                    {
                        col.Item().PaddingTop(15).AlignRight().Column(suma =>
                        {
                            void Linea(string etiqueta, decimal importe) => suma.Item().AlignRight().Text($"{etiqueta}: {Redondeo.Formatear(importe)} €");
                            Linea("Base imponible", totales.Base);
                            Linea(impuesto, totales.Iva);
                            if (totales.Recargo != 0m)
                            {
                                Linea("Recargo de equivalencia", totales.Recargo);
                            }

                            suma.Item().AlignRight().Text($"TOTAL: {Redondeo.Formatear(totales.Total)} €").Bold().FontSize(13).FontColor(color);
                        });
                    }

                    if (!string.IsNullOrWhiteSpace(albaran.Observaciones))
                    {
                        col.Item().PaddingTop(12).Column(obs =>
                        {
                            obs.Item().Text("Observaciones").Bold().FontSize(9);
                            obs.Item().Text(albaran.Observaciones).FontSize(9);
                        });
                    }

                    if (!string.IsNullOrWhiteSpace(albaran.MencionPlastico))
                    {
                        col.Item().PaddingTop(12).Text(albaran.MencionPlastico).FontSize(8).Italic();
                    }

                    col.Item().PaddingTop(28).Row(firma =>
                    {
                        firma.RelativeItem().Text("Recibí conforme:").FontColor(Colors.Grey.Darken1);
                        firma.ConstantItem(200).BorderBottom(1).BorderColor(Colors.Grey.Medium).Height(24);
                    });

                    col.Item().PaddingTop(16).Text("Albarán de entrega de mercancía. No tiene carácter de factura.")
                        .FontSize(8).FontColor(Colors.Grey.Darken1);
                });

                pagina.Footer().AlignCenter().Text(texto => PlantillaImpreso.EscribirPie(texto, emisor));
            });
        });
    }

    /// <summary>Pares (etiqueta, valor) del bloque de transporte, solo con los campos informados.</summary>
    private static List<(string Etiqueta, string Valor)> DatosTransporte(AlbaranVentaDto a)
    {
        var datos = new List<(string, string)>();
        void Dato(string etiqueta, string? valor)
        {
            if (!string.IsNullOrWhiteSpace(valor))
            {
                datos.Add((etiqueta, valor));
            }
        }

        static string? Dia(DateOnly? fecha) => fecha?.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture);
        Dato("Almacén de salida", a.AlmacenNombre);
        Dato("Transportista", a.TransportistaNombre);
        Dato("Matrícula", a.Matricula);
        Dato("Conductor", a.Conductor);
        Dato("Salida", Dia(a.FechaSalida));
        Dato("Llegada", Dia(a.FechaLlegada));
        Dato("Bultos", a.Bultos?.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Dato("Peso", a.PesoKg is { } peso ? $"{peso.EnEspanol()} kg" : null);
        Dato("Incoterm", a.Incoterm);
        Dato("Portes", a.Portes switch
        {
            PortesFactura.Pagados => "pagados",
            PortesFactura.Debidos => "debidos",
            _ => null,
        });
        return datos;
    }
}
