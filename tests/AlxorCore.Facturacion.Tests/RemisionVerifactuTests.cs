using System.Globalization;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Xml.Linq;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>La remisión de los registros a la AEAT: la cola y sus esperas, el mensaje y su respuesta, el certificado y la corrección de lo rechazado.</summary>
public class RemisionVerifactuTests
{
    private static readonly DateTimeOffset Ahora = new(2026, 2, 1, 9, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Hoy = new(2026, 2, 1);
    private static readonly IdFactura Factura = new("B44531218", "FA2026/000007", new DateOnly(2026, 2, 1));

    private static AltaRegistro Alta(params DetalleDesglose[] desglose)
    {
        var partes = desglose.Length > 0 ? desglose : [new DetalleDesglose("01", "01", "S1", 100m, 21m, 21m)];
        return new AltaRegistro(Factura, "Frutas del Turia SL", "F1", "Naranjas", partes, partes.Sum(d => (d.Cuota ?? 0m) + (d.CuotaRecargo ?? 0m)), partes.Sum(d => d.Base + (d.Cuota ?? 0m) + (d.CuotaRecargo ?? 0m)))
        {
            Destinatario = new DestinatarioRegistro("Cliente SL", "B12345674"),
        };
    }

    private static RegistroFacturacion Registro(DestinoRegistro? destino = null) => RegistroFacturacion.DeAlta(Guid.NewGuid(), Guid.NewGuid(), Alta(), null, Ahora, destino ?? Registros.Remite);

    [Fact]
    public void Solo_se_remite_lo_que_se_expide_en_la_modalidad_VERIFACTU()
    {
        (Registro().Estado, Registro().Entorno).Should().Be((EstadoRemision.Pendiente, EntornoAeat.Produccion));
        foreach (var modalidad in new[] { ModalidadFacturacion.NoVerifactu, ModalidadFacturacion.Sii })
        {
            (Registro(new(modalidad)).Estado, Registro(new(modalidad)).Entorno).Should().Be((EstadoRemision.NoRemitido, null));
        }
    }

    [Fact]
    public void Un_registro_espera_se_envia_y_queda_con_su_respuesta()
    {
        var r = Registro();
        var envio = new EnvioVerifactu(r.EmpresaId, EntornoAeat.Produccion, [r], incidencia: true, Ahora);
        r.Enviar(envio);
        (r.Estado, r.EnvioId, r.Intentos, r.SinRespuesta, r.Consta).Should().Be((EstadoRemision.EnCurso, envio.Id, 1, true, false));
        r.VolverALaCola();
        r.Enviar(envio);
        r.Intentos.Should().Be(2);

        r.DarPorRevisado("Ana", Ahora).Error.Codigo.Should().Be("verifactu.no_revisable");
        r.Contestar(EstadoRemision.AceptadoConErrores, 2001, new string('x', 5_000), Ahora);
        (r.Consta, r.RequiereAtencion, r.DescripcionError!.Length).Should().Be((true, true, EnvioVerifactu.LongitudMaximaMensaje));
        r.DarPorRevisado("Ana", Ahora).EsFallo.Should().BeFalse();
        (r.RequiereAtencion, r.RevisadoPor).Should().Be((false, "Ana"));

        r.Contestar(EstadoRemision.Rechazado, 1100, "Mal", Ahora);
        (r.Consta, r.RequiereAtencion).Should().Be((false, true), "lo rechazado requiere otro registro, aunque se hubiera revisado");

        envio.Contestado(0, 0, 1, "A-1", null, "<x/>", Ahora);
        envio.Estado.Should().Be(EstadoEnvio.Incorrecto);
        (envio.Registros, envio.PrimerOrden, envio.UltimoOrden, envio.Incidencia).Should().Be((1, 1, 1, true));
    }

    [Theory]
    [InlineData(3, 0, 0, EstadoEnvio.Correcto)]
    [InlineData(2, 1, 0, EstadoEnvio.ParcialmenteCorrecto)]
    [InlineData(2, 0, 1, EstadoEnvio.ParcialmenteCorrecto)]
    [InlineData(0, 0, 3, EstadoEnvio.Incorrecto)]
    public void El_estado_del_envio_sale_del_de_sus_registros(int aceptados, int conErrores, int rechazados, EstadoEnvio esperado)
    {
        var envio = new EnvioVerifactu(Guid.NewGuid(), EntornoAeat.Produccion, [Registro()], incidencia: false, Ahora);
        envio.Contestado(aceptados, conErrores, rechazados, null, null, string.Empty, Ahora);
        envio.Estado.Should().Be(esperado);
    }

    [Fact]
    public void Sin_conexion_cada_intento_espera_el_doble_sin_pasar_de_una_hora()
    {
        var c = new ConfiguracionVerifactu(Guid.NewGuid());
        var esperas = new List<double>();
        for (var i = 0; i < 9; i++)
        {
            c.NoContestado("Sin conexión.", Ahora.AddMinutes(i));
            esperas.Add((c.ProximoEnvio!.Value - Ahora.AddMinutes(i)).TotalMinutes);
        }

        esperas.Should().Equal(1, 2, 4, 8, 16, 32, 60, 60, 60);
        (c.Fallos, c.IncidenciaDesde, c.Incidencia).Should().Be((9, Ahora, "Sin conexión."));

        c.Contestado(75, completaOtro: false, conEfectos: false, Ahora, Hoy);
        (c.Fallos, c.IncidenciaDesde, c.Incidencia, c.ProximoEnvio, c.EnProduccionDesde).Should().Be((0, null, null, Ahora.AddSeconds(75), null));
        c.Contestado(75, completaOtro: true, conEfectos: true, Ahora, Hoy);
        (c.ProximoEnvio, c.EnProduccionDesde).Should().Be((Ahora, Hoy), "con otros mil por enviar no se espera");
    }

    [Fact]
    public void Un_envio_devuelto_por_el_formato_se_divide_por_la_mitad()
    {
        var c = new ConfiguracionVerifactu(Guid.NewGuid());
        c.RegistrosPorEnvio.Should().Be(1_000);
        var pasos = new[] { 7, 3, 1 }.Select(llevaba =>
        {
            c.Dividir(llevaba, Ahora);
            return c.RegistrosPorEnvio;
        });
        pasos.Should().Equal(3, 1, 1_000);
    }

    [Fact]
    public void De_produccion_no_se_vuelve_a_pruebas_y_el_fin_se_comunica_a_31_de_diciembre()
    {
        var c = new ConfiguracionVerifactu(Guid.NewGuid());
        c.Entorno.Should().Be(EntornoAeat.Pruebas);
        c.Configurar(EntornoAeat.Pruebas, null, null, termina: true, null, Hoy).Error.Codigo.Should().Be("verifactu.fin_en_pruebas");
        c.Configurar(EntornoAeat.Produccion, null, "Gestoría Ruiz", false, null, Hoy).Error.Codigo.Should().Be("verifactu.representante");

        c.Configurar(EntornoAeat.Produccion, null, null, false, null, Hoy).EsFallo.Should().BeFalse();
        c.Configurar(EntornoAeat.Pruebas, null, null, false, null, Hoy).EsFallo.Should().BeFalse("aún no ha remitido nada con efectos");
        c.Configurar(EntornoAeat.Produccion, null, null, false, null, Hoy);
        c.Contestado(60, false, conEfectos: true, Ahora, Hoy);
        c.Configurar(EntornoAeat.Pruebas, null, null, false, null, Hoy).Error.Codigo.Should().Be("verifactu.produccion");

        c.Configurar(EntornoAeat.Produccion, null, null, termina: true, null, Hoy);
        c.FinRemision.Should().Be(new DateOnly(2026, 12, 31));
        c.Configurar(EntornoAeat.Produccion, null, null, termina: false, null, Hoy);
        c.FinRemision.Should().BeNull("hasta ese día se puede cambiar de idea");
        c.Configurar(EntornoAeat.Produccion, null, null, termina: true, null, Hoy);
        c.Configurar(EntornoAeat.Produccion, null, null, termina: true, null, new DateOnly(2027, 1, 10));
        c.FinRemision.Should().Be(new DateOnly(2026, 12, 31), "el comunicado no se mueve al año siguiente");
        c.Configurar(EntornoAeat.Produccion, null, null, termina: false, null, new DateOnly(2027, 1, 10)).Error.Codigo.Should().Be("verifactu.fin_pasado");
    }

    [Fact]
    public void La_caducidad_del_certificado_se_avisa_a_30_a_7_y_a_0_dias()
    {
        var c = new ConfiguracionVerifactu(Guid.NewGuid());
        c.AvisarDeCaducidad(Ahora).Should().BeFalse("no hay certificado");
        var quien = Guid.NewGuid();
        c.PonerCertificado(new CertificadoVerifactu([1], "Ana", null, "CA", Ahora.AddYears(-1), Ahora.AddDays(40), false, "AA", Ahora), quien);
        c.PonerCertificado(c.Certificado, Guid.NewGuid());
        c.ResponsableId.Should().Be(quien, "lo es quien lo cargó primero");

        new[] { 0, 11, 12, 34, 35, 40, 41 }.Where(d => c.AvisarDeCaducidad(Ahora.AddDays(d))).Should().Equal(11, 34, 40);
    }

    [Fact]
    public void El_mensaje_lleva_la_cabecera_y_los_registros_como_se_guardaron()
    {
        var xml = Alta().Xml();
        var texto = XmlEnvio.Escribir(new CabeceraEnvio("Frutas <del> Turia & Cía, S.L.", "B44531218", "Gestoría Ruiz", "12345678Z", new DateOnly(2026, 12, 31), Incidencia: true), [xml, xml]);
        texto.Should().StartWith("<?xml version=\"1.0\" encoding=\"UTF-8\"?>").And.Contain(xml);

        XNamespace sf = XmlRegistro.Informacion, lr = XmlEnvio.Suministro;
        var cuerpo = XDocument.Parse(texto).Descendants(lr + "RegFactuSistemaFacturacion").Single();
        cuerpo.Elements(lr + "RegistroFactura").Should().HaveCount(2).And.OnlyContain(r => r.Element(sf + "RegistroAlta") != null);
        var cabecera = cuerpo.Element(lr + "Cabecera")!;
        cabecera.Elements().Select(e => e.Name.LocalName).Should().Equal("ObligadoEmision", "Representante", "RemisionVoluntaria");
        cabecera.Descendants().Where(e => !e.HasElements).Select(e => e.Value).Should().Equal("Frutas del Turia & Cía, S.L.", "B44531218", "Gestoría Ruiz", "12345678Z", "31-12-2026", "S");

        XDocument.Parse(XmlEnvio.Escribir(new CabeceraEnvio("Frutas", "B44531218"), [xml])).Descendants(sf + "RemisionVoluntaria").Should().BeEmpty();
    }

    private static string Sobre(string cuerpo) => $"""
        <?xml version="1.0" encoding="UTF-8"?><env:Envelope xmlns:env="http://schemas.xmlsoap.org/soap/envelope/"><env:Header/><env:Body>{cuerpo}</env:Body></env:Envelope>
        """;

    [Fact]
    public void La_respuesta_se_lee_registro_a_registro()
    {
        var (respuesta, fallo) = XmlEnvio.Leer(Sobre($"""
            <r:RespuestaRegFactuSistemaFacturacion xmlns:r="{XmlEnvio.Respuesta}" xmlns:f="{XmlRegistro.Informacion}">
              <r:CSV>A-ABC</r:CSV>
              <r:DatosPresentacion><f:NIFPresentador>B44531218</f:NIFPresentador><f:TimestampPresentacion>2026-02-01T10:00:05+01:00</f:TimestampPresentacion></r:DatosPresentacion>
              <r:TiempoEsperaEnvio>90</r:TiempoEsperaEnvio><r:EstadoEnvio>ParcialmenteCorrecto</r:EstadoEnvio>
              <r:RespuestaLinea><r:IDFactura><f:NumSerieFactura>FA1</f:NumSerieFactura></r:IDFactura><r:Operacion><f:TipoOperacion>Alta</f:TipoOperacion></r:Operacion><r:RefExterna>r1</r:RefExterna><r:EstadoRegistro>Correcto</r:EstadoRegistro></r:RespuestaLinea>
              <r:RespuestaLinea><r:IDFactura><f:NumSerieFactura>FA2</f:NumSerieFactura></r:IDFactura><r:Operacion><f:TipoOperacion>Anulacion</f:TipoOperacion></r:Operacion><r:EstadoRegistro>AceptadoConErrores</r:EstadoRegistro><r:CodigoErrorRegistro>2004</r:CodigoErrorRegistro><r:DescripcionErrorRegistro>Fecha</r:DescripcionErrorRegistro></r:RespuestaLinea>
              <r:RespuestaLinea><r:IDFactura><f:NumSerieFactura>FA3</f:NumSerieFactura></r:IDFactura><r:Operacion><f:TipoOperacion>Alta</f:TipoOperacion></r:Operacion><r:EstadoRegistro>Incorrecto</r:EstadoRegistro><r:CodigoErrorRegistro>3000</r:CodigoErrorRegistro>
                <r:RegistroDuplicado><f:IdPeticionRegistroDuplicado>1</f:IdPeticionRegistroDuplicado><f:EstadoRegistroDuplicado>Correcta</f:EstadoRegistroDuplicado></r:RegistroDuplicado></r:RespuestaLinea>
            </r:RespuestaRegFactuSistemaFacturacion>
            """));

        fallo.Should().BeNull();
        (respuesta!.Csv, respuesta.Espera, respuesta.PresentadoEn).Should().Be(("A-ABC", 90, new DateTimeOffset(2026, 2, 1, 9, 0, 5, TimeSpan.Zero)));
        respuesta.Registros.Should().BeEquivalentTo(
            [
                new RespuestaRegistro("r1", "FA1", false, EstadoRemision.Aceptado, null, null, null),
                new RespuestaRegistro(null, "FA2", true, EstadoRemision.AceptadoConErrores, 2004, "Fecha", null),
                new RespuestaRegistro(null, "FA3", false, EstadoRemision.Rechazado, 3000, null, new RegistroYaPresentado("Correcta", null, null)),
            ], o => o.WithStrictOrdering());
    }

    [Fact]
    public void Un_envio_devuelto_dice_si_el_fallo_es_del_servicio_o_del_mensaje()
    {
        static FalloEnvio? Fallo(string de, string mensaje) => XmlEnvio.Leer(Sobre($"<env:Fault><faultcode>env:{de}</faultcode><faultstring>{mensaje}</faultstring></env:Fault>")).Fallo;

        var formato = Fallo("Client", "Codigo[4102].El XML no cumple el esquema.")!;
        (formato.DelServicio, formato.Codigo, formato.Mensaje, formato.DeFormato).Should().Be((false, 4102, "El XML no cumple el esquema.", true));
        Fallo("Client", "Codigo[4112].El titular del certificado no puede.")!.DeFormato.Should().BeFalse();
        var suyo = Fallo("Server", "Error interno")!;
        (suyo.DelServicio, suyo.Codigo, suyo.DeFormato).Should().Be((true, null, false));

        foreach (var otraCosa in new[] { null, "", "<html><body>Mantenimiento</body>", Sobre("<x/>"), "<!DOCTYPE a [<!ENTITY b \"c\">]><a>&b;</a>" })
        {
            XmlEnvio.Leer(otraCosa).Should().Be(((RespuestaEnvio?)null, (FalloEnvio?)null));
        }
    }

    [Fact]
    public void Corregir_cambia_la_descripcion_el_destinatario_y_las_claves_sin_tocar_lo_cobrado()
    {
        var alta = Alta(new DetalleDesglose("01", "01", "S1", 100m, 21m, 21m), new DetalleDesglose("01", "01", "E1", 50m), new DetalleDesglose("01", "01", "N1", 30m));
        CorreccionDeRegistro.Aplicar(alta, new CorreccionRegistro()).Valor.Should().BeEquivalentTo(alta);

        var otra = CorreccionDeRegistro.Aplicar(alta, new CorreccionRegistro("Fruta", "Cliente Nuevo SL", NoCensado: true, [new(0, "11", "S1"), new(1, "01", "N1")])).Valor;
        (otra.Descripcion, otra.Destinatario).Should().Be(("Fruta", new DestinatarioRegistro("Cliente Nuevo SL", null, "ES", "07", "B12345674")));
        otra.Desglose.Should().Equal(new DetalleDesglose("01", "11", "S1", 100m, 21m, 21m), new DetalleDesglose("01", "01", "N1", 80m));
        (otra.CuotaTotal, otra.ImporteTotal).Should().Be((alta.CuotaTotal, alta.ImporteTotal));
        XmlRegistro.Comprobar((otra with { Subsanacion = true, RechazoPrevio = AltaRegistro.NoConsta }).Xml()).Should().BeNull();

        CorreccionDeRegistro.Aplicar(otra, new CorreccionRegistro(NoCensado: false)).Valor.Destinatario.Should().Be(new DestinatarioRegistro("Cliente Nuevo SL", "B12345674"));
        string Codigo(int parte, string regimen, string calificacion) => CorreccionDeRegistro.Aplicar(alta, new CorreccionRegistro(Claves: [new(parte, regimen, calificacion)])).Error.Codigo;
        Codigo(0, "01", "E1").Should().Be("verifactu.requiere_rectificativa");
        Codigo(0, "01", "S2").Should().Be("verifactu.requiere_rectificativa");
        Codigo(3, "01", "S1").Should().Be("verifactu.parte");
        Codigo(1, "77", "E1").Should().Be("verifactu.clave");
        Codigo(1, "01", "E9").Should().Be("verifactu.clave");
    }

    private static byte[] Pfx(string titular, bool conClave = true, int dias = 100, bool sello = false)
    {
        using var clave = RSA.Create(2048);
        var peticion = new CertificateRequest(titular, clave, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        if (sello)
        {
            // qcStatements con id-etsi-qcs-QcType = id-etsi-qct-eseal.
            peticion.CertificateExtensions.Add(new X509Extension("1.3.6.1.5.5.7.1.3", [0x30, 0x15, 0x30, 0x13, 0x06, 0x06, 0x04, 0x00, 0x8E, 0x46, 0x01, 0x06, 0x30, 0x09, 0x06, 0x07, 0x04, 0x00, 0x8E, 0x46, 0x01, 0x06, 0x02], false));
        }

        using var c = peticion.CreateSelfSigned(Ahora.AddDays(-200), Ahora.AddDays(dias));
        return conClave ? c.Export(X509ContentType.Pfx, "clave") : new X509Certificate2Collection(new X509Certificate2(c.RawData)).Export(X509ContentType.Pfx, "clave")!;
    }

    [Theory]
    [InlineData("CN=RUIZ GIL ANA - 12345678Z, G=ANA, SN=RUIZ GIL, SERIALNUMBER=IDCES-12345678Z", false, "12345678Z", false)]
    [InlineData("CN=12345678Z ANA RUIZ (R: B12345674), G=ANA, SERIALNUMBER=IDCES-12345678Z, O=FRUTAS SL, OID.2.5.4.97=VATES-B12345674", false, "B12345674", false)]
    [InlineData("CN=SELLO DE FRUTAS SL, O=FRUTAS SL, OID.2.5.4.97=VATES-B12345674", false, "B12345674", true)]
    [InlineData("CN=SELLO DE FRUTAS SL, SERIALNUMBER=B12345674", true, "B12345674", true)]
    [InlineData("CN=Sin identificar", false, null, false)]
    public void El_certificado_dice_de_quien_es(string titular, bool sello, string? nif, bool deSello)
    {
        var c = CertificadoCargado.Leer(Pfx(titular, sello: sello), "clave", Ahora).Valor;
        (c.Nif, c.DeSello, c.Hasta).Should().Be((nif, deSello, Ahora.AddDays(100)));
        c.Titular.Should().Be(titular[3..].Split(", ")[0]);

        using var guardado = new X509Certificate2(c.Contenido, (string?)null, CertificadoCargado.Almacen);
        (guardado.HasPrivateKey, guardado.Thumbprint).Should().Be((true, c.Huella));
    }

    [Fact]
    public void Un_certificado_sin_clave_privada_caducado_o_con_otra_contrasena_no_vale()
    {
        CertificadoCargado.Leer(Pfx("CN=X"), "otra", Ahora).Error.Codigo.Should().Be("verifactu.certificado_ilegible");
        CertificadoCargado.Leer([1, 2, 3], "clave", Ahora).Error.Codigo.Should().Be("verifactu.certificado_ilegible");
        CertificadoCargado.Leer(Pfx("CN=X", conClave: false), "clave", Ahora).Error.Codigo.Should().Be("verifactu.certificado_sin_clave");
        CertificadoCargado.Leer(Pfx("CN=X", dias: -1), "clave", Ahora).Error.Codigo.Should().Be("verifactu.certificado_caducado");
        CertificadoCargado.Leer(Pfx("CN=X"), "clave", Ahora.AddDays(-300)).Error.Codigo.Should().Be("verifactu.certificado_futuro");
    }

    [Fact]
    public void La_generacion_de_un_registro_se_escribe_con_el_huso_de_la_empresa()
    {
        var r = RegistroFacturacion.DeAlta(Guid.NewGuid(), Guid.NewGuid(), Alta(), null, new DateTimeOffset(2026, 7, 1, 1, 30, 0, TimeSpan.FromHours(2)), Registros.Remite);
        r.Generacion.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture).Should().Be("2026-07-01T01:30:00+02:00");
        r.HuellaCorrecta.Should().BeTrue();
    }
}
