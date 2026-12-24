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
/// Con varios envíos lleva aparte, de cada uno, su destinatario, su origen y su destino, y la naturaleza y el peso de su mercancía
/// (apartado sexto de la Resolución de 5 de junio de 2026).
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
                col.Item().Text("Es una prueba: no es un documento de control.").FontColor(PlantillaImpreso.Gris);
            });
        })).GeneratePdf();

    public byte[] Generar(CartaPorteDto carta, EmpresaDto emisor)
    {
        ArgumentNullException.ThrowIfNull(carta);
        ArgumentNullException.ThrowIfNull(emisor);

        var deca = carta.Deca;
        var color = PlantillaImpreso.ColorMarca(emisor);
        var anulada = carta.Estado == EstadoCartaPorte.Anulada;
        var deControl = carta.Modalidad == ModalidadTransporte.Carretera && carta.ExencionDeca == ExencionDeca.Ninguna;
        var unico = carta.Envios is [var solo] ? solo : null;
        var documento = Document.Create(contenedor =>
        {
            contenedor.Page(pagina =>
            {
                PlantillaImpreso.Hoja(pagina, 36);

                pagina.Header().Element(c => PlantillaImpreso.EscribirCabecera(c, emisor, color,
                    new TituloImpreso(deca is null ? "Carta de porte" : "DeCA", carta.NumeroCompleto, $"{carta.FechaExpedicion:dd/MM/yyyy}")
                    {
                        Anulado = anulada ? deca is null ? "Anulada" : "Anulado" : null,
                        Notas = Notas(carta, unico),
                    },
                    deca is null ? null : new QrImpreso(CodigoQr(deca.Url), "Código de control")));

                pagina.Content().PaddingTop(12).Column(col =>
                {
                    col.Spacing(8);

                    if (anulada)
                    {
                        PlantillaImpreso.EscribirAviso(col, PlantillaImpreso.Rojo, t =>
                        {
                            t.Span($"Anulad{(deca is null ? "a" : "o")}{(carta.AnuladaEn is { } en ? $" el {_reloj.Zona.Dia(en):dd/MM/yyyy}" : string.Empty)}. ").Bold().FontColor(PlantillaImpreso.Rojo);
                            t.Span($"Motivo: {carta.MotivoAnulacion?.TrimEnd('.', ' ')}. No ampara ningún transporte.");
                        });
                    }
                    else if (carta.DatosPendientes.Count > 0 || carta.EstadoDeca == EstadoDeca.Pendiente)
                    {
                        PlantillaImpreso.EscribirAviso(col, Colors.Orange.Darken2, t =>
                        {
                            if (carta.EstadoDeca == EstadoDeca.Pendiente)
                            {
                                t.Line("Sin DeCA emitido: esta copia no vale como documento de control del transporte.").Bold();
                            }

                            if (carta.DatosPendientes.Count > 0)
                            {
                                t.Span("Datos pendientes: ").Bold();
                                t.Span(string.Join(", ", carta.DatosPendientes) + ".");
                            }
                        });
                    }

                    // Partes del transporte.
                    col.Item().Row(fila =>
                    {
                        PlantillaImpreso.Caja(fila.RelativeItem(), deControl ? "Cargador contractual" : "Cargador", c =>
                        {
                            c.Item().Text(carta.RemitenteNombre).SemiBold();
                            PlantillaImpreso.Dato(c, "NIF", carta.RemitenteNif);
                            PlantillaImpreso.Renglon(c, carta.RemitenteDomicilio);
                        });
                        fila.ConstantItem(8);
                        if (unico is not null)
                        {
                            PlantillaImpreso.Caja(fila.RelativeItem(), "Destinatario", c => Destinatario(c, unico));
                            fila.ConstantItem(8);
                        }

                        PlantillaImpreso.Caja(fila.RelativeItem(), carta.Modalidad == ModalidadTransporte.Agencia ? "Agencia de transporte" : deControl ? "Transportista efectivo" : "Transportista", c =>
                        {
                            c.Item().Text(Texto(carta.TransportistaNombre)).SemiBold();
                            PlantillaImpreso.Dato(c, "NIF", carta.TransportistaNif);
                            PlantillaImpreso.Renglon(c, carta.TransportistaDomicilio);
                            PlantillaImpreso.Dato(c, "Autorización", carta.TransportistaAutorizacion);
                            PlantillaImpreso.Renglon(c, carta.Modalidad switch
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
                        PlantillaImpreso.Caja(fila.RelativeItem(), "Vehículo (matrícula)", c =>
                        {
                            c.Item().Text(Texto(carta.Matricula)).SemiBold().FontSize(11);
                            PlantillaImpreso.Renglon(c, carta.VehiculoDescripcion);
                            PlantillaImpreso.Dato(c, "Autorización especial", carta.AutorizacionEspecial);
                        });
                        fila.ConstantItem(8);
                        PlantillaImpreso.Caja(fila.RelativeItem(), "Semirremolque o remolque", c =>
                        {
                            c.Item().Text(Texto(carta.MatriculaRemolque)).SemiBold().FontSize(11);
                            PlantillaImpreso.Renglon(c, carta.RemolqueDescripcion);
                        });
                        fila.ConstantItem(8);
                        PlantillaImpreso.Caja(fila.RelativeItem(), "Conductor", c =>
                        {
                            c.Item().Text(Texto(carta.ConductorNombre)).SemiBold();
                            PlantillaImpreso.Dato(c, "DNI/NIE", carta.ConductorDocumento);
                            PlantillaImpreso.Dato(c, "Certificado ADR hasta", carta.Adr is null ? null : carta.ConductorAdrHasta?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
                        });
                    });

                    // Ruta y condiciones.
                    col.Item().Row(fila =>
                    {
                        PlantillaImpreso.Caja(fila.RelativeItem(), "Lugar de origen (carga)", c =>
                        {
                            c.Item().Text(Texto(carta.LugarOrigen));
                            PlantillaImpreso.Renglon(c, unico is null && carta.Envios.Any(e => e.LugarOrigen is not null) ? "Salvo los envíos que dicen otro" : null);
                        });
                        fila.ConstantItem(8);
                        PlantillaImpreso.Caja(fila.RelativeItem(), "Lugar de destino (entrega)", c => c.Item().Text(unico is null ? "El de cada envío" : Texto(unico.LugarDestino)));
                        fila.ConstantItem(8);
                        PlantillaImpreso.Caja(fila.RelativeItem(), "Fechas y condiciones", c =>
                        {
                            PlantillaImpreso.Dato(c, "Carga", carta.FechaCarga?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
                            PlantillaImpreso.Dato(c, "Entrega", carta.FechaEntrega?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
                            PlantillaImpreso.Dato(c, "Portes", Portes(carta.Portes));
                            PlantillaImpreso.Dato(c, "Temperatura", carta.Temperatura);
                        });
                    });

                    // Naturaleza y peso de la mercancía.
                    if (unico is not null)
                    {
                        Mercancias(col.Item(), unico.Lineas, carta.TotalBultos, carta.TotalPesoKg, carta.TotalVolumenM3, "Total");
                    }
                    else
                    {
                        foreach (var (envio, i) in carta.Envios.Select((e, i) => (e, i)))
                        {
                            Envio(col.Item(), envio, $"Envío {i + 1} de {carta.Envios.Count}");
                        }

                        col.Item().ShowEntire().Background(PlantillaImpreso.Banda).Padding(6).AlignRight()
                            .Text($"Total del transporte: {Bultos(carta.TotalBultos)} · {Peso(carta.TotalPesoKg)} kg{(carta.TotalVolumenM3 is { } m3 ? $" · {Peso(m3)} m³" : string.Empty)}").Bold();
                    }

                    if (carta.Adr is { } adr && (adr.Categorias.Count > 0 || adr.KilosLimitada > 0))
                    {
                        PlantillaImpreso.Caja(col.Item().ShowEntire(), "Mercancías peligrosas (ADR)", c => Peligrosas(c, adr));
                    }

                    PlantillaImpreso.EscribirNota(col, "Observaciones", carta.Observaciones);

                    if (deca is { Cambios.Count: > 0 })
                    {
                        PlantillaImpreso.Caja(col.Item(), "Modificaciones después de emitirlo", c => Modificaciones(c, deca));
                    }

                    col.Item().PaddingTop(14).ShowEntire().Row(fila =>
                    {
                        // El DeCA no se firma: vale sin firma (apartado cuarto de la resolución).
                        if (deca is null)
                        {
                            PlantillaImpreso.EscribirFirma(fila.RelativeItem(), "Firma del cargador");
                            fila.ConstantItem(20);
                            PlantillaImpreso.EscribirFirma(fila.RelativeItem(), "Firma del transportista");
                        }
                        else
                        {
                            fila.RelativeItem(2);
                        }

                        // Con varios envíos, cada uno lleva el recibí de su destinatario.
                        if (unico is not null)
                        {
                            fila.ConstantItem(20);
                            PlantillaImpreso.EscribirFirma(fila.RelativeItem(), "Recibí del destinatario (fecha y hora)");
                        }
                    });
                });

                pagina.Footer().Column(c =>
                {
                    if (deca is not null)
                    {
                        c.Item().Text(t =>
                        {
                            t.DefaultTextStyle(x => x.FontSize(8).FontColor(PlantillaImpreso.Gris));
                            t.Span("Se descarga en ");
                            t.Hyperlink(deca.Url, deca.Url);
                            t.Span($" hasta el {deca.DescargaHasta:dd/MM/yyyy}. El conductor lo lleva en el móvil o impreso, con su código QR.");
                        });
                    }
                    else if (deControl)
                    {
                        c.Item().Text("Un ejemplar para el cargador y otro para el transportista. Se conserva durante un año desde la fecha del transporte.").FontSize(8).FontColor(PlantillaImpreso.Gris);
                    }

                    c.Item().Element(p => PlantillaImpreso.EscribirPie(p, emisor));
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

    /// <summary>Lo que va debajo del número: qué documento es ante la ley, con qué se entrega y cuándo se emitió.</summary>
    private List<string> Notas(CartaPorteDto carta, EnvioCartaDto? unico)
    {
        var notas = new List<string>();
        if (Subtitulo(carta) is { } subtitulo)
        {
            notas.Add(subtitulo);
        }

        notas.AddRange(unico is null ? [$"{carta.Envios.Count} envíos"] : Documentos(unico));
        if (carta.Deca is { } deca)
        {
            notas.Add($"Emitido: {Momento(deca.EmitidoEn)}");
            if (deca.ModificadoEn is { } modificado)
            {
                notas.Add($"Modificado: {Momento(modificado)}");
            }
        }

        return notas;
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
                    t.Span($"{x.Dato}: ").FontColor(PlantillaImpreso.Gris);
                    if (x.Antes is not null)
                    {
                        t.Span(x.Antes).Strikethrough();
                        t.Span(" (ya no es válido)").FontColor(PlantillaImpreso.Rojo);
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

    /// <summary>Con qué se entrega y cómo lo identifica el cliente.</summary>
    private static IEnumerable<string> Documentos(EnvioCartaDto envio) =>
        new[] { envio.AlbaranNumero is { } albaran ? $"Albarán: {albaran}" : null, envio.FacturaNumero is { } factura ? $"Factura: {factura}" : null, envio.Referencia is { } suya ? $"Su ref.: {suya}" : null }
            .Where(t => t is not null).Select(t => t!);

    private static void Destinatario(ColumnDescriptor c, EnvioCartaDto envio)
    {
        c.Item().Text(envio.DestinatarioNombre).SemiBold();
        PlantillaImpreso.Dato(c, PlantillaImpreso.RotuloNif(envio.DestinatarioNif), envio.DestinatarioNif);
        PlantillaImpreso.Renglon(c, envio.DestinatarioDomicilio);
    }

    private static string? Portes(PortesFactura? portes) => portes switch
    {
        PortesFactura.Pagados => "pagados",
        PortesFactura.Debidos => "debidos",
        _ => null,
    };

    /// <summary>Un envío de los varios que lleva el vehículo, con el recibí de su destinatario.</summary>
    // Entero en una página si cabe. El que ocupa más dice en cada una qué envío es.
    private static void Envio(IContainer contenedor, EnvioCartaDto envio, string titulo) =>
        contenedor.EnsureSpace(AltoParaEmpezarEnvio).Border(1).BorderColor(PlantillaImpreso.Raya).Decoration(caja =>
        {
            caja.Before().Background(PlantillaImpreso.Banda).PaddingVertical(4).PaddingHorizontal(6).Row(fila =>
            {
                fila.ConstantItem(90).Text(titulo).Bold();
                fila.RelativeItem().AlignRight().Text(string.Join(" · ", Documentos(envio)));
            });
            caja.Content().Column(c =>
            {
                c.Item().ShowEntire().PaddingHorizontal(6).PaddingTop(5).Row(fila =>
                {
                    fila.RelativeItem().Column(d =>
                    {
                        PlantillaImpreso.Rotulo(d, "Destinatario");
                        Destinatario(d, envio);
                    });
                    fila.ConstantItem(8);
                    fila.RelativeItem().Column(d =>
                    {
                        PlantillaImpreso.Rotulo(d, "Lugar de destino (entrega)");
                        d.Item().Text(Texto(envio.LugarDestino));
                        PlantillaImpreso.Dato(d, "Se carga en", envio.LugarOrigen);
                        PlantillaImpreso.Dato(d, "Entrega", envio.FechaEntrega?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture));
                        PlantillaImpreso.Dato(d, "Portes", envio.Portes is null ? null : Portes(envio.Portes) ?? "sin indicar");
                    });
                    fila.ConstantItem(8);
                    fila.ConstantItem(120).Column(d =>
                    {
                        PlantillaImpreso.Rotulo(d, "Recibí (fecha y hora)");
                        d.Item().PaddingTop(26).LineHorizontal(1).LineColor(PlantillaImpreso.Raya);
                    });
                });
                Mercancias(c.Item().PaddingHorizontal(6).PaddingTop(4).PaddingBottom(2), envio.Lineas, envio.TotalBultos, envio.TotalPesoKg, envio.TotalVolumenM3, "Suma del envío");
            });
        });

    private const float AltoParaEmpezarEnvio = 300;

    private static string Bultos(int n) => $"{n.ToString("N0", Es)} {(n == 1 ? "bulto" : "bultos")}";

    /// <summary>Naturaleza y peso de la mercancía.</summary>
    private static void Mercancias(IContainer contenedor, IReadOnlyList<LineaCartaPorteDto> lineas, int bultos, decimal kilos, decimal? volumen, string total) =>
        contenedor.Table(tabla =>
        {
            var conVolumen = volumen is not null;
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
                PlantillaImpreso.CeldaTitulo(h.Cell(), 4).Text("Mercancía");
                PlantillaImpreso.CeldaTitulo(h.Cell(), 4).Text("Lote");
                PlantillaImpreso.CeldaTitulo(h.Cell(), 4).Text("Embalaje");
                PlantillaImpreso.CeldaTitulo(h.Cell(), 4).AlignRight().Text("Bultos");
                PlantillaImpreso.CeldaTitulo(h.Cell(), 4).AlignRight().Text("Peso (kg)");
                if (conVolumen)
                {
                    PlantillaImpreso.CeldaTitulo(h.Cell(), 4).AlignRight().Text("Vol. (m³)");
                }
            });

            foreach (var l in lineas)
            {
                PlantillaImpreso.Celda(tabla.Cell(), 4).ShowEntire().Column(c => Mercancia(c, l));
                PlantillaImpreso.Celda(tabla.Cell(), 4).Text(l.Lote ?? string.Empty);
                PlantillaImpreso.Celda(tabla.Cell(), 4).Text(l.Embalaje ?? string.Empty);
                PlantillaImpreso.Celda(tabla.Cell(), 4).AlignRight().Text(l.Bultos.ToString("N0", Es));
                PlantillaImpreso.Celda(tabla.Cell(), 4).AlignRight().Text(Peso(l.PesoKg));
                if (conVolumen)
                {
                    PlantillaImpreso.Celda(tabla.Cell(), 4).AlignRight().Text(l.VolumenM3 is { } v ? Peso(v) : string.Empty);
                }
            }

            tabla.Cell().ColumnSpan(3).Padding(4).Text(total).Bold();
            tabla.Cell().Padding(4).AlignRight().Text(bultos.ToString("N0", Es)).Bold();
            tabla.Cell().Padding(4).AlignRight().Text(Peso(kilos)).Bold();
            if (conVolumen)
            {
                tabla.Cell().Padding(4).AlignRight().Text(Peso(volumen!.Value)).Bold();
            }
        });

    private static void Mercancia(ColumnDescriptor c, LineaCartaPorteDto l)
    {
        c.Item().Text(l.Descripcion);
        if (l.Cantidad is { } cantidad && l.Unidad is not null)
        {
            c.Item().Text($"{Numero(cantidad)} {CantidadEscrita.Unidad(cantidad, l.Unidad)}").FontSize(8.5f).FontColor(PlantillaImpreso.Gris);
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

    private static string Texto(string? valor) => string.IsNullOrWhiteSpace(valor) ? "—" : valor;

    private static string Peso(decimal kg) => kg.ToString("#,##0.###", Es);
}
