using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas del módulo de lotes y caducidades (trazabilidad alimentaria): alta de lote con caducidad
/// en la entrada, aviso de caducidades próximas, FEFO y trazabilidad con ficha del lote.
/// </summary>
public sealed class LotesCaducidadEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public LotesCaducidadEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record AlmacenResp(Guid Id, string Codigo, string Nombre);
    private sealed record CaducidadResp(Guid ProductoId, string Lote, DateOnly? Caducidad, int? DiasParaCaducar, bool Caducado, decimal Stock);
    private sealed record FefoResp(Guid ProductoId, string Lote, DateOnly? Caducidad, decimal Stock);
    private sealed record LoteDetalleResp(Guid ProductoId, string Codigo, DateOnly? Caducidad, string? Origen, DateOnly FechaAlta);
    private sealed record TrazaResp(string Lote, LoteDetalleResp? Detalle);

    private static DateOnly Hoy => DateOnly.FromDateTime(DateTime.UtcNow);

    [Fact]
    public async Task Entrada_con_caducidad_aparece_en_caducidades_y_en_trazabilidad()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = Guid.NewGuid();
        var alm = (await (await cliente.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "LOT1", Nombre = "Almacén" })).Content.ReadFromJsonAsync<AlmacenResp>())!;
        var caduca = Hoy.AddDays(10);

        var entrada = await cliente.PostAsJsonAsync("/inventario/entrada", new
        {
            ProductoId = producto, AlmacenId = alm.Id, Cantidad = 50m,
            Lote = "L-2026-TRZ", Caducidad = caduca, Origen = "Hortícolas del Sur SL",
        });
        entrada.StatusCode.Should().Be(HttpStatusCode.OK);

        // Caducidades próximas (30 días): debe salir, con días calculados y stock.
        var caducidades = await cliente.GetFromJsonAsync<List<CaducidadResp>>("/inventario/caducidades?dias=30");
        var fila = caducidades!.Single(c => c.ProductoId == producto && c.Lote == "L-2026-TRZ");
        fila.Caducidad.Should().Be(caduca);
        fila.DiasParaCaducar.Should().Be(10);
        fila.Caducado.Should().BeFalse();
        fila.Stock.Should().Be(50m);

        // Trazabilidad: la ficha del lote trae caducidad y origen (paso atrás).
        var traza = await cliente.GetFromJsonAsync<TrazaResp>($"/inventario/trazabilidad/{producto}?lote=L-2026-TRZ");
        traza!.Detalle.Should().NotBeNull();
        traza.Detalle!.Caducidad.Should().Be(caduca);
        traza.Detalle.Origen.Should().Be("Hortícolas del Sur SL");
    }

    [Fact]
    public async Task Caducidades_no_incluye_lejanos_ni_lotes_sin_stock()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = Guid.NewGuid();
        var alm = (await (await cliente.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "LOT2", Nombre = "Almacén" })).Content.ReadFromJsonAsync<AlmacenResp>())!;

        // Lejano (200 días) y agotado (entra y sale todo).
        await cliente.PostAsJsonAsync("/inventario/entrada", new { ProductoId = producto, AlmacenId = alm.Id, Cantidad = 10m, Lote = "L-LEJANO", Caducidad = Hoy.AddDays(200) });
        await cliente.PostAsJsonAsync("/inventario/entrada", new { ProductoId = producto, AlmacenId = alm.Id, Cantidad = 5m, Lote = "L-AGOTADO", Caducidad = Hoy.AddDays(3) });
        await cliente.PostAsJsonAsync("/inventario/salida", new { ProductoId = producto, AlmacenId = alm.Id, Cantidad = 5m, Lote = "L-AGOTADO" });

        var caducidades = await cliente.GetFromJsonAsync<List<CaducidadResp>>("/inventario/caducidades?dias=15");
        caducidades!.Should().NotContain(c => c.Lote == "L-LEJANO");   // caduca demasiado tarde
        caducidades.Should().NotContain(c => c.Lote == "L-AGOTADO");   // sin stock
    }

    [Fact]
    public async Task Fefo_ordena_por_caducidad_el_primero_es_el_que_antes_caduca()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = Guid.NewGuid();
        var alm = (await (await cliente.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "LOT3", Nombre = "Almacén" })).Content.ReadFromJsonAsync<AlmacenResp>())!;

        // El B entra antes pero caduca después; FEFO debe sacar A primero.
        await cliente.PostAsJsonAsync("/inventario/entrada", new { ProductoId = producto, AlmacenId = alm.Id, Cantidad = 8m, Lote = "B-TARDE", Caducidad = Hoy.AddDays(30) });
        await cliente.PostAsJsonAsync("/inventario/entrada", new { ProductoId = producto, AlmacenId = alm.Id, Cantidad = 4m, Lote = "A-PRONTO", Caducidad = Hoy.AddDays(5) });

        var fefo = await cliente.GetFromJsonAsync<List<FefoResp>>($"/inventario/fefo/{producto}");
        fefo!.Should().HaveCountGreaterThanOrEqualTo(2);
        fefo[0].Lote.Should().Be("A-PRONTO");
        fefo[0].Caducidad.Should().Be(Hoy.AddDays(5));
    }
}
