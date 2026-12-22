using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Compras.Tests;

/// <summary>Los descuentos, la referencia y los decimales del precio en las líneas de un pedido de compra.</summary>
public sealed class DescuentosPedidoCompraTests
{
    private static AlxorCore.Nucleo.Resultados.Resultado<PedidoCompra> Crear(params DatosLineaPedidoCompra[] lineas) =>
        PedidoCompra.Crear(Guid.NewGuid(), null, "Distribuciones Albufera SL", new DateOnly(2026, 8, 1), 1, null, lineas, new RelojFijo());

    [Fact]
    public void El_segundo_descuento_se_aplica_a_lo_que_queda_tras_el_primero()
    {
        var p = Crear(new DatosLineaPedidoCompra(null, "Libro", 10m, 20m, Descuento: 40m, Descuento2: 5m, ReferenciaProveedor: " AL-77 ")).Valor;

        var l = p.Lineas.Single();
        l.PrecioUnitario.Should().Be(20m);
        l.PrecioNeto.Should().Be(11.4m);
        l.Importe.Should().Be(114m);
        l.ReferenciaProveedor.Should().Be("AL-77");
        p.Total.Should().Be(114m);
    }

    [Fact]
    public void Lo_pendiente_y_lo_que_se_factura_llevan_el_descuento()
    {
        var p = Crear(new DatosLineaPedidoCompra(null, "Libro", 10m, 20m, Descuento: 50m)).Valor;
        p.Confirmar();
        p.RegistrarRecepcion([(p.Lineas[0].Id, 4m)]);

        p.Pendiente().Should().Be(new PendienteCompraPedido(40m, 60m, 100m));
        p.PendienteDeFacturar().Single().Importe.Should().Be(40m);
        var albaran = Guid.NewGuid();
        p.PendienteAlbaranes([new AlbaranReparto(albaran, new DateOnly(2026, 8, 2), 1, [new LineaAlbaranReparto(p.Lineas[0].Id, 4m)])])
            .Should().ContainSingle().Which.Value.Should().Be(40m);
    }

    [Fact]
    public void Un_precio_por_miles_no_se_redondea_al_repartirlo()
    {
        // 12,35 € cada 1.000: 5.000 son 61,75 €. Con cuatro decimales salían 62,00 €.
        var l = Crear(new DatosLineaPedidoCompra(null, "Tornillo", 5000m, 0.01235m)).Valor.Lineas.Single();
        l.PrecioUnitario.Should().Be(0.01235m);
        l.Importe.Should().Be(61.75m);
    }

    [Theory]
    [InlineData(-1, 0, "pedido.descuento_no_valido")]
    [InlineData(0, 101, "pedido.descuento_no_valido")]
    public void Un_descuento_va_de_0_a_100(int descuento, int descuento2, string codigo) =>
        Crear(new DatosLineaPedidoCompra(null, "Libro", 1m, 20m, Descuento: descuento, Descuento2: descuento2)).Error.Codigo.Should().Be(codigo);

    [Fact]
    public void Una_linea_sin_cargo_lleva_el_100() =>
        Crear(new DatosLineaPedidoCompra(null, "Muestra", 1m, 20m, Descuento: 100m)).Valor.Total.Should().Be(0m);

    [Fact]
    public void La_referencia_del_proveedor_no_se_corta() =>
        Crear(new DatosLineaPedidoCompra(null, "Libro", 1m, 20m, ReferenciaProveedor: new string('x', 61))).Error.Codigo.Should().Be("pedido.referencia_larga");
}
