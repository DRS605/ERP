using AlxorCore.Api.Comun;
using AlxorCore.Integraciones.Infraestructura;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// D13(a): lo que ve el cliente se llama Core Evolution, sin romper lo que ya estaba en marcha
/// (receptores de webhooks que verifican la cabecera antigua y copias hechas con el nombre antiguo).
/// </summary>
public sealed class MarcaVisibleTests
{
    [Fact]
    public void El_webhook_envia_las_cabeceras_de_Core_Evolution_y_las_antiguas_con_el_mismo_valor()
    {
        var entrega = Guid.Parse("0f8fad5b-d9cb-469f-a165-70867728950e");
        var cabeceras = CabecerasWebhook.Para("factura.emitida", entrega, "abc123").ToDictionary(c => c.Nombre, c => c.Valor);

        cabeceras.Should().Contain("X-CoreEvolution-Firma", "abc123");
        cabeceras.Should().Contain("X-CoreEvolution-Evento", "factura.emitida");
        cabeceras.Should().Contain("X-CoreEvolution-Entrega", "0f8fad5bd9cb469fa16570867728950e");
        cabeceras.Should().Contain("X-Alxor-Firma", "abc123");
        cabeceras.Should().Contain("X-Alxor-Evento", "factura.emitida");
        cabeceras.Should().Contain("X-Alxor-Entrega", "0f8fad5bd9cb469fa16570867728950e");
        cabeceras.Should().HaveCount(6);
    }

    [Fact]
    public void Una_copia_nueva_se_llama_core_evolution()
    {
        NombresCopia.Nuevo(new DateTimeOffset(2026, 12, 19, 8, 5, 3, TimeSpan.FromHours(1)))
            .Should().Be("core-evolution_20261219_080503.backup");
    }

    [Theory]
    [InlineData("core-evolution_20261219_080503.backup", true)]
    [InlineData("alxor_20261101_020000.backup", true)]
    [InlineData("ALXOR_20261101_020000.BACKUP", true)]
    [InlineData("otra_20261101_020000.backup", false)]
    [InlineData("core-evolution_20261219_080503.sql", false)]
    [InlineData("notas.txt", false)]
    public void Se_reconocen_las_copias_nuevas_y_las_anteriores_al_cambio_de_nombre(string nombre, bool esCopia)
    {
        NombresCopia.EsCopia(nombre).Should().Be(esCopia);
    }
}
