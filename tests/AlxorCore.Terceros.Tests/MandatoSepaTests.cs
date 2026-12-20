using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

/// <summary>Identificador de acreedor SEPA: formato, dígitos de control y cálculo desde el NIF.</summary>
public class IdentificadorAcreedorSepaTests
{
    [Theory]
    [InlineData("ES97000B12345678")]
    [InlineData("es97 000 b1234 5678")]
    [InlineData("ES-97-000-B12345678")]
    [InlineData("ES37000A00000000")]
    [InlineData("ES90000B98765432")]
    [InlineData("ES59000Q4601000I")]
    [InlineData("DE98ZZZ09999999999")]
    public void Identificadores_correctos(string id) => IdentificadorAcreedorSepa.EsValido(id).Should().BeTrue();

    [Theory]
    [InlineData("ES12345Z", "16 caracteres")]
    [InlineData("ES12345M1234567890", "16 caracteres")]
    [InlineData("ES98000B12345678", "dígitos de control")]
    [InlineData("ES97000B1234567X", "dígitos de control")]
    [InlineData("1297000B12345678", "código del país")]
    [InlineData("ES9", "entre 8 y 35")]
    [InlineData("ES97000B1234567Ñ", "letras y números")]
    public void Identificadores_incorrectos_dicen_que_falla(string id, string motivo)
    {
        var r = IdentificadorAcreedorSepa.Revisar(id);
        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("acreedor.identificador_invalido");
        r.Error.Mensaje.Should().Contain(motivo);
    }

    [Fact]
    public void Revisar_normaliza_y_vacio_es_valido()
    {
        IdentificadorAcreedorSepa.Revisar(" es97 000 b12345678 ").Valor.Should().Be("ES97000B12345678");
        IdentificadorAcreedorSepa.Revisar("  ").Valor.Should().BeNull();
        IdentificadorAcreedorSepa.Revisar(null).Valor.Should().BeNull();
    }

    [Theory]
    [InlineData("B12345678", "000", "ES97000B12345678")]
    [InlineData("b-12345678", null, "ES97000B12345678")]
    [InlineData("ESB12345678", "000", "ES97000B12345678")]
    [InlineData("A00000000", "000", "ES37000A00000000")]
    public void Calcular_desde_el_nif(string nif, string? sufijo, string esperado) =>
        IdentificadorAcreedorSepa.Calcular(nif, sufijo).Should().Be(esperado);

    [Fact]
    public void Calcular_con_otro_sufijo_no_cambia_los_digitos()
    {
        var id = IdentificadorAcreedorSepa.Calcular("B12345678", "001");
        id.Should().Be("ES97001B12345678");
        IdentificadorAcreedorSepa.EsValido(id).Should().BeTrue();
        IdentificadorAcreedorSepa.Sufijo(id).Should().Be("001");
        IdentificadorAcreedorSepa.Nacional(id).Should().Be("B12345678");
    }

    [Theory]
    [InlineData(null, "000")]
    [InlineData("B12345678", "0001")]
    [InlineData("B12.345/678", "000")]
    public void Calcular_sin_datos_validos_devuelve_null(string? nif, string sufijo) =>
        IdentificadorAcreedorSepa.Calcular(nif, sufijo).Should().BeNull();
}

/// <summary>Mandato SEPA: referencia (UMR), firma, baja, estado, caducidad y secuencia.</summary>
public class MandatoSepaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Hoy = new(2026, 1, 1);
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Sujeto = Guid.NewGuid();
    private static readonly Guid Cuenta = Guid.NewGuid();

    private static MandatoSepa Nuevo(string referencia = "MND-001", TipoMandato tipo = TipoMandato.Recurrente, DateOnly? firma = null, EsquemaMandato esquema = EsquemaMandato.Core) =>
        MandatoSepa.Crear(Empresa, Sujeto, new DatosMandato(referencia, Cuenta, esquema, tipo, firma ?? new DateOnly(2025, 1, 10)), Hoy, Reloj).Valor;

    private static UsoMandato Usado(int adeudos, DateOnly ultimo, string? referencia = null, string? iban = null) => new(adeudos, ultimo, referencia, iban);

    [Fact]
    public void Crear_guarda_los_datos_y_quita_los_espacios_de_la_referencia()
    {
        var r = MandatoSepa.Crear(Empresa, Sujeto, new DatosMandato(" mnd 001 ", Cuenta, EsquemaMandato.B2B, TipoMandato.Unico, new DateOnly(2025, 3, 1), " firmado en oficina "), Hoy, Reloj);

        r.EsCorrecto.Should().BeTrue();
        var m = r.Valor;
        m.EmpresaId.Should().Be(Empresa);
        m.SujetoId.Should().Be(Sujeto);
        m.CuentaId.Should().Be(Cuenta);
        m.Referencia.Should().Be("mnd001");
        m.Esquema.Should().Be(EsquemaMandato.B2B);
        m.CodigoEsquema.Should().Be("B2B");
        m.Tipo.Should().Be(TipoMandato.Unico);
        m.FechaFirma.Should().Be(new DateOnly(2025, 3, 1));
        m.Notas.Should().Be("firmado en oficina");
        m.FechaBaja.Should().BeNull();
    }

    [Fact]
    public void Crear_sin_empresa_o_sin_sujeto_falla()
    {
        MandatoSepa.Crear(Guid.Empty, Sujeto, new DatosMandato("M1", Cuenta), Hoy, Reloj).Error.Codigo.Should().Be("empresa.no_seleccionada");
        MandatoSepa.Crear(Empresa, Guid.Empty, new DatosMandato("M1", Cuenta), Hoy, Reloj).Error.Codigo.Should().Be("mandato.sujeto_requerido");
    }

    [Theory]
    [InlineData("", "mandato.referencia_requerida")]
    [InlineData("   ", "mandato.referencia_requerida")]
    [InlineData("MANDATO-DE-DOMICILIACION-MUY-LARGO-X", "mandato.referencia_larga")]
    [InlineData("MANDATO_1", "mandato.referencia_caracter")]
    [InlineData("MAÑANA-1", "mandato.referencia_caracter")]
    [InlineData("/M1", "mandato.referencia_barras")]
    [InlineData("M1/", "mandato.referencia_barras")]
    [InlineData("M//1", "mandato.referencia_barras")]
    public void Referencias_no_validas(string referencia, string codigo) =>
        MandatoSepa.Crear(Empresa, Sujeto, new DatosMandato(referencia, Cuenta), Hoy, Reloj).Error.Codigo.Should().Be(codigo);

    [Theory]
    [InlineData("B12345674-001")]
    [InlineData("Mnd/2025/7")]
    [InlineData("A1?:().,'+-Z")]
    [InlineData("12345678901234567890123456789012345")]
    public void Referencias_validas_conservan_mayusculas_y_minusculas(string referencia) =>
        MandatoSepa.Crear(Empresa, Sujeto, new DatosMandato(referencia, Cuenta), Hoy, Reloj).Valor.Referencia.Should().Be(referencia);

    [Fact]
    public void Firma_posterior_a_hoy_falla()
    {
        var r = MandatoSepa.Crear(Empresa, Sujeto, new DatosMandato("M1", Cuenta, FechaFirma: Hoy.AddDays(1)), Hoy, Reloj);
        r.Error.Codigo.Should().Be("mandato.firma_futura");
    }

    [Fact]
    public void Sin_firma_queda_pendiente_de_firma()
    {
        var m = MandatoSepa.Crear(Empresa, Sujeto, new DatosMandato("M1", Cuenta), Hoy, Reloj).Valor;
        m.Estado(UsoMandato.Ninguno, Hoy, cuentaUtilizable: true).Should().Be(EstadoMandato.PendienteFirma);
        m.CaducaEl(UsoMandato.Ninguno).Should().BeNull();
    }

    [Fact]
    public void Estado_vigente_sin_cuenta_y_de_baja()
    {
        var m = Nuevo();
        m.Estado(UsoMandato.Ninguno, Hoy, cuentaUtilizable: true).Should().Be(EstadoMandato.Vigente);
        m.Estado(UsoMandato.Ninguno, Hoy, cuentaUtilizable: false).Should().Be(EstadoMandato.SinCuenta);

        m.DarDeBaja(Hoy, "Revocado por el cliente", Reloj).EsCorrecto.Should().BeTrue();
        m.Estado(UsoMandato.Ninguno, Hoy, cuentaUtilizable: true).Should().Be(EstadoMandato.Baja);
        m.MotivoBaja.Should().Be("Revocado por el cliente");

        m.Reactivar(Reloj);
        m.FechaBaja.Should().BeNull();
        m.MotivoBaja.Should().BeNull();
        m.Estado(UsoMandato.Ninguno, Hoy, cuentaUtilizable: true).Should().Be(EstadoMandato.Vigente);
    }

    [Fact]
    public void Baja_antes_de_la_firma_falla()
    {
        var m = Nuevo(firma: new DateOnly(2025, 6, 1));
        m.DarDeBaja(new DateOnly(2025, 5, 31), null, Reloj).Error.Codigo.Should().Be("mandato.baja_antes_de_firma");
        m.FechaBaja.Should().BeNull();
    }

    [Fact]
    public void Caduca_a_los_36_meses_del_ultimo_adeudo_o_de_la_firma()
    {
        var m = Nuevo(firma: new DateOnly(2022, 1, 10));
        m.CaducaEl(UsoMandato.Ninguno).Should().Be(new DateOnly(2025, 1, 10));
        m.Estado(UsoMandato.Ninguno, new DateOnly(2025, 1, 10), true).Should().Be(EstadoMandato.Vigente);
        m.Estado(UsoMandato.Ninguno, new DateOnly(2025, 1, 11), true).Should().Be(EstadoMandato.Caducado);

        var uso = Usado(3, new DateOnly(2024, 5, 5));
        m.CaducaEl(uso).Should().Be(new DateOnly(2027, 5, 5));
        m.Estado(uso, Hoy, true).Should().Be(EstadoMandato.Vigente);
    }

    [Fact]
    public void Secuencia_primero_siguientes_y_unico()
    {
        var recurrente = Nuevo();
        recurrente.SiguienteSecuencia(UsoMandato.Ninguno).Should().Be("FRST");
        recurrente.SiguienteSecuencia(Usado(1, new DateOnly(2025, 2, 1))).Should().Be("RCUR");

        var unico = Nuevo("M-UNICO", TipoMandato.Unico);
        unico.SiguienteSecuencia(UsoMandato.Ninguno).Should().Be("OOFF");
        unico.Estado(UsoMandato.Ninguno, Hoy, true).Should().Be(EstadoMandato.Vigente);
        unico.Estado(Usado(1, new DateOnly(2025, 2, 1)), Hoy, true).Should().Be(EstadoMandato.Usado);
    }

    [Fact]
    public void Presentado_no_cambia_de_esquema_ni_de_tipo_pero_si_de_referencia_y_cuenta()
    {
        var m = Nuevo();
        var uso = Usado(2, new DateOnly(2025, 6, 1), "MND-001");
        var otraCuenta = Guid.NewGuid();

        m.Actualizar(new DatosMandato("MND-001", Cuenta, EsquemaMandato.B2B), uso, Hoy, Reloj).Error.Codigo.Should().Be("mandato.ya_usado");
        m.Actualizar(new DatosMandato("MND-001", Cuenta, Tipo: TipoMandato.Unico), uso, Hoy, Reloj).Error.Codigo.Should().Be("mandato.ya_usado");

        m.Actualizar(new DatosMandato("MND-002", otraCuenta, FechaFirma: m.FechaFirma), uso, Hoy, Reloj).EsCorrecto.Should().BeTrue();
        m.Referencia.Should().Be("MND-002");
        m.CuentaId.Should().Be(otraCuenta);
    }

    [Fact]
    public void Sin_presentar_puede_cambiar_de_esquema_y_tipo()
    {
        var m = Nuevo();
        m.Actualizar(new DatosMandato("MND-001", Cuenta, EsquemaMandato.B2B, TipoMandato.Unico, m.FechaFirma), UsoMandato.Ninguno, Hoy, Reloj).EsCorrecto.Should().BeTrue();
        m.Esquema.Should().Be(EsquemaMandato.B2B);
        m.Tipo.Should().Be(TipoMandato.Unico);
    }

    [Fact]
    public void Una_referencia_antigua_que_no_cambia_no_se_vuelve_a_validar()
    {
        var m = Nuevo("MND-001");
        // Simula una referencia traída de la ficha antigua con un carácter que hoy no se admite.
        typeof(MandatoSepa).GetProperty(nameof(MandatoSepa.Referencia))!.SetValue(m, "MND_ANTIGUO");

        m.Actualizar(new DatosMandato("MND_ANTIGUO", Cuenta, FechaFirma: m.FechaFirma, Notas: "Revisado"), UsoMandato.Ninguno, Hoy, Reloj).EsCorrecto.Should().BeTrue();
        m.Notas.Should().Be("Revisado");
        m.Actualizar(new DatosMandato("MND_NUEVO", Cuenta, FechaFirma: m.FechaFirma), UsoMandato.Ninguno, Hoy, Reloj).Error.Codigo.Should().Be("mandato.referencia_caracter");
    }
}

/// <summary>Vista del mandato: modificación del mandato frente al último adeudo y elección del mandato de un adeudo.</summary>
public class MandatoSepaDtoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Hoy = new(2026, 1, 1);
    private static readonly Guid Grupo = Guid.NewGuid();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Sujeto = Guid.NewGuid();

    private const string IbanCaixa = "ES9121000418450200051332";
    private const string IbanCaixaOtra = "ES7921000813610123456789";
    private const string IbanSabadell = "ES2000810200280001234567";

    private static CuentaBancariaSujeto CuentaCon(string iban, bool cobros = true, bool activa = true) =>
        CuentaBancariaSujeto.Crear(Grupo, Sujeto, new DatosCuenta(iban, PredeterminadaCobros: cobros, Activa: activa, Titular: "Titular SL"), Reloj).Valor;

    private static MandatoSepa MandatoEn(CuentaBancariaSujeto cuenta, string referencia = "MND-001", EsquemaMandato esquema = EsquemaMandato.Core, DateOnly? firma = null, TipoMandato tipo = TipoMandato.Recurrente) =>
        MandatoSepa.Crear(Empresa, Sujeto, new DatosMandato(referencia, cuenta.Id, esquema, tipo, firma ?? new DateOnly(2025, 1, 10)), Hoy, Reloj).Valor;

    [Fact]
    public void Los_ibanes_de_prueba_son_validos()
    {
        CuentaIban.EsValido(IbanCaixa).Should().BeTrue();
        CuentaIban.EsValido(IbanCaixaOtra).Should().BeTrue();
        CuentaIban.EsValido(IbanSabadell).Should().BeTrue();
    }

    [Fact]
    public void Nuevo_sin_usar_va_como_primero_sin_modificacion()
    {
        var cuenta = CuentaCon(IbanCaixa);
        var dto = MandatoSepaDto.Desde(MandatoEn(cuenta), cuenta, UsoMandato.Ninguno, Hoy);

        dto.Estado.Should().Be(EstadoMandato.Vigente);
        dto.Aviso.Should().BeNull();
        dto.SiguienteSecuencia.Should().Be("FRST");
        dto.Modificacion.Should().BeNull();
        dto.Presentado.Should().BeFalse();
        dto.IbanFormateado.Should().Be("ES91 2100 0418 4502 0005 1332");
        dto.Titular.Should().Be("Titular SL");
        dto.CuentaPredeterminada.Should().BeTrue();
        dto.CaducaEl.Should().Be(new DateOnly(2028, 1, 10));
    }

    [Fact]
    public void Cambio_de_referencia_ya_presentada_lleva_la_referencia_original()
    {
        var cuenta = CuentaCon(IbanCaixa);
        var dto = MandatoSepaDto.Desde(MandatoEn(cuenta, "MND-002"), cuenta, new UsoMandato(4, new DateOnly(2025, 11, 5), "MND-001", IbanCaixa), Hoy);

        dto.SiguienteSecuencia.Should().Be("RCUR");
        dto.Modificacion.Should().Be(new ModificacionMandato("MND-001", null, false));
    }

    [Fact]
    public void Cambio_de_cuenta_en_el_mismo_banco_lleva_la_cuenta_original()
    {
        var cuenta = CuentaCon(IbanCaixaOtra);
        var dto = MandatoSepaDto.Desde(MandatoEn(cuenta), cuenta, new UsoMandato(4, new DateOnly(2025, 11, 5), "MND-001", IbanCaixa), Hoy);

        dto.SiguienteSecuencia.Should().Be("RCUR");
        dto.Modificacion.Should().Be(new ModificacionMandato(null, IbanCaixa, false));
    }

    [Fact]
    public void Cambio_a_otro_banco_va_como_primero_con_SMNDA()
    {
        var cuenta = CuentaCon(IbanSabadell);
        var dto = MandatoSepaDto.Desde(MandatoEn(cuenta), cuenta, new UsoMandato(4, new DateOnly(2025, 11, 5), "MND-001", IbanCaixa), Hoy);

        dto.SiguienteSecuencia.Should().Be("FRST");
        dto.Modificacion.Should().Be(new ModificacionMandato(null, null, true));
    }

    [Fact]
    public void Aviso_explica_por_que_no_se_puede_usar()
    {
        var baja = CuentaCon(IbanCaixa, cobros: false, activa: false);
        MandatoSepaDto.Desde(MandatoEn(baja), baja, UsoMandato.Ninguno, Hoy).Aviso.Should().Contain("está de baja");

        var sinCuenta = MandatoSepaDto.Desde(MandatoEn(CuentaCon(IbanCaixa)), null, UsoMandato.Ninguno, Hoy);
        sinCuenta.Estado.Should().Be(EstadoMandato.SinCuenta);
        sinCuenta.Aviso.Should().Contain("no tiene cuenta");

        var cuenta = CuentaCon(IbanCaixa);
        var viejo = MandatoSepaDto.Desde(MandatoEn(cuenta, firma: new DateOnly(2020, 1, 1)), cuenta, new UsoMandato(9, new DateOnly(2021, 6, 1), "MND-001", IbanCaixa), Hoy);
        viejo.Estado.Should().Be(EstadoMandato.Caducado);
        viejo.Aviso.Should().Contain("caducó el 01/06/2024");
    }

    [Fact]
    public void Elegir_prefiere_el_vigente_de_la_cuenta_predeterminada()
    {
        var principal = CuentaCon(IbanCaixa);
        var otra = CuentaCon(IbanSabadell, cobros: false);
        var reciente = MandatoSepaDto.Desde(MandatoEn(otra, "MND-OTRA", firma: new DateOnly(2025, 12, 1)), otra, UsoMandato.Ninguno, Hoy);
        var predeterminado = MandatoSepaDto.Desde(MandatoEn(principal, "MND-PRINCIPAL", firma: new DateOnly(2024, 1, 1)), principal, UsoMandato.Ninguno, Hoy);

        var r = MandatosSepa.Elegir([reciente, predeterminado], Hoy);
        r.Mandato!.Referencia.Should().Be("MND-PRINCIPAL");
        r.Motivo.Should().BeNull();
    }

    [Fact]
    public void Elegir_por_esquema_explica_si_solo_hay_del_otro()
    {
        var cuenta = CuentaCon(IbanCaixa);
        var core = MandatoSepaDto.Desde(MandatoEn(cuenta), cuenta, UsoMandato.Ninguno, Hoy);

        MandatosSepa.Elegir([core], Hoy, EsquemaMandato.Core).Mandato.Should().Be(core);
        var b2b = MandatosSepa.Elegir([core], Hoy, EsquemaMandato.B2B);
        b2b.Mandato.Should().BeNull();
        b2b.Motivo.Should().Contain("es CORE").And.Contain("no en una B2B");
    }

    [Fact]
    public void Elegir_sin_mandatos_o_sin_ninguno_vigente_dice_por_que()
    {
        MandatosSepa.Elegir([], Hoy).Motivo.Should().Contain("no tiene mandato SEPA");

        var cuenta = CuentaCon(IbanCaixa);
        var sinFirma = MandatoSepaDto.Desde(MandatoSepa.Crear(Empresa, Sujeto, new DatosMandato("MND-SF", cuenta.Id), Hoy, Reloj).Valor, cuenta, UsoMandato.Ninguno, Hoy);
        var r = MandatosSepa.Elegir([sinFirma], Hoy);
        r.Mandato.Should().BeNull();
        r.Motivo.Should().Contain("pendiente de firma");
    }

    [Fact]
    public void Elegir_para_un_cargo_posterior_a_la_caducidad()
    {
        var cuenta = CuentaCon(IbanCaixa);
        var dto = MandatoSepaDto.Desde(MandatoEn(cuenta, firma: new DateOnly(2023, 3, 1)), cuenta, UsoMandato.Ninguno, Hoy);
        MandatosSepa.Elegir([dto], new DateOnly(2026, 3, 1)).Mandato.Should().NotBeNull();
        MandatosSepa.Elegir([dto], new DateOnly(2026, 3, 2)).Motivo.Should().Contain("caducó");
    }

    [Fact]
    public void La_ficha_muestra_el_activo_de_la_cuenta_de_cobros()
    {
        var principal = CuentaCon(IbanCaixa);
        var otra = CuentaCon(IbanSabadell, cobros: false);
        var dePrincipal = MandatoEn(principal, "MND-P", firma: new DateOnly(2024, 1, 1));
        var deOtra = MandatoEn(otra, "MND-O", firma: new DateOnly(2025, 1, 1));
        var deBaja = MandatoEn(principal, "MND-B", firma: new DateOnly(2025, 6, 1));
        deBaja.DarDeBaja(Hoy, null, Reloj);

        MandatosSepa.DeLaFicha([deOtra, dePrincipal, deBaja], principal.Id).Should().BeSameAs(dePrincipal);
        MandatosSepa.DeLaFicha([deOtra, dePrincipal, deBaja], null).Should().BeSameAs(deOtra);
        MandatosSepa.DeLaFicha([deBaja], principal.Id).Should().BeNull();
    }
}
