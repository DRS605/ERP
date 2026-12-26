using AlxorCore.Compras.Dominio;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Documentos.Disenos;
using AlxorCore.Documentos.Infraestructura.Impresos;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Formulas;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>El motor de impresos: los diseños estándar, lo que se puede poner en uno propio y lo que se rechaza.</summary>
public sealed class ImpresosTests
{
    private static readonly IReadOnlyDictionary<Guid, byte[]> SinImagenes = new Dictionary<Guid, byte[]>();
    private static readonly IReadOnlyList<CampoPropio> Propios =
    [
        new("cliente", "num_socio", "Número de socio", FormatoValor.Texto), new("articulo", "alta", "Alta en catálogo", FormatoValor.Fecha), new("factura", "obra", "Obra", FormatoValor.Texto),
        new("proveedor", "zona", "Zona de compra", FormatoValor.Texto),
    ];

    private readonly Avisos _avisos = new();

    static ImpresosTests() => QuestPDF.Settings.License = QuestPDF.Infrastructure.LicenseType.Community;

    public static TheoryData<TipoImpreso> Tipos => new(Enum.GetValues<TipoImpreso>());

    private MotorImpresos Motor => new(new ImpresorDeDocumentos(new RelojFijo(), _avisos), new RelojFijo());

    private static AjusteImpreso Con(Diseno diseno, IReadOnlyDictionary<Guid, byte[]>? imagenes = null) => new("Propio", diseno, imagenes ?? SinImagenes, DatosDeApoyo.Ninguno with { CamposPropios = Propios });

    // ------------------------------------------------------------------------- Los estándar

    [Theory]
    [MemberData(nameof(Tipos))]
    public void El_estandar_pasa_la_revision_y_se_guarda_sin_perder_nada(TipoImpreso tipo)
    {
        var estandar = Motor.Estandar(tipo);
        Motor.Revisar(tipo, estandar, [], SinImagenes).Should().BeEmpty();
        Diseno.DeJson(estandar.EnJson()).Should().BeEquivalentTo(estandar, o => o.WithStrictOrdering());
    }

    [Fact]
    public void Los_textos_del_estandar_estan_en_todos_los_idiomas()
    {
        var frances = TextosImpreso.De("fr");
        var textos = Enum.GetValues<TipoImpreso>().SelectMany(t => Motor.Estandar(t).Elementos)
            .SelectMany(e => new[] { e.Texto, e.Rotulo }.Concat(e.Datos.SelectMany(d => new[] { d.Rotulo, d.Valor })).Concat(e.Columnas.SelectMany(c => new[] { c.Titulo, c.Detalle })))
            .OfType<string>().Distinct();
        textos.Select(t => Plantilla.ConHuecos(t)!.Value.Frase).Where(f => f.Any(char.IsLetter) && frances.Buscar(f) is null)
            .Should().Equal("{0} kg");
    }

    [Theory]
    [MemberData(nameof(Tipos))]
    public void La_vista_previa_dice_donde_queda_cada_elemento(TipoImpreso tipo)
    {
        var motor = Motor;
        var paginas = motor.VistaPrevia(motor.Ejemplo(tipo, EjemplosDeImpreso.Empresa), Con(motor.Estandar(tipo)));

        var pagina = paginas.Should().ContainSingle().Subject;
        (pagina.Ancho, pagina.Alto).Should().Be((595m, 842m));
        pagina.Svg.Should().StartWith("<svg").And.NotContain("#01FE").And.Contain("Lato");
        pagina.Zonas.Should().OnlyContain(z => z.X >= 0 && z.Y >= 0 && z.Ancho > 0 && z.Alto > 0 && z.X + z.Ancho <= pagina.Ancho && z.Y + z.Alto <= pagina.Alto);

        // Lo que no sale en el ejemplo es lo que no tiene: nada que avisar, ni moneda, ni segunda página.
        var sinSitio = motor.Estandar(tipo).Elementos.Select(e => e.Id).Except(pagina.Zonas.Select(z => z.ElementoId));
        sinSitio.Should().BeSubsetOf(["avisos", "contravalor", "menciones", "sustituido", "borrador", "reposicion", "continua", "empresa", "raya", "pie", "observaciones"]);
    }

    [Theory]
    [MemberData(nameof(Tipos))]
    public void Cada_campo_de_la_lista_tiene_quien_le_de_valor(TipoImpreso tipo)
    {
        var motor = Motor;
        var campos = motor.Campos(tipo, Propios);
        var visto = MotorImpresos.Ver(motor.Ejemplo(tipo, EjemplosDeImpreso.Empresa), Con(motor.Estandar(tipo)));

        campos.Select(c => c.Campo.Clave).Except(visto.Campos).Should().BeEmpty();

        // Las líneas y a quién se factura dejan vacíos los que su documento no tiene.
        visto.Campos.Except(campos.Select(c => c.Campo.Clave)).Select(c => c.Split('.')[0]).Except(["Linea", "FacturarA"]).Should().BeEmpty();
        campos.Select(c => c.Campo.Clave).Should().OnlyHaveUniqueItems();
    }

    [Theory]
    [MemberData(nameof(Tipos))]
    public void Todos_los_campos_y_todos_los_elementos_a_la_vez_se_imprimen(TipoImpreso tipo)
    {
        var motor = Motor;
        var imagen = Guid.NewGuid();
        var campos = motor.Campos(tipo, Propios);
        var estandar = motor.Estandar(tipo);
        var sueltos = campos.Where(c => c.Campo.Fila is null && !c.Campo.Clave.StartsWith("Pagina", StringComparison.Ordinal)).Select(c => new DatoDiseno(c.Campo.Nombre, $"{{{c.Campo.Clave}}}")).ToList();
        var franjas = new List<Franja>
        {
            Franja.De(ColumnaFranja.Con(new Elemento { Id = "logo", Tipo = TipoElemento.Imagen, Alto = 12 }), ColumnaFranja.Con(new Elemento { Id = "imagen", Tipo = TipoElemento.Imagen, ImagenId = imagen, Ancho = 20 })),
            Franja.De(
                new Elemento { Id = "barras", Tipo = TipoElemento.Codigo, Codigo = ClaseCodigo.Code128, Texto = "{Numero}", Alto = 14, Rotulo = "Código" },
                new Elemento { Id = "ean", Tipo = TipoElemento.Codigo, Codigo = ClaseCodigo.Ean13, Texto = "8410000000016" },
                new Elemento { Id = "qr2", Tipo = TipoElemento.Codigo, Codigo = ClaseCodigo.Qr, Texto = "{Numero}|{Fecha}" }),
        };
        franjas.AddRange(sueltos.Chunk(25).Select((d, i) => Franja.De(new Elemento { Id = $"datos{i}", Tipo = TipoElemento.Datos, Datos = d, Disposicion = (DisposicionDatos)((i % 3) + 1) })));
        foreach (var tabla in campos.GroupBy(c => c.Campo.Fila).Where(g => g.Key is not null))
        {
            franjas.AddRange(tabla.Chunk(7).Select((c, i) => Franja.De(new Elemento
            {
                Id = $"{tabla.Key}{i}", Tipo = TipoElemento.Tabla, Origen = tabla.Key!, Rayado = (RayadoTabla)((i % 4) + 1), Columnas = c.Select(x => new ColumnaDiseno(x.Campo.Nombre, $"{{{x.Campo.Clave}}}")).ToList(),
            })));
        }

        var diseno = estandar with { Cuerpo = [.. estandar.Cuerpo, .. franjas], Hoja = estandar.Hoja with { MarcaDeAgua = "COPIA {Numero}" } };
        IReadOnlyDictionary<Guid, byte[]> imagenes = new Dictionary<Guid, byte[]> { [imagen] = QuestPDF.Helpers.Placeholders.Image(60, 40) };
        motor.Revisar(tipo, diseno, Propios, imagenes).Should().BeEmpty();

        var paginas = motor.VistaPrevia(motor.Ejemplo(tipo, EjemplosDeImpreso.Empresa), Con(diseno, imagenes), 20);
        paginas.SelectMany(p => p.Zonas).Select(z => z.ElementoId).Should().Contain(["imagen", "barras", "ean", "qr2", "datos0", "Linea0"]);
        motor.Pdf(motor.Ejemplo(tipo, EjemplosDeImpreso.Empresa), Con(diseno, imagenes)).Should().NotBeEmpty();
    }

    // ------------------------------------------------------------------------- Lo que no se admite

    public static TheoryData<string, string> Malos => new()
    {
        { "Texto mal escrito", "Texto: En «{Totl}»: No existe el campo «Totl» (carácter 1)." },
        { "Condición que no es sí o no", "Condición: tiene que dar sí o no." },
        { "Campo de la tabla fuera de ella", "Texto: En «{Linea.Precio}»" },
        { "Suma de un texto", "Columna «Descripción»: solo se puede sumar un campo o una fórmula numérica." },
        { "Imagen que no está", "La imagen ya no existe." },
        { "Tabla en la cabecera", "Una tabla solo puede ir en el cuerpo del documento." },
        { "Color", "Color: valor no válido." },
        { "Repetido", "El identificador «cliente» está repetido." },
        { "Letra", "Tamaño de letra: entre 5 y 72 puntos." },
        { "Muy alto", "El contenido no cabe en la hoja: hay elementos más anchos o más altos que el hueco que tienen." },
        { "Página en una condición", "Condición: el número de página solo puede ir en un texto." },
        { "Elemento de otro documento", "Este documento no admite ese elemento." },
        { "Traducción", "Traducción de «Gracias» (en): Falta la llave de cierre de «{Numero»." },
    };

    [Theory]
    [MemberData(nameof(Malos))]
    public void Lo_que_esta_mal_se_dice_con_su_sitio(string caso, string mensaje)
    {
        var estandar = Motor.Estandar(TipoImpreso.Presupuesto);
        Diseno Mas(Elemento e) => estandar with { Cuerpo = [.. estandar.Cuerpo, Franja.De(e)] };
        var texto = new Elemento { Id = "x", Tipo = TipoElemento.Texto, Texto = "Gracias" };
        var tabla = new Elemento { Id = "x", Tipo = TipoElemento.Tabla, Columnas = [new("Descripción", "{Linea.Descripcion}") { Suma = true }] };
        var diseno = caso switch
        {
            "Texto mal escrito" => Mas(texto with { Texto = "{Totl}" }),
            "Condición que no es sí o no" => Mas(texto with { Condicion = "Total" }),
            "Campo de la tabla fuera de ella" => Mas(texto with { Texto = "{Linea.Precio}" }),
            "Suma de un texto" => Mas(tabla),
            "Imagen que no está" => Mas(new Elemento { Id = "x", Tipo = TipoElemento.Imagen, ImagenId = Guid.NewGuid() }),
            "Tabla en la cabecera" => estandar with { Cabecera = [.. estandar.Cabecera, Franja.De(tabla with { Columnas = [new("Cantidad", "{Linea.Cantidad}")] })] },
            "Color" => Mas(texto with { Estilo = new EstiloDiseno { Color = "verdoso" } }),
            "Repetido" => Mas(texto with { Id = "cliente" }),
            "Letra" => Mas(texto with { Estilo = new EstiloDiseno { Letra = 90 } }),
            "Muy alto" => estandar with { Cabecera = [.. estandar.Cabecera, Franja.De(new Elemento { Id = "x", Tipo = TipoElemento.Espacio, Alto = 250 })] },
            "Página en una condición" => Mas(texto with { Condicion = "Pagina = \"1\"" }),
            "Elemento de otro documento" => Mas(new Elemento { Id = "x", Tipo = TipoElemento.QrTributario }),
            _ => Mas(texto) with { Traducciones = new Dictionary<string, IReadOnlyDictionary<string, string>> { ["Gracias"] = new Dictionary<string, string> { ["en"] = "Thanks {Numero" } } },
        };

        var reparo = Motor.Revisar(TipoImpreso.Presupuesto, diseno, Propios, SinImagenes).Should().ContainSingle(r => r.Impide).Subject;
        reparo.Mensaje.Should().StartWith(mensaje);
        if (caso is not ("Muy alto" or "Traducción"))
        {
            reparo.ElementoId.Should().Be(caso == "Repetido" ? "cliente" : "x");
        }
    }

    [Theory]
    [InlineData("titulo", "la clase de documento, el número y la fecha")]
    [InlineData("emisor", "el nombre, el NIF y el domicilio de la empresa")]
    [InlineData("cliente", "el nombre, el NIF y el domicilio del cliente")]
    [InlineData("datos", "la fecha de la operación cuando es distinta de la de emisión")]
    [InlineData("impuestos", "la base, el tipo y la cuota de cada impuesto")]
    [InlineData("totales", "las sumas y el total")]
    [InlineData("avisos", "los datos de la rectificación o de la anulación (elemento «Avisos»)")]
    [InlineData("menciones", "las menciones fiscales")]
    [InlineData("contravalor", "el contravalor en euros de las facturas en otra moneda")]
    [InlineData("lineas", "una tabla con todas las líneas: descripción, cantidad, precio y descuento")]
    [InlineData("qr", "el código QR tributario en la cabecera de la primera página")]
    public void A_una_factura_no_se_le_puede_quitar_ni_condicionar_lo_obligatorio(string id, string que)
    {
        var estandar = Motor.Estandar(TipoImpreso.Factura);
        var mensaje = $"La factura tiene que llevar siempre {que}.";
        Motor.Revisar(TipoImpreso.Factura, Cambiar(estandar, id, _ => null), [], SinImagenes).Select(r => r.Mensaje).Should().Equal(mensaje);
        Motor.Revisar(TipoImpreso.Factura, Cambiar(estandar, id, e => e with { Condicion = "Total > 0" }), [], SinImagenes).Select(r => r.Mensaje).Should().Equal(mensaje);
    }

    [Fact]
    public void Lo_obligatorio_de_una_factura_se_puede_poner_de_otra_manera()
    {
        var estandar = Motor.Estandar(TipoImpreso.Factura);
        var diseno = Cambiar(estandar, "titulo", e => new Elemento { Id = e.Id, Tipo = TipoElemento.Texto, Texto = "{Documento} {Numero}\n{Fecha}" });
        diseno = Cambiar(diseno, "emisor", e => new Elemento { Id = e.Id, Tipo = TipoElemento.Texto, Texto = "{Empresa.Nombre}\n{Empresa.Nif}\n{Empresa.Domicilio}" });
        diseno = Cambiar(diseno, "cliente", e => new Elemento { Id = e.Id, Tipo = TipoElemento.Texto, Texto = "{Cliente.Nombre}\n{Cliente.Nif}\n{Cliente.Calle}\n{Cliente.CodigoPostal} {Cliente.Poblacion}" });
        diseno = Cambiar(diseno, "lineas", e => e with { Columnas = [new("Concepto", "{Linea.Descripcion}"), new("Cantidad", "{Linea.Cantidad}") { Ancho = 60 }, new("Neto", "{Linea.PrecioNeto}") { Ancho = 60 }] });
        Motor.Revisar(TipoImpreso.Factura, diseno, [], SinImagenes).Should().BeEmpty();
    }

    // ------------------------------------------------------------------------- Al imprimir

    [Fact]
    public void Si_un_documento_no_cabe_con_su_diseno_sale_con_el_estandar_y_se_avisa()
    {
        var motor = Motor;
        var estandar = motor.Estandar(TipoImpreso.PedidoVenta);
        var alto = estandar with { Cabecera = [.. estandar.Cabecera, Franja.De(new Elemento { Id = "x", Tipo = TipoElemento.Espacio, Alto = 250 })] };

        motor.Pdf(motor.Ejemplo(TipoImpreso.PedidoVenta, EjemplosDeImpreso.Empresa), Con(alto)).Should().NotBeEmpty();
        _avisos.Textos.Should().Equal("Pedido PV2026/00001: impreso con el diseño estándar. El contenido no cabe en la página con el diseño «Propio».");
    }

    [Fact]
    public void Lo_que_iba_junto_y_no_cabe_en_una_pagina_se_parte()
    {
        var motor = Motor;
        var junta = motor.Estandar(TipoImpreso.PedidoVenta);
        junta = junta with { Cuerpo = junta.Cuerpo.Select(f => f with { Junta = true }).ToList() };
        var largo = EjemplosDeImpreso.De(TipoImpreso.PedidoVenta, EjemplosDeImpreso.Empresa, 40);

        motor.VistaPrevia(largo, Con(junta), 20).Count.Should().BeInRange(4, 8);
        motor.VistaPrevia(largo, Con(junta), 2).Should().HaveCount(2);
        motor.Pdf(largo, Con(junta)).Should().NotBeEmpty();
        _avisos.Textos.Should().BeEmpty();
    }

    [Fact]
    public void Un_texto_propio_sale_en_el_idioma_del_cliente()
    {
        var motor = Motor;
        var estandar = motor.Estandar(TipoImpreso.PedidoVenta);
        var diseno = estandar with
        {
            Cuerpo = [Franja.De(new Elemento { Id = "x", Tipo = TipoElemento.Texto, Texto = "Gracias por el pedido {Numero}\nObservaciones\nSin traducir: {Fecha}" })],
            Traducciones = new Dictionary<string, IReadOnlyDictionary<string, string>> { ["Gracias por el pedido {Numero}"] = new Dictionary<string, string> { ["en"] = "Order {Numero}: thank you" } },
        };
        var ejemplo = motor.Ejemplo(TipoImpreso.PedidoVenta, EjemplosDeImpreso.Empresa);
        var pedido = (PedidoImpreso)ejemplo.Documento;
        var ingles = DocumentoParaVer.De(pedido with { Idioma = "en" }, ejemplo.Emisor);

        var lector = new LectorDeDiseno(MotorImpresos.Ver(ingles, null), [], diseno.Traducciones, new DateOnly(2026, 3, 5));
        lector.Escribir(diseno.Elementos.Single(e => e.Id == "x").Texto).Should().Be("Order PV2026/00001: thank you\nNotes\nSin traducir: 05 Mar 2026");
        lector.Escribir("{NOMBRE.MES(Fecha)}").Should().Be("March");
    }

    [Fact]
    public void Los_datos_de_las_fichas_y_los_campos_propios_se_calculan()
    {
        var motor = Motor;
        var visto = MotorImpresos.Ver(motor.Ejemplo(TipoImpreso.Factura, EjemplosDeImpreso.Empresa), Con(motor.Estandar(TipoImpreso.Factura)));
        var lector = new LectorDeDiseno(visto, Propios, new Dictionary<string, IReadOnlyDictionary<string, string>>(), new DateOnly(2026, 3, 12));
        string Linea(string texto) => string.Join(" / ", visto.FilasDe("Linea").Select(f => lector.Escribir(texto, f, "Linea")));

        lector.Escribir("{Cliente.Codigo} · {Cliente.Campo.num_socio} · {Campo.obra}").Should().Be("430001 · Número de socio · Obra");
        lector.Escribir("{SUMA(Linea.Cantidad * Linea.Articulo.PesoNeto)} kg").Should().Be("79,26 kg");
        lector.Escribir("{SUMA(Vencimiento.Importe) - Total}").Should().Be("0,00 €");
        Linea("{Linea.Articulo.Codigo}").Should().Be("ACE-5L /  / VIN-075 / LOT-01 / ");
        Linea("{Linea.Articulo.Campo.alta}").Should().Be("10/03/2026 /  / 10/03/2026 / 10/03/2026 / ");
        lector.Cumple("Total > 500").Should().BeTrue();
        lector.Cumple("Total > 5000").Should().BeFalse();
    }

    [Fact]
    public void Un_pedido_de_compra_se_dirige_al_proveedor_y_dice_donde_se_entrega_cada_linea()
    {
        var motor = Motor;
        var visto = MotorImpresos.Ver(motor.Ejemplo(TipoImpreso.PedidoCompra, EjemplosDeImpreso.Empresa), Con(motor.Estandar(TipoImpreso.PedidoCompra)));
        var lector = new LectorDeDiseno(visto, Propios, new Dictionary<string, IReadOnlyDictionary<string, string>>(), new DateOnly(2026, 3, 12));
        List<string> Lineas(string texto) => visto.FilasDe("Linea").Select(f => lector.Escribir(texto, f, "Linea")).ToList();

        (visto.EtiquetaCliente, visto.EtiquetaEnvio, visto.Recibe).Should().Be(("Proveedor", "Entregar en", "Almacén central"));
        lector.Escribir("{Proveedor.Nombre} · {Proveedor.Codigo} · {Proveedor.Campo.zona} · {Comprador}").Should().Be("Cooperativa Ejemplo · 400012 · Zona de compra · Marta Sanz");
        Lineas("{UNIR(\" \"; Linea.Cantidad; Linea.Unidad)}").Should().Equal("20 caja", "", "120 ud", "12 ud");
        Lineas("{UNIR(\" + \"; Linea.Descuento; Linea.Descuento2)}").Should().Equal("10% + 5%", "", "", "");
        Lineas("{Linea.PrecioNeto}")[0].Should().Be("82,08");
        Lineas("{Linea.Detalle}").Should().Equal("", "", "Entregar el 17/03/2026", "Cantidad pedida: 15. Cantidad cancelada: 3.");
        Lineas("{Linea.Descripcion}")[1].Should().Be("Envases (20 bultos a 1,50)", "el concepto de una línea va debajo de ella, en su mismo lugar de entrega");
        visto.Sumas.Take(2).Should().Equal(("Suma de las líneas", 2355.6m), ("Portes", 45m));
        Lineas("{Linea.LugarEntrega}").Should().Equal("Entregar en: Almacén central · Polígono Industrial Norte, nave 7 · 44002 Teruel", "Entregar en: Almacén central · Polígono Industrial Norte, nave 7 · 44002 Teruel", "Entregar en: Almacén central · Polígono Industrial Norte, nave 7 · 44002 Teruel",
            "Entregar en: Almacén de Valencia · Calle del Puerto 8 · 46024 Valencia");
        visto.Total.Should().Be(2625.65m);
        motor.Campos(TipoImpreso.PedidoCompra, Propios).Select(c => c.Campo.Clave).Should().Contain("Proveedor.Campo.zona").And.NotContain(c => c.StartsWith("Cliente."));
        motor.Campos(TipoImpreso.PedidoVenta, Propios).Select(c => c.Campo.Clave).Should().Contain("Cliente.Campo.num_socio").And.NotContain(c => c.StartsWith("Proveedor."));
    }

    [Fact]
    public void Un_albaran_de_compra_lleva_lo_recibido_de_cada_pedido_con_sus_lotes_y_sin_valorar_ningun_importe()
    {
        var motor = Motor;
        var ejemplo = motor.Ejemplo(TipoImpreso.AlbaranCompra, EjemplosDeImpreso.Empresa);
        var impreso = (AlbaranCompraImpreso)ejemplo.Documento;
        var visto = MotorImpresos.Ver(ejemplo, Con(motor.Estandar(TipoImpreso.AlbaranCompra)));
        var lector = new LectorDeDiseno(visto, Propios, new Dictionary<string, IReadOnlyDictionary<string, string>>(), new DateOnly(2026, 3, 12));
        List<string> Lineas(DocumentoVisto v, string texto) => v.FilasDe("Linea").Select(f => new LectorDeDiseno(v, Propios, new Dictionary<string, IReadOnlyDictionary<string, string>>(), new DateOnly(2026, 3, 12)).Escribir(texto, f, "Linea")).ToList();

        (visto.EtiquetaCliente, visto.Titulo.Numero, visto.Titulo.Anulado).Should().Be(("Proveedor", "AC2026/00001", null));
        lector.Escribir("{Referencia} · {Pedidos} · {Proveedor.Codigo} · {Matricula} · {Bultos}").Should().Be("A-26/0418 · PC2026/00001, PC2026/00004 · 400012 · 1234 BCD · 24");
        Lineas(visto, "{Linea.Documento}").Should().Equal("Pedido PC2026/00001", "Pedido PC2026/00001", "Pedido PC2026/00001", "Pedido PC2026/00004");
        Lineas(visto, "{Linea.Detalle}").Should().Equal("Lote L26-0311: 48. Caducidad: 30/09/2027\nLote L26-0312: 32. Caducidad: 31/10/2027", "", "Lote CR22-7: 120", "Almacén: Almacén de Valencia");
        Lineas(visto, "{Linea.Caducidad}")[0].Should().Be("30/09/2027", "la que caduca antes");
        Lineas(visto, "{Linea.CosteEntrada}")[0].Should().Be("82,88");
        visto.Total.Should().Be(2625.65m);
        motor.Campos(TipoImpreso.AlbaranCompra, Propios).Select(c => c.Campo.Clave).Should().Contain("Proveedor.Campo.zona").And.NotContain(c => c.StartsWith("Cliente."));

        // Con una línea por valorar, se dice en su precio.
        var sinPrecio = MotorImpresos.Ver(DocumentoParaVer.De(impreso with { Albaran = impreso.Albaran with { Lineas = impreso.Albaran.Lineas.Select(l => l with { SinPrecio = true }).ToList() } }, ejemplo.Emisor), null);
        Lineas(sinPrecio, "{Linea.Precio}{Linea.PrecioPendiente}")[0].Should().Be("Por fijar");

        var almacen = MotorImpresos.Ver(DocumentoParaVer.De(impreso with { Valorado = false, Albaran = impreso.Albaran with { Estado = EstadoAlbaranCompra.Anulado } }, ejemplo.Emisor), null);
        almacen.Titulo.Anulado.Should().Be("Anulado");
        (almacen.Total, almacen.Sumas.Count, almacen.Cuadro.Count).Should().Be((null, 0, 0));
        Lineas(almacen, "{Linea.Precio}{Linea.Base}{Linea.Descuento}{Linea.CosteEntrada}").Should().OnlyContain(x => x.Length == 0).And.HaveCount(3, "sin valorar tampoco salen los conceptos adicionales");
    }

    [Fact]
    public void Una_peticion_de_oferta_dice_lo_que_se_necesita_y_deja_en_blanco_los_precios()
    {
        var motor = Motor;
        var ejemplo = motor.Ejemplo(TipoImpreso.PeticionOferta, EjemplosDeImpreso.Empresa);
        var impresa = (PeticionOfertaImpresa)ejemplo.Documento;
        List<string> Lineas(DocumentoVisto v, string texto) => v.FilasDe("Linea").Select(f => new LectorDeDiseno(v, Propios, new Dictionary<string, IReadOnlyDictionary<string, string>>(), new DateOnly(2026, 3, 19)).Escribir(texto, f, "Linea")).ToList();
        string Escribir(DocumentoVisto v, string texto) => new LectorDeDiseno(v, Propios, new Dictionary<string, IReadOnlyDictionary<string, string>>(), new DateOnly(2026, 3, 19)).Escribir(texto);

        var visto = MotorImpresos.Ver(ejemplo, Con(motor.Estandar(TipoImpreso.PeticionOferta)));
        (visto.EtiquetaCliente, visto.EtiquetaEnvio, visto.Titulo.Numero, visto.Titulo.Anulado, visto.Total).Should().Be(("Proveedor", "Entregar en", "PO2026/00001", null, null));
        Escribir(visto, "{Asunto} · {FechaLimite} · {FechaEntrega} · {Comprador} · {Proveedor.Codigo}").Should().Be("Suministro de primavera · 09/03/2026 · 20/03/2026 · Ana Ejemplo · 400012");
        Lineas(visto, "{Linea.Referencia}|{Linea.Unidad}|{Linea.Contenido}|{Linea.FechaEntrega}").Should().Equal("AOVE-5L-C4|caja|4|20/03/2026", "CR-22|ud||06/04/2026", "|||20/03/2026");
        Lineas(visto, "{Linea.Detalle}").Should().Equal("Acidez máxima 0,3°. Cosecha 2025/2026.", "Entregar el 06/04/2026", "");
        motor.Campos(TipoImpreso.PeticionOferta, Propios).Select(c => c.Campo.Clave).Should().Contain("Proveedor.Campo.zona").And.NotContain(c => c.Contains("Precio") || c.StartsWith("Total") || c.StartsWith("Cliente."));

        var cambiada = MotorImpresos.Ver(DocumentoParaVer.De(impresa with { SustituyeALaDel = new DateOnly(2026, 3, 4) }, ejemplo.Emisor), null);
        cambiada.Titulo.Notas.Should().Equal("Sustituye a la enviada el 04/03/2026");
        MotorImpresos.Ver(DocumentoParaVer.De(impresa with { Peticion = impresa.Peticion with { Situacion = AlxorCore.Compras.Dominio.SituacionPeticion.Anulada } }, ejemplo.Emisor), null).Titulo.Anulado.Should().Be("Anulada");
    }

    [Fact]
    public void Una_devolucion_a_proveedor_dice_de_que_albaran_suyo_es_cada_linea_con_su_lote_y_su_motivo()
    {
        var motor = Motor;
        var ejemplo = motor.Ejemplo(TipoImpreso.DevolucionCompra, EjemplosDeImpreso.Empresa);
        var impresa = (DevolucionCompraImpresa)ejemplo.Documento;
        List<string> Lineas(DocumentoVisto v, string texto) => v.FilasDe("Linea").Select(f => new LectorDeDiseno(v, Propios, new Dictionary<string, IReadOnlyDictionary<string, string>>(), new DateOnly(2026, 3, 19)).Escribir(texto, f, "Linea")).ToList();
        string Escribir(DocumentoVisto v, string texto) => new LectorDeDiseno(v, Propios, new Dictionary<string, IReadOnlyDictionary<string, string>>(), new DateOnly(2026, 3, 19)).Escribir(texto);

        var visto = MotorImpresos.Ver(ejemplo, Con(motor.Estandar(TipoImpreso.DevolucionCompra)));
        (visto.EtiquetaCliente, visto.Titulo.Numero, visto.Titulo.Anulado, visto.Total, visto.EtiquetaTotal).Should().Be(("Proveedor", "DP2026/00001", null, 430.32m, "Total sin IVA"));
        Escribir(visto, "{Motivo} · {Albaranes} · {Autorizacion} · {Compensacion} · {Proveedor.Codigo}").Should().Be("Calidad no conforme: acidez superior a la acordada · A-26/0418, A-26/0431 · RMA-0457 · Abono · 400012");
        Lineas(visto, "{Linea.Documento}").Should().Equal("Albarán A-26/0418 del 12/03/2026", "Albarán A-26/0431 del 14/03/2026");
        Lineas(visto, "{Linea.Detalle}").Should().Equal("Lote L26-0311: 20", "Lote CR22-7: 3\nMotivo: Mercancía deteriorada en el transporte");
        Lineas(visto, "{Linea.Base}").Should().Equal("410,40", "19,92");

        // Sin importes, aunque el diseño los pida.
        var sinImportes = MotorImpresos.Ver(DocumentoParaVer.De(impresa with { Valorada = false, Devolucion = impresa.Devolucion with { Estado = EstadoDevolucionCompra.Preparada } }, ejemplo.Emisor), null);
        (sinImportes.Total, sinImportes.Titulo.Notas.Single()).Should().Be((null, "Pendiente de salida"));
        Lineas(sinImportes, "{Linea.Precio}{Linea.Base}{Linea.Descuento}{Linea.PrecioNeto}").Should().OnlyContain(x => x.Length == 0);
        Escribir(sinImportes, "{Total}{Moneda}").Should().BeEmpty();
    }

    [Theory]
    [InlineData("Borrador", null, "Borrador, sin confirmar")]
    [InlineData("PendienteAprobacion", null, "Pendiente de aprobación")]
    [InlineData("Cancelado", "Cancelado", null)]
    [InlineData("Confirmado", null, "Sustituye al enviado el 04/03/2026")]
    public void Un_pedido_de_compra_dice_si_no_esta_en_firme_o_si_sustituye_a_otro(string estado, string? sello, string? nota)
    {
        var ejemplo = Motor.Ejemplo(TipoImpreso.PedidoCompra, EjemplosDeImpreso.Empresa);
        var impreso = (PedidoCompraImpreso)ejemplo.Documento;
        var titulo = MotorImpresos.Ver(DocumentoParaVer.De(impreso with { Pedido = impreso.Pedido with { Estado = estado }, SustituyeAlDel = new DateOnly(2026, 3, 4) }, ejemplo.Emisor), null).Titulo;
        titulo.Anulado.Should().Be(sello);
        titulo.Notas.Should().Equal(nota is null ? [] : [nota]);
    }

    private static Diseno Cambiar(Diseno diseno, string id, Func<Elemento, Elemento?> como)
    {
        IReadOnlyList<Franja> En(IReadOnlyList<Franja> franjas) => franjas.Select(f => f with
        {
            Columnas = f.Columnas.Select(c => c with { Elementos = c.Elementos.Select(e => e.Id == id ? como(e) : e).OfType<Elemento>().ToList() }).ToList(),
        }).ToList();
        return diseno with { Cabecera = En(diseno.Cabecera), Cuerpo = En(diseno.Cuerpo), Pie = En(diseno.Pie) };
    }

    private sealed class Avisos : IAvisosPeticion
    {
        public List<string> Textos { get; } = [];

        IReadOnlyList<string> IAvisosPeticion.Avisos => Textos;

        public void Avisar(string texto) => Textos.Add(texto);

        public IReadOnlyList<string> Recoger() => throw new NotSupportedException();
    }
}
