using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>V2b2: un presupuesto se pide por partes, en uno o varios pedidos, y lo que el cliente ya no quiere se da por cerrado.</summary>
public sealed class PresupuestoPorPartesTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Fecha = new(2026, 1, 1);
    private static readonly DatosCargo Montaje = new("Montaje", 50m, "IVA21");

    private sealed class AvisosDichos : IAvisosPeticion
    {
        private readonly List<string> _dichos = [];

        public IReadOnlyList<string> Avisos => _dichos;

        public void Avisar(string texto) => _dichos.Add(texto);

        public IReadOnlyList<string> Recoger() => throw new NotSupportedException();
    }

    /// <summary>10 naranjas y 5 limones, con el montaje aparte.</summary>
    private static Presupuesto Oferta(bool enviado = true, DateOnly? validez = null, bool conMontaje = true)
    {
        var p = Presupuesto.Crear(Guid.NewGuid(), "P", 12, Guid.NewGuid(), "Cliente SL", Fecha, validez ?? Fecha.AddDays(30),
            [new NuevaLinea("Naranja", 10m, 2m, "IVA4", 4m, ProductoId: Guid.NewGuid()), new NuevaLinea("Limón", 5m, 3m, "IVA4", 4m)], Reloj, conMontaje ? [new CargoConIva(Montaje, 21m)] : null).Valor;
        if (enviado)
        {
            p.AnotarEnvio(Reloj.AhoraUtc, null);
        }

        return p;
    }

    private static LineaDePedido De(Presupuesto p, int linea, decimal cantidad, decimal? toma = null)
    {
        var l = p.Lineas[linea];
        return new LineaDePedido(null, l.ProductoId, l.Descripcion, cantidad, l.PrecioUnitario, 0m, l.CodigoIva, null, new LineaDePresupuesto(p.Id, l.Id, toma ?? cantidad));
    }

    private static PedidoVenta Pedido(Presupuesto p, params LineaDePedido[] lineas) => PedidoVenta.Crear(p.EmpresaId, p.ClienteId, p.ClienteNombre, Fecha, 1, lineas, Reloj).Valor;

    private static LineaDePedido Como(LineaPedidoVenta l, decimal cantidad, decimal? toma = null) => new(l.Id, l.ProductoId, l.Descripcion, cantidad, l.PrecioUnitario, 0m, l.CodigoIva, l.Instantanea(),
        l.LineaPresupuestoId is { } suya ? new LineaDePresupuesto(l.PresupuestoId!.Value, suya, toma ?? cantidad) : null);

    private static PresupuestosEnPedidos Caso(AvisosDichos? avisos = null) => new(null!, Reloj, avisos ?? new AvisosDichos());

    [Fact]
    public void Mientras_esta_abierto_lo_pendiente_es_toda_su_base_y_pedido_en_parte_lo_que_falta()
    {
        var p = Oferta();
        p.BasePendiente.Should().Be(p.BaseImponible);
        p.RegistrarPedido([(p.Lineas[0].Id, 6m)]).EsCorrecto.Should().BeTrue();
        p.BasePendiente.Should().Be(23m, "4 naranjas a 2 € y 5 limones a 3 €");
        p.DarPorCerrado([p.Lineas[1].Id], null).EsCorrecto.Should().BeTrue();
        p.BasePendiente.Should().Be(8m);
    }

    [Fact]
    public void Se_pide_en_varias_veces_y_lo_que_falta_se_puede_cerrar_y_volver_a_abrir()
    {
        var p = Oferta();
        var (naranja, limon) = (p.Lineas[0].Id, p.Lineas[1].Id);
        p.DarPorCerrado(null, null).Error.Codigo.Should().Be("presupuesto.nada_pedido", "si no ha pedido nada, lo que toca es rechazarlo");

        p.RegistrarPedido([(naranja, 6m)]).EsCorrecto.Should().BeTrue();
        (p.Estado, p.Situacion(Fecha), p.ConPedidos, p.Lineas[0].Pendiente).Should().Be((EstadoPresupuesto.Aceptado, "PedidoParcial", true, 4m));
        p.RegistrarPedido([(naranja, 5m)]).Error.Codigo.Should().Be("presupuesto.entrega_excede");
        p.RegistrarEntrega([(naranja, 1m)]).EsCorrecto.Should().BeTrue("también se puede entregar sin pedido");
        p.PuedePedirse().EsCorrecto.Should().BeTrue();

        p.DarPorCerrado([Guid.NewGuid()], null).Error.Codigo.Should().Be("presupuesto.linea_desconocida");
        p.DarPorCerrado([limon], "  Ya tiene limones ").EsCorrecto.Should().BeTrue();
        (p.Lineas[1].CantidadCerrada, p.Lineas[1].MotivoCerrada, p.Lineas[1].Pendiente, p.Situacion(Fecha)).Should().Be((5m, "Ya tiene limones", 0m, "PedidoParcial"));
        p.DarPorCerrado([limon], null).Error.Codigo.Should().Be("presupuesto.nada_pendiente");
        p.DarPorCerrado(null, null).EsCorrecto.Should().BeTrue();
        (p.Lineas[0].CantidadCerrada, p.Situacion(Fecha)).Should().Be((3m, "EnPedido"));
        p.PuedePedirse().Error.Codigo.Should().Be("presupuesto.nada_pendiente");

        p.VolverAAbrir().EsCorrecto.Should().BeTrue();
        p.Lineas.Select(l => (l.Pendiente, l.MotivoCerrada)).Should().Equal((3m, null), (5m, null));
        p.VolverAAbrir().Error.Codigo.Should().Be("presupuesto.no_rechazado");
    }

    [Fact]
    public void Si_no_queda_nada_tomado_de_el_vuelve_a_estar_enviado_con_todo_lo_que_se_ofrecio()
    {
        var p = Oferta();
        var (naranja, limon) = (p.Lineas[0].Id, p.Lineas[1].Id);
        p.RegistrarPedido([(naranja, 10m)]);
        p.RegistrarEntrega([(limon, 2m)]);
        p.DarPorCerrado(null, "No quiere más");

        p.DeshacerPedido([(naranja, 10m)]);
        (p.Estado, p.Situacion(Fecha), p.Lineas[1].CantidadCerrada).Should().Be((EstadoPresupuesto.Aceptado, "EntregadoParcial", 3m), "los limones siguen entregados");
        p.DeshacerEntrega([(limon, 2m)]);
        (p.Estado, p.Lineas[1].Pendiente).Should().Be((EstadoPresupuesto.Enviado, 5m), "lo que se cerró vuelve a estar en la oferta");
    }

    [Fact]
    public void Cada_linea_del_pedido_recuerda_de_cual_sale_y_al_cancelarlo_solo_se_queda_con_lo_que_ya_ha_salido()
    {
        var p = Oferta();
        var pedido = Pedido(p, De(p, 0, 10m), De(p, 1, 8m, toma: 5m), new LineaDePedido(null, null, "Otra cosa", 1m, 1m, 0m, "IVA21"));
        pedido.PresupuestoIds.Should().Equal(p.Id);
        pedido.Tomado().Select(t => (t.LineaId, t.Cantidad)).Should().Equal((p.Lineas[0].Id, 10m), (p.Lineas[1].Id, 5m));

        pedido.Confirmar();
        pedido.RegistrarEntrega([(pedido.Lineas[0].Id, 4m)]).EsCorrecto.Should().BeTrue();
        pedido.Cancelar().EsCorrecto.Should().BeTrue();
        pedido.Tomado().Select(t => (t.LineaId, t.Cantidad)).Should().Equal((p.Lineas[0].Id, 4m));
        pedido.PresupuestoIds.Should().Equal([p.Id], "sigue sabiendo de dónde venía");

        pedido.DeshacerEntrega([(pedido.Lineas[0].Id, 3m)]);
        pedido.Tomado().Single().Cantidad.Should().Be(1m, "ya no se va a volver a entregar");
    }

    [Fact]
    public void Dar_por_servido_un_pedido_no_devuelve_nada_a_su_presupuesto()
    {
        var p = Oferta();
        var pedido = Pedido(p, De(p, 0, 10m));
        pedido.Confirmar();
        pedido.RegistrarEntrega([(pedido.Lineas[0].Id, 9m)]);
        pedido.DarPorServido(null, "Rotura").EsCorrecto.Should().BeTrue();
        pedido.Tomado().Single().Cantidad.Should().Be(10m, "el cliente ya lo pidió: si aún lo quisiera, se vuelve a abrir el pedido");
    }

    [Fact]
    public void Al_repartir_nunca_se_toma_mas_de_lo_que_queda_y_lo_que_ya_tenia_el_pedido_cuenta_como_si_quedara()
    {
        var p = Oferta();
        var (naranja, limon) = (p.Lineas[0].Id, p.Lineas[1].Id);
        var pedido = Pedido(p, De(p, 0, 4m));
        p.RegistrarPedido([(naranja, 4m), (limon, 5m)]);
        var hay = new Dictionary<Guid, Presupuesto> { [p.Id] = p };

        // Quedan 6 y él tenía 4.
        PresupuestosEnPedidos.Repartir([new(p.Id, naranja, 7m), null, new(p.Id, naranja, 7m), new(p.Id, limon, 1m)], pedido, hay).Select(l => l?.Cantidad).Should().Equal(7m, null, 3m, 0m);
        PresupuestosEnPedidos.Repartir([new(p.Id, naranja, 7m)], null, hay).Single()!.Cantidad.Should().Be(6m, "uno nuevo no tenía nada");
    }

    [Fact]
    public void Cambiar_el_pedido_anota_solo_la_diferencia()
    {
        var p = Oferta();
        var pedido = Pedido(p, De(p, 0, 6m), De(p, 1, 5m));
        pedido.EstablecerCargos([Montaje]);
        Caso().Anotar(pedido, [], [p]).EsCorrecto.Should().BeTrue();
        p.Lineas.Select(l => l.CantidadPedida).Should().Equal(6m, 5m);
        (p.PedidoCargosId, p.CargosFijosPendientes()).Should().Be((pedido.Id, false), "el montaje se cobra con el pedido");

        var tomaba = pedido.Tomado();
        pedido.CambiarLineas([Como(pedido.Lineas[0], 8m)]).EsCorrecto.Should().BeTrue();
        Caso().Anotar(pedido, tomaba, [p]).EsCorrecto.Should().BeTrue();
        p.Lineas.Select(l => l.CantidadPedida).Should().Equal(8m, 0m);

        // Si el pedido deja de llevar el montaje, o deja de salir de él, vuelve a estar por cobrar.
        pedido.EstablecerCargos([]);
        Caso().Anotar(pedido, pedido.Tomado(), [p]);
        (p.PedidoCargosId, p.CargosFijosPendientes()).Should().Be((null, true));
        pedido.EstablecerCargos([Montaje with { Valor = 45m }]);
        Caso().Anotar(pedido, pedido.Tomado(), [p]);
        p.PedidoCargosId.Should().Be(pedido.Id, "se le ha cambiado el importe, pero es el mismo");

        tomaba = pedido.Tomado();
        pedido.Cancelar();
        Caso().Anotar(pedido, tomaba, [p]);
        (p.Estado, p.PedidoCargosId, p.CargosFijosPendientes()).Should().Be((EstadoPresupuesto.Enviado, null, true));
    }

    [Fact]
    public void Los_cargos_de_importe_fijo_solo_pasan_al_primer_pedido()
    {
        var p = Oferta();
        PresupuestosEnPedidos.PorPasar(p).Select(c => c.Datos()).Should().Equal(Montaje);
        p.CargosFijosEnPedido(Guid.NewGuid(), losLleva: true);
        PresupuestosEnPedidos.PorPasar(p).Should().BeEmpty();

        var otro = Guid.NewGuid();
        p.CargosFijosEnPedido(otro, losLleva: true);
        p.PedidoCargosId.Should().NotBe(otro, "ya los lleva el primero");
        p.CargosFijosEnPedido(otro, losLleva: false);
        p.PedidoCargosId.Should().NotBeNull("solo los suelta quien los lleva");
    }

    [Fact]
    public void Pedir_de_uno_caducado_se_puede_y_se_avisa_una_vez()
    {
        var p = Oferta(validez: Fecha, conMontaje: false);
        p.Caducado(Reloj.Hoy).Should().BeFalse("el último día aún vale");

        var viejo = Presupuesto.Crear(Guid.NewGuid(), "P", 3, Guid.NewGuid(), "Cliente SL", Fecha.AddDays(-60), Fecha.AddDays(-30), [new NuevaLinea("Naranja", 10m, 2m, "IVA4", 4m)], Reloj).Valor;
        viejo.AnotarEnvio(Reloj.AhoraUtc, null);
        var avisos = new AvisosDichos();
        var pedido = Pedido(viejo, De(viejo, 0, 4m));
        Caso(avisos).Anotar(pedido, [], [viejo]);
        avisos.Avisos.Should().ContainSingle().Which.Should().Contain("P2025/000003").And.Contain("02/12/2025");

        Caso(avisos).Anotar(Pedido(viejo, De(viejo, 0, 6m)), [], [viejo]);
        avisos.Avisos.Should().HaveCount(1, "una vez aceptado, ya no caduca");
    }

    [Fact]
    public void De_varios_presupuestos_se_junta_lo_que_dice_cada_uno()
    {
        var (comercial, almacen) = (Guid.NewGuid(), Guid.NewGuid());
        var junta = CabeceraPresupuesto.Juntar([
            new CabeceraPresupuesto { Referencia = "OF-1", ComercialId = comercial, ComercialNombre = "Marta" },
            new CabeceraPresupuesto { Referencia = "OF-2", ComercialId = Guid.NewGuid(), ComercialNombre = "Luis", AlmacenId = almacen, AlmacenNombre = "Central", Portes = PortesFactura.Pagados, AtencionDe = "Pepa" },
            new CabeceraPresupuesto { Referencia = "of-1" },
        ]);
        (junta.Referencia, junta.ComercialId, junta.ComercialNombre, junta.AlmacenId, junta.AlmacenNombre, junta.Portes, junta.AtencionDe).Should()
            .Be(("OF-1, OF-2", comercial, "Marta", almacen, "Central", PortesFactura.Pagados, "Pepa"));
        CabeceraPresupuesto.Juntar([new CabeceraPresupuesto { Referencia = new string('a', 40) }, new CabeceraPresupuesto { Referencia = new string('b', 40) }]).Referencia.Should().Be(new string('a', 40), "las dos no caben");
    }
}
