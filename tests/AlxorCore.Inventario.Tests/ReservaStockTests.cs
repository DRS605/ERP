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

    [Fact]
    public void Consumir_parcial_reduce_la_cantidad_y_sigue_activa()
    {
        var r = ReservaStock.Crear(Empresa, Guid.NewGuid(), Guid.NewGuid(), null, null, 5m, "PedidoVenta", Guid.NewGuid(), null, Reloj).Valor;

        r.Consumir(2m, Reloj).EsCorrecto.Should().BeTrue();
        r.Cantidad.Should().Be(3m);
        r.Estado.Should().Be(EstadoReserva.Activa);
        r.ResueltoEn.Should().BeNull();
    }

    [Fact]
    public void Consumir_todo_deja_la_reserva_servida()
    {
        var r = ReservaStock.Crear(Empresa, Guid.NewGuid(), Guid.NewGuid(), null, null, 4m, "PedidoVenta", Guid.NewGuid(), null, Reloj).Valor;

        r.Consumir(4m, Reloj).EsCorrecto.Should().BeTrue();
        r.Cantidad.Should().Be(0m);
        r.Estado.Should().Be(EstadoReserva.Servida);
        r.ResueltoEn.Should().Be(Reloj.AhoraUtc);
    }

    [Fact]
    public void No_se_puede_consumir_mas_de_lo_reservado_ni_una_reserva_resuelta()
    {
        var r = ReservaStock.Crear(Empresa, Guid.NewGuid(), Guid.NewGuid(), null, null, 3m, "PedidoVenta", Guid.NewGuid(), null, Reloj).Valor;
        r.Consumir(5m, Reloj).EsFallo.Should().BeTrue();
        r.Consumir(0m, Reloj).EsFallo.Should().BeTrue();

        r.Resolver(EstadoReserva.Liberada, Reloj);
        r.Consumir(1m, Reloj).EsFallo.Should().BeTrue();
    }
}
