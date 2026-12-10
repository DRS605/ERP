using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de la <b>cartera multiplazo</b>: una factura con forma de pago a 30/60/90 genera
/// tres vencimientos, y la cartera de cobro los lista como tres líneas con su fecha, importe y pendiente.
/// </summary>
public sealed class CarteraMultiplazoEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CarteraMultiplazoEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record FormaPagoResp(Guid Id);

    private sealed record LineaCartera(Guid FacturaId, string NumeroCompleto, int Numero, int TotalPlazos, DateOnly Fecha, decimal Importe, decimal Pendiente);

    private sealed record CarteraResp(DateOnly ALaFecha, decimal TotalPendiente, List<LineaCartera> Vencimientos);

    [Fact]
    public async Task Una_factura_a_30_60_90_genera_tres_vencimientos_en_la_cartera()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var fpId = (await (await cli.PostAsJsonAsync("/formas-pago", new
        {
            Nombre = "30/60/90 cartera",
            GeneraVencimiento = true,
            DiasVencimiento = 30,
            RegistrarPagoAutomatico = false,
            NumeroPlazos = 3,
            DiasEntrePlazos = 30,
        })).Content.ReadFromJsonAsync<FormaPagoResp>())!.Id;

        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente multiplazo", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        // Base 300 + IVA 21 % = 363 total -> 3 vencimientos de 121.
        var emitir = await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            FormaPagoId = fpId,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 300m, CodigoIva = "IVA21" } },
        });
        emitir.StatusCode.Should().Be(HttpStatusCode.Created);
        var facturaId = (await emitir.Content.ReadFromJsonAsync<IdResp>())!.Id;

        var cartera = await cli.GetFromJsonAsync<CarteraResp>("/informes/cartera-vencimientos");
        var lineas = cartera!.Vencimientos.Where(v => v.FacturaId == facturaId).OrderBy(v => v.Numero).ToList();

        lineas.Should().HaveCount(3);
        lineas.Should().OnlyContain(v => v.TotalPlazos == 3);
        lineas.Select(v => v.Importe).Sum().Should().Be(363m);
        lineas.Select(v => v.Pendiente).Sum().Should().Be(363m);
        lineas[0].Fecha.Should().BeBefore(lineas[1].Fecha);
        lineas[1].Fecha.Should().BeBefore(lineas[2].Fecha);
        (lineas[1].Fecha.DayNumber - lineas[0].Fecha.DayNumber).Should().Be(30);
    }

    [Fact]
    public async Task Una_factura_al_contado_aparece_como_un_unico_vencimiento()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente contado", NifFiscal = "B12345675" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var emitir = await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Venta", PrecioUnitario = 100m, CodigoIva = "IVA21" } },
        });
        var facturaId = (await emitir.Content.ReadFromJsonAsync<IdResp>())!.Id;

        var cartera = await cli.GetFromJsonAsync<CarteraResp>("/informes/cartera-vencimientos");
        var lineas = cartera!.Vencimientos.Where(v => v.FacturaId == facturaId).ToList();

        lineas.Should().ContainSingle();
        lineas[0].Pendiente.Should().Be(121m);
    }
}
