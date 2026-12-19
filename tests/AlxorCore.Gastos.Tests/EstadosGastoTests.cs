using AlxorCore.Gastos.Aplicacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Gastos.Tests;

/// <summary>Criterio único de qué gasto computa en impuestos, libros e informes.</summary>
public class EstadosGastoTests
{
    [Theory]
    [InlineData("Registrado", true)]
    [InlineData("registrado", true)]
    [InlineData("Anulado", false)]
    [InlineData("PendienteAprobacion", false)]
    [InlineData("", false)]
    public void Solo_computa_el_gasto_registrado(string estado, bool computa) =>
        EstadosGasto.Computa(estado).Should().Be(computa);
}
