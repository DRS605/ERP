using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Terceros.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>V2d1: el presupuesto, el pedido y el albarán que recibe un cliente y se facturan a otro.</summary>
public class FacturarAOtroTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Tienda = Guid.NewGuid();
    private static readonly Guid Central = Guid.NewGuid();
    private static readonly DateOnly Dia = new(2026, 3, 1);

    private static PedidoVenta Pedido()
    {
        var p = PedidoVenta.Crear(Empresa, Tienda, "Tienda", Dia, 1, [new LineaDePedido(null, Guid.NewGuid(), "Naranja", 10m, 2m, 0m, "IVA4")], Reloj).Valor;
        p.Confirmar().EsCorrecto.Should().BeTrue();
        return p;
    }

    private static AlbaranVenta Entregar(PedidoVenta p, decimal cantidad)
    {
        var l = p.Lineas[0];
        p.RegistrarEntrega([(l.Id, cantidad)]).EsCorrecto.Should().BeTrue();
        return AlbaranVenta.Crear(Empresa, Tienda, "Tienda", 1, Dia, null, [new NuevaLineaAlbaran(l.ProductoId, l.Descripcion, cantidad, l.PrecioUnitario, 0m, l.CodigoIva, PedidoId: p.Id, LineaPedidoId: l.Id)], Reloj).Valor;
    }

    [Fact]
    public void Lo_paga_el_que_lo_recibe_salvo_que_se_diga_otro()
    {
        var p = Pedido();
        (p.PagadorId, p.PagadorNombre).Should().Be((Tienda, "Tienda"));

        p.EstablecerFacturarA(Central, "Central SA").EsCorrecto.Should().BeTrue();
        (p.PagadorId, p.PagadorNombre, p.ClienteId).Should().Be((Central, "Central SA", Tienda));

        // El propio cliente, vacío o nada: a él mismo, sin guardar nada.
        foreach (var mismo in new Guid?[] { Tienda, Guid.Empty, null })
        {
            p.EstablecerFacturarA(Central, "Central SA");
            p.EstablecerFacturarA(mismo, "Tienda").EsCorrecto.Should().BeTrue();
            (p.FacturarAId, p.FacturarANombre, p.PagadorId).Should().Be(((Guid?)null, (string?)null, Tienda));
        }

        p.EstablecerFacturarA(Central, new string('x', 250));
        p.FacturarANombre.Should().HaveLength(200);
    }

    [Fact]
    public void El_pedido_no_cambia_de_pagador_con_algo_entregado()
    {
        var p = Pedido();
        p.EstablecerFacturarA(Central, "Central SA");
        Entregar(p, 4m);

        var no = p.EstablecerFacturarA(null, null);
        no.Error.Codigo.Should().Be("pedidoventa.pagador_con_entregas");
        no.Error.Mensaje.Should().Contain("Central SA");
        p.PagadorId.Should().Be(Central);
        p.EstablecerFacturarA(Central, "Central con otro nombre").EsCorrecto.Should().BeTrue("es el mismo");
        p.FacturarANombre.Should().Be("Central SA", "un documento con entregas conserva el nombre que tenía");
    }

    [Fact]
    public void El_albaran_no_cambia_de_pagador_con_algo_facturado()
    {
        var a = Entregar(Pedido(), 10m);
        a.EstablecerFacturarA(Central, "Central SA").EsCorrecto.Should().BeTrue();
        a.Facturar(Guid.NewGuid(), [(a.Lineas[0].Id, 3m)]).EsCorrecto.Should().BeTrue();

        a.PuedeFacturarseA(Central).EsCorrecto.Should().BeTrue();
        a.EstablecerFacturarA(Tienda, "Tienda").Error.Codigo.Should().Be("albaranventa.pagador_facturado");
        a.PagadorId.Should().Be(Central);
    }

    [Fact]
    public void Lo_entregado_de_un_pedido_que_iba_a_facturarse_a_otro_cuenta_en_el_que_lo_paga()
    {
        var p = Pedido();
        var a = Entregar(p, 4m);
        var documentos = new DocumentosDeEntregas([p], []);

        // Pedido y albarán van al mismo: lo cuenta el pedido.
        PendienteVentas.SinPedido(a, documentos).Should().BeEmpty();

        a.EstablecerFacturarA(Central, "Central SA");
        PendienteVentas.SinPedido(a, documentos).Should().ContainSingle().Which.Base.Should().Be(8m);
    }

    [Theory]
    [InlineData(RegimenIvaCliente.Intracomunitario, "FR", RegimenIvaCliente.General, "ES", "se factura sin IVA")]
    [InlineData(RegimenIvaCliente.Exportacion, "US", RegimenIvaCliente.General, "", "se factura sin IVA")]
    [InlineData(RegimenIvaCliente.General, "ES", RegimenIvaCliente.Intracomunitario, "FR", "se factura con IVA")]
    [InlineData(RegimenIvaCliente.General, "ES", RegimenIvaCliente.General, "ES", null)]
    [InlineData(RegimenIvaCliente.Intracomunitario, "FR", RegimenIvaCliente.Intracomunitario, "FR", null)]
    [InlineData(RegimenIvaCliente.Intracomunitario, "FR", RegimenIvaCliente.General, "PT", null)]
    [InlineData(RegimenIvaCliente.Exento, "ES", RegimenIvaCliente.General, "ES", null)]
    public void Avisa_cuando_el_iva_del_que_paga_no_casa_con_el_sitio_al_que_va_la_mercancia(RegimenIvaCliente paga, string paisPaga, RegimenIvaCliente recibe, string paisRecibe, string? aviso)
    {
        var texto = PagadoresDeVenta.AvisoDeIva(Ficha("Central", paisPaga, paga), Ficha("Tienda", paisRecibe, recibe));

        if (aviso is null)
        {
            texto.Should().BeNull();
        }
        else
        {
            texto.Should().Contain(aviso).And.Contain("Central").And.Contain("Tienda");
        }
    }

    private static Terceros.Aplicacion.ClienteDto Ficha(string nombre, string pais, RegimenIvaCliente regimen) => new(
        Guid.NewGuid(), nombre, null, null, null, string.Empty, string.Empty, string.Empty, string.Empty, pais, 0m, true, false, null, null, null, null, null, null, null, RegimenIva: regimen);

    [Fact]
    public void El_domicilio_se_escribe_como_en_un_sobre()
    {
        DomicilioEnLineas.De(" Calle Mayor 1 ", "46024", "Valencia", "valencia", "España").Should().Equal("Calle Mayor 1", "46024 Valencia");
        DomicilioEnLineas.De("Rua Nova 3", "1100", "Lisboa", null, "pt").Should().Equal("Rua Nova 3", "1100 Lisboa", "Portugal");
        DomicilioEnLineas.De(null, "46600", "Alzira", "Valencia", "ES").Should().Equal("46600 Alzira (Valencia)");
        DomicilioEnLineas.De(" ", null, null, "Badajoz", null).Should().Equal("Badajoz");
        DomicilioEnLineas.De(null, null, null, null, null).Should().BeEmpty();
    }
}
