using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

public class ArticuloLogisticaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    private static Producto Nuevo() => Producto.Crear(Empresa, "ART1", "Caja de tomate 5kg", TipoProducto.Bien, 10m, 6m, "IVA4", "ud", Reloj).Valor;

    [Fact]
    public void Establece_ficha_logistica_y_normaliza()
    {
        var p = Nuevo();
        p.EstablecerFichaLogistica(4.8m, 5.2m, 12m, 30m, 40m, "es", "07020000", "8412345678901", "  Bonnysa  ", "Cooperativa");

        p.PesoNeto.Should().Be(4.8m);
        p.PesoBruto.Should().Be(5.2m);
        p.Alto.Should().Be(12m);
        p.PaisOrigen.Should().Be("ES");
        p.CodigoIntrastat.Should().Be("07020000");
        p.CodigoBarras.Should().Be("8412345678901");
        p.Marca.Should().Be("Bonnysa");
        p.Fabricante.Should().Be("Cooperativa");
    }

    [Fact]
    public void Valores_no_positivos_o_vacios_quedan_nulos()
    {
        var p = Nuevo();
        p.EstablecerFichaLogistica(4m, 5m, 1m, 1m, 1m, "ES", "x", "y", "m", "f");
        p.EstablecerFichaLogistica(-1m, 0m, null, null, null, "  ", "  ", "  ", "  ", "  ");

        p.PesoNeto.Should().BeNull();
        p.PesoBruto.Should().BeNull();
        p.PaisOrigen.Should().BeNull();
        p.Marca.Should().BeNull();
    }
}
