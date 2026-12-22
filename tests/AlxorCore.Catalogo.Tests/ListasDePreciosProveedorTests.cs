using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>Poner a la vez una lista de precios nueva de un proveedor: tarifas, ofertas y cambio de la unidad del precio.</summary>
public class ListasDePreciosProveedorTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Enero = new(2026, 1, 1);
    private static readonly DateOnly Febrero = new(2026, 2, 1);
    private static readonly DateOnly Marzo = new(2026, 3, 1);
    private static readonly DateOnly FinDeMarzo = new(2026, 3, 31);
    private static readonly DateOnly Abril = new(2026, 4, 1);

    private static Producto Botella() =>
        Producto.Crear(Guid.NewGuid(), "BOT", "Botella", TipoProducto.Bien, 2m, 1m, null, "ud", Reloj, unidadCompra: "caja", unidades: [new DatosUnidadArticulo("caja", 12m, null, null)]).Valor;

    private static ProveedorArticulo Con(Producto articulo, params DatosPrecioProveedor[] precios)
    {
        var c = ProveedorArticulo.Crear(articulo, Guid.NewGuid(), new CondicionesProveedor(), Reloj).Valor;
        c.EstablecerPrecios(precios, Reloj).EsCorrecto.Should().BeTrue();
        return c;
    }

    private static DatosPrecioProveedor A(DateOnly desde, decimal precio, decimal cantidad = 0m, DateOnly? hasta = null) => new(desde, precio, cantidad, hasta);

    private static Nucleo.Resultados.Resultado<DateOnly?> Poner(ProveedorArticulo c, DateOnly desde, DateOnly? hasta, params DatosPrecioProveedor[] tramos) =>
        c.PonerLista(desde, hasta, tramos, OrigenPrecioCompra.Importacion, "Tarifa.xlsx", Reloj);

    [Fact]
    public void Una_tarifa_nueva_cambia_todos_los_tramos_y_deja_la_anterior_en_el_historico()
    {
        var c = Con(Botella(), A(Enero, 10m), A(Enero, 9m, 5m));

        Poner(c, Marzo, null, A(default, 8m, 10m), A(default, 11m)).Valor.Should().Be(Marzo);

        c.ListaDe(Febrero).Select(p => p.Precio).Should().Equal(10m, 9m);
        c.ListaDe(Marzo).Select(p => (p.CantidadDesde, p.Precio, p.Origen, p.Documento)).Should()
            .Equal((0m, 11m, OrigenPrecioCompra.Importacion, "Tarifa.xlsx"), (10m, 8m, OrigenPrecioCompra.Importacion, "Tarifa.xlsx"));
    }

    [Fact]
    public void Los_mismos_precios_no_abren_una_lista_nueva()
    {
        var c = Con(Botella(), A(Enero, 10m), A(Enero, 9m, 5m));
        Poner(c, Marzo, null, A(default, 9m, 5m), A(default, 10m)).Valor.Should().BeNull();
        c.Precios.Should().HaveCount(2);
    }

    [Fact]
    public void Una_tarifa_que_empieza_el_mismo_dia_que_la_que_hay_la_sustituye()
    {
        var c = Con(Botella(), A(Enero, 10m), A(Enero, 9m, 5m));
        Poner(c, Enero, null, A(default, 12m)).Valor.Should().Be(Enero);
        c.Precios.Should().ContainSingle().Which.Precio.Should().Be(12m);
    }

    [Fact]
    public void Una_tarifa_espera_a_que_acabe_la_oferta_en_curso()
    {
        var c = Con(Botella(), A(Enero, 10m), A(Febrero, 7m, hasta: FinDeMarzo));

        c.ListaAnterior(Marzo, null).Desde.Should().Be(Abril);
        c.ListaAnterior(Marzo, null).Precios.Single().Precio.Should().Be(10m); // se sube la tarifa, no la oferta
        Poner(c, Marzo, null, A(default, 11m)).Valor.Should().Be(Abril);

        c.PrecioPara(Marzo, 1m)!.Precio.Should().Be(7m);
        c.PrecioPara(Abril, 1m)!.Precio.Should().Be(11m);
    }

    [Fact]
    public void Si_solo_tenia_una_oferta_la_tarifa_se_calcula_sobre_ella()
    {
        var c = Con(Botella(), A(Enero, 7m, hasta: FinDeMarzo));
        var (desde, precios) = c.ListaAnterior(Marzo, null);
        (desde, precios.Single().Precio).Should().Be((Abril, 7m));
        Con(Botella()).ListaAnterior(Marzo, null).Precios.Should().BeEmpty();
    }

    [Fact]
    public void Una_oferta_se_superpone_y_al_acabar_vuelve_la_tarifa()
    {
        var c = Con(Botella(), A(Enero, 10m));
        Poner(c, Marzo, FinDeMarzo, A(default, 8m)).Valor.Should().Be(Marzo);
        c.PrecioPara(Marzo, 1m)!.Precio.Should().Be(8m);
        c.PrecioPara(Abril, 1m)!.Precio.Should().Be(10m);
    }

    [Fact]
    public void Una_oferta_no_puede_ocupar_el_sitio_de_la_tarifa()
    {
        var c = Con(Botella(), A(Marzo, 10m));
        Poner(c, Marzo, FinDeMarzo, A(default, 8m)).Error.Codigo.Should().Be("proveedores.oferta_sobre_tarifa");
        c.Precios.Single().Precio.Should().Be(10m);
    }

    [Fact]
    public void Rechaza_listas_que_no_valen_sin_tocar_lo_que_hay()
    {
        var c = Con(Botella(), A(Enero, 10m));
        Poner(c, Marzo, null).Error.Codigo.Should().Be("proveedores.precio_no_valido");
        Poner(c, Marzo, null, A(default, 11m), A(default, 0m, 5m)).Error.Codigo.Should().Be("proveedores.precio_no_valido");
        Poner(c, Marzo, null, A(default, 11m), A(default, 9m)).Error.Codigo.Should().Be("proveedores.precio_repetido");
        c.Precios.Single().Precio.Should().Be(10m);
    }

    [Fact]
    public void Dice_cuando_empieza_el_siguiente_precio_ya_puesto()
    {
        var c = Con(Botella(), A(Enero, 10m), A(Abril, 12m), A(Marzo, 11m));
        c.SiguienteLista(Febrero).Should().Be(Marzo);
        c.SiguienteLista(Abril).Should().BeNull();
    }

    [Fact]
    public void Pasar_el_precio_a_una_cantidad_mayor_no_cambia_lo_que_cuesta()
    {
        var botella = Botella();
        var c = Con(botella, A(Enero, 0.0125m));

        c.AmpliarUnidadPrecio(botella, "ud", 1000m, Reloj).Should().BeTrue();
        (c.UnidadPrecio, c.PrecioPor, c.Precios.Single().Precio).Should().Be(("ud", 1000m, 12.5m));

        // De mil unidades a una caja de doce se perderían decimales: se queda como está.
        c.AmpliarUnidadPrecio(botella, "caja", 1m, Reloj).Should().BeFalse();
        c.PrecioPor.Should().Be(1000m);
    }
}
