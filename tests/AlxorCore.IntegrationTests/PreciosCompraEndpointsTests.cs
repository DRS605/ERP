using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AlxorCore.Api.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Precios de compra de todos los artículos: el informe, el cambio en bloque y la tarifa que manda el proveedor.</summary>
public sealed class PreciosCompraEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private static readonly DateOnly Hoy = DateOnly.FromDateTime(DateTime.UtcNow);

    private readonly FabricaApiPruebas _fabrica;

    public PreciosCompraEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record TramoResp(decimal CantidadDesde, decimal Precio, decimal Descuento, decimal Descuento2, decimal Neto);
    private sealed record PrecioResp(Guid ProductoId, string? Referencia, string Articulo, string Proveedor, bool Habitual, string? ReferenciaProveedor, string UnidadPrecio, decimal PrecioPor,
        List<TramoResp> Tramos, DateOnly? Desde, DateOnly? Hasta, string? Origen, string? Documento, decimal? PrecioBase, decimal? AnteriorBase, decimal? Variacion, bool FaltaCambio, bool Mejor,
        string? MasBarato, decimal? Diferencia, DateOnly? ProximoDesde, decimal? ProximoNeto);
    private sealed record GrupoResp(string Clave, string Nombre, List<PrecioResp> Precios);
    private sealed record ResumenResp(int Precios, int Articulos, int Proveedores, int Suben, int Bajan, int HayMasBarato, int Terminan, int Antiguos, int SinPrecio, int ConPrecioFuturo);
    private sealed record InformeResp(DateOnly Dia, List<string> Filtros, List<GrupoResp> Grupos, ResumenResp Resumen);
    private sealed record DescResp(decimal Precio, decimal Descuento, decimal Descuento2, decimal Neto);
    private sealed record TramoCambiadoResp(decimal CantidadDesde, DescResp Antes, DescResp Despues);
    private sealed record CambioResp(Guid ProductoId, string Articulo, DateOnly? Desde, List<TramoCambiadoResp> Tramos, List<string> Avisos, string? Error);
    private sealed record ModificadosResp(List<CambioResp> Lineas, int Cambian, int ConError, int CostesFicha, bool Aplicado);
    private sealed record ColumnaResp(int Indice, string Nombre, string? Ejemplo);
    private sealed record LineaResp(int Fila, string? Codigo, string Estado, Guid? ProductoId, string? Articulo, string? Unidad, decimal PrecioPor, decimal CantidadDesde, decimal? Anterior, decimal? Nuevo,
        decimal? Variacion, DateOnly? Desde, List<string> Avisos);
    private sealed record AusenteResp(Guid ProductoId, string Articulo);
    private sealed record TarifaResp(List<LineaResp> Lineas, List<AusenteResp> NoVienen, int CostesFicha, bool Aplicada);
    private sealed record LecturaResp(List<ColumnaResp> Columnas, Dictionary<string, int> Mapa, string? Falta, TarifaResp? Tarifa);
    private sealed record PrecioFichaResp(DateOnly Desde, decimal CantidadDesde, decimal Precio, decimal Descuento, decimal Descuento2, decimal? PvpRecomendado, string Origen, string? Documento);
    private sealed record CondResp(Guid ProveedorId, string? ReferenciaProveedor, string? DescripcionProveedor, string UnidadPedido, decimal CantidadMinima, int PlazoEntregaDias, string UnidadPrecio,
        decimal PrecioPor, List<PrecioFichaResp> Precios);
    private sealed record ProductoResp(decimal PrecioCompra);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<string?> CodigoAsync(HttpResponseMessage r) =>
        JsonDocument.Parse(await r.Content.ReadAsStringAsync()).RootElement.GetProperty("codigo").GetString();

    private static async Task<Guid> ProveedorAsync(HttpClient c, string nombre) =>
        (await LeerAsync<IdResp>(await c.PostAsJsonAsync("/proveedores", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif() }))).Id;

    private static async Task<Guid> ArticuloAsync(HttpClient c, string codigo, string nombre, Guid? habitual = null, string? barras = null, decimal coste = 1m) =>
        (await LeerAsync<IdResp>(await c.PostAsJsonAsync("/productos", new
        {
            Referencia = codigo, Nombre = nombre, PrecioUnitario = 6m, PrecioCompra = coste, CodigoIva = "IVA21", Tipo = "Bien", Unidad = "ud", UnidadCompra = "caja", FactorCompra = 10m,
            ProveedorHabitualId = habitual, CodigoBarras = barras,
        }))).Id;

    private static async Task CondicionesAsync(HttpClient c, Guid articulo, params object[] proveedores) => await LeerAsync<JsonElement>(await c.PutAsJsonAsync($"/productos/{articulo}/proveedores", new { Proveedores = proveedores }));

    private static async Task<CondResp> CondicionesDeAsync(HttpClient c, Guid articulo, Guid proveedor) =>
        (await c.GetFromJsonAsync<List<CondResp>>($"/productos/{articulo}/proveedores"))!.Single(p => p.ProveedorId == proveedor);

    private static object Precio(DateOnly desde, decimal precio, decimal cantidad = 0m, DateOnly? hasta = null, decimal dto = 0m) =>
        new { Desde = desde, Precio = precio, CantidadDesde = cantidad, Hasta = hasta, Descuento = dto };

    private static async Task<InformeResp> InformeAsync(HttpClient c, string consulta = "") => (await c.GetFromJsonAsync<InformeResp>($"/informes/precios-compra{consulta}"))!;

    private static string Texto(string csv) => Convert.ToBase64String(Encoding.UTF8.GetBytes(csv));

    private static async Task<LecturaResp> ImportarAsync(HttpClient c, Guid proveedor, string base64, bool previsualizar = true, DateOnly? desde = null, bool anadir = true, bool coste = false, object? mapa = null) =>
        await LeerAsync<LecturaResp>(await c.PostAsJsonAsync("/precios-compra/importar", new
        {
            ProveedorId = proveedor, Nombre = "Tarifa 2027.xlsx", ContenidoBase64 = base64, Previsualizar = previsualizar, Desde = desde, AnadirNuevos = anadir, CosteFicha = coste, Mapa = mapa,
        }));

    [Fact]
    public async Task El_informe_compara_proveedores_y_dice_lo_que_ha_cambiado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var caro = await ProveedorAsync(c, "Suministros Caros SL");
        var barato = await ProveedorAsync(c, "Almacenes Baratos SL");
        var tornillo = await ArticuloAsync(c, "TOR", "Tornillo", caro);
        var tuerca = await ArticuloAsync(c, "TUE", "Tuerca", barato);
        await CondicionesAsync(c, tornillo,
            new { ProveedorId = caro, ReferenciaProveedor = "T-1", Precios = new[] { Precio(Hoy.AddDays(-60), 2m), Precio(Hoy.AddDays(-10), 2.2m), Precio(Hoy.AddDays(-10), 2m, 5m) } },
            new { ProveedorId = barato, UnidadPrecio = "caja", Precios = new[] { Precio(Hoy.AddDays(-5), 20m), Precio(Hoy.AddDays(30), 25m) } });
        await CondicionesAsync(c, tuerca, new { ProveedorId = barato, Precios = new[] { Precio(Hoy.AddDays(-400), 1m) } }, new { ProveedorId = caro });

        var porArticulo = await InformeAsync(c, "?agrupar=Articulo");
        var (primero, segundo) = (porArticulo.Grupos[0].Precios[0], porArticulo.Grupos[0].Precios[1]);
        porArticulo.Grupos[0].Nombre.Should().Be("TOR · Tornillo");
        (primero.Proveedor, primero.PrecioBase, primero.Mejor, primero.ProximoDesde, primero.ProximoNeto).Should().Be(("Almacenes Baratos SL", 2m, true, Hoy.AddDays(30), 25m));
        (segundo.Proveedor, segundo.PrecioBase, segundo.AnteriorBase, segundo.Variacion, segundo.MasBarato, segundo.Diferencia, segundo.Mejor).Should()
            .Be(("Suministros Caros SL", 2.2m, 2m, 10m, "Almacenes Baratos SL", 10m, false));
        segundo.Tramos.Select(t => t.Neto).Should().Equal(2.2m, 2m);
        porArticulo.Resumen.Should().Be(new ResumenResp(4, 2, 2, 1, 0, 1, 0, 1, 1, 1));

        // Uno solo sigue comparándose con los demás.
        var suyo = await InformeAsync(c, $"?proveedor={caro}&situacion=HayMasBarato");
        suyo.Grupos.Single().Precios.Single().Articulo.Should().Be("Tornillo");
        suyo.Filtros.Should().Equal("Proveedor: Suministros Caros SL", "Otro proveedor lo da más barato");
        (await InformeAsync(c, $"?texto=t-1")).Resumen.Precios.Should().Be(1);
        (await InformeAsync(c, $"?soloHabituales=true")).Resumen.Precios.Should().Be(2);
        (await InformeAsync(c, $"?dia={Hoy.AddDays(-30):yyyy-MM-dd}&proveedor={caro}")).Grupos.Single().Precios.Single(p => p.Articulo == "Tornillo").PrecioBase.Should().Be(2m);
        (await c.GetAsync($"/informes/precios-compra?proveedor={Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        var pdf = await c.GetAsync("/informes/precios-compra/pdf?agrupar=Articulo");
        Encoding.ASCII.GetString(await pdf.Content.ReadAsByteArrayAsync(), 0, 4).Should().Be("%PDF");
    }

    [Fact]
    public async Task Los_precios_se_cambian_en_bloque_y_antes_se_ve_como_quedan()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c, "Ferretería SL");
        var tornillo = await ArticuloAsync(c, "TOR", "Tornillo", proveedor);
        var tuerca = await ArticuloAsync(c, "TUE", "Tuerca", proveedor);
        var arandela = await ArticuloAsync(c, "ARA", "Arandela", proveedor);
        await CondicionesAsync(c, tornillo, new { ProveedorId = proveedor, Precios = new[] { Precio(Hoy.AddDays(-60), 2.02m, dto: 10m), Precio(Hoy.AddDays(-60), 1.9m, 5m, dto: 10m) } });
        await CondicionesAsync(c, tuerca, new { ProveedorId = proveedor, Precios = new[] { Precio(Hoy.AddDays(-60), 1m), Precio(Hoy.AddDays(-1), 0.8m, hasta: Hoy.AddDays(9)) } });
        await CondicionesAsync(c, arandela, new { ProveedorId = proveedor });
        object Cambio(bool previsualizar) => new
        {
            Condiciones = new[] { tornillo, tuerca, arandela }.Select(id => new { ProductoId = id, ProveedorId = proveedor }), Modo = "Porcentaje", Valor = 10m, Desde = Hoy, Redondeo = 0.05m, CosteFicha = true,
            Previsualizar = previsualizar,
        };

        var previo = await LeerAsync<ModificadosResp>(await c.PostAsJsonAsync("/precios-compra/modificar", Cambio(true)));
        (previo.Cambian, previo.ConError, previo.Aplicado).Should().Be((2, 1, false));
        previo.Lineas.Select(l => l.Articulo).Should().Equal("Arandela", "Tornillo", "Tuerca");
        previo.Lineas[0].Error.Should().NotBeNull();
        previo.Lineas[1].Tramos.Select(t => (t.Antes.Precio, t.Despues.Precio, t.Despues.Neto)).Should().Equal((2.02m, 2.2m, 1.98m), (1.9m, 2.1m, 1.89m));
        // La oferta en curso se respeta: sube la tarifa cuando acabe.
        (previo.Lineas[2].Desde, previo.Lineas[2].Tramos.Single().Antes.Precio).Should().Be((Hoy.AddDays(10), 1m));
        previo.Lineas[2].Avisos.Should().ContainSingle().Which.Should().StartWith("Está de oferta hasta");
        (await CondicionesDeAsync(c, tornillo, proveedor)).Precios.Should().HaveCount(2);

        var hecho = await LeerAsync<ModificadosResp>(await c.PostAsJsonAsync("/precios-compra/modificar", Cambio(false)));
        // El coste de la ficha pasa a ser el del tornillo de hoy y el de la tuerca, que sigue de oferta.
        (hecho.Aplicado, hecho.CostesFicha).Should().Be((true, 2));
        (await c.GetFromJsonAsync<ProductoResp>($"/productos/{tornillo}"))!.PrecioCompra.Should().Be(1.98m);
        (await c.GetFromJsonAsync<ProductoResp>($"/productos/{tuerca}"))!.PrecioCompra.Should().Be(0.8m);
        (await CondicionesDeAsync(c, tornillo, proveedor)).Precios.Where(p => p.Desde == Hoy).Select(p => (p.CantidadDesde, p.Precio, p.Descuento, p.Origen)).Should()
            .Equal((0m, 2.2m, 10m, "Modificacion"), (5m, 2.1m, 10m, "Modificacion"));

        var malo = await c.PostAsJsonAsync("/precios-compra/modificar", new { Condiciones = new[] { new { ProductoId = tornillo, ProveedorId = proveedor } }, Modo = "Importe", Valor = 0m, Desde = Hoy });
        (await CodigoAsync(malo)).Should().Be("precios.sin_cambio");
        var oferta = await LeerAsync<ModificadosResp>(await c.PostAsJsonAsync("/precios-compra/modificar", new
        {
            Condiciones = new[] { new { ProductoId = tornillo, ProveedorId = proveedor } }, Modo = "Descuentos", Valor = 50m, Valor2 = 10m, Desde = Hoy.AddDays(1), Hasta = Hoy.AddDays(5), Previsualizar = false,
        }));
        oferta.Lineas.Single().Tramos[0].Despues.Should().Be(new DescResp(2.2m, 50m, 10m, 0.99m));
        (await InformeAsync(c, $"?dia={Hoy.AddDays(6):yyyy-MM-dd}&texto=TOR")).Grupos.Single().Precios.Single().PrecioBase.Should().Be(1.98m);
    }

    [Fact]
    public async Task La_tarifa_del_proveedor_se_lee_por_sus_codigos_y_dice_lo_que_cambia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c, "Ferretería SL");
        var tornillo = await ArticuloAsync(c, "TOR", "Tornillo", proveedor);
        var tuerca = await ArticuloAsync(c, "TUE", "Tuerca", barras: "8412345678905");
        var arandela = await ArticuloAsync(c, "ARA", "Arandela", proveedor);
        await CondicionesAsync(c, tornillo, new { ProveedorId = proveedor, ReferenciaProveedor = "F-100", PlazoEntregaDias = 4, Precios = new[] { Precio(Hoy.AddDays(-60), 0.02m, dto: 25m) } });
        await CondicionesAsync(c, arandela, new { ProveedorId = proveedor, ReferenciaProveedor = "F-300", Precios = new[] { Precio(Hoy.AddDays(-60), 1m) } });

        // Con membrete, un rótulo entre las filas y precios por mil unidades.
        var fichero = ImportacionExcelEndpointsTests.XlsxBase64(
        [
            ["FERRETERÍA SL"],
            ["Tarifa 2027", "", "Válida desde enero"],
            ["Cód. artículo", "EAN", "Denominación", "Precio (€)", "Precio por", "Cantidad desde", "P.V.P."],
            ["TORNILLERÍA"],
            ["f-100", "", "Tornillo 4x40", "22", "1000", "", ""],
            ["F-100", "", "Tornillo 4x40", "20", "1000", "50", ""],
            ["F-200", "8412345678905", "Tuerca M4", "0.5", "", "", "0.9"],
            ["F-999", "", "Otra cosa", "3", "", "", ""],
            ["F-300", "", "Arandela", "consultar", "", "", ""],
        ]);
        await CondicionesAsync(c, await ArticuloAsync(c, "REM", "Remache"), new { ProveedorId = proveedor, ReferenciaProveedor = "F-400" });
        var previo = await ImportarAsync(c, proveedor, fichero);
        previo.Falta.Should().BeNull();
        previo.Mapa.Should().BeEquivalentTo(new Dictionary<string, int> { ["Referencia"] = 0, ["CodigoBarras"] = 1, ["Descripcion"] = 2, ["Precio"] = 3, ["PrecioPor"] = 4, ["CantidadDesde"] = 5, ["PvpRecomendado"] = 6 });
        previo.Tarifa!.Lineas.Select(l => (l.Fila, l.Estado, l.Articulo, l.PrecioPor, l.Anterior, l.Nuevo)).Should().Equal(
            (5, "Sube", "Tornillo", 1000m, 15m, 16.5m), (6, "Igual", "Tornillo", 1000m, 15m, 15m), (7, "Nuevo", "Tuerca", 1m, null, 0.5m), (8, "SinArticulo", null, 1m, null, 3m),
            (9, "Error", "Arandela", 1m, null, null));
        previo.Tarifa.NoVienen.Select(a => a.Articulo).Should().Equal("Remache");
        (await CondicionesDeAsync(c, tornillo, proveedor)).PrecioPor.Should().Be(1m);

        (await ImportarAsync(c, proveedor, fichero, previsualizar: false, coste: true)).Tarifa!.Aplicada.Should().BeTrue();
        var guardado = await CondicionesDeAsync(c, tornillo, proveedor);
        // El precio pasa a ir por mil, también el antiguo; el descuento y el plazo, que la tarifa no trae, siguen.
        (guardado.PrecioPor, guardado.PlazoEntregaDias, guardado.DescripcionProveedor).Should().Be((1000m, 4, "Tornillo 4x40"));
        guardado.Precios.Select(p => (p.CantidadDesde, p.Precio, p.Descuento, p.Origen, p.Documento)).Should()
            .Equal((0m, 22m, 25m, "Importacion", "Tarifa 2027.xlsx"), (50m, 20m, 25m, "Importacion", "Tarifa 2027.xlsx"), (0m, 20m, 25m, "Manual", null));
        var nueva = await CondicionesDeAsync(c, tuerca, proveedor);
        (nueva.ReferenciaProveedor, nueva.Precios.Single().Precio, nueva.Precios.Single().PvpRecomendado).Should().Be(("F-200", 0.5m, 0.9m));

        // Otra vez el mismo fichero: nada que cambiar.
        (await ImportarAsync(c, proveedor, fichero)).Tarifa!.Lineas.Where(l => l.Fila < 8).Should().OnlyContain(l => l.Estado == "Igual" && l.Desde == null);
    }

    [Fact]
    public async Task Las_columnas_que_no_se_reconocen_se_indican_a_mano()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c, "Ferretería SL");
        await ArticuloAsync(c, "TOR", "Tornillo");
        await ArticuloAsync(c, "TUE", "Tuerca");
        // CSV de Excel en español: codificación de Windows, coma decimal y punto de millares.
        var fichero = Convert.ToBase64String(Encoding.Latin1.GetBytes("Clave;Artículo;Base;Condición\nTOR;Tornillo;1.250,50;40+5\nTUE;Tuerca;0,35;\n"));

        var sinPrecio = await ImportarAsync(c, proveedor, fichero);
        sinPrecio.Falta.Should().Be("Indica en qué columna está el precio.");
        sinPrecio.Columnas.Select(x => (x.Nombre, x.Ejemplo)).Should().Equal(("Clave", "TOR"), ("Artículo", "Tornillo"), ("Base", "1.250,50"), ("Condición", "40+5"));
        (await CodigoAsync(await c.PostAsJsonAsync("/precios-compra/importar", new { ProveedorId = proveedor, ContenidoBase64 = fichero, Previsualizar = false }))).Should().Be("tarifa.falta_columna");

        var mapa = new { Codigo = 0, Precio = 2, Descuento = 3 };
        var leida = await ImportarAsync(c, proveedor, fichero, mapa: mapa);
        leida.Tarifa!.Lineas.Select(l => (l.Estado, l.Nuevo)).Should().Equal(("Nuevo", 712.785m), ("Nuevo", 0.35m));
        (await ImportarAsync(c, proveedor, fichero, mapa: mapa, anadir: false)).Tarifa!.Lineas.Should().OnlyContain(l => l.Estado == "Omitida");

        (await CodigoAsync(await c.PostAsJsonAsync("/precios-compra/importar", new { ProveedorId = proveedor, ContenidoBase64 = Convert.ToBase64String("%PDF-1.7"u8.ToArray()) }))).Should().Be("importar.archivo_invalido");
        (await CodigoAsync(await c.PostAsJsonAsync("/precios-compra/importar", new { ProveedorId = Guid.NewGuid(), ContenidoBase64 = fichero }))).Should().Be("proveedores.proveedor_desconocido");
    }

    [Fact]
    public async Task Lo_que_se_exporta_se_puede_volver_a_leer_con_los_precios_cambiados()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c, "Ferretería; y más SL");
        var tornillo = await ArticuloAsync(c, "TOR", "Tornillo", proveedor);
        await CondicionesAsync(c, tornillo, new
        {
            ProveedorId = proveedor, ReferenciaProveedor = "F-100", UnidadPedido = "caja", UnidadPrecio = "caja", CantidadMinima = 2m, Precios = new[] { Precio(Hoy.AddDays(-60), 12.5m, dto: 5m), Precio(Hoy.AddDays(-60), 11m, 10m) },
        });

        var csv = await c.GetStringAsync($"/informes/precios-compra/csv?proveedor={proveedor}");
        csv.Should().Contain("\"Ferretería; y más SL\";F-100;TOR;");
        (await ImportarAsync(c, proveedor, Texto(csv))).Tarifa!.Lineas.Should().HaveCount(2).And.OnlyContain(l => l.Estado == "Igual" && l.Desde == null);

        var subida = await ImportarAsync(c, proveedor, Texto(csv.Replace(";12,5;", ";13;", StringComparison.Ordinal)), previsualizar: false, desde: Hoy.AddDays(20));
        subida.Tarifa!.Lineas.Select(l => (l.Estado, l.Anterior, l.Nuevo, l.Variacion)).Should().Equal(("Sube", 11.875m, 12.35m, 4m), ("Igual", 11m, 11m, 0m));
        var informe = (await InformeAsync(c)).Grupos.Single().Precios.Single();
        (informe.Tramos[0].Precio, informe.ProximoDesde, informe.ProximoNeto).Should().Be((12.5m, Hoy.AddDays(20), 12.35m));
    }

    [Fact]
    public void Reconoce_las_columnas_con_los_nombres_habituales()
    {
        var lector = LectorTarifa.Abrir(Encoding.UTF8.GetBytes("Ref.,Código de barras,Descripción,% Dto.,Precio neto,Precio,Moneda,U.M.,Mín.,,Vacía\nA1,8412345678905,Cosa,10,9,10,€,caja,2,extra,\n"));
        lector.Reconocidas.Select(m => $"{m.Key}={m.Value}").Should().BeEquivalentTo("Referencia=0", "CodigoBarras=1", "Descripcion=2", "Descuento=3", "Precio=5", "Divisa=6", "Unidad=7", "CantidadMinima=8");
        lector.Columnas.Select(x => x.Nombre).Should().Contain("Columna J").And.NotContain("Vacía");
        var fila = lector.Leer(lector.Reconocidas).Single();
        (fila.Referencia, fila.Precio, fila.Descuento, fila.Divisa, fila.Unidad, fila.CantidadMinima, fila.Error).Should().Be(("A1", 10m, 10m, "EUR", "caja", 2m, null));
    }
}
