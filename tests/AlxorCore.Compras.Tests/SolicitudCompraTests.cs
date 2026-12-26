using AlxorCore.Compras.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Compras.Tests;

/// <summary>La solicitud de compra: qué se necesita, quién la decide y cuánto queda por pedir.</summary>
public sealed class SolicitudCompraTests
{
    private static readonly DateOnly Hoy = new(2026, 8, 21);
    private static readonly RelojFijo Reloj = new();
    private static readonly Guid Yo = Guid.NewGuid();
    private static readonly IReadOnlyDictionary<Guid, decimal> SinPedir = new Dictionary<Guid, decimal>();

    [Fact]
    public void Nace_en_borrador_con_su_numero_su_solicitante_y_lo_que_se_estima_que_costara()
    {
        var s = Solicitud(new(null, "  Bridas  ", 10m, "bolsa", 100m, 2.345678m), new(null, "Transporte", 1m));

        s.NumeroCompleto.Should().Be("SC2026/00007");
        (s.Estado, s.Solicitante, s.SolicitanteId).Should().Be((EstadoSolicitud.Borrador, "Ana", Yo));
        s.Lineas.Select(l => (l.Orden, l.Descripcion, l.Importe)).Should().Equal((1, "Bridas", 23.46m), (2, "Transporte", 0m));
        s.Total.Should().Be(23.46m);
        s.EsDe(Yo).Should().BeTrue();
        s.EsDe(null).Should().BeFalse();
    }

    [Fact]
    public void No_admite_lineas_sin_descripcion_sin_cantidad_ni_con_precio_negativo()
    {
        Error([]).Should().Be("solicitud.sin_lineas");
        Error([new(null, " ", 1m)]).Should().Be("solicitud.descripcion_vacia");
        Error([new(null, new string('a', 201), 1m)]).Should().Be("solicitud.descripcion_larga");
        Error([new(null, "Bridas", 0m)]).Should().Be("solicitud.cantidad_invalida");
        Error([new(null, "Bridas", 1m, PrecioEstimado: -1m)]).Should().Be("solicitud.precio_invalido");
        Error([new(null, "Bridas", 1m, "caja", 0m)]).Should().Be("solicitud.unidad_invalida");

        static string Error(IReadOnlyList<DatosLineaSolicitud> lineas) => SolicitudCompra.Crear(Guid.NewGuid(), Hoy, null, 1, new Autor(Yo, "Ana"), lineas, Reloj).Error.Codigo;
    }

    [Fact]
    public void Solo_se_cambia_en_borrador_y_conserva_las_lineas_que_siguen()
    {
        var s = Solicitud(new(null, "Bridas", 10m), new(null, "Guantes", 5m));
        var bridas = s.Lineas[0].Id;

        s.CambiarLineas([new(null, "Mascarillas", 2m), new(null, "Bridas negras", 12m) { LineaId = bridas }]).EsCorrecto.Should().BeTrue();
        s.Lineas.Select(l => l.Descripcion).Should().Equal("Mascarillas", "Bridas negras");
        s.Lineas[1].Id.Should().Be(bridas);
        s.CambiarLineas([new(null, "Otra", 1m) { LineaId = Guid.NewGuid() }]).Error.Codigo.Should().Be("solicitud.linea_desconocida");
        s.EstablecerCabecera(Hoy.AddDays(-1), false, null, null, null, null, null).Error.Codigo.Should().Be("solicitud.fecha_necesaria");
        s.EstablecerCabecera(Hoy.AddDays(5), true, null, null, null, " Reposición ", null).EsCorrecto.Should().BeTrue();
        (s.Urgente, s.Justificacion, s.FechaNecesaria).Should().Be((true, "Reposición", Hoy.AddDays(5)));

        s.Enviar().EsCorrecto.Should().BeTrue();
        s.CambiarLineas([new(null, "Bridas", 1m)]).Error.Codigo.Should().Be("solicitud.estado");
        s.Enviar().Error.Codigo.Should().Be("solicitud.estado");
    }

    [Fact]
    public void Aprobada_dice_por_donde_va_con_lo_que_se_ha_pedido()
    {
        var s = Solicitud(new(null, "Bridas", 10m, "caja", 12m), new(null, "Guantes", 5m));
        var (bridas, guantes) = (s.Lineas[0].Id, s.Lineas[1].Id);
        s.NoSePuedePedir(bridas)!.Codigo.Should().Be("solicitud.no_aprobada");
        s.Enviar();
        s.Situacion(SinPedir).Should().Be(SituacionSolicitud.PendienteAprobacion);
        s.Aprobar(Decision()).EsCorrecto.Should().BeTrue();
        s.DecididaPor.Should().Be("Luis");

        s.NoSePuedePedir(bridas).Should().BeNull();
        s.Situacion(SinPedir).Should().Be(SituacionSolicitud.PorPedir);
        // Lo pedido va en unidades de stock: 48 son 4 cajas.
        s.Lineas[0].Pendiente(48m).Should().Be(6m);
        s.Situacion(Pedidas((bridas, 48m))).Should().Be(SituacionSolicitud.PedidaParcial);
        s.Situacion(Pedidas((bridas, 120m), (guantes, 9m))).Should().Be(SituacionSolicitud.Pedida);
        s.Lineas[1].Pendiente(9m).Should().Be(0m);
    }

    [Fact]
    public void Lo_que_falta_se_cierra_y_se_vuelve_a_abrir()
    {
        var s = Solicitud(new(null, "Bridas", 10m), new(null, "Guantes", 5m));
        var (bridas, guantes) = (s.Lineas[0].Id, s.Lineas[1].Id);
        s.CerrarPendiente(null, null, SinPedir).Error.Codigo.Should().Be("solicitud.no_aprobada");
        s.Aprobar(Decision());

        s.CerrarPendiente([bridas], "Quedaban en el almacén", Pedidas((bridas, 4m))).EsCorrecto.Should().BeTrue();
        (s.Lineas[0].CantidadCerrada, s.Lineas[0].MotivoCerrada).Should().Be((6m, "Quedaban en el almacén"));
        s.NoSePuedePedir(bridas)!.Codigo.Should().Be("solicitud.linea_cerrada");
        s.Situacion(Pedidas((bridas, 4m))).Should().Be(SituacionSolicitud.PedidaParcial);
        s.CerrarPendiente(null, null, Pedidas((bridas, 4m), (guantes, 5m))).Error.Codigo.Should().Be("solicitud.nada_pendiente");
        s.CerrarPendiente([guantes], null, SinPedir).EsCorrecto.Should().BeTrue();
        s.Situacion(SinPedir).Should().Be(SituacionSolicitud.PorPedir, "sin el pedido de bridas quedan 4 por pedir");
        s.ReabrirPendiente([bridas]).EsCorrecto.Should().BeTrue();
        s.ReabrirPendiente([bridas]).Error.Codigo.Should().Be("solicitud.nada_cerrado");
        s.Lineas[0].Pendiente(4m).Should().Be(6m);
    }

    [Fact]
    public void Una_rechazada_se_corrige_y_una_con_pedidos_ni_se_cambia_ni_se_anula()
    {
        var s = Solicitud(new DatosLineaSolicitud(null, "Bridas", 10m));
        s.Rechazar(Decision("Hay existencias")).EsCorrecto.Should().BeTrue();
        (s.Estado, s.MotivoDecision).Should().Be((EstadoSolicitud.Rechazada, "Hay existencias"));
        s.VolverABorrador(false).EsCorrecto.Should().BeTrue();
        (s.Estado, s.MotivoDecision, s.DecididaPor).Should().Be((EstadoSolicitud.Borrador, null, null));

        s.Aprobar(Decision());
        s.VolverABorrador(conPedidos: true).Error.Codigo.Should().Be("solicitud.con_pedidos");
        s.Anular(Decision("Sobra"), conPedidos: true).Error.Codigo.Should().Be("solicitud.con_pedidos");
        s.Anular(Decision("Sobra"), conPedidos: false).EsCorrecto.Should().BeTrue();
        s.Anular(Decision("Sobra"), conPedidos: false).Error.Codigo.Should().Be("solicitud.estado");
        s.Rechazar(Decision("No")).Error.Codigo.Should().Be("solicitud.estado");
    }

    private static SolicitudCompra Solicitud(params DatosLineaSolicitud[] lineas) =>
        SolicitudCompra.Crear(Guid.NewGuid(), Hoy, null, 7, new Autor(Yo, "Ana"), lineas, Reloj).Valor;

    private static DecisionSolicitud Decision(string? motivo = null) => new(new Autor(Guid.NewGuid(), "Luis"), Reloj.AhoraUtc, motivo);

    private static Dictionary<Guid, decimal> Pedidas(params (Guid Linea, decimal Cuanto)[] pedidas) => pedidas.ToDictionary(p => p.Linea, p => p.Cuanto);
}
