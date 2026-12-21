using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>Códigos de barras de un artículo y lectura de etiquetas GS1.</summary>
public class CodigosBarrasTests
{
    private const char Gs = '\u001d';
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Hoy = new(2026, 12, 21);

    private static Producto Agua()
    {
        return Producto.Crear(Guid.NewGuid(), "AGUA", "Agua", TipoProducto.Bien, 0.6m, 0.25m, "IVA10", "botella", Reloj, unidadCompra: "caja", factorCompra: 6m).Valor;
    }

    [Theory]
    [InlineData("8412345678905", TipoCodigoBarras.Ean13)]
    [InlineData("84-1234567890-5", TipoCodigoBarras.Ean13)]
    [InlineData("4006381333931", TipoCodigoBarras.Ean13)]
    [InlineData("96385074", TipoCodigoBarras.Ean8)]
    [InlineData("036000291452", TipoCodigoBarras.UpcA)]
    [InlineData("18412345678902", TipoCodigoBarras.Dun14)]
    [InlineData("ABC-123", TipoCodigoBarras.Interno)]
    [InlineData("12345", TipoCodigoBarras.Interno)]
    public void Reconoce_el_tipo_por_sus_cifras(string codigo, TipoCodigoBarras tipo) => CodigosBarras.Validar(codigo).Valor.Tipo.Should().Be(tipo);

    [Fact]
    public void Un_digito_de_control_que_no_cuadra_dice_cual_seria()
    {
        var r = CodigosBarras.Validar("8412345678901");
        r.Error.Codigo.Should().Be("producto.codigo_barras_control");
        r.Error.Mensaje.Should().Contain("8412345678905");
        CodigosBarras.Validar("8412345678901", TipoCodigoBarras.Interno).Valor.Tipo.Should().Be(TipoCodigoBarras.Interno);
        CodigosBarras.Validar("123", TipoCodigoBarras.Ean13).Error.Codigo.Should().Be("producto.codigo_barras_tipo");
        CodigosBarras.Validar(" ").Error.Codigo.Should().Be("producto.codigo_barras_vacio");
        CodigosBarras.Validar(new string('X', 49)).Error.Codigo.Should().Be("producto.codigo_barras_largo");
    }

    [Fact]
    public void Propone_el_dun14_de_la_caja()
    {
        CodigosBarras.Dun14("8412345678905", 1).Should().Be("18412345678902");
        CodigosBarras.EsGtin(CodigosBarras.Dun14("8412345678905", 2)).Should().BeTrue();
        CodigosBarras.Dun14("8412345678905", 9).Should().BeNull("el 9 es de peso variable");
        CodigosBarras.Dun14("8412345678901", 1).Should().BeNull();
    }

    [Fact]
    public void Un_ean_se_encuentra_con_y_sin_ceros_delante()
    {
        CodigosBarras.Claves("036000291452").Should().Contain(CodigosBarras.Claves("0036000291452")[0]);
        CodigosBarras.Claves("abc 1").Should().Equal("ABC 1");
    }

    [Fact]
    public void Cada_unidad_lleva_sus_codigos_y_uno_es_el_principal()
    {
        var p = Agua();
        p.EstablecerCodigosBarras(null, [new("18412345678902", "caja"), new("8412345678905"), new("ALT-1")], Reloj).EsCorrecto.Should().BeTrue();

        p.CodigoBarras.Should().Be("8412345678905", "sin decirlo, el principal es el de la unidad base");
        p.CodigosBarras.Single(c => c.Tipo == TipoCodigoBarras.Dun14).Unidad.Should().Be("caja");

        p.EstablecerCodigosBarras(null, [new("18412345678902", "palé")], Reloj).Error.Codigo.Should().Be("producto.codigo_barras_unidad");
        p.EstablecerCodigosBarras(null, [new("8412345678905"), new("08412345678905", "caja")], Reloj).Error.Codigo.Should().Be("producto.codigo_barras_repetido");
        p.EstablecerCodigosBarras(null, [new("8412345678905", null, true), new("ALT-1", null, true)], Reloj).Error.Codigo.Should().Be("producto.varios_codigos_principales");
        p.CodigosBarras.Should().HaveCount(3, "un error no cambia nada");
    }

    [Fact]
    public void El_codigo_principal_suelto_cambia_solo_el_principal()
    {
        var p = Agua();
        p.EstablecerCodigosBarras("8412345678905", null, Reloj);
        p.EstablecerCodigosBarras("8412345678905", [new("8412345678905", null, true), new("18412345678902", "caja")], Reloj);

        // La ficha entera de vuelta con otro código principal: cambia ese y conserva el de la caja.
        p.EstablecerCodigosBarras("4006381333931", [new("8412345678905", null, true), new("18412345678902", "caja")], Reloj).EsCorrecto.Should().BeTrue();
        p.CodigoBarras.Should().Be("4006381333931");
        p.CodigosBarras.Select(c => c.Codigo).Should().BeEquivalentTo("4006381333931", "18412345678902");

        // Vaciarlo quita el principal y deja los demás.
        p.EstablecerCodigosBarras(null, null, Reloj);
        p.CodigosBarras.Select(c => c.Codigo).Should().Equal("18412345678902");
    }

    [Fact]
    public void Quitar_una_unidad_pasa_sus_codigos_a_la_base()
    {
        var p = Agua();
        p.EstablecerCodigosBarras(null, [new("18412345678902", "caja")], Reloj);
        p.Actualizar("AGUA", "Agua", TipoProducto.Bien, 0.6m, 0.25m, "IVA10", "botella", Reloj, unidades: []).EsCorrecto.Should().BeTrue();
        p.Unidades.Should().BeEmpty();
        p.CodigosBarras.Single().Unidad.Should().BeNull();
    }

    [Fact]
    public void Lee_una_etiqueta_gs1_con_o_sin_simbologia()
    {
        var esperado = new LecturaCodigo("8412345678905", true, "L-55", new DateOnly(2027, 3, 31));
        LectorCodigos.Interpretar($"]C101084123456789051727033110L-55", Hoy).Should().Be(esperado);
        LectorCodigos.Interpretar("(01)08412345678905(17)270331(10)L-55", Hoy).Should().Be(esperado);
        LectorCodigos.Interpretar("01084123456789051727033110L-55", Hoy).Should().Be(esperado);
        LectorCodigos.Interpretar($"]d2010841234567890510L-55{Gs}17270331", Hoy).Should().Be(esperado);
    }

    [Fact]
    public void Lee_cantidades_pesos_series_y_contenido()
    {
        LectorCodigos.Interpretar($"(02)08412345678905(37)24(15)270600", Hoy).Should()
            .Be(new LecturaCodigo("8412345678905", true, Cantidad: 24m, ConsumoPreferente: new DateOnly(2027, 6, 30)), "el día 00 es el último del mes");
        LectorCodigos.Interpretar("(01)98412345678908(3103)012345", Hoy)!.PesoNeto.Should().Be(12.345m);
        LectorCodigos.Interpretar("(01)08412345678905(21)S-9(11)260105", Hoy).Should()
            .Be(new LecturaCodigo("8412345678905", true, Serie: "S-9", Produccion: new DateOnly(2026, 1, 5)));
    }

    [Fact]
    public void Un_codigo_suelto_se_devuelve_tal_cual()
    {
        LectorCodigos.Interpretar(" 8412345678905\r\n", Hoy).Should().Be(new LecturaCodigo("8412345678905"));
        LectorCodigos.Interpretar("]E08412345678905", Hoy).Should().Be(new LecturaCodigo("8412345678905"));
        LectorCodigos.Interpretar("ART-0100", Hoy).Should().Be(new LecturaCodigo("ART-0100"));
        LectorCodigos.Interpretar("0101", Hoy).Should().Be(new LecturaCodigo("0101"));
        LectorCodigos.Interpretar("  ", Hoy).Should().BeNull();
        LectorCodigos.Interpretar("(00)384123456789012343", Hoy)!.Sscc.Should().NotBeNull();
    }
}
