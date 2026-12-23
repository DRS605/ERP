using AlxorCore.Compras.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Compras.Tests;

/// <summary>Cuándo y cuánto reponer, y cómo se reparte entre los almacenes sin pedir dos veces lo mismo.</summary>
public sealed class ReposicionTests
{
    private static readonly Guid General = Guid.NewGuid();
    private static readonly Guid Tienda = Guid.NewGuid();
    private static readonly Guid Feria = Guid.NewGuid();

    private static SituacionStock Hay(decimal fisico, decimal ventas = 0m, decimal porRecibir = 0m, decimal consumo = 0m) =>
        new() { Fisico = fisico, Ventas = ventas, PorRecibir = porRecibir, ConsumoDiario = consumo };

    [Fact]
    public void El_minimo_manda_si_es_mayor_que_el_punto_de_pedido()
    {
        PropuestaReposicion.Calcular(Hay(12m), new(Minimo: 25m, StockSeguridad: 5m)).Should().Be(new PropuestaReposicion(5m, 25m, 13m, MotivoReposicion.BajoMinimo));
        PropuestaReposicion.Calcular(Hay(30m, consumo: 4m), new(Minimo: 25m, StockSeguridad: 5m, PlazoDias: 7)).Should().Be(new PropuestaReposicion(33m, 33m, 3m, MotivoReposicion.PuntoPedido));
        PropuestaReposicion.Calcular(Hay(30m, consumo: 4m), new(PuntoPedido: 10m, StockSeguridad: 5m, PlazoDias: 7)).HayQueReponer.Should().BeFalse("el punto de pedido puesto a mano manda sobre el calculado");
    }

    [Fact]
    public void Repone_hasta_el_maximo_y_cuenta_lo_que_viene_y_lo_que_se_va()
    {
        var regla = new ReglaReposicion(Minimo: 25m, Maximo: 100m);
        PropuestaReposicion.Calcular(Hay(12m), regla).Cantidad.Should().Be(88m);
        PropuestaReposicion.Calcular(Hay(26m), regla).HayQueReponer.Should().BeFalse();
        PropuestaReposicion.Calcular(Hay(12m, porRecibir: 5m), regla).Cantidad.Should().Be(83m);
        PropuestaReposicion.Calcular(Hay(12m, porRecibir: 88m), regla).HayQueReponer.Should().BeFalse();
        PropuestaReposicion.Calcular(Hay(60m, ventas: 40m), regla).Should().Be(new PropuestaReposicion(0m, 25m, 80m, MotivoReposicion.BajoMinimo));
        PropuestaReposicion.Calcular(Hay(60m) with { NoServible = 50m, Reservado = 4m }, regla).Cantidad.Should().Be(94m);
    }

    [Fact]
    public void Lo_que_viene_de_otro_almacen_cuenta_donde_llega_y_lo_preparado_no_se_vuelve_a_proponer()
    {
        var regla = new ReglaReposicion(Minimo: 10m, Maximo: 50m, AlmacenOrigenId: General);
        var reglas = new Dictionary<Guid, ReglaReposicion> { [Tienda] = regla };

        // 20 ya han salido hacia la tienda: solo le faltan 25, y la empresa tiene lo mismo que tenía.
        var plan = Plan(new() { [General] = Hay(40m), [Tienda] = Hay(5m) with { EnTraspaso = 20m } }, reglas, new(Minimo: 65m));
        plan.Single(s => s.AlmacenId == Tienda).Propuesta.HayQueReponer.Should().BeFalse("con lo que viene pasa del mínimo");
        plan.Single(s => s.AlmacenId is null).Situacion.Previsto.Should().Be(65m);

        // Lo de un traspaso en borrador se descuenta de lo que se propone traer, pero no de lo que la empresa tiene que comprar.
        plan = Plan(new() { [General] = Hay(40m), [Tienda] = Hay(5m) with { TraspasoEnBorrador = 30m } }, reglas, new(Minimo: 100m));
        var tienda = plan.Single(s => s.AlmacenId == Tienda);
        (tienda.Propuesta.Cantidad, tienda.PorPedir, tienda.EnBorrador).Should().Be((45m, 15m, false));
        (plan.Single(s => s.AlmacenId is null) is { EnBorrador: false, PorPedir: 55m }).Should().BeTrue();
        Plan(new() { [General] = Hay(40m), [Tienda] = Hay(5m) with { TraspasoEnBorrador = 45m } }, reglas).Single(s => s.AlmacenId == Tienda).EnBorrador.Should().BeTrue();
    }

    [Fact]
    public void Sin_niveles_solo_se_repone_lo_que_no_se_puede_servir()
    {
        PropuestaReposicion.Calcular(Hay(0m), ReglaReposicion.Ninguna).HayQueReponer.Should().BeFalse();
        PropuestaReposicion.Calcular(Hay(-4m), ReglaReposicion.Ninguna).HayQueReponer.Should().BeFalse("un stock negativo sin demanda es una entrada sin anotar");
        PropuestaReposicion.Calcular(Hay(5m, ventas: 12m), ReglaReposicion.Ninguna).Should().Be(new PropuestaReposicion(0m, 0m, 7m, MotivoReposicion.SinCubrir));
        PropuestaReposicion.Calcular(Hay(-4m), new(Minimo: 10m)).Cantidad.Should().Be(14m);
        PropuestaReposicion.Calcular(Hay(10m), new(Minimo: 10m)).HayQueReponer.Should().BeFalse("sin máximo ya está donde tiene que estar");
    }

    [Theory]
    [InlineData(10, 38)]   // 38 justos
    [InlineData(11, 36)]   // 37 al alza son 42 y se pasan del máximo: con 36 basta
    [InlineData(47, 6)]    // 1 al alza son 6: por debajo no hay múltiplo
    public void En_multiplos_sin_pasarse_del_maximo_si_se_puede(int fisico, int cantidad)
    {
        var multiplo = fisico == 10 ? 19m : 6m;
        PropuestaReposicion.Calcular(Hay(fisico), new(PuntoPedido: fisico == 47 ? 47m : 12m, Maximo: 48m, Multiplo: multiplo)).Cantidad.Should().Be(cantidad);
    }

    private static IReadOnlyList<SitioReposicion> Plan(Dictionary<Guid, SituacionStock> almacenes, Dictionary<Guid, ReglaReposicion> reglas, ReglaReposicion? empresa = null) =>
        PlanReposicion.Calcular(almacenes, reglas, empresa ?? ReglaReposicion.Ninguna, 0m);

    private static IEnumerable<(Guid?, decimal, MotivoReposicion?, Guid?)> Reponer(IEnumerable<SitioReposicion> plan) =>
        plan.Where(s => s.Propuesta.HayQueReponer).Select(s => (s.AlmacenId, s.Propuesta.Cantidad, s.Propuesta.Motivo, s.AlmacenEntregaId));

    [Fact]
    public void Lo_que_se_trae_de_otro_almacen_lo_tiene_que_tener_ese_otro()
    {
        var reglas = new Dictionary<Guid, ReglaReposicion>
        {
            [General] = new(Minimo: 60m, Maximo: 240m),
            [Tienda] = new(Minimo: 20m, Maximo: 50m, AlmacenOrigenId: General),
            [Feria] = new(Minimo: 10m, AlmacenOrigenId: Tienda),
        };

        // La feria trae 10 de la tienda, la tienda 45 + 10 del general, y el general compra hasta su máximo contándolo.
        Reponer(Plan(new() { [General] = Hay(100m), [Tienda] = Hay(5m) }, reglas)).Should().Equal(
            (Feria, 10m, MotivoReposicion.BajoMinimo, Feria), (Tienda, 55m, MotivoReposicion.ParaTraspasar, Tienda), (General, 195m, MotivoReposicion.BajoMinimo, General));
        Reponer(Plan(new() { [General] = Hay(200m), [Tienda] = Hay(5m) }, reglas)).Select(r => r.Item1).Should().Equal([Feria, Tienda], "al general le sobra");
    }

    [Fact]
    public void Si_el_que_da_no_tiene_niveles_se_compra_lo_que_le_falte()
    {
        var reglas = new Dictionary<Guid, ReglaReposicion> { [Tienda] = new(Minimo: 30m, AlmacenOrigenId: General) };
        var almacenes = new Dictionary<Guid, SituacionStock> { [General] = Hay(10m) };
        Reponer(Plan(almacenes, reglas)).Should().Equal((Tienda, 30m, MotivoReposicion.BajoMinimo, Tienda), (General, 20m, MotivoReposicion.ParaTraspasar, General));

        // Con niveles de empresa sale una sola compra que cubre las dos cosas, entregada donde hace falta.
        Reponer(Plan(almacenes, reglas, new(Minimo: 15m))).Should().Equal((Tienda, 30m, MotivoReposicion.BajoMinimo, Tienda), (null, 20m, MotivoReposicion.BajoMinimo, General));
        Reponer(Plan(almacenes, reglas, new(Minimo: 15m, Maximo: 100m))).Last().Should().Be((null, 90m, MotivoReposicion.BajoMinimo, General));
    }

    [Fact]
    public void Lo_que_se_compra_para_un_almacen_cuenta_en_el_total_de_la_empresa()
    {
        var reglas = new Dictionary<Guid, ReglaReposicion> { [Tienda] = new(Minimo: 20m, Maximo: 50m) };
        var almacenes = new Dictionary<Guid, SituacionStock> { [General] = Hay(40m), [Tienda] = Hay(10m, ventas: 4m) };
        var plan = Plan(almacenes, reglas, new(Minimo: 80m));
        Reponer(plan).Should().Equal((Tienda, 44m, MotivoReposicion.BajoMinimo, Tienda));
        plan[^1].Situacion.Previsto.Should().Be(90m);
        Reponer(Plan(almacenes, reglas, new(Minimo: 80m, Maximo: 100m, PuntoPedido: 95m))).Last().Should().Be((null, 10m, MotivoReposicion.PuntoPedido, (Guid?)null));
    }

    [Fact]
    public void Un_pedido_de_un_almacen_sin_niveles_se_sirve_con_lo_que_haya_en_los_demas()
    {
        var almacenes = new Dictionary<Guid, SituacionStock> { [General] = Hay(100m), [Tienda] = Hay(2m, ventas: 10m) };
        Reponer(Plan(almacenes, [])).Should().BeEmpty();
        almacenes[Tienda] = Hay(2m, ventas: 110m);
        Reponer(Plan(almacenes, [])).Should().Equal((null, 8m, MotivoReposicion.SinCubrir, (Guid?)null));
    }

    [Fact]
    public void Lo_que_esta_en_borrador_no_se_vuelve_a_pedir()
    {
        SitioReposicion Uno(decimal borrador, decimal multiplo = 0m) =>
            Plan(new() { [General] = Hay(10m) with { EnBorrador = borrador } }, [], new(Minimo: 25m, Maximo: 100m, Multiplo: multiplo)).Single();
        (Uno(0m).PorPedir, Uno(0m).EnBorrador).Should().Be((90m, false));
        (Uno(20m).Propuesta.Cantidad, Uno(20m).PorPedir, Uno(20m).EnBorrador).Should().Be((90m, 70m, false));
        (Uno(20m, 12m).Propuesta.Cantidad, Uno(20m, 12m).PorPedir).Should().Be((84m, 72m));
        (Uno(90m).PorPedir, Uno(90m).EnBorrador).Should().Be((90m, true), "si lo está todo, lo que falta, por si no se confirma");

        // El borrador de la tienda ya cuenta en lo que se propone para ella: al total no se le quita otra vez.
        var plan = Plan(new() { [General] = Hay(40m), [Tienda] = Hay(5m) with { EnBorrador = 30m } }, new() { [Tienda] = new(Minimo: 10m, Maximo: 30m) }, new(Minimo: 100m, Maximo: 120m));
        plan.Select(s => (s.AlmacenId, s.Propuesta.Cantidad, s.Situacion.EnBorrador, s.PorPedir)).Should().Equal((Tienda, 25m, 30m, 25m), ((Guid?)null, 50m, 5m, 45m));
    }
}
