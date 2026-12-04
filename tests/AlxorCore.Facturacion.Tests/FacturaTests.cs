using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

public sealed class RelojFijo : IReloj
{
    public DateTimeOffset AhoraUtc { get; init; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
}

public class FacturaTests
{
    private static readonly IReloj Reloj = new RelojFijo();

    private static readonly ClienteFacturado Cliente =
        new(Guid.NewGuid(), "Cliente SL", "B12345674", "Calle 1", "28001", "Madrid", "Madrid", "ES");

    private static NumeroFactura Numero() => new("FA", 2026, 1);

    private static NuevaLinea Linea(decimal cantidad, decimal precio, decimal iva, decimal descuento = 0) =>
        new("Concepto", cantidad, precio, "IVA21", iva, descuento);

    private static readonly DateOnly Fecha = new(2026, 1, 15);

    [Fact]
    public void Emitir_calcula_base_iva_y_total_sin_irpf()
    {
        var factura = Factura.Emitir(Guid.NewGuid(), Numero(), Fecha, Fecha, Cliente,
            [Linea(2m, 100m, 21m)], 0m, Reloj).Valor;

        factura.BaseImponible.Should().Be(200m);
        factura.CuotaIva.Should().Be(42m);
        factura.RetencionIrpf.Should().Be(0m);
        factura.Total.Should().Be(242m);
        factura.Estado.Should().Be(EstadoFactura.Emitida);
        factura.NumeroCompleto.Should().Be("FA2026/000001");
    }

    [Fact]
    public void Emitir_con_precio_por_unidad_pactada_kg_por_pale()
    {
        // 2 palés a 1,20 €/kg con 400 kg por palé: precio unitario = 480 €/palé; base = 2 × 480 = 960.
        var linea = new NuevaLinea("Tomate rama", 2m, 0m, "IVA10", 10m,
            UnidadPrecio: "kg", PrecioEnUnidadPrecio: 1.20m, FactorPrecio: 400m);
        var factura = Factura.Emitir(Guid.NewGuid(), Numero(), Fecha, Fecha, Cliente, [linea], 0m, Reloj).Valor;

        var l = factura.Lineas.Single();
        l.PrecioUnitario.Should().Be(480m);
        l.UnidadPrecio.Should().Be("kg");
        l.PrecioEnUnidadPrecio.Should().Be(1.20m);
        l.FactorPrecio.Should().Be(400m);
        factura.BaseImponible.Should().Be(960m);
        factura.CuotaIva.Should().Be(96m);
        factura.Total.Should().Be(1056m);
    }

    [Fact]
    public void Emitir_aplica_retencion_de_irpf()
    {
        var factura = Factura.Emitir(Guid.NewGuid(), Numero(), Fecha, Fecha, Cliente,
            [Linea(1m, 1000m, 21m)], 15m, Reloj).Valor;

        factura.BaseImponible.Should().Be(1000m);
        factura.CuotaIva.Should().Be(210m);
        factura.RetencionIrpf.Should().Be(150m);
        factura.Total.Should().Be(1060m); // 1000 + 210 - 150
    }

    [Fact]
    public void Emitir_aplica_recargo_de_equivalencia()
    {
        // Línea al 21 % con recargo de equivalencia del 5,2 %.
        var linea = new NuevaLinea("Concepto", 1m, 1000m, "IVA21", 21m, PorcentajeRecargo: 5.2m);
        var factura = Factura.Emitir(Guid.NewGuid(), Numero(), Fecha, Fecha, Cliente, [linea], 0m, Reloj).Valor;

        factura.BaseImponible.Should().Be(1000m);
        factura.CuotaIva.Should().Be(210m);
        factura.RecargoEquivalencia.Should().BeTrue();
        factura.RecargoTotal.Should().Be(52m);   // 5,2 % de 1000
        factura.Total.Should().Be(1262m);         // 1000 + 210 + 52
    }

    [Fact]
    public void Emitir_redondea_a_dos_decimales()
    {
        // 33,33 × 3 = 99,99; IVA 21% = 20,9979 -> 21,00
        var factura = Factura.Emitir(Guid.NewGuid(), Numero(), Fecha, Fecha, Cliente,
            [Linea(3m, 33.33m, 21m)], 0m, Reloj).Valor;

        factura.BaseImponible.Should().Be(99.99m);
        factura.CuotaIva.Should().Be(21.00m);
        factura.Total.Should().Be(120.99m);
    }

    [Fact]
    public void Emitir_suma_varias_lineas_con_distinto_iva()
    {
        var factura = Factura.Emitir(Guid.NewGuid(), Numero(), Fecha, Fecha, Cliente,
            [Linea(1m, 100m, 21m), new NuevaLinea("Libro", 1m, 50m, "IVA4", 4m)], 0m, Reloj).Valor;

        factura.BaseImponible.Should().Be(150m);
        factura.CuotaIva.Should().Be(23m); // 21 + 2
        factura.Total.Should().Be(173m);
        factura.Lineas.Should().HaveCount(2);
    }

    [Fact]
    public void Emitir_aplica_descuento_de_linea()
    {
        // 100 con 10% descuento = 90; IVA 21% = 18,90
        var factura = Factura.Emitir(Guid.NewGuid(), Numero(), Fecha, Fecha, Cliente,
            [Linea(1m, 100m, 21m, descuento: 10m)], 0m, Reloj).Valor;

        factura.BaseImponible.Should().Be(90m);
        factura.CuotaIva.Should().Be(18.90m);
    }

    [Fact]
    public void Emitir_falla_sin_lineas()
    {
        Factura.Emitir(Guid.NewGuid(), Numero(), Fecha, Fecha, Cliente, [], 0m, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Emitir_falla_si_fecha_operacion_posterior_a_emision()
    {
        var resultado = Factura.Emitir(Guid.NewGuid(), Numero(), new DateOnly(2026, 1, 10), new DateOnly(2026, 1, 20),
            Cliente, [Linea(1m, 100m, 21m)], 0m, Reloj);

        resultado.EsFallo.Should().BeTrue();
        resultado.Error.Codigo.Should().Be("factura.fechas");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void Emitir_falla_con_cantidad_no_positiva(decimal cantidad)
    {
        Factura.Emitir(Guid.NewGuid(), Numero(), Fecha, Fecha, Cliente, [Linea(cantidad, 100m, 21m)], 0m, Reloj)
            .EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Emitir_falla_con_irpf_excesivo()
    {
        Factura.Emitir(Guid.NewGuid(), Numero(), Fecha, Fecha, Cliente, [Linea(1m, 100m, 21m)], 61m, Reloj)
            .EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Emitir_congela_los_datos_del_cliente()
    {
        var factura = Factura.Emitir(Guid.NewGuid(), Numero(), Fecha, Fecha, Cliente, [Linea(1m, 100m, 21m)], 0m, Reloj).Valor;

        factura.ClienteNombre.Should().Be("Cliente SL");
        factura.ClienteNif.Should().Be("B12345674");
        factura.EventosDominio.Should().ContainSingle(e => e is FacturaEmitida);
    }
}
