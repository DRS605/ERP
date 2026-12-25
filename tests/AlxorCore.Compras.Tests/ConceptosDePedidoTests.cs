using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Resultados;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Compras.Tests;

/// <summary>C2: los conceptos adicionales de un pedido de compra, en el precio, en el coste o aparte, de una línea o de todo el pedido.</summary>
public sealed class ConceptosDePedidoTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Fecha = new(2026, 8, 1);
    private static readonly MedidasDeLinea Caja = new(10m, 1m, 40m);

    private static DatosLineaPedidoCompra Linea(string descripcion, decimal cantidad, decimal precio, Guid? id = null, MedidasDeLinea? medidas = null, decimal descuento = 0m) =>
        new(Guid.NewGuid(), descripcion, cantidad, precio, Descuento: descuento) { LineaId = id, NuevoId = id is null ? Guid.NewGuid() : null, CodigoIva = "IVA21", Medidas = medidas ?? Caja };

    private static DatosConceptoPedido Concepto(string nombre, decimal valor, DestinoCargo destino = DestinoCargo.Aparte, CalculoCargo calculo = CalculoCargo.Importe, bool abono = false, Guid? linea = null, bool enCoste = false,
        Guid? id = null, RepartoCargo reparto = RepartoCargo.PorImporte, bool porDefecto = false) =>
        new(id, new DatosCargo(nombre, valor, "IVA21", calculo, abono, destino, reparto, BaseCargo.Neto, porDefecto) { LineaId = linea, Detalle = new DetalleCargo { EnCoste = enCoste } });

    private static PedidoCompra Pedido(IReadOnlyList<DatosLineaPedidoCompra> lineas, params DatosConceptoPedido[] conceptos)
    {
        var repartidos = ConceptosDePedido.Repartir(lineas, conceptos, null);
        repartidos.EsCorrecto.Should().BeTrue();
        var p = PedidoCompra.Crear(Guid.NewGuid(), Guid.NewGuid(), "Suministros Ebro SL", Fecha, 7, null, repartidos.Valor.Lineas, Reloj, "PC").Valor;
        p.EstablecerConceptos(conceptos).EsCorrecto.Should().BeTrue();
        p.Confirmar().EsCorrecto.Should().BeTrue();
        return p;
    }

    /// <summary>Las líneas del pedido, como vuelven de la pantalla: con el precio del proveedor.</summary>
    private static List<DatosLineaPedidoCompra> Lineas(PedidoCompra p) => p.Lineas.Select(l =>
        new DatosLineaPedidoCompra(l.ProductoId, l.Descripcion, l.Cantidad, l.PrecioSinConceptos, l.Unidad, l.FactorUnidad, l.Descuento, l.Descuento2) { LineaId = l.Id, CodigoIva = l.CodigoIva, Medidas = l.Medidas }).ToList();

    private static List<DatosConceptoPedido> Conceptos(PedidoCompra p) => p.Conceptos.Select(c => new DatosConceptoPedido(c.Id, c.Datos())).ToList();

    private static Error? Cambiar(PedidoCompra p, IReadOnlyList<DatosLineaPedidoCompra> lineas, IReadOnlyList<DatosConceptoPedido> conceptos)
    {
        var repartidos = ConceptosDePedido.Repartir(lineas, conceptos, p);
        if (repartidos.EsFallo)
        {
            return repartidos.Error;
        }

        var r = p.CambiarLineas(repartidos.Valor.Lineas);
        r = r.EsFallo ? r : p.EstablecerConceptos(conceptos);
        return r.EsFallo ? r.Error : null;
    }

    [Fact]
    public void Aparte_suma_al_pedido_y_no_toca_los_precios()
    {
        var a = Linea("Tomate", 10m, 20m);
        var p = Pedido([a, Linea("Pepino", 5m, 40m)], Concepto("Envases", 1.5m, calculo: CalculoCargo.PorBulto, linea: a.SuId), Concepto("Portes", 45m), Concepto("Campaña", 5m, calculo: CalculoCargo.Porcentaje, abono: true));

        p.Lineas.Should().OnlyContain(l => l.PrecioUnitario == l.PrecioSinConceptos && l.CosteUnitario == l.PrecioNeto);
        (p.NetoLineas, p.Total).Should().Be((400m, 440m), "15 de envases, 45 de portes y 20 menos por la campaña");
        PedidoDto.Desde(p).Conceptos.Select(c => (c.Concepto, c.Cantidad, c.Importe, c.Fijado)).Should().Equal(("Envases", 10m, 15m, false), ("Portes", 1m, 45m, false), ("Campaña", 1m, -20m, false));
    }

    [Fact]
    public void En_el_precio_lo_sube_y_guarda_el_del_proveedor()
    {
        var p = Pedido([Linea("Tomate", 10m, 20m, descuento: 10m), Linea("Pepino", 5m, 40m)], Concepto("Portes", 38m, DestinoCargo.EnElPrecio));

        p.Total.Should().Be(418m);
        p.Lineas.Select(l => l.PrecioSinConceptos).Should().Equal(20m, 40m);
        p.Lineas[0].PrecioUnitario.Should().BeApproximately(22m, 0.000001m, "le tocan 18 € de portes, que con el 10 % de descuento son 20 en el precio");
        PedidoDto.Desde(p).Conceptos.Single().Importe.Should().Be(38m);
    }

    [Fact]
    public void Lo_que_factura_otro_solo_sube_el_coste_de_entrada()
    {
        var p = Pedido([Linea("Tomate", 10m, 20m), Linea("Pepino", 5m, 40m)], Concepto("Transporte", 60m, DestinoCargo.SoloCoste, reparto: RepartoCargo.PorKilos));

        p.Total.Should().Be(400m, "no es una deuda con el proveedor del pedido");
        p.Lineas.Select(l => (l.PrecioUnitario, l.CosteUnitario)).Should().Equal((20m, 24m), (40m, 44m));
        PedidoDto.Desde(p).Conceptos.Single().Importe.Should().Be(60m);
    }

    [Fact]
    public void Unos_portes_aparte_pueden_ser_parte_del_coste_de_la_mercancia()
    {
        var p = Pedido([Linea("Tomate", 10m, 20m), Linea("Pepino", 5m, 40m)], Concepto("Portes", 40m, enCoste: true));

        p.Total.Should().Be(440m);
        p.Lineas.Select(l => (l.PrecioUnitario, l.CosteUnitario)).Should().Equal((20m, 22m), (40m, 44m));
    }

    [Fact]
    public void El_importe_fijo_se_factura_una_vez_y_el_resto_con_su_mercancia()
    {
        var a = Linea("Tomate", 10m, 20m);
        var p = Pedido([a, Linea("Pepino", 5m, 40m)], Concepto("Envases", 2m, calculo: CalculoCargo.PorBulto, linea: a.SuId), Concepto("Portes", 45m), Concepto("Campaña", 5m, calculo: CalculoCargo.Porcentaje, abono: true));
        p.Pendiente().PendienteFacturar.Should().Be(445m);
        var mitad = new[] { new LineaAFacturarCompra(p.Lineas[0], 5m, 0m) };

        p.ConceptosAFacturar(mitad, [p.Conceptos[1].Id]).Select(c => (c.Concepto.Concepto, c.Importe)).Should().Equal([("Envases", 10m), ("Campaña", -5m)], "los portes no venían en esa factura");
        var conceptos = p.ConceptosAFacturar(mitad);
        conceptos.Select(c => c.Importe).Should().Equal(10m, 45m, -5m);
        var gasto = Guid.NewGuid();
        p.Facturar(gasto, mitad, conceptos).EsCorrecto.Should().BeTrue();

        p.Pendiente().PendienteFacturar.Should().Be(295m, "queda la otra mitad del tomate, el pepino, sus envases y su descuento");
        p.ConceptosAFacturar([new(p.Lineas[0], 5m, 0m), new(p.Lineas[1], 5m, 0m)]).Select(c => (c.Concepto.Concepto, c.Importe)).Should().Equal(("Envases", 10m), ("Campaña", -15m));
        p.ConceptoFacturado(p.Conceptos[1].Id).Should().BeTrue();

        p.LiberarGasto(gasto);
        p.ConceptoFacturado(p.Conceptos[1].Id).Should().BeFalse();
        p.Pendiente().PendienteFacturar.Should().Be(445m);
    }

    [Fact]
    public void Con_mercancia_recibida_no_cambia_lo_que_esta_en_su_coste_pero_si_lo_que_va_aparte()
    {
        var p = Pedido([Linea("Tomate", 10m, 20m), Linea("Pepino", 5m, 40m)], Concepto("Transporte", 40m, DestinoCargo.SoloCoste), Concepto("Portes", 30m));
        p.RegistrarRecepcion([(p.Lineas[0].Id, 4m)]).EsCorrecto.Should().BeTrue();
        var (transporte, portes) = (Conceptos(p)[0], Conceptos(p)[1]);

        Cambiar(p, Lineas(p), [portes])!.Codigo.Should().Be("pedido.concepto_repartido");
        Cambiar(p, Lineas(p), [transporte with { Datos = transporte.Datos with { Valor = 80m } }, portes])!.Codigo.Should().Be("pedido.concepto_repartido");
        Cambiar(p, Lineas(p), [transporte, portes, Concepto("Seguro", 10m, DestinoCargo.EnElPrecio)])!.Codigo.Should().Be("pedido.concepto_tardio");
        Cambiar(p, Lineas(p), [transporte, portes with { Datos = portes.Datos with { Detalle = new DetalleCargo { EnCoste = true } } }])!.Codigo.Should().Be("pedido.concepto_tardio");

        Cambiar(p, [.. Lineas(p), Linea("Pimiento", 10m, 10m)], [portes with { Datos = portes.Datos with { Valor = 35m } }, transporte]).Should().BeNull("quién factura el transporte y los portes no tocan lo recibido");
        p.Total.Should().Be(535m);
        p.Lineas.Select(l => l.CosteUnitario).Should().Equal([22m, 44m, 10m], "lo repartido se queda donde estaba, también al cambiar de puesto");
        PedidoDto.Desde(p).Conceptos.Select(c => (c.Concepto, c.Importe, c.Fijado)).Should().Equal(("Portes", 35m, false), ("Transporte", 40m, true));
    }

    [Fact]
    public void Uno_de_una_linea_sin_recibir_se_puede_anadir_aunque_haya_otras_recibidas()
    {
        var p = Pedido([Linea("Tomate", 10m, 20m), Linea("Pepino", 5m, 40m)]);
        p.RegistrarRecepcion([(p.Lineas[0].Id, 4m)]).EsCorrecto.Should().BeTrue();

        Cambiar(p, Lineas(p), [Concepto("Seguro", 10m, DestinoCargo.EnElPrecio, linea: p.Lineas[0].Id)])!.Codigo.Should().Be("pedido.concepto_tardio");
        Cambiar(p, Lineas(p), [Concepto("Seguro", 10m, DestinoCargo.EnElPrecio, linea: p.Lineas[1].Id)]).Should().BeNull();

        p.Lineas.Select(l => l.PrecioUnitario).Should().Equal(20m, 42m);
    }

    [Fact]
    public void Uno_facturado_no_se_cambia_ni_se_quita()
    {
        var p = Pedido([Linea("Tomate", 10m, 20m)], Concepto("Portes", 30m), Concepto("Seguro", 5m));
        var lineas = new[] { new LineaAFacturarCompra(p.Lineas[0], 4m, 0m) };
        p.Facturar(Guid.NewGuid(), lineas, p.ConceptosAFacturar(lineas, [p.Conceptos[1].Id])).EsCorrecto.Should().BeTrue();
        var (portes, seguro) = (Conceptos(p)[0], Conceptos(p)[1]);

        Cambiar(p, Lineas(p), [seguro])!.Codigo.Should().Be("pedido.concepto_facturado");
        Cambiar(p, Lineas(p), [portes]).Should().BeNull("el seguro no se ha facturado");
        Cambiar(p, Lineas(p), [portes with { Id = Guid.NewGuid() }])!.Codigo.Should().Be("pedido.concepto_desconocido");
    }

    [Fact]
    public void Sin_el_dato_que_hace_falta_se_dice_de_que_articulo()
    {
        DatosLineaPedidoCompra[] lineas = [Linea("Tomate", 10m, 20m, medidas: new(null, 1m, null))];

        var r = ConceptosDePedido.Repartir(lineas, [Concepto("Ecotasa", 0.1m, DestinoCargo.EnElPrecio, CalculoCargo.PorKilo)], null);
        r.Error.Codigo.Should().Be("cargo.falta_medida");
        r.Error.Mensaje.Should().Contain("Tomate");
        ConceptosDePedido.Repartir(lineas, [Concepto("Palés", 1m, calculo: CalculoCargo.PorPale)], null).Error.Codigo.Should().Be("cargo.falta_medida");

        var deSiempre = ConceptosDePedido.Repartir(lineas, [Concepto("Palés", 1m, calculo: CalculoCargo.PorPale, porDefecto: true)], null);
        deSiempre.Valor.Avisos.Should().ContainSingle().Which.Should().EndWith("No se ha aplicado.");
    }

    [Fact]
    public void Un_suplido_no_es_de_un_pedido_de_compra() =>
        ConceptosDePedido.Repartir([Linea("Tomate", 10m, 20m)], [Concepto("Tasas", 10m, DestinoCargo.Suplido)], null).Error.Codigo.Should().Be("cargo.suplido_compra");

    [Fact]
    public void Lo_que_se_cierra_deja_de_contar_para_los_conceptos()
    {
        var p = Pedido([Linea("Tomate", 10m, 20m)], Concepto("Envases", 2m, calculo: CalculoCargo.PorBulto), Concepto("Transporte", 1m, DestinoCargo.SoloCoste, CalculoCargo.PorUnidad));
        p.RegistrarRecepcion([(p.Lineas[0].Id, 4m)]).EsCorrecto.Should().BeTrue();
        p.CerrarPendiente(null, "Sin existencias").EsCorrecto.Should().BeTrue();

        p.Total.Should().Be(88m);
        PedidoDto.Desde(p).Conceptos.Select(c => c.Importe).Should().Equal(8m, 4m);
    }
}
