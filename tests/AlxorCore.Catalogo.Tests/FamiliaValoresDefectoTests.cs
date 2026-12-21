using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

public class FamiliaValoresDefectoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    [Fact]
    public void Establece_los_valores_por_defecto_y_normaliza()
    {
        var f = Familia.Crear(Grupo, "Bebidas", null, null, Reloj).Valor;
        var prov = Guid.NewGuid();
        f.EstablecerValoresDefecto("iva21", prov, 35m, Reloj);

        f.CodigoIvaDefecto.Should().Be("IVA21");
        f.ProveedorHabitualId.Should().Be(prov);
        f.MargenObjetivo.Should().Be(35m);
    }

    [Fact]
    public void Valores_vacios_o_fuera_de_rango_quedan_nulos()
    {
        var f = Familia.Crear(Grupo, "Varios", null, null, Reloj).Valor;
        f.EstablecerValoresDefecto("IVA10", Guid.NewGuid(), 50m, Reloj);
        f.EstablecerValoresDefecto("  ", Guid.Empty, 150m, Reloj);

        f.CodigoIvaDefecto.Should().BeNull();
        f.ProveedorHabitualId.Should().BeNull();
        f.MargenObjetivo.Should().BeNull();
    }
}
