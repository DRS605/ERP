using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Inventario.Tests;

/// <summary>
/// B0-9: la regla FEFO con la que salen las ventas, las entregas por albarán y el picking, y la
/// existencia que una venta puede dejar en negativo.
/// </summary>
public class ReglaFefoTests
{
    private static readonly Guid Central = Guid.NewGuid();
    private static readonly Guid Tienda = Guid.NewGuid();

    private static HuecoStock Hueco(decimal cantidad, string? lote = null, DateOnly? caducidad = null, Guid? almacen = null, string? ubicacion = null) =>
        new(almacen ?? Central, ubicacion is null ? null : Guid.NewGuid(), ubicacion, lote, caducidad, cantidad);

    [Fact]
    public void Sale_antes_lo_que_antes_caduca_y_lo_que_no_caduca_al_final()
    {
        var sinCaducidad = Hueco(10m);
        var tarde = Hueco(5m, "L-TARDE", new DateOnly(2027, 6, 1));
        var pronto = Hueco(5m, "L-PRONTO", new DateOnly(2027, 1, 1));

        var tramos = ReglaFefo.Repartir([sinCaducidad, tarde, pronto], 12m);

        tramos.Select(t => (t.Hueco, t.Cantidad)).Should().Equal((pronto, 5m), (tarde, 5m), (sinCaducidad, 2m));
    }

    [Fact]
    public void A_igual_caducidad_manda_el_almacen_preferente_y_despues_la_ubicacion()
    {
        var tiendaB = Hueco(3m, almacen: Tienda, ubicacion: "B-01");
        var centralB = Hueco(3m, ubicacion: "B-01");
        var centralA = Hueco(3m, ubicacion: "A-01");

        var tramos = ReglaFefo.Repartir([tiendaB, centralB, centralA], 7m, Central);

        tramos.Select(t => t.Hueco).Should().Equal(centralA, centralB, tiendaB);
        tramos.Select(t => t.Cantidad).Should().Equal(3m, 3m, 1m);
    }

    [Fact]
    public void Ignora_los_huecos_vacios_o_en_negativo_y_no_inventa_stock()
    {
        var negativo = Hueco(-4m);
        var vacio = Hueco(0m, "L0");
        var bueno = Hueco(2m, "L1");

        var tramos = ReglaFefo.Repartir([negativo, vacio, bueno], 5m);

        tramos.Should().ContainSingle().Which.Should().Be(new TramoSalida(bueno, 2m));
        ReglaFefo.Repartir([bueno], 0m).Should().BeEmpty();
    }

    [Fact]
    public void Una_venta_puede_dejar_la_existencia_en_negativo_pero_un_movimiento_de_almacen_no()
    {
        var existencia = Existencia.Nueva(Guid.NewGuid(), Guid.NewGuid(), Central, null);
        existencia.Aumentar(2m);

        existencia.Disminuir(3m).EsFallo.Should().BeTrue();
        existencia.Cantidad.Should().Be(2m);

        existencia.Sacar(3m);
        existencia.Cantidad.Should().Be(-1m);

        var sacarNegativo = () => existencia.Sacar(-1m);
        sacarNegativo.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void El_almacen_general_tiene_un_codigo_unico_por_empresa()
    {
        var empresa = Guid.Parse("3f2a1c00-0000-0000-0000-000000000001");
        AlmacenPorDefecto.CodigoGeneral(empresa).Should().Be("GEN-3F2A1C");
        AlmacenPorDefecto.CodigoGeneral(Guid.Parse("a1b2c300-0000-0000-0000-000000000001")).Should().Be("GEN-A1B2C3");
    }
}
