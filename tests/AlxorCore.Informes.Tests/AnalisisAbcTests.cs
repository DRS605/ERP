using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Consultas;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

public class AnalisisAbcTests
{
    private static readonly Guid Empresa = Guid.NewGuid();

    private static FacturaResumen Factura(Guid clienteId, string cliente, decimal total) =>
        new(Guid.NewGuid(), "FA2026/1", new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 1), cliente, null,
            total / 1.21m, total - (total / 1.21m), 0m, total, "Emitida", "Ordinaria", clienteId);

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

    private static GenerarAnalisisAbc Caso(IReadOnlyList<FacturaResumen> facturas)
    {
        var fake = new FakeFacturas(facturas);
        return new GenerarAnalisisAbc(new GenerarVentasPorCliente(fake), new GenerarVentasPorArticulo(fake));
    }

    [Fact]
    public async Task Clasifica_clientes_en_A_B_C_por_contribucion_acumulada()
    {
        var caso = Caso([
            Factura(Guid.NewGuid(), "Grande", 800m),  // 80 % → A
            Factura(Guid.NewGuid(), "Medio", 150m),   // hasta 95 % → B
            Factura(Guid.NewGuid(), "Pequeño", 50m),  // resto → C
        ]);

        var abc = await caso.EjecutarAsync(Empresa, "clientes", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        abc.Dimension.Should().Be("Clientes");
        abc.Total.Should().Be(1000m);
        abc.Items.Should().HaveCount(3);
        abc.Items[0].Nombre.Should().Be("Grande");
        abc.Items[0].Clase.Should().Be("A");
        abc.Items[0].PorcentajeAcumulado.Should().Be(80m);
        abc.Items[1].Clase.Should().Be("B");
        abc.Items[2].Clase.Should().Be("C");
        abc.Resumen.Single(r => r.Clase == "A").Importe.Should().Be(800m);
        abc.Resumen.Single(r => r.Clase == "A").Porcentaje.Should().Be(80m);
    }

    [Fact]
    public async Task El_elemento_que_cruza_el_80_sigue_siendo_A()
    {
        // Un único cliente concentra el 100 %: debe ser A aunque su acumulado cruce el 80 %.
        var caso = Caso([Factura(Guid.NewGuid(), "Único", 1000m)]);

        var abc = await caso.EjecutarAsync(Empresa, "clientes", new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        abc.Items.Should().ContainSingle();
        abc.Items[0].Clase.Should().Be("A");
        abc.Resumen.Single(r => r.Clase == "A").NumItems.Should().Be(1);
        abc.Resumen.Single(r => r.Clase == "C").NumItems.Should().Be(0);
    }
}
