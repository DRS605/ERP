using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>Cómo se reparte lo que hay en el almacén entre los pedidos que se entregan a la vez.</summary>
public class RepartoDeStockTests
{
    private static readonly Guid Tomate = Guid.NewGuid();
    private static readonly Guid Pepino = Guid.NewGuid();
    private static readonly Guid Portes = Guid.NewGuid();
    private static readonly Guid Bolsa = Guid.NewGuid();
    private static readonly Guid Central = Guid.NewGuid();
    private static readonly Guid Norte = Guid.NewGuid();
    private static readonly Guid Sur = Guid.NewGuid();

    private int _numero;

    private PedidoVenta Pedido(params (Guid? Articulo, decimal Cantidad)[] lineas) => PedidoDe(lineas.Select(l => new LineaDePedido(null, l.Articulo, "Línea", l.Cantidad, 2m, 0m, "IVA4")).ToList());

    private PedidoVenta PedidoDe(IReadOnlyList<LineaDePedido> lineas)
    {
        var p = PedidoVenta.Crear(Guid.NewGuid(), Guid.NewGuid(), "Cliente SL", new DateOnly(2026, 3, 1), ++_numero, lineas, new RelojFijo()).Valor;
        p.Confirmar().EsCorrecto.Should().BeTrue();
        return p;
    }

    private PedidoVenta PedidoDeKit(decimal unidades, params (Guid Articulo, decimal Cantidad)[] componentes) =>
        PedidoDe([new LineaDePedido(null, Guid.NewGuid(), "Línea", unidades, 2m, 0m, "IVA4",
            new InstantaneaDeLinea(new KitDeLinea(true, componentes.Select(c => new ComponenteDeLinea(c.Articulo, null, "Pieza", c.Cantidad, "ud")).ToList())))]);

    private static StockParaEntregar Stock(params (Guid Articulo, Guid Almacen, decimal Libre, (PedidoVenta Pedido, decimal Cantidad)[] Reservado)[] hay) => new(
        hay.GroupBy(h => h.Articulo).ToDictionary(g => g.Key, g => new StockDeArticulo(
            g.Where(h => h.Libre > 0m).ToDictionary(h => h.Almacen, h => h.Libre),
            g.SelectMany(h => h.Reservado.Select(r => (Clave: (r.Pedido.Id, h.Almacen), r.Cantidad))).ToDictionary(r => r.Clave, r => r.Cantidad))),
        new Dictionary<Guid, string> { [Central] = "Central", [Norte] = "Norte", [Sur] = "Sur" }, Central);

    private static RepartoDeStock Reparto(StockParaEntregar stock) => new(stock, id => id == Portes);

    private static IEnumerable<decimal> Cantidades(PedidoRepartido r) => r.Lineas.Select(l => l.Cantidad);

    [Fact]
    public void Lo_que_se_da_a_un_pedido_ya_no_esta_para_el_siguiente()
    {
        var (primero, segundo, tercero) = (Pedido((Tomate, 60m)), Pedido((Tomate, 60m)), Pedido((Tomate, 5m)));
        var reparto = Reparto(Stock((Tomate, Central, 100m, [])));

        Cantidades(reparto.Repartir(primero, null, QueSeEntrega.LoQueHay)).Should().Equal(60m);
        var r = reparto.Repartir(segundo, null, QueSeEntrega.LoQueHay);
        Cantidades(r).Should().Equal(40m);
        r.Lineas[0].Hay.Should().Be(40m);
        r.Lineas[0].Falta.Should().Be(20m);
        r.Almacenes.Should().Equal(Central);
        reparto.Repartir(tercero, null, QueSeEntrega.LoQueHay).Sale.Should().BeFalse();
    }

    [Fact]
    public void Lo_reservado_por_un_pedido_no_se_da_a_otro()
    {
        var (sinReserva, conReserva) = (Pedido((Tomate, 50m)), Pedido((Tomate, 30m)));
        var reparto = Reparto(Stock((Tomate, Central, 10m, [(conReserva, 30m)])));

        Cantidades(reparto.Repartir(sinReserva, null, QueSeEntrega.LoQueHay)).Should().Equal(10m);
        Cantidades(reparto.Repartir(conReserva, null, QueSeEntrega.LoQueHay)).Should().Equal(30m);
    }

    [Fact]
    public void Primero_se_coge_lo_reservado_y_despues_lo_libre()
    {
        var (suyo, otro) = (Pedido((Tomate, 30m)), Pedido((Tomate, 50m)));
        var reparto = Reparto(Stock((Tomate, Central, 40m, [(suyo, 20m)])));

        Cantidades(reparto.Repartir(suyo, null, QueSeEntrega.LoQueHay)).Should().Equal(30m);
        Cantidades(reparto.Repartir(otro, null, QueSeEntrega.LoQueHay)).Should().Equal([30m], "de los 40 libres, el primero solo ha cogido 10");
    }

    [Fact]
    public void Solo_completos_deja_para_los_demas_lo_que_no_le_basta_a_uno()
    {
        var (grande, pequeno) = (Pedido((Tomate, 100m), (Pepino, 5m)), Pedido((Tomate, 30m)));
        var reparto = Reparto(Stock((Tomate, Central, 40m, []), (Pepino, Central, 5m, [])));

        var r = reparto.Repartir(grande, null, QueSeEntrega.SoloCompletos);
        r.Sale.Should().BeFalse();
        r.Almacenes.Should().BeEmpty();
        r.Lineas.Select(l => l.Falta).Should().Equal(60m, 0m);
        Cantidades(reparto.Repartir(pequeno, null, QueSeEntrega.SoloCompletos)).Should().Equal(30m);
    }

    [Fact]
    public void Todo_entrega_lo_pendiente_y_dice_lo_que_falta()
    {
        var pedido = Pedido((Tomate, 100m));
        var r = Reparto(Stock((Tomate, Central, 40m, []))).Repartir(pedido, null, QueSeEntrega.Todo);

        r.Lineas.Should().ContainSingle();
        r.Lineas[0].Cantidad.Should().Be(100m);
        r.Lineas[0].Hay.Should().Be(40m);
        r.Lineas[0].Falta.Should().Be(60m);
    }

    [Fact]
    public void Lo_que_no_se_lleva_uno_porque_se_le_baja_la_cantidad_pasa_al_siguiente()
    {
        var (primero, segundo) = (Pedido((Tomate, 60m)), Pedido((Tomate, 60m)));
        var reparto = Reparto(Stock((Tomate, Central, 100m, [])));

        var r = reparto.Repartir(primero, null, QueSeEntrega.LoQueHay, new Dictionary<Guid, decimal> { [primero.Lineas[0].Id] = 45m });
        (r.Lineas[0].Cantidad, r.Lineas[0].Hay, r.Lineas[0].Falta).Should().Be((45m, 60m, 0m));
        Cantidades(reparto.Repartir(segundo, null, QueSeEntrega.LoQueHay)).Should().Equal(55m);
    }

    [Fact]
    public void Las_cantidades_que_se_ponen_no_pasan_de_lo_pendiente_ni_de_lo_que_hay()
    {
        var pedido = Pedido((Tomate, 60m), (Bolsa, 5m), (Portes, 1m));
        IReadOnlyDictionary<Guid, decimal> Pone(decimal tomate, decimal bolsa) => new Dictionary<Guid, decimal> { [pedido.Lineas[0].Id] = tomate, [pedido.Lineas[1].Id] = bolsa };

        Cantidades(Reparto(Stock((Tomate, Central, 40m, []))).Repartir(pedido, null, QueSeEntrega.LoQueHay, Pone(500m, 9m))).Should().Equal(40m, 5m, 1m);
        Cantidades(Reparto(Stock((Tomate, Central, 40m, []))).Repartir(pedido, null, QueSeEntrega.Todo, Pone(50m, -3m))).Should().Equal(50m, 0m, 1m);
        Reparto(Stock((Tomate, Central, 40m, []))).Repartir(pedido, null, QueSeEntrega.SoloCompletos, Pone(30m, 0m)).Sale.Should().BeTrue("de lo que se quiere, hay todo");
        Cantidades(Reparto(Stock((Tomate, Central, 40m, []))).Repartir(pedido, null, QueSeEntrega.LoQueHay, Pone(0m, 0m))).Should().Equal([0m, 0m, 1m], "si la mercancía no se quiere, el servicio puede ir solo");
    }

    [Fact]
    public void De_un_almacen_elegido_no_se_coge_de_los_demas()
    {
        var pedido = Pedido((Tomate, 50m));
        var r = Reparto(Stock((Tomate, Central, 100m, []), (Tomate, Norte, 20m, []))).Repartir(pedido, Norte, QueSeEntrega.LoQueHay);

        Cantidades(r).Should().Equal(20m);
        r.Almacenes.Should().Equal(Norte);
    }

    [Fact]
    public void Sin_reservas_sale_del_almacen_que_lo_tiene_todo()
    {
        var pedido = Pedido((Tomate, 50m), (Pepino, 10m));
        var r = Reparto(Stock((Tomate, Central, 45m, []), (Pepino, Central, 10m, []), (Tomate, Sur, 80m, []), (Pepino, Sur, 12m, []), (Tomate, Norte, 60m, [])))
            .Repartir(pedido, null, QueSeEntrega.LoQueHay);

        Cantidades(r).Should().Equal(50m, 10m);
        r.Almacenes.Should().Equal(Sur);
    }

    [Fact]
    public void Si_ninguno_lo_tiene_todo_se_junta_empezando_por_el_de_la_empresa()
    {
        var pedido = Pedido((Tomate, 100m));
        var reparto = Reparto(Stock((Tomate, Central, 10m, []), (Tomate, Norte, 30m, []), (Tomate, Sur, 70m, [])));
        var r = reparto.Repartir(pedido, null, QueSeEntrega.LoQueHay);

        Cantidades(r).Should().Equal(100m);
        r.Almacenes.Should().Equal(Central, Sur, Norte);
        Cantidades(reparto.Repartir(Pedido((Tomate, 50m)), null, QueSeEntrega.LoQueHay)).Should().Equal([10m], "en Norte quedan 10 de los 30");
    }

    [Fact]
    public void Si_en_el_reservado_no_hay_bastante_se_completa_con_otro_almacen()
    {
        var pedido = Pedido((Tomate, 50m));
        var r = Reparto(Stock((Tomate, Norte, 0m, [(pedido, 20m)]), (Tomate, Central, 100m, []))).Repartir(pedido, null, QueSeEntrega.LoQueHay);

        Cantidades(r).Should().Equal(50m);
        r.Almacenes.Should().Equal(Norte, Central);
    }

    [Fact]
    public void Los_servicios_van_con_la_mercancia_y_no_salen_solos()
    {
        var sinStock = Pedido((Tomate, 10m), (Portes, 1m), (null, 1m));
        var conStock = Pedido((Pepino, 10m), (Portes, 1m), (null, 1m));
        var soloServicio = Pedido((Portes, 1m));
        var reparto = Reparto(Stock((Tomate, Central, 0m, []), (Pepino, Central, 4m, [])));

        reparto.Repartir(sinStock, null, QueSeEntrega.LoQueHay).Sale.Should().BeFalse();
        Cantidades(reparto.Repartir(conStock, null, QueSeEntrega.LoQueHay)).Should().Equal(4m, 1m, 1m);
        Cantidades(reparto.Repartir(soloServicio, null, QueSeEntrega.LoQueHay)).Should().Equal(1m);
    }

    [Fact]
    public void Lo_que_no_lleva_control_de_stock_se_entrega_sin_limite()
    {
        var r = Reparto(Stock((Tomate, Central, 0m, []))).Repartir(Pedido((Tomate, 10m), (Bolsa, 500m)), null, QueSeEntrega.LoQueHay);

        Cantidades(r).Should().Equal(0m, 500m);
        r.Lineas[1].Hay.Should().BeNull();
        r.Almacenes.Should().BeEmpty();
    }

    [Fact]
    public void Dos_lineas_del_mismo_articulo_no_cuentan_dos_veces_lo_que_hay()
    {
        var r = Reparto(Stock((Tomate, Central, 15m, []))).Repartir(Pedido((Tomate, 10m), (Tomate, 10m)), null, QueSeEntrega.LoQueHay);

        Cantidades(r).Should().Equal(10m, 5m);
    }

    [Fact]
    public void De_un_kit_salen_unidades_enteras_segun_lo_que_hay_de_cada_componente()
    {
        var pedido = PedidoDeKit(10m, (Tomate, 3m), (Pepino, 0.5m), (Bolsa, 1m));
        var reparto = Reparto(Stock((Tomate, Central, 20m, []), (Pepino, Central, 100m, [])));

        Cantidades(reparto.Repartir(pedido, null, QueSeEntrega.LoQueHay)).Should().Equal(6m);
        Cantidades(reparto.Repartir(Pedido((Tomate, 5m), (Pepino, 200m)), null, QueSeEntrega.LoQueHay)).Should().Equal(2m, 97m);
    }

    [Fact]
    public void Un_kit_con_todo_se_entrega_aunque_no_sean_unidades_enteras()
    {
        var r = Reparto(Stock((Tomate, Central, 4.5m, []))).Repartir(PedidoDeKit(1.5m, (Tomate, 3m)), null, QueSeEntrega.SoloCompletos);

        Cantidades(r).Should().Equal(1.5m);
    }

    [Fact]
    public void De_lo_entregado_antes_solo_cuenta_lo_pendiente()
    {
        var pedido = Pedido((Tomate, 50m), (Pepino, 10m));
        pedido.RegistrarEntrega([(pedido.Lineas[0].Id, 20m), (pedido.Lineas[1].Id, 10m)]).EsCorrecto.Should().BeTrue();
        var r = Reparto(Stock((Tomate, Central, 100m, []))).Repartir(pedido, null, QueSeEntrega.LoQueHay);

        r.Lineas.Should().ContainSingle();
        r.Lineas[0].Cantidad.Should().Be(30m);
    }

    [Fact]
    public void Lo_que_hay_para_unos_pedidos_es_lo_libre_y_lo_que_ellos_tienen_reservado()
    {
        var (uno, otro) = (Pedido((Tomate, 1m)), Pedido((Tomate, 1m)));
        var stock = Stock((Tomate, Central, 10m, [(uno, 5m), (otro, 7m)]), (Tomate, Norte, 3m, [(uno, 2m)]));

        stock.HayPara([uno.Id], Tomate, null).Should().Be(20m);
        stock.HayPara([uno.Id], Tomate, Norte).Should().Be(5m);
        stock.HayPara([uno.Id, otro.Id], Tomate, Central).Should().Be(22m);
        stock.HayPara([], Tomate, Sur).Should().Be(0m);
        stock.HayPara([], Bolsa, null).Should().BeNull();
    }

    private sealed class RelojFijo : IReloj
    {
        public DateTimeOffset AhoraUtc => new(2026, 3, 1, 10, 0, 0, TimeSpan.Zero);
    }
}
