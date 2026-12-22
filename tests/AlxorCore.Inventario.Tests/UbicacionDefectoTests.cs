using AlxorCore.Inventario.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Inventario.Tests;

/// <summary>A7b1: qué ubicación por defecto manda cuando la ponen el artículo, sus familias y un proveedor.</summary>
public class UbicacionDefectoTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Central = Guid.NewGuid();
    private static readonly Guid Zumo = Guid.NewGuid();
    private static readonly Guid Bebidas = Guid.NewGuid();
    private static readonly Guid Alimentacion = Guid.NewGuid();
    private static readonly Guid Proveedor = Guid.NewGuid();
    private static readonly Guid[] Rama = [Bebidas, Alimentacion];

    private static UbicacionDefecto Articulo(Guid? proveedor = null, Guid? articulo = null) => UbicacionDefecto.DeArticulo(Empresa, articulo ?? Zumo, Central, proveedor, Guid.NewGuid());

    private static UbicacionDefecto Familia(Guid familia, Guid? proveedor = null) => UbicacionDefecto.DeFamilia(Empresa, familia, Central, proveedor, Guid.NewGuid());

    [Fact]
    public void La_del_articulo_va_antes_que_la_de_su_familia_y_la_familia_cercana_antes_que_la_de_arriba()
    {
        var (suya, cercana, lejana) = (Articulo(), Familia(Bebidas), Familia(Alimentacion));

        UbicacionDefecto.Elegir([lejana, cercana, suya], Zumo, Rama, null).Should().BeSameAs(suya);
        UbicacionDefecto.Elegir([lejana, cercana], Zumo, Rama, null).Should().BeSameAs(cercana);
        UbicacionDefecto.Elegir([lejana], Zumo, Rama, null).Should().BeSameAs(lejana);
    }

    [Fact]
    public void La_del_proveedor_va_antes_que_la_general_de_quien_la_pone_pero_no_que_la_del_articulo()
    {
        var (general, delProveedor, familiaProveedor) = (Articulo(), Articulo(Proveedor), Familia(Bebidas, Proveedor));

        UbicacionDefecto.Elegir([general, delProveedor], Zumo, Rama, Proveedor).Should().BeSameAs(delProveedor);
        UbicacionDefecto.Elegir([general, delProveedor], Zumo, Rama, null).Should().BeSameAs(general);
        UbicacionDefecto.Elegir([general, delProveedor], Zumo, Rama, Guid.NewGuid()).Should().BeSameAs(general);
        UbicacionDefecto.Elegir([general, familiaProveedor], Zumo, Rama, Proveedor).Should().BeSameAs(general);
        UbicacionDefecto.Elegir([Familia(Bebidas), familiaProveedor], Zumo, Rama, Proveedor).Should().BeSameAs(familiaProveedor);
    }

    [Fact]
    public void Las_de_otro_articulo_otra_familia_u_otro_proveedor_no_valen()
    {
        UbicacionDefecto.Elegir([Articulo(articulo: Guid.NewGuid()), Familia(Guid.NewGuid()), Articulo(Guid.NewGuid())], Zumo, Rama, Proveedor).Should().BeNull();
        UbicacionDefecto.Elegir([Familia(Bebidas)], Zumo, [], null).Should().BeNull("el artículo no tiene familia");
        UbicacionDefecto.Elegir([], Zumo, Rama, null).Should().BeNull();
    }
}
