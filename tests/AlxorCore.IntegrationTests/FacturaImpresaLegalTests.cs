using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// La factura impresa lleva el contenido que exige el Reglamento de facturación (RD 1619/2012):
/// domicilio del destinatario, cuadro por tipo impositivo, descuentos, fecha de la operación y, en la
/// rectificativa, su condición, la factura que rectifica y el motivo. Se lee el texto del PDF real.
/// </summary>
public sealed class FacturaImpresaLegalTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FacturaImpresaLegalTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ClienteResp(Guid Id);
    private sealed record FacturaResp(
        Guid Id, string NumeroCompleto, DateOnly FechaEmision, string Tipo, Guid? RectificaFacturaId,
        string? RectificaNumero, DateOnly? RectificaFecha, string ClienteCalle, string ClientePoblacion);

    private static async Task<Guid> ClienteConDomicilioAsync(HttpClient c, string pais = "ES") =>
        (await (await c.PostAsJsonAsync("/clientes", new
        {
            Nombre = "Hortalizas del Poniente SL",
            NifFiscal = "B04123451",
            Calle = "Avda. del Mediterráneo 12",
            CodigoPostal = "04700",
            Poblacion = "El Ejido",
            Provincia = "Almería",
            Pais = pais,
        })).Content.ReadFromJsonAsync<ClienteResp>())!.Id;

    private static object Linea(decimal precio, string iva = "IVA21", decimal descuento = 0m) =>
        new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = precio, CodigoIva = iva, PorcentajeDescuento = descuento };

    private static async Task<FacturaResp> EmitirAsync(HttpClient c, object comando)
    {
        var resp = await c.PostAsJsonAsync("/facturas", comando);
        resp.StatusCode.Should().Be(HttpStatusCode.Created, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<FacturaResp>())!;
    }

    /// <summary>Texto del PDF sin espacios ni saltos, para comparar sin depender de cómo se parte en glifos.</summary>
    private static async Task<string> TextoPdfAsync(HttpClient c, Guid facturaId)
    {
        var resp = await c.GetAsync($"/facturas/{facturaId}/pdf");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var bytes = await resp.Content.ReadAsByteArrayAsync();
        using var pdf = PdfDocument.Open(bytes);
        return Compactar(string.Concat(pdf.GetPages().Select(p => p.Text)));
    }

    private static string Compactar(string texto) => new(texto.Where(ch => !char.IsWhiteSpace(ch)).ToArray());

    [Fact]
    public async Task La_factura_impresa_lleva_el_domicilio_completo_del_destinatario()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteConDomicilioAsync(cliente);
        var factura = await EmitirAsync(cliente, new { ClienteId = clienteId, Lineas = new[] { Linea(100m) } });

        var texto = await TextoPdfAsync(cliente, factura.Id);

        texto.Should().Contain(Compactar("Hortalizas del Poniente SL"));
        texto.Should().Contain(Compactar("NIF: B04123451"));
        texto.Should().Contain(Compactar("Avda. del Mediterráneo 12"));
        texto.Should().Contain(Compactar("04700 El Ejido (Almería)"));
        texto.Should().NotContain("RECTIFICATIVA");
    }

    [Fact]
    public async Task El_destinatario_extranjero_lleva_el_pais_en_el_domicilio()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteConDomicilioAsync(cliente, pais: "PT");
        var factura = await EmitirAsync(cliente, new { ClienteId = clienteId, Lineas = new[] { Linea(100m) } });

        var texto = await TextoPdfAsync(cliente, factura.Id);

        texto.Should().Contain(Compactar("04700 El Ejido (Almería)PT"));
    }

    [Fact]
    public async Task La_rectificativa_impresa_indica_su_condicion_la_factura_rectificada_y_el_motivo()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteConDomicilioAsync(cliente);
        var original = await EmitirAsync(cliente, new { ClienteId = clienteId, Lineas = new[] { Linea(100m) } });

        var resp = await cliente.PostAsJsonAsync($"/facturas/{original.Id}/rectificar",
            new { Motivo = "Descuento no aplicado", Lineas = new[] { Linea(80m) } });
        resp.StatusCode.Should().Be(HttpStatusCode.Created);
        var rect = (await resp.Content.ReadFromJsonAsync<FacturaResp>())!;

        var texto = await TextoPdfAsync(cliente, rect.Id);

        texto.Should().Contain("FACTURARECTIFICATIVA");
        texto.Should().Contain(Compactar($"Rectifica a la factura {original.NumeroCompleto} de {original.FechaEmision:dd/MM/yyyy}"));
        texto.Should().Contain(Compactar("Motivo: Descuento no aplicado"));
        texto.Should().Contain(Compactar("Rectificación por sustitución"));
        texto.Should().Contain(Compactar("Avda. del Mediterráneo 12"));
    }

    [Fact]
    public async Task La_rectificativa_expone_el_numero_y_la_fecha_de_la_factura_rectificada()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteConDomicilioAsync(cliente);
        var original = await EmitirAsync(cliente, new { ClienteId = clienteId, Lineas = new[] { Linea(100m) } });

        var resp = await cliente.PostAsJsonAsync($"/facturas/{original.Id}/rectificar",
            new { Motivo = "Precio mal aplicado", Lineas = new[] { Linea(90m) } });
        var emitida = (await resp.Content.ReadFromJsonAsync<FacturaResp>())!;
        var leida = (await cliente.GetFromJsonAsync<FacturaResp>($"/facturas/{emitida.Id}"))!;

        foreach (var rect in new[] { emitida, leida })
        {
            rect.RectificaFacturaId.Should().Be(original.Id);
            rect.RectificaNumero.Should().Be(original.NumeroCompleto);
            rect.RectificaFecha.Should().Be(original.FechaEmision);
        }

        var ordinaria = (await cliente.GetFromJsonAsync<FacturaResp>($"/facturas/{original.Id}"))!;
        ordinaria.RectificaNumero.Should().BeNull();
        ordinaria.RectificaFecha.Should().BeNull();
    }

    [Fact]
    public async Task Con_varios_tipos_de_iva_el_impreso_desglosa_base_y_cuota_de_cada_uno()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteConDomicilioAsync(cliente);
        var factura = await EmitirAsync(cliente, new
        {
            ClienteId = clienteId,
            Lineas = new[] { Linea(200m, "IVA21"), Linea(150m, "IVA10"), Linea(50m, "IVA10") },
        });

        var texto = await TextoPdfAsync(cliente, factura.Id);

        texto.Should().Contain(Compactar("Base % IVA Cuota IVA"));
        texto.Should().Contain(Compactar("200,00 21% 42,00"));
        texto.Should().Contain(Compactar("200,00 10% 20,00"));
    }

    [Fact]
    public async Task El_descuento_de_linea_sale_en_su_columna()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteConDomicilioAsync(cliente);
        var factura = await EmitirAsync(cliente, new { ClienteId = clienteId, Lineas = new[] { Linea(100m, descuento: 10m) } });

        var texto = await TextoPdfAsync(cliente, factura.Id);

        texto.Should().Contain("Dto.");
        texto.Should().Contain(Compactar("100,00 10% 21% 90,00"));
    }

    [Fact]
    public async Task La_fecha_de_la_operacion_consta_cuando_difiere_de_la_de_expedicion()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteConDomicilioAsync(cliente);
        var hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        var operacion = hoy.AddDays(-3);
        var factura = await EmitirAsync(cliente, new { ClienteId = clienteId, FechaOperacion = operacion, Lineas = new[] { Linea(100m) } });

        var texto = await TextoPdfAsync(cliente, factura.Id);

        texto.Should().Contain(Compactar($"Fecha de la operación: {operacion:dd/MM/yyyy}"));
    }

    [Fact]
    public async Task Sin_fecha_de_operacion_distinta_no_se_imprime()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteConDomicilioAsync(cliente);
        var factura = await EmitirAsync(cliente, new { ClienteId = clienteId, Lineas = new[] { Linea(100m) } });

        var texto = await TextoPdfAsync(cliente, factura.Id);

        texto.Should().NotContain(Compactar("Fecha de la operación"));
    }

    [Fact]
    public async Task El_ticket_impreso_dice_a_quien_se_vende_el_descuento_y_el_recargo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var alta = await c.PostAsJsonAsync("/clientes", new { Nombre = "Ultramarinos Lola", NifFiscal = "B04123451", RecargoEquivalencia = true });
        var cliente = (await alta.Content.ReadFromJsonAsync<ClienteResp>())!.Id;
        var articulo = (await (await c.PostAsJsonAsync("/productos", new { Nombre = "Café molido", PrecioUnitario = 10m, CodigoIva = "IVA21", Clase = "Mercaderia" })).Content.ReadFromJsonAsync<ClienteResp>())!.Id;
        var lineas = new[] { new { ProductoId = articulo, Cantidad = 2m, PrecioUnitario = 10m, PorcentajeDescuento = 10m } };

        var deLola = await c.PostAsJsonAsync("/tickets", new { ClienteId = cliente, Lineas = lineas });
        var anonimo = await c.PostAsJsonAsync("/tickets", new { Lineas = lineas });

        deLola.StatusCode.Should().Be(HttpStatusCode.Created, await deLola.Content.ReadAsStringAsync());
        // 12,10 € de etiqueta × 2 − 10 % = 21,78 €; base 18,00 €, y el recargo (5,2 %) va aparte.
        var texto = await TextoPdfAsync(c, (await deLola.Content.ReadFromJsonAsync<FacturaResp>())!.Id);
        texto.Should().Contain(Compactar("Ultramarinos Lola · NIF B04123451"));
        texto.Should().Contain(Compactar("12,10 € · dto. 10 %"));
        texto.Should().Contain(Compactar("Recargo de equivalencia 0,94 €"));
        texto.Should().Contain(Compactar("22,72 €"));

        var sinCliente = await TextoPdfAsync(c, (await anonimo.Content.ReadFromJsonAsync<FacturaResp>())!.Id);
        sinCliente.Should().NotContain("Recargo").And.NotContain("Lola");
        sinCliente.Should().Contain(Compactar("21,78 €"));
    }
}
