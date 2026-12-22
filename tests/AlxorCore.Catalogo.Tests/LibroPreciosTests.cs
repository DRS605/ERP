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
    public void La_escala_dice_desde_que_cantidad_cambia_el_precio()
    {
        var t = Nueva(new FichaTarifa("Mayorista"));
        var familia = Con(LineaPrecioVenta.DeFamilia(t, Vinos, Reloj), new DatosPrecioVenta(Descuento: 5m), new DatosPrecioVenta(Descuento: 5m, CantidadDesde: 3m));
        var suya = LineaPrecioVenta.DeArticulo(t, _producto, Reloj);
        suya.EstablecerUnidad(_producto, "caja", 1m, Reloj);
        Con(suya, new DatosPrecioVenta(48m, CantidadDesde: 2m), new DatosPrecioVenta(42m, CantidadDesde: 10m));

        // Dos cajas son 12 botellas. Por debajo, el de su familia; las 3 unidades de la familia no cambian nada.
        Libro(Hoja(t, familia, suya)).Escala(Vino).Select(e => (e.Desde, e.Precio.Neto)).Should().Equal((0m, 9.5m), (12m, 8m), (60m, 7m));
        Libro().Escala(Vino).Select(e => (e.Desde, e.Precio.Neto)).Should().Equal((0m, 10m));
    }

    [Fact]
    public void El_precio_vuelve_exacto_a_la_unidad_y_al_IVA_en_los_que_esta_puesto()
    {
        var t = Nueva(new FichaTarifa("PVP", PreciosConIva: true));
        var suya = LineaPrecioVenta.DeArticulo(t, _producto, Reloj);
        suya.EstablecerUnidad(_producto, "caja", 1000m, Reloj);
        var hoja = Hoja(t, Con(suya, new DatosPrecioVenta(1234.95m, 5m)));

        var p = Libro(hoja).Precio(Vino, 1m);
        (p.Unidad, p.PrecioPor).Should().Be(("caja", 1000m));
        p.Por(6000m, 21m).Should().Be((1234.95m, 1173.2025m));
        p.Por(6000m, 21m, 0.5m).Precio.Should().Be(2469.9m);

        // «Tarifa menos 10 %» va en la unidad de la tarifa.
        var especial = Nueva(new FichaTarifa("Especial"));
        var deTodos = Con(LineaPrecioVenta.DeFamilia(especial, null, Reloj), new DatosPrecioVenta(Descuento: 10m));
        var suyo = new LibroPrecios([hoja], Arbol, Hoy, [Hoja(especial, deTodos)]).Precio(Vino, 1m);
        (suyo.Unidad, suyo.PrecioPor, suyo.Por(6000m, 21m).Precio).Should().Be(("caja", 1000m, 1234.95m));
        Libro().Precio(Vino, 1m).Unidad.Should().BeNull();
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

    private static Tarifa Especial(bool tipo = false, FichaPreciosEspeciales? ficha = null) =>
        Tarifa.Especial(Grupo, tipo ? DuenoPrecios.Tipo(Guid.NewGuid()) : DuenoPrecios.Cliente(Guid.NewGuid()), null, ficha ?? new FichaPreciosEspeciales(), Reloj).Valor;

    private static LibroPrecios ConEspeciales(LibroPrecios.Hoja[] especiales, params LibroPrecios.Hoja[] hojas) => new(hojas, Arbol, Hoy, especiales);

    private static LibroPrecios.Hoja DeCliente(Tarifa t, params LineaPrecioVenta[] lineas) => new(t, OrigenPrecioVenta.Cliente, 1m, lineas);

    [Fact]
    public void Un_precio_especial_fijo_va_por_delante_de_la_tarifa()
    {
        var suyo = Especial();
        var tarifa = Nueva(new FichaTarifa("VIP"));
        var fijo = Con(LineaPrecioVenta.DeArticulo(suyo, _producto, Reloj), new DatosPrecioVenta(7m, 5m));
        var deTarifa = Con(LineaPrecioVenta.DeArticulo(tarifa, _producto, Reloj), new DatosPrecioVenta(9m, 10m));

        var p = ConEspeciales([DeCliente(suyo, fijo)], Hoja(tarifa, deTarifa)).Precio(Vino, 1m);
        (p.Precio, p.Descuento, p.Neto, p.Origen, p.TarifaId, p.Sobre).Should().Be((7m, 5m, 6.65m, OrigenPrecioVenta.Cliente, suyo.Id, (string?)null));
    }

    [Fact]
    public void El_del_cliente_va_antes_que_el_de_su_tipo_aunque_sea_mas_general()
    {
        var cliente = Especial();
        var tipo = Especial(tipo: true);
        var todos = Con(LineaPrecioVenta.DeFamilia(cliente, null, Reloj), new DatosPrecioVenta(Descuento: 3m));
        var articulo = Con(LineaPrecioVenta.DeArticulo(tipo, _producto, Reloj), new DatosPrecioVenta(6m));
        var deTipo = new LibroPrecios.Hoja(tipo, OrigenPrecioVenta.TipoCliente, 1m, [articulo]);

        ConEspeciales([DeCliente(cliente, todos), deTipo]).Precio(Vino, 1m).Neto.Should().Be(9.7m);
        var p = ConEspeciales([DeCliente(cliente), deTipo]).Precio(Vino, 1m);
        (p.Neto, p.Origen).Should().Be((6m, OrigenPrecioVenta.TipoCliente));
    }

    [Fact]
    public void Un_descuento_especial_se_aplica_sobre_el_precio_de_su_tarifa()
    {
        var tarifa = Nueva(new FichaTarifa("VIP"));
        var deTarifa = Con(LineaPrecioVenta.DeArticulo(tarifa, _producto, Reloj), new DatosPrecioVenta(8m, 10m), new DatosPrecioVenta(7m, 10m, CantidadDesde: 100m));

        // Se suma: 10 % y después 5 % son 14,5 %.
        var suma = Especial();
        var linea = Con(LineaPrecioVenta.DeFamilia(suma, Vinos, Reloj), new DatosPrecioVenta(Descuento: 5m));
        var p = ConEspeciales([DeCliente(suma, linea)], Hoja(tarifa, deTarifa)).Precio(Vino, 1m);
        (p.Precio, p.Descuento, p.Neto, p.Sobre, p.Origen).Should().Be((8m, 14.5m, 6.84m, "VIP", OrigenPrecioVenta.Cliente));
        ConEspeciales([DeCliente(suma, linea)], Hoja(tarifa, deTarifa)).Precio(Vino, 100m).Precio.Should().Be(7m, "el tramo de la tarifa cuenta");

        // O lo sustituye.
        var sustituye = Especial(ficha: new FichaPreciosEspeciales(SumaDescuentos: false));
        var otra = Con(LineaPrecioVenta.DeFamilia(sustituye, Vinos, Reloj), new DatosPrecioVenta(Descuento: 5m));
        ConEspeciales([DeCliente(sustituye, otra)], Hoja(tarifa, deTarifa)).Precio(Vino, 1m).Descuento.Should().Be(5m);
    }

    [Fact]
    public void Un_recargo_o_un_importe_especial_cambia_el_precio_y_conserva_el_descuento_de_la_tarifa()
    {
        var tarifa = Nueva(new FichaTarifa("VIP"));
        var deTarifa = Con(LineaPrecioVenta.DeArticulo(tarifa, _producto, Reloj), new DatosPrecioVenta(8m, 10m));
        var suyo = Especial();
        var recargo = Con(LineaPrecioVenta.DeFamilia(suyo, null, Reloj), new DatosPrecioVenta(Descuento: -25m));
        var p = ConEspeciales([DeCliente(suyo, recargo)], Hoja(tarifa, deTarifa)).Precio(Vino, 1m);
        (p.Precio, p.Descuento, p.Neto).Should().Be((10m, 10m, 9m));

        var porCaja = LineaPrecioVenta.DeArticulo(suyo, _producto, Reloj);
        porCaja.EstablecerUnidad(_producto, "caja", 1m, Reloj);
        Con(porCaja, new DatosPrecioVenta(Variacion: -3m)); // 0,50 € menos por unidad
        ConEspeciales([DeCliente(suyo, porCaja)], Hoja(tarifa, deTarifa)).Precio(Vino, 1m).Precio.Should().Be(7.5m);
    }

    [Fact]
    public void Un_descuento_especial_sin_tarifa_se_aplica_sobre_la_ficha()
    {
        var suyo = Especial(ficha: new FichaPreciosEspeciales(PermiteCambiarPrecio: false));
        var linea = Con(LineaPrecioVenta.DeFamilia(suyo, null, Reloj), new DatosPrecioVenta(Descuento: 5m));

        var p = ConEspeciales([DeCliente(suyo, linea)]).Precio(Vino, 1m);
        (p.Precio, p.Descuento, p.Neto, p.Sobre, p.PermiteCambiar).Should().Be((10m, 5m, 9.5m, (string?)null, false));
    }

    [Fact]
    public void Un_precio_especial_en_otra_divisa_sin_cambio_se_avisa_y_no_se_aplica()
    {
        var suyo = Especial(ficha: new FichaPreciosEspeciales(Divisa: "USD"));
        var fijo = Con(LineaPrecioVenta.DeArticulo(suyo, _producto, Reloj), new DatosPrecioVenta(12m));
        LibroPrecios Con_(decimal? tasa) => ConEspeciales([new LibroPrecios.Hoja(suyo, OrigenPrecioVenta.Cliente, tasa, [fijo])]);

        Con_(0.5m).Precio(Vino, 1m).Precio.Should().Be(6m);
        var sin = Con_(null).Precio(Vino, 1m);
        (sin.Precio, sin.Origen, sin.FaltaCambio).Should().Be((10m, OrigenPrecioVenta.Catalogo, "USD"));
    }
}
