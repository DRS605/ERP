using AlxorCore.Recepcion.Aplicacion;
using AlxorCore.Recepcion.Dominio;
using FluentAssertions;
using Xunit;
using static AlxorCore.Recepcion.Tests.DoblesDeRecepcion;

namespace AlxorCore.Recepcion.Tests;

public sealed class EntradaDeFacturasTests
{
    private const string Factura1 = "Factura nº F-1\nCIF B12345674\nBase 100,00\nIVA 21,00\nTotal factura 121,00 €";
    private const string Factura2 = "Factura nº F-2\nCIF B12345674\nBase 200,00\nIVA 42,00\nTotal factura 242,00 €";

    private readonly DoblesDeRecepcion _d = new();

    private Task<ResultadoEntrada> CorreoAsync(params (string Nombre, byte[] Contenido)[] ficheros) =>
        _d.Entrada.RecibirAsync(Empresa, new Remesa(OrigenRecepcion.Correo, "admin@plasticos.es", "Facturas", null, ficheros.Select(f => new FicheroEntrante(f.Nombre, f.Contenido)).ToList()));

    private Task<ResultadoEntrada> SubirAsync(string nombre, byte[] contenido) => _d.Entrada.RecibirAsync(Empresa, new Remesa(OrigenRecepcion.Manual, null, null, "Ana", [new FicheroEntrante(nombre, contenido)]));

    [Fact]
    public async Task Cada_pdf_de_un_correo_con_sus_datos_es_una_factura_y_el_logotipo_se_descarta()
    {
        var plasticos = _d.Proveedor("Plásticos del Sur SL", "B12345674");

        var r = await CorreoAsync(("f1.pdf", Pdf(Factura1)), ("logo.jpg", Foto(2000)), ("f2.pdf", Pdf(Factura2)));

        r.Nuevas.Select(f => (f.NumeroFactura, f.BaseImponible, f.Total, f.ProveedorId, f.Origen)).Should().Equal(("F-1", 100m, 121m, plasticos, OrigenRecepcion.Correo), ("F-2", 200m, 242m, plasticos, OrigenRecepcion.Correo));
        r.NoAdmitidos.Should().BeEmpty();
    }

    [Fact]
    public async Task La_factura_electronica_y_su_pdf_son_la_misma()
    {
        var r = await CorreoAsync(("factura.pdf", Pdf("Factura nº F-2026-118\nTotal factura 169,40 €")), ("factura.xml", LecturaElectronicaTests.Bytes(LecturaElectronicaTests.Ubl)));

        var f = r.Nuevas.Should().ContainSingle().Subject;
        (f.Formato, f.TipoContenido, f.NumeroFactura).Should().Be((FormatoFactura.Ubl, "application/xml", "F-2026-118"));
        f.Archivos.Should().ContainSingle(a => a.Nombre == "factura.pdf" && a.Tipo == "application/pdf");
        f.Texto.Should().Contain("169,40");
    }

    [Fact]
    public async Task El_albaran_que_acompana_a_una_sola_factura_va_con_ella_y_un_escaneado_aparte()
    {
        var r = await CorreoAsync(("f1.pdf", Pdf(Factura1)), ("albaran.pdf", Pdf("Albarán de entrega 55\nFilm 500")), ("escaneado.pdf", Pdf("")));

        r.Nuevas.Select(f => f.NombreArchivo).Should().Equal("f1.pdf", "escaneado.pdf");
        r.Nuevas[0].Archivos.Should().ContainSingle(a => a.Nombre == "albaran.pdf");
        (r.Nuevas[1].Formato, r.Nuevas[1].NumeroFactura).Should().Be((FormatoFactura.Ninguno, null));
    }

    [Fact]
    public async Task Una_foto_es_la_factura_si_el_correo_no_trae_otra_cosa()
    {
        (await CorreoAsync(("firma.jpg", Foto(500)), ("ticket.jpg", Foto(90_000)))).Nuevas.Should().ContainSingle(f => f.NombreArchivo == "ticket.jpg" && f.TipoContenido == "image/jpeg");
        (await SubirAsync("pequena.jpg", Foto(400))).Nuevas.Should().ContainSingle("lo que sube una persona es lo que quiere registrar");
    }

    [Fact]
    public async Task La_que_ya_se_recibio_no_entra_dos_veces()
    {
        await SubirAsync("f1.pdf", Pdf(Factura1));

        var r = await CorreoAsync(("copia.pdf", Pdf(Factura1)));

        r.Nuevas.Should().BeEmpty();
        (r.Repetidas, r.Repetida!.NombreArchivo).Should().Be((1, "f1.pdf"));
    }

    [Fact]
    public async Task Un_fichero_que_no_es_una_factura_no_se_recoge_y_dice_por_que()
    {
        var r = await CorreoAsync(("tarifa.xml", LecturaElectronicaTests.Bytes("<tarifa/>")), ("vacio.pdf", []));

        r.Nuevas.Should().BeEmpty();
        r.NoAdmitidos.Should().HaveCount(2);
        r.NoAdmitidos[0].Should().StartWith("tarifa.xml: ").And.Contain("Facturae");
    }

    [Fact]
    public async Task Reconoce_al_proveedor_por_el_correo_solo_si_el_documento_no_dice_su_NIF()
    {
        _d.Proveedor("Gestoría Norte", "B98765431", correo: "admin@plasticos.es");

        (await CorreoAsync(("escaneado.pdf", Pdf("")))).Nuevas[0].ProveedorTexto.Should().Be("Gestoría Norte");
        // El documento es de otro, que no tiene ficha: el que lo envía no es quien lo expide.
        (await CorreoAsync(("f1.pdf", Pdf(Factura1)))).Nuevas[0].ProveedorId.Should().BeNull();
    }

    [Fact]
    public async Task El_NIF_de_la_empresa_no_es_el_del_proveedor()
    {
        _d.Proveedor("Nosotros mismos", NifEmpresa);
        var suyo = _d.Proveedor("Plásticos del Sur SL", "B12345674");

        (await SubirAsync("f.pdf", Pdf($"Cliente {NifEmpresa}\n{Factura1}"))).Nuevas[0].ProveedorId.Should().Be(suyo);
    }

    [Fact]
    public async Task Dos_fichas_con_el_mismo_correo_no_se_adivinan()
    {
        _d.Proveedor("Uno", null, correo: "admin@plasticos.es");
        _d.Proveedor("Otro", null, correo: "admin@plasticos.es");

        (await CorreoAsync(("escaneado.pdf", Pdf("")))).Nuevas[0].ProveedorId.Should().BeNull();
    }
}
