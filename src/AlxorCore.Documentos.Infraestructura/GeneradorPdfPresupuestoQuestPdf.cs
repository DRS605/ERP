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
    public byte[] Generar(IReadOnlyList<PresupuestoImpreso> presupuestos, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(presupuestos);
        ArgumentNullException.ThrowIfNull(emisor);
        return presupuestos.Count == 1
            ? Documento(presupuestos[0], emisor).GeneratePdf()
            : Document.Merge(presupuestos.Select(p => Documento(p, emisor))).UseOriginalPageNumbers().GeneratePdf();
    }

    private static Document Documento(PresupuestoImpreso impreso, EmpresaDto emisor)
    {
        var (presupuesto, cliente, facturarA, _) = impreso;
        var t = TextosImpreso.De(impreso.Idioma);
        var color = PlantillaImpreso.ColorMarca(emisor);
        var aparte = PlantillaImpreso.Aparte(presupuesto.Cargos);
        var cabecera = presupuesto.Cabecera;
        var totales = presupuesto.Totales;
        var impuesto = t[Impuesto.NombreDe(presupuesto.Lineas.Select(l => l.CodigoIva).Concat(aparte.Select(c => c.CodigoIva)))];
        var sustituido = presupuesto.Estado == nameof(EstadoPresupuesto.Sustituido);
        var hayDescuentos = presupuesto.Lineas.Any(l => l.PorcentajeDescuento != 0m);
        return Document.Create(contenedor => contenedor.Page(pagina =>
        {
            PlantillaImpreso.Hoja(pagina);
            pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, emisor, color, new TituloImpreso(t["Presupuesto"], presupuesto.NumeroCompleto, t.Dia(presupuesto.Fecha))
            {
                Anulado = sustituido ? t["Sustituido"] : null,
                Notas = sustituido ? [] : [t.Con("Válido hasta el {0}", t.Dia(presupuesto.Validez))],
            }, textos: t));

            pagina.Content().PaddingTop(16).Column(col =>
            {
                col.Spacing(14);
                PlantillaImpreso.EscribirCliente(col, t, cliente, cabecera?.DireccionEnvio, facturarA);
                PlantillaImpreso.EscribirDatos(col, color,
                [
                    (t["A la atención de"], cabecera?.AtencionDe),
                    (t["Su referencia"], cabecera?.Referencia),
                    (t["Plazo de entrega"], cabecera?.PlazoEntrega),
                    (t["Forma de pago"], cabecera?.FormaPagoNombre ?? presupuesto.FormaPagoCliente),
                    (t["Comercial"], cabecera?.ComercialNombre),
                    (t["Transportista"], cabecera?.TransportistaNombre),
                    (t["Incoterm"], cabecera?.Incoterm),
                    (t["Portes"], PlantillaImpreso.EscribirPortes(t, cabecera?.Portes ?? PortesFactura.NoAplica)),
                    (t["Moneda"], t.Moneda(presupuesto.Divisa)),
                ]);

                LineasImpreso.Escribir(col.Item(), t,
                    [
                        new(t["Cantidad"], 60), new(t["Precio"], 70), .. hayDescuentos ? [new ColumnaImpresa(t["Dto."], 44)] : Array.Empty<ColumnaImpresa>(), new(impuesto, 46), new(t["Base"], 72),
                    ],
                    presupuesto.Lineas.Select(l => new LineaImpresa(
                        c => PlantillaImpreso.EscribirDescripcion(c, t, l.Descripcion, l.ReferenciaCliente, l.Kit, l.Cantidad),
                        [
                            t.Cantidad(l.Cantidad), t.Precio(l.PrecioUnitario),
                            .. hayDescuentos ? [PlantillaImpreso.Descuento(t, l.PorcentajeDescuento)] : Array.Empty<string>(),
                            t.Porcentaje(l.PorcentajeIva), t.Numero(l.Base),
                        ])
                    {
                        Conceptos = PlantillaImpreso.ConceptosDe(t, l.Id, presupuesto.Cargos, hayDescuentos ? 5 : 4,
                            iva => totales.Desglose.FirstOrDefault(d => string.Equals(d.CodigoIva, iva, StringComparison.OrdinalIgnoreCase))?.Porcentaje),
                    }));

                var cuadro = totales.Desglose
                    .GroupBy(d => (Igic: Impuesto.EsIgic(d.CodigoIva), d.Porcentaje, d.PorcentajeRecargo))
                    .Select(g => new LineaCuadroImpuestos(g.Key.Porcentaje, g.Sum(d => d.Base), g.Sum(d => d.Cuota), g.Key.PorcentajeRecargo, g.Sum(d => d.Recargo), g.Key.Igic))
                    .OrderBy(c => c.EsIgic).ThenByDescending(c => c.PorcentajeIva).ToList();
                PlantillaImpreso.EscribirCierre(col, t, color, cuadro,
                    [
                        .. PlantillaImpreso.SumaConCargos(t, presupuesto.NetoLineas, presupuesto.Cargos),
                        (t["Base imponible"], totales.Base),
                        (impuesto, totales.Iva),
                        .. totales.Recargo != 0m ? [(t["Recargo de equivalencia"], totales.Recargo)] : Array.Empty<(string, decimal)>(),
                        .. PlantillaImpreso.Suplidos(t, presupuesto.Cargos),
                    ],
                    t["Total"], totales.Total, presupuesto.Divisa);

                PlantillaImpreso.EscribirNota(col, t["Observaciones"], cabecera?.Observaciones);
                PlantillaImpreso.EscribirMencion(col, presupuesto.MencionPlastico);
                PlantillaImpreso.EscribirMencion(col, sustituido
                    ? t["Presupuesto sustituido por una versión posterior."]
                    : t["Este documento es un presupuesto (oferta) y no tiene carácter de factura. Los importes son válidos hasta la fecha indicada."]);
                if (presupuesto.Abierto)
                {
                    col.Item().ShowEntire().Row(fila =>
                    {
                        fila.RelativeItem();
                        fila.ConstantItem(24);
                        fila.RelativeItem().Element(c => PlantillaImpreso.EscribirFirma(c, t["Conforme del cliente (nombre, fecha y firma)"]));
                    });
                }
            });

            pagina.Footer().Element(c => PlantillaImpreso.EscribirPie(c, emisor, textos: t));
        }));
    }
}
