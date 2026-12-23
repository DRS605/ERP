using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AlxorCore.Api.Comun;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using Swashbuckle.AspNetCore.Swagger;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Varias personas trabajando a la vez: cada alta se lleva su número o su código, y lo que solo puede hacerse una vez se hace una vez.
/// </summary>
public sealed class AltasALaVezTests : IClassFixture<FabricaApiPruebas>
{
    private const int Veces = 8;

    private readonly FabricaApiPruebas _fabrica;

    public AltasALaVezTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage r)
    {
        var texto = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.Should().BeTrue($"{(int)r.StatusCode} {texto}");
        return JsonDocument.Parse(texto).RootElement.Clone();
    }

    private static Task<HttpResponseMessage[]> ALaVezAsync(int veces, Func<int, Task<HttpResponseMessage>> hacer) =>
        Task.WhenAll(Enumerable.Range(1, veces).Select(i => Task.Run(() => hacer(i))));

    private static async Task<List<string>> DarDeAltaAsync(HttpClient c, string ruta, Func<int, object> cuerpo, string campo)
    {
        var dados = new List<string>();
        foreach (var r in await ALaVezAsync(Veces, i => c.PostAsJsonAsync(ruta, cuerpo(i))))
        {
            dados.Add((await LeerAsync(r)).GetProperty(campo).ToString());
        }

        dados.Should().OnlyHaveUniqueItems($"cada alta de {ruta} se lleva el suyo").And.NotContain("");
        return dados;
    }

    private static async Task<Guid> IdAsync(HttpClient c, string ruta, object cuerpo) => (await LeerAsync(await c.PostAsJsonAsync(ruta, cuerpo))).GetProperty("id").GetGuid();

    [Fact]
    public async Task Los_maestros_dados_de_alta_a_la_vez_toman_codigos_distintos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await DarDeAltaAsync(c, "/clientes", i => new { Nombre = $"Cliente {i}" }, "codigo")).Select(int.Parse).Should().BeEquivalentTo(Enumerable.Range(1, Veces));
        await DarDeAltaAsync(c, "/proveedores", i => new { Nombre = $"Proveedor {i}" }, "codigo");
        await DarDeAltaAsync(c, "/comerciales", i => new { Nombre = $"Comercial {i}" }, "codigo");
        await DarDeAltaAsync(c, "/transportistas", i => new { Nombre = $"Transportista {i}" }, "codigo");
        await DarDeAltaAsync(c, "/productos", i => new { Nombre = $"Artículo {i}", Tipo = "Bien", PrecioUnitario = 1m, CodigoIva = "IVA21" }, "referencia");
        await DarDeAltaAsync(c, "/familias", i => new { Nombre = $"Familia {i}" }, "codigo");
        await DarDeAltaAsync(c, "/formas-pago", i => new { Nombre = $"Forma {i}", GeneraVencimiento = true, DiasVencimiento = 30 }, "codigo");
    }

    [Fact]
    public async Task Los_documentos_hechos_a_la_vez_toman_numeros_distintos_y_seguidos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await IdAsync(c, "/clientes", new { Nombre = "Bar La Plaza" });
        var proveedor = await IdAsync(c, "/proveedores", new { Nombre = "Mayorista" });
        var articulo = await IdAsync(c, "/productos", new { Nombre = "Aceite", Tipo = "Bien", PrecioUnitario = 10m, PrecioCompra = 6m, CodigoIva = "IVA21" });
        object Venta(int i) => new { ClienteId = cliente, Lineas = new[] { new { ProductoId = articulo, Cantidad = (decimal)i } } };

        var presupuestos = await DarDeAltaAsync(c, "/presupuestos", Venta, "numeroCompleto");
        presupuestos.Select(n => int.Parse(n[^6..])).Should().BeEquivalentTo(Enumerable.Range(1, Veces));
        (await DarDeAltaAsync(c, "/pedidos-venta", Venta, "numero")).Select(int.Parse).Should().BeEquivalentTo(Enumerable.Range(1, Veces));
        (await DarDeAltaAsync(c, "/albaranes-venta", Venta, "numero")).Select(int.Parse).Should().BeEquivalentTo(Enumerable.Range(1, Veces));
        (await DarDeAltaAsync(c, "/facturas", Venta, "numeroCompleto")).Select(n => int.Parse(n[^6..])).Should().BeEquivalentTo(Enumerable.Range(1, Veces));
        await DarDeAltaAsync(c, "/proyectos", i => new { Nombre = $"Obra {i}", Presupuesto = 100m }, "numero");
        (await DarDeAltaAsync(c, "/compras/pedidos", i => new { ProveedorId = proveedor, Lineas = new[] { new { ProductoId = articulo, Descripcion = "Aceite", Cantidad = (decimal)i, PrecioUnitario = 6m } } }, "numero")).Select(int.Parse).Should().BeEquivalentTo(Enumerable.Range(1, Veces));
    }

    [Fact]
    public async Task Los_asientos_a_la_vez_en_una_empresa_nueva_crean_el_plan_una_sola_vez()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await DarDeAltaAsync(c, "/contabilidad/asientos", i => new
        {
            Fecha = Ayudas.Hoy,
            Concepto = $"Asiento {i}",
            Lineas = new[] { new { CuentaCodigo = "430", Debe = 10m, Haber = 0m }, new { CuentaCodigo = "705", Debe = 0m, Haber = 10m } },
        }, "numero");
    }

    [Fact]
    public async Task El_mismo_codigo_escrito_por_varios_a_la_vez_es_del_primero_y_a_los_demas_se_les_dice()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        foreach (var (ruta, cuerpo) in new (string, object)[]
        {
            ("/clientes", new { Nombre = "Bar La Plaza", Codigo = "0050" }),
            ("/productos", new { Nombre = "Aceite", Referencia = "ACE-1", Tipo = "Bien", PrecioUnitario = 1m, CodigoIva = "IVA21" }),
            ("/centros-coste", new { Codigo = "TAL", Nombre = "Taller", Activo = true }),
        })
        {
            var respuestas = await ALaVezAsync(Veces, _ => c.PostAsJsonAsync(ruta, cuerpo));
            respuestas.Count(r => r.IsSuccessStatusCode).Should().Be(1, ruta);
            foreach (var r in respuestas.Where(r => !r.IsSuccessStatusCode))
            {
                r.StatusCode.Should().BeOneOf([HttpStatusCode.BadRequest, HttpStatusCode.Conflict], ruta);
                JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("title").GetString().Should().Contain("código");
            }
        }
    }

    [Fact]
    public async Task El_mismo_pedido_de_compra_no_se_recibe_ni_se_factura_dos_veces_a_la_vez()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await IdAsync(c, "/proveedores", new { Nombre = "Mayorista", NifFiscal = Ayudas.GenerarNif() });
        var articulo = await IdAsync(c, "/productos", new { Nombre = "Aceite", Tipo = "Bien", PrecioUnitario = 10m, PrecioCompra = 6m, CodigoIva = "IVA21" });
        var pedido = await LeerAsync(await c.PostAsJsonAsync("/compras/pedidos",
            new { ProveedorId = proveedor, Lineas = new[] { new { ProductoId = articulo, Descripcion = "Aceite", Cantidad = 5m, PrecioUnitario = 6m } } }));
        var id = pedido.GetProperty("id").GetGuid();
        (await c.PostAsync(new Uri($"/compras/pedidos/{id}/confirmar", UriKind.Relative), null)).EnsureSuccessStatusCode();

        var linea = pedido.GetProperty("lineas")[0].GetProperty("id").GetGuid();
        var recepciones = await ALaVezAsync(4, _ => c.PostAsJsonAsync($"/compras/pedidos/{id}/recibir", new { Lineas = new[] { new { LineaPedidoId = linea, Cantidad = 5m } } }));
        recepciones.Count(r => r.IsSuccessStatusCode).Should().Be(1);
        recepciones.Should().NotContain(r => (int)r.StatusCode >= 500);

        var facturas = await ALaVezAsync(4, _ => c.PostAsJsonAsync($"/compras/pedidos/{id}/facturar", new { CodigoIva = "IVA21", PorcentajeIrpf = 0m }));
        facturas.Count(r => r.IsSuccessStatusCode).Should().Be(1);
        (await c.GetFromJsonAsync<JsonElement>("/gastos")).GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task El_mismo_recibo_no_va_en_dos_remesas_hechas_a_la_vez()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/empresas/actual/cobro", new { Iban = "ES9121000418450200051332", IdentificadorAcreedor = "ES97000B12345678" })).EnsureSuccessStatusCode();
        var forma = await IdAsync(c, "/formas-pago", new { Nombre = "Recibo a 30 días", GeneraVencimiento = true, DiasVencimiento = 30 });
        var cliente = await IdAsync(c, "/clientes", new { Nombre = "Almacenes Turia SL", NifFiscal = "B12345674", Iban = "ES7620770024003102575766", MandatoReferencia = "MND-77", MandatoFecha = "2025-01-10" });
        var factura = await IdAsync(c, "/facturas",
            new { ClienteId = cliente, FormaPagoId = forma, Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 300m, CodigoIva = "IVA21" } } });

        var remesas = await ALaVezAsync(4, _ => c.PostAsJsonAsync("/tesoreria/remesa", new { FacturaIds = new[] { factura } }));
        remesas.Count(r => r.IsSuccessStatusCode).Should().Be(1);
        foreach (var r in remesas.Where(r => !r.IsSuccessStatusCode))
        {
            (await r.Content.ReadAsStringAsync()).Should().Contain("ya est");
        }
    }

    [Fact]
    public async Task Lo_que_nadie_ha_previsto_se_explica()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        using var roto = new StringContent("{ \"Nombre\": ", System.Text.Encoding.UTF8, "application/json");
        var mal = await c.PostAsync(new Uri("/clientes", UriKind.Relative), roto);
        mal.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        mal.Content.Headers.ContentType!.MediaType.Should().Be("application/problem+json");
        (await mal.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("title").GetString().Should().StartWith("Los datos enviados no se entienden");

        MiddlewareErrores.Explicar(Repetido("ux_pedido_venta_empresa_ejercicio_numero"), "R1").Should().Be((StatusCodes.Status409Conflict, "registro.repetido", "Otra persona acaba de usar ese número. Vuelve a guardar."));
        MiddlewareErrores.Explicar(new InvalidOperationException("fuera", Repetido("ux_cliente_grupo_codigo")), "R1").Mensaje.Should().Contain("código");
        MiddlewareErrores.Explicar(Repetido("ux_zona_reparto_grupo_nombre"), "R1").Mensaje.Should().Contain("nombre");
        MiddlewareErrores.Explicar(new NpgsqlException("sin conexión"), "R1").Estado.Should().Be(StatusCodes.Status503ServiceUnavailable);
        MiddlewareErrores.Explicar(new InvalidOperationException("raro"), "R1").Should().Match<(int Estado, string Codigo, string Mensaje)>(e => e.Estado == 500 && e.Mensaje.Contains("R1") && !e.Mensaje.Contains("raro"));
    }

    [Fact]
    public void La_descripcion_de_la_API_se_puede_generar()
    {
        using var ambito = _fabrica.Services.CreateScope();
        ambito.ServiceProvider.GetRequiredService<ISwaggerProvider>().GetSwagger("v1").Paths.Count.Should().BeGreaterThan(300);
    }

    private static PostgresException Repetido(string indice) => new("duplicado", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation, constraintName: indice);
}
