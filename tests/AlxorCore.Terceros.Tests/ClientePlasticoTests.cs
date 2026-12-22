using AlxorCore.Nucleo.Comun;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Terceros.Tests;

/// <summary>Cómo se trata al cliente en el impuesto sobre los envases de plástico no reutilizables.</summary>
public class ClientePlasticoTests
{
    private static readonly DateOnly Declarada = new(2026, 3, 1);

    private static Cliente Nuevo() => Cliente.Crear(Guid.NewGuid(), "Laboratorio SL", null, null, Direccion.Vacia, 0m, new RelojFijo()).Valor;

    [Fact]
    public void Exento_con_su_declaracion()
    {
        var c = Nuevo();
        (c.InformarPlastico, c.ExencionPlastico, c.DeclaracionPlastico).Should().Be((false, null, null));

        c.EstablecerImpuestoPlastico(true, RegimenPlastico.Sanitario, Declarada).EsCorrecto.Should().BeTrue();
        (c.InformarPlastico, c.ExencionPlastico, c.DeclaracionPlastico).Should().Be((true, RegimenPlastico.Sanitario, Declarada));

        c.EstablecerImpuestoPlastico(true, null, Declarada).EsCorrecto.Should().BeTrue();
        (c.ExencionPlastico, c.DeclaracionPlastico).Should().Be((null, null), "sin exención, la fecha no dice nada");
    }

    [Theory]
    [InlineData(RegimenPlastico.Sanitario, false, "cliente.declaracion_plastico")]
    [InlineData(RegimenPlastico.Ensilado, true, "cliente.exencion_plastico")]
    [InlineData(RegimenPlastico.EnviadoFuera, true, "cliente.exencion_plastico")]
    [InlineData(RegimenPlastico.Sujeto, true, "cliente.exencion_plastico")]
    public void Solo_por_lo_que_depende_del_destino_que_le_da_y_acreditado(RegimenPlastico exencion, bool conFecha, string error)
    {
        var c = Nuevo();
        c.EstablecerImpuestoPlastico(false, exencion, conFecha ? Declarada : null).Error.Codigo.Should().Be(error);
        c.ExencionPlastico.Should().BeNull();
    }
}
