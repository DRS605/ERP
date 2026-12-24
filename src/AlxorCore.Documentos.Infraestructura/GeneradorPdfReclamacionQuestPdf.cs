using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Drawing.Exceptions;
using QuestPDF.Fluent;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera el PDF de una reclamación con QuestPDF. Al cliente se le dice qué ha reclamado y, cuando se le contesta, qué se le responde, cómo se le compensa y con
/// qué documentos. El de la empresa lleva además quién la lleva, las notas y el seguimiento.
/// </summary>
internal sealed class GeneradorPdfReclamacionQuestPdf : IGeneradorPdfReclamacion
{
    private const int FotosPorFila = 3;
    private const float AltoFoto = 120;

    private readonly IReloj _reloj;

    public GeneradorPdfReclamacionQuestPdf(IReloj reloj) => _reloj = reloj;

    public byte[] Generar(ReclamacionImpresa reclamacion, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(reclamacion);
        ArgumentNullException.ThrowIfNull(emisor);
        var (r, cliente, facturarA, fotos, idioma, interna) = reclamacion;
        var t = TextosImpreso.De(idioma);
        var color = PlantillaImpreso.ColorMarca(emisor);
        var imagenes = fotos.Select(Leer).OfType<Image>().ToList();
        var contestada = r.Resolucion is not null;
        var variosDocumentos = r.Lineas.Select(DeDonde).Distinct().Skip(1).Any();

        return Document.Create(contenedor => contenedor.Page(pagina =>
        {
            PlantillaImpreso.Hoja(pagina);
            pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, emisor, color, new TituloImpreso(t["Reclamación"], r.NumeroCompleto, t.Dia(r.Fecha))
            {
                Anulado = r.Estado == EstadoReclamacionVenta.Anulada ? t["Anulada"] : null,
                Notas = interna ? ["Uso interno"] : [],
            }, textos: t));

            pagina.Content().PaddingTop(16).Column(col =>
            {
                col.Spacing(14);
                PlantillaImpreso.EscribirCliente(col, t, cliente, null, facturarA);
                PlantillaImpreso.EscribirDatos(col, color, [.. Datos(t, r), .. interna ? DatosInternos(r) : []]);
                PlantillaImpreso.EscribirNota(col, t["Descripción de la reclamación"], r.Descripcion);
                if (r.Lineas.Count > 0)
                {
                    col.Item().Column(cuerpo =>
                    {
                        LineasImpreso.Escribir(cuerpo.Item(), t, [new(t["Cantidad"], 70), new(t["Reclamado"], 80), .. contestada ? new[] { new ColumnaImpresa(t["Compensación"], 120) } : []],
                            r.Lineas.GroupBy(DeDonde).SelectMany(g => g).Select(l => new LineaImpresa(c => Descripcion(c, t, r, l),
                                [t.Cantidad(l.Cantidad), t.Importe(l.ImporteReclamado, r.Divisa), .. contestada ? new[] { Compensa(t, r, l) } : []], variosDocumentos ? Origen(t, l) : null)));
                        cuerpo.Item().PaddingTop(4).Text(t["Los importes no incluyen impuestos."]).FontSize(8).FontColor(PlantillaImpreso.Gris);
                    });
                }

                if (contestada)
                {
                    PlantillaImpreso.EscribirNota(col, t["Nuestra respuesta"], r.Respuesta);
                }
                else if (r.Estado is not EstadoReclamacionVenta.Anulada && !interna)
                {
                    col.Item().Text(r is { Vencida: false, ContestarAntesDe: { } plazo } ? t.Con("Hemos recibido su reclamación y la estamos estudiando. Le contestaremos antes del {0}.", t.Dia(plazo))
                        : t["Hemos recibido su reclamación y la estamos estudiando."]);
                }

                if (interna)
                {
                    PlantillaImpreso.EscribirNota(col, "Motivo del cierre", r.MotivoCierre);
                    PlantillaImpreso.EscribirNota(col, "Notas internas", r.NotasInternas);
                    Seguimiento(col, r);
                }

                if (imagenes.Count > 0)
                {
                    Fotos(col, t, imagenes);
                }
            });

            pagina.Footer().Element(c => PlantillaImpreso.EscribirPie(c, emisor, textos: t));
        })).GeneratePdf();
    }

    /// <summary>Una foto que no se puede abrir no deja sin documento: no sale.</summary>
    private static Image? Leer(byte[] foto)
    {
        try
        {
            return Image.FromBinaryData(foto);
        }
        catch (DocumentComposeException)
        {
            return null;
        }
    }

    private static (Guid?, Guid?) DeDonde(LineaReclamacionVentaDto l) => (l.AlbaranId, l.FacturaId);

    /// <summary>El documento en el que va lo que reclama.</summary>
    private static string Origen(TextosImpreso t, LineaReclamacionVentaDto l) =>
        l.AlbaranNumero is { } albaran ? t.Con("Albarán {0} del {1}", albaran, t.Dia(l.AlbaranFecha) ?? string.Empty)
        : t.Con("Factura {0} del {1}", l.FacturaNumero ?? string.Empty, t.Dia(l.FacturaFecha) ?? string.Empty);

    /// <summary>La descripción y, debajo, el lote y por qué lo reclama, si no es por lo mismo que lo demás.</summary>
    private static void Descripcion(IContainer celda, TextosImpreso t, ReclamacionVentaDto r, LineaReclamacionVentaDto linea) =>
        celda.Column(col =>
        {
            PlantillaImpreso.EscribirDescripcion(col.Item(), t, linea.Descripcion, linea.ReferenciaCliente, null, linea.Cantidad);
            foreach (var texto in new[] { linea.Lote is { } lote ? t.Con("Lote {0}", lote) : null, linea.MotivoNombre is { } motivo && motivo != r.MotivoNombre ? t.Con("Motivo: {0}", motivo) : null }.OfType<string>())
            {
                col.Item().Text(texto).FontSize(8).FontColor(PlantillaImpreso.Gris);
            }
        });

    private static string Compensa(TextosImpreso t, ReclamacionVentaDto r, LineaReclamacionVentaDto l) => l.Compensacion switch
    {
        CompensacionReclamacion.Abono => t.Con("Abono de {0}", t.Importe(l.ImporteReconocido, r.Divisa)),
        CompensacionReclamacion.Reposicion => t.Con("Reposición de {0}", t.Cantidad(l.CantidadReconocida)),
        CompensacionReclamacion.Devolucion when r.EsFalta => t.Con("Se descuentan {0}", t.Cantidad(l.CantidadReconocida)),
        CompensacionReclamacion.Devolucion => t.Con("Devolución de {0}", t.Cantidad(l.CantidadReconocida)),
        _ => t["Sin compensación"],
    };

    private static IEnumerable<(string Etiqueta, string? Valor)> Datos(TextosImpreso t, ReclamacionVentaDto r) =>
    [
        (t["Motivo"], r.MotivoNombre),
        (t[r.Albaranes.Count > 1 ? "Albaranes" : "Albarán"], string.Join(", ", r.Albaranes.Select(a => a.Numero))),
        (t[r.Facturas.Count > 1 ? "Facturas" : "Factura"], string.Join(", ", r.Facturas.Select(f => f.Numero))),
        (t["Su referencia"], r.Referencia),
        (t["Resultado"], r.Resolucion switch
        {
            ResolucionReclamacion.Aceptada => t["Aceptada"],
            ResolucionReclamacion.EnParte => t["Aceptada en parte"],
            ResolucionReclamacion.Rechazada => t["No aceptada"],
            _ => null,
        }),
        (t["Fecha de la respuesta"], t.Dia(r.FechaResolucion)),
        (t["Compensada con"], string.Join(", ", r.Compensaciones.Select(c => $"{(c.Documento switch
        {
            DocumentoCompensacion.Rectificativa => t["Factura rectificativa"],
            DocumentoCompensacion.Devolucion => t["Devolución"],
            _ => t["Albarán"],
        })} {c.Numero}"))),
    ];

    private static IEnumerable<(string Etiqueta, string? Valor)> DatosInternos(ReclamacionVentaDto r) =>
    [
        ("Contacto", r.Contacto),
        ("Responsable", r.ResponsableNombre),
        ("Contestar antes del", PlantillaImpreso.Dia(r.ContestarAntesDe)),
        ("Contestada por", r.ResueltaPor),
    ];

    private void Seguimiento(ColumnDescriptor col, ReclamacionVentaDto r) =>
        col.Item().Column(notas =>
        {
            PlantillaImpreso.Rotulo(notas, "Seguimiento");
            foreach (var a in r.Apuntes)
            {
                notas.Item().PaddingTop(3).Row(fila =>
                {
                    fila.ConstantItem(150).Text($"{_reloj.Zona.Hora(a.En):dd/MM/yyyy HH:mm} · {a.Usuario}").FontSize(8.5f).FontColor(PlantillaImpreso.Gris);
                    fila.RelativeItem().Text(a.Texto).FontSize(9);
                });
            }
        });

    private static void Fotos(ColumnDescriptor col, TextosImpreso t, List<Image> imagenes)
    {
        var filas = imagenes.Chunk(FotosPorFila).ToList();
        for (var i = 0; i < filas.Count; i++)
        {
            var (suyas, primera) = (filas[i], i == 0);
            col.Item().ShowEntire().Column(grupo =>
            {
                if (primera)
                {
                    PlantillaImpreso.Rotulo(grupo, t["Fotos"]);
                }

                grupo.Item().PaddingTop(primera ? 4 : 0).Row(fila =>
                {
                    fila.Spacing(10);
                    for (var n = 0; n < FotosPorFila; n++)
                    {
                        var hueco = fila.RelativeItem().Height(AltoFoto).AlignLeft().AlignTop();
                        if (n < suyas.Length)
                        {
                            hueco.Image(suyas[n]).FitArea();
                        }
                    }
                });
            });
        }
    }
}
