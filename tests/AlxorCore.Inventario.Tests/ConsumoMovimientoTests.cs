using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Inventario.Tests;

/// <summary>
/// Movimiento de consumo con destino analítico (Inc INV-ANA1): el movimiento registra el tipo Consumo y
/// las dimensiones analíticas (centro de coste y proyecto).
/// </summary>
public class ConsumoMovimientoTests
{
    private sealed class RelojDePrueba : IReloj
    {
        public DateTimeOffset AhoraUtc { get; } = new(2026, 3, 1, 0, 0, 0, TimeSpan.Zero);
    }

    private static readonly IReloj Reloj = new RelojDePrueba();
    private static readonly Guid Empresa = Guid.NewGuid();

    [Fact]
    public void Registrar_consumo_guarda_centro_y_proyecto()
    {
        var centro = Guid.NewGuid();
        var proyecto = Guid.NewGuid();
        var m = MovimientoInventario.Registrar(Empresa, Guid.NewGuid(), Guid.NewGuid(), null,
            TipoMovimientoInventario.Consumo, -10m, new DateOnly(2026, 3, 1), "Consumo", null, Reloj,
            costeUnitario: 5m, centroCosteId: centro, proyectoId: proyecto);

        m.Tipo.Should().Be(TipoMovimientoInventario.Consumo);
        m.CentroCosteId.Should().Be(centro);
        m.ProyectoId.Should().Be(proyecto);
        m.CosteUnitario.Should().Be(5m);
        m.Cantidad.Should().Be(-10m);
    }

    [Fact]
    public void Ids_analiticos_vacios_quedan_nulos()
    {
        var m = MovimientoInventario.Registrar(Empresa, Guid.NewGuid(), Guid.NewGuid(), null,
            TipoMovimientoInventario.Consumo, -1m, new DateOnly(2026, 3, 1), "Consumo", null, Reloj,
            centroCosteId: Guid.Empty, proyectoId: Guid.Empty);

        m.CentroCosteId.Should().BeNull();
        m.ProyectoId.Should().BeNull();
    }
}
