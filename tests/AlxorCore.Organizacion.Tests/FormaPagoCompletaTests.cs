using AlxorCore.Nucleo.Comun;
using AlxorCore.Organizacion.Aplicacion;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests;

/// <summary>Forma de pago completa: código, medio, uso, fin de mes y plazos con porcentaje propio.</summary>
public class FormaPagoCompletaTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly DateOnly Base = new(2025, 1, 15);

    private static readonly TramoVencimiento[] TreintaSetenta = [new(0, 30m), new(60, 70m)];

    [Fact]
    public void Los_tramos_reparten_el_total_por_su_porcentaje_y_vencen_a_sus_dias()
    {
        var fp = FormaPago.Crear(Empresa, "Anticipo", true, 0, false, tramos: TreintaSetenta).Valor;

        var vtos = fp.CalcularVencimientos(100.01m, Base);

        vtos.Should().HaveCount(2);
        vtos[0].Fecha.Should().Be(Base);
        vtos[0].Importe.Should().Be(30.00m);
        vtos[1].Fecha.Should().Be(Base.AddDays(60));
        vtos[1].Importe.Should().Be(70.01m, "el último plazo absorbe el redondeo y la suma cuadra con el total");
    }

    [Fact]
    public void Con_tramos_el_numero_de_plazos_y_los_dias_del_primero_salen_de_ellos()
    {
        var fp = FormaPago.Crear(Empresa, "50/50", true, 99, false, 5, 45, tramos: [new(30, 50m), new(90, 50m)]).Valor;

        fp.NumeroPlazos.Should().Be(2);
        fp.DiasVencimiento.Should().Be(30);
        fp.DiasEntrePlazos.Should().Be(0);
        fp.Tramos.Should().HaveCount(2);
    }

    [Theory]
    [InlineData(new[] { 60, 30 }, new[] { 50.0, 50.0 }, "forma_pago.tramos_orden")]
    [InlineData(new[] { 30, 60 }, new[] { 50.0, 49.0 }, "forma_pago.tramos_suma")]
    [InlineData(new[] { 30, 60 }, new[] { 0.0, 100.0 }, "forma_pago.tramo_porcentaje")]
    [InlineData(new[] { 30, 60 }, new[] { 33.333, 66.667 }, "forma_pago.tramo_porcentaje")]
    [InlineData(new[] { -1, 60 }, new[] { 50.0, 50.0 }, "forma_pago.tramo_dias")]
    [InlineData(new[] { 30 }, new[] { 100.0 }, "forma_pago.tramos_numero")]
    public void Los_tramos_mal_definidos_se_rechazan_con_su_motivo(int[] dias, double[] porcentajes, string codigo)
    {
        var tramos = dias.Zip(porcentajes, (d, p) => new TramoVencimiento(d, (decimal)p)).ToList();

        var r = FormaPago.Crear(Empresa, "Mala", true, 30, false, tramos: tramos);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be(codigo);
    }

    [Fact]
    public void Una_forma_al_contado_no_guarda_tramos_ni_fin_de_mes()
    {
        var fp = FormaPago.Crear(Empresa, "Contado", false, 0, true, finDeMes: true, tramos: TreintaSetenta).Valor;

        fp.Tramos.Should().BeEmpty();
        fp.FinDeMes.Should().BeFalse();
        fp.CalcularVencimientos(50m, Base).Should().ContainSingle().Which.Fecha.Should().Be(Base);
    }

    [Fact]
    public void A_fin_de_mes_cada_vencimiento_pasa_al_ultimo_dia_de_su_mes()
    {
        var fp = FormaPago.Crear(Empresa, "30 f.m.", true, 30, false, 2, 30, finDeMes: true).Valor;

        var vtos = fp.CalcularVencimientos(100m, Base);

        vtos.Select(v => v.Fecha).Should().Equal(new DateOnly(2025, 2, 28), new DateOnly(2025, 3, 31));
    }

    [Fact]
    public void Fin_de_mes_va_antes_que_el_dia_de_pago_fijo()
    {
        var fp = FormaPago.Crear(Empresa, "30 f.m. día 10", true, 30, false, diaPagoFijo: 10, finDeMes: true).Valor;

        fp.CalcularVencimientos(100m, Base).Single().Fecha.Should().Be(new DateOnly(2025, 3, 10),
            "15/01 + 30 días = 14/02, fin de mes 28/02 y el siguiente día 10 es el 10/03");
    }

    [Fact]
    public void El_resumen_dice_los_tramos_y_el_fin_de_mes()
    {
        FormaPago.Crear(Empresa, "Anticipo", true, 0, false, tramos: TreintaSetenta).Valor.ResumenPlazos.Should().Be("30 % a 0 d · 70 % a 60 d");
        FormaPago.Crear(Empresa, "60 f.m.", true, 60, false, finDeMes: true).Valor.ResumenPlazos.Should().Be("60 días, fin de mes");
        FormaPago.Crear(Empresa, "50 y 50", true, 30, false, tramos: [new(30, 50m), new(90, 50m)], diaPagoFijo: 5).Valor.ResumenPlazos
            .Should().Be("50 % a 30 d · 50 % a 90 d, día 5");
    }

    [Fact]
    public void Medio_y_uso_se_guardan_y_se_cambian()
    {
        var fp = FormaPago.Crear(Empresa, "Confirming 90", true, 90, false, medio: MedioPago.Confirming, uso: UsoFormaPago.Pagos).Valor;
        fp.Medio.Should().Be(MedioPago.Confirming);
        fp.Uso.Should().Be(UsoFormaPago.Pagos);

        fp.Actualizar("Recibo 30", true, 30, false, medio: MedioPago.Domiciliacion, uso: UsoFormaPago.Cobros).EsCorrecto.Should().BeTrue();
        fp.Medio.Should().Be(MedioPago.Domiciliacion);
        fp.Uso.Should().Be(UsoFormaPago.Cobros);
    }

    [Fact]
    public void Un_medio_o_un_uso_desconocidos_se_rechazan()
    {
        FormaPago.Crear(Empresa, "X", true, 30, false, medio: (MedioPago)42).Error.Codigo.Should().Be("forma_pago.medio_invalido");
        FormaPago.Crear(Empresa, "X", true, 30, false, uso: (UsoFormaPago)9).Error.Codigo.Should().Be("forma_pago.uso_invalido");
    }

    [Theory]
    [InlineData(" rec30 ", "REC30")]
    [InlineData("01", "01")]
    [InlineData("tr-30.a_b", "TR-30.A_B")]
    public void El_codigo_se_normaliza_a_mayusculas(string entrada, string esperado) =>
        FormaPago.NormalizarCodigo(entrada).Valor.Should().Be(esperado);

    [Theory]
    [InlineData("REC 30", "forma_pago.codigo_invalido")]
    [InlineData("RECIBO/30", "forma_pago.codigo_invalido")]
    [InlineData("CODIGOLARGO", "forma_pago.codigo_largo")]
    public void Un_codigo_con_espacios_simbolos_o_largo_se_rechaza(string entrada, string codigo) =>
        FormaPago.NormalizarCodigo(entrada).Error.Codigo.Should().Be(codigo);

    [Fact]
    public void Sin_codigo_no_hay_nada_que_normalizar() => FormaPago.NormalizarCodigo("  ").Valor.Should().BeNull();

    [Fact]
    public void El_siguiente_codigo_es_el_numerico_mayor_mas_uno_con_dos_cifras()
    {
        GuardarFormaPago.SiguienteCodigo([]).Should().Be("01");
        GuardarFormaPago.SiguienteCodigo(["01", "02", "REC30"]).Should().Be("03");
        GuardarFormaPago.SiguienteCodigo(["09"]).Should().Be("10");
        GuardarFormaPago.SiguienteCodigo(["01", "3", null]).Should().Be("04");
    }

    [Fact]
    public void Los_plazos_resueltos_llevan_los_tramos_y_el_fin_de_mes_de_la_forma()
    {
        var forma = FormaPagoDto.Desde(FormaPago.Crear(Empresa, "Anticipo", true, 0, false, finDeMes: true, tramos: TreintaSetenta).Valor);

        var plazos = PlazosPago.Resolver(forma, null);

        plazos.Tramos.Should().HaveCount(2);
        plazos.FinDeMes.Should().BeTrue();
        var vtos = plazos.Calcular(1000m, Base);
        vtos.Select(v => (v.Fecha, v.Importe)).Should().Equal((new DateOnly(2025, 1, 31), 300m), (new DateOnly(2025, 3, 31), 700m));
        plazos.PrimerVencimiento(Base).Should().Be(new DateOnly(2025, 1, 31));
        plazos.UltimoVencimiento(Base).Should().Be(new DateOnly(2025, 3, 31));
    }

    [Fact]
    public void Sin_forma_los_plazos_no_tienen_tramos_ni_fin_de_mes()
    {
        var plazos = PlazosPago.Resolver(null, null, 30);

        plazos.Tramos.Should().BeNull();
        plazos.FinDeMes.Should().BeFalse();
        plazos.Calcular(100m, Base).Single().Fecha.Should().Be(Base.AddDays(30));
    }

    [Fact]
    public void La_simulacion_da_fecha_importe_y_parte_de_cada_plazo()
    {
        var r = SimuladorFormaPago.Simular(new DatosFormaPago("Anticipo", true, 0, false, Tramos: TreintaSetenta), 1000m, Base);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.ResumenPlazos.Should().Be("30 % a 0 d · 70 % a 60 d");
        r.Valor.Vencimientos.Select(v => (v.Numero, v.Fecha, v.Importe, v.Porcentaje))
            .Should().Equal((1, Base, 300m, 30m), (2, Base.AddDays(60), 700m, 70m));
    }

    [Fact]
    public void La_simulacion_sin_importe_o_con_una_forma_mal_definida_explica_por_que()
    {
        SimuladorFormaPago.Simular(new DatosFormaPago("X", true, 30, false), 0m, Base).Error.Codigo.Should().Be("forma_pago.simulacion_importe");
        SimuladorFormaPago.Simular(new DatosFormaPago("X", true, 30, false, Tramos: [new(30, 50m), new(60, 40m)]), 100m, Base)
            .Error.Codigo.Should().Be("forma_pago.tramos_suma");
    }

    [Theory]
    [InlineData(MedioPago.NoIndicado, true, true, true)]
    [InlineData(MedioPago.Otro, true, true, true)]
    [InlineData(MedioPago.Domiciliacion, true, false, false)]
    [InlineData(MedioPago.Transferencia, false, true, false)]
    [InlineData(MedioPago.Confirming, false, false, true)]
    [InlineData(MedioPago.Efectivo, false, false, false)]
    [InlineData(MedioPago.Pagare, false, false, false)]
    public void Cada_medio_dice_si_admite_remesa_de_recibos_transferencia_o_confirming(MedioPago medio, bool recibos, bool transferencia, bool confirming)
    {
        MediosPago.AdmiteRemesaRecibos(medio).Should().Be(recibos);
        MediosPago.AdmiteTransferencia(medio).Should().Be(transferencia);
        MediosPago.AdmiteConfirming(medio).Should().Be(confirming);
    }

    [Fact]
    public void Los_medios_que_no_salen_en_un_fichero_de_pago_dicen_por_que()
    {
        MediosPago.MotivoSinFicheroPago(MedioPago.Domiciliacion).Should().Contain("lo carga el proveedor");
        MediosPago.MotivoSinFicheroPago(MedioPago.Pagare).Should().Be("se paga con pagaré, no desde un fichero bancario.");
        MediosPago.MotivoSinFicheroPago(MedioPago.Transferencia).Should().BeNull();
        MediosPago.MotivoSinFicheroPago(MedioPago.Confirming).Should().BeNull();
    }

    [Theory]
    [InlineData(UsoFormaPago.Ambos, true, true)]
    [InlineData(UsoFormaPago.Cobros, true, false)]
    [InlineData(UsoFormaPago.Pagos, false, true)]
    public void El_uso_dice_si_vale_para_cobros_y_para_pagos(UsoFormaPago uso, bool cobros, bool pagos)
    {
        MediosPago.ValeParaCobros(uso).Should().Be(cobros);
        MediosPago.ValeParaPagos(uso).Should().Be(pagos);
    }
}
