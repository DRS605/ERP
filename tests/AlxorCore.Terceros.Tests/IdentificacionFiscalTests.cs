using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

public class IdentificacionFiscalTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();

    [Theory]
    [InlineData("B12345674", TipoSujeto.Juridica, TipoIdentificadorFiscal.Nif, "B12345674")]
    [InlineData("12345678-z", TipoSujeto.Fisica, TipoIdentificadorFiscal.Nif, "12345678Z")]
    [InlineData("X1234567L", TipoSujeto.Fisica, TipoIdentificadorFiscal.Nie, "X1234567L")]
    [InlineData("K1234567L", TipoSujeto.Fisica, TipoIdentificadorFiscal.Nif, "K1234567L")]
    [InlineData("ESB12345674", TipoSujeto.Juridica, TipoIdentificadorFiscal.Nif, "B12345674")]  // NIF-IVA español → su NIF
    public void NIF_espanol_valido_da_su_clase_y_tipo_de_persona(string nif, TipoSujeto tipo, TipoIdentificadorFiscal clase, string identificador)
    {
        var r = IdentificacionFiscal.Clasificar(nif, null, "ES");

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Should().Be(new IdentificacionFiscal(tipo, clase, identificador, "ES"));
        r.Valor.Concluyente.Should().BeTrue();
    }

    [Fact]
    public void Prefijo_de_otro_estado_de_la_UE_es_NIF_IVA_de_ese_pais_aunque_la_ficha_sea_de_Espana()
    {
        var r = IdentificacionFiscal.Clasificar("de 123 456 789", null, "ES");

        r.Valor.Should().Be(new IdentificacionFiscal(TipoSujeto.Juridica, TipoIdentificadorFiscal.NifIva, "DE123456789", "DE"));
        r.Valor.Concluyente.Should().BeFalse();
    }

    [Fact]
    public void Grecia_se_identifica_con_EL()
    {
        IdentificacionFiscal.Clasificar("GR123456789", null, "GR").Valor.Identificador.Should().Be("EL123456789");
    }

    [Fact]
    public void Sin_NIF_usa_el_NIF_IVA()
    {
        var r = IdentificacionFiscal.Clasificar(null, "PT500000000", "PT");

        r.Valor.Should().Be(new IdentificacionFiscal(TipoSujeto.Juridica, TipoIdentificadorFiscal.NifIva, "PT500000000", "PT"));
    }

    [Fact]
    public void Sin_NIF_ni_NIF_IVA_queda_sin_identificar()
    {
        var r = IdentificacionFiscal.Clasificar("  ", null, null);

        r.Valor.Should().Be(new IdentificacionFiscal(TipoSujeto.Juridica, TipoIdentificadorFiscal.SinIdentificar, null, "ES"));
    }

    [Fact]
    public void NIF_de_Espana_con_el_control_mal_se_rechaza_al_validar()
    {
        var r = IdentificacionFiscal.Clasificar("B12345675", null, "ES");

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("tercero.nif_invalido");
        r.Error.Mensaje.Should().Contain("B12345675").And.Contain("país");
    }

    [Fact]
    public void NIF_de_Espana_con_el_control_mal_se_conserva_como_otro_si_no_se_valida()
    {
        var r = IdentificacionFiscal.Clasificar("B12345675", null, null, validar: false);

        r.Valor.Should().Be(new IdentificacionFiscal(TipoSujeto.Juridica, TipoIdentificadorFiscal.Otro, "B12345675", "ES"));
    }

    [Fact]
    public void Ficha_de_otro_pais_de_la_UE_sin_prefijo_es_NIF_IVA_de_ese_pais()
    {
        IdentificacionFiscal.Clasificar("123456789", null, "fr").Valor
            .Should().Be(new IdentificacionFiscal(TipoSujeto.Juridica, TipoIdentificadorFiscal.NifIva, "123456789", "FR"));
    }

    [Fact]
    public void Ficha_de_fuera_de_la_UE_es_otro_identificador()
    {
        IdentificacionFiscal.Clasificar("98-7654321", null, "US").Valor
            .Should().Be(new IdentificacionFiscal(TipoSujeto.Juridica, TipoIdentificadorFiscal.Otro, "987654321", "US"));
    }

    [Fact]
    public void CrearDesde_crea_el_sujeto_con_la_identificacion()
    {
        var ident = IdentificacionFiscal.Clasificar("12345678Z", null, "ES").Valor;

        var sujeto = Sujeto.CrearDesde(Grupo, ident, "Ana García", Reloj);

        sujeto.EsCorrecto.Should().BeTrue();
        sujeto.Valor.Tipo.Should().Be(TipoSujeto.Fisica);
        sujeto.Valor.TipoIdentificador.Should().Be(TipoIdentificadorFiscal.Nif);
        sujeto.Valor.Identificador.Should().Be("12345678Z");
        sujeto.Valor.PaisEmisor.Should().Be("ES");
        sujeto.Valor.NombreCompleto.Should().Be("Ana García");
    }

    [Fact]
    public void Identificar_con_el_mismo_nombre_conserva_nombre_y_apellidos()
    {
        var sujeto = Sujeto.Crear(Grupo, TipoSujeto.Fisica, TipoIdentificadorFiscal.Nif, "12345678Z", "Ana", "García", "López", Reloj).Valor;
        var ident = IdentificacionFiscal.Clasificar("X1234567L", null, "ES").Valor;

        sujeto.Identificar(ident, "Ana García López", Reloj).EsCorrecto.Should().BeTrue();

        sujeto.Nombre.Should().Be("Ana");
        sujeto.PrimerApellido.Should().Be("García");
        sujeto.SegundoApellido.Should().Be("López");
        sujeto.TipoIdentificador.Should().Be(TipoIdentificadorFiscal.Nie);
        sujeto.Identificador.Should().Be("X1234567L");
    }

    [Fact]
    public void Identificar_con_otro_nombre_lo_sustituye_entero()
    {
        var sujeto = Sujeto.Crear(Grupo, TipoSujeto.Fisica, TipoIdentificadorFiscal.Nif, "12345678Z", "Ana", "García", null, Reloj).Valor;
        var ident = IdentificacionFiscal.Clasificar("B12345674", null, "ES").Valor;

        sujeto.Identificar(ident, "García Hermanos SL", Reloj).EsCorrecto.Should().BeTrue();

        sujeto.NombreCompleto.Should().Be("García Hermanos SL");
        sujeto.PrimerApellido.Should().BeNull();
        sujeto.Tipo.Should().Be(TipoSujeto.Juridica);
    }

    [Fact]
    public void Identificar_con_un_identificador_no_concluyente_no_cambia_el_tipo_de_persona()
    {
        var sujeto = Sujeto.Crear(Grupo, TipoSujeto.Fisica, TipoIdentificadorFiscal.Nif, "12345678Z", "Hans Müller", null, null, Reloj).Valor;
        var ident = IdentificacionFiscal.Clasificar("DE123456789", null, "DE").Valor;

        sujeto.Identificar(ident, "Hans Müller", Reloj).EsCorrecto.Should().BeTrue();

        sujeto.Tipo.Should().Be(TipoSujeto.Fisica);
        sujeto.TipoIdentificador.Should().Be(TipoIdentificadorFiscal.NifIva);
        sujeto.PaisEmisor.Should().Be("DE");
    }

    [Fact]
    public void Identificar_sin_nombre_falla()
    {
        var sujeto = Sujeto.Crear(Grupo, TipoSujeto.Juridica, TipoIdentificadorFiscal.Nif, "B12345674", "Cliente SL", null, null, Reloj).Valor;

        sujeto.Identificar(IdentificacionFiscal.Clasificar("B12345674", null, "ES").Valor, " ", Reloj).EsFallo.Should().BeTrue();
    }
}
