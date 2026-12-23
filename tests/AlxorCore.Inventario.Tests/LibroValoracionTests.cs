using AlxorCore.Inventario.Aplicacion;
using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Inventario.Tests;

/// <summary>Lo que vale cada movimiento, por qué se hizo y cómo se deja a cero lo que está en negativo (AL6b).</summary>
public class LibroValoracionTests
{
    private static List<(decimal Coste, decimal Importe)> Anotar(LibroValoracion libro, params (decimal Cantidad, decimal? Coste)[] pasos) =>
        pasos.Select(p => libro.Anotar(new PasoValoracion(p.Cantidad, p.Coste))).Select(m => (m.Coste, m.Importe)).ToList();

    [Fact]
    public void En_medio_lo_que_sale_se_valora_al_medio_y_lo_que_queda_es_lo_que_suma()
    {
        var libro = new LibroValoracion(MetodoValoracion.Pmp, 2.5m);

        Anotar(libro, (100m, 2m), (-30m, null), (70m, 4m), (-10m, null)).Should().Equal((2m, 200m), (2m, -60m), (4m, 280m), (3m, -30m));
        libro.Ahora.Should().Be(new ExistenciasValoradas(130m, 390m, 3m));
        libro.Valor.Should().Be(200m - 60m + 280m - 30m);
    }

    [Fact]
    public void En_FIFO_una_salida_cuesta_lo_que_costaron_las_capas_que_gasta()
    {
        var libro = new LibroValoracion(MetodoValoracion.Fifo, 0m);

        // 100 a 2 y 20 a 3: 260 € entre 120. Las 15 que faltan salen a 3 y las pone la entrada siguiente.
        Anotar(libro, (100m, 2m), (50m, 3m), (-120m, null), (-45m, null), (20m, 5m)).Should().Equal((2m, 200m), (3m, 150m), (2.1667m, -260m), (3m, -135m), (5m, 100m));
        libro.Ahora.Should().Be(new ExistenciasValoradas(5m, 25m, 5m));
    }

    [Fact]
    public void Con_la_ultima_compra_cambia_el_valor_de_lo_que_ya_habia()
    {
        var libro = new LibroValoracion(MetodoValoracion.UltimaCompra, 1m);

        var importes = Anotar(libro, (10m, 2m), (10m, 5m)).Sum(m => m.Importe);

        importes.Should().Be(70m);
        libro.Valor.Should().Be(100m, "las diez primeras valen ahora a 5: 30 € que no entraron con ningún movimiento");
    }

    [Theory]
    [InlineData(TipoMovimientoInventario.Entrada, OrigenesMovimiento.AlbaranCompra, "Recepción de compra", ClaseMovimiento.Compra)]
    [InlineData(TipoMovimientoInventario.Entrada, null, "Recepción de compra", ClaseMovimiento.Compra)]
    [InlineData(TipoMovimientoInventario.Entrada, OrigenesMovimiento.OrdenFabricacion, "Montaje", ClaseMovimiento.Fabricado)]
    [InlineData(TipoMovimientoInventario.Entrada, null, "Montaje", ClaseMovimiento.Fabricado)]
    [InlineData(TipoMovimientoInventario.Salida, null, "Montaje", ClaseMovimiento.Componente)]
    [InlineData(TipoMovimientoInventario.Salida, OrigenesMovimiento.Clasificacion, "Clasificación de partida", ClaseMovimiento.Componente)]
    [InlineData(TipoMovimientoInventario.Entrada, OrigenesMovimiento.DocumentoAlmacen, "Existencias iniciales", ClaseMovimiento.OtraEntrada)]
    [InlineData(TipoMovimientoInventario.Salida, OrigenesMovimiento.DocumentoAlmacen, "Rotura", ClaseMovimiento.Baja)]
    [InlineData(TipoMovimientoInventario.Salida, null, null, ClaseMovimiento.Baja)]
    [InlineData(TipoMovimientoInventario.Venta, OrigenesMovimiento.Factura, "Venta", ClaseMovimiento.Venta)]
    [InlineData(TipoMovimientoInventario.DevolucionVenta, null, null, ClaseMovimiento.Venta)]
    [InlineData(TipoMovimientoInventario.Consumo, null, null, ClaseMovimiento.Consumo)]
    [InlineData(TipoMovimientoInventario.Ajuste, OrigenesMovimiento.DocumentoAlmacen, "Diferencia de inventario", ClaseMovimiento.Regularizacion)]
    [InlineData(TipoMovimientoInventario.TraspasoEntrada, null, "Traspaso", ClaseMovimiento.TraspasoEntrada)]
    [InlineData(TipoMovimientoInventario.TraspasoSalida, null, "Traspaso", ClaseMovimiento.TraspasoSalida)]
    public void Cada_movimiento_va_a_su_clase(TipoMovimientoInventario tipo, string? origen, string? motivo, ClaseMovimiento esperada) =>
        ClasesDeMovimiento.De(tipo, origen, motivo).Should().Be(esperada);

    // ------------------------------------------------------------------------------ Lo que está en negativo

    private static readonly Guid Articulo = Guid.NewGuid();
    private static readonly Guid Almacen = Guid.NewGuid();

    private static ExistenciaDto Hay(decimal cantidad, string? lote = null) => new(Articulo, Almacen, "General", null, null, cantidad, lote);

    private static List<(string? Lote, decimal Queda)> Arreglar(bool compensar, params ExistenciaDto[] hay) =>
        ExistenciasNegativas.Arreglar(hay, compensar, e => e.Lote switch { "PRONTO" => new DateOnly(2026, 1, 1), "TARDE" => new DateOnly(2027, 1, 1), _ => null }).Select(l => (l.Lote, l.Cantidad)).ToList();

    [Fact]
    public void Lo_que_falta_se_descuenta_de_los_lotes_que_antes_caducan()
    {
        Arreglar(true, Hay(-12m), Hay(10m, "TARDE"), Hay(8m, "PRONTO"), Hay(5m, "SINFECHA"))
            .Should().Equal((null, 0m), ("PRONTO", 0m), ("TARDE", 6m));
    }

    [Fact]
    public void Lo_que_no_se_puede_descontar_se_deja_a_cero_sin_mas()
    {
        Arreglar(true, Hay(-12m), Hay(8m, "PRONTO")).Should().Equal((null, 0m), ("PRONTO", 0m));
        Arreglar(false, Hay(-12m), Hay(8m, "PRONTO")).Should().Equal((null, 0m));
    }
}
