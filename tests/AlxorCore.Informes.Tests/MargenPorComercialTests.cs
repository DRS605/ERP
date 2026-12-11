using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Consultas;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

public class MargenPorComercialTests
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

    private static GenerarMargenPorComercial Caso(params LineaMargenDto[] lineas) => new(new FakeFacturas(lineas));

    [Fact]
    public async Task Agrupa_por_comercial_y_ordena_por_margen_descendente()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var caso = Caso(
            new LineaMargenDto(null, "L1", 1, Ingreso: 100m, Coste: 80m, ComercialId: a, ComercialNombre: "Ana"),
            new LineaMargenDto(null, "L2", 1, Ingreso: 100m, Coste: 90m, ComercialId: a, ComercialNombre: "Ana"),
            new LineaMargenDto(null, "L3", 1, Ingreso: 200m, Coste: 50m, ComercialId: b, ComercialNombre: "Beto"));

        var r = await caso.EjecutarAsync(Empresa, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        r.Comerciales.Should().HaveCount(2);
        r.Comerciales[0].Comercial.Should().Be("Beto"); // más margen (150) primero
        r.Comerciales[0].Margen.Should().Be(150m);
        r.Comerciales[1].Comercial.Should().Be("Ana");
        r.Comerciales[1].Margen.Should().Be(30m);
        r.Margen.Should().Be(180m);
    }

    [Fact]
    public async Task Las_ventas_sin_comercial_van_a_un_bucket_propio()
    {
        var caso = Caso(new LineaMargenDto(null, "L", 1, Ingreso: 100m, Coste: 60m));

        var r = await caso.EjecutarAsync(Empresa, new DateOnly(2026, 1, 1), new DateOnly(2026, 12, 31));

        r.Comerciales.Should().ContainSingle();
        r.Comerciales[0].Comercial.Should().Be("(sin comercial)");
        r.Comerciales[0].ComercialId.Should().BeNull();
        r.Comerciales[0].MargenPorcentaje.Should().Be(40m);
    }
}
