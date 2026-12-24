using AlxorCore.Inventario.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Inventario.Tests;

/// <summary>Niveles de stock por almacén y temporada: qué se admite, cuál manda en cada mes y qué no puede convivir.</summary>
public sealed class NivelStockTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Articulo = Guid.NewGuid();
    private static readonly Guid General = Guid.NewGuid();
    private static readonly Guid Tienda = Guid.NewGuid();
    private static readonly Guid Feria = Guid.NewGuid();

    private static string Nombre(Guid? id) => id is null ? "toda la empresa" : id == General ? "General" : id == Tienda ? "Tienda" : "Feria";

    private static NivelStock Nivel(DatosNivelStock d) => NivelStock.Crear(Empresa, Articulo, d).Valor;

    [Theory]
    [InlineData(-1, 0, null, "nivel_stock.negativo")]
    [InlineData(10, 5, null, "nivel_stock.incoherente")]
    [InlineData(2, 5, 8, "nivel_stock.incoherente")]
    public void Los_niveles_tienen_que_ser_coherentes(int minimo, int maximo, int? punto, string codigo) =>
        NivelStock.Crear(Empresa, Articulo, new DatosNivelStock(General, Minimo: minimo, Maximo: maximo, PuntoPedido: punto)).Error.Codigo.Should().Be(codigo);

    [Fact]
    public void Una_temporada_necesita_sus_dos_meses_y_un_traspaso_su_origen()
    {
        string Codigo(DatosNivelStock d) => NivelStock.Crear(Empresa, Articulo, d).Error.Codigo;
        Codigo(new DatosNivelStock(General, DesdeMes: 6)).Should().Be("nivel_stock.temporada");
        Codigo(new DatosNivelStock(General, DesdeMes: 6, HastaMes: 13)).Should().Be("nivel_stock.temporada");
        Codigo(new DatosNivelStock(null, Reponer: FormaReponer.Traspaso, AlmacenOrigenId: General)).Should().Be("nivel_stock.traspaso_sin_almacen");
        Codigo(new DatosNivelStock(Tienda, Reponer: FormaReponer.Traspaso)).Should().Be("nivel_stock.origen");
        Codigo(new DatosNivelStock(Tienda, Reponer: FormaReponer.Traspaso, AlmacenOrigenId: Tienda)).Should().Be("nivel_stock.origen");
        Codigo(new DatosNivelStock(Tienda, Reponer: 0)).Should().Be("nivel_stock.reponer");
    }

    [Fact]
    public void Lo_que_no_va_con_la_forma_de_reponer_no_se_guarda()
    {
        var proveedor = Guid.NewGuid();
        var traspaso = Nivel(new DatosNivelStock(Tienda, Reponer: FormaReponer.Traspaso, AlmacenOrigenId: General, ProveedorId: proveedor));
        (traspaso.AlmacenOrigenId, traspaso.ProveedorId).Should().Be((General, (Guid?)null));
        var compra = Nivel(new DatosNivelStock(Tienda, AlmacenOrigenId: General, ProveedorId: proveedor));
        (compra.AlmacenOrigenId, compra.ProveedorId).Should().Be(((Guid?)null, proveedor));
    }

    [Fact]
    public void En_temporada_manda_el_suyo_aunque_pase_por_fin_de_anio()
    {
        var todoElAnio = Nivel(new DatosNivelStock(Tienda, Minimo: 5m));
        var navidad = Nivel(new DatosNivelStock(Tienda, DesdeMes: 11, HastaMes: 1, Minimo: 40m));
        var empresa = Nivel(new DatosNivelStock(null, Minimo: 100m));
        NivelStock[] niveles = [todoElAnio, navidad, empresa];

        NivelStock.Vigentes(niveles, 12).Should().BeEquivalentTo([navidad, empresa]);
        NivelStock.Vigentes(niveles, 1).Should().Contain(navidad);
        NivelStock.Vigentes(niveles, 2).Should().BeEquivalentTo([todoElAnio, empresa]);
        NivelStock.Vigentes(niveles, 10).Should().Contain(todoElAnio);
    }

    [Fact]
    public void Dos_niveles_del_mismo_almacen_no_pueden_valer_a_la_vez()
    {
        var todoElAnio = Nivel(new DatosNivelStock(Tienda));
        var verano = Nivel(new DatosNivelStock(Tienda, DesdeMes: 6, HastaMes: 8));
        NivelStock.Comprobar([todoElAnio, verano, Nivel(new DatosNivelStock(General)), Nivel(new DatosNivelStock(null))], Nombre).EsCorrecto.Should().BeTrue();

        NivelStock.Comprobar([todoElAnio, Nivel(new DatosNivelStock(Tienda))], Nombre).Error.Mensaje.Should().Be("Nivel duplicado para Tienda: elimina uno o indica temporadas distintas.");
        NivelStock.Comprobar([verano, Nivel(new DatosNivelStock(Tienda, DesdeMes: 8, HastaMes: 2))], Nombre).Error.Mensaje.Should().Be("Las temporadas de Tienda se pisan en agosto.");
        NivelStock.Comprobar([verano, Nivel(new DatosNivelStock(Tienda, DesdeMes: 9, HastaMes: 5))], Nombre).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void Dos_almacenes_no_se_reponen_el_uno_del_otro_en_el_mismo_mes()
    {
        static DatosNivelStock Trae(Guid destino, Guid origen, int? desde = null, int? hasta = null) =>
            new(destino, desde, hasta, Reponer: FormaReponer.Traspaso, AlmacenOrigenId: origen);

        NivelStock.Comprobar([Nivel(Trae(Tienda, General)), Nivel(Trae(Feria, Tienda))], Nombre).EsCorrecto.Should().BeTrue("es una cadena, no un círculo");
        NivelStock.Comprobar([Nivel(Trae(Tienda, General)), Nivel(Trae(Feria, Tienda)), Nivel(Trae(General, Feria))], Nombre).Error.Codigo.Should().Be("nivel_stock.en_circulo");
        NivelStock.Comprobar([Nivel(Trae(Tienda, General, 6, 8)), Nivel(Trae(General, Tienda, 9, 5))], Nombre).EsCorrecto.Should().BeTrue("cada uno en su temporada");
    }
}
