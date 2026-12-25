using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Nucleo.Formulas;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace AlxorCore.Documentos.Infraestructura.Impresos;

/// <summary>Dibuja un documento con un diseño. Lo que no tiene nada que decir no ocupa sitio.</summary>
internal sealed partial class DibujanteDeImpreso
{
    private const float PuntosPorMilimetro = 72f / 25.4f;

    private readonly Diseno _diseno;
    private readonly DocumentoVisto _documento;
    private readonly IReadOnlyDictionary<Guid, byte[]> _imagenes;
    private readonly LectorDeDiseno _lector;
    private readonly TextosImpreso _t;
    private readonly Color _marca;
    private readonly MarcasDeZona? _marcas;
    private readonly bool _sinJuntar;

    /// <param name="marcas">Para saber dónde ha quedado cada elemento. Null = al imprimir.</param>
    /// <param name="sinJuntar">Deja partir entre páginas lo que el diseño pide junto, porque no cabe en una.</param>
    public DibujanteDeImpreso(Diseno diseno, DocumentoVisto documento, IReadOnlyDictionary<Guid, byte[]> imagenes, IReadOnlyList<CampoPropio> propios, DateOnly hoy, MarcasDeZona? marcas = null,
        bool sinJuntar = false)
    {
        (_diseno, _documento, _imagenes, _marcas, _sinJuntar, _t) = (diseno, documento, imagenes, marcas, sinJuntar, documento.Textos);
        _lector = new LectorDeDiseno(documento, propios, diseno.Traducciones, hoy);
        _marca = PlantillaImpreso.ColorMarca(diseno.Hoja.Color is { Length: > 0 } suyo ? documento.Emisor with { ColorPrincipal = suyo } : documento.Emisor);
    }

    public Document Documento() => Document.Create(contenedor => contenedor.Page(pagina =>
    {
        var hoja = _diseno.Hoja;
        var papel = Papel(hoja);
        pagina.Size(papel);
        pagina.MarginTop((float)hoja.MargenArriba, Unit.Millimetre);
        pagina.MarginBottom((float)hoja.MargenAbajo, Unit.Millimetre);
        pagina.MarginLeft((float)hoja.MargenIzquierda, Unit.Millimetre);
        pagina.MarginRight((float)hoja.MargenDerecha, Unit.Millimetre);
        pagina.DefaultTextStyle(x => PlantillaImpreso.Legible(x).FontSize((float)hoja.Letra).FontColor(PlantillaImpreso.Tinta));

        var ancho = AnchoUtil(hoja);
        if (_lector.Escribir(hoja.MarcaDeAgua) is { Length: > 0 } marca)
        {
            MarcaDeAgua(pagina.Background(), marca, papel);
        }

        var (cabecera, cuerpo, pie) = (Pintadas(_diseno.Cabecera, ancho, conPaginas: true), Pintadas(_diseno.Cuerpo, ancho), Pintadas(_diseno.Pie, ancho, conPaginas: true));
        if (cabecera.Count > 0)
        {
            pagina.Header().PaddingBottom(16).Column(col => cabecera.ForEach(f => col.Item().Element(f)));
        }

        pagina.Content().Column(col =>
        {
            col.Spacing((float)hoja.Separacion);
            cuerpo.ForEach(f => col.Item().Element(f));
        });
        if (pie.Count > 0)
        {
            pagina.Footer().PaddingTop(8).Column(col => pie.ForEach(f => col.Item().Element(f)));
        }
    }));

    public static PageSize Papel(HojaDiseno hoja)
    {
        var tamano = hoja.Tamano switch { TamanoHoja.A5 => PageSizes.A5, TamanoHoja.Carta => PageSizes.Letter, _ => PageSizes.A4 };
        return hoja.Apaisada ? tamano.Landscape() : tamano.Portrait();
    }

    /// <summary>Lo que queda entre los márgenes, en puntos.</summary>
    public static float AnchoUtil(HojaDiseno hoja) => Papel(hoja).Width - ((float)(hoja.MargenIzquierda + hoja.MargenDerecha) * PuntosPorMilimetro);

    // ------------------------------------------------------------------------- Franjas

    private List<Action<IContainer>> Pintadas(IReadOnlyList<Franja> franjas, float ancho, bool conPaginas = false) =>
        franjas.Select(f => Franja(f, ancho, conPaginas)).OfType<Action<IContainer>>().ToList();

    /// <summary>Null = no hay nada que poner en ella.</summary>
    private Action<IContainer>? Franja(Franja franja, float ancho, bool conPaginas)
    {
        if (!_lector.Cumple(franja.Condicion))
        {
            return null;
        }

        // Una columna vacía guarda su sitio, salvo que se diga que no.
        var columnas = franja.Columnas.Select(c => (Columna: c, Vacia: c.Elementos.All(e => !Tiene(e)))).Where(c => !c.Vacia || !c.Columna.SeQuitaVacia).ToList();
        if (columnas.TrueForAll(c => c.Vacia))
        {
            return null;
        }

        var anchos = Repartir(columnas.ConvertAll(c => c.Columna), ancho, (float)franja.Hueco);
        var pintadas = columnas.Select((c, i) => (c.Columna, Ancho: anchos[i], Dibujos: c.Columna.Elementos.Select(e => Elemento(e, anchos[i])).OfType<Action<IContainer>>().ToList())).ToList();
        if (pintadas.TrueForAll(c => c.Dibujos.Count == 0))
        {
            return null;
        }

        return hueco =>
        {
            hueco = conPaginas ? franja.EnPaginas switch { EnPaginas.Primera => hueco.ShowOnce(), EnPaginas.Siguientes => hueco.SkipOnce(), _ => hueco } : hueco;
            hueco = franja.Antes > 0m ? hueco.PaddingTop((float)franja.Antes) : hueco;
            hueco = franja.Junta && !_sinJuntar ? hueco.ShowEntire() : hueco;
            if (pintadas is [var unica] && unica.Columna.AnchoFijo is null)
            {
                Columna(hueco, unica.Dibujos);
                return;
            }

            hueco.Row(fila =>
            {
                fila.Spacing((float)franja.Hueco);
                foreach (var (columna, suyo, dibujos) in pintadas)
                {
                    var celda = columna.AnchoFijo is null ? fila.RelativeItem(suyo) : fila.ConstantItem(suyo);
                    Columna(columna.Abajo ? celda.AlignBottom() : celda, dibujos);
                }
            });
        };
    }

    private static void Columna(IContainer hueco, List<Action<IContainer>> dibujos)
    {
        if (dibujos is [var uno])
        {
            uno(hueco);
        }
        else if (dibujos.Count > 1)
        {
            hueco.Column(col =>
            {
                col.Spacing(4);
                dibujos.ForEach(d => col.Item().Element(d));
            });
        }
    }

    /// <summary>Lo que mide cada columna, en puntos: las fijas, lo suyo, y las demás se reparten lo que queda. Si las fijas no caben, se encogen.</summary>
    private List<float> Repartir(List<ColumnaFranja> columnas, float ancho, float hueco)
    {
        var libre = Math.Max(1f, ancho - (hueco * (columnas.Count - 1)));
        var fijas = columnas.Sum(c => (float)(c.AnchoFijo ?? 0m) * PuntosPorMilimetro);
        // A cada columna que se reparte lo que queda le toca algo.
        var minimo = columnas.Count(c => c.AnchoFijo is null) * 30f;
        var encoge = fijas > 0f && fijas + minimo > libre ? Math.Max(0.1f, (libre - minimo) / fijas) : 1f;
        var partes = columnas.Where(c => c.AnchoFijo is null).Sum(Parte);
        return columnas.ConvertAll(c => c.AnchoFijo is { } fijo ? (float)fijo * PuntosPorMilimetro * encoge : Math.Max(1f, libre - (fijas * encoge)) * Parte(c) / partes);
    }

    // El cuadro de impuestos con recargo tiene dos columnas más: necesita más sitio.
    private float Parte(ColumnaFranja columna) =>
        Math.Max(0.05f, (float)columna.Ancho) + (columna.Elementos.Any(e => e.Tipo == TipoElemento.Impuestos) && _documento.Cuadro.Any(c => c.CuotaRecargo != 0m) ? 0.35f : 0f);

    // ------------------------------------------------------------------------- Elementos

    /// <summary>Si tiene algo que decir en este documento.</summary>
    private bool Tiene(Elemento e) => Elemento(e, 400f) is not null;

    private Action<IContainer>? Elemento(Elemento e, float ancho)
    {
        if (!_lector.Cumple(e.Condicion))
        {
            return null;
        }

        var dentro = Math.Max(10f, ancho - (2f * (float)(e.Estilo.Relleno + e.Estilo.Borde)));
        var dibujo = e.Tipo switch
        {
            TipoElemento.Texto => Texto(e),
            TipoElemento.Datos => Datos(e),
            TipoElemento.Imagen => Imagen(e, dentro),
            TipoElemento.Codigo => Codigo(e, dentro),
            TipoElemento.Raya => c => c.LineHorizontal((float)e.Grosor).LineColor(Tono(e.Estilo.Color, PlantillaImpreso.Raya)),
            TipoElemento.Espacio => c => c.Height((float)(e.Alto ?? 5m), Unit.Millimetre),
            TipoElemento.SaltoPagina => c => c.PageBreak(),
            TipoElemento.Emisor => Emisor(e),
            TipoElemento.Titulo => c => c.Column(col => PlantillaImpreso.EscribirTitulo(col, _documento.Titulo, _marca, x => Alinear(x, e.Estilo.Alineacion))),
            TipoElemento.Cliente => c => c.Column(col => PlantillaImpreso.EscribirCliente(col, _t, _documento.Cliente, e.ConEntrega ? _documento.Envio : null, e.ConEntrega ? _documento.FacturarA : null,
                e.ConEntrega ? _documento.Recibe : null, _documento.EtiquetaCliente, _documento.EtiquetaEnvio)),
            TipoElemento.Tabla => Tabla(e, dentro),
            TipoElemento.Impuestos => _documento.Cuadro.Count == 0 ? null : c => PlantillaImpreso.EscribirImpuestos(c, _t, _documento.Cuadro),
            TipoElemento.Totales => _documento.Total is not { } total ? null : c => PlantillaImpreso.EscribirTotales(c, _marca, _documento.Sumas, _documento.EtiquetaTotal, total, _documento.Divisa, _t),
            TipoElemento.Contravalor => _documento.EnEuros is not { } enEuros ? null : c => c.Column(col => PlantillaImpreso.EscribirContravalor(col, _t, enEuros, _documento.Impuesto)),
            TipoElemento.Vencimientos => Vencimientos(e),
            TipoElemento.CuentaCobro => CuentaCobro(e),
            TipoElemento.Firma => c => PlantillaImpreso.EscribirFirma(c, _lector.Escribir(e.Texto), alto: e.Alto is { } alto ? (float)alto * PuntosPorMilimetro : 32f),
            TipoElemento.QrTributario => _documento.Qr is not { } qr ? null : c => c.Column(col => PlantillaImpreso.EscribirQr(col, qr)),
            TipoElemento.Avisos => Seguidos(_documento.Avisos, (col, a) => PlantillaImpreso.EscribirAviso(col, a.Tono, t => Aviso(t, a))),
            TipoElemento.Menciones => Seguidos(_documento.Menciones, PlantillaImpreso.EscribirMencion),
            _ => null,
        };
        return dibujo is null ? null : hueco => dibujo(ConEstilo(_marcas is null ? hueco : hueco.Background(_marcas.Para(e.Id)), e));
    }

    private IContainer ConEstilo(IContainer hueco, Elemento e)
    {
        var s = e.Estilo;
        hueco = s.Fondo is null ? hueco : hueco.Background(Tono(s.Fondo, Colors.White));
        hueco = s.Borde <= 0m ? hueco : hueco.Border((float)s.Borde).BorderColor(Tono(s.ColorBorde, PlantillaImpreso.Raya));
        hueco = s.Relleno <= 0m ? hueco : hueco.Padding((float)s.Relleno);
        return s is { Letra: null, Negrita: false, Cursiva: false } && (s.Color is null || e.Tipo == TipoElemento.Raya) ? hueco : hueco.DefaultTextStyle(x => Letra(x, s));
    }

    private TextStyle Letra(TextStyle estilo, EstiloDiseno s)
    {
        estilo = s.Letra is { } tamano ? estilo.FontSize((float)tamano) : estilo;
        estilo = s.Negrita ? estilo.Bold() : estilo;
        estilo = s.Cursiva ? estilo.Italic() : estilo;
        return s.Color is null ? estilo : estilo.FontColor(Tono(s.Color, PlantillaImpreso.Tinta));
    }

    private Color Tono(string? color, Color siNo) => color?.Trim().ToLowerInvariant() switch
    {
        null or "" => siNo,
        "tinta" => PlantillaImpreso.Tinta,
        "gris" => PlantillaImpreso.Gris,
        "marca" => _marca,
        "rojo" => PlantillaImpreso.Rojo,
        var otro => RevisorDeDisenos.EsColor(otro) ? Color.FromHex(otro) : siNo,
    };

    private static IContainer Alinear(IContainer hueco, Alineacion alineacion) => alineacion switch
    {
        Alineacion.Centro => hueco.AlignCenter(),
        Alineacion.Derecha => hueco.AlignRight(),
        _ => hueco,
    };

    private static void Alinear(TextDescriptor t, Alineacion alineacion)
    {
        switch (alineacion)
        {
            case Alineacion.Centro:
                t.AlignCenter();
                break;
            case Alineacion.Derecha:
                t.AlignRight();
                break;
            case Alineacion.Justificado:
                t.Justify();
                break;
        }
    }

    /// <summary>Un texto ya escrito, con el número de página donde vaya.</summary>
    private static void Escribir(TextDescriptor t, string texto, Alineacion alineacion)
    {
        Alinear(t, alineacion);
        var desde = 0;
        for (var i = 0; i < texto.Length; i++)
        {
            if (texto[i] is not (CamposDeImpreso.MarcaPagina or CamposDeImpreso.MarcaPaginas))
            {
                continue;
            }

            if (i > desde)
            {
                t.Span(texto[desde..i]);
            }

            if (texto[i] == CamposDeImpreso.MarcaPagina)
            {
                t.CurrentPageNumber();
            }
            else
            {
                t.TotalPages();
            }

            desde = i + 1;
        }

        if (desde < texto.Length)
        {
            t.Span(texto[desde..]);
        }
    }

    private Action<IContainer>? Texto(Elemento e)
    {
        var texto = _lector.Escribir(e.Texto);
        return string.IsNullOrWhiteSpace(texto) ? null : hueco => ConRotulo(hueco, e, c => c.Text(t => Escribir(t, texto, e.Estilo.Alineacion)));
    }

    /// <summary>El rótulo en pequeño encima, si lo lleva.</summary>
    private void ConRotulo(IContainer hueco, Elemento e, Action<IContainer> contenido)
    {
        if (_lector.Escribir(e.Rotulo) is not { Length: > 0 } rotulo)
        {
            contenido(hueco);
            return;
        }

        hueco.Column(col =>
        {
            Alinear(col.Item(), e.Estilo.Alineacion).Text(rotulo).NormalWeight().FontSize(8).FontColor(PlantillaImpreso.Gris);
            contenido(col.Item());
        });
    }

    private Action<IContainer>? Datos(Elemento e)
    {
        var datos = e.Datos.Where(d => _lector.Cumple(d.Condicion)).Select(d => (Etiqueta: _lector.Escribir(d.Rotulo), Valor: (string?)_lector.Escribir(d.Valor)))
            .Where(d => !string.IsNullOrWhiteSpace(d.Valor)).ToList();
        return datos.Count == 0 ? null : e.Disposicion switch
        {
            DisposicionDatos.Renglones => hueco => hueco.Column(col => datos.ForEach(d =>
            {
                if (string.IsNullOrWhiteSpace(d.Etiqueta))
                {
                    PlantillaImpreso.Renglon(col, d.Valor);
                }
                else
                {
                    PlantillaImpreso.Dato(col, d.Etiqueta, d.Valor);
                }
            })),
            DisposicionDatos.Sumas => hueco => hueco.Column(col => datos.ForEach(d => col.Item().PaddingVertical(1.5f).Row(fila =>
            {
                fila.RelativeItem().Text(d.Etiqueta);
                fila.AutoItem().PaddingLeft(8).Text(d.Valor);
            }))),
            _ => hueco => hueco.Column(col => PlantillaImpreso.EscribirDatos(col, _marca, datos, Math.Clamp(e.PorFila, 1, 6))),
        };
    }

    private Action<IContainer>? Imagen(Elemento e, float ancho)
    {
        var imagen = e.ImagenId is { } id ? _imagenes.GetValueOrDefault(id) : _documento.Emisor.LogoPng;
        if (imagen is not { Length: > 0 })
        {
            return null;
        }

        return hueco =>
        {
            hueco = Alinear(hueco, e.Estilo.Alineacion);
            hueco = e.Ancho is { } suyo ? hueco.Width(Math.Min(ancho, (float)suyo * PuntosPorMilimetro)) : hueco;
            if (e.Alto is null && e.Ancho is not null)
            {
                hueco.Image(imagen).FitWidth();
            }
            else
            {
                hueco.Height((float)(e.Alto ?? 18m), Unit.Millimetre).Image(imagen).FitArea();
            }
        };
    }

    private Action<IContainer>? Codigo(Elemento e, float ancho)
    {
        var dato = _lector.Escribir(e.Texto).Trim();
        if (dato.Length == 0)
        {
            return null;
        }

        if (e.Codigo == ClaseCodigo.Qr)
        {
            // Más datos de los que caben en un QR: no se puede dibujar.
            if (System.Text.Encoding.UTF8.GetByteCount(dato) > 2300)
            {
                return null;
            }

            using var generador = new QRCodeGenerator();
            var qr = new PngByteQRCode(generador.CreateQrCode(dato, QRCodeGenerator.ECCLevel.M)).GetGraphic(12, drawQuietZones: false);
            var lado = Math.Min(ancho, (float)(e.Ancho ?? e.Alto ?? 25m) * PuntosPorMilimetro);
            return hueco => ConRotulo(hueco, e, c => Alinear(c, e.Estilo.Alineacion).Width(lado).Image(qr));
        }

        var barras = e.Codigo == ClaseCodigo.Ean13 ? CodigoDeBarrasPdf.Ean13(dato) : CodigoDeBarrasPdf.Code128(dato);
        if (barras is null)
        {
            return null;
        }

        var medida = Math.Min(ancho / PuntosPorMilimetro, (float)(e.Ancho ?? (decimal)(barras.AnchoMinimo * 1.2f)));
        return hueco => ConRotulo(hueco, e, c =>
            Alinear(c, e.Estilo.Alineacion).Width(medida, Unit.Millimetre).Column(col => EtiquetaDeArticulo.PintarBarras(col, barras, medida, (float)(e.Alto ?? 12m), (float)(e.Estilo.Letra ?? 8m))));
    }

    private Action<IContainer> Emisor(Elemento e)
    {
        var emisor = _documento.Emisor;
        emisor = e.ConLogo ? emisor : emisor with { LogoPng = null };
        emisor = e.ConContacto ? emisor : emisor with { Telefono = string.Empty, Web = string.Empty, EmailContacto = string.Empty };
        return hueco => Alinear(hueco, e.Estilo.Alineacion).Column(col => PlantillaImpreso.EscribirEmisor(col, emisor, _marca, _t));
    }

    /// <summary>Los plazos cuando son varios, con la fecha y el importe de cada uno.</summary>
    private Action<IContainer>? Vencimientos(Elemento e) => _documento.Plazos.Count < 2 ? null : hueco => ConRotulo(hueco, e, c => c.Column(col =>
    {
        foreach (var plazo in _documento.Plazos)
        {
            col.Item().Text(t =>
            {
                Alinear(t, e.Estilo.Alineacion);
                t.Span($"{_t.Dia(plazo.Fecha)}: {_t.Importe(plazo.Importe, _documento.Divisa)}");
            });
        }
    }));

    /// <summary>La cuenta en la que tiene que ingresar.</summary>
    private Action<IContainer>? CuentaCobro(Elemento e) => _documento.Cuenta is not { } cuenta ? null : hueco => ConRotulo(hueco, e, c => c.Column(col =>
    {
        col.Item().Text(cuenta.IbanFormateado).SemiBold();
        PlantillaImpreso.Renglon(col, cuenta.Banco);
        PlantillaImpreso.Renglon(col, cuenta.Bic is { } bic ? $"BIC (SWIFT): {bic}" : null);
    }));

    private static void Aviso(TextDescriptor t, AvisoVisto aviso)
    {
        for (var i = 0; i < aviso.Renglones.Count; i++)
        {
            var renglon = aviso.Renglones[i];
            var escrito = i + 1 < aviso.Renglones.Count ? t.Line(renglon.Texto) : t.Span(renglon.Texto);
            escrito = renglon.Destacado ? escrito.SemiBold() : escrito;
            escrito = renglon.Pequeno ? escrito.FontSize(8.5f) : escrito;
            if (aviso.Tono.Hex == PlantillaImpreso.Rojo.Hex)
            {
                escrito.FontColor(aviso.Tono);
            }
        }
    }

    /// <summary>Uno debajo de otro, con la separación de las franjas.</summary>
    private Action<IContainer>? Seguidos<T>(IReadOnlyList<T> cosas, Action<ColumnDescriptor, T> escribir) => cosas.Count == 0 ? null : hueco => hueco.Column(col =>
    {
        col.Spacing((float)_diseno.Hoja.Separacion);
        foreach (var cosa in cosas)
        {
            escribir(col, cosa);
        }
    });

    // Una letra mide de ancho algo más de la mitad que de alto.
    private static float AnchoTexto(string texto, float letra) => texto.Length * letra * 0.58f;

    /// <summary>De lado a lado de la página, en diagonal y muy claro.</summary>
    private static void MarcaDeAgua(IContainer fondo, string texto, PageSize papel)
    {
        texto = texto.Replace('\n', ' ');
        var letra = Math.Min(110f, papel.Width / (texto.Length * 0.58f));
        var ancho = AnchoTexto(texto, letra) * 1.1f;
        fondo.PaddingLeft(papel.Width / 2f).PaddingTop(papel.Height / 2f).Unconstrained().Rotate(-45).TranslateX(-ancho / 2f).TranslateY(-letra * 0.6f).Width(ancho)
            .Text(t =>
            {
                t.AlignCenter();
                t.Span(texto).Bold().FontSize(letra).FontColor(Color.FromHex("#ECECEC"));
            });
    }
}
