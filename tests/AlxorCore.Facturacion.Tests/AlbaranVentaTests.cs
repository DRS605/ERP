using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>El albarán de venta con sus precios, su estado y lo que se ha facturado de él.</summary>
public class AlbaranVentaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Fecha = new(2026, 3, 1);

    private static NuevaLineaAlbaran Linea(string descripcion, decimal cantidad, decimal? precio, decimal descuento = 0m, Guid? pedidoId = null) =>
        new(Guid.NewGuid(), descripcion, cantidad, precio, descuento, "IVA4", PedidoId: pedidoId, LineaPedidoId: pedidoId is null ? null : Guid.NewGuid());

    private static AlbaranVenta Albaran(params NuevaLineaAlbaran[] lineas) =>
        AlbaranVenta.Crear(Guid.NewGuid(), Guid.NewGuid(), "Cliente SL", 7, Fecha, " PO-1 ", lineas, Reloj, "av").Valor;

    /// <summary>Las líneas tal como están, con lo que se cambie en la que se diga.</summary>
    private static List<LineaDeAlbaran> Con(AlbaranVenta a, int cual, Func<NuevaLineaAlbaran, NuevaLineaAlbaran> cambio) =>
        a.Lineas.Select((l, i) => new LineaDeAlbaran(l.Id, i == cual ? cambio(Datos(l)) : Datos(l))).ToList();

    private static NuevaLineaAlbaran Datos(LineaAlbaranVenta l) => new(l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento, l.CodigoIva, l.CosteUnitario, l.PedidoId,
        l.LineaPedidoId, l.Instantanea(), l.PresupuestoId, l.LineaPresupuestoId, l.Lote);

    private static AlbaranVenta DosLineas() => Albaran(Linea("Naranja", 10m, 2m, 10m), Linea("Limón", 5m, 3m));

    [Fact]
    public void Nace_pendiente_de_facturar_con_su_valor_y_su_numero()
    {
        var a = DosLineas();

        a.Estado.Should().Be(EstadoAlbaranVenta.PendienteFacturar);
        a.NumeroCompleto.Should().Be("AV2026/00007");
        a.Referencia.Should().Be("PO-1");
        a.Base.Should().Be(33m, "18 de naranjas con su descuento y 15 de limones");
        a.BasePendiente.Should().Be(33m);
        a.ContableId.Should().Be(a.Id);
        a.PedidoId.Should().BeNull();
    }

    [Fact]
    public void Sabe_de_que_pedidos_sale_y_solo_apunta_a_uno_si_todo_es_suyo()
    {
        var (p1, p2) = (Guid.NewGuid(), Guid.NewGuid());

        Albaran(Linea("A", 1m, 1m, pedidoId: p1), Linea("B", 1m, 1m, pedidoId: p1)).PedidoId.Should().Be(p1);
        var varios = Albaran(Linea("A", 1m, 1m, pedidoId: p2), Linea("B", 1m, 1m, pedidoId: p1), Linea("C", 1m, 1m, pedidoId: p2));
        varios.PedidoId.Should().BeNull();
        varios.PedidoIds.Should().Equal(p2, p1);
        Albaran(Linea("A", 1m, 1m, pedidoId: p1), Linea("Suelta", 1m, 1m)).PedidoId.Should().BeNull("una línea no es del pedido");
    }

    [Fact]
    public void No_se_crea_sin_lineas_ni_con_cantidades_precios_o_descuentos_que_no_valen()
    {
        string Codigo(params NuevaLineaAlbaran[] lineas) => AlbaranVenta.Crear(Guid.NewGuid(), Guid.NewGuid(), "C", 1, Fecha, null, lineas, Reloj).Error.Codigo;

        Codigo().Should().Be("albaranventa.sin_lineas");
        Codigo(Linea("A", 0m, 1m)).Should().Be("albaranventa.cantidad");
        Codigo(Linea("A", 1m, -1m)).Should().Be("albaranventa.precio");
        Codigo(Linea("A", 1m, 1m, 101m)).Should().Be("albaranventa.descuento");
    }

    [Fact]
    public void Sin_precio_no_se_factura_hasta_que_se_valora()
    {
        var a = Albaran(Linea("Naranja", 10m, null), Linea("Limón", 5m, 3m));
        a.Estado.Should().Be(EstadoAlbaranVenta.PendienteValorar);
        a.Base.Should().Be(15m);
        a.PuedeFacturarse().Error.Codigo.Should().Be("albaranventa.sin_valorar");

        a.CambiarLineas(Con(a, 0, l => l with { PrecioUnitario = 1.5m, CodigoIva = "" })).Valor.Should().BeTrue();

        a.Estado.Should().Be(EstadoAlbaranVenta.PendienteFacturar);
        a.Base.Should().Be(30m);
        a.Lineas[0].CodigoIva.Should().Be("IVA4", "sin decir otro, conserva el suyo");
        a.PuedeFacturarse().EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void Se_factura_en_varias_veces_y_deshacer_una_deshace_solo_lo_suyo()
    {
        var a = DosLineas();
        var (f1, f2) = (Guid.NewGuid(), Guid.NewGuid());

        a.Facturar(f1, [(a.Lineas[0].Id, 4m)]).EsCorrecto.Should().BeTrue();
        a.Estado.Should().Be(EstadoAlbaranVenta.FacturadoParcial);
        a.BasePendiente.Should().Be(25.8m, "6 naranjas a 1,80 y los limones");

        a.Facturar(f2, [(a.Lineas[0].Id, 7m)]).Error.Codigo.Should().Be("albaranventa.factura_invalida", "solo quedan 6");
        a.Facturar(f2, [(a.Lineas[0].Id, 6m), (a.Lineas[1].Id, 5m)]).EsCorrecto.Should().BeTrue();
        a.Estado.Should().Be(EstadoAlbaranVenta.Facturado);
        a.FacturaIds.Should().Equal(f1, f2);
        a.PuedeFacturarse().Error.Codigo.Should().Be("albaranventa.facturado");
        a.PuedeCambiarse().Error.Codigo.Should().Be("albaranventa.facturado");

        a.LiberarFactura(f1).Should().BeTrue();
        a.Estado.Should().Be(EstadoAlbaranVenta.FacturadoParcial);
        a.Lineas.Select(l => l.PendienteFacturar).Should().Equal(4m, 0m);
        a.LiberarFactura(f1).Should().BeFalse("ya no tiene nada suyo");
        a.LiberarFactura(f2).Should().BeTrue();
        a.Estado.Should().Be(EstadoAlbaranVenta.PendienteFacturar);
    }

    [Fact]
    public void El_precio_de_lo_ya_facturado_no_cambia_y_repetir_el_que_tiene_no_es_un_cambio()
    {
        var a = DosLineas();
        a.Facturar(Guid.NewGuid(), [(a.Lineas[0].Id, 4m)]);

        a.CambiarLineas([.. Con(a, 0, l => l with { PrecioUnitario = 5m }).Take(1), .. Con(a, 1, l => l with { PrecioUnitario = 9m }).Skip(1)]).Error.Codigo.Should().Be("albaranventa.linea_facturada");
        a.Lineas[1].PrecioUnitario.Should().Be(3m, "o se cambian todos o ninguno");
        a.CambiarLineas(Con(a, 0, l => l with { CodigoIva = "iva4" })).Valor.Should().BeFalse();
        a.CambiarLineas([new LineaDeAlbaran(Guid.NewGuid(), Datos(a.Lineas[0]))]).Error.Codigo.Should().Be("albaranventa.linea_desconocida");
        a.CambiarLineas(Con(a, 1, l => l with { PrecioUnitario = 4m })).Valor.Should().BeTrue();
        a.Lineas[1].Base.Should().Be(20m);
    }

    [Fact]
    public void Se_cierra_sin_factura_con_su_motivo_y_se_puede_reabrir()
    {
        var a = DosLineas();
        a.Facturar(Guid.NewGuid(), [(a.Lineas[0].Id, 4m)]);
        a.CerrarSinFactura("  ", Reloj.AhoraUtc).Error.Codigo.Should().Be("albaranventa.sin_motivo");

        a.CerrarSinFactura(" Muestras ", Reloj.AhoraUtc).EsCorrecto.Should().BeTrue();
        a.Estado.Should().Be(EstadoAlbaranVenta.SinFactura);
        a.MotivoCierre.Should().Be("Muestras");
        a.BasePendiente.Should().Be(0m);
        a.PuedeFacturarse().Error.Codigo.Should().Be("albaranventa.cerrado");
        a.PuedeCambiarse().Error.Codigo.Should().Be("albaranventa.cerrado");

        a.Reabrir().EsCorrecto.Should().BeTrue();
        a.Estado.Should().Be(EstadoAlbaranVenta.FacturadoParcial);
        a.MotivoCierre.Should().BeNull();
        a.Reabrir().Error.Codigo.Should().Be("albaranventa.no_cerrado");
    }

    [Fact]
    public void Se_anula_con_motivo_y_no_si_tiene_algo_facturado()
    {
        var facturado = DosLineas();
        facturado.Facturar(Guid.NewGuid(), [(facturado.Lineas[0].Id, 4m)]);
        facturado.Anular("Error", Reloj.AhoraUtc).Error.Codigo.Should().Be("albaranventa.facturado");

        var a = DosLineas();
        a.Anular(null, Reloj.AhoraUtc).Error.Codigo.Should().Be("albaranventa.sin_motivo");
        a.Anular("Entregado a otro cliente", Reloj.AhoraUtc).EsCorrecto.Should().BeTrue();
        a.Estado.Should().Be(EstadoAlbaranVenta.Anulado);
        a.BasePendiente.Should().Be(0m);
        a.Anular("Otra vez", Reloj.AhoraUtc).Error.Codigo.Should().Be("albaranventa.anulado");
        a.CambiarLineas([]).Error.Codigo.Should().Be("albaranventa.anulado");
    }

    [Fact]
    public void Sus_lineas_se_cambian_se_quitan_y_se_anaden_y_las_que_siguen_conservan_su_identificador()
    {
        var pedido = Guid.NewGuid();
        var a = Albaran(Linea("Naranja", 10m, 2m, pedidoId: pedido), Linea("Limón", 5m, 3m, pedidoId: pedido));
        var naranja = a.Lineas[0];
        a.PedidoId.Should().Be(pedido);

        a.CambiarLineas([new LineaDeAlbaran(null, Linea("Pomelo", 1m, null) with { Lote = " L1 " }), new LineaDeAlbaran(naranja.Id, Datos(naranja) with { Cantidad = 8m })]).Valor.Should().BeTrue();

        a.Lineas.Select(l => (l.Descripcion, l.Cantidad, l.Orden, l.Lote)).Should().Equal(("Pomelo", 1m, 1, "L1"), ("Naranja", 8m, 2, null));
        a.Lineas[1].Id.Should().Be(naranja.Id);
        a.PedidoId.Should().BeNull("el pomelo no es del pedido");
        a.PedidoIds.Should().Equal(pedido);
        a.Estado.Should().Be(EstadoAlbaranVenta.PendienteValorar);
        a.CambiarLineas(Con(a, 0, l => l)).Valor.Should().BeFalse("nada ha cambiado");
        a.CambiarLineas(Con(a, 0, l => l with { Lote = "L2" })).Valor.Should().BeTrue("otro lote es otra mercancía");
        a.CambiarLineas([]).Error.Codigo.Should().Be("albaranventa.sin_lineas");
        a.CambiarLineas(Con(a, 1, l => l with { Cantidad = 0m })).Error.Codigo.Should().Be("albaranventa.cantidad");
        a.CambiarLineas([.. Con(a, 0, l => l), .. Con(a, 0, l => l)]).Error.Codigo.Should().Be("albaranventa.linea_desconocida", "la misma línea va dos veces");
        a.CambiarLineas(Con(a, 0, l => l with { Descripcion = new string('a', 301) })).Error.Codigo.Should().Be("albaranventa.descripcion");
        a.CambiarLineas(Con(a, 0, l => l with { Lote = new string('a', 81) })).Error.Codigo.Should().Be("albaranventa.lote");
        a.Lineas.Should().HaveCount(2);
    }

    [Fact]
    public void Lo_facturado_ni_se_quita_ni_se_deja_en_menos_pero_se_puede_entregar_mas()
    {
        var a = DosLineas();
        a.Facturar(Guid.NewGuid(), [(a.Lineas[0].Id, 4m)]);

        a.CambiarLineas(Con(a, 0, l => l).Skip(1).ToList()).Error.Codigo.Should().Be("albaranventa.linea_facturada");
        a.CambiarLineas(Con(a, 0, l => l with { Cantidad = 3m })).Error.Codigo.Should().Be("albaranventa.linea_facturada");
        a.CambiarLineas(Con(a, 0, l => l with { Cantidad = 12m })).Valor.Should().BeTrue();
        a.Lineas[0].PendienteFacturar.Should().Be(8m);
        a.CambiarLineas([new LineaDeAlbaran(a.Lineas[0].Id, Datos(a.Lineas[0]) with { Cantidad = 4m })]).Valor.Should().BeTrue();
        a.Estado.Should().Be(EstadoAlbaranVenta.Facturado, "lo que queda ya está facturado");
    }

    [Fact]
    public void Su_dia_cambia_dentro_del_ano_y_mientras_no_vaya_en_una_factura()
    {
        var a = DosLineas();
        a.CambiarFecha(Fecha).Valor.Should().BeFalse();
        a.CambiarFecha(Fecha.AddDays(-20)).Valor.Should().BeTrue();
        a.Fecha.Should().Be(Fecha.AddDays(-20));
        a.CambiarFecha(Fecha.AddYears(-1)).Error.Codigo.Should().Be("albaranventa.otro_anio");
        a.Facturar(Guid.NewGuid(), [(a.Lineas[0].Id, 4m)]);
        a.CambiarFecha(Fecha).Error.Codigo.Should().Be("albaranventa.facturado");
        a.CambiarFecha(a.Fecha).Valor.Should().BeFalse("decir la que tiene no es cambiarla");
    }

    [Fact]
    public void Un_presupuesto_se_entrega_en_varias_veces_y_deshacerlas_todas_lo_devuelve_a_borrador()
    {
        var p = Presupuesto.Crear(Guid.NewGuid(), "P", 1, Guid.NewGuid(), "Cliente SL", Fecha, Fecha.AddDays(30),
            [new NuevaLinea("Naranja", 10m, 2m, "IVA4", 4m), new NuevaLinea("Limón", 5m, 3m, "IVA4", 4m)], Reloj).Valor;
        var (naranja, limon) = (p.Lineas[0].Id, p.Lineas[1].Id);
        p.Recuperable.Should().BeTrue();

        p.RegistrarEntrega([(naranja, 11m)]).Error.Codigo.Should().Be("presupuesto.entrega_excede");
        p.RegistrarEntrega([(naranja, 6m), (naranja, 5m)]).Error.Codigo.Should().Be("presupuesto.entrega_excede", "entre las dos pasan de 10");
        p.RegistrarEntrega([(naranja, 0m)]).Error.Codigo.Should().Be("presupuesto.entrega_invalida");
        p.RegistrarEntrega([(Guid.NewGuid(), 1m)]).Error.Codigo.Should().Be("presupuesto.linea_desconocida");
        p.Estado.Should().Be(EstadoPresupuesto.Borrador);

        p.RegistrarEntrega([(naranja, 6m), (naranja, 2m)]).EsCorrecto.Should().BeTrue();
        p.Estado.Should().Be(EstadoPresupuesto.Aceptado);
        p.Lineas.Select(l => l.Pendiente).Should().Equal(2m, 5m);
        p.RegistrarPedido([(naranja, 3m)]).Error.Codigo.Should().Be("presupuesto.entrega_excede", "lo entregado se serviría dos veces");
        p.MarcarAceptado(Guid.NewGuid()).EsFallo.Should().BeTrue("y se facturaría dos veces");
        p.RegistrarEntrega([(limon, 5m)]).EsCorrecto.Should().BeTrue("se sigue entregando");

        p.DeshacerEntrega([(naranja, 8m)]);
        p.Estado.Should().Be(EstadoPresupuesto.Aceptado, "los limones siguen entregados");
        p.DeshacerEntrega([(limon, 5m)]);
        p.Estado.Should().Be(EstadoPresupuesto.Borrador);
        p.MarcarAceptado(Guid.NewGuid()).EsCorrecto.Should().BeTrue();
        p.RegistrarEntrega([(naranja, 1m)]).Error.Codigo.Should().Be("presupuesto.no_entregable");
    }

    [Fact]
    public void Cada_contabilizacion_lleva_un_identificador_nuevo()
    {
        var a = DosLineas();
        a.RenovarContable().Should().Be(a.Id);
        a.ContableId.Should().NotBe(a.Id);
    }

    [Fact]
    public void Bultos_y_peso_de_cero_quedan_sin_indicar()
    {
        var a = DosLineas();
        a.EstablecerBultos(3, 12.3456m);
        (a.Bultos, a.PesoKg).Should().Be((3, 12.346m));
        a.EstablecerBultos(0, -1m);
        (a.Bultos, a.PesoKg).Should().Be((null, null));
    }
}
