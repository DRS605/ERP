using System.Net;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Los documentos adjuntos de los pedidos, los albaranes y las devoluciones de compra.</summary>
public sealed class AdjuntosCompraEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private static readonly byte[] Pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n%%EOF");

    private readonly FabricaApiPruebas _fabrica;

    public AdjuntosCompraEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record LineaDto(Guid Id);
    private sealed record AlbaranDto(Guid Id, List<LineaDto> Lineas);
    private sealed record AdjuntoDto(Guid Id, string Nombre, string Tipo, int Tamano, string Usuario);
    private sealed record ProblemaDto(string Title, string? Codigo);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo.Should().Be(codigo);
    }

    private static object Fichero(string nombre, byte[]? contenido = null) => new { Nombre = nombre, Contenido = Convert.ToBase64String(contenido ?? Pdf) };

    /// <summary>Un pedido, un albarán y una devolución del mismo proveedor.</summary>
    private static async Task<(Guid Pedido, Guid Albaran, Guid Devolucion)> DocumentosAsync(HttpClient c)
    {
        var proveedor = (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/proveedores", new { Nombre = "Plásticos del Sur", NifFiscal = Ayudas.GenerarNif() }))).Id;
        var articulo = (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/productos", new { Nombre = "Film", Tipo = "Bien", ControlarStock = true, PrecioCompra = 5m, PrecioUnitario = 9m, CodigoIva = "IVA21" }))).Id;
        var lineas = new[] { new { ProductoId = articulo, Descripcion = "Film", Cantidad = 10m, PrecioUnitario = 5m } };
        var pedido = (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorId = proveedor, Lineas = lineas }))).Id;
        var albaran = await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync("/compras/albaranes", new { ProveedorId = proveedor, Lineas = lineas }));
        var devolucion = await LeerAsync<IdDto>(await c.PostAsJsonAsync("/compras/devoluciones",
            new { Causa = "Calidad", Compensacion = "Abono", Enviar = false, Lineas = new[] { new { LineaAlbaranId = albaran.Lineas.Single().Id, Cantidad = 2m } } }));
        return (pedido, albaran.Id, devolucion.Id);
    }

    [Fact]
    public async Task Cada_documento_de_compra_tiene_los_suyos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (pedido, albaran, devolucion) = await DocumentosAsync(c);
        string[] rutas = [$"/compras/pedidos/{pedido}/adjuntos", $"/compras/albaranes/{albaran}/adjuntos", $"/compras/devoluciones/{devolucion}/adjuntos"];
        foreach (var ruta in rutas)
        {
            (await c.GetFromJsonAsync<List<AdjuntoDto>>(ruta)).Should().BeEmpty();
            var adjunto = (await LeerAsync<List<AdjuntoDto>>(await c.PostAsJsonAsync(ruta, Fichero("firmado.pdf")))).Should().ContainSingle().Subject;
            (adjunto.Nombre, adjunto.Tipo, adjunto.Tamano, adjunto.Usuario).Should().Be(("firmado.pdf", "application/pdf", Pdf.Length, "Ana"));
            var leido = await c.GetAsync($"{ruta}/{adjunto.Id}");
            (leido.Content.Headers.ContentType!.MediaType, (await leido.Content.ReadAsByteArrayAsync()).Length).Should().Be(("application/pdf", Pdf.Length));
        }

        // El de uno no se abre ni se quita desde otro.
        var delAlbaran = (await c.GetFromJsonAsync<List<AdjuntoDto>>(rutas[1]))!.Single().Id;
        await ProblemaAsync(await c.GetAsync($"{rutas[0]}/{delAlbaran}"), HttpStatusCode.NotFound, "compra.adjunto_no_encontrado");
        await ProblemaAsync(await c.DeleteAsync($"{rutas[2]}/{delAlbaran}"), HttpStatusCode.NotFound, "compra.adjunto_no_encontrado");

        await ProblemaAsync(await c.PostAsJsonAsync(rutas[1], Fichero("virus.exe", Encoding.ASCII.GetBytes("MZ.........."))), HttpStatusCode.BadRequest, "compra.adjunto_formato");
        (await LeerAsync<List<AdjuntoDto>>(await c.PostAsJsonAsync(rutas[1], Fichero("datos.xml", Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><a/>"))))).Select(a => a.Nombre).Should().Equal("firmado.pdf", "datos.xml");
        (await LeerAsync<List<AdjuntoDto>>(await c.DeleteAsync($"{rutas[1]}/{delAlbaran}"))).Select(a => a.Nombre).Should().Equal("datos.xml");
        await ProblemaAsync(await c.GetAsync($"{rutas[1]}/{delAlbaran}"), HttpStatusCode.NotFound, "compra.adjunto_no_encontrado");

        // También en uno anulado: puede hacer falta justificar por qué.
        (await c.PostAsJsonAsync($"/compras/devoluciones/{devolucion}/anular", new { Motivo = "Duplicada" })).IsSuccessStatusCode.Should().BeTrue();
        (await LeerAsync<List<AdjuntoDto>>(await c.PostAsJsonAsync(rutas[2], Fichero("nota.pdf")))).Should().HaveCount(2);
    }

    [Fact]
    public async Task Veinte_por_documento_y_ninguno_de_otra_empresa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (_, albaran, _) = await DocumentosAsync(c);
        var ruta = $"/compras/albaranes/{albaran}/adjuntos";
        for (var i = 1; i <= 20; i++)
        {
            (await c.PostAsJsonAsync(ruta, Fichero($"foto {i}.pdf"))).IsSuccessStatusCode.Should().BeTrue();
        }

        await ProblemaAsync(await c.PostAsJsonAsync(ruta, Fichero("otra.pdf")), HttpStatusCode.BadRequest, "compra.adjuntos");
        await ProblemaAsync(await c.GetAsync($"/compras/albaranes/{Guid.NewGuid()}/adjuntos"), HttpStatusCode.NotFound, "albaran.no_encontrado");
        await ProblemaAsync(await c.PostAsJsonAsync($"/compras/pedidos/{albaran}/adjuntos", Fichero("otra.pdf")), HttpStatusCode.NotFound, "pedido.no_encontrado");

        var suyo = (await c.GetFromJsonAsync<List<AdjuntoDto>>(ruta))![0].Id;
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ProblemaAsync(await otra.GetAsync(ruta), HttpStatusCode.NotFound, "albaran.no_encontrado");
        await ProblemaAsync(await otra.GetAsync($"{ruta}/{suyo}"), HttpStatusCode.NotFound, "compra.adjunto_no_encontrado");
        await ProblemaAsync(await otra.PostAsJsonAsync(ruta, Fichero("otra.pdf")), HttpStatusCode.NotFound, "albaran.no_encontrado");
    }
}
