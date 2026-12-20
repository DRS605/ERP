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

    [Fact]
    public void Un_pedido_en_borrador_no_cuenta()
    {
        Pedido(confirmar: false).PendienteRiesgo().EstaVacio.Should().BeTrue();
    }

    [Fact]
    public void Un_pedido_confirmado_sin_servir_cuenta_entero_como_sin_servir()
    {
        var r = Pedido().PendienteRiesgo();

        r.ServidoSinFacturar.Should().BeEmpty();
        r.SinServir.Should().BeEquivalentTo(new[] { new BasePorIva("IVA4", 18m), new BasePorIva("IVA21", 100m) });
    }

    [Fact]
    public void Lo_entregado_y_no_facturado_es_servido_sin_facturar()
    {
        var p = Pedido();
        p.RegistrarEntrega(new[] { (p.Lineas[0].Id, 4m) }).EsCorrecto.Should().BeTrue();

        var r = p.PendienteRiesgo();

        r.ServidoSinFacturar.Should().BeEquivalentTo(new[] { new BasePorIva("IVA4", 7.2m) });
        r.SinServir.Should().BeEquivalentTo(new[] { new BasePorIva("IVA4", 10.8m), new BasePorIva("IVA21", 100m) });
    }

    [Fact]
    public void Lo_facturado_sale_del_riesgo_del_pedido()
    {
        var p = Pedido();
        p.RegistrarEntrega(new[] { (p.Lineas[0].Id, 10m) });
        p.Facturar(Guid.NewGuid(), p.PrepararFactura().Valor, conCargosFijos: true).EsCorrecto.Should().BeTrue();

        var r = p.PendienteRiesgo();

        r.ServidoSinFacturar.Should().BeEmpty();
        r.SinServir.Should().BeEquivalentTo(new[] { new BasePorIva("IVA21", 100m) });
    }

    [Fact]
    public void Un_pedido_facturado_entero_no_cuenta()
    {
        var p = Pedido();
        p.Facturar(Guid.NewGuid(), p.PrepararFactura().Valor, conCargosFijos: true);

        p.PendienteRiesgo().EstaVacio.Should().BeTrue();
    }

    [Fact]
    public void Los_cargos_porcentuales_reparten_y_los_fijos_van_a_lo_pendiente()
    {
        var p = Pedido();
        p.EstablecerCargos(new[]
        {
            ("Portes", 20m, (string?)"IVA21", false, false),
            ("Rappel", 10m, (string?)"IVA21", true, true),
        }).EsCorrecto.Should().BeTrue();
        p.RegistrarEntrega(new[] { (p.Lineas[1].Id, 1m) });

        var r = p.PendienteRiesgo();

        // Servido: servicio 100 − 10 % = 90. Sin servir: naranja 18 − 1,8 + portes 20.
        r.ServidoSinFacturar.Should().BeEquivalentTo(new[] { new BasePorIva("IVA21", 90m) });
        r.SinServir.Sum(b => b.Base).Should().Be(36.2m);
        r.SinServir.Should().Contain(new BasePorIva("IVA4", 18m));
        r.SinServir.Should().Contain(new BasePorIva("IVA21", 18.2m));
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
    public async Task El_pedido_que_se_confirma_o_factura_no_se_cuenta_dos_veces()
    {
        var riesgo = new RiesgoFijo(900m);
        var pedido = Guid.NewGuid();

        await new ControlRiesgoVenta(riesgo, new Empresas(ControlRiesgo.Aviso)).ComprobarAsync(Empresa, Cliente, 1000m, 250m, pedido, DocumentoRiesgo.Factura);

        riesgo.Excluido.Should().Be(pedido);
    }
}
