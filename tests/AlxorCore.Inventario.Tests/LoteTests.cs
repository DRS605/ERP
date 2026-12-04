using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Inventario.Tests;

public sealed class LoteTests
{
    private sealed class RelojDePrueba : IReloj
    {
        public DateTimeOffset AhoraUtc => new(2026, 12, 4, 0, 0, 0, TimeSpan.Zero);
    }

    private static readonly Guid Emp = Guid.NewGuid();
    private static readonly IReloj Reloj = new RelojDePrueba();
    private static readonly DateOnly Hoy = new(2026, 12, 4);

    private static Lote Nuevo(DateOnly? caducidad, string? origen = "Proveedor SL") =>
        Lote.Nuevo(Emp, Guid.NewGuid(), "L-2026-01", caducidad, origen, Hoy, Reloj);

    [Fact]
    public void Dias_para_caducar_y_caducado()
    {
        var caduca = Nuevo(Hoy.AddDays(5));
        caduca.DiasParaCaducar(Hoy).Should().Be(5);
        caduca.EstaCaducado(Hoy).Should().BeFalse();

        var vencido = Nuevo(Hoy.AddDays(-2));
        vencido.DiasParaCaducar(Hoy).Should().Be(-2);
        vencido.EstaCaducado(Hoy).Should().BeTrue();
    }

    [Fact]
    public void Sin_caducidad_no_caduca()
    {
        var l = Nuevo(null);
        l.DiasParaCaducar(Hoy).Should().BeNull();
        l.EstaCaducado(Hoy).Should().BeFalse();
    }

    [Fact]
    public void Completar_solo_sobrescribe_si_llega_valor()
    {
        var l = Nuevo(Hoy.AddDays(10), "Origen A");

        // Una reentrada sin datos no borra lo que ya había.
        l.Completar(null, null);
        l.Caducidad.Should().Be(Hoy.AddDays(10));
        l.Origen.Should().Be("Origen A");

        // Una reentrada con datos los actualiza.
        l.Completar(Hoy.AddDays(20), "Origen B");
        l.Caducidad.Should().Be(Hoy.AddDays(20));
        l.Origen.Should().Be("Origen B");
    }

    [Fact]
    public void El_codigo_es_obligatorio()
    {
        var accion = () => Lote.Nuevo(Emp, Guid.NewGuid(), "  ", null, null, Hoy, Reloj);
        accion.Should().Throw<ArgumentException>();
    }
}
