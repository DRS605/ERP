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
        Lote.Nuevo(Emp, Guid.NewGuid(), "L-2026-01", new FichaLote(caducidad, Origen: origen), Hoy, Reloj);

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
        l.Completar(new FichaLote());
        l.Caducidad.Should().Be(Hoy.AddDays(10));
        l.Origen.Should().Be("Origen A");

        // Una reentrada con datos los actualiza.
        l.Completar(new FichaLote(Hoy.AddDays(20), Origen: "Origen B"));
        l.Caducidad.Should().Be(Hoy.AddDays(20));
        l.Origen.Should().Be("Origen B");
    }

    [Fact]
    public void Corregir_deja_vacio_lo_que_llega_vacio_y_no_admite_que_caduque_antes_de_fabricarse()
    {
        var l = Lote.Nuevo(Emp, Guid.NewGuid(), "L1", new FichaLote(Hoy.AddDays(10), Hoy.AddDays(-5), "Origen A", LoteProveedor: " PROV-9 "), Hoy, Reloj);
        l.LoteProveedor.Should().Be("PROV-9");

        l.Corregir(Hoy.AddDays(-6), Hoy.AddDays(-5), null, null).Error.Codigo.Should().Be("lote.fechas_no_validas");
        l.Caducidad.Should().Be(Hoy.AddDays(10), "un fallo no toca nada");

        l.Corregir(Hoy.AddDays(30), null, "  ", " Etiqueta mal impresa ").EsCorrecto.Should().BeTrue();
        (l.Caducidad, l.FechaFabricacion, l.LoteProveedor, l.Observaciones, l.Origen).Should().Be((Hoy.AddDays(30), null, null, "Etiqueta mal impresa", "Origen A"));

        l.Corregir(null, null, new string('x', 81), null).Error.Codigo.Should().Be("lote.texto_largo");
    }

    [Fact]
    public void El_codigo_es_obligatorio()
    {
        var accion = () => Lote.Nuevo(Emp, Guid.NewGuid(), "  ", new FichaLote(), Hoy, Reloj);
        accion.Should().Throw<ArgumentException>();
    }
}
