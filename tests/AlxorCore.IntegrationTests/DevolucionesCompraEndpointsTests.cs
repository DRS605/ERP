using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Las devoluciones a proveedor: la mercancía que sale, lo que deja de facturarse y lo que el proveedor abona o repone.</summary>
public sealed class DevolucionesCompraEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public DevolucionesCompraEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string Title, string? Codigo);
    private sealed record LoteDto(string Codigo, decimal Cantidad);
    private sealed record LineaDto(Guid Id, Guid? ProductoId, string Descripcion, decimal Cantidad, string? Unidad, decimal PrecioUnitario, decimal Importe, Guid? LineaAlbaranId, string? AlbaranNumero, List<LoteDto> Lotes,
        decimal CantidadDescontada, decimal CantidadAbonada, decimal CantidadRepuesta, decimal PorCompensar, bool SinPrecio);
    private sealed record DocDto(Guid Id, string NumeroCompleto, string? Estado, string? Referencia);
    private sealed record DevolucionDto(Guid Id, string NumeroCompleto, DateOnly Fecha, string Estado, string Compensacion, string Causa, string Divisa, decimal Total, decimal PorCompensar, List<LineaDto> Lineas, DateOnly? FechaSalida,
        string? MotivoCierre, List<DocDto> Albaranes, List<DocDto> Abonos, List<DocDto> Reposiciones);
    private sealed record ResumenDto(Guid Id, string Estado, decimal Total, decimal PorCompensar);
    private sealed record ListaDto(List<ResumenDto> Devoluciones);
    private sealed record LotePorDto(string Codigo, decimal Devolvible, decimal Existencias);
    private sealed record LineaPorDto(Guid LineaAlbaranId, decimal Recibida, decimal Facturada, decimal Devuelta, decimal Devolvible, decimal PrecioUnitario, List<LotePorDto> Lotes, decimal? Existencias, string? UnidadStock);
    private sealed record AlbaranPorDto(Guid Id, string NumeroCompleto, List<LineaPorDto> Lineas);
    private sealed record LineaAlbaranDto(Guid Id, decimal Cantidad, decimal CantidadFacturada, decimal CantidadDevuelta, decimal PendienteFacturar, decimal? CosteEntrada, decimal PrecioUnitario, List<LoteDto> Lotes);
    private sealed record AlbaranDto(Guid Id, string NumeroCompleto, string Estado, List<LineaAlbaranDto> Lineas, List<DocDto> Devoluciones, DocDto? Repone);
    private sealed record AlbaranResumenDto(Guid Id, string Estado, decimal PorFacturar);
    private sealed record AlbaranesDto(List<AlbaranResumenDto> Albaranes);
    private sealed record LineaFacturaDto(Guid Id, string Descripcion, decimal Cantidad, decimal PrecioUnitario);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, string Estado, decimal BaseImponible, List<LineaFacturaDto> Lineas);
    private sealed record LineaAbonoDto(Guid LineaDevolucionId, Guid? FacturaId, Guid? LineaFacturaId, string Descripcion, decimal Cantidad, decimal PrecioUnitario, string? CodigoIva);
    private sealed record AbonoDto(Guid ProveedorId, string Causa, List<LineaAbonoDto> Lineas);
    private sealed record LineaParaDto(decimal Cantidad, Guid? LineaAlbaranId);
    private sealed record PropuestaDto(List<LineaParaDto> Lineas);
    private sealed record FichaFacturaDto(FacturaDto Factura, List<DocDto> Devoluciones);
    private sealed record BalanceDto(decimal Entrado, decimal Devuelto, decimal Otros, decimal Queda, decimal SinJustificar);
    private sealed record DevueltoDto(DateOnly Fecha, decimal Cantidad, Guid? DevolucionId, string? Documento, string? Proveedor, string? Autorizacion);
    private sealed record TrazaDto(BalanceDto Balance, List<DevueltoDto> Devoluciones);
    private sealed record StockDto(Guid AlmacenId, decimal Cantidad);
    private sealed record ValoracionDto(decimal Valor);
    private sealed record ApunteDto(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoDto(string Concepto, List<ApunteDto> Apuntes);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static async Task<string> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        var p = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
        p.Codigo.Should().Be(codigo, "{0}", p.Title);
        return p.Title;
    }

    private static Task<Guid> ProveedorAsync(HttpClient c, string nombre = "Plásticos del Sur") => CrearAsync(c, "/proveedores", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif() });

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre = "Film", string? seguimiento = null) =>
        CrearAsync(c, "/productos", new { Nombre = nombre, Tipo = "Bien", ControlarStock = true, PrecioCompra = 5m, PrecioUnitario = 9m, CodigoIva = "IVA21", Seguimiento = seguimiento });

    /// <summary>Un albarán de una línea.</summary>
    private static async Task<AlbaranDto> AlbaranAsync(HttpClient c, Guid proveedor, Guid articulo, decimal cantidad = 10m, decimal precio = 5m, object[]? lotes = null, DateOnly? fecha = null) =>
        await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync("/compras/albaranes",
            new { ProveedorId = proveedor, Fecha = fecha, Lineas = new[] { new { ProductoId = articulo, Cantidad = cantidad, PrecioUnitario = precio, Lotes = lotes } } }));

    private static async Task<AlbaranDto> VerAlbaranAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<AlbaranDto>($"/compras/albaranes/{id}"))!;

    private static object De(AlbaranDto albaran, decimal cantidad, bool enviar = true, string compensacion = "Abono", object[]? lotes = null) =>
        new { Lineas = new[] { new { LineaAlbaranId = albaran.Lineas[0].Id, Cantidad = cantidad, Lotes = lotes } }, Compensacion = compensacion, Enviar = enviar };

    private static async Task<DevolucionDto> DevolverAsync(HttpClient c, object comando) => await LeerAsync<DevolucionDto>(await c.PostAsJsonAsync("/compras/devoluciones", comando));

    private static async Task<DevolucionDto> VerAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<DevolucionDto>($"/compras/devoluciones/{id}"))!;

    private static Task<HttpResponseMessage> AccionAsync(HttpClient c, Guid id, string accion, object? cuerpo = null) => c.PostAsJsonAsync($"/compras/devoluciones/{id}/{accion}", cuerpo ?? new { });

    private static async Task<FacturaDto> FacturarAsync(HttpClient c, Guid proveedor, AlbaranDto albaran, decimal cantidad, string numero, decimal precio = 5m) => await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/compras/facturas", new
    {
        ProveedorId = proveedor, NumeroFacturaProveedor = numero, Concepto = "Material", Lineas = new[] { new { LineaAlbaranId = albaran.Lineas[0].Id, Descripcion = "Film", Cantidad = cantidad, PrecioUnitario = precio, CodigoIva = "IVA21" } },
    }));

    /// <summary>La rectificativa que se propone para una devolución.</summary>
    private static async Task<FacturaDto> AbonarAsync(HttpClient c, Guid devolucion, string numero, decimal? cantidad = null)
    {
        var abono = (await c.GetFromJsonAsync<AbonoDto>($"/compras/devoluciones/{devolucion}/abono"))!;
        return await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/compras/facturas", Rectificativa(abono, numero, cantidad)));
    }

    private static object Rectificativa(AbonoDto abono, string numero, decimal? cantidad = null) => new
    {
        NumeroFacturaProveedor = numero, Concepto = "Abono",
        Rectifica = new { Metodo = "Diferencias", abono.Causa, Facturas = abono.Lineas.Select(l => new { l.FacturaId }).Distinct() },
        Lineas = abono.Lineas.Select(l => new { RectificaLineaId = l.LineaFacturaId, l.LineaDevolucionId, Cantidad = -(cantidad ?? l.Cantidad), l.PrecioUnitario }),
    };

    private static async Task<decimal> StockAsync(HttpClient c, Guid articulo) => (await c.GetFromJsonAsync<List<StockDto>>($"/inventario/stock/producto/{articulo}"))!.Sum(s => s.Cantidad);

    private static async Task<decimal> ValorAsync(HttpClient c) => (await c.GetFromJsonAsync<ValoracionDto>("/inventario/informes/valoracion"))!.Valor;

    private static async Task APrecioMedioAsync(HttpClient c) =>
        (await c.PutAsJsonAsync("/empresas/actual/metodo-valoracion", new { MetodoValoracion = "Pmp" })).IsSuccessStatusCode.Should().BeTrue();

    private static async Task<LineaPorDto?> PorDevolverAsync(HttpClient c, Guid albaran, string mas = "") =>
        (await c.GetFromJsonAsync<List<AlbaranPorDto>>($"/compras/devoluciones/por-devolver?albaran={albaran}{mas}"))!.SingleOrDefault()?.Lineas.Single();

    [Fact]
    public async Task Devolver_antes_de_facturar_saca_la_mercancia_y_descuenta_lo_que_queda_por_facturar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, articulo) = (await ProveedorAsync(c), await ArticuloAsync(c));
        var albaran = await AlbaranAsync(c, proveedor, articulo);

        // Preparada, aún no ha pasado nada, pero lo suyo ya no se puede devolver otra vez.
        var preparada = await DevolverAsync(c, De(albaran, 4m, enviar: false));
        preparada.NumeroCompleto.Should().Be($"DP{Ayudas.Hoy.Year}/00001");
        (preparada.Estado, preparada.Total, preparada.FechaSalida).Should().Be(("Preparada", 20m, null));
        preparada.Lineas.Single().Should().Match<LineaDto>(l => l.Descripcion == "Film" && l.PrecioUnitario == 5m && l.AlbaranNumero == albaran.NumeroCompleto);
        (await StockAsync(c, articulo)).Should().Be(10m);
        (await PorDevolverAsync(c, albaran.Id)).Should().Match<LineaPorDto>(l => l.Recibida == 10m && l.Devuelta == 4m && l.Devolvible == 6m && l.Existencias == 10m);
        (await PorDevolverAsync(c, albaran.Id, $"&devolucionId={preparada.Id}"))!.Devolvible.Should().Be(10m, "lo de la que se está cambiando no cuenta");
        (await VerAlbaranAsync(c, albaran.Id)).Lineas[0].PendienteFacturar.Should().Be(10m);

        var enviada = await LeerAsync<DevolucionDto>(await AccionAsync(c, preparada.Id, "salida"));
        (enviada.Estado, enviada.FechaSalida, enviada.PorCompensar).Should().Be(("Descontada", Ayudas.Hoy, 0m));
        enviada.Lineas.Single().CantidadDescontada.Should().Be(4m);
        (await StockAsync(c, articulo)).Should().Be(6m);

        var ahora = await VerAlbaranAsync(c, albaran.Id);
        ahora.Lineas[0].Should().Match<LineaAlbaranDto>(l => l.CantidadDevuelta == 4m && l.PendienteFacturar == 6m);
        ahora.Devoluciones.Should().Equal([new DocDto(enviada.Id, enviada.NumeroCompleto, "Descontada", null)]);
        (await c.GetFromJsonAsync<AlbaranesDto>("/compras/albaranes?porFacturar=true"))!.Albaranes.Single().PorFacturar.Should().Be(30m);
        var propuesta = await LeerAsync<PropuestaDto>(await c.PostAsJsonAsync("/compras/facturas/lineas", new { Albaranes = new[] { albaran.Id } }));
        propuesta.Lineas.Single().Cantidad.Should().Be(6m);

        // Lo que se queda se factura y no hay nada más que esperar.
        await FacturarAsync(c, proveedor, albaran, 6m, "F-1");
        (await VerAlbaranAsync(c, albaran.Id)).Estado.Should().Be("Facturado");
        (await VerAsync(c, enviada.Id)).Estado.Should().Be("Descontada");
    }

    [Fact]
    public async Task Anular_una_devolucion_devuelve_la_mercancia_a_su_lote_y_a_lo_pendiente_de_facturar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, articulo) = (await ProveedorAsync(c), await ArticuloAsync(c, seguimiento: "Lote"));
        var albaran = await AlbaranAsync(c, proveedor, articulo, lotes: [new { Codigo = "L-1", Cantidad = 6m }, new { Codigo = "L-2", Cantidad = 4m }]);

        // Con dos lotes hay que decir de cuál.
        (await ProblemaAsync(await c.PostAsJsonAsync("/compras/devoluciones", De(albaran, 5m)), HttpStatusCode.BadRequest, "devolucion_compra.lotes")).Should().Be("Indica los lotes de «Film» que se devuelven.");
        (await ProblemaAsync(await c.PostAsJsonAsync("/compras/devoluciones", De(albaran, 5m, lotes: [new { Codigo = "L-2" }])), HttpStatusCode.BadRequest, "devolucion_compra.lotes"))
            .Should().Be("«Film»: del lote L-2 se pueden devolver 4.");
        (await ProblemaAsync(await c.PostAsJsonAsync("/compras/devoluciones", De(albaran, 5m, lotes: [new { Codigo = "L-1", Cantidad = 2m }])), HttpStatusCode.BadRequest, "devolucion_compra.lotes"))
            .Should().Be("Los lotes de «Film» suman 2 y se devuelven 5.");
        var devuelta = await DevolverAsync(c, De(albaran, 5m, lotes: [new { Codigo = "L-1", Cantidad = 1m }, new { Codigo = "L-2", Cantidad = 4m }]));
        devuelta.Lineas.Single().Lotes.Should().Equal([new LoteDto("L-1", 1m), new LoteDto("L-2", 4m)]);
        (await PorDevolverAsync(c, albaran.Id))!.Lotes.Should().Equal([new LotePorDto("L-1", 5m, 5m)], "del otro lote no queda nada");

        await ProblemaAsync(await AccionAsync(c, devuelta.Id, "anular"), HttpStatusCode.BadRequest, "devolucion_compra.sin_motivo");
        var anulada = await LeerAsync<DevolucionDto>(await AccionAsync(c, devuelta.Id, "anular", new { Motivo = "Se queda la mercancía" }));
        (anulada.Estado, anulada.MotivoCierre).Should().Be(("Anulada", "Se queda la mercancía"));
        (await StockAsync(c, articulo)).Should().Be(10m);
        (await PorDevolverAsync(c, albaran.Id))!.Lotes.Should().Equal([new LotePorDto("L-1", 6m, 6m), new LotePorDto("L-2", 4m, 4m)]);
        (await VerAlbaranAsync(c, albaran.Id)).Lineas[0].Should().Match<LineaAlbaranDto>(l => l.CantidadDevuelta == 0m && l.PendienteFacturar == 10m);
        await ProblemaAsync(await AccionAsync(c, devuelta.Id, "salida"), HttpStatusCode.Conflict, "devolucion_compra.anulada");
    }

    [Fact]
    public async Task No_se_devuelve_mas_de_lo_recibido_ni_lo_que_ya_no_esta_en_el_almacen()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, articulo) = (await ProveedorAsync(c), await ArticuloAsync(c));
        var albaran = await AlbaranAsync(c, proveedor, articulo);
        var deOtro = await AlbaranAsync(c, await ProveedorAsync(c, "Cartonajes Vega"), articulo, 1m);

        (await ProblemaAsync(await c.PostAsJsonAsync("/compras/devoluciones", De(albaran, 11m)), HttpStatusCode.Conflict, "devolucion_compra.cantidad_superada"))
            .Should().Be($"«Film»: se devuelven 11 y del albarán {albaran.NumeroCompleto} se pueden devolver 10.");
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/devoluciones", new { Lineas = Array.Empty<object>() }), HttpStatusCode.BadRequest, "devolucion_compra.sin_lineas");
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/devoluciones", new { Lineas = new[] { new { LineaAlbaranId = Guid.NewGuid(), Cantidad = 1m } } }), HttpStatusCode.BadRequest, "devolucion_compra.linea_desconocida");
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/devoluciones", new
        {
            Lineas = new[] { new { LineaAlbaranId = albaran.Lineas[0].Id, Cantidad = 1m }, new { LineaAlbaranId = deOtro.Lineas[0].Id, Cantidad = 1m } },
        }), HttpStatusCode.BadRequest, "devolucion_compra.varios_proveedores");

        // Ya se ha gastado casi todo: no sale nada, ni cambia el albarán.
        var almacen = (await c.GetFromJsonAsync<List<StockDto>>($"/inventario/stock/producto/{articulo}"))![0].AlmacenId;
        (await c.PostAsJsonAsync("/inventario/consumo", new { ProductoId = articulo, AlmacenId = almacen, Cantidad = 9m, SinCentro = true })).IsSuccessStatusCode.Should().BeTrue();
        (await ProblemaAsync(await c.PostAsJsonAsync("/compras/devoluciones", De(albaran, 4m)), HttpStatusCode.Conflict, "devolucion_compra.sin_existencias")).Should().Contain("quedan 2 ").And.Contain("se devuelven 4.");
        (await StockAsync(c, articulo)).Should().Be(2m);
        (await VerAlbaranAsync(c, albaran.Id)).Lineas[0].CantidadDevuelta.Should().Be(0m);
        (await c.GetFromJsonAsync<ListaDto>("/compras/devoluciones"))!.Devoluciones.Should().BeEmpty();
    }

    [Fact]
    public async Task Lo_ya_facturado_lo_abona_el_proveedor_con_una_rectificativa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, articulo) = (await ProveedorAsync(c), await ArticuloAsync(c));
        var albaran = await AlbaranAsync(c, proveedor, articulo);
        var factura = await FacturarAsync(c, proveedor, albaran, 7m, "F-1", 4.8m);
        (await c.PostAsJsonAsync("/pagos", new { GastoId = factura.Id, Importe = 40.66m, Fecha = Ayudas.Hoy, Metodo = "Transferencia" })).IsSuccessStatusCode.Should().BeTrue();

        // De lo devuelto, tres no estaban facturadas y las otras dos, sí.
        var devuelta = await DevolverAsync(c, De(albaran, 5m));
        (devuelta.Estado, devuelta.PorCompensar).Should().Be(("PorAbonar", 10m), "al precio del albarán");
        devuelta.Lineas.Single().Should().Match<LineaDto>(l => l.CantidadDescontada == 3m && l.PorCompensar == 2m);
        (await c.GetFromJsonAsync<ListaDto>("/compras/devoluciones?pendientes=true"))!.Devoluciones.Should().Equal([new ResumenDto(devuelta.Id, "PorAbonar", 25m, 10m)]);

        var abono = (await c.GetFromJsonAsync<AbonoDto>($"/compras/devoluciones/{devuelta.Id}/abono"))!;
        (abono.ProveedorId, abono.Causa).Should().Be((proveedor, "DevolucionMercancia"));
        abono.Lineas.Should().Equal([new LineaAbonoDto(devuelta.Lineas[0].Id, factura.Id, factura.Lineas[0].Id, "Film", 2m, 4.8m, "IVA21")]);

        await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", Rectificativa(abono, "R-0", 3m)), HttpStatusCode.BadRequest, "devolucion_compra.de_mas");
        var rectificativa = await AbonarAsync(c, devuelta.Id, "R-1");
        rectificativa.BaseImponible.Should().Be(-9.6m);
        var abonada = await VerAsync(c, devuelta.Id);
        (abonada.Estado, abonada.PorCompensar).Should().Be(("Abonada", 0m));
        abonada.Abonos.Should().Equal([new DocDto(rectificativa.Id, rectificativa.NumeroCompleto, "Registrado", "R-1")]);
        await ProblemaAsync(await c.GetAsync($"/compras/devoluciones/{devuelta.Id}/abono"), HttpStatusCode.Conflict, "devolucion_compra.abonada");
        await ProblemaAsync(await AccionAsync(c, devuelta.Id, "anular", new { Motivo = "x" }), HttpStatusCode.Conflict, "devolucion_compra.con_abono");
        (await StockAsync(c, articulo)).Should().Be(5m, "la rectificativa no mueve la mercancía");

        // Si se corrige con menos, queda algo por abonar; si se anula, todo.
        await LeerAsync<object>(await c.PutAsJsonAsync($"/compras/facturas/{rectificativa.Id}", new
        {
            ProveedorId = proveedor, NumeroFacturaProveedor = "R-1", Concepto = "Abono",
            Lineas = new[] { new { rectificativa.Lineas[0].Id, RectificaLineaId = factura.Lineas[0].Id, Descripcion = "Film", Cantidad = -1m, PrecioUnitario = 4.8m, CodigoIva = "IVA21" } },
        }));
        (await VerAsync(c, devuelta.Id)).Should().Match<DevolucionDto>(d => d.Estado == "PorAbonar" && d.PorCompensar == 5m && d.Lineas[0].CantidadAbonada == 1m);
        (await c.PostAsJsonAsync($"/compras/facturas/{rectificativa.Id}/anular", new { Motivo = "Registrada por error" })).IsSuccessStatusCode.Should().BeTrue();
        (await VerAsync(c, devuelta.Id)).Should().Match<DevolucionDto>(d => d.Estado == "PorAbonar" && d.PorCompensar == 10m && d.Abonos.Count == 0);
    }

    [Fact]
    public async Task Si_el_proveedor_factura_lo_devuelto_queda_pendiente_de_abonar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, articulo) = (await ProveedorAsync(c), await ArticuloAsync(c));
        var albaran = await AlbaranAsync(c, proveedor, articulo);
        var devuelta = await DevolverAsync(c, De(albaran, 10m));
        var devuelto = await VerAlbaranAsync(c, albaran.Id);
        devuelto.Estado.Should().Be("Devuelto");
        (await c.GetFromJsonAsync<AlbaranesDto>("/compras/albaranes?porFacturar=true"))!.Albaranes.Should().BeEmpty();
        (await PorDevolverAsync(c, albaran.Id)).Should().BeNull();

        // El proveedor lo factura igualmente.
        var propuesta = await LeerAsync<PropuestaDto>(await c.PostAsJsonAsync("/compras/facturas/lineas", new { Lineas = new[] { new { LineaAlbaranId = albaran.Lineas[0].Id, Cantidad = 10m } } }));
        propuesta.Lineas.Single().Cantidad.Should().Be(10m);
        var factura = await FacturarAsync(c, proveedor, albaran, 10m, "F-1");
        (await VerAsync(c, devuelta.Id)).Should().Match<DevolucionDto>(d => d.Estado == "PorAbonar" && d.PorCompensar == 50m);
        (await VerAlbaranAsync(c, albaran.Id)).Estado.Should().Be("Facturado");

        // Al anular la factura, vuelve a no deberse nada.
        (await c.PostAsJsonAsync($"/compras/facturas/{factura.Id}/anular", new { Motivo = "Devuelta al proveedor" })).IsSuccessStatusCode.Should().BeTrue();
        (await VerAsync(c, devuelta.Id)).Should().Match<DevolucionDto>(d => d.Estado == "Descontada" && d.PorCompensar == 0m);
        (await VerAlbaranAsync(c, albaran.Id)).Estado.Should().Be("Devuelto");
    }

    [Fact]
    public async Task El_proveedor_la_repone_con_un_albaran_sin_cargo_al_coste_de_lo_devuelto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await APrecioMedioAsync(c);
        var (proveedor, articulo) = (await ProveedorAsync(c), await ArticuloAsync(c, seguimiento: "Lote"));
        var albaran = await AlbaranAsync(c, proveedor, articulo, lotes: [new { Codigo = "L-1" }]);
        await FacturarAsync(c, proveedor, albaran, 10m, "F-1", 6m);
        (await ValorAsync(c)).Should().Be(60m);

        var devuelta = await DevolverAsync(c, De(albaran, 4m, compensacion: "Reposicion"));
        devuelta.Estado.Should().Be("PorReponer");
        (await ValorAsync(c)).Should().Be(36m);
        await ProblemaAsync(await c.GetAsync($"/compras/devoluciones/{devuelta.Id}/abono"), HttpStatusCode.Conflict, "devolucion_compra.se_repone");
        await ProblemaAsync(await AccionAsync(c, devuelta.Id, "reposicion", new { Lineas = new[] { new { LineaId = devuelta.Lineas[0].Id, Cantidad = 5m } } }), HttpStatusCode.BadRequest, "devolucion_compra.de_mas");

        var repuesto = await LeerAsync<AlbaranDto>(await AccionAsync(c, devuelta.Id, "reposicion",
            new { Referencia = "ALB-REP", Lineas = new[] { new { LineaId = devuelta.Lineas[0].Id, Cantidad = 3m, Lotes = new[] { new { Codigo = "L-9" } } } } }));
        repuesto.Estado.Should().Be("SinFactura");
        repuesto.Repone.Should().Be(new DocDto(devuelta.Id, devuelta.NumeroCompleto, null, null));
        repuesto.Lineas.Single().Should().Match<LineaAlbaranDto>(l => l.Cantidad == 3m && l.PrecioUnitario == 0m && l.CosteEntrada == 6m);
        (await StockAsync(c, articulo)).Should().Be(9m);
        (await ValorAsync(c)).Should().Be(54m, "vale lo mismo que la mercancía a la que sustituye");
        var falta = await VerAsync(c, devuelta.Id);
        (falta.Estado, falta.PorCompensar, falta.Reposiciones.Single().Referencia).Should().Be(("PorReponer", 5m, "ALB-REP"));

        // Lo demás, al final, lo abona.
        falta = await LeerAsync<DevolucionDto>(await AccionAsync(c, devuelta.Id, "compensacion", new { Compensacion = "Abono" }));
        falta.Estado.Should().Be("PorAbonar");
        await AbonarAsync(c, devuelta.Id, "R-1");
        (await VerAsync(c, devuelta.Id)).Should().Match<DevolucionDto>(d => d.Estado == "Abonada" && d.Lineas[0].CantidadAbonada == 1m && d.Lineas[0].CantidadRepuesta == 3m);
        await ProblemaAsync(await c.PostAsync($"/compras/albaranes/{repuesto.Id}/reabrir", null), HttpStatusCode.Conflict, "albaran.reposicion");

        // Si se anula el que la repone, se vuelve a deber.
        await LeerAsync<object>(await c.PostAsJsonAsync($"/compras/albaranes/{repuesto.Id}/anular", new { Motivo = "No ha llegado" }));
        (await VerAsync(c, devuelta.Id)).Should().Match<DevolucionDto>(d => d.Estado == "PorAbonar" && d.PorCompensar == 15m && d.Reposiciones.Count == 0);
        (await StockAsync(c, articulo)).Should().Be(6m);
    }

    [Fact]
    public async Task Sale_a_lo_que_costo_y_se_corrige_si_cambia_el_precio_del_albaran()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await APrecioMedioAsync(c);
        var (proveedor, articulo) = (await ProveedorAsync(c), await ArticuloAsync(c));
        await AlbaranAsync(c, proveedor, articulo, 10m, 2m);
        var caro = await AlbaranAsync(c, proveedor, articulo, 10m, 6m);
        (await ValorAsync(c)).Should().Be(80m);

        await DevolverAsync(c, De(caro, 5m));
        (await ValorAsync(c)).Should().Be(50m, "sale a los 6,00 € que costó, no a la media");

        // Con mercancía devuelta no se anula ni se cambia lo recibido, pero sí su precio.
        (await ProblemaAsync(await c.PostAsJsonAsync($"/compras/albaranes/{caro.Id}/anular", new { Motivo = "Error" }), HttpStatusCode.Conflict, "albaran.con_devoluciones")).Should().Contain("DP");
        await ProblemaAsync(await c.PutAsJsonAsync($"/compras/albaranes/{caro.Id}", new { Lineas = new[] { new { caro.Lineas[0].Id, Cantidad = 12m, PrecioUnitario = 6m } } }), HttpStatusCode.Conflict, "albaran.con_devoluciones");
        await LeerAsync<AlbaranDto>(await c.PutAsJsonAsync($"/compras/albaranes/{caro.Id}", new { Lineas = new[] { new { caro.Lineas[0].Id, Cantidad = 10m, PrecioUnitario = 8m } } }));
        (await ValorAsync(c)).Should().Be(60m);
        (await c.GetFromJsonAsync<ListaDto>("/compras/devoluciones"))!.Devoluciones.Single().Total.Should().Be(40m);
    }

    [Fact]
    public async Task Se_vincula_una_rectificativa_ya_registrada_o_se_cierra_sin_abono()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, articulo) = (await ProveedorAsync(c), await ArticuloAsync(c));
        var albaran = await AlbaranAsync(c, proveedor, articulo);
        var factura = await FacturarAsync(c, proveedor, albaran, 10m, "F-1");
        var devuelta = await DevolverAsync(c, De(albaran, 3m));
        var suelta = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/compras/facturas", new
        {
            ProveedorId = proveedor, NumeroFacturaProveedor = "R-1", Concepto = "Abono", Rectifica = new { Metodo = "Diferencias", Causa = "DevolucionMercancia", Facturas = new[] { new { FacturaId = factura.Id } } },
            Lineas = new[] { new { RectificaLineaId = factura.Lineas[0].Id, Cantidad = -3m, PrecioUnitario = 5m } },
        }));
        (await VerAsync(c, devuelta.Id)).Estado.Should().Be("PorAbonar", "nadie ha dicho que sea la suya");

        await ProblemaAsync(await AccionAsync(c, devuelta.Id, "abonos", new { FacturaId = factura.Id }), HttpStatusCode.Conflict, "devolucion_compra.sin_rectificativa");
        (await LeerAsync<DevolucionDto>(await AccionAsync(c, devuelta.Id, "abonos", new { FacturaId = suelta.Id }))).Should().Match<DevolucionDto>(d => d.Estado == "Abonada" && d.Abonos.Single().Id == suelta.Id);
        (await LeerAsync<DevolucionDto>(await c.DeleteAsync($"/compras/devoluciones/{devuelta.Id}/abonos/{suelta.Id}"))).Estado.Should().Be("PorAbonar");

        await ProblemaAsync(await AccionAsync(c, devuelta.Id, "cerrar"), HttpStatusCode.BadRequest, "devolucion_compra.sin_motivo");
        (await LeerAsync<DevolucionDto>(await AccionAsync(c, devuelta.Id, "cerrar", new { Motivo = "El proveedor no la admite" }))).Should().Match<DevolucionDto>(d => d.Estado == "Cerrada" && d.PorCompensar == 0m);
        (await LeerAsync<DevolucionDto>(await AccionAsync(c, devuelta.Id, "reabrir"))).Should().Match<DevolucionDto>(d => d.Estado == "PorAbonar" && d.PorCompensar == 15m && d.MotivoCierre == null);
    }

    [Fact]
    public async Task Se_devuelve_mercancia_de_la_que_no_hay_albaran()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, articulo) = (await ProveedorAsync(c), await ArticuloAsync(c));
        await AlbaranAsync(c, await ProveedorAsync(c, "Otro"), articulo, 10m);
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/devoluciones", new { Lineas = new[] { new { ProductoId = articulo, Cantidad = 2m } } }), HttpStatusCode.BadRequest, "devolucion_compra.proveedor_vacio");

        var devuelta = await DevolverAsync(c, new { ProveedorId = proveedor, Fecha = Ayudas.Hoy.AddDays(-2), Causa = "Retirada", Lineas = new[] { new { ProductoId = articulo, Cantidad = 2m, PrecioUnitario = 3m } }, Enviar = true });
        devuelta.FechaSalida.Should().Be(Ayudas.Hoy.AddDays(-2), "sale en la fecha de la devolución");
        (devuelta.Estado, devuelta.Total, devuelta.PorCompensar, devuelta.Albaranes.Count).Should().Be(("PorAbonar", 6m, 6m, 0));
        (await StockAsync(c, articulo)).Should().Be(8m);
        var abono = (await c.GetFromJsonAsync<AbonoDto>($"/compras/devoluciones/{devuelta.Id}/abono"))!;
        abono.Lineas.Should().Equal([new LineaAbonoDto(devuelta.Lineas[0].Id, null, null, "Film", 2m, 3m, "IVA21")]);
    }

    [Fact]
    public async Task Una_preparada_se_puede_cambiar_y_una_enviada_solo_en_sus_datos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, articulo) = (await ProveedorAsync(c), await ArticuloAsync(c));
        var albaran = await AlbaranAsync(c, proveedor, articulo);
        var d = await DevolverAsync(c, De(albaran, 9m, enviar: false));
        d = await LeerAsync<DevolucionDto>(await c.PutAsJsonAsync($"/compras/devoluciones/{d.Id}", new { Causa = "Calidad", Compensacion = "Reposicion", Lineas = new[] { new { LineaAlbaranId = albaran.Lineas[0].Id, Cantidad = 10m } } }));
        (d.Causa, d.Compensacion, d.Total).Should().Be(("Calidad", "Reposicion", 50m));
        await ProblemaAsync(await c.PutAsJsonAsync($"/compras/devoluciones/{d.Id}", new { Causa = "Otra" }), HttpStatusCode.BadRequest, "devolucion_compra.sin_explicacion");

        await LeerAsync<DevolucionDto>(await AccionAsync(c, d.Id, "salida"));
        await ProblemaAsync(await c.PutAsJsonAsync($"/compras/devoluciones/{d.Id}", new { Lineas = new[] { new { LineaAlbaranId = albaran.Lineas[0].Id, Cantidad = 1m } } }), HttpStatusCode.Conflict, "devolucion_compra.ya_salio");
        (await LeerAsync<DevolucionDto>(await c.PutAsJsonAsync($"/compras/devoluciones/{d.Id}", new { Causa = "Exceso", Autorizacion = "RMA-77" }))).Causa.Should().Be("Exceso");
        (await c.GetFromJsonAsync<ListaDto>("/compras/devoluciones?texto=rma-7"))!.Devoluciones.Should().ContainSingle();
        (await c.GetFromJsonAsync<ListaDto>($"/compras/devoluciones?texto={albaran.NumeroCompleto}"))!.Devoluciones.Should().ContainSingle();
        (await c.GetFromJsonAsync<ListaDto>("/compras/devoluciones?estado=Preparada"))!.Devoluciones.Should().BeEmpty();
    }

    [Fact]
    public async Task En_un_periodo_cerrado_no_se_registran_ni_se_anulan()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, articulo) = (await ProveedorAsync(c), await ArticuloAsync(c));
        var ayer = Ayudas.Hoy.AddDays(-1);
        var albaran = await AlbaranAsync(c, proveedor, articulo, fecha: ayer);
        var devuelta = await DevolverAsync(c, new { Fecha = ayer, Lineas = new[] { new { LineaAlbaranId = albaran.Lineas[0].Id, Cantidad = 1m } } });
        await LeerAsync<DevolucionDto>(await AccionAsync(c, devuelta.Id, "salida", new { Fecha = ayer }));
        (await c.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "DevolucionCompra", Fecha = ayer } })).IsSuccessStatusCode.Should().BeTrue();

        await ProblemaAsync(await c.PostAsJsonAsync("/compras/devoluciones", new { Fecha = ayer, Lineas = new[] { new { LineaAlbaranId = albaran.Lineas[0].Id, Cantidad = 1m } } }), HttpStatusCode.BadRequest,
            "devolucion_compra.periodo_bloqueado");
        (await ProblemaAsync(await AccionAsync(c, devuelta.Id, "anular", new { Motivo = "Error" }), HttpStatusCode.Conflict, "devolucion_compra.periodo_bloqueado")).Should().Contain(devuelta.NumeroCompleto);
        await DevolverAsync(c, De(albaran, 1m));
    }

    [Fact]
    public async Task Con_los_albaranes_contabilizados_deja_de_esperarse_la_factura_de_lo_devuelto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).IsSuccessStatusCode.Should().BeTrue();
        (await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true })).IsSuccessStatusCode.Should().BeTrue();
        (await c.PutAsJsonAsync("/contabilidad/contabilizar-albaranes", new { Contabilizar = true })).IsSuccessStatusCode.Should().BeTrue();
        var (proveedor, articulo) = (await ProveedorAsync(c), await ArticuloAsync(c));
        var albaran = await AlbaranAsync(c, proveedor, articulo);
        (await PorRecibirFacturaAsync(c)).Should().Be(-50m);

        var devuelta = await DevolverAsync(c, De(albaran, 4m));
        (await PorRecibirFacturaAsync(c)).Should().Be(-30m);
        await FacturarAsync(c, proveedor, albaran, 6m, "F-1");
        (await PorRecibirFacturaAsync(c)).Should().Be(0m);

        // Y si aun así factura lo devuelto, lo que queda en la cuenta es cero.
        var otro = await AlbaranAsync(c, proveedor, articulo);
        await DevolverAsync(c, De(otro, 10m));
        (await PorRecibirFacturaAsync(c)).Should().Be(0m);
        await FacturarAsync(c, proveedor, otro, 10m, "F-2");
        (await PorRecibirFacturaAsync(c)).Should().Be(0m);
        (await VerAsync(c, devuelta.Id)).Estado.Should().Be("Descontada");
    }

    [Fact]
    public async Task Un_albaran_devuelto_entero_se_puede_facturar_con_un_aviso_y_la_factura_dice_su_devolucion()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, articulo) = (await ProveedorAsync(c), await ArticuloAsync(c));
        var albaran = await AlbaranAsync(c, proveedor, articulo);
        var devuelta = await DevolverAsync(c, De(albaran, 10m));
        (await VerAlbaranAsync(c, albaran.Id)).Estado.Should().Be("Devuelto");

        var r = await c.PostAsJsonAsync("/compras/facturas/lineas", new { Albaranes = new[] { albaran.Id } });
        (await LeerAsync<PropuestaDto>(r)).Lineas.Should().ContainSingle().Which.Cantidad.Should().Be(10m);
        Uri.UnescapeDataString(r.Headers.GetValues("X-Avisos").Single()).Should().Contain(albaran.NumeroCompleto).And.Contain("se ha devuelto");

        var factura = await FacturarAsync(c, proveedor, albaran, 10m, "F-1");
        (await c.GetFromJsonAsync<FichaFacturaDto>($"/compras/facturas/{factura.Id}"))!.Devoluciones.Select(d => (d.Id, d.Estado)).Should().Equal((devuelta.Id, "PorAbonar"));
        var abono = await AbonarAsync(c, devuelta.Id, "R-1");
        (await c.GetFromJsonAsync<FichaFacturaDto>($"/compras/facturas/{abono.Id}"))!.Devoluciones.Select(d => (d.Id, d.Estado)).Should().Equal((devuelta.Id, "Abonada"));

        // La de otra mercancía no sale en ellas.
        var otro = await AlbaranAsync(c, proveedor, articulo);
        await DevolverAsync(c, De(otro, 1m));
        (await c.GetFromJsonAsync<FichaFacturaDto>($"/compras/facturas/{factura.Id}"))!.Devoluciones.Should().ContainSingle();
    }

    [Fact]
    public async Task La_trazabilidad_del_lote_cuenta_lo_devuelto_y_a_quien()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, articulo) = (await ProveedorAsync(c), await ArticuloAsync(c, seguimiento: "Lote"));
        var albaran = await AlbaranAsync(c, proveedor, articulo, lotes: [new { Codigo = "L-1", Cantidad = 10m }]);
        object[] tres = [new { Codigo = "L-1", Cantidad = 3m }];
        var devuelta = await DevolverAsync(c, new { Autorizacion = "RMA-5", Lineas = new[] { new { LineaAlbaranId = albaran.Lineas[0].Id, Cantidad = 3m, Lotes = tres } }, Enviar = true });
        var anulada = await DevolverAsync(c, De(albaran, 3m, lotes: tres));
        await LeerAsync<DevolucionDto>(await AccionAsync(c, anulada.Id, "anular", new { Motivo = "Error" }));

        var lote = (await c.GetFromJsonAsync<System.Text.Json.JsonElement>("/inventario/lotes?texto=L-1")).GetProperty("lotes")[0].GetProperty("id").GetGuid();
        var traza = (await c.GetFromJsonAsync<TrazaDto>($"/inventario/lotes/{lote}/trazabilidad"))!;
        traza.Balance.Should().Be(new BalanceDto(10m, 3m, 0m, 7m, 0m));
        traza.Devoluciones.Should().Equal(new DevueltoDto(devuelta.Fecha, 3m, devuelta.Id, devuelta.NumeroCompleto, "Plásticos del Sur", "RMA-5"));
        (await c.GetStringAsync($"/inventario/lotes/{lote}/trazabilidad.csv")).Should().Contain(devuelta.NumeroCompleto).And.Contain("Devolución a proveedor").And.NotContain(anulada.NumeroCompleto);
        (await c.GetAsync($"/inventario/lotes/{lote}/trazabilidad.pdf")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    /// <summary>El saldo de la cuenta de facturas pendientes de recibir.</summary>
    private static async Task<decimal> PorRecibirFacturaAsync(HttpClient c) =>
        (await c.GetFromJsonAsync<List<AsientoDto>>($"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}"))!.SelectMany(a => a.Apuntes).Where(a => a.CuentaCodigo.StartsWith("4009", StringComparison.Ordinal)).Sum(a => a.Debe - a.Haber);

    [Fact]
    public async Task Al_devolver_por_cajas_salen_las_unidades_de_cada_caja()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await APrecioMedioAsync(c);
        var proveedor = await ProveedorAsync(c);
        var articulo = await CrearAsync(c, "/productos", new
        {
            Nombre = "Tornillos", Tipo = "Bien", ControlarStock = true, PrecioCompra = 1m, PrecioUnitario = 2m, CodigoIva = "IVA21", Unidad = "ud", Unidades = new[] { new { Unidad = "caja", Cantidad = 12m } },
        });
        var albaran = await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync("/compras/albaranes", new { ProveedorId = proveedor, Lineas = new[] { new { ProductoId = articulo, Cantidad = 3m, Unidad = "caja", PrecioUnitario = 24m } } }));
        (await StockAsync(c, articulo)).Should().Be(36m);
        var devuelta = await DevolverAsync(c, De(albaran, 1m));
        (devuelta.Total, devuelta.Lineas[0].Unidad).Should().Be((24m, "caja"));
        (await StockAsync(c, articulo)).Should().Be(24m);
        (await ValorAsync(c)).Should().Be(48m);
    }
}
