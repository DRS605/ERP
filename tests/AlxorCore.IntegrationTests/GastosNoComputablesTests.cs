using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// B0-4: un gasto anulado no computa en ningún impuesto, libro ni informe (303, 390, 347, libro de IVA
/// soportado, SII, beneficio, panel). Y el libro de IVA repercutido cuadra con el 303: sin facturas
/// anuladas ni las sustituidas por una rectificativa.
/// </summary>
public sealed class GastosNoComputablesTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public GastosNoComputablesTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record AsientoIvaResp(string Documento, string Tercero, decimal Base, decimal Cuota);
    private sealed record LibroResp(string Tipo, List<AsientoIvaResp> Asientos, decimal TotalBase, decimal TotalCuota);
    private sealed record Modelo303Resp(decimal IvaDevengadoBase, decimal IvaDevengadoCuota, decimal IvaDeducibleBase, decimal IvaDeducibleCuota, decimal Resultado);
    private sealed record Modelo130Resp(decimal GastosAcumulados);
    private sealed record ResumenResp(Modelo303Resp Modelo303, Modelo130Resp Modelo130);
    private sealed record Linea347Resp(string Nombre, string? Nif, string Sentido, decimal ImporteAnual);
    private sealed record Modelo347Resp(decimal Umbral, List<Linea347Resp> Clientes, List<Linea347Resp> Proveedores);
    private sealed record Modelo390Resp(decimal IvaDevengadoCuota, decimal IvaDeducibleCuota, decimal Resultado);
    private sealed record DeclaracionAnualResp(Modelo390Resp Modelo390, Modelo347Resp Modelo347);
    private sealed record BeneficioResp(decimal Gastos);
    private sealed record DashboardResp(decimal FacturadoMes, decimal GastadoMes);

    private static async Task<Guid> GastoAsync(HttpClient c, string concepto, string proveedor, decimal baseImponible, string fecha)
    {
        var resp = await c.PostAsJsonAsync("/gastos", new
        {
            Concepto = concepto, ProveedorTexto = proveedor, BaseImponible = baseImponible, CodigoIva = "IVA21", Fecha = fecha,
            ProveedorNif = Ayudas.GenerarNif(), NumeroFacturaProveedor = $"F-{concepto}",
        });
        resp.StatusCode.Should().Be(HttpStatusCode.Created, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    private static async Task AnularGastoAsync(HttpClient c, Guid id) =>
        (await c.PostAsync($"/gastos/{id}/anular", null)).IsSuccessStatusCode.Should().BeTrue();

    /// <summary>Un gasto vigente de 100 € y uno anulado de 5.000 € (supera el umbral del 347).</summary>
    private async Task<HttpClient> EmpresaConGastoAnuladoAsync(string fecha = "2026-03-10")
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await GastoAsync(cliente, "Material vigente", "Vigente SL", 100m, fecha);
        var anulado = await GastoAsync(cliente, "Compra anulada", "Anulado SL", 5000m, fecha);
        await AnularGastoAsync(cliente, anulado);
        return cliente;
    }

    [Fact]
    public async Task El_gasto_anulado_no_esta_en_el_libro_de_iva_soportado()
    {
        var cliente = await EmpresaConGastoAnuladoAsync();

        var libro = (await cliente.GetFromJsonAsync<LibroResp>("/informes/libro-iva?tipo=Soportado&desde=2026-01-01&hasta=2026-12-31"))!;

        libro.Asientos.Should().ContainSingle(a => a.Tercero == "Vigente SL");
        libro.Asientos.Should().NotContain(a => a.Tercero == "Anulado SL");
        libro.TotalBase.Should().Be(100m);
        libro.TotalCuota.Should().Be(21m);
    }

    [Fact]
    public async Task El_gasto_anulado_no_deduce_en_el_303_ni_resta_en_el_130()
    {
        var cliente = await EmpresaConGastoAnuladoAsync();

        var resumen = (await cliente.GetFromJsonAsync<ResumenResp>("/informes/resumen-trimestral?anio=2026&trimestre=1"))!;

        resumen.Modelo303.IvaDeducibleBase.Should().Be(100m);
        resumen.Modelo303.IvaDeducibleCuota.Should().Be(21m);
        resumen.Modelo130.GastosAcumulados.Should().Be(100m);
    }

    [Fact]
    public async Task El_gasto_anulado_no_esta_en_el_390_ni_en_el_347()
    {
        var cliente = await EmpresaConGastoAnuladoAsync();

        var dec = (await cliente.GetFromJsonAsync<DeclaracionAnualResp>("/informes/declaracion-anual?anio=2026"))!;

        dec.Modelo390.IvaDeducibleCuota.Should().Be(21m);
        dec.Modelo347.Proveedores.Should().NotContain(p => p.Nombre == "Anulado SL");
    }

    [Fact]
    public async Task El_gasto_anulado_no_se_envia_al_sii()
    {
        var cliente = await EmpresaConGastoAnuladoAsync();

        var xml = await (await cliente.GetAsync("/informes/sii?tipo=Recibidas&ejercicio=2026&periodo=3")).Content.ReadAsStringAsync();

        xml.Should().Contain("Material vigente");
        xml.Should().NotContain("Compra anulada");
    }

    [Fact]
    public async Task El_gasto_anulado_no_resta_en_el_beneficio_ni_en_el_panel()
    {
        var hoy = Ayudas.Hoy;
        var cliente = await EmpresaConGastoAnuladoAsync(hoy.ToString("yyyy-MM-dd"));

        var beneficio = (await cliente.GetFromJsonAsync<BeneficioResp>($"/informes/beneficio?desde={hoy.Year}-01-01&hasta={hoy.Year}-12-31"))!;
        var panel = (await cliente.GetFromJsonAsync<DashboardResp>("/informes/dashboard"))!;

        beneficio.Gastos.Should().Be(100m);
        panel.GastadoMes.Should().Be(121m);
    }

    [Fact]
    public async Task El_libro_de_iva_repercutido_excluye_las_anuladas_lleva_lo_rectificado_y_cuadra_con_el_303()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Cliente SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        async Task<Guid> Factura(decimal precio) =>
            (await (await cliente.PostAsJsonAsync("/facturas", new
            {
                ClienteId = clienteId,
                FechaEmision = "2026-02-10",
                Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = precio, CodigoIva = "IVA21" } },
            })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        await Factura(100m);                                  // vigente
        var anulada = await Factura(1000m);
        (await cliente.PostAsJsonAsync($"/facturas/{anulada}/anular", new { Motivo = "Emitida por error" })).IsSuccessStatusCode.Should().BeTrue();
        var rectificada = await Factura(400m);
        (await cliente.PostAsJsonAsync($"/facturas/{rectificada}/rectificar", new
        {
            Motivo = "Precio mal aplicado",
            FechaEmision = "2026-02-20",
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 300m, CodigoIva = "IVA21" } },
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        var libro = (await cliente.GetFromJsonAsync<LibroResp>("/informes/libro-iva?tipo=Repercutido&desde=2026-01-01&hasta=2026-12-31"))!;
        var resumen = (await cliente.GetFromJsonAsync<ResumenResp>("/informes/resumen-trimestral?anio=2026&trimestre=1"))!;

        libro.Asientos.Should().HaveCount(3);                 // la vigente, la rectificada y lo que le quita su rectificativa
        libro.TotalBase.Should().Be(400m);                    // 100 + 400 - 100
        libro.TotalBase.Should().Be(resumen.Modelo303.IvaDevengadoBase);
        libro.TotalCuota.Should().Be(resumen.Modelo303.IvaDevengadoCuota);
    }
}
