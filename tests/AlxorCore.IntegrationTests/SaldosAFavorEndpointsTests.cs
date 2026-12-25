using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>V3b: lo que un cliente tiene a favor en una factura se le devuelve o se le descuenta de otra.</summary>
public class SaldosAFavorEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public SaldosAFavorEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, decimal Total);
    private sealed record PlazoDto(decimal Importe, decimal Pendiente);
    private sealed record ConDto(Guid Id, string NumeroCompleto);
    private sealed record HechoDto(Guid Id, decimal Importe, string? Metodo, decimal? ImporteDivisa, decimal DiferenciaCambio, ConDto? CompensadaCon);
    private sealed record CobroDto(decimal Cobrado, decimal Pendiente, decimal? PendienteDivisa, string Situacion, List<PlazoDto> Vencimientos, List<HechoDto> Cobros);
    private sealed record EnListaDto(string NumeroCompleto, string Situacion, decimal Pendiente, decimal? PendienteDivisa, DateOnly? ProximoVencimiento);
    private sealed record ListaDto(List<EnListaDto> Facturas);
    private sealed record AFavorDto(string NumeroCompleto, string ClienteNombre, decimal Importe, string Divisa, decimal? ImporteDivisa);
    private sealed record CarteraDto(decimal TotalPendiente, decimal TotalAFavor, List<AFavorDto> AFavor);
    private sealed record AgingDto(decimal TotalPendiente, decimal AFavor);
    private sealed record PeriodoDto(decimal PendienteCobro);
    private sealed record CierreDto(decimal TotalCobrado);
    private sealed record TramoDto(decimal Entradas, decimal Salidas);
    private sealed record ProyeccionDto(decimal SaldoInicial, decimal VencidoSalidas, List<TramoDto> Tramos);
    private sealed record CompensableDto(Guid Id, string NumeroCompleto, DateOnly? Vencimiento, decimal Total, decimal Saldo);
    private sealed record CompensablesDto(bool AFavor, decimal Saldo, string Divisa, List<CompensableDto> Facturas);
    private sealed record AccesoDto(string Token);
    private sealed record FacturaPortalDto(string Estado, decimal Pendiente);
    private sealed record PortalDto(decimal TotalPendiente, List<FacturaPortalDto> Facturas);
    private sealed record DiferenciaDto(string Factura, decimal ImporteDivisa, decimal Saldado, decimal EnBanco, decimal Diferencia, string Cuenta);
    private sealed record DiferenciasDto(List<DiferenciaDto> Movimientos, decimal Neto);
    private sealed record SugerenciaDto(string Tipo, Guid DocumentoId, decimal Pendiente);
    private sealed record ApunteDto(decimal Importe, SugerenciaDto? Sugerencia);
    private sealed record ConciliacionDto(List<ApunteDto> Apuntes);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task BienAsync(HttpResponseMessage r) => r.StatusCode.Should().Be(HttpStatusCode.NoContent, await r.Content.ReadAsStringAsync());

    private static async Task ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        var texto = await r.Content.ReadAsStringAsync();
        r.StatusCode.Should().Be(estado, texto);
        texto.Should().Contain(codigo);
    }

    private static void Igual<T>(T real, T esperado, string porque = "") => real.Should().Be(esperado, porque);

    private static async Task<Guid> ClienteAsync(HttpClient c, string nombre = "Frutas Marín", string? divisa = null) =>
        (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/clientes", new
        {
            Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Divisa = divisa, Calle = "Mayor 1", CodigoPostal = "46001", Poblacion = "Valencia", Provincia = "Valencia", Pais = "ES",
        }))).Id;

    private static object[] Lineas(decimal precio) => [new { Descripcion = "Naranja", Cantidad = 1m, PrecioUnitario = precio, CodigoIva = "IVA21" }];

    /// <summary>Una factura de ese precio más el 21 %, que vence dentro de un mes.</summary>
    private static async Task<FacturaDto> FacturarAsync(HttpClient c, Guid cliente, decimal precio, decimal? cambio = null) =>
        await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente, Cambio = cambio, Lineas = Lineas(precio), Vencimientos = new[] { new { Fecha = Ayudas.Hoy.AddDays(30), Importe = Math.Round(precio * 1.21m, 2) } },
        }));

    /// <summary>Una factura cobrada entera que luego se rectifica por menos: el cliente tiene a favor lo que ha pagado de más.</summary>
    private static async Task<FacturaDto> AFavorAsync(HttpClient c, Guid cliente, decimal cobrada, decimal vale, decimal? cambio = null)
    {
        var original = await FacturarAsync(c, cliente, cobrada, cambio);
        await LeerAsync<object>(await c.PostAsJsonAsync("/cobros", new { FacturaId = original.Id, Importe = original.Total, Metodo = "Transferencia" }));
        return await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/facturas/{original.Id}/rectificar", new { Motivo = "Devuelve parte", Lineas = Lineas(vale) }));
    }

    private static async Task<CobroDto> CobroAsync(HttpClient c, Guid factura) => (await c.GetFromJsonAsync<CobroDto>($"/facturas/{factura}/cobro"))!;

    private static async Task<CompensablesDto> CompensablesAsync(HttpClient c, Guid factura) => (await c.GetFromJsonAsync<CompensablesDto>($"/facturas/{factura}/compensables"))!;

    private static Task<HttpResponseMessage> CompensarAsync(HttpClient c, Guid factura, params (Guid Id, decimal Importe)[] con) =>
        c.PostAsJsonAsync($"/facturas/{factura}/compensar", new { Facturas = con.Select(x => new { FacturaId = x.Id, x.Importe }) });

    private static async Task<decimal> CajaAsync(HttpClient c) => (await c.GetFromJsonAsync<CierreDto>($"/informes/cierre-caja?dia={Ayudas.Hoy:yyyy-MM-dd}"))!.TotalCobrado;

    [Fact]
    public async Task Lo_que_se_ha_cobrado_de_mas_se_ve_como_saldo_a_favor_y_se_devuelve()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var factura = await AFavorAsync(c, cliente, 100m, 60m);
        factura.Total.Should().Be(72.6m);

        // En la ficha, en la lista, en la cartera, en la previsión y en el portal.
        var cobro = await CobroAsync(c, factura.Id);
        Igual((cobro.Cobrado, cobro.Pendiente, cobro.Situacion), (121m, -48.4m, "AFavor"));
        cobro.Vencimientos.Single().Pendiente.Should().Be(-48.4m);
        var enLista = (await c.GetFromJsonAsync<ListaDto>("/facturas/lista?situacion=AFavor"))!.Facturas.Single();
        enLista.Should().Be(new EnListaDto(factura.NumeroCompleto, "AFavor", -48.4m, null, null));
        (await c.GetFromJsonAsync<ListaDto>("/facturas/lista?situacion=Cobrada"))!.Facturas.Should().BeEmpty();
        var cartera = (await c.GetFromJsonAsync<CarteraDto>("/informes/cartera-vencimientos"))!;
        Igual((cartera.TotalPendiente, cartera.TotalAFavor), (0m, 48.4m));
        cartera.AFavor.Single().Should().Be(new AFavorDto(factura.NumeroCompleto, "Frutas Marín", 48.4m, "EUR", null));
        (await c.GetFromJsonAsync<AgingDto>("/informes/aging-cartera"))!.Should().Be(new AgingDto(0m, 48.4m));
        var proyeccion = (await c.GetFromJsonAsync<ProyeccionDto>("/tesoreria/proyeccion"))!;
        Igual((proyeccion.SaldoInicial, proyeccion.VencidoSalidas + proyeccion.Tramos.Sum(t => t.Salidas)), (121m, 48.4m), "habrá que devolvérselo");
        var portal = _fabrica.CreateClient();
        portal.DefaultRequestHeaders.Authorization = new("Bearer", (await LeerAsync<AccesoDto>(await c.PostAsJsonAsync($"/clientes/{cliente}/portal/acceso", new { DiasValidez = 30 }))).Token);
        var suyo = (await portal.GetFromJsonAsync<PortalDto>("/portal/resumen"))!;
        suyo.TotalPendiente.Should().Be(-48.4m);
        suyo.Facturas.Should().BeEquivalentTo([new FacturaPortalDto("Rectificada", 0m), new FacturaPortalDto("Emitida", -48.4m)]);

        // Ni más de lo que tiene, ni nada, ni en otra moneda.
        Task<HttpResponseMessage> Devolver(decimal importe, decimal? enDivisa = null) => c.PostAsJsonAsync($"/facturas/{factura.Id}/devolver", new { Importe = importe, ImporteDivisa = enDivisa, Metodo = "Efectivo" });
        await ProblemaAsync(await Devolver(48.41m), HttpStatusCode.Conflict, "movimiento.devolucion_excesiva");
        await ProblemaAsync(await Devolver(0m), HttpStatusCode.BadRequest, "movimiento.importe_invalido");
        await ProblemaAsync(await Devolver(10m, 12m), HttpStatusCode.BadRequest, "movimiento.no_divisa");

        await BienAsync(await Devolver(20m));
        (await CobroAsync(c, factura.Id)).Pendiente.Should().Be(-28.4m);
        await BienAsync(await Devolver(28.4m));
        cobro = await CobroAsync(c, factura.Id);
        Igual((cobro.Cobrado, cobro.Pendiente, cobro.Situacion), (72.6m, 0m, "Cobrada"));
        cobro.Cobros.Select(x => (x.Importe, x.Metodo)).Should().BeEquivalentTo([(121m, "Transferencia"), (-20m, "Efectivo"), (-28.4m, "Efectivo")]);
        (await CajaAsync(c)).Should().Be(72.6m, "de la caja ha salido lo devuelto");
        await ProblemaAsync(await Devolver(1m), HttpStatusCode.Conflict, "factura.sin_saldo_a_favor");

        // Al deshacerla vuelve a tenerlo a favor.
        await BienAsync(await c.DeleteAsync($"/tesoreria/movimientos/{cobro.Cobros.Single(x => x.Importe == -20m).Id}"));
        (await CobroAsync(c, factura.Id)).Pendiente.Should().Be(-20m);
    }

    [Fact]
    public async Task Lo_que_tiene_a_favor_se_descuenta_de_otras_facturas_sin_mover_dinero()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var aFavor = await AFavorAsync(c, cliente, 100m, 50m); // 60,50 a favor.
        var una = await FacturarAsync(c, cliente, 30m); // 36,30
        var otra = await FacturarAsync(c, cliente, 40m); // 48,40
        var ajena = await FacturarAsync(c, await ClienteAsync(c, "Otro cliente"), 40m);
        var caja = await CajaAsync(c);

        var con = await CompensablesAsync(c, aFavor.Id);
        Igual((con.AFavor, con.Saldo, con.Divisa), (true, 60.5m, "EUR"));
        con.Facturas.Select(f => (f.NumeroCompleto, f.Saldo, f.Vencimiento)).Should().Equal(
            (una.NumeroCompleto, 36.3m, Ayudas.Hoy.AddDays(30)), (otra.NumeroCompleto, 48.4m, Ayudas.Hoy.AddDays(30)));
        var alReves = await CompensablesAsync(c, una.Id);
        alReves.AFavor.Should().BeFalse();
        alReves.Facturas.Single().Should().Match<CompensableDto>(f => f.Id == aFavor.Id && f.Saldo == 60.5m && f.Vencimiento == null);

        await ProblemaAsync(await CompensarAsync(c, aFavor.Id), HttpStatusCode.BadRequest, "compensacion.sin_facturas");
        await ProblemaAsync(await CompensarAsync(c, aFavor.Id, (una.Id, -1m)), HttpStatusCode.BadRequest, "compensacion.no_valida");
        await ProblemaAsync(await CompensarAsync(c, aFavor.Id, (una.Id, 1m), (una.Id, 1m)), HttpStatusCode.BadRequest, "compensacion.no_valida");
        await ProblemaAsync(await CompensarAsync(c, aFavor.Id, (aFavor.Id, 1m)), HttpStatusCode.BadRequest, "compensacion.no_valida");
        await ProblemaAsync(await CompensarAsync(c, aFavor.Id, (una.Id, 36.31m)), HttpStatusCode.Conflict, "compensacion.excesiva");
        await ProblemaAsync(await CompensarAsync(c, aFavor.Id, (una.Id, 36.3m), (otra.Id, 24.21m)), HttpStatusCode.Conflict, "compensacion.excesiva");
        await ProblemaAsync(await CompensarAsync(c, aFavor.Id, (ajena.Id, 10m)), HttpStatusCode.Conflict, "compensacion.otro_cliente");
        await ProblemaAsync(await CompensarAsync(c, una.Id, (otra.Id, 10m)), HttpStatusCode.Conflict, "factura.sin_saldo_a_favor");
        (await CobroAsync(c, una.Id)).Cobros.Should().BeEmpty("si una no se puede, no se hace ninguna");

        // Desde la que tiene a favor, dos a la vez.
        await BienAsync(await CompensarAsync(c, aFavor.Id, (una.Id, 36.3m), (otra.Id, 24.2m)));
        var suya = await CobroAsync(c, aFavor.Id);
        Igual((suya.Pendiente, suya.Situacion), (0m, "Cobrada"));
        suya.Cobros.Where(x => x.CompensadaCon is not null).Select(x => (x.Importe, x.Metodo, x.CompensadaCon!.NumeroCompleto)).Should()
            .BeEquivalentTo([(-36.3m, "Compensación", una.NumeroCompleto), (-24.2m, "Compensación", otra.NumeroCompleto)]);
        var pagada = await CobroAsync(c, una.Id);
        Igual((pagada.Pendiente, pagada.Situacion, pagada.Cobros.Single().CompensadaCon!.NumeroCompleto), (0m, "Cobrada", aFavor.NumeroCompleto));
        (await CobroAsync(c, otra.Id)).Pendiente.Should().Be(24.2m);
        (await CajaAsync(c)).Should().Be(caja, "no ha entrado ni salido nada");
        (await c.GetFromJsonAsync<ProyeccionDto>("/tesoreria/proyeccion"))!.SaldoInicial.Should().Be(caja);
        await ProblemaAsync(await CompensarAsync(c, aFavor.Id, (otra.Id, 1m)), HttpStatusCode.Conflict, "factura.sin_saldo_a_favor");

        // No se puede anular la que tiene algo compensado; al deshacerlo, vuelve en las dos.
        await ProblemaAsync(await c.PostAsJsonAsync($"/facturas/{una.Id}/anular", new { Motivo = "Error" }), HttpStatusCode.Conflict, "factura.con_cobros");
        await BienAsync(await c.DeleteAsync($"/tesoreria/movimientos/{pagada.Cobros.Single().Id}"));
        (await CobroAsync(c, una.Id)).Pendiente.Should().Be(36.3m);
        (await CobroAsync(c, aFavor.Id)).Pendiente.Should().Be(-36.3m);

        // Y desde la que está por pagar.
        await BienAsync(await CompensarAsync(c, una.Id, (aFavor.Id, 6.3m)));
        (await CobroAsync(c, una.Id)).Pendiente.Should().Be(30m);
        (await CobroAsync(c, aFavor.Id)).Pendiente.Should().Be(-30m);

        // La factura que se rectifica después se lleva lo que se le había descontado.
        var nueva = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/facturas/{una.Id}/rectificar", new { Motivo = "Precio", Lineas = Lineas(20m) }));
        (await CobroAsync(c, nueva.Id)).Cobros.Single().CompensadaCon!.NumeroCompleto.Should().Be(aFavor.NumeroCompleto);
        (await CobroAsync(c, aFavor.Id)).Cobros.Should().Contain(x => x.CompensadaCon != null && x.CompensadaCon.NumeroCompleto == nueva.NumeroCompleto);
    }

    [Fact]
    public async Task En_dolares_se_salda_en_dolares_y_la_diferencia_de_cambio_queda_en_la_que_esta_a_favor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PostAsJsonAsync("/tipos-cambio", new { Divisa = "USD", Fecha = Ayudas.Hoy, PorEuro = 1.25m })).IsSuccessStatusCode.Should().BeTrue();
        var cliente = await ClienteAsync(c, "Kansas Produce", "USD");
        var aFavor = await AFavorAsync(c, cliente, 100m, 50m, 1.25m); // 121 y 60,50 dólares a 1,25: 48,40 € a favor.
        var otra = await FacturarAsync(c, cliente, 50m, 1.1m); // 60,50 dólares a 1,10: 55 €.
        (await CobroAsync(c, aFavor.Id)).Should().Match<CobroDto>(x => x.Pendiente == -48.4m && x.PendienteDivisa == -60.5m);
        var enLista = (await c.GetFromJsonAsync<ListaDto>("/facturas/lista?situacion=AFavor"))!.Facturas.Single();
        Igual((enLista.Pendiente, enLista.PendienteDivisa), (-48.4m, -60.5m));
        (await c.GetFromJsonAsync<CarteraDto>("/informes/cartera-vencimientos"))!.AFavor.Single().Should().Be(new AFavorDto(aFavor.NumeroCompleto, "Kansas Produce", 48.4m, "USD", 60.5m));

        // Se devuelven 10,50 dólares, que al cambio de hoy son 8,40 €; al banco le han costado 9.
        await ProblemaAsync(await c.PostAsJsonAsync($"/facturas/{aFavor.Id}/devolver", new { Importe = 9m }), HttpStatusCode.BadRequest, "movimiento.importe_invalido");
        await BienAsync(await c.PostAsJsonAsync($"/facturas/{aFavor.Id}/devolver", new { Importe = 9m, ImporteDivisa = 10.5m }));
        var devuelto = (await CobroAsync(c, aFavor.Id)).Cobros.Single(x => x.Importe < 0m);
        Igual((devuelto.Importe, devuelto.ImporteDivisa, devuelto.DiferenciaCambio), (-8.4m, -10.5m, -0.6m));

        // Los 50 que le quedan pagan 50 de la otra: valían 40 € en una y 45,45 € en la otra.
        await BienAsync(await CompensarAsync(c, otra.Id, (aFavor.Id, 50m)));
        Igual(((await CobroAsync(c, aFavor.Id)).Pendiente, (await CobroAsync(c, otra.Id)).PendienteDivisa), (0m, 10.5m));
        var diferencias = (await c.GetFromJsonAsync<DiferenciasDto>("/tesoreria/diferencias-cambio"))!;
        diferencias.Movimientos.Should().BeEquivalentTo(new[]
        {
            new DiferenciaDto(aFavor.NumeroCompleto, -10.5m, -8.4m, -9m, -0.6m, "668"),
            new DiferenciaDto(aFavor.NumeroCompleto, -50m, -40m, -45.45m, -5.45m, "668"),
        });

        // Con una en euros no se puede.
        var enEuros = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Divisa = "EUR", Lineas = Lineas(10m) }));
        var mas = await AFavorAsync(c, cliente, 20m, 10m, 1.25m);
        await ProblemaAsync(await CompensarAsync(c, mas.Id, (enEuros.Id, 1m)), HttpStatusCode.Conflict, "compensacion.otra_divisa");
        (await CompensablesAsync(c, mas.Id)).Facturas.Select(f => f.Id).Should().Equal(otra.Id);
    }

    [Fact]
    public async Task El_banco_propone_la_devolucion_y_dos_a_la_vez_no_devuelven_mas_de_lo_que_hay()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var factura = await AFavorAsync(c, await ClienteAsync(c), 100m, 60m);

        var extracto = string.Join("\n",
            "11" + "2100" + "0418" + "0200051332" + "260101" + "260131" + "2" + "00000000100000" + "978" + "3" + "EMPRESA".PadRight(26) + "   ",
            "22" + "    " + "0418" + "260115" + "260115" + "12" + "345" + "1" + "00000000004840" + "0000000000" + "".PadRight(12) + "ABONO CLIENTE".PadRight(16),
            "33" + "2100" + "0418" + "0200051332" + "00001" + "00000000004840" + "00000" + "00000000000000" + "2" + "00000000095160" + "978" + "    ");
        var conciliado = await LeerAsync<ConciliacionDto>(await c.PostAsJsonAsync("/tesoreria/conciliacion", new { Contenido = extracto }));
        conciliado.Apuntes.Single().Sugerencia.Should().Be(new SugerenciaDto("Devolucion", factura.Id, 48.4m));

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => c.PostAsJsonAsync($"/facturas/{factura.Id}/devolver", new { Importe = 48.4m })));
        respuestas.Count(r => r.StatusCode == HttpStatusCode.NoContent).Should().Be(1);
        respuestas.Where(r => r.StatusCode != HttpStatusCode.NoContent).Should().OnlyContain(r => r.StatusCode == HttpStatusCode.Conflict);
        (await CobroAsync(c, factura.Id)).Pendiente.Should().Be(0m);
    }

    [Fact]
    public async Task Lo_que_ya_va_en_una_remesa_no_se_descuenta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = "ES9121000418450200051332", IdentificadorAcreedor = "ES97000B12345678" })).IsSuccessStatusCode.Should().BeTrue();
        var cliente = (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/clientes", new
        {
            Nombre = "Domiciliado SL", NifFiscal = Ayudas.GenerarNif(), Iban = "ES7620770024003102575766", MandatoReferencia = "MND-1", MandatoFecha = "2025-01-10",
            Calle = "Mayor 1", CodigoPostal = "46001", Poblacion = "Valencia", Provincia = "Valencia", Pais = "ES",
        }))).Id;
        var aFavor = await AFavorAsync(c, cliente, 100m, 50m);
        var remesada = await FacturarAsync(c, cliente, 30m);
        (await CompensablesAsync(c, aFavor.Id)).Facturas.Should().ContainSingle();
        var remesa = await c.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = new[] { remesada.Id } });
        remesa.IsSuccessStatusCode.Should().BeTrue(await remesa.Content.ReadAsStringAsync());

        (await CompensablesAsync(c, aFavor.Id)).Facturas.Should().BeEmpty();
        await ProblemaAsync(await CompensarAsync(c, aFavor.Id, (remesada.Id, 10m)), HttpStatusCode.Conflict, "factura.en_remesa");
    }

    [Fact]
    public async Task Dos_compensaciones_cruzadas_no_se_bloquean_y_la_factura_anulada_no_se_compensa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var aFavor = await AFavorAsync(c, cliente, 100m, 50m);
        var una = await FacturarAsync(c, cliente, 30m);

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => i % 2 == 0 ? CompensarAsync(c, aFavor.Id, (una.Id, 30m)) : CompensarAsync(c, una.Id, (aFavor.Id, 30m))));
        respuestas.Count(r => r.StatusCode == HttpStatusCode.NoContent).Should().Be(1, "de las dos solo quedan 6,30 por descontar");
        (await CobroAsync(c, una.Id)).Pendiente.Should().Be(6.3m);
        (await CobroAsync(c, aFavor.Id)).Pendiente.Should().Be(-30.5m);

        var nula = await FacturarAsync(c, cliente, 10m);
        await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/facturas/{nula.Id}/anular", new { Motivo = "Duplicada" }));
        await ProblemaAsync(await CompensarAsync(c, aFavor.Id, (nula.Id, 1m)), HttpStatusCode.Conflict, "factura.no_cobrable");
        (await c.PostAsJsonAsync($"/facturas/{Guid.NewGuid()}/devolver", new { Importe = 1m })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
