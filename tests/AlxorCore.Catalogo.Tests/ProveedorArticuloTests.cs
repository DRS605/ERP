using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>Condiciones y precios de compra de un artículo con cada proveedor.</summary>
public class ProveedorArticuloTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Enero = new(2026, 1, 1);
    private static readonly DateOnly Marzo = new(2026, 3, 1);
    private static readonly DateOnly Junio = new(2026, 6, 1);

    // Botella que se compra en cajas de 12 y en palés de 50 cajas.
    private static Producto Botella(string? unidadCompra = "caja") =>
        Producto.Crear(Guid.NewGuid(), "BOT", "Botella", TipoProducto.Bien, 2m, 1m, null, "ud", Reloj, unidadCompra: unidadCompra,
            unidades: [new DatosUnidadArticulo("caja", 12m, null, null), new DatosUnidadArticulo("palé", 50m, "caja", null)]).Valor;

    private static ProveedorArticulo Condiciones(Producto articulo, CondicionesProveedor? datos = null, params DatosPrecioProveedor[] precios)
    {
        var c = ProveedorArticulo.Crear(articulo, Guid.NewGuid(), datos ?? new CondicionesProveedor(), Reloj);
        c.EsCorrecto.Should().BeTrue();
        c.Valor.EstablecerPrecios(precios, Reloj).EsCorrecto.Should().BeTrue();
        return c.Valor;
    }

    private static string Fallo(CondicionesProveedor datos) => ProveedorArticulo.Crear(Botella(), Guid.NewGuid(), datos, Reloj).Error.Codigo;

    private static string FalloPrecios(params DatosPrecioProveedor[] precios) => Condiciones(Botella()).EstablecerPrecios(precios, Reloj).Error.Codigo;

    [Fact]
    public void Sin_decir_las_unidades_se_pide_en_la_de_compra_y_se_paga_por_la_base()
    {
        var c = Condiciones(Botella());
        (c.UnidadPedido, c.UnidadPrecio, c.PrecioPor, c.Divisa, c.Activo).Should().Be(("caja", "ud", 1m, "EUR", true));
        Condiciones(Botella(null)).UnidadPedido.Should().Be("ud");
    }

    [Fact]
    public void Las_unidades_quedan_como_las_escribe_el_articulo()
    {
        var c = Condiciones(Botella(), new CondicionesProveedor(UnidadPedido: " CAJA ", UnidadPrecio: "Palé"));
        (c.UnidadPedido, c.UnidadPrecio).Should().Be(("caja", "palé"));
    }

    [Fact]
    public void Rechaza_condiciones_que_no_valen()
    {
        ProveedorArticulo.Crear(Botella(), Guid.Empty, new CondicionesProveedor(), Reloj).Error.Codigo.Should().Be("proveedores.proveedor_vacio");
        Fallo(new CondicionesProveedor(UnidadPedido: "saco")).Should().Be("proveedores.unidad_desconocida");
        Fallo(new CondicionesProveedor(UnidadPrecio: "saco")).Should().Be("proveedores.unidad_desconocida");
        Fallo(new CondicionesProveedor(CantidadMinima: -1m)).Should().Be("proveedores.valores_negativos");
        Fallo(new CondicionesProveedor(Multiplo: -1m)).Should().Be("proveedores.valores_negativos");
        Fallo(new CondicionesProveedor(PlazoEntregaDias: -1)).Should().Be("proveedores.valores_negativos");
        Fallo(new CondicionesProveedor(PrecioPor: 0m)).Should().Be("proveedores.precio_por_no_valido");
        Fallo(new CondicionesProveedor(Divisa: "€")).Should().Be("proveedores.divisa_no_valida");
        Fallo(new CondicionesProveedor(new string('X', 61))).Should().Be("proveedores.texto_largo");
    }

    [Fact]
    public void Rechaza_precios_que_no_valen()
    {
        FalloPrecios(new DatosPrecioProveedor(Enero, 0m)).Should().Be("proveedores.precio_no_valido");
        FalloPrecios(new DatosPrecioProveedor(default, 1m)).Should().Be("proveedores.precio_sin_fecha");
        FalloPrecios(new DatosPrecioProveedor(Marzo, 1m, Hasta: Enero)).Should().Be("proveedores.vigencia_no_valida");
        FalloPrecios(new DatosPrecioProveedor(Enero, 1m, Descuento: 100m)).Should().Be("proveedores.descuento_no_valido");
        FalloPrecios(new DatosPrecioProveedor(Enero, 1m, CantidadDesde: -1m)).Should().Be("proveedores.valores_negativos");
        FalloPrecios(new DatosPrecioProveedor(Enero, 1m), new DatosPrecioProveedor(Enero, 2m)).Should().Be("proveedores.precio_repetido");
        FalloPrecios(new DatosPrecioProveedor(Enero, 2m), new DatosPrecioProveedor(Enero, 1m, 10m, Junio)).Should().Be("proveedores.vigencia_distinta");
    }

    [Fact]
    public void Manda_la_lista_que_ha_empezado_mas_tarde_y_al_acabar_la_oferta_vuelve_la_tarifa()
    {
        var c = Condiciones(Botella(), null, new DatosPrecioProveedor(Enero, 10m), new DatosPrecioProveedor(Marzo, 8m, Hasta: Marzo.AddDays(30)), new DatosPrecioProveedor(Junio, 11m));
        c.PrecioPara(Enero.AddDays(-1), 1m).Should().BeNull();
        c.PrecioPara(Enero, 1m)!.Precio.Should().Be(10m);
        c.PrecioPara(Marzo.AddDays(30), 1m)!.Precio.Should().Be(8m);
        c.PrecioPara(Marzo.AddDays(31), 1m)!.Precio.Should().Be(10m);
        c.PrecioPara(Junio, 1m)!.Precio.Should().Be(11m);
    }

    [Theory]
    [InlineData(1, 10)]   // no llega a ningún tramo: el primero
    [InlineData(5, 10)]
    [InlineData(19.9, 10)]
    [InlineData(20, 9)]
    [InlineData(500, 8)]
    public void El_tramo_es_el_mayor_que_alcanza_la_cantidad(decimal cantidad, decimal precio)
    {
        var c = Condiciones(Botella(), null, new DatosPrecioProveedor(Enero, 8m, 100m), new DatosPrecioProveedor(Enero, 10m, 5m), new DatosPrecioProveedor(Enero, 9m, 20m));
        c.PrecioPara(Junio, cantidad)!.Precio.Should().Be(precio);
    }

    [Fact]
    public void Los_descuentos_van_uno_detras_de_otro_y_el_precio_se_reparte_entre_lo_que_contiene()
    {
        // 120 € cada 100 cajas de 12, −10 % −5 % = 102,60 € / 1.200 ud = 0,0855 €.
        var c = Condiciones(Botella(), new CondicionesProveedor(UnidadPrecio: "caja", PrecioPor: 100m), new DatosPrecioProveedor(Enero, 120m, Descuento: 10m, Descuento2: 5m));
        c.Precios.Single().Neto.Should().Be(102.6m);
        c.NetoPorBase(c.Precios.Single(), 12m).Should().Be(0.0855m);
    }

    [Theory]
    [InlineData(0, 0, 3, 3)]
    [InlineData(5, 0, 3, 5)]
    [InlineData(5, 0, 7, 7)]
    [InlineData(0, 4, 5, 8)]
    [InlineData(10, 4, 1, 12)] // el mínimo también se redondea al múltiplo
    [InlineData(10, 4, 0, 12)]
    public void Se_le_pide_lo_que_hace_falta_con_su_minimo_y_sus_multiplos(decimal minimo, decimal multiplo, decimal necesaria, decimal pedida) =>
        Condiciones(Botella(), new CondicionesProveedor(CantidadMinima: minimo, Multiplo: multiplo)).CantidadAPedir(necesaria).Should().Be(pedida);

    [Fact]
    public void Un_precio_nuevo_conserva_el_anterior_en_su_historico_y_los_demas_tramos()
    {
        var c = Condiciones(Botella(), null, new DatosPrecioProveedor(Enero, 10m, PvpRecomendado: 3m), new DatosPrecioProveedor(Enero, 9m, 20m));

        c.FijarPrecio(Marzo, 25m, 9.5m, 2m, 0m, OrigenPrecioCompra.Albaran, "AC-1", Reloj).Valor.Should().BeTrue();

        c.Precios.Should().HaveCount(4);
        c.PrecioPara(Marzo.AddDays(-1), 25m)!.Precio.Should().Be(9m);
        var nuevo = c.PrecioPara(Marzo, 25m)!;
        (nuevo.Precio, nuevo.Descuento, nuevo.CantidadDesde, nuevo.Origen, nuevo.Documento).Should().Be((9.5m, 2m, 20m, OrigenPrecioCompra.Albaran, "AC-1"));
        var otro = c.PrecioPara(Marzo, 1m)!;
        (otro.Desde, otro.Precio, otro.PvpRecomendado, otro.Origen).Should().Be((Marzo, 10m, 3m, OrigenPrecioCompra.Manual));

        // El mismo día se corrige, y si no cambia nada no se toca.
        c.FijarPrecio(Marzo, 25m, 9.4m, 2m, 0m, OrigenPrecioCompra.Manual, null, Reloj).Valor.Should().BeTrue();
        c.FijarPrecio(Junio, 25m, 9.4m, 2m, 0m, OrigenPrecioCompra.Albaran, "AC-2", Reloj).Valor.Should().BeFalse();
        c.Precios.Should().HaveCount(4);
    }

    [Fact]
    public void Un_precio_nuevo_dentro_de_una_oferta_acaba_con_ella()
    {
        var c = Condiciones(Botella(), null, new DatosPrecioProveedor(Enero, 10m), new DatosPrecioProveedor(Marzo, 8m, Hasta: Junio));
        c.FijarPrecio(Marzo.AddDays(9), 1m, 7m, 0m, 0m, OrigenPrecioCompra.Manual, null, Reloj).EsCorrecto.Should().BeTrue();
        c.PrecioPara(Junio, 1m)!.Precio.Should().Be(7m);
        c.PrecioPara(Junio.AddDays(1), 1m)!.Precio.Should().Be(10m);
    }

    [Fact]
    public void Sin_precio_ese_dia_empieza_uno()
    {
        var c = Condiciones(Botella());
        c.FijarPrecio(Enero, 6m, 4m, 0m, 0m, OrigenPrecioCompra.Manual, null, Reloj).Valor.Should().BeTrue();
        c.Precios.Single().CantidadDesde.Should().Be(0m);
        c.FijarPrecio(Marzo, 6m, 0m, 0m, 0m, OrigenPrecioCompra.Manual, null, Reloj).Error.Codigo.Should().Be("proveedores.precio_no_valido");
    }

    [Fact]
    public void Al_guardar_la_lista_los_precios_que_no_cambian_conservan_su_origen()
    {
        var c = Condiciones(Botella(), null, new DatosPrecioProveedor(Enero, 10m));
        c.FijarPrecio(Marzo, 1m, 9m, 0m, 0m, OrigenPrecioCompra.Albaran, "AC-1", Reloj);
        var ids = c.Precios.Select(p => p.Id).ToList();

        c.EstablecerPrecios([new DatosPrecioProveedor(Enero, 10.5m), new DatosPrecioProveedor(Marzo, 9m), new DatosPrecioProveedor(Junio, 12m)], Reloj);

        c.Precios.Select(p => p.Id).Should().StartWith(ids);
        c.Precios.OrderBy(p => p.Desde).Select(p => (p.Precio, p.Origen, p.Documento)).Should()
            .Equal((10.5m, OrigenPrecioCompra.Manual, null), (9m, OrigenPrecioCompra.Albaran, "AC-1"), (12m, OrigenPrecioCompra.Manual, null));
    }

    [Fact]
    public void Si_el_articulo_deja_una_unidad_las_condiciones_pasan_a_la_base_sin_cambiar_lo_que_cuesta()
    {
        var articulo = Botella();
        var c = Condiciones(articulo, new CondicionesProveedor(CantidadMinima: 2m, Multiplo: 1m, UnidadPrecio: "caja"), new DatosPrecioProveedor(Enero, 18m), new DatosPrecioProveedor(Enero, 15m, 10m));
        var antes = articulo.Unidades.ToDictionary(u => u.Unidad, u => u.Factor);
        var neto = c.NetoPorBase(c.PrecioPara(Enero, 1m)!, 12m);
        articulo.Actualizar("BOT", "Botella", TipoProducto.Bien, 2m, 1m, null, "ud", Reloj, unidades: []).EsCorrecto.Should().BeTrue();

        c.AdaptarUnidades(articulo, u => antes.TryGetValue(u, out var f) ? f : null, Reloj);

        (c.UnidadPedido, c.CantidadMinima, c.Multiplo, c.UnidadPrecio, c.PrecioPor).Should().Be(("ud", 24m, 12m, "ud", 12m));
        c.Precios.Select(p => p.CantidadDesde).Should().Equal(0m, 120m);
        c.NetoPorBase(c.PrecioPara(Enero, 1m)!, 1m).Should().Be(neto);
    }

    [Fact]
    public void Las_condiciones_siguen_a_la_unidad_que_cambia_de_nombre()
    {
        var c = Condiciones(Botella(), new CondicionesProveedor(UnidadPrecio: "caja"));
        c.SustituirUnidad("CAJA", "cj");
        (c.UnidadPedido, c.UnidadPrecio).Should().Be(("cj", "cj"));
    }

    [Fact]
    public void Una_variante_nueva_toma_los_proveedores_de_su_plantilla_menos_la_referencia()
    {
        var c = Condiciones(Botella(), new CondicionesProveedor("REF-1", "Botella 75", CantidadMinima: 3m), new DatosPrecioProveedor(Enero, 10m, Descuento: 5m));
        var variante = Botella();
        var copia = c.ParaVariante(variante, Reloj);
        (copia.ProductoId, copia.ProveedorId, copia.Referencia, copia.Descripcion, copia.CantidadMinima).Should().Be((variante.Id, c.ProveedorId, null, "Botella 75", 3m));
        copia.Precios.Single().Neto.Should().Be(9.5m);
        copia.Precios.Single().Id.Should().NotBe(c.Precios.Single().Id);
    }

    [Fact]
    public void La_ultima_compra_es_la_de_fecha_mas_reciente_aunque_se_apunte_antes()
    {
        var c = Condiciones(Botella());
        c.AnotarCompra(Marzo, 24m, 0.0123456m, "Albarán 7");
        c.AnotarCompra(Enero, 12m, 1m, "Albarán 9");
        (c.UltimaCompraFecha, c.UltimaCompraCantidad, c.UltimaCompraPrecio, c.UltimaCompraDocumento).Should().Be((Marzo, 24m, 0.012346m, "Albarán 7"));
        c.AnotarCompra(Marzo, 36m, 2m, "Albarán 10");
        c.UltimaCompraDocumento.Should().Be("Albarán 10");
    }

    [Fact]
    public void El_coste_de_la_ficha_solo_cambia_si_es_otro()
    {
        var botella = Botella();
        botella.CambiarPrecioCompra(1m, Reloj).Should().BeFalse();
        botella.CambiarPrecioCompra(1.23456m, Reloj).Should().BeTrue();
        botella.PrecioCompra.Should().Be(1.2346m);
    }

    private static OfertaProveedor Oferta(decimal? precio, int plazo, bool habitual = false) =>
        new(Guid.Empty, Guid.NewGuid(), habitual, null, "ud", 1m, 1m, precio, plazo);

    [Fact]
    public void La_mejor_oferta_es_la_mas_barata_o_la_mas_rapida()
    {
        var rapida = Oferta(5m, 2);
        var barata = Oferta(4m, 10);
        CondicionesCompra.Mejor([rapida, barata], CriterioProveedor.Precio).Should().Be(barata);
        CondicionesCompra.Mejor([barata, rapida], CriterioProveedor.Plazo).Should().Be(rapida);
        CondicionesCompra.Mejor([], CriterioProveedor.Precio).Should().BeNull();
    }

    [Fact]
    public void Sin_precio_o_sin_plazo_no_se_puede_ser_la_mejor_y_a_igualdad_gana_el_habitual()
    {
        var conDatos = Oferta(5m, 7);
        CondicionesCompra.Mejor([Oferta(null, 1), conDatos], CriterioProveedor.Precio).Should().Be(conDatos);
        CondicionesCompra.Mejor([Oferta(1m, 0), conDatos], CriterioProveedor.Plazo).Should().Be(conDatos);
        var habitual = Oferta(5m, 7, true);
        CondicionesCompra.Mejor([conDatos, habitual], CriterioProveedor.Precio).Should().Be(habitual);
    }
}
