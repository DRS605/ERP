using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

public class VerifactuTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Fecha = new(2026, 1, 15);
    private static readonly ClienteFacturado Cliente =
        new(Guid.NewGuid(), "Cliente SL", "B12345674", "Calle 1", "28001", "Madrid", "Madrid", "ES");

    private static Factura Emitir(string prefijo = "FA", long n = 1) =>
        Factura.Emitir(Guid.NewGuid(), new NumeroFactura(prefijo, 2026, n), Fecha, Fecha, Cliente,
            [new NuevaLinea("Servicio", 1m, 100m, "IVA21", 21m)], 0m, Reloj).Valor;

    [Theory]
    [InlineData(TipoFactura.Ordinaria, "F1")]
    [InlineData(TipoFactura.Simplificada, "F2")]
    [InlineData(TipoFactura.Rectificativa, "R1")]
    public void TipoCodigo_mapea_los_tipos_verifactu(TipoFactura tipo, string esperado)
    {
        Verifactu.TipoCodigo(tipo).Should().Be(esperado);
    }

    [Fact]
    public void CalcularHuella_es_determinista_y_hex_de_64_caracteres()
    {
        var ahora = Reloj.AhoraUtc;
        var h1 = Verifactu.CalcularHuella("B44531218", "FA2026/000001", Fecha, "F1", 21m, 121m, null, ahora);
        var h2 = Verifactu.CalcularHuella("B44531218", "FA2026/000001", Fecha, "F1", 21m, 121m, null, ahora);

        h1.Should().Be(h2);
        h1.Should().MatchRegex("^[0-9A-F]{64}$");
    }

    [Fact]
    public void CalcularHuella_cambia_con_la_huella_anterior()
    {
        var ahora = Reloj.AhoraUtc;
        var sinCadena = Verifactu.CalcularHuella("B44531218", "FA2026/000002", Fecha, "F1", 21m, 121m, null, ahora);
        var conCadena = Verifactu.CalcularHuella("B44531218", "FA2026/000002", Fecha, "F1", 21m, 121m, "ABC123", ahora);

        conCadena.Should().NotBe(sinCadena);
    }

    [Fact]
    public void RegistrarVerifactu_calcula_la_huella_y_encadena()
    {
        var primera = Emitir("FA", 1);
        primera.RegistrarVerifactu("B44531218", null, Reloj.AhoraUtc);

        var segunda = Emitir("FA", 2);
        segunda.RegistrarVerifactu("B44531218", primera.Huella, Reloj.AhoraUtc);

        primera.Huella.Should().NotBeNullOrEmpty();
        primera.HuellaAnterior.Should().BeNull();
        primera.EstadoEnvioAeat.Should().Be("Registrado");
        segunda.HuellaAnterior.Should().Be(primera.Huella);
        segunda.Huella.Should().NotBe(primera.Huella);
    }

    [Fact]
    public void Se_declara_lo_que_vale_la_factura_con_sus_impuestos_y_no_lo_que_se_cobra()
    {
        var factura = Factura.Emitir(Guid.NewGuid(), new NumeroFactura("FA", 2026, 1), Fecha, Fecha, Cliente,
            [new NuevaLinea("Mercancía", 1m, 100m, "IVA21", 21m, PorcentajeRecargo: 5.2m)], 15m, Reloj).Valor;
        factura.RegistrarVerifactu("B44531218", null, Reloj.AhoraUtc);

        factura.Total.Should().Be(111.20m, "el cliente retiene 15 € y paga lo demás");
        (factura.CuotaRegistrada, factura.ImporteRegistrado).Should().Be((26.20m, 126.20m));
        factura.Huella.Should().Be(Verifactu.CalcularHuella("B44531218", factura.NumeroCompleto, Fecha, "F1", 26.20m, 126.20m, null, Reloj.AhoraUtc));
    }

    [Fact]
    public void UrlCotejo_incluye_nif_numero_fecha_e_importe()
    {
        var url = Verifactu.UrlCotejo("B44531218", "FA2026/000001", Fecha, 121m);
        url.Should().StartWith(Verifactu.BaseUrlCotejo);
        url.Should().Contain("nif=B44531218").And.Contain("numserie=FA2026").And.Contain("importe=121.00");
    }

    // Ejemplos oficiales de la AEAT («Detalle de las especificaciones técnicas para generación de la huella
    // o hash de los registros de facturación»): dos altas encadenadas y la anulación de la segunda.
    private const string HuellaOficialAlta1 = "3C464DAF61ACB827C65FDA19F352A4E3BDC2C640E9E9FC4CC058073F38F12F60";
    private const string HuellaOficialAlta2 = "F7B94CFD8924EDFF273501B01EE5153E4CE8F259766F88CF6ACB8935802A2B97";
    private const string HuellaOficialAnulacion = "177547C0D57AC74748561D054A9CEC14B4C4EA23D1BEFD6F2E69E3A388F90C68";
    private static readonly DateOnly FechaOficial = new(2024, 1, 1);
    private static DateTimeOffset InstanteOficial(int segundo) => new(2024, 1, 1, 19, 20, segundo, TimeSpan.FromHours(1));

    [Fact]
    public void CalcularHuella_reproduce_los_ejemplos_oficiales_de_alta()
    {
        Verifactu.CalcularHuella("89890001K", "12345678/G33", FechaOficial, "F1", 12.35m, 123.45m, null, InstanteOficial(30))
            .Should().Be(HuellaOficialAlta1);
        Verifactu.CalcularHuella("89890001K", "12345679/G34", FechaOficial, "F1", 12.35m, 123.45m, HuellaOficialAlta1, InstanteOficial(35))
            .Should().Be(HuellaOficialAlta2);
    }

    [Fact]
    public void CalcularHuellaAnulacion_reproduce_el_ejemplo_oficial()
    {
        Verifactu.CalcularHuellaAnulacion("89890001K", "12345679/G34", FechaOficial, HuellaOficialAlta2, InstanteOficial(40))
            .Should().Be(HuellaOficialAnulacion);
    }

    [Fact]
    public void UrlCotejo_usa_el_servicio_no_verifactu_cuando_no_lo_es()
    {
        var url = Verifactu.UrlCotejo("B44531218", "FA2026/000001", Fecha, 121m, verifactu: false);

        url.Should().StartWith(Verifactu.BaseUrlCotejoNoVerifactu + "?");
        url.Should().Contain("nif=B44531218").And.Contain("fecha=15-01-2026").And.Contain("importe=121.00");
        Verifactu.UrlCotejo("B44531218", "FA2026/000001", Fecha, 121m).Should().StartWith(Verifactu.BaseUrlCotejo + "?");
    }
}
