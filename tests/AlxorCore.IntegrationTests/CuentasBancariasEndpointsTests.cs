using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas del maestro de cuentas bancarias de la empresa (alias, IBAN, predeterminada).</summary>
public sealed class CuentasBancariasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CuentasBancariasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record CuentaResp(Guid Id, string Alias, string Iban, string? Banco, bool Predeterminada, bool Activa);

    [Fact]
    public async Task La_primera_cuenta_es_predeterminada_y_el_iban_se_normaliza()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var creada = await (await cliente.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new
        {
            Alias = "Cuenta principal", Iban = "es91 2100 0418 4502 0005 1332", Banco = "CaixaBank",
        })).Content.ReadFromJsonAsync<CuentaResp>();

        creada!.Predeterminada.Should().BeTrue();              // la primera es predeterminada
        creada.Iban.Should().Be("ES9121000418450200051332");  // sin espacios y en mayúsculas
    }

    [Fact]
    public async Task Marcar_otra_como_predeterminada_desmarca_la_anterior()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cliente.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = "A", Iban = "ES9121000418450200051332" });
        var segunda = await (await cliente.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = "B", Iban = "ES7620770024003102575766" })).Content.ReadFromJsonAsync<CuentaResp>();

        (await cliente.PostAsync(new Uri($"/tesoreria/cuentas-bancarias/{segunda!.Id}/predeterminada", UriKind.Relative), null))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var lista = await cliente.GetFromJsonAsync<List<CuentaResp>>("/tesoreria/cuentas-bancarias");
        lista!.Single(c => c.Id == segunda.Id).Predeterminada.Should().BeTrue();
        lista.Count(c => c.Predeterminada).Should().Be(1);   // solo una predeterminada
    }

    [Fact]
    public async Task Las_opciones_dan_las_cuentas_para_elegir_con_el_iban_formateado()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var principal = await (await cliente.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = "Caixa", Iban = "ES9121000418450200051332", Banco = "CaixaBank" }))
            .Content.ReadFromJsonAsync<CuentaResp>();
        await cliente.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = "Caixa Popular", Iban = "ES7620770024003102575766" });

        var opciones = await cliente.GetFromJsonAsync<List<CuentaResp>>("/tesoreria/cuentas-bancarias/opciones");

        opciones.Should().HaveCount(2);
        var caixa = opciones!.Single(c => c.Id == principal!.Id);
        caixa.Iban.Should().Be("ES91 2100 0418 4502 0005 1332");
        caixa.Banco.Should().Be("CaixaBank");
        caixa.Predeterminada.Should().BeTrue();
        caixa.Activa.Should().BeTrue();
        opciones.Single(c => c.Alias == "Caixa Popular").Predeterminada.Should().BeFalse();
    }

    [Fact]
    public async Task Las_opciones_piden_una_empresa_seleccionada()
    {
        var cliente = await Ayudas.AutenticadoAsync(_fabrica);
        (await cliente.GetAsync(new Uri("/tesoreria/cuentas-bancarias/opciones", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task No_admite_un_iban_con_formato_invalido()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await cliente.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = "Mala", Iban = "esto-no-es-un-iban" }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private const string Ruta = "/tesoreria/cuentas-bancarias";

    private sealed record Condiciones(decimal? GastoRemesa, decimal? GestionPorcentaje, decimal? DescuentoLimite, int? DescuentoDiasMinimos, decimal? IvaComisiones, DateOnly? CreditoVencimiento);

    private sealed record FichaResp(Guid Id, string Codigo, string Alias, string Iban, string? Bic, string? Banco, string Tipo, string? Subcuenta, string? IdentificadorAcreedor, string? SufijoOrdenante,
        Guid? AcreedorId, string? Acreedor, string? Oficina, string? Gestor, string? Telefono, string? Email, string? Observaciones, Condiciones Condiciones, decimal SaldoInicial, DateOnly? FechaSaldoInicial,
        decimal SaldoActual, decimal? SaldoContable, bool Predeterminada, bool Activa);

    [Fact]
    public async Task La_ficha_entera_se_guarda_y_la_cuenta_contable_se_da_de_alta_sola()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var banco = await LeerAsync<Identificado>(await c.PostAsJsonAsync("/proveedores", new { Nombre = "CaixaBank SA", NifFiscal = "A08663619", EsAcreedor = true, TipoAcreedor = "Financiera" }));

        var creada = await LeerAsync<FichaResp>(await c.PostAsJsonAsync(Ruta, new
        {
            Alias = "Operativa", Iban = "ES9121000418450200051332", SufijoOrdenante = "001", AcreedorId = banco.Id, Oficina = "0418 · Paterna", Gestor = "Laura Gil",
            Telefono = "961234567", Email = "Oficina0418@caixabank.example", Observaciones = "Nóminas y remesas", SaldoInicial = 1500.456m, FechaSaldoInicial = "2026-01-01",
            Condiciones = new { GastoRemesa = 3m, GestionPorcentaje = 0.15m, DescuentoLimite = 60000m, DescuentoDiasMinimos = 15, IvaComisiones = 21m },
        }));
        creada.Codigo.Should().Be("01");
        creada.Tipo.Should().Be("Corriente");
        creada.Subcuenta.Should().Be("57200001");
        creada.Predeterminada.Should().BeTrue();
        creada.SaldoInicial.Should().Be(1500.46m);
        creada.SaldoActual.Should().Be(1500.46m, "hasta que se actualice, el del banco es el de partida");

        var ficha = await c.GetFromJsonAsync<FichaResp>($"{Ruta}/{creada.Id}");
        ficha!.Acreedor.Should().Be("CaixaBank SA");
        ficha.Email.Should().Be("Oficina0418@caixabank.example");
        ficha.Condiciones.Should().Be(new Condiciones(3m, 0.15m, 60000m, 15, 21m, null));
        ficha.FechaSaldoInicial.Should().Be(new DateOnly(2026, 1, 1));
        ficha.SaldoContable.Should().BeNull("la empresa no lleva la contabilidad completa");

        // Lo que no viaja se queda como está, y con null se vacía.
        var editada = await LeerAsync<FichaResp>(await c.PutAsJsonAsync($"{Ruta}/{creada.Id}", new { alias = "Operativa CaixaBank", gestor = (string?)null }));
        editada.Should().BeEquivalentTo(ficha with { Alias = "Operativa CaixaBank", Gestor = null });

        // Una póliza va en su propia cuenta contable y no se marca sola como predeterminada.
        var poliza = await LeerAsync<FichaResp>(await c.PostAsJsonAsync(Ruta, new { Alias = "Póliza", Iban = "ES7620770024003102575766", Tipo = "Credito", Condiciones = new { CreditoVencimiento = "2027-06-30" } }));
        (poliza.Codigo, poliza.Tipo, poliza.Subcuenta, poliza.Predeterminada).Should().Be(("02", "Credito", "52010001", false));
        poliza.Condiciones.CreditoVencimiento.Should().Be(new DateOnly(2027, 6, 30));

        // El banco ya no se puede eliminar como acreedor.
        await ProblemaAsync(await c.DeleteAsync(new Uri($"/proveedores/{banco.Id}", UriKind.Relative)), HttpStatusCode.Conflict, "proveedor.en_uso");
    }

    [Fact]
    public async Task No_se_repiten_el_codigo_el_iban_ni_la_cuenta_contable()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await LeerAsync<FichaResp>(await c.PostAsJsonAsync(Ruta, new { Codigo = "BK", Alias = "Una", Iban = "ES9121000418450200051332", Subcuenta = "57200010" }));
        await ProblemaAsync(await c.PostAsJsonAsync(Ruta, new { Codigo = "bk", Alias = "Otra", Iban = "ES7620770024003102575766" }), HttpStatusCode.Conflict, "cuenta.codigo_repetido");
        await ProblemaAsync(await c.PostAsJsonAsync(Ruta, new { Alias = "Otra", Iban = "ES9121000418450200051332" }), HttpStatusCode.Conflict, "cuenta.iban_repetido");
        await ProblemaAsync(await c.PostAsJsonAsync(Ruta, new { Alias = "Otra", Iban = "ES7620770024003102575766", Subcuenta = "57200010" }), HttpStatusCode.Conflict, "cuenta.subcuenta_repetida");
        await ProblemaAsync(await c.PostAsJsonAsync(Ruta, new { Alias = "Otra", Iban = "ES7620770024003102575766", Subcuenta = "43000001" }), HttpStatusCode.BadRequest, "cuenta.subcuenta_no_valida");
        await ProblemaAsync(await c.PostAsJsonAsync(Ruta, new { Alias = "Otra", Iban = "ES7620770024003102575766", AcreedorId = Guid.NewGuid() }), HttpStatusCode.BadRequest, "cuenta.acreedor_no_encontrado");
        (await LeerAsync<FichaResp>(await c.PostAsJsonAsync(Ruta, new { Alias = "Otra", Iban = "ES7620770024003102575766" }))).Subcuenta.Should().Be("57200011");
    }

    [Fact]
    public async Task Una_cuenta_en_uso_no_se_elimina_pero_se_da_de_baja()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var principal = await LeerAsync<FichaResp>(await c.PostAsJsonAsync(Ruta, new { Alias = "Principal", Iban = "ES9121000418450200051332" }));
        var otra = await LeerAsync<FichaResp>(await c.PostAsJsonAsync(Ruta, new { Alias = "Secundaria", Iban = "ES7620770024003102575766" }));
        var proveedor = await LeerAsync<Identificado>(await c.PostAsJsonAsync("/proveedores", new { Nombre = "Suministros SL", NifFiscal = "B12345674" }));
        (await c.PutAsJsonAsync($"/proveedores/{proveedor.Id}/condiciones", new { CuentaBancariaEmpresaId = otra.Id })).EnsureSuccessStatusCode();

        await ProblemaAsync(await c.DeleteAsync(new Uri($"{Ruta}/{otra.Id}", UriKind.Relative)), HttpStatusCode.Conflict, "cuenta.en_uso");
        await ProblemaAsync(await c.PostAsync(new Uri($"{Ruta}/{principal.Id}/baja", UriKind.Relative), null), HttpStatusCode.Conflict, "cuenta.predeterminada");
        (await LeerAsync<FichaResp>(await c.PostAsync(new Uri($"{Ruta}/{otra.Id}/baja", UriKind.Relative), null))).Activa.Should().BeFalse();
        await ProblemaAsync(await c.PostAsync(new Uri($"{Ruta}/{otra.Id}/predeterminada", UriKind.Relative), null), HttpStatusCode.Conflict, "cuenta.de_baja");
        (await LeerAsync<FichaResp>(await c.PostAsync(new Uri($"{Ruta}/{otra.Id}/reactivar", UriKind.Relative), null))).Activa.Should().BeTrue();

        // Sin uso, sí.
        (await c.DeleteAsync(new Uri($"{Ruta}/{principal.Id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task La_ficha_dice_el_saldo_de_su_cuenta_contable()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).EnsureSuccessStatusCode();
        var cuenta = await LeerAsync<FichaResp>(await c.PostAsJsonAsync(Ruta, new { Alias = "Principal", Iban = "ES9121000418450200051332" }));
        (await c.PostAsJsonAsync("/contabilidad/asientos", new
        {
            Fecha = Ayudas.Hoy, Concepto = "Aportación",
            Lineas = new[] { new { CuentaCodigo = cuenta.Subcuenta, Debe = 3000m, Haber = 0m }, new { CuentaCodigo = "129", Debe = 0m, Haber = 3000m } },
        })).EnsureSuccessStatusCode();
        (await c.GetFromJsonAsync<FichaResp>($"{Ruta}/{cuenta.Id}"))!.SaldoContable.Should().Be(3000m);
    }

    private sealed record Identificado(Guid Id);

    private sealed record Problema(string Title, string Codigo);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        var texto = await r.Content.ReadAsStringAsync();
        r.StatusCode.Should().Be(estado, texto);
        (await r.Content.ReadFromJsonAsync<Problema>())!.Codigo.Should().Be(codigo);
    }
}
