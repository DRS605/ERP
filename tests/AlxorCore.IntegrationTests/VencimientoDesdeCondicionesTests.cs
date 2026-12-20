using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>El vencimiento de la factura sale de las condiciones del cliente en la empresa (días y días de pago 1-3).</summary>
public sealed class VencimientoDesdeCondicionesTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public VencimientoDesdeCondicionesTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, DateOnly FechaEmision, DateOnly FechaVencimiento, decimal Total);
    private sealed record LineaCartera(Guid FacturaId, int Numero, DateOnly Fecha, decimal Importe);
    private sealed record CarteraDto(List<LineaCartera> Vencimientos);

    private static object Factura(Guid clienteId, Guid? formaPagoId = null) => new
    {
        ClienteId = clienteId,
        FechaEmision = "2026-01-10",
        FormaPagoId = formaPagoId,
        Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA0" } },
    };

    private static async Task<Guid> ClienteAsync(HttpClient cli, string nombre) =>
        (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = nombre })).Content.ReadFromJsonAsync<IdDto>())!.Id;

    private static async Task<FacturaDto> EmitirAsync(HttpClient cli, object factura)
    {
        var r = await cli.PostAsJsonAsync("/facturas", factura);
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<FacturaDto>())!;
    }

    [Fact]
    public async Task La_factura_usa_los_dias_y_el_dia_de_pago_de_las_condiciones()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(cli, "Cliente Venc");

        // 30 días y pago el día 5: 10/01 + 30 = 09/02 → el 5 ya pasó → 05/03.
        (await cli.PutAsJsonAsync($"/clientes/{clienteId}/condiciones", new { DiasVencimiento = 30, DiasPago = new[] { 5 } })).EnsureSuccessStatusCode();

        (await EmitirAsync(cli, Factura(clienteId))).FechaVencimiento.Should().Be(new DateOnly(2026, 3, 5));
    }

    [Fact]
    public async Task Con_varios_dias_de_pago_va_al_siguiente()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(cli, "Cliente 3 dias");

        // 10/01 + 30 = 09/02 → días 5, 15 y 25 → 15/02.
        (await cli.PutAsJsonAsync($"/clientes/{clienteId}/condiciones", new { DiasVencimiento = 30, DiasPago = new[] { 25, 5, 15 } })).EnsureSuccessStatusCode();

        (await EmitirAsync(cli, Factura(clienteId))).FechaVencimiento.Should().Be(new DateOnly(2026, 2, 15));
    }

    [Fact]
    public async Task Los_dias_de_pago_del_cliente_mandan_sobre_el_dia_fijo_de_la_forma_y_valen_para_cada_plazo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var forma = (await (await cli.PostAsJsonAsync("/formas-pago", new
        {
            Nombre = "30/60 día 1", GeneraVencimiento = true, DiasVencimiento = 30, RegistrarPagoAutomatico = false, NumeroPlazos = 2, DiasEntrePlazos = 30, DiaPagoFijo = 1,
        })).Content.ReadFromJsonAsync<IdDto>())!.Id;
        var clienteId = await ClienteAsync(cli, "Cliente plazos");
        (await cli.PutAsJsonAsync($"/clientes/{clienteId}/condiciones", new { FormaPagoId = forma, DiasPago = new[] { 20 } })).EnsureSuccessStatusCode();

        // Plazos 09/02 y 11/03 → día 20 → 20/02 y 20/03 (no el día 1 de la forma).
        var factura = await EmitirAsync(cli, Factura(clienteId));
        factura.FechaVencimiento.Should().Be(new DateOnly(2026, 3, 20));
        var cartera = await cli.GetFromJsonAsync<CarteraDto>("/informes/cartera-vencimientos");
        cartera!.Vencimientos.Where(v => v.FacturaId == factura.Id).OrderBy(v => v.Numero).Select(v => v.Fecha)
            .Should().Equal(new DateOnly(2026, 2, 20), new DateOnly(2026, 3, 20));
    }

    [Fact]
    public async Task Una_forma_al_contado_no_se_mueve_a_los_dias_de_pago()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var contado = (await (await cli.PostAsJsonAsync("/formas-pago", new { Nombre = "Contado", GeneraVencimiento = false, DiasVencimiento = 0, RegistrarPagoAutomatico = false }))
            .Content.ReadFromJsonAsync<IdDto>())!.Id;
        var clienteId = await ClienteAsync(cli, "Cliente contado dias");
        (await cli.PutAsJsonAsync($"/clientes/{clienteId}/condiciones", new { DiasPago = new[] { 20 } })).EnsureSuccessStatusCode();

        (await EmitirAsync(cli, Factura(clienteId, contado))).FechaVencimiento.Should().Be(new DateOnly(2026, 1, 10));
    }

    [Fact]
    public async Task Solo_con_dias_de_pago_vence_el_siguiente_dia_de_pago()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(cli, "Cliente solo dias");
        (await cli.PutAsJsonAsync($"/clientes/{clienteId}/condiciones", new { DiasPago = new[] { 15 } })).EnsureSuccessStatusCode();

        (await EmitirAsync(cli, Factura(clienteId))).FechaVencimiento.Should().Be(new DateOnly(2026, 1, 15));
    }

    [Fact]
    public async Task Sin_condiciones_la_factura_vence_al_contado()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(cli, "Cliente Contado");

        (await EmitirAsync(cli, Factura(clienteId))).FechaVencimiento.Should().Be(new DateOnly(2026, 1, 10));
    }

    [Fact]
    public async Task Solo_dias_sin_dias_de_pago_es_emision_mas_dias()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(cli, "Cliente 30d");
        (await cli.PutAsJsonAsync($"/clientes/{clienteId}/condiciones", new { DiasVencimiento = 30 })).EnsureSuccessStatusCode();

        (await EmitirAsync(cli, Factura(clienteId))).FechaVencimiento.Should().Be(new DateOnly(2026, 2, 9));
    }
}
