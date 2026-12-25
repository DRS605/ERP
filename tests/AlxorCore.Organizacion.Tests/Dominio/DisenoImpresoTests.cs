using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests.Dominio;

public sealed class DisenoImpresoTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly RelojFijo Reloj = new();

    private static DisenoImpreso Diseno(TipoDocumento documento = TipoDocumento.Factura, bool correcto = true, Guid? empresa = null) =>
        DisenoImpreso.Crear(empresa ?? Empresa, documento, " Factura  ", "{}", correcto, "Ana", Reloj).Valor;

    private static SerieNumeracion Serie(TipoDocumento documento, string prefijo = "FA") => SerieNumeracion.Crear(Empresa, documento, prefijo, null, Reloj).Valor;

    [Fact]
    public void Un_diseno_nuevo_es_su_version_uno()
    {
        var diseno = Diseno();
        diseno.Should().BeEquivalentTo(new { Nombre = "Factura", Version = 1, CambiadoPor = "Ana", Correcto = true });
        VersionDiseno.De(diseno, "  ").Should().BeEquivalentTo(new { DisenoId = diseno.Id, Numero = 1, Contenido = "{}", Nota = (string?)null, GuardadoPor = "Ana" });
        VersionDiseno.De(diseno, new string('x', 300)).Nota.Should().HaveLength(DisenoImpreso.LongitudMaximaNota);
    }

    [Fact]
    public void Solo_sube_de_version_si_cambia_el_contenido()
    {
        var diseno = Diseno();
        diseno.Guardar("Factura nueva", "{}", true, "Luis", Reloj).Valor.Should().BeFalse();
        diseno.Should().BeEquivalentTo(new { Nombre = "Factura nueva", Version = 1, CambiadoPor = "Luis" });
        diseno.Guardar("Factura nueva", "{ }", false, null, Reloj).Valor.Should().BeTrue();
        diseno.Should().BeEquivalentTo(new { Version = 2, CambiadoPor = (string?)null, Correcto = false });
    }

    [Theory]
    [InlineData(null, "{}", "diseno.nombre")]
    [InlineData("Factura", " ", "diseno.contenido")]
    public void No_se_guarda_sin_nombre_ni_vacio(string? nombre, string contenido, string codigo)
    {
        DisenoImpreso.Crear(Empresa, TipoDocumento.Factura, nombre, contenido, true, null, Reloj).Error.Codigo.Should().Be(codigo);
        var diseno = Diseno();
        diseno.Guardar(nombre, contenido, true, null, Reloj).Error.Codigo.Should().Be(codigo);
        diseno.Should().BeEquivalentTo(new { Nombre = "Factura", Contenido = "{}", Version = 1 });
    }

    [Theory]
    [InlineData(TipoDocumento.Ticket)]
    [InlineData(TipoDocumento.Rectificativa)]
    [InlineData(TipoDocumento.ReciboCompensacion)]
    public void Hay_documentos_sin_diseno_propio(TipoDocumento documento) =>
        DisenoImpreso.Crear(Empresa, documento, "Otro", "{}", true, null, Reloj).Error.Codigo.Should().Be("diseno.documento");

    [Fact]
    public void El_de_la_empresa_el_de_una_serie_y_el_de_un_cliente()
    {
        var diseno = Diseno();
        var serie = Serie(TipoDocumento.Factura);
        var cliente = Guid.NewGuid();
        AsignacionDiseno.Crear(Empresa, TipoDocumento.Factura, null, null, diseno, Reloj).Valor.Should().BeEquivalentTo(new { Ambito = AmbitoDiseno.Empresa, DisenoId = diseno.Id });
        AsignacionDiseno.Crear(Empresa, TipoDocumento.Factura, serie, null, diseno, Reloj).Valor.Should().BeEquivalentTo(new { Ambito = AmbitoDiseno.Serie, SerieId = serie.Id });
        AsignacionDiseno.Crear(Empresa, TipoDocumento.Factura, null, cliente, null, Reloj).Valor.Should().BeEquivalentTo(new { Ambito = AmbitoDiseno.Cliente, ClienteId = cliente, DisenoId = (Guid?)null });
    }

    [Fact]
    public void Los_de_compra_se_asignan_por_proveedor()
    {
        var proveedor = Guid.NewGuid();
        var diseno = Diseno(TipoDocumento.PedidoCompra);
        AsignacionDiseno.Crear(Empresa, TipoDocumento.PedidoCompra, null, proveedor, diseno, Reloj).Valor
            .Should().BeEquivalentTo(new { Ambito = AmbitoDiseno.Proveedor, ProveedorId = (Guid?)proveedor, ClienteId = (Guid?)null, DisenoId = (Guid?)diseno.Id });
        AsignacionDiseno.Crear(Empresa, TipoDocumento.PedidoCompra, Serie(TipoDocumento.PedidoCompra), proveedor, diseno, Reloj).Error.Mensaje.Should().Contain("proveedor");
    }

    [Theory]
    [InlineData(TipoDocumento.Rectificativa, true)]
    [InlineData(TipoDocumento.Ticket, true)]
    [InlineData(TipoDocumento.AlbaranVenta, false)]
    public void Las_series_de_rectificativas_y_tickets_usan_disenos_de_factura(TipoDocumento serie, bool vale) =>
        AsignacionDiseno.Crear(Empresa, TipoDocumento.Factura, Serie(serie), null, Diseno(), Reloj).EsCorrecto.Should().Be(vale);

    [Fact]
    public void No_se_asigna_uno_de_otro_documento_de_otra_empresa_ni_con_errores()
    {
        string Codigo(DisenoImpreso diseno) => AsignacionDiseno.Crear(Empresa, TipoDocumento.Factura, null, null, diseno, Reloj).Error.Codigo;
        Codigo(Diseno(TipoDocumento.Presupuesto)).Should().Be("diseno.documento");
        Codigo(Diseno(empresa: Guid.NewGuid())).Should().Be("diseno.documento");
        Codigo(Diseno(correcto: false)).Should().Be("diseno.con_errores");
        AsignacionDiseno.Crear(Empresa, TipoDocumento.Factura, null, null, null, Reloj).Error.Codigo.Should().Be("diseno.asignacion");
        AsignacionDiseno.Crear(Empresa, TipoDocumento.Factura, Serie(TipoDocumento.Factura), Guid.NewGuid(), Diseno(), Reloj).Error.Codigo.Should().Be("diseno.asignacion");

        var asignacion = AsignacionDiseno.Crear(Empresa, TipoDocumento.Factura, null, null, Diseno(), Reloj).Valor;
        var antes = asignacion.DisenoId;
        asignacion.PasarA(Diseno(correcto: false)).Error.Codigo.Should().Be("diseno.con_errores");
        asignacion.DisenoId.Should().Be(antes);
    }

    [Theory]
    [InlineData("FA2026/000012", "FA")]
    [InlineData("AV-N2026/00010", "AV-N")]
    [InlineData("2026/000001", "")]
    [InlineData("", "")]
    [InlineData(null, "")]
    public void El_prefijo_sale_del_numero(string? numero, string prefijo) => DocumentosDeSerie.PrefijoDeNumero(numero).Should().Be(prefijo);

    // ------------------------------------------------------------------------- Imágenes

    private static byte[] Png(int ancho, int alto) => [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, 0x49, 0x48, 0x44, 0x52, .. Cuatro(ancho), .. Cuatro(alto), 8, 6, 0, 0, 0];

    private static byte[] Cuatro(int n) => [(byte)(n >> 24), (byte)(n >> 16), (byte)(n >> 8), (byte)n];

    // Con un bloque APP0 y un SOF2 (progresivo), como los de una cámara.
    private static byte[] Jpg(int ancho, int alto) =>
        [0xFF, 0xD8, 0xFF, 0xE0, 0, 4, 1, 2, 0xFF, 0xFF, 0xC2, 0, 17, 8, (byte)(alto >> 8), (byte)alto, (byte)(ancho >> 8), (byte)ancho, 3, 0, 0, 0, 0, 0];

    [Fact]
    public void El_tipo_y_las_medidas_salen_del_contenido()
    {
        ImagenImpreso.Crear(Empresa, "Sello.jpg", Png(640, 480), Reloj).Valor.Should().BeEquivalentTo(new { Nombre = "Sello.jpg", Tipo = "image/png", Ancho = 640, Alto = 480 });
        ImagenImpreso.Crear(Empresa, null, Jpg(1200, 300), Reloj).Valor.Should().BeEquivalentTo(new { Nombre = "Imagen", Tipo = "image/jpeg", Ancho = 1200, Alto = 300 });
    }

    [Fact]
    public void Lo_que_no_es_una_imagen_o_es_enorme_se_rechaza()
    {
        string Codigo(byte[]? contenido) => ImagenImpreso.Crear(Empresa, "x", contenido, Reloj).Error.Codigo;
        Codigo(null).Should().Be("diseno.imagen_vacia");
        Codigo([]).Should().Be("diseno.imagen_vacia");
        Codigo("GIF89a"u8.ToArray()).Should().Be("diseno.imagen_formato");
        Codigo("<svg xmlns='http://www.w3.org/2000/svg'/>"u8.ToArray()).Should().Be("diseno.imagen_formato");
        Codigo(Png(0, 10)).Should().Be("diseno.imagen_formato");
        Codigo([0xFF, 0xD8, 0xFF, 0xE0, 0, 0, 0, 0, 0, 0, 0, 0, 0]).Should().Be("diseno.imagen_formato");
        Codigo(Png(ImagenImpreso.LadoMaximo + 1, 10)).Should().Be("diseno.imagen_grande");
        Codigo([.. Png(10, 10), .. new byte[ImagenImpreso.TamanoMaximo]]).Should().Be("diseno.imagen_grande");
    }

    [Fact]
    public void Una_imagen_cambia_de_nombre()
    {
        var imagen = ImagenImpreso.Crear(Empresa, "Sello", Png(10, 10), Reloj).Valor;
        imagen.CambiarNombre(" Sello 2026 ").EsCorrecto.Should().BeTrue();
        imagen.CambiarNombre("").Error.Codigo.Should().Be("diseno.imagen_nombre");
        imagen.Nombre.Should().Be("Sello 2026");
    }
}
