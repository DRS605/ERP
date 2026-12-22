using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Xml.Linq;
using AlxorCore.Api.Comun;
using AlxorCore.Api.Servicios;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Multiempresa;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// La fecha de los documentos es la del día en la empresa: entre las doce de la noche y la una o las dos, en UTC todavía es el día
/// anterior, y en Nochevieja el ejercicio anterior. En Canarias, una hora después que en la península.
/// </summary>
public sealed class FechaDeLaEmpresaTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FechaDeLaEmpresaTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed class RelojParado(DateTimeOffset ahora, IContextoEmpresa contexto) : IReloj
    {
        public DateTimeOffset AhoraUtc => ahora;

        public ZonaHoraria Zona => contexto.Zona;
    }

    private sealed record IdResp(Guid Id);
    private sealed record EmpresaResp(string Nif, string Zona);
    private sealed record FacturaResp(Guid Id, string NumeroCompleto, DateOnly FechaEmision, decimal CuotaIva, decimal Total, string Huella, string? HuellaAnterior, DateTimeOffset FechaHoraGenRegistro,
        string? HuellaAnulacion, string? HuellaAnteriorAnulacion, DateTimeOffset? FechaHoraAnulacion);
    private sealed record ProblemaResp(string Codigo);

    /// <summary>La aplicación con el reloj parado en un instante. La sesión se abre con el reloj de verdad: si no, el token no valdría.</summary>
    private WebApplicationFactory<Program> A(string instante)
    {
        var ahora = DateTimeOffset.Parse(instante, CultureInfo.InvariantCulture);
        return _fabrica.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IReloj>(sp => new RelojParado(ahora, sp.GetRequiredService<IContextoEmpresa>()))));
    }

    private static HttpClient Con(WebApplicationFactory<Program> fabrica, HttpClient sesion)
    {
        var c = fabrica.CreateClient();
        c.DefaultRequestHeaders.Authorization = sesion.DefaultRequestHeaders.Authorization;
        return c;
    }

    private static async Task DomicilioAsync(HttpClient c, string codigoPostal) =>
        (await c.PutAsJsonAsync("/empresas/actual/plantilla", new { Calle = "Calle Mayor 1", CodigoPostal = codigoPostal, Poblacion = "Aquí" })).EnsureSuccessStatusCode();

    private static async Task<FacturaResp> FacturarAsync(HttpClient c, Guid cliente)
    {
        var r = await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = new[] { new { Cantidad = 1m, Descripcion = "Género", PrecioUnitario = 100m, CodigoIva = "IVA21" } } });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<FacturaResp>())!;
    }

    private static async Task<Guid> ClienteAsync(HttpClient c) =>
        (await (await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente de Nochevieja SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    [Fact]
    public async Task A_las_doce_y_media_de_ano_nuevo_la_factura_es_del_ano_nuevo_y_en_canarias_aun_no()
    {
        var (sesion, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(sesion);
        await using var nochevieja = A("2031-12-31T23:30:00Z");
        using var c = Con(nochevieja, sesion);

        await DomicilioAsync(c, "28001");
        (await c.GetFromJsonAsync<EmpresaResp>("/empresas/actual"))!.Zona.Should().Be("Europe/Madrid");
        var enMadrid = await FacturarAsync(c, cliente);
        enMadrid.FechaEmision.Should().Be(new DateOnly(2032, 1, 1));
        enMadrid.NumeroCompleto.Should().Contain("2032", "la serie es la del ejercicio de su fecha");

        // Al cambiar el domicilio cambia la hora en el acto.
        await DomicilioAsync(c, "35001");
        (await c.GetFromJsonAsync<EmpresaResp>("/empresas/actual"))!.Zona.Should().Be("Atlantic/Canary");
        var enCanarias = await FacturarAsync(c, cliente);
        enCanarias.FechaEmision.Should().Be(new DateOnly(2031, 12, 31));
        enCanarias.NumeroCompleto.Should().Contain("2031");
    }

    [Theory]
    [InlineData("2032-07-22T22:30:00Z", "28001", "2032-07-23T00:30:00+02:00")]
    [InlineData("2032-07-22T22:30:00Z", "38003", "2032-07-22T23:30:00+01:00")]
    [InlineData("2032-12-22T09:15:30Z", "28001", "2032-12-22T10:15:30+01:00")]
    [InlineData("2032-12-22T09:15:30Z", "38003", "2032-12-22T09:15:30+00:00")]
    public async Task El_registro_verifactu_lleva_la_hora_y_el_huso_de_la_empresa_y_su_huella_se_puede_volver_a_calcular(string instante, string codigoPostal, string declarado)
    {
        var (sesion, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(sesion);
        await DomicilioAsync(sesion, codigoPostal);
        await using var fabrica = A(instante);
        using var c = Con(fabrica, sesion);
        var emitida = await FacturarAsync(c, cliente);
        (await c.PostAsJsonAsync($"/facturas/{emitida.Id}/anular", new { Motivo = "Emitida por error" })).IsSuccessStatusCode.Should().BeTrue();

        // Leída de la base de datos, que guarda el instante en UTC.
        var f = (await sesion.GetFromJsonAsync<FacturaResp>($"/facturas/{emitida.Id}"))!;
        var nif = (await sesion.GetFromJsonAsync<EmpresaResp>("/empresas/actual"))!.Nif;
        f.FechaHoraGenRegistro.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture).Should().Be(declarado);
        f.Huella.Should().Be(Verifactu.CalcularHuella(nif, f.NumeroCompleto, f.FechaEmision, "F1", f.CuotaIva, f.Total, f.HuellaAnterior, f.FechaHoraGenRegistro));
        f.HuellaAnulacion.Should().Be(Verifactu.CalcularHuellaAnulacion(nif, f.NumeroCompleto, f.FechaEmision, f.HuellaAnteriorAnulacion, f.FechaHoraAnulacion!.Value));

        var xml = XDocument.Parse(await sesion.GetStringAsync($"/facturas/{emitida.Id}/verifactu.xml"));
        xml.Descendants().Single(e => e.Name.LocalName == "FechaHoraHusoGenRegistro").Value.Should().Be(declarado);
    }

    [Fact]
    public async Task Los_impresos_llevan_la_hora_de_la_empresa()
    {
        var (sesion, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await using var nochevieja = A("2031-12-31T23:30:00Z");
        using var c = Con(nochevieja, sesion);
        var r = await c.GetAsync(new Uri("/informes/cambios-precio/pdf", UriKind.Relative));
        r.IsSuccessStatusCode.Should().BeTrue();
        using var pdf = PdfDocument.Open(await r.Content.ReadAsByteArrayAsync());
        pdf.GetPage(1).Text.Should().Contain("Generado: 01/01/2032 00:30");
        r.Content.Headers.ContentDisposition!.FileName.Should().Contain("20320101");
    }

    [Fact]
    public async Task Lo_que_no_puede_ser_de_un_dia_que_no_ha_llegado_mira_el_dia_de_la_empresa()
    {
        var (sesion, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await sesion.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).EnsureSuccessStatusCode();
        await using var fabrica = A("2031-07-22T22:30:00Z"); // 00:30 del 23 en la península
        using var c = Con(fabrica, sesion);

        async Task<string?> RegularizarAsync(string fecha)
        {
            var r = await c.PostAsJsonAsync("/contabilidad/existencias", new { Fecha = fecha });
            return r.IsSuccessStatusCode ? null : (await r.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo;
        }

        (await RegularizarAsync("2031-07-24")).Should().Be("existencias.fecha_futura");
        (await RegularizarAsync("2031-07-23")).Should().NotBe("existencias.fecha_futura");
        await DomicilioAsync(c, "35001");
        (await RegularizarAsync("2031-07-23")).Should().Be("existencias.fecha_futura", "en Canarias aún es el día 22");
    }

    private sealed record AccesoResp(string Token);
    private sealed record FacturaPortalResp(Guid Id, DateOnly FechaVencimiento, bool Vencida);
    private sealed record ResumenPortalResp(List<FacturaPortalResp> Facturas);

    [Fact]
    public async Task En_el_portal_una_factura_vence_cuando_acaba_su_dia_en_la_empresa()
    {
        var (sesion, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(sesion);
        var factura = await FacturarAsync(sesion, cliente);
        var acceso = (await (await sesion.PostAsJsonAsync($"/clientes/{cliente}/portal/acceso", new { DiasValidez = 30 })).Content.ReadFromJsonAsync<AccesoResp>())!;

        async Task<FacturaPortalResp> VerAsync(string instante)
        {
            await using var fabrica = A(instante);
            using var portal = fabrica.CreateClient();
            portal.DefaultRequestHeaders.Authorization = new("Bearer", acceso.Token);
            return (await portal.GetFromJsonAsync<ResumenPortalResp>("/portal/resumen"))!.Facturas.Single(f => f.Id == factura.Id);
        }

        var vence = (await VerAsync("2020-01-01T12:00:00Z")).FechaVencimiento;
        var finDelDia = ZonaHoraria.Peninsula.Fin(vence);
        (await VerAsync(finDelDia.AddMinutes(-1).ToString("O", CultureInfo.InvariantCulture))).Vencida.Should().BeFalse();
        (await VerAsync(finDelDia.AddMinutes(1).ToString("O", CultureInfo.InvariantCulture))).Vencida.Should().BeTrue();
    }

    [Fact]
    public async Task Los_procesos_en_segundo_plano_trabajan_con_la_hora_de_cada_empresa()
    {
        var (peninsular, empresaPeninsular) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (canaria, empresaCanaria) = await Ayudas.ConEmpresaAsync(_fabrica);
        await DomicilioAsync(peninsular, "50001");
        await DomicilioAsync(canaria, "38003");

        foreach (var (empresa, zona) in new[] { (empresaPeninsular, ZonaHoraria.Peninsula), (empresaCanaria, ZonaHoraria.Canarias) })
        {
            using var ambito = _fabrica.Services.CreateScope();
            await ambito.ServiceProvider.FijarEmpresaAsync(empresa);
            ambito.ServiceProvider.GetRequiredService<IReloj>().Zona.Should().BeSameAs(zona);
        }

        using var sinEmpresa = _fabrica.Services.CreateScope();
        sinEmpresa.ServiceProvider.GetRequiredService<IReloj>().Zona.Should().BeSameAs(ZonaHoraria.Peninsula);
    }

    private sealed class SinEmpresa : IContextoEmpresa
    {
        public Guid? EmpresaId => null;
    }

    [Theory]
    [InlineData("2026-07-22T22:30:00Z", 3, "02:30")] // 00:30 → 03:00
    [InlineData("2026-07-23T01:00:00Z", 3, "1.00:00")] // justo las 03:00: ya se ha hecho
    [InlineData("2026-12-22T20:00:00Z", 3, "06:00")] // 21:00 → 03:00
    [InlineData("2026-03-28T23:30:00Z", 4, "02:30")] // esa noche se pierde una hora
    public void La_copia_diaria_se_hace_a_su_hora_en_espana_aunque_el_servidor_este_en_otra(string instante, int hora, string espera) =>
        ServicioCopiasDiarias.EsperaHasta(hora, new RelojParado(DateTimeOffset.Parse(instante, CultureInfo.InvariantCulture), new SinEmpresa()))
            .Should().Be(TimeSpan.Parse(espera, CultureInfo.InvariantCulture));
}
