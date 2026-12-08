using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de los <b>saldos iniciales</b> (mitad contable de una implantación): se carga
/// el balance de apertura del sistema anterior como un asiento de apertura, que debe cuadrar y es único
/// por ejercicio.
/// </summary>
public sealed class SaldosInicialesEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public SaldosInicialesEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ApunteResp(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoResp(Guid Id, int Ejercicio, int Numero, string Concepto, string Origen, decimal Total, List<ApunteResp> Apuntes);

    private static object Saldos(string fecha, params (string Cuenta, decimal Debe, decimal Haber)[] lineas) => new
    {
        Fecha = fecha,
        Lineas = lineas.Select(l => new { CuentaCodigo = l.Cuenta, l.Debe, l.Haber }).ToArray(),
    };

    [Fact]
    public async Task Carga_el_balance_de_apertura_como_asiento_de_saldos_iniciales()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        // Balance de apertura (cuadrado): tesorería + clientes contra proveedores + capital.
        var carga = await cliente.PostAsJsonAsync("/contabilidad/saldos-iniciales", Saldos("2026-01-01",
            ("572000", 15000m, 0m),
            ("430000", 8000m, 0m),
            ("400000", 0m, 5000m),
            ("100000", 0m, 18000m)));
        carga.StatusCode.Should().Be(HttpStatusCode.Created);

        var diario = await cliente.GetFromJsonAsync<List<AsientoResp>>("/contabilidad/diario?ejercicio=2026");
        var apertura = diario!.Single(a => a.Origen == "Saldos iniciales");
        apertura.Total.Should().Be(23000m);
        apertura.Apuntes.Sum(x => x.Debe).Should().Be(apertura.Apuntes.Sum(x => x.Haber));
    }

    [Fact]
    public async Task No_admite_un_balance_descuadrado()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var carga = await cliente.PostAsJsonAsync("/contabilidad/saldos-iniciales", Saldos("2026-01-01",
            ("572000", 1000m, 0m),
            ("100000", 0m, 900m)));
        carga.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task No_permite_cargar_saldos_iniciales_dos_veces_en_el_mismo_ejercicio()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        (await cliente.PostAsJsonAsync("/contabilidad/saldos-iniciales", Saldos("2026-01-01",
            ("572000", 1000m, 0m), ("100000", 0m, 1000m)))).StatusCode.Should().Be(HttpStatusCode.Created);

        var segunda = await cliente.PostAsJsonAsync("/contabilidad/saldos-iniciales", Saldos("2026-01-01",
            ("572000", 500m, 0m), ("100000", 0m, 500m)));
        segunda.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }
}
