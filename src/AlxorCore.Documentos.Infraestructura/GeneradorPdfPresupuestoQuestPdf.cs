using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera el PDF de un presupuesto con QuestPDF. No es un documento fiscal y lo dice: lleva hasta cuándo vale la oferta, sus condiciones, lo que se
/// pagará con impuestos y dónde firmar si se acepta.
/// </summary>
internal sealed class GeneradorPdfPresupuestoQuestPdf : IGeneradorPdfPresupuesto
{
    public byte[] Generar(PresupuestoDto presupuesto, DestinatarioImpreso cliente, DestinatarioImpreso? facturarA, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(presupuesto);
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(emisor);

        var color = PlantillaImpreso.ColorMarca(emisor);
        var aparte = PlantillaImpreso.Aparte(presupuesto.Cargos);
        var cabecera = presupuesto.Cabecera;
        var totales = presupuesto.Totales;
        var impuesto = Impuesto.NombreDe(presupuesto.Lineas.Select(l => l.CodigoIva).Concat(aparte.Select(c => c.CodigoIva)));
        var sustituido = presupuesto.Estado == nameof(EstadoPresupuesto.Sustituido);
        var hayDescuentos = presupuesto.Lineas.Any(l => l.PorcentajeDescuento != 0m);
        return Document.Create(contenedor => contenedor.Page(pagina =>
        {
            PlantillaImpreso.Hoja(pagina);
            pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, emisor, color, new TituloImpreso("Presupuesto", presupuesto.NumeroCompleto, $"{presupuesto.Fecha:dd/MM/yyyy}")
            {
                Anulado = sustituido ? "Sustituido" : null,
                Notas = sustituido ? [] : [$"Válido hasta el {presupuesto.Validez:dd/MM/yyyy}"],
            }));

            pagina.Content().PaddingTop(16).Column(col =>
            {
                col.Spacing(14);
                PlantillaImpreso.EscribirCliente(col, cliente, cabecera?.DireccionEnvio, facturarA);
                PlantillaImpreso.EscribirDatos(col, color,
                [
                    ("A la atención de", cabecera?.AtencionDe),
                    ("Su referencia", cabecera?.Referencia),
                    ("Plazo de entrega", cabecera?.PlazoEntrega),
                    ("Forma de pago", cabecera?.FormaPagoNombre ?? presupuesto.FormaPagoCliente),
                    ("Comercial", cabecera?.ComercialNombre),
                    ("Transportista", cabecera?.TransportistaNombre),
                    ("Incoterm", cabecera?.Incoterm),
                    ("Portes", PlantillaImpreso.EscribirPortes(cabecera?.Portes ?? PortesFactura.NoAplica)),
                    ("Moneda", PlantillaImpreso.Moneda(presupuesto.Divisa)),
                ]);

                LineasImpreso.Escribir(col.Item(),
                    [
                        new("Cantidad", 60), new("Precio", 70), .. hayDescuentos ? [new ColumnaImpresa("Dto.", 44)] : Array.Empty<ColumnaImpresa>(), new(impuesto, 46), new("Base", 72),
                    ],
                    presupuesto.Lineas.Select(l => new LineaImpresa(
                        c => PlantillaImpreso.EscribirDescripcion(c, l.Descripcion, l.ReferenciaCliente, l.Kit, l.Cantidad),
                        [
                            Redondeo.Formatear(l.Cantidad), Redondeo.FormatearPrecio(l.PrecioUnitario),
                            .. hayDescuentos ? [PlantillaImpreso.Descuento(l.PorcentajeDescuento)] : Array.Empty<string>(),
                            ContenidoLegalFactura.Porcentaje(l.PorcentajeIva), Redondeo.Formatear(l.Base),
                        ])));

                var cuadro = totales.Desglose
                    .GroupBy(d => (Igic: Impuesto.EsIgic(d.CodigoIva), d.Porcentaje, d.PorcentajeRecargo))
                    .Select(g => new LineaCuadroImpuestos(g.Key.Porcentaje, g.Sum(d => d.Base), g.Sum(d => d.Cuota), g.Key.PorcentajeRecargo, g.Sum(d => d.Recargo), g.Key.Igic))
                    .OrderBy(c => c.EsIgic).ThenByDescending(c => c.PorcentajeIva).ToList();
                PlantillaImpreso.EscribirCierre(col, color, cuadro,
                    [
                        .. PlantillaImpreso.SumaConCargos(presupuesto.NetoLineas, presupuesto.Cargos),
                        ("Base imponible", totales.Base),
                        (impuesto, totales.Iva),
                        .. totales.Recargo != 0m ? [("Recargo de equivalencia", totales.Recargo)] : Array.Empty<(string, decimal)>(),
                    ],
                    "Total", totales.Total, presupuesto.Divisa);

                PlantillaImpreso.EscribirNota(col, "Observaciones", cabecera?.Observaciones);
                PlantillaImpreso.EscribirMencion(col, presupuesto.MencionPlastico);
                PlantillaImpreso.EscribirMencion(col, sustituido
                    ? "Este presupuesto ya no vale: hay una versión más nueva."
                    : "Este documento es un presupuesto (oferta) y no tiene carácter de factura. Los importes son válidos hasta la fecha indicada.");
                if (presupuesto.Abierto)
                {
                    col.Item().ShowEntire().Row(fila =>
                    {
                        fila.RelativeItem();
                        fila.ConstantItem(24);
                        fila.RelativeItem().Element(c => PlantillaImpreso.EscribirFirma(c, "Conforme del cliente (nombre, fecha y firma)"));
                    });
                }
            });

            pagina.Footer().Element(c => PlantillaImpreso.EscribirPie(c, emisor));
        })).GeneratePdf();
    }
}
