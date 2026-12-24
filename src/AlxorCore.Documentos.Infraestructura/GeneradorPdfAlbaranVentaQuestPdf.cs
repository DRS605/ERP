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
        var (albaran, cliente, valorado, facturarA) = impreso;
        var color = PlantillaImpreso.ColorMarca(emisor);
        var hayDescuentos = valorado && albaran.Lineas.Any(l => l.PorcentajeDescuento != 0m);
        var porcentajes = albaran.Totales?.Desglose.GroupBy(d => d.CodigoIva, StringComparer.OrdinalIgnoreCase).ToDictionary(g => g.Key, g => g.First().Porcentaje, StringComparer.OrdinalIgnoreCase) ?? [];
        var impuesto = albaran.Lineas.Any(l => Impuesto.EsIgic(l.CodigoIva)) ? "IGIC" : "IVA";

        return Document.Create(contenedor => contenedor.Page(pagina =>
        {
            PlantillaImpreso.Hoja(pagina);
            pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, emisor, color, new TituloImpreso("Albarán", albaran.NumeroCompleto, $"{albaran.Fecha:dd/MM/yyyy}")
            {
                Anulado = albaran.Estado == nameof(EstadoAlbaranVenta.Anulado) ? "Anulado" : null,
            }));

            pagina.Content().PaddingTop(16).Column(col =>
            {
                col.Spacing(14);
                PlantillaImpreso.EscribirCliente(col, cliente, albaran.DireccionEnvio, facturarA);
                PlantillaImpreso.EscribirDatos(col, color, Datos(albaran, valorado));

                // Con lo de varios pedidos, lo de cada uno debajo de su número.
                var pedidos = albaran.Pedidos.ToDictionary(p => p.Id);
                string? Pedido(Guid? id) => pedidos.Count > 1 && id is { } suyo && pedidos.TryGetValue(suyo, out var p)
                    ? string.Join(" · ", new[] { $"Pedido {p.Numero}", PlantillaImpreso.SuReferencia(p.Referencia) }.OfType<string>())
                    : null;
                LineasImpreso.Escribir(col.Item(),
                    !valorado
                        ? [new("Cantidad", 90)]
                        :
                        [
                            new("Cantidad", 60), new("Precio", 70), .. hayDescuentos ? [new ColumnaImpresa("Dto.", 44)] : Array.Empty<ColumnaImpresa>(), new(impuesto, 46), new("Base", 72),
                        ],
                    (pedidos.Count > 1 ? albaran.Lineas.GroupBy(l => l.PedidoId).SelectMany(g => g) : albaran.Lineas).Select(l => new LineaImpresa(
                        c => Descripcion(c, l),
                        !valorado
                            ? [l.Cantidad.EnEspanol()]
                            :
                            [
                                l.Cantidad.EnEspanol(),
                                l.PrecioUnitario is { } precio ? Redondeo.FormatearPrecio(precio) : "Por fijar",
                                .. hayDescuentos ? [PlantillaImpreso.Descuento(l.PorcentajeDescuento)] : Array.Empty<string>(),
                                l.PrecioUnitario is not null && porcentajes.TryGetValue(l.CodigoIva, out var iva) ? ContenidoLegalFactura.Porcentaje(iva) : string.Empty,
                                l.PrecioUnitario is not null ? Redondeo.Formatear(l.Base) : string.Empty,
                            ],
                        Pedido(l.PedidoId))));

                if (valorado && albaran.Totales is { } totales)
                {
                    PlantillaImpreso.EscribirCierre(col, color,
                        totales.Desglose.Select(d => new LineaCuadroImpuestos(d.Porcentaje, d.Base, d.Cuota, d.PorcentajeRecargo, d.Recargo, Impuesto.EsIgic(d.CodigoIva))).ToList(),
                        [
                            .. PlantillaImpreso.SumaConCargos(albaran.Lineas.Sum(l => l.Base), albaran.Cargos),
                            ("Base imponible", totales.Base),
                            (impuesto, totales.Iva),
                            .. totales.Recargo != 0m ? [("Recargo de equivalencia", totales.Recargo)] : Array.Empty<(string, decimal)>(),
                        ],
                        "Total", totales.Total, albaran.Divisa);
                }

                PlantillaImpreso.EscribirNota(col, "Observaciones", albaran.Observaciones);
                PlantillaImpreso.EscribirMencion(col, albaran.MencionPlastico);

                col.Item().PaddingTop(10).ShowEntire().Row(fila =>
                {
                    fila.RelativeItem().AlignBottom().Text("Albarán de entrega de mercancía. No tiene carácter de factura.").FontSize(8.5f).FontColor(PlantillaImpreso.Gris);
                    fila.ConstantItem(26);
                    fila.RelativeItem().Element(c => PlantillaImpreso.EscribirFirma(c, "Recibí conforme (nombre, DNI y firma)"));
                });
            });

            pagina.Footer().Element(c => PlantillaImpreso.EscribirPie(c, emisor));
        }));
    }

    /// <summary>La descripción y, debajo, de qué lotes ha salido.</summary>
    private static void Descripcion(IContainer celda, LineaAlbaranVentaDto linea) =>
        celda.Column(col =>
        {
            PlantillaImpreso.EscribirDescripcion(col.Item(), linea.Descripcion, linea.ReferenciaCliente, linea.Kit, linea.Cantidad);
            foreach (var lote in linea.Lotes)
            {
                col.Item().Text($"Lote {lote.Lote}: {lote.Cantidad.EnEspanol()}").FontSize(8).FontColor(PlantillaImpreso.Gris);
            }
        });

    private static IEnumerable<(string Etiqueta, string? Valor)> Datos(AlbaranVentaDto a, bool valorado) =>
    [
        (a.Pedidos.Count > 1 ? "Pedidos" : "Pedido", string.Join(", ", a.Pedidos.Select(p => p.Numero))),
        ("Su referencia", a.Referencia),
        ("Comercial", a.ComercialNombre),
        ("Almacén de salida", a.AlmacenNombre),
        ("Transportista", a.TransportistaNombre),
        ("Matrícula", a.Matricula),
        ("Conductor", a.Conductor),
        ("Salida", PlantillaImpreso.Dia(a.FechaSalida)),
        ("Llegada", PlantillaImpreso.Dia(a.FechaLlegada)),
        ("Bultos", a.Bultos?.ToString(CultureInfo.InvariantCulture)),
        ("Peso", a.PesoKg is { } peso ? $"{peso.EnEspanol()} kg" : null),
        ("Incoterm", a.Incoterm),
        ("Portes", PlantillaImpreso.EscribirPortes(a.Portes)),
        ("Moneda", valorado ? PlantillaImpreso.Moneda(a.Divisa) : null),
    ];
}
