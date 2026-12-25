using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>C4d: pagar una factura de compra que no va en euros, y lo que se gana o se pierde con el cambio.</summary>
public sealed class PagosDivisaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public PagosDivisaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string Title, string? Codigo);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, decimal Total, decimal? TotalDivisa, string Estado);
    private sealed record MovimientoDto(string Sentido, decimal Importe, decimal? ImporteDivisa, decimal DiferenciaCambio, decimal ImporteBanco);
    private sealed record SaldoDto(decimal Liquidado, decimal Pendiente, string Estado, string? Divisa, decimal? PendienteDivisa, List<MovimientoDto> Movimientos);
    private sealed record PlazoDto(int Numero, decimal Pendiente, decimal? ImporteDivisa, decimal? PendienteDivisa);
    private sealed record HechoDto(Guid Id, decimal Importe, decimal? ImporteDivisa, decimal EnBanco, decimal DiferenciaCambio);
    private sealed record PagosDto(decimal Pagado, decimal Pendiente, string Situacion, string Divisa, decimal? PendienteDivisa, decimal DiferenciaCambio, List<PlazoDto> Vencimientos, List<HechoDto> Pagos);
    private sealed record LineaCarteraDto(int Numero, decimal Pendiente, string Divisa, decimal? PendienteDivisa);
    private sealed record CarteraDto(decimal TotalPendiente, List<LineaCarteraDto> Vencimientos);
    private sealed record DiferenciaDto(bool EsPago, string Factura, string Tercero, string Divisa, decimal ImporteDivisa, decimal Saldado, decimal EnBanco, decimal Diferencia, string Cuenta);
    private sealed record DiferenciasDto(List<DiferenciaDto> Movimientos, decimal Ganado, decimal Perdido, decimal Neto);
    private sealed record PagableDto(Guid GastoId, bool Pagable, string? Motivo);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<string> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, await r.Content.ReadAsStringAsync());
        var p = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
        p.Codigo.Should().Be(codigo);
        return p.Title;
    }

    private static Task<HttpResponseMessage> PagarAsync(HttpClient c, Guid factura, decimal euros, decimal? enDivisa = null, DateOnly? fecha = null) =>
        c.PostAsJsonAsync("/pagos", new { GastoId = factura, Importe = euros, ImporteDivisa = enDivisa, Fecha = fecha, Metodo = "Transferencia" });

    private static async Task<PagosDto> PagosAsync(HttpClient c, Guid factura) => (await c.GetFromJsonAsync<PagosDto>($"/compras/facturas/{factura}/pagos"))!;

    /// <summary>Una factura de 30 dólares más IVA (36,30) a 1,20 por euro: 30,25 €, en un plazo de 20 dólares y otro de 16,30.</summary>
    private async Task<(HttpClient C, FacturaDto Factura)> FacturaAsync()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var hoy = Ayudas.Hoy;
        (await c.PostAsJsonAsync("/tipos-cambio", new { Divisa = "USD", Fecha = hoy, PorEuro = 1.25m })).IsSuccessStatusCode.Should().BeTrue();
        var proveedor = (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/proveedores", new { Nombre = "Chicago Boxes", NifFiscal = Ayudas.GenerarNif(), Divisa = "USD" }))).Id;
        var factura = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/compras/facturas", new
        {
            Concepto = "Cajas", ProveedorId = proveedor, NumeroFacturaProveedor = "INV-7", Fecha = hoy, FechaFactura = hoy, Cambio = 1.2m,
            Lineas = new[] { new { Descripcion = "Cajas", Cantidad = 10m, PrecioUnitario = 3m, CodigoIva = "IVA21" } },
            Vencimientos = new[] { new { Fecha = hoy, Importe = 20m }, new { Fecha = hoy.AddDays(30), Importe = 16.3m } },
        }));
        (factura.Total, factura.TotalDivisa).Should().Be((30.25m, 36.3m));
        return (c, factura);
    }

    [Fact]
    public async Task Los_dolares_saldan_la_factura_y_lo_que_sale_de_mas_del_banco_es_una_perdida()
    {
        var (c, factura) = await FacturaAsync();

        // El primer plazo, con más euros de los que valía.
        var saldo = await LeerAsync<SaldoDto>(await PagarAsync(c, factura.Id, 17m, 20m));
        (saldo.Liquidado, saldo.Pendiente, saldo.Estado, saldo.Divisa, saldo.PendienteDivisa).Should().Be((16.67m, 13.58m, "Parcial", "USD", 16.3m));
        saldo.Movimientos.Single().Should().Be(new MovimientoDto("Pago", 16.67m, 20m, 0.33m, 17m));

        var pagos = await PagosAsync(c, factura.Id);
        (pagos.Divisa, pagos.Pagado, pagos.Pendiente, pagos.PendienteDivisa, pagos.DiferenciaCambio).Should().Be(("USD", 16.67m, 13.58m, 16.3m, -0.33m));
        pagos.Vencimientos.Should().Equal(new PlazoDto(1, 0m, 20m, 0m), new PlazoDto(2, 13.58m, 16.3m, 16.3m));
        pagos.Pagos.Single().Should().Match<HechoDto>(p => p.ImporteDivisa == 20m && p.EnBanco == 17m && p.DiferenciaCambio == -0.33m);
        (await c.GetFromJsonAsync<CarteraDto>("/informes/cartera-pagos"))!.Vencimientos.Single().Should().Be(new LineaCarteraDto(2, 13.58m, "USD", 16.3m));
        (await c.GetFromJsonAsync<SaldoDto>($"/gastos/{factura.Id}/saldo"))!.PendienteDivisa.Should().Be(16.3m);

        // Ni se paga de más ni entra en una remesa de transferencias, que va en euros.
        (await ProblemaAsync(await PagarAsync(c, factura.Id, 13m, 16.31m), HttpStatusCode.Conflict, "movimiento.sobrepago")).Should().Contain("16,30 USD");
        await ProblemaAsync(await PagarAsync(c, factura.Id, 13m, 0m), HttpStatusCode.BadRequest, "movimiento.importe_invalido");
        (await c.GetFromJsonAsync<List<PagableDto>>("/tesoreria/pagos/pendientes"))!.Single().Should().Match<PagableDto>(p => !p.Pagable && p.Motivo!.Contains("USD"));

        // El resto, sin decir los euros: al cambio del día. Salen menos de los que valía, y se gana.
        saldo = await LeerAsync<SaldoDto>(await PagarAsync(c, factura.Id, 0m, 16.3m));
        (saldo.Pendiente, saldo.PendienteDivisa, saldo.Estado).Should().Be((0m, 0m, "Liquidado"));
        (await PagosAsync(c, factura.Id)).Situacion.Should().Be("Pagada");
        var informe = (await c.GetFromJsonAsync<DiferenciasDto>("/tesoreria/diferencias-cambio"))!;
        informe.Movimientos.Should().BeEquivalentTo(new[]
        {
            new DiferenciaDto(true, "INV-7", "Chicago Boxes", "USD", 20m, 16.67m, 17m, -0.33m, "668"),
            new DiferenciaDto(true, "INV-7", "Chicago Boxes", "USD", 16.3m, 13.58m, 13.04m, 0.54m, "768"),
        });
        (informe.Ganado, informe.Perdido, informe.Neto).Should().Be((0.54m, 0.33m, 0.21m));
    }

    [Fact]
    public async Task Sin_cambio_de_ese_dia_hay_que_decir_los_euros_y_lo_que_va_en_euros_se_paga_en_euros()
    {
        var (c, factura) = await FacturaAsync();
        (await ProblemaAsync(await PagarAsync(c, factura.Id, 0m, 5m, new DateOnly(2020, 1, 7)), HttpStatusCode.BadRequest, "divisa.sin_tasa")).Should().Contain("cargado por el banco");
        // Sin los dólares, los euros van al cambio de la factura.
        (await LeerAsync<SaldoDto>(await PagarAsync(c, factura.Id, 5m))).PendienteDivisa.Should().Be(30.3m);

        var enEuros = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/gastos", new { Concepto = "Papelería", ProveedorTexto = "Copistería Sol", BaseImponible = 10m, CodigoIva = "IVA21", Fecha = Ayudas.Hoy }));
        await ProblemaAsync(await PagarAsync(c, enEuros.Id, 5m, 6m), HttpStatusCode.BadRequest, "movimiento.no_divisa");
        (await LeerAsync<SaldoDto>(await PagarAsync(c, enEuros.Id, 5m))).PendienteDivisa.Should().BeNull();
        (await PagosAsync(c, enEuros.Id)).PendienteDivisa.Should().BeNull();
    }

    [Fact]
    public async Task Lo_anulado_y_lo_que_no_esta_aprobado_no_se_paga()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        object Gasto(decimal importe) => new { Concepto = "Reparación", ProveedorTexto = "Taller Ruiz", BaseImponible = importe, CodigoIva = "IVA21", Fecha = Ayudas.Hoy };
        var anulada = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/gastos", Gasto(10m)));
        (await c.PostAsJsonAsync($"/gastos/{anulada.Id}/anular", new { Motivo = "Duplicada" })).IsSuccessStatusCode.Should().BeTrue();
        (await ProblemaAsync(await PagarAsync(c, anulada.Id, 5m), HttpStatusCode.Conflict, "gasto.no_pagable")).Should().Contain("anulada");

        (await c.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Gasto", UmbralImporte = 100m, Activa = true })).IsSuccessStatusCode.Should().BeTrue();
        var pendiente = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/gastos", Gasto(500m)));
        pendiente.Estado.Should().Be("PendienteAprobacion");
        (await ProblemaAsync(await PagarAsync(c, pendiente.Id, 5m), HttpStatusCode.Conflict, "gasto.no_pagable")).Should().Contain("pendiente de aprobación");
    }
}
