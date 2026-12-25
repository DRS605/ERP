using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>
/// V2a: un pedido se cambia entero mientras quede algo por facturar, pero lo que ya ha salido no se toca. Lo que no se va a entregar se da por servido y deja de
/// contar, y se puede volver a abrir.
/// </summary>
public class PedidoVentaCompletoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Naranja = Guid.NewGuid();
    private static readonly Guid Limon = Guid.NewGuid();

    private static PedidoVenta Pedido(bool confirmado = true, MedidasDeLinea? naranja = null, MedidasDeLinea? limon = null)
    {
        var p = PedidoVenta.Crear(Guid.NewGuid(), Guid.NewGuid(), "Cliente SL", new DateOnly(2026, 3, 10), 1,
            [new LineaDePedido(null, Naranja, "Naranja", 10m, 2m, 0m, "IVA4", new InstantaneaDeLinea(Medidas: naranja)), new LineaDePedido(null, Limon, "Limón", 5m, 3m, 10m, "IVA4", new InstantaneaDeLinea(Medidas: limon))], Reloj).Valor;
        if (confirmado)
        {
            p.Confirmar().EsCorrecto.Should().BeTrue();
        }

        return p;
    }

    private static LineaDePedido Como(LineaPedidoVenta l, decimal? cantidad = null, decimal? precio = null, string? descripcion = null, Guid? articulo = null) =>
        new(l.Id, articulo ?? l.ProductoId, descripcion ?? l.Descripcion, cantidad ?? l.Cantidad, precio ?? l.PrecioUnitario, l.PorcentajeDescuento, l.CodigoIva, l.Instantanea());

    [Fact]
    public void Se_cambian_se_quitan_y_se_anaden_lineas_y_cada_una_conserva_su_identidad()
    {
        var p = Pedido();
        var (naranja, limon) = (p.Lineas[0], p.Lineas[1]);
        p.CambiarLineas([new LineaDePedido(null, null, " Montaje ", 1m, 40m, 0m, " IVA21 "), Como(limon, 7m, 3.1234567m, "Limón extra")]).EsCorrecto.Should().BeTrue();

        p.Lineas.Select(l => (l.Descripcion, l.Cantidad, l.CodigoIva)).Should().Equal(("Montaje", 1m, "IVA21"), ("Limón extra", 7m, "IVA4"));
        p.Lineas[1].Id.Should().Be(limon.Id, "sus albaranes y sus facturas la buscan por él");
        p.Lineas[1].PrecioUnitario.Should().Be(3.123457m);
        p.Lineas.Should().NotContain(l => l.Id == naranja.Id);
        p.Estado.Should().Be(EstadoPedidoVenta.Confirmado);
    }

    [Fact]
    public void De_lo_que_ya_ha_salido_solo_cambian_el_texto_y_cuanto_se_pide()
    {
        var p = Pedido();
        var (naranja, limon) = (p.Lineas[0], p.Lineas[1]);
        p.RegistrarEntrega([(naranja.Id, 6m)]).EsCorrecto.Should().BeTrue();

        p.CambiarLineas([Como(limon)]).Error.Codigo.Should().Be("pedidoventa.linea_servida", "no se quita");
        p.CambiarLineas([Como(naranja, precio: 1m), Como(limon)]).Error.Codigo.Should().Be("pedidoventa.linea_servida");
        p.CambiarLineas([Como(naranja, articulo: Limon), Como(limon)]).Error.Codigo.Should().Be("pedidoventa.linea_servida");
        p.CambiarLineas([Como(naranja, cantidad: 5m), Como(limon)]).Error.Mensaje.Should().Be("De «Naranja» ya han salido 6: no se pueden pedir menos.");
        p.Lineas.Should().HaveCount(2, "si algo no vale, no cambia nada");

        p.CambiarLineas([Como(naranja, cantidad: 6m, descripcion: "Naranja de mesa")]).EsCorrecto.Should().BeTrue();
        p.Lineas.Single().Descripcion.Should().Be("Naranja de mesa");
        (p.ServidoCompleto, p.Situacion).Should().Be((true, "Servido"));
    }

    [Fact]
    public void No_se_queda_sin_lineas_ni_admite_las_de_otro_ni_repetidas_ni_mal_escritas()
    {
        var p = Pedido(confirmado: false);
        var l = p.Lineas[0];
        p.CambiarLineas([]).Error.Codigo.Should().Be("pedidoventa.sin_lineas");
        p.CambiarLineas([Como(l), Como(l)]).Error.Codigo.Should().Be("pedidoventa.linea_desconocida");
        p.CambiarLineas([Como(Pedido().Lineas[0])]).Error.Codigo.Should().Be("pedidoventa.linea_desconocida");
        p.CambiarLineas([Como(l, 0m)]).Error.Codigo.Should().Be("pedidoventa.linea_invalida");
        p.CambiarLineas([Como(l, descripcion: " ")]).Error.Codigo.Should().Be("pedidoventa.descripcion_vacia");
        p.CambiarLineas([Como(l, descripcion: new string('x', 301))]).Error.Codigo.Should().Be("pedidoventa.descripcion_larga");
        p.CambiarLineas([Como(l, 3m)]).EsCorrecto.Should().BeTrue();
        p.Estado.Should().Be(EstadoPedidoVenta.Borrador, "cambiarlo no lo confirma");
    }

    [Fact]
    public void Lo_que_se_da_por_servido_ni_se_espera_ni_se_cobra_y_se_puede_volver_a_abrir()
    {
        var p = Pedido();
        var (naranja, limon) = (p.Lineas[0], p.Lineas[1]);
        p.DarPorServido(null, null).Error.Codigo.Should().Be("pedidoventa.nada_servido", "si no ha salido nada, se cancela");
        p.RegistrarEntrega([(naranja.Id, 6m)]).EsCorrecto.Should().BeTrue();
        p.DarPorServido([Guid.NewGuid()], null).Error.Codigo.Should().Be("pedidoventa.linea_desconocida");

        p.DarPorServido([naranja.Id], " No queda ").EsCorrecto.Should().BeTrue();
        (naranja.CantidadAnulada, naranja.MotivoAnulada, naranja.PendienteServir, naranja.PendienteFacturar, naranja.Base).Should().Be((4m, "No queda", 0m, 6m, 12m));
        p.NetoLineas.Should().Be(12m + 13.5m, "lo que no se entrega no suma");
        p.Situacion.Should().Be("ServidoParcial", "falta el limón");
        p.DarPorServido([naranja.Id], null).Error.Codigo.Should().Be("pedidoventa.nada_por_entregar");
        p.RegistrarEntrega([(naranja.Id, 1m)]).Error.Mensaje.Should().Contain("se dio por servida");
        p.CambiarLineas([Como(naranja, 8m), Como(limon)]).Error.Codigo.Should().Be("pedidoventa.linea_cerrada");

        p.DarPorServido(null, null).EsCorrecto.Should().BeTrue();
        (p.ServidoCompleto, p.Situacion).Should().Be((true, "Servido"));
        p.PrepararFactura().Valor.Select(x => (x.Linea.Id, x.Cantidad)).Should().Equal((naranja.Id, 6m));
        p.Facturar(Guid.NewGuid(), p.PrepararFactura().Valor, conCargosFijos: true).EsCorrecto.Should().BeTrue();
        p.Estado.Should().Be(EstadoPedidoVenta.Facturado, "no queda nada más que facturar");

        p.VolverAAbrir([limon.Id]).EsCorrecto.Should().BeTrue();
        (p.Estado, limon.PendienteServir, naranja.PendienteServir).Should().Be((EstadoPedidoVenta.Servido, 5m, 0m));
        p.VolverAAbrir(null).EsCorrecto.Should().BeTrue();
        naranja.MotivoAnulada.Should().BeNull();
        p.VolverAAbrir(null).Error.Codigo.Should().Be("pedidoventa.nada_que_abrir");
    }

    [Fact]
    public void Un_borrador_no_se_da_por_servido_y_uno_cancelado_ni_se_cambia_ni_se_abre()
    {
        Pedido(confirmado: false).DarPorServido(null, null).Error.Codigo.Should().Be("pedidoventa.estado");
        var p = Pedido();
        p.Cancelar().EsCorrecto.Should().BeTrue();
        p.PuedeCambiarse().Error.Mensaje.Should().Be("El pedido está cancelado.");
        p.CambiarLineas([Como(p.Lineas[0])]).Error.Codigo.Should().Be("pedidoventa.cerrado");
        p.VolverAAbrir(null).Error.Codigo.Should().Be("pedidoventa.cerrado");
        p.DarPorServido(null, null).Error.Codigo.Should().Be("pedidoventa.estado");
    }

    [Fact]
    public void Su_fecha_cambia_dentro_del_anio_de_su_numero_y_mientras_no_haya_salido_nada()
    {
        var p = Pedido();
        p.CambiarFecha(new DateOnly(2027, 1, 2)).Error.Codigo.Should().Be("pedidoventa.otro_anio");
        p.CambiarFecha(new DateOnly(2026, 3, 12)).EsCorrecto.Should().BeTrue();
        p.RegistrarEntrega([(p.Lineas[0].Id, 1m)]).EsCorrecto.Should().BeTrue();
        p.CambiarFecha(new DateOnly(2026, 3, 13)).Error.Codigo.Should().Be("pedidoventa.fecha_con_entregas");
        p.CambiarFecha(p.Fecha).EsCorrecto.Should().BeTrue("no cambia nada");
    }

    [Fact]
    public void Como_paga_quien_lo_pide_y_por_donde_llega_se_guardan_recortados()
    {
        var p = Pedido();
        var forma = Guid.NewGuid();
        p.EstablecerFormaPago(forma, " Contado ");
        (p.FormaPagoId, p.FormaPagoNombre).Should().Be((forma, "Contado"));
        p.EstablecerFormaPago(Guid.Empty, "Contado");
        (p.FormaPagoId, p.FormaPagoNombre).Should().Be((null, null), "sin forma, la del cliente");
        p.EstablecerSolicitud(new string('p', 150), ViaPedido.WhatsApp, true);
        (p.SolicitadoPor!.Length, p.Via, p.Urgente).Should().Be((PedidoVenta.LongitudMaximaSolicitante, ViaPedido.WhatsApp, true));
        p.EstablecerNotasInternas(" Cobrar antes ");
        p.NotasInternas.Should().Be("Cobrar antes");
    }

    [Fact]
    public void Lo_que_pesa_y_abulta_es_lo_que_se_va_a_entregar()
    {
        var p = Pedido(naranja: new MedidasDeLinea(1.5m, 4m, 40m), limon: new MedidasDeLinea(null, 1m, null));
        p.Carga.Should().Be(new CargaDeVenta(15m, 3m + 5m, 0.25m, 1), "10 naranjas son 3 bultos de 4, el último sin llenar, y el limón no dice lo que pesa");
        p.RegistrarEntrega([(p.Lineas[0].Id, 4m)]).EsCorrecto.Should().BeTrue();
        p.DarPorServido([p.Lineas[0].Id], null).EsCorrecto.Should().BeTrue();
        p.Carga.Kilos.Should().Be(6m);
        CargaDeVenta.De([(null, null, 3m)]).Should().Be(new CargaDeVenta(null, 0m, null, 0), "un servicio no abulta");
    }
}
