using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// B0-7: el recargo de equivalencia lo fija la ficha del cliente. Lo heredan todos los caminos que
/// facturan (factura directa, pedido, presupuesto, recurrente, proyecto, ticket y rectificativa) aunque
/// no lo indiquen, y solo grava entregas de bienes con IVA (no servicios ni líneas exentas).
/// </summary>
public sealed class RecargoEquivalenciaFichaClienteTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public RecargoEquivalenciaFichaClienteTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record LineaResp(string Descripcion, decimal Base, decimal PorcentajeRecargo, decimal CuotaRecargo);
    private sealed record FacturaResp(Guid Id, decimal BaseImponible, decimal CuotaIva, bool RecargoEquivalencia, decimal RecargoTotal, decimal Total, List<LineaResp> Lineas);
    private sealed record PedidoResp(Guid Id);
    private sealed record FacturaResumenResp(Guid Id, decimal Total);
    private sealed record PersonaResp(Guid Id);

    private static object Linea(decimal precio, string iva = "IVA21", string descripcion = "Género") =>
        new { Cantidad = 1m, Descripcion = descripcion, PrecioUnitario = precio, CodigoIva = iva };

    private static async Task<Guid> ClienteAsync(HttpClient c, bool recargo, string nombre = "Droguería Minorista") =>
        (await (await c.PostAsJsonAsync("/clientes", new { Nombre = nombre, NifFiscal = "12345678Z", RecargoEquivalencia = recargo }))
            .Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static async Task<FacturaResp> LeerAsync(HttpResponseMessage resp)
    {
        resp.StatusCode.Should().Be(HttpStatusCode.Created, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<FacturaResp>())!;
    }

    private static async Task<FacturaResp> FacturaAsync(HttpClient c, Guid id) =>
        (await c.GetFromJsonAsync<FacturaResp>($"/facturas/{id}"))!;

    [Fact]
    public async Task La_factura_directa_lleva_el_recargo_de_la_ficha_aunque_no_se_indique()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(c, recargo: true);

        var f = await LeerAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { Linea(1000m) } }));

        f.RecargoEquivalencia.Should().BeTrue();
        f.RecargoTotal.Should().Be(52m);
        f.Total.Should().Be(1262m); // 1000 + 210 + 52
    }

    [Fact]
    public async Task La_ficha_manda_aunque_el_comando_pida_sin_recargo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(c, recargo: true);

        var f = await LeerAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, RecargoEquivalencia = false, Lineas = new[] { Linea(100m) } }));

        f.RecargoTotal.Should().Be(5.20m);
    }

    [Fact]
    public async Task Un_cliente_sin_recargo_no_lo_lleva_salvo_que_se_marque_a_mano()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(c, recargo: false, nombre: "Empresa General SL");

        var sin = await LeerAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { Linea(100m) } }));
        var con = await LeerAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, RecargoEquivalencia = true, Lineas = new[] { Linea(100m) } }));

        sin.RecargoEquivalencia.Should().BeFalse();
        sin.RecargoTotal.Should().Be(0m);
        con.RecargoTotal.Should().Be(5.20m);
    }

    [Fact]
    public async Task Solo_los_bienes_con_iva_llevan_recargo_ni_servicios_ni_exentos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(c, recargo: true);
        var bien = (await (await c.PostAsJsonAsync("/productos", new { Nombre = "Detergente", PrecioUnitario = 100m, Tipo = "Bien", CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var servicio = (await (await c.PostAsJsonAsync("/productos", new { Nombre = "Reparto a domicilio", PrecioUnitario = 100m, Tipo = "Servicio", CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var f = await LeerAsync(await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            Lineas = new object[]
            {
                new { Cantidad = 1m, ProductoId = bien },
                new { Cantidad = 1m, ProductoId = servicio },
                Linea(100m, "IVA0", "Exento"),
                new { Cantidad = 1m, Descripcion = "Montaje", PrecioUnitario = 100m, CodigoIva = "IVA21", Servicio = true },
            },
        }));

        f.Lineas.Select(l => l.CuotaRecargo).Should().Equal(5.20m, 0m, 0m, 0m);
        f.RecargoTotal.Should().Be(5.20m);
    }

    [Fact]
    public async Task Facturar_un_pedido_hereda_el_recargo_del_cliente_tambien_en_sus_cargos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(c, recargo: true);
        var pedido = (await (await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Descripcion = "Género", Cantidad = 10m, PrecioUnitario = 100m, CodigoIva = "IVA21" } },
            Cargos = new[] { new { Concepto = "Portes", Valor = 50m, CodigoIva = "IVA21", Porcentaje = false, EsAbono = false } },
        })).Content.ReadFromJsonAsync<PedidoResp>())!;
        (await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var f = await LeerAsync(await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { }));

        // 5,2 % de 1000 (género) + 5,2 % de 50 (portes, accesorios a la entrega) = 54,60.
        f.RecargoTotal.Should().Be(54.60m);
        f.Total.Should().Be(1050m + 220.50m + 54.60m);
    }

    [Fact]
    public async Task Aceptar_un_presupuesto_factura_con_el_recargo_del_cliente()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(c, recargo: true);
        var presu = (await (await c.PostAsJsonAsync("/presupuestos", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Descripcion = "Género", Cantidad = 2m, PrecioUnitario = 50m, CodigoIva = "IVA10", PorcentajeDescuento = 0m } },
        })).Content.ReadFromJsonAsync<IdResp>())!;

        var f = await LeerAsync(await c.PostAsJsonAsync($"/presupuestos/{presu.Id}/aceptar", new { }));

        f.RecargoTotal.Should().Be(1.40m); // 1,4 % de 100
    }

    [Fact]
    public async Task La_factura_recurrente_lleva_el_recargo_del_cliente()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(c, recargo: true);
        (await c.PostAsJsonAsync("/facturas-recurrentes", new
        {
            Nombre = "Suministro mensual",
            ClienteId = clienteId,
            Periodicidad = "Mensual",
            PrimeraEmision = "2026-01-01",
            Lineas = new[] { Linea(90m) },
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        (await c.PostAsync(new Uri("/facturas-recurrentes/procesar", UriKind.Relative), content: null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var emitida = (await c.GetFromJsonAsync<List<FacturaResumenResp>>("/facturas"))!.Should().ContainSingle().Subject;
        var f = await FacturaAsync(c, emitida.Id);
        f.RecargoTotal.Should().Be(4.68m); // 5,2 % de 90
        f.Total.Should().Be(113.58m);
    }

    [Fact]
    public async Task Facturar_un_proyecto_aplica_el_recargo_salvo_a_la_mano_de_obra()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(c, recargo: true);
        var ana = (await (await c.PostAsJsonAsync("/personal", new { Nombre = "Ana Pérez", TarifaHora = 25m })).Content.ReadFromJsonAsync<PersonaResp>())!;
        var proyecto = (await (await c.PostAsJsonAsync("/proyectos", new { Nombre = "Montaje tienda", Presupuesto = 5000m, ClienteId = clienteId, ClienteNombre = "Droguería Minorista" }))
            .Content.ReadFromJsonAsync<IdResp>())!.Id;
        (await c.PostAsJsonAsync($"/proyectos/{proyecto}/mano-obra", new { PersonaId = ana.Id, Horas = 4m })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PostAsJsonAsync($"/proyectos/{proyecto}/gasto", new { Concepto = "Estanterías", Importe = 500m })).StatusCode.Should().Be(HttpStatusCode.OK);

        var f = await LeerAsync(await c.PostAsJsonAsync($"/proyectos/{proyecto}/facturar", new { PorcentajeMargen = 0m }));

        f.Lineas.Should().Contain(l => l.Descripcion.StartsWith("Mano de obra") && l.Base == 100m && l.CuotaRecargo == 0m);
        f.Lineas.Should().Contain(l => l.Descripcion.StartsWith("Gastos") && l.Base == 500m && l.CuotaRecargo == 26m);
        f.RecargoTotal.Should().Be(26m);
    }

    [Fact]
    public async Task El_ticket_a_un_cliente_en_recargo_se_lo_repercute()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(c, recargo: true);

        var t = await LeerAsync(await c.PostAsJsonAsync("/tickets", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Lejía", PrecioUnitario = 10m, CodigoIva = "IVA21" } },
        }));

        // Precio de estantería 12,10 € con IVA: base 10, IVA 2,10 y, encima, el recargo (0,52).
        t.BaseImponible.Should().Be(10m);
        t.RecargoTotal.Should().Be(0.52m);
        t.Total.Should().Be(12.62m);
    }

    [Fact]
    public async Task El_ticket_de_contado_no_lleva_recargo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var t = await LeerAsync(await c.PostAsJsonAsync("/tickets", new
        {
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Lejía", PrecioUnitario = 10m, CodigoIva = "IVA21" } },
        }));

        t.RecargoTotal.Should().Be(0m);
        t.Total.Should().Be(12.10m);
    }

    [Fact]
    public async Task La_rectificativa_mantiene_el_recargo_de_la_original()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(c, recargo: true);
        var original = await LeerAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { Linea(100m) } }));

        var rect = await LeerAsync(await c.PostAsJsonAsync($"/facturas/{original.Id}/rectificar", new { Motivo = "Precio mal aplicado", Lineas = new[] { Linea(80m) } }));

        rect.RecargoEquivalencia.Should().BeTrue();
        rect.RecargoTotal.Should().Be(4.16m); // 5,2 % de 80
    }

    [Fact]
    public async Task La_rectificativa_aplica_el_recargo_de_la_ficha_aunque_la_original_lo_omitiera()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await ClienteAsync(c, recargo: false);
        var original = await LeerAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { Linea(100m) } }));
        original.RecargoTotal.Should().Be(0m);

        // Se corrige la ficha (el cliente sí estaba en el régimen) y se rectifica la factura.
        (await c.PutAsJsonAsync($"/clientes/{clienteId}", new { RecargoEquivalencia = true })).StatusCode.Should().Be(HttpStatusCode.OK);
        var rect = await LeerAsync(await c.PostAsJsonAsync($"/facturas/{original.Id}/rectificar", new { Motivo = "Faltaba el recargo de equivalencia", Lineas = new[] { Linea(100m) } }));

        rect.RecargoTotal.Should().Be(5.20m);
    }

    [Fact]
    public async Task El_catalogo_de_impuestos_publica_el_porcentaje_de_recargo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var json = await c.GetStringAsync("/impuestos");

        json.Should().Contain("\"recargoEquivalencia\":5.2");
    }
}
