using System.Text;
using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests;

/// <summary>Los ficheros que se adjuntan a un documento: su tipo sale del contenido, su tamaño tiene un máximo y su nombre no lleva carpetas.</summary>
public sealed class FicheroRecibidoTests
{
    private static string Base64(string texto) => Convert.ToBase64String(Encoding.UTF8.GetBytes(texto));

    [Fact]
    public void El_tipo_se_reconoce_por_el_contenido()
    {
        FicheroRecibido.Leer(Base64("%PDF-1.7"), "gasto", 100).Valor.Tipo.Should().Be("application/pdf");
        FicheroRecibido.Leer("data:image/png;base64," + Convert.ToBase64String([0x89, 0x50, 0x4E, 0x47, 1, 2]), "gasto", 100).Valor.Tipo.Should().Be("image/png");
        FicheroRecibido.Leer(Base64("\uFEFF  <?xml version=\"1.0\"?><Facturae/>"), "gasto", 100, conXml: true).Valor.Tipo.Should().Be("application/xml");
        FicheroRecibido.Leer(Base64("<html><script>"), "gasto", 100, conXml: true).Error.Codigo.Should().Be("gasto.adjunto_formato");
        FicheroRecibido.Leer(Base64("<?xml version=\"1.0\"?>"), "reclamacion", 100).Error.Codigo.Should().Be("reclamacion.adjunto_formato", "solo las facturas admiten XML");
    }

    [Theory]
    [InlineData(null, "adjunto_vacio")]
    [InlineData("  ", "adjunto_vacio")]
    [InlineData("%%%", "adjunto_invalido")]
    public void Lo_que_no_llega_bien_se_rechaza(string? contenido, string codigo) =>
        FicheroRecibido.Leer(contenido, "gasto", 100).Error.Codigo.Should().Be($"gasto.{codigo}");

    [Fact]
    public void El_tamano_maximo_es_exacto()
    {
        FicheroRecibido.Leer(Base64("%PDF-" + new string('x', 95)), "gasto", 100).Valor.Contenido.Should().HaveCount(100);
        FicheroRecibido.Leer(Base64("%PDF-" + new string('x', 96)), "gasto", 100).Error.Codigo.Should().Be("gasto.adjunto_grande");
        FicheroRecibido.Leer(Base64("%PDF-" + new string('x', 5000)), "gasto", 100).Error.Codigo.Should().Be("gasto.adjunto_grande");
    }

    [Theory]
    [InlineData(@"C:\Facturas\enero.pdf", "enero.pdf")]
    [InlineData("../../etc/x.pdf", "x.pdf")]
    [InlineData("  ", "Sin nombre")]
    [InlineData("una-factura-larga.pdf", "-larga.pdf")]
    public void El_nombre_va_sin_carpetas_y_conserva_la_extension(string nombre, string esperado) => FicheroRecibido.Nombre(nombre, 10).Should().Be(esperado);
}
