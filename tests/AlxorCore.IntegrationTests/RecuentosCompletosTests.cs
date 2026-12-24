using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>AL6: los recuentos completos: qué se cuenta, a ciegas, lo que aparece, otra vuelta, y la regularización con su documento y lo que vale.</summary>
public sealed class RecuentosCompletosTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public RecuentosCompletosTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ErrorResp(string Codigo, string Title);
    private sealed record LineaResp(Guid Id, int Orden, Guid ProductoId, string? Codigo, string Articulo, string? UbicacionCodigo, string? Lote, decimal? StockTeorico, decimal? CantidadContada, decimal Diferencia, decimal? StockActual,
        bool Anadida, decimal? ConteoAnterior, string? ContadoPorNombre, string? Observaciones, decimal? CosteUnitario, decimal? Importe);
    private sealed record RecuentoResp(Guid Id, string Numero, string Estado, string? Alcance, bool SinVerTeorico, int Lineas, int Contadas, int ConDiferencia, decimal DiferenciaNeta, decimal Falta, decimal Sobra, Guid? RegularizacionId,
        string? RegularizacionNumero, bool RegularizacionAnulada, string? CreadoPorNombre, string? AplicadoPorNombre, List<LineaResp>? Detalle);
    private sealed record AlcanceResp(int Lineas, int Articulos, int Ubicaciones, int NuncaContados, string? Alcance);
    private sealed record ExistenciaResp(Guid ProductoId, string? UbicacionCodigo, decimal Cantidad, string? Lote);
    private sealed record LineaDocumentoResp(string? Codigo, string? Lote, decimal Cantidad, decimal? Habia, decimal? CosteUnitario, decimal Importe);
    private sealed record DocumentoResp(Guid Id, string Tipo, string Numero, DateOnly Fecha, string Motivo, string? Referencia, decimal Importe, Guid? RecuentoId, List<LineaDocumentoResp> Lineas);
    private sealed record SeleccionResp(string Token);

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre, string seguimiento = "Ninguno", Guid? familia = null) => CrearAsync(c, "/productos", new
    {
        Referencia = nombre.ToUpperInvariant(), Nombre = nombre, PrecioUnitario = 5m, PrecioCompra = 2m, CodigoIva = "IVA10", Tipo = "Bien", ControlarStock = true, Seguimiento = seguimiento, FamiliaId = familia,
    });

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object cuerpo) => (await LeerAsync<IdResp>(c.PostAsJsonAsync(ruta, cuerpo))).Id;

    private static async Task<T> LeerAsync<T>(Task<HttpResponseMessage> peticion)
    {
        var r = await peticion;
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<string> ErrorAsync(Task<HttpResponseMessage> peticion, HttpStatusCode estado = HttpStatusCode.BadRequest)
    {
        var r = await peticion;
        r.StatusCode.Should().Be(estado, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ErrorResp>())!.Codigo;
    }

    private static async Task EntrarAsync(HttpClient c, Guid producto, Guid almacen, decimal cantidad, Guid? ubicacion = null, string? lote = null, DateOnly? fecha = null, decimal coste = 2m)
    {
        var r = await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = producto, AlmacenId = almacen, UbicacionId = ubicacion, Cantidad = cantidad, CosteUnitario = coste, Lote = lote, Fecha = fecha });
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
    }

    private static Task<RecuentoResp> AbrirAsync(HttpClient c, object cuerpo) => LeerAsync<RecuentoResp>(c.PostAsJsonAsync("/inventario/recuentos", cuerpo));

    private static Task<RecuentoResp> ContarAsync(HttpClient c, RecuentoResp r, params (string Codigo, string? Lote, decimal? Cantidad)[] conteos) =>
        LeerAsync<RecuentoResp>(c.PutAsJsonAsync($"/inventario/recuentos/{r.Id}/conteo", new
        {
            Lineas = conteos.Select(x => new { LineaId = r.Detalle!.Single(l => l.Codigo == x.Codigo && l.Lote == x.Lote).Id, x.Cantidad }),
        }));

    private static Task<RecuentoResp> PasoAsync(HttpClient c, RecuentoResp r, string paso, object? cuerpo = null) =>
        LeerAsync<RecuentoResp>(cuerpo is null ? c.PostAsync($"/inventario/recuentos/{r.Id}/{paso}", null) : c.PostAsJsonAsync($"/inventario/recuentos/{r.Id}/{paso}", cuerpo));

    private static async Task<List<(string? Ubicacion, string? Lote, decimal Cantidad)>> StockAsync(HttpClient c, Guid producto) =>
        (await c.GetFromJsonAsync<List<ExistenciaResp>>($"/inventario/stock/producto/{producto}"))!.Where(e => e.Cantidad != 0m).Select(e => (e.UbicacionCodigo, e.Lote, e.Cantidad))
            .OrderBy(e => e.UbicacionCodigo, StringComparer.Ordinal).ThenBy(e => e.Lote, StringComparer.Ordinal).ToList();

    private static async Task<string> TextoAsync(HttpClient c, string ruta)
    {
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync(ruta));
        return string.Join(" ", pdf.GetPages().Select(p => p.Text));
    }

    [Fact]
    public async Task Se_cuenta_a_ciegas_aparece_un_lote_se_da_otra_vuelta_y_se_regulariza_con_su_documento()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/empresas/actual/metodo-valoracion", new { MetodoValoracion = "Pmp" })).IsSuccessStatusCode.Should().BeTrue();
        var almacen = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "GEN", Nombre = "General" });
        var (caja, zumo) = (await ArticuloAsync(c, "Caja"), await ArticuloAsync(c, "Zumo", "Lote"));
        await EntrarAsync(c, caja, almacen, 10m, coste: 3m);
        await EntrarAsync(c, zumo, almacen, 8m, lote: "V");

        var r = await AbrirAsync(c, new { AlmacenId = almacen, Descripcion = "Inventario anual", Ciego = true });
        (r.Numero, r.Estado, r.Alcance, r.SinVerTeorico, r.Lineas).Should().Be(($"REC{Ayudas.Hoy.Year}/000001", "Abierto", null, true, 2));
        r.CreadoPorNombre.Should().NotBeNull();
        r.Detalle!.Should().OnlyContain(l => l.StockTeorico == null && l.StockActual == null && l.CosteUnitario == null, "quien cuenta no ve lo que dice el programa");
        (await TextoAsync(c, $"/inventario/recuentos/{r.Id}/hoja.pdf?teorico=true")).Should().Contain("Hoja de recuento").And.Contain("Todo el almacén").And.NotContain("10 ud");

        r = await ContarAsync(c, r, ("CAJA", null, 7m), ("ZUMO", "V", 8m));
        (r.Contadas, r.ConDiferencia, r.DiferenciaNeta, r.Falta).Should().Be((2, 0, 0m, 0m), "a ciegas tampoco se dice que no cuadra");
        r.Detalle!.Should().OnlyContain(l => l.Diferencia == 0m && l.Importe == null);
        (await ErrorAsync(c.PostAsync($"/inventario/recuentos/{r.Id}/aplicar", null))).Should().Be("recuento.sin_revisar");

        // Lo que aparece sin estar en la hoja se añade; un artículo por lotes, diciendo de cuál.
        (await ErrorAsync(c.PostAsJsonAsync($"/inventario/recuentos/{r.Id}/lineas", new { ProductoId = zumo, Cantidad = 2m }))).Should().Be("inventario.lote_obligatorio");
        (await ErrorAsync(c.PostAsJsonAsync($"/inventario/recuentos/{r.Id}/lineas", new { ProductoId = zumo, Cantidad = 2m, Lote = "V" }), HttpStatusCode.Conflict)).Should().Be("recuento.linea_repetida");
        r = await LeerAsync<RecuentoResp>(c.PostAsJsonAsync($"/inventario/recuentos/{r.Id}/lineas", new { ProductoId = zumo, Cantidad = 2m, Lote = "PERDIDO", Caducidad = Ayudas.Hoy.AddDays(90), Observaciones = "Detrás del palé" }));

        r = await PasoAsync(c, r, "contado");
        (r.Estado, r.SinVerTeorico, r.ConDiferencia, r.DiferenciaNeta, r.Falta, r.Sobra).Should().Be(("Contado", false, 2, -1m, 9m, 4m));
        (await ErrorAsync(c.PutAsJsonAsync($"/inventario/recuentos/{r.Id}/conteo", new { Lineas = new[] { new { LineaId = r.Detalle![0].Id, Cantidad = 1m } } }))).Should().Be("recuento.no_abierto");

        // La caja no convence: se cuenta otra vez, y mientras tanto sale una por otro lado.
        r = await PasoAsync(c, r, "reabrir", new { Lineas = new[] { r.Detalle!.Single(l => l.Codigo == "CAJA").Id } });
        r = await ContarAsync(c, r, ("CAJA", null, 9m));
        r = await PasoAsync(c, r, "contado");
        var linea = r.Detalle!.Single(l => l.Codigo == "CAJA");
        (linea.ConteoAnterior, linea.StockTeorico, linea.CantidadContada, linea.Diferencia, linea.CosteUnitario, linea.Importe).Should().Be((7m, 10m, 9m, -1m, 3m, -3m));
        linea.ContadoPorNombre.Should().NotBeNull();
        (await c.PostAsJsonAsync("/inventario/salida", new { ProductoId = caja, AlmacenId = almacen, Cantidad = 1m })).IsSuccessStatusCode.Should().BeTrue();

        r = await PasoAsync(c, r, "aplicar", new { });
        (r.Estado, r.Falta, r.Sobra, r.RegularizacionNumero).Should().Be(("Aplicado", 3m, 4m, $"REG{Ayudas.Hoy.Year}/000001"));
        r.AplicadoPorNombre.Should().NotBeNull();
        (await StockAsync(c, caja)).Should().Equal((null, null, 8m));
        (await StockAsync(c, zumo)).Should().Equal((null, "PERDIDO", 2m), (null, "V", 8m));

        var documento = (await c.GetFromJsonAsync<DocumentoResp>($"/inventario/documentos/{r.RegularizacionId}"))!;
        (documento.Tipo, documento.Motivo, documento.Referencia, documento.Importe, documento.RecuentoId).Should().Be(("Regularizacion", "Diferencia de inventario", r.Numero, 1m, r.Id));
        documento.Lineas.Select(l => (l.Codigo, l.Lote, l.Habia, l.Cantidad, l.CosteUnitario, l.Importe)).Should().Equal(("CAJA", null, 9m, 8m, 3m, -3m), ("ZUMO", "PERDIDO", 0m, 2m, 2m, 4m));
        (await TextoAsync(c, $"/inventario/recuentos/{r.Id}/diferencias.pdf")).Should().Contain("DIFERENCIAS DE INVENTARIO").And.Contain("Detrás del palé").And.Contain("Sobrante de recuento").And.Contain("1,00");
        (await c.GetStringAsync($"/inventario/recuentos/{r.Id}/lineas.csv")).Should().Contain("CAJA;Caja;;ud;10;9;-1;3;-3;7;No");

        // En la lista, lo mismo sin abrir cada uno; y al anular su documento, todo vuelve y el recuento lo dice.
        (await c.PostAsJsonAsync($"/inventario/documentos/{r.RegularizacionId}/anular", new { Motivo = "Mal contado" })).IsSuccessStatusCode.Should().BeTrue();
        var enLista = (await c.GetFromJsonAsync<List<RecuentoResp>>("/inventario/recuentos?estado=Aplicado"))!.Single();
        (enLista.Numero, enLista.Lineas, enLista.Contadas, enLista.ConDiferencia, enLista.DiferenciaNeta, enLista.Falta, enLista.Sobra, enLista.RegularizacionNumero, enLista.RegularizacionAnulada)
            .Should().Be((r.Numero, 3, 3, 2, 1m, 3m, 4m, r.RegularizacionNumero, true));
        (await StockAsync(c, caja)).Should().Equal((null, null, 9m));
        (await StockAsync(c, zumo)).Should().Equal((null, "V", 8m));
        (await c.GetFromJsonAsync<List<RecuentoResp>>("/inventario/recuentos?estado=Abierto")).Should().BeEmpty();
    }

    [Fact]
    public async Task Se_elige_que_contar_por_zona_ubicaciones_familia_o_lo_que_hace_mas_que_no_se_cuenta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var almacen = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "GEN", Nombre = "General" });
        async Task<Guid> SitioAsync(string codigo, string zona, int orden) => await CrearAsync(c, "/inventario/ubicaciones", new { AlmacenId = almacen, Codigo = codigo, Nombre = codigo, Zona = zona, OrdenPicking = orden });
        var (a1, a2, b1) = (await SitioAsync("A-01", "Seco", 2), await SitioAsync("A-02", "Seco", 1), await SitioAsync("B-01", "Frío", 3));
        var bebidas = await CrearAsync(c, "/familias", new { Nombre = "Bebidas" });
        var refrescos = await CrearAsync(c, "/familias", new { Nombre = "Refrescos", PadreId = bebidas });
        var (agua, cola, pan) = (await ArticuloAsync(c, "Agua", familia: bebidas), await ArticuloAsync(c, "Cola", familia: refrescos), await ArticuloAsync(c, "Pan"));
        await EntrarAsync(c, agua, almacen, 5m, a1);
        await EntrarAsync(c, cola, almacen, 6m, a2);
        await EntrarAsync(c, cola, almacen, 1m, b1);
        await EntrarAsync(c, pan, almacen, 7m, b1);

        async Task<(int, int, int, int, string?)> CalcularAsync(object que)
        {
            var a = await LeerAsync<AlcanceResp>(c.PostAsJsonAsync("/inventario/recuentos/calcular", que));
            return (a.Lineas, a.Articulos, a.Ubicaciones, a.NuncaContados, a.Alcance);
        }

        (await CalcularAsync(new { AlmacenId = almacen })).Should().Be((4, 3, 3, 3, null));
        (await CalcularAsync(new { AlmacenId = almacen, Zona = "seco" })).Should().Be((2, 2, 2, 2, "Zona seco"));
        (await CalcularAsync(new { AlmacenId = almacen, UbicacionDesde = "A-02", UbicacionHasta = "B-01" })).Should().Be((3, 2, 2, 2, "De la A-02 a la B-01"));
        (await CalcularAsync(new { AlmacenId = almacen, Familias = new[] { bebidas } })).Should().Be((3, 2, 3, 2, "Bebidas"), "con sus subfamilias");
        (await CalcularAsync(new { AlmacenId = almacen, Articulos = new[] { pan, agua } })).Should().Be((2, 2, 2, 2, "Agua, Pan"));
        (await CalcularAsync(new { AlmacenId = almacen, Zona = "Congelado" })).Should().Be((0, 0, 0, 0, "Zona Congelado"));
        (await ErrorAsync(c.PostAsJsonAsync("/inventario/recuentos", new { AlmacenId = almacen, Zona = "Congelado" }))).Should().Be("recuento.sin_existencias");
        (await ErrorAsync(c.PostAsJsonAsync("/inventario/recuentos", new { AlmacenId = almacen, Familias = new[] { Guid.NewGuid() } }))).Should().Be("recuento.familia");

        // La hoja va por el recorrido del almacén, y a la siguiente vuelta tocan los que quedaron sin contar.
        var r = await AbrirAsync(c, new { AlmacenId = almacen, Familias = new[] { bebidas } });
        r.Detalle!.Select(l => (l.Orden, l.UbicacionCodigo, l.Codigo)).Should().Equal((1, "A-02", "COLA"), (2, "A-01", "AGUA"), (3, "B-01", "COLA"));
        (await TextoAsync(c, $"/inventario/recuentos/{r.Id}/hoja.pdf?teorico=true")).Should().Contain("6 ud").And.Contain("A-02").And.Contain("Bebidas");
        await LeerAsync<RecuentoResp>(c.PutAsJsonAsync($"/inventario/recuentos/{r.Id}/conteo", new { Lineas = r.Detalle!.Select(l => new { LineaId = l.Id, Cantidad = l.StockTeorico }) }));
        r = await PasoAsync(c, r, "aplicar");
        (r.Estado, r.RegularizacionId, r.ConDiferencia).Should().Be(("Aplicado", null, 0), "todo cuadraba: no hay nada que corregir");
        (await CalcularAsync(new { AlmacenId = almacen, SinContarDesde = Ayudas.Hoy })).Should().Be((1, 1, 1, 1, $"Sin contar desde el {Ayudas.Hoy:dd/MM/yyyy}"));
        (await CalcularAsync(new { AlmacenId = almacen, Cuantos = 1 })).Should().Be((1, 1, 1, 1, "Artículo con el recuento más antiguo"));
        (await CalcularAsync(new { AlmacenId = almacen, Cuantos = 2 })).Should().Be((2, 2, 2, 1, "Los 2 artículos con el recuento más antiguo"));
    }

    [Fact]
    public async Task El_inventario_de_un_dia_pasado_se_regulariza_con_esa_fecha_y_lo_que_no_se_conto_se_da_por_perdido()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var almacen = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "GEN", Nombre = "General" });
        var (caja, saco, nuevo) = (await ArticuloAsync(c, "Caja"), await ArticuloAsync(c, "Saco"), await ArticuloAsync(c, "Nuevo"));
        var dia = Ayudas.Hoy.AddDays(-5);
        await EntrarAsync(c, caja, almacen, 10m, fecha: dia.AddDays(-1));
        await EntrarAsync(c, saco, almacen, 4m, fecha: dia);
        await EntrarAsync(c, nuevo, almacen, 9m, fecha: Ayudas.Hoy);
        (await c.PostAsJsonAsync("/inventario/salida", new { ProductoId = caja, AlmacenId = almacen, Cantidad = 10m, Fecha = Ayudas.Hoy.AddDays(-2) })).IsSuccessStatusCode.Should().BeTrue();

        (await ErrorAsync(c.PostAsJsonAsync("/inventario/recuentos", new { AlmacenId = almacen, Fecha = Ayudas.Hoy.AddDays(1) }))).Should().Be("recuento.fecha_futura");
        var r = await AbrirAsync(c, new { AlmacenId = almacen, Fecha = dia });
        r.Detalle!.Select(l => (l.Codigo, l.StockTeorico, l.StockActual)).Should().Equal(("CAJA", 10m, 0m), ("SACO", 4m, 4m));
        r = await ContarAsync(c, r, ("CAJA", null, 11m));
        r = await PasoAsync(c, r, "aplicar", new { SinContarACero = true });
        r.Detalle!.Select(l => (l.Codigo, l.CantidadContada, l.Diferencia)).Should().Equal(("CAJA", 11m, 1m), ("SACO", 0m, -4m));
        (await StockAsync(c, caja)).Should().Equal((null, null, 1m));
        (await StockAsync(c, saco)).Should().BeEmpty();
        (await StockAsync(c, nuevo)).Should().Equal((null, null, 9m));
        (await c.GetFromJsonAsync<DocumentoResp>($"/inventario/documentos/{r.RegularizacionId}"))!.Fecha.Should().Be(dia);
        (await ErrorAsync(c.PostAsync($"/inventario/recuentos/{r.Id}/anular", null))).Should().Be("recuento.no_abierto");
    }

    [Fact]
    public async Task Con_el_almacen_en_marcha_lo_vendido_antes_de_contar_no_es_una_diferencia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var almacen = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "GEN", Nombre = "General" });
        var caja = await ArticuloAsync(c, "Caja");
        await EntrarAsync(c, caja, almacen, 10m);
        var r = await AbrirAsync(c, new { AlmacenId = almacen, AlmacenEnMarcha = true });
        (await c.PostAsJsonAsync("/inventario/salida", new { ProductoId = caja, AlmacenId = almacen, Cantidad = 4m })).IsSuccessStatusCode.Should().BeTrue();
        r = await ContarAsync(c, r, ("CAJA", null, 5m));
        (r.Detalle![0].StockTeorico, r.Detalle![0].Diferencia).Should().Be((6m, -1m));
        await PasoAsync(c, r, "aplicar");
        (await StockAsync(c, caja)).Should().Equal((null, null, 5m));
    }

    [Fact]
    public async Task Un_numero_de_serie_no_puede_quedar_en_dos_sitios()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var almacen = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "GEN", Nombre = "General" });
        var tienda = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "TIE", Nombre = "Tienda" });
        var (caja, bascula) = (await ArticuloAsync(c, "Caja"), await ArticuloAsync(c, "Bascula", "Serie"));
        await EntrarAsync(c, caja, almacen, 1m);
        await EntrarAsync(c, bascula, tienda, 1m, lote: "S1");
        var r = await AbrirAsync(c, new { AlmacenId = almacen });
        (await ErrorAsync(c.PostAsJsonAsync($"/inventario/recuentos/{r.Id}/lineas", new { ProductoId = bascula, Cantidad = 2m, Lote = "S1" }))).Should().Be("inventario.series_no_cuadran");
        r = await LeerAsync<RecuentoResp>(c.PostAsJsonAsync($"/inventario/recuentos/{r.Id}/lineas", new { ProductoId = bascula, Cantidad = 1m, Lote = "S1" }));
        (await ErrorAsync(c.PostAsync($"/inventario/recuentos/{r.Id}/aplicar", null), HttpStatusCode.Conflict)).Should().Be("recuento.serie_repetida");
        (await StockAsync(c, bascula)).Should().ContainSingle("sin efecto en las existencias");

        r = await LeerAsync<RecuentoResp>(c.DeleteAsync($"/inventario/recuentos/{r.Id}/lineas/{r.Detalle!.Single(l => l.Anadida).Id}"));
        r.Lineas.Should().Be(1);
        (await ErrorAsync(c.DeleteAsync($"/inventario/recuentos/{r.Id}/lineas/{r.Detalle![0].Id}"))).Should().Be("recuento.linea_de_la_foto");
    }

    [Fact]
    public async Task En_un_almacen_compartido_cada_empresa_cuenta_lo_suyo()
    {
        var (c, una) = await Ayudas.ConEmpresaAsync(_fabrica);
        async Task UsarAsync(Guid empresa) =>
            c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<SeleccionResp>(c.PostAsync($"/empresas/{empresa}/seleccionar", null))).Token);
        var grupo = (await c.GetFromJsonAsync<IdResp>("/grupos/actual"))!.Id;
        var otra = await CrearAsync(c, "/empresas", new { Nif = Ayudas.GenerarNif(), RazonSocial = "Otra SL", GrupoId = grupo });
        var almacen = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "COMUN", Nombre = "Común", EsCompartido = true });
        var caja = await ArticuloAsync(c, "Caja");
        await EntrarAsync(c, caja, almacen, 10m);
        await UsarAsync(otra);
        await EntrarAsync(c, caja, almacen, 3m);

        // La que no es dueña del almacén también cuenta, pero solo su mercancía.
        var suyo = await AbrirAsync(c, new { AlmacenId = almacen });
        suyo.Detalle!.Single().StockTeorico.Should().Be(3m);
        await ContarAsync(c, suyo, ("CAJA", null, 2m));
        await PasoAsync(c, suyo, "aplicar");
        (await StockAsync(c, caja)).Should().Equal((null, null, 2m));

        await UsarAsync(una);
        (await StockAsync(c, caja)).Should().Equal((null, null, 10m));
        (await c.GetFromJsonAsync<List<RecuentoResp>>("/inventario/recuentos")).Should().BeEmpty();
        (await c.GetAsync($"/inventario/recuentos/{suyo.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await AbrirAsync(c, new { AlmacenId = almacen })).Numero.Should().EndWith("/000001", "cada empresa lleva su cuenta");
    }
}
