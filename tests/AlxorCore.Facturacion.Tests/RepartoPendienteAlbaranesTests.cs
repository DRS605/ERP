using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>
/// T7e2a: lo entregado y aún sin facturar de cada línea de un pedido se atribuye a sus albaranes más recientes
/// (<see cref="RepartoPendienteAlbaranes"/>). Lo usan las compras; el albarán de venta sabe por sí mismo lo que tiene facturado.
/// </summary>
public class RepartoPendienteAlbaranesTests
{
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
}
