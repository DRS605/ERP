using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using AlxorCore.Nucleo.Consultas;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

public class ResumenesFiscalesTests
{
    private static readonly Guid Empresa = Guid.NewGuid();

    private static FacturaResumen Factura(DateOnly fecha, decimal baseImp, decimal cuota, decimal retencion = 0m, string estado = "Emitida") =>
        new(Guid.NewGuid(), "FA2026/0001", fecha, fecha, "Cliente", "B12345674", baseImp, cuota, retencion, baseImp + cuota - retencion, estado, "Ordinaria", Guid.NewGuid());

    private static GastoDto Gasto(DateOnly fecha, decimal baseImp, decimal cuota, string estado = "Registrado") =>
        new(Guid.NewGuid(), null, "Proveedor", "Concepto", fecha, baseImp, "IVA21", 21m, cuota, 0m, 0m, baseImp + cuota, estado);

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
        public Task<IReadOnlyList<TotalCentroGasto>> TotalesPorCentroAsync(Guid e, DateOnly? d, DateOnly? h, CancellationToken ct = default) => Task.FromResult<IReadOnlyList<TotalCentroGasto>>([]);
    }

    private static GenerarResumenesFiscales Caso(IReadOnlyList<FacturaResumen> facturas, IReadOnlyList<GastoDto> gastos) =>
        new(new FakeFacturas(facturas), new FakeGastos(gastos));

    [Fact]
    public async Task El_303_es_iva_repercutido_menos_soportado_del_trimestre()
    {
        var caso = Caso(
            [Factura(new DateOnly(2026, 2, 10), 1000m, 210m)],
            [Gasto(new DateOnly(2026, 3, 5), 400m, 84m)]);

        var resumen = await caso.EjecutarAsync(Empresa, 2026, 1);

        resumen.Modelo303.IvaDevengadoBase.Should().Be(1000m);
        resumen.Modelo303.IvaDevengadoCuota.Should().Be(210m);
        resumen.Modelo303.IvaDeducibleBase.Should().Be(400m);
        resumen.Modelo303.IvaDeducibleCuota.Should().Be(84m);
        resumen.Modelo303.Resultado.Should().Be(126m); // 210 - 84
    }

    [Fact]
    public async Task El_303_y_el_130_no_cuentan_gastos_anulados_ni_pendientes_de_aprobacion()
    {
        var caso = Caso(
            [Factura(new DateOnly(2026, 2, 10), 1000m, 210m)],
            [
                Gasto(new DateOnly(2026, 3, 5), 400m, 84m),
                Gasto(new DateOnly(2026, 3, 6), 2000m, 420m, "Anulado"),
                Gasto(new DateOnly(2026, 3, 7), 3000m, 630m, "PendienteAprobacion"),
            ]);

        var resumen = await caso.EjecutarAsync(Empresa, 2026, 1);

        resumen.Modelo303.IvaDeducibleBase.Should().Be(400m);
        resumen.Modelo303.IvaDeducibleCuota.Should().Be(84m);
        resumen.Modelo130.GastosAcumulados.Should().Be(400m);
    }

    [Fact]
    public async Task El_303_solo_toma_las_fechas_del_trimestre_pedido()
    {
        var caso = Caso(
            [
                Factura(new DateOnly(2026, 2, 10), 1000m, 210m), // T1
                Factura(new DateOnly(2026, 5, 10), 500m, 105m),  // T2
            ],
            []);

        var t1 = await caso.EjecutarAsync(Empresa, 2026, 1);
        var t2 = await caso.EjecutarAsync(Empresa, 2026, 2);

        t1.Modelo303.IvaDevengadoCuota.Should().Be(210m);
        t2.Modelo303.IvaDevengadoCuota.Should().Be(105m);
    }

    [Fact]
    public async Task Lo_entregado_en_un_trimestre_y_facturado_en_el_siguiente_va_en_el_de_la_entrega()
    {
        var caso = Caso(
            [
                Factura(new DateOnly(2026, 4, 3), 1000m, 210m, retencion: 150m) with { FechaOperacion = new DateOnly(2026, 3, 31), FechaDevengo = new DateOnly(2026, 3, 31) },
                Factura(new DateOnly(2026, 2, 10), 100m, 21m),
                Factura(new DateOnly(2026, 5, 10), 500m, 105m),
            ],
            []);

        var t1 = await caso.EjecutarAsync(Empresa, 2026, 1);
        var t2 = await caso.EjecutarAsync(Empresa, 2026, 2);

        (t1.Modelo303.IvaDevengadoBase, t1.Modelo303.IvaDevengadoCuota).Should().Be((1100m, 231m));
        (t1.Modelo303.FacturasDeOtraFecha, t1.Modelo303.CuotaDeOtraFecha, t1.Modelo303.FacturasDeOtroTrimestre).Should().Be((1, 210m, 0));
        (t1.Modelo130.IngresosAcumulados, t1.Modelo130.RetencionesAcumuladas).Should().Be((1100m, 150m));

        (t2.Modelo303.IvaDevengadoBase, t2.Modelo303.IvaDevengadoCuota).Should().Be((500m, 105m));
        (t2.Modelo303.FacturasDeOtraFecha, t2.Modelo303.FacturasDeOtroTrimestre, t2.Modelo303.CuotaDeOtroTrimestre).Should().Be((0, 1, 210m));
    }

    [Fact]
    public async Task El_130_aplica_el_20_por_ciento_al_rendimiento_menos_retenciones()
    {
        var caso = Caso(
            [Factura(new DateOnly(2026, 2, 10), 1000m, 210m, retencion: 50m)],
            [Gasto(new DateOnly(2026, 3, 5), 400m, 84m)]);

        var resumen = await caso.EjecutarAsync(Empresa, 2026, 1);
        var m = resumen.Modelo130;

        m.IngresosAcumulados.Should().Be(1000m);
        m.GastosAcumulados.Should().Be(400m);
        m.RendimientoAcumulado.Should().Be(600m);
        m.PagoFraccionadoBruto.Should().Be(120m); // 20% de 600
        m.RetencionesAcumuladas.Should().Be(50m);
        m.PagosAnteriores.Should().Be(0m);
        m.Resultado.Should().Be(70m); // 120 - 50 - 0
    }

    [Fact]
    public async Task El_130_es_acumulativo_y_descuenta_los_pagos_de_trimestres_anteriores()
    {
        var caso = Caso(
            [
                Factura(new DateOnly(2026, 2, 10), 1000m, 210m), // T1
                Factura(new DateOnly(2026, 5, 10), 1000m, 210m), // T2
            ],
            []);

        var t2 = await caso.EjecutarAsync(Empresa, 2026, 2);
        var m = t2.Modelo130;

        m.IngresosAcumulados.Should().Be(2000m);
        m.RendimientoAcumulado.Should().Be(2000m);
        m.PagoFraccionadoBruto.Should().Be(400m); // 20% de 2000 acumulado
        m.PagosAnteriores.Should().Be(200m);       // el T1 ya ingresó 20% de 1000
        m.Resultado.Should().Be(200m);             // 400 - 0 - 200
    }

    [Fact]
    public async Task El_130_nunca_es_negativo()
    {
        var caso = Caso(
            [Factura(new DateOnly(2026, 2, 10), 100m, 21m, retencion: 1000m)],
            []);

        var resumen = await caso.EjecutarAsync(Empresa, 2026, 1);
        resumen.Modelo130.Resultado.Should().Be(0m);
    }

    [Fact]
    public async Task Las_facturas_anuladas_no_cuentan()
    {
        var caso = Caso([Factura(new DateOnly(2026, 2, 10), 1000m, 210m), Factura(new DateOnly(2026, 2, 12), 300m, 63m, estado: "Anulada")], []);

        var resumen = await caso.EjecutarAsync(Empresa, 2026, 1);
        resumen.Modelo303.IvaDevengadoBase.Should().Be(1000m);
        resumen.Modelo303.IvaDevengadoCuota.Should().Be(210m);
    }

    [Fact]
    public async Task Rectificar_no_toca_el_trimestre_declarado_y_la_diferencia_va_en_el_de_la_rectificativa()
    {
        var original = Factura(new DateOnly(2026, 2, 10), 1000m, 210m, retencion: 150m, estado: "Rectificada");
        var rectificativa = Factura(new DateOnly(2026, 4, 20), 800m, 168m, retencion: 120m) with { Tipo = "Rectificativa", RectificaFacturaId = original.Id, SustituyeA = original.Id };
        var caso = Caso([original, rectificativa, Factura(new DateOnly(2026, 5, 1), 300m, 63m)], []);

        var primero = await caso.EjecutarAsync(Empresa, 2026, 1);
        primero.Modelo303.Should().BeEquivalentTo(new { IvaDevengadoBase = 1000m, IvaDevengadoCuota = 210m, RectificativasBase = 0m, RectificativasCuota = 0m });
        primero.Modelo130.IngresosAcumulados.Should().Be(1000m);

        var segundo = await caso.EjecutarAsync(Empresa, 2026, 2);
        segundo.Modelo303.Should().BeEquivalentTo(new { IvaDevengadoBase = 100m, IvaDevengadoCuota = 21m, RectificativasBase = -200m, RectificativasCuota = -42m });
        segundo.Modelo130.IngresosAcumulados.Should().Be(1100m);
        segundo.Modelo130.RetencionesAcumuladas.Should().Be(120m);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    public async Task Trimestre_fuera_de_rango_es_error(int trimestre)
    {
        var caso = Caso([], []);
        var accion = async () => await caso.EjecutarAsync(Empresa, 2026, trimestre);
        await accion.Should().ThrowAsync<ArgumentOutOfRangeException>();
    }

    [Fact]
    public async Task El_igic_se_liquida_aparte_y_no_entra_en_el_303()
    {
        var febrero = new DateOnly(2026, 2, 10);
        var caso = Caso(
            [
                Factura(febrero, 1000m, 210m),
                Factura(febrero, 500m, 35m) with { BaseIgic = 500m, CuotaIgic = 35m, SoloIgic = true },
                // Una factura con los dos: 100 € al 21 % y 200 € al 7 %.
                Factura(febrero, 300m, 35m) with { BaseIgic = 200m, CuotaIgic = 14m },
                Factura(new DateOnly(2026, 5, 1), 900m, 63m) with { BaseIgic = 900m, CuotaIgic = 63m, SoloIgic = true },
            ],
            [Gasto(febrero, 400m, 84m), Gasto(febrero, 100m, 3m) with { CodigoIva = "IGIC3", PorcentajeIva = 3m }]);

        var r = await caso.EjecutarAsync(Empresa, 2026, 1);

        (r.Modelo303.IvaDevengadoBase, r.Modelo303.IvaDevengadoCuota).Should().Be((1100m, 231m));
        (r.Modelo303.IvaDeducibleBase, r.Modelo303.IvaDeducibleCuota).Should().Be((400m, 84m));
        r.Igic.Should().Be(new ResumenIgicDto(new DateOnly(2026, 1, 1), new DateOnly(2026, 3, 31), 700m, 49m, 100m, 3m, 46m));
    }

    [Fact]
    public async Task Sin_operaciones_con_igic_no_hay_liquidacion()
    {
        var r = await Caso([Factura(new DateOnly(2026, 2, 10), 1000m, 210m)], []).EjecutarAsync(Empresa, 2026, 1);

        r.Igic.Should().BeNull();
    }
}
