using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// El porcentaje de IVA aplicado fuera de la factura de venta (gastos, recepción, contabilización) sale
/// del catálogo editable de la empresa, con respaldo al catálogo estatal. Si la empresa edita un tipo,
/// esos módulos usan el nuevo porcentaje igual que la factura.
/// </summary>
public sealed class IvaEmpresaConsistenciaTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public IvaEmpresaConsistenciaTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record TipoIvaResp(Guid Id, string Codigo, string Nombre, decimal Porcentaje, string Clase, string? MencionFactura, bool Activo, bool Repercute);
    private sealed record GastoResp(Guid Id, string Concepto, decimal BaseImponible, decimal CuotaIva, decimal RetencionIrpf, decimal Total, string Estado);

    [Fact]
    public async Task El_gasto_usa_el_porcentaje_de_iva_editado_por_la_empresa()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        // La empresa edita el IVA21 al 20 %.
        var tipos = await cli.GetFromJsonAsync<List<TipoIvaResp>>("/tipos-iva");
        var iva21 = tipos!.Single(t => t.Codigo == "IVA21");
        var editar = await cli.PutAsJsonAsync($"/tipos-iva/{iva21.Id}", new
        {
            iva21.Codigo,
            iva21.Nombre,
            Porcentaje = 20m,
            RecargoEquivalencia = 0m,
            iva21.Clase,
            iva21.MencionFactura,
            Activo = true,
        });
        editar.StatusCode.Should().Be(HttpStatusCode.OK);

        // Un gasto con ese código toma el 20 %, no el 21 % estatal.
        var gasto = await (await cli.PostAsJsonAsync("/gastos",
            new { Concepto = "Material", BaseImponible = 200m, CodigoIva = "IVA21", ProveedorTexto = "Papelería SL" }))
            .Content.ReadFromJsonAsync<GastoResp>();

        gasto!.CuotaIva.Should().Be(40m);
        gasto.Total.Should().Be(240m);
    }

    [Fact]
    public async Task Sin_catalogo_propio_el_gasto_usa_el_respaldo_estatal()
    {
        // Empresa que nunca ha tocado su catálogo de IVA: se aplica el 21 % estatal.
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var gasto = await (await cli.PostAsJsonAsync("/gastos",
            new { Concepto = "Luz", BaseImponible = 100m, CodigoIva = "IVA21" }))
            .Content.ReadFromJsonAsync<GastoResp>();

        gasto!.CuotaIva.Should().Be(21m);
    }
}
