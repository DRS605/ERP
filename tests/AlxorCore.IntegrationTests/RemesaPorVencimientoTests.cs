using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// B0-15: la remesa de adeudos va por <b>vencimiento</b> (un adeudo por plazo, cargado en su fecha) y queda
/// guardada, de modo que un vencimiento no se puede remesar dos veces. Se puede anular (libera todo),
/// cobrar (registra un cobro por adeudo) y devolver un adeudo (deshace su cobro y libera su plazo).
/// </summary>
public sealed class RemesaPorVencimientoTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public RemesaPorVencimientoTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record FacturaResp(Guid Id, string NumeroCompleto, decimal Total);
    private sealed record RemesaResp(string FicheroXml, string NombreArchivo, int NumeroAdeudos, decimal Total, List<string> Omitidas, Guid RemesaId, int Numero);
    private sealed record FicheroCsbResp(string Fichero, int NumeroRegistros, decimal Total, List<string> Omitidos, Guid? RemesaId, int? RemesaNumero);
    private sealed record LineaResp(Guid Id, int NumeroVencimiento, DateOnly FechaVencimiento, DateOnly FechaCargo, decimal Importe, string IdentificadorAdeudo, string Estado, Guid? MovimientoId, string? MotivoDevolucion);
    private sealed record RemesaDetalle(Guid Id, int Numero, string Formato, string Estado, int NumeroAdeudos, int Devueltos, decimal Total, List<LineaResp>? Lineas);
    private sealed record VencimientoResp(string Tipo, Guid DocumentoId, int Numero, int TotalPlazos, string Referencia, DateOnly FechaVencimiento, decimal Pendiente, bool Domiciliable, string? Motivo, int? RemesaNumero);
    private sealed record MovimientoResp(Guid Id, decimal Importe, string? Metodo);
    private sealed record SaldoResp(decimal Total, decimal Liquidado, decimal Pendiente, List<MovimientoResp> Movimientos);
    private sealed record FicheroResp(string NombreArchivo, string Contenido);

    private static int Contar(string texto, string patron) => Regex.Matches(texto, Regex.Escape(patron)).Count;

    /// <summary>Empresa con datos de cobro, cliente domiciliado y una factura de 363 € a 30/60/90 (3 × 121).</summary>
    private async Task<(HttpClient cli, FacturaResp factura)> FacturaATresPlazosAsync(bool conMandato = true)
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await cli.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = "ES9121000418450200051332", IdentificadorAcreedor = "ES97000B12345678" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var forma = (await (await cli.PostAsJsonAsync("/formas-pago", new
        {
            Nombre = "Recibo 30/60/90", GeneraVencimiento = true, DiasVencimiento = 30, RegistrarPagoAutomatico = false, NumeroPlazos = 3, DiasEntrePlazos = 30,
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var cliente = (await (await cli.PostAsJsonAsync("/clientes", conMandato
            ? new { Nombre = "Almacenes Turia SL", NifFiscal = "B12345674", Iban = "ES7620770024003102575766", MandatoReferencia = "MND-77", MandatoFecha = "2025-01-10" }
            : new { Nombre = "Almacenes Turia SL", NifFiscal = "B12345674", Iban = (string?)null, MandatoReferencia = (string?)null, MandatoFecha = (string?)null }))
            .Content.ReadFromJsonAsync<IdResp>())!.Id;
        var r = await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente,
            FormaPagoId = forma,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 300m, CodigoIva = "IVA21" } },
        });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (cli, (await r.Content.ReadFromJsonAsync<FacturaResp>())!);
    }

    private static async Task<RemesaResp> RemesarAsync(HttpClient cli, object cuerpo)
    {
        var r = await cli.PostAsJsonAsync("/tesoreria/remesa", cuerpo);
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<RemesaResp>())!;
    }

    private static async Task<RemesaDetalle> DetalleAsync(HttpClient cli, Guid id) =>
        (await cli.GetFromJsonAsync<RemesaDetalle>($"/tesoreria/remesas/{id}"))!;

    private static async Task<SaldoResp> SaldoAsync(HttpClient cli, Guid facturaId) =>
        (await cli.GetFromJsonAsync<SaldoResp>($"/facturas/{facturaId}/saldo"))!;

    [Fact]
    public async Task Una_factura_a_tres_plazos_da_un_adeudo_por_plazo_cada_uno_cargado_en_su_fecha()
    {
        var (cli, factura) = await FacturaATresPlazosAsync();

        var remesa = await RemesarAsync(cli, new { FacturaIds = new[] { factura.Id } });

        remesa.Numero.Should().Be(1);
        remesa.NumeroAdeudos.Should().Be(3);
        remesa.Total.Should().Be(363m);
        Contar(remesa.FicheroXml, "<DrctDbtTxInf>").Should().Be(3);
        Contar(remesa.FicheroXml, "<PmtInf>").Should().Be(3, "cada plazo vence en una fecha distinta");
        Contar(remesa.FicheroXml, "<InstdAmt Ccy=\"EUR\">121.00</InstdAmt>").Should().Be(3);
        remesa.FicheroXml.Should().Contain($"<EndToEndId>{factura.NumeroCompleto}-1</EndToEndId>")
            .And.Contain($"<EndToEndId>{factura.NumeroCompleto}-3</EndToEndId>")
            .And.Contain("<NbOfTxs>3</NbOfTxs>").And.Contain("<CtrlSum>363.00</CtrlSum>");

        var detalle = await DetalleAsync(cli, remesa.RemesaId);
        detalle.Estado.Should().Be("Generada");
        detalle.Lineas!.Select(l => l.NumeroVencimiento).Should().Equal(1, 2, 3);
        detalle.Lineas.Should().OnlyContain(l => l.FechaCargo == l.FechaVencimiento && l.Importe == 121m && l.Estado == "Incluida");
        foreach (var l in detalle.Lineas)
        {
            remesa.FicheroXml.Should().Contain($"<ReqdColltnDt>{l.FechaCargo:yyyy-MM-dd}</ReqdColltnDt>");
        }

        var lista = (await cli.GetFromJsonAsync<List<RemesaDetalle>>("/tesoreria/remesas"))!;
        lista.Should().ContainSingle().Which.NumeroAdeudos.Should().Be(3);
        var fichero = (await cli.GetFromJsonAsync<FicheroResp>($"/tesoreria/remesas/{remesa.RemesaId}/fichero"))!;
        fichero.Contenido.Should().Be(remesa.FicheroXml);
        fichero.NombreArchivo.Should().Be(remesa.NombreArchivo);
    }

    [Fact]
    public async Task Un_vencimiento_ya_remesado_no_se_vuelve_a_remesar_ni_por_SEPA_ni_por_Cuaderno_19()
    {
        var (cli, factura) = await FacturaATresPlazosAsync();
        var primera = await RemesarAsync(cli, new { FacturaIds = new[] { factura.Id, factura.Id } });
        primera.NumeroAdeudos.Should().Be(3, "la factura repetida en la petición no duplica adeudos");

        var otra = await cli.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = new[] { factura.Id } });
        otra.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await otra.Content.ReadAsStringAsync()).Should().Contain("ya está en la remesa nº 1");

        var c19 = await cli.PostAsJsonAsync("/tesoreria/cuaderno19", new { FacturaIds = new[] { factura.Id } });
        c19.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        var vencimientos = (await cli.GetFromJsonAsync<List<VencimientoResp>>("/tesoreria/remesas/vencimientos"))!
            .Where(v => v.DocumentoId == factura.Id).ToList();
        vencimientos.Should().HaveCount(3).And.OnlyContain(v => v.RemesaNumero == 1);
    }

    [Fact]
    public async Task Se_puede_remesar_un_plazo_suelto_y_despues_el_resto()
    {
        var (cli, factura) = await FacturaATresPlazosAsync();

        var segundo = await RemesarAsync(cli, new { Vencimientos = new[] { new { Tipo = "Factura", DocumentoId = factura.Id, Numero = 2 } } });
        segundo.NumeroAdeudos.Should().Be(1);
        segundo.Total.Should().Be(121m);
        segundo.FicheroXml.Should().Contain($"<EndToEndId>{factura.NumeroCompleto}-2</EndToEndId>");

        var resto = await RemesarAsync(cli, new { FacturaIds = new[] { factura.Id } });
        resto.Numero.Should().Be(2);
        resto.NumeroAdeudos.Should().Be(2);
        resto.Total.Should().Be(242m);
        resto.Omitidas.Should().ContainSingle(o => o.Contains("plazo 2/3") && o.Contains("remesa nº 1"));
    }

    [Fact]
    public async Task Con_fecha_de_corte_solo_entran_los_plazos_que_vencen_antes()
    {
        var (cli, factura) = await FacturaATresPlazosAsync();
        var plazos = (await cli.GetFromJsonAsync<List<VencimientoResp>>("/tesoreria/remesas/vencimientos"))!
            .Where(v => v.DocumentoId == factura.Id).OrderBy(v => v.Numero).ToList();
        plazos.Should().HaveCount(3).And.OnlyContain(v => v.Domiciliable && v.Pendiente == 121m && v.TotalPlazos == 3);

        var remesa = await RemesarAsync(cli, new { FacturaIds = new[] { factura.Id }, VencimientoHasta = plazos[0].FechaVencimiento });

        remesa.NumeroAdeudos.Should().Be(1);
        remesa.Omitidas.Should().HaveCount(2).And.OnlyContain(o => o.Contains("después del corte"));
        var hasta = (await cli.GetFromJsonAsync<List<VencimientoResp>>($"/tesoreria/remesas/vencimientos?hasta={plazos[1].FechaVencimiento:yyyy-MM-dd}"))!
            .Where(v => v.DocumentoId == factura.Id).ToList();
        hasta.Select(v => (v.Numero, v.RemesaNumero)).Should().Equal((1, (int?)1), (2, null));
    }

    [Fact]
    public async Task Anular_la_remesa_libera_sus_vencimientos()
    {
        var (cli, factura) = await FacturaATresPlazosAsync();
        var remesa = await RemesarAsync(cli, new { FacturaIds = new[] { factura.Id } });

        var anular = await cli.PostAsJsonAsync($"/tesoreria/remesas/{remesa.RemesaId}/anular", new { Motivo = "El banco rechazó el fichero" });
        anular.StatusCode.Should().Be(HttpStatusCode.OK, await anular.Content.ReadAsStringAsync());
        var anulada = await DetalleAsync(cli, remesa.RemesaId);
        anulada.Estado.Should().Be("Anulada");
        anulada.Lineas!.Should().OnlyContain(l => l.Estado == "Anulada");
        (await cli.PostAsJsonAsync($"/tesoreria/remesas/{remesa.RemesaId}/anular", new { })).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var otra = await RemesarAsync(cli, new { FacturaIds = new[] { factura.Id } });
        otra.Numero.Should().Be(2);
        otra.NumeroAdeudos.Should().Be(3);
    }

    [Fact]
    public async Task Cobrar_la_remesa_registra_un_cobro_por_adeudo_y_devolver_uno_libera_su_plazo()
    {
        var (cli, factura) = await FacturaATresPlazosAsync();
        var remesa = await RemesarAsync(cli, new { FacturaIds = new[] { factura.Id } });

        var cobrar = await cli.PostAsJsonAsync($"/tesoreria/remesas/{remesa.RemesaId}/cobrar", new { });
        cobrar.StatusCode.Should().Be(HttpStatusCode.OK, await cobrar.Content.ReadAsStringAsync());
        var cobrada = (await cobrar.Content.ReadFromJsonAsync<RemesaDetalle>())!;
        cobrada.Estado.Should().Be("Cobrada");
        cobrada.Lineas!.Should().OnlyContain(l => l.MovimientoId != null);

        var saldo = await SaldoAsync(cli, factura.Id);
        saldo.Pendiente.Should().Be(0m);
        saldo.Movimientos.Should().HaveCount(3).And.OnlyContain(m => m.Metodo == "Remesa nº 1" && m.Importe == 121m);
        (await cli.PostAsJsonAsync($"/tesoreria/remesas/{remesa.RemesaId}/anular", new { })).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // El cobro de un adeudo remesado no se borra a mano: se devuelve el adeudo.
        var segundo = cobrada.Lineas!.Single(l => l.NumeroVencimiento == 2);
        var borrar = await cli.DeleteAsync($"/tesoreria/movimientos/{segundo.MovimientoId}");
        borrar.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await borrar.Content.ReadAsStringAsync()).Should().Contain("remesa de adeudos nº 1");

        var devolver = await cli.PostAsJsonAsync($"/tesoreria/remesas/{remesa.RemesaId}/lineas/{segundo.Id}/devolver", new { Motivo = "AM04 · saldo insuficiente" });
        devolver.StatusCode.Should().Be(HttpStatusCode.OK, await devolver.Content.ReadAsStringAsync());
        var tras = (await devolver.Content.ReadFromJsonAsync<RemesaDetalle>())!;
        tras.Lineas!.Single(l => l.Id == segundo.Id).Estado.Should().Be("Devuelta");
        tras.Lineas!.Single(l => l.Id == segundo.Id).MotivoDevolucion.Should().Be("AM04 · saldo insuficiente");
        tras.Devueltos.Should().Be(1);
        tras.Total.Should().Be(242m);
        (await SaldoAsync(cli, factura.Id)).Pendiente.Should().Be(121m);

        // Solo el plazo devuelto vuelve a la cartera remesable, y entra en una remesa nueva.
        var libres = (await cli.GetFromJsonAsync<List<VencimientoResp>>("/tesoreria/remesas/vencimientos"))!.Where(v => v.DocumentoId == factura.Id).ToList();
        libres.Should().ContainSingle().Which.Should().Match<VencimientoResp>(v => v.Numero == 2 && v.Pendiente == 121m && v.RemesaNumero == null);
        var nueva = await RemesarAsync(cli, new { FacturaIds = new[] { factura.Id } });
        nueva.NumeroAdeudos.Should().Be(1);
        nueva.FicheroXml.Should().Contain($"<EndToEndId>{factura.NumeroCompleto}-2</EndToEndId>");
    }

    [Fact]
    public async Task Lo_que_va_en_una_remesa_no_se_cobra_tambien_a_mano()
    {
        var (cli, factura) = await FacturaATresPlazosAsync();
        var remesa = await RemesarAsync(cli, new { FacturaIds = new[] { factura.Id } });
        var aMano = await cli.PostAsJsonAsync("/cobros", new { FacturaId = factura.Id, Importe = 121m });
        aMano.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await aMano.Content.ReadAsStringAsync()).Should().Contain("movimiento.en_remesa").And.Contain("remesa nº 1");
        (await SaldoAsync(cli, factura.Id)).Liquidado.Should().Be(0m);

        // Lo que se quita de la remesa sí: el banco ya no lo carga.
        var adeudos = (await cli.GetFromJsonAsync<RemesaDetalle>($"/tesoreria/remesas/{remesa.RemesaId}"))!.Lineas!;
        (await cli.PostAsJsonAsync($"/tesoreria/remesas/{remesa.RemesaId}/quitar", new { Adeudos = new[] { adeudos[0].Id } })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await cli.PostAsJsonAsync("/cobros", new { FacturaId = factura.Id, Importe = 121.01m })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await cli.PostAsJsonAsync("/cobros", new { FacturaId = factura.Id, Importe = 121m })).IsSuccessStatusCode.Should().BeTrue();
        (await cli.PostAsJsonAsync($"/tesoreria/remesas/{remesa.RemesaId}/cobrar", new { Fecha = Ayudas.Hoy })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await SaldoAsync(cli, factura.Id)).Pendiente.Should().Be(0m);
    }

    [Fact]
    public async Task Una_factura_en_una_remesa_sin_cobrar_no_se_anula_hasta_anular_la_remesa()
    {
        var (cli, factura) = await FacturaATresPlazosAsync();
        var remesa = await RemesarAsync(cli, new { FacturaIds = new[] { factura.Id } });

        var anularFactura = await cli.PostAsJsonAsync($"/facturas/{factura.Id}/anular", new { Motivo = "Error" });
        anularFactura.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await anularFactura.Content.ReadAsStringAsync()).Should().Contain("cobro en curso con la remesa nº 1");

        (await cli.PostAsJsonAsync($"/tesoreria/remesas/{remesa.RemesaId}/anular", new { })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await cli.PostAsJsonAsync($"/facturas/{factura.Id}/anular", new { Motivo = "Error" })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task La_cartera_remesable_dice_por_que_un_cliente_no_se_puede_domiciliar()
    {
        var (cli, factura) = await FacturaATresPlazosAsync(conMandato: false);

        var plazos = (await cli.GetFromJsonAsync<List<VencimientoResp>>("/tesoreria/remesas/vencimientos"))!.Where(v => v.DocumentoId == factura.Id).ToList();

        plazos.Should().HaveCount(3).And.OnlyContain(v => !v.Domiciliable && v.Motivo!.Contains("mandato"));
        var r = await cli.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = new[] { factura.Id } });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task El_Cuaderno_19_queda_guardado_como_remesa_con_un_bloque_por_fecha_de_cargo()
    {
        var (cli, factura) = await FacturaATresPlazosAsync();

        var r = await cli.PostAsJsonAsync("/tesoreria/cuaderno19", new { FacturaIds = new[] { factura.Id } });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var c19 = (await r.Content.ReadFromJsonAsync<FicheroCsbResp>())!;

        c19.NumeroRegistros.Should().Be(3);
        c19.RemesaNumero.Should().Be(1);
        var lineas = c19.Fichero.Split("\r\n", StringSplitOptions.RemoveEmptyEntries);
        lineas.Should().OnlyContain(l => l.Length == 162);
        lineas.Count(l => l.StartsWith("5170", StringComparison.Ordinal)).Should().Be(3);
        lineas.Count(l => l.StartsWith("5670", StringComparison.Ordinal)).Should().Be(3);
        lineas.Count(l => l.StartsWith("5870", StringComparison.Ordinal)).Should().Be(3);
        lineas[^1].Should().StartWith("5980");
        (await DetalleAsync(cli, c19.RemesaId!.Value)).Formato.Should().Be("Cuaderno19");
    }
}
