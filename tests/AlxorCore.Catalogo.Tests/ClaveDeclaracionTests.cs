using AlxorCore.Catalogo.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Catalogo.Tests;

/// <summary>Cómo se declara cada tipo de IVA en VERI*FACTU y en el SII.</summary>
public class ClaveDeclaracionTests
{
    [Fact]
    public void Las_claves_de_cada_clase_son_de_las_que_admite_la_AEAT_juntas()
    {
        foreach (var clase in Enum.GetValues<ClaseIva>())
        {
            var porcentaje = clase.Repercute() ? 21m : 0m;
            var (bienes, servicios) = (ClavesDeclaracion.DeClase(clase), ClavesDeclaracion.DeClase(clase, servicio: true));
            ClavesDeclaracion.Comprobar(clase, porcentaje, bienes.Regimen, bienes.Calificacion).Should().BeNull($"{clase} se declara con {bienes}");
            ClavesDeclaracion.Comprobar(clase, porcentaje, bienes.Regimen, null).Should().BeNull($"{clase} se declara con {bienes.Regimen}");
            ClavesDeclaracion.Comprobar(clase, porcentaje, servicios.Regimen, servicios.Calificacion).Should().BeNull($"{clase} se declara con {servicios}");
            ClavesDeclaracion.Comprobar(clase, porcentaje, null, null).Should().BeNull();
        }
    }

    [Theory]
    [InlineData(ClaseIva.Ordinario, 21, "11", null, null)]
    [InlineData(ClaseIva.Ordinario, 10, "11", null, "tipoiva.claves_incompatibles")]
    [InlineData(ClaseIva.Ordinario, 21, "02", null, "tipoiva.claves_incompatibles")]
    [InlineData(ClaseIva.Ordinario, 21, null, "E1", "tipoiva.claves_incompatibles")]
    [InlineData(ClaseIva.Ordinario, 21, "99", null, "tipoiva.clave_regimen")]
    [InlineData(ClaseIva.Ordinario, 21, null, "S9", "tipoiva.calificacion")]
    [InlineData(ClaseIva.Exento, 0, null, "E6", null)]
    [InlineData(ClaseIva.Exento, 0, null, "E2", "tipoiva.claves_incompatibles")]
    [InlineData(ClaseIva.Exento, 0, "02", "E3", null)]
    [InlineData(ClaseIva.Exento, 0, null, "S1", "tipoiva.claves_incompatibles")]
    [InlineData(ClaseIva.NoSujeto, 0, "08", "N2", null)]
    [InlineData(ClaseIva.NoSujeto, 0, "08", null, "tipoiva.claves_incompatibles")]
    [InlineData(ClaseIva.NoSujeto, 0, "10", null, null)]
    [InlineData(ClaseIva.AgenciasViajes, 0, "09", null, null)]
    [InlineData(ClaseIva.Igic, 7, "18", null, null)]
    [InlineData(ClaseIva.CriterioCaja, 21, null, "N1", "tipoiva.claves_incompatibles")]
    public void Un_tipo_puede_llevar_otras_si_la_AEAT_las_admite(ClaseIva clase, int porcentaje, string? regimen, string? calificacion, string? error) =>
        (ClavesDeclaracion.Comprobar(clase, porcentaje, regimen, calificacion)?.Codigo).Should().Be(error);

    [Fact]
    public void Un_servicio_a_otro_pais_no_esta_exento_sino_no_sujeto()
    {
        ClavesDeclaracion.De(ClaseIva.Intracomunitario, null, null).Should().Be(new ClaveDeclaracion("01", "E5"));
        ClavesDeclaracion.De(ClaseIva.Intracomunitario, null, null, servicio: true).Should().Be(new ClaveDeclaracion("01", "N2"));
        ClavesDeclaracion.De(ClaseIva.Exportacion, null, null, servicio: true).Should().Be(new ClaveDeclaracion("01", "N2"));
        ClavesDeclaracion.De(ClaseIva.Exportacion, "02", null, servicio: true).Should().Be(new ClaveDeclaracion("02", "E2"), "lleva puesta la de los bienes");
        ClavesDeclaracion.De(ClaseIva.Exportacion, null, "E2", servicio: true).Should().Be(new ClaveDeclaracion("02", "E2"));
        ClavesDeclaracion.De(ClaseIva.Intracomunitario, "01", null, servicio: true).Should().Be(new ClaveDeclaracion("01", "N2"));
        ClavesDeclaracion.De(ClaseIva.Ordinario, null, null, emisorEnRecargo: true).Should().Be(new ClaveDeclaracion("18", "S1"));
        ClavesDeclaracion.De(ClaseIva.Ordinario, "11", null, emisorEnRecargo: true).Should().Be(new ClaveDeclaracion("11", "S1"));
    }
}
