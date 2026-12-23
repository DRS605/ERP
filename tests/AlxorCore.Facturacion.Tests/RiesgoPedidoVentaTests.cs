using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Aplicacion;
using AlxorCore.Nucleo.Autorizacion;
using AlxorCore.Nucleo.Comun;
using AlxorCore.Nucleo.Tiempo;
using AlxorCore.Organizacion.Aplicacion.Modelos;
using AlxorCore.Organizacion.Aplicacion.Puertos;
using AlxorCore.Organizacion.Dominio;
using FluentAssertions;
using Xunit;

namespace AlxorCore.Facturacion.Tests;

/// <summary>
/// T3c: lo que un pedido aún no ha facturado cuenta en el riesgo del cliente, separado en lo servido sin
/// facturar y lo pedido sin servir; y el control de riesgo aplica la política de la empresa al confirmar un
/// pedido o emitir una factura.
/// </summary>
public class RiesgoPedidoVentaTests
{
    private static readonly IReloj Reloj = new RelojFijo();
    private static readonly Guid Empresa = Guid.NewGuid();
    private static readonly Guid Cliente = Guid.NewGuid();

    private static PedidoVenta Pedido(bool confirmar = true)
    {
        var p = PedidoVenta.Crear(Empresa, Cliente, "Cliente SL", new DateOnly(2026, 3, 1), 1, null,
            new (Guid?, string, decimal, decimal, decimal, string)[]
            {
                (Guid.NewGuid(), "Naranja", 10m, 2m, 10m, "IVA4"),   // neto 18
                (Guid.NewGuid(), "Servicio", 1m, 100m, 0m, "IVA21"), // neto 100
            }, Reloj).Valor;
        if (confirmar)
        {
            p.Confirmar().EsCorrecto.Should().BeTrue();
        }

        return p;
    }

    /// <summary>Entrega esas cantidades de esas líneas del pedido (por su puesto) y devuelve el albarán.</summary>
    private static AlbaranVenta Entregar(PedidoVenta p, int numero, params (int Linea, decimal Cantidad)[] lineas)
    {
        p.RegistrarEntrega(lineas.Select(l => (p.Lineas[l.Linea].Id, l.Cantidad)).ToList()).EsCorrecto.Should().BeTrue();
        return AlbaranVenta.Crear(Empresa, Cliente, "Cliente SL", numero, new DateOnly(2026, 3, 1), null, lineas.Select(l => (Pedida: p.Lineas[l.Linea], l.Cantidad))
            .Select(l => new NuevaLineaAlbaran(l.Pedida.ProductoId, l.Pedida.Descripcion, l.Cantidad, l.Pedida.PrecioUnitario, l.Pedida.PorcentajeDescuento, l.Pedida.CodigoIva,
                PedidoId: p.Id, LineaPedidoId: l.Pedida.Id)).ToList(), Reloj).Valor;
    }

    /// <summary>Factura entero el albarán, como hace el caso de uso: en el albarán y en su pedido.</summary>
    private static void Facturar(PedidoVenta p, AlbaranVenta a)
    {
        var factura = Guid.NewGuid();
        var lineas = a.Lineas.Select(l => (l, p.Lineas.Single(x => x.Id == l.LineaPedidoId), l.PendienteFacturar)).ToList();
        a.Facturar(factura, lineas.Select(l => (l.l.Id, l.PendienteFacturar)).ToList()).EsCorrecto.Should().BeTrue();
        p.Facturar(factura, lineas.Select(l => new LineaAFacturarPedido(l.Item2, l.PendienteFacturar, l.PendienteFacturar)).ToList(), conCargosFijos: true).EsCorrecto.Should().BeTrue();
    }

    private static readonly DatosCargo[] PortesYRappel = [new("Portes", 20m, "IVA21"), new("Rappel", 10m, "IVA21", CalculoCargo.Porcentaje, EsAbono: true)];

    [Fact]
    public void Un_pedido_en_borrador_no_cuenta()
    {
        var r = PendienteVentas.Calcular([Pedido(confirmar: false)], []);
        r.Albaranes.Should().BeEmpty();
        r.Pedidos.Should().BeEmpty();
    }

    [Fact]
    public void Un_pedido_confirmado_sin_servir_cuenta_entero_como_sin_servir()
    {
        var r = PendienteVentas.Calcular([Pedido()], []);

        r.Albaranes.Should().BeEmpty();
        r.Pedidos.Single().Bases.Should().BeEquivalentTo(new[] { new BasePorIva("IVA4", 18m), new BasePorIva("IVA21", 100m) });
    }

    [Fact]
    public void Lo_entregado_y_no_facturado_cuenta_por_su_albaran()
    {
        var p = Pedido();
        var a = Entregar(p, 1, (0, 4m));

        var r = PendienteVentas.Calcular([p], [a]);

        r.Albaranes.Single().Should().Match<AlbaranSinFacturar>(x => x.Albaran == a && x.PedidoId == p.Id);
        r.Albaranes.Single().Bases.Should().BeEquivalentTo(new[] { new BasePorIva("IVA4", 7.2m) });
        r.Pedidos.Single().Bases.Should().BeEquivalentTo(new[] { new BasePorIva("IVA4", 10.8m), new BasePorIva("IVA21", 100m) });
    }

    [Fact]
    public void El_albaran_cuenta_a_su_precio_aunque_el_pedido_tenga_otro()
    {
        var p = Pedido();
        var a = Entregar(p, 1, (0, 4m));
        var suya = a.Lineas[0];
        bool ConPrecio(decimal? precio) => a.CambiarLineas([new LineaDeAlbaran(suya.Id, new NuevaLineaAlbaran(suya.ProductoId, suya.Descripcion, suya.Cantidad, precio, 0m, "IVA4", PedidoId: suya.PedidoId, LineaPedidoId: suya.LineaPedidoId))]).Valor;
        ConPrecio(3m).Should().BeTrue();

        PendienteVentas.Calcular([p], [a]).Albaranes.Single().Bases.Should().BeEquivalentTo(new[] { new BasePorIva("IVA4", 12m) });

        ConPrecio(null).Should().BeTrue();
        var sinPrecio = PendienteVentas.Calcular([p], [a]).Albaranes.Single();
        sinPrecio.Bases.Should().BeEmpty("sale en la lista, pero aún no se sabe cuánto vale");
    }

    [Fact]
    public void Lo_facturado_cerrado_o_anulado_sale_del_riesgo()
    {
        var p = Pedido();
        var facturado = Entregar(p, 1, (0, 4m));
        Facturar(p, facturado);
        var cerrado = Entregar(p, 2, (0, 3m));
        cerrado.CerrarSinFactura("Muestras", Reloj.AhoraUtc);
        var anulado = Entregar(p, 3, (0, 3m));
        anulado.Anular("Error", Reloj.AhoraUtc);
        p.DeshacerEntrega([(p.Lineas[0].Id, 3m)]).Should().ContainSingle().Which.Cantidad.Should().Be(3m);

        var r = PendienteVentas.Calcular([p], [facturado, cerrado, anulado]);

        r.Albaranes.Should().BeEmpty();
        r.Pedidos.Single().Bases.Should().BeEquivalentTo(new[] { new BasePorIva("IVA4", 5.4m), new BasePorIva("IVA21", 100m) });
    }

    [Fact]
    public void Un_pedido_facturado_entero_no_cuenta()
    {
        var p = Pedido();
        p.Facturar(Guid.NewGuid(), p.PrepararFactura().Valor, conCargosFijos: true);

        PendienteVentas.Calcular([p], []).Pedidos.Should().BeEmpty();
    }

    [Fact]
    public void Los_cargos_porcentuales_van_con_cada_parte_y_los_fijos_con_la_primera_factura()
    {
        var p = Pedido();
        p.EstablecerCargos(PortesYRappel).EsCorrecto.Should().BeTrue();

        // Sin albaranes, los portes van con lo que falta por servir: naranja 18 + servicio 100 − 10 % + 20.
        PendienteVentas.Calcular([p], []).Pedidos.Single().Bases.Sum(b => b.Base).Should().Be(126.2m);

        var primero = Entregar(p, 1, (1, 1m));
        var segundo = Entregar(p, 2, (0, 5m));
        var r = PendienteVentas.Calcular([p], [segundo, primero]);

        // El primer albarán, 100 − 10 % + los 20 de portes; el segundo, 9 − 0,9; por servir, 9 − 0,9.
        r.Albaranes.Select(a => a.Albaran.Numero).Should().Equal(1, 2);
        r.Albaranes[0].Bases.Should().BeEquivalentTo(new[] { new BasePorIva("IVA21", 110m) });
        r.Albaranes[1].Bases.Sum(b => b.Base).Should().Be(8.1m);
        r.Pedidos.Single().Bases.Sum(b => b.Base).Should().Be(8.1m);

        Facturar(p, primero);
        PendienteVentas.Calcular([p], [segundo, primero]).Albaranes.Single().Bases.Sum(b => b.Base).Should().Be(8.1m, "los portes ya se facturaron");
    }

    [Fact]
    public void Lo_entregado_de_un_pedido_cancelado_y_lo_que_no_sale_de_ninguno_tambien_cuentan()
    {
        var p = Pedido();
        var a = Entregar(p, 1, (0, 4m));
        p.Cancelar();
        var suelto = AlbaranVenta.Crear(Empresa, Cliente, "Cliente SL", 2, new DateOnly(2026, 3, 2), null, [new(null, "Palé", 2m, 5m, 0m, "IVA21")], Reloj).Valor;

        var r = PendienteVentas.Calcular([p], [a, suelto]);

        r.Pedidos.Should().BeEmpty();
        r.Albaranes.Select(x => (x.PedidoId, x.Bases.Single().Base)).Should().Equal((p.Id, 7.2m), (null, 10m));
    }

    [Fact]
    public void Lo_que_se_va_a_facturar_de_unas_lineas_suma_los_cargos_de_su_pedido()
    {
        var p = Pedido();
        p.EstablecerCargos(PortesYRappel).EsCorrecto.Should().BeTrue();
        var a = Entregar(p, 1, (0, 10m));

        PendienteVentas.De([new EntregaAFacturar(a, a.Lineas[0], 5m)], new DocumentosDeEntregas([p], [])).Sum(b => b.Base).Should().Be(28.1m, "9 − 0,9 + 20 de portes");
    }

    [Fact]
    public void Los_cargos_del_albaran_cuentan_una_vez_y_los_de_su_presupuesto_tambien()
    {
        var presupuesto = Presupuesto.Crear(Empresa, "P-1", Cliente, "Cliente SL", new DateOnly(2026, 3, 1), new DateOnly(2026, 4, 1),
            [new NuevaLinea("Naranja", 10m, 2m, "IVA4", 4m)], Reloj, [new CargoConIva(new DatosCargo("Montaje", 30m, "IVA21"), 21m)]).Valor;
        var p = Pedido();
        p.RegistrarEntrega([(p.Lineas[0].Id, 10m)]);
        var a = AlbaranVenta.Crear(Empresa, Cliente, "Cliente SL", 1, new DateOnly(2026, 3, 1), null,
        [
            new(null, "Naranja", 10m, 2m, 10m, "IVA4", PedidoId: p.Id, LineaPedidoId: p.Lineas[0].Id),
            new(null, "Naranja", 4m, 2m, 0m, "IVA4", PresupuestoId: presupuesto.Id, LineaPresupuestoId: presupuesto.Lineas[0].Id),
        ], Reloj).Valor;
        a.EstablecerCargos([new DatosCargo("Portes", 5m, "IVA21")]).Valor.Should().BeTrue();

        var r = PendienteVentas.Calcular([p], [a], [presupuesto]).Albaranes;

        r.Sum(x => x.Bases.Sum(b => b.Base)).Should().Be(18m + 8m + 30m + 5m, "lo del pedido, lo del presupuesto con su montaje y los portes del albarán, una sola vez");
        a.Base.Should().Be(31m, "lo entregado y sus portes; el montaje es del presupuesto");
    }

    [Fact]
    public void Un_albaran_cerrado_sin_factura_da_su_parte_del_pedido_por_terminada()
    {
        var p = Pedido();
        p.RegistrarEntrega([(p.Lineas[0].Id, 10m), (p.Lineas[1].Id, 1m)]);
        p.AnotarSinFactura([(p.Lineas[0].Id, 10m)]);
        p.PrepararFactura().Valor.Should().ContainSingle().Which.Linea.Id.Should().Be(p.Lineas[1].Id);

        p.Facturar(Guid.NewGuid(), p.PrepararFactura().Valor, conCargosFijos: true).EsCorrecto.Should().BeTrue();
        p.Estado.Should().Be(EstadoPedidoVenta.Facturado);

        p.AnotarSinFactura([(p.Lineas[0].Id, -10m)]);
        p.Estado.Should().Be(EstadoPedidoVenta.Servido);
        p.PrepararFactura().Valor.Should().ContainSingle().Which.Cantidad.Should().Be(10m);
    }

    // ---------------------------------------------------------------- control de riesgo

    private sealed class RiesgoFijo(decimal riesgo) : IConsultaRiesgo
    {
        public Guid? Excluido { get; private set; }

        public Task<decimal> RiesgoVivoClienteAsync(Guid empresaId, Guid clienteId, CancellationToken ct = default) => Task.FromResult(riesgo);

        public Task<decimal> RiesgoVivoProveedorAsync(Guid empresaId, Guid proveedorId, CancellationToken ct = default) => Task.FromResult(0m);

        public Task<decimal> RiesgoClienteAsync(Guid empresaId, Guid clienteId, Guid? excluirPedidoId = null, CancellationToken ct = default)
        {
            Excluido = excluirPedidoId;
            return Task.FromResult(riesgo);
        }
    }

    private sealed class Empresas(ControlRiesgo politica) : IConsultaEmpresas
    {
        public Task<EmpresaDto?> ObtenerAsync(Guid id, CancellationToken ct = default) => Task.FromResult<EmpresaDto?>(
            new EmpresaDto(id, "B12345674", "Mi Empresa SL", default, "EUR", "ES", null, null, MetodoValoracion.Estandar, politica,
                "", "", "", "", null, null, null, null, null, null));
    }

    private sealed class Permisos(bool tieneForzar, bool pideForzar) : IPermisosUsuario
    {
        public bool Tiene(string permiso) => tieneForzar && permiso == AlxorCore.Nucleo.Autorizacion.Permisos.RiesgoForzar;

        public bool PideForzarRiesgo => pideForzar;
    }

    private static ControlRiesgoVenta Control(decimal riesgo, ControlRiesgo politica, IPermisosUsuario? permisos = null) =>
        new(new RiesgoFijo(riesgo), new Empresas(politica), permisos);

    [Fact]
    public async Task Sin_limite_o_dentro_del_limite_no_hay_aviso()
    {
        (await Control(900m, ControlRiesgo.Bloqueo).ComprobarAsync(Empresa, Cliente, null, 5000m, null, DocumentoRiesgo.Factura)).Valor
            .Should().Be(DecisionRiesgo.SinAviso);
        (await Control(900m, ControlRiesgo.Bloqueo).ComprobarAsync(Empresa, Cliente, 1000m, 100m, null, DocumentoRiesgo.Factura)).Valor
            .Should().Be(DecisionRiesgo.SinAviso, "llegar justo al límite no lo supera");
    }

    [Fact]
    public async Task Con_aviso_se_vende_y_se_explica_por_que()
    {
        var r = await Control(900m, ControlRiesgo.Aviso).ComprobarAsync(Empresa, Cliente, 1000m, 250m, null, DocumentoRiesgo.Pedido);

        r.EsCorrecto.Should().BeTrue();
        r.Valor.ForzarContado.Should().BeFalse();
        r.Valor.Aviso.Should().Contain("1.000,00").And.Contain("900,00").And.Contain("este pedido 250,00").And.Contain("1.150,00");
    }

    [Fact]
    public async Task Con_bloqueo_se_para_salvo_que_quien_puede_lo_fuerce()
    {
        var bloqueado = await Control(900m, ControlRiesgo.Bloqueo).ComprobarAsync(Empresa, Cliente, 1000m, 250m, null, DocumentoRiesgo.Pedido);
        bloqueado.Error.Codigo.Should().Be("riesgo.superado");

        var sinPedirlo = await Control(900m, ControlRiesgo.Bloqueo, new Permisos(tieneForzar: true, pideForzar: false))
            .ComprobarAsync(Empresa, Cliente, 1000m, 250m, null, DocumentoRiesgo.Pedido);
        sinPedirlo.EsFallo.Should().BeTrue("forzar hay que pedirlo expresamente");

        var sinPermiso = await Control(900m, ControlRiesgo.Bloqueo, new Permisos(tieneForzar: false, pideForzar: true))
            .ComprobarAsync(Empresa, Cliente, 1000m, 250m, null, DocumentoRiesgo.Pedido);
        sinPermiso.EsFallo.Should().BeTrue();

        var forzado = await Control(900m, ControlRiesgo.Bloqueo, new Permisos(tieneForzar: true, pideForzar: true))
            .ComprobarAsync(Empresa, Cliente, 1000m, 250m, null, DocumentoRiesgo.Pedido);
        forzado.EsCorrecto.Should().BeTrue();
        forzado.Valor.Aviso.Should().Contain("forzar el riesgo");
    }

    [Fact]
    public async Task Forzar_contado_cobra_la_factura_al_contado_y_al_pedido_solo_le_avisa()
    {
        var factura = await Control(900m, ControlRiesgo.ForzarContado).ComprobarAsync(Empresa, Cliente, 1000m, 250m, null, DocumentoRiesgo.Factura);
        factura.Valor.ForzarContado.Should().BeTrue();

        var pedido = await Control(900m, ControlRiesgo.ForzarContado).ComprobarAsync(Empresa, Cliente, 1000m, 250m, null, DocumentoRiesgo.Pedido);
        pedido.Valor.ForzarContado.Should().BeFalse();
        pedido.Valor.Aviso.Should().Contain("al contado");
    }

    [Fact]
    public async Task Lo_que_el_documento_ya_tenia_contado_no_se_suma_otra_vez()
    {
        // Facturar un albarán de 250 que ya está en los 900 del riesgo no lo sube; solo cuenta lo que añada.
        (await Control(900m, ControlRiesgo.Bloqueo).ComprobarAsync(Empresa, Cliente, 1000m, 250m, null, DocumentoRiesgo.Factura, yaContado: 250m)).Valor
            .Should().Be(DecisionRiesgo.SinAviso);
        (await Control(900m, ControlRiesgo.Bloqueo).ComprobarAsync(Empresa, Cliente, 1000m, 400m, null, DocumentoRiesgo.Factura, yaContado: 250m)).EsFallo
            .Should().BeTrue();
    }

    [Fact]
    public async Task El_pedido_que_se_confirma_o_factura_no_se_cuenta_dos_veces()
    {
        var riesgo = new RiesgoFijo(900m);
        var pedido = Guid.NewGuid();

        await new ControlRiesgoVenta(riesgo, new Empresas(ControlRiesgo.Aviso)).ComprobarAsync(Empresa, Cliente, 1000m, 250m, pedido, DocumentoRiesgo.Factura);

        riesgo.Excluido.Should().Be(pedido);
    }
}
