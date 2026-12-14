using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración del ciclo de vida de un gasto desde el panel de gestión: modificar (datos no
/// contables), anular (revierte contabilización; bloquea si tiene pagos) y eliminar (solo anulados o
/// pendientes, sin pagos).
/// </summary>
public sealed class GastoCicloEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;
    public GastoCicloEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record GastoResp(Guid Id, string Concepto, string Estado, decimal Total);

    private static Task<HttpResponseMessage> CrearGastoAsync(HttpClient cli, string concepto, decimal baseImp) =>
        cli.PostAsJsonAsync("/gastos", new { Concepto = concepto, BaseImponible = baseImp, CodigoIva = "IVA21" });

    [Fact]
    public async Task Modificar_anular_y_eliminar_un_gasto()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var g = await (await CrearGastoAsync(cli, "Material oficina", 100m)).Content.ReadFromJsonAsync<GastoResp>();
        g!.Estado.Should().Be("Registrado");

        // Modificar: cambia concepto y fecha; los importes no se tocan.
        var mod = await cli.PutAsJsonAsync($"/gastos/{g.Id}", new { Concepto = "Material oficina (corregido)", Fecha = "2026-03-15", ProveedorTexto = "Papelería SL" });
        mod.StatusCode.Should().Be(HttpStatusCode.OK);
        var tras = await cli.GetFromJsonAsync<GastoResp>($"/gastos/{g.Id}");
        tras!.Concepto.Should().Be("Material oficina (corregido)");
        tras.Total.Should().Be(g.Total);

        // No se elimina un gasto registrado: hay que anularlo antes.
        (await cli.DeleteAsync($"/gastos/{g.Id}")).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Anular: pasa a Anulado (idempotente).
        (await cli.PostAsync(new Uri($"/gastos/{g.Id}/anular", UriKind.Relative), content: null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await cli.GetFromJsonAsync<GastoResp>($"/gastos/{g.Id}"))!.Estado.Should().Be("Anulado");
        (await cli.PostAsync(new Uri($"/gastos/{g.Id}/anular", UriKind.Relative), content: null)).StatusCode.Should().Be(HttpStatusCode.OK);

        // Eliminar un gasto anulado: 204 y desaparece.
        (await cli.DeleteAsync($"/gastos/{g.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await cli.GetAsync($"/gastos/{g.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task No_se_anula_un_gasto_con_pagos()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var g = await (await CrearGastoAsync(cli, "Alquiler", 500m)).Content.ReadFromJsonAsync<GastoResp>();

        // Registra un pago total del gasto.
        var pago = await cli.PostAsJsonAsync("/pagos", new { GastoId = g!.Id, Importe = g.Total, Fecha = "2026-03-20", Metodo = "Transferencia" });
        pago.IsSuccessStatusCode.Should().BeTrue();

        // Anular queda bloqueado mientras tenga pagos.
        var anular = await cli.PostAsync(new Uri($"/gastos/{g.Id}/anular", UriKind.Relative), content: null);
        anular.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await cli.GetFromJsonAsync<GastoResp>($"/gastos/{g.Id}"))!.Estado.Should().Be("Registrado");
    }
}
