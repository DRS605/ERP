using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Compras.Tests;

/// <summary>C1: el pedido de compra se cambia mientras quede algo por facturar, sin tocar lo recibido, y lo que no se va a recibir se cierra.</summary>
public sealed class EdicionPedidoCompraTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly IReloj MasTarde = new RelojFijo { AhoraUtc = Reloj.AhoraUtc.AddHours(1) };
    private static readonly DateOnly Fecha = new(2026, 8, 1);

    private static DatosLineaPedidoCompra Linea(string descripcion, decimal cantidad, decimal precio, Guid? id = null, Guid? producto = null) => new(producto, descripcion, cantidad, precio) { LineaId = id, CodigoIva = "IVA21" };

    private static PedidoCompra Pedido(bool confirmado = true, Guid? producto = null)
    {
        var p = PedidoCompra.Crear(Guid.NewGuid(), Guid.NewGuid(), "Suministros Ebro SL", Fecha, 7, null, [Linea("Tornillos", 10m, 2m, producto: producto), Linea("Tuercas", 20m, 1m)], Reloj, "PC").Valor;
        if (confirmado)
        {
            p.Confirmar().EsCorrecto.Should().BeTrue();
        }

        return p;
    }

    private static List<DatosLineaPedidoCompra> Iguales(PedidoCompra p) => p.Lineas.Select(l => Linea(l.Descripcion, l.Cantidad, l.PrecioUnitario, l.Id, l.ProductoId)).ToList();

    [Fact]
    public void Confirmado_admite_cambiar_anadir_y_quitar_lineas()
    {
        var p = Pedido();
        var tornillos = p.Lineas[0].Id;

        p.CambiarLineas([Linea("Arandelas", 100m, 0.1m), Linea("Tornillos M8", 15m, 2.5m, tornillos)]).EsCorrecto.Should().BeTrue();

        p.Lineas.Select(l => (l.Orden, l.Descripcion, l.Cantidad, l.PrecioUnitario)).Should().Equal((1, "Arandelas", 100m, 0.1m), (2, "Tornillos M8", 15m, 2.5m));
        p.Lineas[1].Id.Should().Be(tornillos);
        p.Total.Should().Be(47.5m);
        p.Estado.Should().Be(EstadoPedido.Confirmado);
    }

    [Fact]
    public void De_lo_recibido_solo_cambian_el_texto_y_cuanto_se_pide()
    {
        var p = Pedido();
        var (tornillos, tuercas) = (p.Lineas[0].Id, p.Lineas[1].Id);
        p.RegistrarRecepcion([(tornillos, 6m)]).EsCorrecto.Should().BeTrue();

        p.CambiarLineas([Linea("Tornillos", 10m, 3m, tornillos), Linea("Tuercas", 20m, 1m, tuercas)]).Error.Codigo.Should().Be("pedido.linea_recibida");
        p.CambiarLineas([Linea("Tornillos", 5m, 2m, tornillos), Linea("Tuercas", 20m, 1m, tuercas)]).Error.Codigo.Should().Be("pedido.menos_que_lo_recibido");
        p.CambiarLineas([Linea("Tuercas", 20m, 1m, tuercas)]).Error.Codigo.Should().Be("pedido.linea_recibida");
        p.CambiarLineas([Linea("Tornillos cincados", 6m, 2m, tornillos)]).EsCorrecto.Should().BeTrue();

        p.RecibidoCompleto.Should().BeTrue("se ha dejado en lo que ya había entrado");
        p.Total.Should().Be(12m);
    }

    [Fact]
    public void Ni_vacio_ni_con_lineas_de_otro_pedido_ni_con_la_misma_dos_veces()
    {
        var p = Pedido();
        var iguales = Iguales(p);

        p.CambiarLineas([]).Error.Codigo.Should().Be("pedido.sin_lineas");
        p.CambiarLineas([Linea("Ajena", 1m, 1m, Guid.NewGuid())]).Error.Codigo.Should().Be("pedido.linea_desconocida");
        p.CambiarLineas([iguales[0], iguales[0]]).Error.Codigo.Should().Be("pedido.linea_desconocida");
        p.CambiarLineas([Linea("Tornillos", 0m, 1m)]).Error.Codigo.Should().Be("pedido.linea_invalida");
        p.Total.Should().Be(40m, "nada de lo que no vale cambia el pedido");
    }

    [Fact]
    public void Facturado_o_cancelado_ya_no_se_cambia()
    {
        var facturado = Pedido();
        facturado.Facturar(Guid.NewGuid(), facturado.PrepararFactura().Valor).EsCorrecto.Should().BeTrue();
        facturado.CambiarLineas(Iguales(facturado)).Error.Mensaje.Should().Be("El pedido ya está facturado.");

        var cancelado = Pedido();
        cancelado.Cancelar().EsCorrecto.Should().BeTrue();
        cancelado.CambiarLineas(Iguales(cancelado)).Error.Mensaje.Should().Be("El pedido está cancelado.");
        cancelado.CambiarFecha(Fecha.AddDays(1)).Error.Codigo.Should().Be("pedido.cerrado");
    }

    [Fact]
    public void La_fecha_no_cambia_de_ano_ni_con_algo_recibido()
    {
        var p = Pedido();
        p.CambiarFecha(new DateOnly(2027, 1, 2)).Error.Codigo.Should().Be("pedido.otro_anio");
        p.CambiarFecha(Fecha.AddDays(3)).EsCorrecto.Should().BeTrue();
        p.Fecha.Should().Be(Fecha.AddDays(3));

        p.RegistrarRecepcion([(p.Lineas[0].Id, 1m)]);
        p.CambiarFecha(Fecha).Error.Codigo.Should().Be("pedido.fecha_con_recepciones");
        p.CambiarFecha(Fecha.AddDays(3)).EsCorrecto.Should().BeTrue("es la que tiene");
    }

    [Fact]
    public void Lo_que_no_se_va_a_recibir_se_cierra_y_deja_de_contar()
    {
        var p = Pedido();
        var (tornillos, tuercas) = (p.Lineas[0].Id, p.Lineas[1].Id);
        p.CerrarPendiente(null, null).Error.Codigo.Should().Be("pedido.nada_recibido");
        p.RegistrarRecepcion([(tornillos, 6m)]);

        p.CerrarPendiente([tornillos], "Sin existencias en origen").EsCorrecto.Should().BeTrue();
        (p.Lineas[0].CantidadAnulada, p.Lineas[0].MotivoAnulada, p.Lineas[0].PendienteRecibir, p.Lineas[0].Importe).Should().Be((4m, "Sin existencias en origen", 0m, 12m));
        p.Situacion.Should().Be(PedidoCompra.RecibidoParcial);
        p.RegistrarRecepcion([(tornillos, 1m)]).Error.Mensaje.Should().Contain("vuelve a abrirlo");

        p.CerrarPendiente(null, null).EsCorrecto.Should().BeTrue();
        (p.RecibidoCompleto, p.Total, p.Situacion).Should().Be((true, 12m, "Recibido"));
        p.CerrarPendiente([tuercas], null).Error.Codigo.Should().Be("pedido.nada_por_recibir");

        // Lo recibido se factura y el pedido queda facturado del todo.
        p.Facturar(Guid.NewGuid(), p.PrepararFactura().Valor).EsCorrecto.Should().BeTrue();
        p.Estado.Should().Be(EstadoPedido.Facturado);

        p.ReabrirPendiente([tuercas]).EsCorrecto.Should().BeTrue();
        (p.Estado, p.Total).Should().Be((EstadoPedido.Recibido, 32m));
        p.ReabrirPendiente([tuercas]).Error.Codigo.Should().Be("pedido.nada_que_abrir");
    }

    [Fact]
    public void Con_algo_recibido_no_se_cancela()
    {
        var p = Pedido();
        p.RegistrarRecepcion([(p.Lineas[0].Id, 1m)]);
        p.Cancelar().EsFallo.Should().BeTrue();
        p.Estado.Should().Be(EstadoPedido.Recibido);
    }

    [Fact]
    public void Una_linea_partida_entre_almacenes_no_pasa_de_lo_pedido()
    {
        var p = Pedido();
        var tornillos = p.Lineas[0].Id;
        p.RegistrarRecepcion([(tornillos, 6m), (tornillos, 5m)]).Error.Codigo.Should().Be("pedido.sobre_recepcion");
        p.RegistrarRecepcion([(tornillos, 6m), (tornillos, 4m)]).EsCorrecto.Should().BeTrue();
        p.Lineas[0].PendienteRecibir.Should().Be(0m);
    }

    [Fact]
    public void Facturado_antes_de_llegar_se_sigue_esperando_el_articulo_pero_no_el_servicio()
    {
        var p = Pedido(producto: Guid.NewGuid());
        p.Facturar(Guid.NewGuid(), p.PrepararFactura().Valor);
        p.Lineas.Select(p.SeEspera).Should().Equal(true, false);
        p.RegistrarRecepcion([(p.Lineas[0].Id, 10m)]).EsCorrecto.Should().BeTrue();
        p.Lineas.Select(p.SeEspera).Should().Equal(false, false);
    }

    [Fact]
    public void Si_cambia_mientras_se_manda_el_correo_el_proveedor_no_lo_tiene()
    {
        var p = Pedido();
        p.AnotarCambio(MasTarde);
        p.MarcarEnviado(ViaEnvioPedido.Email, "pedidos@ebro.es", Reloj.AhoraUtc).EsCorrecto.Should().BeTrue();
        (p.EnviadoEn, p.CambiadoTrasEnviar).Should().Be((Reloj.AhoraUtc, true), "se le mandó lo que había antes del cambio");
        p.MarcarEnviado(ViaEnvioPedido.Email, "pedidos@ebro.es", MasTarde).EsCorrecto.Should().BeTrue();
        p.CambiadoTrasEnviar.Should().BeFalse();
    }

    [Fact]
    public void Solo_se_manda_lo_confirmado()
    {
        PedidoCompra.PorQueNoSeEnvia(EstadoPedido.PendienteAprobacion)!.Codigo.Should().Be("pedido.sin_confirmar");
        PedidoCompra.PorQueNoSeEnvia(EstadoPedido.Cancelado)!.Mensaje.Should().Be("El pedido está cancelado.");
        foreach (var estado in new[] { EstadoPedido.Confirmado, EstadoPedido.Recibido, EstadoPedido.Facturado })
        {
            PedidoCompra.PorQueNoSeEnvia(estado).Should().BeNull();
        }
    }

    [Fact]
    public void Enviado_y_cambiado_despues_se_nota()
    {
        var borrador = Pedido(confirmado: false);
        borrador.MarcarEnviado(ViaEnvioPedido.Email, "pedidos@ebro.es", Reloj).Error.Mensaje.Should().Be("Confirma el pedido antes de enviarlo.");

        var p = Pedido();
        p.MarcarEnviado(ViaEnvioPedido.WhatsApp, " 600 100 200 ", Reloj).EsCorrecto.Should().BeTrue();
        (p.EnviadoPor, p.EnviadoA, p.CambiadoTrasEnviar).Should().Be((ViaEnvioPedido.WhatsApp, "600 100 200", false));

        var antes = p.LoQueVeElProveedor();
        p.EstablecerNotas(null, "Pactado con Luis");
        p.EstablecerCentroCoste(Guid.NewGuid());
        p.LoQueVeElProveedor().Should().Be(antes, "las notas internas y el centro de coste no salen de la empresa");

        p.EstablecerEntrega(Fecha.AddDays(5), null);
        p.LoQueVeElProveedor().Should().NotBe(antes);
        p.AnotarCambio(MasTarde);
        p.CambiadoTrasEnviar.Should().BeTrue();

        p.DesmarcarEnviado();
        (p.EnviadoEn, p.EnviadoPor, p.CambiadoTrasEnviar).Should().Be((null, null, false));
    }

    [Fact]
    public void Entrega_gestion_y_notas_con_sus_limites()
    {
        var p = Pedido();
        p.EstablecerEntrega(Fecha.AddDays(-1), null).Error.Codigo.Should().Be("pedido.entrega_anterior");
        p.EstablecerEntrega(null, new string('x', PedidoCompra.LongitudMaximaDireccionEntrega + 1)).Error.Codigo.Should().Be("pedido.texto_largo");
        p.EstablecerGestion(new GestionDelPedido(null, null, new string('x', PedidoCompra.LongitudMaximaPersona + 1), null)).Error.Codigo.Should().Be("pedido.texto_largo");
        p.EstablecerNotas(new string('x', PedidoCompra.LongitudMaximaObservaciones + 1), null).Error.Mensaje.Should().Be("Las observaciones no pueden pasar de 1000 caracteres.");

        var comprador = Guid.NewGuid();
        p.EstablecerGestion(new GestionDelPedido(comprador, "Ana", " Luis ", " OF-22 ")).EsCorrecto.Should().BeTrue();
        (p.CompradorId, p.CompradorNombre, p.AtencionDe, p.Referencia).Should().Be((comprador, "Ana", "Luis", "OF-22"));
    }

    [Fact]
    public void En_su_moneda_el_pendiente_y_la_aprobacion_se_miden_en_euros()
    {
        var p = Pedido();
        p.EstablecerMoneda(new MonedaDocumento("USD", 0.8m, false)).EsCorrecto.Should().BeTrue();
        (p.Total, p.TotalEnEuros).Should().Be((40m, 32m));

        p.RegistrarRecepcion([(p.Lineas[0].Id, 5m)]);
        p.Pendiente().Should().Be(new PendienteCompraPedido(8m, 24m, 32m));
        p.EstablecerMoneda(MonedaDocumento.Euro).Error.Codigo.Should().Be("pedido.divisa_con_recepciones");
    }

    [Fact]
    public void Cada_linea_con_su_almacen_y_su_dia()
    {
        var (central, otro) = (Guid.NewGuid(), Guid.NewGuid());
        var p = PedidoCompra.Crear(Guid.NewGuid(), null, "Ebro", Fecha, 1, null,
            [Linea("A", 1m, 1m), Linea("B", 1m, 1m) with { AlmacenId = otro, AlmacenNombre = "Norte", FechaPrevista = Fecha.AddDays(9) }], Reloj).Valor;
        p.EstablecerAlmacen(central, "Central");
        p.EstablecerEntrega(Fecha.AddDays(2), null);

        p.Lineas.Select(p.AlmacenDe).Should().Equal(central, otro);
        p.Lineas.Select(p.FechaPrevistaDe).Should().Equal(Fecha.AddDays(2), Fecha.AddDays(9));
    }

    [Fact]
    public void Ampliar_uno_confirmado_puede_devolverlo_a_aprobacion_salvo_que_haya_entrado_algo()
    {
        var p = Pedido();
        p.MarcarPendienteAprobacion().EsCorrecto.Should().BeTrue();
        p.Aprobar().EsCorrecto.Should().BeTrue();
        p.RegistrarRecepcion([(p.Lineas[0].Id, 1m)]);
        p.MarcarPendienteAprobacion().EsFallo.Should().BeTrue();
        p.Estado.Should().Be(EstadoPedido.Recibido);
    }
}
