using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Bloqueo de tercero por proceso (Inc TER1): bloquear un sujeto para ventas/compras veta la creación de
/// pedidos a ese cliente/proveedor hasta que se levante el bloqueo.
/// </summary>
public sealed class BloqueoTerceroTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;
    public BloqueoTerceroTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record BloqueoResp(Guid Id, Guid SujetoId, string Proceso, string Motivo, bool Activo);

    private static async Task<Guid> CrearSujetoAsync(HttpClient c, string nif, string nombre) =>
        (await (await c.PostAsJsonAsync("/sujetos", new
        {
            Tipo = "Juridica",
            TipoIdentificador = "Nif",
            Identificador = nif,
            Nombre = nombre,
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    [Fact]
    public async Task Cliente_bloqueado_para_ventas_no_admite_pedido_hasta_levantar_el_bloqueo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var sujetoId = await CrearSujetoAsync(c, "B12345674", "Cliente Bloqueo SL");
        var clienteId = (await (await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Bloqueo SL", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        (await c.PostAsJsonAsync($"/clientes/{clienteId}/sujeto", new { SujetoId = sujetoId })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Bloqueo para ventas.
        var bloqueo = (await (await c.PostAsJsonAsync($"/sujetos/{sujetoId}/bloqueos", new { Proceso = "Ventas", Motivo = "Impago reiterado" }))
            .Content.ReadFromJsonAsync<BloqueoResp>())!;
        bloqueo.Activo.Should().BeTrue();

        // Un pedido de venta al cliente se rechaza (409).
        var pedidoBloqueado = await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IVA21" } },
        });
        pedidoBloqueado.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Se levanta el bloqueo y entonces sí admite el pedido.
        (await c.DeleteAsync($"/sujetos/bloqueos/{bloqueo.Id}")).StatusCode.Should().Be(HttpStatusCode.OK);
        var pedidoOk = await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IVA21" } },
        });
        pedidoOk.StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Proveedor_bloqueado_para_compras_no_admite_pedido()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var sujetoId = await CrearSujetoAsync(c, "B87654321", "Proveedor Bloqueo SL");
        var proveedorId = (await (await c.PostAsJsonAsync("/proveedores", new { Nombre = "Proveedor Bloqueo SL" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        (await c.PostAsJsonAsync($"/proveedores/{proveedorId}/sujeto", new { SujetoId = sujetoId })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await c.PostAsJsonAsync($"/sujetos/{sujetoId}/bloqueos", new { Proceso = "Compras", Motivo = "Proveedor vetado" })).StatusCode.Should().Be(HttpStatusCode.OK);

        var pedido = await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = proveedorId,
            Lineas = new[] { new { Descripcion = "Material", Cantidad = 1m, PrecioUnitario = 100m } },
        });
        pedido.StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Bloqueo_de_ventas_no_afecta_a_las_compras_del_mismo_sujeto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var sujetoId = await CrearSujetoAsync(c, "B11223344", "Tercero Mixto SL");
        var proveedorId = (await (await c.PostAsJsonAsync("/proveedores", new { Nombre = "Tercero Mixto SL" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        (await c.PostAsJsonAsync($"/proveedores/{proveedorId}/sujeto", new { SujetoId = sujetoId })).StatusCode.Should().Be(HttpStatusCode.NoContent);

        // Bloqueo SOLO para ventas.
        (await c.PostAsJsonAsync($"/sujetos/{sujetoId}/bloqueos", new { Proceso = "Ventas", Motivo = "Solo ventas" })).StatusCode.Should().Be(HttpStatusCode.OK);

        // Comprarle sigue permitido.
        var pedido = await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = proveedorId,
            Lineas = new[] { new { Descripcion = "Material", Cantidad = 1m, PrecioUnitario = 100m } },
        });
        pedido.StatusCode.Should().Be(HttpStatusCode.Created);
    }
}
