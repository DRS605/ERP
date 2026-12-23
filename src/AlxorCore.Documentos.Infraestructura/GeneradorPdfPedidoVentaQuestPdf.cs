using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera el PDF de un pedido de venta (confirmación de pedido) con QuestPDF. No es un documento fiscal: los importes van sin IVA, que
/// se liquida al facturar.
/// </summary>
internal sealed class GeneradorPdfPedidoVentaQuestPdf : IGeneradorPdfPedidoVenta
{
    public byte[] Generar(PedidoVentaDto pedido, DestinatarioImpreso cliente, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(pedido);
        ArgumentNullException.ThrowIfNull(cliente);
        ArgumentNullException.ThrowIfNull(emisor);

        var color = PlantillaImpreso.ColorMarca(emisor);
        var hayDescuentos = pedido.Lineas.Any(l => l.PorcentajeDescuento != 0m);
        return Document.Create(contenedor => contenedor.Page(pagina =>
        {
            PlantillaImpreso.Hoja(pagina);
            pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, emisor, color, new TituloImpreso("Pedido", pedido.NumeroCompleto, $"{pedido.Fecha:dd/MM/yyyy}")
            {
                Anulado = pedido.Estado == nameof(EstadoPedidoVenta.Cancelado) ? "Cancelado" : null,
                Notas = pedido.Estado == nameof(EstadoPedidoVenta.Borrador) ? ["Borrador, sin confirmar"] : [],
            }));

            pagina.Content().PaddingTop(16).Column(col =>
            {
                col.Spacing(14);
                PlantillaImpreso.EscribirCliente(col, cliente, pedido.DireccionEnvio);
                PlantillaImpreso.EscribirDatos(col, color,
                [
                    ("Entrega", PlantillaImpreso.Dia(pedido.FechaEntrega)),
                    ("Su referencia", pedido.Referencia),
                    ("Comercial", pedido.ComercialNombre),
                    ("Almacén", pedido.AlmacenNombre),
                    ("Transportista", pedido.TransportistaNombre),
                    ("Incoterm", pedido.Incoterm),
                    ("Portes", PlantillaImpreso.EscribirPortes(pedido.Portes)),
                ]);

                LineasImpreso.Escribir(col.Item(),
                    [new("Cantidad", 60), new("Precio", 70), .. hayDescuentos ? [new ColumnaImpresa("Dto.", 44)] : Array.Empty<ColumnaImpresa>(), new("Base", 76)],
                    pedido.Lineas.Select(l => new LineaImpresa(
                        c => PlantillaImpreso.EscribirDescripcion(c, l.Descripcion, l.ReferenciaCliente, l.Kit, l.Cantidad),
                        [
                            Redondeo.Formatear(l.Cantidad), Redondeo.FormatearPrecio(l.PrecioUnitario),
                            .. hayDescuentos ? [PlantillaImpreso.Descuento(l.PorcentajeDescuento)] : Array.Empty<string>(),
                            Redondeo.Formatear(l.Base),
                        ])));

                // Cada cargo y abono, con lo que suma o resta: sin ellos, el total no sale de las líneas.
                PlantillaImpreso.EscribirCierre(col, color, null,
                    pedido.Cargos.Count == 0
                        ? []
                        :
                        [
                            ("Suma de las líneas", pedido.Total - pedido.TotalCargos),
                            .. pedido.Cargos.Select(c => (c.Porcentaje ? $"{c.Concepto} ({ContenidoLegalFactura.Porcentaje(c.Valor)})" : c.Concepto, c.Importe)),
                        ],
                    "Total sin IVA", pedido.Total);

                PlantillaImpreso.EscribirNota(col, "Observaciones", pedido.Observaciones);
                PlantillaImpreso.EscribirMencion(col, pedido.MencionPlastico);
                PlantillaImpreso.EscribirMencion(col, "Confirmación de pedido. Los importes son base imponible; el IVA se aplicará en la factura.");
            });

            pagina.Footer().Element(c => PlantillaImpreso.EscribirPie(c, emisor));
        })).GeneratePdf();
    }
}
