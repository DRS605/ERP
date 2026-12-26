using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Las remesas de pago usan las condiciones del proveedor en la empresa (T6c2b): se le paga a la cuenta que fijan,
/// solo desde su banco propio si lo tiene, nunca si tiene los pagos bloqueados ni un gasto anulado o sin aprobar; y se
/// cargan en el banco propio que se elija (ordenante con su BIC). La lista de pagables dice todo eso antes de generar.
/// </summary>
public sealed class PagosCondicionesTests : IClassFixture<FabricaApiPruebas>
{
    private const string Caixa = "ES9121000418450200051332";
    private const string Sabadell = "ES2000810200280001234567";
    private const string ProveedorA = "ES7921000813610123456789";
    private const string ProveedorB = "ES7620770024003102575766";

    private readonly FabricaApiPruebas _fabrica;

    public PagosCondicionesTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProveedorDto(Guid Id, Guid? SujetoId);
    private sealed record CuentaSujetoDto(Guid Id, string Iban);
    private sealed record PagableDto(
        Guid GastoId, string Concepto, string? NumeroFacturaProveedor, Guid? ProveedorId, string ProveedorNombre, DateOnly Vence,
        int PlazosPendientes, int TotalPlazos, bool Vencido, decimal Pendiente, string? Iban, Guid? BancoPagoId, string? BancoPago,
        bool Pagable, string? Motivo, bool Transferible, string? MotivoTransferencia, bool Bloqueado);
    private sealed record TransferenciasDto(string Fichero, int NumeroPagos, decimal Total, List<string> Omitidos, string? IbanCargo, Guid RemesaId = default);
    private sealed record ConfirmingDto(string Fichero, int NumeroRegistros, decimal Total, List<string> Omitidos, string? IbanCargo);
    private sealed record ProblemaDto(string? Title, string? Codigo);

    private sealed record Escenario(HttpClient Cli, Guid ProveedorId, Guid SujetoId, Guid CuentaA, Guid CuentaB, Guid BancoCaixa, Guid BancoSabadell, Guid GastoId);

    private static async Task<Guid> IdAsync(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private static Task<Guid> GastoAsync(HttpClient cli, Guid? proveedorId, string concepto, decimal baseImponible = 100m, Guid? forma = null) =>
        IdAsync(cli.PostAsJsonAsync("/gastos", new
        {
            Concepto = concepto, ProveedorId = proveedorId, BaseImponible = baseImponible, CodigoIva = "IVA21", Fecha = "2026-12-01", FormaPagoId = forma,
        }).Result);

    private async Task<Escenario> PrepararAsync()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await cli.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = Caixa, IdentificadorAcreedor = "ES97000B12345678" })).EnsureSuccessStatusCode();
        var caixa = await IdAsync(await cli.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = "Caixa", Iban = Caixa }));
        var sabadell = await IdAsync(await cli.PostAsJsonAsync("/tesoreria/cuentas-bancarias", new { Alias = "Sabadell", Iban = Sabadell }));

        var r = await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Envases del Segura SL", NifFiscal = Ayudas.GenerarNif(), Iban = ProveedorA });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        var proveedor = (await r.Content.ReadFromJsonAsync<ProveedorDto>())!;
        var sujeto = proveedor.SujetoId!.Value;
        var cuentaA = (await cli.GetFromJsonAsync<List<CuentaSujetoDto>>($"/sujetos/{sujeto}/cuentas-bancarias"))!.Single().Id;
        var cuentaB = await IdAsync(await cli.PostAsJsonAsync($"/sujetos/{sujeto}/cuentas-bancarias", new { Iban = ProveedorB }));
        var gasto = await IdAsync(await cli.PostAsJsonAsync("/gastos", new { Concepto = "Cajas noviembre", ProveedorId = proveedor.Id, BaseImponible = 100m, CodigoIva = "IVA21", Fecha = "2026-12-01" }));
        return new Escenario(cli, proveedor.Id, sujeto, cuentaA, cuentaB, caixa, sabadell, gasto);
    }

    private static async Task<List<PagableDto>> PagablesAsync(HttpClient cli, string consulta = "")
    {
        var r = await cli.GetAsync(new Uri("/tesoreria/pagos/pendientes" + consulta, UriKind.Relative));
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<List<PagableDto>>())!;
    }

    private static string Formatear(string iban) => string.Join(' ', Enumerable.Range(0, (iban.Length + 3) / 4).Select(i => iban.Substring(i * 4, Math.Min(4, iban.Length - (i * 4)))));

    private static async Task<T> OkAsync<T>(HttpResponseMessage r)
    {
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task AnularAsync(HttpClient c, Guid remesa) =>
        (await c.PostAsJsonAsync($"/tesoreria/remesas-pago/{remesa}/anular", new { Motivo = "Prueba" })).StatusCode.Should().Be(HttpStatusCode.OK);

    [Fact]
    public async Task Se_paga_a_la_cuenta_de_las_condiciones_desde_el_banco_de_cargo_elegido()
    {
        var e = await PrepararAsync();
        (await PagablesAsync(e.Cli)).Single(p => p.GastoId == e.GastoId).Iban.Should().Be(Formatear(ProveedorA), "sin condiciones, la predeterminada para pagos");

        (await e.Cli.PutAsJsonAsync($"/proveedores/{e.ProveedorId}/condiciones", new { CuentaBancariaSujetoId = e.CuentaB })).EnsureSuccessStatusCode();
        var pagable = (await PagablesAsync(e.Cli, $"?cuenta={e.BancoSabadell}")).Single(p => p.GastoId == e.GastoId);
        pagable.Iban.Should().Be(Formatear(ProveedorB));
        pagable.Pagable.Should().BeTrue();
        pagable.Transferible.Should().BeTrue();
        pagable.Pendiente.Should().Be(121m);
        pagable.ProveedorNombre.Should().Be("Envases del Segura SL");

        var pago = Ayudas.Hoy.AddDays(3).ToString("yyyy-MM-dd");
        var t = await OkAsync<TransferenciasDto>(await e.Cli.PostAsJsonAsync("/tesoreria/transferencias", new { GastoIds = new[] { e.GastoId }, CuentaBancariaId = e.BancoSabadell, FechaPago = pago }));
        t.NumeroPagos.Should().Be(1);
        t.IbanCargo.Should().Be(Formatear(Sabadell));
        Regex.IsMatch(t.Fichero, $@"<CdtrAcct>\s*<Id>\s*<IBAN>{ProveedorB}</IBAN>").Should().BeTrue("se paga a la cuenta de sus condiciones");
        t.Fichero.Should().NotContain(ProveedorA);
        Regex.IsMatch(t.Fichero, $@"<DbtrAcct>\s*<Id>\s*<IBAN>{Sabadell}</IBAN>").Should().BeTrue("el ordenante es el banco elegido");
        Regex.IsMatch(t.Fichero, @"<DbtrAgt>\s*<FinInstnId>\s*<BIC>BSABESBBXXX</BIC>").Should().BeTrue("su BIC sale de la entidad del IBAN");
        t.Fichero.Should().Contain($"<ReqdExctnDt>{pago}</ReqdExctnDt>");

        await AnularAsync(e.Cli, t.RemesaId);
        var c = await OkAsync<ConfirmingDto>(await e.Cli.PostAsJsonAsync("/tesoreria/confirming", new { GastoIds = new[] { e.GastoId }, CuentaBancariaId = e.BancoSabadell }));
        c.IbanCargo.Should().Be(Formatear(Sabadell));
        c.Fichero.Should().Contain(Sabadell).And.Contain(ProveedorB).And.NotContain(ProveedorA);
    }

    [Fact]
    public async Task Sin_banco_elegido_el_cargo_es_el_IBAN_de_los_datos_de_cobro()
    {
        var e = await PrepararAsync();
        var t = await OkAsync<TransferenciasDto>(await e.Cli.PostAsJsonAsync("/tesoreria/transferencias", new { GastoIds = new[] { e.GastoId } }));
        t.IbanCargo.Should().Be(Formatear(Caixa));
        Regex.IsMatch(t.Fichero, $@"<DbtrAcct>\s*<Id>\s*<IBAN>{Caixa}</IBAN>").Should().BeTrue();
        Regex.IsMatch(t.Fichero, @"<DbtrAgt>\s*<FinInstnId>\s*<BIC>CAIXESBBXXX</BIC>").Should().BeTrue();
    }

    [Fact]
    public async Task Un_proveedor_con_banco_propio_solo_se_paga_desde_esa_cuenta()
    {
        var e = await PrepararAsync();
        (await e.Cli.PutAsJsonAsync($"/proveedores/{e.ProveedorId}/condiciones", new { CuentaBancariaEmpresaId = e.BancoSabadell })).EnsureSuccessStatusCode();

        var porCaixa = (await PagablesAsync(e.Cli, $"?cuenta={e.BancoCaixa}")).Single(p => p.GastoId == e.GastoId);
        porCaixa.Pagable.Should().BeFalse();
        porCaixa.Bloqueado.Should().BeFalse();
        porCaixa.Motivo.Should().Contain("se paga desde Sabadell");
        porCaixa.BancoPago.Should().Be("Sabadell");
        porCaixa.BancoPagoId.Should().Be(e.BancoSabadell);
        // Sin banco elegido el cargo es el IBAN de cobro (el de la Caixa): tampoco.
        (await PagablesAsync(e.Cli)).Single(p => p.GastoId == e.GastoId).Pagable.Should().BeFalse();
        (await PagablesAsync(e.Cli, $"?cuenta={e.BancoSabadell}")).Single(p => p.GastoId == e.GastoId).Pagable.Should().BeTrue();

        foreach (var ruta in new[] { "/tesoreria/transferencias", "/tesoreria/confirming" })
        {
            var r = await e.Cli.PostAsJsonAsync(ruta, new { GastoIds = new[] { e.GastoId }, CuentaBancariaId = e.BancoCaixa });
            r.StatusCode.Should().Be(HttpStatusCode.BadRequest, ruta);
            var problema = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
            problema.Codigo.Should().Be("pagos.sin_pagos");
            problema.Title.Should().Contain("se paga desde Sabadell");
        }

        var t = await OkAsync<TransferenciasDto>(await e.Cli.PostAsJsonAsync("/tesoreria/transferencias", new { GastoIds = new[] { e.GastoId }, CuentaBancariaId = e.BancoSabadell }));
        t.NumeroPagos.Should().Be(1);
        t.IbanCargo.Should().Be(Formatear(Sabadell));
    }

    [Fact]
    public async Task Los_pagos_bloqueados_y_los_gastos_anulados_no_se_pagan()
    {
        var e = await PrepararAsync();
        var otro = await IdAsync(await e.Cli.PostAsJsonAsync("/proveedores", new { Nombre = "Plásticos Vega SL", NifFiscal = Ayudas.GenerarNif(), Iban = ProveedorB }));
        var bueno = await IdAsync(await e.Cli.PostAsJsonAsync("/gastos", new { Concepto = "Film", ProveedorId = otro, BaseImponible = 50m, CodigoIva = "IVA21", Fecha = "2026-12-01" }));
        var anulado = await IdAsync(await e.Cli.PostAsJsonAsync("/gastos", new { Concepto = "Film duplicado", ProveedorId = otro, BaseImponible = 50m, CodigoIva = "IVA21", Fecha = "2026-12-01" }));
        (await e.Cli.PostAsync(new Uri($"/gastos/{anulado}/anular", UriKind.Relative), null)).IsSuccessStatusCode.Should().BeTrue();
        (await e.Cli.PostAsJsonAsync($"/sujetos/{e.SujetoId}/bloqueos", new { Proceso = "Pagos", Motivo = "Reclamación por calidad" })).StatusCode.Should().Be(HttpStatusCode.OK);

        var lista = await PagablesAsync(e.Cli);
        lista.Should().NotContain(p => p.GastoId == anulado, "un gasto anulado no se debe");
        var bloqueado = lista.Single(p => p.GastoId == e.GastoId);
        bloqueado.Pagable.Should().BeFalse();
        bloqueado.Bloqueado.Should().BeTrue();
        bloqueado.Motivo.Should().Contain("Reclamación por calidad");
        lista.Single(p => p.GastoId == bueno).Pagable.Should().BeTrue();

        var t = await OkAsync<TransferenciasDto>(await e.Cli.PostAsJsonAsync("/tesoreria/transferencias", new { GastoIds = new[] { e.GastoId, bueno, anulado } }));
        t.NumeroPagos.Should().Be(1);
        t.Total.Should().Be(60.5m);
        t.Omitidos.Should().HaveCount(2);
        t.Omitidos.Should().Contain(o => o.StartsWith("Film duplicado") && o.Contains("está anulado"));
        t.Omitidos.Should().Contain(o => o.StartsWith("Cajas noviembre") && o.Contains("Reclamación por calidad"));

        // Ya está en una remesa: no se paga dos veces. Anulada, puede ir en otra.
        var otra = await e.Cli.PostAsJsonAsync("/tesoreria/confirming", new { GastoIds = new[] { bueno } });
        (await otra.Content.ReadFromJsonAsync<ProblemaDto>())!.Title.Should().Contain("Film: ya está en la remesa de pagos nº 1");
        await AnularAsync(e.Cli, t.RemesaId);

        var c = await OkAsync<ConfirmingDto>(await e.Cli.PostAsJsonAsync("/tesoreria/confirming", new { GastoIds = new[] { e.GastoId, bueno, anulado } }));
        c.Omitidos.Should().HaveCount(2);
    }

    [Fact]
    public async Task La_cuenta_de_cargo_ha_de_ser_un_banco_activo_de_la_empresa()
    {
        var e = await PrepararAsync();
        foreach (var ruta in new[] { "/tesoreria/transferencias", "/tesoreria/confirming" })
        {
            var r = await e.Cli.PostAsJsonAsync(ruta, new { GastoIds = new[] { e.GastoId }, CuentaBancariaId = Guid.NewGuid() });
            r.StatusCode.Should().Be(HttpStatusCode.BadRequest, ruta);
            (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo.Should().Be("pagos.cuenta_cargo_no_valida");
        }

        (await e.Cli.GetAsync(new Uri($"/tesoreria/pagos/pendientes?cuenta={Guid.NewGuid()}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task La_lista_dice_el_primer_plazo_pendiente_y_filtra_por_su_vencimiento()
    {
        var e = await PrepararAsync();
        var forma = await IdAsync(await e.Cli.PostAsJsonAsync("/formas-pago", new
        {
            Nombre = "30/60", GeneraVencimiento = true, DiasVencimiento = 30, RegistrarPagoAutomatico = false, NumeroPlazos = 2, DiasEntrePlazos = 30,
        }));
        var aPlazos = await IdAsync(await e.Cli.PostAsJsonAsync("/gastos", new
        {
            Concepto = "Maquinaria", ProveedorId = e.ProveedorId, BaseImponible = 1000m, CodigoIva = "IVA21", Fecha = "2026-12-01", FormaPagoId = forma, NumeroFacturaProveedor = "M-77",
        }));
        var sinCuenta = await IdAsync(await e.Cli.PostAsJsonAsync("/proveedores", new { Nombre = "Sin Banco SL", NifFiscal = Ayudas.GenerarNif() }));
        var gastoSinCuenta = await IdAsync(await e.Cli.PostAsJsonAsync("/gastos", new { Concepto = "Portes", ProveedorId = sinCuenta, BaseImponible = 40m, CodigoIva = "IVA21", Fecha = "2026-12-01" }));

        var lista = await PagablesAsync(e.Cli);
        var plazos = lista.Single(p => p.GastoId == aPlazos);
        plazos.Vence.Should().Be(new DateOnly(2026, 12, 31));
        plazos.PlazosPendientes.Should().Be(2);
        plazos.TotalPlazos.Should().Be(2);
        plazos.Pendiente.Should().Be(1210m);
        plazos.NumeroFacturaProveedor.Should().Be("M-77");
        lista.Select(p => p.Vence).Should().BeInAscendingOrder();

        // Pagado el primer plazo, el siguiente es el que vence.
        (await e.Cli.PostAsJsonAsync("/pagos", new { GastoId = aPlazos, Importe = 605m, Fecha = "2026-12-20" })).IsSuccessStatusCode.Should().BeTrue();
        plazos = (await PagablesAsync(e.Cli)).Single(p => p.GastoId == aPlazos);
        plazos.Vence.Should().Be(new DateOnly(2027, 1, 30));
        plazos.PlazosPendientes.Should().Be(1);
        plazos.Pendiente.Should().Be(605m);
        (await PagablesAsync(e.Cli, "?hasta=2027-01-15")).Should().NotContain(p => p.GastoId == aPlazos)
            .And.Contain(p => p.GastoId == e.GastoId);

        // Sin cuenta se puede pagar por confirming, no por transferencia.
        var portes = (await PagablesAsync(e.Cli)).Single(p => p.GastoId == gastoSinCuenta);
        portes.Pagable.Should().BeTrue();
        portes.Transferible.Should().BeFalse();
        portes.Iban.Should().BeNull();
        portes.MotivoTransferencia.Should().Contain("no tiene cuenta para pagarle");

        // Lo pagado del todo ya no sale.
        (await e.Cli.PostAsJsonAsync("/pagos", new { GastoId = e.GastoId, Importe = 121m, Fecha = "2026-12-20" })).IsSuccessStatusCode.Should().BeTrue();
        (await PagablesAsync(e.Cli)).Should().NotContain(p => p.GastoId == e.GastoId);
    }
}
