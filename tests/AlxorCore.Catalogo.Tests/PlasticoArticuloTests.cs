using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>El plástico que lleva un artículo y cómo tributa en el impuesto sobre los envases no reutilizables (Ley 7/2022).</summary>
public class PlasticoArticuloTests
{
    private static Producto Nuevo(TipoProducto tipo = TipoProducto.Bien) =>
        Producto.Crear(Guid.NewGuid(), "BAN", "Bandeja 500 g", tipo, 1m, 0.4m, "IVA21", "ud", new RelojFijo()).Valor;

    [Fact]
    public void Guarda_el_plastico_de_una_unidad_y_lo_quita()
    {
        var p = Nuevo();
        p.Plastico.Should().BeNull();

        p.EstablecerPlastico(new DatosPlastico(ClavePlastico.Envase, 0.0251234m, 0.01m, Certificado: " AENOR A-123 ", Fabricado: true)).EsCorrecto.Should().BeTrue();
        p.Plastico.Should().Be(new DatosPlastico(ClavePlastico.Envase, 0.025123m, 0.01m, RegimenPlastico.Sujeto, "AENOR A-123", true));
        p.Plastico!.KgNoReciclado.Should().Be(0.015123m);

        p.EstablecerPlastico(null).EsCorrecto.Should().BeTrue();
        p.Plastico.Should().BeNull();
    }

    [Theory]
    [InlineData((ClavePlastico)9, 1, 0, RegimenPlastico.Sujeto, null, "producto.plastico_clave")]
    [InlineData(ClavePlastico.Envase, 0, 0, RegimenPlastico.Sujeto, null, "producto.plastico_kg")]
    [InlineData(ClavePlastico.Envase, -1, 0, RegimenPlastico.Sujeto, null, "producto.plastico_kg")]
    [InlineData(ClavePlastico.Envase, 1, 2, RegimenPlastico.Sujeto, "X", "producto.plastico_reciclado")]
    [InlineData(ClavePlastico.Envase, 1, -1, RegimenPlastico.Sujeto, "X", "producto.plastico_reciclado")]
    [InlineData(ClavePlastico.Envase, 2, 1, RegimenPlastico.Sujeto, "  ", "producto.plastico_sin_certificado")]
    [InlineData(ClavePlastico.Envase, 1, 0, RegimenPlastico.OtroDestino, null, "producto.plastico_regimen")]
    [InlineData(ClavePlastico.Cierre, 1, 0, RegimenPlastico.EnviadoFuera, null, "producto.plastico_regimen")]
    public void No_acepta_datos_con_los_que_no_se_podria_declarar(ClavePlastico clave, int kg, int reciclado, RegimenPlastico regimen, string? certificado, string error)
    {
        var p = Nuevo();
        p.EstablecerPlastico(new DatosPlastico(clave, kg, reciclado, regimen, certificado)).Error.Codigo.Should().Be(error);
        p.Plastico.Should().BeNull();
    }

    [Fact]
    public void Un_servicio_no_lleva_plastico()
    {
        var p = Nuevo(TipoProducto.Servicio);
        p.EstablecerPlastico(new DatosPlastico(ClavePlastico.Envase, 1m)).EsCorrecto.Should().BeTrue();
        p.Plastico.Should().BeNull();
    }

    [Theory]
    [InlineData(RegimenPlastico.Sujeto, ClavePlastico.Envase, null, false)]
    [InlineData(RegimenPlastico.PinturasYAdhesivos, ClavePlastico.Envase, "73.c)", true)]
    [InlineData(RegimenPlastico.NoSeEntregaConMercancia, ClavePlastico.Envase, "73.d)", true)]
    [InlineData(RegimenPlastico.EnviadoFuera, ClavePlastico.Cierre, "73.b)", true)]
    [InlineData(RegimenPlastico.Sanitario, ClavePlastico.Semielaborado, "75.a).2.º", false)]
    [InlineData(RegimenPlastico.Ensilado, ClavePlastico.Envase, "75.c)", false)]
    [InlineData(RegimenPlastico.OtroDestino, ClavePlastico.Semielaborado, "75.g).1.º", false)]
    [InlineData(RegimenPlastico.OtroDestino, ClavePlastico.Cierre, "75.g).2.º", false)]
    public void Cita_el_articulo_por_el_que_no_tributa(RegimenPlastico regimen, ClavePlastico clave, string? articulo, bool noSujeto)
    {
        ImpuestoPlastico.ArticuloLey(regimen, clave).Should().Be(articulo);
        ImpuestoPlastico.EsNoSujeto(regimen).Should().Be(noSujeto);
    }

    [Fact]
    public void La_cuota_son_45_centimos_por_kilo_con_los_kilos_a_tres_decimales()
    {
        ImpuestoPlastico.Cuota(10m).Should().Be(4.5m);
        ImpuestoPlastico.Cuota(0.0334m).Should().Be(0.01m); // 0,033 kg
        ImpuestoPlastico.Letra(ClavePlastico.Cierre).Should().Be("c");
    }
}
