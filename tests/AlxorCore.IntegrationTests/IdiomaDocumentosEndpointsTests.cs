using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AlxorCore.Documentos.Aplicacion;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>V2d3: el presupuesto, el pedido, el albarán, la factura y sus correos, en el idioma del cliente; y siempre se puede sacar una copia en español.</summary>
public class IdiomaDocumentosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public IdiomaDocumentosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record DocumentoDto(Guid Id, string? Idioma);
    private sealed record ClienteDto(Guid Id, string? Idioma);
    private sealed record ProductoDto(Guid Id, string Nombre, Dictionary<string, string> NombreEnIdiomas);
    private sealed record FormaDto(Guid Id, string Nombre, Dictionary<string, string> NombreEnIdiomas);
    private sealed record CargoDto(Guid Id, string Concepto, Dictionary<string, string> ConceptoEnIdiomas);
    private sealed record ProblemaDto(string Codigo);
    private sealed record VistaDto(int Altas, int Cambios, List<JsonElement> Filas);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object cuerpo) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, cuerpo))).Id;

    private static async Task<string?> CodigoAsync(HttpResponseMessage r)
    {
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        return (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo;
    }

    /// <summary>El texto del PDF sin espacios: así da igual por dónde parte los renglones.</summary>
    private static string Texto(byte[] pdf)
    {
        using var documento = PdfDocument.Open(pdf);
        return Junto(string.Concat(documento.GetPages().Select(p => p.Text)));
    }

    private static string Junto(string texto) => new([.. texto.Where(c => !char.IsWhiteSpace(c))]);

    private static async Task<string> PapelAsync(HttpClient c, string ruta) => Texto(await c.GetByteArrayAsync(ruta));

    private static void Lleva(string papel, params string[] textos)
    {
        foreach (var t in textos)
        {
            papel.Should().Contain(Junto(t));
        }
    }

    private static void NoLleva(string papel, params string[] textos)
    {
        foreach (var t in textos)
        {
            papel.Should().NotContain(Junto(t));
        }
    }

    private static async Task<Guid> ClienteAsync(HttpClient c, string nombre, string? idioma, object? mas = null, string nifIva = "DE123456789")
    {
        var id = await CrearAsync(c, "/clientes", new
        {
            Nombre = nombre, Idioma = idioma, NifIva = nifIva, Calle = "Hafenstrasse 12", CodigoPostal = "20457", Poblacion = "Hamburg", Pais = "DE", RegimenIva = "Intracomunitario",
        });
        if (mas is not null)
        {
            (await c.PutAsJsonAsync($"/clientes/{id}", mas)).IsSuccessStatusCode.Should().BeTrue();
        }

        return id;
    }

    private static Task<Guid> NaranjaAsync(HttpClient c) => CrearAsync(c, "/productos", new
    {
        Nombre = "Naranja navel", PrecioUnitario = 1.25m, Tipo = "Bien", Unidad = "kg", NombreEnIdiomas = new Dictionary<string, string?> { ["en"] = "Navel orange", ["DE"] = "Navelorange", ["fr"] = "" },
    });

    [Fact]
    public async Task El_idioma_y_los_nombres_se_guardan_en_sus_fichas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await CodigoAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Mal", Idioma = "xx" }))).Should().Be("idioma.desconocido");
        var cliente = await ClienteAsync(c, "Fresh Fruit Ltd", "EN");
        (await c.GetFromJsonAsync<ClienteDto>($"/clientes/{cliente}"))!.Idioma.Should().Be("en");

        // Cambiar otra cosa no lo toca; elegir el español lo quita.
        (await c.PutAsJsonAsync($"/clientes/{cliente}", new { Observaciones = "Llamar antes" })).EnsureSuccessStatusCode();
        (await c.GetFromJsonAsync<ClienteDto>($"/clientes/{cliente}"))!.Idioma.Should().Be("en");
        (await c.PutAsJsonAsync($"/clientes/{cliente}", new { Idioma = "es" })).EnsureSuccessStatusCode();
        (await c.GetFromJsonAsync<ClienteDto>($"/clientes/{cliente}"))!.Idioma.Should().BeNull();

        var naranja = await NaranjaAsync(c);
        (await c.GetFromJsonAsync<ProductoDto>($"/productos/{naranja}"))!.NombreEnIdiomas.Should().BeEquivalentTo(new Dictionary<string, string> { ["en"] = "Navel orange", ["de"] = "Navelorange" });
        (await c.PutAsJsonAsync($"/productos/{naranja}", new { Alias = "naranjas" })).EnsureSuccessStatusCode();
        (await c.GetFromJsonAsync<ProductoDto>($"/productos/{naranja}"))!.NombreEnIdiomas.Should().HaveCount(2);
        (await CodigoAsync(await c.PutAsJsonAsync($"/productos/{naranja}", new { NombreEnIdiomas = new { es = "Naranja" } }))).Should().Be("idioma.espanol_no_se_traduce");

        var forma = await LeerAsync<FormaDto>(await c.PostAsJsonAsync("/formas-pago", new { Nombre = "Transferencia", GeneraVencimiento = true, DiasVencimiento = 30, NumeroPlazos = 1, NombreEnIdiomas = new { en = "Bank transfer" } }));
        forma.NombreEnIdiomas.Should().ContainKey("en");
        (await LeerAsync<FormaDto>(await c.PutAsJsonAsync($"/formas-pago/{forma.Id}", new { Nombre = "Transferencia a 30 días" }))).NombreEnIdiomas.Should().ContainKey("en", "la pantalla clásica no los manda");
        var cargo = await LeerAsync<CargoDto>(await c.PostAsJsonAsync("/parametros/cargos-defecto", new { Concepto = "Manipulado", Valor = 5m, Calculo = "Importe", Destino = "Aparte", CodigoIva = "IVA21", ConceptoEnIdiomas = new { en = "Handling" } }));
        cargo.ConceptoEnIdiomas.Should().ContainKey("en");
        (await c.GetFromJsonAsync<List<CargoDto>>("/parametros/cargos-defecto"))!.Single().ConceptoEnIdiomas["en"].Should().Be("Handling");
    }

    [Fact]
    public async Task El_presupuesto_el_pedido_y_el_albaran_salen_en_el_idioma_de_quien_los_recibe()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var forma = await CrearAsync(c, "/formas-pago", new { Nombre = "Transferencia a 30 días", GeneraVencimiento = true, DiasVencimiento = 30, NumeroPlazos = 1, NombreEnIdiomas = new { en = "Bank transfer, 30 days" } });
        var cliente = await ClienteAsync(c, "Fresh Fruit GmbH", "en", new { FormaPagoDefectoId = forma });
        var naranja = await NaranjaAsync(c);
        var lineas = new object[]
        {
            new { ProductoId = naranja, Descripcion = "Naranja navel calibre 3", Cantidad = 1200m, PrecioUnitario = 1.25m }, new { Descripcion = "Palés de madera", Cantidad = 2m, PrecioUnitario = 10m },
        };

        var presupuesto = await LeerAsync<DocumentoDto>(await c.PostAsJsonAsync("/presupuestos", new { ClienteId = cliente, Lineas = lineas }));
        (await c.GetFromJsonAsync<DocumentoDto>($"/presupuestos/{presupuesto.Id}"))!.Idioma.Should().Be("en");
        var papel = await PapelAsync(c, $"/presupuestos/{presupuesto.Id}/pdf");
        Lleva(papel, "Quotation", "Navel orange calibre 3", "Palés de madera", "Bank transfer, 30 days", "1,200", "1,520.00 €", "Germany", "VAT no. DE123456789", "Page 1 of 1");
        NoLleva(papel, "Naranja", "Presupuesto", "Cantidad", "Alemania", "Página");

        var pedido = await CrearAsync(c, "/pedidos-venta/desde-presupuesto", new { PresupuestoId = presupuesto.Id, Confirmar = true });
        papel = await PapelAsync(c, $"/pedidos-venta/{pedido}/pdf");
        Lleva(papel, "Order", "Navel orange calibre 3", "Bank transfer, 30 days", "This is not an invoice.");
        NoLleva(papel, "Pedido", "Naranja", "Descripción");

        var suyas = (await c.GetFromJsonAsync<JsonElement>($"/pedidos-venta/{pedido}")).GetProperty("lineas").EnumerateArray();
        var albaran = await CrearAsync(c, $"/pedidos-venta/{pedido}/entregar", new { Lineas = suyas.Select(l => new { LineaPedidoId = l.GetProperty("id").GetGuid(), Cantidad = l.GetProperty("cantidad").GetDecimal() }) });
        var suyo = await c.GetAsync($"/albaranes-venta/{albaran}/pdf?valorado=true");
        suyo.Content.Headers.ContentDisposition!.FileName!.Trim('"').Should().StartWith("delivery-note-");
        papel = Texto(await suyo.Content.ReadAsByteArrayAsync());
        Lleva(papel, "Delivery note", "Navel orange calibre 3", "Received in good order");
        NoLleva(papel, "Albarán", "Naranja", "Recibí");

        // Para la empresa, en español; o en cualquier otro que se pida.
        Lleva(await PapelAsync(c, $"/albaranes-venta/{albaran}/pdf?idioma=es"), "Albarán", "Naranja navel calibre 3", "Alemania");
        Lleva(await PapelAsync(c, $"/pedidos-venta/{pedido}/pdf?idioma=de"), "Auftrag", "Navelorange calibre 3", "Deutschland", "1.200");
        (await CodigoAsync(await c.GetAsync($"/presupuestos/{presupuesto.Id}/pdf?idioma=ruso"))).Should().Be("idioma.desconocido");
    }

    [Fact]
    public async Task La_factura_se_queda_con_el_idioma_y_los_nombres_con_que_se_emitio()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/empresas/actual/plantilla", new { Calle = "Calle Mayor 1", CodigoPostal = "44600", Poblacion = "Alcañiz", Provincia = "Teruel" })).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = "La de siempre", Iban = "ES2000810200280001234567", Predeterminada = true })).EnsureSuccessStatusCode();
        (await c.PostAsJsonAsync("/parametros/cargos-defecto", new { Concepto = "Manipulado", Valor = 0.02m, Calculo = "PorKilo", Destino = "Aparte", CodigoIva = "IVA21", ConceptoEnIdiomas = new { en = "Handling" } })).EnsureSuccessStatusCode();
        var cliente = await ClienteAsync(c, "Fresh Fruit GmbH", "en", new { DescuentoProntoPago = 2.5m });
        var naranja = await CrearAsync(c, "/productos", new { Nombre = "Naranja navel", PrecioUnitario = 1.25m, Tipo = "Bien", Unidad = "kg", PesoNeto = 1m, NombreEnIdiomas = new { en = "Navel orange" } });
        var factura = await LeerAsync<DocumentoDto>(await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = naranja, Descripcion = "Naranja navel", Cantidad = 1200.375m, PrecioUnitario = 1.25m } } }));
        factura.Idioma.Should().Be("en");

        var original = await PapelAsync(c, $"/facturas/{factura.Id}/pdf");
        Lleva(original, "Invoice", "Navel orange", "1,200.375", "Handling (per kilo)", "Early payment discount (2.5%)", "Taxable amount",
            "Entrega intracomunitaria exenta (art. 25 Ley 37/1992).", "Exempt intra-Community supply", "Germany", "Spain", "QR tributario:", "Pay to", "ES20 0081 0200 2800 0123 4567", "Banco Sabadell",
            "BIC (SWIFT): BSABESBBXXX");
        NoLleva(original, "Naranja", "Manipulado", "Vencimiento", "Descuento", "Alemania");

        // Ni cambiar el catálogo ni el idioma del cliente cambia lo que ya tiene.
        (await c.PutAsJsonAsync($"/productos/{naranja}", new { NombreEnIdiomas = new { en = "Orange, navel" } })).EnsureSuccessStatusCode();
        (await c.PutAsJsonAsync($"/clientes/{cliente}", new { Idioma = "fr" })).EnsureSuccessStatusCode();
        (await PapelAsync(c, $"/facturas/{factura.Id}/pdf")).Should().Be(original);
        var copia = await PapelAsync(c, $"/facturas/{factura.Id}/pdf?idioma=es");
        Lleva(copia, "Factura", "Naranja navel", "Manipulado (por kilo)", "Descuento por pronto pago (2,5%)", "Alemania");
        NoLleva(copia, "Exempt intra-Community", "Spain");

        // Su rectificativa ya va en el nuevo.
        var rectificativa = await LeerAsync<DocumentoDto>(await c.PostAsJsonAsync($"/facturas/{factura.Id}/rectificar", new
        {
            Motivo = "Eran menos kilos", Lineas = new[] { new { ProductoId = naranja, Descripcion = "Naranja navel", Cantidad = 1000m, PrecioUnitario = 1.25m, CodigoIva = "IVA21" } },
        }));
        rectificativa.Idioma.Should().Be("fr");
        Lleva(await PapelAsync(c, $"/facturas/{rectificativa.Id}/pdf"), "Facture rectificative", "Allemagne", "Naranja navel");   // sin nombre en francés, el que tiene
    }

    [Fact]
    public async Task La_factura_va_en_el_idioma_de_quien_la_paga_y_el_albaran_en_el_de_quien_lo_recibe()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var central = await ClienteAsync(c, "Zentrale GmbH", "de");
        var tienda = await ClienteAsync(c, "Fresh Shop", "en", new { FacturarAId = central }, "DE987654321");
        var albaran = await CrearAsync(c, "/albaranes-venta", new { ClienteId = tienda, Lineas = new[] { new { Descripcion = "Palés", Cantidad = 2m, PrecioUnitario = 10m } } });

        Lleva(await PapelAsync(c, $"/albaranes-venta/{albaran}/pdf"), "Delivery note", "Invoice to");
        var facturas = await LeerAsync<JsonElement>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { albaran } }));
        var texto = facturas.GetRawText();
        var id = facturas.ValueKind == JsonValueKind.Array ? facturas[0].GetProperty("id").GetGuid() : facturas.GetProperty("id").GetGuid();
        texto.Should().Contain("\"idioma\":\"de\"");
        Lleva(await PapelAsync(c, $"/facturas/{id}/pdf"), "Rechnung", "Geliefert an", "Zentrale GmbH");
    }

    private sealed class CorreoCapturado : IServicioCorreo
    {
        public List<MensajeCorreo> Mensajes { get; } = [];

        public Task EnviarAsync(MensajeCorreo mensaje, CancellationToken ct = default)
        {
            Mensajes.Add(mensaje);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task El_correo_va_en_el_idioma_del_documento()
    {
        var correo = new CorreoCapturado();
        using var fabrica = _fabrica.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IServicioCorreo>(_ => correo)));
        var (c, _) = await Ayudas.ConEmpresaAsync(fabrica);
        var cliente = await ClienteAsync(c, "Obst GmbH", "de");
        var lineas = new[] { new { Descripcion = "Palés", Cantidad = 2m, PrecioUnitario = 10m } };
        var factura = await CrearAsync(c, "/facturas", new { ClienteId = cliente, Lineas = lineas });
        var presupuesto = await CrearAsync(c, "/presupuestos", new { ClienteId = cliente, Lineas = lineas });
        var pedido = await CrearAsync(c, "/pedidos-venta", new { ClienteId = cliente, Lineas = lineas });

        (await c.PostAsJsonAsync($"/facturas/{factura}/enviar", new { Email = "a@obst.de" })).IsSuccessStatusCode.Should().BeTrue();
        (await c.PostAsJsonAsync($"/presupuestos/{presupuesto}/enviar", new { Email = "a@obst.de" })).IsSuccessStatusCode.Should().BeTrue();
        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido}/enviar", new { Email = "a@obst.de" })).IsSuccessStatusCode.Should().BeTrue();

        correo.Mensajes.Select(m => m.Asunto.Split(' ')[0]).Should().Equal("Rechnung", "Angebot", "Auftrag");
        correo.Mensajes[0].Cuerpo.Should().StartWith("Anbei erhalten Sie Ihre Rechnung.");
        correo.Mensajes[1].Cuerpo.Should().Contain("gültig bis");
        Lleva(Texto(correo.Mensajes[0].Adjunto!), "Rechnung", "Nettobetrag");
    }

    [Fact]
    public async Task Los_nombres_se_importan_y_se_exportan_con_los_articulos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        const string Fichero = "Código;Nombre;Nombre en inglés;Nombre en alemán\nNAR;Naranja navel;Navel orange;Navelorange\nLIM;Limón verna;;\n";
        (await c.PostAsJsonAsync("/productos/importar", new { Contenido = Fichero, Previsualizar = false })).IsSuccessStatusCode.Should().BeTrue();

        var articulos = (await c.GetFromJsonAsync<List<ProductoDto>>("/productos"))!;
        articulos.Single(a => a.Nombre == "Naranja navel").NombreEnIdiomas.Should().BeEquivalentTo(new Dictionary<string, string> { ["en"] = "Navel orange", ["de"] = "Navelorange" });
        articulos.Single(a => a.Nombre == "Limón verna").NombreEnIdiomas.Should().BeEmpty();
    }
}
