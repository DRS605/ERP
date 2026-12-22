using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>
/// B0-13: los precios unitarios se guardan con 4 decimales (antes la ficha, el histórico y los proveedores
/// los dejaban en 2 sin avisar). Un quinto decimal se redondea a 4, mitad hacia arriba.
/// </summary>
public class PreciosCuatroDecimalesTests
{
    private static readonly Guid Grupo = Guid.NewGuid();
    private static readonly IReloj Reloj = new RelojFijo();

    private static Producto Articulo(decimal venta, decimal compra) =>
        Producto.Crear(Grupo, "TOR-1", "Tornillo M4", TipoProducto.Bien, venta, compra, "IVA21", "ud", Reloj,
            unidadCompra: "caja", factorCompra: 12m).Valor;

    [Fact]
    public void La_ficha_conserva_cuatro_decimales_al_crear_y_al_actualizar()
    {
        var p = Articulo(0.1234m, 0.0567m);
        p.PrecioUnitario.Should().Be(0.1234m);
        p.PrecioCompra.Should().Be(0.0567m);

        p.Actualizar("TOR-1", "Tornillo M4", TipoProducto.Bien, 1.2345m, 0.0089m, "IVA21", "ud", Reloj,
            unidadCompra: "caja", factorCompra: 12m).EsCorrecto.Should().BeTrue();
        p.PrecioUnitario.Should().Be(1.2345m);
        p.PrecioCompra.Should().Be(0.0089m);
    }

    [Fact]
    public void Un_quinto_decimal_se_redondea_a_cuatro()
    {
        var p = Articulo(0.12345m, 0.00004m);
        p.PrecioUnitario.Should().Be(0.1235m);
        p.PrecioCompra.Should().Be(0m);
    }

    [Fact]
    public void El_precio_por_unidad_de_compra_tambien_lleva_cuatro_decimales()
    {
        // 0,1234 €/ud × 12 ud por caja = 1,4808 €/caja (antes 1,48).
        Articulo(0.5m, 0.1234m).PrecioCompraPorUnidadCompra.Should().Be(1.4808m);
    }

    [Fact]
    public void El_precio_de_cada_proveedor_conserva_cuatro_decimales()
    {
        var condiciones = ProveedorArticulo.Crear(Articulo(0.5m, 0.1m), Guid.NewGuid(), new CondicionesProveedor("R-1"), Reloj).Valor;
        condiciones.EstablecerPrecios([new DatosPrecioProveedor(new DateOnly(2026, 1, 1), 0.0875m)], Reloj).EsCorrecto.Should().BeTrue();
        condiciones.Precios.Single().Precio.Should().Be(0.0875m); // antes 0,09
    }

    [Fact]
    public void El_precio_de_tarifa_conserva_cuatro_decimales()
    {
        var tarifa = Tarifa.Crear(Grupo, new FichaTarifa("PVP"), Reloj).Valor;
        var linea = LineaPrecioVenta.DeArticulo(tarifa, Articulo(0.5m, 0.1m), Reloj);
        linea.EstablecerPrecios([new DatosPrecioVenta(0.12344m, 10m)], ProcesoPrecio.Manual, Reloj).EsCorrecto.Should().BeTrue();
        linea.Precios.Single().Precio.Should().Be(0.1234m); // antes 0,12
    }

    [Theory]
    [InlineData(10.5, "10,50")]
    [InlineData(0.1234, "0,1234")]
    [InlineData(1234.567, "1.234,567")]
    [InlineData(2, "2,00")]
    [InlineData(1.0416667, "1,041667")] // una unidad de un precio por caja
    public void El_precio_impreso_muestra_sus_decimales(decimal precio, string esperado)
    {
        Redondeo.FormatearPrecio(precio).Should().Be(esperado);
    }
}
