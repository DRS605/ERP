using AlxorCore.Nucleo.Comun;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

/// <summary>Régimen de IVA, exclusión del 347 y códigos DIR3 de la ficha de cliente (T3b).</summary>
public class ClienteFiscalTests
{
    private static Cliente Nuevo(Direccion? direccion = null, string? nifIva = null) =>
        Cliente.Crear(Guid.NewGuid(), "Cliente SL", null, null, direccion ?? Direccion.Vacia, 0m, new RelojFijo(), nifIva: nifIva).Valor;

    [Fact]
    public void Un_cliente_nuevo_va_por_el_regimen_general_y_entra_en_el_347()
    {
        var c = Nuevo();

        c.RegimenIva.Should().Be(RegimenIvaCliente.General);
        c.ExcluirModelo347.Should().BeFalse();
    }

    [Fact]
    public void Intracomunitario_con_nif_iva_de_otro_pais_de_la_ue()
    {
        var c = Nuevo(Direccion.Crear("Via Roma 1", "20121", "Milano", "MI", "IT"), "IT12345678901");

        var r = c.EstablecerFiscal(RegimenIvaCliente.Intracomunitario, excluirModelo347: true);

        r.EsCorrecto.Should().BeTrue();
        c.RegimenIva.Should().Be(RegimenIvaCliente.Intracomunitario);
        c.ExcluirModelo347.Should().BeTrue();
    }

    [Fact]
    public void Intracomunitario_sin_pais_toma_el_del_nif_iva()
    {
        // Fichas antiguas pueden no tener país guardado: manda el prefijo del NIF-IVA.
        var c = Nuevo(new Direccion(string.Empty, string.Empty, string.Empty, string.Empty, string.Empty), "FR12345678901");

        c.EstablecerFiscal(RegimenIvaCliente.Intracomunitario, false).EsCorrecto.Should().BeTrue();
    }

    [Theory]
    [InlineData("IT", null)]
    [InlineData("ES", "ESB12345674")]
    [InlineData("US", "US123456789")]
    public void Intracomunitario_sin_nif_iva_o_fuera_de_la_ue_se_rechaza(string pais, string? nifIva)
    {
        var c = Nuevo(Direccion.Crear(null, null, null, null, pais), nifIva);

        var r = c.EstablecerFiscal(RegimenIvaCliente.Intracomunitario, false);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("cliente.regimen_intracomunitario");
        c.RegimenIva.Should().Be(RegimenIvaCliente.General);
    }

    [Theory]
    [InlineData("US", "")]
    [InlineData("CH", "8001")]
    [InlineData("ES", "35001")]
    [InlineData("ES", "38003")]
    [InlineData("ES", "51001")]
    [InlineData("ES", "52001")]
    public void Exportacion_fuera_de_la_ue_o_en_canarias_ceuta_y_melilla(string pais, string cp)
    {
        var c = Nuevo(Direccion.Crear("Calle 1", cp, "Ciudad", null, pais));

        c.EstablecerFiscal(RegimenIvaCliente.Exportacion, false).EsCorrecto.Should().BeTrue();
        c.RegimenIva.Should().Be(RegimenIvaCliente.Exportacion);
    }

    [Theory]
    [InlineData("ES", "28001")]
    [InlineData("FR", "75001")]
    public void Exportacion_dentro_del_territorio_iva_se_rechaza(string pais, string cp)
    {
        var c = Nuevo(Direccion.Crear("Calle 1", cp, "Ciudad", null, pais));

        var r = c.EstablecerFiscal(RegimenIvaCliente.Exportacion, false);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("cliente.regimen_exportacion");
    }

    [Theory]
    [InlineData(RegimenIvaCliente.Exento)]
    [InlineData(RegimenIvaCliente.InversionSujetoPasivo)]
    [InlineData(RegimenIvaCliente.General)]
    public void Exento_isp_y_general_no_dependen_del_domicilio(RegimenIvaCliente regimen)
    {
        var c = Nuevo(Direccion.Crear("Calle 1", "28001", "Madrid", "Madrid"));

        c.EstablecerFiscal(regimen, false).EsCorrecto.Should().BeTrue();
        c.RegimenIva.Should().Be(regimen);
    }

    [Fact]
    public void Un_regimen_que_no_existe_se_rechaza()
    {
        var c = Nuevo();

        var r = c.EstablecerFiscal((RegimenIvaCliente)99, false);

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("cliente.regimen_iva_invalido");
    }

    [Theory]
    [InlineData("L01280796", true)]
    [InlineData("GE0010034", true)]
    [InlineData("EA0003030", true)]
    [InlineData("101280796", false)] // empieza por cifra
    [InlineData("L0128079", false)]  // 8 caracteres
    [InlineData("L012807960", false)] // 10 caracteres
    [InlineData("L0128-796", false)]
    [InlineData("l01280796", false)] // sin normalizar
    [InlineData(null, false)]
    public void Formato_de_codigo_dir3(string? codigo, bool valido)
    {
        Cliente.EsCodigoDir3(codigo).Should().Be(valido);
    }

    [Fact]
    public void Dir3_con_formato_incorrecto_se_rechaza_y_no_cambia_nada()
    {
        var c = Nuevo();

        var r = c.EstablecerCentrosDir3(true, "L01280796", "LA0002982", "GE00100");

        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("cliente.dir3_invalido");
        r.Error.Mensaje.Should().Contain("unidad tramitadora").And.Contain("GE00100");
        c.EsAdministracionPublica.Should().BeFalse();
        c.Dir3UnidadTramitadora.Should().BeNull();
    }

    [Fact]
    public void Dir3_se_normaliza_antes_de_validar()
    {
        var c = Nuevo();

        c.EstablecerCentrosDir3(true, " l01280796 ", "la0002982", "ge0010034").EsCorrecto.Should().BeTrue();

        c.Dir3OficinaContable.Should().Be("L01280796");
        c.Dir3OrganoGestor.Should().Be("LA0002982");
        c.CentrosDir3Completos.Should().BeTrue();
    }

    [Fact]
    public void Dejar_de_ser_administracion_publica_no_valida_los_codigos()
    {
        var c = Nuevo();
        c.EstablecerCentrosDir3(true, "L01280796", "LA0002982", "GE0010034").EsCorrecto.Should().BeTrue();

        c.EstablecerCentrosDir3(false, "basura", null, null).EsCorrecto.Should().BeTrue();

        c.EsAdministracionPublica.Should().BeFalse();
        c.Dir3OficinaContable.Should().BeNull();
    }

    [Fact]
    public void Repetir_los_mismos_codigos_validos_no_falla()
    {
        var c = Nuevo();
        c.EstablecerCentrosDir3(true, "L01280796", "LA0002982", "GE0010034").EsCorrecto.Should().BeTrue();

        c.EstablecerCentrosDir3(true, "L01280796", "LA0002982", "GE0010034").EsCorrecto.Should().BeTrue();
    }
}
