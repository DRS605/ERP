using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>La factura completa que se da a cambio de tickets: dice lo mismo que ellos y no vuelve a contar.</summary>
public class CanjeTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly DateOnly Enero = new(2026, 1, 15);
    private static readonly DateOnly Febrero = new(2026, 2, 3);
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly ClienteFacturado Nadie = new(null, "Cliente contado", null, "", "", "", "", "ES");
    private static readonly ClienteFacturado Bar = new(Guid.NewGuid(), "Bar La Plaza SL", "B12345674", "Mayor 1", "30001", "Murcia", "Murcia", "ES");
    private static int _numero;

    private static NumeroFactura Numero(string serie) => new(serie, 2026, Interlocked.Increment(ref _numero));

    private static Factura Ticket(DateOnly fecha, params (decimal Cantidad, decimal Precio)[] lineas) =>
        Factura.EmitirSimplificada(Empresa, Numero("T"), fecha, Nadie, lineas.Select((l, i) => new NuevaLinea($"Artículo {i + 1}", l.Cantidad, l.Precio, "IVA21", 21m, 0m)).ToList(), Reloj).Valor;

    private static Factura Devolver(Factura ticket, decimal quedan, params Factura[] antes)
    {
        var hoy = new FacturaVigente(ticket, antes);
        return Factura.EmitirPorDiferencias(Empresa, Numero("R"), Febrero, Nadie, hoy.Diferencia(hoy.Lineas[0], quedan), [hoy], new DatosRectificacion(null, CausaRectificacion.DevolucionMercancia), Reloj).Valor;
    }

    private static AlxorCore.Nucleo.Resultados.Resultado<Factura> Canjear(ClienteFacturado cliente, DateOnly fecha, params Factura[] tickets) =>
        Factura.EmitirCanje(Empresa, Numero("FA"), fecha, cliente, tickets, Reloj);

    [Fact]
    public void Lleva_lo_mismo_que_los_tickets_a_nombre_de_quien_la_pide()
    {
        var (uno, otro) = (Ticket(Enero, (3m, 3.33m), (1m, 10m)), Ticket(Febrero, (1m, 0.07m)));
        var f = Canjear(Bar, Febrero, uno, otro).Valor;

        (f.CodigoTipo, f.TipoFactura, f.EsCanje, f.ClienteNombre, f.ClienteNif).Should().Be(("F3", TipoFactura.Ordinaria, true, "Bar La Plaza SL", "B12345674"));
        (f.BaseImponible, f.CuotaIva, f.Total).Should().Be((uno.BaseImponible + otro.BaseImponible, uno.CuotaIva + otro.CuotaIva, uno.Total + otro.Total));
        f.Lineas.Select(l => (l.Orden, l.Descripcion, l.CanjeaTicketId)).Should().Equal((1, "Artículo 1", uno.Id), (2, "Artículo 2", uno.Id), (3, "Artículo 1", otro.Id));
        f.Canjeados.Select(t => (t.Numero, t.Total, t.EsRectificativa)).Should().Equal((uno.NumeroCompleto, uno.Total, false), (otro.NumeroCompleto, otro.Total, false));

        // La venta y su impuesto son de cuando se vendió.
        (f.FechaEmision, f.FechaOperacion, f.FechaDevengo).Should().Be((Febrero, Febrero, Febrero));
        Canjear(Bar, Febrero, uno).Valor.FechaDevengo.Should().Be(Enero);
    }

    [Fact]
    public void Un_ticket_va_en_una_sola_factura_hasta_que_se_anula()
    {
        var ticket = Ticket(Enero, (1m, 10m));
        var primera = Canjear(Bar, Enero, ticket).Valor;
        ticket.CambiarPor(primera).EsCorrecto.Should().BeTrue();
        (ticket.CanjeadaEnId, ticket.CanjeadaEnNumero, ticket.Estado).Should().Be((primera.Id, primera.NumeroCompleto, EstadoFactura.Emitida));

        Canjear(Bar, Enero, ticket).Error.Codigo.Should().Be("canje.ya_canjeado");
        ticket.CambiarPor(primera).Error.Codigo.Should().Be("canje.ya_canjeado");

        ticket.DeshacerCanje();
        (ticket.CanjeadaEnId, ticket.CanjeadaEnNumero).Should().Be((null, null));
        Canjear(Bar, Enero, ticket).EsCorrecto.Should().BeTrue();
    }

    [Fact]
    public void Lo_que_se_ha_devuelto_va_en_la_misma_factura_o_en_otra_en_negativo()
    {
        var ticket = Ticket(Enero, (2m, 50m));
        var abono = Devolver(ticket, 1m);

        var junta = Canjear(Bar, Febrero, ticket, abono).Valor;
        (junta.Total, junta.Canjeados[1].EsRectificativa).Should().Be((60.5m, true));

        // Si ya tenía su factura, lo que se le quita va solo en otra.
        (Canjear(Bar, Febrero, abono).Valor.Total, Canjear(Bar, Febrero, abono).Valor.CodigoTipo).Should().Be((-60.5m, "F3"));

        var resto = Devolver(ticket, 0m, abono);
        Canjear(Bar, Febrero, ticket, abono, resto).Error.Codigo.Should().Be("canje.sin_importe");
    }

    [Fact]
    public void Solo_se_cambian_tickets_que_valgan_y_a_nombre_de_alguien_con_nif()
    {
        var ticket = Ticket(Febrero, (1m, 10m));
        Canjear(Bar).Error.Codigo.Should().Be("canje.sin_tickets");
        Canjear(Bar with { Nif = " " }, Febrero, ticket).Error.Codigo.Should().Be("canje.sin_nif");
        Canjear(Bar, Enero, ticket).Error.Codigo.Should().Be("canje.fecha");
        Canjear(Bar, Febrero, Canjear(Bar, Febrero, ticket).Valor).Error.Codigo.Should().Be("canje.no_es_ticket");

        var anulado = Ticket(Febrero, (1m, 10m));
        anulado.Anular("Error", "B12345674", null, Reloj.AhoraUtc).EsCorrecto.Should().BeTrue();
        Canjear(Bar, Febrero, ticket, anulado).Error.Codigo.Should().Be("canje.anulado");

        Canjear(Bar, Febrero, Enumerable.Range(0, ReglasCanje.TicketsMaximos + 1).Select(_ => ticket).ToArray()).Error.Codigo.Should().Be("canje.demasiados");

        static AlxorCore.Nucleo.Resultados.Resultado<Factura> Canjear(ClienteFacturado cliente, DateOnly? fecha = null, params Factura[] tickets) => CanjeTests.Canjear(cliente, fecha ?? Febrero, tickets);
    }

    [Fact]
    public void La_venta_cuenta_con_quien_tiene_la_factura_y_el_iva_se_queda_en_el_ticket()
    {
        var bar = new FacturaDeCanje(Guid.NewGuid(), "FA2026/000009", Bar.ClienteId, Bar.Nombre, Bar.Nif, "ES");
        var ticket = new FacturaResumen(Guid.NewGuid(), "T2026/000001", Enero, Enero, "Cliente contado", null, 100m, 21m, 0m, 121m, "Emitida", "Simplificada", null) { CanjeadaPor = bar };
        var suelto = ticket with { Id = Guid.NewGuid(), NumeroCompleto = "T2026/000002", CanjeadaPor = null };

        EfectoDeFacturas.DeVentas([ticket, suelto]).Select(f => (f.NumeroCompleto, f.ClienteId, f.ClienteNombre, f.ClienteNif, f.FechaEmision, f.Total)).Should().Equal(
            ("T2026/000001", Bar.ClienteId, "Bar La Plaza SL", "B12345674", Enero, 121m), ("T2026/000002", null, "Cliente contado", null, Enero, 121m));
        EfectoDeFacturas.Calcular([ticket, suelto]).Select(f => f.ClienteNombre).Should().Equal("Cliente contado", "Cliente contado");
    }
}
