using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de la <b>cartera inicial</b>: los cobros/pagos pendientes que se cargan al
/// implantar una empresa a mitad de ejercicio. Son partidas independientes (no facturas), contra las que
/// se registran cobros/pagos y que suman al riesgo vivo del tercero.
/// </summary>
public sealed class CarteraInicialEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CarteraInicialEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record PartidaResp(Guid Id, string Sentido, Guid? TerceroId, string TerceroNombre, string? Referencia, decimal Importe, decimal Liquidado, decimal Pendiente, string Estado);
    private sealed record SaldoResp(string TipoDocumento, Guid DocumentoId, decimal Total, decimal Liquidado, decimal Pendiente, string Estado);

    [Fact]
    public async Task Alta_de_partida_y_cobro_parcial_actualiza_el_pendiente()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var id = (await (await cliente.PostAsJsonAsync("/cartera-inicial", new
        {
            Sentido = "Cobro",
            TerceroNombre = "Cliente Histórico SL",
            Referencia = "F-2025/123",
            Importe = 1000m,
            FechaEmision = "2025-11-01",
            Vencimiento = "2026-01-15",
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var viva = (await cliente.GetFromJsonAsync<List<PartidaResp>>("/cartera-inicial?soloVivas=true"))!
            .Single(p => p.Id == id);
        viva.Pendiente.Should().Be(1000m);
        viva.Estado.Should().Be("Pendiente");

        // Cobro parcial.
        var saldo = await (await cliente.PostAsJsonAsync($"/cartera-inicial/{id}/movimiento", new { Importe = 400m }))
            .Content.ReadFromJsonAsync<SaldoResp>();
        saldo!.Pendiente.Should().Be(600m);
        saldo.Estado.Should().Be("Parcial");

        // No se puede cobrar más del pendiente.
        (await cliente.PostAsJsonAsync($"/cartera-inicial/{id}/movimiento", new { Importe = 700m }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        (await cliente.GetFromJsonAsync<List<PartidaResp>>("/cartera-inicial"))!
            .Single(p => p.Id == id).Pendiente.Should().Be(600m);
    }

    [Fact]
    public async Task La_cartera_inicial_suma_al_riesgo_vivo_del_cliente()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cliente.PutAsJsonAsync("/empresas/actual/control-riesgo", new { ControlRiesgo = "Bloqueo" });

        var clienteId = (await (await cliente.PostAsJsonAsync("/clientes",
            new { Nombre = "Cliente Con Cartera SL", NifFiscal = "B12345674", LimiteRiesgo = 100m })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        // Una partida de cartera inicial del cliente que agota su límite de riesgo.
        (await cliente.PostAsJsonAsync("/cartera-inicial", new
        {
            Sentido = "Cobro",
            TerceroId = clienteId,
            TerceroNombre = "Cliente Con Cartera SL",
            Importe = 100m,
            FechaEmision = "2025-12-01",
            Vencimiento = "2026-02-01",
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        // Con el riesgo ya agotado por la cartera inicial, una nueva factura se bloquea.
        var factura = await cliente.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 50m, CodigoIva = "IVA0" } },
        });
        factura.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Solo_se_elimina_una_partida_sin_movimientos()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        async Task<Guid> Alta() => (await (await cliente.PostAsJsonAsync("/cartera-inicial", new
        {
            Sentido = "Pago",
            TerceroNombre = "Proveedor Histórico SL",
            Importe = 500m,
            FechaEmision = "2025-10-01",
            Vencimiento = "2026-01-01",
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var sinMov = await Alta();
        (await cliente.DeleteAsync(new Uri($"/cartera-inicial/{sinMov}", UriKind.Relative)))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var conMov = await Alta();
        (await cliente.PostAsJsonAsync($"/cartera-inicial/{conMov}/movimiento", new { Importe = 100m }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await cliente.DeleteAsync(new Uri($"/cartera-inicial/{conMov}", UriKind.Relative)))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
    }
}
