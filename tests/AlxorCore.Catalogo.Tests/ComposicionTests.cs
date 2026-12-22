using AlxorCore.Catalogo.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

public class ComposicionTests
{
    private static readonly Guid Grupo = Guid.NewGuid();
    private static readonly RelojFijo Reloj = new();
    private static readonly Guid Naranja = Guid.NewGuid();
    private static readonly Guid Caja = Guid.NewGuid();

    private static readonly Dictionary<Guid, ValorComponente> Valores = new() { [Naranja] = new(1.20m, 0.60m), [Caja] = new(0.50m, 0.30m) };

    private static Producto Articulo(bool controlarStock = false) =>
        Producto.Crear(Grupo, null, "Caja de naranjas", TipoProducto.Bien, 30m, 12m, null, "ud", Reloj, controlarStock: controlarStock).Valor;

    private static readonly ComponenteNuevo[] Lista = [new(Caja, 1m), new(Naranja, 10m, 5m)];

    [Fact]
    public void La_lista_de_materiales_conserva_el_orden_y_la_merma()
    {
        var p = Articulo();

        p.DefinirComposicion(Lista, new ReglasComposicion(), Reloj).EsCorrecto.Should().BeTrue();

        p.EsCompuesto.Should().BeTrue();
        p.EsKit.Should().BeFalse();
        p.Componentes.Select(c => (c.Orden, c.ComponenteId, c.CantidadConMerma)).Should().Equal((1, Caja, 1m), (2, Naranja, 10.5m));

        p.DefinirComposicion([.. Lista.Reverse()], new ReglasComposicion(), Reloj);
        p.Componentes.Select(c => c.ComponenteId).Should().Equal(Naranja, Caja);

        p.QuitarComposicion(Reloj);
        p.EsCompuesto.Should().BeFalse();
        p.Componentes.Should().BeEmpty();
    }

    public static TheoryData<string, ComponenteNuevo[], TipoComposicion> NoValen => new()
    {
        { "composicion.vacia", [], TipoComposicion.Fabricacion },
        { "composicion.cantidad", [new(Naranja, 0m)], TipoComposicion.Fabricacion },
        { "composicion.cantidad", [new(Naranja, 0.0000001m)], TipoComposicion.Fabricacion },
        { "composicion.duplicado", [new(Naranja, 1m), new(Naranja, 2m)], TipoComposicion.Fabricacion },
        { "composicion.merma", [new(Naranja, 1m, -1m)], TipoComposicion.Fabricacion },
        { "composicion.merma_kit", [new(Naranja, 1m, 5m)], TipoComposicion.Kit },
        { "composicion.ajuste", [new(Naranja, 1m, 0m, -101m)], TipoComposicion.Kit },
        { "composicion.tipo", [new(Naranja, 1m)], (TipoComposicion)9 },
    };

    [Theory]
    [MemberData(nameof(NoValen))]
    public void Una_composicion_que_no_vale_no_cambia_la_que_hay(string codigo, ComponenteNuevo[] componentes, TipoComposicion tipo)
    {
        var p = Articulo();
        p.DefinirComposicion(Lista, new ReglasComposicion(), Reloj);

        p.DefinirComposicion(componentes, new ReglasComposicion(tipo), Reloj).Error.Codigo.Should().Be(codigo);

        p.Componentes.Should().HaveCount(2);
        p.Composicion.Should().Be(TipoComposicion.Fabricacion);
    }

    [Fact]
    public void Un_articulo_no_se_lleva_a_si_mismo()
    {
        var p = Articulo();

        p.DefinirComposicion([new(p.Id, 1m)], new ReglasComposicion(), Reloj).Error.Codigo.Should().Be("composicion.autorreferencia");
    }

    [Fact]
    public void Un_kit_no_lleva_existencias_y_cuesta_lo_que_sus_componentes()
    {
        var p = Articulo(controlarStock: true);

        p.DefinirComposicion([new(Caja, 1m), new(Naranja, 10m)], new ReglasComposicion(TipoComposicion.Kit), Reloj).EsCorrecto.Should().BeTrue();
        p.RecalcularSegunComponentes(Valores, Reloj).Should().BeTrue();

        p.EsKit.Should().BeTrue();
        p.ControlarStock.Should().BeFalse();
        p.CosteSegunComponentes.Should().BeTrue();
        p.PrecioCompra.Should().Be(6.30m);
        p.PrecioUnitario.Should().Be(30m, "su precio de venta es el de la ficha si no se pide otra cosa");
    }

    [Fact]
    public void El_precio_segun_componentes_lleva_el_ajuste_de_cada_uno_y_el_del_conjunto()
    {
        var p = Articulo();
        p.DefinirComposicion([new(Caja, 1m, 0m, -100m), new(Naranja, 10m, 0m, 10m)],
            new ReglasComposicion(TipoComposicion.Kit, PrecioSegunComponentes: true, AjustePrecio: -10m), Reloj).EsCorrecto.Should().BeTrue();

        p.RecalcularSegunComponentes(Valores, Reloj).Should().BeTrue();

        p.PrecioUnitario.Should().Be(11.88m, "la caja es de regalo, la naranja lleva un 10 % más y el conjunto un 10 % menos");
        p.RecalcularSegunComponentes(Valores, Reloj).Should().BeFalse("no ha cambiado nada");
    }

    [Fact]
    public void El_coste_calculado_lleva_la_merma_y_no_se_cambia_a_mano()
    {
        var p = Articulo();
        p.DefinirComposicion(Lista, new ReglasComposicion(CosteSegunComponentes: true), Reloj);
        p.RecalcularSegunComponentes(Valores, Reloj);

        p.PrecioCompra.Should().Be(6.60m);
        p.CambiarPrecioCompra(99m, Reloj).Should().BeFalse();
        p.Actualizar(null, "Caja de naranjas", TipoProducto.Bien, 31m, 99m, null, "ud", Reloj).EsCorrecto.Should().BeTrue();
        p.PrecioCompra.Should().Be(6.60m);
        p.PrecioUnitario.Should().Be(31m);
    }
}
