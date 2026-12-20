using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Formas de pago completas (T7a): código único autonumerado, medio de pago y uso (cobros/pagos), fin de mes y tramos
/// con porcentaje, simulación de vencimientos; y sus efectos en facturas (nombre y plazos impresos), gastos, condiciones,
/// remesas de recibos, pagos por transferencia/confirming y el cobro automático en la caja.
/// </summary>
public sealed class FormasPagoCompletasTests : IClassFixture<FabricaApiPruebas>
{
    private const string Caixa = "ES9121000418450200051332";
    private const string IbanCliente = "ES7921000813610123456789";
    private const string IbanProveedor = "ES7620770024003102575766";

    private readonly FabricaApiPruebas _fabrica;

    public FormasPagoCompletasTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ClienteDto(Guid Id, Guid? SujetoId);
    private sealed record TramoDto(int Dias, decimal Porcentaje);
    private sealed record FormaDto(
        Guid Id, string Codigo, string Nombre, string Medio, string MedioEtiqueta, string Uso, bool GeneraVencimiento, int DiasVencimiento,
        int NumeroPlazos, int DiasEntrePlazos, int? DiaPagoFijo, bool FinDeMes, List<TramoDto>? Tramos, string ResumenPlazos, bool Activo);
    private sealed record ProblemaDto(string? Title, string? Codigo);
    private sealed record VencimientoSimuladoDto(int Numero, DateOnly Fecha, decimal Importe, decimal Porcentaje);
    private sealed record SimulacionDto(string ResumenPlazos, List<VencimientoSimuladoDto> Vencimientos);
    private sealed record VencimientoFacturaDto(int Numero, DateOnly Fecha, decimal Importe);
    private sealed record FacturaDto(Guid Id, DateOnly FechaVencimiento, decimal Total, Guid? FormaPagoId, string? FormaPagoNombre, List<VencimientoFacturaDto>? Vencimientos);
    private sealed record VencimientoRemesableDto(Guid DocumentoId, bool Domiciliable, string? Motivo);
    private sealed record PagableDto(Guid GastoId, bool Pagable, string? Motivo, bool Transferible, string? MotivoTransferencia, bool Confirmable, string? MotivoConfirming, string Medio, string? FormaPago);
    private sealed record FicheroPagoDto(int NumeroPagos, decimal Total, List<string> Omitidos);
    private sealed record CierreMetodoDto(string Metodo, decimal Importe, int Numero);
    private sealed record CierreDto(decimal TotalCobrado, List<CierreMetodoDto> CobrosPorMetodo);

    private static async Task<Guid> IdAsync(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private static async Task<FormaDto> CrearAsync(HttpClient cli, object datos)
    {
        var r = await cli.PostAsJsonAsync("/formas-pago", datos);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<FormaDto>())!;
    }

    private static async Task<ProblemaDto> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado)
    {
        r.StatusCode.Should().Be(estado, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
    }

    private static Task<FormaDto> ContadoAsync(HttpClient cli, string nombre, string medio, bool automatico = false, string uso = "Ambos") =>
        CrearAsync(cli, new { Nombre = nombre, GeneraVencimiento = false, DiasVencimiento = 0, RegistrarPagoAutomatico = automatico, Medio = medio, Uso = uso });

    private static Task<FormaDto> AplazadaAsync(HttpClient cli, string nombre, string medio, int dias = 30, string uso = "Ambos") =>
        CrearAsync(cli, new { Nombre = nombre, GeneraVencimiento = true, DiasVencimiento = dias, RegistrarPagoAutomatico = false, Medio = medio, Uso = uso });

    private static async Task<Guid> ClienteAsync(HttpClient cli, string nombre = "Riegos del Segura SL", string? iban = null)
    {
        var r = await cli.PostAsJsonAsync("/clientes", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Iban = iban });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ClienteDto>())!.Id;
    }

    private static Task<HttpResponseMessage> FacturaAsync(HttpClient cli, Guid clienteId, Guid? forma, decimal precio = 1000m, string? fecha = null) =>
        cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId, FormaPagoId = forma, FechaEmision = fecha,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = precio, CodigoIva = "IVA21" } },
        });

    [Fact]
    public async Task El_codigo_se_numera_solo_es_unico_y_se_normaliza()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var efectivo = await ContadoAsync(cli, "Contado efectivo", "Efectivo", automatico: true);
        var recibo = await AplazadaAsync(cli, "Recibo 30", "Domiciliacion");
        efectivo.Codigo.Should().Be("01");
        recibo.Codigo.Should().Be("02");
        efectivo.Medio.Should().Be("Efectivo");
        recibo.MedioEtiqueta.Should().Be("Recibo domiciliado");

        var confirming = await CrearAsync(cli, new { Codigo = " cf-90 ", Nombre = "Confirming 90", GeneraVencimiento = true, DiasVencimiento = 90, RegistrarPagoAutomatico = false, Medio = "Confirming", Uso = "Pagos" });
        confirming.Codigo.Should().Be("CF-90");
        (await CrearAsync(cli, new { Nombre = "Transferencia 60", GeneraVencimiento = true, DiasVencimiento = 60, RegistrarPagoAutomatico = false }))
            .Codigo.Should().Be("03", "sigue la numeración de los códigos numéricos");

        var repetido = await ProblemaAsync(await cli.PostAsJsonAsync("/formas-pago", new { Codigo = "01", Nombre = "Otra", GeneraVencimiento = false, DiasVencimiento = 0, RegistrarPagoAutomatico = false }), HttpStatusCode.Conflict);
        repetido.Codigo.Should().Be("forma_pago.codigo_repetido");
        repetido.Title.Should().Contain("Contado efectivo");
        (await ProblemaAsync(await cli.PostAsJsonAsync("/formas-pago", new { Codigo = "A B", Nombre = "Otra", GeneraVencimiento = false, DiasVencimiento = 0, RegistrarPagoAutomatico = false }), HttpStatusCode.BadRequest))
            .Codigo.Should().Be("forma_pago.codigo_invalido");
        (await ProblemaAsync(await cli.PutAsJsonAsync($"/formas-pago/{recibo.Id}", new { Codigo = "cf-90" }), HttpStatusCode.Conflict))
            .Codigo.Should().Be("forma_pago.codigo_repetido");

        // Editar sin código lo conserva; desactivada, su código sigue ocupado.
        var editada = await (await cli.PutAsJsonAsync($"/formas-pago/{recibo.Id}", new { Nombre = "Recibo a 30 días" })).Content.ReadFromJsonAsync<FormaDto>();
        editada!.Codigo.Should().Be("02");
        editada.Medio.Should().Be("Domiciliacion");
        (await cli.DeleteAsync(new Uri($"/formas-pago/{efectivo.Id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await cli.PostAsJsonAsync("/formas-pago", new { Codigo = "01", Nombre = "Otra", GeneraVencimiento = false, DiasVencimiento = 0, RegistrarPagoAutomatico = false }))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Se_filtra_por_uso_se_consulta_una_y_se_reactiva()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ambas = await AplazadaAsync(cli, "Transferencia 30", "Transferencia");
        var cobros = await AplazadaAsync(cli, "Recibo 30", "Domiciliacion", uso: "Cobros");
        var pagos = await AplazadaAsync(cli, "Confirming 90", "Confirming", 90, uso: "Pagos");

        var deCobro = (await cli.GetFromJsonAsync<List<FormaDto>>("/formas-pago?uso=cobros"))!.Select(f => f.Id).ToList();
        deCobro.Should().Contain(new[] { ambas.Id, cobros.Id }).And.NotContain(pagos.Id);
        var dePago = (await cli.GetFromJsonAsync<List<FormaDto>>("/formas-pago?uso=pagos"))!.Select(f => f.Id).ToList();
        dePago.Should().Contain(new[] { ambas.Id, pagos.Id }).And.NotContain(cobros.Id);
        (await ProblemaAsync(await cli.GetAsync(new Uri("/formas-pago?uso=raro", UriKind.Relative)), HttpStatusCode.BadRequest)).Codigo.Should().Be("forma_pago.uso_invalido");

        var una = await cli.GetFromJsonAsync<FormaDto>($"/formas-pago/{pagos.Id}");
        una!.Uso.Should().Be("Pagos");
        una.Medio.Should().Be("Confirming");
        (await cli.GetAsync(new Uri($"/formas-pago/{Guid.NewGuid()}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await cli.DeleteAsync(new Uri($"/formas-pago/{cobros.Id}", UriKind.Relative))).EnsureSuccessStatusCode();
        (await cli.GetFromJsonAsync<List<FormaDto>>("/formas-pago"))!.Should().NotContain(f => f.Id == cobros.Id);
        (await cli.GetFromJsonAsync<List<FormaDto>>("/formas-pago?inactivas=true"))!.Should().Contain(f => f.Id == cobros.Id && !f.Activo);
        (await cli.GetFromJsonAsync<FormaDto>($"/formas-pago/{cobros.Id}"))!.Activo.Should().BeFalse("se consulta aunque esté desactivada");

        var reactivada = await (await cli.PutAsJsonAsync($"/formas-pago/{cobros.Id}", new { Activo = true })).Content.ReadFromJsonAsync<FormaDto>();
        reactivada!.Activo.Should().BeTrue();
        (await cli.GetFromJsonAsync<List<FormaDto>>("/formas-pago"))!.Should().Contain(f => f.Id == cobros.Id);
    }

    [Fact]
    public async Task Los_tramos_con_porcentaje_se_guardan_y_se_simulan()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var anticipo = await CrearAsync(cli, new
        {
            Nombre = "30 % anticipo y 70 % a 60", GeneraVencimiento = true, DiasVencimiento = 0, RegistrarPagoAutomatico = false,
            Tramos = new[] { new { Dias = 0, Porcentaje = 30m }, new { Dias = 60, Porcentaje = 70m } },
        });
        anticipo.Tramos.Should().Equal(new TramoDto(0, 30m), new TramoDto(60, 70m));
        anticipo.NumeroPlazos.Should().Be(2);
        anticipo.ResumenPlazos.Should().Be("30 % a 0 d · 70 % a 60 d");

        // La simulación de una forma en edición: no se guarda nada.
        var sim = await cli.PostAsJsonAsync("/formas-pago/simulacion", new
        {
            Forma = new { Nombre = "Prueba", GeneraVencimiento = true, DiasVencimiento = 30, RegistrarPagoAutomatico = false, NumeroPlazos = 3, DiasEntrePlazos = 30, FinDeMes = true },
            Importe = 1000m, Fecha = "2026-01-15",
        });
        sim.StatusCode.Should().Be(HttpStatusCode.OK, await sim.Content.ReadAsStringAsync());
        var s = (await sim.Content.ReadFromJsonAsync<SimulacionDto>())!;
        s.ResumenPlazos.Should().Be("30/60/90 días, fin de mes");
        s.Vencimientos.Select(v => v.Fecha).Should().Equal(new DateOnly(2026, 2, 28), new DateOnly(2026, 3, 31), new DateOnly(2026, 4, 30));
        s.Vencimientos.Select(v => v.Importe).Should().Equal(333.33m, 333.33m, 333.34m);

        var guardada = (await (await cli.PostAsJsonAsync("/formas-pago/simulacion", new { Forma = anticipo, Importe = 1210m, Fecha = "2026-03-10" })).Content.ReadFromJsonAsync<SimulacionDto>())!;
        guardada.Vencimientos.Select(v => (v.Fecha, v.Importe, v.Porcentaje)).Should().Equal(
            (new DateOnly(2026, 3, 10), 363m, 30m), (new DateOnly(2026, 5, 9), 847m, 70m));

        (await ProblemaAsync(await cli.PostAsJsonAsync("/formas-pago/simulacion", new { Forma = anticipo, Importe = 0m }), HttpStatusCode.BadRequest))
            .Codigo.Should().Be("forma_pago.simulacion_importe");
        (await ProblemaAsync(await cli.PostAsJsonAsync("/formas-pago", new
        {
            Nombre = "Mal repartida", GeneraVencimiento = true, DiasVencimiento = 0, RegistrarPagoAutomatico = false,
            Tramos = new[] { new { Dias = 0, Porcentaje = 30m }, new { Dias = 60, Porcentaje = 60m } },
        }), HttpStatusCode.BadRequest)).Codigo.Should().Be("forma_pago.tramos_suma");
    }

    [Fact]
    public async Task La_factura_guarda_la_forma_reparte_por_tramos_y_lo_imprime()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var anticipo = await CrearAsync(cli, new
        {
            Nombre = "Anticipo 30 %", GeneraVencimiento = true, DiasVencimiento = 0, RegistrarPagoAutomatico = false, Uso = "Cobros",
            Tramos = new[] { new { Dias = 0, Porcentaje = 30m }, new { Dias = 60, Porcentaje = 70m } },
        });
        var finDeMes = await CrearAsync(cli, new { Nombre = "30 días fin de mes", GeneraVencimiento = true, DiasVencimiento = 30, RegistrarPagoAutomatico = false, FinDeMes = true });
        var cliente = await ClienteAsync(cli);

        var id = await IdAsync(await FacturaAsync(cli, cliente, anticipo.Id, fecha: "2026-03-10"));
        var f = (await cli.GetFromJsonAsync<FacturaDto>($"/facturas/{id}"))!;
        f.FormaPagoId.Should().Be(anticipo.Id);
        f.FormaPagoNombre.Should().Be("Anticipo 30 %");
        f.Vencimientos!.Select(v => (v.Fecha, v.Importe)).Should().Equal((new DateOnly(2026, 3, 10), 363m), (new DateOnly(2026, 5, 9), 847m));
        f.FechaVencimiento.Should().Be(new DateOnly(2026, 5, 9), "la factura vence con su último plazo");

        var resp = await cli.GetAsync(new Uri($"/facturas/{id}/pdf", UriKind.Relative));
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        using (var pdf = PdfDocument.Open(await resp.Content.ReadAsByteArrayAsync()))
        {
            var texto = new string(string.Concat(pdf.GetPages().Select(p => p.Text)).Where(c => !char.IsWhiteSpace(c)).ToArray());
            texto.Should().Contain("Formadepago:Anticipo30%");
            texto.Should().Contain("Vencimientos").And.Contain("10/03/2026").And.Contain("09/05/2026");
        }

        var otra = (await cli.GetFromJsonAsync<FacturaDto>($"/facturas/{await IdAsync(await FacturaAsync(cli, cliente, finDeMes.Id, fecha: "2026-03-10"))}"))!;
        otra.FechaVencimiento.Should().Be(new DateOnly(2026, 4, 30), "10/03 + 30 días = 09/04, a fin de mes");
        otra.FormaPagoNombre.Should().Be("30 días fin de mes");
    }

    [Fact]
    public async Task Una_forma_solo_de_pagos_no_vale_para_facturar_ni_una_de_cobros_para_un_gasto()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var deCobro = await AplazadaAsync(cli, "Recibo 30", "Domiciliacion", uso: "Cobros");
        var dePago = await AplazadaAsync(cli, "Confirming 90", "Confirming", 90, uso: "Pagos");
        var cliente = await ClienteAsync(cli);
        var proveedor = await IdAsync(await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Envases del Segura SL", NifFiscal = Ayudas.GenerarNif() }));

        (await ProblemaAsync(await FacturaAsync(cli, cliente, dePago.Id), HttpStatusCode.BadRequest)).Codigo.Should().Be("forma_pago.uso_incompatible");
        (await FacturaAsync(cli, cliente, deCobro.Id)).StatusCode.Should().Be(HttpStatusCode.Created);

        (await ProblemaAsync(await cli.PostAsJsonAsync("/gastos", new { Concepto = "Cajas", ProveedorId = proveedor, BaseImponible = 100m, CodigoIva = "IVA21", Fecha = "2026-12-01", FormaPagoId = deCobro.Id }), HttpStatusCode.BadRequest))
            .Codigo.Should().Be("forma_pago.uso_incompatible");
        (await cli.PostAsJsonAsync("/gastos", new { Concepto = "Cajas", ProveedorId = proveedor, BaseImponible = 100m, CodigoIva = "IVA21", Fecha = "2026-12-01", FormaPagoId = dePago.Id }))
            .IsSuccessStatusCode.Should().BeTrue();

        var paraCliente = await ProblemaAsync(await cli.PutAsJsonAsync($"/clientes/{cliente}/condiciones", new { FormaPagoId = dePago.Id }), HttpStatusCode.BadRequest);
        paraCliente.Codigo.Should().Be("condiciones.forma_pago_uso");
        paraCliente.Title.Should().Contain("elige una forma de cobro");
        (await ProblemaAsync(await cli.PutAsJsonAsync($"/proveedores/{proveedor}/condiciones", new { FormaPagoId = deCobro.Id }), HttpStatusCode.BadRequest))
            .Title.Should().Contain("elige una forma de pago");
        (await cli.PutAsJsonAsync($"/clientes/{cliente}/condiciones", new { FormaPagoId = deCobro.Id })).IsSuccessStatusCode.Should().BeTrue();
        (await cli.PutAsJsonAsync($"/proveedores/{proveedor}/condiciones", new { FormaPagoId = dePago.Id })).IsSuccessStatusCode.Should().BeTrue();
    }

    [Fact]
    public async Task En_la_remesa_de_recibos_solo_entran_las_facturas_que_se_cobran_por_recibo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await cli.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = Caixa, IdentificadorAcreedor = "ES97000B12345678" })).EnsureSuccessStatusCode();
        var transferencia = await AplazadaAsync(cli, "Transferencia 30", "Transferencia");
        var recibo = await AplazadaAsync(cli, "Recibo 30", "Domiciliacion", uso: "Cobros");
        var sinMedio = await AplazadaAsync(cli, "30 días", "NoIndicado");

        var r = await cli.PostAsJsonAsync("/clientes", new { Nombre = "Riegos del Segura SL", NifFiscal = Ayudas.GenerarNif(), Iban = IbanCliente });
        var cliente = (await r.Content.ReadFromJsonAsync<ClienteDto>())!;
        var cuenta = (await cli.GetFromJsonAsync<List<IdDto>>($"/sujetos/{cliente.SujetoId}/cuentas-bancarias"))!.Single().Id;
        (await cli.PostAsJsonAsync($"/sujetos/{cliente.SujetoId}/mandatos", new { Referencia = "MND-1", CuentaId = cuenta, FechaFirma = "2025-01-10" })).EnsureSuccessStatusCode();

        var porTransferencia = await IdAsync(await FacturaAsync(cli, cliente.Id, transferencia.Id));
        var porRecibo = await IdAsync(await FacturaAsync(cli, cliente.Id, recibo.Id));
        var sinIndicar = await IdAsync(await FacturaAsync(cli, cliente.Id, sinMedio.Id));

        var vencimientos = (await cli.GetFromJsonAsync<List<VencimientoRemesableDto>>("/tesoreria/remesas/vencimientos"))!;
        var noDomiciliable = vencimientos.Single(v => v.DocumentoId == porTransferencia);
        noDomiciliable.Domiciliable.Should().BeFalse();
        noDomiciliable.Motivo.Should().Be("se cobra por transferencia (forma de pago «Transferencia 30»), no con recibo domiciliado.");
        vencimientos.Single(v => v.DocumentoId == porRecibo).Domiciliable.Should().BeTrue();
        vencimientos.Single(v => v.DocumentoId == sinIndicar).Domiciliable.Should().BeTrue("una forma sin medio no lo impide");

        var remesa = await cli.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = new[] { porTransferencia, porRecibo } });
        remesa.StatusCode.Should().Be(HttpStatusCode.OK, await remesa.Content.ReadAsStringAsync());
        var cuerpo = await remesa.Content.ReadAsStringAsync();
        cuerpo.Should().Contain("\"numeroAdeudos\":1").And.Contain("se cobra por transferencia");
    }

    [Fact]
    public async Task Cada_pago_sale_solo_en_el_fichero_de_su_medio()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await cli.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = Caixa, IdentificadorAcreedor = "ES97000B12345678" })).EnsureSuccessStatusCode();
        var confirming = await AplazadaAsync(cli, "Confirming 90", "Confirming", 90, uso: "Pagos");
        var transferencia = await AplazadaAsync(cli, "Transferencia 30", "Transferencia");
        var recibo = await AplazadaAsync(cli, "Recibo 30", "Domiciliacion");
        var pagare = await AplazadaAsync(cli, "Pagaré 60", "Pagare", 60, uso: "Pagos");

        var proveedor = await IdAsync(await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Envases del Segura SL", NifFiscal = Ayudas.GenerarNif(), Iban = IbanProveedor }));
        var habitual = await IdAsync(await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Cartonajes Vega SL", NifFiscal = Ayudas.GenerarNif(), Iban = IbanProveedor, FormaPago = "Confirming" }));

        Task<Guid> GastoAsync(Guid prov, string concepto, Guid? forma) =>
            IdAsync(cli.PostAsJsonAsync("/gastos", new { Concepto = concepto, ProveedorId = prov, BaseImponible = 100m, CodigoIva = "IVA21", Fecha = "2026-12-01", FormaPagoId = forma }).Result);

        var gConfirming = await GastoAsync(proveedor, "Cajas", confirming.Id);
        var gTransferencia = await GastoAsync(proveedor, "Film", transferencia.Id);
        var gRecibo = await GastoAsync(proveedor, "Alquiler", recibo.Id);
        var gPagare = await GastoAsync(proveedor, "Palés", pagare.Id);
        var gHabitual = await GastoAsync(habitual, "Cartón", null);

        var lista = (await cli.GetFromJsonAsync<List<PagableDto>>("/tesoreria/pagos/pendientes"))!;
        var c = lista.Single(p => p.GastoId == gConfirming);
        (c.Pagable, c.Confirmable, c.Transferible, c.Medio, c.FormaPago).Should().Be((true, true, false, "Confirming", "Confirming 90"));
        c.MotivoTransferencia.Should().Be("se le paga por confirming (forma de pago «Confirming 90»), no por transferencia.");

        var t = lista.Single(p => p.GastoId == gTransferencia);
        (t.Pagable, t.Transferible, t.Confirmable).Should().Be((true, true, false));
        t.MotivoConfirming.Should().Be("se le paga por transferencia (forma de pago «Transferencia 30»), no por confirming.");

        var r = lista.Single(p => p.GastoId == gRecibo);
        r.Pagable.Should().BeFalse();
        r.Motivo.Should().Be("se paga por recibo domiciliado: lo carga el proveedor en la cuenta, no se le transfiere (forma de pago «Recibo 30»).");
        var pg = lista.Single(x => x.GastoId == gPagare);
        pg.Pagable.Should().BeFalse();
        pg.Motivo.Should().Contain("se paga con pagaré");

        var h = lista.Single(p => p.GastoId == gHabitual);
        (h.Medio, h.Transferible, h.Confirmable).Should().Be(("Confirming", false, true));
        h.MotivoTransferencia.Should().Contain("medio habitual del proveedor");

        var todos = new[] { gConfirming, gTransferencia, gRecibo, gPagare, gHabitual };
        var sepa = (await (await cli.PostAsJsonAsync("/tesoreria/transferencias", new { GastoIds = todos })).Content.ReadFromJsonAsync<FicheroPagoDto>())!;
        (sepa.NumeroPagos, sepa.Total).Should().Be((1, 121m));
        sepa.Omitidos.Should().HaveCount(4).And.Contain(o => o.StartsWith("Cajas") && o.Contains("no por transferencia"));
        var conf = (await (await cli.PostAsJsonAsync("/tesoreria/confirming", new { GastoIds = todos })).Content.ReadFromJsonAsync<FicheroPagoDto>())!;
        conf.Total.Should().Be(242m, "confirming de «Cajas» y del medio habitual de Cartonajes Vega");
        conf.Omitidos.Should().HaveCount(3).And.Contain(o => o.StartsWith("Film") && o.Contains("no por confirming"));
    }

    [Fact]
    public async Task El_cobro_automatico_entra_en_la_caja_con_el_medio_de_la_forma()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tarjeta = await ContadoAsync(cli, "Tarjeta", "Tarjeta", automatico: true, uso: "Cobros");
        var efectivo = await ContadoAsync(cli, "Efectivo", "Efectivo", automatico: true);
        var cliente = await ClienteAsync(cli);

        (await FacturaAsync(cli, cliente, tarjeta.Id, 100m)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await FacturaAsync(cli, cliente, efectivo.Id, 200m)).StatusCode.Should().Be(HttpStatusCode.Created);

        var hoy = DateTime.UtcNow.ToString("yyyy-MM-dd");
        var cierre = (await cli.GetFromJsonAsync<CierreDto>($"/informes/cierre-caja?dia={hoy}"))!;
        cierre.TotalCobrado.Should().Be(363m);
        cierre.CobrosPorMetodo.Should().Contain(m => m.Metodo == "Tarjeta" && m.Importe == 121m)
            .And.Contain(m => m.Metodo == "Efectivo" && m.Importe == 242m);
    }
}
