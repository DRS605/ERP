using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Multiproveedor: un artículo puede comprarse a varios proveedores con su propio precio y plazo, y la
/// reposición recomienda el mejor según el criterio (precio o plazo).
/// </summary>
public sealed class MultiproveedorEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public MultiproveedorEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ReposResp(Guid ProductoId, decimal CantidadSugerida, Guid? ProveedorRecomendadoId, string? ProveedorRecomendado,
        decimal PrecioRecomendado, int PlazoRecomendado, string Criterio, string UnidadCompra, decimal FactorCompra, decimal CantidadCompra, decimal PrecioUnidadCompra);
    private sealed record PrecioResp(DateOnly Desde, DateOnly? Hasta, decimal CantidadDesde, decimal Precio, decimal Descuento, decimal Descuento2, decimal? PvpRecomendado,
        decimal Neto, bool Vigente, string Origen);
    private sealed record ProvResp(Guid ProveedorId, bool Habitual, bool Activo, string? ReferenciaProveedor, string? DescripcionProveedor, string UnidadPedido, decimal CantidadMinima,
        decimal Multiplo, int PlazoEntregaDias, string UnidadPrecio, decimal PrecioPor, string Divisa, string? Observaciones, List<PrecioResp> Precios, decimal? PrecioCompra, decimal? PrecioCompraEuros);

    private async Task<(HttpClient cli, Guid prod, Guid provA, Guid provB)> PrepararAsync()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var provA = (await (await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Rápido SL" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var provB = (await (await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Barato SL" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var prod = (await (await cli.PostAsJsonAsync("/productos", new
        {
            Nombre = "Caja", Referencia = "CAJ-1", PrecioUnitario = 2m, PrecioCompra = 1m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true,
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        // Stock de seguridad > 0 para que el artículo aparezca en la reposición sin ventas.
        (await cli.PutAsJsonAsync($"/productos/{prod}/niveles-stock", new { Minimo = 0m, Maximo = 0m, PlazoEntregaDias = 0, StockSeguridad = 5m }))
            .StatusCode.Should().Be(HttpStatusCode.NoContent);
        return (cli, prod, provA, provB);
    }

    [Fact]
    public async Task Guarda_proveedores_y_recomienda_el_mas_barato_por_defecto()
    {
        var (cli, prod, provA, provB) = await PrepararAsync();

        (await cli.PutAsJsonAsync($"/productos/{prod}/proveedores", new
        {
            Proveedores = new[]
            {
                new { ProveedorId = provA, PrecioCompra = 5m, PlazoEntregaDias = 2, ReferenciaProveedor = "R-100", CantidadMinima = 0m },
                new { ProveedorId = provB, PrecioCompra = 4m, PlazoEntregaDias = 10, ReferenciaProveedor = (string?)null, CantidadMinima = 0m },
            },
        })).StatusCode.Should().Be(HttpStatusCode.OK);

        var rep = await cli.GetFromJsonAsync<List<ReposResp>>("/productos/reposicion");
        var fila = rep!.Single(r => r.ProductoId == prod);
        fila.Criterio.Should().Be("precio");
        fila.ProveedorRecomendadoId.Should().Be(provB);   // el más barato
        fila.PrecioRecomendado.Should().Be(4m);
    }

    [Fact]
    public async Task Por_plazo_recomienda_el_mas_rapido()
    {
        var (cli, prod, provA, provB) = await PrepararAsync();
        await cli.PutAsJsonAsync($"/productos/{prod}/proveedores", new
        {
            Proveedores = new[]
            {
                new { ProveedorId = provA, PrecioCompra = 5m, PlazoEntregaDias = 2, CantidadMinima = 0m },
                new { ProveedorId = provB, PrecioCompra = 4m, PlazoEntregaDias = 10, CantidadMinima = 0m },
            },
        });

        var rep = await cli.GetFromJsonAsync<List<ReposResp>>("/productos/reposicion?criterio=plazo");
        var fila = rep!.Single(r => r.ProductoId == prod);
        fila.Criterio.Should().Be("plazo");
        fila.ProveedorRecomendadoId.Should().Be(provA);   // el más rápido
        fila.PlazoRecomendado.Should().Be(2);
    }

    [Fact]
    public async Task Rechaza_un_proveedor_inexistente()
    {
        var (cli, prod, provA, _) = await PrepararAsync();
        var r = await cli.PutAsJsonAsync($"/productos/{prod}/proveedores", new
        {
            Proveedores = new[] { new { ProveedorId = Guid.NewGuid(), PrecioCompra = 5m, PlazoEntregaDias = 2, CantidadMinima = 0m } },
        });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Rechaza_proveedores_duplicados()
    {
        var (cli, prod, provA, _) = await PrepararAsync();
        var r = await cli.PutAsJsonAsync($"/productos/{prod}/proveedores", new
        {
            Proveedores = new[]
            {
                new { ProveedorId = provA, PrecioCompra = 5m, PlazoEntregaDias = 2, CantidadMinima = 0m },
                new { ProveedorId = provA, PrecioCompra = 4m, PlazoEntregaDias = 3, CantidadMinima = 0m },
            },
        });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private static async Task<List<ProvResp>> ProveedoresAsync(HttpClient cli, Guid prod) =>
        (await cli.GetFromJsonAsync<List<ProvResp>>($"/productos/{prod}/proveedores"))!;

    private static async Task<List<ProvResp>> GuardarAsync(HttpClient cli, Guid prod, params object[] proveedores)
    {
        var r = await cli.PutAsJsonAsync($"/productos/{prod}/proveedores", new { Proveedores = proveedores });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<List<ProvResp>>())!;
    }

    private static async Task<string?> CodigoErrorAsync(HttpClient cli, Guid prod, params object[] proveedores)
    {
        var r = await cli.PutAsJsonAsync($"/productos/{prod}/proveedores", new { Proveedores = proveedores });
        r.IsSuccessStatusCode.Should().BeFalse();
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString();
    }

    // La caja de 12 y el palé de 40 cajas.
    private static async Task ConUnidadesAsync(HttpClient cli, Guid prod) =>
        (await cli.PutAsJsonAsync($"/productos/{prod}", new
        {
            Unidades = new object[] { new { Unidad = "caja", Cantidad = 12m }, new { Unidad = "palé", Cantidad = 40m, EnUnidad = "caja" } }, UnidadCompra = "caja",
        })).StatusCode.Should().Be(HttpStatusCode.OK);

    private static DateOnly Hoy => DateOnly.FromDateTime(DateTime.UtcNow);

    [Fact]
    public async Task Guarda_todas_las_condiciones_y_lo_que_no_se_envia_no_cambia()
    {
        var (cli, prod, provA, provB) = await PrepararAsync();
        await ConUnidadesAsync(cli, prod);
        (await cli.PutAsJsonAsync($"/productos/{prod}", new { ProveedorHabitualId = provB })).StatusCode.Should().Be(HttpStatusCode.OK);
        await GuardarAsync(cli, prod,
            new
            {
                ProveedorId = provA, ReferenciaProveedor = "R-1", DescripcionProveedor = "Caja kraft", UnidadPedido = "Palet", CantidadMinima = 2m, Multiplo = 1m, PlazoEntregaDias = 4,
                UnidadPrecio = "caja", PrecioPor = 10m, Observaciones = "Pedir los lunes",
                Precios = new object[]
                {
                    new { Desde = Hoy.AddYears(-1), Precio = 200m },
                    new { Desde = Hoy.AddDays(-10), Precio = 240m, Descuento = 10m, Descuento2 = 5m, PvpRecomendado = 4.5m },
                    new { Desde = Hoy.AddDays(-10), Precio = 220m, CantidadDesde = 5m },
                    new { Desde = Hoy.AddDays(30), Precio = 260m },
                },
            },
            new { ProveedorId = provB, PrecioCompra = 1.5m });

        var leidos = await ProveedoresAsync(cli, prod);
        leidos.Select(p => (p.ProveedorId, p.Habitual)).Should().Equal((provB, true), (provA, false)); // el habitual, el primero
        var a = leidos[1];
        (a.ReferenciaProveedor, a.DescripcionProveedor, a.UnidadPedido, a.CantidadMinima, a.Multiplo, a.PlazoEntregaDias, a.UnidadPrecio, a.PrecioPor, a.Divisa, a.Activo, a.Observaciones)
            .Should().Be(("R-1", "Caja kraft", "palé", 2m, 1m, 4, "caja", 10m, "EUR", true, "Pedir los lunes"));
        a.Precios.Select(p => (p.Desde, p.CantidadDesde, p.Precio, p.Neto, p.Vigente)).Should().Equal(
            (Hoy.AddDays(30), 0m, 260m, 260m, false),
            (Hoy.AddDays(-10), 0m, 240m, 205.2m, true),
            (Hoy.AddDays(-10), 5m, 220m, 220m, true),
            (Hoy.AddYears(-1), 0m, 200m, 200m, false));
        a.PrecioCompra.Should().Be(1.71m); // 205,20 € / 10 cajas / 12 ud
        a.PrecioCompraEuros.Should().Be(1.71m);

        // De quien ya está solo cambia lo que se envía, y el que no viene se quita.
        var despues = (await GuardarAsync(cli, prod, new { ProveedorId = provA, PlazoEntregaDias = 6 })).Single();
        despues.Should().BeEquivalentTo(a with { PlazoEntregaDias = 6 });

        // El precio suelto vale desde hoy y conserva lo anterior: 2 €/ud son 240 € cada 10 cajas.
        despues = (await GuardarAsync(cli, prod, new { ProveedorId = provA, PrecioCompra = 2m })).Single();
        despues.PrecioCompra.Should().Be(2m);
        despues.Precios.Where(p => p.Vigente).Select(p => (p.Desde, p.CantidadDesde, p.Precio, p.Descuento)).Should().Equal((Hoy, 0m, 240m, 0m), (Hoy, 5m, 220m, 0m));
        despues.Precios.Should().HaveCount(6);
    }

    [Fact]
    public async Task La_reposicion_pide_en_la_unidad_del_proveedor_con_su_minimo_y_el_precio_de_esa_cantidad()
    {
        var (cli, prod, provA, provB) = await PrepararAsync();
        await ConUnidadesAsync(cli, prod);
        await GuardarAsync(cli, prod,
            new { ProveedorId = provA, CantidadMinima = 3m, Multiplo = 2m, UnidadPrecio = "caja", Precios = new object[] { new { Desde = Hoy, Precio = 12m }, new { Desde = Hoy, Precio = 9m, CantidadDesde = 4m } } },
            new { ProveedorId = provB, PrecioCompra = 0.8m },
            new { ProveedorId = (await (await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Sin servicio SL" })).Content.ReadFromJsonAsync<IdResp>())!.Id, PrecioCompra = 0.1m, Activo = false });

        var fila = (await cli.GetFromJsonAsync<List<ReposResp>>("/productos/reposicion"))!.Single(r => r.ProductoId == prod);
        fila.ProveedorRecomendadoId.Should().Be(provA); // 9 € / 12 = 0,75 € pidiendo 4 cajas; el que ya no se usa no cuenta
        (fila.UnidadCompra, fila.FactorCompra, fila.CantidadCompra, fila.PrecioRecomendado, fila.PrecioUnidadCompra).Should().Be(("caja", 12m, 4m, 0.75m, 9m));
    }

    [Fact]
    public async Task El_precio_en_otra_divisa_se_compara_en_euros_con_el_cambio_de_hoy()
    {
        var (cli, prod, provA, provB) = await PrepararAsync();
        var guardados = await GuardarAsync(cli, prod, new { ProveedorId = provA, PrecioCompra = 1m, Divisa = "usd" }, new { ProveedorId = provB, PrecioCompra = 0.95m });
        var dolares = guardados.Single(p => p.ProveedorId == provA);
        (dolares.Divisa, dolares.PrecioCompra, dolares.PrecioCompraEuros).Should().Be(("USD", 1m, null)); // sin tipo de cambio no se sabe
        (await cli.GetFromJsonAsync<List<ReposResp>>("/productos/reposicion"))!.Single(r => r.ProductoId == prod).ProveedorRecomendadoId.Should().Be(provB);

        (await cli.PostAsJsonAsync("/tipos-cambio", new { Divisa = "USD", Fecha = Hoy, TasaEur = 0.9m })).StatusCode.Should().Be(HttpStatusCode.Created);
        (await ProveedoresAsync(cli, prod)).Single(p => p.ProveedorId == provA).PrecioCompraEuros.Should().Be(0.9m);
        var fila = (await cli.GetFromJsonAsync<List<ReposResp>>("/productos/reposicion"))!.Single(r => r.ProductoId == prod);
        (fila.ProveedorRecomendadoId, fila.PrecioRecomendado).Should().Be((provA, 0.9m));
        (await CodigoErrorAsync(cli, prod, new { ProveedorId = provA, Divisa = "XXX" })).Should().Be("proveedores.divisa_no_valida");
    }

    [Fact]
    public async Task Las_condiciones_siguen_a_las_unidades_del_articulo()
    {
        var (cli, prod, provA, _) = await PrepararAsync();
        await ConUnidadesAsync(cli, prod);
        await GuardarAsync(cli, prod, new { ProveedorId = provA, UnidadPedido = "caja", CantidadMinima = 2m, UnidadPrecio = "caja", Precios = new object[] { new { Desde = Hoy, Precio = 12m } } });
        (await CodigoErrorAsync(cli, prod, new { ProveedorId = provA, UnidadPedido = "saco" })).Should().Be("proveedores.unidad_desconocida");

        // La unidad cambia de nombre en su maestro.
        var caja = (await cli.GetFromJsonAsync<List<JsonElement>>("/unidades-medida"))!.Single(u => u.GetProperty("codigo").GetString() == "caja").GetProperty("id").GetGuid();
        (await cli.PutAsJsonAsync($"/unidades-medida/{caja}", new { Codigo = "cajón" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var p = (await ProveedoresAsync(cli, prod)).Single();
        (p.UnidadPedido, p.UnidadPrecio, p.PrecioCompra).Should().Be(("cajón", "cajón", 1m));

        // El artículo deja de usarla: cuesta lo mismo, dicho en la base.
        (await cli.PutAsJsonAsync($"/productos/{prod}", new { Unidades = Array.Empty<object>(), UnidadCompra = (string?)null })).StatusCode.Should().Be(HttpStatusCode.OK);
        p = (await ProveedoresAsync(cli, prod)).Single();
        (p.UnidadPedido, p.CantidadMinima, p.UnidadPrecio, p.PrecioPor, p.PrecioCompra).Should().Be(("ud", 24m, "ud", 12m, 1m));
    }

    [Fact]
    public async Task Un_proveedor_de_baja_se_conserva_donde_estaba_pero_no_se_anade_ni_se_recomienda()
    {
        var (cli, prod, provA, provB) = await PrepararAsync();
        await GuardarAsync(cli, prod, new { ProveedorId = provA, PrecioCompra = 1m });
        (await cli.PostAsync($"/proveedores/{provA}/baja", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await cli.PostAsync($"/proveedores/{provB}/baja", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        (await CodigoErrorAsync(cli, prod, new { ProveedorId = provA }, new { ProveedorId = provB })).Should().Be("proveedores.proveedor_de_baja");
        (await GuardarAsync(cli, prod, new { ProveedorId = provA, PlazoEntregaDias = 3 })).Single().PrecioCompra.Should().Be(1m);
        (await cli.GetFromJsonAsync<List<ReposResp>>("/productos/reposicion"))!.Single(r => r.ProductoId == prod).ProveedorRecomendadoId.Should().BeNull();
    }

    [Fact]
    public async Task Las_variantes_nuevas_llevan_los_proveedores_de_su_plantilla()
    {
        var (cli, prod, provA, _) = await PrepararAsync();
        await GuardarAsync(cli, prod, new { ProveedorId = provA, PrecioCompra = 1.2m, ReferenciaProveedor = "R-9", PlazoEntregaDias = 5 });
        var alta = await cli.PostAsJsonAsync($"/productos/{prod}/variantes", new { Atributos = new[] { new { Nombre = "Talla", Valor = "M" } } });
        alta.IsSuccessStatusCode.Should().BeTrue(await alta.Content.ReadAsStringAsync());
        var p = (await ProveedoresAsync(cli, (await alta.Content.ReadFromJsonAsync<IdResp>())!.Id)).Single();
        (p.ProveedorId, p.PrecioCompra, p.PlazoEntregaDias, p.ReferenciaProveedor).Should().Be((provA, 1.2m, 5, null));
    }

    [Fact]
    public async Task Otro_grupo_no_ve_los_proveedores_del_articulo()
    {
        var (cli, prod, provA, _) = await PrepararAsync();
        await GuardarAsync(cli, prod, new { ProveedorId = provA, PrecioCompra = 1m });
        var (otro, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await otro.GetAsync(new Uri($"/productos/{prod}/proveedores", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
