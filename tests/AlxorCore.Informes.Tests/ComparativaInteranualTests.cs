using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Consultas;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

public class ComparativaInteranualTests
{
    private static readonly Guid Empresa = Guid.NewGuid();

    private static FacturaResumen Factura(DateOnly fecha, decimal baseImp, string estado = "Emitida") =>
        new(Guid.NewGuid(), "FA/1", fecha, fecha, "Cliente", null, baseImp, baseImp * 0.21m, 0m, baseImp * 1.21m, estado, "Ordinaria", Guid.NewGuid());

    private sealed class FakeFacturas(IReadOnlyList<FacturaResumen> lista) : IConsultaFacturas
    {
        public Task<FacturaDto?> ObtenerAsync(Guid facturaId, CancellationToken ct = default) => Task.FromResult<FacturaDto?>(null);
        public Task<IReadOnlyList<FacturaResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult(lista);
        public Task<PaginaResultado<FacturaResumen>> BuscarAsync(Guid e, FiltroFacturas f, Paginacion p, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<LineaMargenDto>> ListarLineasMargenAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<LineaMargenDto>>([]);
        public Task<IReadOnlyList<TotalCentroFactura>> TotalesPorCentroAsync(Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TotalCentroFactura>>([]);
        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<VencimientoFacturaDto>>> VencimientosPorFacturaAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<VencimientoFacturaDto>>>(new Dictionary<Guid, IReadOnlyList<VencimientoFacturaDto>>());
    }

    [Fact]
    public async Task Compara_cada_mes_con_el_mismo_mes_del_ano_anterior()
    {
        var caso = new GenerarComparativaInteranual(new FakeFacturas([
            Factura(new DateOnly(2026, 1, 10), 1000m),
            Factura(new DateOnly(2026, 2, 10), 500m),
            Factura(new DateOnly(2025, 1, 10), 800m),
            Factura(new DateOnly(2024, 1, 10), 9999m), // fuera de la ventana de 2 años
        ]));

        var ci = await caso.EjecutarAsync(Empresa, 2026);

        ci.Ejercicio.Should().Be(2026);
        ci.EjercicioAnterior.Should().Be(2025);
        var ene = ci.Meses.Single(m => m.Mes == 1);
        ene.VentasActual.Should().Be(1000m);
        ene.VentasAnterior.Should().Be(800m);
        ene.Variacion.Should().Be(200m);
        ene.VariacionPorcentaje.Should().Be(25m); // (1000-800)/800
        var feb = ci.Meses.Single(m => m.Mes == 2);
        feb.VentasAnterior.Should().Be(0m);
        feb.VariacionPorcentaje.Should().BeNull(); // sin base el año anterior
        ci.TotalActual.Should().Be(1500m);
        ci.TotalAnterior.Should().Be(800m);
        ci.VariacionPorcentaje.Should().Be(87.5m); // (1500-800)/800
    }

    [Fact]
    public async Task Excluye_facturas_anuladas()
    {
        var caso = new GenerarComparativaInteranual(new FakeFacturas([
            Factura(new DateOnly(2026, 3, 1), 1000m),
            Factura(new DateOnly(2026, 3, 2), 5000m, "Anulada"),
        ]));

        var ci = await caso.EjecutarAsync(Empresa, 2026);

        ci.TotalActual.Should().Be(1000m);
    }
}
