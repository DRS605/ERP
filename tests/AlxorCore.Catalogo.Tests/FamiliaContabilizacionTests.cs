using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

public class FamiliaContabilizacionTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    [Fact]
    public void Establece_contabilizacion_y_normaliza()
    {
        var f = Familia.Crear(Grupo, "Bebidas", null, null, Reloj).Valor;
        var prov = Guid.NewGuid();
        f.EstablecerContabilizacion("  70000001  ", "60000001", "iva21", prov, 35m, Reloj);

        f.CuentaVentas.Should().Be("70000001");
        f.CuentaCompras.Should().Be("60000001");
        f.CodigoIvaDefecto.Should().Be("IVA21");
        f.ProveedorHabitualId.Should().Be(prov);
        f.MargenObjetivo.Should().Be(35m);
    }

    [Fact]
    public void Valores_vacios_o_fuera_de_rango_quedan_nulos()
    {
        var f = Familia.Crear(Grupo, "Varios", null, null, Reloj).Valor;
        f.EstablecerContabilizacion("700", "600", "IVA10", Guid.NewGuid(), 50m, Reloj);
        f.EstablecerContabilizacion("  ", "  ", "  ", Guid.Empty, 150m, Reloj);

        f.CuentaVentas.Should().BeNull();
        f.CodigoIvaDefecto.Should().BeNull();
        f.ProveedorHabitualId.Should().BeNull();
        f.MargenObjetivo.Should().BeNull();
    }
}
