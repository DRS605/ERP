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

    [Fact]
    public void Las_raices_por_defecto_son_null()
    {
        var cfg = Nueva();
        cfg.RaizClientes.Should().BeNull();
        cfg.RaizProveedores.Should().BeNull();
        cfg.RaizAcreedores.Should().BeNull();
        cfg.RaizTrabajadores.Should().BeNull();
    }

    [Fact]
    public void Una_raiz_que_extiende_la_del_PGC_se_acepta()
    {
        var cfg = Nueva();
        var r = cfg.CambiarRaices(("4300", "430"), (null, "400"), (null, "410"), (null, "465"));
        r.EsCorrecto.Should().BeTrue();
        cfg.RaizClientes.Should().Be("4300");
        cfg.RaizProveedores.Should().BeNull();
    }

    [Fact]
    public void Una_raiz_igual_a_la_del_PGC_se_guarda_como_null()
    {
        var cfg = Nueva();
        var r = cfg.CambiarRaices(("430", "430"), (null, "400"), (null, "410"), (null, "465"));
        r.EsCorrecto.Should().BeTrue();
        cfg.RaizClientes.Should().BeNull();
    }

    [Fact]
    public void Una_raiz_fuera_del_grupo_del_PGC_falla()
    {
        var cfg = Nueva();
        var r = cfg.CambiarRaices(("5700", "430"), (null, "400"), (null, "410"), (null, "465"));
        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("contabilidad.raiz_fuera_grupo");
        cfg.RaizClientes.Should().BeNull(); // atómica: no cambia nada
    }

    [Fact]
    public void Una_raiz_no_numerica_falla()
    {
        var cfg = Nueva();
        var r = cfg.CambiarRaices(("43X0", "430"), (null, "400"), (null, "410"), (null, "465"));
        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("contabilidad.raiz_invalida");
    }

    [Fact]
    public void Una_raiz_demasiado_larga_falla()
    {
        var cfg = Nueva();
        var larga = "430" + new string('0', ConfiguracionContabilidad.LongitudRaizMaxima);
        var r = cfg.CambiarRaices((larga, "430"), (null, "400"), (null, "410"), (null, "465"));
        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("contabilidad.raiz_larga");
    }
}
