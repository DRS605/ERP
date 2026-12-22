using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>Lo que hace falta para transportar un artículo: lo que ocupa cada unidad, en qué bulto va y si es mercancía peligrosa.</summary>
public class TransporteArticuloTests
{
    private static readonly IReloj Reloj = new RelojFijo();

    // Garrafas de 5 litros en cajas de 4, y palés de 32 cajas.
    private static Producto Garrafa(decimal? volumenCaja = null, decimal? volumenPale = null, string? venta = null) =>
        Producto.Crear(Guid.NewGuid(), "COBRE", "Cobre líquido 5 l", TipoProducto.Bien, 30m, 18m, "IVA10", "garrafa", Reloj, unidadVenta: venta,
            unidades: [new("caja", 4m, null, 0.4m, volumenCaja), new("palé", 32m, "caja", 25m, volumenPale)]).Valor;

    [Fact]
    public void El_volumen_sale_de_las_medidas_si_no_se_escribe()
    {
        var p = Garrafa();
        p.VolumenEfectivo.Should().BeNull();

        p.EstablecerFichaLogistica(null, null, 30m, 20m, 12.5m, null, null);
        (p.Volumen, p.VolumenEfectivo).Should().Be((null, 7.5m));
        p.EstablecerFichaLogistica(null, null, 30m, 20m, null, null, null);
        p.VolumenEfectivo.Should().BeNull("falta el fondo");

        p.EstablecerFichaLogistica(null, null, 30m, 20m, 12.5m, null, null, volumen: 7.1234m);
        p.VolumenEfectivo.Should().Be(7.123m);
        p.EstablecerFichaLogistica(null, null, null, null, null, null, null, volumen: 0m);
        p.Volumen.Should().BeNull();
    }

    [Fact]
    public void Una_unidad_ocupa_lo_escrito_o_lo_que_contiene()
    {
        var p = Garrafa(volumenPale: 1500m);
        p.VolumenDe("caja").Should().BeNull();
        p.VolumenDe("palé").Should().Be(1500m);

        p.EstablecerFichaLogistica(null, null, null, null, null, null, null, volumen: 7m);
        p.VolumenDe(null).Should().Be(7m);
        p.VolumenDe("CAJA").Should().Be(28m);
        p.VolumenDe("palé").Should().Be(1500m);
        p.VolumenDe("bidón").Should().BeNull();

        var conCaja = Garrafa(volumenCaja: 31.5m);
        conCaja.VolumenDe("palé").Should().Be(1008m, "son 32 cajas de lo que ocupa cada una por fuera");
    }

    [Fact]
    public void Se_transporta_en_lo_que_se_vende_si_no_se_dice_otra_cosa()
    {
        var p = Garrafa(venta: "caja");
        (p.UnidadBulto, p.UnidadBultoEfectiva).Should().Be((null, "caja"));

        p.EstablecerBulto(" PALÉ ").EsCorrecto.Should().BeTrue();
        p.UnidadBulto.Should().Be("palé");
        p.EstablecerBulto("garrafa");
        p.UnidadBultoEfectiva.Should().Be("garrafa");

        p.EstablecerBulto("bidón").Error.Codigo.Should().Be("producto.bulto_desconocido");
        p.UnidadBulto.Should().Be("garrafa");
        p.EstablecerBulto(null);
        p.UnidadBultoEfectiva.Should().Be("caja");
    }

    [Fact]
    public void Al_quitar_la_unidad_en_la_que_se_transportaba_vuelve_a_la_de_venta()
    {
        var p = Garrafa();
        p.EstablecerBulto("palé");
        p.Actualizar("COBRE", "Cobre líquido 5 l", TipoProducto.Bien, 30m, 18m, "IVA10", "garrafa", Reloj, unidades: [new("caja", 4m)]).EsCorrecto.Should().BeTrue();
        (p.UnidadBulto, p.UnidadBultoEfectiva).Should().Be((null, "garrafa"));
    }

    [Fact]
    public void Lo_de_mercancia_peligrosa_se_pone_y_se_quita_entero()
    {
        var p = Garrafa();
        p.Adr.Should().BeNull();

        var adr = new DatosAdrArticulo(Guid.NewGuid(), " cobre coloidal ", RegimenAdr.Exento, 5.0000004m, true);
        p.EstablecerAdr(adr).EsCorrecto.Should().BeTrue();
        p.Adr.Should().Be(adr with { NombreTecnico = "cobre coloidal", Cantidad = 5m });

        p.EstablecerAdr(adr with { NombreTecnico = new string('x', Producto.LongitudMaximaNombreTecnico + 1) }).Error.Codigo.Should().Be("producto.nombre_tecnico_largo");
        p.EstablecerAdr(adr with { Regimen = 0 }).Error.Codigo.Should().Be("producto.regimen_adr");
        p.Adr!.NombreTecnico.Should().Be("cobre coloidal", "lo que no vale no cambia nada");

        p.EstablecerAdr(null);
        (p.MercanciaPeligrosaId, p.AdrNombreTecnico, p.AdrRegimen, p.AdrCantidad, p.AdrContaminante).Should().Be((null, null, null, null, false));
    }
}
