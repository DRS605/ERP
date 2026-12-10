using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Informes.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

public class CarteraMultiplazoTests
{
    private static readonly Guid Factura = Guid.NewGuid();

    private static IReadOnlyDictionary<Guid, IReadOnlyList<VencimientoFacturaDto>> ConVencimientos(params VencimientoFacturaDto[] vs) =>
        new Dictionary<Guid, IReadOnlyList<VencimientoFacturaDto>> { [Factura] = vs };

    [Fact]
    public void Reparte_el_cobrado_fifo_cubriendo_antes_los_vencimientos_mas_antiguos()
    {
        var venc = ConVencimientos(
            new VencimientoFacturaDto(1, new DateOnly(2025, 2, 1), 100m),
            new VencimientoFacturaDto(2, new DateOnly(2025, 3, 1), 100m),
            new VencimientoFacturaDto(3, new DateOnly(2025, 4, 1), 100m));

        var pendientes = CarteraMultiplazo.PendientePorVencimiento(Factura, 300m, new DateOnly(2025, 4, 1), 150m, venc);

        pendientes.Select(p => p.Pendiente).Should().ContainInOrder(0m, 50m, 100m);
    }

    [Fact]
    public void Sin_vencimientos_registrados_cae_en_un_unico_vencimiento_por_el_total()
    {
        var vacio = new Dictionary<Guid, IReadOnlyList<VencimientoFacturaDto>>();

        var pendientes = CarteraMultiplazo.PendientePorVencimiento(Factura, 100m, new DateOnly(2025, 5, 10), 40m, vacio);

        pendientes.Should().ContainSingle();
        pendientes[0].Fecha.Should().Be(new DateOnly(2025, 5, 10));
        pendientes[0].Pendiente.Should().Be(60m);
    }

    [Fact]
    public void Un_cobro_total_deja_todos_los_vencimientos_a_cero()
    {
        var venc = ConVencimientos(
            new VencimientoFacturaDto(1, new DateOnly(2025, 2, 1), 60m),
            new VencimientoFacturaDto(2, new DateOnly(2025, 3, 1), 40m));

        var pendientes = CarteraMultiplazo.PendientePorVencimiento(Factura, 100m, new DateOnly(2025, 3, 1), 100m, venc);

        pendientes.Should().OnlyContain(p => p.Pendiente == 0m);
    }
}
