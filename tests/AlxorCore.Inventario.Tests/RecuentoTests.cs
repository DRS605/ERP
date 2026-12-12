using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Inventario.Tests;

public sealed class RecuentoTests
{
    private sealed class RelojDePrueba : IReloj
    {
        public DateTimeOffset AhoraUtc { get; } = new(2026, 12, 12, 10, 0, 0, TimeSpan.Zero);
    }

    private static readonly IReloj Reloj = new RelojDePrueba();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Almacen = Guid.NewGuid();

    private static Recuento Abrir(params decimal[] teoricos)
    {
        var fotos = teoricos.Select(t => new Recuento.ExistenciaTeorica(Guid.NewGuid(), null, null, t)).ToList();
        return Recuento.Abrir(Empresa, Almacen, "Prueba", new DateOnly(2026, 12, 12), fotos, Reloj).Valor;
    }

    [Fact]
    public void Abrir_crea_una_linea_por_existencia()
    {
        var r = Abrir(10m, 5m);
        r.Estado.Should().Be(EstadoRecuento.Abierto);
        r.Lineas.Should().HaveCount(2);
        r.Lineas.Should().OnlyContain(l => !l.Contada);
    }

    [Fact]
    public void Abrir_sin_existencias_falla()
    {
        Recuento.Abrir(Empresa, Almacen, null, new DateOnly(2026, 12, 12), [], Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Contar_calcula_la_diferencia()
    {
        var r = Abrir(10m);
        var linea = r.Lineas[0];
        r.Contar(linea.Id, 8m).EsCorrecto.Should().BeTrue();
        linea.Contada.Should().BeTrue();
        linea.Diferencia.Should().Be(-2m);
    }

    [Fact]
    public void Contar_cantidad_negativa_falla()
    {
        var r = Abrir(10m);
        r.Contar(r.Lineas[0].Id, -1m).Error.Codigo.Should().Be("recuento.cantidad_negativa");
    }

    [Fact]
    public void Aplicar_devuelve_solo_las_lineas_contadas_con_diferencia()
    {
        var r = Abrir(10m, 5m, 3m);
        r.Contar(r.Lineas[0].Id, 8m);   // diferencia -2
        r.Contar(r.Lineas[1].Id, 5m);   // sin diferencia
        // la tercera no se cuenta
        var aplicar = r.Aplicar(Reloj);
        aplicar.EsCorrecto.Should().BeTrue();
        aplicar.Valor.Should().HaveCount(1);
        aplicar.Valor[0].Diferencia.Should().Be(-2m);
        r.Estado.Should().Be(EstadoRecuento.Aplicado);
    }

    [Fact]
    public void No_se_puede_aplicar_dos_veces()
    {
        var r = Abrir(10m);
        r.Contar(r.Lineas[0].Id, 9m);
        r.Aplicar(Reloj);
        r.Aplicar(Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void No_se_puede_contar_tras_aplicar()
    {
        var r = Abrir(10m);
        r.Aplicar(Reloj);
        r.Contar(r.Lineas[0].Id, 9m).Error.Codigo.Should().Be("recuento.no_abierto");
    }

    [Fact]
    public void Anular_cierra_sin_diferencias()
    {
        var r = Abrir(10m);
        r.Anular().EsCorrecto.Should().BeTrue();
        r.Estado.Should().Be(EstadoRecuento.Anulado);
        r.Anular().EsFallo.Should().BeTrue();   // ya no está abierto
    }
}
