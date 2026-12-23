using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Bloqueos y avisos de tercero (Inc TER1 y T6b). Un bloqueo vigente veta, en la empresa activa, los
/// documentos del proceso que cubre (ventas, compras, una operación concreta, cobros por remesa, pagos o
/// todo) hasta que se levanta; un aviso deja operar y llega a la interfaz en la cabecera X-Avisos. Quedan
/// con su histórico (quién los puso y quién los levantó) y se pueden listar los vigentes para marcar las listas.
/// </summary>
public sealed class BloqueoTerceroTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;
    public BloqueoTerceroTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record TerceroResp(Guid Id, Guid? SujetoId);
    private sealed record ProblemaResp(string? Title, string? Codigo);
    private sealed record BloqueoResp(Guid Id, Guid SujetoId, string Proceso, string Motivo, DateOnly? FechaInicio, DateOnly? FechaFin, bool Activo,
        string Nivel, bool Vigente, string Ambito, string? CreadoPor, DateTimeOffset? CreadoEn, DateTimeOffset? LevantadoEn, string? LevantadoPor);
    private sealed record LineaPedidoResp(Guid Id);
    private sealed record PedidoResp(Guid Id, List<LineaPedidoResp> Lineas);
    private sealed record VencimientoResp(Guid DocumentoId, bool Domiciliable, string? Motivo);
    private sealed record RecurrentesResp(int Emitidas, List<string>? Omitidas);
    private sealed record PermisoResp(string Codigo, string Nombre, string Grupo);
    private sealed record RolResp(string Codigo);
    private sealed record TokenResp(string Token);

    private static readonly object[] UnaLineaVenta = [new { Descripcion = "Servicio", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IVA21" }];

    private static DateOnly Hoy => Ayudas.Hoy;

    private static async Task<TerceroResp> ClienteAsync(HttpClient c, string nombre = "Cliente Bloqueo SL")
    {
        var id = (await (await c.PostAsJsonAsync("/clientes", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif() })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        return (await c.GetFromJsonAsync<TerceroResp>($"/clientes/{id}"))!;
    }

    private static async Task<TerceroResp> ProveedorAsync(HttpClient c, string nombre = "Proveedor Bloqueo SL", string? iban = null)
    {
        var id = (await (await c.PostAsJsonAsync("/proveedores", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Iban = iban })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        return (await c.GetFromJsonAsync<TerceroResp>($"/proveedores/{id}"))!;
    }

    private static async Task<BloqueoResp> BloquearAsync(HttpClient c, Guid? sujetoId, string proceso, string motivo, string? nivel = null,
        DateOnly? inicio = null, DateOnly? fin = null)
    {
        var resp = await c.PostAsJsonAsync($"/sujetos/{sujetoId}/bloqueos", new { Proceso = proceso, Motivo = motivo, Nivel = nivel, FechaInicio = inicio, FechaFin = fin });
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        return (await resp.Content.ReadFromJsonAsync<BloqueoResp>())!;
    }

    private static async Task<ProblemaResp> ConflictoAsync(HttpResponseMessage resp)
    {
        resp.StatusCode.Should().Be(HttpStatusCode.Conflict);
        return (await resp.Content.ReadFromJsonAsync<ProblemaResp>())!;
    }

    private static List<string> Avisos(HttpResponseMessage resp) =>
        resp.Headers.TryGetValues("X-Avisos", out var valores)
            ? JsonSerializer.Deserialize<List<string>>(Uri.UnescapeDataString(valores.Single()))!
            : [];

    private static Task<HttpResponseMessage> PedidoVentaAsync(HttpClient c, Guid clienteId) =>
        c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = clienteId, Lineas = UnaLineaVenta });

    private static Task<HttpResponseMessage> FacturaAsync(HttpClient c, Guid clienteId) =>
        c.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = UnaLineaVenta });

    private static Task<HttpResponseMessage> PedidoCompraAsync(HttpClient c, Guid proveedorId) =>
        c.PostAsJsonAsync("/compras/pedidos", new { ProveedorId = proveedorId, Lineas = new[] { new { Descripcion = "Material", Cantidad = 1m, PrecioUnitario = 100m } } });

    private static Task<HttpResponseMessage> GastoAsync(HttpClient c, Guid proveedorId) =>
        c.PostAsJsonAsync("/gastos", new { Concepto = "Material", ProveedorId = proveedorId, BaseImponible = 100m, CodigoIva = "IVA21" });

    [Fact]
    public async Task Cliente_bloqueado_para_ventas_no_admite_pedido_hasta_levantar_el_bloqueo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c, "Talleres Ebro SA");
        var bloqueo = await BloquearAsync(c, cliente.SujetoId, "Ventas", "Impago reiterado");
        bloqueo.Activo.Should().BeTrue();
        bloqueo.Nivel.Should().Be("Bloqueo");

        var problema = await ConflictoAsync(await PedidoVentaAsync(c, cliente.Id));
        problema.Codigo.Should().Be("cliente.bloqueado");
        problema.Title.Should().Be("El cliente Talleres Ebro SA está bloqueado para ventas: Impago reiterado.");

        (await c.DeleteAsync($"/sujetos/bloqueos/{bloqueo.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PedidoVentaAsync(c, cliente.Id)).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Proveedor_bloqueado_para_compras_no_admite_pedido()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c);
        await BloquearAsync(c, proveedor.SujetoId, "Compras", "Proveedor vetado");

        (await ConflictoAsync(await PedidoCompraAsync(c, proveedor.Id))).Codigo.Should().Be("proveedor.bloqueado");
    }

    [Fact]
    public async Task Bloqueo_de_ventas_no_afecta_a_las_compras_del_mismo_sujeto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c, "Tercero Mixto SL");
        await BloquearAsync(c, proveedor.SujetoId, "Ventas", "Solo ventas");

        (await PedidoCompraAsync(c, proveedor.Id)).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Bloqueo_de_ventas_veta_presupuesto_factura_ticket_y_recurrente()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        await BloquearAsync(c, cliente.SujetoId, "Ventas", "Impago");

        (await ConflictoAsync(await c.PostAsJsonAsync("/presupuestos", new { ClienteId = cliente.Id, DiasValidez = 30, Lineas = UnaLineaVenta }))).Codigo.Should().Be("cliente.bloqueado");
        (await ConflictoAsync(await FacturaAsync(c, cliente.Id))).Codigo.Should().Be("cliente.bloqueado");
        (await ConflictoAsync(await c.PostAsJsonAsync("/tickets", new { ClienteId = cliente.Id, Lineas = UnaLineaVenta }))).Codigo.Should().Be("cliente.bloqueado");
        (await ConflictoAsync(await c.PostAsJsonAsync("/facturas-recurrentes", new
        {
            Nombre = "Cuota", ClienteId = cliente.Id, Periodicidad = "Mensual", PrimeraEmision = "2026-01-01", Lineas = UnaLineaVenta,
        }))).Codigo.Should().Be("cliente.bloqueado");

        // Un ticket de contado (sin cliente) no se ve afectado.
        (await c.PostAsJsonAsync("/tickets", new { Lineas = UnaLineaVenta })).IsSuccessStatusCode.Should().BeTrue();
    }

    [Fact]
    public async Task Un_bloqueo_de_una_operacion_concreta_solo_veta_esa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c, "Ferretería Sol SL");
        await BloquearAsync(c, cliente.SujetoId, "FacturasVenta", "Pendiente de alta en su portal de proveedores");

        (await PedidoVentaAsync(c, cliente.Id)).StatusCode.Should().Be(HttpStatusCode.Created);
        (await ConflictoAsync(await FacturaAsync(c, cliente.Id))).Title.Should()
            .Be("El cliente Ferretería Sol SL está bloqueado para facturas de venta: Pendiente de alta en su portal de proveedores.");
    }

    [Fact]
    public async Task Bloqueo_de_albaranes_impide_servir_un_pedido_ya_hecho()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var pedido = (await (await PedidoVentaAsync(c, cliente.Id)).Content.ReadFromJsonAsync<PedidoResp>())!;
        (await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var bloqueo = await BloquearAsync(c, cliente.SujetoId, "AlbaranesVenta", "Mercancía retenida por calidad");

        var entrega = new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 1m } } };
        (await ConflictoAsync(await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", entrega))).Title.Should().Contain("albaranes de venta");

        // El pedido no ha cambiado: levantado el bloqueo se sirve entero.
        await c.DeleteAsync($"/sujetos/bloqueos/{bloqueo.Id}");
        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", entrega)).IsSuccessStatusCode.Should().BeTrue();
    }

    [Fact]
    public async Task Un_aviso_deja_operar_y_llega_en_la_cabecera_X_Avisos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c, "Hostal Ribera SL");

        var sinAviso = await PedidoVentaAsync(c, cliente.Id);
        sinAviso.Headers.Contains("X-Avisos").Should().BeFalse();

        await BloquearAsync(c, cliente.SujetoId, "Ventas", "Confirmar precios con Dirección antes de servir", nivel: "Aviso");
        var conAviso = await PedidoVentaAsync(c, cliente.Id);

        conAviso.StatusCode.Should().Be(HttpStatusCode.Created);
        Avisos(conAviso).Should().ContainSingle()
            .Which.Should().Be("El cliente Hostal Ribera SL tiene un aviso en ventas: Confirmar precios con Dirección antes de servir.");

        // Un error no lleva avisos: solo cuenta lo que se ha hecho.
        var fallida = await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente.Id, Lineas = Array.Empty<object>() });
        fallida.IsSuccessStatusCode.Should().BeFalse();
        fallida.Headers.Contains("X-Avisos").Should().BeFalse();
    }

    [Fact]
    public async Task Compras_recepcion_factura_y_pago_se_bloquean_por_separado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await c.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = "ES9121000418450200051332", IdentificadorAcreedor = "ES97000B12345678" });
        var proveedor = await ProveedorAsync(c, "Suministros Ebro SL", iban: "ES7620770024003102575766");

        // Recepción: el pedido ya existe y la mercancía no se admite.
        var pedido = (await (await PedidoCompraAsync(c, proveedor.Id)).Content.ReadFromJsonAsync<PedidoResp>())!;
        (await c.PostAsync($"/compras/pedidos/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var recepciones = await BloquearAsync(c, proveedor.SujetoId, "RecepcionesCompra", "Homologación caducada");
        var recibir = new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 1m } } };
        (await ConflictoAsync(await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", recibir))).Codigo.Should().Be("proveedor.bloqueado");
        (await GastoAsync(c, proveedor.Id)).IsSuccessStatusCode.Should().BeTrue("bloquear recepciones no impide registrar facturas");
        await c.DeleteAsync($"/sujetos/bloqueos/{recepciones.Id}");

        // Facturas de compra: ni gasto directo ni el que factura el pedido.
        var facturas = await BloquearAsync(c, proveedor.SujetoId, "FacturasCompra", "Facturas con NIF erróneo");
        (await ConflictoAsync(await GastoAsync(c, proveedor.Id))).Title.Should().Contain("facturas de compra");
        (await ConflictoAsync(await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { }))).Codigo.Should().Be("proveedor.bloqueado");
        await c.DeleteAsync($"/sujetos/bloqueos/{facturas.Id}");

        // Pagos: ni pago manual ni remesa de transferencias.
        var gastoId = (await (await GastoAsync(c, proveedor.Id)).Content.ReadFromJsonAsync<IdResp>())!.Id;
        await BloquearAsync(c, proveedor.SujetoId, "Pagos", "Embargo de la AEAT");
        (await ConflictoAsync(await c.PostAsJsonAsync("/pagos", new { GastoId = gastoId, Importe = 10m }))).Title.Should().Contain("bloqueado para pagos: Embargo de la AEAT.");
        var remesa = await c.PostAsJsonAsync("/tesoreria/transferencias", new { GastoIds = new[] { gastoId } });
        remesa.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await remesa.Content.ReadFromJsonAsync<ProblemaResp>())!.Title.Should().Contain("bloqueado para pagos");
        (await GastoAsync(c, proveedor.Id)).IsSuccessStatusCode.Should().BeTrue("bloquear pagos no impide registrar facturas");
    }

    [Fact]
    public async Task Cliente_bloqueado_para_cobros_no_entra_en_la_remesa_pero_se_le_sigue_facturando()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await c.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = "ES9121000418450200051332", IdentificadorAcreedor = "ES97000B12345678" });
        var cliente = await ClienteAsync(c, "Bodegas Norte SA");
        var factura = (await (await FacturaAsync(c, cliente.Id)).Content.ReadFromJsonAsync<IdResp>())!.Id;
        await BloquearAsync(c, cliente.SujetoId, "Cobros", "Concurso de acreedores");

        var vencimientos = (await c.GetFromJsonAsync<List<VencimientoResp>>("/tesoreria/remesas/vencimientos"))!;
        var suyo = vencimientos.Should().ContainSingle(v => v.DocumentoId == factura).Subject;
        suyo.Domiciliable.Should().BeFalse();
        suyo.Motivo.Should().Be("El cliente Bodegas Norte SA está bloqueado para cobros por remesa: Concurso de acreedores.");

        var remesa = await c.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = new[] { factura } });
        remesa.IsSuccessStatusCode.Should().BeFalse();
        (await remesa.Content.ReadFromJsonAsync<ProblemaResp>())!.Title.Should().Contain("bloqueado para cobros por remesa");

        (await FacturaAsync(c, cliente.Id)).IsSuccessStatusCode.Should().BeTrue("bloquear cobros no impide facturar");
    }

    [Fact]
    public async Task Las_recurrentes_de_un_cliente_bloqueado_se_omiten_con_su_motivo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        (await c.PostAsJsonAsync("/facturas-recurrentes", new
        {
            Nombre = "Cuota mantenimiento", ClienteId = cliente.Id, Periodicidad = "Mensual", PrimeraEmision = "2026-01-01", Lineas = UnaLineaVenta,
        })).StatusCode.Should().Be(HttpStatusCode.Created);
        (await c.PostAsJsonAsync("/facturas-recurrentes", new
        {
            Nombre = "Cuota del otro", ClienteId = (await ClienteAsync(c, "Otro SL")).Id, Periodicidad = "Mensual", PrimeraEmision = "2026-01-02", Lineas = UnaLineaVenta,
        })).StatusCode.Should().Be(HttpStatusCode.Created);
        await BloquearAsync(c, cliente.SujetoId, "FacturasVenta", "Contrato suspendido");

        var resultado = (await (await c.PostAsync(new Uri("/facturas-recurrentes/procesar", UriKind.Relative), null)).Content.ReadFromJsonAsync<RecurrentesResp>())!;

        resultado.Emitidas.Should().Be(1, "la del otro cliente sí se emite");
        resultado.Omitidas.Should().ContainSingle().Which.Should().StartWith("Cuota mantenimiento: ").And.Contain("Contrato suspendido");
    }

    [Fact]
    public async Task Historico_cambios_y_vigentes()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var otro = await ClienteAsync(c, "Otro Cliente SL");

        var futuro = await BloquearAsync(c, cliente.SujetoId, "Cobros", "Moratoria pactada", nivel: "Aviso", inicio: Hoy.AddDays(10));
        futuro.Vigente.Should().BeFalse();
        futuro.Ambito.Should().Be("Venta");
        futuro.CreadoPor.Should().NotBeNullOrWhiteSpace();
        var actual = await BloquearAsync(c, otro.SujetoId, "Todo", "Fallecimiento del titular");

        var vigentes = (await c.GetFromJsonAsync<List<BloqueoResp>>("/sujetos/bloqueos/vigentes"))!;
        vigentes.Select(b => b.Id).Should().BeEquivalentTo([actual.Id]);

        // Se cambia el aviso para que empiece hoy y pase a bloqueo de pagos: ya es vigente.
        var cambio = await c.PutAsJsonAsync($"/sujetos/bloqueos/{futuro.Id}", new { Proceso = "Pagos", Nivel = "Bloqueo", Motivo = "Moratoria", FechaInicio = Hoy });
        cambio.StatusCode.Should().Be(HttpStatusCode.OK);
        var cambiado = (await cambio.Content.ReadFromJsonAsync<BloqueoResp>())!;
        (cambiado.Proceso, cambiado.Nivel, cambiado.Vigente, cambiado.Ambito).Should().Be(("Pagos", "Bloqueo", true, "Compra"));

        // Levantado: queda en el histórico con quién y cuándo, y no se puede cambiar.
        var levantado = (await (await c.DeleteAsync($"/sujetos/bloqueos/{futuro.Id}")).Content.ReadFromJsonAsync<BloqueoResp>())!;
        levantado.Activo.Should().BeFalse();
        levantado.LevantadoEn.Should().NotBeNull();
        levantado.LevantadoPor.Should().NotBeNullOrWhiteSpace();
        (await c.DeleteAsync($"/sujetos/bloqueos/{futuro.Id}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await c.PutAsJsonAsync($"/sujetos/bloqueos/{futuro.Id}", new { Proceso = "Pagos", Motivo = "x" })).StatusCode.Should().Be(HttpStatusCode.Conflict);

        var historico = (await c.GetFromJsonAsync<List<BloqueoResp>>($"/sujetos/{cliente.SujetoId}/bloqueos"))!;
        historico.Should().ContainSingle().Which.Activo.Should().BeFalse();
        (await c.GetFromJsonAsync<List<BloqueoResp>>("/sujetos/bloqueos/vigentes"))!.Select(b => b.Id).Should().BeEquivalentTo([actual.Id]);
        (await c.DeleteAsync($"/sujetos/bloqueos/{Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Valida_motivo_fechas_y_proceso()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var ruta = $"/sujetos/{cliente.SujetoId}/bloqueos";

        (await c.PostAsJsonAsync(ruta, new { Proceso = "Ventas", Motivo = "  " })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.PostAsJsonAsync(ruta, new { Proceso = "Ventas", Motivo = "x", FechaInicio = "2026-05-01", FechaFin = "2026-04-01" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.PostAsJsonAsync(ruta, new { Proceso = 99, Motivo = "x" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.GetFromJsonAsync<List<BloqueoResp>>(ruta)).Should().BeEmpty();
    }

    [Fact]
    public async Task Bloquear_exige_su_permiso_y_consultar_no()
    {
        var (c, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var bloqueo = await BloquearAsync(c, cliente.SujetoId, "Ventas", "Impago");
        var gestor = await ConRolAsync(c, empresaId, "Gestión sin bloqueos", "cliente.leer", "cliente.gestionar");

        (await gestor.PostAsJsonAsync($"/sujetos/{cliente.SujetoId}/bloqueos", new { Proceso = "Ventas", Motivo = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await gestor.PutAsJsonAsync($"/sujetos/bloqueos/{bloqueo.Id}", new { Proceso = "Compras", Motivo = "x" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await gestor.DeleteAsync($"/sujetos/bloqueos/{bloqueo.Id}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await gestor.GetAsync($"/sujetos/{cliente.SujetoId}/bloqueos")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await gestor.GetAsync("/sujetos/bloqueos/vigentes")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await _fabrica.CreateClient().GetAsync("/sujetos/bloqueos/vigentes")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        var permisos = (await c.GetFromJsonAsync<List<PermisoResp>>("/permisos"))!;
        permisos.Should().Contain(p => p.Codigo == "tercero.bloquear" && p.Nombre == "Bloquear clientes y proveedores");
    }

    private async Task<HttpClient> ConRolAsync(HttpClient owner, Guid empresaId, string nombre, params string[] permisos)
    {
        var rol = await (await owner.PostAsJsonAsync("/roles", new { Nombre = nombre, Permisos = permisos })).Content.ReadFromJsonAsync<RolResp>();
        var email = Ayudas.EmailUnico();
        var cli = _fabrica.CreateClient();
        await cli.PostAsJsonAsync("/auth/registro", new { Email = email, Nombre = "U", Contrasena = "contrasena123" });
        await owner.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "U", Rol = rol!.Codigo });
        var login = await (await cli.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" })).Content.ReadFromJsonAsync<TokenResp>();
        cli.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        var sel = await (await cli.PostAsync(new Uri($"/empresas/{empresaId}/seleccionar", UriKind.Relative), null)).Content.ReadFromJsonAsync<TokenResp>();
        cli.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sel!.Token);
        return cli;
    }
}
