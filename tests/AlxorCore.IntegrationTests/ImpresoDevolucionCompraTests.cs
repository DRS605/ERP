using System.Net.Http.Json;
using System.Net.Mail;
using System.Net;
using System.Text.Json.Nodes;
using System.Text.Json;
using AlxorCore.Documentos.Aplicacion;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>C5: la devolución a proveedor en papel, sola o con otras, con su diseño y por correo.</summary>
public sealed class ImpresoDevolucionCompraTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ImpresoDevolucionCompraTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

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

    private static async Task<Guid> ProveedorAsync(HttpClient c, string nombre = "Semillas del Sur SL", string? email = null, string? idioma = null) => Id(await CrearAsync(c, "/proveedores", new
    {
        Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Email = email, Idioma = idioma, Calle = "Carretera de Málaga 7", CodigoPostal = "04740", Poblacion = "Roquetas de Mar", Provincia = "Almería", Pais = "ES",
    }));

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

    /// <summary>Recibe un artículo por lote y devuelve una parte.</summary>
    private static async Task<JsonElement> DevolucionAsync(HttpClient c, Guid proveedor, string compensacion = "Abono", bool enviar = true)
    {
        var tomate = Id(await CrearAsync(c, "/productos", new { Nombre = "Semilla de tomate", Tipo = "Bien", ControlarStock = true, Unidad = "sobre", PrecioCompra = 2m, PrecioVenta = 4m, CodigoIva = "IVA10", Seguimiento = "Lote" }));
        var albaran = await CrearAsync(c, "/compras/albaranes", new
        {
            ProveedorId = proveedor, Referencia = "ALB-551", Lineas = new[] { new { ProductoId = tomate, Cantidad = 30m, PrecioUnitario = 2.5m, ReferenciaProveedor = "ST-7", Lotes = new[] { new { Codigo = "T-1", Cantidad = 30m } } } },
        });
        return await CrearAsync(c, "/compras/devoluciones", new
        {
            Causa = "Caducada", Explicacion = "Dos cajas fuera de plazo.", Compensacion = compensacion, Autorizacion = "RMA-88", Bultos = 2, Enviar = enviar,
            Lineas = new[] { new { LineaAlbaranId = Id(albaran.GetProperty("lineas")[0]), Cantidad = 12m, Lotes = new[] { new { Codigo = "T-1", Cantidad = 12m } } } },
        });
    }

    private static string Numero(JsonElement e) => e.GetProperty("numeroCompleto").GetString()!;

    [Fact]
    public async Task Lleva_los_importes_solo_si_se_pide_un_abono()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c);
        var abono = await DevolucionAsync(c, proveedor);
        string[] siempre = ["Devolución a proveedor", "Semillas del Sur SL", "04740 Roquetas de Mar", "ALB-551", "RMA-88", "Semilla de tomate", "ST-7", "Lote T-1: 12", "12 sobre", "Dos cajas fuera de plazo."];
        var papel = await PdfAsync(c, $"/compras/devoluciones/{Id(abono)}/pdf");
        Lleva(papel, [.. siempre, Numero(abono), "2,50", "30,00"]);
        var sin = await PdfAsync(c, $"/compras/devoluciones/{Id(abono)}/pdf?valorado=false");
        Lleva(sin, [.. siempre, Numero(abono)]);
        NoLleva(sin, "30,00");

        var repone = await DevolucionAsync(c, proveedor, "Reposicion", enviar: false);
        papel = await PdfAsync(c, $"/compras/devoluciones/{Id(repone)}/pdf");
        Lleva(papel, [.. siempre, Numero(repone)]);
        NoLleva(papel, "30,00");
        Lleva(await PdfAsync(c, $"/compras/devoluciones/{Id(repone)}/pdf?valorado=true&idioma=en"), "30.00", "Semilla de tomate");
        (await RechazoAsync(c.GetAsync($"/compras/devoluciones/{Id(repone)}/pdf?idioma=xx"), HttpStatusCode.BadRequest)).Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Varias_en_un_solo_pdf_y_ninguna_de_otra_empresa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c);
        var (una, otra) = (await DevolucionAsync(c, proveedor), await DevolucionAsync(c, proveedor));
        var r = await c.PostAsJsonAsync("/compras/devoluciones/impresion", new { Ids = new[] { Id(una), Id(otra) } });
        r.StatusCode.Should().Be(HttpStatusCode.OK, "{0}", r.IsSuccessStatusCode ? "" : await r.Content.ReadAsStringAsync());
        Lleva(Texto(await r.Content.ReadAsByteArrayAsync()), Numero(una), Numero(otra));
        (await RechazoAsync(c.PostAsJsonAsync("/compras/devoluciones/impresion", new { Ids = Array.Empty<Guid>() }), HttpStatusCode.BadRequest)).Should().Be("devolucion_compra.cuantas_imprimir");

        var (ajeno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await RechazoAsync(ajeno.GetAsync($"/compras/devoluciones/{Id(una)}/pdf"), HttpStatusCode.NotFound)).Should().Be("devolucion_compra.no_encontrada");
        (await ajeno.PostAsJsonAsync("/compras/devoluciones/impresion", new { Ids = new[] { Id(una) } })).IsSuccessStatusCode.Should().BeFalse();
    }

    [Fact]
    public async Task Por_correo_llega_al_proveedor_en_su_idioma()
    {
        var (c, correo) = await ConCorreoAsync();
        var devolucion = await DevolucionAsync(c, await ProveedorAsync(c, "Seeds Ltd", "sales@seeds.test", "en"));
        (await JsonAsync(c.GetAsync($"/compras/devoluciones/{Id(devolucion)}/destinatarios"))).EnumerateArray().Select(d => d.GetProperty("email").GetString()).Should().Equal("sales@seeds.test");
        await HechoAsync(c.PostAsJsonAsync($"/compras/devoluciones/{Id(devolucion)}/enviar", new { }));
        var mensaje = correo.Mensajes.Should().ContainSingle().Subject;
        mensaje.Para.Should().Be("sales@seeds.test");
        mensaje.Asunto.Should().Contain(Numero(devolucion)).And.NotContain("Devolución");
        Lleva(Texto(mensaje.Adjunto!), Numero(devolucion), "Batch T-1: 12", "30.00");
    }
}
