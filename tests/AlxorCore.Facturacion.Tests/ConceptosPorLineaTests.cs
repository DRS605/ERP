using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>V4: conceptos adicionales de una sola línea, además de los de todo el documento.</summary>
public sealed class ConceptosPorLineaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Fecha = new(2026, 1, 1);
    private static readonly MedidasDeLinea Caja = new(KilosPorUnidad: 5m, UnidadesPorBulto: 4m, UnidadesPorPale: 80m);
    private static readonly Guid Naranja = Guid.NewGuid();
    private static readonly Guid Montaje = Guid.NewGuid();

    /// <summary>10 cajas de naranja a 20 € y un montaje de 2 horas a 30 €: 200 € y 60 €.</summary>
    private static readonly LineaParaCargos[] Lineas =
        [new("Naranja", 10m, 20m, 0m, Caja) { Id = Naranja }, new("Montaje", 2m, 30m, 0m, null) { Id = Montaje }];

    private static DatosCargo En(Guid linea, string concepto, decimal valor, CalculoCargo calculo = CalculoCargo.Importe, bool abono = false, DestinoCargo destino = DestinoCargo.Aparte, BaseCargo @base = BaseCargo.Neto) =>
        new DatosCargo(concepto, valor, "IVA21", calculo, abono, destino, RepartoCargo.PorKilos, @base).EnLinea(linea).Valor;

    private static PedidoVenta Pedido(params DatosCargo[] cargos)
    {
        var p = PedidoVenta.Crear(Guid.NewGuid(), Guid.NewGuid(), "Cliente SL", Fecha, 1,
            [new LineaDePedido(null, Guid.NewGuid(), "Naranja", 10m, 20m, 0m, "IVA4") { NuevoId = Naranja }, new LineaDePedido(null, null, "Montaje", 2m, 30m, 0m, "IVA21") { NuevoId = Montaje }], Reloj).Valor;
        p.EstablecerCargos(cargos).EsCorrecto.Should().BeTrue();
        p.Confirmar();
        return p;
    }

    private static LineaAFacturarPedido Parte(PedidoVenta p, int linea, decimal cantidad) => new(p.Lineas[linea], cantidad, 0m);

    // ----------------------------------------------------------------------------- Cálculo

    [Fact]
    public void El_de_una_linea_se_calcula_solo_sobre_ella()
    {
        CalculoCargos.Aparte([
            En(Naranja, "Manipulado", 0.10m, CalculoCargo.PorKilo),
            En(Naranja, "Seguro", 10m, CalculoCargo.Porcentaje, @base: BaseCargo.Acumulado),
            En(Montaje, "Descuento", 50m, CalculoCargo.Porcentaje, abono: true),
            En(Montaje, "Desplazamiento", 5m, CalculoCargo.PorUnidad),
            new DatosCargo("Gestión", 10m, "IVA21", CalculoCargo.Porcentaje, Base: BaseCargo.Acumulado),
        ], Lineas).Select(c => (c.Cargo.Concepto, c.Cantidad, c.Importe)).Should().Equal(
            ("Manipulado", 50m, 5m),
            ("Seguro", 1m, 20.5m),       // de los 200 de su línea y los 5 de su manipulado
            ("Descuento", 1m, -30m),
            ("Desplazamiento", 2m, 10m), // también en una línea sin mercancía
            ("Gestión", 1m, 26.55m));    // de todo: 260 + 5 + 20,50 − 30 + 10
    }

    [Fact]
    public void Si_su_linea_no_esta_no_va_y_los_de_importe_fijo_solo_cuando_toca()
    {
        DatosCargo[] cargos = [En(Naranja, "Etiquetado", 15m), En(Montaje, "Dieta", 40m), new("Portes", 12m, "IVA21")];

        CalculoCargos.Aparte(cargos, [Lineas[0]]).Select(c => (c.Orden, c.Importe)).Should().Equal((1, 15m), (3, 12m));
        CalculoCargos.Aparte(cargos, Lineas, seCobra: i => i == 1).Select(c => (c.Orden, c.Importe)).Should().Equal((2, 40m));
    }

    [Fact]
    public void Dentro_del_precio_solo_sube_el_de_su_linea()
    {
        var reparto = CalculoCargos.Repartir(Lineas, [En(Montaje, "Festivo", 12m, destino: DestinoCargo.EnElPrecio), En(Naranja, "Transporte", 0.02m, CalculoCargo.PorKilo, destino: DestinoCargo.EnElPrecio)]).Valor.PorLinea;

        reparto.Select(l => CalculoCargos.EnElPrecio(l)).Should().Equal(0.1m, 6m);
        reparto[1].Should().ContainSingle().Which.Orden.Should().Be(1);
    }

    [Fact]
    public void Lo_que_no_se_puede_poner_en_una_linea_se_dice()
    {
        string Codigo(DatosCargo cargo, params LineaParaCargos[] lineas) => CalculoCargos.Repartir(lineas, [cargo]) is { EsFallo: true, Error.Codigo: var codigo } ? codigo : "bien";
        var enPrecio = En(Naranja, "Transporte", 5m, destino: DestinoCargo.EnElPrecio);

        new DatosCargo("Tasa", 5m, "IVA21", Destino: DestinoCargo.Suplido).EnLinea(Naranja).Error.Codigo.Should().Be("cargo.suplido_linea");
        Codigo(enPrecio, Lineas[1]).Should().Be("cargo.linea_inexistente");
        Codigo(enPrecio, Lineas[0] with { PrecioFijo = true }).Should().Be("cargo.linea_entregada");
        Codigo(enPrecio, Lineas[0] with { Descuento = 100m }).Should().Be("cargo.linea_no_valida");
        Codigo(enPrecio, Lineas[0] with { Precio = null }).Should().Be("bien", "entrará cuando la línea tenga precio");
        CalculoCargos.FaltaParaAparte(En(Montaje, "Manipulado", 1m, CalculoCargo.PorKilo), Lineas).Should().Contain("Montaje");

        // Uno de los que la empresa aplica siempre al artículo no lo impide: esa línea se queda sin él.
        Codigo(enPrecio with { PorDefecto = true }, Lineas[0] with { PrecioFijo = true }).Should().Be("bien");
        var sinPeso = CalculoCargos.Repartir(Lineas, [En(Montaje, "Ecotasa", 1m, CalculoCargo.PorKilo, destino: DestinoCargo.EnElPrecio) with { PorDefecto = true }]).Valor;
        sinPeso.PorLinea.Should().AllSatisfy(l => l.Should().BeEmpty());
        sinPeso.Avisos.Should().ContainSingle().Which.Should().Contain("Montaje").And.Contain("No se ha aplicado");
    }

    [Fact]
    public void Caben_cincuenta_en_todo_el_documento_y_veinte_en_cada_linea()
    {
        static IEnumerable<int?> Veces(int? linea, int n) => Enumerable.Repeat(linea, n);
        DatosCargo.Demasiados(Veces(null, 50).Concat(Veces(1, 20)).Concat(Veces(2, 20))).Should().BeNull();
        DatosCargo.Demasiados(Veces(null, 51))!.Codigo.Should().Be("cargo.demasiados");
        DatosCargo.Demasiados(Veces(1, 21))!.Codigo.Should().Be("cargo.demasiados");
    }

    // ----------------------------------------------------------------------------- Documentos

    [Fact]
    public void En_un_pedido_cada_uno_va_en_la_factura_que_lleva_su_linea()
    {
        var p = Pedido(En(Naranja, "Etiquetado", 15m), En(Naranja, "Seguro", 10m, CalculoCargo.Porcentaje), En(Montaje, "Dieta", 40m), new DatosCargo("Portes", 12m, "IVA21"));
        p.Total.Should().Be(260m + 15m + 20m + 40m + 12m);

        var primera = Guid.NewGuid();
        p.CargosDe([p.Lineas[0].ParaCargos(4m)]).Select(c => c.Importe).Should().Equal(15m, 8m, 12m);
        p.Facturar(primera, [Parte(p, 0, 4m)], conCargosFijos: true).EsCorrecto.Should().BeTrue();
        p.Cargos.Select(c => c.CobradoEnId).Should().Equal(primera, null, null, null);
        p.FacturaCargosId.Should().Be(primera);

        // Queda lo de la otra línea, y de esta solo lo que va en proporción.
        p.CargosDe(p.Lineas.Select(l => l.ParaCargos(l.PendienteFacturar)).ToList()).Select(c => (c.Cargo.Concepto, c.Importe)).Should().Equal(("Seguro", 12m), ("Dieta", 40m));
        p.CargosFijosPendientes().Should().BeTrue();
        p.PendienteDeServir().Should().Contain(b => b.CodigoIva == "IVA21");

        p.LiberarFactura(primera);
        p.Cargos.Should().OnlyContain(c => c.CobradoEnId == null);
        p.FacturaCargosId.Should().BeNull();
    }

    [Fact]
    public void Facturar_solo_una_linea_sin_fijos_del_documento_no_los_da_por_cobrados()
    {
        var p = Pedido(En(Montaje, "Dieta", 40m));
        p.Facturar(Guid.NewGuid(), [Parte(p, 1, 2m)], conCargosFijos: true).EsCorrecto.Should().BeTrue();

        p.FacturaCargosId.Should().BeNull("no lleva ninguno de todo el documento");
        p.Cargos[0].CobradoEnId.Should().NotBeNull();
    }

    [Fact]
    public void Al_quitar_una_linea_se_van_sus_conceptos()
    {
        var p = Pedido(En(Naranja, "Etiquetado", 15m), En(Montaje, "Dieta", 40m), new DatosCargo("Portes", 12m, "IVA21"));
        var queda = p.Lineas[1];

        p.CambiarLineas([new LineaDePedido(queda.Id, queda.ProductoId, queda.Descripcion, 2m, 30m, 0m, "IVA21")]).EsCorrecto.Should().BeTrue();
        p.Cargos.Select(c => c.Concepto).Should().Equal("Dieta", "Portes");
        CargoVentaDto.De(p, p.CargosDe(p.Lineas.Select(l => l.ParaCargos(l.Cantidad)).ToList()), p.Lineas.Select(l => (l.Cantidad, 0m, l.Cargos))).Select(c => c.Importe).Should().Equal(40m, 12m);
        p.EstablecerCargos([En(Naranja, "Etiquetado", 15m)]).Error.Codigo.Should().Be("cargo.linea_inexistente");
    }

    [Fact]
    public void Un_presupuesto_pasa_al_pedido_los_de_las_lineas_que_se_piden()
    {
        var p = Presupuesto.Crear(Guid.NewGuid(), "P", 12, Guid.NewGuid(), "Cliente SL", Fecha, Fecha.AddDays(30),
            [new NuevaLinea("Naranja", 10m, 20m, "IVA4", 4m, ProductoId: Guid.NewGuid()) { Id = Naranja }, new NuevaLinea("Montaje", 2m, 30m, "IVA21", 21m) { Id = Montaje }], Reloj,
            [new CargoConIva(En(Naranja, "Etiquetado", 15m), 21m), new CargoConIva(En(Naranja, "Seguro", 10m, CalculoCargo.Porcentaje), 21m), new CargoConIva(En(Montaje, "Dieta", 40m), 21m), new CargoConIva(new DatosCargo("Portes", 12m, "IVA21"), 21m)]).Valor;
        var (a, b) = (Guid.NewGuid(), Guid.NewGuid());

        // Una línea suya en dos del pedido: lo que es de importe fijo, una vez.
        PresupuestosEnPedidos.PorPasar(p, [(a, Naranja), (b, Naranja)]).Select(c => (c.Concepto, c.LineaId)).Should().Equal(("Etiquetado", a), ("Seguro", a), ("Seguro", b), ("Portes", null));

        // El pedido lleva el etiquetado y los portes: el siguiente ya no, pero sí la dieta del montaje.
        var pedido = Guid.NewGuid();
        p.CargosFijosEnPedido(pedido, losLleva: true, deLinea: new HashSet<Guid> { p.Cargos[0].Id });
        PresupuestosEnPedidos.PorPasar(p, [(a, Naranja), (b, Montaje)]).Select(c => c.Concepto).Should().Equal("Seguro", "Dieta");
        p.CargosFijosEnPedido(pedido, losLleva: false);
        p.FijosPorCobrar().Select(c => c.Concepto).Should().Equal("Etiquetado", "Dieta", "Portes");

        // La versión nueva los lleva en sus propias líneas.
        p.AnotarEnvio(Reloj.AhoraUtc, null);
        var otra = p.NuevaVersion(2, Fecha, Fecha.AddDays(30), Reloj).Valor;
        otra.Cargos.Select(c => c.LineaId).Should().Equal(otra.Lineas[0].Id, otra.Lineas[0].Id, otra.Lineas[1].Id, null);
        otra.Lineas[0].Id.Should().NotBe(Naranja);
        otra.Total.Should().Be(p.Total);
    }

    [Fact]
    public void En_un_albaran_van_con_su_linea()
    {
        var a = AlbaranVenta.Crear(Guid.NewGuid(), Guid.NewGuid(), "Cliente SL", 1, Fecha, null,
            [new NuevaLineaAlbaran(Guid.NewGuid(), "Naranja", 10m, 20m, 0m, "IVA4") { Id = Naranja }, new NuevaLineaAlbaran(null, "Montaje", 2m, 30m, 0m, "IVA21") { Id = Montaje }], Reloj).Valor;
        a.EstablecerCargos([En(Naranja, "Etiquetado", 15m), En(Montaje, "Dieta", 40m)]).EsCorrecto.Should().BeTrue();

        var factura = Guid.NewGuid();
        a.Facturar(factura, [(Naranja, 4m)], conCargosFijos: true).EsCorrecto.Should().BeTrue();
        a.Cargos.Select(c => c.CobradoEnId).Should().Equal(factura, null);
        a.CargosDe(a.ParaCargosPendientes()).Select(c => c.Importe).Should().Equal(40m);
        a.LiberarFactura(factura);
        a.CargosDe(a.ParaCargosPendientes()).Select(c => c.Importe).Should().Equal(15m, 40m);
    }

    // ----------------------------------------------------------------------------- Lo que se pide

    [Fact]
    public void Se_dice_su_linea_por_el_puesto_y_toma_el_iva_de_ella()
    {
        LineaConIva[] lineas = [new(Naranja, "IVA4"), new(Montaje, "IVA21")];

        var suyo = new CargoComando("Etiquetado", 15m) { Linea = 1 }.Datos(lineas).Valor;
        (suyo.LineaId, suyo.CodigoIva).Should().Be((Naranja, "IVA4"));
        new CargoComando("Etiquetado", 15m, CodigoIva: "IVA10") { Linea = 1 }.Datos(lineas).Valor.CodigoIva.Should().Be("IVA10");
        new CargoComando("Portes", 15m).Datos(lineas).Valor.Should().Match<DatosCargo>(c => c.LineaId == null && c.CodigoIva == "IVA21");
        new CargoComando("Etiquetado", 15m) { Linea = 3 }.Datos(lineas).Error.Codigo.Should().Be("cargo.linea_inexistente");
        new CargoComando("Etiquetado", 15m) { Linea = 0 }.Datos(lineas).Error.Codigo.Should().Be("cargo.linea_inexistente");
        CargoComando.ConSuPuesto(En(Montaje, "Dieta", 40m), [Naranja, Montaje]).Linea.Should().Be(2);
        CargoComando.ConSuPuesto(new DatosCargo("Portes", 40m, "IVA21"), [Naranja, Montaje]).Linea.Should().BeNull();
    }

    [Fact]
    public void Quitar_una_linea_con_los_suyos_no_es_cambiarlos()
    {
        LineaConIva[] lineas = [new(Montaje, "IVA21")];
        DatosCargo[] tenia = [En(Naranja, "Etiquetado", 15m), En(Montaje, "Dieta", 40m), new("Portes", 12m, "IVA21")];

        CargosDeVenta.Cambian(null, tenia, lineas).Should().BeFalse();
        CargosDeVenta.Cambian([new CargoComando("Portes", 12m), new CargoComando("Dieta", 40m, PorDefecto: false) { Linea = 1 }], tenia, lineas).Should().BeFalse("da igual en qué orden se manden");
        CargosDeVenta.Cambian([new CargoComando("Portes", 12m)], tenia, lineas).Should().BeTrue();
        CargosDeVenta.Cambian([new CargoComando("Dieta", 41m) { Linea = 1 }, new CargoComando("Portes", 12m)], tenia, lineas).Should().BeTrue();
    }

    [Fact]
    public void El_nombre_del_acreedor_no_cuenta_como_un_cambio()
    {
        var acreedor = Guid.NewGuid();
        DatosCargo[] tenia = [new DatosCargo("Portes", 12m, "IVA21").Con(new DetalleCargo(null, new AcreedorCargo(acreedor, "Transportes Ruiz"), false)).Valor];

        CargosDeVenta.Cambian([new CargoComando("Portes", 12m) { AcreedorId = acreedor }], tenia, []).Should().BeFalse();
        CargosDeVenta.Cambian([new CargoComando("Portes", 12m) { AcreedorId = Guid.NewGuid() }], tenia, []).Should().BeTrue();
    }

    [Fact]
    public void Al_contabilizar_va_donde_el_articulo_de_su_linea()
    {
        var (naranja, limon, a, b) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var f = Factura.Emitir(Guid.NewGuid(), new NumeroFactura("F", 2026, 1), new DateOnly(2026, 1, 1), new DateOnly(2026, 1, 1), new ClienteFacturado(Guid.NewGuid(), "Frutas Ruiz", "B12345674", "Calle 1", "28001", "Madrid", "Madrid", "ES"),
        [
            new NuevaLinea("Naranja", 1m, 100m, "IVA21", 21m, ProductoId: naranja) { Id = a }, new NuevaLinea("Oferta", 1m, -10m, "IVA21", 21m) { CargoDeLineaId = a, PermiteImporteNegativo = true },
            new NuevaLinea("Limón", 1m, 50m, "IVA21", 21m, ProductoId: limon) { Id = b }, new NuevaLinea("Etiquetado", 1m, 5m, "IVA21", 21m) { CargoDeLineaId = b, Cargo = new DetalleCargo("705001", null, false) },
            new NuevaLinea("Pronto pago", 1m, -3m, "IVA21", 21m) { PermiteImporteNegativo = true },
        ], 0m, Reloj).Valor;

        DocumentoContableVenta.DeFactura(f, "FacturaVenta", null, null).Lineas!.Select(l => (l.ProductoId, l.Cuenta, l.Base, l.Descuento)).Should().Equal(
            [(naranja, null, 90m, false), (limon, null, 50m, false), (limon, "705001", 5m, false), (null, null, -3m, true)], "la oferta es solo de la naranja; el pronto pago, de todo");
    }

    [Fact]
    public void Si_las_lineas_se_escriben_de_nuevo_siguen_en_la_que_ocupa_su_puesto()
    {
        var (articulo, a, b) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        DatosCargo[] cargos = [En(Naranja, "Etiquetado", 15m), En(Montaje, "Dieta", 40m), new("Portes", 12m, "IVA21")];

        CargosDeVenta.EnLasNuevas(cargos, [(Naranja, articulo, "Naranja"), (Montaje, null, "Montaje")], [(a, articulo, "Naranja de mesa"), (b, null, "Transporte")])
            .Select(c => (c.Concepto, c.LineaId)).Should().Equal(("Etiquetado", a), ("Portes", null));
    }
}
