using AlxorCore.Compras.Aplicacion;
using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Compras.Tests;

/// <summary>
/// T7e2a: lo que un pedido de compra abierto tiene pendiente (recibido sin facturar, por recibir y por
/// facturar) y lo recibido sin facturar de cada albarán, atribuido a los más recientes.
/// </summary>
public sealed class PendienteCompraPedidoTests
{
    private static readonly IReloj Reloj = new RelojFijo();

    private static PedidoCompra Pedido(bool confirmar = true)
    {
        var p = PedidoCompra.Crear(Guid.NewGuid(), Guid.NewGuid(), "Envases SL", new DateOnly(2026, 8, 1), 1, null,
            new (Guid?, string, decimal, decimal)[] { (null, "Caja", 10m, 2m), (null, "Palé", 4m, 25m) }, Reloj).Valor;
        if (confirmar)
        {
            p.Confirmar().EsCorrecto.Should().BeTrue();
        }

        return p;
    }

    private static AlbaranReparto Albaran(Guid id, int dia, params (Guid Linea, decimal Cantidad)[] lineas) =>
        new(id, new DateOnly(2026, 8, dia), dia, lineas.Select(l => new LineaAlbaranReparto(l.Linea, l.Cantidad)).ToList());

    [Fact]
    public void Un_pedido_confirmado_sin_recibir_tiene_todo_por_recibir_y_por_facturar()
    {
        var p = Pedido().Pendiente();

        p.RecibidoSinFacturar.Should().Be(0m);
        p.PendienteRecibir.Should().Be(120m);
        p.PendienteFacturar.Should().Be(120m);
    }

    [Fact]
    public void Lo_recibido_y_no_facturado_se_separa_y_lo_facturado_sale()
    {
        var p = Pedido();
        var caja = p.Lineas[0].Id;
        var pale = p.Lineas[1].Id;
        p.RegistrarRecepcion(new[] { (caja, 6m), (pale, 4m) }).EsCorrecto.Should().BeTrue();
        p.Facturar(Guid.NewGuid(), [new LineaAFacturarCompra(p.Lineas[1], 4m, 4m)]).EsCorrecto.Should().BeTrue();

        var pendiente = p.Pendiente();

        pendiente.RecibidoSinFacturar.Should().Be(12m);  // 6 cajas a 2 €
        pendiente.PendienteRecibir.Should().Be(8m);      // 4 cajas
        pendiente.PendienteFacturar.Should().Be(20m);    // las 10 cajas
    }

    [Fact]
    public void Lo_recibido_sin_facturar_va_a_los_albaranes_mas_recientes()
    {
        var p = Pedido();
        var caja = p.Lineas[0].Id;
        p.RegistrarRecepcion(new[] { (caja, 5m) });
        p.Facturar(Guid.NewGuid(), [new LineaAFacturarCompra(p.Lineas[0], 5m, 5m)]).EsCorrecto.Should().BeTrue();
        p.RegistrarRecepcion(new[] { (caja, 3m) });

        var primero = Guid.NewGuid();
        var segundo = Guid.NewGuid();
        var pendientes = p.PendienteAlbaranes([Albaran(primero, 2, (caja, 5m)), Albaran(segundo, 9, (caja, 3m))]);

        pendientes.Should().ContainSingle();
        pendientes[segundo].Should().Be(6m);
    }

    [Fact]
    public void Un_pedido_en_borrador_o_cancelado_no_tiene_nada_pendiente()
    {
        Pedido(confirmar: false).Pendiente().EstaVacio.Should().BeTrue();

        var cancelado = Pedido();
        cancelado.Cancelar().EsCorrecto.Should().BeTrue();
        cancelado.Pendiente().EstaVacio.Should().BeTrue();
        cancelado.PendienteAlbaranes([Albaran(Guid.NewGuid(), 2, (cancelado.Lineas[0].Id, 1m))]).Should().BeEmpty();
    }

    [Fact]
    public void Los_estados_se_leen_como_en_pantalla()
    {
        ConsultarPendienteCompras.NombreEstado(EstadoPedido.Recibido).Should().Be("En curso");
        ConsultarPendienteCompras.NombreEstado(EstadoPedido.PendienteAprobacion).Should().Be("Pendiente de aprobación");
        ConsultarPendienteCompras.NombreEstado(EstadoPedido.Confirmado).Should().Be("Confirmado");
    }
}
