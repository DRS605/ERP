using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Ficha del artículo (A1): código obligatorio y único sin distinguir mayúsculas, autonumeración, clase e
/// identificación, usos venta/compra en los documentos, bajas, eliminación protegida, imagen y búsqueda.
/// </summary>
public sealed class ArticuloIdentificacionEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ArticuloIdentificacionEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record ArticuloResp(Guid Id, string Referencia, string Nombre, string Tipo, string Clase, string? DescripcionCorta, string? Descripcion,
        string? Alias, string? Observaciones, bool SeVende, bool SeCompra, bool TieneImagen, bool Activo, bool EsPlantilla, Guid? ProductoPadreId);

    private sealed record PaginaResp(List<ArticuloResp> Elementos, int Total);

    private sealed record SiguienteResp(string Codigo);

    private sealed record BajaResp(Guid Id, bool Eliminado, bool Activo);

    private sealed record ErrorFila(int Fila, string Mensaje);

    private sealed record ImportacionResp(int Total, int Correctas, int Importadas, List<ErrorFila> Errores);

    private static async Task<ArticuloResp> CrearAsync(HttpClient c, object cuerpo)
    {
        var r = await c.PostAsJsonAsync("/productos", cuerpo);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ArticuloResp>())!;
    }

    private static async Task<string> CodigoErrorAsync(HttpResponseMessage r)
    {
        using var json = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        return json.RootElement.GetProperty("codigo").GetString()!;
    }

    private static async Task<Guid> ClienteAsync(HttpClient c) =>
        (await (await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Artículos SL", NifFiscal = Ayudas.GenerarNif() })).Content.ReadFromJsonAsync<IdResp>())!.Id;

    private static object Linea(Guid productoId) => new { ProductoId = productoId, Descripcion = "Línea", Cantidad = 1m, PrecioUnitario = 10m, CodigoIva = "IVA21" };

    [Fact]
    public async Task Sin_codigo_toma_el_siguiente_libre_y_el_codigo_es_unico_sin_distinguir_mayusculas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        (await c.GetFromJsonAsync<SiguienteResp>("/productos/siguiente-codigo"))!.Codigo.Should().Be("1");
        var primero = await CrearAsync(c, new { Nombre = "Sin código", PrecioUnitario = 1m });
        primero.Referencia.Should().Be("1");
        await CrearAsync(c, new { Nombre = "Con número", Referencia = "0041", PrecioUnitario = 1m });
        (await c.GetFromJsonAsync<SiguienteResp>("/productos/siguiente-codigo"))!.Codigo.Should().Be("0042");
        (await CrearAsync(c, new { Nombre = "Siguiente", PrecioUnitario = 1m })).Referencia.Should().Be("0042");

        await CrearAsync(c, new { Nombre = "Tomate", Referencia = "TOM-0009", PrecioUnitario = 1m });
        (await c.GetFromJsonAsync<SiguienteResp>("/productos/siguiente-codigo?prefijo=TOM-"))!.Codigo.Should().Be("TOM-0010");

        var repetido = await c.PostAsJsonAsync("/productos", new { Nombre = "Otro tomate", Referencia = " tom-0009 ", PrecioUnitario = 1m });
        repetido.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoErrorAsync(repetido)).Should().Be("producto.codigo_duplicado");
        (await repetido.Content.ReadAsStringAsync()).Should().Contain("Tomate");

        // Cambiarle el código a uno de otro tampoco; omitirlo conserva el suyo.
        var cambio = await c.PutAsJsonAsync($"/productos/{primero.Id}", new { Referencia = "Tom-0009" });
        cambio.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await c.PutAsJsonAsync($"/productos/{primero.Id}", new { Nombre = "Renombrado" })).EnsureSuccessStatusCode();
        var leido = (await c.GetFromJsonAsync<ArticuloResp>($"/productos/{primero.Id}"))!;
        leido.Referencia.Should().Be("1");
        leido.Nombre.Should().Be("Renombrado");

        var largo = await c.PostAsJsonAsync("/productos", new { Nombre = "Largo", Referencia = new string('X', 41), PrecioUnitario = 1m });
        (await CodigoErrorAsync(largo)).Should().Be("producto.codigo_largo");
    }

    [Fact]
    public async Task La_ficha_guarda_clase_descripciones_alias_observaciones_y_usos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var a = await CrearAsync(c, new
        {
            Nombre = "Caja de cartón 40x30", Referencia = "ENV-01", PrecioUnitario = 0.8m, Tipo = "Bien", Clase = "Envase",
            DescripcionCorta = "Caja 40x30", Descripcion = "Caja de cartón ondulado\npara 5 kg.", Alias = "caja grande", Observaciones = "Solo para exportación",
            SeVende = false, SeCompra = true,
        });
        a.Clase.Should().Be("Envase");
        a.Tipo.Should().Be("Bien");
        a.DescripcionCorta.Should().Be("Caja 40x30");
        a.Descripcion.Should().Be("Caja de cartón ondulado\npara 5 kg.");
        a.Alias.Should().Be("caja grande");
        a.Observaciones.Should().Be("Solo para exportación");
        a.SeVende.Should().BeFalse();
        a.SeCompra.Should().BeTrue();

        // La clase arrastra la naturaleza fiscal; un cambio de tipo sin clase ajusta la clase.
        var servicio = (await (await c.PutAsJsonAsync($"/productos/{a.Id}", new { Clase = "Servicio" })).Content.ReadFromJsonAsync<ArticuloResp>())!;
        servicio.Tipo.Should().Be("Servicio");
        servicio.Alias.Should().Be("caja grande");
        servicio.SeVende.Should().BeFalse();
        var bien = (await (await c.PutAsJsonAsync($"/productos/{a.Id}", new { Tipo = "Bien" })).Content.ReadFromJsonAsync<ArticuloResp>())!;
        bien.Clase.Should().Be("Mercaderia");
        var materia = (await (await c.PutAsJsonAsync($"/productos/{a.Id}", new { Clase = "MateriaPrima", Tipo = "Bien" })).Content.ReadFromJsonAsync<ArticuloResp>())!;
        materia.Clase.Should().Be("MateriaPrima");

        var corta = await c.PutAsJsonAsync($"/productos/{a.Id}", new { DescripcionCorta = new string('x', 41) });
        (await CodigoErrorAsync(corta)).Should().Be("producto.descripcion_corta_larga");
    }

    [Fact]
    public async Task Busca_por_alias_codigo_de_barras_y_descripcion_corta_y_filtra_por_uso_clase_y_baja()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tomate = await CrearAsync(c, new { Nombre = "Tomate rama", Referencia = "T1", PrecioUnitario = 1m, Tipo = "Bien", Alias = "jitomate", CodigoBarras = "8412345000010" });
        var abono = await CrearAsync(c, new { Nombre = "Abono foliar", Referencia = "A1", PrecioUnitario = 1m, Tipo = "Bien", Clase = "MateriaPrima", SeVende = false, DescripcionCorta = "Foliar 5L" });
        var porte = await CrearAsync(c, new { Nombre = "Porte", Referencia = "P1", PrecioUnitario = 1m, Tipo = "Servicio", SeCompra = false });

        async Task<List<Guid>> Buscar(string q) => (await c.GetFromJsonAsync<PaginaResp>($"/productos/buscar?{q}"))!.Elementos.Select(e => e.Id).ToList();

        (await Buscar("texto=jitom")).Should().Equal(tomate.Id);
        (await Buscar("texto=8412345")).Should().Equal(tomate.Id);
        (await Buscar("texto=foliar 5")).Should().Equal(abono.Id);
        (await Buscar("uso=Venta")).Should().BeEquivalentTo([tomate.Id, porte.Id]);
        (await Buscar("uso=Compra")).Should().BeEquivalentTo([tomate.Id, abono.Id]);
        (await Buscar("clase=MateriaPrima")).Should().Equal(abono.Id);

        (await c.PostAsync($"/productos/{tomate.Id}/baja", null)).EnsureSuccessStatusCode();
        (await Buscar("texto=tomate")).Should().BeEmpty();
        (await Buscar("texto=tomate&incluirInactivos=true")).Should().Equal(tomate.Id);
        var reactivado = (await (await c.PostAsync($"/productos/{tomate.Id}/reactivar", null)).Content.ReadFromJsonAsync<BajaResp>())!;
        reactivado.Activo.Should().BeTrue();
    }

    [Fact]
    public async Task Los_documentos_nuevos_solo_admiten_articulos_activos_que_se_venden_o_se_compran()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var proveedor = (await (await c.PostAsJsonAsync("/proveedores", new { Nombre = "Proveedor Artículos SL" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var noSeVende = await CrearAsync(c, new { Nombre = "Abono", PrecioUnitario = 10m, Tipo = "Bien", SeVende = false });
        var noSeCompra = await CrearAsync(c, new { Nombre = "Servicio propio", PrecioUnitario = 10m, Tipo = "Servicio", SeCompra = false });
        var deBaja = await CrearAsync(c, new { Nombre = "Descatalogado", PrecioUnitario = 10m, Tipo = "Bien" });
        (await c.PostAsync($"/productos/{deBaja.Id}/baja", null)).EnsureSuccessStatusCode();

        var factura = await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = new[] { Linea(noSeVende.Id) } });
        factura.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoErrorAsync(factura)).Should().Be("producto.no_se_vende");
        (await factura.Content.ReadAsStringAsync()).Should().Contain("Abono");

        var presupuesto = await c.PostAsJsonAsync("/presupuestos", new { ClienteId = cliente, Lineas = new[] { Linea(noSeVende.Id) } });
        (await CodigoErrorAsync(presupuesto)).Should().Be("producto.no_se_vende");

        var pedidoVenta = await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = new[] { Linea(deBaja.Id) } });
        pedidoVenta.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoErrorAsync(pedidoVenta)).Should().Be("producto.de_baja");

        var compra = await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = proveedor,
            Lineas = new[] { new { ProductoId = noSeCompra.Id, Descripcion = "X", Cantidad = 1m, PrecioUnitario = 5m } },
        });
        (await CodigoErrorAsync(compra)).Should().Be("producto.no_se_compra");

        // Lo que se compra y no se vende sí entra en un pedido de compra; lo que se vende, en una factura.
        (await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = proveedor,
            Lineas = new[] { new { ProductoId = noSeVende.Id, Descripcion = "Abono", Cantidad = 1m, PrecioUnitario = 5m } },
        })).StatusCode.Should().Be(HttpStatusCode.Created);
        var buena = await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = new[] { Linea(noSeCompra.Id) } });
        buena.StatusCode.Should().Be(HttpStatusCode.Created, await buena.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Se_elimina_si_no_se_ha_usado_y_si_figura_en_documentos_solo_se_da_de_baja()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var libre = await CrearAsync(c, new { Nombre = "Sin usar", PrecioUnitario = 1m });
        var borrado = (await (await c.DeleteAsync(new Uri($"/productos/{libre.Id}", UriKind.Relative))).Content.ReadFromJsonAsync<BajaResp>())!;
        borrado.Eliminado.Should().BeTrue();
        (await c.GetAsync(new Uri($"/productos/{libre.Id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var usado = await CrearAsync(c, new { Nombre = "Vendido", PrecioUnitario = 10m });
        var cliente = await ClienteAsync(c);
        (await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = new[] { Linea(usado.Id) } })).StatusCode.Should().Be(HttpStatusCode.Created);

        var eliminar = await c.DeleteAsync(new Uri($"/productos/{usado.Id}", UriKind.Relative));
        eliminar.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoErrorAsync(eliminar)).Should().Be("producto.en_uso");
        (await eliminar.Content.ReadAsStringAsync()).Should().Contain("facturas");

        var baja = (await (await c.PostAsync($"/productos/{usado.Id}/baja", null)).Content.ReadFromJsonAsync<BajaResp>())!;
        baja.Activo.Should().BeFalse();
        (await c.GetFromJsonAsync<ArticuloResp>($"/productos/{usado.Id}"))!.Activo.Should().BeFalse();
    }

    [Fact]
    public async Task Las_variantes_toman_el_codigo_del_padre_y_la_plantilla_sin_variantes_deja_de_serlo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var padre = await CrearAsync(c, new { Nombre = "Camiseta", Referencia = "CAM", PrecioUnitario = 10m, Tipo = "Bien", Clase = "ProductoTerminado", SeCompra = false });
        var r = await c.PostAsJsonAsync($"/productos/{padre.Id}/variantes", new { Atributos = new[] { new { Nombre = "Talla", Valor = "M" } } });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        var variante = (await r.Content.ReadFromJsonAsync<ArticuloResp>())!;
        variante.Referencia.Should().Be("CAM-0001");
        variante.Clase.Should().Be("ProductoTerminado");
        variante.SeCompra.Should().BeFalse();
        var otra = (await (await c.PostAsJsonAsync($"/productos/{padre.Id}/variantes", new { Atributos = new[] { new { Nombre = "Talla", Valor = "L" } } }))
            .Content.ReadFromJsonAsync<ArticuloResp>())!;
        otra.Referencia.Should().Be("CAM-0002");

        var conVariantes = await c.DeleteAsync(new Uri($"/productos/{padre.Id}", UriKind.Relative));
        (await CodigoErrorAsync(conVariantes)).Should().Be("producto.en_uso");
        (await conVariantes.Content.ReadAsStringAsync()).Should().Contain("variantes");

        (await c.DeleteAsync(new Uri($"/productos/{variante.Id}", UriKind.Relative))).EnsureSuccessStatusCode();
        (await c.GetFromJsonAsync<ArticuloResp>($"/productos/{padre.Id}"))!.EsPlantilla.Should().BeTrue();
        (await c.DeleteAsync(new Uri($"/productos/{otra.Id}", UriKind.Relative))).EnsureSuccessStatusCode();
        (await c.GetFromJsonAsync<ArticuloResp>($"/productos/{padre.Id}"))!.EsPlantilla.Should().BeFalse();
        (await c.DeleteAsync(new Uri($"/productos/{padre.Id}", UriKind.Relative))).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task La_imagen_se_pone_se_lee_y_se_quita()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await CrearAsync(c, new { Nombre = "Con foto", PrecioUnitario = 1m });
        (await c.GetAsync(new Uri($"/productos/{a.Id}/imagen", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);

        byte[] png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];
        var puesta = await c.PutAsJsonAsync($"/productos/{a.Id}/imagen", new { Base64 = "data:image/png;base64," + Convert.ToBase64String(png) });
        puesta.StatusCode.Should().Be(HttpStatusCode.OK, await puesta.Content.ReadAsStringAsync());
        (await puesta.Content.ReadFromJsonAsync<ArticuloResp>())!.TieneImagen.Should().BeTrue();

        var leida = await c.GetAsync(new Uri($"/productos/{a.Id}/imagen", UriKind.Relative));
        leida.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
        (await leida.Content.ReadAsByteArrayAsync()).Should().Equal(png);

        var mala = await c.PutAsJsonAsync($"/productos/{a.Id}/imagen", new { Base64 = Convert.ToBase64String("GIF89a"u8.ToArray()) });
        (await CodigoErrorAsync(mala)).Should().Be("producto.imagen_formato");

        (await (await c.DeleteAsync(new Uri($"/productos/{a.Id}/imagen", UriKind.Relative))).Content.ReadFromJsonAsync<ArticuloResp>())!.TieneImagen.Should().BeFalse();
        (await c.GetAsync(new Uri($"/productos/{a.Id}/imagen", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Con imagen y sin usar, se elimina con ella.
        await c.PutAsJsonAsync($"/productos/{a.Id}/imagen", new { Base64 = Convert.ToBase64String(png) });
        (await c.DeleteAsync(new Uri($"/productos/{a.Id}", UriKind.Relative))).EnsureSuccessStatusCode();
    }

    [Fact]
    public async Task La_importacion_numera_los_que_no_traen_codigo_y_rechaza_codigos_repetidos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, new { Nombre = "Existente", Referencia = "IMP-1", PrecioUnitario = 1m });
        var csv = "nombre;codigo;precio\nUno;;1\nDos;imp-1;2\nTres;NUEVO;3\nCuatro;nuevo;4\nCinco;;5";

        var r = (await (await c.PostAsJsonAsync("/productos/importar", new { Contenido = csv, Previsualizar = false })).Content.ReadFromJsonAsync<ImportacionResp>())!;

        r.Importadas.Should().Be(3);
        r.Errores.Select(e => e.Fila).Should().BeEquivalentTo([3, 5]);
        r.Errores.Should().OnlyContain(e => e.Mensaje.Contains("código", StringComparison.OrdinalIgnoreCase));
        var codigos = (await c.GetFromJsonAsync<List<ArticuloResp>>("/productos"))!.Select(p => p.Referencia).ToList();
        codigos.Should().Contain(["IMP-1", "NUEVO", "1", "2"]);
    }
}
