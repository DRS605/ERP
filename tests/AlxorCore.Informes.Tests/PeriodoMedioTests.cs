using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

public class PeriodoMedioTests
{
    private static readonly Guid Empresa = Guid.NewGuid();

    private static FacturaResumen Factura(Guid id, DateOnly fecha, decimal total, string estado = "Emitida") =>
        new(id, "FA2026/1", fecha, fecha, "Cliente", null, total / 1.21m, total - (total / 1.21m), 0m, total, estado, "Ordinaria", Guid.NewGuid());

    private static GastoDto Gasto(Guid id, DateOnly fecha, decimal total, string estado = "Registrado") =>
        new(id, null, "Proveedor", "Gasto", fecha, total / 1.21m, "IVA21", 21m, total - (total / 1.21m), 0m, 0m, total, estado);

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

    private sealed class FakeGastos(IReadOnlyList<GastoDto> lista) : IConsultaGastos
    {
        public Task<GastoDto?> ObtenerAsync(Guid gastoId, CancellationToken ct = default) => Task.FromResult<GastoDto?>(null);
        public Task<IReadOnlyList<GastoDto>> ListarAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult(lista);
        public Task<PaginaResultado<GastoDto>> BuscarAsync(Guid e, FiltroGastos f, Paginacion p, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<TotalCentroGasto>> TotalesPorCentroAsync(Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TotalCentroGasto>>([]);
    }

    private sealed class FakeTesoreria(
        IReadOnlyDictionary<Guid, decimal> cobros, IReadOnlyDictionary<Guid, decimal> pagos) : IConsultaTesoreria
    {
        public Task<decimal> TotalLiquidadoAsync(TipoDocumentoTesoreria tipo, CancellationToken ct = default) => Task.FromResult(0m);
        public Task<decimal> TotalEnBancoAsync(TipoDocumentoTesoreria tipo, CancellationToken ct = default) => Task.FromResult(0m);
        public Task<IReadOnlyList<MovimientoDto>> ListarPorPeriodoAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<MovimientoDto>>([]);
        public Task<IReadOnlyDictionary<Guid, decimal>> LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default) =>
            Task.FromResult(tipo == TipoDocumentoTesoreria.Factura ? cobros : pagos);

        public Task<IReadOnlyDictionary<Guid, decimal>> LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, DateOnly hasta, CancellationToken ct = default) =>
            LiquidadoPorDocumentosAsync(tipo, documentoIds, ct);

        public Task<IReadOnlyDictionary<Guid, decimal>> LiquidadoDivisaPorDocumentosAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, decimal>>(new Dictionary<Guid, decimal>());
    }

    [Fact]
    public async Task Calcula_DSO_DPO_y_ciclo_de_caja()
    {
        var fa = Guid.NewGuid();  // cobrada del todo
        var fb = Guid.NewGuid();  // pendiente
        var g = Guid.NewGuid();   // gasto sin pagar
        var caso = new GenerarPeriodoMedio(
            new FakeFacturas([Factura(fa, new DateOnly(2026, 1, 10), 1000m), Factura(fb, new DateOnly(2026, 1, 20), 1000m)]),
            new FakeGastos([Gasto(g, new DateOnly(2026, 1, 15), 500m)]),
            new FakeTesoreria(new Dictionary<Guid, decimal> { [fa] = 1000m }, new Dictionary<Guid, decimal>()));

        var pm = await caso.EjecutarAsync(Empresa, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));

        pm.DiasPeriodo.Should().Be(31);
        pm.Ventas.Should().Be(2000m);
        pm.PendienteCobro.Should().Be(1000m);
        pm.DiasCobro.Should().Be(15.5m);   // 1000/2000 * 31
        pm.Compras.Should().Be(500m);
        pm.PendientePago.Should().Be(500m);
        pm.DiasPago.Should().Be(31m);       // 500/500 * 31
        pm.CicloCaja.Should().Be(-15.5m);   // 15.5 - 31
    }

    [Fact]
    public async Task Excluye_anuladas_y_fuera_de_periodo()
    {
        var dentro = Guid.NewGuid();
        var anulada = Guid.NewGuid();
        var fuera = Guid.NewGuid();
        var gastoAnulado = Guid.NewGuid();
        var caso = new GenerarPeriodoMedio(
            new FakeFacturas([
                Factura(dentro, new DateOnly(2026, 1, 10), 1000m),
                Factura(anulada, new DateOnly(2026, 1, 10), 5000m, "Anulada"),
                Factura(fuera, new DateOnly(2025, 12, 31), 7000m),
            ]),
            new FakeGastos([Gasto(gastoAnulado, new DateOnly(2026, 1, 10), 9000m, "Anulado")]),
            new FakeTesoreria(new Dictionary<Guid, decimal>(), new Dictionary<Guid, decimal>()));

        var pm = await caso.EjecutarAsync(Empresa, new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 31));

        pm.Ventas.Should().Be(1000m);   // solo la de dentro, no anulada ni fuera
        pm.Compras.Should().Be(0m);     // el único gasto está anulado
        pm.DiasPago.Should().Be(0m);    // sin compras, 0 días
    }
}
