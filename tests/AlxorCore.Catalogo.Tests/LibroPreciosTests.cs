using AlxorCore.Catalogo.Aplicacion;
using AlxorCore.Catalogo.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>Qué precio le toca a un artículo con las tarifas de un cliente.</summary>
public class LibroPreciosTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Hoy = new(2026, 6, 1);
    private static readonly Guid Grupo = Guid.NewGuid();
    private static readonly Guid Bebidas = Guid.NewGuid();
    private static readonly Guid Vinos = Guid.NewGuid();
    private static readonly Dictionary<Guid, Guid?> Arbol = new() { [Bebidas] = null, [Vinos] = Bebidas };

    private readonly Producto _producto = Producto.Crear(Grupo, "VIN", "Vino", TipoProducto.Bien, 10m, 6m, "IVA21", "ud", Reloj, unidades: [new DatosUnidadArticulo("caja", 6m, null, null)]).Valor;

    private ProductoDto Vino => ProductoDto.Desde(_producto, CatalogoIva.Estandar) with { FamiliaId = Vinos };

    private static Tarifa Nueva(FichaTarifa ficha) => Tarifa.Crear(Grupo, ficha, Reloj).Valor;

    private static LineaPrecioVenta Con(LineaPrecioVenta linea, params DatosPrecioVenta[] precios)
    {
        linea.EstablecerPrecios(precios, ProcesoPrecio.Manual, Reloj).EsCorrecto.Should().BeTrue();
        return linea;
    }

    private static LibroPrecios.Hoja Hoja(Tarifa t, params LineaPrecioVenta[] lineas) => new(t, OrigenPrecioVenta.Tarifa, 1m, lineas);

    private static LibroPrecios Libro(params LibroPrecios.Hoja[] hojas) => new(hojas, Arbol, Hoy);

    [Fact]
    public void Sin_tarifa_es_el_de_la_ficha()
    {
        var p = Libro().Precio(Vino, 1m);

        (p.Precio, p.Descuento, p.Neto, p.NetoConIva, p.Origen, p.PermiteCambiar).Should().Be((10m, 0m, 10m, 12.1m, OrigenPrecioVenta.Catalogo, true));
    }

    [Fact]
    public void Manda_el_articulo_luego_su_familia_mas_cercana_y_al_final_todos()
    {
        var t = Nueva(new FichaTarifa("Mayorista"));
        var todos = Con(LineaPrecioVenta.DeFamilia(t, null, Reloj), new DatosPrecioVenta(Descuento: 5m));
        var bebidas = Con(LineaPrecioVenta.DeFamilia(t, Bebidas, Reloj), new DatosPrecioVenta(Descuento: 10m));
        var vinos = Con(LineaPrecioVenta.DeFamilia(t, Vinos, Reloj), new DatosPrecioVenta(Descuento: 15m));
        var suya = Con(LineaPrecioVenta.DeArticulo(t, _producto, Reloj), new DatosPrecioVenta(8m, 2m));

        Libro(Hoja(t, todos)).Precio(Vino, 1m).Descuento.Should().Be(5m);
        Libro(Hoja(t, todos, bebidas)).Precio(Vino, 1m).Descuento.Should().Be(10m);
        Libro(Hoja(t, todos, bebidas, vinos)).Precio(Vino, 1m).Descuento.Should().Be(15m);
        var p = Libro(Hoja(t, todos, bebidas, vinos, suya)).Precio(Vino, 1m);
        (p.Precio, p.Descuento, p.Neto, p.Ambito, p.TarifaNombre).Should().Be((8m, 2m, 7.84m, AmbitoPrecio.Articulo, "Mayorista"));
    }

    [Fact]
    public void La_variante_toma_el_precio_de_su_articulo_plantilla()
    {
        var t = Nueva(new FichaTarifa("T"));
        var dePlantilla = Con(LineaPrecioVenta.DeArticulo(t, _producto, Reloj), new DatosPrecioVenta(8m));
        var variante = Vino with { Id = Guid.NewGuid(), ProductoPadreId = _producto.Id };

        Libro(Hoja(t, dePlantilla)).Precio(variante, 1m).Precio.Should().Be(8m);
    }

    [Fact]
    public void Si_no_llega_al_tramo_se_mira_la_linea_siguiente()
    {
        var t = Nueva(new FichaTarifa("T"));
        var suya = Con(LineaPrecioVenta.DeArticulo(t, _producto, Reloj), new DatosPrecioVenta(7m, CantidadDesde: 100m));
        var todos = Con(LineaPrecioVenta.DeFamilia(t, null, Reloj), new DatosPrecioVenta(Descuento: 5m));

        Libro(Hoja(t, suya, todos)).Precio(Vino, 99m).Neto.Should().Be(9.5m);
        Libro(Hoja(t, suya, todos)).Precio(Vino, 100m).Neto.Should().Be(7m);
        Libro(Hoja(t, suya)).Precio(Vino, 1m).Origen.Should().Be(OrigenPrecioVenta.Catalogo);
    }

    [Fact]
    public void Si_la_tarifa_del_cliente_no_lo_tiene_vale_la_siguiente()
    {
        var suya = Nueva(new FichaTarifa("VIP"));
        var general = Nueva(new FichaTarifa("PVP", EsDefecto: true));
        var linea = Con(LineaPrecioVenta.DeArticulo(general, _producto, Reloj), new DatosPrecioVenta(9m));

        var p = Libro(Hoja(suya), new LibroPrecios.Hoja(general, OrigenPrecioVenta.TarifaDefecto, 1m, [linea])).Precio(Vino, 1m);
        (p.Precio, p.Origen, p.TarifaId).Should().Be((9m, OrigenPrecioVenta.TarifaDefecto, general.Id));
    }

    [Fact]
    public void Un_precio_por_cajas_se_reparte_en_su_unidad_base()
    {
        var t = Nueva(new FichaTarifa("T", PermiteCambiarPrecio: false));
        var linea = LineaPrecioVenta.DeArticulo(t, _producto, Reloj);
        linea.EstablecerUnidad(_producto, "caja", 1m, Reloj);
        Con(linea, new DatosPrecioVenta(48m), new DatosPrecioVenta(42m, CantidadDesde: 10m));

        var p = Libro(Hoja(t, linea)).Precio(Vino, 60m); // 10 cajas
        (p.Precio, p.CantidadDesde, p.PermiteCambiar).Should().Be((7m, 60m, false));
        Libro(Hoja(t, linea)).Precio(Vino, 59m).Precio.Should().Be(8m);
    }

    [Fact]
    public void Un_precio_por_miles_guarda_seis_decimales()
    {
        var t = Nueva(new FichaTarifa("T"));
        var linea = LineaPrecioVenta.DeArticulo(t, _producto, Reloj);
        linea.EstablecerUnidad(_producto, "ud", 1000m, Reloj);
        Con(linea, new DatosPrecioVenta(1.2345m));

        Libro(Hoja(t, linea)).Precio(Vino, 1m).Precio.Should().Be(0.001235m);
    }

    [Fact]
    public void Con_IVA_incluido_da_el_precio_sin_el()
    {
        var t = Nueva(new FichaTarifa("Tienda", PreciosConIva: true));
        var fijo = Con(LineaPrecioVenta.DeArticulo(t, _producto, Reloj), new DatosPrecioVenta(9.95m));
        var p = Libro(Hoja(t, fijo)).Precio(Vino, 1m);
        p.Precio.Should().Be(8.22314m);
        p.NetoConIva.Should().Be(9.95m);

        // 1 € menos con IVA son 12,10 − 1 = 11,10 €.
        var menos = Con(LineaPrecioVenta.DeFamilia(t, null, Reloj), new DatosPrecioVenta(Variacion: -1m));
        Libro(Hoja(t, menos)).Precio(Vino, 1m).NetoConIva.Should().Be(11.1m);
    }

    [Fact]
    public void En_otra_divisa_se_pasa_a_euros_y_sin_cambio_se_avisa()
    {
        var t = Nueva(new FichaTarifa("Export", Divisa: "USD"));
        var linea = Con(LineaPrecioVenta.DeArticulo(t, _producto, Reloj), new DatosPrecioVenta(12m, 10m));
        var p = Libro(new LibroPrecios.Hoja(t, OrigenPrecioVenta.Tarifa, 0.9m, [linea])).Precio(Vino, 1m);
        (p.Precio, p.Descuento, p.Neto, p.FaltaCambio).Should().Be((10.8m, 10m, 9.72m, (string?)null));

        var sin = Libro(new LibroPrecios.Hoja(t, OrigenPrecioVenta.Tarifa, null, [linea])).Precio(Vino, 1m);
        (sin.Precio, sin.Origen, sin.FaltaCambio).Should().Be((10m, OrigenPrecioVenta.Catalogo, "USD"));

        // Un descuento sobre la ficha no necesita el tipo de cambio.
        var descuento = Con(LineaPrecioVenta.DeFamilia(t, null, Reloj), new DatosPrecioVenta(Descuento: 20m));
        Libro(new LibroPrecios.Hoja(t, OrigenPrecioVenta.Tarifa, null, [descuento])).Precio(Vino, 1m).Neto.Should().Be(8m);
    }
}
