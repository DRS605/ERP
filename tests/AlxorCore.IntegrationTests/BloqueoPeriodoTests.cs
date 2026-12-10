using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración del <b>bloqueo de periodo</b> por documento y su enforcement al facturar.</summary>
public sealed class BloqueoPeriodoTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public BloqueoPeriodoTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record FacturaResp(Guid Id);

    private sealed record BloqueoResp(string Tipo, DateOnly? Fecha);

    private static object LineaCien => new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA21" };

    [Fact]
    public async Task Listar_devuelve_los_tipos_bloqueables_sin_fecha_por_defecto()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var lista = await cli.GetFromJsonAsync<List<BloqueoResp>>("/parametros/bloqueos");
        lista!.Select(b => b.Tipo).Should().Contain(new[] { "Factura", "AlbaranVenta", "AlbaranCompra", "Rectificativa" });
        lista.Should().OnlyContain(b => b.Fecha == null);
    }

    [Fact]
    public async Task Una_factura_dentro_del_periodo_bloqueado_se_rechaza_y_fuera_se_permite()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente blq", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var put = await cli.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "Factura", Fecha = "2025-06-30" } });
        put.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Dentro del periodo cerrado (fecha <= 30/06/2025): rechazada.
        var dentro = await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, FechaEmision = "2025-06-15", Lineas = new[] { LineaCien } });
        dentro.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Fuera del periodo: permitida.
        var fuera = await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, FechaEmision = "2025-07-01", Lineas = new[] { LineaCien } });
        fuera.IsSuccessStatusCode.Should().BeTrue();
        (await fuera.Content.ReadFromJsonAsync<FacturaResp>())!.Id.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Eliminar_el_bloqueo_con_fecha_nula_vuelve_a_permitir_la_fecha()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente blq2", NifFiscal = "B12345675" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        await cli.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "Factura", Fecha = "2025-06-30" } });
        (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, FechaEmision = "2025-06-15", Lineas = new[] { LineaCien } }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Fecha nula elimina el bloqueo.
        var limpiar = await cli.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "Factura", Fecha = (string?)null } });
        limpiar.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var lista = await cli.GetFromJsonAsync<List<BloqueoResp>>("/parametros/bloqueos");
        lista!.Single(b => b.Tipo == "Factura").Fecha.Should().BeNull();

        var ok = await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, FechaEmision = "2025-06-15", Lineas = new[] { LineaCien } });
        ok.IsSuccessStatusCode.Should().BeTrue();
    }

    [Fact]
    public async Task Tipo_no_bloqueable_devuelve_400()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var resp = await cli.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "Presupuesto", Fecha = "2025-06-30" } });
        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Tipo_desconocido_devuelve_400()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var resp = await cli.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "Marciano", Fecha = "2025-06-30" } });
        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
