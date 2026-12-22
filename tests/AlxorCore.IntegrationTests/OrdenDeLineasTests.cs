using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AlxorCore.Persistencia;
using FluentAssertions;
using Npgsql;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Las líneas de un documento salen siempre en el orden en que se escribieron. Antes no se guardaba y salían en el de su
/// identificador, que es aleatorio: con ocho líneas, que coincidan por casualidad pasa una vez de cada 40.320.
/// </summary>
public sealed class OrdenDeLineasTests : IClassFixture<FabricaApiPruebas>
{
    private static readonly string[] Escritas = ["Hierro", "Agua", "Zinc", "Cal", "Madera", "Bronce", "Yeso", "Estaño"];
    private readonly FabricaApiPruebas _fabrica;

    public OrdenDeLineasTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private static object[] Lineas() => Escritas.Select((d, i) => (object)new
    {
        Descripcion = d, Cantidad = i + 1m, PrecioUnitario = 10m, CodigoIva = "IVA21",
    }).ToArray();

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object datos)
    {
        var r = await c.PostAsJsonAsync(ruta, datos);
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return await r.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static List<string?> Textos(JsonElement documento, string lista = "lineas", string campo = "descripcion") =>
        documento.GetProperty(lista).EnumerateArray().Select(l => l.GetProperty(campo).GetString()).ToList();

    private static async Task<Guid> ClienteAsync(HttpClient c) =>
        (await (await c.PostAsJsonAsync("/clientes", new { Nombre = "Orden SL", NifFiscal = Ayudas.GenerarNif() })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    [Fact]
    public async Task El_presupuesto_su_pedido_su_albaran_y_su_factura_conservan_el_orden()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var presupuesto = Id(await CrearAsync(c, "/presupuestos", new { ClienteId = cliente, Lineas = Lineas() }));
        Textos(await c.GetFromJsonAsync<JsonElement>($"/presupuestos/{presupuesto}")).Should().Equal(Escritas);

        // Al rehacerlo, el orden nuevo sustituye al de antes.
        var alReves = Lineas().Reverse().ToArray();
        (await c.PutAsJsonAsync($"/presupuestos/{presupuesto}", new { ClienteId = cliente, Lineas = alReves })).StatusCode.Should().Be(HttpStatusCode.OK);
        Textos(await c.GetFromJsonAsync<JsonElement>($"/presupuestos/{presupuesto}")).Should().Equal(Escritas.Reverse());
        (await c.PutAsJsonAsync($"/presupuestos/{presupuesto}", new { ClienteId = cliente, Lineas = Lineas() })).StatusCode.Should().Be(HttpStatusCode.OK);

        var pedido = Id(await CrearAsync(c, "/pedidos-venta/desde-presupuesto", new { PresupuestoId = presupuesto }));
        (await c.PostAsync($"/pedidos-venta/{pedido}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var leido = await c.GetFromJsonAsync<JsonElement>($"/pedidos-venta/{pedido}");
        Textos(leido).Should().Equal(Escritas);

        await CrearAsync(c, $"/pedidos-venta/{pedido}/entregar", new
        {
            Lineas = leido.GetProperty("lineas").EnumerateArray().Select(l => new { LineaPedidoId = Id(l), Cantidad = l.GetProperty("cantidad").GetDecimal() }).ToArray(),
        });
        var albaranes = await c.GetFromJsonAsync<JsonElement>($"/pedidos-venta/{pedido}/albaranes");
        Textos(albaranes[0]).Should().Equal(Escritas);

        await CrearAsync(c, $"/pedidos-venta/{pedido}/facturar", new { });
        var facturaId = (await c.GetFromJsonAsync<JsonElement>($"/pedidos-venta/{pedido}")).GetProperty("facturaId").GetGuid();
        Textos(await c.GetFromJsonAsync<JsonElement>($"/facturas/{facturaId}")).Should().Equal(Escritas);
    }

    [Fact]
    public async Task La_solicitud_el_pedido_y_el_albaran_de_compra_conservan_el_orden()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var solicitud = Id(await CrearAsync(c, "/compras/solicitudes", new { ProveedorSugerido = "Metales SL", Lineas = Escritas.Select(d => new { Descripcion = d, Cantidad = 1m }) }));
        var solicitudes = await c.GetFromJsonAsync<JsonElement>("/compras/solicitudes");
        Textos(solicitudes.EnumerateArray().Single(s => Id(s) == solicitud)).Should().Equal(Escritas);

        var pedido = Id(await CrearAsync(c, "/compras/pedidos", new { ProveedorTexto = "Metales SL", Lineas = Lineas() }));
        (await c.PostAsync($"/compras/pedidos/{pedido}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var leido = await c.GetFromJsonAsync<JsonElement>($"/compras/pedidos/{pedido}");
        Textos(leido).Should().Equal(Escritas);

        await CrearAsync(c, $"/compras/pedidos/{pedido}/recibir", new
        {
            Lineas = leido.GetProperty("lineas").EnumerateArray().Select(l => new { LineaPedidoId = Id(l), Cantidad = l.GetProperty("cantidad").GetDecimal() }).ToArray(),
        });
        var albaranes = await c.GetFromJsonAsync<JsonElement>($"/compras/pedidos/{pedido}/albaranes");
        Textos(albaranes[0]).Should().Equal(Escritas);
    }

    [Fact]
    public async Task Los_apuntes_de_un_asiento_salen_como_se_escribieron()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, "/contabilidad/asientos", new
        {
            Fecha = Ayudas.Hoy,
            Concepto = "Asiento largo",
            Lineas = Escritas.Select((d, i) => new { CuentaCodigo = i % 2 == 0 ? "572" : "100", Concepto = d, Debe = i % 2 == 0 ? 10m : 0m, Haber = i % 2 == 0 ? 0m : 10m }),
        });

        var diario = await c.GetFromJsonAsync<JsonElement>($"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}");
        Textos(diario.EnumerateArray().Single(a => a.GetProperty("concepto").GetString() == "Asiento largo"), "apuntes", "concepto").Should().Equal(Escritas);
    }

    [Fact]
    public async Task La_factura_periodica_y_las_que_emite_conservan_el_orden()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = Id(await CrearAsync(c, "/facturas-recurrentes", new
        {
            Nombre = "Cuota", ClienteId = await ClienteAsync(c), Periodicidad = "Mensual", PrimeraEmision = Ayudas.Hoy, Lineas = Lineas(),
        }));
        Textos(await c.GetFromJsonAsync<JsonElement>($"/facturas-recurrentes/{id}")).Should().Equal(Escritas);

        (await c.PostAsync("/facturas-recurrentes/procesar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var facturas = await c.GetFromJsonAsync<JsonElement>("/facturas");
        Textos(await c.GetFromJsonAsync<JsonElement>($"/facturas/{Id(facturas[0])}")).Should().Equal(Escritas);
    }

    [Fact]
    public async Task El_relleno_numera_lo_que_no_tenia_puesto_y_respeta_lo_que_si()
    {
        var esquema = $"orden_{Guid.NewGuid():N}"[..16];
        await using var conexion = new NpgsqlConnection(FabricaApiPruebas.Conexion);
        await conexion.OpenAsync();
        async Task<object?> Sql(string sql) { await using var x = new NpgsqlCommand(sql, conexion); return await x.ExecuteScalarAsync(); }
        try
        {
            await Sql($"""
                CREATE SCHEMA {esquema};
                CREATE TABLE {esquema}.pedido (id int, documento int, orden int);
                CREATE TABLE {esquema}.albaran (id int, documento int, orden int, pedido_id int);
                INSERT INTO {esquema}.pedido VALUES (7, 1, 0), (3, 1, 0), (5, 2, 0), (1, 3, 2), (2, 3, 1);
                INSERT INTO {esquema}.albaran VALUES (1, 1, 0, 7), (2, 1, 0, 3);
                """);
            await Sql(OrdenLineasSql.Numerar($"{esquema}.pedido", "documento"));
            await Sql(OrdenLineasSql.Numerar($"{esquema}.albaran", "documento", "p.orden", $"LEFT JOIN {esquema}.pedido p ON p.id = l.pedido_id"));

            (await Sql($"SELECT string_agg(id || ':' || orden, ' ' ORDER BY documento, orden) FROM {esquema}.pedido")).Should().Be("3:1 7:2 5:1 2:1 1:2");
            (await Sql($"SELECT string_agg(id || ':' || orden, ' ' ORDER BY orden) FROM {esquema}.albaran")).Should().Be("2:1 1:2", "el albarán sigue el orden de su pedido");
        }
        finally
        {
            await Sql($"DROP SCHEMA IF EXISTS {esquema} CASCADE");
        }
    }
}
