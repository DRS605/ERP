using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Los cargos y abonos que entran en el precio de la mercancía, los que solo son coste y los que van aparte, del presupuesto a la factura.</summary>
public sealed class CargosEnElPrecioTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CargosEnElPrecioTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record CargoDto(string Concepto, string Calculo, string Destino, bool PorDefecto, decimal Cantidad, decimal Importe);
    private sealed record LineaDto(Guid Id, string Descripcion, decimal Cantidad, decimal? PrecioUnitario, decimal? PrecioSinCargos, decimal Base);
    private sealed record TotalesDto(decimal Base, decimal Iva, decimal Recargo, decimal Total);
    private sealed record PresupuestoDto(Guid Id, decimal BaseImponible, decimal CuotaIva, decimal Total, decimal NetoLineas, List<LineaDto> Lineas, List<CargoDto> Cargos);
    private sealed record PedidoDto(Guid Id, string NumeroCompleto, decimal Total, List<LineaDto> Lineas, List<CargoDto> Cargos);
    private sealed record AlbaranDto(Guid Id, string NumeroCompleto, string Estado, decimal Base, TotalesDto? Totales, List<LineaDto> Lineas, List<CargoDto> Cargos);
    private sealed record FacturaDto(Guid Id, string Estado, decimal BaseImponible, decimal Total, List<LineaDto> Lineas);
    private sealed record LineaCalculadaDto(decimal? PrecioUnitario, decimal Base, decimal Coste);
    private sealed record PrevistoDto(List<LineaCalculadaDto> Lineas, List<CargoDto> Cargos, decimal NetoLineas, TotalesDto Totales, List<string> Avisos);
    private sealed record MargenDto(decimal Ingresos, decimal Coste, decimal Margen);
    private sealed record AccesoDto(string Token);
    private sealed record ArticuloPortalDto(Guid Id, decimal Precio);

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

    private static async Task<Guid> ClienteAsync(HttpClient c) =>
        (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/clientes", new { Nombre = "Frutas del Turia SL", NifFiscal = Ayudas.GenerarNif(), AlbaranValorado = true }))).Id;

    /// <summary>De 5 kg, en cajas de 4. Cuesta 6.</summary>
    private static async Task<Guid> ArticuloAsync(HttpClient c, string nombre, decimal precio, decimal? kilos = 5m) =>
        (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/productos", new
        {
            Nombre = nombre, PrecioUnitario = precio, PrecioCompra = 6m, CodigoIva = "IVA10", Tipo = "Bien", PesoNeto = kilos,
            Unidades = new[] { new { Unidad = "caja", Cantidad = 4m } }, UnidadBulto = "caja",
        }))).Id;

    private static object Cargo(string concepto, decimal valor, string calculo = "Importe", string destino = "Aparte", string reparto = "PorImporte", bool esAbono = false) =>
        new { Concepto = concepto, Valor = valor, CodigoIva = "IVA21", Calculo = calculo, Destino = destino, Reparto = reparto, EsAbono = esAbono };

    private static Task PorDefectoAsync(HttpClient c, object cargo) => LeerAsync<IdDto>(c.PostAsJsonAsync("/parametros/cargos-defecto", cargo).Result);

    private static async Task<AlbaranDto> EntregarAsync(HttpClient c, PedidoDto pedido, params decimal[] cantidades)
    {
        var albaran = await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new
        {
            Lineas = pedido.Lineas.Zip(cantidades, (l, n) => new { LineaPedidoId = l.Id, Cantidad = n }).Where(l => l.Cantidad > 0m),
        }));
        return await AlbaranAsync(c, albaran.Id);
    }

    private static async Task<AlbaranDto> AlbaranAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<AlbaranDto>($"/albaranes-venta/{id}"))!;

    private static async Task<PedidoDto> PedidoAsync(HttpClient c, object peticion)
    {
        var pedido = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/pedidos-venta", peticion));
        return await LeerAsync<PedidoDto>(await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null));
    }

    private static async Task<FacturaDto> FacturarAsync(HttpClient c, params Guid[] albaranes) =>
        await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = albaranes }));

    private static async Task<string> TextoPdfAsync(HttpClient c, string ruta)
    {
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync(ruta));
        return string.Join(" ", pdf.GetPages().Select(p => string.Join(" ", p.GetWords().Select(w => w.Text))));
    }

    [Fact]
    public async Task Del_presupuesto_a_la_factura_el_precio_lleva_los_cargos_y_los_fijos_se_cobran_una_vez()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, tomate) = (await ClienteAsync(c), await ArticuloAsync(c, "Tomate", 10m));
        object[] lineas = [new { ProductoId = tomate, Cantidad = 40m, PrecioUnitario = 10m, PorcentajeDescuento = 10m }, new { Descripcion = "Montaje", Cantidad = 1m, PrecioUnitario = 50m, CodigoIva = "IVA21" }];
        object[] cargos =
        [
            Cargo("Transporte", 0.18m, "PorKilo", "EnElPrecio"), // 0,90 por unidad, que con el 10 % de descuento son 1 € más de precio
            Cargo("Comisión de lonja", 2m, "Porcentaje", "SoloCoste"),
            Cargo("Portes", 30m),
            Cargo("Envases", 0.5m, "PorBulto"),
        ];

        var previsto = await LeerAsync<PrevistoDto>(await c.PostAsJsonAsync("/ventas/cargos/calcular", new { ClienteId = cliente, Lineas = lineas, Cargos = cargos }));
        var presupuesto = await LeerAsync<PresupuestoDto>(await c.PostAsJsonAsync("/presupuestos", new { ClienteId = cliente, Lineas = lineas, Cargos = cargos }));

        // 40 × 11 − 10 % = 396, y 50 de montaje; aparte, 30 de portes y 10 bultos a 0,50.
        presupuesto.Lineas.Select(l => (l.PrecioUnitario, l.PrecioSinCargos, l.Base)).Should().Equal((11m, 10m, 396m), (50m, 50m, 50m));
        presupuesto.NetoLineas.Should().Be(446m);
        presupuesto.BaseImponible.Should().Be(481m);
        presupuesto.CuotaIva.Should().Be(39.6m + 10.5m + 6.3m + 1.05m);
        presupuesto.Cargos.Select(x => (x.Concepto, x.Cantidad, x.Importe)).Should().Equal(("Transporte", 1m, 36m), ("Comisión de lonja", 1m, 7.92m), ("Portes", 1m, 30m), ("Envases", 10m, 5m));

        // La vista previa dice lo mismo que se guarda.
        previsto.Lineas.Select(l => (l.PrecioUnitario, l.Base, l.Coste)).Should().Equal((11m, 396m, 0.198m), (50m, 50m, 0m));
        previsto.Cargos.Should().Equal(presupuesto.Cargos);
        previsto.Totales.Should().Be(new TotalesDto(presupuesto.BaseImponible, presupuesto.CuotaIva, 0m, presupuesto.Total));

        // Una factura puede llevar el recargo aunque no lo diga la ficha del cliente: 1,4 % de lo que va al 10 % y 5,2 % de lo demás.
        var conRecargo = await LeerAsync<PrevistoDto>(await c.PostAsJsonAsync("/ventas/cargos/calcular", new { ClienteId = cliente, Lineas = lineas, Cargos = cargos, RecargoEquivalencia = true }));
        conRecargo.Totales.Base.Should().Be(presupuesto.BaseImponible);
        conRecargo.Totales.Recargo.Should().Be(5.54m + 2.60m + 1.56m + 0.26m);

        var pedido = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = presupuesto.Id }));
        pedido = await LeerAsync<PedidoDto>(await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null));
        pedido.Total.Should().Be(481m);
        pedido.Lineas[0].Should().Match<LineaDto>(l => l.PrecioUnitario == 11m && l.PrecioSinCargos == 11m, "el transporte es del presupuesto: ya viene en el precio");

        var primero = await EntregarAsync(c, pedido, 10m, 1m);
        primero.Totales!.Base.Should().Be(99m + 50m);
        var factura = await FacturarAsync(c, primero.Id);
        factura.Lineas.Select(l => (l.Descripcion, l.Cantidad, l.Base)).Should().Equal(("Tomate", 10m, 99m), ("Montaje", 1m, 50m),
            ("Portes", 1m, 30m), ("Envases (por bulto)", 3m, 1.5m));

        var segundo = await EntregarAsync(c, pedido, 30m);
        (await FacturarAsync(c, segundo.Id)).Lineas.Select(l => (l.Descripcion, l.Base)).Should().Equal([("Tomate", 297m), ("Envases (por bulto)", 4m)],
            "los portes ya se cobraron");

        // El margen cuenta la comisión, que el cliente no ve: 40 × (6 + 0,198) de coste.
        var margen = (await c.GetFromJsonAsync<MargenDto>($"/informes/margen-cliente?desde={Ayudas.Hoy:yyyy-MM-dd}&hasta={Ayudas.Hoy:yyyy-MM-dd}"))!;
        margen.Coste.Should().Be(247.92m);

        foreach (var ruta in (string[])[$"/presupuestos/{presupuesto.Id}/pdf", $"/pedidos-venta/{pedido.Id}/pdf", $"/albaranes-venta/{primero.Id}/pdf", $"/facturas/{factura.Id}/pdf"])
        {
            (await TextoPdfAsync(c, ruta)).Should().Contain("Tomate").And.NotContain("Transporte").And.NotContain("lonja", "el cliente no ve lo que hay dentro del precio ni el coste ({0})", ruta);
        }

        (await TextoPdfAsync(c, $"/presupuestos/{presupuesto.Id}/pdf")).Should().Contain("Suma de las líneas 446,00").And.Contain("Portes 30,00").And.Contain("Envases (10 bultos a 0,50) 5,00").And.Contain("Base imponible 481,00");
        (await TextoPdfAsync(c, $"/pedidos-venta/{pedido.Id}/pdf")).Should().Contain("Envases (10 bultos a 0,50) 5,00").And.Contain("Base imponible 481,00");
    }

    [Fact]
    public async Task Al_anular_la_factura_los_cargos_fijos_vuelven_a_la_siguiente()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, tomate) = (await ClienteAsync(c), await ArticuloAsync(c, "Tomate", 10m));
        var pedido = await PedidoAsync(c, new { ClienteId = cliente, Lineas = new[] { new { ProductoId = tomate, Cantidad = 10m } }, Cargos = new[] { Cargo("Portes", 30m) } });
        var albaran = await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync("/albaranes-venta", new
        {
            ClienteId = cliente, Cargos = new[] { Cargo("Descarga", 12m) },
            Lineas = new object[] { new { PedidoId = pedido.Id, LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 4m } },
        }));

        var primera = await FacturarAsync(c, albaran.Id);
        primera.BaseImponible.Should().Be(40m + 30m + 12m);
        (await c.PostAsJsonAsync($"/facturas/{primera.Id}/anular", new { Motivo = "Error" })).IsSuccessStatusCode.Should().BeTrue();

        (await FacturarAsync(c, albaran.Id)).BaseImponible.Should().Be(82m);
        var resto = await EntregarAsync(c, pedido, 6m);
        (await FacturarAsync(c, resto.Id)).BaseImponible.Should().Be(60m);
    }

    [Fact]
    public async Task Los_que_la_empresa_mete_siempre_en_el_precio_entran_una_vez_y_se_pueden_quitar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, tomate) = (await ClienteAsync(c), await ArticuloAsync(c, "Tomate", 10m));
        var sinPeso = await ArticuloAsync(c, "Caja surtida", 20m, kilos: null);
        await PorDefectoAsync(c, Cargo("Ecotasa", 0.1m, "PorKilo", "EnElPrecio"));
        await PorDefectoAsync(c, Cargo("Gestión", 2m));
        (await c.GetFromJsonAsync<List<CargoDto>>($"/ventas/cargos/cliente/{cliente}"))!.Select(x => (x.Concepto, x.Destino, x.PorDefecto)).Should().Equal(("Ecotasa", "EnElPrecio", true), ("Gestión", "Aparte", true));

        var alta = await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = new object[] { new { ProductoId = tomate, Cantidad = 10m }, new { ProductoId = sinPeso, Cantidad = 1m } } });
        var pedido = await LeerAsync<PedidoDto>(alta);
        pedido.Lineas.Select(l => l.PrecioUnitario).Should().Equal(10.5m, 20m);
        JsonSerializer.Deserialize<List<string>>(Uri.UnescapeDataString(alta.Headers.GetValues("X-Avisos").Single()))!.Should().ContainSingle()
            .Which.Should().Be("La ficha de «Caja surtida» no indica lo que pesa, necesario para «Ecotasa». No se ha aplicado.");
        pedido.Cargos.Should().ContainSingle("el que va aparte se cobra al facturar").Which.Should().Match<CargoDto>(x => x.Concepto == "Ecotasa" && x.PorDefecto && x.Importe == 5m);

        await LeerAsync<PedidoDto>(await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null));
        var albaran = await EntregarAsync(c, pedido, 10m, 1m);
        albaran.Lineas[0].PrecioUnitario.Should().Be(10.5m, "ya lo traía del pedido");
        albaran.Cargos.Should().BeEmpty();
        (await FacturarAsync(c, albaran.Id)).Lineas.Select(l => l.Base).Should().Equal(105m, 20m, 2m);

        var sin = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = tomate, Cantidad = 10m } }, OmitirCargosDefecto = true }));
        sin.Lineas[0].PrecioUnitario.Should().Be(10m);
    }

    [Fact]
    public async Task Al_modificar_un_documento_se_quedan_los_que_tenia_y_se_reparten_otra_vez()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, tomate) = (await ClienteAsync(c), await ArticuloAsync(c, "Tomate", 10m));
        var cargos = new[] { Cargo("Transporte", 20m, destino: "EnElPrecio") };
        object Linea(decimal cantidad, Guid? id = null) => new { Id = id, ProductoId = tomate, Cantidad = cantidad, PrecioUnitario = 10m };

        var presupuesto = await LeerAsync<PresupuestoDto>(await c.PostAsJsonAsync("/presupuestos", new { ClienteId = cliente, Lineas = new[] { Linea(10m) }, Cargos = cargos }));
        presupuesto.Lineas[0].PrecioUnitario.Should().Be(12m);
        var cambiado = await LeerAsync<PresupuestoDto>(await c.PutAsJsonAsync($"/presupuestos/{presupuesto.Id}", new { ClienteId = cliente, Lineas = new[] { Linea(20m) } }));
        cambiado.Lineas[0].Should().Match<LineaDto>(l => l.PrecioUnitario == 11m && l.PrecioSinCargos == 10m, "los 20 € entre 20 unidades");
        (await LeerAsync<PresupuestoDto>(await c.PutAsJsonAsync($"/presupuestos/{presupuesto.Id}", new { ClienteId = cliente, Lineas = new[] { Linea(20m) }, Cargos = Array.Empty<object>() })))
            .Should().Match<PresupuestoDto>(p => p.Lineas[0].PrecioUnitario == 10m && p.Cargos.Count == 0);

        var albaran = await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync("/albaranes-venta", new { ClienteId = cliente, Lineas = new[] { Linea(10m) }, Cargos = cargos }));
        var suya = albaran.Lineas[0].Id;
        (await LeerAsync<AlbaranDto>(await c.PutAsJsonAsync($"/albaranes-venta/{albaran.Id}", new { Observaciones = "Dejar en el muelle" }))).Lineas[0].PrecioUnitario.Should().Be(12m);
        (await LeerAsync<AlbaranDto>(await c.PutAsJsonAsync($"/albaranes-venta/{albaran.Id}", new { Lineas = new[] { Linea(5m, suya) } }))).Lineas[0]
            .Should().Match<LineaDto>(l => l.PrecioUnitario == 14m && l.PrecioSinCargos == 10m && l.Base == 70m);

        // Con una parte ya facturada, sus cargos no se tocan y cada línea conserva su precio.
        await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { albaran.Id }, Lineas = new[] { new { LineaAlbaranId = suya, Cantidad = 2m } } }));
        await ProblemaAsync(await c.PutAsJsonAsync($"/albaranes-venta/{albaran.Id}", new { Cargos = new[] { Cargo("Transporte", 50m, destino: "EnElPrecio") } }), HttpStatusCode.Conflict, "albaranventa.cargos_facturados");
        (await AlbaranAsync(c, albaran.Id)).Lineas[0].PrecioUnitario.Should().Be(14m);
    }

    [Fact]
    public async Task Lo_que_no_se_puede_calcular_se_explica_y_no_se_guarda()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, sinPeso) = (await ClienteAsync(c), await ArticuloAsync(c, "Caja surtida", 20m, kilos: null));
        object[] lineas = [new { ProductoId = sinPeso, Cantidad = 1m }];

        await ProblemaAsync(await c.PostAsJsonAsync("/presupuestos", new { ClienteId = cliente, Lineas = lineas, Cargos = new[] { Cargo("Flete", 1m, "PorKilo", "EnElPrecio") } }), HttpStatusCode.BadRequest, "cargo.falta_medida");
        await ProblemaAsync(await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = lineas, Cargos = new[] { Cargo("Palés", 5m, "PorPale") } }), HttpStatusCode.BadRequest, "cargo.falta_medida");
        await ProblemaAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = lineas, Cargos = new[] { Cargo("Vale", 25m, "PorUnidad", "EnElPrecio", esAbono: true) } }), HttpStatusCode.BadRequest, "cargo.precio_negativo");
        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta", new { ClienteId = cliente, Lineas = new object[] { new { Descripcion = "Montaje", Cantidad = 1m, PrecioUnitario = 50m } }, Cargos = new[] { Cargo("Flete", 5m, destino: "EnElPrecio") } }),
            HttpStatusCode.BadRequest, "cargo.sin_mercancia");
        await ProblemaAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = lineas, Cargos = new[] { new { Concepto = "Portes", Valor = 5m, CodigoIva = "IVA99" } } }), HttpStatusCode.BadRequest, "impuesto.desconocido");

        (await c.GetFromJsonAsync<List<IdDto>>("/presupuestos"))!.Should().BeEmpty();
        (await c.GetFromJsonAsync<List<IdDto>>("/pedidos-venta"))!.Should().BeEmpty();
        (await c.GetFromJsonAsync<List<IdDto>>("/facturas"))!.Should().BeEmpty();
    }

    [Fact]
    public async Task En_bloque_y_al_rectificar_se_respeta_el_precio_con_sus_cargos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, tomate) = (await ClienteAsync(c), await ArticuloAsync(c, "Tomate", 10m));
        object Pedido(decimal portes) => new { ClienteId = cliente, Lineas = new[] { new { ProductoId = tomate, Cantidad = 10m } }, Cargos = new[] { Cargo("Transporte", 5m, destino: "EnElPrecio"), Cargo("Portes", portes) } };
        var (uno, otro) = (await PedidoAsync(c, Pedido(7m)), await PedidoAsync(c, Pedido(8m)));
        var (a, b) = (await EntregarAsync(c, uno, 10m), await EntregarAsync(c, otro, 10m));

        (await c.PostAsJsonAsync("/albaranes-venta/facturacion", new[] { new { AlbaranIds = new[] { a.Id, b.Id } } })).IsSuccessStatusCode.Should().BeTrue();
        var factura = (await c.GetFromJsonAsync<List<FacturaDto>>("/facturas"))!.Single();
        factura.BaseImponible.Should().Be(105m + 105m + 7m + 8m);

        var detalle = (await c.GetFromJsonAsync<FacturaDto>($"/facturas/{factura.Id}"))!;
        detalle.Lineas.Where(l => l.Descripcion == "Tomate").Should().OnlyContain(l => l.PrecioUnitario == 10.5m);
        var rectificativa = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/facturas/{factura.Id}/rectificar", new
        {
            Motivo = "Devuelve doce", Lineas = new[] { new { ProductoId = tomate, Descripcion = "Tomate", Cantidad = 8m, PrecioUnitario = 10.5m, CodigoIva = "IVA10" } },
        }));
        rectificativa.BaseImponible.Should().Be(84m);
    }

    [Fact]
    public async Task El_cliente_ve_en_el_portal_el_precio_que_luego_lleva_su_pedido()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, tomate) = (await ClienteAsync(c), await ArticuloAsync(c, "Tomate", 10m));
        var sinPeso = await ArticuloAsync(c, "Caja surtida", 20m, kilos: null);
        await PorDefectoAsync(c, Cargo("Ecotasa", 0.1m, "PorKilo", "EnElPrecio"));
        await PorDefectoAsync(c, Cargo("Comisión", 5m, "Porcentaje", "SoloCoste"));
        var acceso = await LeerAsync<AccesoDto>(await c.PostAsJsonAsync($"/clientes/{cliente}/portal/acceso", new { DiasValidez = 30 }));
        using var portal = _fabrica.CreateClient();
        portal.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", acceso.Token);

        var catalogo = (await portal.GetFromJsonAsync<List<ArticuloPortalDto>>("/portal/catalogo"))!.ToDictionary(a => a.Id, a => a.Precio);
        catalogo[tomate].Should().Be(10.5m);
        catalogo[sinPeso].Should().Be(20m);

        var pedido = await portal.PostAsJsonAsync("/portal/pedidos", new { Lineas = new[] { new { ProductoId = tomate, Cantidad = 2m }, new { ProductoId = sinPeso, Cantidad = 1m } } });
        (await LeerAsync<PedidoDto>(pedido)).Total.Should().Be(41m);
        pedido.Headers.Contains("X-Avisos").Should().BeFalse("los avisos son para la empresa");
        (await pedido.Content.ReadAsStringAsync()).Should().NotContain("Comisión");
    }
}
