using AlxorCore.Inventario.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Inventario.Tests;

/// <summary>Al corregir un albarán solo se mueve la diferencia entre lo que salió y lo que ha de haber salido.</summary>
public class PlanDeCorreccionTests
{
    private static readonly Guid Central = Guid.NewGuid();
    private static readonly Guid Tienda = Guid.NewGuid();
    private static readonly SitioSalida L1 = new(Central, null, "L1");
    private static readonly SitioSalida L2 = new(Central, null, "L2");
    private static readonly SitioSalida L1DeTienda = new(Tienda, null, "L1");

    [Fact]
    public void Si_queda_menos_vuelve_lo_ultimo_que_salio()
    {
        var plan = PlanDeCorreccion.Hacer([(L1, 6m), (L2, 4m)], [(null, 7m)]);

        plan.SeQueda.Should().Equal((L1, 6m), (L2, 1m));
        plan.Vuelve.Should().Equal((L2, 3m));
        plan.Falta.Should().BeEmpty();
    }

    [Fact]
    public void Si_queda_mas_solo_falta_la_diferencia()
    {
        var plan = PlanDeCorreccion.Hacer([(L1, 6m)], [(null, 8m)]);

        plan.Vuelve.Should().BeEmpty();
        plan.Falta.Should().Equal(((string?)null, 2m));
    }

    [Fact]
    public void Lo_del_lote_elegido_se_asegura_antes_que_lo_que_va_sin_lote()
    {
        var plan = PlanDeCorreccion.Hacer([(L1, 6m), (L2, 4m)], [(null, 5m), ("L1", 5m)]);

        plan.SeQueda.Should().Equal((L1, 6m), (L2, 4m));
        plan.Vuelve.Should().BeEmpty();
        plan.Falta.Should().BeEmpty();
    }

    [Fact]
    public void Elegir_otro_lote_devuelve_el_que_salio_y_saca_el_elegido()
    {
        var plan = PlanDeCorreccion.Hacer([(L1, 6m)], [("L2", 6m)]);

        plan.SeQueda.Should().BeEmpty();
        plan.Vuelve.Should().Equal((L1, 6m));
        plan.Falta.Should().Equal(("L2", 6m));
    }

    [Fact]
    public void Si_ha_de_salir_de_otro_almacen_vuelve_lo_que_salio_de_los_demas()
    {
        var plan = PlanDeCorreccion.Hacer([(L1, 6m), (L1DeTienda, 2m)], [("L1", 8m)], Tienda);

        plan.SeQueda.Should().Equal((L1DeTienda, 2m));
        plan.Vuelve.Should().Equal((L1, 6m));
        plan.Falta.Should().Equal(("L1", 6m));
    }

    [Fact]
    public void Si_no_queda_nada_vuelve_todo()
    {
        PlanDeCorreccion.Hacer([(L1, 6m), (L2, 4m)], []).Vuelve.Should().Equal((L2, 4m), (L1, 6m));
    }
}
