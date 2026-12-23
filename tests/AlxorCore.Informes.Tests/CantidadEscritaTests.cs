using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Informes.Tests;

public sealed class CantidadEscritaTests
{
    [Theory]
    [InlineData(1, "caja", "1 caja")]
    [InlineData(5, "caja", "5 cajas")]
    [InlineData(0, "palé", "0 palés")]
    [InlineData(6, "bidón", "6 bidones")]
    [InlineData(3, "barril", "3 barriles")]
    [InlineData(2, "par", "2 pares")]
    [InlineData(-1, "par", "-1 par")]
    [InlineData(12, "kg", "12 kg")]
    [InlineData(12, "ud", "12 ud")]
    [InlineData(4, "Caja de 6", "4 Caja de 6")]
    [InlineData(4, null, "4")]
    public void La_unidad_va_en_plural_salvo_las_abreviaturas(int cantidad, string? unidad, string escrito) => CantidadEscrita.Con(cantidad, unidad).Should().Be(escrito);
}
