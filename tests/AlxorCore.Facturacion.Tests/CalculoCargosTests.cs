using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>Los cargos y abonos que entran en el precio de la mercancía, los que solo son coste y los que van aparte.</summary>
public class CalculoCargosTests
{
    private static readonly MedidasDeLinea Caja = new(KilosPorUnidad: 5m, UnidadesPorBulto: 4m, UnidadesPorPale: 80m);

    private static LineaParaCargos Linea(decimal cantidad, decimal? precio, decimal descuento = 0m, MedidasDeLinea? medidas = null, string descripcion = "Tomate") =>
        new(descripcion, cantidad, precio, descuento, medidas ?? Caja);

    private static DatosCargo EnElPrecio(decimal valor, CalculoCargo calculo = CalculoCargo.Importe, RepartoCargo reparto = RepartoCargo.PorImporte, BaseCargo @base = BaseCargo.Neto, bool esAbono = false, bool porDefecto = false) =>
        new("Transporte", valor, "IVA21", calculo, esAbono, DestinoCargo.EnElPrecio, reparto, @base, porDefecto);

    private static DatosCargo Coste(decimal valor, CalculoCargo calculo = CalculoCargo.Importe, BaseCargo @base = BaseCargo.Neto) =>
        new("Comisión", valor, "IVA21", calculo, false, DestinoCargo.SoloCoste, RepartoCargo.PorImporte, @base);

    private static decimal[] Suma(IReadOnlyList<LineaParaCargos> lineas, params DatosCargo[] cargos) => CalculoCargos.Repartir(lineas, cargos).Valor.PorLinea.Select(l => CalculoCargos.EnElPrecio(l)).ToArray();

    /// <summary>Lo que cobra de más cada línea, con su descuento.</summary>
    private static decimal DeMas(IReadOnlyList<LineaParaCargos> lineas, decimal[] suma) => lineas.Select((l, i) => (l with { Precio = l.Precio + suma[i] }).Neto - l.Neto).Sum();

    [Fact]
    public void Un_importe_se_reparte_al_centimo()
    {
        var iguales = new[] { Linea(1m, 10m), Linea(1m, 10m), Linea(1m, 10m) };
        Suma(iguales, EnElPrecio(10m)).Should().Equal(3.34m, 3.33m, 3.33m);

        // Con cantidades y descuentos que no dan exactos, lo que se cobra de más sigue siendo lo que se reparte.
        var raras = new[] { Linea(7m, 3.33m, 12.5m), Linea(11m, 0.77m), Linea(3m, 19.99m, 5m) };
        DeMas(raras, Suma(raras, EnElPrecio(25.01m))).Should().Be(25.01m);
    }

    [Theory]
    [InlineData(RepartoCargo.PorImporte, 80, 20)]
    [InlineData(RepartoCargo.PorKilos, 40, 60)]
    [InlineData(RepartoCargo.PorUnidades, 50, 50)]
    [InlineData(RepartoCargo.PorBultos, 20, 80)]
    public void Se_reparte_entre_lo_que_se_diga(RepartoCargo reparto, decimal primera, decimal segunda)
    {
        var lineas = new[] { Linea(10m, 8m, medidas: new(2m, 4m, null)), Linea(10m, 2m, medidas: new(3m, 1m, null)) };

        Suma(lineas, EnElPrecio(100m, reparto: reparto)).Select(s => s * 10m).Should().Equal(primera, segunda);
    }

    [Fact]
    public void Lo_que_se_cobra_por_kilo_bulto_pale_o_unidad_entra_limpio_del_descuento()
    {
        var linea = new[] { Linea(40m, 100m, 10m) };

        DeMas(linea, Suma(linea, EnElPrecio(0.10m, CalculoCargo.PorKilo))).Should().Be(20m, "200 kg");
        DeMas(linea, Suma(linea, EnElPrecio(2m, CalculoCargo.PorBulto))).Should().Be(20m, "10 bultos");
        DeMas(linea, Suma(linea, EnElPrecio(30m, CalculoCargo.PorPale))).Should().Be(15m, "medio palé");
        DeMas(linea, Suma(linea, EnElPrecio(0.25m, CalculoCargo.PorUnidad))).Should().Be(10m);
    }

    [Fact]
    public void Un_tanto_por_ciento_va_sobre_el_neto_el_bruto_o_lo_acumulado()
    {
        var linea = new[] { Linea(10m, 100m, 10m) }; // bruto 1000, neto 900

        DeMas(linea, Suma(linea, EnElPrecio(10m, CalculoCargo.Porcentaje))).Should().Be(90m);
        DeMas(linea, Suma(linea, EnElPrecio(10m, CalculoCargo.Porcentaje, @base: BaseCargo.Bruto))).Should().Be(100m);
        DeMas(linea, Suma(linea, EnElPrecio(50m), EnElPrecio(10m, CalculoCargo.Porcentaje))).Should().Be(140m);
        DeMas(linea, Suma(linea, EnElPrecio(50m), EnElPrecio(10m, CalculoCargo.Porcentaje, @base: BaseCargo.Acumulado))).Should().Be(145m, "50 y el 10 % de 950");
        DeMas(linea, Suma(linea, EnElPrecio(10m, CalculoCargo.Porcentaje, esAbono: true))).Should().Be(-90m);
    }

    [Fact]
    public void El_que_solo_es_coste_no_toca_el_precio_y_va_sobre_lo_que_paga_el_cliente()
    {
        var r = CalculoCargos.Repartir([Linea(10m, 100m)], [Coste(2m, CalculoCargo.Porcentaje), EnElPrecio(50m)]).Valor.PorLinea.Single();

        CalculoCargos.EnElPrecio(r).Should().Be(5m);
        CalculoCargos.EnElCoste(r).Should().Be(2.1m, "el 2 % de 105");
        r.Select(c => (c.Orden, c.Destino)).Should().BeEquivalentTo(new[] { (1, DestinoCargo.SoloCoste), (2, DestinoCargo.EnElPrecio) });
    }

    [Fact]
    public void Con_el_precio_pactado_en_otra_unidad_se_puede_volver_a_ella()
    {
        // 1,20 €/kg en cajas de 7,3 kg.
        var linea = Linea(3m, 8.76m) with { FactorPrecio = 7.3m };
        var precio = 8.76m + Suma([linea], EnElPrecio(1m)).Single();

        Redondeo.PrecioLinea(Redondeo.PrecioLinea(precio / 7.3m) * 7.3m).Should().Be(precio);
        (linea with { Precio = precio }).Neto.Should().Be(27.28m, "26,28 y 1 de transporte");
    }

    [Fact]
    public void Si_la_ficha_no_dice_lo_que_hace_falta_se_explica_y_los_de_siempre_solo_avisan()
    {
        var lineas = new[] { Linea(10m, 1m), Linea(10m, 1m, medidas: new(null, 1m, null), descripcion: "Caja sin peso") };

        var puesto = CalculoCargos.Repartir(lineas, [EnElPrecio(0.1m, CalculoCargo.PorKilo)]);
        puesto.Error.Codigo.Should().Be("cargo.falta_medida");
        puesto.Error.Mensaje.Should().Be("La ficha de «Caja sin peso» no indica lo que pesa, necesario para «Transporte».");
        CalculoCargos.Repartir(lineas, [EnElPrecio(10m, reparto: RepartoCargo.PorKilos)]).Error.Codigo.Should().Be("cargo.falta_medida");

        var deSiempre = CalculoCargos.Repartir(lineas, [EnElPrecio(0.1m, CalculoCargo.PorKilo, porDefecto: true)]).Valor;
        deSiempre.PorLinea.Select(l => l.Count).Should().Equal(1, 0);
        deSiempre.Avisos.Should().ContainSingle().Which.Should().EndWith("«Transporte». No se ha aplicado.");
    }

    [Fact]
    public void Un_abono_no_deja_el_precio_por_debajo_de_cero()
    {
        CalculoCargos.Repartir([Linea(10m, 1m)], [EnElPrecio(2m, CalculoCargo.PorUnidad, esAbono: true)]).Error.Codigo.Should().Be("cargo.precio_negativo");

        var deSiempre = CalculoCargos.Repartir([Linea(10m, 1m)], [EnElPrecio(2m, CalculoCargo.PorUnidad, esAbono: true, porDefecto: true)]).Valor;
        deSiempre.PorLinea.Single().Should().BeEmpty();
        deSiempre.Avisos.Should().ContainSingle();
    }

    [Fact]
    public void Los_de_siempre_solo_entran_en_lo_que_se_escribe_en_el_documento()
    {
        var lineas = new[] { Linea(1m, 10m) with { DeAqui = false }, Linea(1m, 10m) };

        Suma(lineas, EnElPrecio(1m, CalculoCargo.PorUnidad, porDefecto: true)).Should().Equal([0m, 1m], "la primera ya los trae en su precio");
        Suma(lineas, EnElPrecio(1m, CalculoCargo.PorUnidad)).Should().Equal(1m, 1m);
    }

    [Fact]
    public void No_entran_en_un_servicio_y_sin_mercancia_hay_que_ponerlos_aparte()
    {
        var servicio = new LineaParaCargos("Montaje", 1m, 50m, 0m, null);

        Suma([servicio, Linea(1m, 10m)], EnElPrecio(6m)).Should().Equal(0m, 6m);
        CalculoCargos.Repartir([servicio], [EnElPrecio(6m)]).Error.Codigo.Should().Be("cargo.sin_mercancia");
        CalculoCargos.Repartir([servicio], [EnElPrecio(6m, porDefecto: true)]).Valor.PorLinea.Single().Should().BeEmpty();
        CalculoCargos.Repartir([Linea(1m, null)], [EnElPrecio(6m)]).EsCorrecto.Should().BeTrue("entrará cuando tenga precio");
    }

    [Fact]
    public void Los_que_van_aparte_cuentan_bultos_y_pales_enteros()
    {
        var lineas = new[] { Linea(10m, 1m), Linea(40m, 1m) }; // 3 bultos y 10; 0,125 palés y 0,5

        IReadOnlyList<CargoAparte> Aparte(CalculoCargo calculo) => CalculoCargos.Aparte([new DatosCargo("Envases", 2m, "IVA21", calculo)], lineas);
        Aparte(CalculoCargo.PorBulto).Single().Should().Match<CargoAparte>(c => c.Cantidad == 13m && c.Importe == 26m && c.ConceptoConMedida == "Envases (por bulto)");
        Aparte(CalculoCargo.PorPale).Single().Cantidad.Should().Be(1m, "caben todos en uno");
        Aparte(CalculoCargo.PorKilo).Single().Importe.Should().Be(500m);
        Aparte(CalculoCargo.PorUnidad).Single().Importe.Should().Be(100m);
    }

    [Fact]
    public void Los_que_van_aparte_se_aplican_en_su_orden_y_los_fijos_solo_una_vez()
    {
        DatosCargo[] cargos =
        [
            new("Portes", 20m, "IVA21"),
            new("Seguro", 10m, "IVA21", CalculoCargo.Porcentaje, Base: BaseCargo.Acumulado),
            new("Campaña", 5m, "IVA21", CalculoCargo.Porcentaje, EsAbono: true),
        ];

        CalculoCargos.Aparte(cargos, [Linea(10m, 10m)]).Select(c => c.Importe).Should().Equal(20m, 12m, -5m);
        CalculoCargos.Aparte(cargos, [Linea(10m, 10m)], seCobra: _ => false).Select(c => c.Importe).Should().Equal(10m, -5m);
    }

    [Fact]
    public void Cada_cargo_necesita_un_concepto_y_un_valor_que_tenga_sentido()
    {
        static string Codigo(string concepto, decimal valor, CalculoCargo calculo = CalculoCargo.Importe) => DatosCargo.Crear(concepto, valor, "IVA21", calculo, false).Error.Codigo;

        Codigo("  ", 1m).Should().Be("cargo.concepto_obligatorio");
        Codigo(new string('x', 201), 1m).Should().Be("cargo.concepto_largo");
        Codigo("Portes", -5m).Should().Be("cargo.valor_invalido");
        Codigo("Recargo", 150m, CalculoCargo.Porcentaje).Should().Be("cargo.porcentaje_invalido");
        Codigo("Portes", 5m, (CalculoCargo)99).Should().Be("cargo.no_valido");
        DatosCargo.Crear("Portes", 150m, null, CalculoCargo.Importe, false).Valor.CodigoIva.Should().Be("IVA21");
    }
}
