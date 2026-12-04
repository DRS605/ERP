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
    private sealed record ExistenciaResp(Guid ProductoId, decimal Cantidad, string? Lote);
    private sealed record ClasifResp(Guid Id, Guid PartidaId, decimal CantidadOrigen, decimal Merma, List<LineaClasifResp> Lineas);
    private sealed record LineaClasifResp(Guid ProductoDestinoId, string? Categoria, decimal Cantidad, string? LoteDestino);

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

    [Fact]
    public async Task Clasificar_una_partida_reparte_en_categorias_con_merma_y_mantiene_la_traza()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var bruto = Guid.NewGuid();     // materia de campo
        var catI = Guid.NewGuid();      // categoría I
        var catII = Guid.NewGuid();     // categoría II

        var finca = await (await cliente.PostAsJsonAsync("/inventario/fincas", new { Codigo = "CLF1", Nombre = "Los Álamos" })).Content.ReadFromJsonAsync<FincaResp>();
        var partida = await (await cliente.PostAsJsonAsync("/inventario/partidas", new { Codigo = "P-CLF-01", ProductoId = bruto, FincaId = finca!.Id, Cultivo = "Tomate" })).Content.ReadFromJsonAsync<PartidaResp>();
        var alm = await (await cliente.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "CLF", Nombre = "Almacén" })).Content.ReadFromJsonAsync<FincaResp>();

        // Entra la materia bruta (500 kg) con el lote de la partida.
        (await cliente.PostAsJsonAsync("/inventario/entrada", new { ProductoId = bruto, AlmacenId = alm!.Id, Cantidad = 500m, Lote = "P-CLF-01", PartidaId = partida!.Id })).StatusCode.Should().Be(HttpStatusCode.OK);

        // Clasificar: 300 a Cat I, 150 a Cat II → merma 50.
        var resp = await cliente.PostAsJsonAsync("/inventario/clasificaciones", new
        {
            PartidaId = partida.Id, ProductoOrigenId = bruto, AlmacenId = alm.Id, CantidadOrigen = 500m, LoteOrigen = "P-CLF-01",
            Salidas = new[]
            {
                new { ProductoDestinoId = catI, Cantidad = 300m, Categoria = "Categoría I" },
                new { ProductoDestinoId = catII, Cantidad = 150m, Categoria = "Categoría II" },
            },
        });
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        var clasif = await resp.Content.ReadFromJsonAsync<ClasifResp>();
        clasif!.Merma.Should().Be(50m);
        clasif.Lineas.Should().HaveCount(2);

        // La materia bruta se consume (500 − 500 = 0) y aparecen las categorías.
        var stockBruto = await cliente.GetFromJsonAsync<List<ExistenciaResp>>($"/inventario/stock/producto/{bruto}");
        stockBruto!.Where(e => e.Lote == "P-CLF-01").Sum(e => e.Cantidad).Should().Be(0m);
        (await cliente.GetFromJsonAsync<List<ExistenciaResp>>($"/inventario/stock/producto/{catI}"))!.Sum(e => e.Cantidad).Should().Be(300m);
        (await cliente.GetFromJsonAsync<List<ExistenciaResp>>($"/inventario/stock/producto/{catII}"))!.Sum(e => e.Cantidad).Should().Be(150m);

        // La trazabilidad de la categoría conserva la partida de origen.
        var traza = await cliente.GetFromJsonAsync<TrazaResp>($"/inventario/trazabilidad/{catI}?lote=P-CLF-01");
        traza!.Detalle!.PartidaId.Should().Be(partida.Id);

        // Las clasificaciones de la partida quedan registradas.
        var hist = await cliente.GetFromJsonAsync<List<ClasifResp>>($"/inventario/clasificaciones/partida/{partida.Id}");
        hist!.Should().ContainSingle(x => x.Merma == 50m);
    }
}
