using AlxorCore.Facturacion.Dominio;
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
        var lineas = new[] { ((Guid?)null, "Servicio", 10m, 100m, 0m, "IVA21") };
        var r = PedidoVenta.Crear(Empresa, Guid.NewGuid(), "Cliente SL", new DateOnly(2026, 3, 1), 1, null, lineas, Reloj, "A");
        r.EsCorrecto.Should().BeTrue();
        return r.Valor; // NetoLineas = 1000
    }

    [Fact]
    public void Un_cargo_fijo_y_un_abono_porcentual_ajustan_el_total()
    {
        var p = Nuevo();
        var r = p.EstablecerCargos(new[]
        {
            ("Portes", 50m, (string?)"IVA21", false, false),      // +50
            ("Descuento campaña", 10m, (string?)"IVA21", true, true), // -10% de 1000 = -100
        });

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
        p.EstablecerCargos(new[] { ("Portes", 50m, (string?)"IVA21", false, false) });
        p.EstablecerCargos(new[] { ("Otro", 20m, (string?)"IVA21", false, false) });
        p.Cargos.Should().ContainSingle();
        p.Cargos[0].Concepto.Should().Be("Otro");
        p.Total.Should().Be(1020m);
    }

    [Fact]
    public void Cargo_sin_concepto_falla()
    {
        Nuevo().EstablecerCargos(new[] { ("  ", 50m, (string?)"IVA21", false, false) }).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Valor_negativo_falla()
    {
        Nuevo().EstablecerCargos(new[] { ("Portes", -5m, (string?)"IVA21", false, false) }).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Porcentaje_mayor_que_cien_falla()
    {
        Nuevo().EstablecerCargos(new[] { ("Recargo", 150m, (string?)"IVA21", true, false) }).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Codigo_iva_vacio_toma_iva21_por_defecto()
    {
        var p = Nuevo();
        p.EstablecerCargos(new[] { ("Portes", 50m, (string?)null, false, false) }).EsCorrecto.Should().BeTrue();
        p.Cargos[0].CodigoIva.Should().Be("IVA21");
    }
}
