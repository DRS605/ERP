using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>El código y el nombre que un cliente da a un artículo.</summary>
public class ReferenciaClienteTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DuenoPrecios Cliente = DuenoPrecios.Cliente(Guid.NewGuid());
    private static readonly Guid Articulo = Guid.NewGuid();

    private static ReferenciaCliente Nueva(string codigo, DateOnly? desde = null, DateOnly? hasta = null) =>
        ReferenciaCliente.Crear(Guid.NewGuid(), Cliente, Articulo, new FichaReferenciaCliente(codigo, Desde: desde, Hasta: hasta), Reloj).Valor;

    private static string Falla(FichaReferenciaCliente ficha) => ReferenciaCliente.Crear(Guid.NewGuid(), Cliente, Articulo, ficha, Reloj).Error.Codigo;

    [Fact]
    public void Se_guarda_limpia_y_se_busca_sin_mayusculas_y_por_su_codigo_de_barras()
    {
        var r = ReferenciaCliente.Crear(Guid.NewGuid(), Cliente, Articulo, new FichaReferenciaCliente(" ab-12 ", "  Vino del club ", "4006381333931", Notas: " "), Reloj).Valor;
        (r.Codigo, r.Clave, r.Nombre, r.CodigoBarras, r.Notas).Should().Be(("ab-12", "AB-12", "Vino del club", "4006381333931", null));
        CodigosBarras.Claves("04006381333931").Should().Contain(r.ClaveBarras);

        // Una etiqueta suya que parece un EAN y no lo es: se guarda y se lee tal cual.
        var propia = ReferenciaCliente.Crear(Guid.NewGuid(), Cliente, Articulo, new FichaReferenciaCliente("A", CodigoBarras: "4006381333932"), Reloj).Valor;
        CodigosBarras.Claves("4006381333932").Should().Contain(propia.ClaveBarras);
    }

    [Fact]
    public void Lo_que_no_vale()
    {
        Falla(new FichaReferenciaCliente(" ")).Should().Be("referencia_cliente.codigo_vacio");
        Falla(new FichaReferenciaCliente(new string('x', 61))).Should().Be("referencia_cliente.codigo_largo");
        Falla(new FichaReferenciaCliente("A", new string('x', 201))).Should().Be("referencia_cliente.nombre_largo");
        Falla(new FichaReferenciaCliente("A", Notas: new string('x', 501))).Should().Be("referencia_cliente.notas_largas");
        Falla(new FichaReferenciaCliente("A", Desde: new DateOnly(2026, 2, 1), Hasta: new DateOnly(2026, 1, 31))).Should().Be("referencia_cliente.fechas");
        Falla(new FichaReferenciaCliente("A", CodigoBarras: new string('9', 49))).Should().Be("producto.codigo_barras_largo");
        ReferenciaCliente.Crear(Guid.NewGuid(), new DuenoPrecios(null, null), Articulo, new FichaReferenciaCliente("A"), Reloj).Error.Codigo.Should().Be("referencia_cliente.sin_dueno");
        ReferenciaCliente.Crear(Guid.NewGuid(), new DuenoPrecios(Guid.NewGuid(), Guid.NewGuid()), Articulo, new FichaReferenciaCliente("A"), Reloj).EsFallo.Should().BeTrue("o es de un cliente o es de un tipo");
    }

    [Fact]
    public void Cada_dia_vale_la_que_ha_empezado_mas_tarde()
    {
        var primera = Nueva("A");
        var segunda = Nueva("B", new DateOnly(2026, 3, 1));
        var promocion = Nueva("C", new DateOnly(2026, 4, 1), new DateOnly(2026, 4, 15));
        ReferenciaCliente[] todas = [segunda, promocion, primera];

        ReferenciaCliente.DelDia(todas, new DateOnly(2026, 2, 28))!.Codigo.Should().Be("A");
        ReferenciaCliente.DelDia(todas, new DateOnly(2026, 3, 1))!.Codigo.Should().Be("B");
        ReferenciaCliente.DelDia(todas, new DateOnly(2026, 4, 15))!.Codigo.Should().Be("C");
        ReferenciaCliente.DelDia(todas, new DateOnly(2026, 4, 16))!.Codigo.Should().Be("B");
        ReferenciaCliente.DelDia([segunda], new DateOnly(2026, 1, 1)).Should().BeNull();
    }

    [Fact]
    public void Sabe_si_una_ficha_dice_lo_mismo()
    {
        var r = Nueva("A");
        r.EsIgual(new FichaReferenciaCliente(" A ")).Should().BeTrue();
        r.EsIgual(new FichaReferenciaCliente("a")).Should().BeFalse("se imprime como lo escribe el cliente");
        r.EsIgual(new FichaReferenciaCliente("A", "Otro nombre")).Should().BeFalse();
        r.EsIgual(new FichaReferenciaCliente(null)).Should().BeFalse();
    }
}
