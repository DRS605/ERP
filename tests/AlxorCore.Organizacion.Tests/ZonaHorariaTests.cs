using System.Globalization;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests;

/// <summary>El día y la hora de la empresa, que son los de su domicilio y no los de Greenwich.</summary>
public class ZonaHorariaTests
{
    private sealed class Reloj(string instante) : IReloj
    {
        public DateTimeOffset AhoraUtc { get; } = DateTimeOffset.Parse(instante, CultureInfo.InvariantCulture);

        public ZonaHoraria Zona { get; init; } = ZonaHoraria.Peninsula;
    }

    [Theory]
    [InlineData("2026-07-22T22:30:00Z", "2026-07-23 00:30 +02:00", "2026-07-22 23:30 +01:00")]
    [InlineData("2026-12-31T23:15:00Z", "2027-01-01 00:15 +01:00", "2026-12-31 23:15 +00:00")]
    [InlineData("2027-01-01T00:00:00Z", "2027-01-01 01:00 +01:00", "2027-01-01 00:00 +00:00")]
    [InlineData("2026-12-31T22:59:00Z", "2026-12-31 23:59 +01:00", "2026-12-31 22:59 +00:00")]
    // El cambio de hora es en el mismo instante en toda España.
    [InlineData("2026-03-29T00:59:00Z", "2026-03-29 01:59 +01:00", "2026-03-29 00:59 +00:00")]
    [InlineData("2026-03-29T01:00:00Z", "2026-03-29 03:00 +02:00", "2026-03-29 02:00 +01:00")]
    [InlineData("2026-10-25T00:59:00Z", "2026-10-25 02:59 +02:00", "2026-10-25 01:59 +01:00")]
    [InlineData("2026-10-25T01:00:00Z", "2026-10-25 02:00 +01:00", "2026-10-25 01:00 +00:00")]
    public void La_hora_es_la_de_la_peninsula_y_en_canarias_una_menos(string instante, string peninsula, string canarias)
    {
        static string Texto(DateTimeOffset d) => d.ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture);
        IReloj aqui = new Reloj(instante);
        IReloj alli = new Reloj(instante) { Zona = ZonaHoraria.Canarias };

        (Texto(aqui.Ahora), Texto(alli.Ahora)).Should().Be((peninsula, canarias));
        aqui.Hoy.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture).Should().Be(peninsula[..10]);
        alli.Hoy.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture).Should().Be(canarias[..10]);
    }

    [Fact]
    public void Cada_dia_empieza_a_medianoche_de_aqui()
    {
        var zona = ZonaHoraria.Peninsula;
        zona.Inicio(new DateOnly(2026, 7, 23)).Should().Be(new DateTimeOffset(2026, 7, 22, 22, 0, 0, TimeSpan.Zero));
        zona.Inicio(new DateOnly(2027, 1, 1)).Should().Be(new DateTimeOffset(2026, 12, 31, 23, 0, 0, TimeSpan.Zero));
        zona.Fin(new DateOnly(2026, 12, 31)).Should().Be(zona.Inicio(new DateOnly(2027, 1, 1)));
        ZonaHoraria.Canarias.Inicio(new DateOnly(2026, 7, 23)).Should().Be(new DateTimeOffset(2026, 7, 22, 23, 0, 0, TimeSpan.Zero));
        zona.Instante(new DateOnly(2026, 7, 23), new TimeOnly(3, 0)).Should().Be(new DateTimeOffset(2026, 7, 23, 1, 0, 0, TimeSpan.Zero));
        zona.Inicio(new DateOnly(2027, 1, 1)).Offset.Should().Be(TimeSpan.Zero, "la base de datos solo admite UTC");

        // Sin salirse de las fechas que existen.
        (zona.Inicio(DateOnly.MinValue), zona.Fin(DateOnly.MaxValue)).Should().Be((DateTimeOffset.MinValue, DateTimeOffset.MaxValue));
    }

    [Theory]
    [InlineData("ES", "35001", "Atlantic/Canary")]
    [InlineData(null, " 38 003 ", "Atlantic/Canary")]
    [InlineData("es", "28001", "Europe/Madrid")]
    [InlineData("ES", "51001", "Europe/Madrid")]
    [InlineData("ES", "", "Europe/Madrid")]
    [InlineData("ES", null, "Europe/Madrid")]
    [InlineData("FR", "35000", "Europe/Madrid")] // Rennes
    public void La_zona_es_la_del_domicilio(string? pais, string? codigoPostal, string zona) => ZonaHoraria.De(pais, codigoPostal).Nombre.Should().Be(zona);

    [Fact]
    public void Un_reloj_sin_empresa_va_con_la_peninsula()
    {
        IReloj reloj = new RelojSistema();
        reloj.Zona.Should().BeSameAs(ZonaHoraria.Peninsula);
        reloj.Hoy.Should().Be(DateOnly.FromDateTime(reloj.Ahora.DateTime));
    }
}
