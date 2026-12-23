using AlxorCore.Inventario.Aplicacion;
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

    private static readonly DateOnly Hoy = Reloj.Hoy;

    private static ReservaStock Una(decimal cantidad = 5m, string? origen = null, DateOnly? vence = null, Guid? almacen = null, Guid? ubicacion = null, string? lote = null, Guid? producto = null) =>
        ReservaStock.Crear(Empresa, producto ?? Guid.NewGuid(), almacen ?? Guid.NewGuid(), ubicacion, lote, cantidad, origen, origen is null ? null : Guid.NewGuid(), "Feria", Reloj, vence).Valor;

    [Fact]
    public void Vale_hasta_su_ultimo_dia_y_no_puede_nacer_vencida()
    {
        var r = Una(vence: Hoy.AddDays(3));
        r.Viva(Hoy.AddDays(3)).Should().BeTrue();
        r.Viva(Hoy.AddDays(4)).Should().BeFalse("ya no aparta nada aunque siga abierta");
        r.Estado.Should().Be(EstadoReserva.Activa);
        Una().Viva(Hoy.AddYears(5)).Should().BeTrue("sin fecha no vence");
        ReservaStock.Crear(Empresa, Guid.NewGuid(), Guid.NewGuid(), null, null, 1m, null, null, null, Reloj, Hoy.AddDays(-1)).Error.Codigo.Should().Be("reserva.vencida");
    }

    [Fact]
    public void Lo_que_sale_se_apunta_y_queda_quien_la_termino()
    {
        var quien = Guid.NewGuid();
        var r = Una(5m);
        r.Consumir(2m, Reloj, quien);
        (r.Cantidad, r.Servido, r.ResueltaPor).Should().Be((3m, 2m, (Guid?)null));
        r.Consumir(3m, Reloj, quien);
        (r.Cantidad, r.Servido, r.ResueltaPor, r.Estado).Should().Be((0m, 5m, quien, EstadoReserva.Servida));
    }

    [Fact]
    public void Se_cambia_mientras_esta_abierta_y_la_de_un_pedido_no_crece_ni_cambia_de_dueno()
    {
        var (almacen, sitio, cliente) = (Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid());
        var aMano = Una(5m);
        aMano.Cambiar(almacen, sitio, " L1 ", 8m, Hoy.AddDays(9), "Muestras", cliente, "Llamar antes", Reloj).EsCorrecto.Should().BeTrue();
        (aMano.AlmacenId, aMano.UbicacionId, aMano.Lote, aMano.Cantidad, aMano.VenceEl, aMano.Referencia, aMano.ClienteId, aMano.Observaciones)
            .Should().Be((almacen, sitio, "L1", 8m, Hoy.AddDays(9), "Muestras", cliente, "Llamar antes"));

        var dePedido = Una(5m, ReservaStock.DePedidoVenta);
        dePedido.Cambiar(almacen, null, "L1", 6m, null, "otra", cliente, null, Reloj).Error.Codigo.Should().Be("reserva.mas_que_el_pedido");
        dePedido.Cambiar(almacen, null, "L1", 4m, null, "otra", cliente, null, Reloj).EsCorrecto.Should().BeTrue();
        (dePedido.Lote, dePedido.Cantidad, dePedido.Referencia, dePedido.ClienteId).Should().Be(("L1", 4m, "Feria", (Guid?)null));

        dePedido.Resolver(EstadoReserva.Liberada, Reloj);
        dePedido.Cambiar(almacen, null, null, 1m, null, null, null, null, Reloj).Error.Codigo.Should().Be("reserva.no_activa");
    }

    [Fact]
    public void Al_separarla_queda_repartida_en_dos_iguales()
    {
        var r = Una(10m, ReservaStock.DePedidoVenta, Hoy.AddDays(2));
        var otra = r.Separar(4m, null, Reloj);
        (r.Cantidad, otra.Cantidad).Should().Be((6m, 4m));
        (otra.ProductoId, otra.AlmacenId, otra.OrigenTipo, otra.OrigenId, otra.Referencia, otra.VenceEl).Should().Be((r.ProductoId, r.AlmacenId, r.OrigenTipo, r.OrigenId, r.Referencia, r.VenceEl));
        otra.Id.Should().NotBe(r.Id);
    }

    [Fact]
    public void Lo_apartado_de_un_lote_es_lo_ultimo_que_se_coge_para_otro()
    {
        var almacen = Guid.NewGuid();
        HuecoStock[] huecos = [Hueco(almacen, "VIEJO", 10m, 5), Hueco(almacen, "NUEVO", 10m, 50)];
        var criterio = new CriterioSalida(Hoy);

        // Sin nada reservado sale primero el que antes caduca.
        ReglaReparto.Repartir(huecos, 6m, criterio).Should().ContainSingle(t => t.Hueco.Lote == "VIEJO" && t.Cantidad == 6m);

        var (conApartado, falta) = ReglaReparto.Apartar(huecos, [Una(8m, almacen: almacen, lote: "VIEJO")], criterio);
        falta.Should().BeEmpty();
        conApartado.Select(h => h.Apartado).Should().Equal(8m, 0m);
        ReglaReparto.Repartir(conApartado, 6m, criterio).Select(t => (t.Hueco.Lote, t.Cantidad)).Should().Equal(("VIEJO", 2m), ("NUEVO", 4m));

        // Si no llega, también sale: quien la pide ya ha visto lo que hay.
        ReglaReparto.Repartir(conApartado, 15m, criterio).Select(t => (t.Hueco.Lote, t.Cantidad)).Should().Equal(("VIEJO", 5m), ("NUEVO", 10m));
    }

    [Fact]
    public void Se_sabe_que_reservas_se_han_quedado_sin_mercancia()
    {
        var almacen = Guid.NewGuid();
        HuecoStock[] huecos = [Hueco(almacen, "L1", 5m, 30), Hueco(almacen, "CADUCADO", 10m, -1), Hueco(Guid.NewGuid(), "L1", 50m, 30)];
        var (delLote, general, delCaducado) = (Una(4m, almacen: almacen, lote: "L1"), Una(3m, almacen: almacen), Una(10m, almacen: almacen, lote: "CADUCADO"));

        var (_, falta) = ReglaReparto.Apartar(huecos, [general, delLote, delCaducado], new CriterioSalida(Hoy, QueLotes.SinCaducar));

        // La de un lote tiene preferencia sobre la que se conforma con cualquiera; un lote pedido expresamente vale aunque esté caducado.
        falta.Should().ContainSingle().Which.Should().Be(new KeyValuePair<Guid, decimal>(general.Id, 2m));
    }

    private static HuecoStock Hueco(Guid almacen, string lote, decimal cantidad, int caducaEnDias) => new(almacen, null, null, lote, Hoy.AddDays(caducaEnDias), cantidad, Hoy);
}
