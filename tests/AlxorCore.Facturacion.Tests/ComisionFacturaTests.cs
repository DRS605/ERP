using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

public class ComisionFacturaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Fecha = new(2026, 1, 15);

    private static readonly ClienteFacturado Cliente =
        new(Guid.NewGuid(), "Cliente SL", "B12345674", "Calle 1", "28001", "Madrid", "Madrid", "ES");

    private static Factura Emitir(params NuevaLinea[] lineas) =>
        Factura.Emitir(Guid.NewGuid(), new NumeroFactura("FA", 2026, 1), Fecha, Fecha, Cliente, lineas, 0m, Reloj).Valor;

    [Fact]
    public void Sin_fijar_la_comision_la_factura_no_la_tiene_congelada()
    {
        var f = Emitir(new NuevaLinea("A", 1m, 100m, "IVA21", 21m));

        f.ComisionCongelada.Should().BeFalse();
        f.ImporteComision.Should().Be(0m);
        f.Lineas.Single().PorcentajeComision.Should().BeNull();
    }

    [Fact]
    public void Con_comercial_cada_linea_congela_su_porcentaje_y_la_factura_suma_las_comisiones()
    {
        var f = Emitir(new NuevaLinea("A", 2m, 100m, "IVA21", 21m), new NuevaLinea("B", 1m, 50m, "IVA21", 21m, 10m));
        f.EstablecerComercial(Guid.NewGuid(), "Juan");

        f.FijarComisiones(l => l.Descripcion == "A" ? 5m : 3.5m);

        f.ComisionCongelada.Should().BeTrue();
        f.Lineas[0].PorcentajeComision.Should().Be(5m);
        f.Lineas[0].ImporteComision.Should().Be(10m);      // 200 × 5 %
        f.Lineas[1].ImporteComision.Should().Be(1.58m);    // 45 × 3,5 % = 1,575 → 1,58
        f.ImporteComision.Should().Be(11.58m);
    }

    [Fact]
    public void Sin_comercial_queda_congelada_a_cero()
    {
        var f = Emitir(new NuevaLinea("A", 1m, 100m, "IVA21", 21m));

        f.FijarComisiones(_ => 7m);

        f.ComisionCongelada.Should().BeTrue();
        f.Lineas.Single().PorcentajeComision.Should().BeNull();
        f.ImporteComision.Should().Be(0m);
    }
}
