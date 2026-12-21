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

    [Fact]
    public void Anular_un_consumo_devuelve_lo_mismo_al_mismo_sitio_y_coste()
    {
        var consumo = Consumo(new DateOnly(2026, 2, 10));

        var anulacion = consumo.AnularConsumo(Reloj).Valor;

        (anulacion.Tipo, anulacion.Cantidad, anulacion.CosteUnitario, anulacion.Importe).Should().Be((TipoMovimientoInventario.Consumo, 3m, 1.255m, 3.77m));
        (anulacion.ProductoId, anulacion.AlmacenId, anulacion.UbicacionId, anulacion.Lote).Should().Be((consumo.ProductoId, consumo.AlmacenId, consumo.UbicacionId, "L1"));
        (anulacion.CentroCosteId, anulacion.AnulaMovimientoId, anulacion.Motivo).Should().Be((consumo.CentroCosteId, consumo.Id, "Anulación: Limpieza"));
        anulacion.Fecha.Should().Be(new DateOnly(2026, 3, 1), "la mercancía vuelve hoy, no el día en que salió");
        anulacion.AnularConsumo(Reloj).Error.Codigo.Should().Be("consumo.no_anulable", "una anulación no se anula");
    }

    [Fact]
    public void La_anulacion_nunca_va_antes_que_el_consumo_y_solo_se_anulan_consumos()
    {
        Consumo(new DateOnly(2026, 3, 20)).AnularConsumo(Reloj).Valor.Fecha.Should().Be(new DateOnly(2026, 3, 20));

        var venta = MovimientoInventario.Registrar(Empresa, Guid.NewGuid(), Guid.NewGuid(), null, TipoMovimientoInventario.Venta, -1m, new DateOnly(2026, 3, 1), null, null, Reloj);
        venta.AnularConsumo(Reloj).Error.Codigo.Should().Be("consumo.no_anulable");
    }

    private static MovimientoInventario Consumo(DateOnly fecha) => MovimientoInventario.Registrar(Empresa, Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
        TipoMovimientoInventario.Consumo, -3m, fecha, "Limpieza", "V-1", Reloj, "L1", 1.255m, Guid.NewGuid());
}
