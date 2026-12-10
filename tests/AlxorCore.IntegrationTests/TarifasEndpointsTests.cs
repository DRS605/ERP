using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de las <b>tarifas / listas de precios</b>: alta, líneas de precio con
/// descuento, resolución del precio de venta (tarifa del cliente → por defecto → catálogo) y la
/// asignación de una tarifa al cliente.
/// </summary>
public sealed class TarifasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public TarifasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record TarifaResp(Guid Id, string Nombre, string? Codigo, bool EsDefecto, bool Activa, int NumeroLineas);

    private sealed record LineaResp(Guid Id, Guid ProductoId, string ProductoNombre, decimal Precio, decimal DescuentoPorcentaje, decimal PrecioNeto);

    private sealed record PrecioResueltoResp(Guid ProductoId, decimal Precio, string Origen, Guid? TarifaId, string? TarifaNombre);

    private sealed record ClienteResp(Guid Id, string Nombre, Guid? TarifaId);

    private static async Task<Guid> CrearProducto(HttpClient cli, string nombre, decimal precio) =>
        (await (await cli.PostAsJsonAsync("/productos", new { Nombre = nombre, PrecioUnitario = precio, PrecioCompra = 0m, CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static async Task<Guid> CrearTarifa(HttpClient cli, string nombre, bool esDefecto = false) =>
        (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = nombre, EsDefecto = esDefecto })).Content.ReadFromJsonAsync<TarifaResp>())!.Id;

    [Fact]
    public async Task Crea_una_tarifa_y_la_lista()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cli.PostAsJsonAsync("/tarifas", new { Nombre = "Mayorista", Codigo = "MAY" });
        crear.StatusCode.Should().Be(HttpStatusCode.OK);

        var lista = await cli.GetFromJsonAsync<List<TarifaResp>>("/tarifas");
        lista!.Should().ContainSingle(t => t.Nombre == "Mayorista" && t.Codigo == "MAY" && t.NumeroLineas == 0);
    }

    [Fact]
    public async Task No_admite_tarifas_con_nombre_duplicado()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/tarifas", new { Nombre = "Verano" });

        var dup = await cli.PostAsJsonAsync("/tarifas", new { Nombre = "verano" });

        dup.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Fija_el_precio_de_un_producto_con_descuento()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tarifa = await CrearTarifa(cli, "Con descuento");
        var producto = await CrearProducto(cli, "Artículo A", 100m);

        var fijar = await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto, Precio = 100m, DescuentoPorcentaje = 10m });
        fijar.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var lineas = await cli.GetFromJsonAsync<List<LineaResp>>($"/tarifas/{tarifa}/precios");
        lineas!.Should().ContainSingle(l => l.ProductoId == producto && l.PrecioNeto == 90m);

        var tarifaRe = (await cli.GetFromJsonAsync<List<TarifaResp>>("/tarifas"))!.Single(t => t.Id == tarifa);
        tarifaRe.NumeroLineas.Should().Be(1);
    }

    [Fact]
    public async Task Fijar_dos_veces_el_mismo_producto_actualiza_en_vez_de_duplicar()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tarifa = await CrearTarifa(cli, "Upsert");
        var producto = await CrearProducto(cli, "Artículo B", 50m);

        await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto, Precio = 50m });
        await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto, Precio = 45m });

        var lineas = await cli.GetFromJsonAsync<List<LineaResp>>($"/tarifas/{tarifa}/precios");
        lineas!.Should().ContainSingle(l => l.ProductoId == producto && l.Precio == 45m);
    }

    [Fact]
    public async Task Resuelve_el_precio_con_la_tarifa_la_por_defecto_y_el_catalogo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await CrearProducto(cli, "Artículo C", 100m);
        var tarifaCliente = await CrearTarifa(cli, "Cliente VIP");
        var tarifaDefecto = await CrearTarifa(cli, "PVP general", esDefecto: true);
        await cli.PutAsJsonAsync($"/tarifas/{tarifaCliente}/precios", new { ProductoId = producto, Precio = 70m });
        await cli.PutAsJsonAsync($"/tarifas/{tarifaDefecto}/precios", new { ProductoId = producto, Precio = 90m });

        var conTarifa = await cli.GetFromJsonAsync<PrecioResueltoResp>($"/tarifas/resolver-precio?productoId={producto}&tarifaId={tarifaCliente}");
        conTarifa!.Precio.Should().Be(70m);
        conTarifa.Origen.Should().Be("Tarifa");

        var sinTarifa = await cli.GetFromJsonAsync<PrecioResueltoResp>($"/tarifas/resolver-precio?productoId={producto}");
        sinTarifa!.Precio.Should().Be(90m);
        sinTarifa.Origen.Should().Be("TarifaDefecto");

        var otroProducto = await CrearProducto(cli, "Sin tarifa", 33m);
        var catalogo = await cli.GetFromJsonAsync<PrecioResueltoResp>($"/tarifas/resolver-precio?productoId={otroProducto}");
        catalogo!.Precio.Should().Be(33m);
        catalogo.Origen.Should().Be("Catalogo");
    }

    [Fact]
    public async Task Asigna_una_tarifa_a_un_cliente()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tarifa = await CrearTarifa(cli, "Tarifa del cliente");

        var cliente = await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Con tarifa", TarifaId = tarifa })).Content.ReadFromJsonAsync<ClienteResp>();

        var guardado = await cli.GetFromJsonAsync<ClienteResp>($"/clientes/{cliente!.Id}");
        guardado!.TarifaId.Should().Be(tarifa);
    }

    [Fact]
    public async Task Edita_y_borra_una_tarifa()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tarifa = await CrearTarifa(cli, "Temporal");

        var editar = await cli.PutAsJsonAsync($"/tarifas/{tarifa}", new { Nombre = "Definitiva", EsDefecto = true, Activa = true });
        editar.StatusCode.Should().Be(HttpStatusCode.OK);

        var borrar = await cli.DeleteAsync(new Uri($"/tarifas/{tarifa}", UriKind.Relative));
        borrar.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var lista = await cli.GetFromJsonAsync<List<TarifaResp>>("/tarifas");
        lista!.Should().NotContain(t => t.Id == tarifa);
    }
}
