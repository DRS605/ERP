using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Npgsql;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// C2: los conceptos adicionales de un pedido de compra (portes, envases, seguro, descuentos…), de una línea o de todo el pedido: lo que suman, el coste con el que entra la
/// mercancía, la factura del proveedor y su asiento.
/// </summary>
public sealed class ConceptosPedidoCompraEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ConceptosPedidoCompraEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record ConceptoDto(Guid Id, string Concepto, decimal Valor, string CodigoIva, bool EsAbono, string Calculo, string Destino, string Reparto, string Base, bool PorDefecto, decimal Cantidad, decimal Importe,
        string? Cuenta, Guid? AcreedorId, string? AcreedorNombre, bool EnCoste, Guid? LineaId, bool Facturado, bool Fijado);
    private sealed record EnLineaDto(string Concepto, string Destino, decimal PorUnidad);
    private sealed record LineaDto(Guid Id, string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal PrecioSinConceptos, decimal CosteUnitario, decimal Importe, string? CodigoIva, List<EnLineaDto> Conceptos);
    private sealed record IvaDto(string CodigoIva, decimal Base, decimal Cuota);
    private sealed record TotalesDto(decimal Base, decimal Iva, decimal Total, List<IvaDto> Desglose);
    private sealed record PedidoDto(Guid Id, string Estado, string Divisa, decimal Total, decimal NetoLineas, bool HayQueFacturar, List<LineaDto> Lineas, List<ConceptoDto> Conceptos, TotalesDto? Totales, List<Guid> GastoIds);
    private sealed record PrevistoDto(List<LineaDto> Lineas, List<ConceptoDto> Conceptos, decimal NetoLineas, TotalesDto Totales, List<string> Avisos);
    private sealed record ConceptoFacturaDto(Guid Id, string Concepto, decimal Importe, bool Fijo, bool Incluido);
    private sealed record PropuestaDto(decimal Base, decimal Cuota, decimal Total, List<ConceptoFacturaDto> Conceptos);
    private sealed record DesgloseDto(string CodigoIva, decimal Base);
    private sealed record GastoDto(decimal BaseImponible, string CodigoIva, string? NumeroFacturaProveedor, List<DesgloseDto> Desglose);
    private sealed record ResumenDto(Guid Id, decimal Base, decimal PorRecibir, decimal PorFacturar);
    private sealed record ListaDto(List<ResumenDto> Pedidos);
    private sealed record ApunteDto(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoDto(string Concepto, List<ApunteDto> Apuntes);
    private sealed record SugeridoDto(Guid ProductoId, decimal UltimoPrecio);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<string> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        var problema = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
        problema.Codigo.Should().Be(codigo);
        return problema.Title!;
    }

    private static List<string> Avisos(HttpResponseMessage r) => r.Headers.TryGetValues("X-Avisos", out var v) ? JsonSerializer.Deserialize<List<string>>(Uri.UnescapeDataString(v.Single()))! : [];

    private static async Task<Guid> IdAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static Task<Guid> ProveedorAsync(HttpClient c, string nombre, object? regimen = null) => IdAsync(c, "/proveedores", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), RegimenIva = regimen ?? "General" });

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre, decimal coste, decimal? kilos = 5m, string iva = "IVA10") =>
        IdAsync(c, "/productos", new { Nombre = nombre, PrecioUnitario = coste * 2m, PrecioCompra = coste, CodigoIva = iva, Tipo = "Bien", ControlarStock = true, PesoNeto = kilos });

    private static object Concepto(string concepto, decimal valor, string destino = "Aparte", string calculo = "Importe", int? linea = null, string? iva = null, bool abono = false, bool enCoste = false, Guid? acreedor = null,
        string? cuenta = null, string reparto = "PorImporte", Guid? id = null) =>
        new { Id = id, Concepto = concepto, Valor = valor, CodigoIva = iva, EsAbono = abono, Calculo = calculo, Destino = destino, Reparto = reparto, Linea = linea, EnCoste = enCoste, AcreedorId = acreedor, Cuenta = cuenta };

    private static object Igual(ConceptoDto c, IReadOnlyList<LineaDto> lineas, decimal? valor = null) => new
    {
        c.Id, c.Concepto, Valor = valor ?? c.Valor, c.CodigoIva, c.EsAbono, c.Calculo, c.Destino, c.Reparto, c.Base, c.EnCoste, c.AcreedorId, c.Cuenta,
        Linea = c.LineaId is { } id ? lineas.ToList().FindIndex(l => l.Id == id) + 1 : (int?)null,
    };

    private static object Linea(Guid articulo, decimal cantidad, decimal precio) => new { ProductoId = articulo, Cantidad = cantidad, PrecioUnitario = precio };

    private static async Task<PedidoDto> PedirAsync(HttpClient c, Guid proveedor, object[] lineas, params object[] conceptos) =>
        await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorId = proveedor, Lineas = lineas, Conceptos = conceptos, Confirmar = true }));

    private static async Task<PedidoDto> VerAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<PedidoDto>($"/compras/pedidos/{id}"))!;

    private static Task<HttpResponseMessage> RecibirAsync(HttpClient c, PedidoDto p, params (int Linea, decimal Cantidad)[] lineas) =>
        c.PostAsJsonAsync($"/compras/pedidos/{p.Id}/recibir", new { Lineas = lineas.Select(l => new { LineaPedidoId = p.Lineas[l.Linea].Id, l.Cantidad }) });

    private static async Task<decimal> CosteDeEntradaAsync(Guid articulo)
    {
        await using var bd = new NpgsqlConnection(FabricaApiPruebas.Conexion);
        await bd.OpenAsync();
        await using var orden = new NpgsqlCommand("SELECT set_config('app.lectura_global', 'on', false); SELECT coste_unitario FROM inventario.movimiento_inventario WHERE producto_id = @p ORDER BY fecha DESC LIMIT 1", bd);
        orden.Parameters.AddWithValue("p", articulo);
        await using var lector = await orden.ExecuteReaderAsync();
        await lector.NextResultAsync();
        (await lector.ReadAsync()).Should().BeTrue();
        return lector.GetDecimal(0);
    }

    [Fact]
    public async Task Del_pedido_a_la_entrada_en_almacen_y_a_las_facturas_del_proveedor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, naviera) = (await ProveedorAsync(c, "Hortofrutícola del Segura SL"), await ProveedorAsync(c, "Transportes Vega SL"));
        var (tomate, pepino) = (await ArticuloAsync(c, "Tomate", 20m), await ArticuloAsync(c, "Pepino", 40m, 10m));

        var p = await PedirAsync(c, proveedor, [Linea(tomate, 10m, 20m), Linea(pepino, 5m, 40m)],
            Concepto("Portes", 40m, iva: "IVA21", enCoste: true), Concepto("Envases", 1.5m, calculo: "PorBulto", linea: 1), Concepto("Flete", 100m, "SoloCoste", acreedor: naviera, reparto: "PorKilos"),
            Concepto("Campaña", 5m, calculo: "Porcentaje", abono: true, iva: "IVA10"), Concepto("Selección", 10m, "EnElPrecio", linea: 2));

        p.Conceptos.Select(x => (x.Concepto, x.Cantidad, x.Importe, x.CodigoIva, x.LineaId)).Should().Equal(
            [("Envases", 10m, 15m, "IVA10", p.Lineas[0].Id), ("Selección", 1m, 10m, "IVA10", p.Lineas[1].Id), ("Portes", 1m, 40m, "IVA21", null), ("Flete", 1m, 100m, "IVA21", null), ("Campaña", 1m, -20.5m, "IVA10", null)],
            "primero los de cada línea, con su IVA");
        p.Conceptos[3].AcreedorNombre.Should().Be("Transportes Vega SL");
        p.Lineas.Select(l => (l.PrecioSinConceptos, l.PrecioUnitario)).Should().Equal((20m, 20m), (40m, 42m));
        (p.NetoLineas, p.Total).Should().Be((410m, 444.5m), "el flete lo factura el transportista");
        p.Totales!.Desglose.Select(d => (d.CodigoIva, d.Base)).Should().Equal(("IVA21", 40m), ("IVA10", 404.5m));
        (await c.GetFromJsonAsync<ListaDto>("/compras/pedidos/lista"))!.Pedidos.Single().Base.Should().Be(444.5m);

        // Al almacén entra con todo lo que cuesta: su precio, la parte de los portes y la del flete.
        (await RecibirAsync(c, p, (0, 4m))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await CosteDeEntradaAsync(tomate)).Should().Be(20m + 1.951m + 5m, "de los portes le tocan 19,51 € y del flete, la mitad: pesa lo mismo que el pepino");
        p = await VerAsync(c, p.Id);
        p.Conceptos.Where(x => x.Fijado).Select(x => x.Concepto).Should().Equal("Portes", "Flete");

        // La primera factura no trae los portes.
        var portes = p.Conceptos.Single(x => x.Concepto == "Portes").Id;
        var completa = (await c.GetFromJsonAsync<PropuestaDto>($"/compras/pedidos/{p.Id}/propuesta-factura"))!;
        completa.Conceptos.Select(x => (x.Concepto, x.Importe, x.Fijo, x.Incluido)).Should().Equal(("Envases", 6m, false, true), ("Portes", 40m, true, true), ("Campaña", -4m, false, true));
        var propuesta = (await c.GetFromJsonAsync<PropuestaDto>($"/compras/pedidos/{p.Id}/propuesta-factura?sinConceptos={portes}"))!;
        propuesta.Conceptos.Single(x => x.Fijo).Incluido.Should().BeFalse();
        (propuesta.Base, propuesta.Cuota).Should().Be((82m, 8.2m), "80 de tomate y 6 de envases, con un 5 % menos de lo primero");
        await ProblemaAsync(await c.PostAsJsonAsync($"/compras/pedidos/{p.Id}/facturar", new { SinConceptos = new[] { p.Conceptos[0].Id } }), HttpStatusCode.BadRequest, "pedido.concepto_con_su_mercancia");
        await ProblemaAsync(await c.GetAsync($"/compras/pedidos/{p.Id}/propuesta-factura?sinConceptos={Guid.NewGuid()}"), HttpStatusCode.BadRequest, "pedido.concepto_desconocido");
        p = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync($"/compras/pedidos/{p.Id}/facturar", new { NumeroFacturaProveedor = "F-1", SinConceptos = new[] { portes } }));
        (await c.GetFromJsonAsync<GastoDto>($"/gastos/{p.GastoIds.Single()}"))!.BaseImponible.Should().Be(82m);

        // El resto llega y se factura con ellos, en una sola factura con sus dos tipos de IVA.
        (await RecibirAsync(c, p, (0, 6m), (1, 5m))).StatusCode.Should().Be(HttpStatusCode.Created);
        p = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync($"/compras/pedidos/{p.Id}/facturar", new { NumeroFacturaProveedor = "F-2" }));
        p.Estado.Should().Be("Facturado");
        var gastos = new List<GastoDto>();
        foreach (var id in p.GastoIds)
        {
            gastos.Add((await c.GetFromJsonAsync<GastoDto>($"/gastos/{id}"))!);
        }

        gastos.Single(g => g.NumeroFacturaProveedor == "F-2").Desglose.Select(d => (d.CodigoIva, d.Base)).Should().Equal(("IVA21", 40m), ("IVA10", 322.5m));
        gastos.Sum(g => g.BaseImponible).Should().Be(p.Total);

        // Al anular la factura de los portes, vuelven a faltar.
        var deLosPortes = p.GastoIds[gastos.FindIndex(g => g.NumeroFacturaProveedor == "F-2")];
        (await c.PostAsync($"/gastos/{deLosPortes}/anular", null)).IsSuccessStatusCode.Should().BeTrue();
        (await VerAsync(c, p.Id)).Conceptos.Single(x => x.Concepto == "Portes").Facturado.Should().BeFalse();
    }

    [Fact]
    public async Task El_asiento_de_la_factura_lleva_cada_concepto_a_su_cuenta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" });
        await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true });
        (await c.PutAsJsonAsync("/contabilidad/contabilizar-albaranes", new { Contabilizar = true })).StatusCode.Should().Be(HttpStatusCode.OK);
        var (proveedor, tomate) = (await ProveedorAsync(c, "Hortofrutícola del Segura SL"), await ArticuloAsync(c, "Tomate", 20m, iva: "IVA21"));
        async Task<List<ApunteDto>> UltimoAsync() => (await c.GetFromJsonAsync<List<AsientoDto>>($"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}"))![^1].Apuntes;

        await ProblemaAsync(await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorId = proveedor, Lineas = new[] { Linea(tomate, 1m, 20m) }, Conceptos = new[] { Concepto("Portes", 40m, cuenta: "99999") } }),
            HttpStatusCode.BadRequest, "cargo.cuenta_inexistente");
        var p = await PedirAsync(c, proveedor, [Linea(tomate, 10m, 20m)], Concepto("Portes", 40m, cuenta: "624", enCoste: true), Concepto("Envases", 15m, linea: 1), Concepto("Campaña", 10m, abono: true), Concepto("Selección", 1m, "EnElPrecio", "PorUnidad"));
        (await RecibirAsync(c, p, (0, 10m))).StatusCode.Should().Be(HttpStatusCode.Created);

        var entrada = await UltimoAsync();
        entrada.Single(a => a.CuentaCodigo == "4009").Haber.Should().Be(210m, "de lo recibido se reconoce el precio, con lo que lleva dentro");
        var cuentaDeCompras = entrada.Single(a => a.Debe > 0m).CuentaCodigo;

        (await c.PostAsJsonAsync($"/compras/pedidos/{p.Id}/facturar", new { NumeroFacturaProveedor = "F-1" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var factura = await UltimoAsync();
        factura.Sum(a => a.Debe).Should().Be(factura.Sum(a => a.Haber));
        factura.Single(a => a.CuentaCodigo == "624").Debe.Should().Be(40m);
        factura.Where(a => a.CuentaCodigo == "4009").Sum(a => a.Debe - a.Haber).Should().Be(210m, "lo que se reconoció al recibirlo");
        factura.Where(a => a.CuentaCodigo == cuentaDeCompras).Sum(a => a.Debe - a.Haber).Should().Be(5m, "los envases van a la cuenta de su artículo, menos el descuento");
        factura.Single(a => a.CuentaCodigo == "472").Debe.Should().Be(53.55m);
        factura.Single(a => a.CuentaCodigo.StartsWith("400", StringComparison.Ordinal) && a.Haber > 0m).Haber.Should().Be(308.55m);
    }

    [Fact]
    public async Task El_calculo_previo_da_lo_mismo_que_el_pedido_guardado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, tomate, pepino) = (await ProveedorAsync(c, "Hortofrutícola del Segura SL"), await ArticuloAsync(c, "Tomate", 20m), await ArticuloAsync(c, "Pepino", 40m, null));
        object[] lineas = [Linea(tomate, 10m, 20m), Linea(pepino, 5m, 40m)];
        object[] conceptos = [Concepto("Portes", 40m, "EnElPrecio"), Concepto("Envases", 2m, calculo: "PorBulto", linea: 2), Concepto("Seguro", 1m, calculo: "Porcentaje", linea: 1)];

        var previsto = await LeerAsync<PrevistoDto>(await c.PostAsJsonAsync("/compras/conceptos/calcular", new { ProveedorId = proveedor, Lineas = lineas, Conceptos = conceptos }));
        previsto.Conceptos.Select(x => (x.Concepto, x.Importe)).Should().Equal([("Portes", 40m), ("Envases", 10m), ("Seguro", 2.2m)], "en el orden en que se han mandado");
        previsto.Lineas.Select(l => l.PrecioUnitario).Should().Equal(22m, 44m);
        (await c.GetFromJsonAsync<ListaDto>("/compras/pedidos/lista"))!.Pedidos.Should().BeEmpty("no se guarda nada");

        var p = await PedirAsync(c, proveedor, lineas, conceptos);
        (p.NetoLineas, p.Totales!.Total).Should().Be((previsto.NetoLineas, previsto.Totales.Total));
        p.Lineas.Select(l => l.CosteUnitario).Should().Equal(previsto.Lineas.Select(l => l.CosteUnitario));

        // Sobre un pedido que ya existe, con lo que tiene y sin cambiarlo.
        var sinPepino = await LeerAsync<PrevistoDto>(await c.PostAsJsonAsync("/compras/conceptos/calcular", new
        {
            PedidoId = p.Id, Lineas = new[] { new { p.Lineas[0].Id, Cantidad = 10m, PrecioUnitario = 20m } }, Conceptos = p.Conceptos.Where(x => x.LineaId != p.Lineas[1].Id).Select(x => Igual(x, p.Lineas)),
        }));
        sinPepino.Lineas.Single().PrecioUnitario.Should().Be(24m, "todos los portes son ya para el tomate");
        (await VerAsync(c, p.Id)).Total.Should().Be(p.Total);

        // Sin líneas todavía no hay nada que calcular, y lo que falta se dice.
        var vacio = await LeerAsync<PrevistoDto>(await c.PostAsJsonAsync("/compras/conceptos/calcular", new { ProveedorId = proveedor, Lineas = Array.Empty<object>(), Conceptos = new[] { Concepto("Portes", 40m) } }));
        (vacio.Totales.Total, vacio.Conceptos.Single().Importe).Should().Be((0m, 0m));
        (await ProblemaAsync(await c.PostAsJsonAsync("/compras/conceptos/calcular", new { ProveedorId = proveedor, Lineas = lineas, Conceptos = new[] { Concepto("Ecotasa", 0.1m, "EnElPrecio", "PorKilo") } }),
            HttpStatusCode.BadRequest, "cargo.falta_medida")).Should().Contain("Pepino");
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/conceptos/calcular", new { ProveedorId = proveedor, Lineas = lineas, Conceptos = new[] { Concepto("Portes", 40m, linea: 3) } }), HttpStatusCode.BadRequest,
            "cargo.linea_inexistente");
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/conceptos/calcular", new { PedidoId = Guid.NewGuid(), Lineas = lineas }), HttpStatusCode.NotFound, "pedido.no_encontrado");
    }

    [Fact]
    public async Task Se_cambian_se_quitan_con_su_linea_y_pasan_a_otra_moneda()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, tomate, pepino) = (await ProveedorAsync(c, "Hortofrutícola del Segura SL"), await ArticuloAsync(c, "Tomate", 20m), await ArticuloAsync(c, "Pepino", 40m));
        var p = await PedirAsync(c, proveedor, [Linea(tomate, 10m, 20m), Linea(pepino, 5m, 40m)], Concepto("Selección", 10m, "EnElPrecio", linea: 2), Concepto("Portes", 40m, "EnElPrecio"));
        p.Lineas.Select(l => l.PrecioUnitario).Should().Equal(22m, 46m);
        Task<HttpResponseMessage> CambiarAsync(object datos) => c.PutAsJsonAsync($"/compras/pedidos/{p.Id}", datos);

        // Sin hablar de ellos se quedan, y al cambiar las líneas se vuelven a repartir.
        var otros = await LeerAsync<PedidoDto>(await CambiarAsync(new { Lineas = new object[] { new { p.Lineas[0].Id, Cantidad = 20m, PrecioUnitario = 20m }, new { p.Lineas[1].Id, Cantidad = 5m, PrecioUnitario = 40m } } }));
        otros.Conceptos.Select(x => x.Id).Should().Equal(p.Conceptos.Select(x => x.Id));
        otros.Lineas.Select(l => l.PrecioSinConceptos).Should().Equal(20m, 40m);
        otros.NetoLineas.Should().Be(650m);

        // El de una línea se va con ella.
        var sinPepino = await LeerAsync<PedidoDto>(await CambiarAsync(new { Lineas = new[] { new { p.Lineas[0].Id, Cantidad = 10m, PrecioUnitario = 20m } } }));
        sinPepino.Conceptos.Select(x => x.Concepto).Should().Equal("Portes");
        sinPepino.Lineas.Single().PrecioUnitario.Should().Be(24m);

        // En dólares: los importes pasan al cambio y los precios también.
        var enDolares = await LeerAsync<PedidoDto>(await CambiarAsync(new { Divisa = "USD", Cambio = 1.25m }));
        (enDolares.Divisa, enDolares.NetoLineas, enDolares.Conceptos.Single().Valor, enDolares.Lineas.Single().PrecioSinConceptos).Should().Be(("USD", 300m, 50m, 25m));

        // Se cambia uno, se añade otro y el que no está ya no va.
        var suyo = enDolares.Conceptos.Single();
        var cambiado = await LeerAsync<PedidoDto>(await CambiarAsync(new { Divisa = "USD", Cambio = 1.25m, Conceptos = new[] { Concepto("Seguro", 5m), Igual(suyo, enDolares.Lineas, 30m) } }));
        cambiado.Conceptos.Select(x => (x.Concepto, x.Importe)).Should().Equal(("Seguro", 5m), ("Portes", 30m));
        cambiado.Conceptos[1].Id.Should().Be(suyo.Id);
        cambiado.Total.Should().Be(285m);
        (await LeerAsync<PedidoDto>(await CambiarAsync(new { Divisa = "USD", Cambio = 1.25m, Conceptos = Array.Empty<object>() }))).Total.Should().Be(250m);
        await ProblemaAsync(await CambiarAsync(new { Divisa = "USD", Cambio = 1.25m, Conceptos = new[] { Igual(suyo, enDolares.Lineas) } }), HttpStatusCode.BadRequest, "pedido.concepto_desconocido");
        await ProblemaAsync(await CambiarAsync(new { Divisa = "USD", Cambio = 1.25m, Conceptos = new[] { Concepto("Tasas", 5m, "Suplido") } }), HttpStatusCode.BadRequest, "cargo.suplido_compra");
    }

    [Fact]
    public async Task Con_algo_recibido_ya_no_cambia_lo_que_esta_en_el_coste()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, tomate) = (await ProveedorAsync(c, "Hortofrutícola del Segura SL"), await ArticuloAsync(c, "Tomate", 20m));
        var p = await PedirAsync(c, proveedor, [Linea(tomate, 10m, 20m)], Concepto("Flete", 50m, "SoloCoste"), Concepto("Portes", 40m));
        (await RecibirAsync(c, p, (0, 4m))).StatusCode.Should().Be(HttpStatusCode.Created);
        Task<HttpResponseMessage> CambiarAsync(params object[] conceptos) => c.PutAsJsonAsync($"/compras/pedidos/{p.Id}", new { Conceptos = conceptos });

        await ProblemaAsync(await CambiarAsync(Igual(p.Conceptos[1], p.Lineas)), HttpStatusCode.Conflict, "pedido.concepto_repartido");
        await ProblemaAsync(await CambiarAsync(Igual(p.Conceptos[0], p.Lineas), Igual(p.Conceptos[1], p.Lineas), Concepto("Seguro", 3m, "EnElPrecio")), HttpStatusCode.Conflict, "pedido.concepto_tardio");
        var cambiado = await LeerAsync<PedidoDto>(await CambiarAsync(Igual(p.Conceptos[0], p.Lineas), Igual(p.Conceptos[1], p.Lineas, 35m), Concepto("Seguro", 3m)));

        cambiado.Total.Should().Be(238m);
        cambiado.Lineas.Single().CosteUnitario.Should().Be(25m);
    }

    [Fact]
    public async Task El_iva_sale_de_la_linea_o_del_proveedor_y_el_precio_del_proveedor_no_cambia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tomate = await ArticuloAsync(c, "Tomate", 20m);
        var frances = await IdAsync(c, "/proveedores", new { Nombre = "Films du Midi SARL", NifIva = "FR40303265045", Pais = "FR", RegimenIva = "Intracomunitario" });
        var p = await PedirAsync(c, frances, [Linea(tomate, 10m, 18m)], Concepto("Portes", 40m), Concepto("Selección", 1m, "EnElPrecio", "PorUnidad"));
        p.Conceptos[0].CodigoIva.Should().Be(p.Lineas[0].CodigoIva, "todo lo de ese proveedor va con el mismo");

        // Lo último que se le pagó es lo que cobró él por el artículo, no lo que se le añadió en ese pedido.
        var sugeridos = (await c.GetFromJsonAsync<List<SugeridoDto>>($"/compras/sugerencias/proveedor/{frances}/articulos"))!;
        sugeridos.Single(s => s.ProductoId == tomate).UltimoPrecio.Should().Be(18m);

        var local = await ProveedorAsync(c, "Hortofrutícola del Segura SL");
        var otro = await PedirAsync(c, local, [Linea(tomate, 1m, 20m)], Concepto("Portes", 40m), Concepto("Envases", 1m, linea: 1), Concepto("Análisis", 5m, linea: 1, iva: "IVA21"));
        otro.Conceptos.Select(x => (x.Concepto, x.CodigoIva)).Should().Equal(("Envases", "IVA10"), ("Análisis", "IVA21"), ("Portes", "IVA21"));
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorId = local, Lineas = new[] { Linea(tomate, 1m, 20m) }, Conceptos = new[] { Concepto("Portes", 40m, iva: "IVA99") } }),
            HttpStatusCode.BadRequest, "impuesto.desconocido");
    }

    [Fact]
    public async Task En_el_impreso_sale_lo_que_factura_el_proveedor_y_no_lo_de_otros()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, naviera, tomate) = (await ProveedorAsync(c, "Hortofrutícola del Segura SL"), await ProveedorAsync(c, "Transportes Vega SL"), await ArticuloAsync(c, "Tomate", 20m));
        var p = await PedirAsync(c, proveedor, [Linea(tomate, 10m, 20m)], Concepto("Envases", 1.5m, calculo: "PorBulto", linea: 1), Concepto("Portes", 40m), Concepto("Flete marítimo", 100m, "SoloCoste", acreedor: naviera));

        var r = await c.GetAsync($"/compras/pedidos/{p.Id}/pdf");
        r.StatusCode.Should().Be(HttpStatusCode.OK, "{0}", r.IsSuccessStatusCode ? "" : await r.Content.ReadAsStringAsync());
        using var pdf = PdfDocument.Open(await r.Content.ReadAsByteArrayAsync());
        var papel = string.Concat(pdf.GetPages().Select(x => x.Text)).Replace(" ", "", StringComparison.Ordinal);
        papel.Should().Contain("Envases(10bultosa1,50)").And.Contain("Sumadelaslíneas").And.Contain("Portes").And.NotContain("Flete").And.NotContain("Vega");

        // Quien factura algo de un pedido no se puede eliminar.
        (await c.DeleteAsync($"/proveedores/{naviera}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        Avisos(r).Should().BeEmpty();
    }
}
