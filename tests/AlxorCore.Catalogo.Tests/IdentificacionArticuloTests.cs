using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>Código, clase, identificación e imagen del artículo.</summary>
public class IdentificacionArticuloTests
{
    private static readonly IReloj Reloj = new RelojFijo();

    private static Producto Nuevo(TipoProducto tipo = TipoProducto.Bien) =>
        Producto.Crear(Guid.NewGuid(), "ART1", "Caja de tomate 5kg", tipo, 10m, 6m, "IVA4", "ud", Reloj).Valor;

    [Theory]
    [InlineData(new string[0], "", "1")]
    [InlineData(new[] { "1", "2", "10" }, "", "11")]
    [InlineData(new[] { "0007", "0012" }, "", "0013")]
    [InlineData(new[] { "ART-0009", "art-0010", "OTRO-5" }, "ART-", "ART-0011")]
    [InlineData(new[] { "CAM-01" }, "CAM-01-", "CAM-01-0001")]
    [InlineData(new[] { "ABC", "X1", "99A" }, "", "1")]
    [InlineData(new[] { "9", "0099" }, "", "0100")]
    public void Siguiente_codigo_es_el_mayor_mas_uno_con_su_anchura(string[] existentes, string prefijo, string esperado) =>
        CodigosArticulo.Siguiente(existentes, prefijo).Should().Be(esperado);

    [Fact]
    public void Incrementar_respeta_el_prefijo_y_los_ceros() =>
        CodigosArticulo.Incrementar("ART-0099", "ART-").Should().Be("ART-0100");

    [Fact]
    public void Un_articulo_puede_ser_de_varias_actividades_sin_repetir_ninguna()
    {
        var (suya, otra, mas) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var p = Nuevo();
        p.EsDeAlguna([mas]).Should().BeTrue("sin ninguna actividad lo ve todo el mundo");

        p.EstablecerActividades(suya, [otra, suya, otra]).EsCorrecto.Should().BeTrue();
        p.ActividadNegocioId.Should().Be(suya);
        p.OtrasActividades.Should().Equal(otra);
        (p.EsDeAlguna([suya]), p.EsDeAlguna([mas, otra]), p.EsDeAlguna([mas])).Should().Be((true, true, false));

        p.EstablecerActividades(null, [mas, otra]).EsCorrecto.Should().BeTrue();
        p.ActividadNegocioId.Should().Be(mas, "si solo hay otras, la primera es la suya");
        p.OtrasActividades.Should().Equal(otra);
        p.EstablecerActividades(suya, Enumerable.Range(0, Producto.MaximoOtrasActividades + 1).Select(_ => Guid.NewGuid()).ToList()).Error!.Codigo.Should().Be("producto.demasiadas_actividades");
        p.EstablecerActividades(null, null).EsCorrecto.Should().BeTrue();
        (p.ActividadNegocioId, p.OtrasActividades.Count).Should().Be((null, 0));
    }

    [Theory]
    [InlineData(null, "producto.codigo_vacio")]
    [InlineData("   ", "producto.codigo_vacio")]
    [InlineData("A\tB", "producto.codigo_invalido")]
    [InlineData("12345678901234567890123456789012345678901", "producto.codigo_largo")]
    public void Codigo_invalido_se_rechaza(string? codigo, string error) =>
        Producto.ValidarCodigo(codigo)!.Codigo.Should().Be(error);

    [Fact]
    public void Codigo_valido_se_asigna_sin_espacios()
    {
        var p = Nuevo();
        p.AsignarCodigo("  TOM-5  ", Reloj).EsCorrecto.Should().BeTrue();
        p.Referencia.Should().Be("TOM-5");
        Producto.Crear(Guid.NewGuid(), "A\nB", "X", TipoProducto.Bien, 1m, 0m, "IVA21", "ud", Reloj).Error.Codigo.Should().Be("producto.codigo_invalido");
    }

    [Fact]
    public void Actualizar_sin_codigo_conserva_el_que_tiene()
    {
        var p = Nuevo();
        p.Actualizar(null, "Caja de tomate 5kg", TipoProducto.Bien, 10m, 6m, "IVA4", "ud", Reloj).EsCorrecto.Should().BeTrue();
        p.Referencia.Should().Be("ART1");
    }

    [Theory]
    [InlineData(TipoProducto.Bien, ClaseArticulo.Mercaderia)]
    [InlineData(TipoProducto.Servicio, ClaseArticulo.Servicio)]
    public void La_clase_inicial_sale_del_tipo(TipoProducto tipo, ClaseArticulo clase)
    {
        var p = Nuevo(tipo);
        p.Clase.Should().Be(clase);
        p.SeVende.Should().BeTrue();
        p.SeCompra.Should().BeTrue();
    }

    [Theory]
    [InlineData(ClaseArticulo.Servicio, TipoProducto.Servicio)]
    [InlineData(ClaseArticulo.MateriaPrima, TipoProducto.Bien)]
    [InlineData(ClaseArticulo.Envase, TipoProducto.Bien)]
    [InlineData(ClaseArticulo.ProductoTerminado, TipoProducto.Bien)]
    public void La_clase_decide_la_naturaleza_fiscal(ClaseArticulo clase, TipoProducto tipo)
    {
        var p = Nuevo();
        p.EstablecerClase(clase, Reloj).EsCorrecto.Should().BeTrue();
        p.Tipo.Should().Be(tipo);
        p.EstablecerClase((ClaseArticulo)99, Reloj).Error.Codigo.Should().Be("producto.clase_invalida");
        p.Clase.Should().Be(clase);
    }

    [Fact]
    public void Identificacion_normaliza_y_valida_longitudes()
    {
        var p = Nuevo();
        p.EstablecerIdentificacion("  Tomate 5kg ", "Tomate de rama\nen caja de cartón.", "  tomate rama ", "  ", false, true, Reloj).EsCorrecto.Should().BeTrue();
        p.DescripcionCorta.Should().Be("Tomate 5kg");
        p.Descripcion.Should().Be("Tomate de rama\nen caja de cartón.");
        p.Alias.Should().Be("tomate rama");
        p.Observaciones.Should().BeNull();
        p.SeVende.Should().BeFalse();
        p.SeCompra.Should().BeTrue();

        p.EstablecerIdentificacion(new string('x', 41), null, null, null, true, true, Reloj).Error.Codigo.Should().Be("producto.descripcion_corta_larga");
        p.EstablecerIdentificacion(null, null, new string('x', 61), null, true, true, Reloj).Error.Codigo.Should().Be("producto.alias_largo");
        p.EstablecerIdentificacion(null, null, null, new string('x', 2001), true, true, Reloj).Error.Codigo.Should().Be("producto.observaciones_largas");
        p.EstablecerIdentificacion(null, new string('x', 4001), null, null, true, true, Reloj).Error.Codigo.Should().Be("producto.descripcion_larga");
        // Un fallo no toca nada.
        p.Alias.Should().Be("tomate rama");
        p.SeVende.Should().BeFalse();
    }

    [Fact]
    public void Baja_y_reactivacion()
    {
        var p = Nuevo();
        p.Desactivar(Reloj);
        p.Activo.Should().BeFalse();
        p.Reactivar(Reloj);
        p.Activo.Should().BeTrue();
    }

    [Fact]
    public void Articulo_en_documento_segun_baja_y_usos()
    {
        var p = Nuevo();
        ArticuloEnDocumento.ParaVender(ProductoDto.Desde(p, CatalogoIva.Estandar)).Should().BeNull();
        ArticuloEnDocumento.ParaComprar(ProductoDto.Desde(p, CatalogoIva.Estandar)).Should().BeNull();

        p.EstablecerIdentificacion(null, null, null, null, seVende: false, seCompra: true, Reloj);
        ArticuloEnDocumento.ParaVender(ProductoDto.Desde(p, CatalogoIva.Estandar))!.Codigo.Should().Be("producto.no_se_vende");
        ArticuloEnDocumento.ParaComprar(ProductoDto.Desde(p, CatalogoIva.Estandar)).Should().BeNull();

        p.EstablecerIdentificacion(null, null, null, null, seVende: true, seCompra: false, Reloj);
        ArticuloEnDocumento.ParaComprar(ProductoDto.Desde(p, CatalogoIva.Estandar))!.Codigo.Should().Be("producto.no_se_compra");

        p.Desactivar(Reloj);
        ArticuloEnDocumento.ParaVender(ProductoDto.Desde(p, CatalogoIva.Estandar))!.Codigo.Should().Be("producto.de_baja");
        ArticuloEnDocumento.ParaComprar(ProductoDto.Desde(p, CatalogoIva.Estandar))!.Mensaje.Should().Contain("ART1 Caja de tomate 5kg").And.Contain("dado de baja");
    }

    private static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 0];
    private static readonly byte[] Jpeg = [0xFF, 0xD8, 0xFF, 0xE0, 0, 0];
    private static readonly byte[] WebP = "RIFF\0\0\0\0WEBPVP8 "u8.ToArray();

    [Fact]
    public void Imagen_reconoce_el_formato_por_su_contenido()
    {
        ImagenesArticulo.Decodificar(Convert.ToBase64String(Png)).Valor.TipoContenido.Should().Be("image/png");
        ImagenesArticulo.Decodificar("data:image/jpeg;base64," + Convert.ToBase64String(Jpeg)).Valor.TipoContenido.Should().Be("image/jpeg");
        var webp = ImagenesArticulo.Decodificar(Convert.ToBase64String(WebP)).Valor;
        webp.TipoContenido.Should().Be("image/webp");
        webp.Contenido.Should().Equal(WebP);
    }

    [Fact]
    public void Imagen_invalida_vacia_grande_o_de_otro_formato_se_rechaza()
    {
        ImagenesArticulo.Decodificar(null).Error.Codigo.Should().Be("producto.imagen_vacia");
        ImagenesArticulo.Decodificar("esto no es base64!").Error.Codigo.Should().Be("producto.imagen_invalida");
        ImagenesArticulo.Decodificar(Convert.ToBase64String("GIF89a......"u8.ToArray())).Error.Codigo.Should().Be("producto.imagen_formato");
        var grande = new byte[ImagenesArticulo.TamanoMaximo + 1];
        Png.CopyTo(grande, 0);
        ImagenesArticulo.Decodificar(Convert.ToBase64String(grande)).Error.Codigo.Should().Be("producto.imagen_grande");
    }
}
