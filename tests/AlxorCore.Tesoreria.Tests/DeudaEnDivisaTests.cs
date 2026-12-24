using AlxorCore.Tesoreria.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Tesoreria.Tests;

public class DeudaEnDivisaTests
{
    private static readonly DeudaEnDivisa Deuda = new("USD", [new PlazoEnDivisa(20m, 16.67m), new PlazoEnDivisa(16.3m, 13.58m)]);

    [Theory]
    [InlineData(36.3, 30.25, "toda")]
    [InlineData(20, 16.67, "el primer plazo entero salda justo los suyos")]
    [InlineData(10, 8.34, "medio primer plazo")]
    [InlineData(28, 23.34, "el primero y casi medio segundo")]
    [InlineData(19.999, 16.66, "falta algo por pagar: queda un céntimo")]
    [InlineData(0.001, 0, "nada")]
    public void Lo_que_se_paga_en_su_moneda_salda_los_euros_de_cada_plazo(decimal enDivisa, decimal euros, string porque) =>
        Deuda.EurosQueSalda(enDivisa).Should().Be(euros, porque);

    [Fact]
    public void Unos_euros_sin_decir_mas_se_pasan_al_cambio_de_la_factura()
    {
        Deuda.EnSuMoneda(16.67m).Should().Be(20m);
        Deuda.EnSuMoneda(30.25m).Should().Be(36.3m);
        Deuda.EnSuMoneda(5m).Should().Be(6m);
        (Deuda.Pendiente, Deuda.PendienteEuros).Should().Be((36.3m, 30.25m));
    }

    [Fact]
    public void Lo_que_queda_despues_de_pagar_una_parte_salda_justo_lo_que_faltaba()
    {
        var queda = Deuda.Menos(25m);
        queda.Pendiente.Should().Be(Deuda.Pendiente - 25m);
        (Deuda.EurosQueSalda(25m) + queda.PendienteEuros).Should().Be(Deuda.PendienteEuros);
        Deuda.Menos(Deuda.Pendiente).Plazos.Should().BeEmpty();
    }

    [Fact]
    public void Un_plazo_ya_pagado_no_cuenta()
    {
        var deuda = Deuda with { Plazos = [new PlazoEnDivisa(0m, 0m), new PlazoEnDivisa(16.3m, 13.58m)] };
        deuda.EurosQueSalda(16.3m).Should().Be(13.58m);
        deuda.EurosQueSalda(8.15m).Should().Be(6.79m);
    }

    [Fact]
    public void El_cobro_guarda_lo_que_salda_lo_que_se_pago_y_lo_que_entro()
    {
        var cobro = Movimiento.Crear(Guid.NewGuid(), TipoDocumentoTesoreria.Factura, Guid.NewGuid(), SentidoMovimiento.Cobro, 16.67m, new DateOnly(2026, 1, 5), "Transferencia",
            new RelojFijo(), new CobroEnDivisa("USD", 20m, -0.42m)).Valor;

        (cobro.Importe, cobro.Divisa, cobro.ImporteDivisa, cobro.DiferenciaCambio, cobro.ImporteBanco).Should().Be((16.67m, "USD", 20m, -0.42m, 16.25m));
    }

    [Theory]
    [InlineData(0, 10, 0)]
    [InlineData(10, 0, 0)]
    [InlineData(10, 10, -10.01)]
    public void Sin_importe_no_hay_cobro(decimal salda, decimal enDivisa, decimal diferencia) =>
        Movimiento.Crear(Guid.NewGuid(), TipoDocumentoTesoreria.Factura, Guid.NewGuid(), SentidoMovimiento.Cobro, salda, new DateOnly(2026, 1, 5), null,
            new RelojFijo(), new CobroEnDivisa("USD", enDivisa, diferencia)).Error.Codigo.Should().Be("movimiento.importe_invalido");
}
