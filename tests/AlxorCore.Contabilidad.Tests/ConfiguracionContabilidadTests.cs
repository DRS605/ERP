using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Contabilidad.Tests;

public sealed class ConfiguracionContabilidadTests
{
    private static readonly IReloj Reloj = new RelojFijo();

    private static ConfiguracionContabilidad Nueva() =>
        new(Guid.NewGuid(), ModoContabilidad.Completo);

    [Fact]
    public void Sin_bloqueo_admite_cualquier_fecha()
    {
        var cfg = Nueva();

        cfg.FechaBloqueo.Should().BeNull();
        cfg.PermiteAsientoEn(new DateOnly(2020, 1, 1)).Should().BeTrue();
        cfg.PermiteAsientoEn(new DateOnly(2030, 12, 31)).Should().BeTrue();
    }

    [Fact]
    public void Con_bloqueo_rechaza_la_fecha_tope_y_anteriores_y_admite_posteriores()
    {
        var cfg = Nueva();

        cfg.EstablecerBloqueo(new DateOnly(2026, 6, 30), Reloj);

        cfg.PermiteAsientoEn(new DateOnly(2026, 6, 30)).Should().BeFalse(); // la propia fecha tope está cerrada
        cfg.PermiteAsientoEn(new DateOnly(2026, 6, 29)).Should().BeFalse();
        cfg.PermiteAsientoEn(new DateOnly(2026, 7, 1)).Should().BeTrue();
        cfg.BloqueoActualizadoEn.Should().Be(Reloj.AhoraUtc);
    }

    [Fact]
    public void Reabrir_con_null_vuelve_a_admitir_todo()
    {
        var cfg = Nueva();
        cfg.EstablecerBloqueo(new DateOnly(2026, 6, 30), Reloj);

        cfg.EstablecerBloqueo(null, Reloj);

        cfg.FechaBloqueo.Should().BeNull();
        cfg.PermiteAsientoEn(new DateOnly(2026, 1, 1)).Should().BeTrue();
    }
}
