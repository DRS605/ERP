using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas del overlay de condiciones por empresa de terceros (cuenta, forma de cobro/pago, días, IBAN).</summary>
public sealed class CondicionesTerceroEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CondicionesTerceroEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record CondicionesDto(Guid TerceroId, string Tipo, string? CuentaContable, Guid? FormaPagoId, int DiasVencimiento, int DiaVencimientoFijo, string? IbanDomiciliacion);

    [Fact]
    public async Task Cliente_sin_overlay_devuelve_condiciones_vacias()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var c = await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Cond" })).Content.ReadFromJsonAsync<IdDto>();

        var cond = await cli.GetFromJsonAsync<CondicionesDto>($"/clientes/{c!.Id}/condiciones");
        cond!.DiasVencimiento.Should().Be(0);
        cond.CuentaContable.Should().BeNull();
        cond.Tipo.Should().Be("Cliente");
    }

    [Fact]
    public async Task Guardar_y_releer_las_condiciones_de_un_cliente()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var c = await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Cond 2" })).Content.ReadFromJsonAsync<IdDto>();

        var guardar = await cli.PutAsJsonAsync($"/clientes/{c!.Id}/condiciones", new
        {
            CuentaContable = "43000007",
            DiasVencimiento = 30,
            DiaVencimientoFijo = 5,
            IbanDomiciliacion = "es76 2100 0418 4502 0005 1332",
        });
        guardar.StatusCode.Should().Be(HttpStatusCode.OK);

        var cond = await cli.GetFromJsonAsync<CondicionesDto>($"/clientes/{c.Id}/condiciones");
        cond!.CuentaContable.Should().Be("43000007");
        cond.DiasVencimiento.Should().Be(30);
        cond.DiaVencimientoFijo.Should().Be(5);
        cond.IbanDomiciliacion.Should().Be("ES7621000418450200051332");
    }

    [Fact]
    public async Task Las_condiciones_de_cliente_y_proveedor_son_independientes()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var c = await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Mixto" })).Content.ReadFromJsonAsync<IdDto>();
        var p = await (await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Mixto" })).Content.ReadFromJsonAsync<IdDto>();

        await cli.PutAsJsonAsync($"/clientes/{c!.Id}/condiciones", new { DiasVencimiento = 30 });
        await cli.PutAsJsonAsync($"/proveedores/{p!.Id}/condiciones", new { DiasVencimiento = 60 });

        (await cli.GetFromJsonAsync<CondicionesDto>($"/clientes/{c.Id}/condiciones"))!.DiasVencimiento.Should().Be(30);
        (await cli.GetFromJsonAsync<CondicionesDto>($"/proveedores/{p.Id}/condiciones"))!.DiasVencimiento.Should().Be(60);
    }

    [Fact]
    public async Task Rechaza_dias_fuera_de_rango()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var c = await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente malo" })).Content.ReadFromJsonAsync<IdDto>();
        var r = await cli.PutAsJsonAsync($"/clientes/{c!.Id}/condiciones", new { DiasVencimiento = 999 });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
