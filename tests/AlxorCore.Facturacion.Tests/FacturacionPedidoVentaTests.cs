using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>
/// B0-10: un pedido de venta factura lo entregado con albarán y aún no facturado (o todo, si no se
/// entregó nada); se puede facturar en varias veces; anular una de sus facturas deshace lo que facturó.
/// Un presupuesto se acepta una sola vez.
/// </summary>
public class FacturacionPedidoVentaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Fecha = new(2026, 3, 10);

    private static PedidoVenta Pedido()
    {
        var p = PedidoVenta.Crear(Guid.NewGuid(), Guid.NewGuid(), "Cliente SL", Fecha, 1,
            new LineaDePedido[]
            {
                new(null, Guid.NewGuid(), "Naranja", 10m, 2m, 0m, "IVA4"),
                new(null, Guid.NewGuid(), "Limón", 5m, 3m, 0m, "IVA4"),
            }, Reloj).Valor;
        p.EstablecerCargos([new DatosCargo("Portes", 12m, "IVA21")]);
        p.Confirmar();
        return p;
    }

    [Fact]
    public void Sin_albaranes_es_una_venta_directa_y_se_factura_todo_saliendo_con_la_factura()
    {
        var p = Pedido();

        var lineas = p.PrepararFactura().Valor;
        lineas.Select(x => (x.Cantidad, x.CantidadEntregada)).Should().Equal((10m, 0m), (5m, 0m));

        p.Facturar(Guid.NewGuid(), lineas, conCargosFijos: false).EsCorrecto.Should().BeTrue();
        p.Estado.Should().Be(EstadoPedidoVenta.Facturado);
        p.ServidoCompleto.Should().BeTrue("la mercancía salió con la factura");
        p.PrepararFactura().Error.Codigo.Should().Be("pedidoventa.ya_facturado");
    }

    [Fact]
    public void Con_albaranes_se_factura_lo_entregado_y_el_resto_sigue_abierto()
    {
        var p = Pedido();
        var naranja = p.Lineas[0];
        p.RegistrarEntrega(new[] { (naranja.Id, 4m) });

        var primera = p.PrepararFactura().Valor;
        primera.Should().ContainSingle().Which.Should().Match<LineaAFacturarPedido>(x => x.Linea.Id == naranja.Id && x.Cantidad == 4m && x.CantidadEntregada == 4m);
        p.Facturar(Guid.NewGuid(), primera, conCargosFijos: true).EsCorrecto.Should().BeTrue();
        p.Estado.Should().Be(EstadoPedidoVenta.Servido, "queda pedido sin entregar ni facturar");
        naranja.CantidadFacturada.Should().Be(4m);
        p.CargosFijosPendientes().Should().BeFalse("los portes ya fueron en la primera factura");

        // Sin nuevo albarán no hay nada que facturar: no se cuela lo no entregado.
        p.PrepararFactura().Error.Codigo.Should().Be("pedidoventa.nada_que_facturar");

        p.RegistrarEntrega(new[] { (naranja.Id, 6m), (p.Lineas[1].Id, 5m) });
        var segunda = p.PrepararFactura().Valor;
        segunda.Select(x => x.Cantidad).Should().Equal(6m, 5m);
        p.Facturar(Guid.NewGuid(), segunda, conCargosFijos: false).EsCorrecto.Should().BeTrue();
        p.Estado.Should().Be(EstadoPedidoVenta.Facturado);
        p.FacturaIds.Should().HaveCount(2);
    }

    [Fact]
    public void Anular_una_factura_del_pedido_deshace_solo_lo_que_ella_facturo()
    {
        var p = Pedido();
        var directa = Guid.NewGuid();
        p.Facturar(directa, p.PrepararFactura().Valor, conCargosFijos: true);

        var vuelven = p.LiberarFactura(directa);

        vuelven.Select(x => x.Cantidad).Should().Equal(10m, 5m);
        p.Estado.Should().Be(EstadoPedidoVenta.Confirmado);
        p.Lineas.Should().OnlyContain(l => l.CantidadFacturada == 0m && l.CantidadServida == 0m);
        p.FacturaId.Should().BeNull();
        p.CargosFijosPendientes().Should().BeTrue("la siguiente factura vuelve a llevar los portes");
        p.LiberarFactura(directa).Should().BeEmpty("es idempotente");
    }

    [Fact]
    public void Anular_la_factura_de_lo_entregado_no_deshace_el_albaran()
    {
        var p = Pedido();
        p.RegistrarEntrega(new[] { (p.Lineas[0].Id, 4m) });
        var factura = Guid.NewGuid();
        p.Facturar(factura, p.PrepararFactura().Valor, conCargosFijos: false);

        p.LiberarFactura(factura).Should().BeEmpty("lo entregado con albarán sigue entregado");
        p.Lineas[0].CantidadServida.Should().Be(4m);
        p.Lineas[0].CantidadFacturada.Should().Be(0m);
        p.Estado.Should().Be(EstadoPedidoVenta.Servido);
        p.PrepararFactura().Valor.Should().ContainSingle().Which.Cantidad.Should().Be(4m);
    }

    [Fact]
    public void Un_pedido_con_facturas_cancela_lo_pendiente_pero_no_si_esta_facturado_del_todo()
    {
        var p = Pedido();
        p.RegistrarEntrega(new[] { (p.Lineas[0].Id, 4m) });
        p.Facturar(Guid.NewGuid(), p.PrepararFactura().Valor, conCargosFijos: false);
        p.Cancelar().EsCorrecto.Should().BeTrue();

        var q = Pedido();
        q.Facturar(Guid.NewGuid(), q.PrepararFactura().Valor, conCargosFijos: false);
        q.Cancelar().EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Un_presupuesto_se_factura_una_sola_vez_y_se_reabre_si_se_anula_su_factura()
    {
        var presupuesto = Presupuesto.Crear(Guid.NewGuid(), "P", 1, Guid.NewGuid(), "Cliente SL", Fecha, Fecha.AddDays(30),
            [new NuevaLinea("Naranja", 10m, 2m, "IVA4", 4m)], Reloj).Valor;
        var factura = Guid.NewGuid();

        presupuesto.MarcarAceptado(factura).EsCorrecto.Should().BeTrue();
        presupuesto.Estado.Should().Be(EstadoPresupuesto.Aceptado);
        presupuesto.MarcarAceptado(Guid.NewGuid()).EsFallo.Should().BeTrue();
        presupuesto.PuedePedirse().Error.Mensaje.Should().Contain("ya está facturado", "ni se pide además de facturarlo");
        presupuesto.RegistrarPedido([(presupuesto.Lineas[0].Id, 1m)]).Error.Codigo.Should().Be("presupuesto.no_entregable");

        presupuesto.Reabrir(Guid.NewGuid()).Should().BeFalse("otra factura no lo reabre");
        presupuesto.Reabrir(factura).Should().BeTrue();
        presupuesto.Estado.Should().Be(EstadoPresupuesto.Borrador);
        presupuesto.FacturaId.Should().BeNull();
    }
}

/// <summary>B0-13: el pedido de venta ya no redondea el precio de sus líneas a 2 decimales.</summary>
public class PrecioPedidoVentaTests
{
    [Fact]
    public void La_linea_conserva_cuatro_decimales()
    {
        var p = PedidoVenta.Crear(Guid.NewGuid(), Guid.NewGuid(), "Cliente SL", new DateOnly(2026, 3, 10), 1,
            [new LineaDePedido(null, null, "Tornillo M4", 1000m, 0.1234m, 0m, "IVA21")], new RelojFijo()).Valor;

        p.Lineas.Single().PrecioUnitario.Should().Be(0.1234m); // antes 0,12
        p.Lineas.Single().Base.Should().Be(123.40m);
    }
}
