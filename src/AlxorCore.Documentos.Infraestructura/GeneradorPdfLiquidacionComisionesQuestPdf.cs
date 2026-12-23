using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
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
                PlantillaImpreso.Hoja(pagina);
                pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, emisor, color, new TituloImpreso("Liquidación de comisiones", l.Numero, $"{l.Fecha:dd/MM/yyyy}")
                {
                    Anulado = anulada ? "Anulada" : null,
                    Notas = [$"Periodo: {l.Desde:dd/MM/yyyy} a {l.Hasta:dd/MM/yyyy}"],
                }));

                pagina.Content().PaddingTop(16).Column(col =>
                {
                    col.Spacing(14);

                    col.Item().Row(fila =>
                    {
                        fila.RelativeItem().Element(c => PlantillaImpreso.EscribirParte(c, l.Agente ? "Agente comercial" : "Comercial",
                            string.IsNullOrWhiteSpace(l.ComercialCodigo) ? comercial.Nombre : $"{comercial.Nombre} ({l.ComercialCodigo})",
                            [string.IsNullOrWhiteSpace(comercial.Nif) ? null : $"NIF {comercial.Nif}", comercial.Domicilio, comercial.Email]));
                        fila.ConstantItem(20);
                        fila.RelativeItem().Element(c => PlantillaImpreso.EscribirParte(c, "Cómo se calcula", null,
                        [
                            alCobrar
                                ? "La comisión se gana al cobrar: de cada factura emitida hasta el fin del periodo, la parte cobrada hasta ese día."
                                : "La comisión se gana al facturar: las facturas emitidas en el periodo, con toda su comisión.",
                            "Se descuenta lo ya liquidado en liquidaciones anteriores; una factura anulada o rectificada después de liquidarse resta su comisión.",
                        ]));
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
                                var celda = PlantillaImpreso.CeldaTitulo(h.Cell(), 3);
                                (derecha ? celda.AlignRight() : celda).Text(texto).FontSize(8);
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
                            IContainer Celda() => PlantillaImpreso.Celda(tabla.Cell(), 3);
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

                    // Sin importes que sumar: cuántas facturas entran y de cuánta venta, y lo que se paga.
                    col.Item().ShowEntire().Row(fila =>
                    {
                        fila.RelativeItem().Text($"Facturas: {l.NumFacturas} · Base de venta: {Redondeo.Formatear(l.BaseVenta)} €");
                        fila.ConstantItem(26);
                        fila.RelativeItem().Element(c => PlantillaImpreso.EscribirTotales(c, color, [], l.Importe >= 0m ? "Importe a liquidar" : "A favor de la empresa", Math.Abs(l.Importe)));
                    });

                    if (l.FacturaAgente is { } fa)
                    {
                        PlantillaImpreso.EscribirDatos(col, color,
                        [
                            ("Factura del agente", $"{fa.Numero ?? "—"}{(fa.Estado == "Anulado" ? " · Anulada" : string.Empty)}"),
                            ("Fecha", PlantillaImpreso.Dia(fa.Fecha)),
                            ("Base", $"{Redondeo.Formatear(fa.BaseImponible)} €"),
                            ($"{Impuesto.NombreDe([fa.CodigoIva])} ({fa.CodigoIva})", $"{Redondeo.Formatear(fa.CuotaIva)} €"),
                            ($"Retención IRPF ({Redondeo.Formatear(fa.PorcentajeIrpf)} %)", fa.RetencionIrpf != 0m ? $"-{Redondeo.Formatear(fa.RetencionIrpf)} €" : null),
                            ("Total a pagar", $"{Redondeo.Formatear(fa.Total)} €"),
                        ]);
                    }

                    PlantillaImpreso.EscribirNota(col, "Observaciones", l.Observaciones);

                    if (anulada && !string.IsNullOrWhiteSpace(l.MotivoAnulacion))
                    {
                        col.Item().Text($"Anulada: {l.MotivoAnulacion}").FontColor(PlantillaImpreso.Rojo);
                    }

                    col.Item().PaddingTop(20).Row(fila =>
                    {
                        fila.RelativeItem().Element(c => PlantillaImpreso.EscribirFirma(c, "Por la empresa"));
                        fila.ConstantItem(24);
                        fila.RelativeItem().Element(c => PlantillaImpreso.EscribirFirma(c, "Conforme, el comercial"));
                    });
                });

                pagina.Footer().Element(c => PlantillaImpreso.EscribirPie(c, emisor));
            });
        });

        return documento.GeneratePdf();
    }
}
