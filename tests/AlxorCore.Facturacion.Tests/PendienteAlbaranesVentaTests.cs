using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>
/// T7e2a: lo entregado y aún sin facturar de cada línea se atribuye a los albaranes más recientes del pedido
/// (<see cref="RepartoPendienteAlbaranes"/>), y el pedido de venta lo valora por albarán con su precio, su
/// descuento y sus cargos porcentuales.
/// </summary>
public class PendienteAlbaranesVentaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid A = Guid.NewGuid();
    private static readonly Guid B = Guid.NewGuid();

    private static AlbaranReparto Albaran(Guid id, int dia, int numero, params (Guid Linea, decimal Cantidad)[] lineas) =>
        new(id, new DateOnly(2026, 3, dia), numero, lineas.Select(l => new LineaAlbaranReparto(l.Linea, l.Cantidad)).ToList());

    [Fact]
    public void Lo_pendiente_va_a_los_albaranes_mas_recientes()
    {
        var a1 = Guid.NewGuid();
        var a2 = Guid.NewGuid();
        var a3 = Guid.NewGuid();
        var reparto = RepartoPendienteAlbaranes.Repartir(
            new Dictionary<Guid, decimal> { [A] = 5m },
            [Albaran(a1, 1, 1, (A, 4m)), Albaran(a2, 2, 2, (A, 3m)), Albaran(a3, 3, 3, (A, 3m))]);

        reparto.Should().NotContainKey(a1);
        reparto[a2][A].Should().Be(2m);
        reparto[a3][A].Should().Be(3m);
    }

    [Fact]
    public void A_igual_fecha_decide_el_numero_y_cada_linea_se_reparte_por_su_cuenta()
    {
        var a1 = Guid.NewGuid();
        var a2 = Guid.NewGuid();
        var reparto = RepartoPendienteAlbaranes.Repartir(
            new Dictionary<Guid, decimal> { [A] = 1m, [B] = 6m },
            [Albaran(a2, 5, 8, (A, 2m), (B, 4m)), Albaran(a1, 5, 7, (A, 2m), (B, 4m))]);

        reparto[a2].Should().BeEquivalentTo(new Dictionary<Guid, decimal> { [A] = 1m, [B] = 4m });
        reparto[a1].Should().BeEquivalentTo(new Dictionary<Guid, decimal> { [B] = 2m });
    }

    [Fact]
    public void Sin_nada_pendiente_no_sale_ningun_albaran_y_lo_que_no_cabe_no_se_atribuye()
    {
        RepartoPendienteAlbaranes.Repartir(new Dictionary<Guid, decimal> { [A] = 0m }, [Albaran(Guid.NewGuid(), 1, 1, (A, 4m))])
            .Should().BeEmpty();

        var a1 = Guid.NewGuid();
        var reparto = RepartoPendienteAlbaranes.Repartir(new Dictionary<Guid, decimal> { [A] = 9m }, [Albaran(a1, 1, 1, (A, 4m))]);
        reparto[a1][A].Should().Be(4m);
    }

    private static PedidoVenta Pedido()
    {
        var p = PedidoVenta.Crear(Guid.NewGuid(), Guid.NewGuid(), "Cliente SL", new DateOnly(2026, 3, 1), 1, null,
            new (Guid?, string, decimal, decimal, decimal, string)[]
            {
                (Guid.NewGuid(), "Naranja", 10m, 2m, 10m, "IVA4"),   // 1,80 € la unidad con descuento
                (Guid.NewGuid(), "Servicio", 2m, 100m, 0m, "IVA21"),
            }, Reloj).Valor;
        p.Confirmar().EsCorrecto.Should().BeTrue();
        return p;
    }

    [Fact]
    public void El_pedido_valora_lo_pendiente_de_cada_albaran_con_su_precio_y_descuento()
    {
        var p = Pedido();
        var naranja = p.Lineas[0].Id;
        var servicio = p.Lineas[1].Id;
        p.RegistrarEntrega(new[] { (naranja, 4m), (servicio, 1m) }).EsCorrecto.Should().BeTrue();
        p.Facturar(Guid.NewGuid(), p.PrepararFactura().Valor, conCargosFijos: true).EsCorrecto.Should().BeTrue();
        p.RegistrarEntrega(new[] { (naranja, 5m) }).EsCorrecto.Should().BeTrue();

        var primero = Guid.NewGuid();
        var segundo = Guid.NewGuid();
        var pendientes = p.PendienteAlbaranes([
            Albaran(primero, 2, 1, (naranja, 4m), (servicio, 1m)),
            Albaran(segundo, 4, 2, (naranja, 5m)),
        ]);

        pendientes.Should().ContainSingle();
        pendientes[segundo].Should().BeEquivalentTo(new[] { new BasePorIva("IVA4", 9m) });
    }

    [Fact]
    public void Los_cargos_porcentuales_del_pedido_se_aplican_sobre_cada_albaran()
    {
        var p = Pedido();
        p.EstablecerCargos(new[]
        {
            ("Portes", 20m, (string?)"IVA21", false, false),
            ("Rappel", 10m, (string?)"IVA21", true, true),
        }).EsCorrecto.Should().BeTrue();
        var servicio = p.Lineas[1].Id;
        p.RegistrarEntrega(new[] { (servicio, 2m) }).EsCorrecto.Should().BeTrue();

        var albaran = Guid.NewGuid();
        var pendientes = p.PendienteAlbaranes([Albaran(albaran, 2, 1, (servicio, 2m))]);

        // 200 de servicio menos el rappel del 10 %; los portes fijos no son de ningún albarán.
        pendientes[albaran].Should().BeEquivalentTo(new[] { new BasePorIva("IVA21", 180m) });
    }

    [Fact]
    public void Un_pedido_en_borrador_o_sin_nada_entregado_no_tiene_albaranes_pendientes()
    {
        var borrador = PedidoVenta.Crear(Guid.NewGuid(), Guid.NewGuid(), "Cliente SL", new DateOnly(2026, 3, 1), 1, null,
            new (Guid?, string, decimal, decimal, decimal, string)[] { (null, "Caja", 1m, 10m, 0m, "IVA21") }, Reloj).Valor;
        borrador.PendienteAlbaranes([Albaran(Guid.NewGuid(), 1, 1, (borrador.Lineas[0].Id, 1m))]).Should().BeEmpty();

        var p = Pedido();
        p.PendienteAlbaranes([]).Should().BeEmpty();
    }
}
