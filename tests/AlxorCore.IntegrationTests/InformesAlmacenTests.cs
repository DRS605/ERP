using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Kardex valorado, valoración a una fecha, entradas y salidas por periodo, rotación, coste de lo fabricado, existencias en negativo y cuenta de
/// existencias por almacén (AL6b). Todo pasa el año anterior, para que ninguna fecha sea futura.
/// </summary>
public sealed class InformesAlmacenTests : IClassFixture<FabricaApiPruebas>
{
    private static readonly int Anio = Ayudas.Hoy.Year - 1;

    private readonly FabricaApiPruebas _fabrica;

    public InformesAlmacenTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Title, string? Codigo);
    private sealed record MovidoDto(decimal Cantidad, decimal Importe);
    private sealed record LineaKardexDto(DateOnly Fecha, string Clase, decimal Cantidad, decimal Saldo, decimal Coste, decimal Importe, decimal Valor, string? Almacen, string? Usuario);
    private sealed record KardexDto(decimal SaldoInicial, decimal ValorInicial, decimal SaldoFinal, decimal ValorFinal, MovidoDto Entradas, MovidoDto Salidas, List<LineaKardexDto> Lineas);
    private sealed record FilaValoracionDto(Guid? ProductoId, string Nombre, string? Familia, string? Almacen, string? Lote, Guid? LoteId, decimal? Cantidad, decimal? Coste, decimal Valor, decimal? CosteLote, decimal Porcentaje, int Articulos);
    private sealed record ValoracionDto(DateOnly Fecha, string Metodo, decimal Valor, int Articulos, int Negativos, int SinCoste, List<FilaValoracionDto> Filas, List<string> Filtros);
    private sealed record FilaMovimientosDto(Guid? ProductoId, string Nombre, MovidoDto Inicial, MovidoDto Compras, MovidoDto Fabricado, MovidoDto OtrasEntradas, MovidoDto Ventas, MovidoDto Componentes, MovidoDto Consumos,
        MovidoDto Bajas, MovidoDto Regularizaciones, MovidoDto Traspasos, decimal CambioDeValor, MovidoDto Final);
    private sealed record MovimientosDto(DateOnly Desde, DateOnly Hasta, List<FilaMovimientosDto> Filas, FilaMovimientosDto Total);
    private sealed record FilaRotacionDto(Guid ProductoId, string Articulo, decimal Hay, decimal Valor, decimal Medio, decimal Salidas, decimal? Rotacion, decimal? Cobertura, DateOnly? UltimaEntrada, DateOnly? UltimaSalida, int? DiasParado);
    private sealed record RotacionDto(List<FilaRotacionDto> Filas, decimal Valor, decimal SinSalidas, decimal? Rotacion);
    private sealed record OrdenDto(Guid Id, string Estado, decimal? CosteComponentes, decimal? OtrosCostes, decimal? CosteUnitario);
    private sealed record PreparadoDto(Guid DocumentoId, string Almacen, int Negativos, int Lineas);
    private sealed record LineaDocumentoDto(Guid ProductoId, decimal Cantidad, string? Lote);
    private sealed record DocumentoDto(Guid Id, string Tipo, string Estado, string? Numero, List<LineaDocumentoDto> Lineas);
    private sealed record ExistenciaDto(decimal Cantidad, string? Lote);
    private sealed record LineaCuentaDto(string Cuenta, string CuentaVariacion, decimal Calculado, int Articulos);
    private sealed record PrevisionDto(List<LineaCuentaDto> Lineas);
    private sealed record InvitadoDto(string EnlaceContrasena);
    private sealed record TokenDto(string Token);

    private static string Dia(int mes, int dia) => new DateOnly(Anio, mes, dia).ToString("yyyy-MM-dd");

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> IdAsync(HttpResponseMessage r) => (await LeerAsync<IdDto>(r)).Id;

    private static async Task HechoAsync(HttpResponseMessage r) => r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());

    private async Task<HttpClient> EmpresaAsync(string metodo = "Pmp")
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await HechoAsync(await c.PutAsJsonAsync("/empresas/actual/metodo-valoracion", new { MetodoValoracion = metodo }));
        return c;
    }

    private static async Task<Guid> AlmacenAsync(HttpClient c, string codigo, string nombre) => await IdAsync(await c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = codigo, Nombre = nombre }));

    private static async Task<Guid> ArticuloAsync(HttpClient c, string nombre, string? familia = null, decimal coste = 0m, string trazabilidad = "Ninguna") =>
        await IdAsync(await c.PostAsJsonAsync("/productos", new { Nombre = nombre, Tipo = "Bien", PrecioUnitario = 10m, PrecioCompra = coste, CodigoIva = "IVA21", Familia = familia, ControlarStock = true, Trazabilidad = trazabilidad }));

    private static async Task EntraAsync(HttpClient c, Guid articulo, Guid almacen, decimal cantidad, decimal? coste, string fecha, string? lote = null) =>
        await HechoAsync(await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = articulo, AlmacenId = almacen, Cantidad = cantidad, CosteUnitario = coste, Fecha = fecha, Lote = lote }));

    /// <summary>100 a 2 €, salen 30, 70 a 4 € (medio: 3 €), 40 a la tienda y 10 gastadas allí.</summary>
    private async Task<(HttpClient C, Guid General, Guid Tienda, Guid Caja)> AnioDeCajasAsync()
    {
        var c = await EmpresaAsync();
        var (general, tienda) = (await AlmacenAsync(c, "GEN", "General"), await AlmacenAsync(c, "TDA", "Tienda"));
        await HechoAsync(await c.PostAsJsonAsync("/familias", new { Nombre = "Envases" }));
        var caja = await ArticuloAsync(c, "Caja", "Envases");
        await EntraAsync(c, caja, general, 100m, 2m, Dia(1, 10));
        await HechoAsync(await c.PostAsJsonAsync("/inventario/salida", new { ProductoId = caja, AlmacenId = general, Cantidad = 30m, Fecha = Dia(2, 10), Motivo = "Rotura" }));
        await EntraAsync(c, caja, general, 70m, 4m, Dia(3, 10));
        await HechoAsync(await c.PostAsJsonAsync("/inventario/traspaso", new { ProductoId = caja, AlmacenOrigenId = general, AlmacenDestinoId = tienda, Cantidad = 40m, Fecha = Dia(4, 10) }));
        await HechoAsync(await c.PostAsJsonAsync("/inventario/consumo", new { ProductoId = caja, AlmacenId = tienda, Cantidad = 10m, Fecha = Dia(5, 10) }));
        return (c, general, tienda, caja);
    }

    [Fact]
    public async Task El_kardex_dice_lo_que_vale_cada_movimiento_y_lo_que_queda()
    {
        var (c, _, tienda, caja) = await AnioDeCajasAsync();

        var k = (await c.GetFromJsonAsync<KardexDto>($"/inventario/kardex/{caja}"))!;
        k.Lineas.Select(l => (l.Clase, l.Cantidad, l.Coste, l.Importe, l.Saldo, l.Valor)).Should().Equal(
            [("OtraEntrada", 100m, 2m, 200m, 100m, 200m), ("Baja", -30m, 2m, -60m, 70m, 140m), ("OtraEntrada", 70m, 4m, 280m, 140m, 420m), ("Consumo", -10m, 3m, -30m, 130m, 390m)],
            "lo que va de un almacén a otro no cambia lo que tiene la empresa");
        k.Entradas.Should().Be(new MovidoDto(170m, 480m));
        k.Salidas.Should().Be(new MovidoDto(-40m, -90m));
        k.Lineas.Should().OnlyContain(l => l.Usuario != null && l.Almacen != null);

        var desdeMarzo = (await c.GetFromJsonAsync<KardexDto>($"/inventario/kardex/{caja}?desde={Dia(3, 1)}&hasta={Dia(4, 30)}"))!;
        (desdeMarzo.SaldoInicial, desdeMarzo.ValorInicial, desdeMarzo.SaldoFinal, desdeMarzo.ValorFinal, desdeMarzo.Lineas.Count).Should().Be((70m, 140m, 140m, 420m, 1));

        var enTienda = (await c.GetFromJsonAsync<KardexDto>($"/inventario/kardex/{caja}?almacenId={tienda}"))!;
        enTienda.Lineas.Select(l => (l.Clase, l.Cantidad, l.Importe, l.Saldo, l.Valor)).Should().Equal(("TraspasoEntrada", 40m, 120m, 40m, 120m), ("Consumo", -10m, -30m, 30m, 90m));

        (await c.GetAsync($"/inventario/kardex/{caja}?desde={Dia(5, 1)}&hasta={Dia(4, 1)}")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var csv = await c.GetStringAsync($"/inventario/kardex/{caja}/lista.csv");
        csv.Should().Contain("Baja;Rotura").And.Contain("Final;;;;;;;;130;;;390");
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync($"/inventario/kardex/{caja}/lista.pdf"));
        pdf.GetPage(1).Text.Should().Contain("Kardex").And.Contain("420,00").And.Contain("390,00");
    }

    [Fact]
    public async Task La_valoracion_se_reparte_por_almacen_y_por_familia_y_se_sabe_la_de_cualquier_dia()
    {
        var (c, general, _, caja) = await AnioDeCajasAsync();
        var sinCoste = await ArticuloAsync(c, "Regalo");
        await EntraAsync(c, sinCoste, general, 5m, null, Dia(1, 5));

        var hoy = (await c.GetFromJsonAsync<ValoracionDto>("/inventario/informes/valoracion?detalle=ArticuloAlmacen"))!;
        hoy.Filas.Where(f => f.ProductoId == caja).Select(f => (f.Almacen, f.Cantidad, f.Coste, f.Valor)).Should().Equal(("General", 100m, 3m, 300m), ("Tienda", 30m, 3m, 90m));
        (hoy.Metodo, hoy.Valor, hoy.Articulos, hoy.SinCoste, hoy.Negativos).Should().Be(("Pmp", 390m, 2, 1, 0));

        var marzo = (await c.GetFromJsonAsync<ValoracionDto>($"/inventario/informes/valoracion?fecha={Dia(3, 31)}&detalle=Familia"))!;
        marzo.Filas.Select(f => (f.Nombre, f.Valor, f.Articulos, f.Porcentaje)).Should().Equal(("Envases", 420m, 1, 100m), ("Sin familia", 0m, 1, 0m));

        var soloTienda = (await c.GetFromJsonAsync<ValoracionDto>($"/inventario/informes/valoracion?detalle=Almacen&texto=caja"))!;
        soloTienda.Filas.Select(f => (f.Nombre, f.Valor)).Should().Equal(("General", 300m), ("Tienda", 90m));
        soloTienda.Filtros.Should().Equal("«caja»");

        (await c.GetAsync($"/inventario/informes/valoracion?fecha={Ayudas.Hoy.AddDays(1):yyyy-MM-dd}")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.GetStringAsync("/inventario/informes/valoracion/lista.csv?detalle=Articulo")).Should().Contain(";Caja;Envases;").And.Contain(";130;").And.Contain(";390;");
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync("/inventario/informes/valoracion/lista.pdf?detalle=Sitio"));
        pdf.GetPage(1).Text.Should().Contain("Valoración de existencias").And.Contain("Tienda").And.Contain("390,00");
    }

    [Fact]
    public async Task Por_lote_se_ve_lo_que_costo_cada_uno_y_entre_todos_suman_lo_que_vale_el_articulo()
    {
        var c = await EmpresaAsync();
        var general = await AlmacenAsync(c, "GEN", "General");
        var queso = await ArticuloAsync(c, "Queso", trazabilidad: "Lote");
        await EntraAsync(c, queso, general, 3m, 1m, Dia(1, 10), "L1");
        await EntraAsync(c, queso, general, 4m, 2m, Dia(2, 10), "L2");

        var v = (await c.GetFromJsonAsync<ValoracionDto>("/inventario/informes/valoracion?detalle=Sitio"))!;

        // 11 € entre 7: a 1,5714 cada uno.
        v.Filas.Select(f => (f.Lote, f.Cantidad, f.Valor, f.CosteLote)).Should().Equal(("L1", 3m, 4.71m, 1m), ("L2", 4m, 6.29m, 2m));
        v.Valor.Should().Be(11m);
        v.Filas.Should().OnlyContain(f => f.LoteId != null);
    }

    [Fact]
    public async Task Las_entradas_y_salidas_del_periodo_cuadran_con_lo_que_habia_y_lo_que_queda()
    {
        var (c, _, tienda, caja) = await AnioDeCajasAsync();

        var m = (await c.GetFromJsonAsync<MovimientosDto>($"/inventario/informes/movimientos?desde={Dia(2, 1)}&hasta={Dia(12, 31)}"))!;
        var f = m.Filas.Should().ContainSingle(x => x.ProductoId == caja).Subject;
        (f.Inicial, f.OtrasEntradas, f.Bajas, f.Consumos, f.Traspasos, f.Final).Should().Be((new MovidoDto(100m, 200m), new MovidoDto(70m, 280m), new MovidoDto(-30m, -60m), new MovidoDto(-10m, -30m),
            new MovidoDto(0m, 0m), new MovidoDto(130m, 390m)));
        f.CambioDeValor.Should().Be(0m);
        m.Total.Final.Importe.Should().Be(390m);

        var enTienda = (await c.GetFromJsonAsync<MovimientosDto>($"/inventario/informes/movimientos?desde={Dia(1, 1)}&hasta={Dia(12, 31)}&almacenId={tienda}"))!.Filas.Should().ContainSingle().Subject;
        (enTienda.Traspasos, enTienda.Consumos, enTienda.Final).Should().Be((new MovidoDto(40m, 120m), new MovidoDto(-10m, -30m), new MovidoDto(30m, 90m)));

        var porFamilia = (await c.GetFromJsonAsync<MovimientosDto>($"/inventario/informes/movimientos?desde={Dia(2, 1)}&hasta={Dia(12, 31)}&porFamilia=true"))!.Filas.Should().ContainSingle().Subject;
        (porFamilia.Nombre, porFamilia.ProductoId, porFamilia.Final).Should().Be(("Envases", null, new MovidoDto(0m, 390m)));

        (await c.GetStringAsync($"/inventario/informes/movimientos/lista.csv?desde={Dia(2, 1)}&hasta={Dia(12, 31)}")).Should().Contain("Bajas (€)").And.Contain(";-30;-60;");
        foreach (var euros in new[] { "false", "true" })
        {
            using var pdf = PdfDocument.Open(await c.GetByteArrayAsync($"/inventario/informes/movimientos/lista.pdf?desde={Dia(2, 1)}&hasta={Dia(12, 31)}&enEuros={euros}"));
            pdf.GetPage(1).Text.Should().Contain("Entradas y salidas").And.Contain(euros == "true" ? "390,00" : "130").And.NotContain("Compras", "las columnas vacías no salen");
        }
    }

    [Fact]
    public async Task La_ultima_compra_deja_ver_lo_que_cambia_el_valor_de_lo_que_ya_habia()
    {
        var c = await EmpresaAsync("UltimaCompra");
        var general = await AlmacenAsync(c, "GEN", "General");
        var a = await ArticuloAsync(c, "Aceite");
        await EntraAsync(c, a, general, 10m, 2m, Dia(1, 10));
        await EntraAsync(c, a, general, 10m, 5m, Dia(3, 10));

        var f = (await c.GetFromJsonAsync<MovimientosDto>($"/inventario/informes/movimientos?desde={Dia(2, 1)}&hasta={Dia(12, 31)}"))!.Filas.Should().ContainSingle().Subject;

        (f.Inicial.Importe, f.OtrasEntradas.Importe, f.CambioDeValor, f.Final.Importe).Should().Be((20m, 50m, 30m, 100m));
    }

    [Fact]
    public async Task La_rotacion_cuenta_lo_que_hay_de_media_y_lo_que_lleva_parado()
    {
        var c = await EmpresaAsync();
        var general = await AlmacenAsync(c, "GEN", "General");
        var (sale, parado) = (await ArticuloAsync(c, "Sale"), await ArticuloAsync(c, "Parado"));
        await EntraAsync(c, sale, general, 100m, 1m, Dia(1, 1));
        await EntraAsync(c, parado, general, 8m, 5m, Dia(1, 1));
        // De 100 a 60 a los diez días: en 20 días, 80 de media.
        await HechoAsync(await c.PostAsJsonAsync("/inventario/consumo", new { ProductoId = sale, AlmacenId = general, Cantidad = 40m, Fecha = Dia(1, 11) }));

        var r = (await c.GetFromJsonAsync<RotacionDto>($"/inventario/informes/rotacion?desde={Dia(1, 1)}&hasta={Dia(1, 20)}"))!;
        var s = r.Filas.Single(f => f.ProductoId == sale);
        (s.Hay, s.Medio, s.Salidas, s.Cobertura, s.UltimaSalida, s.DiasParado).Should().Be((60m, 80m, 40m, 30m, new DateOnly(Anio, 1, 11), 9));
        s.Rotacion.Should().Be(9.13m, "media vuelta en 20 días son 9,125 al año");
        var p = r.Filas.Single(f => f.ProductoId == parado);
        (p.Salidas, p.Rotacion, p.Cobertura, p.UltimaSalida, p.DiasParado).Should().Be((0m, 0m, null, null, 19));
        r.SinSalidas.Should().Be(40m);

        // Lo que llega a mitad del periodo se mide desde ese día: 40 en veinte días, con 80 de media. Con pocos días contados no se dice.
        var nuevo = await ArticuloAsync(c, "Nuevo");
        await EntraAsync(c, nuevo, general, 100m, 1m, Dia(3, 1));
        await HechoAsync(await c.PostAsJsonAsync("/inventario/consumo", new { ProductoId = nuevo, AlmacenId = general, Cantidad = 40m, Fecha = Dia(3, 11) }));
        async Task<FilaRotacionDto> NuevoHastaAsync(string dia) =>
            (await c.GetFromJsonAsync<RotacionDto>($"/inventario/informes/rotacion?desde={Dia(1, 1)}&hasta={dia}&texto=nuevo"))!.Filas.Should().ContainSingle().Subject;
        var n = await NuevoHastaAsync(Dia(3, 20));
        (n.Medio, n.Cobertura, n.Rotacion).Should().Be((80m, 30m, 9.13m));
        n = await NuevoHastaAsync(Dia(3, 12));
        (n.Salidas, n.Cobertura, n.Rotacion).Should().Be((40m, null, null));

        var parados = (await c.GetFromJsonAsync<RotacionDto>($"/inventario/informes/rotacion?desde={Dia(1, 1)}&hasta={Dia(1, 20)}&paradosDias=15"))!;
        parados.Filas.Select(f => f.ProductoId).Should().Equal(parado);

        (await c.GetStringAsync($"/inventario/informes/rotacion/lista.csv?desde={Dia(1, 1)}&hasta={Dia(1, 20)}")).Should().Contain("Días sin movimiento").And.Contain(";9,13;30;");
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync($"/inventario/informes/rotacion/lista.pdf?desde={Dia(1, 1)}&hasta={Dia(1, 20)}"));
        pdf.GetPage(1).Text.Should().Contain("Rotación de existencias").And.Contain("9,13");
    }

    [Fact]
    public async Task Lo_fabricado_entra_a_lo_que_cuestan_sus_componentes_y_los_otros_costes()
    {
        var c = await EmpresaAsync();
        var fabrica = await AlmacenAsync(c, "FAB", "Fábrica");
        var (tabla, pata, mesa) = (await ArticuloAsync(c, "Tabla"), await ArticuloAsync(c, "Pata"), await ArticuloAsync(c, "Mesa", coste: 99m));
        await HechoAsync(await c.PutAsJsonAsync($"/productos/{mesa}/composicion", new { Componentes = new[] { new { ComponenteId = tabla, Cantidad = 1m }, new { ComponenteId = pata, Cantidad = 4m } } }));
        await EntraAsync(c, tabla, fabrica, 20m, 10m, Dia(1, 10));
        await EntraAsync(c, pata, fabrica, 80m, 1.5m, Dia(1, 10));
        var orden = await IdAsync(await c.PostAsJsonAsync("/produccion/ordenes", new { ProductoId = mesa, Cantidad = 10m, AlmacenId = fabrica }));

        (await c.PostAsJsonAsync($"/produccion/ordenes/{orden}/terminar", new { OtrosCostes = -1m })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var hecha = await LeerAsync<OrdenDto>(await c.PostAsJsonAsync($"/produccion/ordenes/{orden}/terminar", new { Fecha = Dia(2, 10), OtrosCostes = 25m }));

        (hecha.Estado, hecha.CosteComponentes, hecha.OtrosCostes, hecha.CosteUnitario).Should().Be(("Terminada", 160m, 25m, 18.5m));
        var k = (await c.GetFromJsonAsync<KardexDto>($"/inventario/kardex/{mesa}"))!;
        k.Lineas.Select(l => (l.Clase, l.Coste, l.Importe, l.Valor)).Should().Equal(("Fabricado", 18.5m, 185m, 185m));
        (await c.GetFromJsonAsync<KardexDto>($"/inventario/kardex/{tabla}"))!.Lineas[^1].Clase.Should().Be("Componente");
        var orden2 = (await c.GetFromJsonAsync<List<OrdenDto>>("/produccion/ordenes"))!.Single();
        orden2.CosteUnitario.Should().Be(18.5m, "se guarda con la orden");
    }

    [Fact]
    public async Task Lo_que_sale_de_clasificar_una_partida_se_reparte_lo_que_costo_la_materia()
    {
        var c = await EmpresaAsync();
        var almacen = await AlmacenAsync(c, "CLF", "Central");
        var (bruto, primera, segunda) = (await ArticuloAsync(c, "Tomate de campo", trazabilidad: "Lote"), await ArticuloAsync(c, "Tomate I", trazabilidad: "Lote"), await ArticuloAsync(c, "Tomate II", trazabilidad: "Lote"));
        var finca = await IdAsync(await c.PostAsJsonAsync("/inventario/fincas", new { Codigo = "F1", Nombre = "Los Álamos" }));
        var partida = await IdAsync(await c.PostAsJsonAsync("/inventario/partidas", new { Codigo = "P-1", ProductoId = bruto, FincaId = finca, Cultivo = "Tomate" }));
        await HechoAsync(await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = bruto, AlmacenId = almacen, Cantidad = 500m, Lote = "P-1", PartidaId = partida, CosteUnitario = 0.9m }));

        await HechoAsync(await c.PostAsJsonAsync("/inventario/clasificaciones", new
        {
            PartidaId = partida, ProductoOrigenId = bruto, AlmacenId = almacen, LoteOrigen = "P-1", CantidadOrigen = 500m,
            Salidas = new[] { new { ProductoDestinoId = primera, Categoria = "I", Cantidad = 300m }, new { ProductoDestinoId = segunda, Categoria = "II", Cantidad = 150m } },
        }));

        // 450 € entre los 450 kg que salen: los 50 de merma encarecen los demás.
        var v = (await c.GetFromJsonAsync<ValoracionDto>("/inventario/informes/valoracion"))!;
        v.Filas.Select(f => (f.Nombre, f.Coste, f.Valor)).Should().BeEquivalentTo([("Tomate I", (decimal?)1m, 300m), ("Tomate II", 1m, 150m)]);
        (await c.GetFromJsonAsync<KardexDto>($"/inventario/kardex/{primera}"))!.Lineas.Should().ContainSingle(l => l.Clase == "Fabricado");
    }

    [Fact]
    public async Task Lo_que_esta_en_negativo_se_deja_a_cero_con_una_regularizacion_por_almacen()
    {
        var c = await EmpresaAsync();
        var general = await AlmacenAsync(c, "GEN", "General");
        var (queso, caja) = (await ArticuloAsync(c, "Queso", trazabilidad: "Lote"), await ArticuloAsync(c, "Caja"));

        var nada = await c.PostAsJsonAsync("/inventario/existencias/negativas/preparar", new { });
        nada.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await nada.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo.Should().Be("existencias.sin_negativos");

        // Se vende sin existencias, y después entra lo que faltaba por apuntar.
        foreach (var (articulo, cuanto) in new[] { (queso, 6m), (caja, 3m) })
        {
            await HechoAsync(await c.PostAsJsonAsync($"/productos/{articulo}/stock", new { Tipo = "Salida", Cantidad = cuanto, Motivo = "Venta de mostrador" }));
        }

        await EntraAsync(c, queso, general, 10m, 2m, Ayudas.Hoy.ToString("yyyy-MM-dd"), "L1");
        (await c.GetFromJsonAsync<ValoracionDto>("/inventario/informes/valoracion"))!.Negativos.Should().Be(2);

        var preparados = await LeerAsync<List<PreparadoDto>>(await c.PostAsJsonAsync("/inventario/existencias/negativas/preparar", new { Compensar = true }));
        var p = preparados.Should().ContainSingle().Subject;
        (p.Almacen, p.Negativos, p.Lineas).Should().Be(("General", 2, 3));
        var otraVez = await LeerAsync<List<PreparadoDto>>(await c.PostAsJsonAsync("/inventario/existencias/negativas/preparar", new { Compensar = true }));
        otraVez.Single().DocumentoId.Should().Be(p.DocumentoId, "se rehace el borrador, no se hace otro");

        var borrador = (await c.GetFromJsonAsync<DocumentoDto>($"/inventario/documentos/{p.DocumentoId}"))!;
        (borrador.Tipo, borrador.Estado).Should().Be(("Regularizacion", "Borrador"));
        borrador.Lineas.Select(l => (l.ProductoId, l.Lote, l.Cantidad)).Should().BeEquivalentTo([(queso, (string?)null, 0m), (queso, "L1", 4m), (caja, null, 0m)]);
        await HechoAsync(await c.PostAsync($"/inventario/documentos/{p.DocumentoId}/registrar", null));

        (await c.GetFromJsonAsync<List<ExistenciaDto>>($"/inventario/stock/producto/{queso}"))!.Where(e => e.Cantidad != 0m).Should().Equal(new ExistenciaDto(4m, "L1"));
        (await c.GetFromJsonAsync<List<ExistenciaDto>>($"/inventario/stock/producto/{caja}"))!.Where(e => e.Cantidad != 0m).Should().BeEmpty();
        (await c.GetFromJsonAsync<ValoracionDto>("/inventario/informes/valoracion"))!.Negativos.Should().Be(0);
    }

    [Fact]
    public async Task Un_almacen_con_su_cuenta_se_regulariza_aparte()
    {
        var (c, _, tienda, _) = await AnioDeCajasAsync();
        await HechoAsync(await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" }));

        (await c.PutAsJsonAsync($"/inventario/almacenes/{tienda}", new { CuentaExistencias = "430" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await HechoAsync(await c.PutAsJsonAsync($"/inventario/almacenes/{tienda}", new { CuentaExistencias = "301" }));

        var p = (await c.GetFromJsonAsync<PrevisionDto>($"/contabilidad/existencias?fecha={Dia(12, 31)}"))!;
        p.Lineas.Select(l => (l.Cuenta, l.CuentaVariacion, l.Calculado, l.Articulos)).Should().Equal(("300", "610", 300m, 1), ("301", "610", 90m, 1));
        // Antes de llevarle las cajas no había nada en ella.
        (await c.GetFromJsonAsync<PrevisionDto>($"/contabilidad/existencias?fecha={Dia(3, 31)}"))!.Lineas.Select(l => (l.Cuenta, l.Calculado)).Should().Equal(("300", 420m));
    }

    [Fact]
    public async Task Los_informes_los_ve_quien_solo_consulta_y_cada_empresa_los_suyos()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var general = await AlmacenAsync(c, "GEN", "General");
        var caja = await ArticuloAsync(c, "Caja");
        await EntraAsync(c, caja, general, 10m, 2m, Dia(1, 1));

        var email = Ayudas.EmailUnico();
        var invitado = await LeerAsync<InvitadoDto>(await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Lee", Rol = "solo_lectura" }));
        var lee = _fabrica.CreateClient();
        await HechoAsync(await lee.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.EnlaceContrasena, NuevaContrasena = "contrasena123" }));
        lee.DefaultRequestHeaders.Authorization = new("Bearer", (await LeerAsync<TokenDto>(await lee.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }))).Token);
        lee.DefaultRequestHeaders.Authorization = new("Bearer", (await LeerAsync<TokenDto>(await lee.PostAsync(new Uri($"/empresas/{empresa}/seleccionar", UriKind.Relative), null))).Token);
        string[] informes = [$"/inventario/kardex/{caja}", "/inventario/informes/valoracion", "/inventario/informes/movimientos", "/inventario/informes/rotacion"];
        foreach (var ruta in informes)
        {
            foreach (var formato in new[] { "", "/lista.pdf", "/lista.csv" })
            {
                (await lee.GetAsync(new Uri(ruta + formato, UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK, "{0}", ruta + formato);
            }
        }

        (await lee.PostAsJsonAsync("/inventario/existencias/negativas/preparar", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var otra = await EmpresaAsync();
        (await otra.GetFromJsonAsync<ValoracionDto>("/inventario/informes/valoracion"))!.Filas.Should().BeEmpty();
        (await otra.GetFromJsonAsync<RotacionDto>("/inventario/informes/rotacion"))!.Filas.Should().BeEmpty();
        (await otra.GetAsync(new Uri($"/inventario/kardex/{caja}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
