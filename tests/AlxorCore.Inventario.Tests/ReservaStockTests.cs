using AlxorCore.Inventario.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Inventario.Tests;

public sealed class ReservaStockTests
{
    private sealed class RelojDePrueba : IReloj
    {
        public DateTimeOffset AhoraUtc { get; } = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
    }

    private static readonly IReloj Reloj = new RelojDePrueba();
    private static readonly Guid Empresa = Guid.NewGuid();

    [Fact]
    public void Se_crea_activa_con_origen_por_defecto()
    {
        var r = ReservaStock.Crear(Empresa, Guid.NewGuid(), Guid.NewGuid(), null, null, 5m, null, null, "Pedido 1", Reloj);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.Estado.Should().Be(EstadoReserva.Activa);
        r.Valor.Cantidad.Should().Be(5m);
        r.Valor.OrigenTipo.Should().Be("Manual");
    }

    [Fact]
    public void No_admite_cantidad_cero_o_negativa()
    {
        ReservaStock.Crear(Empresa, Guid.NewGuid(), Guid.NewGuid(), null, null, 0m, null, null, null, Reloj).EsFallo.Should().BeTrue();
        ReservaStock.Crear(Empresa, Guid.NewGuid(), Guid.NewGuid(), null, null, -1m, null, null, null, Reloj).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Resolver_cambia_el_estado_una_sola_vez()
    {
        var r = ReservaStock.Crear(Empresa, Guid.NewGuid(), Guid.NewGuid(), null, null, 2m, "PedidoVenta", Guid.NewGuid(), null, Reloj).Valor;

        r.Resolver(EstadoReserva.Liberada, Reloj).EsCorrecto.Should().BeTrue();
        r.Estado.Should().Be(EstadoReserva.Liberada);
        r.ResueltoEn.Should().Be(Reloj.AhoraUtc);

        // Ya no está activa: no se puede volver a resolver.
        r.Resolver(EstadoReserva.Servida, Reloj).EsFallo.Should().BeTrue();
    }
}
