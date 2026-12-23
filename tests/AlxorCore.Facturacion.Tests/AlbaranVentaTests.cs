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

        a.CambiarPrecios([new(a.Lineas[0].Id, 1.5m, 0m, "")]).Valor.Should().BeTrue();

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

        a.CambiarPrecios([new(a.Lineas[0].Id, 5m, 0m, "IVA4"), new(a.Lineas[1].Id, 9m, 0m, "IVA4")]).Error.Codigo.Should().Be("albaranventa.linea_facturada");
        a.Lineas[1].PrecioUnitario.Should().Be(3m, "o se cambian todos o ninguno");
        a.CambiarPrecios([new(a.Lineas[0].Id, 2m, 10m, "iva4")]).Valor.Should().BeFalse();
        a.CambiarPrecios([new(Guid.NewGuid(), 2m, 10m, "IVA4")]).Error.Codigo.Should().Be("albaranventa.linea_desconocida");
        a.CambiarPrecios([new(a.Lineas[1].Id, 4m, 0m, "IVA4")]).Valor.Should().BeTrue();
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
        a.CambiarPrecios([]).Error.Codigo.Should().Be("albaranventa.anulado");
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
