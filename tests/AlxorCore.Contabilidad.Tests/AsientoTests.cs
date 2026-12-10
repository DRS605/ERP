using AlxorCore.Contabilidad.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Contabilidad.Tests;

public sealed class RelojFijo : IReloj
{
    public DateTimeOffset AhoraUtc { get; init; } = new(2026, 8, 21, 10, 0, 0, TimeSpan.Zero);
}

public sealed class AsientoTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Fecha = new(2026, 8, 1);

    [Fact]
    public void Asiento_cuadrado_se_crea()
    {
        var lineas = new List<LineaAsiento>
        {
            new("629", 100m, 0m),
            new("472", 21m, 0m),
            new("400", 0m, 121m),
        };
        var r = Asiento.Crear(Empresa, 2026, 1, Fecha, "Compra material", "Compra", lineas, Reloj);
        r.EsCorrecto.Should().BeTrue();
        r.Valor.TotalDebe.Should().Be(121m);
        r.Valor.TotalHaber.Should().Be(121m);
        r.Valor.Apuntes.Should().HaveCount(3);
        r.Valor.EventosDominio.Should().ContainSingle(e => e is AsientoRegistrado);
    }

    [Fact]
    public void Puntear_un_apunte_lo_marca_con_su_referencia()
    {
        var r = Asiento.Crear(Empresa, 2026, 1, Fecha, "Cobro cliente", "Manual",
            new List<LineaAsiento> { new("572", 100m, 0m), new("430", 0m, 100m) }, Reloj);
        var apunte = r.Valor.Apuntes[0];

        var hecho = r.Valor.PuntearApunte(apunte.Id, "EXT-07", Reloj);

        hecho.Should().BeTrue();
        apunte.Punteado.Should().BeTrue();
        apunte.PunteoReferencia.Should().Be("EXT-07");
        apunte.PunteadoEn.Should().Be(Reloj.AhoraUtc);
    }

    [Fact]
    public void Despuntear_un_apunte_retira_la_marca()
    {
        var r = Asiento.Crear(Empresa, 2026, 1, Fecha, "Cobro cliente", "Manual",
            new List<LineaAsiento> { new("572", 100m, 0m), new("430", 0m, 100m) }, Reloj);
        var apunte = r.Valor.Apuntes[0];
        r.Valor.PuntearApunte(apunte.Id, "EXT-07", Reloj);

        r.Valor.DespuntearApunte(apunte.Id).Should().BeTrue();

        apunte.Punteado.Should().BeFalse();
        apunte.PunteoReferencia.Should().BeNull();
    }

    [Fact]
    public void Puntear_un_apunte_inexistente_devuelve_falso()
    {
        var r = Asiento.Crear(Empresa, 2026, 1, Fecha, "Cobro cliente", "Manual",
            new List<LineaAsiento> { new("572", 100m, 0m), new("430", 0m, 100m) }, Reloj);

        r.Valor.PuntearApunte(Guid.NewGuid(), null, Reloj).Should().BeFalse();
    }

    [Fact]
    public void Asiento_descuadrado_falla()
    {
        var lineas = new List<LineaAsiento> { new("629", 100m, 0m), new("400", 0m, 90m) };
        var r = Asiento.Crear(Empresa, 2026, 1, Fecha, "Mal", "Manual", lineas, Reloj);
        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("asiento.descuadrado");
    }

    [Fact]
    public void Asiento_descuadrado_se_crea_si_se_permite()
    {
        var lineas = new List<LineaAsiento> { new("629", 100m, 0m), new("400", 0m, 90m) };
        var r = Asiento.Crear(Empresa, 2026, 1, Fecha, "Ajuste", "Manual", lineas, Reloj, permitirDescuadre: true);
        r.EsCorrecto.Should().BeTrue();
        r.Valor.TotalDebe.Should().Be(100m);
        r.Valor.TotalHaber.Should().Be(90m);
    }

    [Fact]
    public void Asiento_a_cero_falla_aunque_se_permita_descuadre()
    {
        var lineas = new List<LineaAsiento> { new("629", 0m, 0m), new("400", 0m, 0m) };
        var r = Asiento.Crear(Empresa, 2026, 1, Fecha, "Vacío", "Manual", lineas, Reloj, permitirDescuadre: true);
        r.EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Apunte_con_debe_y_haber_a_la_vez_falla()
    {
        var lineas = new List<LineaAsiento> { new("629", 100m, 100m), new("400", 0m, 100m) };
        var r = Asiento.Crear(Empresa, 2026, 1, Fecha, "Mal", "Manual", lineas, Reloj);
        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("asiento.apunte_invalido");
    }

    [Fact]
    public void Asiento_con_una_sola_linea_falla()
    {
        var r = Asiento.Crear(Empresa, 2026, 1, Fecha, "Solo una", "Manual", new List<LineaAsiento> { new("570", 100m, 0m) }, Reloj);
        r.EsFallo.Should().BeTrue();
        r.Error.Codigo.Should().Be("asiento.pocas_lineas");
    }

    [Fact]
    public void Cuenta_codigo_no_numerico_falla()
    {
        Cuenta.Crear(Empresa, "ABC", "Mala").EsFallo.Should().BeTrue();
        Cuenta.Crear(Empresa, "600", "Compras").EsCorrecto.Should().BeTrue();
    }
}
