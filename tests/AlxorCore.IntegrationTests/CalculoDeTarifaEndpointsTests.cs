using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AlxorCore.Api.Comun;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de los precios de venta <b>en bloque</b>: calcularlos desde el coste, la ficha u otra tarifa, cambiar los que
/// hay y leerlos de un fichero, siempre viendo antes cómo quedan y dejando constancia en el histórico.
/// </summary>
public sealed class CalculoDeTarifaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CalculoDeTarifaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static DateOnly Hoy => DateOnly.FromDateTime(DateTime.UtcNow);

    private sealed record IdResp(Guid Id);

    private sealed record PrecioResp(decimal? Precio, decimal Descuento, decimal? Neto);

    private sealed record TramoResp(decimal CantidadDesde, PrecioResp? Antes, PrecioResp Despues, decimal? Margen);

    private sealed record LineaResp(string Ambito, Guid? ProductoId, string Nombre, string? Codigo, string Unidad, decimal PrecioPor, decimal? Partida, DateOnly? Desde, bool Nueva, List<TramoResp> Tramos,
        List<string> Avisos, string? Error);

    private sealed record CalculoResp(List<LineaResp> Lineas, int Cambian, int Nuevas, int ConError, bool Aplicado);

    private sealed record PrecioTarifaResp(DateOnly? Desde, DateOnly? Hasta, decimal CantidadDesde, decimal? Precio, decimal Descuento, bool Vigente, string Proceso);

    private sealed record PreciosResp(Guid Id, string Ambito, Guid? ProductoId, string Unidad, decimal PrecioPor, List<PrecioTarifaResp> Precios);

    private sealed record CambioResp(string Proceso, string? Detalle, string Nombre);

    private sealed record HistoricoResp(int Total, List<CambioResp> Cambios);

    private sealed record FilaResp(int Fila, string Estado, string? Referencia, string? Unidad, decimal PrecioPor, decimal CantidadDesde, decimal? Anterior, decimal? Nuevo, decimal? Variacion, DateOnly? Desde,
        List<string> Avisos);

    private sealed record AusenteResp(string? Referencia, string Articulo);

    private sealed record ImportadaResp(List<FilaResp> Lineas, List<AusenteResp> NoVienen, bool Aplicada);

    private sealed record LecturaResp(Dictionary<string, int> Mapa, string? Falta, ImportadaResp? Tarifa);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<string?> CodigoAsync(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString();

    private static async Task<Guid> ArticuloAsync(HttpClient c, string codigo, decimal precio, decimal coste, Guid? familia = null, bool seVende = true, string? barras = null) =>
        (await LeerAsync<IdResp>(await c.PostAsJsonAsync("/productos", new
        {
            Referencia = codigo, Nombre = $"Artículo {codigo}", PrecioUnitario = precio, PrecioCompra = coste, CodigoIva = "IVA21", Tipo = "Bien", Unidad = "ud", UnidadVenta = "caja", FactorVenta = 12m,
            FamiliaId = familia, SeVende = seVende, CodigoBarras = barras, ControlarStock = true,
        }))).Id;

    private static async Task<Guid> FamiliaAsync(HttpClient c, string nombre, Guid? padre = null, decimal? margen = null) =>
        (await LeerAsync<IdResp>(await c.PostAsJsonAsync("/familias", new { Nombre = nombre, PadreId = padre, MargenObjetivo = margen }))).Id;

    private static async Task<Guid> TarifaAsync(HttpClient c, string nombre, bool conIva = false) =>
        (await LeerAsync<IdResp>(await c.PostAsJsonAsync("/tarifas", new { Nombre = nombre, PreciosConIva = conIva }))).Id;

    private static async Task<Guid> PonerAsync(HttpClient c, Guid tarifa, Guid articulo, string? unidad, decimal por, params object[] precios) =>
        (await LeerAsync<IdResp>(await c.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = articulo, Unidad = unidad, PrecioPor = por, Precios = precios }))).Id;

    private static async Task<CalculoResp> CalcularAsync(HttpClient c, Guid tarifa, object comando) => await LeerAsync<CalculoResp>(await c.PostAsJsonAsync($"/tarifas/{tarifa}/calcular", comando));

    private static async Task<List<PreciosResp>> PreciosAsync(HttpClient c, Guid tarifa) => (await c.GetFromJsonAsync<List<PreciosResp>>($"/tarifas/{tarifa}/precios"))!;

    [Fact]
    public async Task Del_coste_salen_los_precios_con_el_margen_de_cada_familia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ferreteria = await FamiliaAsync(c, "Ferretería", margen: 30m);
        var tornillos = await FamiliaAsync(c, "Tornillos", ferreteria);
        var papeleria = await FamiliaAsync(c, "Papelería");
        var tornillo = await ArticuloAsync(c, "TOR", 9m, 7m, tornillos);
        await ArticuloAsync(c, "PAP", 5m, 2m, papeleria);
        await ArticuloAsync(c, "SIN", 5m, 0m, ferreteria);
        await ArticuloAsync(c, "INT", 5m, 2m, ferreteria, seVende: false);
        var tarifa = await TarifaAsync(c, "PVP", conIva: true);
        var comando = new { Partida = "Coste", Modo = "MargenFamilia", Desde = Hoy, AnadirNuevos = true, Multiplo = 0.05m, HaciaArriba = true, Previsualizar = true };

        var previo = await CalcularAsync(c, tarifa, comando);

        (previo.Cambian, previo.Nuevas, previo.ConError, previo.Aplicado).Should().Be((1, 1, 2, false));
        var suya = previo.Lineas.Single(l => l.Codigo == "TOR");
        // 7 € de coste y un 30 % son 10 €; con IVA, 12,10 €. El margen lo hereda de la familia de arriba.
        (suya.Partida, suya.Desde, suya.Nueva, suya.Tramos.Single().Despues.Precio, suya.Tramos.Single().Margen).Should().Be((8.47m, Hoy, true, 12.10m, 30m));
        previo.Lineas.Where(l => l.Error is not null).Select(l => (l.Codigo, l.Error)).Should().BeEquivalentTo(new[]
        {
            ("PAP", "Su familia no dice qué margen se quiere."), ("SIN", "No tiene coste."),
        });
        (await PreciosAsync(c, tarifa)).Should().BeEmpty("solo se ha previsualizado");

        (await CalcularAsync(c, tarifa, new { comando.Partida, comando.Modo, comando.Desde, comando.AnadirNuevos, comando.Multiplo, comando.HaciaArriba, FamiliaId = ferreteria, Previsualizar = false }))
            .Aplicado.Should().BeTrue();
        var puesta = (await PreciosAsync(c, tarifa)).Single();
        (puesta.ProductoId, puesta.Precios.Single().Precio, puesta.Precios.Single().Proceso).Should().Be((tornillo, 12.10m, "Modificacion"));
        var cambio = (await c.GetFromJsonAsync<HistoricoResp>($"/tarifas/{tarifa}/historico"))!.Cambios.Single();
        (cambio.Proceso, cambio.Detalle).Should().Be(("Modificacion", "Coste de la ficha con el margen de su familia, a múltiplos de 0,05"));

        // Repetirlo no cambia nada ni ensucia el histórico.
        (await CalcularAsync(c, tarifa, new { comando.Partida, comando.Modo, comando.Desde, comando.Multiplo, comando.HaciaArriba, Previsualizar = false })).Cambian.Should().Be(0);
        (await c.GetFromJsonAsync<HistoricoResp>($"/tarifas/{tarifa}/historico"))!.Total.Should().Be(1);
    }

    [Fact]
    public async Task Se_puede_partir_del_coste_medio_o_de_la_ultima_compra_del_almacen()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var comprado = await ArticuloAsync(c, "COM", 20m, 6m);
        await ArticuloAsync(c, "NUN", 20m, 6m);
        var almacen = (await LeerAsync<IdResp>(await c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "A1", Nombre = "Central" }))).Id;
        foreach (var (cantidad, coste) in new[] { (30m, 8m), (10m, 12m) })
        {
            await LeerAsync<JsonElement>(await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = comprado, AlmacenId = almacen, Cantidad = cantidad, CosteUnitario = coste }));
        }

        var tarifa = await TarifaAsync(c, "PVP");
        var medio = await CalcularAsync(c, tarifa, new { Partida = "CosteMedio", Modo = "Margen", Valor = 10m, Desde = Hoy, AnadirNuevos = true });
        var ultima = await CalcularAsync(c, tarifa, new { Partida = "UltimaCompra", Modo = "Porcentaje", Valor = 50m, Desde = Hoy, AnadirNuevos = true });

        medio.Lineas.Select(l => (l.Codigo, l.Partida, l.Tramos.Single().Despues.Precio, l.Tramos.Single().Margen)).Should().Equal(("COM", 9m, 10m, 10m), ("NUN", 6m, 6.6667m, 10m));
        medio.Lineas[1].Avisos.Should().Equal("Aún no ha entrado en el almacén: se parte del coste de su ficha.");
        ultima.Lineas.Select(l => (l.Partida, l.Tramos.Single().Despues.Precio)).Should().Equal((12m, 18m), (6m, 9m));
    }

    [Fact]
    public async Task De_otra_tarifa_se_toman_sus_tramos_su_unidad_y_sus_descuentos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var porCajas = await ArticuloAsync(c, "CAJ", 2m, 1m);
        await ArticuloAsync(c, "OTR", 4m, 1m);
        var pvp = await TarifaAsync(c, "PVP");
        await PonerAsync(c, pvp, porCajas, "caja", 10m, new { Precio = 200m, Descuento = 10m }, new { Precio = 180m, CantidadDesde = 5m });
        var mayorista = await TarifaAsync(c, "Mayorista", conIva: true);

        var r = await CalcularAsync(c, mayorista, new { Partida = "OtraTarifa", TarifaBaseId = pvp, Modo = "Porcentaje", Valor = -5m, Desde = Hoy, AnadirNuevos = true, Previsualizar = false });

        (r.Cambian, r.ConError).Should().Be((1, 1));
        r.Lineas.Single(l => l.Codigo == "OTR").Error.Should().Be("No tiene precio en la tarifa de la que se parte.");
        var linea = (await PreciosAsync(c, mayorista)).Single();
        (linea.Unidad, linea.PrecioPor).Should().Be(("caja", 10m));
        // 200 € − 5 % = 190 €, con IVA 229,90 €; el 10 % de descuento sigue aparte.
        linea.Precios.OrderBy(p => p.CantidadDesde).Select(p => (p.CantidadDesde, p.Precio, p.Descuento)).Should().Equal((0m, 229.90m, 10m), (5m, 206.91m, 0m));

        // Si allí es una oferta, aquí no se queda para siempre sin decirlo.
        await PonerAsync(c, pvp, porCajas, "caja", 10m, new { Precio = 200m }, new { Precio = 150m, Desde = Hoy, Hasta = Hoy.AddDays(9) });
        async Task<List<string>> AvisosAsync(DateOnly? hasta) =>
            (await CalcularAsync(c, mayorista, new { Partida = "OtraTarifa", TarifaBaseId = pvp, Modo = "Porcentaje", Valor = 0m, Desde = Hoy.AddDays(1), Hasta = hasta })).Lineas.Single(l => l.Codigo == "CAJ").Avisos;
        (await AvisosAsync(null)).Should().Contain($"En la tarifa de la que se parte es una oferta hasta el {Hoy.AddDays(9):dd/MM/yyyy}.");
        (await AvisosAsync(Hoy.AddDays(9))).Should().NotContain(a => a.StartsWith("En la tarifa"));

        (await CodigoAsync(await c.PostAsJsonAsync($"/tarifas/{pvp}/calcular", new { Partida = "OtraTarifa", TarifaBaseId = pvp, Modo = "Porcentaje", Valor = 5m, Desde = Hoy }))).Should().Be("precios.misma_tarifa");
        (await CodigoAsync(await c.PostAsJsonAsync($"/tarifas/{pvp}/calcular", new { Partida = "OtraTarifa", TarifaBaseId = Guid.NewGuid(), Modo = "Porcentaje", Valor = 5m, Desde = Hoy }))).Should().Be("tarifa.no_encontrada");
    }

    [Fact]
    public async Task Las_variantes_que_parten_de_lo_mismo_llevan_el_precio_de_su_articulo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var camiseta = await ArticuloAsync(c, "CAM", 12m, 6m);
        var tallas = new List<Guid>();
        foreach (var talla in new[] { "M", "L" })
        {
            tallas.Add((await LeerAsync<IdResp>(await c.PostAsJsonAsync($"/productos/{camiseta}/variantes", new { Atributos = new[] { new { Nombre = "Talla", Valor = talla } } }))).Id);
        }

        var tarifa = await TarifaAsync(c, "PVP");
        async Task<IEnumerable<string?>> CodigosAsync(object comando) => (await CalcularAsync(c, tarifa, comando)).Lineas.Select(l => l.Codigo);
        var ficha = new { Partida = "Ficha", Modo = "Porcentaje", Valor = 5m, Desde = Hoy, AnadirNuevos = true };
        var coste = new { Partida = "Coste", Modo = "Margen", Valor = 40m, Desde = Hoy, AnadirNuevos = true };
        (await CodigosAsync(ficha)).Should().Equal("CAM");
        (await CodigosAsync(coste)).Should().Equal("CAM");

        // La L cuesta más: desde el coste, cada una el suyo; desde la ficha siguen iguales.
        await LeerAsync<JsonElement>(await c.PutAsJsonAsync($"/productos/{tallas[1]}", new { PrecioCompra = 7.2m }));
        (await CodigosAsync(coste)).Should().BeEquivalentTo("CAM-0001", "CAM-0002");
        (await CodigosAsync(ficha)).Should().Equal("CAM");

        await PonerAsync(c, tarifa, camiseta, null, 1m, new { Precio = 15m });
        var otra = await TarifaAsync(c, "Mayorista");
        var copia = await CalcularAsync(c, otra, new { Partida = "OtraTarifa", TarifaBaseId = tarifa, Modo = "Porcentaje", Valor = -10m, Desde = Hoy, AnadirNuevos = true, Previsualizar = false });
        copia.Lineas.Select(l => (l.Codigo, l.Tramos.Single().Despues.Precio)).Should().Equal(("CAM", 13.5m));
        (await c.GetFromJsonAsync<JsonElement>($"/tarifas/resolver-precio?productoId={tallas[0]}&tarifaId={otra}")).GetProperty("precio").GetDecimal().Should().Be(13.5m);
    }

    [Fact]
    public async Task Los_precios_que_hay_se_cambian_desde_un_dia_y_una_oferta_termina_sola()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await ArticuloAsync(c, "A", 10m, 6m);
        var b = await ArticuloAsync(c, "B", 10m, 6m);
        var tarifa = await TarifaAsync(c, "PVP");
        var lineaA = await PonerAsync(c, tarifa, a, null, 1m, new { Precio = 10m }, new { Precio = 9m, CantidadDesde = 100m });
        var lineaB = await PonerAsync(c, tarifa, b, null, 1m, new { Descuento = 5m });
        await LeerAsync<JsonElement>(await c.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { Precios = new[] { new { Descuento = 2m } } }));

        var subida = await CalcularAsync(c, tarifa, new { Partida = "Suyo", Modo = "Porcentaje", Valor = 3m, Desde = Hoy.AddDays(10), Multiplo = 0.05m, Previsualizar = false });
        subida.Lineas.Select(l => (l.Codigo, l.Error)).Should().Equal(("A", null), ("B", "No es un precio fijo: cambia solo cuando cambia el de partida."));
        subida.Lineas[0].Tramos.Select(t => (t.CantidadDesde, t.Antes!.Neto, t.Despues.Neto)).Should().Equal((0m, 10m, 10.30m), (100m, 9m, 9.25m));

        // Una oferta para las dos, y la línea de todos: el descuento sí se puede cambiar en cualquiera.
        var oferta = await CalcularAsync(c, tarifa, new { Partida = "Suyo", Modo = "Descuento", Valor = 20m, Desde = Hoy.AddDays(1), Hasta = Hoy.AddDays(5), Previsualizar = false });
        oferta.Cambian.Should().Be(3);
        oferta.Lineas[0].Ambito.Should().Be("Todos");
        var precios = (await PreciosAsync(c, tarifa)).Single(l => l.Id == lineaA).Precios;
        precios.Select(p => (p.Desde, p.Hasta, p.Precio, p.Descuento, p.Vigente)).Should().Equal(
            (Hoy.AddDays(10), null, 10.30m, 0m, false), (Hoy.AddDays(10), null, 9.25m, 0m, false),
            (Hoy.AddDays(1), Hoy.AddDays(5), 10m, 20m, false), (Hoy.AddDays(1), Hoy.AddDays(5), 9m, 20m, false),
            (null, null, 10m, 0m, true), (null, null, 9m, 0m, true));

        // Solo las líneas elegidas. El precio nuevo avisa de que ya hay otro puesto para después.
        var una = await CalcularAsync(c, tarifa, new { Partida = "Suyo", Modo = "Importe", Valor = -5m, Desde = Hoy, LineaIds = new[] { lineaA } });
        una.Lineas.Single().Avisos.Should().Equal($"Ya tiene puesto otro precio desde el {Hoy.AddDays(1):dd/MM/yyyy}.", "Queda por debajo del coste.", "Cambia mucho: compruébalo.");
        (await CalcularAsync(c, tarifa, new { Partida = "Ficha", Modo = "Porcentaje", Valor = 0m, Desde = Hoy, LineaIds = new[] { lineaB }, Menos = 0.01m, Multiplo = 1m })).Lineas.Single().Tramos.Single().Despues.Precio.Should().Be(9.99m);

        foreach (var (comando, codigo) in new (object, string)[]
        {
            (new { Partida = "Suyo", Modo = "Porcentaje", Valor = 0m, Desde = Hoy }, "precios.sin_cambio"),
            (new { Partida = "Suyo", Modo = "Porcentaje", Valor = -100m, Desde = Hoy }, "precios.porcentaje_no_valido"),
            (new { Partida = "Suyo", Modo = "Importe", Valor = 1m, Desde = Hoy, AnadirNuevos = true }, "precios.partida_sin_precio"),
            (new { Partida = "Ficha", Modo = "Margen", Valor = 30m, Desde = Hoy }, "precios.margen_sin_coste"),
            (new { Partida = "Coste", Modo = "Margen", Valor = 100m, Desde = Hoy }, "precios.margen_no_valido"),
            (new { Partida = "Ficha", Modo = "Descuento", Valor = 5m, Desde = Hoy }, "precios.descuento_sin_precio"),
            (new { Partida = "Suyo", Modo = "Importe", Valor = 1m, Desde = Hoy, LineaIds = Array.Empty<Guid>() }, "precios.sin_articulos"),
            (new { Partida = "Suyo", Modo = "Importe", Valor = 1m, Desde = Hoy, Hasta = Hoy.AddDays(-1) }, "precio_venta.vigencia_no_valida"),
            (new { Partida = "Suyo", Modo = "Importe", Valor = 1m, Desde = Hoy, Multiplo = 1m, Menos = 2m }, "precios.redondeo_no_valido"),
        })
        {
            (await CodigoAsync(await c.PostAsJsonAsync($"/tarifas/{tarifa}/calcular", comando))).Should().Be(codigo);
        }
    }

    [Fact]
    public async Task Un_fichero_pone_los_precios_y_se_ve_lo_que_cambia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await ArticuloAsync(c, "A-1", 10m, 6m, barras: "8412345678905");
        var b = await ArticuloAsync(c, "B-1", 10m, 6m);
        await ArticuloAsync(c, "C-1", 10m, 6m);
        await ArticuloAsync(c, "INT", 10m, 6m, seVende: false);
        var tarifa = await TarifaAsync(c, "PVP");
        await PonerAsync(c, tarifa, a, null, 1m, new { Precio = 10m, Descuento = 5m });
        await PonerAsync(c, tarifa, b, null, 1m, new { Precio = 8m });
        var csv = """
            Tarifa 2027 de la casa
            Código;EAN;Descripción;PVP;Unidad;Cantidad desde;Moneda
            ;8412345678905;Por barras;11;;;€
            ;8412345678905;Por barras;9,5;;100;
            C-1;;Nuevo en cajas;10;caja;;
            NADA;;No existe;3;;;
            INT;;No se vende;3;;;
            A-1;;Repetido;4;;;
            C-1;;En dólares;4;;;USD
            C-1;;Sin precio;;;;
            """;
        async Task<LecturaResp> ImportarAsync(bool previsualizar, bool anadir = true) => await LeerAsync<LecturaResp>(await c.PostAsJsonAsync($"/tarifas/{tarifa}/importar",
            new { Nombre = "tarifa-2027.csv", ContenidoBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(csv)), Previsualizar = previsualizar, AnadirNuevos = anadir }));

        var previo = await ImportarAsync(previsualizar: true);
        previo.Mapa.Should().Contain("Codigo", 0).And.Contain("CodigoBarras", 1).And.Contain("Precio", 3).And.Contain("CantidadDesde", 5);
        previo.Tarifa!.Lineas.Select(l => (l.Fila, l.Estado, l.Anterior, l.Nuevo)).Should().Equal(
            (3, "Sube", 9.5m, 10.45m), // el descuento que no trae el fichero sigue siendo el 5 %
            (4, "Baja", 9.5m, 9.025m),
            (5, "Nuevo", null, 10m), (6, "SinArticulo", null, 3m), (7, "Omitida", null, 3m), (8, "Error", null, 4m), (9, "Error", null, 4m), (10, "Error", null, null));
        previo.Tarifa.Lineas.Where(l => l.Estado == "Error").Select(l => l.Avisos.Single()).Should().Equal("El artículo ya sale en la fila 3.", "Está en USD y la tarifa, en EUR.", "La fila no tiene precio.");
        previo.Tarifa.NoVienen.Should().Equal(new AusenteResp("B-1", "Artículo B-1"));
        (await ImportarAsync(previsualizar: true, anadir: false)).Tarifa!.Lineas.Single(l => l.Fila == 5).Avisos.Should().Equal("No tiene precio en la tarifa.");
        (await PreciosAsync(c, tarifa)).Should().HaveCount(2);

        (await ImportarAsync(previsualizar: false)).Tarifa!.Aplicada.Should().BeTrue();
        var precios = await PreciosAsync(c, tarifa);
        precios.Should().HaveCount(3);
        precios.Single(l => l.ProductoId == a).Precios.Where(p => p.Vigente).Select(p => (p.CantidadDesde, p.Precio, p.Descuento, p.Proceso)).Should().Equal((0m, 11m, 5m, "Importacion"), (100m, 9.5m, 5m, "Importacion"));
        precios.Single(l => l.ProductoId != a && l.ProductoId != b).Unidad.Should().Be("caja");
        (await c.GetFromJsonAsync<HistoricoResp>($"/tarifas/{tarifa}/historico"))!.Cambios.Where(x => x.Proceso == "Importacion").Should().HaveCount(3).And.OnlyContain(x => x.Detalle == "tarifa-2027.csv");
        (await ImportarAsync(previsualizar: false)).Tarifa!.Lineas.Where(l => l.Desde is not null).Should().BeEmpty("ya están puestos");
    }

    [Fact]
    public async Task Los_precios_especiales_de_un_cliente_tambien_se_calculan_en_bloque()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await ArticuloAsync(c, "A", 10m, 6m);
        var cliente = (await LeerAsync<IdResp>(await c.PostAsJsonAsync("/clientes", new { Nombre = "Taller Norte SL" }))).Id;
        async Task<JsonElement> HojaAsync() => (await c.GetFromJsonAsync<JsonElement>($"/precios-especiales?clienteId={cliente}")).GetProperty("delGrupo");
        async Task<decimal> PrecioAsync() => (await c.GetFromJsonAsync<JsonElement>($"/tarifas/resolver-precio?productoId={a}&clienteId={cliente}")).GetProperty("precio").GetDecimal();
        async Task<CalculoResp> CalcularSuyosAsync(object calculo) =>
            await LeerAsync<CalculoResp>(await c.PostAsJsonAsync("/precios-especiales/calcular", new { ClienteId = cliente, Calculo = calculo }));

        // Aún no tiene ninguno: se ve cómo quedarían sin crearle nada.
        (await CalcularSuyosAsync(new { Partida = "Coste", Modo = "Margen", Valor = 25m, Desde = Hoy, AnadirNuevos = true })).Nuevas.Should().Be(1);
        (await HojaAsync()).ValueKind.Should().Be(JsonValueKind.Null);
        (await CalcularSuyosAsync(new { Partida = "Coste", Modo = "Margen", Valor = 25m, Desde = Hoy, AnadirNuevos = true, Previsualizar = false })).Cambian.Should().Be(1);
        (await PrecioAsync()).Should().Be(8m);
        (await CalcularSuyosAsync(new { Partida = "Suyo", Modo = "Porcentaje", Valor = 10m, Desde = Hoy, Previsualizar = false })).Cambian.Should().Be(1);
        (await PrecioAsync()).Should().Be(8.8m);

        var fichero = new { Nombre = "acordado.csv", ContenidoBase64 = Convert.ToBase64String("Código;Precio\nA;7,25\n"u8.ToArray()), Previsualizar = false };
        var leido = await LeerAsync<LecturaResp>(await c.PostAsJsonAsync("/precios-especiales/importar", new { ClienteId = cliente, Fichero = fichero }));
        leido.Tarifa!.Lineas.Select(l => (l.Estado, l.Anterior, l.Nuevo)).Should().Equal(("Baja", 8.8m, 7.25m));
        (await PrecioAsync()).Should().Be(7.25m);
        (await HojaAsync()).GetProperty("precios").GetArrayLength().Should().Be(1);
        (await CodigoAsync(await c.PostAsJsonAsync("/precios-especiales/importar", new { ClienteId = Guid.NewGuid(), Fichero = fichero }))).Should().Be("cliente.no_encontrado");
    }

    [Fact]
    public void En_una_tarifa_de_venta_el_codigo_es_el_nuestro()
    {
        var fichero = Encoding.UTF8.GetBytes("Referencia;Denominación;PVP;Dto\nA1;Cosa;10;5\n");
        LectorTarifa.Abrir(fichero, deVenta: true).Reconocidas.Select(m => $"{m.Key}={m.Value}").Should().BeEquivalentTo("Codigo=0", "Descripcion=1", "Precio=2", "Descuento=3");
        LectorTarifa.Abrir(fichero).Reconocidas.Select(m => $"{m.Key}={m.Value}").Should().BeEquivalentTo("Referencia=0", "Descripcion=1", "PvpRecomendado=2", "Descuento=3");
    }
}
