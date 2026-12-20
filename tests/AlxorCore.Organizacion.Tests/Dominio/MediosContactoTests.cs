using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests.Dominio;

public class CorreoElectronicoTests
{
    [Theory]
    [InlineData("ana@cliente.es")]
    [InlineData("facturas.proveedores+erp@grupo-agricola.com")]
    [InlineData("  Admin@Empresa.ES  ")]
    [InlineData("josé@viveros-señor.es")]
    [InlineData("a@b.co")]
    public void Acepta_direcciones_bien_formadas(string email) =>
        CorreoElectronico.EsValido(email).Should().BeTrue($"«{email}» es un email correcto");

    [Theory]
    [InlineData("ana")]
    [InlineData("ana@")]
    [InlineData("@cliente.es")]
    [InlineData("ana@cliente")]
    [InlineData("ana@@cliente.es")]
    [InlineData("ana garcia@cliente.es")]
    [InlineData("ana@cliente..es")]
    [InlineData(".ana@cliente.es")]
    [InlineData("ana@-cliente.es")]
    [InlineData("ana@cliente.e")]
    [InlineData("ana@cliente.e5")]
    [InlineData("ana,pepe@cliente.es")]
    public void Rechaza_direcciones_mal_formadas(string email) =>
        CorreoElectronico.EsValido(email).Should().BeFalse($"«{email}» no es un email");

    [Fact]
    public void Normaliza_quitando_espacios_y_con_el_dominio_en_minusculas()
    {
        CorreoElectronico.Normalizar("  Ana.Garcia@Cliente.ES ").Should().Be("Ana.Garcia@cliente.es");
        CorreoElectronico.Normalizar("   ").Should().BeNull();
    }

    [Fact]
    public void Revisar_admite_vacio_y_explica_el_error()
    {
        CorreoElectronico.Revisar(null).Valor.Should().BeNull();
        var r = CorreoElectronico.Revisar("ana@cliente", "El email de facturación");
        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("contacto.email_invalido");
        r.Error.Mensaje.Should().StartWith("El email de facturación «ana@cliente» no es válido");
    }
}

public class TelefonoTests
{
    [Theory]
    [InlineData("950 123 456")]
    [InlineData("950123456")]
    [InlineData("+34 600 11 22 33")]
    [InlineData("(+34) 950-12-34-56")]
    [InlineData("950.12.34.56")]
    [InlineData("950 123 456 ext. 12")]
    [InlineData("950123456 x204")]
    [InlineData("+44 20 7946 0958")]
    public void Acepta_telefonos_habituales(string telefono) =>
        Telefono.EsValido(telefono).Should().BeTrue($"«{telefono}» es un teléfono");

    [Theory]
    [InlineData("12345")]               // pocas cifras
    [InlineData("1234567890123456")]    // más de 15 cifras
    [InlineData("950 12A 456")]         // letras
    [InlineData("950+123456")]          // «+» en medio
    [InlineData("llamar por la tarde")]
    public void Rechaza_lo_que_no_es_un_telefono(string telefono) =>
        Telefono.EsValido(telefono).Should().BeFalse($"«{telefono}» no es un teléfono");

    [Fact]
    public void Normaliza_espacios_repetidos()
    {
        Telefono.Normalizar("  950   123  456 ").Should().Be("950 123 456");
        Telefono.Revisar("").Valor.Should().BeNull();
        Telefono.Revisar("abc", "El móvil").Error.Mensaje.Should().StartWith("El móvil «abc» no es válido");
    }
}

public class PaginaWebTests
{
    [Theory]
    [InlineData("www.mapt.es", "https://www.mapt.es")]
    [InlineData("mapt.es/contacto", "https://mapt.es/contacto")]
    [InlineData("http://www.mapt.es", "http://www.mapt.es")]
    [InlineData("  https://tienda.mapt.es  ", "https://tienda.mapt.es")]
    public void Acepta_y_completa_el_protocolo(string web, string esperado) =>
        PaginaWeb.Revisar(web).Valor.Should().Be(esperado);

    [Theory]
    [InlineData("mapt")]
    [InlineData("ftp://mapt.es")]
    [InlineData("www mapt es")]
    [InlineData("https://.es")]
    public void Rechaza_lo_que_no_es_una_web(string web) =>
        PaginaWeb.Revisar(web).EsFallo.Should().BeTrue($"«{web}» no es una web");

    [Fact]
    public void Vacia_es_correcta() => PaginaWeb.Revisar("  ").Valor.Should().BeNull();
}

public class CodigosPostalesTests
{
    [Theory]
    [InlineData("04001", "Almería")]
    [InlineData("01001", "Araba/Álava")]
    [InlineData("28 013", "Madrid")]
    [InlineData("46001", "Valencia/València")]
    [InlineData("38001", "Santa Cruz de Tenerife")]
    [InlineData("52001", "Melilla")]
    public void La_provincia_sale_de_las_dos_primeras_cifras(string cp, string provincia) =>
        CodigosPostales.ProvinciaDe(cp).Should().Be(provincia);

    [Theory]
    [InlineData("00123")]
    [InlineData("53001")]
    [InlineData("4001")]
    [InlineData("040011")]
    [InlineData("O4001")]
    public void Codigos_que_no_existen(string cp)
    {
        CodigosPostales.EsValidoEspana(cp).Should().BeFalse();
        CodigosPostales.ProvinciaDe(cp).Should().BeNull();
    }
}

public class DireccionCompletarTests
{
    [Fact]
    public void Rellena_la_provincia_vacia_y_compacta_el_cp()
    {
        var d = Direccion.Crear("C/ Real 1", "04 700", "El Ejido", null).Completar();
        d.EsCorrecto.Should().BeTrue();
        d.Valor.CodigoPostal.Should().Be("04700");
        d.Valor.Provincia.Should().Be("Almería");
    }

    [Fact]
    public void Respeta_la_provincia_escrita()
    {
        Direccion.Crear("C/ Real 1", "03001", "Alicante", "Alicante").Completar().Valor.Provincia.Should().Be("Alicante");
    }

    [Fact]
    public void Rechaza_un_cp_espanol_que_no_existe()
    {
        var r = Direccion.Crear("C/ Real 1", "99001", "X", null).Completar();
        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("direccion.cp_invalido");
    }

    [Fact]
    public void Sin_validar_conserva_los_datos_antiguos()
    {
        var antigua = Direccion.Crear("C/ Real 1", "9900", "X", "Y");
        antigua.Completar(validar: false).Valor.Should().Be(antigua);
    }

    [Fact]
    public void Otros_paises_y_sin_cp_no_se_tocan()
    {
        Direccion.Crear("Rue 1", "75001", "Paris", null, "FR").Completar().Valor.Provincia.Should().BeEmpty();
        Direccion.Crear("C/ Real 1", null, "Níjar", null).Completar().EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void Detecta_si_cambia_el_codigo_postal()
    {
        var a = Direccion.Crear("C/ Real 1", "04700", "El Ejido", null);
        Direccion.Crear("C/ Otra 2", "04 700", "El Ejido", null).CambiaCodigoPostal(a).Should().BeFalse();
        Direccion.Crear("C/ Real 1", "04701", "El Ejido", null).CambiaCodigoPostal(a).Should().BeTrue();
        a.CambiaCodigoPostal(null).Should().BeTrue();
    }

    [Fact]
    public void En_una_linea()
    {
        Direccion.Crear("C/ Real 1", "04700", "El Ejido", "Almería").EnUnaLinea().Should().Be("C/ Real 1, 04700 El Ejido (Almería)");
        Direccion.Crear("Rue 1", "75001", "Paris", null, "FR").EnUnaLinea().Should().Be("Rue 1, 75001 Paris, FR");
    }
}
