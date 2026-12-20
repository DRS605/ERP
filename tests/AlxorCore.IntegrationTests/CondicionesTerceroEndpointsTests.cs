using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Condiciones por empresa de un tercero (T6c): forma de cobro/pago, días, días de pago 1-3, cuenta del tercero por
/// la que se le cobra o paga, banco propio y, en proveedores, cuenta de gasto. Las referencias se comprueban.
/// </summary>
public sealed class CondicionesTerceroEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private const string Caixa = "ES9121000418450200051332";
    private const string Sabadell = "ES2000810200280001234567";

    private readonly FabricaApiPruebas _fabrica;

    public CondicionesTerceroEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record TerceroDto(Guid Id, Guid? SujetoId);
    private sealed record CondicionesDto(Guid TerceroId, string Tipo, Guid? FormaPagoId, int DiasVencimiento, List<int> DiasPago,
        Guid? CuentaBancariaSujetoId, Guid? CuentaBancariaEmpresaId, string? CuentaGasto, bool Personalizadas);
    private sealed record ProblemaDto(string? Title, string? Codigo);
    private sealed record SeleccionDto(string Token);

    private static async Task CambiarAOtraEmpresaDelGrupoAsync(HttpClient cli)
    {
        var grupo = (await cli.GetFromJsonAsync<IdDto>("/grupos/actual"))!.Id;
        var empresaB = (await (await cli.PostAsJsonAsync("/empresas", new { Nif = Ayudas.GenerarNif(), RazonSocial = "Empresa B SL", GrupoId = grupo }))
            .Content.ReadFromJsonAsync<IdDto>())!.Id;
        var sel = (await (await cli.PostAsync(new Uri($"/empresas/{empresaB}/seleccionar", UriKind.Relative), null)).Content.ReadFromJsonAsync<SeleccionDto>())!;
        cli.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sel.Token);
    }

    private static async Task<TerceroDto> CrearAsync(HttpClient cli, string ruta, object datos)
    {
        var r = await cli.PostAsJsonAsync(ruta, datos);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<TerceroDto>())!;
    }

    private static async Task<Guid> CuentaSujetoAsync(HttpClient cli, Guid sujetoId, string iban, bool activa = true)
    {
        var r = await cli.PostAsJsonAsync($"/sujetos/{sujetoId}/cuentas-bancarias", new { Iban = iban, Activa = activa });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private static async Task<Guid> BancoPropioAsync(HttpClient cli, string alias, string iban)
    {
        var r = await cli.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = alias, Iban = iban });
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private static async Task<string?> CodigoAsync(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo;

    [Fact]
    public async Task Sin_condiciones_propias_devuelve_las_vacias()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var c = await CrearAsync(cli, "/clientes", new { Nombre = "Cliente Cond" });

        var cond = await cli.GetFromJsonAsync<CondicionesDto>($"/clientes/{c.Id}/condiciones");
        cond!.Personalizadas.Should().BeFalse();
        cond.DiasVencimiento.Should().Be(0);
        cond.DiasPago.Should().BeEmpty();
        cond.CuentaBancariaSujetoId.Should().BeNull();
        cond.Tipo.Should().Be("Cliente");
    }

    [Fact]
    public async Task Guardar_y_releer_las_condiciones_de_un_cliente()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var c = await CrearAsync(cli, "/clientes", new { Nombre = "Cliente Cond 2" });
        var cuenta = await CuentaSujetoAsync(cli, c.SujetoId!.Value, Caixa);
        var banco = await BancoPropioAsync(cli, "Sabadell", Sabadell);
        var forma = (await (await cli.PostAsJsonAsync("/formas-pago", new { Nombre = "Recibo 30", GeneraVencimiento = true, DiasVencimiento = 30, RegistrarPagoAutomatico = false }))
            .Content.ReadFromJsonAsync<IdDto>())!.Id;

        var guardar = await cli.PutAsJsonAsync($"/clientes/{c.Id}/condiciones", new
        {
            FormaPagoId = forma, DiasVencimiento = 30, DiasPago = new[] { 20, 5, 0 }, CuentaBancariaSujetoId = cuenta, CuentaBancariaEmpresaId = banco,
        });
        guardar.StatusCode.Should().Be(HttpStatusCode.OK, await guardar.Content.ReadAsStringAsync());

        var cond = await cli.GetFromJsonAsync<CondicionesDto>($"/clientes/{c.Id}/condiciones");
        cond!.Personalizadas.Should().BeTrue();
        cond.FormaPagoId.Should().Be(forma);
        cond.DiasVencimiento.Should().Be(30);
        cond.DiasPago.Should().Equal(5, 20);
        cond.CuentaBancariaSujetoId.Should().Be(cuenta);
        cond.CuentaBancariaEmpresaId.Should().Be(banco);
    }

    [Fact]
    public async Task Las_condiciones_de_cliente_y_proveedor_son_independientes()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var c = await CrearAsync(cli, "/clientes", new { Nombre = "Mixto" });
        var p = await CrearAsync(cli, "/proveedores", new { Nombre = "Mixto" });

        await cli.PutAsJsonAsync($"/clientes/{c.Id}/condiciones", new { DiasVencimiento = 30 });
        await cli.PutAsJsonAsync($"/proveedores/{p.Id}/condiciones", new { DiasVencimiento = 60, CuentaGasto = "62900000" });

        (await cli.GetFromJsonAsync<CondicionesDto>($"/clientes/{c.Id}/condiciones"))!.DiasVencimiento.Should().Be(30);
        var prov = await cli.GetFromJsonAsync<CondicionesDto>($"/proveedores/{p.Id}/condiciones");
        prov!.DiasVencimiento.Should().Be(60);
        prov.CuentaGasto.Should().Be("62900000");
    }

    [Fact]
    public async Task Son_de_cada_empresa()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var c = await CrearAsync(cli, "/clientes", new { Nombre = "Cliente de grupo" });
        await cli.PutAsJsonAsync($"/clientes/{c.Id}/condiciones", new { DiasVencimiento = 45, DiasPago = new[] { 10 } });

        await CambiarAOtraEmpresaDelGrupoAsync(cli);
        var enOtra = await cli.GetFromJsonAsync<CondicionesDto>($"/clientes/{c.Id}/condiciones");
        enOtra!.Personalizadas.Should().BeFalse();
        enOtra.DiasPago.Should().BeEmpty();
    }

    [Fact]
    public async Task Rechaza_dias_y_dias_de_pago_no_validos()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var c = await CrearAsync(cli, "/clientes", new { Nombre = "Cliente malo" });

        var r = await cli.PutAsJsonAsync($"/clientes/{c.Id}/condiciones", new { DiasVencimiento = 999 });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoAsync(r)).Should().Be("condiciones.dias_invalidos");

        r = await cli.PutAsJsonAsync($"/clientes/{c.Id}/condiciones", new { DiasPago = new[] { 5, 32 } });
        (await CodigoAsync(r)).Should().Be("condiciones.dia_pago_invalido");

        r = await cli.PutAsJsonAsync($"/clientes/{c.Id}/condiciones", new { DiasPago = new[] { 1, 10, 20, 30 } });
        (await CodigoAsync(r)).Should().Be("condiciones.demasiados_dias_pago");

        r = await cli.PutAsJsonAsync($"/clientes/{c.Id}/condiciones", new { CuentaGasto = "62900000" });
        (await CodigoAsync(r)).Should().Be("condiciones.cuenta_gasto_solo_proveedor");

        (await cli.GetFromJsonAsync<CondicionesDto>($"/clientes/{c.Id}/condiciones"))!.Personalizadas.Should().BeFalse("un error no deja condiciones a medias");
    }

    [Fact]
    public async Task La_cuenta_del_tercero_ha_de_ser_suya_y_estar_activa()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var c = await CrearAsync(cli, "/clientes", new { Nombre = "Cliente cuentas" });
        var otro = await CrearAsync(cli, "/clientes", new { Nombre = "Otro cliente" });
        var ajena = await CuentaSujetoAsync(cli, otro.SujetoId!.Value, Caixa);
        var inactiva = await CuentaSujetoAsync(cli, c.SujetoId!.Value, Sabadell, activa: false);

        var r = await cli.PutAsJsonAsync($"/clientes/{c.Id}/condiciones", new { CuentaBancariaSujetoId = ajena });
        (await CodigoAsync(r)).Should().Be("condiciones.cuenta_tercero_ajena");

        r = await cli.PutAsJsonAsync($"/clientes/{c.Id}/condiciones", new { CuentaBancariaSujetoId = inactiva });
        (await CodigoAsync(r)).Should().Be("condiciones.cuenta_tercero_inactiva");
    }

    [Fact]
    public async Task La_forma_de_pago_y_el_banco_propio_han_de_existir_en_la_empresa()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var p = await CrearAsync(cli, "/proveedores", new { Nombre = "Proveedor refs" });

        var r = await cli.PutAsJsonAsync($"/proveedores/{p.Id}/condiciones", new { FormaPagoId = Guid.NewGuid() });
        (await CodigoAsync(r)).Should().Be("condiciones.forma_pago_no_encontrada");

        r = await cli.PutAsJsonAsync($"/proveedores/{p.Id}/condiciones", new { CuentaBancariaEmpresaId = Guid.NewGuid() });
        (await CodigoAsync(r)).Should().Be("condiciones.banco_propio_no_valido");

        r = await cli.PutAsJsonAsync($"/proveedores/{p.Id}/condiciones", new { CuentaGasto = "43000001" });
        (await CodigoAsync(r)).Should().Be("condiciones.cuenta_gasto_invalida");
    }

    [Fact]
    public async Task De_un_tercero_que_no_existe_no_se_guardan()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var r = await cli.PutAsJsonAsync($"/clientes/{Guid.NewGuid()}/condiciones", new { DiasVencimiento = 30 });
        r.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Al_eliminar_la_cuenta_elegida_vuelve_a_la_predeterminada()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var c = await CrearAsync(cli, "/clientes", new { Nombre = "Cliente cambia de banco" });
        await CuentaSujetoAsync(cli, c.SujetoId!.Value, Caixa);
        var segunda = await CuentaSujetoAsync(cli, c.SujetoId!.Value, Sabadell);
        (await cli.PutAsJsonAsync($"/clientes/{c.Id}/condiciones", new { CuentaBancariaSujetoId = segunda, DiasPago = new[] { 15 } })).EnsureSuccessStatusCode();

        (await cli.DeleteAsync($"/sujetos/cuentas-bancarias/{segunda}")).StatusCode.Should().Be(HttpStatusCode.NoContent);

        var cond = await cli.GetFromJsonAsync<CondicionesDto>($"/clientes/{c.Id}/condiciones");
        cond!.CuentaBancariaSujetoId.Should().BeNull();
        cond.DiasPago.Should().Equal(15);
    }
}
