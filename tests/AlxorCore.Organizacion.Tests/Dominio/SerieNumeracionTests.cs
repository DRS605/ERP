using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests.Dominio;

public class SerieNumeracionTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Dictionary<int, long> SinNumerar = [];

    private static SerieNumeracion Facturas(string prefijo = "FA") => SerieNumeracion.Crear(Guid.NewGuid(), TipoDocumento.Factura, prefijo, null, Reloj).Valor;

    [Fact]
    public void Una_serie_nueva_empieza_en_el_1_cada_anio_y_se_puede_elegir()
    {
        var serie = Facturas(" fa ");

        (serie.Prefijo, serie.Nombre, serie.ReiniciaCadaAnio, serie.SeElige, serie.Activa).Should().Be(("FA", "Facturas", true, true, true));
        serie.Numeracion(2026).Siguiente(ultimoDelAnio: null, ultimoDeAntes: 480).Should().Be(1);
        serie.Numeracion(2026).Siguiente(ultimoDelAnio: 27, ultimoDeAntes: 480).Should().Be(28);
    }

    [Fact]
    public void Si_no_reinicia_sigue_por_donde_acabo_el_anio_anterior()
    {
        var serie = Facturas();
        serie.Configurar(reiniciaCadaAnio: false, seElige: true, activa: true);

        serie.Numeracion(2027).Siguiente(null, 480).Should().Be(481);
        serie.Numeracion(2027).Siguiente(null, null).Should().Be(1);
    }

    [Fact]
    public void Un_anio_puede_empezar_por_otro_numero()
    {
        var serie = Facturas();

        serie.EstablecerInicios([new(2026, 1201)], SinNumerar).EsCorrecto.Should().BeTrue();

        serie.Numeracion(2026).Siguiente(null, null).Should().Be(1201);
        serie.Numeracion(2026).Siguiente(1201, null).Should().Be(1202);
        serie.Numeracion(2027).Siguiente(null, 1500).Should().Be(1);
    }

    [Fact]
    public void Lo_numerado_antes_del_primer_numero_no_hace_retroceder_la_cuenta()
    {
        var serie = Facturas();
        serie.EstablecerInicios([new(2026, 5)], new Dictionary<int, long> { [2026] = 5 }).EsCorrecto.Should().BeTrue();

        serie.Numeracion(2026).Siguiente(12, null).Should().Be(13);
    }

    [Fact]
    public void Un_anio_ya_empezado_no_puede_empezar_por_un_numero_mayor()
    {
        var serie = Facturas();

        var r = serie.EstablecerInicios([new(2026, 100)], new Dictionary<int, long> { [2026] = 1 });

        (r.Error.Codigo, serie.Inicios.Count).Should().Be(("serie.ya_empezada", 0));
        r.Error.Mensaje.Should().Contain("FA2026/000001");
    }

    [Theory]
    [InlineData(2026, 0, "serie.primer_numero")]
    [InlineData(2026, 10_000_000, "serie.primer_numero")]
    [InlineData(26, 1, "serie.ejercicio_invalido")]
    public void El_inicio_de_un_anio_tiene_que_tener_sentido(int ejercicio, long numero, string codigo) =>
        Facturas().EstablecerInicios([new(ejercicio, numero)], SinNumerar).Error.Codigo.Should().Be(codigo);

    [Fact]
    public void Un_anio_se_dice_una_sola_vez() =>
        Facturas().EstablecerInicios([new(2026, 5), new(2026, 7)], SinNumerar).Error.Codigo.Should().Be("serie.ejercicio_invalido");

    [Theory]
    [InlineData(TipoDocumento.Factura, "", "serie.prefijo_vacio")]
    [InlineData(TipoDocumento.Factura, "   ", "serie.prefijo_vacio")]
    [InlineData(TipoDocumento.Factura, "ABCDEFGHIJK", "serie.prefijo_largo")]
    [InlineData(TipoDocumento.Factura, "FA/", "serie.prefijo_no_valido")]
    [InlineData(TipoDocumento.Factura, "F A", "serie.prefijo_no_valido")]
    [InlineData(TipoDocumento.Factura, "AÑO", "serie.prefijo_no_valido")]
    [InlineData((TipoDocumento)99, "FA", "serie.tipo_no_valido")]
    public void El_prefijo_vale_para_el_numero_de_una_factura(TipoDocumento tipo, string prefijo, string codigo) =>
        SerieNumeracion.Crear(Guid.NewGuid(), tipo, prefijo, null, Reloj).Error.Codigo.Should().Be(codigo);

    [Fact]
    public void Un_pedido_puede_llevar_solo_el_numero()
    {
        var serie = SerieNumeracion.Crear(Guid.NewGuid(), TipoDocumento.PedidoVenta, "", null, Reloj).Valor;

        serie.Numero(2026, 7).Should().Be("7");
        serie.Numeracion(2026).PrefijoONulo.Should().BeNull();
    }

    [Theory]
    [InlineData(TipoDocumento.Factura, "FA", "FA2026/000007")]
    [InlineData(TipoDocumento.Presupuesto, "P", "P2026/000007")]
    [InlineData(TipoDocumento.PedidoVenta, "PV", "PV2026/00007")]
    [InlineData(TipoDocumento.CartaPorte, "", "2026/00007")]
    public void Cada_documento_escribe_su_numero_a_su_manera(TipoDocumento tipo, string prefijo, string numero) =>
        DocumentosDeSerie.De(tipo).Numero(prefijo, 2026, 7).Should().Be(numero);

    [Fact]
    public void La_empresa_nace_con_una_serie_de_cada_documento_y_facturas_tickets_y_rectificativas_no_comparten_prefijo()
    {
        var series = SerieNumeracion.PorDefecto(Guid.NewGuid(), Reloj);

        series.Select(s => s.TipoDocumento).Should().BeEquivalentTo(Enum.GetValues<TipoDocumento>());
        series.Select(s => (DocumentosDeSerie.De(s.TipoDocumento).Contador, s.Prefijo)).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public void El_nombre_se_queda_si_es_demasiado_largo_y_vacio_vuelve_al_de_sus_documentos()
    {
        var serie = Facturas();
        serie.CambiarNombre(" Facturas de la tienda ").EsCorrecto.Should().BeTrue();

        serie.CambiarNombre(new string('x', SerieNumeracion.LongitudMaximaNombre + 1)).Error.Codigo.Should().Be("serie.nombre_largo");
        serie.Nombre.Should().Be("Facturas de la tienda");

        serie.CambiarNombre(" ").EsCorrecto.Should().BeTrue();
        serie.Nombre.Should().Be("Facturas");
    }
}
