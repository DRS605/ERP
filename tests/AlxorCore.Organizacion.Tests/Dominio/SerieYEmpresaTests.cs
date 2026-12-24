using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Organizacion.Tests.Dominio;

public sealed class RelojFijo : IReloj
{
    public DateTimeOffset AhoraUtc { get; init; } = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);
}

public class EmpresaYMembresiaTests
{
    private static readonly IReloj Reloj = new RelojFijo();

    private static Nif UnNif() => Nif.Crear("B12345674").Valor;

    [Fact]
    public void Crear_empresa_valida_emite_evento()
    {
        var empresa = Empresa.Crear(Guid.NewGuid(), UnNif(), "Mi Empresa SL", Direccion.Vacia, RegimenIva.General, Reloj);

        empresa.EsCorrecto.Should().BeTrue();
        empresa.Valor.Moneda.Should().Be("EUR");
        empresa.Valor.EventosDominio.Should().ContainSingle();
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void Crear_empresa_rechaza_razon_social_vacia(string razon)
    {
        Empresa.Crear(Guid.NewGuid(), UnNif(), razon, Direccion.Vacia, RegimenIva.General, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Membresia_propietario_tiene_rol_propietario_y_esta_activa()
    {
        var membresia = Membresia.CrearPropietario(Guid.NewGuid(), Guid.NewGuid(), Reloj);

        membresia.RolCodigo.Should().Be("propietario");
        membresia.EstaActiva.Should().BeTrue();

        membresia.Revocar();
        membresia.EstaActiva.Should().BeFalse();
    }
}
