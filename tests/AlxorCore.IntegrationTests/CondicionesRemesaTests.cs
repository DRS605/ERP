using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// La remesa de adeudos usa las condiciones del cliente en la empresa (T6c): carga en la cuenta del cliente que
/// fijan (con su mandato) y solo lo gira por su banco propio; la remesa se abona en el banco propio que se elija.
/// </summary>
public sealed class CondicionesRemesaTests : IClassFixture<FabricaApiPruebas>
{
    private const string Caixa = "ES9121000418450200051332";
    private const string Sabadell = "ES2000810200280001234567";
    private const string ClienteA = "ES7921000813610123456789";
    private const string ClienteB = "ES7620770024003102575766";
    private const string Acreedor = "ES97000B12345678";

    private readonly FabricaApiPruebas _fabrica;

    public CondicionesRemesaTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ClienteDto(Guid Id, Guid? SujetoId);
    private sealed record RemesaDto(string FicheroXml, int NumeroAdeudos, List<string> Omitidas, Guid RemesaId);
    private sealed record LineaDto(string? MandatoReferencia, string? Iban);
    private sealed record DetalleDto(Guid Id, Guid? CuentaBancariaId, string? IbanAbono, List<LineaDto>? Lineas);
    private sealed record VencimientoDto(Guid DocumentoId, bool Domiciliable, string? Motivo, string? Iban, Guid? BancoPropioId, string? BancoPropio);
    private sealed record FicheroCsbDto(string Fichero, int NumeroRegistros);
    private sealed record ProblemaDto(string? Title, string? Codigo);

    private sealed record Escenario(HttpClient Cli, Guid ClienteId, Guid CuentaA, Guid CuentaB, Guid BancoCaixa, Guid BancoSabadell, Guid FacturaId);

    private async Task<Escenario> PrepararAsync()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await cli.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = Caixa, IdentificadorAcreedor = Acreedor })).EnsureSuccessStatusCode();
        var caixa = await IdAsync(await cli.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = "Caixa", Iban = Caixa }));
        var sabadell = await IdAsync(await cli.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = "Sabadell", Iban = Sabadell }));

        var r = await cli.PostAsJsonAsync("/clientes", new { Nombre = "Riegos del Segura SL", NifFiscal = "B12345674", Iban = ClienteA });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        var cliente = (await r.Content.ReadFromJsonAsync<ClienteDto>())!;
        var sujeto = cliente.SujetoId!.Value;
        var cuentas = await cli.GetFromJsonAsync<List<CuentaSujetoDto>>($"/sujetos/{sujeto}/cuentas-bancarias");
        var cuentaA = cuentas!.Single().Id;
        var cuentaB = await IdAsync(await cli.PostAsJsonAsync($"/sujetos/{sujeto}/cuentas-bancarias", new { Iban = ClienteB }));
        (await cli.PostAsJsonAsync($"/sujetos/{sujeto}/mandatos", new { Referencia = "MND-A", CuentaId = cuentaA, FechaFirma = "2025-01-10" })).EnsureSuccessStatusCode();
        (await cli.PostAsJsonAsync($"/sujetos/{sujeto}/mandatos", new { Referencia = "MND-B", CuentaId = cuentaB, FechaFirma = "2025-01-10" })).EnsureSuccessStatusCode();

        var factura = await IdAsync(await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente.Id, Lineas = new[] { new { Cantidad = 1m, Descripcion = "Cuota", PrecioUnitario = 100m, CodigoIva = "IVA0" } },
        }));
        return new Escenario(cli, cliente.Id, cuentaA, cuentaB, caixa, sabadell, factura);
    }

    private sealed record CuentaSujetoDto(Guid Id, string Iban);

    private static async Task<Guid> IdAsync(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private static Task<List<VencimientoDto>?> VencimientosAsync(HttpClient cli, Guid? cuenta = null) =>
        cli.GetFromJsonAsync<List<VencimientoDto>>("/tesoreria/remesas/vencimientos" + (cuenta is null ? string.Empty : $"?cuenta={cuenta}"));

    private static string Formatear(string iban) => string.Join(' ', Enumerable.Range(0, (iban.Length + 3) / 4).Select(i => iban.Substring(i * 4, Math.Min(4, iban.Length - (i * 4)))));

    [Fact]
    public async Task Carga_en_la_cuenta_de_las_condiciones_con_su_mandato()
    {
        var e = await PrepararAsync();
        (await VencimientosAsync(e.Cli))!.Single(v => v.DocumentoId == e.FacturaId).Iban.Should().Be(Formatear(ClienteA), "sin condiciones, la predeterminada");

        (await e.Cli.PutAsJsonAsync($"/clientes/{e.ClienteId}/condiciones", new { CuentaBancariaSujetoId = e.CuentaB })).EnsureSuccessStatusCode();
        (await VencimientosAsync(e.Cli))!.Single(v => v.DocumentoId == e.FacturaId).Iban.Should().Be(Formatear(ClienteB));

        var r = await e.Cli.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = new[] { e.FacturaId } });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var remesa = (await r.Content.ReadFromJsonAsync<RemesaDto>())!;
        remesa.FicheroXml.Should().Contain($"<IBAN>{ClienteB}</IBAN>").And.Contain("<MndtId>MND-B</MndtId>");

        var detalle = await e.Cli.GetFromJsonAsync<DetalleDto>($"/tesoreria/remesas/{remesa.RemesaId}");
        detalle!.Lineas!.Single().MandatoReferencia.Should().Be("MND-B");
        detalle.IbanAbono.Should().Be(Formatear(Caixa), "sin banco elegido, el IBAN de los datos de cobro");
        detalle.CuentaBancariaId.Should().Be(e.BancoCaixa, "es la cuenta de la empresa con ese IBAN");
    }

    [Fact]
    public async Task Un_cliente_con_banco_propio_solo_va_en_las_remesas_de_esa_cuenta()
    {
        var e = await PrepararAsync();
        (await e.Cli.PutAsJsonAsync($"/clientes/{e.ClienteId}/condiciones", new { CuentaBancariaEmpresaId = e.BancoSabadell })).EnsureSuccessStatusCode();

        var porCaixa = (await VencimientosAsync(e.Cli, e.BancoCaixa))!.Single(v => v.DocumentoId == e.FacturaId);
        porCaixa.Domiciliable.Should().BeFalse();
        porCaixa.Motivo.Should().Contain("se cobra por Sabadell");
        porCaixa.BancoPropio.Should().Be("Sabadell");
        (await VencimientosAsync(e.Cli, e.BancoSabadell))!.Single(v => v.DocumentoId == e.FacturaId).Domiciliable.Should().BeTrue();

        // Por la Caixa (elegida o la de los datos de cobro) no entra.
        var r = await e.Cli.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = new[] { e.FacturaId }, CuentaBancariaId = e.BancoCaixa });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Title.Should().Contain("se cobra por Sabadell");
        (await e.Cli.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = new[] { e.FacturaId } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Por el Sabadell sí, y el fichero lleva su IBAN como cuenta de abono.
        r = await e.Cli.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = new[] { e.FacturaId }, CuentaBancariaId = e.BancoSabadell });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var remesa = (await r.Content.ReadFromJsonAsync<RemesaDto>())!;
        Regex.IsMatch(remesa.FicheroXml, $@"<CdtrAcct>\s*<Id>\s*<IBAN>{Sabadell}</IBAN>").Should().BeTrue("la cuenta de abono es la del Sabadell");
        var detalle = await e.Cli.GetFromJsonAsync<DetalleDto>($"/tesoreria/remesas/{remesa.RemesaId}");
        detalle!.CuentaBancariaId.Should().Be(e.BancoSabadell);
        detalle.IbanAbono.Should().Be(Formatear(Sabadell));
    }

    [Fact]
    public async Task El_cuaderno_19_carga_en_la_cuenta_de_las_condiciones_y_abona_en_el_banco_elegido()
    {
        var e = await PrepararAsync();
        (await e.Cli.PutAsJsonAsync($"/clientes/{e.ClienteId}/condiciones", new { CuentaBancariaSujetoId = e.CuentaB })).EnsureSuccessStatusCode();

        var r = await e.Cli.PostAsJsonAsync("/tesoreria/cuaderno19", new { FacturaIds = new[] { e.FacturaId }, CuentaBancariaId = e.BancoSabadell });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var fichero = (await r.Content.ReadFromJsonAsync<FicheroCsbDto>())!.Fichero;
        fichero.Should().Contain(ClienteB).And.Contain(Sabadell).And.NotContain(ClienteA);
    }

    [Fact]
    public async Task La_cuenta_de_abono_ha_de_ser_de_la_empresa()
    {
        var e = await PrepararAsync();
        var r = await e.Cli.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = new[] { e.FacturaId }, CuentaBancariaId = Guid.NewGuid() });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo.Should().Be("remesa.cuenta_abono_no_valida");
    }
}
