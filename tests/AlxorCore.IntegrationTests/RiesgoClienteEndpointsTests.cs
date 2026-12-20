using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// T3c: riesgo de cliente completo. Límite con historial y permiso propio, avales, desglose del riesgo
/// (vencido, por vencer, cartera inicial, servido sin facturar y pedido sin servir), alcance por empresa,
/// control al confirmar pedidos y forzado con permiso.
/// </summary>
public sealed class RiesgoClienteEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public RiesgoClienteEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record RolResp(string Codigo);
    private sealed record LoginResp(string Token);
    private sealed record SeleccionResp(string Token, Guid EmpresaId);
    private sealed record CambioResp(DateTimeOffset Fecha, decimal? Anterior, decimal? Nuevo, string? Motivo, string? Usuario);
    private sealed record AvalResp(Guid Id, string Entidad, decimal Importe, string? Referencia, DateOnly? FechaInicio, DateOnly? FechaVencimiento, string? Notas, bool Vigente);
    private sealed record CreditoResp(Guid ClienteId, decimal? LimiteRiesgo, decimal AvalVigente, List<AvalResp> Avales, List<CambioResp> Historial);
    private sealed record FacturaRiesgoResp(Guid Id, string Numero, decimal Pendiente, decimal Vencido, int DiasVencido);
    private sealed record PedidoRiesgoResp(Guid PedidoId, decimal ServidoSinFacturar, decimal SinServir);
    private sealed record RiesgoResp(
        decimal? Limite, decimal AvalVigente, decimal Vencido, decimal PorVencer, decimal AbonosPendientes, decimal CarteraInicial,
        decimal ServidoSinFacturar, decimal PedidoSinServir, bool IncluyeServidoSinFacturar, bool IncluyePedidosSinServir,
        decimal Riesgo, decimal? Disponible, decimal? PorcentajeConsumido, decimal Descubierto, string Estado,
        List<FacturaRiesgoResp> Facturas, List<PedidoRiesgoResp> Pedidos, List<CambioResp> Historial);
    private sealed record ResumenResp(Guid ClienteId, string Nombre, decimal? Limite, decimal Riesgo, string Estado);
    private sealed record RiesgosResp(decimal TotalRiesgo, int Superados, List<ResumenResp> Clientes);
    private sealed record LineaPedidoResp(Guid Id, string Descripcion);
    private sealed record PedidoResp(Guid Id, decimal Total, string Estado, string? AvisoRiesgo, List<LineaPedidoResp> Lineas);

    private static async Task<Guid> ClienteAsync(HttpClient c, string nombre, decimal? limite)
    {
        var r = await c.PostAsJsonAsync("/clientes", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), LimiteRiesgo = limite });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    private static async Task<PedidoResp> PedidoAsync(HttpClient c, Guid clienteId, decimal precioA, decimal precioB = 0m)
    {
        var lineas = new List<object> { new { Descripcion = "Servicio A", Cantidad = 1m, PrecioUnitario = precioA, CodigoIva = "IVA21", PorcentajeDescuento = 0m } };
        if (precioB > 0m)
        {
            lineas.Add(new { Descripcion = "Servicio B", Cantidad = 1m, PrecioUnitario = precioB, CodigoIva = "IVA21", PorcentajeDescuento = 0m });
        }

        var r = await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = clienteId, Lineas = lineas });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<PedidoResp>())!;
    }

    private static Task<HttpResponseMessage> FacturaAsync(HttpClient c, Guid clienteId, decimal precio, DateOnly? fecha = null, int dias = 30) =>
        c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            FechaEmision = fecha,
            DiasVencimiento = dias,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = precio, CodigoIva = "IVA21" } },
        });

    private async Task<HttpClient> ConRolAsync(HttpClient owner, Guid empresaId, string nombre, params string[] permisos)
    {
        var rol = await (await owner.PostAsJsonAsync("/roles", new { Nombre = nombre, Permisos = permisos })).Content.ReadFromJsonAsync<RolResp>();
        var email = Ayudas.EmailUnico();
        var cli = _fabrica.CreateClient();
        await cli.PostAsJsonAsync("/auth/registro", new { Email = email, Nombre = "U", Contrasena = "contrasena123" });
        await owner.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "U", Rol = rol!.Codigo });
        var login = await (await cli.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" })).Content.ReadFromJsonAsync<LoginResp>();
        cli.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        var sel = await (await cli.PostAsync(new Uri($"/empresas/{empresaId}/seleccionar", UriKind.Relative), null)).Content.ReadFromJsonAsync<SeleccionResp>();
        cli.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sel!.Token);
        return cli;
    }

    private static async Task<string?> CodigoErrorAsync(HttpResponseMessage r)
    {
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        return doc.RootElement.TryGetProperty("codigo", out var codigo) ? codigo.GetString() : null;
    }

    [Fact]
    public async Task El_limite_guarda_historial_y_los_avales_su_vigencia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = await ClienteAsync(c, "Crédito SL", 1000m);

        var alta = await c.GetFromJsonAsync<CreditoResp>($"/clientes/{id}/credito");
        alta!.LimiteRiesgo.Should().Be(1000m);
        alta.Historial.Should().ContainSingle().Which.Should().Match<CambioResp>(h => h.Anterior == null && h.Nuevo == 1000m && h.Motivo == "Alta del cliente" && h.Usuario != null);

        var r = await c.PutAsJsonAsync($"/clientes/{id}/limite-riesgo", new { Limite = 2500m, Motivo = "Amplía por campaña" });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());

        // Desde la ficha también se puede cambiar, con su motivo.
        (await c.PutAsJsonAsync($"/clientes/{id}", new { LimiteRiesgo = 3000m, MotivoCambioLimite = "Revisión anual" })).StatusCode.Should().Be(HttpStatusCode.OK);

        var hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        var avales = await c.PutAsJsonAsync($"/clientes/{id}/avales", new
        {
            Avales = new object[]
            {
                new { Entidad = "Banco Uno", Importe = 2000m, Referencia = "AV-1", FechaVencimiento = hoy.AddYears(1) },
                new { Entidad = "Banco Viejo", Importe = 500m, FechaVencimiento = hoy.AddDays(-1) },
            },
        });
        avales.StatusCode.Should().Be(HttpStatusCode.OK, await avales.Content.ReadAsStringAsync());

        var credito = (await avales.Content.ReadFromJsonAsync<CreditoResp>())!;
        credito.LimiteRiesgo.Should().Be(3000m);
        credito.AvalVigente.Should().Be(2000m);
        credito.Avales.Should().HaveCount(2);
        credito.Avales.Single(a => a.Entidad == "Banco Viejo").Vigente.Should().BeFalse();
        credito.Historial.Select(h => h.Nuevo).Should().Equal(3000m, 2500m, 1000m);
        credito.Historial[0].Motivo.Should().Be("Revisión anual");

        (await c.PutAsJsonAsync($"/clientes/{id}/limite-riesgo", new { Limite = -5m })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.PutAsJsonAsync($"/clientes/{id}/avales", new { Avales = new[] { new { Entidad = "", Importe = 10m } } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.GetAsync(new Uri($"/clientes/{Guid.NewGuid()}/credito", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Cambiar_el_limite_o_los_avales_exige_su_permiso()
    {
        var (owner, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = await ClienteAsync(owner, "Permisos SL", 1000m);
        var comercial = await ConRolAsync(owner, empresaId, "Comercial sin riesgo", "cliente.leer", "cliente.gestionar");

        var limite = await comercial.PutAsJsonAsync($"/clientes/{id}/limite-riesgo", new { Limite = 5000m, Motivo = "Yo lo valgo" });
        limite.StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await CodigoErrorAsync(limite)).Should().Be("riesgo.sin_permiso");
        (await comercial.PutAsJsonAsync($"/clientes/{id}/avales", new { Avales = Array.Empty<object>() })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // La ficha se puede editar, pero no subir el límite desde ella.
        (await comercial.PutAsJsonAsync($"/clientes/{id}", new { LimiteRiesgo = 5000m })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await comercial.PutAsJsonAsync($"/clientes/{id}", new { Nombre = "Permisos Renombrado SL" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await comercial.PutAsJsonAsync($"/clientes/{id}", new { Nombre = "Permisos SL", LimiteRiesgo = 1000m })).StatusCode.Should().Be(HttpStatusCode.OK, "dejar el mismo límite no es cambiarlo");
        (await comercial.PostAsJsonAsync("/clientes", new { Nombre = "Nuevo con límite", LimiteRiesgo = 100m })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await comercial.PostAsJsonAsync("/clientes", new { Nombre = "Nuevo sin límite" })).StatusCode.Should().Be(HttpStatusCode.Created);

        // Ver el riesgo solo pide ver clientes.
        (await comercial.GetAsync(new Uri($"/clientes/{id}/riesgo", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await comercial.GetAsync(new Uri("/clientes/riesgos", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        var credito = await owner.GetFromJsonAsync<CreditoResp>($"/clientes/{id}/credito");
        credito!.LimiteRiesgo.Should().Be(1000m);
    }

    [Fact]
    public async Task El_riesgo_desglosa_vencido_por_vencer_cartera_y_pedidos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = await ClienteAsync(c, "Desglose SL", 10000m);
        var hoy = DateOnly.FromDateTime(DateTime.UtcNow);

        // Vencida: emitida hace 60 días a 30 días (121 con IVA). Por vencer: hoy a 30 días (242).
        (await FacturaAsync(c, id, 100m, hoy.AddDays(-60))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await FacturaAsync(c, id, 200m)).StatusCode.Should().Be(HttpStatusCode.Created);

        (await c.PostAsJsonAsync("/cartera-inicial", new
        {
            Sentido = "Cobro", TerceroId = id, TerceroNombre = "Desglose SL", Importe = 50m,
            FechaEmision = hoy.AddDays(-90).ToString("yyyy-MM-dd"), Vencimiento = hoy.AddDays(30).ToString("yyyy-MM-dd"),
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        // Pedido de 300 + 100 (IVA 21 %): se entrega la línea de 100.
        var pedido = await PedidoAsync(c, id, 300m, 100m);
        (await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single(l => l.Descripcion == "Servicio B").Id, Cantidad = 1m } },
        })).StatusCode.Should().Be(HttpStatusCode.OK);

        var r = (await c.GetFromJsonAsync<RiesgoResp>($"/clientes/{id}/riesgo"))!;
        r.Vencido.Should().Be(121m);
        r.PorVencer.Should().Be(242m);
        r.CarteraInicial.Should().Be(50m);
        r.ServidoSinFacturar.Should().Be(121m);
        r.PedidoSinServir.Should().Be(363m);
        r.Riesgo.Should().Be(121m + 242m + 50m + 121m + 363m);
        r.Disponible.Should().Be(10000m - r.Riesgo);
        r.Estado.Should().Be("Holgado");
        r.Facturas.Should().HaveCount(2);
        r.Facturas.Single(f => f.Vencido > 0m).DiasVencido.Should().Be(30);
        r.Pedidos.Should().ContainSingle(p => p.PedidoId == pedido.Id);
        r.Historial.Should().ContainSingle();

        // La empresa decide que lo pendiente de facturar no cuente: se sigue viendo, pero no suma.
        (await c.PutAsJsonAsync("/empresas/actual/control-riesgo", new
        {
            ControlRiesgo = "Aviso", IncluirServidoSinFacturar = false, IncluirPedidosSinServir = false,
        })).StatusCode.Should().Be(HttpStatusCode.OK);
        var sinPedidos = (await c.GetFromJsonAsync<RiesgoResp>($"/clientes/{id}/riesgo"))!;
        sinPedidos.IncluyeServidoSinFacturar.Should().BeFalse();
        sinPedidos.PedidoSinServir.Should().Be(363m);
        sinPedidos.Riesgo.Should().Be(121m + 242m + 50m);
    }

    [Fact]
    public async Task La_lista_de_riesgos_pone_primero_a_quien_supera_su_limite()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var holgado = await ClienteAsync(c, "Holgado SL", 10000m);
        var superado = await ClienteAsync(c, "Superado SL", 100m);
        await ClienteAsync(c, "Sin nada SL", null);
        (await FacturaAsync(c, holgado, 100m)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await FacturaAsync(c, superado, 200m)).StatusCode.Should().Be(HttpStatusCode.Created); // avisa pero emite

        var lista = (await c.GetFromJsonAsync<RiesgosResp>("/clientes/riesgos"))!;

        lista.Clientes.Select(x => x.Nombre).Should().Equal("Superado SL", "Holgado SL");
        lista.Clientes[0].Estado.Should().Be("Superado");
        lista.Superados.Should().Be(1);
        lista.TotalRiesgo.Should().Be(121m + 242m);
    }

    [Fact]
    public async Task Confirmar_un_pedido_que_supera_el_limite_se_bloquea_salvo_que_se_fuerce()
    {
        var (c, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/empresas/actual/control-riesgo", new { ControlRiesgo = "Bloqueo" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var id = await ClienteAsync(c, "Pedido Grande SL", 1000m);
        var pedido = await PedidoAsync(c, id, 1000m); // 1.210 con IVA

        var bloqueado = await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null);
        bloqueado.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoErrorAsync(bloqueado)).Should().Be("riesgo.superado");
        (await c.GetFromJsonAsync<PedidoResp>($"/pedidos-venta/{pedido.Id}"))!.Estado.Should().Be("Borrador");

        // Quien no tiene el permiso de forzar no puede, aunque lo pida.
        var vendedor = await ConRolAsync(c, empresaId, "Vendedor", "cliente.leer", "factura.leer", "factura.emitir");
        using (var pide = new HttpRequestMessage(HttpMethod.Post, $"/pedidos-venta/{pedido.Id}/confirmar"))
        {
            pide.Headers.Add("X-Forzar-Riesgo", "true");
            var r = await vendedor.SendAsync(pide);
            r.StatusCode.Should().Be(HttpStatusCode.Conflict);
        }

        // El propietario lo fuerza: se confirma con aviso.
        using var forzar = new HttpRequestMessage(HttpMethod.Post, $"/pedidos-venta/{pedido.Id}/confirmar");
        forzar.Headers.Add("X-Forzar-Riesgo", "true");
        var forzado = await c.SendAsync(forzar);
        forzado.StatusCode.Should().Be(HttpStatusCode.OK, await forzado.Content.ReadAsStringAsync());
        var confirmado = (await forzado.Content.ReadFromJsonAsync<PedidoResp>())!;
        confirmado.Estado.Should().Be("Confirmado");
        confirmado.AvisoRiesgo.Should().Contain("forzar");
    }

    [Fact]
    public async Task Facturar_un_pedido_no_cuenta_su_importe_dos_veces()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/empresas/actual/control-riesgo", new { ControlRiesgo = "Bloqueo" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var id = await ClienteAsync(c, "Factura Pedido SL", 1300m);
        var pedido = await PedidoAsync(c, id, 1000m); // 1.210 con IVA

        var confirmar = await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null);
        confirmar.StatusCode.Should().Be(HttpStatusCode.OK);
        (await confirmar.Content.ReadFromJsonAsync<PedidoResp>())!.AvisoRiesgo.Should().BeNull();

        // Riesgo: 1.210 del pedido. Al facturarlo, el pedido sale del riesgo y entra la factura: 1.210 ≤ 1.300.
        var facturar = await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { });
        facturar.StatusCode.Should().Be(HttpStatusCode.Created, await facturar.Content.ReadAsStringAsync());

        var r = (await c.GetFromJsonAsync<RiesgoResp>($"/clientes/{id}/riesgo"))!;
        r.PorVencer.Should().Be(1210m);
        r.PedidoSinServir.Should().Be(0m);
        r.Riesgo.Should().Be(1210m);

        // Otro pedido de 100 ya no cabe: 1.210 + 121 > 1.300.
        var otro = await PedidoAsync(c, id, 100m);
        (await c.PostAsync($"/pedidos-venta/{otro.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Al_importar_clientes_se_lee_el_limite_de_riesgo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var csv = "nombre;límite de riesgo\nImportado Uno SL;2500\nImportado Dos SL;";

        var r = await c.PostAsJsonAsync("/clientes/importar", new { Contenido = csv, Previsualizar = false });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());

        var lista = (await c.GetFromJsonAsync<RiesgosResp>("/clientes/riesgos"))!;
        var uno = lista.Clientes.Should().ContainSingle().Which;
        uno.Nombre.Should().Be("Importado Uno SL");
        uno.Limite.Should().Be(2500m);
        var credito = (await c.GetFromJsonAsync<CreditoResp>($"/clientes/{uno.ClienteId}/credito"))!;
        credito.Historial.Should().ContainSingle().Which.Motivo.Should().Be("Importación de clientes");
    }
}
