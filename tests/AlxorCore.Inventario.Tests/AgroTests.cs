using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Inventario.Tests;

public sealed class AgroTests
{
    private sealed class RelojDePrueba : IReloj
    {
        public DateTimeOffset AhoraUtc => new(2026, 12, 4, 0, 0, 0, TimeSpan.Zero);
    }

    private static readonly Guid Emp = Guid.NewGuid();
    private static readonly IReloj Reloj = new RelojDePrueba();

    [Fact]
    public void Finca_valida_codigo_nombre_y_superficie()
    {
        Finca.Crear(Emp, "", "La Vega").EsFallo.Should().BeTrue();
        Finca.Crear(Emp, "F1", "").EsFallo.Should().BeTrue();
        Finca.Crear(Emp, "F1", "La Vega", superficieHa: -1m).EsFallo.Should().BeTrue();

        var ok = Finca.Crear(Emp, "F1", "La Vega", "Almería", "04-900-0-0-1", 3.5m);
        ok.EsCorrecto.Should().BeTrue();
        ok.Valor.Nombre.Should().Be("La Vega");
        ok.Valor.SuperficieHa.Should().Be(3.5m);
        ok.Valor.Activa.Should().BeTrue();
    }

    [Fact]
    public void Partida_valida_codigo_y_campania()
    {
        Partida.Crear(Emp, "", null, null, null, null, null, null, Reloj).EsFallo.Should().BeTrue();
        Partida.Crear(Emp, "P1", null, null, null, null, 1800, null, Reloj).EsFallo.Should().BeTrue();

        var ok = Partida.Crear(Emp, "P-2026-001", Guid.NewGuid(), Guid.NewGuid(), "Tomate rama", new DateOnly(2026, 11, 20), 2026, "Primera pasada", Reloj);
        ok.EsCorrecto.Should().BeTrue();
        ok.Valor.Cultivo.Should().Be("Tomate rama");
        ok.Valor.Campania.Should().Be(2026);
    }

    [Fact]
    public void Clasificacion_calcula_la_merma_y_valida_las_salidas()
    {
        var partida = Guid.NewGuid();
        var bruto = Guid.NewGuid();
        var alm = Guid.NewGuid();
        var catI = new SalidaClasificacion(Guid.NewGuid(), 300m, "Categoría I");
        var catII = new SalidaClasificacion(Guid.NewGuid(), 150m, "Categoría II");

        var ok = Clasificacion.Crear(Emp, partida, bruto, alm, 500m, new DateOnly(2026, 12, 4), [catI, catII], Reloj);
        ok.EsCorrecto.Should().BeTrue();
        ok.Valor.Merma.Should().Be(50m); // 500 − 300 − 150
        ok.Valor.Lineas.Should().HaveCount(2);

        // Las salidas no pueden superar la materia bruta.
        Clasificacion.Crear(Emp, partida, bruto, alm, 400m, new DateOnly(2026, 12, 4), [catI, catII], Reloj)
            .Error.Codigo.Should().Be("clasificacion.excede_origen");

        // Sin salidas no se puede clasificar.
        Clasificacion.Crear(Emp, partida, bruto, alm, 500m, new DateOnly(2026, 12, 4), [], Reloj)
            .Error.Codigo.Should().Be("clasificacion.sin_salidas");
    }

    [Fact]
    public void El_lote_guarda_la_partida_de_origen()
    {
        var partida = Guid.NewGuid();
        var lote = Lote.Nuevo(Emp, Guid.NewGuid(), "L-1", new FichaLote(new DateOnly(2027, 1, 1), Origen: "Campo", PartidaId: partida), new DateOnly(2026, 12, 4), Reloj);
        lote.PartidaId.Should().Be(partida);

        // Completar añade la partida si no la tenía.
        var lote2 = Lote.Nuevo(Emp, Guid.NewGuid(), "L-2", new FichaLote(), new DateOnly(2026, 12, 4), Reloj);
        lote2.PartidaId.Should().BeNull();
        lote2.Completar(new FichaLote(PartidaId: partida));
        lote2.PartidaId.Should().Be(partida);
    }
}
