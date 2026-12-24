using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>Cartera de pago por vencimientos de los gastos.</summary>
public class CarteraPagosTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly DateOnly Hoy = new(2026, 6, 30);

    private static GastoDto Gasto(Guid id, string proveedor, DateOnly fecha, decimal total, string estado = "Registrado", params VencimientoGastoDto[] plazos) =>
        new(id, Guid.NewGuid(), proveedor, "Compra", fecha, total, "IVA0", 0m, 0m, 0m, 0m, total, estado,
            NumeroFacturaProveedor: "F-1", FechaVencimiento: plazos.Length > 0 ? plazos[^1].Fecha : fecha, Vencimientos: plazos);

    private sealed class Reloj : IReloj
    {
        public DateTimeOffset AhoraUtc => new(Hoy.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero);
    }

    private sealed class FakeGastos(IReadOnlyList<GastoDto> lista) : IConsultaGastos
    {
        public Task<GastoDto?> ObtenerAsync(Guid gastoId, CancellationToken ct = default) => Task.FromResult<GastoDto?>(null);
        public Task<IReadOnlyList<GastoDto>> ListarAsync(Guid empresaId, CancellationToken ct = default) => Task.FromResult(lista);
        public Task<PaginaResultado<GastoDto>> BuscarAsync(Guid e, FiltroGastos f, Paginacion p, CancellationToken ct = default) => throw new NotImplementedException();
        public Task<IReadOnlyList<TotalCentroGasto>> TotalesPorCentroAsync(Guid empresaId, DateOnly? desde, DateOnly? hasta, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<TotalCentroGasto>>([]);
    }

    private sealed class FakeTesoreria(IReadOnlyDictionary<Guid, decimal> pagos) : IConsultaTesoreria
    {
        public Task<decimal> TotalLiquidadoAsync(TipoDocumentoTesoreria tipo, CancellationToken ct = default) => Task.FromResult(0m);
        public Task<decimal> TotalEnBancoAsync(TipoDocumentoTesoreria tipo, CancellationToken ct = default) => Task.FromResult(0m);
        public Task<IReadOnlyList<MovimientoDto>> ListarPorPeriodoAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<MovimientoDto>>([]);
        public Task<IReadOnlyDictionary<Guid, decimal>> LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default) =>
            Task.FromResult(tipo == TipoDocumentoTesoreria.Gasto ? pagos : new Dictionary<Guid, decimal>());

        public Task<IReadOnlyDictionary<Guid, decimal>> LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, DateOnly hasta, CancellationToken ct = default) =>
            LiquidadoPorDocumentosAsync(tipo, documentoIds, ct);

        public Task<IReadOnlyDictionary<Guid, decimal>> LiquidadoDivisaPorDocumentosAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, decimal>>(new Dictionary<Guid, decimal>());
    }

    [Fact]
    public async Task Lista_cada_plazo_pendiente_con_lo_pagado_saldando_los_primeros()
    {
        var g = Guid.NewGuid();
        var caso = new GenerarCarteraPagos(
            new FakeGastos([Gasto(g, "Abonos SL", new DateOnly(2026, 5, 1), 300m, "Registrado",
                new VencimientoGastoDto(1, new DateOnly(2026, 5, 31), 100m),
                new VencimientoGastoDto(2, new DateOnly(2026, 6, 30), 100m),
                new VencimientoGastoDto(3, new DateOnly(2026, 7, 30), 100m))]),
            new FakeTesoreria(new Dictionary<Guid, decimal> { [g] = 120m }),
            new Reloj());

        var c = await caso.EjecutarAsync(Empresa);

        c.ALaFecha.Should().Be(Hoy);
        c.Vencimientos.Select(v => (v.Numero, v.Pendiente)).Should().Equal((2, 80m), (3, 100m));
        c.Vencimientos.Should().OnlyContain(v => v.TotalPlazos == 3 && v.GastoId == g && v.ProveedorNombre == "Abonos SL" && v.NumeroFacturaProveedor == "F-1");
        c.Vencimientos[0].Tramo.Should().Be("Por vencer");
        c.TotalPendiente.Should().Be(180m);
        c.TotalVencido.Should().Be(0m);
    }

    [Fact]
    public async Task Clasifica_por_dias_vencido_y_suma_lo_vencido()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var caso = new GenerarCarteraPagos(
            new FakeGastos([
                Gasto(a, "Zeta", new DateOnly(2026, 3, 1), 50m, "Registrado", new VencimientoGastoDto(1, new DateOnly(2026, 3, 31), 50m)),
                Gasto(b, "Alfa", new DateOnly(2026, 5, 20), 70m)]),
            new FakeTesoreria(new Dictionary<Guid, decimal>()),
            new Reloj());

        var c = await caso.EjecutarAsync(Empresa);

        c.Vencimientos.Select(v => (v.ProveedorNombre, v.DiasVencido, v.Tramo)).Should().Equal(("Zeta", 91, "Más de 90 días"), ("Alfa", 41, "31-60 días"));
        c.TotalVencido.Should().Be(120m);
        // Sin plazos guardados, el gasto vence entero en su fecha de vencimiento.
        c.Vencimientos[1].Should().Match<LineaCarteraPagoDto>(v => v.Numero == 1 && v.TotalPlazos == 1 && v.Fecha == new DateOnly(2026, 5, 20) && v.Importe == 70m);
    }

    [Fact]
    public async Task No_salen_los_anulados_ni_los_pendientes_de_aprobacion_ni_los_pagados()
    {
        var pagado = Guid.NewGuid();
        var caso = new GenerarCarteraPagos(
            new FakeGastos([
                Gasto(Guid.NewGuid(), "A", Hoy, 10m, "Anulado"),
                Gasto(Guid.NewGuid(), "B", Hoy, 10m, "PendienteAprobacion"),
                Gasto(pagado, "C", Hoy, 10m)]),
            new FakeTesoreria(new Dictionary<Guid, decimal> { [pagado] = 10m }),
            new Reloj());

        var c = await caso.EjecutarAsync(Empresa);

        c.Vencimientos.Should().BeEmpty();
        c.TotalPendiente.Should().Be(0m);
    }

    [Fact]
    public async Task Se_puede_limitar_a_un_proveedor()
    {
        var uno = Gasto(Guid.NewGuid(), "Uno", Hoy, 10m);
        var otro = Gasto(Guid.NewGuid(), "Otro", Hoy, 20m);
        var caso = new GenerarCarteraPagos(new FakeGastos([uno, otro]), new FakeTesoreria(new Dictionary<Guid, decimal>()), new Reloj());

        var c = await caso.EjecutarAsync(Empresa, otro.ProveedorId);

        c.Vencimientos.Should().ContainSingle().Which.ProveedorNombre.Should().Be("Otro");
    }
}
