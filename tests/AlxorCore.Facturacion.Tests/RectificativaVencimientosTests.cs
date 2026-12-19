using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>La rectificativa sustituye a la original en la cartera con sus mismos plazos.</summary>
public class RectificativaVencimientosTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Emision = new(2026, 1, 15);
    private static readonly ClienteFacturado Cliente =
        new(Guid.NewGuid(), "Cliente SL", "B12345674", "Calle 1", "28001", "Madrid", "Madrid", "ES");

    private static Factura Emitir(DateOnly fecha, decimal precio, int numero = 1) =>
        Factura.Emitir(Guid.NewGuid(), new NumeroFactura("FA", 2026, numero), fecha, fecha, Cliente,
            [new NuevaLinea("Mercancía", 1m, precio, "IVA21", 21m)], 0m, Reloj).Valor;

    [Fact]
    public void Reparte_el_nuevo_total_en_los_plazos_de_la_original_en_la_misma_proporcion()
    {
        var original = Emitir(Emision, 100m);               // 121,00 en 3 plazos de 30 días
        original.GenerarVencimientos(true, 30, 3, 30, null);
        var rect = Emitir(Emision.AddDays(5), 50m, 2);       // 60,50

        rect.GenerarVencimientosComo(original.Vencimientos, original.Total);

        rect.Vencimientos.Should().HaveCount(3);
        rect.Vencimientos.Select(v => v.Fecha).Should().Equal(original.Vencimientos.Select(v => v.Fecha));
        rect.Vencimientos.Sum(v => v.Importe).Should().Be(rect.Total);
        rect.Vencimientos.Select(v => v.Numero).Should().Equal(1, 2, 3);
        rect.FechaVencimiento.Should().Be(original.Vencimientos[^1].Fecha);
        foreach (var v in rect.Vencimientos)
        {
            v.Importe.Should().BeApproximately(rect.Total / 3m, 0.02m);
        }
    }

    [Fact]
    public void Un_plazo_ya_vencido_al_rectificar_vence_en_la_fecha_de_la_rectificativa()
    {
        var original = Emitir(Emision, 100m);
        original.GenerarVencimientos(true, 30, 2, 30, null);  // 14-feb y 16-mar
        var fechaRect = Emision.AddDays(40);
        var rect = Emitir(fechaRect, 80m, 2);

        rect.GenerarVencimientosComo(original.Vencimientos, original.Total);

        rect.Vencimientos[0].Fecha.Should().Be(fechaRect);
        rect.Vencimientos[1].Fecha.Should().Be(original.Vencimientos[1].Fecha);
        rect.Vencimientos.Sum(v => v.Importe).Should().Be(rect.Total);
    }

    [Fact]
    public void Sin_plazos_en_la_original_vence_entera_al_emitirse()
    {
        var original = Emitir(Emision, 100m);
        var rect = Emitir(Emision.AddDays(3), 70m, 2);

        rect.GenerarVencimientosComo([], original.Total);

        rect.Vencimientos.Should().ContainSingle();
        rect.Vencimientos[0].Fecha.Should().Be(Emision.AddDays(3));
        rect.Vencimientos[0].Importe.Should().Be(rect.Total);
        rect.FechaVencimiento.Should().Be(Emision.AddDays(3));
    }
}
