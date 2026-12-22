using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AlxorCore.Api.Comun;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de la <b>lista de precios de venta</b>: la de una tarifa, la de un cliente y la de un tipo de cliente, en
/// pantalla, impresa, por correo y en un CSV que se puede volver a leer.
/// </summary>
public sealed class PreciosVentaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public PreciosVentaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static DateOnly Hoy => DateOnly.FromDateTime(DateTime.UtcNow);

    private sealed record IdResp(Guid Id);

    private sealed record TramoResp(decimal CantidadDesde, decimal Precio, decimal Descuento, decimal Neto, DateOnly? Hasta, string Origen, string? Tarifa, string? Sobre);

    private sealed record PrecioResp(Guid ProductoId, string? Referencia, string Articulo, int Variantes, string? Familia, decimal PorcentajeIva, string Unidad, decimal PrecioPor, List<TramoResp> Tramos,
        DateOnly? Hasta, decimal? Anterior, decimal? Variacion, string? FaltaCambio);

    private sealed record GrupoResp(string Clave, string Nombre, List<PrecioResp> Precios);

    private sealed record ResumenResp(int Precios, int Propios, int DeFicha, int Ofertas, int SinPrecio, int Suben, int Bajan);

    private sealed record ListaResp(DateOnly Dia, string De, Guid? DeId, string Nombre, string Divisa, bool ConIva, DateOnly? ValeHasta, List<string> Filtros, List<GrupoResp> Grupos, ResumenResp Resumen)
    {
        public PrecioResp De_(string codigo) => Grupos.SelectMany(g => g.Precios).Single(p => p.Referencia == codigo);
    }

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdResp>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static async Task<string?> CodigoAsync(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString();

    private static Task<Guid> ArticuloAsync(HttpClient c, string codigo, decimal precio, Guid? familia = null, bool seVende = true) => CrearAsync(c, "/productos", new
    {
        Referencia = codigo, Nombre = $"Artículo {codigo}", PrecioUnitario = precio, PrecioCompra = 1m, CodigoIva = "IVA21", Tipo = "Bien", Unidad = "ud", UnidadVenta = "caja", FactorVenta = 12m,
        FamiliaId = familia, SeVende = seVende,
    });

    private static async Task PonerAsync(HttpClient c, Guid tarifa, Guid articulo, string? unidad, params object[] precios) =>
        await LeerAsync<JsonElement>(await c.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = articulo, Unidad = unidad, Precios = precios }));

    private static async Task<ListaResp> ListaAsync(HttpClient c, string consulta = "") => await LeerAsync<ListaResp>(await c.GetAsync(new Uri($"/informes/precios-venta?{consulta}", UriKind.Relative)));

    private static async Task<string> TextoPdfAsync(HttpClient c, string consulta)
    {
        var r = await c.GetAsync(new Uri($"/informes/precios-venta/pdf?{consulta}", UriKind.Relative));
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        using var pdf = PdfDocument.Open(await r.Content.ReadAsByteArrayAsync());
        pdf.GetPage(1).Height.Should().BeGreaterThan(pdf.GetPage(1).Width);
        return string.Join('\n', pdf.GetPages().Select(p => string.Join(' ', p.GetWords().Select(w => w.Text))));
    }

    [Fact]
    public async Task La_lista_de_una_tarifa_lleva_sus_precios_y_los_de_la_ficha_de_lo_que_no_tiene()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var papeleria = await CrearAsync(c, "/familias", new { Nombre = "Papelería" });
        var papel = await CrearAsync(c, "/familias", new { Nombre = "Papel", PadreId = papeleria });
        var folios = await ArticuloAsync(c, "FOL", 3m, papel);
        await ArticuloAsync(c, "BOL", 1m, papeleria);
        await ArticuloAsync(c, "CERO", 0m);
        await ArticuloAsync(c, "INT", 5m, seVende: false);
        var tarifa = await CrearAsync(c, "/tarifas", new { Nombre = "Mayorista", PreciosConIva = true });
        await PonerAsync(c, tarifa, folios, "caja", new { Precio = 29.95m }, new { Precio = 27.95m, CantidadDesde = 10m }, new { Precio = 25.95m, Desde = Hoy, Hasta = Hoy.AddDays(9) });

        var lista = await ListaAsync(c, $"tarifa={tarifa}");

        (lista.De, lista.DeId, lista.Nombre, lista.Divisa, lista.ConIva, lista.Dia).Should().Be(("Tarifa", tarifa, "Mayorista", "EUR", true, Hoy));
        lista.Grupos.Select(g => g.Nombre).Should().Equal("Papelería", "Papelería > Papel", "Sin familia");
        var suyo = lista.De_("FOL");
        (suyo.Unidad, suyo.PrecioPor, suyo.Hasta, suyo.PorcentajeIva).Should().Be(("caja", 1m, Hoy.AddDays(9), 21m));
        suyo.Tramos.Select(t => (t.CantidadDesde, t.Precio, t.Neto, t.Origen, t.Tarifa)).Should().Equal((0m, 25.95m, 25.95m, "Tarifa", "Mayorista"));
        // Lo que la tarifa no tiene sale a su ficha, con el IVA que lleva la tarifa; lo que no se vende no sale.
        (lista.De_("BOL").Tramos.Single().Neto, lista.De_("BOL").Tramos.Single().Origen).Should().Be((1.21m, "Catalogo"));
        lista.De_("CERO").Tramos.Should().BeEmpty();
        lista.Resumen.Should().Be(new ResumenResp(3, 1, 1, 1, 1, 0, 0));

        // Otro día, comparada con hoy y sin IVA: acaba la oferta y vuelven los dos tramos.
        var despues = (await ListaAsync(c, $"tarifa={tarifa}&dia={Hoy.AddDays(10):yyyy-MM-dd}&comparar={Hoy:yyyy-MM-dd}&conIva=false&familia={papeleria}&situacion=Suben")).Grupos.Single().Precios.Single();
        despues.Tramos.Select(t => (t.CantidadDesde, t.Neto)).Should().Equal((0m, 24.7521m), (10m, 23.0992m));
        (despues.Referencia, despues.Anterior, despues.Variacion).Should().Be(("FOL", 21.4463m, 15.41m));

        var texto = await TextoPdfAsync(c, $"tarifa={tarifa}");
        texto.Should().Contain("TARIFA DE PRECIOS").And.Contain("Mayorista").And.Contain("IVA incluido").And.Contain("25,95").And.Contain("Consultar").And.NotContain("INT");
    }

    [Fact]
    public async Task La_de_un_cliente_lleva_lo_suyo_y_la_de_un_tipo_lo_del_tipo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await ArticuloAsync(c, "A", 10m);
        await ArticuloAsync(c, "B", 20m);
        var tarifa = await CrearAsync(c, "/tarifas", new { Nombre = "Mayorista" });
        await PonerAsync(c, tarifa, a, "caja", new { Precio = 96m });
        var tipo = await CrearAsync(c, "/tipos-tercero", new { Nombre = "Horeca", Ambito = "Cliente" });
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Bar Pepe", NifFiscal = Ayudas.GenerarNif(), TarifaId = tarifa, Tipo = "Horeca", Email = "bar@pepe.es" });
        await LeerAsync<JsonElement>(await c.PutAsJsonAsync("/precios-especiales/precios", new { ClienteId = cliente, ProductoId = a, Precios = new[] { new { Descuento = 5m } } }));
        await LeerAsync<JsonElement>(await c.PutAsJsonAsync("/precios-especiales/precios", new { TipoClienteId = tipo, Precios = new[] { new { Descuento = 10m } } }));

        var suya = await ListaAsync(c, $"cliente={cliente}");
        (suya.De, suya.Nombre, suya.ConIva).Should().Be(("Cliente", "Bar Pepe", false));
        // «Tarifa menos 5 %», en la caja de la tarifa.
        var tramo = suya.De_("A").Tramos.Single();
        (suya.De_("A").Unidad, tramo.Precio, tramo.Descuento, tramo.Neto, tramo.Origen, tramo.Sobre).Should().Be(("caja", 96m, 5m, 91.2m, "Cliente", "Mayorista"));
        (suya.De_("B").Tramos.Single().Neto, suya.De_("B").Tramos.Single().Origen).Should().Be((18m, "TipoCliente"));

        var delTipo = await ListaAsync(c, $"tipoCliente={tipo}");
        (delTipo.De, delTipo.Nombre, delTipo.De_("A").Unidad, delTipo.De_("A").Tramos.Single().Neto).Should().Be(("TipoCliente", "Horeca", "ud", 9m));

        // Con solo el precio final, el cliente no ve el descuento.
        (await TextoPdfAsync(c, $"cliente={cliente}")).Should().Contain("Bar Pepe").And.Contain("Dto.").And.Contain("91,20");
        (await TextoPdfAsync(c, $"cliente={cliente}&soloNeto=true")).Should().Contain("91,20").And.NotContain("Dto.").And.NotContain("96,00");

        var correo = await c.PostAsJsonAsync($"/informes/precios-venta/correo?cliente={cliente}", new { Email = "bar@pepe.es" });
        correo.StatusCode.Should().Be(HttpStatusCode.NoContent, await correo.Content.ReadAsStringAsync());
        (await CodigoAsync(await c.PostAsJsonAsync($"/informes/precios-venta/correo?cliente={cliente}", new { Email = "" }))).Should().Be("correo.destinatario");
    }

    [Fact]
    public async Task Las_variantes_van_juntas_si_cuestan_lo_mismo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var camiseta = await ArticuloAsync(c, "CAM", 12m);
        var tallas = new List<Guid>();
        foreach (var talla in new[] { "M", "L" })
        {
            tallas.Add(await CrearAsync(c, $"/productos/{camiseta}/variantes", new { Atributos = new[] { new { Nombre = "Talla", Valor = talla } } }));
        }

        var junta = (await ListaAsync(c)).Grupos.Single().Precios.Single();
        (junta.ProductoId, junta.Referencia, junta.Variantes, junta.Tramos.Single().Neto).Should().Be((camiseta, "CAM", 2, 12m));
        (await ListaAsync(c, "variantes=true")).Grupos.Single().Precios.Select(p => p.Referencia).Should().Equal("CAM-0002", "CAM-0001");
        (await ListaAsync(c, "texto=cam-0002")).Grupos.Single().Precios.Single().Referencia.Should().Be("CAM");

        var tarifa = await CrearAsync(c, "/tarifas", new { Nombre = "PVP", EsDefecto = true });
        await PonerAsync(c, tarifa, tallas[1], null, new { Precio = 14m });
        var lista = await ListaAsync(c);
        (lista.De, lista.Nombre).Should().Be(("Tarifa", "PVP"));
        lista.Grupos.Single().Precios.Select(p => (p.Referencia, p.Variantes, p.Tramos.Single().Neto)).Should().BeEquivalentTo([("CAM-0001", 0, 12m), ("CAM-0002", 0, 14m)]);
    }

    [Fact]
    public async Task El_csv_se_cambia_en_Excel_y_se_vuelve_a_leer()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await ArticuloAsync(c, "A", 10m);
        var tarifa = await CrearAsync(c, "/tarifas", new { Nombre = "Mayorista", PreciosConIva = true });
        await PonerAsync(c, tarifa, a, "caja", new { Precio = 96.95m }, new { Precio = 90.95m, CantidadDesde = 5m, Descuento = 2m });

        var r = await c.GetAsync(new Uri($"/informes/precios-venta/csv?tarifa={tarifa}&situacion=Propios", UriKind.Relative));
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        r.Content.Headers.ContentDisposition!.FileName.Should().Be($"tarifa-mayorista-{Hoy:yyyyMMdd}.csv");
        var csv = await r.Content.ReadAsStringAsync();
        csv.Should().Contain(";96,95;0;EUR;caja;1;0;");

        var leido = await LeerAsync<JsonElement>(await c.PostAsJsonAsync($"/tarifas/{tarifa}/importar",
            new { ContenidoBase64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(csv.Replace("96,95", "99,95", StringComparison.Ordinal))), Desde = Hoy, Previsualizar = false }));
        var filas = leido.GetProperty("tarifa").GetProperty("lineas").EnumerateArray().Select(l => (l.GetProperty("estado").GetString(), l.GetProperty("nuevo").GetDecimal())).ToList();
        filas.Should().Equal(("Sube", 99.95m), ("Igual", 89.131m));
        (await ListaAsync(c, $"tarifa={tarifa}")).De_("A").Tramos.Select(t => (t.CantidadDesde, t.Precio, t.Descuento)).Should().Equal((0m, 99.95m, 0m), (5m, 90.95m, 2m));
    }

    [Fact]
    public async Task Una_tarifa_que_empieza_mas_tarde_abre_en_su_primer_dia_y_lo_que_no_se_puede_se_dice()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await ArticuloAsync(c, "A", 10m);
        var inicio = Hoy.AddDays(20);
        var proxima = await CrearAsync(c, "/tarifas", new { Nombre = "Próxima", FechaInicio = inicio, FechaFin = inicio.AddDays(30) });
        await PonerAsync(c, proxima, a, null, new { Precio = 11m });

        var lista = await ListaAsync(c, $"tarifa={proxima}");
        (lista.Dia, lista.ValeHasta, lista.De_("A").Tramos.Single().Neto).Should().Be((inicio, inicio.AddDays(30), 11m));
        async Task<string?> ErrorAsync(string consulta) => await CodigoAsync(await c.GetAsync(new Uri($"/informes/precios-venta?{consulta}", UriKind.Relative)));
        (await ErrorAsync($"tarifa={proxima}&dia={Hoy:yyyy-MM-dd}")).Should().Be("informe.tarifa_no_vale");
        (await ErrorAsync($"tarifa={Guid.NewGuid()}")).Should().Be("tarifa.no_encontrada");
        (await ErrorAsync($"cliente={Guid.NewGuid()}")).Should().Be("cliente.no_encontrado");
        (await ErrorAsync($"tarifa={proxima}&cliente={Guid.NewGuid()}")).Should().Be("informe.lista_de_quien");

        var dolares = await CrearAsync(c, "/tarifas", new { Nombre = "Exportación", Divisa = "USD" });
        await PonerAsync(c, dolares, a, null, new { Precio = 15m });
        (await ErrorAsync($"tarifa={dolares}")).Should().Be("informe.falta_cambio");
        (await c.PostAsJsonAsync("/tipos-cambio", new { Divisa = "USD", Fecha = Hoy, TasaEur = 0.8m })).IsSuccessStatusCode.Should().BeTrue();
        await ArticuloAsync(c, "B", 20m);
        var enDolares = await ListaAsync(c, $"tarifa={dolares}");
        (enDolares.Divisa, enDolares.De_("A").Tramos.Single().Neto, enDolares.De_("B").Tramos.Single().Neto).Should().Be(("USD", 15m, 25m));

        // Otra empresa no ve la tarifa.
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await CodigoAsync(await otra.GetAsync(new Uri($"/informes/precios-venta?tarifa={dolares}", UriKind.Relative)))).Should().Be("tarifa.no_encontrada");
    }
}
