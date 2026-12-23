using System.Globalization;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>
/// Genera el PDF de una carta de porte con QuestPDF. Lleva los datos del documento de control del transporte por
/// carretera (Orden FOM/2861/2012): cargador contractual y transportista efectivo con NIF y domicilio, origen y destino,
/// naturaleza y peso de la mercancía y matrícula del vehículo y del semirremolque; además, el destinatario, el conductor,
/// las fechas, los portes y la temperatura. Con mercancías peligrosas es también el documento de transporte del ADR (5.4.1): su
/// descripción, la cantidad total de cada una y lo que suman por categoría de transporte (1.1.3.6).
/// Con el DeCA emitido lleva lo que pide la Resolución de 5 de junio de 2026: el código QR con su dirección, la fecha y la hora de
/// creación y de modificación entre los metadatos del PDF y, si cambia algo, el motivo y el dato antiguo tachado.
/// </summary>
internal sealed class GeneradorPdfCartaPorteQuestPdf : IGeneradorPdfCartaPorte, IGeneradorDeca
{
    // Números a la española (miles con punto, decimales con coma) sin depender de las culturas instaladas.
    private static readonly NumberFormatInfo Es = new() { NumberDecimalSeparator = ",", NumberGroupSeparator = "." };

    private readonly IReloj _reloj;

    public GeneradorPdfCartaPorteQuestPdf(IReloj reloj) => _reloj = reloj;

    public byte[] CodigoQr(string url)
    {
        using var generador = new QRCodeGenerator();
        return new PngByteQRCode(generador.CreateQrCode(url, QRCodeGenerator.ECCLevel.M)).GetGraphic(12);
    }

    public byte[] Prueba() =>
        Document.Create(contenedor => contenedor.Page(pagina =>
        {
            pagina.Size(PageSizes.A5.Landscape());
            pagina.Margin(36);
            pagina.DefaultTextStyle(x => PlantillaImpreso.Legible(x).FontSize(12));
            pagina.Content().AlignMiddle().Column(col =>
            {
                col.Spacing(8);
                col.Item().Text("La dirección de descarga funciona").Bold().FontSize(18);
                col.Item().Text("Si has abierto este PDF desde un móvil con la wifi quitada, cualquiera que lea el código QR de un DeCA podrá descargarlo.");
                col.Item().Text("Es una prueba: no es un documento de control.").FontColor(Colors.Grey.Darken2);
            });
        })).GeneratePdf();

    public byte[] Generar(CartaPorteDto carta, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(carta);
        ArgumentNullException.ThrowIfNull(emisor);

        var deca = carta.Deca;
        var qr = deca is null ? null : CodigoQr(deca.Url);
        var color = PlantillaImpreso.ColorMarca(emisor);
        var anulada = carta.Estado == EstadoCartaPorte.Anulada;
        var deControl = carta.Modalidad == ModalidadTransporte.Carretera && carta.ExencionDeca == ExencionDeca.Ninguna;
        var documento = Document.Create(contenedor =>
        {
            contenedor.Page(pagina =>
            {
                pagina.Size(PageSizes.A4);
                pagina.Margin(36);
                pagina.DefaultTextStyle(x => PlantillaImpreso.Legible(x).FontSize(9.5f));

                pagina.Header().Row(fila =>
                {
                    fila.RelativeItem().Column(col => PlantillaImpreso.EscribirEmisor(col, emisor, color));
                    fila.ConstantItem(deca is null ? 240 : 190).AlignRight().Column(col =>
                    {
                        col.Item().AlignRight().Text(deca is null ? "CARTA DE PORTE" : "DeCA").Bold().FontSize(16).FontColor(color);
                        if (Subtitulo(carta) is { } subtitulo)
                        {
                            col.Item().AlignRight().Text(subtitulo).FontSize(7.5f).FontColor(Colors.Grey.Darken2);
                        }

                        col.Item().AlignRight().Text($"{(deca is null ? string.Empty : "Carta de porte ")}Nº {carta.NumeroCompleto}").SemiBold();
                        col.Item().AlignRight().Text($"Expedición: {carta.FechaExpedicion:dd/MM/yyyy}");
                        if (carta.AlbaranNumero is { } albaran)
                        {
                            col.Item().AlignRight().Text($"Albarán: {albaran}");
                        }

                        if (deca is not null)
                        {
                            col.Item().AlignRight().Text($"Emitido: {Momento(deca.EmitidoEn)}").FontSize(8.5f);
                            if (deca.ModificadoEn is { } modificado)
                            {
                                col.Item().AlignRight().Text($"Modificado: {Momento(modificado)}").FontSize(8.5f);
                            }
                        }

                        if (anulada)
                        {
                            col.Item().AlignRight().Text(deca is null ? "ANULADA" : "ANULADO").Bold().FontSize(12).FontColor(Colors.Red.Darken2);
                        }
                    });
                    if (qr is not null)
                    {
                        fila.ConstantItem(8);
                        fila.ConstantItem(32, Unit.Millimetre).Image(qr);
                    }
                });

                pagina.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(8);

                    if (anulada)
                    {
                        col.Item().Border(1).BorderColor(Colors.Red.Lighten2).Background(Colors.Red.Lighten5).Padding(6).Text(t =>
                        {
                            t.Span($"Anulad{(deca is null ? "a" : "o")}{(carta.AnuladaEn is { } en ? $" el {_reloj.Zona.Dia(en):dd/MM/yyyy}" : string.Empty)}. ").Bold().FontColor(Colors.Red.Darken2);
                            t.Span($"Motivo: {carta.MotivoAnulacion?.TrimEnd('.', ' ')}. No ampara ningún transporte.");
                        });
                    }
                    else if (carta.DatosPendientes.Count > 0 || carta.EstadoDeca == EstadoDeca.Pendiente)
                    {
                        col.Item().Border(1).BorderColor(Colors.Orange.Lighten2).Background(Colors.Orange.Lighten5).Padding(6).Column(c =>
                        {
                            if (carta.EstadoDeca == EstadoDeca.Pendiente)
                            {
                                c.Item().Text("Sin DeCA emitido: esta copia no vale como documento de control del transporte.").Bold();
                            }

                            if (carta.DatosPendientes.Count > 0)
                            {
                                c.Item().Text(t =>
                                {
                                    t.Span("Datos pendientes: ").Bold();
                                    t.Span(string.Join(", ", carta.DatosPendientes) + ".");
                                });
                            }
                        });
                    }

                    // Partes del transporte.
                    col.Item().Row(fila =>
                    {
                        Caja(fila.RelativeItem(), deControl ? "Cargador contractual" : "Cargador", color, c =>
                        {
                            c.Item().Text(carta.RemitenteNombre).SemiBold();
                            Dato(c, "NIF", carta.RemitenteNif);
                            Linea(c, carta.RemitenteDomicilio);
                        });
                        fila.ConstantItem(8);
                        Caja(fila.RelativeItem(), "Destinatario", color, c =>
                        {
                            c.Item().Text(carta.DestinatarioNombre).SemiBold();
                            Dato(c, "NIF", carta.DestinatarioNif);
                            Linea(c, carta.DestinatarioDomicilio);
                        });
                        fila.ConstantItem(8);
                        Caja(fila.RelativeItem(), carta.Modalidad == ModalidadTransporte.Agencia ? "Agencia de transporte" : deControl ? "Transportista efectivo" : "Transportista", color, c =>
                        {
                            c.Item().Text(Texto(carta.TransportistaNombre)).SemiBold();
                            Dato(c, "NIF", carta.TransportistaNif);
                            Linea(c, carta.TransportistaDomicilio);
                            Dato(c, "Autorización", carta.TransportistaAutorizacion);
                            Linea(c, carta.Modalidad switch
                            {
                                ModalidadTransporte.Agencia => "Contrata con el transportista efectivo y hace su documento de control",
                                ModalidadTransporte.MediosPropios => "Medios propios (transporte privado complementario)",
                                _ => null,
                            });
                        });
                    });

                    // Vehículo, semirremolque y conductor.
                    col.Item().Row(fila =>
                    {
                        Caja(fila.RelativeItem(), "Vehículo (matrícula)", color, c =>
                        {
                            c.Item().Text(Texto(carta.Matricula)).SemiBold().FontSize(11);
                            Linea(c, carta.VehiculoDescripcion);
                            Dato(c, "Autorización especial", carta.AutorizacionEspecial);
                        });
                        fila.ConstantItem(8);
                        Caja(fila.RelativeItem(), "Semirremolque o remolque", color, c =>
                        {
                            c.Item().Text(Texto(carta.MatriculaRemolque)).SemiBold().FontSize(11);
                            Linea(c, carta.RemolqueDescripcion);
                        });
                        fila.ConstantItem(8);
                        Caja(fila.RelativeItem(), "Conductor", color, c =>
                        {
                            c.Item().Text(Texto(carta.ConductorNombre)).SemiBold();
                            Dato(c, "DNI/NIE", carta.ConductorDocumento);
                            Dato(c, "Certificado ADR hasta", carta.Adr is null ? null : carta.ConductorAdrHasta?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
                        });
                    });

                    // Ruta y condiciones.
                    col.Item().Row(fila =>
                    {
                        Caja(fila.RelativeItem(), "Lugar de origen (carga)", color, c => c.Item().Text(Texto(carta.LugarOrigen)));
                        fila.ConstantItem(8);
                        Caja(fila.RelativeItem(), "Lugar de destino (entrega)", color, c => c.Item().Text(Texto(carta.LugarDestino)));
                        fila.ConstantItem(8);
                        Caja(fila.RelativeItem(), "Fechas y condiciones", color, c =>
                        {
                            Dato(c, "Carga", carta.FechaCarga?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
                            Dato(c, "Entrega", carta.FechaEntrega?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
                            Dato(c, "Portes", carta.Portes switch
                            {
                                PortesFactura.Pagados => "pagados",
                                PortesFactura.Debidos => "debidos",
                                _ => null,
                            });
                            Dato(c, "Temperatura", carta.Temperatura);
                        });
                    });

                    // Naturaleza y peso de la mercancía.
                    var conVolumen = carta.TotalVolumenM3 is not null;
                    col.Item().Table(tabla =>
                    {
                        tabla.ColumnsDefinition(cols =>
                        {
                            cols.RelativeColumn();
                            cols.ConstantColumn(85);
                            cols.ConstantColumn(60);
                            cols.ConstantColumn(45);
                            cols.ConstantColumn(60);
                            if (conVolumen)
                            {
                                cols.ConstantColumn(50);
                            }
                        });

                        tabla.Header(h =>
                        {
                            Cabecera(h.Cell(), color).Text("Mercancía").Bold();
                            Cabecera(h.Cell(), color).Text("Lote").Bold();
                            Cabecera(h.Cell(), color).Text("Embalaje").Bold();
                            Cabecera(h.Cell(), color).AlignRight().Text("Bultos").Bold();
                            Cabecera(h.Cell(), color).AlignRight().Text("Peso (kg)").Bold();
                            if (conVolumen)
                            {
                                Cabecera(h.Cell(), color).AlignRight().Text("Vol. (m³)").Bold();
                            }
                        });

                        foreach (var l in carta.Lineas)
                        {
                            Celda(tabla.Cell()).Column(c => Mercancia(c, l));
                            Celda(tabla.Cell()).Text(l.Lote ?? string.Empty);
                            Celda(tabla.Cell()).Text(l.Embalaje ?? string.Empty);
                            Celda(tabla.Cell()).AlignRight().Text(l.Bultos.ToString("N0", Es));
                            Celda(tabla.Cell()).AlignRight().Text(Peso(l.PesoKg));
                            if (conVolumen)
                            {
                                Celda(tabla.Cell()).AlignRight().Text(l.VolumenM3 is { } v ? Peso(v) : string.Empty);
                            }
                        }

                        tabla.Cell().ColumnSpan(3).Padding(4).Text("Total").Bold();
                        tabla.Cell().Padding(4).AlignRight().Text(carta.TotalBultos.ToString("N0", Es)).Bold();
                        tabla.Cell().Padding(4).AlignRight().Text(Peso(carta.TotalPesoKg)).Bold();
                        if (conVolumen)
                        {
                            tabla.Cell().Padding(4).AlignRight().Text(Peso(carta.TotalVolumenM3!.Value)).Bold();
                        }
                    });

                    if (carta.Adr is { } adr && (adr.Categorias.Count > 0 || adr.KilosLimitada > 0))
                    {
                        Caja(col.Item().ShowEntire(), "Mercancías peligrosas (ADR)", color, c => Peligrosas(c, adr));
                    }

                    if (!string.IsNullOrWhiteSpace(carta.Observaciones))
                    {
                        col.Item().Column(c =>
                        {
                            c.Item().Text("Observaciones").Bold().FontColor(color);
                            c.Item().Text(carta.Observaciones!);
                        });
                    }

                    if (deca is { Cambios.Count: > 0 })
                    {
                        Caja(col.Item(), "Modificaciones después de emitirlo", color, c => Modificaciones(c, deca));
                    }

                    col.Item().PaddingTop(14).ShowEntire().Row(fila =>
                    {
                        // El DeCA no se firma: vale sin firma (apartado cuarto de la resolución).
                        if (deca is null)
                        {
                            Firma(fila.RelativeItem(), "Firma del cargador");
                            fila.ConstantItem(20);
                            Firma(fila.RelativeItem(), "Firma del transportista");
                        }
                        else
                        {
                            fila.RelativeItem(2);
                        }

                        fila.ConstantItem(20);
                        Firma(fila.RelativeItem(), "Recibí del destinatario (fecha y hora)");
                    });
                });

                pagina.Footer().Column(c =>
                {
                    if (deca is not null)
                    {
                        c.Item().AlignCenter().Text(t =>
                        {
                            t.DefaultTextStyle(x => x.FontSize(7.5f).FontColor(Colors.Grey.Darken1));
                            t.Span("Se descarga en ");
                            t.Hyperlink(deca.Url, deca.Url);
                            t.Span($" hasta el {deca.DescargaHasta:dd/MM/yyyy}. El conductor lo lleva en el móvil o impreso, con su código QR.");
                        });
                    }
                    else if (deControl)
                    {
                        c.Item().AlignCenter().Text("Un ejemplar para el cargador y otro para el transportista. Se conserva durante un año desde la fecha del transporte.")
                            .FontSize(7.5f).FontColor(Colors.Grey.Darken1);
                    }

                    c.Item().AlignCenter().Text(txt => PlantillaImpreso.EscribirPie(txt, emisor));
                });
            });
        });

        return (deca is null ? documento : documento.WithMetadata(new DocumentMetadata
        {
            Title = $"DeCA {carta.NumeroCompleto}",
            Author = emisor.RazonSocial,
            Subject = "Documento electrónico de control administrativo del transporte de mercancías por carretera",
            Creator = "Core Evolution",
            CreationDate = _reloj.Zona.Hora(deca.EmitidoEn),
            ModifiedDate = _reloj.Zona.Hora(deca.ModificadoEn ?? deca.EmitidoEn),
        })).GeneratePdf();
    }

    private static string? Subtitulo(CartaPorteDto carta) => carta switch
    {
        { Deca: not null } => "Documento electrónico de control administrativo",
        { Modalidad: ModalidadTransporte.Agencia } => null,
        { Modalidad: ModalidadTransporte.MediosPropios } => "Transporte con medios propios",
        { ExencionDeca: ExencionDeca.Internacional } => "Transporte internacional: el documento de control es la carta CMR",
        { ExencionDeca: ExencionDeca.Paqueteria } => "Paquetería, sin documento de control (Orden FOM/2861/2012, art. 2.1.d)",
        { ExencionDeca: ExencionDeca.SinAutorizacion } => "Vehículo sin autorización, sin documento de control (Orden FOM/2861/2012, art. 2.1.a)",
        { ExencionDeca: ExencionDeca.Mudanza } => "Mudanza, sin documento de control (Orden FOM/2861/2012, art. 2.1.b)",
        { ExencionDeca: ExencionDeca.VehiculosAveriados } => "Vehículos averiados o accidentados, sin documento de control (Orden FOM/2861/2012, art. 2.1.c)",
        { EstadoDeca: EstadoDeca.Pendiente } => null,
        _ => "Documento de control del transporte (Orden FOM/2861/2012)",
    };

    private string Momento(DateTimeOffset instante) => _reloj.Zona.Hora(instante).ToString("dd/MM/yyyy HH:mm", CultureInfo.InvariantCulture);

    // «Se conservarán los datos antiguos indicando claramente que ya no son válidos» (apartado quinto.1).
    private void Modificaciones(ColumnDescriptor c, DecaDto deca)
    {
        foreach (var g in deca.Cambios.GroupBy(x => x.Version))
        {
            c.Item().PaddingTop(2).Text(t =>
            {
                t.Span(Momento(g.First().Momento)).SemiBold();
                t.Span($" · Motivo: {g.First().Motivo}");
            });
            foreach (var x in g)
            {
                c.Item().PaddingLeft(8).Text(t =>
                {
                    t.DefaultTextStyle(s => s.FontSize(8.5f));
                    t.Span($"{x.Dato}: ").FontColor(Colors.Grey.Darken2);
                    if (x.Antes is not null)
                    {
                        t.Span(x.Antes).Strikethrough();
                        t.Span(" (ya no es válido)").FontColor(Colors.Red.Darken2);
                    }
                    else
                    {
                        t.Span("no constaba").Italic();
                    }

                    t.Span(" → ");
                    t.Span(x.Ahora ?? "se quita").SemiBold();
                });
            }
        }
    }

    private static void Mercancia(ColumnDescriptor c, LineaCartaPorteDto l)
    {
        c.Item().Text(l.Descripcion);
        if (l.Cantidad is { } cantidad && l.Unidad is not null)
        {
            c.Item().Text($"{Numero(cantidad)} {CantidadEscrita.Unidad(cantidad, l.Unidad)}").FontSize(8.5f).FontColor(Colors.Grey.Darken2);
        }

        if (l.Adr is not { } adr)
        {
            return;
        }

        c.Item().Text(t =>
        {
            t.Span(adr.Texto ?? string.Empty).SemiBold();
            if (adr.Cantidad is { } litrosOKilos)
            {
                t.Span($" · {Numero(litrosOKilos)} {Medida(adr.Medida)}").SemiBold();
            }
        });
        if (adr.Regimen != RegimenAdr.Completo)
        {
            c.Item().Text(adr.Regimen == RegimenAdr.CantidadLimitada ? "Cantidades limitadas (LQ)" : "No sometida al resto del ADR: disposición especial 375").FontSize(8.5f);
        }
    }

    private static void Peligrosas(ColumnDescriptor c, ResumenAdrCarta adr)
    {
        foreach (var g in adr.Categorias)
        {
            var lleva = new[] { g.Litros > 0 ? $"{Numero(g.Litros)} litros" : null, g.Kilos > 0 ? $"{Numero(g.Kilos)} kg" : null }.Where(x => x is not null);
            c.Item().Text($"Categoría de transporte {g.Categoria}: {string.Join(" y ", lleva)}{(g.Puntos is { } p ? $" · valor calculado {Numero(p)}" : string.Empty)}");
        }

        if (adr.Categorias.Count > 0)
        {
            c.Item().Text(adr.PideAdr
                ? $"Total: {Numero(adr.Puntos)}. Supera los límites de exención de 1.1.3.6: se cumple todo el ADR."
                : $"Total: {Numero(adr.Puntos)}. Carga que no supera los límites de exención de 1.1.3.6.").SemiBold();
        }

        if (adr.KilosLimitada > 0)
        {
            c.Item().Text($"En cantidades limitadas (LQ): {Peso(adr.KilosLimitada)} kg brutos.");
        }
    }

    private static string Medida(MedidaAdr medida) => medida == MedidaAdr.Litros ? "litros" : "kg";

    private static string Numero(decimal n) => n.ToString("#,##0.####", Es);

    private static void Caja(IContainer contenedor, string titulo, Color color, Action<ColumnDescriptor> contenido) =>
        contenedor.Border(1).BorderColor(Colors.Grey.Lighten2).Padding(6).Column(c =>
        {
            c.Spacing(1);
            c.Item().Text(titulo).Bold().FontSize(8.5f).FontColor(color);
            contenido(c);
        });

    private static void Dato(ColumnDescriptor c, string etiqueta, string? valor)
    {
        if (!string.IsNullOrWhiteSpace(valor))
        {
            c.Item().Text(t =>
            {
                t.Span($"{etiqueta}: ").FontColor(Colors.Grey.Darken2);
                t.Span(valor);
            });
        }
    }

    private static void Linea(ColumnDescriptor c, string? valor)
    {
        if (!string.IsNullOrWhiteSpace(valor))
        {
            c.Item().Text(valor);
        }
    }

    private static string Texto(string? valor) => string.IsNullOrWhiteSpace(valor) ? "—" : valor;

    private static string Peso(decimal kg) => kg.ToString("#,##0.###", Es);

    private static IContainer Cabecera(IContainer celda, Color color) => celda.BorderBottom(1).BorderColor(color).Padding(4);

    private static IContainer Celda(IContainer celda) => celda.BorderBottom(1).BorderColor(Colors.Grey.Lighten3).Padding(4);

    private static void Firma(IContainer contenedor, string texto) =>
        contenedor.Column(c =>
        {
            c.Item().Text(texto).FontColor(Colors.Grey.Darken1);
            c.Item().PaddingTop(30).LineHorizontal(1).LineColor(Colors.Grey.Lighten1);
        });
}
