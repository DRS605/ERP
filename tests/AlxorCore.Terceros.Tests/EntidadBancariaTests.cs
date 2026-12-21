using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

public class EntidadBancariaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    private static EntidadBancaria Estandar(string codigo) => EntidadBancaria.DeLista(Grupo, EntidadesBancarias.Lista.Single(e => e.Codigo == codigo), Reloj);

    [Theory]
    [InlineData("ES9121000418450200051332", "ES", "2100")]
    [InlineData("es91 2100 0418 4502 0005 1332", "ES", "2100")]
    [InlineData("PT50000201231234567890154", "PT", "0002")]
    [InlineData("FR1420041010050500013M02606", "FR", "20041")]
    [InlineData("IT60X0542811101000000123456", "IT", "05428")]
    [InlineData("DE89370400440532013000", "DE", "37040044")]
    [InlineData("AT611904300234573201", "AT", "19043")]
    [InlineData("CH9300762011623852957", "CH", "00762")]
    [InlineData("BE68539007547034", "BE", "539")]
    [InlineData("NL91ABNA0417164300", "NL", "ABNA")]
    [InlineData("GB29NWBK60161331926819", "GB", "NWBK")]
    public void El_codigo_de_la_entidad_sale_del_iban_en_los_paises_que_lo_tienen_en_posicion_fija(string iban, string pais, string codigo) =>
        CuentaIban.Entidad(iban).Should().Be((pais, codigo));

    [Theory]
    [InlineData("SA0380000000608010167519")]
    [InlineData("DK5000400440116243")]
    [InlineData("ES91")]
    [InlineData(null)]
    public void Sin_posicion_fija_o_sin_iban_no_hay_codigo(string? iban) => CuentaIban.Entidad(iban).Should().BeNull();

    [Fact]
    public void El_codigo_se_revisa_con_la_forma_de_su_pais()
    {
        CuentaIban.RevisarCodigoEntidad("ES", " 0049 ").Valor.Should().Be("0049");
        CuentaIban.RevisarCodigoEntidad("NL", "abna").Valor.Should().Be("ABNA");
        CuentaIban.RevisarCodigoEntidad("SE", "500").Valor.Should().Be("500");
        CuentaIban.RevisarCodigoEntidad("SE", null).Valor.Should().BeNull();

        CuentaIban.RevisarCodigoEntidad("ES", null).Error.Codigo.Should().Be("entidad_bancaria.codigo_requerido");
        var corto = CuentaIban.RevisarCodigoEntidad("ES", "49");
        corto.Error.Codigo.Should().Be("entidad_bancaria.codigo_invalido");
        corto.Error.Mensaje.Should().Contain("España").And.Contain("4 cifras").And.Contain("posiciones 5 a 8");
        CuentaIban.RevisarCodigoEntidad("DE", "3704004").Error.Mensaje.Should().Contain("8 cifras");
        CuentaIban.RevisarCodigoEntidad("NL", "AB12").EsFallo.Should().BeTrue();
        CuentaIban.RevisarCodigoEntidad("SE", "12-34").EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Alta_de_una_entidad_propia_normaliza_pais_codigo_bic_y_contacto()
    {
        var r = EntidadBancaria.Crear(Grupo, new DatosFichaEntidadBancaria("fr", " 20041 ", "  La Banque Postale  ", "psst fr pp", "+33 1 23 45 67 89",
            " Empresas@LaBanquePostale.fr ", "labanquepostale.fr", "  Gestor: M. Durand  "), Reloj);

        r.EsCorrecto.Should().BeTrue(r.EsFallo ? r.Error.Mensaje : null);
        var e = r.Valor;
        e.Pais.Should().Be("FR");
        e.Codigo.Should().Be("20041");
        e.Nombre.Should().Be("La Banque Postale");
        e.Bic.Should().Be("PSSTFRPP");
        e.Email.Should().NotBeNull();
        e.Web.Should().NotBeNull();
        e.Notas.Should().Be("Gestor: M. Durand");
        e.Activa.Should().BeTrue();
        e.Estandar.Should().BeFalse();
        e.EsDeIban("FR1420041010050500013M02606").Should().BeTrue();
        e.EsDeIban("FR7630004000031234567890143").Should().BeFalse();
        e.Conocida.Should().Be(new EntidadBancariaConocida("20041", "La Banque Postale", "PSSTFRPP", "FR"));
    }

    [Fact]
    public void Sin_pais_es_de_Espana_y_un_pais_que_no_es_iso_no_vale()
    {
        EntidadBancaria.Crear(Grupo, new DatosFichaEntidadBancaria(null, "3001", "Caja Rural de Almendralejo"), Reloj).Valor.Pais.Should().Be("ES");
        EntidadBancaria.Crear(Grupo, new DatosFichaEntidadBancaria("ESP", "3001", "Caja"), Reloj).Error.Codigo.Should().Be("entidad_bancaria.pais_invalido");
    }

    [Theory]
    [InlineData("ES", "3001", "", "entidad_bancaria.nombre_vacio")]
    [InlineData("ES", "", "Caja", "entidad_bancaria.codigo_requerido")]
    [InlineData("ES", "30A1", "Caja", "entidad_bancaria.codigo_invalido")]
    public void Nombre_y_codigo_son_obligatorios(string pais, string codigo, string nombre, string error) =>
        EntidadBancaria.Crear(Grupo, new DatosFichaEntidadBancaria(pais, codigo, nombre), Reloj).Error.Codigo.Should().Be(error);

    [Fact]
    public void El_bic_tiene_que_ser_del_pais_de_la_entidad()
    {
        var r = EntidadBancaria.Crear(Grupo, new DatosFichaEntidadBancaria("ES", "3001", "Caja Rural de Almendralejo", "COBADEFFXXX"), Reloj);

        r.Error.Codigo.Should().Be("entidad_bancaria.bic_otro_pais");
        r.Error.Mensaje.Should().Contain("Alemania").And.Contain("España");
        EntidadBancaria.Crear(Grupo, new DatosFichaEntidadBancaria("ES", "3001", "Caja", "BCOEESMM00"), Reloj).Error.Codigo.Should().Be("cuenta.bic_invalido");
    }

    [Fact]
    public void Email_o_web_mal_escritos_no_valen()
    {
        EntidadBancaria.Crear(Grupo, new DatosFichaEntidadBancaria("ES", "3001", "Caja", Email: "empresas@"), Reloj).EsFallo.Should().BeTrue();
        EntidadBancaria.Crear(Grupo, new DatosFichaEntidadBancaria("ES", "3001", "Caja", Notas: new string('x', 1001)), Reloj).Error.Codigo
            .Should().Be("entidad_bancaria.notas_largas");
    }

    [Fact]
    public void Una_estandar_se_corrige_pero_no_cambia_de_pais_ni_de_codigo_y_se_restablece()
    {
        var e = Estandar("2100");
        e.Estandar.Should().BeTrue();
        e.Nombre.Should().Be("CaixaBank");
        e.CambiadaRespectoDeLaLista.Should().BeFalse();

        e.Actualizar(new DatosFichaEntidadBancaria("ES", "2101", "CaixaBank"), Reloj).Error.Codigo.Should().Be("entidad_bancaria.codigo_estandar");
        e.Actualizar(new DatosFichaEntidadBancaria("PT", "2100", "CaixaBank"), Reloj).Error.Codigo.Should().Be("entidad_bancaria.codigo_estandar");

        e.Actualizar(new DatosFichaEntidadBancaria("ES", "2100", "CaixaBank, S.A.", "CAIXESBB", Telefono: "900 40 40 90"), Reloj).EsCorrecto.Should().BeTrue();
        e.CambiadaRespectoDeLaLista.Should().BeTrue();
        e.DeLaListaEstandar!.Nombre.Should().Be("CaixaBank");

        e.Restablecer(Reloj).EsCorrecto.Should().BeTrue();
        e.Nombre.Should().Be("CaixaBank");
        e.Bic.Should().Be("CAIXESBBXXX");
        e.Telefono.Should().NotBeNull("restablecer solo vuelve el nombre y el BIC");
        e.CambiadaRespectoDeLaLista.Should().BeFalse();
    }

    [Fact]
    public void Una_propia_no_se_restablece()
    {
        var e = EntidadBancaria.Crear(Grupo, new DatosFichaEntidadBancaria("ES", "3001", "Caja Rural de Almendralejo"), Reloj).Valor;
        e.Restablecer(Reloj).Error.Codigo.Should().Be("entidad_bancaria.no_estandar");
        e.Actualizar(new DatosFichaEntidadBancaria("ES", "3002", "Caja Rural de Almendralejo"), Reloj).EsCorrecto.Should().BeTrue("una propia sí cambia de código");
    }

    [Fact]
    public void El_directorio_del_grupo_manda_y_lo_que_no_tiene_sale_de_la_lista_estandar()
    {
        var caixa = Estandar("2100");
        caixa.Actualizar(new DatosFichaEntidadBancaria("ES", "2100", "CaixaBank, S.A.", "CAIXESBB"), Reloj);
        var santander = Estandar("0049");
        santander.Actualizar(new DatosFichaEntidadBancaria("ES", "0049", santander.Nombre, santander.Bic, Activa: false), Reloj);
        var almendralejo = EntidadBancaria.Crear(Grupo, new DatosFichaEntidadBancaria("ES", "3001", "Caja Rural de Almendralejo", "BCOEESMM001"), Reloj).Valor;
        var commerz = EntidadBancaria.Crear(Grupo, new DatosFichaEntidadBancaria("DE", "37040044", "Commerzbank", "COBADEFFXXX"), Reloj).Valor;
        var directorio = new DirectorioEntidadesBancarias([caixa, santander, almendralejo, commerz]);

        directorio.DeIban("ES9121000418450200051332")!.Nombre.Should().Be("CaixaBank, S.A.");
        directorio.DeIban("ES9121000418450200051332")!.Bic.Should().Be("CAIXESBB");
        directorio.DeIban("ES7000491500010512345678").Should().BeNull("de baja no se propone");
        directorio.Entidad("ES7000491500010512345678").Should().BeSameAs(santander);
        directorio.DeIban("ES1330010000000000000000")!.Bic.Should().Be("BCOEESMM001");
        directorio.DeIban("DE89370400440532013000")!.Nombre.Should().Be("Commerzbank");
        directorio.DeIban("ES4330580099062712345678")!.Nombre.Should().Be("Cajamar Caja Rural", "lo que el grupo no tiene sale de la lista estándar");
        directorio.DeIban("NL91ABNA0417164300").Should().BeNull();
    }

    [Fact]
    public void La_cuenta_de_un_tercero_toma_banco_y_bic_del_directorio_si_no_se_escriben()
    {
        var almendralejo = EntidadBancaria.Crear(Grupo, new DatosFichaEntidadBancaria("ES", "3001", "Caja Rural de Almendralejo", "BCOEESMM001"), Reloj).Valor;
        var directorio = new DirectorioEntidadesBancarias([almendralejo]);
        var valido = Valido("3001");
        CuentaIban.EsValido(valido).Should().BeTrue();
        var cuenta = CuentaBancariaSujeto.Crear(Grupo, Guid.NewGuid(), new DatosCuenta(valido), Reloj, directorio).Valor;
        cuenta.Entidad.Should().Be("Caja Rural de Almendralejo");
        cuenta.Bic.Should().Be("BCOEESMM001");

        var escrita = CuentaBancariaSujeto.Crear(Grupo, Guid.NewGuid(), new DatosCuenta(valido, "BCOEESMMXXX", "Mi caja"), Reloj, directorio).Valor;
        escrita.Entidad.Should().Be("Mi caja");
        escrita.Bic.Should().Be("BCOEESMMXXX");

        CuentaBancariaSujeto.Crear(Grupo, Guid.NewGuid(), new DatosCuenta(valido), Reloj).Valor.Entidad.Should().BeNull("sin directorio, la lista estándar no la conoce");
    }

    /// <summary>Un IBAN español válido de esa entidad (oficina 0001, cuenta 0000000001).</summary>
    private static string Valido(string entidad)
    {
        var ccc = CccValido(entidad, "0001", "0000000001");
        var numero = ccc + "142800"; // E=14, S=28, 00
        var resto = (int)(System.Numerics.BigInteger.Parse(numero, System.Globalization.CultureInfo.InvariantCulture) % 97);
        return $"ES{98 - resto:00}{ccc}";
    }

    private static string CccValido(string entidad, string oficina, string cuenta)
    {
        int[] pesos = [1, 2, 4, 8, 5, 10, 9, 7, 3, 6];
        int Digito(string diez)
        {
            var suma = diez.Select((c, i) => (c - '0') * pesos[i]).Sum();
            var r = 11 - (suma % 11);
            return r == 11 ? 0 : r == 10 ? 1 : r;
        }

        return $"{entidad}{oficina}{Digito("00" + entidad + oficina)}{Digito(cuenta)}{cuenta}";
    }
}
