using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Compras.Tests;

public sealed class RelojFijo : IReloj
{
    public DateTimeOffset AhoraUtc { get; init; } = new(2026, 8, 21, 10, 0, 0, TimeSpan.Zero);
}

public sealed class PedidoCompraTests
{
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Fecha = new(2026, 8, 1);

    private static PedidoCompra Pedido() =>
        PedidoCompra.Crear(Empresa, null, "Suministros Ebro SL", Fecha, 1, null,
            new (Guid?, string, decimal, decimal)[] { (null, "Tornillos", 10m, 2m), (null, "Tuercas", 20m, 1m) }, Reloj).Valor;

    [Fact]
    public void Crear_calcula_el_total()
    {
        var p = Pedido();
        p.Total.Should().Be(40m); // 10*2 + 20*1
        p.Estado.Should().Be(EstadoPedido.Borrador);
    }

    [Fact]
    public void No_se_recibe_sin_confirmar()
    {
        var p = Pedido();
        var linea = p.Lineas[0].Id;
        p.RegistrarRecepcion(new[] { (linea, 5m) }).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Recepcion_parcial_y_total()
    {
        var p = Pedido();
        p.Confirmar().EsCorrecto.Should().BeTrue();
        var l1 = p.Lineas[0].Id;
        var l2 = p.Lineas[1].Id;

        p.RegistrarRecepcion(new[] { (l1, 4m) }).EsCorrecto.Should().BeTrue();
        p.Estado.Should().Be(EstadoPedido.Recibido);
        p.RecibidoCompleto.Should().BeFalse();

        // No se puede recibir más de lo pedido.
        p.RegistrarRecepcion(new[] { (l1, 100m) }).EsFallo.Should().BeTrue();

        p.RegistrarRecepcion(new[] { (l1, 6m), (l2, 20m) }).EsCorrecto.Should().BeTrue();
        p.RecibidoCompleto.Should().BeTrue();
    }

    [Fact]
    public void Sin_recepciones_se_factura_todo_y_no_dos_veces()
    {
        var p = Pedido();
        p.Confirmar();
        var preparada = p.PrepararFactura();
        preparada.EsCorrecto.Should().BeTrue();
        preparada.Valor.Sum(x => x.Importe).Should().Be(40m);
        preparada.Valor.Should().OnlyContain(x => x.CantidadRecibida == 0m);

        p.Facturar(Guid.NewGuid(), preparada.Valor).EsCorrecto.Should().BeTrue();
        p.Estado.Should().Be(EstadoPedido.Facturado);
        p.PrepararFactura().EsFallo.Should().BeTrue(); // no dos veces
        p.Cancelar().EsFallo.Should().BeTrue(); // no cancelar facturado
    }

    [Fact]
    public void Con_recepciones_se_factura_solo_lo_recibido_y_el_resto_queda_pendiente()
    {
        var p = Pedido();
        p.Confirmar();
        p.RegistrarRecepcion(new[] { (p.Lineas[0].Id, 4m) });

        var primera = p.PrepararFactura().Valor;
        primera.Should().ContainSingle().Which.Should().Match<LineaAFacturarCompra>(x => x.Cantidad == 4m && x.CantidadRecibida == 4m && x.Importe == 8m);
        var gasto1 = Guid.NewGuid();
        p.Facturar(gasto1, primera).EsCorrecto.Should().BeTrue();
        p.Estado.Should().Be(EstadoPedido.Recibido);
        p.Lineas[0].CantidadFacturada.Should().Be(4m);

        // Nada más recibido: no hay nada que facturar.
        p.PrepararFactura().Error.Codigo.Should().Be("pedido.nada_que_facturar");

        // Llega el resto y se factura en una segunda factura.
        p.RegistrarRecepcion(new[] { (p.Lineas[0].Id, 6m), (p.Lineas[1].Id, 20m) });
        var segunda = p.PrepararFactura().Valor;
        segunda.Sum(x => x.Importe).Should().Be(32m); // 6×2 + 20×1
        p.Facturar(Guid.NewGuid(), segunda).EsCorrecto.Should().BeTrue();
        p.Estado.Should().Be(EstadoPedido.Facturado);
        p.GastoIds.Should().HaveCount(2);

        // Anular el primer gasto devuelve a pendiente lo que facturó.
        p.LiberarGasto(gasto1).Should().BeTrue();
        p.Estado.Should().Be(EstadoPedido.Recibido);
        p.Lineas[0].CantidadFacturada.Should().Be(6m);
        p.PrepararFactura().Valor.Should().ContainSingle().Which.Cantidad.Should().Be(4m);
        p.LiberarGasto(gasto1).Should().BeFalse(); // idempotente
    }

    [Fact]
    public void Un_pedido_facturado_antes_de_llegar_la_mercancia_admite_la_recepcion()
    {
        var p = Pedido();
        p.Confirmar();
        p.Facturar(Guid.NewGuid(), p.PrepararFactura().Valor);

        p.RegistrarRecepcion(new[] { (p.Lineas[0].Id, 10m) }).EsCorrecto.Should().BeTrue();
        p.Estado.Should().Be(EstadoPedido.Facturado);
        p.Lineas[0].CantidadRecibida.Should().Be(10m);
    }

    [Fact]
    public void Solicitud_aprobar_y_convertir()
    {
        var s = SolicitudCompra.Crear(Empresa, "Ebro", null, new[] { ("Material", 5m) }, Reloj).Valor;
        s.Estado.Should().Be(EstadoSolicitud.Borrador);
        s.MarcarConvertida().EsFallo.Should().BeTrue(); // hay que aprobar antes
        s.Aprobar().EsCorrecto.Should().BeTrue();
        s.MarcarConvertida().EsCorrecto.Should().BeTrue();
        s.Estado.Should().Be(EstadoSolicitud.Convertida);
    }

    [Fact]
    public void Pendiente_de_aprobacion_solo_desde_borrador()
    {
        var p = Pedido();
        p.MarcarPendienteAprobacion().EsCorrecto.Should().BeTrue();
        p.Estado.Should().Be(EstadoPedido.PendienteAprobacion);

        // No se vuelve a enviar a aprobación lo que ya está pendiente, ni se confirma/recibe directamente.
        p.MarcarPendienteAprobacion().EsFallo.Should().BeTrue();
        p.Confirmar().EsFallo.Should().BeTrue();
        p.RegistrarRecepcion(new[] { (p.Lineas[0].Id, 1m) }).EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Aprobar_un_pedido_pendiente_lo_confirma()
    {
        var p = Pedido();
        p.MarcarPendienteAprobacion();
        p.Aprobar().EsCorrecto.Should().BeTrue();
        p.Estado.Should().Be(EstadoPedido.Confirmado);

        // Ya confirmado: puede recibirse, y no se vuelve a aprobar.
        p.RegistrarRecepcion(new[] { (p.Lineas[0].Id, 1m) }).EsCorrecto.Should().BeTrue();
        p.Aprobar().EsFallo.Should().BeTrue();
    }

    [Fact]
    public void Rechazar_un_pedido_pendiente_lo_cancela()
    {
        var p = Pedido();
        p.MarcarPendienteAprobacion();
        p.RechazarAprobacion().EsCorrecto.Should().BeTrue();
        p.Estado.Should().Be(EstadoPedido.Cancelado);
    }

    [Fact]
    public void No_se_aprueba_ni_rechaza_lo_que_no_esta_pendiente()
    {
        var p = Pedido(); // en borrador
        p.Aprobar().EsFallo.Should().BeTrue();
        p.RechazarAprobacion().EsFallo.Should().BeTrue();
    }
}

/// <summary>B0-13: el precio de la línea del pedido de compra conserva 4 decimales; el importe va a 2.</summary>
public sealed class PrecioPedidoCompraTests
{
    [Fact]
    public void La_linea_conserva_cuatro_decimales_y_el_importe_se_redondea_a_dos()
    {
        var p = PedidoCompra.Crear(Guid.NewGuid(), null, "Tornillería Ebro SL", new DateOnly(2026, 8, 1), 1, null,
            new (Guid?, string, decimal, decimal)[] { (null, "Tornillo M4", 1000m, 0.1234m), (null, "Arandela", 333m, 0.0333m) }, new RelojFijo()).Valor;

        p.Lineas[0].PrecioUnitario.Should().Be(0.1234m); // antes 0,12
        p.Lineas[0].Importe.Should().Be(123.40m);
        p.Lineas[1].Importe.Should().Be(11.09m);         // 333 × 0,0333 = 11,0889
        p.Total.Should().Be(134.49m);
    }
}
