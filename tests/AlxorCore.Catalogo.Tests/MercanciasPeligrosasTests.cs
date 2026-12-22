using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>Mercancías peligrosas: cómo se escriben, qué sale en la carta de porte y cuándo hace falta cumplir el ADR entero.</summary>
public class MercanciasPeligrosasTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    private static readonly DatosMercanciaPeligrosa Pintura = new("UN 1263", "PINTURA", "3", "F1", GrupoEmbalaje.II, "3", 2, "(D/E)", "5 L", "163 367 640C 650", "33");
    private static readonly DatosMercanciaPeligrosa Contaminante = new("3082", "SUSTANCIA LÍQUIDA PELIGROSA PARA EL MEDIO AMBIENTE, N.E.P.", "9", "M6", GrupoEmbalaje.III, "9", 3, "(-)", "5 L", "274 335 375 601", "90");

    private static MercanciaPeligrosa Crear(DatosMercanciaPeligrosa d) => MercanciaPeligrosa.Crear(Grupo, d, Reloj).Valor;

    private static string Error(DatosMercanciaPeligrosa d) => MercanciaPeligrosa.Crear(Grupo, d, Reloj).Error.Codigo;

    private static UnidadMedida Unidad(string codigo) => UnidadMedida.CrearEstandar(Grupo, UnidadMedida.ListaEstandar.Single(u => u.Codigo == codigo), Reloj);

    [Theory]
    [InlineData("3082", "3082")]
    [InlineData(" UN 3082 ", "3082")]
    [InlineData("ONU-3082", "3082")]
    [InlineData("un3082", "3082")]
    [InlineData("Nº ONU: 3082", "3082")]
    [InlineData("4", "0004")]
    [InlineData("1263 II", null)]
    [InlineData("30820", null)]
    [InlineData("ABC", null)]
    [InlineData(null, null)]
    public void El_numero_ONU_se_reconoce_escrito_de_varias_formas(string? texto, string? cifras) => MercanciaPeligrosa.LimpiarOnu(texto).Should().Be(cifras);

    [Theory]
    [InlineData("II", GrupoEmbalaje.II)]
    [InlineData("iii", GrupoEmbalaje.III)]
    [InlineData("GE I", GrupoEmbalaje.I)]
    [InlineData("Grupo de embalaje 3", GrupoEmbalaje.III)]
    [InlineData("2", GrupoEmbalaje.II)]
    [InlineData("IV", null)]
    [InlineData("-", null)]
    [InlineData(null, null)]
    public void El_grupo_de_embalaje_tambien(string? texto, GrupoEmbalaje? grupo) => MercanciaPeligrosa.LeerGrupo(texto).Should().Be(grupo);

    [Theory]
    [InlineData("(D/E)", "D/E")]
    [InlineData("( – )", "-")]
    [InlineData("(B1000C)", "B1000C")]
    [InlineData("C5000D", "C5000D")]
    [InlineData("e", "E")]
    [InlineData("F", null)]
    [InlineData("", null)]
    public void Y_la_restriccion_en_tuneles(string texto, string? codigo) => MercanciaPeligrosa.LeerTunel(texto).Should().Be(codigo);

    [Fact]
    public void Sin_numero_designacion_o_clase_no_se_da_de_alta()
    {
        Error(Pintura with { NumeroOnu = " " }).Should().Be("peligrosa.numero_no_valido");
        Error(Pintura with { NumeroOnu = "12634" }).Should().Be("peligrosa.numero_no_valido");
        Error(Pintura with { Designacion = " " }).Should().Be("peligrosa.sin_designacion");
        Error(Pintura with { Clase = null }).Should().Be("peligrosa.clase_no_valida");
        Error(Pintura with { Clase = "10" }).Should().Be("peligrosa.clase_no_valida");
        Error(Pintura with { Etiquetas = "tres" }).Should().Be("peligrosa.etiquetas_no_validas");
        Error(Pintura with { CategoriaTransporte = 5 }).Should().Be("peligrosa.categoria_no_valida");
        Error(Pintura with { CodigoTunel = "Z" }).Should().Be("peligrosa.tunel_no_valido");
        Error(Pintura with { NumeroPeligro = "alto" }).Should().Be("peligrosa.peligro_no_valido");
        Error(Pintura with { Designacion = new string('x', MercanciaPeligrosa.LongitudMaximaDesignacion + 1) }).Should().Be("peligrosa.texto_largo");
    }

    [Fact]
    public void Lo_que_no_vale_no_cambia_nada()
    {
        var m = Crear(Pintura);
        m.Actualizar(Contaminante with { CodigoTunel = "Z" }, Reloj).EsFallo.Should().BeTrue();
        (m.NumeroOnu, m.Clase).Should().Be(("1263", "3"));
    }

    [Fact]
    public void En_la_carta_de_porte_va_numero_designacion_etiquetas_grupo_y_tuneles()
    {
        Crear(Pintura).EnCartaDePorte().Should().Be("UN 1263 PINTURA, 3, II, (D/E)");
        Crear(Pintura).EnCartaDePorte(contaminante: true).Should().Be("UN 1263 PINTURA, 3, II, (D/E), PELIGROSO PARA EL MEDIO AMBIENTE");
        Crear(Pintura).EnCartaDePorte(aGranel: true).Should().Be("33, UN 1263 PINTURA, 3, II, (D/E)");
        Crear(Contaminante).EnCartaDePorte(" cobre  metálico ", contaminante: true)
            .Should().Be("UN 3082 SUSTANCIA LÍQUIDA PELIGROSA PARA EL MEDIO AMBIENTE, N.E.P. (cobre metálico), 9, III, (-)", "su designación ya dice que lo es");
    }

    [Fact]
    public void Los_peligros_secundarios_van_entre_parentesis_y_de_los_explosivos_su_codigo()
    {
        var toxica = Crear(new("2903", "PLAGUICIDA LÍQUIDO TÓXICO INFLAMABLE, N.E.P.", "6.1", "TF2", GrupoEmbalaje.III, "6.1 + 3", 2, "D/E"));
        toxica.Etiquetas.Should().Be("6.1+3");
        toxica.EnCartaDePorte().Should().Be("UN 2903 PLAGUICIDA LÍQUIDO TÓXICO INFLAMABLE, N.E.P., 6.1 (3), III, (D/E)");

        var fuegos = Crear(new("0336", "ARTIFICIOS DE PIROTECNIA", "1", "1.4G", CategoriaTransporte: 2, CodigoTunel: "E"));
        (fuegos.Etiquetas, fuegos.EnCartaDePorte()).Should().Be(("1.4", "UN 0336 ARTIFICIOS DE PIROTECNIA, 1.4G, (E)"));

        Crear(new("3480", "BATERÍAS DE IÓN LITIO", "9", "M4", Etiquetas: "9A", CategoriaTransporte: 2, CodigoTunel: "E")).EnCartaDePorte().Should().Be("UN 3480 BATERÍAS DE IÓN LITIO, 9, (E)");
        Crear(new("1845", "DIÓXIDO DE CARBONO SÓLIDO", "9")).EnCartaDePorte().Should().Be("UN 1845 DIÓXIDO DE CARBONO SÓLIDO, 9");
    }

    [Theory]
    [InlineData("3", "F1", "PINTURA", MedidaAdr.Litros)]
    [InlineData("9", "M6", "SUSTANCIA LÍQUIDA PELIGROSA PARA EL MEDIO AMBIENTE", MedidaAdr.Litros)]
    [InlineData("9", "M7", "SUSTANCIA SÓLIDA PELIGROSA PARA EL MEDIO AMBIENTE", MedidaAdr.Kilos)]
    [InlineData("8", "C5", "HIDRÓXIDO SÓDICO EN SOLUCIÓN", MedidaAdr.Litros)]
    [InlineData("8", "C6", "HIDRÓXIDO SÓDICO SÓLIDO", MedidaAdr.Kilos)]
    [InlineData("5.1", "O2", "ABONOS A BASE DE NITRATO AMÓNICO", MedidaAdr.Kilos)]
    [InlineData("2", "1A", "NITRÓGENO COMPRIMIDO", MedidaAdr.Litros)]
    [InlineData("2", "2F", "PROPANO", MedidaAdr.Kilos)]
    [InlineData("1", "1.4G", "ARTIFICIOS DE PIROTECNIA", MedidaAdr.Kilos)]
    [InlineData("8", null, "LÍQUIDO CORROSIVO, N.E.P.", MedidaAdr.Litros)]
    [InlineData("8", null, "SÓLIDO CORROSIVO, N.E.P.", MedidaAdr.Kilos)]
    public void Los_liquidos_se_miden_en_litros_y_lo_demas_en_kilos(string clase, string? codigo, string designacion, MedidaAdr medida) =>
        MercanciaPeligrosa.MedidaDe(clase, codigo, designacion).Should().Be(medida);

    [Fact]
    public void La_medida_escrita_manda_sobre_la_que_le_corresponde() => Crear(Pintura with { Medida = MedidaAdr.Kilos }).Medida.Should().Be(MedidaAdr.Kilos);

    [Fact]
    public void Las_disposiciones_especiales_dicen_si_pide_nombre_tecnico_y_si_puede_ir_exenta()
    {
        (Crear(Pintura).PideNombreTecnico, Crear(Pintura).AdmiteExencion375).Should().Be((false, false));
        (Crear(Contaminante).PideNombreTecnico, Crear(Contaminante).AdmiteExencion375).Should().Be((true, true));
        Crear(Pintura with { DisposicionesEspeciales = "1274" }).PideNombreTecnico.Should().BeFalse("la 1274 no es la 274");
        Crear(Pintura with { CantidadLimitada = "0" }).AdmiteCantidadLimitada.Should().BeFalse();
    }

    [Theory]
    [InlineData(0, "1263", null)]
    [InlineData(1, "1017", 20)]
    [InlineData(1, "1092", 50)]
    [InlineData(2, "1263", 3)]
    [InlineData(3, "3082", 1)]
    [InlineData(4, "3077", 0)]
    public void Los_puntos_de_la_exencion_salen_de_la_categoria(int categoria, string onu, int? puntos) => ExencionAdr.PuntosPorUnidad(categoria, onu).Should().Be(puntos);

    [Fact]
    public void Los_litros_y_kilos_salen_de_la_unidad_o_del_peso_neto()
    {
        CantidadAdr.PorUnidadBase(MedidaAdr.Litros, Unidad("l"), null).Should().Be(1m);
        CantidadAdr.PorUnidadBase(MedidaAdr.Litros, Unidad("ud"), 5.4m).Should().BeNull("los litros de una garrafa no salen de su peso");
        CantidadAdr.PorUnidadBase(MedidaAdr.Kilos, Unidad("t"), null).Should().Be(1000m);
        CantidadAdr.PorUnidadBase(MedidaAdr.Kilos, Unidad("ud"), 25m).Should().Be(25m);
        CantidadAdr.PorUnidadBase(MedidaAdr.Kilos, null, null).Should().BeNull();
    }
}
