using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>Lo que un cargo o abono tiene de puertas adentro: su cuenta contable, a quién se le paga y si cuenta para la comisión.</summary>
public class DetalleDeCargosTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly DateOnly Dia = new(2026, 3, 1);
    private static readonly AcreedorCargo Transportes = new(Guid.NewGuid(), "Transportes Vega");
    private static readonly AcreedorCargo Seguros = new(Guid.NewGuid(), "Seguros Mar");
    private static readonly Guid ClienteId = Guid.NewGuid();
    private static readonly ClienteFacturado Cliente = new(ClienteId, "Cliente SL", "B12345674", "Calle 1", "28001", "Madrid", "Madrid", "ES");

    private static DatosCargo Cargo(string concepto, decimal valor, DestinoCargo destino = DestinoCargo.Aparte, AcreedorCargo? acreedor = null, string? cuenta = null, bool sinComision = false,
        CalculoCargo calculo = CalculoCargo.Importe, bool esAbono = false) =>
        new DatosCargo(concepto, valor, "IVA21", calculo, esAbono, destino).Con(new DetalleCargo(cuenta, acreedor, sinComision)).Valor;

    private static Factura Emitir(params NuevaLinea[] lineas) => Factura.Emitir(Empresa, new NumeroFactura("FA", 2026, 1), Dia, Dia, Cliente, lineas, 0m, Reloj).Valor;

    private static InstantaneaDeLinea Con(params CargoDeLinea[] cargos) => new(Cargos: cargos);

    [Theory]
    [InlineData("  7590001 ", "7590001")]
    [InlineData("624", "624")]
    [InlineData("  ", null)]
    [InlineData(null, null)]
    public void La_cuenta_se_guarda_limpia(string? escrita, string? guardada) => Cargo("Portes", 30m, cuenta: escrita).Detalle.Cuenta.Should().Be(guardada);

    [Theory]
    [InlineData("75")]
    [InlineData("7590001234567")]
    [InlineData("759A")]
    [InlineData("759.01")]
    public void Una_cuenta_que_no_es_de_3_a_12_digitos_no_vale(string cuenta) =>
        new DatosCargo("Portes", 30m, "IVA21").Con(new DetalleCargo(cuenta)).Error.Codigo.Should().Be("cargo.cuenta_invalida");

    [Fact]
    public void La_cuenta_es_solo_de_los_que_van_aparte_y_la_comision_no_mira_los_que_son_solo_coste()
    {
        Cargo("Transporte", 1m, DestinoCargo.EnElPrecio, Transportes, "624", true).Detalle.Should().Be(new DetalleCargo(null, Transportes, true));
        Cargo("Montaje", 1m, DestinoCargo.SoloCoste, Transportes, "624", true).Detalle.Should().Be(new DetalleCargo(null, Transportes));
        Cargo("Portes", 1m, DestinoCargo.Aparte, Transportes, "624", true).Detalle.Should().Be(new DetalleCargo("624", Transportes, true));
    }

    [Fact]
    public void El_documento_lo_guarda_y_lo_devuelve_igual()
    {
        var cargo = Cargo("Portes", 30m, acreedor: Transportes, cuenta: "7590001", sinComision: true);
        var p = PedidoVenta.Crear(Empresa, Guid.NewGuid(), "Cliente SL", Dia, 1, [new LineaDePedido(null, null, "Servicio", 1m, 100m, 0m, "IVA21")], Reloj).Valor;
        p.EstablecerCargos([cargo, Cargo("Gestión", 2m)]);

        p.Cargos.Select(c => c.Datos()).Should().Equal(cargo, Cargo("Gestión", 2m));
        CargoAbonoDefecto.Crear(Empresa, cargo, 0, AmbitoCargoAbono.AMano, null, null, Reloj).Valor.Datos().Detalle.Should().Be(cargo.Detalle);
    }

    [Fact]
    public void Lo_que_se_reparte_en_el_precio_lleva_a_su_acreedor()
    {
        var linea = new LineaParaCargos("Tomate", 10m, 5m, 0m, new MedidasDeLinea(5m, 4m, null));
        var reparto = CalculoCargos.Repartir([linea], [Cargo("Transporte", 20m, DestinoCargo.EnElPrecio, Transportes, sinComision: true), Cargo("Montaje", 5m, DestinoCargo.SoloCoste, Seguros), Cargo("Envases", 1m, DestinoCargo.EnElPrecio)]);

        reparto.Valor.PorLinea[0].Should().BeEquivalentTo(new[]
        {
            new { Concepto = "Transporte", PorUnidad = 2m, Acreedor = (AcreedorCargo?)Transportes, SinComision = true },
            new { Concepto = "Envases", PorUnidad = 0.1m, Acreedor = (AcreedorCargo?)null, SinComision = false },
            new { Concepto = "Montaje", PorUnidad = 0.5m, Acreedor = (AcreedorCargo?)Seguros, SinComision = false },
        });
    }

    [Fact]
    public void La_comision_deja_fuera_lo_que_no_cuenta_vaya_aparte_o_dentro_del_precio()
    {
        var f = Emitir(
            new NuevaLinea("Naranja", 10m, 5m, "IVA21", 21m, 10m, Instantanea: Con(new CargoDeLinea("Transporte", DestinoCargo.EnElPrecio, 1m) { SinComision = true }, new CargoDeLinea("Envases", DestinoCargo.EnElPrecio, 0.5m))),
            new NuevaLinea("Portes", 1m, 30m, "IVA21", 21m) { Cargo = new DetalleCargo("7590001", Transportes, true) },
            new NuevaLinea("Gestión", 1m, 20m, "IVA21", 21m) { Cargo = new DetalleCargo("759") });
        f.EstablecerComercial(Guid.NewGuid(), "Juan");
        f.FijarComisiones(_ => 10m);

        f.Lineas.Select(l => l.Base).Should().Equal(45m, 30m, 20m);
        f.Lineas.Select(l => l.BaseComision).Should().Equal(36m, 0m, 20m); // La naranja, sin 10 × 1,00 € menos su 10 %.
        f.Lineas.Select(l => l.PorcentajeComision).Should().Equal(10m, null, 10m);
        f.ImporteComision.Should().Be(5.6m);
        f.Lineas[1].Should().BeEquivalentTo(new { CuentaContable = "7590001", AcreedorId = (Guid?)Transportes.Id, AcreedorNombre = "Transportes Vega", SinComision = true });
    }

    [Fact]
    public void Un_abono_que_no_cuenta_no_baja_la_comision()
    {
        var f = Emitir(new NuevaLinea("Naranja", 10m, 4m, "IVA21", 21m, Instantanea: Con(new CargoDeLinea("Campaña", DestinoCargo.EnElPrecio, -1m) { SinComision = true })));
        f.EstablecerComercial(Guid.NewGuid(), "Juan");
        f.FijarComisiones(_ => 10m);

        f.BaseImponible.Should().Be(40m);
        f.ImporteComision.Should().Be(5m);
    }

    [Fact]
    public void Al_corregir_un_precio_se_sigue_debiendo_lo_del_acreedor()
    {
        var instantanea = Con(new CargoDeLinea("Transporte", DestinoCargo.EnElPrecio, 1m) { Acreedor = Transportes }, new CargoDeLinea("Envases", DestinoCargo.EnElPrecio, 0.5m), new CargoDeLinea("Montaje", DestinoCargo.SoloCoste, 0.2m));

        instantanea.ConOtroPrecio().Cargos!.Select(c => c.Concepto).Should().Equal("Montaje");
        instantanea.ConPrecioCorregido().Cargos!.Select(c => c.Concepto).Should().Equal("Transporte", "Montaje");
    }

    [Fact]
    public void De_una_factura_se_le_debe_a_cada_uno_lo_suyo_junto_por_concepto()
    {
        var transporte = new CargoDeLinea("Transporte", DestinoCargo.EnElPrecio, 1m) { Acreedor = Transportes };
        var f = Emitir(
            new NuevaLinea("Naranja", 10m, 5m, "IVA21", 21m, 10m, Instantanea: Con(transporte, new CargoDeLinea("Montaje", DestinoCargo.SoloCoste, 0.5m) { Acreedor = Seguros })),
            new NuevaLinea("Limón", 4m, 5m, "IVA21", 21m, Instantanea: Con(transporte, new CargoDeLinea("Envases", DestinoCargo.EnElPrecio, 1m))),
            new NuevaLinea("Seguro", 1m, 12m, "IVA21", 21m) { Cargo = new DetalleCargo(null, Seguros) },
            new NuevaLinea("Gestión", 1m, 2m, "IVA21", 21m));

        // El descuento de la línea también rebaja lo que entra en su precio; lo que es solo coste, no.
        CargosDeAcreedores.De(f).Should().Equal(
            new ImporteDeAcreedor(Transportes, "Transporte", DestinoCargo.EnElPrecio, 13m),
            new ImporteDeAcreedor(Seguros, "Montaje", DestinoCargo.SoloCoste, 5m),
            new ImporteDeAcreedor(Seguros, "Seguro", DestinoCargo.Aparte, 12m));
    }

    [Fact]
    public void De_lo_entregado_sin_facturar_los_fijos_del_pedido_se_deben_una_vez()
    {
        var pedido = PedidoVenta.Crear(Empresa, ClienteId, "Cliente SL", Dia, 1, [new LineaDePedido(null, Guid.NewGuid(), "Naranja", 10m, 5m, 0m, "IVA21")], Reloj).Valor;
        pedido.EstablecerCargos([Cargo("Portes", 30m, acreedor: Transportes), Cargo("Seguro", 2m, acreedor: Seguros, calculo: CalculoCargo.Porcentaje), Cargo("Gestión", 5m)]);
        var linea = pedido.Lineas.Single();
        AlbaranVenta Entrega(int numero, decimal cantidad) => AlbaranVenta.Crear(Empresa, ClienteId, "Cliente SL", numero, Dia.AddDays(numero), null,
            [new NuevaLineaAlbaran(linea.ProductoId, "Naranja", cantidad, 5m, 0m, "IVA21", PedidoId: pedido.Id, LineaPedidoId: linea.Id, Instantanea: Con(new CargoDeLinea("Montaje", DestinoCargo.SoloCoste, 0.1m) { Acreedor = Transportes }))], Reloj).Valor;
        var (primero, segundo) = (Entrega(1, 4m), Entrega(2, 6m));
        segundo.EstablecerCargos([Cargo("Muelle", 8m, acreedor: Seguros)]);

        var debe = CargosDeAcreedores.SinFacturar([segundo, primero], new DocumentosDeEntregas([pedido], []));

        debe.Select(d => d.Albaran).Should().Equal(primero, segundo);
        debe[0].Importes.Select(i => (i.Concepto, i.Destino, i.Importe)).Should().Equal(("Montaje", DestinoCargo.SoloCoste, 0.4m), ("Portes", DestinoCargo.Aparte, 30m), ("Seguro", DestinoCargo.Aparte, 0.4m));
        debe[1].Importes.Select(i => (i.Concepto, i.Destino, i.Importe)).Should().Equal(("Montaje", DestinoCargo.SoloCoste, 0.6m), ("Seguro", DestinoCargo.Aparte, 0.6m), ("Muelle", DestinoCargo.Aparte, 8m));
    }

    [Fact]
    public void De_lo_que_se_cierra_sin_factura_solo_queda_lo_que_cuesta()
    {
        var a = AlbaranVenta.Crear(Empresa, ClienteId, "Cliente SL", 1, Dia, null,
            [new NuevaLineaAlbaran(Guid.NewGuid(), "Naranja", 10m, 5m, 0m, "IVA21", Instantanea: Con(new CargoDeLinea("Montaje", DestinoCargo.SoloCoste, 0.1m) { Acreedor = Transportes }, new CargoDeLinea("Transporte", DestinoCargo.EnElPrecio, 1m) { Acreedor = Transportes }))], Reloj).Valor;
        a.EstablecerCargos([Cargo("Portes", 30m, acreedor: Transportes)]);
        CargosDeAcreedores.SinFacturar([a], DocumentosDeEntregas.Ninguno).Single().Importes.Select(i => i.Concepto).Should().BeEquivalentTo("Montaje", "Transporte", "Portes");

        a.CerrarSinFactura("Muestra", Reloj.AhoraUtc).EsCorrecto.Should().BeTrue();

        CargosDeAcreedores.SinFacturar([a], DocumentosDeEntregas.Ninguno).Single().Importes.Should().ContainSingle().Which.Should().Be(new ImporteDeAcreedor(Transportes, "Montaje", DestinoCargo.SoloCoste, 1m));
    }

    [Fact]
    public void El_que_se_guarda_para_elegirlo_no_se_aplica_solo()
    {
        var aMano = CargoAbonoDefecto.Crear(Empresa, Cargo("Portes urgentes", 45m), 1, AmbitoCargoAbono.AMano, "Mayorista", Guid.NewGuid(), Reloj).Valor;

        aMano.Should().BeEquivalentTo(new { Activo = true, TipoClienteDestino = (string?)null, ClienteDestinoId = (Guid?)null });
        aMano.AplicaA(ClienteId, "Mayorista").Should().BeFalse();
        CargoAbonoDefecto.Crear(Empresa, Cargo("Gestión", 2m), 1, AmbitoCargoAbono.Global, null, null, Reloj).Valor.AplicaA(ClienteId, "Mayorista").Should().BeTrue();
    }
}
