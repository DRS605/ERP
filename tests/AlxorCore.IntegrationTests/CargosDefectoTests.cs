using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración de los <b>cargos/abonos por defecto</b> y su aplicación al facturar.</summary>
public sealed class CargosDefectoTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CargosDefectoTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record CargoResp(Guid Id, string Concepto, decimal Valor, string CodigoIva, bool Porcentaje, bool EsAbono, bool Activo, int Orden);

    private sealed record FacturaResp(Guid Id, decimal BaseImponible, decimal CuotaIva, decimal Total);

    private static object LineaCien => new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA21" };

    private static async Task<Guid> ClienteAsync(HttpClient cli, string nif) =>
        (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente CA", NifFiscal = nif })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    [Fact]
    public async Task Crear_y_listar_un_cargo_por_defecto()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var creado = await cli.PostAsJsonAsync("/parametros/cargos-defecto", new { Concepto = "Gastos de gestión", Valor = 10m, CodigoIva = "IVA21", Porcentaje = false, EsAbono = false, Orden = 1 });
        creado.StatusCode.Should().Be(HttpStatusCode.OK);

        var lista = await cli.GetFromJsonAsync<List<CargoResp>>("/parametros/cargos-defecto");
        lista!.Should().ContainSingle(c => c.Concepto == "Gastos de gestión" && c.Valor == 10m && c.Activo);

        // Uno solo, para su ficha; el de otra empresa no se ve.
        (await cli.GetFromJsonAsync<CargoResp>($"/parametros/cargos-defecto/{lista![0].Id}")).Should().Be(lista[0]);
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await otra.GetAsync($"/parametros/cargos-defecto/{lista[0].Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Un_cargo_fijo_por_defecto_se_anade_a_la_factura()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/parametros/cargos-defecto", new { Concepto = "Gastos de gestión", Valor = 10m, CodigoIva = "IVA21", Porcentaje = false, EsAbono = false, Orden = 1 });
        var clienteId = await ClienteAsync(cli, "B12345674");

        var f = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { LineaCien } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        // 100 (producto) + 10 (cargo) = 110 base; IVA 21% = 23,10; total 133,10.
        f.BaseImponible.Should().Be(110m);
        f.CuotaIva.Should().Be(23.10m);
        f.Total.Should().Be(133.10m);
    }

    [Fact]
    public async Task Un_abono_porcentual_por_defecto_descuenta()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/parametros/cargos-defecto", new { Concepto = "Descuento comercial", Valor = 10m, CodigoIva = "IVA21", Porcentaje = true, EsAbono = true, Orden = 1 });
        var clienteId = await ClienteAsync(cli, "B12345609");

        var f = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { LineaCien } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        // 100 − 10% = 90 base; IVA 18,90; total 108,90.
        f.BaseImponible.Should().Be(90m);
        f.Total.Should().Be(108.90m);
    }

    [Fact]
    public async Task Omitir_cargos_defecto_no_los_aplica()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/parametros/cargos-defecto", new { Concepto = "Gastos de gestión", Valor = 10m, CodigoIva = "IVA21", Porcentaje = false, EsAbono = false, Orden = 1 });
        var clienteId = await ClienteAsync(cli, "B12345674");

        var f = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { LineaCien }, OmitirCargosDefecto = true })).Content.ReadFromJsonAsync<FacturaResp>())!;

        f.BaseImponible.Should().Be(100m);
        f.Total.Should().Be(121m);
    }

    [Fact]
    public async Task Un_cargo_desactivado_no_se_aplica()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = (await (await cli.PostAsJsonAsync("/parametros/cargos-defecto", new { Concepto = "Gastos", Valor = 10m, CodigoIva = "IVA21", Porcentaje = false, EsAbono = false, Orden = 1 })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        (await cli.PutAsJsonAsync($"/parametros/cargos-defecto/{id}/activo", new { Activo = false })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var clienteId = await ClienteAsync(cli, "B12345674");
        var f = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { LineaCien } })).Content.ReadFromJsonAsync<FacturaResp>())!;
        f.BaseImponible.Should().Be(100m);
    }

    [Fact]
    public async Task Concepto_vacio_devuelve_400()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var resp = await cli.PostAsJsonAsync("/parametros/cargos-defecto", new { Concepto = "", Valor = 10m, CodigoIva = "IVA21", Porcentaje = false, EsAbono = false, Orden = 0 });
        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static async Task<Guid> ClienteTipoAsync(HttpClient cli, string nif, string tipo)
    {
        // El tipo debe existir en el maestro de tipos de tercero antes de asignarlo al cliente.
        await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = tipo, Ambito = "Cliente" });
        return (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente " + tipo, NifFiscal = nif, Tipo = tipo })).Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    [Fact]
    public async Task Un_cargo_por_tipo_de_cliente_solo_alcanza_a_ese_tipo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var minorista = await ClienteTipoAsync(cli, "B12345674", "Minorista");
        var mayorista = await ClienteTipoAsync(cli, "B12345609", "Mayorista");

        // El tipo destino tiene que existir en el maestro (ya lo creó el alta del cliente); se escribe como allí.
        (await cli.PostAsJsonAsync("/parametros/cargos-defecto", new { Concepto = "Recargo minorista", Valor = 10m, CodigoIva = "IVA21", Porcentaje = false, EsAbono = false, Orden = 1, Ambito = "TipoCliente", TipoClienteDestino = "minorista" }))
            .IsSuccessStatusCode.Should().BeTrue();

        var fMin = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = minorista, Lineas = new[] { LineaCien } })).Content.ReadFromJsonAsync<FacturaResp>())!;
        var fMay = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = mayorista, Lineas = new[] { LineaCien } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        fMin.BaseImponible.Should().Be(110m); // minorista: + recargo
        fMay.BaseImponible.Should().Be(100m); // mayorista: sin recargo
    }

    [Fact]
    public async Task Un_cargo_por_cliente_solo_alcanza_a_ese_cliente()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteA = await ClienteAsync(cli, "B12345674");
        var clienteB = await ClienteAsync(cli, "B12345609");
        await cli.PostAsJsonAsync("/parametros/cargos-defecto", new { Concepto = "Cargo pactado", Valor = 10m, CodigoIva = "IVA21", Porcentaje = false, EsAbono = false, Orden = 1, Ambito = "Cliente", ClienteDestinoId = clienteA });

        var fA = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteA, Lineas = new[] { LineaCien } })).Content.ReadFromJsonAsync<FacturaResp>())!;
        var fB = (await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteB, Lineas = new[] { LineaCien } })).Content.ReadFromJsonAsync<FacturaResp>())!;

        fA.BaseImponible.Should().Be(110m); // cliente A: + cargo
        fB.BaseImponible.Should().Be(100m); // cliente B: sin cargo
    }

    [Fact]
    public async Task Un_cargo_para_un_tipo_de_cliente_que_no_existe_se_rechaza()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Suministros", Ambito = "Proveedor" });

        var inexistente = await cli.PostAsJsonAsync("/parametros/cargos-defecto", new { Concepto = "Recargo", Valor = 10m, CodigoIva = "IVA21", Porcentaje = false, EsAbono = false, Orden = 1, Ambito = "TipoCliente", TipoClienteDestino = "Minorista" });
        var deProveedores = await cli.PostAsJsonAsync("/parametros/cargos-defecto", new { Concepto = "Recargo", Valor = 10m, CodigoIva = "IVA21", Porcentaje = false, EsAbono = false, Orden = 1, Ambito = "TipoCliente", TipoClienteDestino = "Suministros" });

        inexistente.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await inexistente.Content.ReadAsStringAsync()).Should().Contain("cargo.tipo_cliente_desconocido");
        deProveedores.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
