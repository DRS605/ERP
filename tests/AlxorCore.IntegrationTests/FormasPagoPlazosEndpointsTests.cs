using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración de los <b>plazos múltiples</b> en las formas de pago.</summary>
public sealed class FormasPagoPlazosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FormasPagoPlazosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record FormaPagoResp(Guid Id, string Nombre, bool GeneraVencimiento, int DiasVencimiento, int NumeroPlazos, int DiasEntrePlazos, int? DiaPagoFijo, string ResumenPlazos, bool Activo);

    [Fact]
    public async Task Crea_una_forma_de_pago_a_30_60_90()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cli.PostAsJsonAsync("/formas-pago", new { Nombre = "30/60/90", GeneraVencimiento = true, DiasVencimiento = 30, RegistrarPagoAutomatico = false, NumeroPlazos = 3, DiasEntrePlazos = 30 });
        crear.StatusCode.Should().Be(HttpStatusCode.Created);

        var lista = await cli.GetFromJsonAsync<List<FormaPagoResp>>("/formas-pago");
        var fp = lista!.Single(f => f.Nombre == "30/60/90");
        fp.NumeroPlazos.Should().Be(3);
        fp.DiasEntrePlazos.Should().Be(30);
        fp.ResumenPlazos.Should().Be("30/60/90 días");
    }

    [Fact]
    public async Task Rechaza_un_numero_de_plazos_invalido()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await cli.PostAsJsonAsync("/formas-pago", new { Nombre = "Mala", GeneraVencimiento = true, DiasVencimiento = 30, RegistrarPagoAutomatico = false, NumeroPlazos = 99, DiasEntrePlazos = 30 });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Guarda_el_dia_de_pago_fijo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        await cli.PostAsJsonAsync("/formas-pago", new { Nombre = "Día 5", GeneraVencimiento = true, DiasVencimiento = 30, RegistrarPagoAutomatico = false, NumeroPlazos = 1, DiaPagoFijo = 5 });

        var lista = await cli.GetFromJsonAsync<List<FormaPagoResp>>("/formas-pago");
        lista!.Single(f => f.Nombre == "Día 5").DiaPagoFijo.Should().Be(5);
    }
}
