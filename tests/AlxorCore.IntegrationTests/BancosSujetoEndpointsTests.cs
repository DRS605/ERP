using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pestaña Bancos (T4a): las cuentas son del sujeto y las comparten sus fichas. IBAN con dígitos de
/// control, entidad y BIC propuestos, una predeterminada para cobros y otra para pagos, y el IBAN que
/// muestran cliente, proveedor y agricultor es la proyección de esa cuenta (una sola fuente).
/// </summary>
public sealed class BancosSujetoEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private const string Caixa = "ES9121000418450200051332";
    private const string Santander = "ES7000491500010512345678";
    private const string Cajamar = "ES4330580099062712345678";

    private readonly FabricaApiPruebas _fabrica;

    public BancosSujetoEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record FichaResp(Guid Id, Guid? SujetoId, string? Iban);
    private sealed record CuentaResp(Guid Id, string Iban, string IbanFormateado, string? Bic, string? Entidad, string? Titular,
        bool PredeterminadaCobros, bool PredeterminadaPagos, bool Activa, string? Notas, bool EsSepa, bool IbanValido);
    private sealed record RolResp(string Rol, Guid Id, string Nombre);
    private sealed record BancosResp(Guid SujetoId, List<CuentaResp> Cuentas, List<RolResp> Fichas);
    private sealed record ProblemaResp(string? Title, string? Detail);
    private sealed record ComprobacionResp(bool Valido, string? Iban, string? Formateado, string? Pais, bool EsSepa, string? Entidad, string? Bic, string? Error);
    private sealed record ErrorFila(int Fila, string Mensaje);
    private sealed record ResultadoImportacion(int Total, int Correctas, int Importadas, bool Previsualizacion, IReadOnlyList<ErrorFila> Errores);
    private sealed record RemesaResp(string Fichero, int NumeroPagos, List<string> Omitidos);

    private static async Task<FichaResp> CrearAsync(HttpClient c, string ruta, object datos)
    {
        var r = await c.PostAsJsonAsync(ruta, datos);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<FichaResp>())!;
    }

    [Fact]
    public async Task Guardar_bancos_valida_propone_entidad_y_bic_y_completa_las_predeterminadas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cli = await CrearAsync(c, "/clientes", new { Nombre = "Nébula SL", NifFiscal = "B12345674" });

        var r = await c.PutAsJsonAsync($"/sujetos/{cli.SujetoId}/bancos", new
        {
            Cuentas = new object[]
            {
                new { Iban = "es91 2100 0418 4502 0005 1332", Titular = "Nébula SL", PredeterminadaCobros = true },
                new { Iban = "ES70-0049-1500-0105-1234-5678", Notas = "Anticipos" },
            },
        });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var bancos = (await r.Content.ReadFromJsonAsync<BancosResp>())!;

        bancos.Fichas.Should().ContainSingle(f => f.Rol == "cliente" && f.Id == cli.Id);
        bancos.Cuentas.Should().HaveCount(2);
        var caixa = bancos.Cuentas.Single(x => x.Iban == Caixa);
        caixa.IbanFormateado.Should().Be("ES91 2100 0418 4502 0005 1332");
        caixa.Entidad.Should().Be("CaixaBank");
        caixa.Bic.Should().Be("CAIXESBBXXX");
        caixa.Titular.Should().Be("Nébula SL");
        caixa.PredeterminadaCobros.Should().BeTrue();
        caixa.EsSepa.Should().BeTrue();
        caixa.IbanValido.Should().BeTrue();
        // Nadie marcó pagos: lo es la primera activa.
        caixa.PredeterminadaPagos.Should().BeTrue();
        var santander = bancos.Cuentas.Single(x => x.Iban == Santander);
        santander.Entidad.Should().Be("Banco Santander");
        santander.Notas.Should().Be("Anticipos");
        santander.PredeterminadaCobros.Should().BeFalse();

        // La ficha del cliente muestra la cuenta de domiciliación (predeterminada para cobros).
        (await c.GetFromJsonAsync<FichaResp>($"/clientes/{cli.Id}"))!.Iban.Should().Be(Caixa);
    }

    [Fact]
    public async Task Guardar_bancos_modifica_por_id_borra_las_que_faltan_y_cambia_la_predeterminada()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cli = await CrearAsync(c, "/clientes", new { Nombre = "Talleres Ebro SA", NifFiscal = "A58818501", Iban = Caixa });
        var antes = (await c.GetFromJsonAsync<BancosResp>($"/sujetos/{cli.SujetoId}/bancos"))!;
        var id = antes.Cuentas.Single().Id;

        var r = await c.PutAsJsonAsync($"/sujetos/{cli.SujetoId}/bancos", new
        {
            Cuentas = new object[]
            {
                new { Id = id, Iban = Caixa, Activa = false },
                new { Iban = Cajamar, PredeterminadaCobros = true, PredeterminadaPagos = true },
            },
        });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var despues = (await r.Content.ReadFromJsonAsync<BancosResp>())!;
        despues.Cuentas.Should().HaveCount(2);
        despues.Cuentas.Single(x => x.Id == id).Activa.Should().BeFalse();
        despues.Cuentas[0].Iban.Should().Be(Cajamar, "las activas van primero");
        (await c.GetFromJsonAsync<FichaResp>($"/clientes/{cli.Id}"))!.Iban.Should().Be(Cajamar);

        var borrar = await c.PutAsJsonAsync($"/sujetos/{cli.SujetoId}/bancos", new { Cuentas = new object[] { new { Iban = Cajamar } } });
        (await borrar.Content.ReadFromJsonAsync<BancosResp>())!.Cuentas.Should().ContainSingle(x => x.Iban == Cajamar && x.PredeterminadaCobros);
    }

    [Theory]
    [InlineData("ES7621000418450200051332", null, "cuenta.iban_invalido")]
    [InlineData(Caixa, Caixa, "cuenta.iban_repetido")]
    [InlineData(Caixa, "BIC", "cuenta.bic_invalido")]
    public async Task Guardar_bancos_con_error_no_guarda_nada(string iban, string? otro, string codigo)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cli = await CrearAsync(c, "/clientes", new { Nombre = "Bar La Plaza", NifFiscal = "77889900D", Iban = Santander });

        object[] cuentas = otro switch
        {
            null => [new { Iban = iban }],
            "BIC" => [new { Iban = iban, Bic = "CAIX" }],
            _ => [new { Iban = iban }, new { Iban = otro }],
        };
        var r = await c.PutAsJsonAsync($"/sujetos/{cli.SujetoId}/bancos", new { Cuentas = cuentas });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadAsStringAsync()).Should().Contain(codigo);
        var bancos = (await c.GetFromJsonAsync<BancosResp>($"/sujetos/{cli.SujetoId}/bancos"))!;
        bancos.Cuentas.Should().ContainSingle(x => x.Iban == Santander);
    }

    [Fact]
    public async Task Dos_predeterminadas_para_el_mismo_uso_se_rechazan()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cli = await CrearAsync(c, "/clientes", new { Nombre = "Marta Ruiz", NifFiscal = "12345678Z" });

        var r = await c.PutAsJsonAsync($"/sujetos/{cli.SujetoId}/bancos", new
        {
            Cuentas = new object[] { new { Iban = Caixa, PredeterminadaPagos = true }, new { Iban = Santander, PredeterminadaPagos = true } },
        });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadAsStringAsync()).Should().Contain("cuenta.predeterminada_repetida");
    }

    [Fact]
    public async Task El_iban_de_la_ficha_es_la_cuenta_predeterminada_de_su_uso()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        // Alta con IBAN mal escrito: se rechaza con el motivo.
        var mal = await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Mal", NifFiscal = "B12345609", Iban = "ES7621000418450200051332" });
        mal.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await mal.Content.ReadAsStringAsync()).Should().Contain("los dígitos de control no son correctos");

        var cli = await CrearAsync(c, "/clientes", new { Nombre = "Frutas Turia SL", NifFiscal = "B12345674", Iban = "es91 2100 0418 4502 0005 1332" });
        cli.Iban.Should().Be(Caixa);

        // El mismo sujeto como proveedor: la cuenta que ya tiene vale también para pagarle.
        var prov = await CrearAsync(c, "/proveedores", new { Nombre = "Frutas Turia SL", NifFiscal = "B12345674" });
        prov.SujetoId.Should().Be(cli.SujetoId);
        prov.Iban.Should().Be(Caixa);

        // Cambiar el IBAN del proveedor crea otra cuenta, predeterminada solo para pagos.
        var put = await c.PutAsJsonAsync($"/proveedores/{prov.Id}", new { Iban = Santander });
        put.StatusCode.Should().Be(HttpStatusCode.OK, await put.Content.ReadAsStringAsync());
        (await c.GetFromJsonAsync<FichaResp>($"/proveedores/{prov.Id}"))!.Iban.Should().Be(Santander);
        (await c.GetFromJsonAsync<FichaResp>($"/clientes/{cli.Id}"))!.Iban.Should().Be(Caixa);

        // Guardar la ficha sin tocar el IBAN no cambia las cuentas.
        (await c.PutAsJsonAsync($"/clientes/{cli.Id}", new { Observaciones = "Paga a 30 días" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var bancos = (await c.GetFromJsonAsync<BancosResp>($"/sujetos/{cli.SujetoId}/bancos"))!;
        bancos.Cuentas.Should().HaveCount(2);
        bancos.Cuentas.Single(x => x.PredeterminadaCobros).Iban.Should().Be(Caixa);
        bancos.Cuentas.Single(x => x.PredeterminadaPagos).Iban.Should().Be(Santander);
        bancos.Fichas.Select(f => f.Rol).Should().BeEquivalentTo("cliente", "proveedor");

        // La lista también proyecta el IBAN.
        (await c.GetFromJsonAsync<List<FichaResp>>("/proveedores"))!.Single(p => p.Id == prov.Id).Iban.Should().Be(Santander);
    }

    [Fact]
    public async Task El_agricultor_cobra_en_su_cuenta_de_pagos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var agri = await CrearAsync(c, "/agricultores", new { Nombre = "Finca El Olivar", NifFiscal = "12345678Z", Iban = Cajamar });
        agri.Iban.Should().Be(Cajamar);

        var bancos = (await c.GetFromJsonAsync<BancosResp>($"/sujetos/{agri.SujetoId}/bancos"))!;
        bancos.Cuentas.Should().ContainSingle(x => x.Iban == Cajamar && x.PredeterminadaPagos && x.Bic == "CCRIES2AXXX");
    }

    [Fact]
    public async Task Si_la_empresa_exige_iban_la_pestana_bancos_no_puede_quedar_vacia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cli = await CrearAsync(c, "/clientes", new { Nombre = "Consultoría Nébula SL", NifFiscal = "B12345674", Iban = Caixa });
        (await c.PutAsJsonAsync("/personalizacion/estandar", new { Entidad = "cliente", Clave = "iban", Obligatorio = true })).EnsureSuccessStatusCode();

        var vacia = await c.PutAsJsonAsync($"/sujetos/{cli.SujetoId}/bancos", new { Cuentas = Array.Empty<object>() });
        vacia.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await vacia.Content.ReadAsStringAsync()).Should().Contain("campo_estandar.obligatorio");

        var dadaDeBaja = await c.PutAsJsonAsync($"/sujetos/{cli.SujetoId}/bancos", new { Cuentas = new object[] { new { Iban = Caixa, Activa = false } } });
        dadaDeBaja.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await c.PutAsJsonAsync($"/sujetos/{cli.SujetoId}/bancos", new { Cuentas = new object[] { new { Iban = Santander } } })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Comprobar_iban_dice_banco_bic_o_por_que_falla()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var ok = (await c.GetFromJsonAsync<ComprobacionResp>("/comprobar-iban?iban=es43%203058%200099%200627%201234%205678"))!;
        ok.Valido.Should().BeTrue();
        ok.Formateado.Should().Be("ES43 3058 0099 0627 1234 5678");
        ok.Pais.Should().Be("ES");
        ok.EsSepa.Should().BeTrue();
        ok.Entidad.Should().Be("Cajamar Caja Rural");
        ok.Bic.Should().Be("CCRIES2AXXX");

        var mal = (await c.GetFromJsonAsync<ComprobacionResp>("/comprobar-iban?iban=ES91210004184502000513"))!;
        mal.Valido.Should().BeFalse();
        mal.Error.Should().Contain("tiene 24 caracteres");
    }

    [Fact]
    public async Task La_importacion_de_clientes_lee_el_iban_y_rechaza_el_erroneo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var csv = "nombre;nif;iban\n"
            + $"Exportadora Sur SL;B12345674;{Caixa}\n"
            + "Mal IBAN SL;B12345609;ES7621000418450200051332";

        var r = (await (await c.PostAsJsonAsync("/clientes/importar", new { Contenido = csv, Previsualizar = false })).Content.ReadFromJsonAsync<ResultadoImportacion>())!;

        r.Importadas.Should().Be(1);
        r.Errores.Should().ContainSingle(e => e.Fila == 3 && e.Mensaje.Contains("IBAN"));
        var sur = (await c.GetFromJsonAsync<List<FichaResp>>("/clientes"))!.Single();
        sur.Iban.Should().Be(Caixa);
        (await c.GetFromJsonAsync<BancosResp>($"/sujetos/{sur.SujetoId}/bancos"))!.Cuentas.Should().ContainSingle(x => x.PredeterminadaCobros && x.Entidad == "CaixaBank");
    }

    [Fact]
    public async Task La_importacion_de_proveedores_lee_el_iban()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var csv = $"nombre;nif;cuenta bancaria\nSuministros Ebro SL;B12345674;{Santander}";

        var r = (await (await c.PostAsJsonAsync("/proveedores/importar", new { Contenido = csv, Previsualizar = false })).Content.ReadFromJsonAsync<ResultadoImportacion>())!;

        r.Importadas.Should().Be(1);
        (await c.GetFromJsonAsync<List<FichaResp>>("/proveedores"))!.Single().Iban.Should().Be(Santander);
    }

    [Fact]
    public async Task La_transferencia_paga_al_titular_de_la_cuenta_con_su_bic()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = Santander, IdentificadorAcreedor = "ES97000B12345678" })).EnsureSuccessStatusCode();
        var prov = await CrearAsync(c, "/proveedores", new { Nombre = "Suministros Ebro SL", NifFiscal = "B12345674" });
        (await c.PutAsJsonAsync($"/sujetos/{prov.SujetoId}/bancos", new
        {
            Cuentas = new object[] { new { Iban = Cajamar, Titular = "Juan Ebro Gil (titular)", PredeterminadaPagos = true } },
        })).EnsureSuccessStatusCode();
        var gasto = await CrearAsync(c, "/gastos", new { Concepto = "Material", ProveedorId = prov.Id, BaseImponible = 100m, CodigoIva = "IVA21" });

        var resp = await c.PostAsJsonAsync("/tesoreria/transferencias", new { GastoIds = new[] { gasto.Id } });
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        var remesa = (await resp.Content.ReadFromJsonAsync<RemesaResp>())!;

        remesa.Fichero.Should().Contain($"<IBAN>{Cajamar}</IBAN>");
        remesa.Fichero.Should().Contain("<BIC>CCRIES2AXXX</BIC>");
        remesa.Fichero.Should().Contain("<Nm>Juan Ebro Gil (titular)</Nm>");
    }

    [Fact]
    public async Task La_empresa_no_admite_un_iban_de_cobro_erroneo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var r = await c.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = "ES7621000418450200051332", IdentificadorAcreedor = "ES97000B12345678" });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var cuenta = await c.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = "Principal", Iban = "ES7621000418450200051332" });
        cuenta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await cuenta.Content.ReadAsStringAsync()).Should().Contain("no son correctos");
    }
}
