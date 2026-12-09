using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

public class CategoriaTerceroTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    [Fact]
    public void Crear_recorta_el_nombre_y_queda_activa()
    {
        var r = CategoriaTercero.Crear(Grupo, "  Mayorista  ", AmbitoCategoria.Cliente, Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Nombre.Should().Be("Mayorista");
        r.Valor.Activo.Should().BeTrue();
        r.Valor.Ambito.Should().Be(AmbitoCategoria.Cliente);
    }

    [Fact]
    public void Crear_falla_si_el_nombre_esta_vacio()
    {
        CategoriaTercero.Crear(Grupo, "   ", AmbitoCategoria.Ambos, Reloj).EsFallo.Should().BeTrue();
    }

    [Theory]
    [InlineData(AmbitoCategoria.Cliente, true, false)]
    [InlineData(AmbitoCategoria.Proveedor, false, true)]
    [InlineData(AmbitoCategoria.Ambos, true, true)]
    public void El_ambito_determina_a_quien_aplica(AmbitoCategoria ambito, bool cliente, bool proveedor)
    {
        var c = CategoriaTercero.Crear(Grupo, "X", ambito, Reloj).Valor;

        c.AplicaACliente.Should().Be(cliente);
        c.AplicaAProveedor.Should().Be(proveedor);
    }

    [Fact]
    public void Actualizar_cambia_nombre_ambito_y_estado()
    {
        var c = CategoriaTercero.Crear(Grupo, "Mayorista", AmbitoCategoria.Cliente, Reloj).Valor;

        var r = c.Actualizar("Gran cuenta", AmbitoCategoria.Ambos, false, Reloj);

        r.EsCorrecto.Should().BeTrue();
        c.Nombre.Should().Be("Gran cuenta");
        c.Ambito.Should().Be(AmbitoCategoria.Ambos);
        c.Activo.Should().BeFalse();
    }
}
