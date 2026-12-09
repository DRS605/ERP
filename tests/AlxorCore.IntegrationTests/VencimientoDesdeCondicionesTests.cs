using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>El vencimiento de la factura sale de las condiciones del cliente en la empresa (overlay de Terceros).</summary>
public sealed class VencimientoDesdeCondicionesTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public VencimientoDesdeCondicionesTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, DateOnly FechaEmision, DateOnly FechaVencimiento, decimal Total);

    private static object Factura(Guid clienteId) => new
    {
        ClienteId = clienteId,
        FechaEmision = "2026-01-10",
        Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA21" } },
    };

    [Fact]
    public async Task La_factura_usa_los_dias_y_el_dia_fijo_de_las_condiciones()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Venc", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdDto>())!.Id;

        // 30 días y vencimiento el día 5 de mes: 10/01 + 30 = 09/02 → el 5 ya pasó → 05/03.
        await cli.PutAsJsonAsync($"/clientes/{clienteId}/condiciones", new { DiasVencimiento = 30, DiaVencimientoFijo = 5 });

        var factura = await (await cli.PostAsJsonAsync("/facturas", Factura(clienteId))).Content.ReadFromJsonAsync<FacturaDto>();
        factura!.FechaVencimiento.Should().Be(new DateOnly(2026, 3, 5));
    }

    [Fact]
    public async Task Sin_condiciones_la_factura_vence_al_contado()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Contado", NifFiscal = "B12345683" })).Content.ReadFromJsonAsync<IdDto>())!.Id;

        var factura = await (await cli.PostAsJsonAsync("/facturas", Factura(clienteId))).Content.ReadFromJsonAsync<FacturaDto>();
        factura!.FechaVencimiento.Should().Be(new DateOnly(2026, 1, 10));
    }

    [Fact]
    public async Task Solo_dias_sin_dia_fijo_es_emision_mas_dias()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente 30d", NifFiscal = "B12345692" })).Content.ReadFromJsonAsync<IdDto>())!.Id;

        await cli.PutAsJsonAsync($"/clientes/{clienteId}/condiciones", new { DiasVencimiento = 30 });

        var factura = await (await cli.PostAsJsonAsync("/facturas", Factura(clienteId))).Content.ReadFromJsonAsync<FacturaDto>();
        factura!.FechaVencimiento.Should().Be(new DateOnly(2026, 2, 9));
    }
}
