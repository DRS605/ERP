using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera el impreso de una liquidación de comisiones con QuestPDF: el comercial, el periodo y cómo gana la comisión,
/// y por cada factura su base, su comisión, la parte ganada, lo liquidado antes y lo que liquida; con la factura del
/// agente (base, IVA, IRPF y total) si se registró.
/// </summary>
internal sealed class GeneradorPdfLiquidacionComisionesQuestPdf : IGeneradorPdfLiquidacionComisiones
{
    public byte[] Generar(LiquidacionComisionesDto liquidacion, ComercialImpresoDto comercial, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(liquidacion);
        ArgumentNullException.ThrowIfNull(comercial);
        ArgumentNullException.ThrowIfNull(emisor);

        var l = liquidacion;
        var color = PlantillaImpreso.ColorMarca(emisor);
        var alCobrar = l.Devengo == LiquidacionComisionesDto.DevengoAlCobrar;
        var anulada = l.Estado == "Anulada";
        var documento = Document.Create(contenedor =>
        {
            contenedor.Page(pagina =>
            {
                pagina.Size(PageSizes.A4);
                pagina.Margin(40);
                pagina.DefaultTextStyle(x => PlantillaImpreso.Legible(x).FontSize(10));

                pagina.Header().Row(fila =>
                {
                    fila.RelativeItem().Column(col => PlantillaImpreso.EscribirEmisor(col, emisor, color));
                    fila.ConstantItem(230).AlignRight().Column(col =>
                    {
                        col.Item().AlignRight().Text("LIQUIDACIÓN DE COMISIONES").Bold().FontSize(14).FontColor(color);
                        col.Item().AlignRight().Text(l.Numero);
                        col.Item().AlignRight().Text($"Fecha: {l.Fecha:dd/MM/yyyy}");
                        col.Item().AlignRight().Text($"Periodo: {l.Desde:dd/MM/yyyy} a {l.Hasta:dd/MM/yyyy}");
                        if (anulada)
                        {
                            col.Item().AlignRight().Text("ANULADA").Bold().FontColor(Colors.Red.Darken2);
                        }
                    });
                });

                pagina.Content().PaddingVertical(12).Column(col =>
                {
                    col.Spacing(10);

                    col.Item().Row(fila =>
                    {
                        fila.RelativeItem().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(c =>
                        {
                            c.Item().Text(l.Agente ? "Agente comercial" : "Comercial").Bold().FontColor(color);
                            c.Item().Text(string.IsNullOrWhiteSpace(l.ComercialCodigo) ? comercial.Nombre : $"{comercial.Nombre} ({l.ComercialCodigo})");
                            if (!string.IsNullOrWhiteSpace(comercial.Nif))
                            {
                                c.Item().Text($"NIF: {comercial.Nif}");
                            }

                            if (!string.IsNullOrWhiteSpace(comercial.Domicilio))
                            {
                                c.Item().Text(comercial.Domicilio!);
                            }

                            if (!string.IsNullOrWhiteSpace(comercial.Email))
                            {
                                c.Item().Text(comercial.Email!).FontColor(Colors.Grey.Darken1);
                            }
                        });
                        fila.ConstantItem(12);
                        fila.RelativeItem().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(c =>
                        {
                            c.Item().Text("Cómo se calcula").Bold().FontColor(color);
                            c.Item().Text(alCobrar
                                ? "La comisión se gana al cobrar: de cada factura emitida hasta el fin del periodo, la parte cobrada hasta ese día."
                                : "La comisión se gana al facturar: las facturas emitidas en el periodo, con toda su comisión.");
                            c.Item().PaddingTop(2).Text("Se descuenta lo ya liquidado en liquidaciones anteriores; una factura anulada o rectificada después de liquidarse resta su comisión.")
                                .FontSize(8).FontColor(Colors.Grey.Darken1);
                        });
                    });

                    col.Item().Table(tabla =>
                    {
                        tabla.ColumnsDefinition(cols =>
                        {
                            cols.ConstantColumn(78);
                            cols.ConstantColumn(56);
                            cols.RelativeColumn();
                            cols.ConstantColumn(62);
                            cols.ConstantColumn(56);
                            if (alCobrar)
                            {
                                cols.ConstantColumn(44);
                            }

                            cols.ConstantColumn(54);
                            cols.ConstantColumn(58);
                        });

                        tabla.Header(h =>
                        {
                            void Cab(string texto, bool derecha = false)
                            {
                                var celda = h.Cell().BorderBottom(1).BorderColor(color).Padding(3);
                                (derecha ? celda.AlignRight() : celda).Text(texto).Bold().FontSize(8);
                            }

                            Cab("Factura");
                            Cab("Fecha");
                            Cab("Cliente");
                            Cab("Base", true);
                            Cab("Comisión", true);
                            if (alCobrar)
                            {
                                Cab("% cobr.", true);
                            }

                            Cab("Ya liq.", true);
                            Cab("Liquida", true);
                        });

                        foreach (var x in l.Lineas)
                        {
                            IContainer Celda() => tabla.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(3);
                            Celda().Text(x.Factura).FontSize(8);
                            Celda().Text($"{x.Fecha:dd/MM/yyyy}").FontSize(8);
                            Celda().Text(x.Cliente ?? "—").FontSize(8);
                            Celda().AlignRight().Text(Redondeo.Formatear(x.BaseVenta)).FontSize(8);
                            Celda().AlignRight().Text(Redondeo.Formatear(x.Comision)).FontSize(8);
                            if (alCobrar)
                            {
                                Celda().AlignRight().Text($"{Redondeo.Formatear(x.PorcentajeDevengado)} %").FontSize(8);
                            }

                            Celda().AlignRight().Text(x.YaLiquidado == 0m ? "—" : Redondeo.Formatear(x.YaLiquidado)).FontSize(8);
                            Celda().AlignRight().Text(Redondeo.Formatear(x.Importe)).FontSize(8).SemiBold();
                        }
                    });

                    col.Item().AlignRight().Column(t =>
                    {
                        t.Item().AlignRight().Text($"Facturas: {l.NumFacturas} · Base de venta: {Redondeo.Formatear(l.BaseVenta)} €");
                        t.Item().AlignRight().Text(l.Importe >= 0m
                                ? $"IMPORTE A LIQUIDAR: {Redondeo.Formatear(l.Importe)} €"
                                : $"A FAVOR DE LA EMPRESA: {Redondeo.Formatear(-l.Importe)} €")
                            .Bold().FontSize(13).FontColor(color);
                    });

                    if (l.FacturaAgente is { } fa)
                    {
                        col.Item().Border(1).BorderColor(Colors.Grey.Lighten2).Padding(8).Column(c =>
                        {
                            c.Item().Text("Factura del agente").Bold().FontColor(color);
                            c.Item().Text($"Nº {fa.Numero ?? "—"} · {fa.Fecha:dd/MM/yyyy}{(fa.Estado == "Anulado" ? " · ANULADA" : string.Empty)}");
                            c.Item().Text($"Base: {Redondeo.Formatear(fa.BaseImponible)} € · {Impuesto.NombreDe([fa.CodigoIva])} ({fa.CodigoIva}): {Redondeo.Formatear(fa.CuotaIva)} €"
                                + (fa.RetencionIrpf != 0m ? $" · Retención IRPF ({Redondeo.Formatear(fa.PorcentajeIrpf)} %): -{Redondeo.Formatear(fa.RetencionIrpf)} €" : string.Empty));
                            c.Item().Text($"Total a pagar: {Redondeo.Formatear(fa.Total)} €").SemiBold();
                        });
                    }

                    if (!string.IsNullOrWhiteSpace(l.Observaciones))
                    {
                        col.Item().Column(c =>
                        {
                            c.Item().Text("Observaciones").Bold();
                            c.Item().Text(l.Observaciones!);
                        });
                    }

                    if (anulada && !string.IsNullOrWhiteSpace(l.MotivoAnulacion))
                    {
                        col.Item().Text($"Anulada: {l.MotivoAnulacion}").FontColor(Colors.Red.Darken2);
                    }

                    col.Item().PaddingTop(20).Row(fila =>
                    {
                        fila.RelativeItem().Column(c => { c.Item().Text("Por la empresa").FontColor(Colors.Grey.Darken1); c.Item().PaddingTop(28).LineHorizontal(1).LineColor(Colors.Grey.Lighten1); });
                        fila.ConstantItem(24);
                        fila.RelativeItem().Column(c => { c.Item().Text("Conforme, el comercial").FontColor(Colors.Grey.Darken1); c.Item().PaddingTop(28).LineHorizontal(1).LineColor(Colors.Grey.Lighten1); });
                    });
                });

                pagina.Footer().AlignCenter().Text(txt => PlantillaImpreso.EscribirPie(txt, emisor));
            });
        });

        return documento.GeneratePdf();
    }
}
