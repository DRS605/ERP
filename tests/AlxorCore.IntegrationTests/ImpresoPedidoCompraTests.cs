using System.Net;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text.Json;
using System.Text.Json.Nodes;
using AlxorCore.Documentos.Aplicacion;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// C1: el pedido de compra en papel y por correo. Sale en el idioma del proveedor, con sus referencias y el lugar de cada entrega, con el diseño que se le haya asignado, y al
/// enviarlo queda anotado. Se lee el PDF real.
/// </summary>
public sealed class ImpresoPedidoCompraTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ImpresoPedidoCompraTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    // ------------------------------------------------------------------------- Ayudas

    private static async Task<JsonElement> JsonAsync(Task<HttpResponseMessage> peticion, HttpStatusCode estado = HttpStatusCode.OK)
    {
        var r = await peticion;
        var texto = await r.Content.ReadAsStringAsync();
        r.StatusCode.Should().Be(estado, "{0}", texto);
        return texto.Length == 0 ? default : JsonSerializer.Deserialize<JsonElement>(texto);
    }

    private static async Task HechoAsync(Task<HttpResponseMessage> peticion)
    {
        var r = await peticion;
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
    }

    private static Task<JsonElement> CrearAsync(HttpClient c, string ruta, object datos) => JsonAsync(c.PostAsJsonAsync(ruta, datos), HttpStatusCode.Created);

    private static async Task<string> RechazoAsync(Task<HttpResponseMessage> peticion, HttpStatusCode estado) => (await JsonAsync(peticion, estado)).GetProperty("codigo").GetString()!;

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string Compactar(string texto) => new(texto.Where(ch => !char.IsWhiteSpace(ch)).ToArray());

    private static string Texto(byte[] pdf)
    {
        using var documento = PdfDocument.Open(pdf);
        return Compactar(string.Concat(documento.GetPages().Select(p => p.Text)));
    }

    private static async Task<string> PdfAsync(HttpClient c, string ruta)
    {
        var r = await c.GetAsync(ruta);
        r.StatusCode.Should().Be(HttpStatusCode.OK, "{0}", $"{ruta}: {(r.IsSuccessStatusCode ? "" : await r.Content.ReadAsStringAsync())}");
        return Texto(await r.Content.ReadAsByteArrayAsync());
    }

    private static void Lleva(string papel, params string[] textos) => textos.Should().OnlyContain(t => papel.Contains(Compactar(t), StringComparison.Ordinal), "el papel dice: {0}", papel);

    private static void NoLleva(string papel, params string[] textos) => textos.Should().NotContain(t => papel.Contains(Compactar(t), StringComparison.Ordinal), "el papel dice: {0}", papel);

    private static async Task<Guid> ProveedorAsync(HttpClient c, string nombre = "Semillas del Sur SL", string? email = null) => Id(await CrearAsync(c, "/proveedores", new
    {
        Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Email = email, Calle = "Carretera de Málaga 7", CodigoPostal = "04740", Poblacion = "Roquetas de Mar", Provincia = "Almería", Pais = "ES",
    }));

    private static async Task<Guid> PedidoAsync(HttpClient c, Guid proveedor, bool confirmar = true) =>
        Id(await CrearAsync(c, "/compras/pedidos", new { ProveedorId = proveedor, Confirmar = confirmar, Lineas = new[] { new { Descripcion = "Bandejas", Cantidad = 100m, PrecioUnitario = 0.35m, CodigoIva = "IVA21" } } }));

    private (HttpClient Cliente, CorreoDePrueba Correo) Conectar()
    {
        var correo = new CorreoDePrueba();
        return (_fabrica.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IServicioCorreo>(_ => correo))).CreateClient(), correo);
    }

    private async Task<(HttpClient Cliente, CorreoDePrueba Correo)> ConCorreoAsync()
    {
        var (suyo, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (c, correo) = Conectar();
        c.DefaultRequestHeaders.Authorization = suyo.DefaultRequestHeaders.Authorization;
        return (c, correo);
    }

    /// <summary>Guarda lo que se manda. Se le puede decir que falle, o que haga algo mientras lo manda.</summary>
    private sealed class CorreoDePrueba : IServicioCorreo
    {
        public List<MensajeCorreo> Mensajes { get; } = [];

        public string? FallaA { get; set; }

        public Func<Task>? Mientras { get; set; }

        public async Task EnviarAsync(MensajeCorreo mensaje, CancellationToken ct = default)
        {
            if (FallaA is { } falla && mensaje.Para.Contains(falla, StringComparison.Ordinal))
            {
                throw new SmtpException("El servidor no contesta.");
            }

            if (Mientras is { } mientras)
            {
                await mientras();
            }

            Mensajes.Add(mensaje);
        }
    }

    // ------------------------------------------------------------------------- El papel

    [Fact]
    public async Task Lleva_los_datos_del_proveedor_sus_referencias_y_donde_y_cuando_se_entrega()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var central = Id(await CrearAsync(c, "/inventario/almacenes", new { Codigo = "CEN", Nombre = "Almacén central", Direccion = new { Calle = "Polígono La Redonda 4", CodigoPostal = "04710", Poblacion = "Santa María del Águila" } }));
        var norte = Id(await CrearAsync(c, "/inventario/almacenes", new { Codigo = "NOR", Nombre = "Almacén norte" }));
        var articulo = Id(await CrearAsync(c, "/productos", new { Nombre = "Abono foliar", Tipo = "Bien", Unidad = "kg", PrecioCompra = 2m, PrecioVenta = 3m }));
        var transportista = Id(await CrearAsync(c, "/transportistas", new { Nombre = "Portes del Levante SL" }));
        var forma = Id(await CrearAsync(c, "/formas-pago", new { Nombre = "Confirming 90 días", GeneraVencimiento = true, DiasVencimiento = 90, MedioPago = "Transferencia" }));
        var proveedor = await ProveedorAsync(c);
        var (dia, otroDia) = (Ayudas.Hoy.AddDays(5), Ayudas.Hoy.AddDays(9));
        var pedido = await CrearAsync(c, "/compras/pedidos", new
        {
            ProveedorId = proveedor, AlmacenId = central, FechaPrevista = dia, Referencia = "OF-118", AtencionDe = "Luis Romero", TransportistaId = transportista, FormaPagoId = forma, Incoterm = "DAP", Portes = "Pagados",
            Observaciones = "Descarga de 8 a 13 h", NotasInternas = "Es más caro que el otro",
            Lineas = new object[]
            {
                new { ProductoId = articulo, Descripcion = "Abono foliar", Cantidad = 500m, PrecioUnitario = 2m, CodigoIva = "IVA10", Descuento = 10m, Descuento2 = 5m, ReferenciaProveedor = "AF-25" },
                new { Descripcion = "Bandejas", Cantidad = 100m, PrecioUnitario = 0.35m, CodigoIva = "IVA21", AlmacenId = norte, FechaPrevista = otroDia },
            },
        });
        var ruta = $"/compras/pedidos/{Id(pedido)}/pdf";

        var papel = await PdfAsync(c, ruta);
        Lleva(papel, "Pedido de compra", pedido.GetProperty("numeroCompleto").GetString()!, "Borrador, sin confirmar", "Proveedor", "Semillas del Sur SL", "Carretera de Málaga 7", "04740 Roquetas de Mar (Almería)",
            "Entregar en", "Almacén central", "Polígono La Redonda 4", "OF-118", "Luis Romero", "Portes del Levante SL", "Confirming 90 días", "DAP", "Pagados", "Comprador", "Ana", $"{dia:dd/MM/yyyy}",
            "AF-25", "500 kg", "10 % + 5 %", "855,00", "Entregar en: Almacén norte", $"Entregar el {otroDia:dd/MM/yyyy}", "35,00", "Base imponible", "890,00", "85,50", "7,35", "982,85", "Descarga de 8 a 13 h",
            "Rogamos indiquen el número de este pedido");
        NoLleva(papel, "Es más caro que el otro", "Cliente", "Se envía a", "Sustituye");
        papel.IndexOf(Compactar("Entregar en: Almacén central"), StringComparison.Ordinal).Should().BeLessThan(papel.IndexOf(Compactar("Entregar en: Almacén norte"), StringComparison.Ordinal));

        await HechoAsync(c.PostAsync($"/compras/pedidos/{Id(pedido)}/confirmar", null));
        NoLleva(await PdfAsync(c, ruta), "Borrador");
        await HechoAsync(c.PostAsync($"/compras/pedidos/{Id(pedido)}/cancelar", null));
        papel = await PdfAsync(c, ruta);
        Lleva(papel, "CANCELADO");
        NoLleva(papel, "Rogamos indiquen");
    }

    [Fact]
    public async Task Sale_en_el_idioma_y_en_la_moneda_del_proveedor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await HechoAsync(c.PostAsJsonAsync("/tipos-cambio", new { Divisa = "USD", Fecha = Ayudas.Hoy, TasaEur = 0.8m }));
        var proveedor = Id(await CrearAsync(c, "/proveedores", new
        {
            Nombre = "Midwest Seeds Inc", NifFiscal = "US-99120", Calle = "12 Grain Street", CodigoPostal = "50309", Poblacion = "Des Moines", Provincia = "Iowa", Pais = "US", Divisa = "USD", Idioma = "en",
        }));
        var almacen = Id(await CrearAsync(c, "/inventario/almacenes", new { Codigo = "CEN", Nombre = "Almacén central", Direccion = new { Calle = "Polígono La Redonda 4", CodigoPostal = "04710", Poblacion = "El Ejido" } }));
        var pedido = await CrearAsync(c, "/compras/pedidos", new { ProveedorId = proveedor, AlmacenId = almacen, Lineas = new[] { new { Descripcion = "Seed drill", Cantidad = 2m, PrecioUnitario = 1200.5m, CodigoIva = "IVA0" } } });
        pedido.GetProperty("divisa").GetString().Should().Be("USD");
        var ruta = $"/compras/pedidos/{Id(pedido)}/pdf";

        // A un proveedor de fuera se le dice en qué país se entrega.
        Lleva(await PdfAsync(c, ruta), "Purchase order", "Supplier", "Deliver to", "United States", "Polígono La Redonda 4", "Spain", "Currency USD", "2,401.00", "Please quote this order number");
        Lleva(await PdfAsync(c, $"{ruta}?idioma=es"), "Pedido de compra", "Proveedor", "Estados Unidos", "2.401,00");
        (await RechazoAsync(c.GetAsync($"{ruta}?idioma=xx"), HttpStatusCode.BadRequest)).Should().StartWith("idioma");

        var uno = await c.GetAsync(ruta);
        uno.Content.Headers.ContentDisposition!.FileName.Should().Contain("purchase-order", "el fichero también va en su idioma");
    }

    [Fact]
    public async Task Varios_en_un_solo_pdf_y_ninguno_de_otra_empresa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (uno, dos) = (await PedidoAsync(c, await ProveedorAsync(c)), await PedidoAsync(c, await ProveedorAsync(c, "Plásticos Marín SL")));
        var r = await c.PostAsJsonAsync("/compras/pedidos/impresion", new { Ids = new[] { dos, uno, dos } });
        var papel = Texto(await r.Content.ReadAsByteArrayAsync());
        papel.IndexOf("PlásticosMarín", StringComparison.Ordinal).Should().BeInRange(0, papel.IndexOf("SemillasdelSur", StringComparison.Ordinal));
        (await RechazoAsync(c.PostAsJsonAsync("/compras/pedidos/impresion", new { Ids = Array.Empty<Guid>() }), HttpStatusCode.BadRequest)).Should().Be("pedido.cuantos_imprimir");

        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await RechazoAsync(otra.GetAsync($"/compras/pedidos/{uno}/pdf"), HttpStatusCode.NotFound)).Should().Be("pedido.no_encontrado");
        (await RechazoAsync(otra.PostAsJsonAsync("/compras/pedidos/impresion", new { Ids = new[] { uno } }), HttpStatusCode.NotFound)).Should().Be("pedido.no_encontrado");
        (await RechazoAsync(otra.GetAsync($"/compras/pedidos/{uno}/destinatarios"), HttpStatusCode.NotFound)).Should().Be("pedido.no_encontrado");
    }

    // ------------------------------------------------------------------------- El correo

    [Fact]
    public async Task Por_correo_llega_al_proveedor_y_queda_anotado()
    {
        var (c, correo) = await ConCorreoAsync();
        var proveedor = await ProveedorAsync(c, email: "ventas@semillas.es");
        var pedido = await PedidoAsync(c, proveedor, confirmar: false);
        var enviar = $"/compras/pedidos/{pedido}/enviar";
        (await RechazoAsync(c.PostAsJsonAsync(enviar, new { }), HttpStatusCode.Conflict)).Should().Be("pedido.sin_confirmar");
        correo.Mensajes.Should().BeEmpty();
        await HechoAsync(c.PostAsync($"/compras/pedidos/{pedido}/confirmar", null));

        (await JsonAsync(c.GetAsync($"/compras/pedidos/{pedido}/destinatarios"))).EnumerateArray().Select(d => d.GetProperty("email").GetString()).Should().Equal("ventas@semillas.es");
        var enviado = await JsonAsync(c.PostAsJsonAsync(enviar, new { }));
        (enviado.GetProperty("enviadoPor").GetString(), enviado.GetProperty("enviadoA").GetString(), enviado.GetProperty("cambiadoTrasEnviar").GetBoolean()).Should().Be(("Email", "ventas@semillas.es", false));
        enviado.GetProperty("totales").GetProperty("total").GetDecimal().Should().Be(42.35m, "la respuesta trae el pedido entero");
        var mensaje = correo.Mensajes.Should().ContainSingle().Subject;
        (mensaje.Para, mensaje.Asunto).Should().Be(("ventas@semillas.es", $"Pedido de compra {enviado.GetProperty("numeroCompleto").GetString()}"));
        mensaje.Cuerpo.Should().Contain("Adjuntamos nuestro pedido").And.NotContain("sustituye");
        Lleva(Texto(mensaje.Adjunto!), "Pedido de compra", "Bandejas");

        // Cambia después: el siguiente dice a cuál sustituye, en el papel y en el correo, y al mandarlo vuelve a estar al día.
        await JsonAsync(c.PutAsJsonAsync($"/compras/pedidos/{pedido}", new { FechaPrevista = Ayudas.Hoy.AddDays(6) }));
        Lleva(await PdfAsync(c, $"/compras/pedidos/{pedido}/pdf"), $"Sustituye al enviado el {Ayudas.Hoy:dd/MM/yyyy}");
        enviado = await JsonAsync(c.PostAsJsonAsync(enviar, new { Email = "otro@semillas.es" }));
        enviado.GetProperty("cambiadoTrasEnviar").GetBoolean().Should().BeFalse();
        correo.Mensajes[1].Para.Should().Be("otro@semillas.es");
        correo.Mensajes[1].Cuerpo.Should().Contain($"sustituye al enviado el {Ayudas.Hoy:dd/MM/yyyy}");
        Lleva(Texto(correo.Mensajes[1].Adjunto!), "Sustituye al enviado");
        NoLleva(await PdfAsync(c, $"/compras/pedidos/{pedido}/pdf"), "Sustituye");
    }

    [Fact]
    public async Task Lo_que_cambia_mientras_se_manda_no_se_da_por_enviado()
    {
        var (c, correo) = await ConCorreoAsync();
        var pedido = await PedidoAsync(c, await ProveedorAsync(c, email: "ventas@semillas.es"));
        correo.Mientras = () => JsonAsync(c.PutAsJsonAsync($"/compras/pedidos/{pedido}", new { FechaPrevista = Ayudas.Hoy.AddDays(6) }));
        (await JsonAsync(c.PostAsJsonAsync($"/compras/pedidos/{pedido}/enviar", new { }))).GetProperty("cambiadoTrasEnviar").GetBoolean().Should().BeTrue();
    }

    [Fact]
    public async Task Varios_a_la_vez_y_dice_cual_no_ha_salido()
    {
        var (c, correo) = await ConCorreoAsync();
        var bien = await PedidoAsync(c, await ProveedorAsync(c, email: "ventas@semillas.es"));
        var sinEmail = await PedidoAsync(c, await ProveedorAsync(c, "Plásticos Marín SL"));
        var borrador = await PedidoAsync(c, await ProveedorAsync(c, "Envases Rey SL", "ventas@envases.es"), confirmar: false);
        var falla = await PedidoAsync(c, await ProveedorAsync(c, "Cartonajes Sol SL", "ventas@cartonajes.es"));
        correo.FallaA = "cartonajes";

        var hechos = (await JsonAsync(c.PostAsJsonAsync("/compras/pedidos/enviar", new { Ids = new[] { falla, borrador, sinEmail, bien } }))).EnumerateArray()
            .ToDictionary(h => Id(h), h => (Para: h.GetProperty("para").GetString(), Problema: h.GetProperty("problema").GetString()));
        hechos[bien].Should().Be(("ventas@semillas.es", (string?)null));
        hechos[sinEmail].Problema.Should().StartWith("El proveedor no tiene email");
        hechos[borrador].Problema.Should().Be("Confirma el pedido antes de enviarlo.");
        hechos[falla].Problema.Should().StartWith("El servidor de correo no ha admitido el envío");
        correo.Mensajes.Should().ContainSingle();

        // El que no ha salido no queda anotado; y al mandarlo solo, también se explica.
        (await JsonAsync(c.GetAsync($"/compras/pedidos/{falla}"))).GetProperty("enviadoEn").ValueKind.Should().Be(JsonValueKind.Null);
        (await RechazoAsync(c.PostAsJsonAsync($"/compras/pedidos/{falla}/enviar", new { }), HttpStatusCode.BadGateway)).Should().Be("correo.no_enviado");
        (await RechazoAsync(c.PostAsJsonAsync("/compras/pedidos/enviar", new { Ids = Array.Empty<Guid>() }), HttpStatusCode.BadRequest)).Should().Be("pedido.cuantos_enviar");
    }

    // ------------------------------------------------------------------------- El diseño

    [Fact]
    public async Task Se_disena_y_se_asigna_a_todos_o_a_un_proveedor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (suyo, otro) = (await ProveedorAsync(c), await ProveedorAsync(c, "Plásticos Marín SL"));
        var (pedido, deOtro) = (await PedidoAsync(c, suyo), await PedidoAsync(c, otro));
        await HechoAsync(c.PostAsJsonAsync("/personalizacion/campos", new { Entidad = "proveedor", Clave = "zona", Etiqueta = "Zona de compra", Tipo = "Texto" }));
        await HechoAsync(c.PutAsJsonAsync($"/personalizacion/valores/proveedor/{suyo}", new { Valores = new Dictionary<string, string> { ["zona"] = "Poniente" } }));

        var definicion = await JsonAsync(c.GetAsync("/disenos-impresos/definicion/PedidoCompra"));
        async Task<Guid> AltaAsync(string nombre, string texto)
        {
            var contenido = JsonNode.Parse(definicion.GetProperty("estandar").GetRawText())!.AsObject();
            contenido["cuerpo"]!.AsArray().Insert(0, JsonSerializer.SerializeToNode(new { Columnas = new[] { new { Elementos = new[] { new { Id = "propio", Tipo = "Texto", Texto = texto } } } } },
                new JsonSerializerOptions(JsonSerializerDefaults.Web)));
            var alta = await CrearAsync(c, "/disenos-impresos", new { Tipo = "PedidoCompra", Nombre = nombre, Contenido = contenido });
            alta.GetProperty("datos").GetProperty("correcto").GetBoolean().Should().BeTrue("{0}", alta.GetProperty("reparos").GetRawText());
            return Id(alta.GetProperty("datos"));
        }

        Task<HttpResponseMessage> Asignar(object asignacion) => c.PutAsJsonAsync("/disenos-impresos/asignaciones", asignacion);
        var (general, propio) = (await AltaAsync("General", "Diseño de compras"), await AltaAsync("Semillas", "Zona {Proveedor.Campo.zona}, código {Proveedor.Codigo}, tel. {Proveedor.Email}"));
        await HechoAsync(Asignar(new { Tipo = "PedidoCompra", DisenoId = general }));
        var asignada = await JsonAsync(Asignar(new { Tipo = "PedidoCompra", ProveedorId = suyo, DisenoId = propio }));
        (asignada.GetProperty("ambito").GetString(), asignada.GetProperty("proveedor").GetString(), asignada.GetProperty("cliente").ValueKind).Should().Be(("Proveedor", "Semillas del Sur SL", JsonValueKind.Null));
        (await JsonAsync(c.GetAsync($"/disenos-impresos/asignaciones?proveedorId={suyo}"))).EnumerateArray().Should().ContainSingle();

        Lleva(await PdfAsync(c, $"/compras/pedidos/{pedido}/pdf"), "Zona Poniente, código");
        Lleva(await PdfAsync(c, $"/compras/pedidos/{deOtro}/pdf"), "Diseño de compras");
        NoLleva(await PdfAsync(c, $"/compras/pedidos/{pedido}/pdf?diseno=estandar"), "Zona Poniente", "Diseño de compras");
        var juntos = await c.PostAsJsonAsync("/compras/pedidos/impresion", new { Ids = new[] { pedido, deOtro }, Diseno = general.ToString() });
        NoLleva(Texto(await juntos.Content.ReadAsByteArrayAsync()), "Zona Poniente");

        var vista = await JsonAsync(c.PostAsJsonAsync("/disenos-impresos/vista-previa", new { Tipo = "PedidoCompra", Contenido = JsonNode.Parse(definicion.GetProperty("estandar").GetRawText()), DocumentoId = pedido }));
        vista.GetProperty("esEjemplo").GetBoolean().Should().BeFalse();
        vista.GetProperty("paginas").EnumerateArray().Should().ContainSingle();

        // Cada documento, por quien lo recibe; y el proveedor con un diseño asignado no se puede eliminar.
        (await RechazoAsync(Asignar(new { Tipo = "PedidoCompra", ClienteId = Guid.NewGuid(), DisenoId = propio }), HttpStatusCode.BadRequest)).Should().Be("diseno.asignacion");
        (await RechazoAsync(Asignar(new { Tipo = "Factura", ProveedorId = suyo }), HttpStatusCode.BadRequest)).Should().Be("diseno.asignacion");
        (await RechazoAsync(Asignar(new { Tipo = "PedidoCompra", ProveedorId = Guid.NewGuid(), DisenoId = propio }), HttpStatusCode.NotFound)).Should().Be("proveedor.no_encontrado");
        await JsonAsync(Asignar(new { Tipo = "PedidoCompra", ProveedorId = suyo, Quitar = true }), HttpStatusCode.NoContent);
        Lleva(await PdfAsync(c, $"/compras/pedidos/{pedido}/pdf"), "Diseño de compras");
    }
}
