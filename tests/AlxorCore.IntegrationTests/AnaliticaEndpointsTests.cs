using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de la <b>analítica por centro de coste</b>: maestro de centros, imputación
/// a gastos y facturas, e informe de resultado por centro.
/// </summary>
public sealed class AnaliticaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AnaliticaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record CentroResp(Guid Id, string Codigo, string Nombre, bool Activo);
    private sealed record IdResp(Guid Id);
    private sealed record FilaResp(Guid? CentroCosteId, string Codigo, string Nombre, decimal Ingresos, decimal Gastos, decimal Resultado);
    private sealed record ResultadoResp(decimal TotalIngresos, decimal TotalGastos, decimal TotalResultado, List<FilaResp> Filas);

    private static async Task<Guid> CrearCentroAsync(HttpClient cli, string codigo, string nombre)
    {
        var r = await cli.PostAsJsonAsync("/centros-coste", new { Codigo = codigo, Nombre = nombre });
        r.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await r.Content.ReadFromJsonAsync<CentroResp>())!.Id;
    }

    [Fact]
    public async Task Crea_lista_y_no_duplica_centros()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        await CrearCentroAsync(cli, "ADM", "Administración");
        var dup = await cli.PostAsJsonAsync("/centros-coste", new { Codigo = "adm", Nombre = "Otra" });
        dup.StatusCode.Should().Be(HttpStatusCode.BadRequest); // código único (normalizado a mayúsculas)

        var centros = await cli.GetFromJsonAsync<List<CentroResp>>("/centros-coste");
        centros.Should().ContainSingle(c => c.Codigo == "ADM");
    }

    [Fact]
    public async Task El_resultado_por_centro_cruza_ingresos_y_gastos()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var centroId = await CrearCentroAsync(cli, "OBRA1", "Obra 1");

        // Cliente + factura (ingreso base 200) imputada al centro.
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cli", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var factura = await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            CentroCosteId = centroId,
            Lineas = new[] { new { Cantidad = 2m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA21" } },
        });
        factura.StatusCode.Should().Be(HttpStatusCode.Created);

        // Gasto (base 50) imputado al centro.
        var gasto = await cli.PostAsJsonAsync("/gastos", new { Concepto = "Material", BaseImponible = 50m, CodigoIva = "IVA21", CentroCosteId = centroId });
        gasto.StatusCode.Should().Be(HttpStatusCode.Created);

        var res = await cli.GetFromJsonAsync<ResultadoResp>("/analitica/resultado-por-centro");

        var fila = res!.Filas.Single(f => f.CentroCosteId == centroId);
        fila.Ingresos.Should().Be(200m);
        fila.Gastos.Should().Be(50m);
        fila.Resultado.Should().Be(150m);
        res.TotalResultado.Should().Be(150m);
    }

    [Fact]
    public async Task Lo_no_imputado_aparece_como_sin_centro()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/gastos", new { Concepto = "Varios", BaseImponible = 30m, CodigoIva = "IVA21" });

        var res = await cli.GetFromJsonAsync<ResultadoResp>("/analitica/resultado-por-centro");

        res!.Filas.Should().Contain(f => f.CentroCosteId == null && f.Gastos == 30m);
    }

    [Fact]
    public async Task Los_centros_estan_aislados_por_empresa()
    {
        var (empresaA, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearCentroAsync(empresaA, "SECRETO", "Secreto A");

        var (empresaB, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var centrosB = await empresaB.GetFromJsonAsync<List<CentroResp>>("/centros-coste");

        centrosB.Should().NotContain(c => c.Codigo == "SECRETO");
    }
}
