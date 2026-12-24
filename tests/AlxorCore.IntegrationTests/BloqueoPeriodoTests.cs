using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración del <b>bloqueo de periodo</b> por documento y su enforcement al facturar.</summary>
public sealed class BloqueoPeriodoTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public BloqueoPeriodoTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record FacturaResp(Guid Id);

    private sealed record BloqueoResp(string Tipo, DateOnly? Fecha);

    private static object LineaCien => new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA21" };

    [Fact]
    public async Task Listar_devuelve_los_tipos_bloqueables_sin_fecha_por_defecto()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var lista = await cli.GetFromJsonAsync<List<BloqueoResp>>("/parametros/bloqueos");
        lista!.Select(b => b.Tipo).Should().Contain(new[] { "Factura", "AlbaranVenta", "AlbaranCompra", "Rectificativa" });
        lista.Should().OnlyContain(b => b.Fecha == null);
    }

    [Fact]
    public async Task Una_factura_dentro_del_periodo_bloqueado_se_rechaza_y_fuera_se_permite()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente blq", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var put = await cli.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "Factura", Fecha = "2025-06-30" } });
        put.StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Dentro del periodo cerrado (fecha <= 30/06/2025): rechazada.
        var dentro = await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, FechaEmision = "2025-06-15", Lineas = new[] { LineaCien } });
        dentro.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Fuera del periodo: permitida.
        var fuera = await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, FechaEmision = "2025-07-01", Lineas = new[] { LineaCien } });
        fuera.IsSuccessStatusCode.Should().BeTrue();
        (await fuera.Content.ReadFromJsonAsync<FacturaResp>())!.Id.Should().NotBeEmpty();
    }

    [Fact]
    public async Task Eliminar_el_bloqueo_con_fecha_nula_vuelve_a_permitir_la_fecha()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente blq2", NifFiscal = "B12345609" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        await cli.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "Factura", Fecha = "2025-06-30" } });
        (await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, FechaEmision = "2025-06-15", Lineas = new[] { LineaCien } }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);

        // Fecha nula elimina el bloqueo.
        var limpiar = await cli.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "Factura", Fecha = (string?)null } });
        limpiar.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var lista = await cli.GetFromJsonAsync<List<BloqueoResp>>("/parametros/bloqueos");
        lista!.Single(b => b.Tipo == "Factura").Fecha.Should().BeNull();

        var ok = await cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, FechaEmision = "2025-06-15", Lineas = new[] { LineaCien } });
        ok.IsSuccessStatusCode.Should().BeTrue();
    }

    [Fact]
    public async Task Tipo_no_bloqueable_devuelve_400()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var resp = await cli.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "Presupuesto", Fecha = "2025-06-30" } });
        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Tipo_desconocido_devuelve_400()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var resp = await cli.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "Marciano", Fecha = "2025-06-30" } });
        resp.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static readonly DateOnly Ayer = Ayudas.Hoy.AddDays(-1);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp)
    {
        resp.IsSuccessStatusCode.Should().BeTrue("{0}", await resp.Content.ReadAsStringAsync());
        return resp.StatusCode == HttpStatusCode.NoContent ? default : await resp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<(string Codigo, string Mensaje, HttpStatusCode Estado)> RechazoAsync(HttpResponseMessage resp)
    {
        resp.IsSuccessStatusCode.Should().BeFalse();
        var error = await resp.Content.ReadFromJsonAsync<JsonElement>();
        return (error.GetProperty("codigo").GetString()!, error.GetProperty("title").GetString()!, resp.StatusCode);
    }

    private static async Task CerrarAsync(HttpClient c, string tipo, DateOnly? hasta) => await JsonAsync(await c.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = tipo, Fecha = hasta } }));

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object cuerpo) => (await JsonAsync(await c.PostAsJsonAsync(ruta, cuerpo))).GetProperty("id").GetGuid();

    private static Task<Guid> ClienteAsync(HttpClient c) => CrearAsync(c, "/clientes", new { Nombre = "Bar La Plaza SL", NifFiscal = Ayudas.GenerarNif(), Calle = "Mayor 1", CodigoPostal = "30001", Poblacion = "Murcia" });

    private static Task<Guid> ArticuloAsync(HttpClient c) =>
        CrearAsync(c, "/productos", new { Nombre = "Aceite", PrecioUnitario = 10m, Tipo = "Bien", CodigoIva = "IVA21", ControlarStock = true, StockInicial = 100m });

    [Fact]
    public async Task Dice_quien_cerro_y_quien_volvio_a_abrir()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        async Task<JsonElement> SuyoAsync() => (await c.GetFromJsonAsync<List<JsonElement>>("/parametros/bloqueos"))!.Single(b => b.GetProperty("tipo").GetString() == "AlbaranVenta");
        (await SuyoAsync()).GetProperty("nombre").GetString().Should().Be("Albaranes de venta");

        await CerrarAsync(c, "AlbaranVenta", Ayer);
        var cerrado = await SuyoAsync();
        cerrado.GetProperty("cambiadoPor").GetString().Should().NotBeNullOrEmpty();
        await CerrarAsync(c, "AlbaranVenta", null);
        var abierto = await SuyoAsync();
        (abierto.GetProperty("fecha").ValueKind, abierto.GetProperty("cambiadoPor").GetString()).Should().Be((JsonValueKind.Null, cerrado.GetProperty("cambiadoPor").GetString()));
        abierto.GetProperty("cambiadoEn").GetDateTimeOffset().Should().BeAfter(cerrado.GetProperty("cambiadoEn").GetDateTimeOffset());

        // Lo que no ha terminado no se cierra, y si uno no vale no se guarda ninguno.
        (await RechazoAsync(await c.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "Factura", Fecha = Ayer }, new { Tipo = "Ticket", Fecha = Ayudas.Hoy.AddDays(1) } })))
            .Codigo.Should().Be("bloqueo.fecha_futura");
        (await c.GetFromJsonAsync<List<BloqueoResp>>("/parametros/bloqueos"))!.Should().OnlyContain(b => b.Fecha == null);
    }

    [Fact]
    public async Task Lo_entregado_en_un_periodo_cerrado_no_cambia_pero_se_le_pone_precio_y_se_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, aceite) = (await ClienteAsync(c), await ArticuloAsync(c));
        object Entrega(DateOnly fecha) => new { ClienteId = cliente, Fecha = fecha, Lineas = new[] { new { ProductoId = aceite, Cantidad = 5m } } };
        var albaran = await JsonAsync(await c.PostAsJsonAsync("/albaranes-venta", Entrega(Ayer)));
        var ruta = $"/albaranes-venta/{albaran.GetProperty("id").GetGuid()}";
        var linea = albaran.GetProperty("lineas")[0].GetProperty("id").GetGuid();
        await CerrarAsync(c, "AlbaranVenta", Ayer);

        var nuevo = await RechazoAsync(await c.PostAsJsonAsync("/albaranes-venta", Entrega(Ayer)));
        (nuevo.Codigo, nuevo.Estado).Should().Be(("albaranventa.periodo_bloqueado", HttpStatusCode.BadRequest));
        nuevo.Mensaje.Should().Contain($"{Ayer:dd/MM/yyyy}").And.Contain("albaranes de venta");
        (await RechazoAsync(await c.PostAsJsonAsync("/albaranes-venta/entregas/propuesta", new { Fecha = Ayer }))).Codigo.Should().Be("albaranventa.periodo_bloqueado");
        await JsonAsync(await c.PostAsJsonAsync("/albaranes-venta", Entrega(Ayudas.Hoy)));

        // Ni la cantidad, ni el día, ni anularlo.
        var cantidad = await RechazoAsync(await c.PutAsJsonAsync(ruta, new { Lineas = new[] { new { Id = linea, ProductoId = aceite, Cantidad = 3m } } }));
        (cantidad.Codigo, cantidad.Estado).Should().Be(("albaranventa.periodo_bloqueado", HttpStatusCode.Conflict));
        (await RechazoAsync(await c.PutAsJsonAsync(ruta, new { Fecha = Ayudas.Hoy }))).Codigo.Should().Be("albaranventa.periodo_bloqueado");
        (await RechazoAsync(await c.PostAsJsonAsync($"{ruta}/anular", new { Motivo = "Error" }))).Mensaje.Should().EndWith("crea una devolución; si no se va a cobrar, ciérralo sin factura.");
        (await JsonAsync(await c.GetAsync(new Uri($"/productos/{aceite}", UriKind.Relative)))).GetProperty("stock").GetDecimal().Should().Be(90m);

        // El precio sí, y se factura con fecha de hoy.
        (await JsonAsync(await c.PutAsJsonAsync(ruta, new { Precios = new[] { new { LineaId = linea, PrecioUnitario = 12m } } }))).GetProperty("lineas")[0].GetProperty("precioUnitario").GetDecimal().Should().Be(12m);
        (await JsonAsync(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { albaran.GetProperty("id").GetGuid() } }))).GetProperty("baseImponible").GetDecimal().Should().Be(60m);
    }

    [Fact]
    public async Task Uno_de_despues_no_pasa_a_un_dia_cerrado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = await CrearAsync(c, "/albaranes-venta", new { ClienteId = await ClienteAsync(c), Lineas = new[] { new { ProductoId = await ArticuloAsync(c), Cantidad = 5m } } });
        await CerrarAsync(c, "AlbaranVenta", Ayer);
        (await RechazoAsync(await c.PutAsJsonAsync($"/albaranes-venta/{id}", new { Fecha = Ayer }))).Should().Match<(string Codigo, string Mensaje, HttpStatusCode Estado)>(r =>
            r.Codigo == "albaranventa.periodo_bloqueado" && r.Estado == HttpStatusCode.BadRequest);
        await JsonAsync(await c.PostAsJsonAsync($"/albaranes-venta/{id}/anular", new { Motivo = "Error" }));
    }

    [Fact]
    public async Task Lo_ya_declarado_no_se_anula_se_rectifica()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var factura = await CrearAsync(c, "/facturas", new { ClienteId = cliente, FechaEmision = Ayer, Lineas = new[] { LineaCien } });
        var ticket = await CrearAsync(c, "/tickets", new { FechaEmision = Ayer, Lineas = new[] { LineaCien } });
        await CerrarAsync(c, "Factura", Ayer);

        var no = await RechazoAsync(await c.PostAsJsonAsync($"/facturas/{factura}/anular", new { Motivo = "Error" }));
        (no.Codigo, no.Estado).Should().Be(("factura.periodo_bloqueado", HttpStatusCode.Conflict));
        no.Mensaje.Should().StartWith("La factura FA").And.EndWith("crea una rectificativa.");
        await JsonAsync(await c.PostAsJsonAsync("/facturas/rectificar", new { FacturaIds = new[] { factura }, Metodo = "Sustitucion", Causa = "ErrorImporte", Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 1m, PrecioUnitario = 90m, CodigoIva = "IVA21" } } }));

        // Cada documento tiene su cierre: el ticket sigue abierto hasta que se cierra el suyo.
        await CerrarAsync(c, "Ticket", Ayer);
        (await RechazoAsync(await c.PostAsJsonAsync($"/facturas/{ticket}/anular", new { Motivo = "Error" }))).Mensaje.Should().StartWith("El ticket T");
        await CerrarAsync(c, "Ticket", null);
        await JsonAsync(await c.PostAsJsonAsync($"/facturas/{ticket}/anular", new { Motivo = "Error" }));
    }

    [Fact]
    public async Task La_mercancia_que_volvio_y_la_que_llego_del_proveedor_tambien_se_cierran()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, aceite) = (await ClienteAsync(c), await ArticuloAsync(c));
        var albaran = await JsonAsync(await c.PostAsJsonAsync("/albaranes-venta", new { ClienteId = cliente, Fecha = Ayer, Lineas = new[] { new { ProductoId = aceite, Cantidad = 5m } } }));
        var motivo = (await c.GetFromJsonAsync<List<JsonElement>>("/motivos-incidencia"))!.Single(m => m.GetProperty("codigo").GetString() == "NOQUIERE").GetProperty("id").GetGuid();
        var devolucion = await CrearAsync(c, "/devoluciones-venta", new
        {
            MotivoId = motivo, Fecha = Ayer, Recibida = true,
            Lineas = new[] { new { Cantidad = 2m, AlbaranId = albaran.GetProperty("id").GetGuid(), LineaAlbaranId = albaran.GetProperty("lineas")[0].GetProperty("id").GetGuid() } },
        });
        await CerrarAsync(c, "DevolucionVenta", Ayer);
        var no = await RechazoAsync(await c.PostAsJsonAsync($"/devoluciones-venta/{devolucion}/anular", new { Motivo = "Error" }));
        (no.Codigo, no.Estado).Should().Be(("devolucion.periodo_bloqueado", HttpStatusCode.Conflict));

        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Almazara del Sur SL", NifFiscal = Ayudas.GenerarNif() });
        var pedido = await JsonAsync(await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorId = proveedor, Lineas = new[] { new { Descripcion = "Aceite", Cantidad = 10m, PrecioUnitario = 4m, ProductoId = aceite } } }));
        var ruta = $"/compras/pedidos/{pedido.GetProperty("id").GetGuid()}";
        await JsonAsync(await c.PostAsJsonAsync($"{ruta}/confirmar", new { }));
        object Llega(DateOnly fecha) => new { Fecha = fecha, Lineas = new[] { new { LineaPedidoId = pedido.GetProperty("lineas")[0].GetProperty("id").GetGuid(), Cantidad = 10m } } };
        await CerrarAsync(c, "AlbaranCompra", Ayer);
        (await RechazoAsync(await c.PostAsJsonAsync($"{ruta}/recibir", Llega(Ayer)))).Codigo.Should().Be("albaran.periodo_bloqueado");
        await JsonAsync(await c.PostAsJsonAsync($"{ruta}/recibir", Llega(Ayudas.Hoy)));
    }

    [Fact]
    public async Task Antes_de_cerrar_dice_lo_que_queda_a_medias()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        async Task<List<(string, int)>> PendienteAsync(DateOnly hasta) => (await c.GetFromJsonAsync<List<JsonElement>>($"/parametros/bloqueos/pendiente?hasta={hasta:yyyy-MM-dd}"))!
            .Select(p => (p.GetProperty("que").GetString()!, p.GetProperty("cuantos").GetInt32())).ToList();
        (await PendienteAsync(Ayudas.Hoy)).Should().BeEmpty();

        var (cliente, aceite) = (await ClienteAsync(c), await ArticuloAsync(c));
        foreach (var fecha in new[] { Ayer, Ayer, Ayudas.Hoy })
        {
            await JsonAsync(await c.PostAsJsonAsync("/albaranes-venta", new { ClienteId = cliente, Fecha = fecha, Lineas = new[] { new { ProductoId = aceite, Cantidad = 1m } } }));
        }

        (await PendienteAsync(Ayer)).Should().Contain(("Albaranes de venta sin facturar", 2));
        (await PendienteAsync(Ayudas.Hoy)).Should().Contain(("Albaranes de venta sin facturar", 3));
        (await PendienteAsync(Ayer.AddDays(-1))).Should().BeEmpty();
    }
}
