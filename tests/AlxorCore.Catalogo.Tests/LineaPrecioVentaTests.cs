using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>Precios de venta de una tarifa: fechas, tramos por cantidad, unidad y su histórico.</summary>
public class LineaPrecioVentaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Enero = new(2026, 1, 1);
    private static readonly DateOnly Marzo = new(2026, 3, 1);
    private static readonly DateOnly Junio = new(2026, 6, 1);
    private static readonly Tarifa Pvp = Tarifa.Crear(Guid.NewGuid(), new FichaTarifa("PVP"), Reloj).Valor;

    private static Producto Botella(params DatosUnidadArticulo[] unidades) =>
        Producto.Crear(Guid.NewGuid(), "BOT", "Botella", TipoProducto.Bien, 2m, 1m, null, "ud", Reloj, unidades: unidades).Valor;

    private static Producto EnCajas() => Botella(new DatosUnidadArticulo("caja", 12m, null, null));

    private static LineaPrecioVenta Linea(params DatosPrecioVenta[] precios)
    {
        var l = LineaPrecioVenta.DeArticulo(Pvp, EnCajas(), Reloj);
        l.EstablecerPrecios(precios, ProcesoPrecio.Manual, Reloj).EsCorrecto.Should().BeTrue();
        return l;
    }

    private static string Fallo(params DatosPrecioVenta[] precios) => LineaPrecioVenta.DeFamilia(Pvp, null, Reloj).EstablecerPrecios(precios, ProcesoPrecio.Manual, Reloj).Error.Codigo;

    [Fact]
    public void Es_de_un_articulo_de_una_familia_o_de_todos()
    {
        var articulo = Botella();
        var suya = LineaPrecioVenta.DeArticulo(Pvp, articulo, Reloj);
        (suya.Ambito, suya.ProductoId, suya.Unidad, suya.PrecioPor).Should().Be((AmbitoPrecio.Articulo, articulo.Id, "ud", 1m));
        LineaPrecioVenta.DeFamilia(Pvp, Guid.NewGuid(), Reloj).Ambito.Should().Be(AmbitoPrecio.Familia);
        LineaPrecioVenta.DeFamilia(Pvp, null, Reloj).Ambito.Should().Be(AmbitoPrecio.Todos);
    }

    [Fact]
    public void Rechaza_precios_que_no_valen()
    {
        Fallo().Should().Be("precio_venta.sin_precio");
        Fallo(new DatosPrecioVenta()).Should().Be("precio_venta.sin_precio");
        Fallo(new DatosPrecioVenta(-1m)).Should().Be("precio_venta.precio_no_valido");
        Fallo(new DatosPrecioVenta(10m, Variacion: 1m)).Should().Be("precio_venta.precio_y_variacion");
        Fallo(new DatosPrecioVenta(10m, 101m)).Should().Be("precio_venta.descuento_no_valido");
        Fallo(new DatosPrecioVenta(10m, -5m)).Should().Be("precio_venta.descuento_no_valido");
        Fallo(new DatosPrecioVenta(Descuento: -1000m)).Should().Be("precio_venta.recargo_no_valido");
        Fallo(new DatosPrecioVenta(10m, CantidadDesde: -1m)).Should().Be("precio_venta.cantidad_negativa");
        Fallo(new DatosPrecioVenta(10m, Desde: Marzo, Hasta: Enero)).Should().Be("precio_venta.vigencia_no_valida");
        Fallo(new DatosPrecioVenta(10m, Desde: Enero), new DatosPrecioVenta(9m, Desde: Enero)).Should().Be("precio_venta.precio_repetido");
        Fallo(new DatosPrecioVenta(10m, Desde: Enero), new DatosPrecioVenta(9m, Desde: Enero, Hasta: Marzo, CantidadDesde: 5m)).Should().Be("precio_venta.vigencia_distinta");
    }

    [Fact]
    public void Manda_la_lista_que_empezo_la_ultima_y_su_tramo()
    {
        var l = Linea(
            new DatosPrecioVenta(10m), new DatosPrecioVenta(9m, CantidadDesde: 100m),
            new DatosPrecioVenta(11m, Desde: Marzo),
            new DatosPrecioVenta(8m, Desde: Junio, Hasta: Junio.AddDays(9)));

        l.PrecioPara(Enero, 1m)!.Precio.Should().Be(10m);
        l.PrecioPara(Enero, 100m)!.Precio.Should().Be(9m);
        l.PrecioPara(Marzo, 100m)!.Precio.Should().Be(11m);
        l.PrecioPara(Junio, 1m)!.Precio.Should().Be(8m);
        l.PrecioPara(Junio.AddDays(10), 1m)!.Precio.Should().Be(11m, "acabada la oferta vuelve el precio anterior");
    }

    [Fact]
    public void Por_debajo_del_primer_tramo_no_tiene_precio()
    {
        var l = Linea(new DatosPrecioVenta(9m, CantidadDesde: 100m));

        l.PrecioPara(Enero, 99m).Should().BeNull();
        l.PrecioPara(Enero, 100m)!.Precio.Should().Be(9m);
    }

    [Theory]
    [InlineData(null, 10, 0, 100, 10)] // 10 % de descuento sobre la ficha
    [InlineData(null, -10, 0, 110, 0)] // el recargo va en el precio
    [InlineData(null, 0, -5, 95, 0)]
    [InlineData(null, 10, 5, 105, 10)]
    [InlineData(null, 0, -500, 0, 0)] // nunca por debajo de cero
    [InlineData(80, 5, 0, 80, 5)]
    public void Aplica_el_precio_o_el_cambio_sobre_el_de_partida(int? precio, int descuento, int variacion, int esperado, int descuentoEsperado)
    {
        var l = Linea(new DatosPrecioVenta(precio, descuento, variacion));

        l.Precios.Single().Aplicar(100m).Should().Be(((decimal)esperado, (decimal)descuentoEsperado));
    }

    [Fact]
    public void Pone_la_unidad_del_articulo_y_la_cantidad_a_la_que_se_refiere_el_precio()
    {
        var articulo = EnCajas();
        var l = LineaPrecioVenta.DeArticulo(Pvp, articulo, Reloj);

        l.EstablecerUnidad(articulo, " CAJA ", 100m, Reloj).EsCorrecto.Should().BeTrue();
        (l.Unidad, l.PrecioPor).Should().Be(("caja", 100m));
        l.EstablecerUnidad(articulo, null, 1m, Reloj).EsCorrecto.Should().BeTrue();
        l.Unidad.Should().Be("ud");
        l.EstablecerUnidad(articulo, "saco", 1m, Reloj).Error.Codigo.Should().Be("precio_venta.unidad_desconocida");
        l.EstablecerUnidad(articulo, "caja", 0m, Reloj).Error.Codigo.Should().Be("precio_venta.precio_por_no_valido");
    }

    [Fact]
    public void Si_el_articulo_deja_la_unidad_el_precio_cuesta_lo_mismo_en_la_base()
    {
        var articulo = EnCajas();
        var l = LineaPrecioVenta.DeArticulo(Pvp, articulo, Reloj);
        l.EstablecerUnidad(articulo, "caja", 1m, Reloj);
        l.EstablecerPrecios([new DatosPrecioVenta(24m), new DatosPrecioVenta(20m, CantidadDesde: 10m)], ProcesoPrecio.Manual, Reloj);

        articulo.Actualizar("BOT", "Botella", TipoProducto.Bien, 2m, 1m, null, "ud", Reloj, unidades: []).EsCorrecto.Should().BeTrue();
        l.AdaptarUnidad(articulo, u => u == "caja" ? 12m : null, Reloj);

        (l.Unidad, l.PrecioPor).Should().Be(("ud", 12m));
        l.Precios.Select(p => (p.Precio, p.CantidadDesde)).Should().Equal((24m, 0m), (20m, 120m));
    }

    private static (DateOnly?, string?) Poner(LineaPrecioVenta l, DateOnly desde, DateOnly? hasta, params DatosPrecioVenta[] tramos)
    {
        var r = l.PonerLista(desde, hasta, tramos, ProcesoPrecio.Modificacion, Reloj);
        return r.EsCorrecto ? (r.Valor, null) : (null, r.Error.Codigo);
    }

    [Fact]
    public void Poner_una_lista_nueva_deja_los_precios_de_antes_hasta_ese_dia()
    {
        var l = Linea(new DatosPrecioVenta(10m), new DatosPrecioVenta(9m, CantidadDesde: 100m));

        Poner(l, Marzo, null, new DatosPrecioVenta(9.5m, CantidadDesde: 100m), new DatosPrecioVenta(11m)).Should().Be((Marzo, null));

        l.PrecioPara(Marzo.AddDays(-1), 1m)!.Precio.Should().Be(10m);
        l.ListaDe(Marzo).Select(p => (p.Precio, p.CantidadDesde, p.Proceso)).Should().Equal((11m, 0m, ProcesoPrecio.Modificacion), (9.5m, 100m, ProcesoPrecio.Modificacion));
        l.Precios.Should().HaveCount(4);
    }

    [Fact]
    public void Una_oferta_termina_y_vuelve_el_precio_y_un_precio_nuevo_espera_a_que_acabe()
    {
        var l = Linea(new DatosPrecioVenta(10m));

        Poner(l, Marzo, Marzo.AddDays(9), new DatosPrecioVenta(8m)).Should().Be((Marzo, null));
        Poner(l, Marzo.AddDays(2), null, new DatosPrecioVenta(12m)).Should().Be((Marzo.AddDays(10), null));

        l.PrecioPara(Marzo.AddDays(9), 1m)!.Precio.Should().Be(8m);
        l.PrecioPara(Marzo.AddDays(10), 1m)!.Precio.Should().Be(12m);
        l.SiguienteLista(Enero).Should().Be(Marzo);
    }

    [Fact]
    public void Poner_los_mismos_precios_no_cambia_nada_y_repetir_dia_los_sustituye()
    {
        var l = Linea(new DatosPrecioVenta(10m), new DatosPrecioVenta(9m, CantidadDesde: 100m));

        Poner(l, Marzo, null, new DatosPrecioVenta(10m), new DatosPrecioVenta(9m, CantidadDesde: 100m)).Should().Be((null, null));
        Poner(l, Marzo, Junio, new DatosPrecioVenta(10m), new DatosPrecioVenta(9m, CantidadDesde: 100m)).Should().Be((null, null), "una oferta al mismo precio no es una oferta");
        Poner(l, Marzo, null, new DatosPrecioVenta(11m)).Should().Be((Marzo, null));
        Poner(l, Marzo, null, new DatosPrecioVenta(12m)).Should().Be((Marzo, null));
        l.ListaDe(Marzo).Select(p => p.Precio).Should().Equal(12m);
        Poner(l, Marzo, Junio, new DatosPrecioVenta(5m)).Should().Be((null, "precio_venta.oferta_sobre_precio"));
        Poner(l, Junio, null).Should().Be((null, "precio_venta.sin_precio"));
        Poner(l, Junio, null, new DatosPrecioVenta(-1m)).Should().Be((null, "precio_venta.precio_no_valido"));
        l.Precios.Should().HaveCount(3);
    }

    [Fact]
    public void Se_pasa_a_una_cantidad_mayor_sin_cambiar_lo_que_cuesta()
    {
        var l = Linea(new DatosPrecioVenta(0.5m), new DatosPrecioVenta(0.4m, CantidadDesde: 24m), new DatosPrecioVenta(Variacion: 0.1m, Desde: Marzo));

        l.AmpliarUnidad("caja", 12m, 10m, 1m, Reloj);
        (l.Unidad, l.PrecioPor).Should().Be(("caja", 10m));
        l.Precios.Select(p => (p.Precio, p.Variacion, p.CantidadDesde)).Should().Equal((60m, 0m, 0m), (48m, 0m, 2m), (null, 12m, 0m));

        l.AmpliarUnidad("ud", 1m, 1m, 12m, Reloj);
        l.Unidad.Should().Be("caja", "a una menor perdería decimales");
    }

    [Fact]
    public void Al_guardar_otra_vez_lo_que_no_cambia_conserva_de_donde_salio()
    {
        var l = LineaPrecioVenta.DeArticulo(Pvp, Botella(), Reloj);
        l.EstablecerPrecios([new DatosPrecioVenta(10m), new DatosPrecioVenta(9m, CantidadDesde: 10m)], ProcesoPrecio.Importacion, Reloj);

        l.EstablecerPrecios([new DatosPrecioVenta(10m), new DatosPrecioVenta(8m, CantidadDesde: 10m)], ProcesoPrecio.Manual, Reloj);

        l.Precios.Select(p => (p.Precio, p.Proceso)).Should().Equal((10m, ProcesoPrecio.Importacion), (8m, ProcesoPrecio.Manual));
    }

    [Fact]
    public void La_copia_lleva_los_precios_que_valen_y_los_futuros()
    {
        var l = Linea(
            new DatosPrecioVenta(10m), new DatosPrecioVenta(11m, Desde: Enero), new DatosPrecioVenta(12m, Desde: Junio),
            new DatosPrecioVenta(5m, Desde: Enero.AddDays(5), Hasta: Enero.AddDays(9)), new DatosPrecioVenta(7m, Desde: Marzo, Hasta: Marzo.AddDays(5)));
        var otra = Tarifa.Crear(Pvp.GrupoId, new FichaTarifa("Otra"), Reloj).Valor;

        var copia = l.ParaTarifa(otra, Marzo, Reloj)!;

        copia.TarifaId.Should().Be(otra.Id);
        copia.ProductoId.Should().Be(l.ProductoId);
        copia.Precios.OrderBy(p => p.Desde).ThenBy(p => p.Hasta).Select(p => p.Precio).Should().Equal(11m, 7m, 12m);
        copia.Precios.Should().OnlyContain(p => p.Proceso == ProcesoPrecio.Copia);
        Linea(new DatosPrecioVenta(5m, Desde: Enero, Hasta: Marzo)).ParaTarifa(otra, Junio, Reloj).Should().BeNull();
    }

    [Fact]
    public void El_historico_apunta_lo_puesto_lo_cambiado_y_lo_quitado()
    {
        var ana = new AutorCambio(Guid.NewGuid(), "Ana");
        var l = Linea(new DatosPrecioVenta(10m), new DatosPrecioVenta(9m, CantidadDesde: 10m));
        CambioPrecioVenta.Entre(l, FotoPrecios.Vacia, FotoPrecios.De(l), ProcesoPrecio.Manual, ana, Reloj.AhoraUtc)
            .Should().HaveCount(2).And.OnlyContain(c => c.DescuentoAnterior == null && c.UnidadNueva == "ud" && c.Usuario == "Ana" && c.TarifaId == Pvp.Id);

        var antes = FotoPrecios.De(l);
        l.EstablecerPrecios([new DatosPrecioVenta(10m), new DatosPrecioVenta(8m, 5m, CantidadDesde: 10m)], ProcesoPrecio.Manual, Reloj);
        var cambio = CambioPrecioVenta.Entre(l, antes, FotoPrecios.De(l), ProcesoPrecio.Manual, ana, Reloj.AhoraUtc).Should().ContainSingle().Subject;
        (cambio.CantidadDesde, cambio.PrecioAnterior, cambio.PrecioNuevo, cambio.DescuentoNuevo).Should().Be((10m, 9m, 8m, 5m));

        CambioPrecioVenta.Entre(l, FotoPrecios.De(l), FotoPrecios.De(l), ProcesoPrecio.Manual, ana, Reloj.AhoraUtc).Should().BeEmpty();
        CambioPrecioVenta.Entre(l, FotoPrecios.De(l), FotoPrecios.Vacia, ProcesoPrecio.Manual, ana, Reloj.AhoraUtc).Should().HaveCount(2).And.OnlyContain(c => c.DescuentoNuevo == null && c.UnidadNueva == null);
    }

    [Fact]
    public void Un_precio_nuevo_dice_a_cual_sustituye()
    {
        CambioPrecioVenta Puesto(LineaPrecioVenta linea, DatosPrecioVenta nuevo)
        {
            var antes = FotoPrecios.De(linea);
            linea.EstablecerPrecios([.. linea.Precios.Select(p => p.Datos), nuevo], ProcesoPrecio.Manual, Reloj);
            return CambioPrecioVenta.Entre(linea, antes, FotoPrecios.De(linea), ProcesoPrecio.Manual, new AutorCambio(null, null), Reloj.AhoraUtc).Should().ContainSingle().Subject;
        }

        // El que valdría ese día: acabada la oferta, el de siempre.
        var l = Linea(new DatosPrecioVenta(10m), new DatosPrecioVenta(6m, Desde: Enero, Hasta: Marzo.AddDays(-1)));
        var c = Puesto(l, new DatosPrecioVenta(12m, Desde: Marzo));
        (c.Desde, c.Sustituye, c.PrecioAnterior, c.UnidadAnterior, c.PrecioNuevo).Should().Be((Marzo, true, 10m, "ud", 12m));
        Puesto(l, new DatosPrecioVenta(5m, Desde: Enero.AddDays(3), Hasta: Enero.AddDays(4))).PrecioAnterior.Should().Be(6m);

        // Un tramo nuevo sustituye al de menos cantidad; el que empieza cuando no había ninguno, a nada.
        c = Puesto(Linea(new DatosPrecioVenta(10m), new DatosPrecioVenta(9m, CantidadDesde: 10m)), new DatosPrecioVenta(8m, CantidadDesde: 50m));
        (c.CantidadDesde, c.Sustituye, c.PrecioAnterior).Should().Be((50m, true, 9m));
        c = Puesto(Linea(new DatosPrecioVenta(10m, Desde: Marzo)), new DatosPrecioVenta(8m, Desde: Enero, Hasta: Enero.AddDays(9)));
        (c.Sustituye, c.DescuentoAnterior, c.PrecioNuevo).Should().Be((false, null, 8m));
    }

    [Fact]
    public void Cuanto_cambia_un_precio_se_mide_a_igual_cantidad()
    {
        static PrecioRegistradoDto P(decimal? precio, decimal dto = 0m, string unidad = "ud", decimal por = 1m, decimal variacion = 0m) => new(precio, variacion, dto, unidad, por);
        static decimal? Factor(string u) => u switch { "ud" => 1m, "caja" => 12m, _ => null };

        PrecioRegistradoDto.Cambio(P(10m), P(11m), Factor).Should().Be(10m);
        PrecioRegistradoDto.Cambio(P(10m), P(10m, 5m), Factor).Should().Be(-5m);
        PrecioRegistradoDto.Cambio(P(1m), P(12.6m, unidad: "caja"), Factor).Should().Be(5m);
        PrecioRegistradoDto.Cambio(P(1m), P(1000m, por: 1000m), Factor).Should().Be(0m);
        PrecioRegistradoDto.Cambio(P(null, 10m), P(null, 19m), Factor).Should().Be(-10m);
        // Sobre el precio de la ficha, con un importe o en una unidad que ya no existe no se sabe.
        PrecioRegistradoDto.Cambio(P(10m), P(null, 5m), Factor).Should().BeNull();
        PrecioRegistradoDto.Cambio(P(null, variacion: 1m), P(null, variacion: 2m), Factor).Should().BeNull();
        PrecioRegistradoDto.Cambio(P(10m, unidad: "palé"), P(10m), Factor).Should().BeNull();
        PrecioRegistradoDto.Cambio(P(10m, unidad: "palé"), P(11m, unidad: "palé"), Factor).Should().Be(10m);
        PrecioRegistradoDto.Cambio(null, P(10m), Factor).Should().BeNull();
        PrecioRegistradoDto.Cambio(P(0m), P(10m), Factor).Should().BeNull();
    }

    [Fact]
    public void Cambiar_solo_la_unidad_tambien_queda_en_el_historico()
    {
        var articulo = EnCajas();
        var l = LineaPrecioVenta.DeArticulo(Pvp, articulo, Reloj);
        l.EstablecerPrecios([new DatosPrecioVenta(10m)], ProcesoPrecio.Manual, Reloj);
        var antes = FotoPrecios.De(l);
        l.EstablecerUnidad(articulo, "caja", 1m, Reloj);

        var c = CambioPrecioVenta.Entre(l, antes, FotoPrecios.De(l), ProcesoPrecio.Manual, new AutorCambio(null, null), Reloj.AhoraUtc).Should().ContainSingle().Subject;
        (c.UnidadAnterior, c.UnidadNueva, c.PrecioAnterior, c.PrecioNuevo).Should().Be(("ud", "caja", 10m, 10m));
    }
}
