using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Inventario.Tests;

/// <summary>
/// B0-9: la regla con la que salen las ventas, las entregas por albarán y el picking, y la existencia que una venta puede
/// dejar en negativo. B0-14: los lotes caducados no salen solos. A7a: por caducidad o por antigüedad, y con los días de vida
/// que pide la ficha del artículo.
/// </summary>
public class ReglaRepartoTests
{
    private static readonly Guid Central = Guid.NewGuid();
    private static readonly Guid Tienda = Guid.NewGuid();

    private static readonly DateOnly Hoy = new(2027, 3, 10);
    private static readonly CriterioSalida Cualquiera = new(Hoy);
    private static readonly CriterioSalida ParaServir = new(Hoy, QueLotes.ParaServir);

    private static HuecoStock Hueco(decimal cantidad, string? lote = null, DateOnly? caducidad = null, Guid? almacen = null, string? ubicacion = null, DateOnly? entrada = null) =>
        new(almacen ?? Central, ubicacion is null ? null : Guid.NewGuid(), ubicacion, lote, caducidad, cantidad, entrada);

    [Fact]
    public void Sale_antes_lo_que_antes_caduca_y_lo_que_no_caduca_al_final()
    {
        var sinCaducidad = Hueco(10m);
        var tarde = Hueco(5m, "L-TARDE", new DateOnly(2027, 6, 1));
        var pronto = Hueco(5m, "L-PRONTO", new DateOnly(2027, 1, 1));

        var tramos = ReglaReparto.Repartir([sinCaducidad, tarde, pronto], 12m, Cualquiera);

        tramos.Select(t => (t.Hueco, t.Cantidad)).Should().Equal((pronto, 5m), (tarde, 5m), (sinCaducidad, 2m));
    }

    [Fact]
    public void A_igual_caducidad_manda_el_almacen_preferente_y_despues_la_ubicacion()
    {
        var tiendaB = Hueco(3m, almacen: Tienda, ubicacion: "B-01");
        var centralB = Hueco(3m, ubicacion: "B-01");
        var centralA = Hueco(3m, ubicacion: "A-01");

        var tramos = ReglaReparto.Repartir([tiendaB, centralB, centralA], 7m, Cualquiera, Central);

        tramos.Select(t => t.Hueco).Should().Equal(centralA, centralB, tiendaB);
        tramos.Select(t => t.Cantidad).Should().Equal(3m, 3m, 1m);
    }

    [Fact]
    public void Ignora_los_huecos_vacios_o_en_negativo_y_no_inventa_stock()
    {
        var negativo = Hueco(-4m);
        var vacio = Hueco(0m, "L0");
        var bueno = Hueco(2m, "L1");

        var tramos = ReglaReparto.Repartir([negativo, vacio, bueno], 5m, Cualquiera);

        tramos.Should().ContainSingle().Which.Should().Be(new TramoSalida(bueno, 2m));
        ReglaReparto.Repartir([bueno], 0m, Cualquiera).Should().BeEmpty();
    }

    [Fact]
    public void Para_servir_salta_los_lotes_caducados_pero_no_el_que_caduca_ese_dia()
    {
        var caducado = Hueco(4m, "L-VIEJO", Hoy.AddDays(-1));
        var caducaHoy = Hueco(3m, "L-HOY", Hoy);
        var bueno = Hueco(5m, "L-BUENO", Hoy.AddDays(30));

        var tramos = ReglaReparto.Repartir([caducado, caducaHoy, bueno], 6m, ParaServir);

        tramos.Select(t => (t.Hueco, t.Cantidad)).Should().Equal((caducaHoy, 3m), (bueno, 3m));
        ReglaReparto.Fuera([caducado, caducaHoy, bueno, Hueco(-2m, "L-NEG", Hoy.AddDays(-5))], ParaServir).Should().Be(new StockFuera(4m, 0m, null));
        ReglaReparto.Repartir([caducado, bueno], 6m, new CriterioSalida(Hoy, QueLotes.SinCaducar)).Should().ContainSingle().Which.Hueco.Should().Be(bueno);
    }

    [Fact]
    public void Una_merma_reparte_tambien_los_caducados()
    {
        var caducado = Hueco(4m, "L-VIEJO", new DateOnly(2020, 1, 1));

        ReglaReparto.Repartir([caducado], 2m, Cualquiera).Should().ContainSingle().Which.Cantidad.Should().Be(2m);
        ParaServir.Caducado(Hueco(1m)).Should().BeFalse("un hueco sin caducidad no caduca");
        ParaServir.Sale(Hueco(1m, "L-SIN-FECHA")).Should().BeTrue();
    }

    [Fact]
    public void Si_solo_queda_stock_caducado_el_reparto_no_cubre_nada()
    {
        var caducado = Hueco(9m, "L-VIEJO", Hoy.AddDays(-3));

        ReglaReparto.Repartir([caducado], 5m, ParaServir).Should().BeEmpty();
        ReglaReparto.Fuera([caducado], ParaServir).Total.Should().Be(9m);
    }

    [Fact]
    public void No_se_sirve_un_lote_al_que_le_quedan_menos_dias_de_los_que_pide_el_articulo()
    {
        var criterio = ParaServir with { DiasMinimosVida = 30 };
        var caducado = Hueco(1m, "L-VIEJO", Hoy.AddDays(-1));
        var justo = Hueco(4m, "L-30", Hoy.AddDays(30));
        var corto = Hueco(2m, "L-29", Hoy.AddDays(29));
        var sinFecha = Hueco(3m, "L-SIN-FECHA");

        ReglaReparto.Repartir([caducado, corto, justo, sinFecha], 10m, criterio).Select(t => t.Hueco).Should().Equal(justo, sinFecha);
        var fuera = ReglaReparto.Fuera([caducado, corto, justo, sinFecha], criterio);
        fuera.Should().Be(new StockFuera(1m, 2m, 30));
        fuera.Nota.Should().Be("; hay 1 en lotes caducados y 2 en lotes a los que les quedan menos de 30 días, que no se sirven");
        ReglaReparto.Fuera([justo], criterio).Nota.Should().BeEmpty();

        // Para gastarlo en una fabricación sí vale: solo se excluye lo caducado.
        ReglaReparto.Repartir([caducado, corto, justo], 10m, criterio with { Lotes = QueLotes.SinCaducar }).Select(t => t.Hueco).Should().Equal(corto, justo);
    }

    [Fact]
    public void Por_antiguedad_sale_antes_lo_que_antes_entro_aunque_caduque_mas_tarde()
    {
        var viejo = Hueco(5m, "L-VIEJO", Hoy.AddDays(200), entrada: Hoy.AddDays(-60));
        var nuevo = Hueco(5m, "L-NUEVO", Hoy.AddDays(20), entrada: Hoy.AddDays(-1));
        var suelto = Hueco(5m);

        ReglaReparto.Repartir([suelto, nuevo, viejo], 11m, ParaServir with { SalePrimero = SalePrimero.ElMasAntiguo }).Select(t => t.Hueco).Should().Equal(viejo, nuevo, suelto);
        ReglaReparto.Repartir([suelto, nuevo, viejo], 11m, ParaServir).Select(t => t.Hueco).Should().Equal(nuevo, viejo, suelto);
    }

    [Fact]
    public void A_igual_caducidad_sale_antes_el_que_antes_entro()
    {
        var segundo = Hueco(1m, "A", Hoy.AddDays(10), entrada: Hoy);
        var primero = Hueco(1m, "B", Hoy.AddDays(10), entrada: Hoy.AddDays(-3));

        ReglaReparto.Repartir([segundo, primero], 2m, Cualquiera).Select(t => t.Hueco).Should().Equal(primero, segundo);
    }

    [Fact]
    public void Una_venta_puede_dejar_la_existencia_en_negativo_pero_un_movimiento_de_almacen_no()
    {
        var existencia = Existencia.Nueva(Guid.NewGuid(), Guid.NewGuid(), Central, null);
        existencia.Aumentar(2m);

        existencia.Disminuir(3m).EsFallo.Should().BeTrue();
        existencia.Cantidad.Should().Be(2m);

        existencia.Sacar(3m);
        existencia.Cantidad.Should().Be(-1m);

        var sacarNegativo = () => existencia.Sacar(-1m);
        sacarNegativo.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void El_almacen_general_tiene_un_codigo_unico_por_empresa()
    {
        var empresa = Guid.Parse("3f2a1c00-0000-0000-0000-000000000001");
        AlmacenPorDefecto.CodigoGeneral(empresa).Should().Be("GEN-3F2A1C");
        AlmacenPorDefecto.CodigoGeneral(Guid.Parse("a1b2c300-0000-0000-0000-000000000001")).Should().Be("GEN-A1B2C3");
    }
}
