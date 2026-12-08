using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de la financiación (préstamos y leasing): cuadro de amortización por el método
/// francés, valor residual del leasing, registro de cuotas y cuotas pendientes para la previsión.
/// </summary>
public sealed class FinanciacionEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FinanciacionEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record FinanciacionResp(Guid Id, string Tipo, decimal Capital, decimal CuotaPeriodica, decimal PendienteActual, int CuotasPagadas, int NumeroCuotas, string Estado);
    private sealed record LineaResp(int Numero, decimal Cuota, decimal Interes, decimal Amortizacion, decimal Pendiente, bool Pagada);
    private sealed record CuotaPendienteResp(Guid FinanciacionId, int Numero, decimal Cuota);

    [Fact]
    public async Task Prestamo_sin_interes_reparte_el_capital_y_amortiza_a_cero()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var creada = await (await cliente.PostAsJsonAsync("/financiacion", new
        {
            Tipo = "Prestamo",
            Descripcion = "Préstamo equipo",
            Capital = 12000m,
            TipoInteresAnual = 0m,
            NumeroCuotas = 12,
            PeriodicidadMeses = 1,
            FechaPrimeraCuota = "2026-01-05",
        })).Content.ReadFromJsonAsync<FinanciacionResp>();

        creada!.CuotaPeriodica.Should().Be(1000m);
        creada.PendienteActual.Should().Be(12000m);

        var cuadro = await cliente.GetFromJsonAsync<List<LineaResp>>($"/financiacion/{creada.Id}/cuadro");
        cuadro!.Should().HaveCount(12);
        cuadro.All(l => l.Cuota == 1000m && l.Interes == 0m).Should().BeTrue();
        cuadro[^1].Pendiente.Should().Be(0m);

        // Pago de una cuota: baja el pendiente.
        var trasPago = await (await cliente.PostAsJsonAsync($"/financiacion/{creada.Id}/cuota", new { }))
            .Content.ReadFromJsonAsync<FinanciacionResp>();
        trasPago!.CuotasPagadas.Should().Be(1);
        trasPago.PendienteActual.Should().Be(11000m);

        // Quedan 11 cuotas pendientes para la previsión.
        var pendientes = await cliente.GetFromJsonAsync<List<CuotaPendienteResp>>("/financiacion/cuotas-pendientes");
        pendientes!.Count(c => c.FinanciacionId == creada.Id).Should().Be(11);
    }

    [Fact]
    public async Task Prestamo_con_interes_tiene_cuota_constante_y_amortiza_el_capital()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var creada = await (await cliente.PostAsJsonAsync("/financiacion", new
        {
            Tipo = "Prestamo",
            Descripcion = "Préstamo ICO",
            Capital = 10000m,
            TipoInteresAnual = 10m,
            NumeroCuotas = 12,
            PeriodicidadMeses = 1,
            FechaPrimeraCuota = "2026-02-01",
        })).Content.ReadFromJsonAsync<FinanciacionResp>();

        // Cuota francesa de 10.000 € al 10% anual en 12 meses ≈ 879,16 €.
        creada!.CuotaPeriodica.Should().BeInRange(879m, 880m);

        var cuadro = await cliente.GetFromJsonAsync<List<LineaResp>>($"/financiacion/{creada.Id}/cuadro");
        cuadro![^1].Pendiente.Should().Be(0m);                         // al final no queda capital
        cuadro.Sum(l => l.Amortizacion).Should().Be(10000m);           // se amortiza todo el capital
        cuadro.First().Interes.Should().BeGreaterThan(cuadro.Last().Interes); // el interés baja cada cuota
    }

    [Fact]
    public async Task Leasing_deja_el_valor_residual_pendiente_al_final()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var creada = await (await cliente.PostAsJsonAsync("/financiacion", new
        {
            Tipo = "Leasing",
            Descripcion = "Leasing furgoneta",
            Capital = 20000m,
            TipoInteresAnual = 0m,
            NumeroCuotas = 12,
            PeriodicidadMeses = 1,
            FechaPrimeraCuota = "2026-01-15",
            ValorResidual = 5000m,
        })).Content.ReadFromJsonAsync<FinanciacionResp>();

        // (20.000 − 5.000) / 12 = 1.250 € por cuota; al final queda el residual.
        creada!.CuotaPeriodica.Should().Be(1250m);

        var cuadro = await cliente.GetFromJsonAsync<List<LineaResp>>($"/financiacion/{creada.Id}/cuadro");
        cuadro![^1].Pendiente.Should().Be(5000m);
    }

    [Fact]
    public async Task No_admite_un_residual_mayor_o_igual_que_el_capital()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var r = await cliente.PostAsJsonAsync("/financiacion", new
        {
            Tipo = "Leasing",
            Descripcion = "Leasing raro",
            Capital = 10000m,
            TipoInteresAnual = 0m,
            NumeroCuotas = 12,
            PeriodicidadMeses = 1,
            FechaPrimeraCuota = "2026-01-15",
            ValorResidual = 10000m,
        });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }
}
