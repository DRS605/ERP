using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Consultas;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Tesoreria.Aplicacion;
using AlxorCore.Tesoreria.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

/// <summary>UI-1c2: ventas por cliente y compras por proveedor del ejercicio, frente al anterior, con lo pendiente.</summary>
public class ActividadTercerosTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Ana = Guid.NewGuid();
    private static readonly Guid Luis = Guid.NewGuid();

    private static FacturaResumen Factura(Guid? cliente, string numero, DateOnly fecha, decimal baseImponible, string estado = "Emitida", string tipo = "Ordinaria") =>
        new(Guid.NewGuid(), numero, fecha, fecha.AddDays(30), "Cliente", null, baseImponible, baseImponible * 0.21m, 0m, baseImponible * 1.21m, estado, tipo, cliente);

    private static GastoDto Gasto(Guid proveedor, string? numero, DateOnly fecha, decimal baseImponible, string estado = "Registrado") =>
        new(Guid.NewGuid(), proveedor, "Proveedor", "Abono", fecha, baseImponible, "IVA21", 21m, baseImponible * 0.21m, 0m, 0m, baseImponible * 1.21m, estado,
            NumeroFacturaProveedor: numero);

    private sealed class Reloj(DateOnly hoy) : IReloj
    {
        public DateTimeOffset AhoraUtc => new(hoy.ToDateTime(new TimeOnly(10, 0)), TimeSpan.Zero);
    }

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

    private sealed class FakeTesoreria(TipoDocumentoTesoreria tipoEsperado, IReadOnlyDictionary<Guid, decimal> liquidado) : IConsultaTesoreria
    {
        public Task<decimal> TotalLiquidadoAsync(TipoDocumentoTesoreria tipo, CancellationToken ct = default) => Task.FromResult(0m);
        public Task<decimal> TotalEnBancoAsync(TipoDocumentoTesoreria tipo, CancellationToken ct = default) => Task.FromResult(0m);
        public Task<IReadOnlyList<MovimientoDto>> ListarPorPeriodoAsync(Guid empresaId, DateOnly desde, DateOnly hasta, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyList<MovimientoDto>>([]);
        public Task<IReadOnlyDictionary<Guid, decimal>> LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default) =>
            Task.FromResult(tipo == tipoEsperado ? liquidado : new Dictionary<Guid, decimal>());
        public Task<IReadOnlyDictionary<Guid, decimal>> LiquidadoPorDocumentosAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, DateOnly hasta, CancellationToken ct = default) =>
            LiquidadoPorDocumentosAsync(tipo, documentoIds, ct);

        public Task<IReadOnlyDictionary<Guid, decimal>> LiquidadoDivisaPorDocumentosAsync(TipoDocumentoTesoreria tipo, IReadOnlyCollection<Guid> documentoIds, CancellationToken ct = default) =>
            Task.FromResult<IReadOnlyDictionary<Guid, decimal>>(new Dictionary<Guid, decimal>());
    }

    private static ConsultarActividadTerceros Caso(
        DateOnly hoy, IReadOnlyList<FacturaResumen>? facturas = null, IReadOnlyList<GastoDto>? gastos = null,
        TipoDocumentoTesoreria tipo = TipoDocumentoTesoreria.Factura, IReadOnlyDictionary<Guid, decimal>? liquidado = null) =>
        new(new FakeFacturas(facturas ?? []), new FakeGastos(gastos ?? []), new FakeTesoreria(tipo, liquidado ?? new Dictionary<Guid, decimal>()), new Reloj(hoy));

    [Fact]
    public async Task Suma_las_ventas_del_ejercicio_hasta_hoy_y_las_del_anterior_hasta_la_misma_fecha_y_completo()
    {
        var caso = Caso(new DateOnly(2026, 6, 30), [
            Factura(Ana, "FA2026/3", new DateOnly(2026, 6, 15), 1000m),
            Factura(Ana, "FA2026/9", new DateOnly(2026, 7, 2), 999m),            // posterior a hoy: no cuenta aún
            Factura(Ana, "FA2025/4", new DateOnly(2025, 6, 30), 400m),           // mismo día del año anterior: entra
            Factura(Ana, "FA2025/8", new DateOnly(2025, 11, 3), 600m),           // solo en el anterior completo
            Factura(Ana, "FA2026/5", new DateOnly(2026, 3, 1), 300m, "Anulada"), // anulada: fuera
            Factura(Ana, "RA2026/1", new DateOnly(2026, 6, 20), -100m, tipo: "Rectificativa"),
            Factura(Luis, "FA2026/2", new DateOnly(2026, 2, 1), 50m),
            Factura(null, "FS2026/1", new DateOnly(2026, 2, 1), 70m, tipo: "Simplificada"), // ticket sin cliente
            Factura(Guid.NewGuid(), "FA2024/1", new DateOnly(2024, 5, 1), 80m),  // solo años anteriores: no sale
        ]);

        var r = (await caso.TodosAsync(Empresa, LadoActividad.Clientes, null)).Valor;

        r.Ejercicio.Should().Be(2026);
        r.Hasta.Should().Be(new DateOnly(2026, 6, 30));
        r.Terceros.Select(t => t.TerceroId).Should().Equal(Ana, Luis);
        var ana = r.Terceros[0];
        ana.Documentos.Should().Be(2);
        ana.Base.Should().Be(900m);
        ana.Total.Should().Be(1089m);
        ana.BaseAnteriorMismoPeriodo.Should().Be(400m);
        ana.BaseAnterior.Should().Be(1000m);
        ana.UltimoDocumento.Should().Be(new DateOnly(2026, 7, 2));
        r.Base.Should().Be(950m);
        r.BaseAnterior.Should().Be(1000m);
    }

    [Fact]
    public async Task Un_ejercicio_pasado_se_mira_completo()
    {
        var caso = Caso(new DateOnly(2026, 6, 30), [
            Factura(Ana, "FA2025/8", new DateOnly(2025, 11, 3), 600m),
            Factura(Ana, "FA2024/2", new DateOnly(2024, 12, 31), 200m),
        ]);

        var r = (await caso.TodosAsync(Empresa, LadoActividad.Clientes, 2025)).Valor;

        r.Hasta.Should().Be(new DateOnly(2025, 12, 31));
        r.Terceros.Should().ContainSingle().Which.Should().Match<ActividadTerceroResumenDto>(t =>
            t.Base == 600m && t.BaseAnteriorMismoPeriodo == 200m && t.BaseAnterior == 200m);
        (await caso.TodosAsync(Empresa, LadoActividad.Clientes, 1999)).EsCorrecto.Should().BeFalse();
    }

    [Fact]
    public async Task El_29_de_febrero_compara_con_el_28_del_anterior()
    {
        var caso = Caso(new DateOnly(2028, 2, 29), [
            Factura(Ana, "FA2027/1", new DateOnly(2027, 2, 28), 100m),
            Factura(Ana, "FA2027/2", new DateOnly(2027, 3, 1), 50m),
        ]);

        var r = (await caso.TodosAsync(Empresa, LadoActividad.Clientes, null)).Valor;

        r.Terceros.Single().BaseAnteriorMismoPeriodo.Should().Be(100m);
    }

    [Fact]
    public async Task Un_cliente_da_la_variacion_lo_pendiente_de_cobro_y_sus_ultimas_facturas()
    {
        var cobrada = Factura(Ana, "FA2026/1", new DateOnly(2026, 1, 10), 100m);
        var aMedias = Factura(Ana, "FA2026/2", new DateOnly(2026, 2, 10), 200m);
        var anulada = Factura(Ana, "FA2026/3", new DateOnly(2026, 3, 10), 300m, "Anulada");
        var facturas = new List<FacturaResumen>
        {
            cobrada, aMedias, anulada,
            Factura(Ana, "FA2026/4", new DateOnly(2026, 4, 10), 400m),
            Factura(Ana, "FA2026/5", new DateOnly(2026, 5, 10), 500m),
            Factura(Ana, "FA2026/6", new DateOnly(2026, 5, 10), 600m),
            Factura(Ana, "FA2025/1", new DateOnly(2025, 3, 1), 1000m),
            Factura(Luis, "FA2026/7", new DateOnly(2026, 6, 1), 999m),
        };
        var caso = Caso(new DateOnly(2026, 6, 30), facturas, liquidado: new Dictionary<Guid, decimal> { [cobrada.Id] = 121m, [aMedias.Id] = 42m });

        var r = (await caso.TerceroAsync(Empresa, LadoActividad.Clientes, Ana, null)).Valor;

        r.Documentos.Should().Be(5);
        r.Base.Should().Be(1800m);
        r.BaseAnteriorMismoPeriodo.Should().Be(1000m);
        r.Variacion.Should().Be(80m);
        // Pendiente de todas sus facturas, también las del año anterior: 242 − 42 de la segunda, 484 + 605 + 726
        // de las tres últimas y 1.210 de la de 2025; la cobrada y la anulada no cuentan.
        r.Pendiente.Should().Be(3225m);
        r.DocumentosPendientes.Should().Be(5);
        r.UltimoDocumento.Should().Be(new DateOnly(2026, 5, 10));
        r.Recientes.Select(d => d.Numero).Should().Equal("FA2026/6", "FA2026/5", "FA2026/4", "FA2026/3", "FA2026/2");
        r.Recientes.Single(d => d.Numero == "FA2026/3").Should().Match<DocumentoRecienteDto>(d => d.Estado == "Anulada" && d.Pendiente == 0m);
        r.Recientes.Single(d => d.Numero == "FA2026/2").Pendiente.Should().Be(200m);

        var nuevo = (await caso.TerceroAsync(Empresa, LadoActividad.Clientes, Guid.NewGuid(), null)).Valor;
        nuevo.Documentos.Should().Be(0);
        nuevo.Variacion.Should().BeNull();
        nuevo.Recientes.Should().BeEmpty();
        nuevo.UltimoDocumento.Should().BeNull();
    }

    [Fact]
    public async Task Las_compras_salen_de_los_gastos_registrados_con_lo_pendiente_de_pago()
    {
        var pagado = Gasto(Ana, "F-1", new DateOnly(2026, 1, 5), 100m);
        var gastos = new List<GastoDto>
        {
            pagado,
            Gasto(Ana, null, new DateOnly(2026, 2, 5), 200m),
            Gasto(Ana, "F-3", new DateOnly(2026, 3, 5), 300m, "Anulado"),
            Gasto(Ana, "F-4", new DateOnly(2026, 4, 5), 400m, "PendienteAprobacion"),
            Gasto(Ana, "F-0", new DateOnly(2025, 2, 1), 50m),
        };
        var caso = Caso(new DateOnly(2026, 6, 30), gastos: gastos, tipo: TipoDocumentoTesoreria.Gasto,
            liquidado: new Dictionary<Guid, decimal> { [pagado.Id] = 121m });

        var lista = (await caso.TodosAsync(Empresa, LadoActividad.Proveedores, null)).Valor;
        lista.Lado.Should().Be(LadoActividad.Proveedores);
        lista.Terceros.Should().ContainSingle().Which.Should().Match<ActividadTerceroResumenDto>(t =>
            t.TerceroId == Ana && t.Documentos == 2 && t.Base == 300m && t.BaseAnteriorMismoPeriodo == 50m);

        var r = (await caso.TerceroAsync(Empresa, LadoActividad.Proveedores, Ana, null)).Valor;
        r.Pendiente.Should().Be(302.5m);
        r.Variacion.Should().Be(500m);
        r.Recientes.Select(d => (d.Numero, d.Concepto, d.Estado)).Should().Equal(
            ("F-4", "Abono", "PendienteAprobacion"), ("F-3", "Abono", "Anulado"), ("", "Abono", "Registrado"), ("F-1", "Abono", "Registrado"), ("F-0", "Abono", "Registrado"));
    }
}
