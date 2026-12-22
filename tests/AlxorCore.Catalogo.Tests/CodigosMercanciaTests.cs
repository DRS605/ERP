using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>Códigos de mercancía: cómo se escriben, hasta cuándo valen y cuántas unidades suplementarias lleva un artículo.</summary>
public class CodigosMercanciaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    private static UnidadMedida Unidad(string codigo) => UnidadMedida.CrearEstandar(Grupo, UnidadMedida.ListaEstandar.Single(u => u.Codigo == codigo), Reloj);

    private static UnidadSuplementaria Suplementaria(string codigo) => UnidadesSuplementarias.Buscar(codigo, out _)!;

    private static string Error(DatosCodigoMercancia d) => CodigoMercancia.Crear(Grupo, d, Reloj).Error.Codigo;

    [Fact]
    public void Se_guarda_sin_espacios_ni_puntos_y_con_la_unidad_como_la_escribe_la_nomenclatura()
    {
        var c = CodigoMercancia.Crear(Grupo, new DatosCodigoMercancia(" 2204.21 38 ", "Vino  con\u00A0D.O. Rías Baixas", "L "), Reloj).Valor;

        c.Codigo.Should().Be("22042138");
        c.Descripcion.Should().Be("Vino con D.O. Rías Baixas");
        c.UnidadSuplementaria.Should().Be("l");
        c.Busqueda.Should().Be("22042138 vino con d o rias baixas");
    }

    [Theory]
    [InlineData(null, "mercancia.sin_codigo")]
    [InlineData(" . ", "mercancia.sin_codigo")]
    [InlineData("2204", "mercancia.codigo_no_valido")]
    [InlineData("220421389", "mercancia.codigo_no_valido")]
    [InlineData("2204213A", "mercancia.codigo_no_valido")]
    [InlineData("２２０４２１３８", "mercancia.codigo_no_valido")]
    public void Exige_ocho_o_diez_cifras(string? codigo, string error) => Error(new(codigo)).Should().Be(error);

    [Fact]
    public void No_admite_una_unidad_que_no_es_de_la_nomenclatura_ni_un_texto_sin_fin()
    {
        Error(new("22042138", UnidadSuplementaria: "cajas")).Should().Be("mercancia.unidad_no_valida");
        Error(new("22042138", new string('x', CodigoMercancia.LongitudMaximaDescripcion + 1))).Should().Be("mercancia.texto_largo");
        CodigoMercancia.Crear(Grupo, new("22042138", UnidadSuplementaria: "-"), Reloj).Valor.UnidadSuplementaria.Should().BeNull("«-» es que no lleva");
    }

    [Fact]
    public void Vale_hasta_su_ultimo_dia_y_terminarlo_no_alarga_el_que_ya_habia_terminado()
    {
        var c = CodigoMercancia.Crear(Grupo, new("22042138"), Reloj).Valor;
        c.Caducado(new DateOnly(2090, 1, 1)).Should().BeFalse();

        c.Terminar(new DateOnly(2026, 12, 31), Reloj);
        c.Caducado(new DateOnly(2026, 12, 31)).Should().BeFalse();
        c.Caducado(new DateOnly(2027, 1, 1)).Should().BeTrue();

        c.Terminar(new DateOnly(2027, 12, 31), Reloj);
        c.VigenteHasta.Should().Be(new DateOnly(2026, 12, 31));
    }

    [Theory]
    [InlineData("1012100", "01012100")]
    [InlineData("101210090", "0101210090")]
    [InlineData("0101 21 00", "01012100")]
    [InlineData("0101", "0101")]
    [InlineData("  ", null)]
    public void Recupera_el_cero_que_quita_la_hoja_de_calculo(string celda, string? codigo) => CodigoMercancia.DeHojaDeCalculo(celda).Should().Be(codigo);

    // Tal como vienen en el fichero de la Agencia Tributaria, con espacios de no separación.
    [Theory]
    [InlineData("p/st", "p/st")]
    [InlineData("1000\u00A0p/st", "1 000 p/st")]
    [InlineData("100\u00A0p/st", "100 p/st")]
    [InlineData("l\u00A0alc.\u00A0100%", "l alc. 100 %")]
    [InlineData("kg\u00A090%\u00A0sdt", "kg 90 % sdt")]
    [InlineData("1000\u00A0m³", "1 000 m3")]
    [InlineData("m²", "m2")]
    [InlineData("kg/net\u00A0eda", "kg/net eda")]
    [InlineData("gi\u00A0F/S", "gi F/S")]
    [InlineData("kg\u00A0met.am.", "kg met.am.")]
    [InlineData("kg P2O5", "kg P2O5")]
    [InlineData("1000\u00A0kWh", "1 000 kWh")]
    [InlineData("tj", "TJ")]
    public void Reconoce_las_unidades_de_la_nomenclatura_escritas_de_otra_forma(string escrita, string codigo)
    {
        UnidadesSuplementarias.Buscar(escrita, out var reconocida)!.Codigo.Should().Be(codigo);
        reconocida.Should().BeTrue();
    }

    [Theory]
    [InlineData("-", true)]
    [InlineData("", true)]
    [InlineData(null, true)]
    [InlineData("botellas", false)]
    public void Distingue_no_llevar_unidad_de_no_conocerla(string? escrita, bool reconocida)
    {
        UnidadesSuplementarias.Buscar(escrita, out var r).Should().BeNull();
        r.Should().Be(reconocida);
    }

    [Theory]
    [InlineData("p/st", "ud", 1)]
    [InlineData("p/st", "par", 2)]
    [InlineData("p/st", "doc", 12)]
    [InlineData("1 000 p/st", "ud", 0.001)]
    [InlineData("pa", "par", 1)]
    [InlineData("l", "l", 1)]
    [InlineData("m3", "l", 0.001)]
    [InlineData("m2", "m2", 1)]
    [InlineData("g", "kg", 1000)]
    [InlineData("g", "g", 1)]
    public void Se_calculan_por_lo_que_mide_la_unidad_del_articulo(string suplementaria, string unidad, decimal factor) =>
        UnidadesSuplementarias.PorUnidadBase(Suplementaria(suplementaria), Unidad(unidad), null).Should().Be(factor);

    [Fact]
    public void Las_de_peso_salen_del_peso_neto_y_las_que_dependen_de_la_composicion_hay_que_decirlas()
    {
        UnidadesSuplementarias.PorUnidadBase(Suplementaria("g"), Unidad("ud"), 0.0125m).Should().Be(12.5m);
        UnidadesSuplementarias.PorUnidadBase(Suplementaria("g"), Unidad("ud"), null).Should().BeNull();
        UnidadesSuplementarias.PorUnidadBase(Suplementaria("c/k"), Unidad("g"), null).Should().Be(5m, "un quilate son 0,2 g");
        UnidadesSuplementarias.PorUnidadBase(Suplementaria("l"), Unidad("ud"), 0.75m).Should().BeNull("los litros de una botella no salen de su peso");
        UnidadesSuplementarias.PorUnidadBase(Suplementaria("pa"), Unidad("ud"), null).Should().BeNull("no se sabe si una unidad es un par");
        UnidadesSuplementarias.PorUnidadBase(Suplementaria("l alc. 100 %"), Unidad("l"), null).Should().BeNull("depende de los grados");
        UnidadesSuplementarias.PorUnidadBase(Suplementaria("p/st"), null, null).Should().BeNull();
    }

    [Fact]
    public void La_ficha_guarda_el_codigo_limpio_y_lo_que_no_lo_es_como_estaba()
    {
        var p = Producto.Crear(Grupo, "V-1", "Vino", TipoProducto.Bien, 5m, 3m, "IVA21", "ud", Reloj).Valor;
        p.EstablecerFichaLogistica(1.2m, 1.3m, null, null, null, "es", "2204 21 38", 0.7500004m);
        (p.CodigoIntrastat, p.FactorSuplementario, p.PaisOrigen).Should().Be(("22042138", 0.75m, "ES"));

        p.EstablecerFichaLogistica(null, null, null, null, null, null, "pendiente 12", 0m);
        (p.CodigoIntrastat, p.FactorSuplementario).Should().Be(("pendiente 12", null));
    }

    [Theory]
    [InlineData("vinos", "vino")]
    [InlineData("Árboles de Navidad", "arbol de navidad")]
    [InlineData("T-shirts, camisetas", "t shirt camiseta")]
    [InlineData("gas más", "gas mas")]
    public void Las_palabras_se_buscan_sin_signos_y_en_singular(string texto, string palabras) =>
        string.Join(' ', CodigoMercancia.PalabrasABuscar(texto)).Should().Be(palabras);
}
