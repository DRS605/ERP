using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Consultas;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

public class MargenPorClienteTests
{
    private static readonly Guid Empresa = Guid.NewGuid();

    private sealed class FakeFacturas(IReadOnlyList<LineaMargenDto> lineas) : IConsultaFacturas
    {
        public Task<FacturaDto?> ObtenerAsync(Guid facturaId, CancellationToken ct = default) => Task.FromResult<FacturaDto?>(null);
        public Task<IReadOnlyList<FacturaResumen>> ListarAsync(Guid empresaId, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<FacturaResumen>>([]);
        public Task<PaginaResultado<FacturaResumen>> BuscarAsync(Guid e, FiltroFacturas f, Paginacion p, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<LineaMargenDto>> ListarLineasMargenAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default) =>
            Task.FromResult(lineas);
        public Task<IReadOnlyList<TotalCentroFactura>> TotalesPorCentroAsync(Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TotalCentroFactura>>([]);
        public Task<IReadOnlyDictionary<Guid, IReadOnlyList<VencimientoFacturaDto>>> VencimientosPorFacturaAsync(Guid empresaId, IReadOnlyCollection<Guid> ids, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, IReadOnlyList<VencimientoFacturaDto>>>(new Dictionary<Guid, IReadOnlyList<VencimientoFacturaDto>>());
    }

    private static GenerarMargenPorCliente Caso(params LineaMargenDto[] lineas) => new(new FakeFacturas(lineas));

    [Fact]
    public async Task Agrupa_por_cliente_y_ordena_por_margen_descendente()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var caso = Caso(
            new LineaMargenDto(null, "L1", 1, Ingreso: 100m, Coste: 80m, ClienteId: a, ClienteNombre: "Cliente A"),
            new LineaMargenDto(null, "L2", 1, Ingreso: 100m, Coste: 90m, ClienteId: a, ClienteNombre: "Cliente A"),
            new LineaMargenDto(null, "L3", 1, Ingreso: 200m, Coste: 50m, ClienteId: b, ClienteNombre: "Cliente B"));

        var r = await caso.EjecutarAsync(Empresa, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        r.Clientes.Should().HaveCount(2);
        // Cliente B deja más margen (150) que A (30) → va primero.
        r.Clientes[0].Cliente.Should().Be("Cliente B");
        r.Clientes[0].Margen.Should().Be(150m);
        r.Clientes[1].Cliente.Should().Be("Cliente A");
        r.Clientes[1].Ingresos.Should().Be(200m);
        r.Clientes[1].Coste.Should().Be(170m);
        r.Clientes[1].Margen.Should().Be(30m);

        r.Ingresos.Should().Be(400m);
        r.Coste.Should().Be(220m);
        r.Margen.Should().Be(180m);
    }

    [Fact]
    public async Task El_porcentaje_de_margen_es_sobre_ingresos()
    {
        var caso = Caso(new LineaMargenDto(null, "L", 1, Ingreso: 200m, Coste: 150m, ClienteId: Guid.NewGuid(), ClienteNombre: "C"));

        var r = await caso.EjecutarAsync(Empresa, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        r.Clientes[0].MargenPorcentaje.Should().Be(25m); // (200-150)/200 = 25 %
        r.MargenPorcentaje.Should().Be(25m);
    }

    [Fact]
    public async Task Sin_lineas_no_hay_clientes_ni_porcentaje()
    {
        var caso = Caso();

        var r = await caso.EjecutarAsync(Empresa, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        r.Clientes.Should().BeEmpty();
        r.Margen.Should().Be(0m);
        r.MargenPorcentaje.Should().BeNull();
    }
}
