using System.Globalization;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera el PDF de una devolución de venta con QuestPDF: qué vuelve, de qué documento salió, con qué lote y por qué. Sin importes: lo que se abona va en la
/// factura rectificativa, y aquí se dice en cuál.
/// </summary>
internal sealed class GeneradorPdfDevolucionVentaQuestPdf : IGeneradorPdfDevolucionVenta
{
    public byte[] Generar(DevolucionImpresa devolucion, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(devolucion);
        ArgumentNullException.ThrowIfNull(emisor);
        var (d, cliente, facturarA, idioma) = devolucion;
        var t = TextosImpreso.De(idioma);
        var color = PlantillaImpreso.ColorMarca(emisor);
        var variosDocumentos = d.Lineas.Select(DeDonde).Distinct().Skip(1).Any();

        return Document.Create(contenedor => contenedor.Page(pagina =>
        {
            PlantillaImpreso.Hoja(pagina);
            pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, emisor, color, new TituloImpreso(t["Devolución"], d.NumeroCompleto, t.Dia(d.Fecha))
            {
                Anulado = d.Estado == EstadoDevolucionVenta.Anulada ? t["Anulada"] : null,
                Notas = d.Estado == EstadoDevolucionVenta.PorRecibir ? [t["Pendiente de recibir"]] : [],
            }, textos: t));

            pagina.Content().PaddingTop(16).Column(col =>
            {
                col.Spacing(14);
                PlantillaImpreso.EscribirCliente(col, t, cliente, null, facturarA);
                PlantillaImpreso.EscribirDatos(col, color, Datos(t, d));
                LineasImpreso.Escribir(col.Item(), t, [new(t["Cantidad"], 90)],
                    d.Lineas.GroupBy(DeDonde).SelectMany(g => g).Select(l => new LineaImpresa(c => Descripcion(c, t, d, l), [t.Cantidad(l.Cantidad)], variosDocumentos ? Origen(t, l) : null)));

                PlantillaImpreso.EscribirNota(col, t["Observaciones"], d.Observaciones);
                col.Item().PaddingTop(10).ShowEntire().Row(fila =>
                {
                    fila.RelativeItem().AlignBottom().Text(t["Justificante de devolución de mercancía. No tiene carácter de factura: si procede abonarla, se hace con una factura rectificativa."])
                        .FontSize(8.5f).FontColor(PlantillaImpreso.Gris);
                    fila.ConstantItem(26);
                    fila.RelativeItem().Element(c => PlantillaImpreso.EscribirFirma(c, t["Recibí conforme (nombre, DNI y firma)"]));
                });
            });

            pagina.Footer().Element(c => PlantillaImpreso.EscribirPie(c, emisor, textos: t));
        })).GeneratePdf();
    }

    private static (Guid?, Guid?) DeDonde(LineaDevolucionVentaDto l) => l.AlbaranId is null ? (null, l.FacturaId) : (l.AlbaranId, null);

    /// <summary>El documento con el que salió.</summary>
    private static string Origen(TextosImpreso t, LineaDevolucionVentaDto l) =>
        l.AlbaranNumero is { } albaran ? t.Con("Albarán {0} del {1}", albaran, l.AlbaranFecha is { } dia ? t.Dia(dia) : string.Empty)
        : t.Con("Factura {0} del {1}", l.FacturaNumero ?? string.Empty, l.FacturaFecha is { } emitida ? t.Dia(emitida) : string.Empty);

    /// <summary>La descripción y, debajo, con qué lote salió y por qué vuelve, si no es por lo mismo que lo demás.</summary>
    private static void Descripcion(IContainer celda, TextosImpreso t, DevolucionVentaDto d, LineaDevolucionVentaDto linea) =>
        celda.Column(col =>
        {
            PlantillaImpreso.EscribirDescripcion(col.Item(), t, linea.Descripcion, linea.ReferenciaCliente, linea.Kit, linea.Cantidad);
            foreach (var texto in new[] { linea.Lote is { } lote ? t.Con("Lote {0}", lote) : null, linea.MotivoNombre is { } motivo && motivo != d.MotivoNombre ? t.Con("Motivo: {0}", motivo) : null }.OfType<string>())
            {
                col.Item().Text(texto).FontSize(8).FontColor(PlantillaImpreso.Gris);
            }
        });

    private static IEnumerable<(string Etiqueta, string? Valor)> Datos(TextosImpreso t, DevolucionVentaDto d) =>
    [
        (t["Motivo"], d.Explicacion is { Length: > 0 } explicacion ? $"{d.MotivoNombre}: {explicacion}" : d.MotivoNombre),
        (t[d.Albaranes.Count > 1 ? "Albaranes" : "Albarán"], string.Join(", ", d.Albaranes.Select(a => a.Numero))),
        (t[d.Facturas.Count > 1 ? "Facturas" : "Factura"], string.Join(", ", d.Facturas.Select(f => f.Numero))),
        (t["Su referencia"], d.Referencia),
        (t["Reclamación"], d.Reclamacion?.Numero),
        (t["Recibida el"], d.FechaRecepcion is { } dia ? t.Dia(dia) : null),
        (t["Almacén"], d.AlmacenNombre),
        (t["Transportista"], d.TransportistaNombre),
        (t["Matrícula"], d.Matricula),
        (t["Bultos"], d.Bultos?.ToString(CultureInfo.InvariantCulture)),
        (t["Abonada en"], string.Join(", ", d.Abonos.Select(a => a.Numero))),
    ];
}
