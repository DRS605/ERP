using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>
/// Cargos/abonos de documento en el pedido de venta (Inc DOC1): portes, suplidos y descuentos globales
/// (importe fijo o % sobre el neto de líneas) que entran en el total del pedido y se heredan a la factura.
/// </summary>
public class CargosPedidoVentaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();

    private static PedidoVenta Nuevo()
    {
        var r = PedidoVenta.Crear(Empresa, Guid.NewGuid(), "Cliente SL", new DateOnly(2026, 3, 1), 1, [new LineaDePedido(null, null, "Servicio", 10m, 100m, 0m, "IVA21")], Reloj, "A");
        r.EsCorrecto.Should().BeTrue();
        return r.Valor; // NetoLineas = 1000
    }

    [Fact]
    public void Un_cargo_fijo_y_un_abono_porcentual_ajustan_el_total()
    {
        var p = Nuevo();
        var r = p.EstablecerCargos([
            new DatosCargo("Portes", 50m, "IVA21"),                                              // +50
            new DatosCargo("Descuento campaña", 10m, "IVA21", CalculoCargo.Porcentaje, EsAbono: true), // -10% de 1000 = -100
        ]);

        r.EsCorrecto.Should().BeTrue();
        p.NetoLineas.Should().Be(1000m);
        p.TotalCargos.Should().Be(-50m);
        p.Total.Should().Be(950m);
        p.Cargos.Should().HaveCount(2);
    }

    [Fact]
    public void Sin_cargos_el_total_es_el_neto_de_lineas()
    {
        var p = Nuevo();
        p.TotalCargos.Should().Be(0m);
        p.Total.Should().Be(1000m);
    }

    [Fact]
    public void Establecer_cargos_reemplaza_los_anteriores()
    {
        var p = Nuevo();
        p.EstablecerCargos([new DatosCargo("Portes", 50m, "IVA21")]);
        p.EstablecerCargos([new DatosCargo("Otro", 20m, "IVA21")]);
        p.Cargos.Should().ContainSingle();
        p.Cargos[0].Concepto.Should().Be("Otro");
        p.Total.Should().Be(1020m);
    }

    [Fact]
    public void Los_que_entran_en_el_precio_o_en_el_coste_no_se_suman_otra_vez()
    {
        var p = Nuevo();
        p.EstablecerCargos([
            new DatosCargo("Transporte", 50m, "IVA21", Destino: DestinoCargo.EnElPrecio),
            new DatosCargo("Comisión", 5m, "IVA21", CalculoCargo.Porcentaje, Destino: DestinoCargo.SoloCoste),
            new DatosCargo("Seguro", 1m, "IVA21", CalculoCargo.Porcentaje),
        ]);

        p.TotalCargos.Should().Be(10m);
        p.CargosFijosPendientes().Should().BeFalse("el transporte ya va en el precio de cada línea");
    }

    [Fact]
    public void Un_documento_no_admite_mas_de_cincuenta()
    {
        var p = Nuevo();
        p.EstablecerCargos(Enumerable.Range(1, 50).Select(i => new DatosCargo($"Cargo {i}", 1m, "IVA21")).ToList()).EsCorrecto.Should().BeTrue();
        p.EstablecerCargos(Enumerable.Range(1, 51).Select(i => new DatosCargo($"Cargo {i}", 1m, "IVA21")).ToList()).Error.Codigo.Should().Be("cargo.demasiados");
        p.Cargos.Should().HaveCount(50);
    }
}
