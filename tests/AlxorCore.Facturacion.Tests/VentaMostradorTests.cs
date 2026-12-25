using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>Lo que se cobra en el mostrador y los tickets que se dejan a medias.</summary>
public class VentaMostradorTests
{
    private static readonly TimeOnly Hora = new(10, 5, 33, 412);
    private static readonly Autor Ana = new(Guid.NewGuid(), "Ana");

    private static AlxorCore.Nucleo.Resultados.Resultado<VentaMostrador> Vender(decimal total, bool sabemosQuien, params CobroMostrador[] cobros) => VentaMostrador.Crear(Hora, " Ana ", cobros, total, sabemosQuien);

    [Fact]
    public void Se_paga_de_varias_maneras_y_se_dice_el_cambio()
    {
        var venta = Vender(42.45m, false, new(" Tarjeta ", 30m), new("Efectivo", 12.45m, 20m)).Valor;

        venta.Cobros.Should().Equal(new CobroMostrador("Tarjeta", 30m), new CobroMostrador("Efectivo", 12.45m, 20m));
        venta.Cobros.Select(c => c.Cambio).Should().Equal(0m, 7.55m);
        (venta.Cobrado, venta.Pendiente, venta.Metodos, venta.Atendio, venta.Hora).Should().Be((42.45m, 0m, "Tarjeta y efectivo", "Ana", new TimeOnly(10, 5, 33)));
    }

    [Theory]
    [InlineData("Efectivo", "Efectivo")]
    [InlineData("Efectivo|efectivo", "Efectivo")]
    [InlineData("Efectivo|Bizum", "Efectivo y Bizum")]
    [InlineData("Tarjeta|Bizum|Cheque", "Tarjeta, Bizum y cheque")]
    public void Dice_con_que_se_pago(string metodos, string esperado)
    {
        var suyos = metodos.Split('|');
        Vender(suyos.Length, false, suyos.Select(m => new CobroMostrador(m, 1m)).ToArray()).Valor.Metodos.Should().Be(esperado);
    }

    [Fact]
    public void Solo_queda_a_deber_quien_se_sabe_quien_es()
    {
        Vender(10m, false, new CobroMostrador("Efectivo", 4m)).Error.Codigo.Should().Be("ticket.sin_cobrar");
        var fiado = Vender(10m, true, new CobroMostrador("Efectivo", 4m)).Valor;
        fiado.Pendiente.Should().Be(6m);
        var entero = Vender(10m, true).Valor;
        (entero.Pendiente, entero.Metodos).Should().Be((10m, null));
    }

    [Fact]
    public void Lo_que_no_cuadra_no_se_cobra()
    {
        Vender(10m, true, new CobroMostrador("Efectivo", 10.01m)).Error.Codigo.Should().Be("ticket.cobro_excedido");
        Vender(10m, true, new CobroMostrador("Efectivo", 10m, 5m)).Error.Codigo.Should().Be("ticket.entregado_corto");
        Vender(10m, true, new CobroMostrador("Efectivo", 0m)).Error.Codigo.Should().Be("ticket.cobro_no_valido");
        Vender(10m, true, new CobroMostrador("Efectivo", 12m), new CobroMostrador("Tarjeta", -2m)).Error.Codigo.Should().Be("ticket.cobro_no_valido");
        Vender(10m, true, new CobroMostrador(" ", 10m)).Error.Codigo.Should().Be("ticket.cobro_sin_metodo");
        Vender(11m, true, Enumerable.Repeat(new CobroMostrador("Efectivo", 1m), 11).ToArray()).Error.Codigo.Should().Be("ticket.demasiados_cobros");
        Vender(10m, false, new CobroMostrador("Efectivo", 10m, 10m)).Valor.Cobros.Single().Entregado.Should().BeNull("si da lo justo no hay cambio que decir");
    }

    [Fact]
    public void Un_ticket_a_medias_se_reconoce_por_su_nombre_por_el_cliente_o_por_quien_lo_dejo()
    {
        var ahora = new DateTimeOffset(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);
        LineaAparcada[] lineas = [new(Guid.NewGuid(), "Aceite", 2m), new(null, " Arreglo ", 1m, 5.5m, 10m, "IVA21")];
        TicketAparcado Aparcar(string? nombre, (Guid, string)? cliente = null) => TicketAparcado.Crear(Guid.NewGuid(), nombre, cliente, false, lineas, 28.804m, Ana, ahora).Valor;

        Aparcar(" Mesa 4 ", (Guid.NewGuid(), "Bar")).Nombre.Should().Be("Mesa 4");
        Aparcar(" ", (Guid.NewGuid(), "Bar")).Nombre.Should().Be("Bar");
        var suyo = Aparcar(null);
        (suyo.Nombre, suyo.Total, suyo.AparcadoPorNombre, suyo.AparcadoEn, suyo.ClienteId).Should().Be(("Ticket de Ana", 28.8m, "Ana", ahora, null));
        suyo.Lineas.Should().Equal(lineas[0], lineas[1] with { Descripcion = "Arreglo" });
        Aparcar(new string('x', 200)).Nombre.Should().HaveLength(TicketAparcado.LongitudMaximaNombre);
    }

    [Fact]
    public void Un_ticket_a_medias_lleva_algo_y_se_sabe_que_es()
    {
        string Rechazo(params LineaAparcada[] lineas) => TicketAparcado.Crear(Guid.NewGuid(), "x", null, false, lineas, 0m, Ana, DateTimeOffset.UnixEpoch).Error.Codigo;

        Rechazo().Should().Be("ticket.sin_lineas");
        Rechazo(new LineaAparcada(null, " ", 1m)).Should().Be("ticket.linea_no_valida");
        Rechazo(new LineaAparcada(Guid.NewGuid(), "Aceite", 0m)).Should().Be("ticket.linea_no_valida");
    }
}
