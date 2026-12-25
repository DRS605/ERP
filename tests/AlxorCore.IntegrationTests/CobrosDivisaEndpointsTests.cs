using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>V2d2c: cobrar una factura que no va en euros. Se salda lo que paga el cliente en su moneda, y lo que entra de más o de menos en el banco es la diferencia de cambio.</summary>
public class CobrosDivisaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CobrosDivisaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, decimal Total);
    private sealed record MovimientoDto(Guid Id, decimal Importe, string? Divisa, decimal? ImporteDivisa, decimal DiferenciaCambio, decimal ImporteBanco);
    private sealed record SaldoDto(decimal Total, decimal Liquidado, decimal Pendiente, string Estado, string? Divisa, decimal? PendienteDivisa, List<MovimientoDto> Movimientos);
    private sealed record PlazoDto(int Numero, decimal Importe, decimal Pendiente, decimal? PendienteDivisa);
    private sealed record HechoDto(Guid Id, decimal Importe, decimal? ImporteDivisa, decimal DiferenciaCambio);
    private sealed record CobroDto(decimal Cobrado, decimal Pendiente, string Situacion, string Divisa, decimal? PendienteDivisa, decimal DiferenciaCambio, List<PlazoDto> Vencimientos, List<HechoDto> Cobros);
    private sealed record EnListaDto(string Situacion, decimal Pendiente, decimal? PendienteDivisa);
    private sealed record ListaDto(List<EnListaDto> Facturas);
    private sealed record LineaCarteraDto(int Numero, decimal Pendiente, string Divisa, decimal? PendienteDivisa);
    private sealed record CarteraDto(decimal TotalPendiente, List<LineaCarteraDto> Vencimientos);
    private sealed record DiferenciaDto(bool EsPago, string Factura, string Tercero, string Divisa, decimal ImporteDivisa, decimal Saldado, decimal EnBanco, decimal Diferencia, string Cuenta);
    private sealed record DiferenciasDto(List<DiferenciaDto> Movimientos, decimal Ganado, decimal Perdido, decimal Neto);
    private sealed record CierreDto(decimal TotalCobrado);
    private sealed record ProyeccionDto(decimal SaldoInicial);
    private sealed record AccesoDto(string Token);
    private sealed record FacturaPortalDto(decimal Pendiente, decimal? PendienteDivisa);
    private sealed record PortalDto(decimal TotalPendiente, List<FacturaPortalDto> Facturas);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        var texto = await r.Content.ReadAsStringAsync();
        r.StatusCode.Should().Be(estado, texto);
        texto.Should().Contain(codigo);
    }

    private static void Igual<T>(T real, T esperado, string porque = "") => real.Should().Be(esperado, porque);

    private static async Task CambioAsync(HttpClient c, decimal porEuro, DateOnly fecha) =>
        (await c.PostAsJsonAsync("/tipos-cambio", new { Divisa = "USD", Fecha = fecha, PorEuro = porEuro })).IsSuccessStatusCode.Should().BeTrue();

    /// <summary>Una factura de 30 dólares más IVA (36,30) a 1,20 por euro: 30,25 €, en un plazo de 20 dólares y otro de 16,30.</summary>
    private async Task<(HttpClient C, Guid Cliente, FacturaDto Factura)> FacturaAsync(string? divisa = "USD")
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var hoy = Ayudas.Hoy;
        await CambioAsync(c, 1.25m, hoy);
        var cliente = (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/clientes", new
        {
            Nombre = "Kansas Produce", NifFiscal = Ayudas.GenerarNif(), Divisa = divisa, Calle = "Mayor 1", CodigoPostal = "46001", Poblacion = "Valencia", Provincia = "Valencia", Pais = "ES",
        }))).Id;
        var factura = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente, Cambio = divisa is null ? (decimal?)null : 1.2m,
            Lineas = new[] { new { Descripcion = "Naranja", Cantidad = 10m, PrecioUnitario = 3m, CodigoIva = "IVA21" } },
            Vencimientos = new[] { new { Fecha = hoy, Importe = 20m }, new { Fecha = hoy.AddDays(30), Importe = 16.3m } },
        }));
        return (c, cliente, factura);
    }

    private static Task<HttpResponseMessage> CobrarAsync(HttpClient c, Guid factura, decimal importe, decimal? enDivisa = null, DateOnly? fecha = null) =>
        c.PostAsJsonAsync("/cobros", new { FacturaId = factura, Importe = importe, ImporteDivisa = enDivisa, Fecha = fecha, Metodo = "Transferencia" });

    private static async Task<CobroDto> CobroAsync(HttpClient c, Guid factura) => (await c.GetFromJsonAsync<CobroDto>($"/facturas/{factura}/cobro"))!;

    [Fact]
    public async Task Los_dolares_saldan_la_factura_y_la_diferencia_de_cambio_se_guarda_aparte()
    {
        var (c, cliente, factura) = await FacturaAsync();
        factura.Total.Should().Be(30.25m);

        // El primer plazo, con más euros de los que valía: el dólar ha subido.
        var saldo = await LeerAsync<SaldoDto>(await CobrarAsync(c, factura.Id, 17m, 20m));
        Igual((saldo.Liquidado, saldo.Pendiente, saldo.Estado, saldo.Divisa, saldo.PendienteDivisa), (16.67m, 13.58m, "Parcial", "USD", 16.3m));
        saldo.Movimientos.Single().Should().Match<MovimientoDto>(m => m.Divisa == "USD" && m.ImporteDivisa == 20m && m.DiferenciaCambio == 0.33m && m.ImporteBanco == 17m);

        var cobro = await CobroAsync(c, factura.Id);
        Igual((cobro.Cobrado, cobro.Pendiente, cobro.PendienteDivisa, cobro.DiferenciaCambio), (16.67m, 13.58m, 16.3m, 0.33m));
        cobro.Vencimientos.Select(v => (v.Pendiente, v.PendienteDivisa)).Should().Equal((0m, 0m), (13.58m, 16.3m));
        (await c.GetFromJsonAsync<ListaDto>("/facturas/lista"))!.Facturas.Single().Should().Be(new EnListaDto("PorCobrar", 13.58m, 16.3m));
        var cartera = (await c.GetFromJsonAsync<CarteraDto>("/informes/cartera-vencimientos"))!;
        cartera.Vencimientos.Single().Should().Be(new LineaCarteraDto(2, 13.58m, "USD", 16.3m));
        var acceso = await LeerAsync<AccesoDto>(await c.PostAsJsonAsync($"/clientes/{cliente}/portal/acceso", new { DiasValidez = 30 }));
        var portal = _fabrica.CreateClient();
        portal.DefaultRequestHeaders.Authorization = new("Bearer", acceso.Token);
        (await portal.GetFromJsonAsync<PortalDto>("/portal/resumen"))!.Facturas.Single().Should().Be(new FacturaPortalDto(13.58m, 16.3m));

        // No se cobra más de lo que se debe, ni en una moneda ni en la otra.
        await ProblemaAsync(await CobrarAsync(c, factura.Id, 13m, 16.31m), HttpStatusCode.Conflict, "16,30 USD");
        await ProblemaAsync(await CobrarAsync(c, factura.Id, 13.59m), HttpStatusCode.Conflict, "movimiento.sobrepago");
        await ProblemaAsync(await CobrarAsync(c, factura.Id, 13m, 0m), HttpStatusCode.BadRequest, "movimiento.importe_invalido");
        await ProblemaAsync(await CobrarAsync(c, factura.Id, -1m, 5m), HttpStatusCode.BadRequest, "movimiento.importe_invalido");

        // Lo que falta, con menos: queda pagada justa.
        saldo = await LeerAsync<SaldoDto>(await CobrarAsync(c, factura.Id, 13m, 16.3m));
        Igual((saldo.Liquidado, saldo.Pendiente, saldo.Estado, saldo.PendienteDivisa), (30.25m, 0m, "Liquidado", 0m));
        cobro = await CobroAsync(c, factura.Id);
        Igual((cobro.Situacion, cobro.PendienteDivisa, cobro.DiferenciaCambio), ("Cobrada", 0m, -0.25m));

        // En la caja del día cuentan los euros que han entrado.
        (await c.GetFromJsonAsync<CierreDto>($"/informes/cierre-caja?dia={Ayudas.Hoy:yyyy-MM-dd}"))!.TotalCobrado.Should().Be(30m);
        (await c.GetFromJsonAsync<ProyeccionDto>("/tesoreria/proyeccion"))!.SaldoInicial.Should().Be(30m);

        // El informe dice a qué cuenta va cada diferencia, y al deshacer un cobro la suya desaparece.
        var informe = (await c.GetFromJsonAsync<DiferenciasDto>("/tesoreria/diferencias-cambio"))!;
        informe.Movimientos.Should().BeEquivalentTo(new[]
        {
            new DiferenciaDto(false, factura.NumeroCompleto, "Kansas Produce", "USD", 20m, 16.67m, 17m, 0.33m, "768"),
            new DiferenciaDto(false, factura.NumeroCompleto, "Kansas Produce", "USD", 16.3m, 13.58m, 13m, -0.58m, "668"),
        });
        Igual((informe.Ganado, informe.Perdido, informe.Neto), (0.33m, 0.58m, -0.25m));
        (await c.GetFromJsonAsync<DiferenciasDto>($"/tesoreria/diferencias-cambio?hasta={Ayudas.Hoy.AddDays(-1):yyyy-MM-dd}"))!.Movimientos.Should().BeEmpty();
        (await c.DeleteAsync($"/tesoreria/movimientos/{cobro.Cobros.Single(x => x.ImporteDivisa == 16.3m).Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await c.GetFromJsonAsync<DiferenciasDto>("/tesoreria/diferencias-cambio"))!.Neto.Should().Be(0.33m);
        (await CobroAsync(c, factura.Id)).PendienteDivisa.Should().Be(16.3m);
    }

    [Fact]
    public async Task Sin_decir_los_euros_van_al_cambio_del_dia_y_sin_decir_los_dolares_al_de_la_factura()
    {
        var (c, _, factura) = await FacturaAsync();

        var alDia = (await LeerAsync<SaldoDto>(await CobrarAsync(c, factura.Id, 0m, 20m))).Movimientos.Single();
        Igual((alDia.ImporteBanco, alDia.Importe, alDia.DiferenciaCambio), (16m, 16.67m, -0.67m), "a 1,25 dólares por euro");
        await ProblemaAsync(await CobrarAsync(c, factura.Id, 0m, 5m, Ayudas.Hoy.AddDays(-3)), HttpStatusCode.BadRequest, "divisa.sin_tasa");

        var enEuros = await LeerAsync<SaldoDto>(await CobrarAsync(c, factura.Id, 5m));
        enEuros.Movimientos.Single().Should().Match<MovimientoDto>(m => m.ImporteDivisa == 6m && m.DiferenciaCambio == 0m);
        Igual((enEuros.Pendiente, enEuros.PendienteDivisa), (8.58m, 10.3m));
        (await LeerAsync<SaldoDto>(await CobrarAsync(c, factura.Id, 8.58m))).PendienteDivisa.Should().Be(0m);
    }

    [Fact]
    public async Task Los_cobros_pasan_a_la_rectificativa_y_una_factura_en_euros_se_cobra_en_euros()
    {
        var (c, _, factura) = await FacturaAsync();
        await LeerAsync<SaldoDto>(await CobrarAsync(c, factura.Id, 17m, 20m));
        var rectificativa = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/facturas/{factura.Id}/rectificar", new
        {
            Motivo = "Precio", Lineas = new[] { new { Descripcion = "Naranja", Cantidad = 10m, PrecioUnitario = 2.4m, CodigoIva = "IVA21" } },
        }));
        var cobro = await CobroAsync(c, rectificativa.Id);
        Igual((cobro.Cobrado, cobro.PendienteDivisa, cobro.DiferenciaCambio), (16.67m, 9.04m, 0.33m));

        var (otra, _, enEuros) = await FacturaAsync(divisa: null);
        await ProblemaAsync(await CobrarAsync(otra, enEuros.Id, 20m, 20m), HttpStatusCode.BadRequest, "movimiento.no_divisa");
        var saldo = await LeerAsync<SaldoDto>(await CobrarAsync(otra, enEuros.Id, 20m));
        Igual((saldo.Divisa, saldo.PendienteDivisa, saldo.Pendiente), (null, null, 16.3m));
        (await CobroAsync(otra, enEuros.Id)).PendienteDivisa.Should().BeNull();
    }

    [Fact]
    public async Task Dos_cobros_a_la_vez_no_pasan_de_lo_que_se_debe()
    {
        var (c, _, factura) = await FacturaAsync();
        var (otra, _, enEuros) = await FacturaAsync(divisa: null);

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 5).SelectMany(_ => new[] { CobrarAsync(c, factura.Id, 30m, 36.3m), CobrarAsync(otra, enEuros.Id, 36.3m) }));

        respuestas.Count(r => r.IsSuccessStatusCode).Should().Be(2);
        respuestas.Where(r => !r.IsSuccessStatusCode).Should().OnlyContain(r => r.StatusCode == HttpStatusCode.Conflict);
    }
}
