using System.Globalization;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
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
        var (albaran, cliente, valorado, facturarA, _) = impreso;
        var t = TextosImpreso.De(impreso.Idioma);
        var color = PlantillaImpreso.ColorMarca(emisor);
        var hayDescuentos = valorado && albaran.Lineas.Any(l => l.PorcentajeDescuento != 0m);
        var porcentajes = albaran.Totales?.Desglose.GroupBy(d => d.CodigoIva, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Porcentaje, StringComparer.OrdinalIgnoreCase) ?? [];
        var impuesto = t[albaran.Lineas.Any(l => Impuesto.EsIgic(l.CodigoIva)) ? "IGIC" : "IVA"];

        return Document.Create(contenedor => contenedor.Page(pagina =>
        {
            PlantillaImpreso.Hoja(pagina);
            pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, emisor, color, new TituloImpreso(t["Albarán"], albaran.NumeroCompleto, t.Dia(albaran.Fecha))
            {
                Anulado = albaran.Estado == nameof(EstadoAlbaranVenta.Anulado) ? t["Anulado"] : null,
            }, textos: t));

            pagina.Content().PaddingTop(16).Column(col =>
            {
                col.Spacing(14);
                PlantillaImpreso.EscribirCliente(col, t, cliente, albaran.DireccionEnvio, facturarA);
                PlantillaImpreso.EscribirDatos(col, color, Datos(t, albaran, valorado));

                // Con lo de varios pedidos, lo de cada uno debajo de su número.
                var pedidos = albaran.Pedidos.ToDictionary(p => p.Id);
                string? Pedido(Guid? id) => pedidos.Count > 1 && id is { } suyo && pedidos.TryGetValue(suyo, out var p)
                    ? string.Join(" · ", new[] { t.Con("Pedido {0}", p.Numero), PlantillaImpreso.SuReferencia(t, p.Referencia) }.OfType<string>())
                    : null;
                LineasImpreso.Escribir(col.Item(), t,
                    !valorado
                        ? [new(t["Cantidad"], 90)]
                        :
                        [
                            new(t["Cantidad"], 60), new(t["Precio"], 70), .. hayDescuentos ? [new ColumnaImpresa(t["Dto."], 44)] : Array.Empty<ColumnaImpresa>(), new(impuesto, 46), new(t["Base"], 72),
                        ],
                    (pedidos.Count > 1 ? albaran.Lineas.GroupBy(l => l.PedidoId).SelectMany(g => g) : albaran.Lineas).Select(l => new LineaImpresa(
                        c => Descripcion(c, t, l),
                        !valorado
                            ? [t.Cantidad(l.Cantidad)]
                            :
                            [
                                t.Cantidad(l.Cantidad),
                                l.PrecioUnitario is { } precio ? t.Precio(precio) : t["Por fijar"],
                                .. hayDescuentos ? [PlantillaImpreso.Descuento(t, l.PorcentajeDescuento)] : Array.Empty<string>(),
                                l.PrecioUnitario is not null && porcentajes.TryGetValue(l.CodigoIva, out var iva) ? t.Porcentaje(iva) : string.Empty,
                                l.PrecioUnitario is not null ? t.Numero(l.Base) : string.Empty,
                            ],
                        Pedido(l.PedidoId))
                    {
                        Conceptos = valorado ? PlantillaImpreso.ConceptosDe(t, l.Id, albaran.Cargos, hayDescuentos ? 5 : 4, iva => porcentajes.TryGetValue(iva, out var tipo) ? tipo : null) : [],
                    }));

                if (valorado && albaran.Totales is { } totales)
                {
                    PlantillaImpreso.EscribirCierre(col, t, color,
                        totales.Desglose.Select(d => new LineaCuadroImpuestos(d.Porcentaje, d.Base, d.Cuota, d.PorcentajeRecargo, d.Recargo, Impuesto.EsIgic(d.CodigoIva))).ToList(),
                        [
                            .. PlantillaImpreso.SumaConCargos(t, albaran.Lineas.Sum(l => l.Base), albaran.Cargos),
                            (t["Base imponible"], totales.Base),
                            (impuesto, totales.Iva),
                            .. totales.Recargo != 0m ? [(t["Recargo de equivalencia"], totales.Recargo)] : Array.Empty<(string, decimal)>(),
                            .. PlantillaImpreso.Suplidos(t, albaran.Cargos),
                        ],
                        t["Total"], totales.Total, albaran.Divisa);
                }

                PlantillaImpreso.EscribirNota(col, t["Observaciones"], albaran.Observaciones);
                PlantillaImpreso.EscribirMencion(col, albaran.MencionPlastico);

                col.Item().PaddingTop(10).ShowEntire().Row(fila =>
                {
                    fila.RelativeItem().AlignBottom().Text(t["Albarán de entrega de mercancía. No tiene carácter de factura."]).FontSize(8.5f).FontColor(PlantillaImpreso.Gris);
                    fila.ConstantItem(26);
                    fila.RelativeItem().Element(c => PlantillaImpreso.EscribirFirma(c, t["Recibí conforme (nombre, DNI y firma)"]));
                });
            });

            pagina.Footer().Element(c => PlantillaImpreso.EscribirPie(c, emisor, textos: t));
        }));
    }

    /// <summary>La descripción y, debajo, de qué lotes ha salido.</summary>
    private static void Descripcion(IContainer celda, TextosImpreso t, LineaAlbaranVentaDto linea) =>
        celda.Column(col =>
        {
            PlantillaImpreso.EscribirDescripcion(col.Item(), t, linea.Descripcion, linea.ReferenciaCliente, linea.Kit, linea.Cantidad);
            foreach (var lote in linea.Lotes)
            {
                col.Item().Text(t.Con("Lote {0}: {1}", lote.Lote, t.Cantidad(lote.Cantidad))).FontSize(8).FontColor(PlantillaImpreso.Gris);
            }
        });

    private static IEnumerable<(string Etiqueta, string? Valor)> Datos(TextosImpreso t, AlbaranVentaDto a, bool valorado) =>
    [
        (t[a.Pedidos.Count > 1 ? "Pedidos" : "Pedido"], string.Join(", ", a.Pedidos.Select(p => p.Numero))),
        (t["Su referencia"], a.Referencia),
        (t["Comercial"], a.ComercialNombre),
        (t["Almacén de salida"], a.AlmacenNombre),
        (t["Transportista"], a.TransportistaNombre),
        (t["Matrícula"], a.Matricula),
        (t["Conductor"], a.Conductor),
        (t["Salida"], t.Dia(a.FechaSalida)),
        (t["Llegada"], t.Dia(a.FechaLlegada)),
        (t["Bultos"], a.Bultos?.ToString(CultureInfo.InvariantCulture)),
        (t["Peso"], a.PesoKg is { } peso ? $"{t.Cantidad(peso)} kg" : null),
        (t["Incoterm"], a.Incoterm),
        (t["Portes"], PlantillaImpreso.EscribirPortes(t, a.Portes)),
        (t["Moneda"], valorado ? t.Moneda(a.Divisa) : null),
    ];
}
