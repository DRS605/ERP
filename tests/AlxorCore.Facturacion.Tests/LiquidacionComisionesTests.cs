using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

public class CalculoComisionesTests
{
    private static readonly DateOnly Desde = new(2026, 4, 1);
    private static readonly DateOnly Hasta = new(2026, 6, 30);
    private static readonly Dictionary<Guid, decimal> Nada = [];

    private static FacturaComisionable F(string numero, DateOnly fecha, decimal comision, decimal total = 1210m, bool vigente = true, decimal baseVenta = 1000m) =>
        new(Guid.NewGuid(), numero, fecha, "Cliente", baseVenta, total, vigente, comision);

    [Fact]
    public void Al_facturar_entran_las_facturas_del_periodo_con_toda_su_comision()
    {
        var antes = F("F1", new(2026, 3, 31), 40m);
        var dentro = F("F2", new(2026, 4, 1), 50m);
        var fin = F("F3", new(2026, 6, 30), 30m);
        var despues = F("F4", new(2026, 7, 1), 20m);

        var r = CalculoComisiones.Pendientes([despues, fin, antes, dentro], false, Desde, Hasta, Nada, Nada);

        r.Select(x => x.Numero).Should().Equal("F2", "F3");
        r.Should().OnlyContain(x => x.PorcentajeDevengado == 100m && x.YaLiquidado == 0m);
        r.Sum(x => x.Pendiente).Should().Be(80m);
    }

    [Fact]
    public void Lo_ya_liquidado_no_se_vuelve_a_liquidar()
    {
        var a = F("F1", new(2026, 4, 10), 50m);
        var b = F("F2", new(2026, 5, 10), 30m);

        var r = CalculoComisiones.Pendientes([a, b], false, Desde, Hasta, new Dictionary<Guid, decimal> { [a.FacturaId] = 50m }, Nada);

        r.Should().ContainSingle().Which.Numero.Should().Be("F2");
    }

    [Fact]
    public void Una_factura_liquidada_y_anulada_despues_resta_su_comision_aunque_sea_de_otro_periodo()
    {
        var anulada = F("F1", new(2026, 1, 20), 50m, vigente: false);

        var r = CalculoComisiones.Pendientes([anulada], false, Desde, Hasta, new Dictionary<Guid, decimal> { [anulada.FacturaId] = 50m }, Nada);

        var linea = r.Should().ContainSingle().Subject;
        linea.Comision.Should().Be(0m);
        linea.Base.Should().Be(0m);
        linea.YaLiquidado.Should().Be(50m);
        linea.Pendiente.Should().Be(-50m);
    }

    [Fact]
    public void Una_factura_anulada_que_nunca_se_liquido_no_sale()
    {
        var anulada = F("F1", new(2026, 4, 20), 50m, vigente: false);

        CalculoComisiones.Pendientes([anulada], false, Desde, Hasta, Nada, Nada).Should().BeEmpty();
    }

    [Fact]
    public void Si_la_comision_de_una_factura_liquidada_sube_se_liquida_la_diferencia()
    {
        var f = F("F1", new(2026, 2, 1), 60m);

        var r = CalculoComisiones.Pendientes([f], false, Desde, Hasta, new Dictionary<Guid, decimal> { [f.FacturaId] = 50m }, Nada);

        r.Should().ContainSingle().Which.Pendiente.Should().Be(10m);
    }

    [Fact]
    public void Al_cobrar_se_gana_la_parte_cobrada_hasta_el_fin_del_periodo_de_facturas_anteriores_tambien()
    {
        var vieja = F("F1", new(2026, 2, 1), 100m, total: 1000m);
        var mitad = F("F2", new(2026, 5, 1), 50m, total: 500m);
        var sinCobrar = F("F3", new(2026, 6, 1), 30m, total: 300m);
        var posterior = F("F4", new(2026, 7, 2), 40m, total: 400m);
        var cobrado = new Dictionary<Guid, decimal> { [vieja.FacturaId] = 1000m, [mitad.FacturaId] = 250m, [posterior.FacturaId] = 400m };

        var r = CalculoComisiones.Pendientes([vieja, mitad, sinCobrar, posterior], true, Desde, Hasta, Nada, cobrado);

        r.Select(x => (x.Numero, x.PorcentajeDevengado, x.Pendiente)).Should().Equal(("F1", 100m, 100m), ("F2", 50m, 25m));
    }

    [Fact]
    public void Al_cobrar_lo_cobrado_despues_de_liquidar_se_liquida_en_la_siguiente()
    {
        var f = F("F1", new(2026, 5, 1), 50m, total: 500m);
        var cobrado = new Dictionary<Guid, decimal> { [f.FacturaId] = 500m };

        var r = CalculoComisiones.Pendientes([f], true, Desde, Hasta, new Dictionary<Guid, decimal> { [f.FacturaId] = 25m }, cobrado);

        var linea = r.Should().ContainSingle().Subject;
        linea.YaLiquidado.Should().Be(25m);
        linea.Pendiente.Should().Be(25m);
    }

    [Fact]
    public void Al_cobrar_un_cobro_de_mas_no_da_mas_comision()
    {
        var f = F("F1", new(2026, 5, 1), 50m, total: 500m);

        var r = CalculoComisiones.Pendientes([f], true, Desde, Hasta, Nada, new Dictionary<Guid, decimal> { [f.FacturaId] = 900m });

        r.Should().ContainSingle().Which.Pendiente.Should().Be(50m);
    }

    [Fact]
    public void Un_abono_resta_su_comision_entera_aunque_se_gane_al_cobrar()
    {
        var abono = F("R1", new(2026, 5, 1), -20m, total: -242m, baseVenta: -200m);

        var r = CalculoComisiones.Pendientes([abono], true, Desde, Hasta, Nada, Nada);

        r.Should().ContainSingle().Which.Pendiente.Should().Be(-20m);
    }
}

public class LiquidacionComisionesTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    private static DatosLiquidacionComisiones Datos(bool agente = true, DateOnly? fecha = null, DateOnly? desde = null, DateOnly? hasta = null, string? observaciones = null) =>
        new(Guid.NewGuid(), " Agentes Levante SL ", "AG1", agente, false, fecha ?? new(2026, 7, 5), desde ?? new(2026, 4, 1), hasta ?? new(2026, 6, 30), observaciones);

    private static ComisionPendiente P(string numero, decimal pendiente, decimal ya = 0m) =>
        new(Guid.NewGuid(), numero, new(2026, 5, 1), "Cliente", 1000m, pendiente + ya, 100m, ya, pendiente);

    private static LiquidacionComisiones Emitida(params ComisionPendiente[] p) =>
        LiquidacionComisiones.Emitir(Empresa, Datos(), 7, p.Length == 0 ? [P("F1", 50m), P("F2", 30m)] : p, Reloj).Valor;

    [Fact]
    public void Emitir_congela_las_facturas_en_orden_y_numera_por_ejercicio()
    {
        var l = Emitida(P("F2", 30m), P("F1", 50m), P("F3", -10m, ya: 10m));

        l.NumeroCompleto.Should().Be("LC-2026-00007");
        l.Ejercicio.Should().Be(2026);
        l.ComercialNombre.Should().Be("Agentes Levante SL");
        l.Estado.Should().Be(EstadoLiquidacionComisiones.Emitida);
        l.Lineas.Select(x => (x.Orden, x.FacturaNumero)).Should().Equal((1, "F2"), (2, "F1"), (3, "F3"));
        l.Importe.Should().Be(70m);
        l.BaseVenta.Should().Be(3000m);
        l.CreadoEn.Should().Be(Reloj.AhoraUtc);
    }

    [Fact]
    public void Emitir_sin_nada_pendiente_falla()
    {
        LiquidacionComisiones.Emitir(Empresa, Datos(), 1, [], Reloj).Error.Codigo.Should().Be("liquidacion_comisiones.vacia");
    }

    [Fact]
    public void Emitir_con_el_periodo_al_reves_falla()
    {
        LiquidacionComisiones.Emitir(Empresa, Datos(desde: new(2026, 7, 1), hasta: new(2026, 6, 1)), 1, [P("F1", 1m)], Reloj)
            .Error.Codigo.Should().Be("liquidacion_comisiones.periodo");
    }

    [Fact]
    public void Emitir_con_fecha_anterior_al_periodo_falla()
    {
        LiquidacionComisiones.Emitir(Empresa, Datos(fecha: new(2026, 3, 31)), 1, [P("F1", 1m)], Reloj)
            .Error.Codigo.Should().Be("liquidacion_comisiones.fecha");
    }

    [Fact]
    public void Emitir_con_una_factura_repetida_falla()
    {
        var p = P("F1", 10m);
        LiquidacionComisiones.Emitir(Empresa, Datos(), 1, [p, p], Reloj).Error.Codigo.Should().Be("liquidacion_comisiones.factura_repetida");
    }

    [Fact]
    public void Emitir_con_observaciones_largas_falla()
    {
        LiquidacionComisiones.Emitir(Empresa, Datos(observaciones: new string('x', LiquidacionComisiones.LongitudMaximaObservaciones + 1)), 1, [P("F1", 1m)], Reloj)
            .Error.Codigo.Should().Be("liquidacion_comisiones.observaciones_largas");
    }

    [Fact]
    public void Anotar_la_factura_del_agente_la_vincula_una_sola_vez()
    {
        var l = Emitida();
        var gasto = Guid.NewGuid();

        l.AnotarFacturaAgente(gasto, " AG-12 ").EsCorrecto.Should().BeTrue();
        l.GastoId.Should().Be(gasto);
        l.NumeroFacturaAgente.Should().Be("AG-12");
        l.AnotarFacturaAgente(Guid.NewGuid(), "AG-13").Error.Codigo.Should().Be("liquidacion_comisiones.ya_facturada");
    }

    [Fact]
    public void Un_vendedor_de_la_casa_no_factura_sus_comisiones()
    {
        var l = LiquidacionComisiones.Emitir(Empresa, Datos(agente: false), 1, [P("F1", 10m)], Reloj).Valor;

        l.ComprobarFacturaAgente(null).Error.Codigo.Should().Be("liquidacion_comisiones.no_agente");
    }

    [Fact]
    public void Una_liquidacion_a_favor_de_la_empresa_no_se_factura()
    {
        var l = Emitida(P("F1", -40m, ya: 40m));

        l.ComprobarFacturaAgente(null).Error.Codigo.Should().Be("liquidacion_comisiones.a_favor_empresa");
    }

    [Fact]
    public void Quitar_la_factura_del_agente_solo_si_es_la_suya_y_sigue_emitida()
    {
        var l = Emitida();
        var gasto = Guid.NewGuid();
        l.AnotarFacturaAgente(gasto, "AG-1");

        l.QuitarFacturaAgente(Guid.NewGuid()).Should().BeFalse();
        l.QuitarFacturaAgente(gasto).Should().BeTrue();
        l.GastoId.Should().BeNull();
        l.NumeroFacturaAgente.Should().BeNull();
    }

    [Fact]
    public void Anular_pide_motivo_y_no_se_repite()
    {
        var l = Emitida();
        var gasto = Guid.NewGuid();
        l.AnotarFacturaAgente(gasto, "AG-1");

        l.Anular("  ", Reloj).Error.Codigo.Should().Be("liquidacion_comisiones.sin_motivo");
        l.Anular("Error en el periodo", Reloj).EsCorrecto.Should().BeTrue();
        l.Estado.Should().Be(EstadoLiquidacionComisiones.Anulada);
        l.MotivoAnulacion.Should().Be("Error en el periodo");
        l.AnuladaEn.Should().Be(Reloj.AhoraUtc);
        l.Anular("Otra vez", Reloj).Error.Codigo.Should().Be("liquidacion_comisiones.anulada");

        // La factura se anula aparte (con la liquidación): no se desvincula, queda como histórico.
        l.QuitarFacturaAgente(gasto).Should().BeFalse();
        l.GastoId.Should().Be(gasto);
        l.AnotarFacturaAgente(Guid.NewGuid(), null).Error.Codigo.Should().Be("liquidacion_comisiones.anulada");
    }
}
