using System.Globalization;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura;

/// <summary>Lo que dice la cabecera de un impreso: qué documento es, su número y su fecha.</summary>
/// <param name="Documento">«Factura», «Albarán», el nombre del listado…</param>
/// <param name="Numero">Va destacado. Null = se destaca el nombre del documento.</param>
/// <param name="Fecha">Debajo del número, ya escrita.</param>
internal sealed record TituloImpreso(string Documento, string? Numero = null, string? Fecha = null)
{
    /// <summary>«Anulada», «Anulado»: en rojo. Null = no lo está.</summary>
    public string? Anulado { get; init; }

    /// <summary>Renglones pequeños debajo de la fecha.</summary>
    public IReadOnlyList<string> Notas { get; init; } = [];
}

/// <summary>
/// El aspecto común de los impresos: tinta negra y grises, con los datos de la empresa, su logo y su pie. El color solo sale si
/// la empresa ha elegido uno, y solo en su nombre, el número del documento, las rayas principales y el total.
/// </summary>
internal static class PlantillaImpreso
{
    /// <summary>El color de lo escrito. También el de lo destacado si la empresa no ha elegido otro.</summary>
    public static readonly Color Tinta = Color.FromHex("#1A1A1A");

    /// <summary>Rótulos y texto secundario.</summary>
    public static readonly Color Gris = Color.FromHex("#606060");

    /// <summary>Raya que cierra un bloque.</summary>
    public static readonly Color Raya = Color.FromHex("#CFCFCF");

    /// <summary>Raya entre renglones.</summary>
    public static readonly Color RayaFina = Color.FromHex("#E6E6E6");

    /// <summary>Fondo de los títulos de las tablas.</summary>
    public static readonly Color Banda = Color.FromHex("#F2F2F2");

    /// <summary>Lo anulado y lo que no vale.</summary>
    public static readonly Color Rojo = Color.FromHex("#B3261E");

    /// <summary>Lado del código QR sin contar su margen blanco (artículo 21 de la Orden HAC/1177/2024: entre 30 y 40 mm).</summary>
    public const float LadoQr = 32;

    // Contraste mínimo con el papel blanco para leer un texto grande o en negrita.
    private const double ContrasteMinimo = 3;

    /// <summary>El color que ha elegido la empresa, o la tinta si no ha elegido ninguno. Uno muy claro se oscurece lo justo para leerse en papel blanco.</summary>
    public static Color ColorMarca(EmpresaDto emisor)
    {
        if (string.IsNullOrWhiteSpace(emisor.ColorPrincipal))
        {
            return Tinta;
        }

        var color = Color.FromHex(emisor.ColorPrincipal);
        while (Contraste(color) < ContrasteMinimo)
        {
            color = Color.FromRGB((byte)(color.Red * 0.95), (byte)(color.Green * 0.95), (byte)(color.Blue * 0.95));
        }

        return color;
    }

    /// <summary>Contraste de un color con el blanco, como lo mide la WCAG: de 1 (blanco) a 21 (negro).</summary>
    internal static double Contraste(Color color)
    {
        static double Canal(byte valor)
        {
            var v = valor / 255d;
            return v <= 0.04045 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }

        return 1.05 / ((0.2126 * Canal(color.Red)) + (0.7152 * Canal(color.Green)) + (0.0722 * Canal(color.Blue)) + 0.05);
    }

    /// <summary>Tamaño, márgenes y letra de una hoja A4.</summary>
    public static void Hoja(PageDescriptor pagina, float margen = 40, float letra = 9.5f, bool apaisada = false)
    {
        pagina.Size(apaisada ? PageSizes.A4.Landscape() : PageSizes.A4);
        pagina.Margin(margen);
        pagina.DefaultTextStyle(x => Legible(x).FontSize(letra).FontColor(Tinta));
    }

    /// <summary>
    /// La cabecera: la empresa a la izquierda, el documento a la derecha y, si lo lleva, el código QR en el centro, antes que nada
    /// del contenido. De la segunda página en adelante, un renglón con la empresa y el documento.
    /// </summary>
    public static void EscribirCabecera(IContainer cabecera, EmpresaDto e, Color color, TituloImpreso titulo, QrImpreso? qr = null) =>
        EscribirCabecera(cabecera, col => EscribirEmisor(col, e, color), e.RazonSocial, color, titulo, qr);

    /// <summary>La misma cabecera cuando quien expide no es la empresa.</summary>
    public static void EscribirCabecera(IContainer cabecera, Action<ColumnDescriptor> quien, string nombre, Color color, TituloImpreso titulo, QrImpreso? qr = null) =>
        cabecera.Column(col =>
        {
            col.Item().ShowOnce().Row(fila =>
            {
                fila.RelativeItem(qr is null ? 1.15f : 1f).Column(quien);
                if (qr is null)
                {
                    fila.ConstantItem(18);
                }
                else
                {
                    fila.ConstantItem(8);
                    fila.ConstantItem(LadoQr + 6, Unit.Millimetre).Column(centro =>
                    {
                        centro.Item().AlignCenter().Text(qr.Encima).FontSize(8.5f);
                        centro.Item().PaddingTop(3).PaddingBottom(4).AlignCenter().Width(LadoQr, Unit.Millimetre).Image(qr.Imagen);
                        if (qr.Destacado is not null)
                        {
                            centro.Item().AlignCenter().Text(qr.Destacado).Bold().FontSize(9.5f);
                        }

                        if (qr.Debajo is not null)
                        {
                            centro.Item().AlignCenter().Text(t =>
                            {
                                t.AlignCenter();
                                t.Span(qr.Debajo).FontSize(8);
                            });
                        }
                    });
                    fila.ConstantItem(8);
                }

                fila.RelativeItem().Column(derecha =>
                {
                    if (titulo.Numero is null)
                    {
                        derecha.Item().AlignRight().Text(t => Derecha(t, titulo.Documento).Bold().FontSize(15).FontColor(color));
                    }
                    else
                    {
                        derecha.Item().AlignRight().Text(t => Derecha(t, titulo.Documento).SemiBold().FontSize(10.5f));
                        derecha.Item().AlignRight().Text(titulo.Numero).Bold().FontSize(16).FontColor(color);
                    }

                    if (titulo.Fecha is not null)
                    {
                        derecha.Item().AlignRight().Text(titulo.Fecha).FontSize(10);
                    }

                    if (titulo.Anulado is not null)
                    {
                        derecha.Item().AlignRight().Text(titulo.Anulado.ToUpperInvariant()).Bold().FontSize(12).FontColor(Rojo);
                    }

                    foreach (var nota in titulo.Notas)
                    {
                        derecha.Item().AlignRight().Text(t => Derecha(t, nota).FontSize(8.5f).FontColor(Gris));
                    }
                });
            });
            col.Item().SkipOnce().PaddingBottom(4).Row(fila =>
            {
                fila.RelativeItem().Text(nombre).SemiBold().FontSize(8.5f);
                fila.RelativeItem().AlignRight().Text(t => Derecha(t, string.Join(" · ", new[] { titulo.Numero is null ? titulo.Documento : $"{titulo.Documento} {titulo.Numero}", titulo.Numero is null ? null : titulo.Fecha, titulo.Anulado?.ToUpperInvariant() }.OfType<string>())).FontSize(8.5f));
            });
            col.Item().SkipOnce().LineHorizontal(0.75f).LineColor(Raya);
        });

    private static TextSpanDescriptor Derecha(TextDescriptor t, string texto)
    {
        t.AlignRight();
        return t.Span(texto);
    }

    /// <summary>
    /// Estilo base de todo impreso: sin ligaduras tipográficas. Con ellas «fi» o «ti» se dibujan como un
    /// solo glifo y el texto copiado o leído del PDF sale partido («Rec ﬁca» en vez de «Rectifica»), lo
    /// que estropea la búsqueda, el copiar y pegar y la lectura automática de la factura por el cliente.
    /// </summary>
    public static TextStyle Legible(TextStyle estilo) => estilo.DisableFontFeature(FontFeatures.StandardLigatures);

    /// <summary>Dirección en una línea («Calle, 28001 Madrid (Madrid)»), o null si no hay dirección.</summary>
    public static string? LineaDireccion(EmpresaDto e)
    {
        var partes = new List<string>();
        if (!string.IsNullOrWhiteSpace(e.Calle)) partes.Add(e.Calle);
        if (Localidad(e) is { } localidad) partes.Add(localidad);
        return partes.Count == 0 ? null : string.Join(", ", partes);
    }

    /// <summary>«28001 Madrid», con la provincia detrás si se llama de otra manera. Null = no consta.</summary>
    private static string? Localidad(EmpresaDto e)
    {
        var localidad = string.Join(" ", new[] { e.CodigoPostal, e.Poblacion }.Where(s => !string.IsNullOrWhiteSpace(s)));
        if (localidad.Length == 0)
        {
            return null;
        }

        return string.IsNullOrWhiteSpace(e.Provincia) || string.Equals(e.Provincia.Trim(), e.Poblacion?.Trim(), StringComparison.OrdinalIgnoreCase) ? localidad : $"{localidad} ({e.Provincia})";
    }

    /// <summary>Contacto en una línea (teléfono · web · correo), o null si no hay ninguno.</summary>
    public static string? LineaContacto(EmpresaDto e)
    {
        var partes = new[] { e.Telefono, e.Web, e.EmailContacto }.Where(s => !string.IsNullOrWhiteSpace(s)).ToList();
        return partes.Count == 0 ? null : string.Join(" · ", partes);
    }

    /// <summary>«NIF», o «NIF-IVA» si el número lleva delante el país con el que se identifica en la Unión.</summary>
    public static string RotuloNif(string? nif) =>
        nif?.Trim() is { Length: > 2 } n && char.IsLetter(n[0]) && char.IsLetter(n[1]) && PaisesUe.Contiene(n[..2]) ? "NIF-IVA" : "NIF";

    /// <summary>El número con su rótulo: «NIF B44531218» o «NIF-IVA DE123456789».</summary>
    public static string ConNif(string nif) => $"{RotuloNif(nif)} {nif}";

    /// <summary>Quién expide el documento: logo, nombre, NIF, dirección y contacto.</summary>
    public static void EscribirEmisor(ColumnDescriptor col, EmpresaDto e, Color color)
    {
        if (e.LogoPng is { Length: > 0 })
        {
            col.Item().Height(52).AlignLeft().Image(e.LogoPng).FitArea();
            col.Item().PaddingTop(4).Text(e.RazonSocial).Bold().FontSize(11).FontColor(color);
        }
        else
        {
            col.Item().PaddingBottom(2).Text(e.RazonSocial).Bold().FontSize(14).FontColor(color);
        }

        col.Item().Text(ConNif(e.Nif)).FontSize(9);
        if (!string.IsNullOrWhiteSpace(e.Calle))
        {
            col.Item().Text(e.Calle).FontSize(9);
        }

        if (Localidad(e) is { } localidad)
        {
            col.Item().Text(localidad).FontSize(9);
        }

        if (LineaContacto(e) is { } contacto)
        {
            col.Item().Text(contacto).FontSize(9).FontColor(Gris);
        }
    }

    /// <summary>Rótulo pequeño encima de un dato o de un bloque.</summary>
    public static void Rotulo(ColumnDescriptor col, string texto) => col.Item().Text(texto).FontSize(8).FontColor(Gris);

    /// <summary>Una de las partes del documento (cliente, destinatario, proveedor…): rótulo, nombre y sus renglones. Los vacíos no se escriben.</summary>
    public static void EscribirParte(IContainer hueco, string rotulo, string? nombre, IEnumerable<string?> lineas) =>
        hueco.Column(col =>
        {
            Rotulo(col, rotulo);
            if (!string.IsNullOrWhiteSpace(nombre))
            {
                col.Item().Text(nombre).SemiBold().FontSize(11);
            }

            foreach (var linea in lineas.Where(l => !string.IsNullOrWhiteSpace(l)))
            {
                col.Item().Text(linea);
            }
        });

    /// <summary>El cliente y, si no es él, a quién se le factura, quién lo recibe y adónde se envía.</summary>
    /// <param name="facturarA">En un pedido, un albarán o un presupuesto, el cliente al que se factura.</param>
    /// <param name="recibe">En una factura, el nombre del cliente al que se ha entregado.</param>
    public static void EscribirCliente(ColumnDescriptor col, DestinatarioImpreso cliente, string? envio, DestinatarioImpreso? facturarA = null, string? recibe = null) =>
        col.Item().Row(fila =>
        {
            fila.Spacing(20);
            fila.RelativeItem().Element(c => EscribirDestinatario(c, "Cliente", cliente));
            if (facturarA is not null)
            {
                fila.RelativeItem().Element(c => EscribirDestinatario(c, "Se factura a", facturarA));
            }

            if (!string.IsNullOrWhiteSpace(envio) || recibe is not null)
            {
                fila.RelativeItem().Element(c => EscribirParte(c, recibe is null ? "Se envía a" : "Entregado a", recibe, envio?.Split('\n') ?? []));
            }
            else if (facturarA is null)
            {
                fila.RelativeItem();
            }
        });

    private static void EscribirDestinatario(IContainer hueco, string rotulo, DestinatarioImpreso quien) =>
        EscribirParte(hueco, rotulo, quien.Nombre, [string.IsNullOrWhiteSpace(quien.Nif) ? null : ConNif(quien.Nif), .. quien.Domicilio]);

    /// <summary>Un recuadro con su rótulo, para los documentos de muchas casillas (carta de porte, recibo, mandato).</summary>
    public static void Caja(IContainer hueco, string rotulo, Action<ColumnDescriptor> contenido) =>
        hueco.Border(0.75f).BorderColor(Raya).Padding(6).Column(col =>
        {
            col.Spacing(1);
            Rotulo(col, rotulo);
            contenido(col);
        });

    /// <summary>«NIF: B44531218», con el rótulo en gris. Vacío, no sale.</summary>
    public static void Dato(ColumnDescriptor col, string etiqueta, string? valor)
    {
        if (!string.IsNullOrWhiteSpace(valor))
        {
            col.Item().Text(t =>
            {
                t.Span($"{etiqueta}: ").FontColor(Gris);
                t.Span(valor);
            });
        }
    }

    /// <summary>Un renglón. Vacío, no sale.</summary>
    public static void Renglon(ColumnDescriptor col, string? valor)
    {
        if (!string.IsNullOrWhiteSpace(valor))
        {
            col.Item().Text(valor);
        }
    }

    /// <summary>El recuadro de datos: cada uno con su rótulo encima, de cuatro en cuatro. Los vacíos no salen y, si no hay ninguno, tampoco el recuadro.</summary>
    public static void EscribirDatos(ColumnDescriptor col, Color color, IEnumerable<(string Etiqueta, string? Valor)> datos, int porFila = 4)
    {
        var llenos = datos.Where(d => !string.IsNullOrWhiteSpace(d.Valor)).ToList();
        if (llenos.Count == 0)
        {
            return;
        }

        col.Item().ShowEntire().Column(caja =>
        {
            caja.Item().LineHorizontal(1.2f).LineColor(color);
            caja.Item().PaddingVertical(5).Table(tabla =>
            {
                tabla.ColumnsDefinition(def =>
                {
                    for (var i = 0; i < porFila; i++)
                    {
                        def.RelativeColumn();
                    }
                });
                foreach (var (etiqueta, valor) in llenos)
                {
                    tabla.Cell().PaddingVertical(2).PaddingRight(10).Column(celda =>
                    {
                        Rotulo(celda, etiqueta);
                        celda.Item().Text(valor);
                    });
                }
            });
            caja.Item().LineHorizontal(0.75f).LineColor(Raya);
        });
    }

    /// <summary>Título de una columna de una tabla.</summary>
    public static IContainer CeldaTitulo(IContainer celda, float horizontal = 5) =>
        celda.Background(Banda).PaddingVertical(4).PaddingHorizontal(horizontal).DefaultTextStyle(x => x.Bold().FontSize(8.5f));

    /// <summary>Una celda del cuerpo de una tabla.</summary>
    public static IContainer Celda(IContainer celda, float horizontal = 5) =>
        celda.BorderBottom(0.5f).BorderColor(RayaFina).PaddingVertical(3.5f).PaddingHorizontal(horizontal);

    /// <summary>El cuadro de impuestos: la base y la cuota de cada tipo, y su recargo si lo hay.</summary>
    public static void EscribirImpuestos(IContainer hueco, IReadOnlyList<LineaCuadroImpuestos> cuadro)
    {
        var mezcla = cuadro.Any(c => c.EsIgic) && cuadro.Any(c => !c.EsIgic);
        var impuesto = cuadro.All(c => c.EsIgic) && cuadro.Count > 0 ? "IGIC" : "IVA";
        var hayRecargo = cuadro.Any(c => c.CuotaRecargo != 0m);
        hueco.DefaultTextStyle(x => x.FontSize(9)).Table(tabla =>
        {
            tabla.ColumnsDefinition(def =>
            {
                def.RelativeColumn(2);
                def.RelativeColumn(mezcla ? 1.6f : 1.2f);
                def.RelativeColumn(2);
                if (hayRecargo)
                {
                    def.RelativeColumn(1.2f);
                    def.RelativeColumn(2);
                }
            });
            tabla.Header(cabecera =>
            {
                void Titulo(string texto) => CeldaTitulo(cabecera.Cell()).AlignRight().Text(texto);
                Titulo("Base");
                Titulo(mezcla ? "Tipo" : $"% {impuesto}");
                Titulo(mezcla ? "Cuota" : $"Cuota {impuesto}");
                if (hayRecargo)
                {
                    Titulo("% RE");
                    Titulo("Cuota RE");
                }
            });
            foreach (var tipo in cuadro)
            {
                void Cifra(string texto) => Celda(tabla.Cell()).AlignRight().Text(texto);
                var porcentaje = ContenidoLegalFactura.Porcentaje(tipo.PorcentajeIva);
                Cifra(Redondeo.Formatear(tipo.Base));
                Cifra(mezcla ? $"{(tipo.EsIgic ? "IGIC" : "IVA")} {porcentaje}" : porcentaje);
                Cifra(Redondeo.Formatear(tipo.CuotaIva));
                if (hayRecargo)
                {
                    Cifra(tipo.CuotaRecargo != 0m ? ContenidoLegalFactura.Porcentaje(tipo.PorcentajeRecargo) : string.Empty);
                    Cifra(tipo.CuotaRecargo != 0m ? Redondeo.Formatear(tipo.CuotaRecargo) : string.Empty);
                }
            }
        });
    }

    /// <summary>Lo que suma y el total, cada importe a la derecha de su rótulo.</summary>
    /// <param name="moneda">El código de la moneda en la que están los importes. Null = en euros.</param>
    public static void EscribirTotales(IContainer hueco, Color color, IEnumerable<(string Etiqueta, decimal Importe)> sumas, string etiquetaTotal, decimal total, string? moneda = null) =>
        hueco.Column(col =>
        {
            foreach (var (etiqueta, importe) in sumas)
            {
                col.Item().PaddingHorizontal(5).PaddingVertical(1.5f).Row(fila =>
                {
                    fila.RelativeItem().Text(etiqueta);
                    fila.AutoItem().PaddingLeft(8).Text(Importe(importe, moneda));
                });
            }

            col.Item().PaddingTop(4).LineHorizontal(1.2f).LineColor(color);
            col.Item().PaddingHorizontal(5).PaddingTop(4).Row(fila =>
            {
                fila.RelativeItem().AlignBottom().Text(etiquetaTotal).Bold().FontSize(13).FontColor(color);
                fila.AutoItem().PaddingLeft(8).AlignBottom().Text(Importe(total, moneda)).Bold().FontSize(13).FontColor(color);
            });
        });

    /// <summary>El final de un documento con importes: el cuadro de impuestos a la izquierda y las sumas a la derecha. Entero en la misma página.</summary>
    /// <param name="cuadro">Null = sin cuadro.</param>
    /// <param name="moneda">El código de la moneda en la que están los importes. Null = en euros.</param>
    public static void EscribirCierre(ColumnDescriptor col, Color color, IReadOnlyList<LineaCuadroImpuestos>? cuadro, IEnumerable<(string Etiqueta, decimal Importe)> sumas, string etiquetaTotal, decimal total,
        string? moneda = null) =>
        col.Item().ShowEntire().Row(fila =>
        {
            var conCuadro = cuadro is { Count: > 0 };
            fila.RelativeItem(conCuadro && cuadro!.Any(c => c.CuotaRecargo != 0m) ? 1.45f : 1.1f).Element(c =>
            {
                if (conCuadro)
                {
                    EscribirImpuestos(c, cuadro!);
                }
            });
            fila.ConstantItem(26);
            fila.RelativeItem().Element(c => EscribirTotales(c, color, sumas, etiquetaTotal, total, moneda));
        });

    /// <summary>
    /// Lo que suma en euros una factura que está en otra moneda, y a qué cambio: la ley deja ponerla en cualquier moneda si el impuesto se dice también en
    /// euros (art. 12.1 del RD 1619/2012).
    /// </summary>
    /// <param name="enEuros">La factura con sus importes en euros.</param>
    public static void EscribirContravalor(ColumnDescriptor col, FacturaDto enEuros, string impuesto) =>
        col.Item().ShowEntire().Column(caja =>
        {
            caja.Item().LineHorizontal(0.75f).LineColor(Raya);
            caja.Item().PaddingTop(5).PaddingBottom(3).Text(t =>
            {
                t.Span("Contravalor en euros").SemiBold().FontSize(9);
                t.Span($"  ·  {Cambio(enEuros)}").FontSize(8.5f).FontColor(Gris);
            });
            caja.Item().Row(fila =>
            {
                fila.RelativeItem(enEuros.RecargoTotal != 0m ? 1.45f : 1.1f).Element(c => EscribirImpuestos(c, enEuros.Impuestos));
                fila.ConstantItem(26);
                fila.RelativeItem().DefaultTextStyle(x => x.FontSize(9)).Column(sumas =>
                {
                    void Suma(string etiqueta, decimal importe, bool destacada = false) => sumas.Item().PaddingHorizontal(5).PaddingVertical(1.5f).Row(r =>
                    {
                        var rotulo = r.RelativeItem().Text(etiqueta);
                        var cifra = r.AutoItem().PaddingLeft(8).Text(Importe(importe));
                        if (destacada)
                        {
                            rotulo.SemiBold();
                            cifra.SemiBold();
                        }
                    });
                    Suma("Base imponible", enEuros.BaseImponible);
                    Suma(impuesto, enEuros.CuotaIva);
                    if (enEuros.RecargoTotal != 0m)
                    {
                        Suma("Recargo de equivalencia", enEuros.RecargoTotal);
                    }

                    if (enEuros.RetencionIrpf != 0m)
                    {
                        Suma("Retención IRPF", -enEuros.RetencionIrpf);
                    }

                    Suma("Total en euros", enEuros.Total, destacada: true);
                });
            });
        });

    /// <summary>«1 € = 1,0825 USD», y si se acordó con el cliente.</summary>
    private static string Cambio(FacturaDto f) => $"Cambio{(f.CambioPactado ? " acordado" : string.Empty)}: 1 € = {Redondeo.FormatearPrecio(f.Cambio)} {f.Divisa}";

    /// <summary>«1.234,50 €», o «1.234,50 USD» si está en otra moneda.</summary>
    /// <param name="moneda">Su código. Null = en euros.</param>
    public static string Importe(decimal importe, string? moneda = null) => $"{Redondeo.Formatear(importe)} {(moneda is null || DivisasConocidas.EsEuro(moneda) ? "€" : moneda)}";

    /// <summary>«Dólar estadounidense (USD)». Null = en euros, que no hace falta decirlo.</summary>
    public static string? Moneda(string divisa) => DivisasConocidas.EsEuro(divisa) ? null : DivisasConocidas.Buscar(divisa) is { } d ? $"{d.Nombre} ({d.Codigo})" : divisa;

    /// <summary>Los cargos y abonos que ve el cliente: los que van aparte. Los que están en el precio o son solo coste no se imprimen.</summary>
    public static IReadOnlyList<CargoVentaDto> Aparte(IEnumerable<CargoVentaDto> cargos) => cargos.Where(c => c.Destino == DestinoCargo.Aparte && c.Importe != 0m).ToList();

    /// <summary>Lo que suman las líneas y cada cargo o abono que va aparte: sin ellos, el total no sale de las líneas. Vacío si no hay ninguno.</summary>
    public static IReadOnlyList<(string Etiqueta, decimal Importe)> SumaConCargos(decimal lineas, IEnumerable<CargoVentaDto> cargos) => Aparte(cargos) is not { Count: > 0 } aparte ? []
        : [("Suma de las líneas", lineas), .. aparte.Select(c => (Cargo(c), c.Importe))];

    /// <summary>«Seguro (2%)», «Envases (12 bultos a 0,50)».</summary>
    private static string Cargo(CargoVentaDto c)
    {
        var como = c.Calculo switch
        {
            CalculoCargo.Porcentaje => ContenidoLegalFactura.Porcentaje(c.Valor),
            CalculoCargo.PorKilo => $"{c.Cantidad.EnEspanol()} kg a {Redondeo.FormatearPrecio(c.Valor)}",
            CalculoCargo.PorUnidad => $"{c.Cantidad.EnEspanol()} a {Redondeo.FormatearPrecio(c.Valor)}",
            CalculoCargo.PorBulto => $"{c.Cantidad.EnEspanol()} {(c.Cantidad == 1m ? "bulto" : "bultos")} a {Redondeo.FormatearPrecio(c.Valor)}",
            CalculoCargo.PorPale => $"{c.Cantidad.EnEspanol()} {(c.Cantidad == 1m ? "palé" : "palés")} a {Redondeo.FormatearPrecio(c.Valor)}",
            _ => null,
        };
        return como is null ? c.Concepto : $"{c.Concepto} ({como})";
    }

    /// <summary>«10%», o nada si no lleva descuento.</summary>
    public static string Descuento(decimal porcentaje) => porcentaje == 0m ? string.Empty : ContenidoLegalFactura.Porcentaje(porcentaje);

    /// <summary>«03/12/2026». Null = no hay fecha.</summary>
    public static string? Dia(DateOnly? fecha) => fecha?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);

    /// <summary>«Pagados», «Debidos». Null = no se ha dicho.</summary>
    public static string? EscribirPortes(PortesFactura portes) => portes switch
    {
        PortesFactura.Pagados => "Pagados",
        PortesFactura.Debidos => "Debidos",
        _ => null,
    };

    /// <summary>Debajo del título de un listado: de qué trata y cuándo se ha sacado.</summary>
    public static IReadOnlyList<string> Generado(string? subtitulo, IReloj reloj)
    {
        var cuando = string.Create(CultureInfo.InvariantCulture, $"Generado: {reloj.Ahora:dd/MM/yyyy HH:mm}");
        return string.IsNullOrWhiteSpace(subtitulo) ? [cuando] : [subtitulo, cuando];
    }

    /// <summary>Un texto con su rótulo encima (observaciones). Vacío, no sale.</summary>
    public static void EscribirNota(ColumnDescriptor col, string rotulo, string? texto)
    {
        if (!string.IsNullOrWhiteSpace(texto))
        {
            col.Item().Column(nota =>
            {
                Rotulo(nota, rotulo);
                nota.Item().Text(texto).FontSize(9);
            });
        }
    }

    /// <summary>Una mención de ley o una aclaración, en letra pequeña. Vacía, no sale.</summary>
    public static void EscribirMencion(ColumnDescriptor col, string? texto)
    {
        if (!string.IsNullOrWhiteSpace(texto))
        {
            col.Item().Text(texto).FontSize(8.5f).FontColor(Gris);
        }
    }

    /// <summary>Un aviso que no puede pasar por alto (anulado, pendiente): con su raya a la izquierda.</summary>
    public static void EscribirAviso(ColumnDescriptor col, Color tono, Action<TextDescriptor> texto) =>
        col.Item().BorderLeft(2.5f).BorderColor(tono).PaddingLeft(8).PaddingVertical(2).Text(texto);

    /// <summary>El hueco para firmar, con quién firma encima.</summary>
    public static void EscribirFirma(IContainer hueco, string quien, string? constancia = null, float alto = 32) =>
        hueco.Column(col =>
        {
            Rotulo(col, quien);
            col.Item().PaddingTop(alto).LineHorizontal(0.75f).LineColor(Gris);
            if (constancia is not null)
            {
                col.Item().PaddingTop(2).Text(constancia).FontSize(8.5f);
            }
        });

    /// <summary>Lo que lleva un kit, si se desglosa: «2 kg · Naranja navel», una línea por componente. Vacío si no.</summary>
    public static IEnumerable<string> Desglose(KitDeLinea? kit, decimal unidades) =>
        kit is { Desglosar: true } ? kit.Componentes.Select(c => $"{CantidadEscrita.Con(c.Para(unidades), c.Unidad)} · {c.Descripcion}") : [];

    /// <summary>El código que le da el cliente al artículo, como se imprime. Null = no le da ninguno.</summary>
    public static string? SuReferencia(string? referencia) => string.IsNullOrWhiteSpace(referencia) ? null : $"Su ref.: {referencia}";

    /// <summary>La descripción de la línea de un documento y, debajo, el código que le da el cliente y lo que lleva el kit.</summary>
    public static void EscribirDescripcion(IContainer celda, string descripcion, string? referenciaCliente, KitDeLinea? kit, decimal unidades) =>
        celda.Column(col =>
        {
            col.Item().Text(descripcion);
            if (SuReferencia(referenciaCliente) is { } suya)
            {
                col.Item().Text(suya).FontSize(8).FontColor(Gris);
            }

            foreach (var componente in Desglose(kit, unidades))
            {
                col.Item().PaddingLeft(8).Text(componente).FontSize(8).FontColor(Gris);
            }
        });

    /// <summary>De dónde sale lo de una línea: «Albarán ALB2026/00012 del 03/12/2026 · Pedido PV2026/00031 · Su ref.: 4500123». Null = de ningún documento.</summary>
    /// <param name="conReceptor">Con el cliente que lo recibió, cuando la factura lleva lo de varios.</param>
    public static string? Origen(LineaFacturaDto l, bool conReceptor)
    {
        if (l is { AlbaranNumero: null, PedidoNumero: null, PresupuestoNumero: null })
        {
            return null;
        }

        var partes = new[]
        {
            l.AlbaranNumero is null ? null : $"Albarán {l.AlbaranNumero}{(l.AlbaranFecha is { } dia ? $" del {dia:dd/MM/yyyy}" : "")}",
            l.PedidoNumero is null ? null : $"Pedido {l.PedidoNumero}",
            l.PresupuestoNumero is null ? null : $"Presupuesto {l.PresupuestoNumero}",
            SuReferencia(l.SuReferencia),
            conReceptor && l.EntregadoANombre is { } recibe ? $"Entregado a {recibe}" : null,
        };
        return string.Join(" · ", partes.OfType<string>());
    }

    /// <summary>El pie de todas las páginas: el texto de la empresa, o el de Core Evolution, y el número de página.</summary>
    /// <param name="numerar">False cuando las páginas son ejemplares del mismo documento.</param>
    public static void EscribirPie(IContainer pie, EmpresaDto e, bool numerar = true) =>
        pie.PaddingTop(8).DefaultTextStyle(x => x.FontSize(8).FontColor(Gris)).Row(fila =>
        {
            fila.RelativeItem().Text(string.IsNullOrWhiteSpace(e.TextoPie) ? $"Core Evolution · {e.RazonSocial}" : e.TextoPie);
            if (numerar)
            {
                fila.ConstantItem(80).AlignRight().Text(t =>
                {
                    t.Span("Página ");
                    t.CurrentPageNumber();
                    t.Span(" de ");
                    t.TotalPages();
                });
            }
        });
}
