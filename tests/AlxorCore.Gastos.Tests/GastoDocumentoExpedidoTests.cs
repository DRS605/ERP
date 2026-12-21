using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Aplicacion;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Gastos.Tests;

/// <summary>
/// Documentos que expide la propia empresa por una compra: el recibo de compensación al agricultor del REAGP y la
/// autofactura al proveedor con acuerdo de facturación por el destinatario. Su número es de la serie de la empresa
/// y queda fijo, como el proveedor y la fecha; la firma del titular (o la conformidad del proveedor) se anota aparte.
/// </summary>
public sealed class GastoDocumentoExpedidoTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Agricultor = Guid.NewGuid();
    private static readonly DateOnly Fecha = new(2026, 6, 1);
    private static readonly IReloj Reloj = new RelojFijo { AhoraUtc = new DateTimeOffset(2026, 6, 10, 9, 0, 0, TimeSpan.Zero) };

    private static Gasto Compra() =>
        Gasto.RegistrarConTipo(Empresa, Agricultor, "Joaquín Pérez", "Naranja navelina", Fecha, 1200m, "REAGP12", 12m, 2m, Reloj).Valor;

    private static Gasto Recibo()
    {
        var g = Compra();
        g.ExpedirDocumento(DocumentoExpedido.ReciboCompensacion, "RC2026/000001", "12345678Z", "Catarroja").EsCorrecto.Should().BeTrue();
        return g;
    }

    private static ProveedorDto Proveedor(RegimenIvaProveedor regimen = RegimenIvaProveedor.General, DateOnly? autofacturacionDesde = null,
        string nif = "12345678Z", string calle = "Camí de la Mar, 4", string poblacion = "Catarroja") =>
        new(Guid.NewGuid(), "Joaquín Pérez", "8", nif, null, calle, "46470", poblacion, "Valencia", "ES", 2m, true, FormaPago.Transferencia,
            null, null, null, null, null, RegimenIva: regimen, AutofacturacionDesde: autofacturacionDesde);

    [Fact]
    public void Expedir_fija_tipo_numero_nif_y_lugar()
    {
        var g = Recibo();

        g.DocumentoExpedido.Should().Be(DocumentoExpedido.ReciboCompensacion);
        g.NumeroFacturaProveedor.Should().Be("RC2026/000001");
        g.ProveedorNif.Should().Be("12345678Z");
        g.LugarOperacion.Should().Be("Catarroja");
        g.FirmadoEn.Should().BeNull();
    }

    [Fact]
    public void Sin_nif_conserva_el_que_ya_tenia()
    {
        var g = Compra();
        g.EstablecerFacturaProveedor(null, "B98765432");

        g.ExpedirDocumento(DocumentoExpedido.Autofactura, "AF2026/000003", null, null).EsCorrecto.Should().BeTrue();

        g.ProveedorNif.Should().Be("B98765432");
        g.LugarOperacion.Should().BeNull();
    }

    [Fact]
    public void Solo_se_expide_una_vez()
    {
        var g = Recibo();

        var otra = g.ExpedirDocumento(DocumentoExpedido.Autofactura, "AF2026/000001", null, null);

        otra.Error.Codigo.Should().Be("gasto.documento_ya_expedido");
        otra.Error.Mensaje.Should().Contain("el recibo de compensación RC2026/000001");
        g.DocumentoExpedido.Should().Be(DocumentoExpedido.ReciboCompensacion);
        g.NumeroFacturaProveedor.Should().Be("RC2026/000001");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public void Rechaza_un_numero_vacio(string? numero)
    {
        var g = Compra();

        var r = g.ExpedirDocumento(DocumentoExpedido.ReciboCompensacion, numero, "12345678Z", null);

        r.Error.Codigo.Should().Be("gasto.numero_documento_invalido");
        g.DocumentoExpedido.Should().BeNull();
    }

    [Fact]
    public void Rechaza_un_lugar_demasiado_largo_sin_expedir()
    {
        var g = Compra();

        var r = g.ExpedirDocumento(DocumentoExpedido.ReciboCompensacion, "RC2026/000001", "12345678Z", new string('x', Gasto.LongitudMaximaLugar + 1));

        r.Error.Codigo.Should().Be("gasto.lugar_largo");
        g.DocumentoExpedido.Should().BeNull();
        g.NumeroFacturaProveedor.Should().BeNull();
    }

    [Fact]
    public void El_numero_expedido_no_se_cambia_pero_si_se_puede_repetir_el_mismo()
    {
        var g = Recibo();

        var cambio = g.EstablecerFacturaProveedor("FV-99", "12345678Z");
        var igual = g.EstablecerFacturaProveedor("RC2026/000001", "12345678Z");

        cambio.Error.Codigo.Should().Be("gasto.numero_documento_expedido");
        cambio.Error.Mensaje.Should().Contain("del recibo de compensación");
        igual.EsCorrecto.Should().BeTrue();
        g.NumeroFacturaProveedor.Should().Be("RC2026/000001");
    }

    [Fact]
    public void Con_documento_no_cambian_ni_el_proveedor_ni_la_fecha_pero_si_el_concepto()
    {
        var g = Recibo();

        var otraFecha = g.Modificar("Naranja", Fecha.AddDays(1), Agricultor, null, Reloj);
        var otroProveedor = g.Modificar("Naranja", Fecha, Guid.NewGuid(), null, Reloj);
        var concepto = g.Modificar("Naranja navelina (2.ª entrega)", Fecha, Agricultor, null, Reloj);

        otraFecha.Error.Codigo.Should().Be("gasto.documento_expedido_fijo");
        otroProveedor.Error.Codigo.Should().Be("gasto.documento_expedido_fijo");
        concepto.EsCorrecto.Should().BeTrue();
        g.Concepto.Should().Be("Naranja navelina (2.ª entrega)");
        g.Fecha.Should().Be(Fecha);
    }

    [Fact]
    public void Sin_documento_la_fecha_y_el_proveedor_siguen_siendo_modificables()
    {
        var g = Compra();

        g.Modificar("Naranja", Fecha.AddDays(2), Guid.NewGuid(), null, Reloj).EsCorrecto.Should().BeTrue();

        g.Fecha.Should().Be(Fecha.AddDays(2));
    }

    [Fact]
    public void Firma_entre_la_fecha_del_documento_y_hoy()
    {
        var g = Recibo();

        g.MarcarFirmado(new DateOnly(2026, 6, 5), Reloj).EsCorrecto.Should().BeTrue();

        g.FirmadoEn.Should().Be(new DateOnly(2026, 6, 5));
        g.ActualizadoEn.Should().Be(Reloj.AhoraUtc);
    }

    [Fact]
    public void La_firma_no_es_anterior_al_documento_ni_futura()
    {
        var g = Recibo();

        var anterior = g.MarcarFirmado(Fecha.AddDays(-1), Reloj);
        var futura = g.MarcarFirmado(new DateOnly(2026, 6, 20), Reloj);

        anterior.Error.Codigo.Should().Be("gasto.firma_anterior");
        anterior.Error.Mensaje.Should().Contain("01/06/2026");
        futura.Error.Codigo.Should().Be("gasto.firma_futura");
        g.FirmadoEn.Should().BeNull();
    }

    [Fact]
    public void Sin_documento_no_hay_firma_que_anotar_ni_quitar()
    {
        var g = Compra();

        g.MarcarFirmado(Fecha, Reloj).Error.Codigo.Should().Be("gasto.sin_documento");
        g.QuitarFirma(Reloj).Error.Codigo.Should().Be("gasto.sin_documento");
    }

    [Fact]
    public void Un_gasto_anulado_no_se_firma()
    {
        var g = Recibo();
        g.Anular(Reloj);

        var r = g.MarcarFirmado(Fecha, Reloj);

        r.Error.Codigo.Should().Be("gasto.anulado");
        r.Error.Mensaje.Should().Contain("RC2026/000001");
    }

    [Fact]
    public void Quitar_la_firma_la_deja_pendiente()
    {
        var g = Recibo();
        g.MarcarFirmado(Fecha, Reloj);

        g.QuitarFirma(Reloj).EsCorrecto.Should().BeTrue();

        g.FirmadoEn.Should().BeNull();
    }

    [Fact]
    public void Nombres_del_documento_en_los_mensajes()
    {
        Gasto.Nombre(DocumentoExpedido.ReciboCompensacion).Should().Be("el recibo de compensación");
        Gasto.Nombre(DocumentoExpedido.Autofactura).Should().Be("la autofactura");
        Gasto.De(DocumentoExpedido.ReciboCompensacion).Should().Be("del recibo de compensación");
        Gasto.De(DocumentoExpedido.Autofactura).Should().Be("de la autofactura");
    }

    [Fact]
    public void Al_agricultor_del_reagp_se_le_expide_recibo()
    {
        DocumentosDeCompra.Para(Proveedor(RegimenIvaProveedor.Agricultura), Fecha).Should().Be(DocumentoExpedido.ReciboCompensacion);
    }

    [Fact]
    public void Con_acuerdo_de_autofacturacion_se_expide_autofactura_desde_su_fecha()
    {
        var p = Proveedor(autofacturacionDesde: Fecha);

        DocumentosDeCompra.Para(p, Fecha).Should().Be(DocumentoExpedido.Autofactura);
        DocumentosDeCompra.Para(p, Fecha.AddDays(30)).Should().Be(DocumentoExpedido.Autofactura);
        DocumentosDeCompra.Para(p, Fecha.AddDays(-1)).Should().BeNull();
    }

    [Fact]
    public void Sin_proveedor_o_en_regimen_general_sin_acuerdo_factura_el_proveedor()
    {
        DocumentosDeCompra.Para(null, Fecha).Should().BeNull();
        DocumentosDeCompra.Para(Proveedor(), Fecha).Should().BeNull();
    }

    [Fact]
    public void Series_y_prefijos_por_defecto()
    {
        DocumentosDeCompra.Serie(DocumentoExpedido.ReciboCompensacion).Should().Be(AlxorCore.Organizacion.Dominio.TipoDocumento.ReciboCompensacion);
        DocumentosDeCompra.Serie(DocumentoExpedido.Autofactura).Should().Be(AlxorCore.Organizacion.Dominio.TipoDocumento.Autofactura);
        DocumentosDeCompra.PrefijoPorDefecto(DocumentoExpedido.ReciboCompensacion).Should().Be("RC");
        DocumentosDeCompra.PrefijoPorDefecto(DocumentoExpedido.Autofactura).Should().Be("AF");
    }

    [Fact]
    public void Valida_que_no_se_indique_numero_de_factura()
    {
        var p = Proveedor(RegimenIvaProveedor.Agricultura);

        var recibo = DocumentosDeCompra.Validar(DocumentoExpedido.ReciboCompensacion, p, "F-12", "12345678Z");
        var autofactura = DocumentosDeCompra.Validar(DocumentoExpedido.Autofactura, p, "F-12", "12345678Z");

        recibo!.Codigo.Should().Be("gasto.numero_documento_expedido");
        recibo.Mensaje.Should().Contain("REAGP");
        autofactura!.Codigo.Should().Be("gasto.numero_documento_expedido");
        autofactura.Mensaje.Should().Contain("autofacturación");
    }

    [Fact]
    public void Valida_el_nif_y_el_domicilio_del_titular()
    {
        DocumentosDeCompra.Validar(DocumentoExpedido.ReciboCompensacion, Proveedor(RegimenIvaProveedor.Agricultura), null, " ")!
            .Codigo.Should().Be("gasto.documento_sin_nif");
        DocumentosDeCompra.Validar(DocumentoExpedido.ReciboCompensacion, Proveedor(RegimenIvaProveedor.Agricultura, calle: ""), null, "12345678Z")!
            .Codigo.Should().Be("gasto.documento_sin_domicilio");
        DocumentosDeCompra.Validar(DocumentoExpedido.Autofactura, Proveedor(poblacion: ""), null, "12345678Z")!
            .Mensaje.Should().Contain("la autofactura");
        DocumentosDeCompra.Validar(DocumentoExpedido.ReciboCompensacion, Proveedor(RegimenIvaProveedor.Agricultura), null, "12345678Z")
            .Should().BeNull();
    }
}
