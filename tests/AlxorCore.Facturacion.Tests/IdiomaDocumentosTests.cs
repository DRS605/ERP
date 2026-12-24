using System.Text.RegularExpressions;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>V2d3: los textos de los documentos en cada idioma, y los nombres de los artículos en el del cliente.</summary>
public partial class IdiomaDocumentosTests
{
    private static readonly Guid Naranja = Guid.NewGuid();
    private static readonly GlosarioDocumento EnIngles = new(
        new Dictionary<Guid, NombreTraducido> { [Naranja] = new("Naranja navel", "Navel orange") },
        new Dictionary<string, string> { ["Transferencia a 30 días"] = "Bank transfer, 30 days" });

    [GeneratedRegex(@"\{\d\}")]
    private static partial Regex Hueco();

    /// <summary>Los textos fijos que se piden en el código: t["…"], t.Con("…") y TextosImpreso.De(…)["…"].</summary>
    [GeneratedRegex("""\b(?:t|textos|De\([^()]*\))(?:\[|\.Con\(|\.Fichero\()"((?:[^"\\]|\\.)*)"(?!\s*\+)""")]
    private static partial Regex TextoPedido();

    public static TheoryData<string> Tablas() => new() { TablasDeTextos.Impresos, TablasDeTextos.Menciones };

    [Theory]
    [MemberData(nameof(Tablas))]
    public void Cada_texto_esta_en_los_seis_idiomas_y_con_los_mismos_huecos(string tabla)
    {
        foreach (var (espanol, fila) in TextosImpreso.Leer(tabla))
        {
            fila.Should().HaveCount(Idiomas.Disponibles.Count, espanol).And.NotContain(t => string.IsNullOrWhiteSpace(t));
            var huecos = Hueco().Matches(espanol).Select(m => m.Value).Order().ToList();
            fila.Should().OnlyContain(t => Hueco().Matches(t).Select(m => m.Value).Order().SequenceEqual(huecos), espanol);
        }
    }

    [Fact]
    public void Todo_texto_que_pide_un_impreso_o_un_correo_esta_en_la_tabla()
    {
        var raiz = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(raiz, "ALXORCore.sln")))
        {
            raiz = Path.GetDirectoryName(raiz)!;
        }

        var textos = TextosImpreso.Leer(TablasDeTextos.Impresos);
        var pedidos = new[] { "AlxorCore.Documentos", "AlxorCore.Documentos.Infraestructura" }
            .SelectMany(p => Directory.EnumerateFiles(Path.Combine(raiz, "src", p), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .SelectMany(f => TextoPedido().Matches(File.ReadAllText(f)).Select(m => m.Groups[1].Value)).Distinct().ToList();

        pedidos.Should().HaveCountGreaterThan(50);
        pedidos.Should().OnlyContain(p => textos.ContainsKey(p), "si falta en la tabla, sale en español en todos los idiomas");
    }

    [Theory]
    [InlineData(null, "1.234,50 €", "03/12/2026", "1.234,5", "5,2%", "3,125")]
    [InlineData("en", "1,234.50 €", "03 Dec 2026", "1,234.5", "5.2%", "3.125")]
    [InlineData("fr", "1\u00a0234,50 €", "03/12/2026", "1\u00a0234,5", "5,2%", "3,125")]
    [InlineData("de", "1.234,50 €", "03.12.2026", "1.234,5", "5,2%", "3,125")]
    public void Los_numeros_y_las_fechas_se_escriben_como_en_su_idioma(string? idioma, string importe, string dia, string cantidad, string tanto, string precio)
    {
        var t = TextosImpreso.De(idioma);
        (t.Importe(1234.5m), t.Dia(new DateOnly(2026, 12, 3)), t.Cantidad(1234.5m), t.Porcentaje(5.2m), t.Precio(3.125m)).Should().Be((importe, dia, cantidad, tanto, precio));
    }

    [Theory]
    [InlineData("Descuento por pronto pago (2,5%)", "Early payment discount (2.5%)")]
    [InlineData("Descuento por pronto pago (2.5%)", "Early payment discount (2.5%)")]   // las facturas de antes
    [InlineData("Handling (por kilo)", "Handling (per kilo)")]
    [InlineData("Curso impartido (por horas)", "Curso impartido (por horas)")]
    [InlineData("Cliente", "Cliente")]                                                   // lo ha escrito alguien
    public void En_una_linea_solo_se_traduce_lo_que_pone_el_programa(string descripcion, string esperado)
    {
        TextosImpreso.De("en").DeLinea(descripcion).Should().Be(esperado);
        TextosImpreso.De("en").DeLinea(PlasticoDocumento.DescripcionLineaImpuesto).Should().StartWith("Spanish excise duty");
        TextosImpreso.Espanol.DeLinea(descripcion).Should().Be(descripcion);
    }

    [Fact]
    public void La_mencion_legal_va_en_espanol_y_debajo_traducida()
    {
        const string Mencion = "Entrega intracomunitaria exenta (art. 25 Ley 37/1992).";
        TextosImpreso.De("de").MencionFiscal(Mencion).Should().StartWith(Mencion + "\n").And.Contain("innergemeinschaftliche Lieferung");
        TextosImpreso.De("de").MencionFiscal("Otra que ha escrito la empresa.").Should().Be("Otra que ha escrito la empresa.");
        TextosImpreso.Espanol.MencionFiscal(Mencion).Should().Be(Mencion);
    }

    [Theory]
    [InlineData("Naranja navel", "Navel orange")]
    [InlineData("NARANJA NAVEL", "Navel orange")]
    [InlineData("Naranja navel calibre 3", "Navel orange calibre 3")]
    [InlineData("Naranja navelina", "Naranja navelina")]            // es otra
    [InlineData("Fruta para zumo", "Fruta para zumo")]              // descripción a mano
    public void De_la_descripcion_se_cambia_el_nombre_del_articulo(string descripcion, string esperado) => EnIngles.Descripcion(Naranja, descripcion).Should().Be(esperado);

    [Fact]
    public void Lo_que_no_es_un_articulo_se_busca_por_como_esta_escrito()
    {
        EnIngles.Texto("Transferencia a 30 días").Should().Be("Bank transfer, 30 days");
        EnIngles.Texto("Contado").Should().Be("Contado");
        EnIngles.Descripcion(null, "Naranja navel").Should().Be("Naranja navel");
        GlosarioDocumento.Vacio.EstaVacio.Should().BeTrue();
    }

    [Fact]
    public void El_fichero_se_llama_como_el_documento()
    {
        TextosImpreso.De("en").Fichero("Albarán", "ALB2026/000003").Should().Be("delivery-note-ALB2026-000003.pdf");
        TextosImpreso.Espanol.Fichero("Albarán", "ALB2026/000003").Should().Be("albaran-ALB2026-000003.pdf");
        TextosImpreso.De("de").Fichero("Pedido", "31").Should().Be("auftrag-31.pdf");
    }
}
