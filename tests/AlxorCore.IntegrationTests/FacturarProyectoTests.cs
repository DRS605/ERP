using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Facturación de proyectos: genera una factura real desde lo imputado y calcula el margen.</summary>
public sealed class FacturarProyectoTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FacturarProyectoTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ProyectoResp(Guid Id, decimal CosteReal, Guid? FacturaId, decimal ImporteFacturado, decimal? Margen);
    private sealed record FacturaResp(Guid Id, decimal BaseImponible, decimal Total);

    private static async Task<Guid> CrearProyectoAsync(HttpClient c, Guid? clienteId)
    {
        var r = await c.PostAsJsonAsync("/proyectos", new { Nombre = "Obra piloto", Presupuesto = 5000m, ClienteId = clienteId, ClienteNombre = "Cliente Obra SL" });
        r.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    [Fact]
    public async Task Facturar_un_proyecto_genera_factura_con_margen_y_no_se_factura_dos_veces()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Obra SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var proyecto = await CrearProyectoAsync(cliente, clienteId);

        // Imputa 1000 € de gasto directo (coste real del proyecto).
        (await cliente.PostAsJsonAsync($"/proyectos/{proyecto}/gasto", new { Concepto = "Subcontrata", Importe = 1000m })).StatusCode.Should().Be(HttpStatusCode.OK);

        // Factura con 20% de margen → base 1200, IVA 21% → total 1452.
        var fac = await cliente.PostAsJsonAsync($"/proyectos/{proyecto}/facturar", new { PorcentajeMargen = 20m });
        fac.StatusCode.Should().Be(HttpStatusCode.Created);
        var factura = (await fac.Content.ReadFromJsonAsync<FacturaResp>())!;
        factura.BaseImponible.Should().Be(1200m);
        factura.Total.Should().Be(1452m);

        // El proyecto queda enlazado y su margen real = 1200 facturado − 1000 coste = 200.
        var p = await cliente.GetFromJsonAsync<ProyectoResp>($"/proyectos/{proyecto}");
        p!.FacturaId.Should().Be(factura.Id);
        p.ImporteFacturado.Should().Be(1200m);
        p.Margen.Should().Be(200m);

        // No se puede facturar dos veces.
        (await cliente.PostAsJsonAsync($"/proyectos/{proyecto}/facturar", new { PorcentajeMargen = 0m })).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    private sealed record RentProyectoResp(Guid Id, decimal CosteReal, decimal ImporteFacturado, decimal? Margen, bool Facturado);
    private sealed record RentabilidadResp(decimal TotalCoste, decimal TotalFacturado, decimal TotalMargen, decimal MargenPorcentaje, List<RentProyectoResp> Proyectos);

    [Fact]
    public async Task La_rentabilidad_de_proyectos_agrega_coste_facturado_y_margen()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Rent SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var proyecto = await CrearProyectoAsync(cliente, clienteId);
        await cliente.PostAsJsonAsync($"/proyectos/{proyecto}/gasto", new { Concepto = "Obra", Importe = 1000m });
        await cliente.PostAsJsonAsync($"/proyectos/{proyecto}/facturar", new { PorcentajeMargen = 20m });

        var rent = await cliente.GetFromJsonAsync<RentabilidadResp>("/proyectos/rentabilidad");
        var p = rent!.Proyectos.Single(x => x.Id == proyecto);
        p.CosteReal.Should().Be(1000m);
        p.ImporteFacturado.Should().Be(1200m);
        p.Margen.Should().Be(200m);
        p.Facturado.Should().BeTrue();

        rent.TotalCoste.Should().BeGreaterThanOrEqualTo(1000m);
        rent.TotalFacturado.Should().BeGreaterThanOrEqualTo(1200m);
        rent.TotalMargen.Should().BeGreaterThanOrEqualTo(200m);
    }

    [Fact]
    public async Task No_se_factura_sin_cliente_ni_sin_coste_imputado()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        // Sin cliente → 400.
        var sinCliente = await CrearProyectoAsync(cliente, null);
        await cliente.PostAsJsonAsync($"/proyectos/{sinCliente}/gasto", new { Concepto = "X", Importe = 100m });
        (await cliente.PostAsJsonAsync($"/proyectos/{sinCliente}/facturar", new { })).StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Con cliente pero sin coste imputado → 400.
        var clienteId = (await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Cli SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var sinCoste = await CrearProyectoAsync(cliente, clienteId);
        (await cliente.PostAsJsonAsync($"/proyectos/{sinCoste}/facturar", new { })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
