using AlxorCore.Contabilidad.Aplicacion;
using AlxorCore.Contabilidad.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Contabilidad.Tests;

/// <summary>
/// Apuntes de un documento con importes negativos (rectificativa que rebaja la factura): cada importe
/// negativo pasa a la columna contraria y el asiento sigue cuadrado.
/// </summary>
public class NormalizarApuntesTests
{
    [Fact]
    public void Un_debe_negativo_es_un_haber_y_un_haber_negativo_es_un_debe()
    {
        var lineas = PosterDocumento.Normalizar(
        [
            new LineaAsiento("4300", -121m, 0m),
            new LineaAsiento("700", 0m, -100m),
            new LineaAsiento("477", 0m, -21m),
        ]);

        lineas.Should().Equal(
            new LineaAsiento("4300", 0m, 121m),
            new LineaAsiento("700", 100m, 0m),
            new LineaAsiento("477", 21m, 0m));
        lineas.Sum(l => l.Debe).Should().Be(lineas.Sum(l => l.Haber));
    }

    [Fact]
    public void Quita_los_apuntes_a_cero_y_deja_los_positivos_como_estan()
    {
        var lineas = PosterDocumento.Normalizar(
        [
            new LineaAsiento("4300", 10m, 0m, "c"),
            new LineaAsiento("477", 0m, 0m),
            new LineaAsiento("700", 0m, 10m, "c"),
        ]);

        lineas.Should().Equal(new LineaAsiento("4300", 10m, 0m, "c"), new LineaAsiento("700", 0m, 10m, "c"));
    }
}
