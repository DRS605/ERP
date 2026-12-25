using AlxorCore.Catalogo.Dominio;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;
using RegimenEmpresa = AlxorCore.Organizacion.Dominio.RegimenIva;

namespace AlxorCore.Facturacion.Tests;

/// <summary>El registro de facturación de cada factura en el formato de la AEAT.</summary>
public class RegistroFacturacionTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Fecha = new(2026, 1, 15);
    private static readonly DateOnly Hoy = new(2026, 2, 1);

    private static ClienteFacturado Cliente(string? nif = "B12345674", string pais = "ES", string cp = "28001", string nombre = "Cliente SL") =>
        new(Guid.NewGuid(), nombre, nif, "Calle 1", cp, "Madrid", "Madrid", pais);

    private static Factura Emitir(ClienteFacturado cliente, params NuevaLinea[] lineas) => Factura.Emitir(Guid.NewGuid(), new NumeroFactura("FA", 2026, 7), Fecha, Fecha, cliente, lineas, 0m, Reloj).Valor;

    private static NuevaLinea Linea(string codigo = "IVA21", decimal tipo = 21m, decimal precio = 100m, bool servicio = false, decimal recargo = 0m) =>
        new("Naranjas", 1m, precio, codigo, tipo, PorcentajeRecargo: recargo) { Servicio = servicio };

    /// <summary>Que cumpla el esquema de la AEAT, que se pueda volver a leer igual y que no tenga ningún motivo de rechazo.</summary>
    private static void EsValido(AltaRegistro alta)
    {
        var xml = alta.Xml(new UltimoRegistro(3, new IdFactura("B44531218", "FA2026/000006", Fecha), new string('A', 64), Reloj.AhoraUtc));
        XmlRegistro.Comprobar(xml).Should().BeNull();
        XmlRegistro.LeerAlta(xml).Should().BeEquivalentTo(alta, o => o.Excluding(a => a.Referencia));
        ReglasRegistro.Comprobar(alta, Hoy).Should().BeNull();
    }

    [Fact]
    public void La_factura_normal_lleva_su_destinatario_y_el_desglose_por_tipo()
    {
        var alta = Emitir(Cliente(), Linea(), Linea(precio: 50m), Linea("IVA10", 10m, 200m)).Contenido();

        (alta.TipoFactura, alta.CuotaTotal, alta.ImporteTotal).Should().Be(("F1", 51.50m, 401.50m));
        alta.Destinatario.Should().Be(new DestinatarioRegistro("Cliente SL", "B12345674"));
        alta.Desglose.Should().BeEquivalentTo(new[]
        {
            new DetalleDesglose("01", "01", "S1", 150m, 21m, 31.50m),
            new DetalleDesglose("01", "01", "S1", 200m, 10m, 20m),
        });
        alta.Descripcion.Should().Be("Naranjas");
        alta.FechaOperacion.Should().BeNull();
        EsValido(alta);
    }

    [Fact]
    public void El_recargo_de_equivalencia_va_con_su_tipo()
    {
        var alta = Emitir(Cliente(), Linea(recargo: 5.2m)).Contenido();

        alta.Desglose.Should().Equal(new DetalleDesglose("01", "01", "S1", 100m, 21m, 21m, 5.2m, 5.20m));
        (alta.CuotaTotal, alta.ImporteTotal).Should().Be((26.20m, 126.20m));
        EsValido(alta);
    }

    [Theory]
    [InlineData(ClaseIva.Exento, false, "01", "E1")]
    [InlineData(ClaseIva.NoSujeto, false, "01", "N1")]
    [InlineData(ClaseIva.InversionSujetoPasivo, false, "01", "S2")]
    [InlineData(ClaseIva.Exportacion, false, "02", "E2")]
    [InlineData(ClaseIva.Exportacion, true, "01", "N2")]
    [InlineData(ClaseIva.OroInversion, false, "04", "E6")]
    [InlineData(ClaseIva.VentanillaUnicaOSS, false, "17", "N2")]
    public void Cada_clase_de_IVA_se_declara_con_su_clave_y_su_calificacion(ClaseIva clase, bool servicio, string regimen, string calificacion)
    {
        var alta = Emitir(Cliente(), Linea("X", 0m, servicio: servicio)).Contenido(null, Registros.Iva("X", 0m, clase));

        var d = alta.Desglose.Should().ContainSingle().Subject;
        (d.ClaveRegimen, d.Calificacion, d.Base).Should().Be((regimen, calificacion, 100m));
        (alta.CuotaTotal, alta.ImporteTotal).Should().Be((0m, 100m));
        if (clase == ClaseIva.InversionSujetoPasivo)
        {
            (d.Tipo, d.Cuota).Should().Be((0m, 0m));
        }
        else
        {
            (d.Tipo, d.Cuota).Should().Be(((decimal?)null, (decimal?)null), "lo exento y lo no sujeto no llevan tipo ni cuota");
        }

        EsValido(alta);
    }

    [Theory]
    [InlineData(ClaseIva.BienesUsados, "03")]
    [InlineData(ClaseIva.AgenciasViajes, "05")]
    public void En_los_regimenes_del_margen_la_base_va_a_cero_y_el_total_es_el_de_la_factura(ClaseIva clase, string regimen)
    {
        var alta = Emitir(Cliente(), Linea("X", 0m)).Contenido(null, Registros.Iva("X", 0m, clase));

        alta.Desglose.Should().Equal(new DetalleDesglose("01", regimen, "S1", 0m, 0m, 0m));
        alta.ImporteTotal.Should().Be(100m);
        EsValido(alta);
    }

    [Fact]
    public void Una_entrega_a_otro_Estado_va_exenta_con_el_NIF_IVA_y_un_servicio_no_esta_sujeto()
    {
        var aleman = Cliente("DE136695976", "DE", "10115", "Obst GmbH");
        var tipo = Registros.Iva("INTRA", 0m, ClaseIva.Intracomunitario);

        var entrega = Emitir(aleman, Linea("INTRA", 0m)).Contenido(null, tipo);
        entrega.Destinatario.Should().Be(new DestinatarioRegistro("Obst GmbH", null, "DE", "02", "DE136695976"));
        entrega.Desglose.Single().Calificacion.Should().Be("E5");
        EsValido(entrega);

        var servicio = Emitir(aleman, Linea("INTRA", 0m, servicio: true)).Contenido(null, tipo);
        servicio.Desglose.Single().Should().Be(new DetalleDesglose("01", "01", "N2", 100m));
        EsValido(servicio);

        var sinNifIva = Emitir(Cliente("123456789", "US", "10001", "Fruit Inc"), Linea("INTRA", 0m)).Contenido(null, tipo);
        sinNifIva.Destinatario!.TipoId.Should().Be("04");
        ReglasRegistro.Comprobar(sinNifIva, Hoy)!.Codigo.Should().Be("verifactu.nif_iva");
    }

    [Fact]
    public void Un_servicio_a_Canarias_va_con_la_clave_08_y_una_empresa_canaria_declara_IGIC()
    {
        var canario = Cliente(cp: "35001");
        var exportacion = Registros.Iva("EXPORT", 0m, ClaseIva.Exportacion);
        Emitir(canario, Linea("EXPORT", 0m, servicio: true)).Contenido(null, exportacion).Desglose.Single().Should().Be(new DetalleDesglose("01", "08", "N2", 100m));
        Emitir(canario, Linea("EXPORT", 0m)).Contenido(null, exportacion).Desglose.Single().Should().Be(new DetalleDesglose("01", "02", "E2", 100m));

        var igic = Emitir(canario, Linea("IGIC7", 7m)).Contenido(Registros.Emisor(cp: "38001"), Registros.Iva("IGIC7", 7m, ClaseIva.Igic));
        igic.Desglose.Single().Should().Be(new DetalleDesglose("03", "01", "S1", 100m, 7m, 7m));
        EsValido(igic);
    }

    [Fact]
    public void La_clave_que_lleva_puesta_el_tipo_manda_y_una_empresa_en_recargo_lleva_la_18()
    {
        var alquiler = Emitir(Cliente(), Linea("ALQUILER")).Contenido(null, Registros.Iva("ALQUILER", 21m, ClaseIva.Ordinario, "11"));
        alquiler.Desglose.Single().ClaveRegimen.Should().Be("11");
        EsValido(alquiler);

        var minorista = Emitir(Cliente(), Linea()).Contenido(Registros.Emisor(regimen: RegimenEmpresa.RecargoEquivalencia), Registros.Iva("IVA21", 21m, ClaseIva.Ordinario));
        minorista.Desglose.Single().ClaveRegimen.Should().Be("18");
        EsValido(minorista);
    }

    [Fact]
    public void Sin_NIF_se_declara_como_simplificada_con_la_marca_del_articulo_6_1_d()
    {
        var alta = Emitir(Cliente(null, nombre: "Ana Pérez"), Linea(precio: 9_000m)).Contenido();

        (alta.TipoFactura, alta.SinIdentificar, alta.Destinatario).Should().Be(("F2", true, null));
        alta.Xml().Should().Contain("<sf:FacturaSinIdentifDestinatarioArt61d>S</sf:FacturaSinIdentifDestinatarioArt61d>");
        EsValido(alta);
    }

    [Fact]
    public void Un_ticket_va_sin_destinatario_y_no_pasa_de_3000_euros()
    {
        Factura Ticket(decimal precio) => Factura.EmitirSimplificada(Guid.NewGuid(), new NumeroFactura("T", 2026, 1), Fecha, Cliente(), [Linea(precio: precio)], Reloj, soloCalcular: true).Valor;

        var alta = Ticket(20m).Contenido();
        (alta.TipoFactura, alta.SinIdentificar, alta.Destinatario).Should().Be(("F2", false, null));
        EsValido(alta);
        ReglasRegistro.Comprobar(Ticket(2_500m).Contenido(), Hoy)!.Codigo.Should().Be("verifactu.limite_simplificada");
    }

    [Fact]
    public void Una_rectificativa_dice_cuales_corrige_y_por_que_metodo()
    {
        var original = Emitir(Cliente(), Linea());
        var sustituye = Factura.EmitirRectificativa(original.EmpresaId, new NumeroFactura("R", 2026, 1), Hoy, Cliente(), [Linea(precio: 80m)], 0m, original, new DatosRectificacion("Precio", CausaRectificacion.CambioDePrecio), Reloj).Valor.Contenido();

        (sustituye.TipoFactura, sustituye.TipoRectificativa).Should().Be(("R1", "S"));
        sustituye.Rectificadas.Should().Equal(new IdFactura("B44531218", "FA2026/000007", Fecha));
        sustituye.Rectificado.Should().Be(new ImporteRectificado(100m, 21m, null));
        EsValido(sustituye);

        var diferencias = Factura.EmitirPorDiferencias(original.EmpresaId, new NumeroFactura("R", 2026, 2), Hoy, Cliente(), [Linea(precio: -20m) with { PermiteImporteNegativo = true }],
            [new FacturaVigente(original, [])], new DatosRectificacion("Descuento", CausaRectificacion.DescuentoPosterior), Reloj).Valor.Contenido();
        (diferencias.TipoRectificativa, diferencias.Rectificado, diferencias.ImporteTotal).Should().Be(("I", null, -24.20m));
        EsValido(diferencias);
    }

    [Fact]
    public void Los_suplidos_y_la_retencion_no_se_declaran()
    {
        var f = Factura.Emitir(Guid.NewGuid(), new NumeroFactura("FA", 2026, 8), Fecha, Fecha, Cliente(), [Linea()], 15m, Reloj, suplidos: [new NuevoSuplido("Tasas", 40m)]).Valor;
        f.Total.Should().Be(146m);
        f.Contenido().ImporteTotal.Should().Be(121m);
        EsValido(f.Contenido());
    }

    [Fact]
    public void Los_textos_van_sin_los_signos_que_la_AEAT_rechaza()
    {
        var alta = Emitir(Cliente(nombre: "Bar \"El = Moro\" <Centro>\n S.L."), new NuevaLinea("Caja 30\" x 20' <A&B>", 1m, 10m, "IVA21", 21m), new NuevaLinea(new string('ñ', 499), 1m, 1m, "IVA21", 21m)).Contenido();

        alta.Destinatario!.Nombre.Should().Be("Bar El Moro Centro S.L.");
        alta.Descripcion.Should().StartWith("Caja 30” x 20’ ‹A&B›; ñññ").And.HaveLength(500);
        EsValido(alta);
    }

    [Fact]
    public void Lo_que_la_AEAT_rechazaria_se_dice_antes_de_expedirla()
    {
        var bien = Emitir(Cliente(), Linea()).Contenido();
        string? Codigo(AltaRegistro a) => ReglasRegistro.Comprobar(a, Hoy)?.Codigo;

        Codigo(bien with { Factura = bien.Factura with { Numero = "FÑ2026/000001" } }).Should().Be("verifactu.numero");
        Codigo(bien with { Factura = bien.Factura with { Numero = new string('A', 61) } }).Should().Be("verifactu.numero");
        Codigo(bien with { Factura = bien.Factura with { Fecha = Hoy.AddDays(1) } }).Should().Be("verifactu.fecha_posterior");
        Codigo(bien with { Factura = bien.Factura with { Fecha = new DateOnly(2024, 10, 27) } }).Should().Be("verifactu.fecha_anterior");
        Codigo(bien with { FechaOperacion = Fecha.AddDays(1) }).Should().Be("verifactu.fecha_operacion");
        Codigo(bien with { Destinatario = null }).Should().Be("verifactu.sin_destinatario");
        Codigo(bien with { Destinatario = new("X", "B12345679") }).Should().Be("verifactu.nif_destinatario");
        Codigo(bien with { Destinatario = new("X", "B44531218") }).Should().Be("verifactu.nif_emisor");
        Codigo(bien with { TipoFactura = "R3", Destinatario = new("X", null, "DE", "02", "DE136695976") }).Should().Be("verifactu.impago_extranjero");
        Codigo(bien with { Desglose = [.. Enumerable.Range(1, 13).Select(n => new DetalleDesglose("03", "01", "S1", 1m, n, 0m))] }).Should().Be("verifactu.desgloses");
        Codigo(bien with { Desglose = [new("01", "01", "S1", 100m, 18m, 18m)] }).Should().Be("verifactu.tipo_iva");
        Codigo(bien with { Desglose = [new("01", "01", "S1", 100m, 5m, 5m)] }).Should().Be("verifactu.tipo_iva", "el 5 % acabó en septiembre de 2024");
        Codigo(bien with { Desglose = [new("01", "01", "S1", 100m, 5m, 5m)], FechaOperacion = new DateOnly(2024, 9, 1) }).Should().BeNull();
        Codigo(bien with { Desglose = [new("01", "01", "S1", 100m, 21m, 21m, 1.4m, 1.4m)] }).Should().Be("verifactu.recargo");
        Codigo(bien with { Desglose = [new("01", "19", "S1", 100m, 12m, 12m)] }).Should().Be("verifactu.compensacion_agraria");
        Codigo(bien with { TipoFactura = "F2", Destinatario = null, Desglose = [new("01", "01", "S2", 100m, 0m, 0m)] }).Should().Be("verifactu.inversion_sin_destinatario");
    }

    [Fact]
    public void Los_registros_se_encadenan_y_la_huella_dice_si_se_han_tocado()
    {
        var alta = Emitir(Cliente(), Linea()).Contenido();
        var (empresa, factura) = (Guid.NewGuid(), Guid.NewGuid());
        var ahora = new DateTimeOffset(2026, 7, 1, 10, 0, 0, TimeSpan.FromHours(2));
        var primero = RegistroFacturacion.DeAlta(empresa, factura, alta, null, ahora, ModalidadFacturacion.Verifactu);
        var segundo = RegistroFacturacion.DeAnulacion(empresa, factura, alta.Factura, UltimoRegistro.De(primero), ahora.AddMinutes(5), ModalidadFacturacion.Verifactu);

        (primero.Orden, primero.HuellaAnterior, primero.Anterior, primero.Huso).Should().Be((1L, null, null, 120));
        (segundo.Orden, segundo.HuellaAnterior, segundo.Anterior).Should().Be((2L, primero.Huella, alta.Factura));
        (primero.HuellaCorrecta, segundo.HuellaCorrecta).Should().Be((true, true));

        var anulacion = XmlRegistro.Anulacion(new AnulacionRegistro(segundo.Factura) { Referencia = "abc" }, new CierreRegistro(segundo.Anterior, segundo.HuellaAnterior, Registros.Sistema, segundo.Generacion, segundo.Huella));
        XmlRegistro.Comprobar(anulacion).Should().BeNull();
        XmlRegistro.LeerAnulacion(anulacion).Should().Be(new AnulacionRegistro(alta.Factura) { Referencia = "abc" });
        anulacion.Should().Contain("<sf:FechaHoraHusoGenRegistro>2026-07-01T10:05:00+02:00</sf:FechaHoraHusoGenRegistro>");
        XmlRegistro.Comprobar(alta.Xml()).Should().BeNull("también el primero de la cadena");
        alta.Xml().Should().Contain("<sf:PrimerRegistro>S</sf:PrimerRegistro>");
    }

    [Fact]
    public void Una_subsanacion_y_un_importe_muy_alto_tambien_cumplen_el_esquema()
    {
        var alta = Emitir(Cliente(), Linea(precio: 90_000_000m)).Contenido() with { Subsanacion = true, RechazoPrevio = "X" };

        var xml = alta.Xml();
        xml.Should().Contain("<sf:Subsanacion>S</sf:Subsanacion><sf:RechazoPrevio>X</sf:RechazoPrevio>").And.Contain("<sf:Macrodato>S</sf:Macrodato>");
        EsValido(alta);
        XmlRegistro.Comprobar(xml.Replace("<sf:TipoFactura>F1", "<sf:TipoFactura>F9", StringComparison.Ordinal)).Should().NotBeNull();
    }
}
