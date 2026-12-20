using AlxorCore.Tesoreria.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Tesoreria.Tests;

/// <summary>T3c: estado del riesgo de un cliente frente a su límite.</summary>
public class SituacionRiesgoTests
{
    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    public void Sin_limite_no_hay_disponible_ni_porcentaje(int? limite)
    {
        var (disponible, porcentaje, estado) = CalculoRiesgoClientes.Situacion(limite, 5000m);

        disponible.Should().BeNull();
        porcentaje.Should().BeNull();
        estado.Should().Be(EstadoRiesgo.SinLimite);
    }

    [Theory]
    [InlineData(1000, 0, 1000, 0, EstadoRiesgo.Holgado)]
    [InlineData(1000, 799.99, 200.01, 80.0, EstadoRiesgo.Holgado)]
    [InlineData(1000, 800, 200, 80.0, EstadoRiesgo.CercaDelLimite)]
    [InlineData(1000, 1000, 0, 100.0, EstadoRiesgo.CercaDelLimite)]
    [InlineData(1000, 1250.5, -250.5, 125.1, EstadoRiesgo.Superado)]
    public void Calcula_disponible_porcentaje_y_estado(decimal limite, decimal riesgo, decimal disponible, decimal porcentaje, EstadoRiesgo estado)
    {
        var r = CalculoRiesgoClientes.Situacion(limite, riesgo);

        r.Disponible.Should().Be(disponible);
        r.Porcentaje.Should().Be(porcentaje);
        r.Estado.Should().Be(estado);
    }
}
