using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de los niveles de stock (mínimo/máximo) y del informe de reposición: los artículos por
/// debajo de su mínimo aparecen con la cantidad sugerida para reponer hasta el máximo.
/// </summary>
public sealed class ReposicionEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ReposicionEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ProductoResp(Guid Id, string Nombre, decimal StockMinimo, decimal StockMaximo);
    private sealed record ReposResp(Guid ProductoId, string Nombre, decimal StockActual, decimal StockMinimo, decimal StockMaximo, decimal CantidadSugerida,
        string? ProveedorHabitual, decimal ConsumoMedioDiario, decimal PuntoPedido, int PlazoEntregaDias, decimal? CoberturaDias, decimal Umbral, decimal PendienteRecibir);

    [Fact]
    public async Task Un_articulo_bajo_minimo_aparece_en_reposicion_con_cantidad_sugerida()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var prod = (await (await cliente.PostAsJsonAsync("/productos", new
        {
            Nombre = "Tornillo M8", Referencia = "TOR-8", PrecioUnitario = 1m, PrecioCompra = 0.12m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true,
        })).Content.ReadFromJsonAsync<ProductoResp>())!;

        (await cliente.PutAsJsonAsync($"/productos/{prod.Id}/niveles-stock", new { Minimo = 10m, Maximo = 30m }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var rep = await cliente.GetFromJsonAsync<List<ReposResp>>("/productos/reposicion");
        var fila = rep!.Single(r => r.ProductoId == prod.Id);
        fila.StockActual.Should().Be(0m);
        fila.StockMinimo.Should().Be(10m);
        fila.CantidadSugerida.Should().Be(30m);   // repone hasta el máximo (30 − 0)
    }

    [Fact]
    public async Task No_admite_un_maximo_menor_que_el_minimo()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prod = (await (await cliente.PostAsJsonAsync("/productos", new
        {
            Nombre = "Tuerca M8", Referencia = "TUE-8", PrecioUnitario = 1m, PrecioCompra = 0.09m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true,
        })).Content.ReadFromJsonAsync<ProductoResp>())!;

        (await cliente.PutAsJsonAsync($"/productos/{prod.Id}/niveles-stock", new { Minimo = 20m, Maximo = 5m }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Un_articulo_sin_minimo_no_sale_en_reposicion()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prod = (await (await cliente.PostAsJsonAsync("/productos", new
        {
            Nombre = "Papel A4", Referencia = "PAP-A4", PrecioUnitario = 3m, PrecioCompra = 2m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true,
        })).Content.ReadFromJsonAsync<ProductoResp>())!;

        var rep = await cliente.GetFromJsonAsync<List<ReposResp>>("/productos/reposicion");
        rep!.Should().NotContain(r => r.ProductoId == prod.Id);
    }

    private sealed record ClienteResp(Guid Id);

    [Fact]
    public async Task Punto_de_pedido_se_calcula_por_consumo_y_plazo_de_entrega()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var prod = (await (await cliente.PostAsJsonAsync("/productos", new
        {
            Nombre = "Bobina cable", Referencia = "CAB-1", PrecioUnitario = 5m, PrecioCompra = 3m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true,
        })).Content.ReadFromJsonAsync<ProductoResp>())!;

        // Sin stock mínimo/máximo; el punto de pedido nace del consumo × plazo.
        (await cliente.PutAsJsonAsync($"/productos/{prod.Id}/niveles-stock", new { Minimo = 0m, Maximo = 0m, PlazoEntregaDias = 7, StockSeguridad = 0m }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);

        var cli = (await (await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Consumo SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<ClienteResp>())!;

        // 180 unidades vendidas dentro de la ventana de 90 días ⇒ consumo medio 2/día.
        var hoy = DateTime.UtcNow.ToString("yyyy-MM-dd");
        (await cliente.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cli.Id, FechaEmision = hoy,
            Lineas = new[] { new { ProductoId = prod.Id, Cantidad = 180m, Descripcion = "Cable", PrecioUnitario = 5m, CodigoIva = "IVA21" } },
        })).EnsureSuccessStatusCode();

        var rep = await cliente.GetFromJsonAsync<List<ReposResp>>("/productos/reposicion");
        var fila = rep!.Single(r => r.ProductoId == prod.Id);
        fila.ConsumoMedioDiario.Should().Be(2m);   // 180 / 90
        fila.PlazoEntregaDias.Should().Be(7);
        fila.PuntoPedido.Should().Be(14m);          // 2 × 7 + 0
        fila.CantidadSugerida.Should().Be(14m - fila.StockActual); // repone hasta el punto de pedido
    }

    [Fact]
    public async Task El_minimo_manda_sobre_un_punto_de_pedido_menor_y_lo_pedido_ya_cuenta()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prod = (await (await cliente.PostAsJsonAsync("/productos", new
        {
            Nombre = "Papel A4", Referencia = "PAP-80", PrecioUnitario = 5m, PrecioCompra = 3m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true,
        })).Content.ReadFromJsonAsync<ProductoResp>())!;
        (await cliente.PostAsJsonAsync($"/productos/{prod.Id}/stock", new { Tipo = "Entrada", Cantidad = 12m })).EnsureSuccessStatusCode();
        (await cliente.PutAsJsonAsync($"/productos/{prod.Id}/niveles-stock", new { Minimo = 25m, Maximo = 100m, PlazoEntregaDias = 2, StockSeguridad = 5m })).EnsureSuccessStatusCode();

        async Task<ReposResp?> PropuestaAsync() => (await cliente.GetFromJsonAsync<List<ReposResp>>("/productos/reposicion"))!.SingleOrDefault(r => r.ProductoId == prod.Id);
        var fila = (await PropuestaAsync())!;
        (fila.PuntoPedido, fila.Umbral, fila.PendienteRecibir, fila.CantidadSugerida).Should().Be((5m, 25m, 0m, 88m));

        async Task PedirAsync(decimal cantidad)
        {
            var pedido = await cliente.PostAsJsonAsync("/compras/pedidos", new { ProveedorTexto = "Papelería", Lineas = new[] { new { ProductoId = prod.Id, Descripcion = "Papel A4", Cantidad = cantidad, PrecioUnitario = 3m } } });
            pedido.EnsureSuccessStatusCode();
            (await cliente.PostAsync($"/compras/pedidos/{(await pedido.Content.ReadFromJsonAsync<ClienteResp>())!.Id}/confirmar", null)).EnsureSuccessStatusCode();
        }

        await PedirAsync(8m);
        fila = (await PropuestaAsync())!;
        (fila.PendienteRecibir, fila.CantidadSugerida).Should().Be((8m, 80m));

        await PedirAsync(80m);
        (await PropuestaAsync()).Should().BeNull("lo que falta ya está pedido");
    }
}
