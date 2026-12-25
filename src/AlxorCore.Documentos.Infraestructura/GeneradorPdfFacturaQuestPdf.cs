using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QRCoder;
using ModalidadFacturacion = AlxorCore.Organizacion.Dominio.ModalidadFacturacion;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>Genera el PDF de una factura con QuestPDF: en A4, o en rollo de 80 mm si es un ticket.</summary>
internal sealed partial class GeneradorPdfFacturaQuestPdf : IGeneradorPdfFactura
{
    public byte[] Generar(FacturaDto factura, EmpresaDto emisor, bool enRollo = false)
    {
        ArgumentNullException.ThrowIfNull(factura);
        ArgumentNullException.ThrowIfNull(emisor);
        return (enRollo && ContenidoLegalFactura.CabeEnRollo(factura) ? Rollo(factura, emisor) : Documento(factura, emisor)).GeneratePdf();
    }

    public string EnRollo(FacturaDto factura, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(factura);
        ArgumentNullException.ThrowIfNull(emisor);
        return ConMedidas(Rollo(factura, emisor).GenerateSvg().First());
    }

    /// <summary>El dibujo sale en puntos y sin decirlo: con sus medidas se imprime a su tamaño y se puede ajustar al papel.</summary>
    internal static string ConMedidas(string svg) =>
        MedidasDelDibujo().Replace(svg, m => $"width=\"{m.Groups[1].Value}pt\" height=\"{m.Groups[2].Value}pt\" viewBox=\"0 0 {m.Groups[1].Value} {m.Groups[2].Value}\"", 1);

    [System.Text.RegularExpressions.GeneratedRegex("width=\"([0-9.]+)\" height=\"([0-9.]+)\"")]
    private static partial System.Text.RegularExpressions.Regex MedidasDelDibujo();

    public byte[] GenerarVarias(IReadOnlyList<FacturaDto> facturas, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(facturas);
        ArgumentNullException.ThrowIfNull(emisor);
        return Document.Merge(facturas.Select(f => Documento(f, emisor))).UseOriginalPageNumbers().GeneratePdf();
    }

    // Un ticket (factura simplificada) se imprime en formato rollo de 80 mm; el resto en A4.
    private static Document Documento(FacturaDto factura, EmpresaDto emisor) =>
        string.Equals(factura.Tipo, "Simplificada", StringComparison.OrdinalIgnoreCase)
            ? Rollo(factura, emisor)
            : FacturaA4(factura, emisor);

    /// <summary>
    /// Genera el PNG del QR de cotejo de la AEAT, o null si la factura aún no tiene registro (huella) o si la
    /// empresa estaba en el SII (fuera del reglamento de sistemas de facturación). El servicio de cotejo
    /// depende de la modalidad con la que se expidió: VERI*FACTU o no VERI*FACTU.
    /// </summary>
    private static byte[]? GenerarQr(FacturaDto factura, EmpresaDto emisor)
    {
        var modalidad = factura.ModalidadRegistro ?? emisor.ModalidadFacturacion;
        if (string.IsNullOrEmpty(factura.Huella) || modalidad == ModalidadFacturacion.Sii)
        {
            return null;
        }

        var url = Verifactu.UrlCotejo(emisor.Nif, factura.NumeroCompleto, factura.FechaEmision, factura.ImporteRegistrado ?? factura.Total,
            verifactu: modalidad == ModalidadFacturacion.Verifactu, pruebas: factura.RegistroDePruebas);
        using var generador = new QRCodeGenerator();
        var datos = generador.CreateQrCode(url, QRCodeGenerator.ECCLevel.M);
        // Sin el margen blanco: el código mide lo que manda la Orden y el margen lo da el papel.
        return new PngByteQRCode(datos).GetGraphic(12, drawQuietZones: false);
    }

    private static Document FacturaA4(FacturaDto enEuros, EmpresaDto emisor)
    {
        // El cliente la ve en su moneda; el QR y el registro que comprueba la AEAT van en euros.
        var factura = enEuros.EnSuMoneda();
        var t = TextosImpreso.De(factura.Idioma);
        var color = PlantillaImpreso.ColorMarca(emisor);
        var hayDescuentos = ContenidoLegalFactura.HayDescuentos(factura);
        var impuesto = t[ContenidoLegalFactura.NombreImpuesto(factura)];

        var quienVende = ContenidoLegalFactura.EsDeLaUnionSinIva(factura) && IdentificacionDocumento.De(emisor.Nif) is { Tipo: TipoIdentificacion.Nif } nif
            ? emisor with { Nif = "ES" + nif.Numero } : emisor;

        return Document.Create(contenedor => contenedor.Page(pagina =>
        {
            PlantillaImpreso.Hoja(pagina);
            var titulo = new TituloImpreso(t[ContenidoLegalFactura.Titulo(factura)], factura.NumeroCompleto, t.Dia(factura.FechaEmision))
            {
                Anulado = ContenidoLegalFactura.EsAnulada(factura) ? t["Anulada"] : null,
            };
            pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, quienVende, color, titulo, QrDeCotejo(enEuros, emisor), t));

            pagina.Content().PaddingTop(16).Column(col =>
            {
                col.Spacing(14);

                // Destinatario: nombre, NIF y domicilio (art. 6.1 d y e del RD 1619/2012).
                PlantillaImpreso.EscribirCliente(col, t, new DestinatarioImpreso(factura.ClienteNombre, factura.ClienteNif, ContenidoLegalFactura.DomicilioDestinatario(factura)), factura.DireccionEnvio, recibe: factura.EntregadoA);

                PlantillaImpreso.EscribirDatos(col, color,
                [
                    (t["Fecha de la operación"], ContenidoLegalFactura.FechaOperacionDistinta(factura) ? t.Dia(factura.FechaOperacion) : null),
                    (t["Periodo facturado"], factura is { PeriodoDesde: { } desde, PeriodoHasta: { } hasta } ? TextoPeriodico.EnPalabras(new Periodo(desde, hasta), factura.Idioma) : null),
                    (t["Vencimiento"], factura.Total < 0m || factura.EsCanje || factura.Vencimientos is { Count: > 1 } ? null : t.Dia(factura.FechaVencimiento)),
                    (t["Forma de pago"], factura.Total < 0m ? null : factura.FormaPagoNombre),
                    (t["Pronto pago"], factura.DescuentoProntoPago > 0m ? t.Porcentaje(factura.DescuentoProntoPago) : null),
                    (t["Su referencia"], factura.Referencia),
                    (t["Devolución"], factura.DevolucionVentaNumero),
                    (t["Comercial"], factura.ComercialNombre),
                    (t["Almacén"], factura.AlmacenNombre),
                    (t["Transportista"], factura.TransportistaNombre),
                    (t["Incoterm"], factura.Incoterm),
                    (t["Portes"], PlantillaImpreso.EscribirPortes(t, factura.Portes)),
                    (t["Moneda"], t.Moneda(factura.Divisa)),
                ]);

                // La que se hace a cambio de tickets, cuáles son: es lo que dice que no es otra venta.
                if (ContenidoLegalFactura.TicketsSustituidos(factura, t.Dia) is { } tickets)
                {
                    PlantillaImpreso.EscribirAviso(col, PlantillaImpreso.Tinta, aviso =>
                        aviso.Span(t.Con(factura.Canjeados.Count == 1 ? "Emitida en sustitución de la factura simplificada {0}" : "Emitida en sustitución de las facturas simplificadas {0}", tickets)));
                }

                // Rectificativa: su condición, la factura que rectifica, la causa y el importe de la rectificación (art. 15 del RD 1619/2012).
                if (ContenidoLegalFactura.EsRectificativa(factura))
                {
                    PlantillaImpreso.EscribirAviso(col, PlantillaImpreso.Tinta, aviso =>
                    {
                        var porDiferencias = factura.Rectificacion?.Metodo == MetodoRectificacion.Diferencias;
                        if (factura.Rectificacion is { Facturas.Count: > 1 } varias)
                        {
                            // Hay que decir cuáles son todas (art. 15.4), y así se sabe cuánto le toca a cada una.
                            aviso.Line(t["Rectifica a las facturas:"]).SemiBold();
                            foreach (var f in varias.Facturas)
                            {
                                aviso.Line(t.Con("Factura {0} de {1}: {2}", f.Numero, t.Dia(f.Fecha), t.Importe((f.CambiaEnDivisa ?? f.Cambia ?? ImportesFactura.Cero).Total, factura.Divisa)));
                            }
                        }
                        else
                        {
                            aviso.Line(string.IsNullOrWhiteSpace(factura.RectificaNumero) ? t["Rectifica a una factura anterior"]
                                : factura.RectificaFecha is { } dia ? t.Con("Rectifica a la factura {0} de {1}", factura.RectificaNumero, t.Dia(dia))
                                : t.Con("Rectifica a la factura {0}", factura.RectificaNumero)).SemiBold();
                        }

                        if (ContenidoLegalFactura.MotivoRectificacion(factura, causa => t[causa]) is { } motivo)
                        {
                            aviso.Line(t.Con("Motivo: {0}", motivo));
                        }

                        // Por diferencias, el importe de la rectificación es el de la propia factura.
                        if (!porDiferencias && factura.Rectificacion is { } r)
                        {
                            aviso.Line(t.Con("Importe de la rectificación: {0}", ImporteRectificacion(t, impuesto, r.Importe, factura)));
                        }

                        // El total resta la base entera, pero lo único que cambia de lo que debe es el impuesto.
                        if (ContenidoLegalFactura.ImpuestoDeImpago(factura) is { } suyo)
                        {
                            aviso.Line(t.Con(suyo < 0m ? "El importe pendiente se reduce solo en el impuesto: {0}" : "A pagar con esta factura: {0}", t.Importe(Math.Abs(suyo), factura.Divisa))).SemiBold();
                        }

                        aviso.Span(t[ContenidoLegalFactura.ModalidadRectificacion(factura)!]).FontSize(8.5f);
                    });
                }

                if (ContenidoLegalFactura.EsAnulada(factura) && !string.IsNullOrWhiteSpace(factura.MotivoAnulacion))
                {
                    PlantillaImpreso.EscribirAviso(col, PlantillaImpreso.Rojo, aviso => aviso.Span(t.Con("Motivo de la anulación: {0}", factura.MotivoAnulacion)).FontColor(PlantillaImpreso.Rojo));
                }

                // Lo entregado, debajo de su albarán y de su pedido, y los conceptos de una línea con ella; los de toda la factura y el impuesto de los envases, que no son de ninguno, aparte.
                var suyas = factura.Lineas.Select(l => l.Id).ToHashSet();
                var conceptos = factura.Lineas.ToLookup(l => l.CargoDeLineaId is { } linea && suyas.Contains(linea) ? linea : (Guid?)null);
                LineaImpresa Linea(LineaFacturaDto l) => new(
                    c => PlantillaImpreso.EscribirDescripcion(c, t, l.Descripcion, l.ReferenciaCliente, l.Kit, l.Cantidad),
                    [
                        // Los kilos de plástico se declaran con tres decimales.
                        t.Cantidad(l.Cantidad),
                        t.Precio(l.PrecioUnitario),
                        .. hayDescuentos ? [PlantillaImpreso.Descuento(t, l.PorcentajeDescuento)] : Array.Empty<string>(),
                        t.Porcentaje(l.PorcentajeIva),
                        t.Numero(l.Base),
                    ],
                    PlantillaImpreso.Origen(t, l, factura.EntregadoA is null));
                LineasImpreso.Escribir(col.Item(), t,
                    [
                        new(t["Cantidad"], 60), new(t["Precio"], 70), .. hayDescuentos ? [new ColumnaImpresa(t["Dto."], 44)] : Array.Empty<ColumnaImpresa>(), new(impuesto, impuesto.Length > 4 ? 62 : 46), new(t["Base"], 72),
                    ],
                    conceptos[null].Select(l => Linea(l) with { Conceptos = conceptos[l.Id].Select(Linea).ToList() }));

                // Cuadro de impuestos: base y cuota de cada tipo (art. 6.2).
                PlantillaImpreso.EscribirCierre(col, t, color, ContenidoLegalFactura.CuadroImpuestos(factura),
                    [
                        (t["Base imponible"], factura.BaseImponible),
                        (impuesto, factura.CuotaIva),
                        .. factura.RecargoTotal != 0m ? [(t["Recargo de equivalencia"], factura.RecargoTotal)] : Array.Empty<(string, decimal)>(),
                        .. factura.RetencionIrpf != 0m ? [(t.Con("Retención IRPF ({0})", t.Porcentaje(factura.PorcentajeIrpf)), -factura.RetencionIrpf)] : Array.Empty<(string, decimal)>(),
                        .. factura.Suplidos.Select(s => (PlantillaImpreso.Suplido(t, s.Concepto, s.Justificante), s.Importe)),
                    ],
                    t["Total"], factura.Total, factura.Divisa);
                if (factura.EnDivisa is not null)
                {
                    PlantillaImpreso.EscribirContravalor(col, t, enEuros, impuesto);
                }

                // Los plazos cuando son varios, con la fecha y el importe de cada uno, y la cuenta en la que tiene que ingresar.
                var plazos = factura.Vencimientos is { Count: > 1 } ? factura.Vencimientos : [];
                var cuenta = ContenidoLegalFactura.EsAnulada(factura) ? null : factura.CuentaCobro;
                if (plazos.Count > 0 || cuenta is not null)
                {
                    col.Item().ShowEntire().Row(fila =>
                    {
                        fila.Spacing(24);
                        if (plazos.Count > 0)
                        {
                            fila.RelativeItem().Column(venc =>
                            {
                                PlantillaImpreso.Rotulo(venc, t["Vencimientos"]);
                                foreach (var plazo in plazos.OrderBy(p => p.Fecha).ThenBy(p => p.Numero))
                                {
                                    venc.Item().Text($"{t.Dia(plazo.Fecha)}: {t.Importe(plazo.Importe, factura.Divisa)}").FontSize(9);
                                }
                            });
                        }

                        if (cuenta is not null)
                        {
                            fila.RelativeItem().Column(ingreso =>
                            {
                                PlantillaImpreso.Rotulo(ingreso, t["Ingresar en"]);
                                ingreso.Item().Text(cuenta.IbanFormateado).FontSize(9).SemiBold();
                                if (cuenta.Banco is { } banco)
                                {
                                    ingreso.Item().Text(banco).FontSize(9);
                                }

                                if (cuenta.Bic is { } bic)
                                {
                                    ingreso.Item().Text($"BIC (SWIFT): {bic}").FontSize(9);
                                }
                            });
                        }
                    });
                }

                PlantillaImpreso.EscribirNota(col, t["Observaciones"], factura.Observaciones);

                // Mención obligatoria (exención, inversión del sujeto pasivo, no sujeto, operación intracomunitaria…) cuando alguna línea la pide.
                PlantillaImpreso.EscribirMencion(col, t.MencionFiscal(factura.MencionFiscal));

                // Lo que la ley del impuesto sobre los envases de plástico manda decir (art. 82.9).
                PlantillaImpreso.EscribirMencion(col, factura.MencionPlastico);
            });

            pagina.Footer().Element(c => PlantillaImpreso.EscribirPie(c, emisor, textos: t));
        }));
    }

    /// <summary>Lo que cambian la base, el impuesto y el total con la rectificativa.</summary>
    private static string ImporteRectificacion(TextosImpreso t, string impuesto, ImportesFactura importe, FacturaDto factura)
    {
        List<string> trozos = [$"{t["Base imponible"]} {t.Numero(importe.Base)}", $"{impuesto} {t.Numero(importe.Iva)}"];
        if (importe.Recargo != 0m)
        {
            trozos.Add($"{t["Recargo de equivalencia"]} {t.Numero(importe.Recargo)}");
        }

        if (importe.Retencion != 0m)
        {
            trozos.Add($"{t.Con("Retención IRPF ({0})", t.Porcentaje(factura.PorcentajeIrpf))} {t.Numero(-importe.Retencion)}");
        }

        if (importe.Suplidos != 0m)
        {
            trozos.Add($"{t["Suplidos"]} {t.Numero(importe.Suplidos)}");
        }

        trozos.Add($"{t["Total"]} {t.Importe(importe.Total, factura.Divisa)}");
        return string.Join(" · ", trozos);
    }

    /// <summary>
    /// El QR de cotejo arriba, en el centro y antes que el contenido, como pide la AEAT. La leyenda solo la lleva un sistema VERI*FACTU
    /// (art. 20 de la Orden HAC/1177/2024); lo expedido para el servicio de pruebas dice que no tiene efectos.
    /// </summary>
    public QrImpreso? Qr(FacturaDto factura, EmpresaDto emisor) => QrDeCotejo(factura, emisor);

    private static QrImpreso? QrDeCotejo(FacturaDto factura, EmpresaDto emisor)
    {
        if (GenerarQr(factura, emisor) is not { } qr)
        {
            return null;
        }

        var verifactu = (factura.ModalidadRegistro ?? emisor.ModalidadFacturacion) == ModalidadFacturacion.Verifactu;
        return (verifactu, factura.RegistroDePruebas) switch
        {
            (false, _) => new QrImpreso(qr, RotuloQr),
            (_, true) => new QrImpreso(qr, RotuloQr, "VERI*FACTU · PRUEBAS", LeyendaPruebas),
            _ => new QrImpreso(qr, RotuloQr, "VERI*FACTU", LeyendaVerifactu),
        };
    }

    private const string RotuloQr = "QR tributario:";
    private const string LeyendaVerifactu = "Factura verificable en la sede electrónica de la AEAT";
    private const string LeyendaPruebas = "Documento de prueba, sin efectos fiscales";

    /// <summary>Un texto centrado también cuando ocupa varios renglones.</summary>
    private static TextSpanDescriptor Centrado(IContainer hueco, string? texto, float letra)
    {
        TextSpanDescriptor? escrito = null;
        hueco.Text(t =>
        {
            t.AlignCenter();
            escrito = t.Span(texto).FontSize(letra);
        });
        return escrito!;
    }

    private static void Fila(ColumnDescriptor col, string que, decimal cuanto, float letra = 7) => col.Item().Row(f =>
    {
        f.RelativeItem().Text(que).FontSize(letra);
        f.ConstantItem(70).AlignRight().Text($"{Redondeo.Formatear(cuanto)} €").FontSize(letra);
    });

    /// <summary>
    /// El papel de 80 mm del mostrador. Un ticket lleva lo que pide el Reglamento de facturación en su art. 7; una factura completa, lo del art. 6: además, el
    /// domicilio del cliente y el precio de cada unidad sin el impuesto.
    /// </summary>
    private static Document Rollo(FacturaDto factura, EmpresaDto emisor)
    {
        var impuesto = ContenidoLegalFactura.NombreImpuesto(factura);
        var esTicket = string.Equals(factura.Tipo, "Simplificada", StringComparison.OrdinalIgnoreCase);
        return Document.Create(contenedor =>
        {
            contenedor.Page(pagina =>
            {
                pagina.ContinuousSize(72, Unit.Millimetre);
                pagina.Margin(6, Unit.Millimetre);
                // Todo el texto del ticket en NEGRO: el gris no imprime bien en impresora térmica.
                pagina.DefaultTextStyle(x => PlantillaImpreso.Legible(x).FontSize(8).FontColor(Colors.Black));

                pagina.Content().Column(col =>
                {
                    col.Spacing(2);

                    // El QR de cotejo, lo primero (la AEAT lo pide antes que el contenido).
                    if (QrDeCotejo(factura, emisor) is { } qr)
                    {
                        col.Item().AlignCenter().Text(qr.Encima).FontSize(8);
                        col.Item().PaddingVertical(5).AlignCenter().Width(PlantillaImpreso.LadoQr, Unit.Millimetre).Image(qr.Imagen);
                        if (qr.Destacado is not null)
                        {
                            col.Item().AlignCenter().Text(qr.Destacado).Bold().FontSize(9);
                            Centrado(col.Item(), qr.Debajo, 7.5f);
                        }

                        col.Item().PaddingVertical(3).LineHorizontal(0.5f).LineColor(Colors.Black);
                    }

                    // Emblema: el logo de la empresa si lo hay; si no, la cesta por defecto.
                    if (emisor.LogoPng is { Length: > 0 } logo)
                    {
                        col.Item().AlignCenter().Height(38).Image(logo).FitHeight();
                    }
                    else
                    {
                        col.Item().AlignCenter().Width(32).Height(32).Svg(EmblemaTicket.Cesta).FitArea();
                    }

                    // Nombre completo, en una sola tipografía/tamaño, en negrita.
                    Centrado(col.Item().PaddingTop(2), emisor.RazonSocial, 13).Bold();
                    var dirTicket = PlantillaImpreso.LineaDireccion(emisor);
                    var cabecera = dirTicket is not null ? $"NIF {emisor.Nif} · {dirTicket}" : $"NIF {emisor.Nif}";
                    Centrado(col.Item(), cabecera, 7);
                    var contactoTicket = PlantillaImpreso.LineaContacto(emisor);
                    if (contactoTicket is not null) Centrado(col.Item(), contactoTicket, 7);
                    col.Item().PaddingVertical(3).LineHorizontal(0.5f).LineColor(Colors.Black);

                    if (ContenidoLegalFactura.EsAnulada(factura))
                    {
                        Centrado(col.Item(), esTicket ? "ANULADO" : "ANULADA", 12).Bold();
                    }

                    var hora = factura.Mostrador is { } vendida ? $" · {vendida.Hora:HH:mm}" : string.Empty;
                    Centrado(col.Item(), $"{(esTicket ? "Ticket" : ContenidoLegalFactura.Titulo(factura))} {factura.NumeroCompleto} · {factura.FechaEmision:dd/MM/yyyy}{hora}", 8);
                    if (string.Join(" · ", new[] { factura.Mostrador?.Caja, factura.Mostrador?.Atendio is { } atendio ? $"Le atendió {atendio}" : null }.OfType<string>()) is { Length: > 0 } donde)
                    {
                        Centrado(col.Item(), donde, 7);
                    }

                    if (ContenidoLegalFactura.TicketsSustituidos(factura) is { } tickets)
                    {
                        Centrado(col.Item(), $"En sustitución de {(factura.Canjeados.Count == 1 ? "la factura simplificada" : "las facturas simplificadas")} {tickets}", 7);
                    }

                    if (factura.Rectificacion is { } r)
                    {
                        Centrado(col.Item(), $"Rectifica a {(r.Facturas.Count == 1 ? "la factura" : "las facturas")} {string.Join(", ", r.Facturas.Select(f => $"{f.Numero} ({f.Fecha:dd/MM/yyyy})"))}", 7);
                        if (ContenidoLegalFactura.MotivoRectificacion(factura) is { } motivo)
                        {
                            Centrado(col.Item(), motivo, 7);
                        }

                        Centrado(col.Item(), r.Metodo == MetodoRectificacion.Diferencias ? "Rectificación por diferencias" : "Rectificación por sustitución", 7);
                    }

                    if (factura.ClienteId is not null)
                    {
                        col.Item().PaddingVertical(3).LineHorizontal(0.5f).LineColor(Colors.Black);
                        Centrado(col.Item(), string.IsNullOrWhiteSpace(factura.ClienteNif) ? factura.ClienteNombre : $"{factura.ClienteNombre} · {PlantillaImpreso.ConNif(factura.ClienteNif)}", 7);
                        // Con su NIF y su domicilio puede deducirse el IVA (Reglamento de facturación, art. 7.2).
                        if (!string.IsNullOrWhiteSpace(factura.ClienteNif))
                        {
                            foreach (var renglon in ContenidoLegalFactura.DomicilioDestinatario(factura))
                            {
                                Centrado(col.Item(), renglon, 7);
                            }
                        }
                    }

                    col.Item().PaddingVertical(3).LineHorizontal(0.5f).LineColor(Colors.Black);

                    foreach (var linea in factura.Lineas)
                    {
                        // Nombre + importe final (negrita) y, debajo, cantidad × precio con IVA y el % de IVA.
                        var precioFinalUnidad = linea.PrecioUnitario * (1 + (linea.PorcentajeIva / 100m));
                        var descuento = linea.PorcentajeDescuento != 0m ? $" · dto. {ContenidoLegalFactura.Porcentaje(linea.PorcentajeDescuento)}" : string.Empty;
                        col.Item().Row(fila =>
                        {
                            fila.RelativeItem().Text(linea.Descripcion).Bold();
                            fila.ConstantItem(70).AlignRight().Text($"{Redondeo.Formatear(linea.Base + linea.CuotaIva)} €").Bold();
                        });
                        col.Item().Row(fila =>
                        {
                            var sinImpuesto = esTicket ? string.Empty : $" · sin {impuesto} {Redondeo.FormatearPrecio(linea.PrecioUnitario)} €";
                            fila.RelativeItem().Text($"{TextosImpreso.Espanol.Cantidad(linea.Cantidad)} × {Redondeo.Formatear(precioFinalUnidad)} €{descuento}{sinImpuesto}").FontSize(7);
                            fila.ConstantItem(70).AlignRight().Text($"{Impuesto.NombreDe([linea.CodigoIva])} {ContenidoLegalFactura.Porcentaje(linea.PorcentajeIva)}").FontSize(7);
                        });
                        if (PlantillaImpreso.SuReferencia(TextosImpreso.Espanol, linea.ReferenciaCliente) is { } suya)
                        {
                            col.Item().Text(suya).FontSize(7);
                        }

                        foreach (var componente in PlantillaImpreso.Desglose(TextosImpreso.Espanol, linea.Kit, linea.Cantidad))
                        {
                            col.Item().PaddingLeft(6).Text(componente).FontSize(7);
                        }
                    }

                    col.Item().PaddingVertical(3).LineHorizontal(0.5f).LineColor(Colors.Black);

                    // Con varios tipos, la base y la cuota de cada uno (arts. 6.2 y 7.1).
                    var tipos = ContenidoLegalFactura.CuadroImpuestos(factura);
                    if (tipos.Count > 1)
                    {
                        foreach (var tipo in tipos)
                        {
                            var suyo = $"{(tipo.EsIgic ? "IGIC" : "IVA")} {ContenidoLegalFactura.Porcentaje(tipo.PorcentajeIva)}";
                            Fila(col, $"{suyo} de {Redondeo.Formatear(tipo.Base)} €", tipo.CuotaIva);
                            if (tipo.CuotaRecargo != 0m)
                            {
                                Fila(col, $"Recargo {ContenidoLegalFactura.Porcentaje(tipo.PorcentajeRecargo)} de {Redondeo.Formatear(tipo.Base)} €", tipo.CuotaRecargo);
                            }
                        }
                    }

                    Fila(col, "Base imponible", factura.BaseImponible);
                    Fila(col, $"Cuota {impuesto}", factura.CuotaIva);
                    if (factura.RecargoTotal != 0m)
                    {
                        Fila(col, "Recargo de equivalencia", factura.RecargoTotal);
                    }

                    col.Item().PaddingTop(3).BorderTop(1.4f).BorderColor(Colors.Black).PaddingTop(3).Row(f =>
                    {
                        f.RelativeItem().Text("TOTAL").Bold().FontSize(13);
                        f.ConstantItem(80).AlignRight().Text($"{Redondeo.Formatear(factura.Total)} €").Bold().FontSize(13);
                    });
                    col.Item().AlignCenter().Text($"{impuesto} incluido{(impuesto == "Impuestos" ? "s" : string.Empty)}").FontSize(7);
                    if (factura.Mostrador is { } venta)
                    {
                        col.Item().PaddingVertical(3).LineHorizontal(0.5f).LineColor(Colors.Black);
                        foreach (var cobro in venta.Cobros)
                        {
                            Fila(col, cobro.Metodo, cobro.Importe, 8);
                            if (cobro.Entregado is { } entregado)
                            {
                                Fila(col, "Entregado", entregado);
                                Fila(col, "Cambio", cobro.Cambio, 8);
                            }
                        }

                        if (venta.Pendiente > 0m)
                        {
                            Fila(col, "Pendiente de cobro", venta.Pendiente, 8);
                            Centrado(col.Item(), $"Vence el {factura.FechaVencimiento:dd/MM/yyyy}", 7);
                        }
                    }

                    if (!string.IsNullOrWhiteSpace(factura.MencionFiscal))
                    {
                        Centrado(col.Item().PaddingTop(3), factura.MencionFiscal, 7).Italic();
                    }

                    if (!string.IsNullOrWhiteSpace(factura.MencionPlastico))
                    {
                        Centrado(col.Item().PaddingTop(3), factura.MencionPlastico, 7).Italic();
                    }

                    col.Item().PaddingVertical(4).LineHorizontal(0.5f).LineColor(Colors.Black);
                    Centrado(col.Item(), string.IsNullOrWhiteSpace(emisor.TextoPie) ? "Gracias por su compra" : emisor.TextoPie, 11).Bold();
                    col.Item().AlignCenter().PaddingTop(4).Text("Emitido con Core Evolution · Map Technology").FontSize(7);
                });
            });
        });
    }
}
