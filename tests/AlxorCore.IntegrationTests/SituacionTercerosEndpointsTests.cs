using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Ficha de situación de clientes y proveedores (T7e2a): GET /clientes/{id}/situacion y
/// /proveedores/{id}/situacion reúnen el riesgo o lo pendiente de pago, los pedidos abiertos, los albaranes
/// sin facturar (lo pendiente de cada línea va a los albaranes más recientes), los presupuestos abiertos, la
/// actividad y los bloqueos; /situacion/pdf lo imprime.
/// </summary>
public sealed class SituacionTercerosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;
    public SituacionTercerosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record TerceroResp(Guid Id, Guid? SujetoId);
    private sealed record LineaPedidoResp(Guid Id);
    private sealed record PedidoResp(Guid Id, string NumeroCompleto, List<LineaPedidoResp> Lineas);
    private sealed record ProblemaResp(string? Title, string? Codigo);

    private sealed record CabeceraResp(Guid Id, string? Codigo, string Nombre, string? Nif, string? Domicilio, string? Telefono, string? Email,
        string? FormaPago, string? Comercial, string? Zona, string? Tipo, bool Activo, decimal? Limite);
    private sealed record PedidoVentaPendienteResp(Guid PedidoId, string NumeroCompleto, string Estado, decimal ServidoSinFacturar, decimal SinServir);
    private sealed record FacturaRiesgoResp(Guid Id, string Numero, decimal Pendiente);
    private sealed record RiesgoResp(decimal? Limite, decimal Riesgo, decimal ServidoSinFacturar, decimal PedidoSinServir, string Estado,
        List<FacturaRiesgoResp> Facturas, List<PedidoVentaPendienteResp> Pedidos);
    private sealed record AlbaranVentaPendienteResp(Guid AlbaranId, string NumeroCompleto, Guid PedidoId, string PedidoNumero, decimal Base, decimal Importe);
    private sealed record PresupuestoAbiertoResp(Guid Id, string NumeroCompleto, decimal Total, bool Caducado);
    private sealed record BloqueoResp(string Proceso, string ProcesoNombre, string Nivel, string Motivo);
    private sealed record ActividadResp(int Ejercicio, decimal Base, int Documentos);
    private sealed record SituacionClienteResp(CabeceraResp Cliente, RiesgoResp Riesgo, List<AlbaranVentaPendienteResp> Albaranes, decimal TotalAlbaranes,
        List<PresupuestoAbiertoResp> Presupuestos, decimal TotalPresupuestos, ActividadResp? Actividad, List<BloqueoResp> Bloqueos);

    private sealed record VencimientoPagoResp(Guid GastoId, decimal Importe, decimal Pendiente);
    private sealed record PedidoCompraAbiertoResp(Guid PedidoId, string NumeroCompleto, string Estado, decimal Total,
        decimal RecibidoSinFacturar, decimal PendienteRecibir, decimal PendienteFacturar);
    private sealed record AlbaranCompraPendienteResp(Guid AlbaranId, string NumeroCompleto, Guid PedidoId, string? Referencia, decimal Base);
    private sealed record ComprasResp(decimal RecibidoSinFacturar, decimal PendienteRecibir, decimal PendienteFacturar,
        List<PedidoCompraAbiertoResp> Pedidos, List<AlbaranCompraPendienteResp> Albaranes);
    private sealed record SituacionProveedorResp(CabeceraResp Proveedor, bool EsAcreedor, decimal? Limite, decimal PendientePago, decimal Vencido,
        decimal PorVencer, decimal? Disponible, string Estado, List<VencimientoPagoResp> Vencimientos, ComprasResp Compras,
        ActividadResp? Actividad, List<BloqueoResp> Bloqueos);

    private sealed record AlbaranResp(Guid Id, string NumeroCompleto, string? Referencia);

    private static async Task<TerceroResp> ClienteAsync(HttpClient c, string nombre)
    {
        var id = (await (await c.PostAsJsonAsync("/clientes", new
        {
            Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Email = "compras@cliente.example",
            Calle = "Av. de Elvas 12", CodigoPostal = "06006", Poblacion = "Badajoz", Provincia = "Badajoz",
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        return (await c.GetFromJsonAsync<TerceroResp>($"/clientes/{id}"))!;
    }

    private static async Task<PedidoResp> PedidoVentaConfirmadoAsync(HttpClient c, Guid clienteId, decimal cantidad, decimal precio)
    {
        var pedido = (await (await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Descripcion = "Caja de fruta", Cantidad = cantidad, PrecioUnitario = precio, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        })).Content.ReadFromJsonAsync<PedidoResp>())!;
        (await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        return pedido;
    }

    private static async Task EntregarAsync(HttpClient c, PedidoResp pedido, decimal cantidad, string referencia) =>
        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = cantidad } },
            Referencia = referencia,
        })).StatusCode.Should().Be(HttpStatusCode.OK);

    [Fact]
    public async Task La_situacion_del_cliente_reune_riesgo_pedidos_albaranes_sin_facturar_presupuestos_y_bloqueos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c, "Frutas Situación SL");
        (await c.PutAsJsonAsync($"/clientes/{cliente.Id}/limite-riesgo", new { Limite = 1000m, Motivo = "Alta" })).StatusCode.Should().Be(HttpStatusCode.OK);

        // Pedido de 10 a 100 €: primer albarán de 4 (se factura), segundo de 3 (queda sin facturar), 3 sin servir.
        var pedido = await PedidoVentaConfirmadoAsync(c, cliente.Id, 10m, 100m);
        await EntregarAsync(c, pedido, 4m, "PRIMERA");
        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { })).StatusCode.Should().Be(HttpStatusCode.Created);
        await EntregarAsync(c, pedido, 3m, "SEGUNDA");

        (await c.PostAsJsonAsync("/presupuestos", new
        {
            ClienteId = cliente.Id, DiasValidez = 30,
            Lineas = new[] { new { Descripcion = "Oferta campaña", Cantidad = 2m, PrecioUnitario = 50m, CodigoIva = "IVA21" } },
        })).StatusCode.Should().Be(HttpStatusCode.Created);
        (await c.PostAsJsonAsync($"/sujetos/{cliente.SujetoId}/bloqueos", new { Proceso = "Ventas", Motivo = "Revisar condiciones", Nivel = "Aviso" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var s = (await c.GetFromJsonAsync<SituacionClienteResp>($"/clientes/{cliente.Id}/situacion"))!;

        s.Cliente.Nombre.Should().Be("Frutas Situación SL");
        s.Cliente.Domicilio.Should().Be("Av. de Elvas 12, 06006 Badajoz");
        s.Cliente.Email.Should().Be("compras@cliente.example");
        s.Cliente.Limite.Should().Be(1000m);
        s.Cliente.Activo.Should().BeTrue();

        // Factura de 4 × 100 + IVA pendiente; del pedido, 3 servidas sin facturar y 3 sin servir, con IVA.
        s.Riesgo.Facturas.Should().ContainSingle().Which.Pendiente.Should().Be(484m);
        var p = s.Riesgo.Pedidos.Should().ContainSingle().Subject;
        p.PedidoId.Should().Be(pedido.Id);
        p.Estado.Should().Be("Servido");
        p.ServidoSinFacturar.Should().Be(363m);
        p.SinServir.Should().Be(363m);
        s.Riesgo.Riesgo.Should().Be(1210m);
        s.Riesgo.Estado.Should().Be("Superado");

        // Solo el segundo albarán queda pendiente: lo facturado se atribuye al primero.
        var albaran = s.Albaranes.Should().ContainSingle().Subject;
        albaran.PedidoId.Should().Be(pedido.Id);
        albaran.Base.Should().Be(300m);
        albaran.Importe.Should().Be(363m);
        s.TotalAlbaranes.Should().Be(363m);
        var albaranes = (await c.GetFromJsonAsync<List<AlbaranResp>>($"/pedidos-venta/{pedido.Id}/albaranes"))!;
        albaranes.Single(a => a.Id == albaran.AlbaranId).Referencia.Should().Be("SEGUNDA");

        var presupuesto = s.Presupuestos.Should().ContainSingle().Subject;
        presupuesto.Total.Should().Be(121m);
        presupuesto.Caducado.Should().BeFalse();
        s.TotalPresupuestos.Should().Be(121m);

        s.Actividad.Should().NotBeNull();
        s.Actividad!.Base.Should().Be(400m);

        var bloqueo = s.Bloqueos.Should().ContainSingle().Subject;
        bloqueo.Nivel.Should().Be("Aviso");
        bloqueo.ProcesoNombre.Should().Be("ventas");
        bloqueo.Motivo.Should().Be("Revisar condiciones");
    }

    [Fact]
    public async Task Los_albaranes_entregados_quedan_pendientes_hasta_facturar_el_pedido()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c, "Reparto Completo SL");
        var pedido = await PedidoVentaConfirmadoAsync(c, cliente.Id, 5m, 20m);
        await EntregarAsync(c, pedido, 2m, "A1");
        await EntregarAsync(c, pedido, 3m, "A2");

        var antes = (await c.GetFromJsonAsync<SituacionClienteResp>($"/clientes/{cliente.Id}/situacion"))!;
        antes.Albaranes.Should().HaveCount(2);
        antes.Albaranes.Sum(a => a.Base).Should().Be(100m);
        antes.Riesgo.Pedidos.Single().SinServir.Should().Be(0m);

        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { })).StatusCode.Should().Be(HttpStatusCode.Created);

        var despues = (await c.GetFromJsonAsync<SituacionClienteResp>($"/clientes/{cliente.Id}/situacion"))!;
        despues.Albaranes.Should().BeEmpty();
        despues.Riesgo.Pedidos.Should().BeEmpty();
        despues.Riesgo.Facturas.Should().ContainSingle().Which.Pendiente.Should().Be(121m);
    }

    [Fact]
    public async Task La_situacion_del_proveedor_reune_pendiente_de_pago_pedidos_y_albaranes_recibidos_sin_facturar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var provId = (await (await c.PostAsJsonAsync("/proveedores", new
        {
            Nombre = "Envases Situación SL", NifFiscal = Ayudas.GenerarNif(), LimiteRiesgo = 500m,
            Calle = "Pol. El Nevero, parcela 3", CodigoPostal = "06006", Poblacion = "Badajoz", Provincia = "Badajoz",
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var prov = (await c.GetFromJsonAsync<TerceroResp>($"/proveedores/{provId}"))!;

        var pedido = (await (await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = provId,
            Lineas = new[] { new { Descripcion = "Envase de cartón", Cantidad = 10m, PrecioUnitario = 100m } },
        })).Content.ReadFromJsonAsync<PedidoResp>())!;
        (await c.PostAsync($"/compras/pedidos/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 6m } }, Referencia = "ALB-1",
        })).StatusCode.Should().Be(HttpStatusCode.Created);
        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { CodigoIva = "IVA21", PorcentajeIrpf = 0m }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 2m } }, Referencia = "ALB-2",
        })).StatusCode.Should().Be(HttpStatusCode.Created);
        (await c.PostAsJsonAsync($"/sujetos/{prov.SujetoId}/bloqueos", new { Proceso = "Pagos", Motivo = "Embargo pendiente" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        var s = (await c.GetFromJsonAsync<SituacionProveedorResp>($"/proveedores/{provId}/situacion"))!;

        s.Proveedor.Nombre.Should().Be("Envases Situación SL");
        s.Proveedor.Domicilio.Should().Be("Pol. El Nevero, parcela 3, 06006 Badajoz");
        s.EsAcreedor.Should().BeFalse();
        s.Limite.Should().Be(500m);

        // Factura de 6 × 100 + IVA pendiente de pago, por encima del límite.
        s.PendientePago.Should().Be(726m);
        (s.Vencido + s.PorVencer).Should().Be(726m);
        s.Vencimientos.Sum(v => v.Pendiente).Should().Be(726m);
        s.Disponible.Should().Be(-226m);
        s.Estado.Should().Be("Superado");

        var abierto = s.Compras.Pedidos.Should().ContainSingle().Subject;
        abierto.PedidoId.Should().Be(pedido.Id);
        abierto.Estado.Should().Be("En curso");
        abierto.Total.Should().Be(1000m);
        abierto.RecibidoSinFacturar.Should().Be(200m);
        abierto.PendienteRecibir.Should().Be(200m);
        abierto.PendienteFacturar.Should().Be(400m);

        var albaran = s.Compras.Albaranes.Should().ContainSingle().Subject;
        albaran.Referencia.Should().Be("ALB-2");
        albaran.Base.Should().Be(200m);
        s.Compras.RecibidoSinFacturar.Should().Be(200m);

        s.Actividad!.Base.Should().Be(600m);
        var bloqueo = s.Bloqueos.Should().ContainSingle().Subject;
        bloqueo.Nivel.Should().Be("Bloqueo");
        bloqueo.ProcesoNombre.Should().Be("pagos");
    }

    [Fact]
    public async Task El_impreso_de_situacion_es_un_pdf_con_el_nombre_del_tercero()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c, "Impreso Situación SL");
        var pedido = await PedidoVentaConfirmadoAsync(c, cliente.Id, 2m, 10m);
        await EntregarAsync(c, pedido, 1m, "IMP");

        var resp = await c.GetAsync($"/clientes/{cliente.Id}/situacion/pdf");
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        resp.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        resp.Content.Headers.ContentDisposition!.FileNameStar.Should().StartWith("situacion-cliente-");
        var bytes = await resp.Content.ReadAsByteArrayAsync();
        System.Text.Encoding.ASCII.GetString(bytes, 0, 5).Should().Be("%PDF-");

        var provId = (await (await c.PostAsJsonAsync("/proveedores", new { Nombre = "Acreedor Impreso SL", EsAcreedor = true }))
            .Content.ReadFromJsonAsync<IdResp>())!.Id;
        var prov = await c.GetAsync($"/proveedores/{provId}/situacion/pdf");
        prov.StatusCode.Should().Be(HttpStatusCode.OK);
        prov.Content.Headers.ContentDisposition!.FileNameStar.Should().StartWith("situacion-acreedor-");
    }

    [Fact]
    public async Task Un_tercero_que_no_existe_responde_404()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var cliente = await c.GetAsync($"/clientes/{Guid.NewGuid()}/situacion");
        cliente.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await cliente.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be("cliente.no_encontrado");

        var proveedor = await c.GetAsync($"/proveedores/{Guid.NewGuid()}/situacion/pdf");
        proveedor.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await proveedor.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be("proveedor.no_encontrado");
    }
}
