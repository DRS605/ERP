using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera el PDF de un presupuesto con QuestPDF. No es un documento fiscal y lo dice: muestra la fecha de validez de la oferta y los
/// importes con su IVA.
/// </summary>
internal sealed class GeneradorPdfPresupuestoQuestPdf : IGeneradorPdfPresupuesto
{
    public byte[] Generar(PresupuestoDto presupuesto, DestinatarioImpreso cliente, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(presupuesto);
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(emisor);

        var color = PlantillaImpreso.ColorMarca(emisor);
        var aparte = PlantillaImpreso.Aparte(presupuesto.Cargos);
        var impuesto = Impuesto.NombreDe(presupuesto.Lineas.Select(l => l.CodigoIva).Concat(aparte.Select(c => c.CodigoIva)));
        var hayDescuentos = presupuesto.Lineas.Any(l => l.PorcentajeDescuento != 0m);
        return Document.Create(contenedor => contenedor.Page(pagina =>
        {
            PlantillaImpreso.Hoja(pagina);
            pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, emisor, color, new TituloImpreso("Presupuesto", presupuesto.NumeroCompleto, $"{presupuesto.Fecha:dd/MM/yyyy}")
            {
                Notas = [$"Válido hasta el {presupuesto.Validez:dd/MM/yyyy}"],
            }));

            pagina.Content().PaddingTop(16).Column(col =>
            {
                col.Spacing(14);
                PlantillaImpreso.EscribirCliente(col, cliente, null);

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

                var cuadro = presupuesto.Lineas.Select(l => (l.CodigoIva, l.PorcentajeIva, l.Base, l.CuotaIva))
                    .Concat(aparte.Select(c => (c.CodigoIva, PorcentajeIva: c.PorcentajeIva ?? 0m, Base: c.Importe, CuotaIva: Redondeo.Dos(c.Importe * (c.PorcentajeIva ?? 0m) / 100m))))
                    .GroupBy(l => (Igic: Impuesto.EsIgic(l.CodigoIva), l.PorcentajeIva))
                    .Select(g => new LineaCuadroImpuestos(g.Key.PorcentajeIva, g.Sum(l => l.Base), g.Sum(l => l.CuotaIva), 0m, 0m, g.Key.Igic))
                    .OrderBy(c => c.EsIgic).ThenByDescending(c => c.PorcentajeIva).ToList();
                PlantillaImpreso.EscribirCierre(col, color, cuadro,
                    [.. PlantillaImpreso.SumaConCargos(presupuesto.NetoLineas, presupuesto.Cargos), ("Base imponible", presupuesto.BaseImponible), (impuesto, presupuesto.CuotaIva)], "Total", presupuesto.Total);

                PlantillaImpreso.EscribirMencion(col, presupuesto.MencionPlastico);
                PlantillaImpreso.EscribirMencion(col, "Este documento es un presupuesto (oferta) y no tiene carácter de factura. Los importes son válidos hasta la fecha indicada.");
            });

            pagina.Footer().Element(c => PlantillaImpreso.EscribirPie(c, emisor));
        })).GeneratePdf();
    }
}
