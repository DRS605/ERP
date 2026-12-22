using System.Net.Http.Json;
using System.Text.Json;
using AlxorCore.Api.Comun;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración del informe de <b>cambios de precio</b>: los de las tarifas, los precios especiales y las fichas de los
/// artículos, con el precio que sustituyen, quién los cambió y cómo.
/// </summary>
public sealed class CambiosPrecioEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CambiosPrecioEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static DateOnly Hoy => HoraPeninsular.Dia(DateTimeOffset.UtcNow);

    private sealed record IdResp(Guid Id);

    private sealed record PrecioResp(decimal? Precio, decimal Descuento, string Unidad);

    private sealed record DatosResp(string? Usuario, string Proceso, string? Detalle, string Ambito, Guid? ProductoId, string Nombre, string? Codigo, DateOnly? Desde, PrecioResp? Anterior, PrecioResp? Nuevo,
        decimal? Variacion, bool Sustituye);

    private sealed record CambioResp(string De, Guid? DeId, string DeNombre, string? Familia, string Situacion, DatosResp Cambio);

    private sealed record GrupoResp(string Clave, string Nombre, List<CambioResp> Cambios);

    private sealed record ResumenResp(int Cambios, int Suben, int Bajan, int Nuevos, int Quitados, int Otros);

    private sealed record InformeResp(DateOnly Desde, DateOnly Hasta, string? DeNombre, string? Articulo, List<GrupoResp> Grupos, ResumenResp Resumen, int Total, List<string> Usuarios)
    {
        public List<CambioResp> Todos => Grupos.SelectMany(g => g.Cambios).ToList();
    }

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdResp>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static object Articulo(string codigo, decimal precio, Guid? familia = null, decimal compra = 1m) => new
    {
        Referencia = codigo, Nombre = $"Artículo {codigo}", PrecioUnitario = precio, PrecioCompra = compra, CodigoIva = "IVA21", Tipo = "Bien", Unidad = "ud", UnidadVenta = "caja", FactorVenta = 12m, FamiliaId = familia,
    };

    private static async Task PonerAsync(HttpClient c, Guid tarifa, Guid? articulo, string? unidad, params object[] precios) =>
        await LeerAsync<JsonElement>(await c.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = articulo, Unidad = unidad, Precios = precios }));

    private static async Task<InformeResp> InformeAsync(HttpClient c, string consulta = "") => await LeerAsync<InformeResp>(await c.GetAsync(new Uri($"/informes/cambios-precio?{consulta}", UriKind.Relative)));

    private static async Task<string?> ErrorAsync(HttpClient c, string consulta) =>
        (await (await c.GetAsync(new Uri($"/informes/cambios-precio?{consulta}", UriKind.Relative))).Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString();

    [Fact]
    public async Task Junta_los_cambios_de_las_tarifas_los_clientes_y_las_fichas_con_lo_que_sustituyen()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var papeleria = await CrearAsync(c, "/familias", new { Nombre = "Papelería" });
        var a = await CrearAsync(c, "/productos", Articulo("A", 10m, papeleria));
        var b = await CrearAsync(c, "/productos", Articulo("B", 20m));
        var tarifa = await CrearAsync(c, "/tarifas", new { Nombre = "Mayorista" });
        await PonerAsync(c, tarifa, a, null, new { Precio = 8m });
        // El de siempre se queda y otro empieza dentro de diez días, por cajas: 100,80 € la caja son 8,40 € la unidad.
        await PonerAsync(c, tarifa, b, null, new { Precio = 18m });
        await PonerAsync(c, tarifa, a, null, new { Precio = 8m }, new { Precio = 8.4m, Desde = Hoy.AddDays(10) });
        await PonerAsync(c, tarifa, null, null, new { Descuento = 5m });
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Bar Pepe", NifFiscal = Ayudas.GenerarNif() });
        await LeerAsync<JsonElement>(await c.PutAsJsonAsync("/precios-especiales/precios", new { ClienteId = cliente, ProductoId = a, Precios = new[] { new { Descuento = 10m } } }));
        // En la ficha: sube uno; el otro solo cambia de coste y no es un cambio de venta.
        (await c.PutAsJsonAsync($"/productos/{b}", Articulo("B", 25m))).IsSuccessStatusCode.Should().BeTrue();
        (await c.PutAsJsonAsync($"/productos/{a}", Articulo("A", 10m, papeleria, compra: 2m))).IsSuccessStatusCode.Should().BeTrue();

        var todo = await InformeAsync(c);

        (todo.Desde, todo.Hasta, todo.Total).Should().Be((Hoy.AddDays(-30), Hoy, 6));
        todo.Resumen.Should().Be(new ResumenResp(6, 2, 0, 4, 0, 0));
        todo.Grupos.Single().Nombre.Should().Be(Hoy.ToString("dd/MM/yyyy", System.Globalization.CultureInfo.InvariantCulture));
        var usuario = todo.Usuarios.Should().ContainSingle().Subject;
        todo.Todos.Should().OnlyContain(x => x.Cambio.Usuario == usuario, "también en los de la ficha se sabe quién fue");
        todo.Todos.Select(x => (x.De, x.DeNombre, x.Cambio.Codigo, x.Situacion)).Should().Equal(
            ("Ficha", "Ficha del artículo", "B", "Suben"), ("Cliente", "Bar Pepe", "A", "Nuevos"), ("Tarifa", "Tarifa Mayorista", null, "Nuevos"), ("Tarifa", "Tarifa Mayorista", "A", "Suben"),
            ("Tarifa", "Tarifa Mayorista", "B", "Nuevos"), ("Tarifa", "Tarifa Mayorista", "A", "Nuevos"));
        var ficha = todo.Todos[0].Cambio;
        (ficha.Anterior!.Precio, ficha.Nuevo!.Precio, ficha.Variacion).Should().Be((20m, 25m, 25m));
        var proximo = todo.Todos[3].Cambio;
        (proximo.Desde, proximo.Sustituye, proximo.Anterior!.Precio, proximo.Nuevo!.Precio, proximo.Variacion).Should().Be((Hoy.AddDays(10), true, 8m, 8.4m, 5m));

        // Filtros y agrupaciones.
        (await InformeAsync(c, $"de=Tarifa&id={tarifa}&agrupar=Articulo")).Grupos.Select(g => (g.Nombre, g.Cambios.Count)).Should().Equal(("A Artículo A", 2), ("B Artículo B", 1), ("Todos los artículos", 1));
        (await InformeAsync(c, $"de=Cliente&id={cliente}")).DeNombre.Should().Be("Bar Pepe");
        (await InformeAsync(c, $"articulo={a}&agrupar=Origen")).Grupos.Select(g => g.Nombre).Should().Equal("Bar Pepe", "Tarifa Mayorista");
        (await InformeAsync(c, $"familia={papeleria}")).Todos.Should().HaveCount(3).And.OnlyContain(x => x.Familia == "Papelería");
        (await InformeAsync(c, "familia=sin")).Todos.Should().HaveCount(2).And.OnlyContain(x => x.Cambio.Codigo == "B");
        (await InformeAsync(c, "de=Ficha")).Todos.Should().ContainSingle();
        var suben = await InformeAsync(c, "situacion=Suben&limite=1");
        (suben.Total, suben.Todos.Count, suben.Resumen.Cambios).Should().Be((2, 1, 6));
        (await InformeAsync(c, "usuario=Nadie")).Total.Should().Be(0);
        (await InformeAsync(c, $"desde={Hoy.AddDays(-9):yyyy-MM-dd}&hasta={Hoy.AddDays(-1):yyyy-MM-dd}")).Total.Should().Be(0);

        // El histórico de la tarifa también lo dice.
        var historico = await c.GetFromJsonAsync<JsonElement>($"/tarifas/{tarifa}/historico?productoId={a}");
        historico.GetProperty("cambios")[0].GetProperty("anterior").GetProperty("precio").GetDecimal().Should().Be(8m);
    }

    [Fact]
    public async Task Los_calculados_y_los_de_un_fichero_dicen_como_y_los_quitados_tambien_salen()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await CrearAsync(c, "/productos", Articulo("A", 10m));
        var tarifa = await CrearAsync(c, "/tarifas", new { Nombre = "PVP" });
        await PonerAsync(c, tarifa, a, "caja", new { Precio = 100m });
        await LeerAsync<JsonElement>(await c.PostAsJsonAsync($"/tarifas/{tarifa}/calcular", new { Partida = "Suyo", Modo = "Porcentaje", Valor = -10m, Desde = Hoy, Previsualizar = false }));
        var linea = (await c.GetFromJsonAsync<List<IdResp>>($"/tarifas/{tarifa}/precios"))!.Single().Id;
        (await c.DeleteAsync(new Uri($"/tarifas/precios/{linea}", UriKind.Relative))).IsSuccessStatusCode.Should().BeTrue();

        var calculado = (await InformeAsync(c, "proceso=Modificacion")).Todos.Should().ContainSingle().Subject;
        (calculado.Situacion, calculado.Cambio.Variacion, calculado.Cambio.Anterior!.Unidad, calculado.Cambio.Detalle).Should().Be(("Bajan", -10m, "caja", "−10 %"));
        (await InformeAsync(c, "situacion=Quitados")).Todos.Should().HaveCount(2).And.OnlyContain(x => x.Cambio.Nuevo == null && x.Cambio.Anterior != null);

        var pdf = await c.GetAsync(new Uri($"/informes/cambios-precio/pdf?de=Tarifa&id={tarifa}", UriKind.Relative));
        pdf.IsSuccessStatusCode.Should().BeTrue(await pdf.Content.ReadAsStringAsync());
        using var leido = PdfDocument.Open(await pdf.Content.ReadAsByteArrayAsync());
        string.Join(' ', leido.GetPage(1).GetWords().Select(w => w.Text)).Should().Contain("CAMBIOS DE PRECIO").And.Contain("Tarifa PVP").And.Contain("Quitado").And.Contain("90,00");
        var csv = await c.GetAsync(new Uri("/informes/cambios-precio/csv", UriKind.Relative));
        csv.IsSuccessStatusCode.Should().BeTrue(await csv.Content.ReadAsStringAsync());
        (await csv.Content.ReadAsStringAsync()).TrimEnd('\n').Split('\n').Should().HaveCount(5);
    }

    [Fact]
    public async Task Cada_empresa_ve_los_suyos_y_lo_que_no_se_puede_se_dice()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await CrearAsync(c, "/productos", Articulo("A", 10m));
        var tarifa = await CrearAsync(c, "/tarifas", new { Nombre = "PVP" });
        await PonerAsync(c, tarifa, a, null, new { Precio = 9m });
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        (await InformeAsync(otra)).Total.Should().Be(0);
        (await ErrorAsync(otra, $"de=Tarifa&id={tarifa}")).Should().Be("tarifa.no_encontrada");
        (await ErrorAsync(otra, $"articulo={a}")).Should().Be("producto.no_encontrado");
        (await ErrorAsync(c, $"de=Cliente&id={Guid.NewGuid()}")).Should().Be("cliente.no_encontrado");
        (await ErrorAsync(c, $"desde={Hoy:yyyy-MM-dd}&hasta={Hoy.AddDays(-1):yyyy-MM-dd}")).Should().Be("cambios_precio.fechas");
        // Las fechas de los extremos, que salen al escribir el año, tampoco fallan.
        (await InformeAsync(c, "desde=0001-01-01&hasta=9999-12-31")).Total.Should().Be(1);
        (await InformeAsync(c, "hasta=0001-01-05")).Total.Should().Be(0);
        (await c.GetAsync(new Uri($"/tarifas/{tarifa}/historico?desde=0001-01-01&hasta=9999-12-31", UriKind.Relative))).IsSuccessStatusCode.Should().BeTrue();
        // Una tarifa sin cambios esos días no es un error.
        var vacia = await CrearAsync(c, "/tarifas", new { Nombre = "Vacía" });
        (await InformeAsync(c, $"de=Tarifa&id={vacia}")).DeNombre.Should().Be("Tarifa Vacía");
    }
}
