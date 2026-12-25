using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Gastos.Aplicacion;
using AlxorCore.Gastos.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Compras.Tests;

/// <summary>Lo que las facturas suman o restan al coste con el que ha entrado la mercancía de un albarán.</summary>
public sealed class AjustesDeCosteTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Vega = Guid.NewGuid();
    private static readonly DateOnly Dia = new(2026, 8, 3);
    private static readonly MonedaDocumento Dolar = new("USD", 0.9m, false);

    private static AlbaranCompra Albaran(MonedaDocumento? moneda, params (string Nombre, decimal Cantidad, decimal Precio, decimal Kilos, CargoDeLinea[] Conceptos)[] lineas) =>
        AlbaranCompra.Crear(Empresa, new ProveedorDelAlbaran(Guid.NewGuid(), "Plásticos del Sur"), Dia, 7, moneda ?? MonedaDocumento.Euro, lineas.Select(l =>
            new DatosLineaAlbaran(new DatosLineaCompra(Guid.NewGuid(), l.Nombre, l.Cantidad, l.Precio) { Medidas = new MedidasDeLinea(l.Kilos, 1m, null), Conceptos = l.Conceptos })).ToList(), Reloj, "AC").Valor;

    private static DatosLineaGasto Linea(string descripcion, decimal cantidad, decimal precio, OrigenLineaGasto? origen = null, string iva = "IVA21") =>
        new(descripcion, cantidad, precio, new ImpuestoDeLinea(iva, iva == "IVA21" ? 21m : 0m)) { Origen = origen };

    private static DatosLineaGasto DelAlbaran(AlbaranCompra a, int linea, decimal cantidad, decimal precio) =>
        Linea(a.Lineas[linea].Descripcion, cantidad, precio, new OrigenLineaGasto(a.Id, a.Lineas[linea].Id, null, null, null, a.NumeroCompleto));

    private static GastoDto Factura(DatosLineaGasto[] lineas, Guid? proveedor = null, MonedaDocumento? moneda = null)
    {
        var gasto = Gasto.RegistrarFactura(Empresa, new DatosFacturaCompra("Compra", Dia, lineas) { ProveedorId = proveedor, Moneda = moneda ?? MonedaDocumento.Euro }, Reloj);
        gasto.EsCorrecto.Should().BeTrue();
        return GastoDto.Desde(gasto.Valor);
    }

    /// <summary>Una factura del proveedor con líneas del albarán, apuntadas en él.</summary>
    private static GastoDto Facturado(AlbaranCompra a, MonedaDocumento? moneda, params (int Linea, decimal Cantidad, decimal Precio)[] lineas)
    {
        var factura = Factura([.. lineas.Select(l => DelAlbaran(a, l.Linea, l.Cantidad, l.Precio))], moneda: moneda);
        a.Facturar(factura.Id, [.. lineas.Select(l => new LineaDeAlbaranAFacturar(a.Lineas[l.Linea], l.Cantidad))]).EsCorrecto.Should().BeTrue();
        return factura;
    }

    private static List<(string Linea, OrigenAjusteCoste Origen, decimal Importe)> Ajustes(AlbaranCompra a, params GastoDto[] facturas) =>
        AjustesDeCoste.De(a, [], facturas).Select(x => (a.Lineas.First(l => l.Id == x.LineaId).Descripcion, x.Origen, x.Importe)).ToList();

    [Fact]
    public void Sin_diferencias_no_hay_ajustes_y_un_centimo_es_del_redondeo()
    {
        var a = Albaran(null, ("Film", 3m, 0.335m, 1m, []));
        Ajustes(a, Facturado(a, null, (0, 3m, 0.334m))).Should().BeEmpty("1,00 € frente a 1,01 €");
        a.CosteDeEntrada(a.Lineas[0]).Should().Be(0.335m);
    }

    [Fact]
    public void Facturado_en_partes_suma_la_diferencia_de_cada_factura()
    {
        var a = Albaran(null, ("Film", 100m, 1m, 1m, []), ("Caja", 10m, 5m, 1m, []));
        var una = Facturado(a, null, (0, 60m, 1.1m), (1, 10m, 5m));
        var otra = Facturado(a, null, (0, 40m, 0.9m));

        Ajustes(a, una, otra).Should().Equal(("Film", OrigenAjusteCoste.Precio, 6m), ("Film", OrigenAjusteCoste.Precio, -4m));
        a.AjustarCoste(AjustesDeCoste.De(a, [], [una, otra])).Should().BeTrue();
        a.CosteDeEntrada(a.Lineas[0]).Should().Be(1.02m);
        a.AjustarCoste(AjustesDeCoste.De(a, [], [una, otra])).Should().BeFalse("con las mismas facturas da lo mismo");
        a.AjustarCoste([]).Should().BeTrue();
        a.CosteDeEntrada(a.Lineas[0]).Should().Be(1m);
    }

    [Fact]
    public void En_divisa_el_coste_es_el_del_cambio_de_la_factura()
    {
        var a = Albaran(Dolar, ("Film", 100m, 2m, 1m, []));
        var factura = Facturado(a, new MonedaDocumento("USD", 0.95m, false), (0, 100m, 2m));

        Ajustes(a, factura).Should().Equal(("Film", OrigenAjusteCoste.Precio, 10m));
        a.AjustarCoste(AjustesDeCoste.De(a, [], [factura]));
        a.CosteDeEntrada(a.Lineas[0]).Should().Be(1.9m, "180 € al recibir y 190 € al facturar, entre 100");
    }

    [Fact]
    public void Un_concepto_de_otro_acreedor_se_reparte_como_estaba_previsto()
    {
        CargoDeLinea[] Flete(decimal porUnidad) => [new CargoDeLinea("Flete", DestinoCargo.SoloCoste, porUnidad, 1) { Acreedor = new AcreedorCargo(Vega, "Transportes Vega") }];
        var a = Albaran(null, ("Film", 100m, 1m, 1m, Flete(0.3m)), ("Caja", 10m, 5m, 1m, Flete(1m)));
        var otro = Guid.NewGuid();

        // Una línea de 60 € liquida los 40 € de este albarán y otros 20 € de otro.
        var factura = Factura([Linea("Portes de agosto", 1m, 90m) with
        {
            Liquida = [new ConceptoLiquidado(OrigenConceptoAcreedor.Recepcion, otro, "AC2026/00001", Dia, "Flete", DestinoCargo.SoloCoste, 20m, Reloj.AhoraUtc),
                new ConceptoLiquidado(OrigenConceptoAcreedor.Recepcion, a.Id, a.NumeroCompleto, Dia, "Flete", DestinoCargo.SoloCoste, 40m, Reloj.AhoraUtc)],
        }], Vega);

        Ajustes(a, factura).Should().Equal([("Film", OrigenAjusteCoste.Acreedor, 15m), ("Caja", OrigenAjusteCoste.Acreedor, 5m)], "cuesta 60 € y se esperaban 40 €");
        a.AjustarCoste(AjustesDeCoste.De(a, [], [factura]));
        a.CosteDeEntrada(a.Lineas[1]).Should().Be(6.5m);
    }

    [Fact]
    public void Un_gasto_imputado_se_reparte_al_centimo_entre_los_albaranes_y_sus_articulos()
    {
        var a = Albaran(null, ("Film", 1m, 1m, 1m, []), ("Caja", 1m, 1m, 1m, []), ("Bolsa", 1m, 1m, 0m, []));
        var (b, c) = (Guid.NewGuid(), Guid.NewGuid());
        ImputacionCoste Entre(RepartoCargo reparto) => new(reparto, [new(b, "AC2026/00005", Dia, 2m), new(a.Id, a.NumeroCompleto, Dia, 2m), new(c, "AC2026/00009", Dia, 2m)]);
        var factura = Factura([Linea("Arancel", 1m, 100m, iva: "NOSUJETO") with { Imputa = Entre(RepartoCargo.PorKilos) }]);

        var imputa = factura.Lineas[0].Imputa!;
        new[] { b, a.Id, c, Guid.NewGuid() }.Select(x => imputa.ParteDe(x, 100m)).Should().Equal(33.33m, 33.34m, 33.33m, 0m);
        Ajustes(a, factura).Should().Equal(("Film", OrigenAjusteCoste.Imputacion, 16.67m), ("Caja", OrigenAjusteCoste.Imputacion, 16.67m));
        Ajustes(a, Factura([Linea("Descarga", 1m, 30m, iva: "NOSUJETO") with { Imputa = Entre(RepartoCargo.PorUnidades) }])).Select(x => x.Importe).Should().Equal(3.33m, 3.34m, 3.33m);
    }

    [Fact]
    public void El_impuesto_que_no_se_deduce_es_mas_coste()
    {
        var a = Albaran(null, ("Film", 100m, 1m, 1m, []));
        var factura = Factura([DelAlbaran(a, 0, 100m, 1.2m) with { PorcentajeDeducible = 0m }]);
        a.Facturar(factura.Id, [new LineaDeAlbaranAFacturar(a.Lineas[0], 100m)]);

        Ajustes(a, factura).Should().Equal(("Film", OrigenAjusteCoste.Precio, 20m), ("Film", OrigenAjusteCoste.Impuesto, 25.2m));
    }

    /// <summary>Una rectificativa de las líneas de una factura: por diferencias, lo que cambia; por sustitución, como quedan.</summary>
    private static GastoDto Rectificativa(GastoDto factura, MetodoRectificacionCompra metodo, CausaRectificacionCompra causa, params (int Linea, decimal Cantidad, decimal Precio)[] lineas)
    {
        var suyas = lineas.Select(l => Linea(factura.Lineas[l.Linea].Descripcion, l.Cantidad, l.Precio) with { Rectifica = new LineaRectificada(factura.Id, factura.Lineas[l.Linea].Id) }).ToArray();
        // Por sustitución haría falta la factura entera para restarla: aquí solo se miran sus líneas.
        return Factura([.. suyas.Select(l => metodo == MetodoRectificacionCompra.Diferencias ? l : l with { Rectifica = null })]) with
        {
            Rectificacion = new RectificacionCompra(metodo, causa, ClaveRectificacionCompra.R1, null, [new FacturaRectificada(factura.Id, "F-1", Dia)]),
        } is var r ? r with { Lineas = [.. r.Lineas.Select((l, i) => l with { Rectifica = suyas[i].Rectifica })] } : null!;
    }

    [Fact]
    public void Lo_que_rebaja_el_precio_abarata_la_mercancia_y_lo_que_se_devuelve_no()
    {
        var a = Albaran(null, ("Film", 100m, 1m, 1m, []));
        var factura = Facturado(a, null, (0, 100m, 1.1m));
        List<(decimal Importe, Guid De)> Con(params GastoDto[] rectificativas) => AjustesDeCoste.De(a, [], [factura], rectificativas).Select(x => (x.Importe, x.FacturaId)).ToList();

        var devolucion = Rectificativa(factura, MetodoRectificacionCompra.Sustitucion, CausaRectificacionCompra.DevolucionMercancia, (0, 90m, 1.1m));
        Con(devolucion).Should().Equal([(10m, factura.Id)], "lo que se queda cuesta lo mismo");

        var precio = Rectificativa(factura, MetodoRectificacionCompra.Sustitucion, CausaRectificacionCompra.DiferenciaPrecio, (0, 100m, 1.05m));
        Con(precio).Should().Equal((10m, factura.Id), (-5m, precio.Id));

        // Otra rectificativa puede corregir la línea de la primera.
        var otra = Rectificativa(precio, MetodoRectificacionCompra.Sustitucion, CausaRectificacionCompra.CalidadMercancia, (0, 100m, 1m));
        Con(precio, otra).Should().Equal((10m, factura.Id), (-5m, precio.Id), (-5m, otra.Id));
    }

    [Fact]
    public void El_coste_no_baja_de_cero_y_anular_el_albaran_quita_los_ajustes()
    {
        var a = Albaran(null, ("Film", 10m, 1m, 1m, []));
        a.AjustarCoste([new AjusteDeCoste(a.Lineas[0].Id, OrigenAjusteCoste.Concepto, "Descuento de campaña", -15m, Guid.NewGuid(), "FC2026/00001")]);
        a.CosteDeEntrada(a.Lineas[0]).Should().Be(0m);

        a.Anular("Devuelto entero", Reloj.AhoraUtc).EsCorrecto.Should().BeTrue();
        a.AjustesDeCoste.Should().BeEmpty();
    }
}
