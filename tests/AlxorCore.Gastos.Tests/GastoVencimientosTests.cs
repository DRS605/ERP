using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Gastos.Tests;

/// <summary>Vencimientos (plazos de pago) de un gasto y reparto de lo pagado entre ellos.</summary>
public sealed class GastoVencimientosTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Fecha = new(2026, 6, 1);

    // Base 100 + IVA 21 % = 121.
    private static Gasto Nuevo() =>
        Gasto.Registrar(Empresa, null, "Prov SL", "Concepto", Fecha, 100m, "IVA21", 0m, Reloj).Valor;

    [Fact]
    public void Un_gasto_nuevo_vence_en_su_fecha_hasta_que_se_le_generan_los_plazos()
    {
        var g = Nuevo();

        g.FechaVencimiento.Should().Be(Fecha);
        g.FormaPagoId.Should().BeNull();
    }

    [Fact]
    public void Genera_un_vencimiento_por_plazo_que_suman_el_total()
    {
        var g = Nuevo();
        var forma = Guid.NewGuid();

        g.GenerarVencimientos(forma, true, 30, 3, 30, null);

        g.FormaPagoId.Should().Be(forma);
        g.Vencimientos.Select(v => v.Numero).Should().Equal(1, 2, 3);
        g.Vencimientos.Select(v => v.Fecha).Should().Equal(Fecha.AddDays(30), Fecha.AddDays(60), Fecha.AddDays(90));
        g.Vencimientos.Select(v => v.Importe).Should().Equal(40.33m, 40.33m, 40.34m);
        g.Vencimientos.Sum(v => v.Importe).Should().Be(g.Total);
        g.Vencimientos.Should().OnlyContain(v => v.EmpresaId == Empresa);
        g.FechaVencimiento.Should().Be(Fecha.AddDays(90));
    }

    [Fact]
    public void Cada_plazo_se_lleva_a_los_dias_de_pago_del_mes()
    {
        var g = Nuevo();

        g.GenerarVencimientos(null, true, 30, 2, 30, [10, 25]);

        // 01/06 + 30 = 01/07 → 10/07; 01/06 + 60 = 31/07 → 10/08.
        g.Vencimientos.Select(v => v.Fecha).Should().Equal(new DateOnly(2026, 7, 10), new DateOnly(2026, 8, 10));
    }

    [Fact]
    public void Al_contado_hay_un_unico_vencimiento_en_la_fecha_del_gasto()
    {
        var g = Nuevo();

        g.GenerarVencimientos(Guid.Empty, false, 30, 3, 30, [10]);

        g.FormaPagoId.Should().BeNull();
        g.Vencimientos.Should().ContainSingle();
        g.Vencimientos[0].Fecha.Should().Be(Fecha);
        g.Vencimientos[0].Importe.Should().Be(121m);
        g.FechaVencimiento.Should().Be(Fecha);
    }

    [Fact]
    public void Volver_a_generar_reemplaza_los_plazos_anteriores()
    {
        var g = Nuevo();
        g.GenerarVencimientos(null, true, 30, 3, 30, null);
        g.Modificar("Concepto", Fecha.AddDays(10), null, "Prov SL", Reloj);

        g.GenerarVencimientos(null, true, 60, 1, 0, null);

        g.Vencimientos.Should().ContainSingle().Which.Fecha.Should().Be(Fecha.AddDays(70));
        g.FechaVencimiento.Should().Be(Fecha.AddDays(70));
    }

    [Fact]
    public void La_vista_lleva_la_forma_la_fecha_de_vencimiento_y_los_plazos()
    {
        var g = Nuevo();
        g.GenerarVencimientos(null, true, 30, 2, 30, null);

        var dto = GastoDto.Desde(g);

        dto.FechaVencimiento.Should().Be(Fecha.AddDays(60));
        dto.Vencimientos.Should().Equal(new VencimientoGastoDto(1, Fecha.AddDays(30), 60.50m), new VencimientoGastoDto(2, Fecha.AddDays(60), 60.50m));
    }

    [Fact]
    public void Lo_pagado_salda_primero_los_plazos_que_vencen_antes()
    {
        var g = Nuevo();
        g.GenerarVencimientos(null, true, 30, 3, 30, null);

        var pendientes = GastoDto.Desde(g).PendientePorVencimiento(50m);

        pendientes.Select(p => p.Pendiente).Should().Equal(0m, 30.66m, 40.34m);
        pendientes.Select(p => p.Importe).Should().Equal(40.33m, 40.33m, 40.34m);
    }

    [Fact]
    public void Pagado_de_mas_deja_todos_los_plazos_a_cero()
    {
        var g = Nuevo();
        g.GenerarVencimientos(null, true, 30, 2, 30, null);

        GastoDto.Desde(g).PendientePorVencimiento(500m).Should().OnlyContain(p => p.Pendiente == 0m);
    }

    [Fact]
    public void Una_vista_sin_plazos_vence_entera_en_su_fecha_de_vencimiento()
    {
        var dto = new GastoDto(Guid.NewGuid(), null, "Prov", "Gasto", Fecha, 100m, "IVA21", 21m, 21m, 0m, 0m, 121m, "Registrado",
            FechaVencimiento: Fecha.AddDays(15));

        dto.PendientePorVencimiento(21m).Should().ContainSingle()
            .Which.Should().Be(new VencimientoGastoPendiente(1, Fecha.AddDays(15), 121m, 100m));

        (dto with { FechaVencimiento = null }).PendientePorVencimiento(0m).Single().Fecha.Should().Be(Fecha);
    }
}
