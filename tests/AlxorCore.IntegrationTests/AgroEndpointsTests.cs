using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de fincas y partidas de campo (trazabilidad de origen: palé → partida → finca).</summary>
public sealed class AgroEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AgroEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record FincaResp(Guid Id, string Codigo, string Nombre, string? Provincia, decimal? SuperficieHa, bool Activa);
    private sealed record PartidaResp(Guid Id, string Codigo, Guid? ProductoId, Guid? FincaId, string? FincaNombre, string? Cultivo, int? Campania);
    private sealed record LoteDetalleResp(Guid ProductoId, string Codigo, DateOnly? Caducidad, string? Origen, Guid? PartidaId, DateOnly FechaAlta);
    private sealed record TrazaResp(string Lote, LoteDetalleResp? Detalle);

    [Fact]
    public async Task Alta_de_finca_y_partida_y_detalle_con_nombre_de_finca()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var finca = await (await cliente.PostAsJsonAsync("/inventario/fincas", new { Codigo = "VEGA", Nombre = "La Vega", Provincia = "Almería", SuperficieHa = 4.2m })).Content.ReadFromJsonAsync<FincaResp>();
        finca!.Nombre.Should().Be("La Vega");

        // Código de finca duplicado → 400.
        (await cliente.PostAsJsonAsync("/inventario/fincas", new { Codigo = "VEGA", Nombre = "Otra" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var partida = await (await cliente.PostAsJsonAsync("/inventario/partidas", new { Codigo = "P-2026-001", FincaId = finca.Id, Cultivo = "Tomate rama", Campania = 2026 })).Content.ReadFromJsonAsync<PartidaResp>();
        partida!.FincaId.Should().Be(finca.Id);

        var detalle = await cliente.GetFromJsonAsync<PartidaResp>($"/inventario/partidas/{partida.Id}");
        detalle!.FincaNombre.Should().Be("La Vega"); // resuelve el nombre de la finca
        detalle.Cultivo.Should().Be("Tomate rama");

        // Partida con finca inexistente → 404 (no encontrada).
        (await cliente.PostAsJsonAsync("/inventario/partidas", new { Codigo = "P-X", FincaId = Guid.NewGuid() })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Entrada_con_partida_cierra_la_trazabilidad_del_lote_a_su_finca()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = Guid.NewGuid();

        var finca = await (await cliente.PostAsJsonAsync("/inventario/fincas", new { Codigo = "CPO1", Nombre = "El Campillo" })).Content.ReadFromJsonAsync<FincaResp>();
        var partida = await (await cliente.PostAsJsonAsync("/inventario/partidas", new { Codigo = "P-CPO-01", ProductoId = producto, FincaId = finca!.Id, Cultivo = "Naranja" })).Content.ReadFromJsonAsync<PartidaResp>();
        var alm = await (await cliente.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "AG1", Nombre = "Almacén agro" })).Content.ReadFromJsonAsync<FincaResp>();

        // Entrada con lote y partida de campo.
        var entrada = await cliente.PostAsJsonAsync("/inventario/entrada", new
        {
            ProductoId = producto, AlmacenId = alm!.Id, Cantidad = 500m,
            Lote = "L-NARANJA-01", PartidaId = partida!.Id, Origen = "El Campillo",
        });
        entrada.StatusCode.Should().Be(HttpStatusCode.OK);

        // La trazabilidad del lote lleva la partida (paso atrás hasta la finca).
        var traza = await cliente.GetFromJsonAsync<TrazaResp>($"/inventario/trazabilidad/{producto}?lote=L-NARANJA-01");
        traza!.Detalle.Should().NotBeNull();
        traza.Detalle!.PartidaId.Should().Be(partida.Id);

        // Y desde la partida se resuelve la finca.
        var det = await cliente.GetFromJsonAsync<PartidaResp>($"/inventario/partidas/{partida.Id}");
        det!.FincaNombre.Should().Be("El Campillo");
    }
}
