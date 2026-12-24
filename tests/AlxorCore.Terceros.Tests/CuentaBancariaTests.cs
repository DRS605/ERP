using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

/// <summary>Regla única de IBAN (mod-97 + CCC español), BIC y entidades conocidas.</summary>
public class CuentaIbanTests
{
    [Theory]
    [InlineData("ES9121000418450200051332")]
    [InlineData("es91 2100 0418 4502 0005 1332")]
    [InlineData("IBAN ES91-2100-0418-4502-0005-1332")]
    [InlineData("ES7000491500010512345678")]
    [InlineData("ES4330580099062712345678")]
    [InlineData("DE89370400440532013000")]
    [InlineData("FR1420041010050500013M02606")]
    [InlineData("GB29NWBK60161331926819")]
    [InlineData("CH9300762011623852957")]
    [InlineData("PT50000201231234567890154")]
    [InlineData("SA0380000000608010167519")]
    public void Iban_correctos(string iban) => CuentaIban.EsValido(iban).Should().BeTrue();

    [Theory]
    [InlineData("ES7621000418450200051332", "los dígitos de control no son correctos")]
    [InlineData("ES1234567890123456789012", "los dígitos de control no son correctos")]
    [InlineData("ES6821000418000200051332", "posiciones 13 y 14")]
    [InlineData("ES91210004184502000513", "tiene 24 caracteres y este tiene 22")]
    [InlineData("XX9121000418450200051332", "no es un país con IBAN")]
    [InlineData("1291210004184502", "código del país")]
    [InlineData("ES91 2100 0418 4502 0005 133Ñ", "letras y números")]
    public void Iban_incorrectos_dicen_que_falla(string iban, string motivo)
    {
        var r = CuentaIban.Revisar(iban);
        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("cuenta.iban_invalido");
        r.Error.Mensaje.Should().Contain(motivo);
    }

    [Fact]
    public void Revisar_vacio_es_correcto_y_Exigir_no()
    {
        CuentaIban.Revisar("  ").Valor.Should().BeNull();
        CuentaIban.Exigir(" ").Error.Codigo.Should().Be("cuenta.iban_vacio");
        CuentaIban.Exigir("es91 2100 0418 4502 0005 1332").Valor.Should().Be("ES9121000418450200051332");
    }

    [Fact]
    public void Formato_pais_sepa_y_entidad()
    {
        CuentaIban.Formatear("ES9121000418450200051332").Should().Be("ES91 2100 0418 4502 0005 1332");
        CuentaIban.Formatear("CH9300762011623852957").Should().Be("CH93 0076 2011 6238 5295 7");
        CuentaIban.Pais("es91 2100").Should().Be("ES");
        CuentaIban.EsSepa("CH9300762011623852957").Should().BeTrue();
        CuentaIban.EsSepa("SA0380000000608010167519").Should().BeFalse();
        CuentaIban.CodigoEntidadEspanola("ES9121000418450200051332").Should().Be("2100");
        CuentaIban.CodigoEntidadEspanola("DE89370400440532013000").Should().BeNull();
        CuentaIban.MismaEntidad("ES9121000418450200051332", "ES91 2100 9999 9999 9999 9999").Should().BeTrue();
        CuentaIban.MismaEntidad("ES9121000418450200051332", "ES7000491500010512345678").Should().BeFalse();
    }

    [Fact]
    public void Entidades_conocidas_dan_nombre_y_bic()
    {
        EntidadesBancarias.DeIban("ES7000491500010512345678").Should().Be(new EntidadBancariaConocida("0049", "Banco Santander", "BSCHESMMXXX"));
        EntidadesBancarias.DeIban("ES4330580099062712345678")!.Bic.Should().Be("CCRIES2AXXX");
        EntidadesBancarias.DeIban("ES0299991234940201234567").Should().BeNull();
        EntidadesBancarias.DeIban("DE89370400440532013000").Should().BeNull();
    }

    [Theory]
    [InlineData("CAIXESBBXXX", true)]
    [InlineData("caixesbb", true)]
    [InlineData("BCOEESMM187", true)]
    [InlineData("CAIXESB", false)]
    [InlineData("CAIX3SBBXXX", false)]
    [InlineData("CAIXESBBXX", false)]
    public void Bic(string bic, bool valido)
    {
        CodigoBic.EsValido(bic).Should().Be(valido);
        CodigoBic.Revisar(bic).EsCorrecto.Should().Be(valido);
    }
}

/// <summary>Cuenta bancaria del sujeto: IBAN obligatorio y validado, entidad/BIC propuestos y predeterminadas.</summary>
public class CuentaBancariaSujetoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Grupo = Guid.NewGuid();
    private static readonly Guid Suj = Guid.NewGuid();

    [Fact]
    public void Crear_normaliza_y_toma_entidad_y_bic_del_iban()
    {
        var r = CuentaBancariaSujeto.Crear(Grupo, Suj, new DatosCuenta("es91 2100 0418 4502 0005 1332", Titular: " Cliente SL ", PredeterminadaCobros: true), Reloj);

        r.EsCorrecto.Should().BeTrue();
        var c = r.Valor;
        c.Iban.Should().Be("ES9121000418450200051332");
        c.IbanFormateado.Should().Be("ES91 2100 0418 4502 0005 1332");
        c.Entidad.Should().Be("CaixaBank");
        c.Bic.Should().Be("CAIXESBBXXX");
        c.Titular.Should().Be("Cliente SL");
        c.PredeterminadaCobros.Should().BeTrue();
        c.PredeterminadaPagos.Should().BeFalse();
        c.Activa.Should().BeTrue();
        c.EsSepa.Should().BeTrue();
    }

    [Fact]
    public void Lo_escrito_a_mano_manda_sobre_lo_propuesto()
    {
        var c = CuentaBancariaSujeto.Crear(Grupo, Suj, new DatosCuenta("ES9121000418450200051332", Bic: "caixesbb", Entidad: "La Caixa (oficina 0418)"), Reloj).Valor;
        c.Bic.Should().Be("CAIXESBB");
        c.Entidad.Should().Be("La Caixa (oficina 0418)");
    }

    [Fact]
    public void Rechaza_iban_vacio_o_erroneo_y_bic_mal_formado()
    {
        CuentaBancariaSujeto.Crear(Grupo, Suj, new DatosCuenta("  "), Reloj).Error.Codigo.Should().Be("cuenta.iban_vacio");
        CuentaBancariaSujeto.Crear(Grupo, Suj, new DatosCuenta("ES7621000418450200051332"), Reloj).Error.Codigo.Should().Be("cuenta.iban_invalido");
        var bic = CuentaBancariaSujeto.Crear(Grupo, Suj, new DatosCuenta("ES9121000418450200051332", Bic: "CAIX"), Reloj);
        bic.Error.Codigo.Should().Be("cuenta.bic_invalido");
        bic.Error.Mensaje.Should().StartWith("Cuenta ES91 2100 0418 4502 0005 1332:");
        CuentaBancariaSujeto.Crear(Grupo, Guid.Empty, new DatosCuenta("ES9121000418450200051332"), Reloj).Error.Codigo.Should().Be("cuenta.sujeto_requerido");
    }

    [Fact]
    public void Una_cuenta_de_baja_no_puede_ser_predeterminada()
    {
        CuentaBancariaSujeto.Crear(Grupo, Suj, new DatosCuenta("ES9121000418450200051332", PredeterminadaPagos: true, Activa: false), Reloj)
            .Error.Codigo.Should().Be("cuenta.baja_predeterminada");

        var baja = CuentaBancariaSujeto.Crear(Grupo, Suj, new DatosCuenta("ES9121000418450200051332", Activa: false), Reloj).Valor;
        baja.MarcarPredeterminada(UsoCuentaBancaria.Cobros, Reloj).Error.Codigo.Should().Be("cuenta.baja_predeterminada");
    }

    [Fact]
    public void Marcar_y_quitar_predeterminada_por_uso()
    {
        var c = CuentaBancariaSujeto.Crear(Grupo, Suj, new DatosCuenta("ES7000491500010512345678"), Reloj).Valor;

        c.MarcarPredeterminada(UsoCuentaBancaria.Pagos, Reloj).EsCorrecto.Should().BeTrue();
        c.EsPredeterminada(UsoCuentaBancaria.Pagos).Should().BeTrue();
        c.EsPredeterminada(UsoCuentaBancaria.Cobros).Should().BeFalse();

        c.QuitarPredeterminada(UsoCuentaBancaria.Pagos, Reloj);
        c.PredeterminadaPagos.Should().BeFalse();
    }

    [Fact]
    public void Actualizar_cambia_iban_y_vuelve_a_proponer_la_entidad()
    {
        var c = CuentaBancariaSujeto.Crear(Grupo, Suj, new DatosCuenta("ES9121000418450200051332"), Reloj).Valor;

        c.Actualizar(new DatosCuenta("ES4330580099062712345678", Notas: "Cuenta de la cooperativa"), Reloj).EsCorrecto.Should().BeTrue();

        c.Iban.Should().Be("ES4330580099062712345678");
        c.Entidad.Should().Be("Cajamar Caja Rural");
        c.Bic.Should().Be("CCRIES2AXXX");
        c.Notas.Should().Be("Cuenta de la cooperativa");
    }

    [Fact]
    public void Reactivar_da_de_alta_sin_tocar_lo_demas()
    {
        var c = CuentaBancariaSujeto.Crear(Grupo, Suj, new DatosCuenta("ES9121000418450200051332", Titular: "Ana", Activa: false), Reloj).Valor;
        c.Reactivar(Reloj);
        c.Activa.Should().BeTrue();
        c.Titular.Should().Be("Ana");
    }

    [Fact]
    public void Cuenta_extranjera_no_sepa_se_admite_sin_entidad()
    {
        var c = CuentaBancariaSujeto.Crear(Grupo, Suj, new DatosCuenta("SA0380000000608010167519"), Reloj).Valor;
        c.EsSepa.Should().BeFalse();
        c.Entidad.Should().BeNull();
        c.Bic.Should().BeNull();
    }
}
