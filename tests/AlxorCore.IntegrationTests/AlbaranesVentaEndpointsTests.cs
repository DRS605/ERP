using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AlxorCore.Facturacion.Infraestructura;
using AlxorCore.Persistencia;
using FluentAssertions;
using Npgsql;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>El albarán de venta como documento propio: precios, estados, anulación, lista, impresos y la factura de uno o varios.</summary>
public sealed class AlbaranesVentaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AlbaranesVentaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record TokenDto(string Token);
    private sealed record InvitadoDto(string EnlaceContrasena);
    private sealed record VinculoDto(Guid Id, string Numero, string Estado);
    private sealed record TotalesDto(decimal Base, decimal Iva, decimal Recargo, decimal Total);
    private sealed record LoteDto(string Lote, decimal Cantidad);
    private sealed record LineaDto(Guid Id, string Descripcion, decimal Cantidad, decimal? PrecioUnitario, decimal PorcentajeDescuento, string CodigoIva, decimal Base, decimal? CosteUnitario,
        decimal CantidadFacturada, decimal PendienteFacturar, List<LoteDto> Lotes);
    private sealed record CartaDto(Guid Id, string NumeroCompleto);
    private sealed record AlbaranDto(Guid Id, Guid? PedidoId, string NumeroCompleto, string Estado, string? Referencia, string? MotivoCierre, int? Bultos, decimal? PesoKg, string? NotasInternas,
        decimal Base, decimal BasePendiente, List<LineaDto> Lineas, List<VinculoDto> Pedidos, List<VinculoDto> Facturas, TotalesDto? Totales, List<CartaDto> Cartas);
    private sealed record ResumenDto(Guid Id, string NumeroCompleto, string Estado, int Lineas, int SinPrecio, decimal Base, decimal BasePendiente, List<VinculoDto> Pedidos, List<VinculoDto> Facturas);
    private sealed record ListaDto(List<ResumenDto> Albaranes, bool HayMas);
    private sealed record LineaPedidoDto(Guid Id, decimal Cantidad, decimal CantidadServida, decimal CantidadFacturada, decimal CantidadSinFactura);
    private sealed record PedidoDto(Guid Id, string NumeroCompleto, string Estado, bool HayQueFacturar, List<LineaPedidoDto> Lineas);
    private sealed record LineaFacturaDto(string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal Base, Guid? AlbaranId, string? AlbaranNumero, DateOnly? AlbaranFecha);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, decimal BaseImponible, decimal Total, string? Referencia, List<LineaFacturaDto> Lineas);
    private sealed record DisponibilidadDto(decimal FisicoTotal, decimal ReservadoTotal);
    private sealed record ApunteDto(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoDto(string Concepto, List<ApunteDto> Apuntes);
    private sealed record DocumentoPortalDto(Guid Id, string NumeroCompleto, decimal Total, string Estado);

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

    private static async Task<Guid> ClienteAsync(HttpClient c, string nombre = "Frutas del Turia SL", bool valorado = false) =>
        (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/clientes", new
        {
            Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Calle = "Calle Mayor 3", CodigoPostal = "46001", Poblacion = "Valencia", Provincia = "Valencia", AlbaranValorado = valorado,
        }))).Id;

    private static object Linea(string descripcion, decimal cantidad, decimal precio, decimal descuento = 0m, Guid? productoId = null, string iva = "IVA21") =>
        new { ProductoId = productoId, Descripcion = descripcion, Cantidad = cantidad, PrecioUnitario = precio, CodigoIva = iva, PorcentajeDescuento = descuento };

    private static async Task<PedidoDto> PedidoAsync(HttpClient c, Guid cliente, object[] lineas, object[]? cargos = null)
    {
        var pedido = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = lineas, Cargos = cargos }));
        return await LeerAsync<PedidoDto>(await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null));
    }

    private static async Task<AlbaranDto> EntregarAsync(HttpClient c, PedidoDto pedido, params decimal[] cantidades) =>
        await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new
        {
            Lineas = pedido.Lineas.Zip(cantidades, (l, n) => new { LineaPedidoId = l.Id, Cantidad = n }).Where(l => l.Cantidad > 0m),
        }));

    private static Task<AlbaranDto?> AlbaranAsync(HttpClient c, Guid id) => c.GetFromJsonAsync<AlbaranDto>($"/albaranes-venta/{id}");

    private static Task<PedidoDto?> PedidoAsync(HttpClient c, Guid id) => c.GetFromJsonAsync<PedidoDto>($"/pedidos-venta/{id}");

    private static async Task<string> TextoPdfAsync(HttpClient c, string ruta)
    {
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync(ruta));
        return string.Join(" ", pdf.GetPages().Select(p => p.Text));
    }

    [Fact]
    public async Task Varios_albaranes_de_pedidos_distintos_van_en_una_sola_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var p1 = await PedidoAsync(c, cliente, [Linea("Naranja", 10m, 2m, 10m)], [new { Concepto = "Portes", Valor = 15m, CodigoIva = "IVA21", Porcentaje = false, EsAbono = false },
            new { Concepto = "Rappel", Valor = 10m, CodigoIva = "IVA21", Porcentaje = true, EsAbono = true }]);
        var p2 = await PedidoAsync(c, cliente, [Linea("Limón", 5m, 3m), Linea("Pomelo", 4m, 1m)]);
        var a1 = await EntregarAsync(c, p1, 10m);
        var a2 = await EntregarAsync(c, p2, 5m, 2m);
        a1.Estado.Should().Be("PendienteFacturar");
        a1.PedidoId.Should().Be(p1.Id);
        a1.Base.Should().Be(18m);

        var factura = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { a2.Id, a1.Id } }));

        // 18 + 17, los portes una vez y el rappel solo sobre lo de su pedido.
        factura.BaseImponible.Should().Be(18m + 17m + 15m - 1.8m);
        factura.Lineas.Where(l => l.AlbaranNumero is not null).Select(l => (l.Descripcion, l.AlbaranNumero, l.AlbaranId)).Should().Equal(
            ("Naranja", a1.NumeroCompleto, a1.Id), ("Limón", a2.NumeroCompleto, a2.Id), ("Pomelo", a2.NumeroCompleto, a2.Id));
        factura.Lineas.Where(l => l.AlbaranNumero is null).Select(l => (l.Descripcion, l.Base)).Should().Equal(
            ($"Portes (pedido {p1.NumeroCompleto})", 15m), ($"Rappel (pedido {p1.NumeroCompleto})", -1.8m));

        var facturado = (await AlbaranAsync(c, a1.Id))!;
        facturado.Estado.Should().Be("Facturado");
        facturado.BasePendiente.Should().Be(0m);
        facturado.Facturas.Should().Equal(new VinculoDto(factura.Id, factura.NumeroCompleto, "Emitida"));
        facturado.Pedidos.Should().Equal(new VinculoDto(p1.Id, p1.NumeroCompleto, "Facturado"));
        (await PedidoAsync(c, p2.Id))!.Estado.Should().Be("Servido", "aún le faltan dos pomelos por servir");

        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { a1.Id } }), HttpStatusCode.Conflict, "albaranventa.facturado");

        var pdf = await TextoPdfAsync(c, $"/facturas/{factura.Id}/pdf");
        pdf.Should().Contain($"Albarán {a1.NumeroCompleto} del {Ayudas.Hoy:dd/MM/yyyy}").And.Contain($"Albarán {a2.NumeroCompleto}");

        // Anular la factura devuelve los dos albaranes a pendientes.
        await LeerAsync<object>(await c.PostAsJsonAsync($"/facturas/{factura.Id}/anular", new { Motivo = "Error" }));
        foreach (var id in new[] { a1.Id, a2.Id })
        {
            var suelto = (await AlbaranAsync(c, id))!;
            suelto.Estado.Should().Be("PendienteFacturar");
            suelto.Facturas.Should().BeEmpty();
        }

        (await PedidoAsync(c, p1.Id))!.Estado.Should().Be("Servido");
    }

    [Fact]
    public async Task Un_albaran_se_puede_facturar_en_partes_pero_no_de_mas_ni_mezclado_con_otro_cliente()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var pedido = await PedidoAsync(c, cliente, [Linea("Naranja", 10m, 2m)]);
        var a = await EntregarAsync(c, pedido, 10m);
        var deOtro = await EntregarAsync(c, await PedidoAsync(c, await ClienteAsync(c, "Otro SL"), [Linea("Pera", 1m, 1m)]), 1m);
        object Parte(decimal cantidad) => new { AlbaranIds = new[] { a.Id }, Lineas = new[] { new { LineaAlbaranId = a.Lineas.Single().Id, Cantidad = cantidad } } };

        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { a.Id, deOtro.Id } }), HttpStatusCode.BadRequest, "albaranventa.varios_clientes");
        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = Array.Empty<Guid>() }), HttpStatusCode.BadRequest, "albaranventa.sin_albaranes");
        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { Guid.NewGuid() } }), HttpStatusCode.NotFound, "albaranventa.no_encontrado");
        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { a.Id }, FechaEmision = Ayudas.Hoy.AddDays(-1) }), HttpStatusCode.BadRequest, "albaranventa.fecha_factura");
        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta/facturar", Parte(11m)), HttpStatusCode.BadRequest, "albaranventa.cantidad_factura");

        (await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/albaranes-venta/facturar", Parte(4m)))).BaseImponible.Should().Be(8m);
        var parcial = (await AlbaranAsync(c, a.Id))!;
        parcial.Estado.Should().Be("FacturadoParcial");
        parcial.BasePendiente.Should().Be(12m);
        await ProblemaAsync(await c.PostAsJsonAsync($"/albaranes-venta/{a.Id}/anular", new { Motivo = "Error" }), HttpStatusCode.Conflict, "albaranventa.facturado");

        // Desde el pedido se factura lo que queda del albarán.
        (await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { }))).BaseImponible.Should().Be(12m);
        (await AlbaranAsync(c, a.Id))!.Facturas.Should().HaveCount(2);
        (await PedidoAsync(c, pedido.Id))!.Estado.Should().Be("Facturado");
    }

    [Fact]
    public async Task El_albaran_se_valora_por_su_cuenta_y_la_factura_lleva_su_precio()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await EntregarAsync(c, await PedidoAsync(c, await ClienteAsync(c), [Linea("Naranja", 10m, 2m, iva: "IVA4"), Linea("Caja", 1m, 5m)]), 10m, 1m);
        var naranja = a.Lineas[0].Id;

        var sinPrecio = await LeerAsync<AlbaranDto>(await c.PutAsJsonAsync($"/albaranes-venta/{a.Id}", new
        {
            Referencia = "PO-88", Bultos = 3, PesoKg = 12.5m, NotasInternas = "Cliente avisado", Portes = "Pagados",
            Precios = new[] { new { LineaId = naranja, PrecioUnitario = (decimal?)null } },
        }));
        sinPrecio.Should().Match<AlbaranDto>(x => x.Estado == "PendienteValorar" && x.Referencia == "PO-88" && x.Bultos == 3 && x.PesoKg == 12.5m && x.NotasInternas == "Cliente avisado");
        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { a.Id } }), HttpStatusCode.Conflict, "albaranventa.sin_valorar");
        await ProblemaAsync(await c.PutAsJsonAsync($"/albaranes-venta/{a.Id}", new { Precios = new[] { new { LineaId = naranja, PrecioUnitario = -1m } } }), HttpStatusCode.BadRequest, "albaranventa.precio");

        var valorado = await LeerAsync<AlbaranDto>(await c.PutAsJsonAsync($"/albaranes-venta/{a.Id}", new
        {
            Referencia = "PO-88", Precios = new[] { new { LineaId = naranja, PrecioUnitario = (decimal?)3m, PorcentajeDescuento = 10m } },
        }));
        valorado.Estado.Should().Be("PendienteFacturar");
        valorado.Bultos.Should().BeNull("los datos de cabecera van enteros");
        valorado.Totales.Should().Be(new TotalesDto(32m, 2.13m, 0m, 34.13m));

        var factura = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { a.Id } }));
        factura.Should().Match<FacturaDto>(f => f.BaseImponible == 32m && f.Total == 34.13m && f.Referencia == "PO-88");
        await ProblemaAsync(await c.PutAsJsonAsync($"/albaranes-venta/{a.Id}", new { Referencia = "Otra" }), HttpStatusCode.Conflict, "albaranventa.facturado");
    }

    [Fact]
    public async Task Se_cierra_sin_factura_se_reabre_y_al_anular_su_factura_se_reabre_solo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var pedido = await PedidoAsync(c, await ClienteAsync(c), [Linea("Muestra", 10m, 2m)]);
        var a = await EntregarAsync(c, pedido, 10m);

        await ProblemaAsync(await c.PostAsJsonAsync($"/albaranes-venta/{a.Id}/cerrar", new { }), HttpStatusCode.BadRequest, "albaranventa.sin_motivo");
        var cerrado = await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync($"/albaranes-venta/{a.Id}/cerrar", new { Motivo = "Muestras" }));
        cerrado.Should().Match<AlbaranDto>(x => x.Estado == "SinFactura" && x.MotivoCierre == "Muestras" && x.BasePendiente == 0m);
        var trasCerrar = (await PedidoAsync(c, pedido.Id))!;
        trasCerrar.HayQueFacturar.Should().BeFalse();
        trasCerrar.Lineas.Single().CantidadSinFactura.Should().Be(10m);

        (await LeerAsync<AlbaranDto>(await c.PostAsync($"/albaranes-venta/{a.Id}/reabrir", null))).Estado.Should().Be("PendienteFacturar");
        (await PedidoAsync(c, pedido.Id))!.HayQueFacturar.Should().BeTrue();

        // Se factura una parte, se cierra el resto y se anula la factura: vuelve a estar todo pendiente.
        var factura = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new
        {
            AlbaranIds = new[] { a.Id }, Lineas = new[] { new { LineaAlbaranId = a.Lineas.Single().Id, Cantidad = 4m } },
        }));
        await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync($"/albaranes-venta/{a.Id}/cerrar", new { Motivo = "El resto, de regalo" }));
        await LeerAsync<object>(await c.PostAsJsonAsync($"/facturas/{factura.Id}/anular", new { Motivo = "Error" }));
        (await AlbaranAsync(c, a.Id))!.Should().Match<AlbaranDto>(x => x.Estado == "PendienteFacturar" && x.BasePendiente == 20m);
        (await PedidoAsync(c, pedido.Id))!.Lineas.Single().Should().Match<LineaPedidoDto>(l => l.CantidadSinFactura == 0m && l.CantidadFacturada == 0m);
    }

    [Fact]
    public async Task Anular_un_albaran_devuelve_la_mercancia_y_vuelve_a_reservarla_para_el_pedido()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/productos", new
        {
            Nombre = "Naranja", PrecioUnitario = 2m, PrecioCompra = 1.2m, CodigoIva = "IVA4", Tipo = "Bien", ControlarStock = true, StockInicial = 20m,
        }))).Id;
        var pedido = await PedidoAsync(c, await ClienteAsync(c), [Linea("Naranja", 10m, 2m, productoId: producto, iva: "IVA4")]);
        var a = await EntregarAsync(c, pedido, 6m);
        a.Lineas.Single().CosteUnitario.Should().Be(1.2m);
        (await c.GetFromJsonAsync<DisponibilidadDto>($"/inventario/disponibilidad/{producto}")).Should().Be(new DisponibilidadDto(14m, 4m));

        await ProblemaAsync(await c.PostAsJsonAsync($"/albaranes-venta/{a.Id}/anular", new { Motivo = " " }), HttpStatusCode.BadRequest, "albaranventa.sin_motivo");
        var anulado = await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync($"/albaranes-venta/{a.Id}/anular", new { Motivo = "Entregado a otro" }));

        anulado.Should().Match<AlbaranDto>(x => x.Estado == "Anulado" && x.MotivoCierre == "Entregado a otro");
        (await c.GetFromJsonAsync<DisponibilidadDto>($"/inventario/disponibilidad/{producto}")).Should().Be(new DisponibilidadDto(20m, 10m));
        (await PedidoAsync(c, pedido.Id))!.Should().Match<PedidoDto>(p => p.Estado == "Confirmado" && p.Lineas[0].CantidadServida == 0m);
        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { a.Id } }), HttpStatusCode.Conflict, "albaranventa.anulado");
        (await TextoPdfAsync(c, $"/albaranes-venta/{a.Id}/pdf")).Should().Contain("ANULADO");

        // El siguiente no repite el número del anulado.
        (await EntregarAsync(c, pedido, 10m)).NumeroCompleto.Should().NotBe(a.NumeroCompleto);
    }

    [Fact]
    public async Task La_ficha_dice_su_carta_de_porte_y_mientras_la_tenga_no_se_anula()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await EntregarAsync(c, await PedidoAsync(c, await ClienteAsync(c), [Linea("Naranja", 10m, 2m)]), 10m);
        (await AlbaranAsync(c, a.Id))!.Cartas.Should().BeEmpty();
        var carta = await LeerAsync<CartaDto>(await c.PostAsJsonAsync("/cartas-porte", new { AlbaranId = a.Id, TransportistaNombre = "Autónomo Pérez" }));

        (await AlbaranAsync(c, a.Id))!.Cartas.Should().Equal(carta);
        await ProblemaAsync(await c.PostAsJsonAsync($"/albaranes-venta/{a.Id}/anular", new { Motivo = "No era suyo" }), HttpStatusCode.Conflict, "albaranventa.con_carta");

        (await c.PostAsJsonAsync($"/cartas-porte/{carta.Id}/anular", new { Motivo = "No sale" })).IsSuccessStatusCode.Should().BeTrue();
        (await AlbaranAsync(c, a.Id))!.Cartas.Should().BeEmpty();
        (await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync($"/albaranes-venta/{a.Id}/anular", new { Motivo = "No era suyo" }))).Estado.Should().Be("Anulado");
    }

    [Fact]
    public async Task Si_los_albaranes_se_contabilizan_cambiar_el_precio_o_anularlo_rehace_su_asiento()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await LeerAsync<object>(await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" }));
        await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true });
        (await c.PutAsJsonAsync("/contabilidad/contabilizar-albaranes", new { Contabilizar = true })).IsSuccessStatusCode.Should().BeTrue();
        var cliente = await ClienteAsync(c);
        async Task<(decimal Pendiente, decimal Ventas)> SaldosAsync()
        {
            var apuntes = (await c.GetFromJsonAsync<List<AsientoDto>>($"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}"))!.SelectMany(a => a.Apuntes).ToList();
            return (apuntes.Where(x => x.CuentaCodigo == "4309").Sum(x => x.Debe - x.Haber), apuntes.Where(x => x.CuentaCodigo == "705").Sum(x => x.Haber - x.Debe));
        }

        var a = await EntregarAsync(c, await PedidoAsync(c, cliente, [Linea("Servicio", 10m, 100m)]), 10m);
        var anulado = await EntregarAsync(c, await PedidoAsync(c, cliente, [Linea("Otro servicio", 1m, 50m)]), 1m);
        (await SaldosAsync()).Should().Be((1050m, 1050m));

        await LeerAsync<AlbaranDto>(await c.PutAsJsonAsync($"/albaranes-venta/{a.Id}", new { Precios = new[] { new { LineaId = a.Lineas.Single().Id, PrecioUnitario = 90m, CodigoIva = "IVA21" } } }));
        (await SaldosAsync()).Should().Be((950m, 950m));
        await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync($"/albaranes-venta/{anulado.Id}/anular", new { Motivo = "Error" }));
        (await SaldosAsync()).Should().Be((900m, 900m));

        await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { a.Id } }));
        (await SaldosAsync()).Should().Be((0m, 900m), "la factura salda lo pendiente de formalizar y no repite el ingreso");
    }

    [Fact]
    public async Task La_lista_filtra_por_estado_texto_y_pedido_y_sale_en_pdf_y_en_hoja_de_calculo()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var turia = await ClienteAsync(c);
        var p1 = await PedidoAsync(c, turia, [Linea("Naranja", 10m, 2m), Linea("Limón", 10m, 2m)]);
        var a1 = await EntregarAsync(c, p1, 10m, 0m);
        var a2 = await EntregarAsync(c, p1, 0m, 5m);
        var a3 = await EntregarAsync(c, await PedidoAsync(c, await ClienteAsync(c, "Pomelos Júcar SL"), [Linea("Pomelo", 1m, 7m)]), 1m);
        var factura = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { a1.Id } }));
        async Task<List<string>> BuscarAsync(string filtro) => (await c.GetFromJsonAsync<ListaDto>($"/albaranes-venta?{filtro}"))!.Albaranes.ConvertAll(a => a.NumeroCompleto);

        (await BuscarAsync("")).Should().Equal(a3.NumeroCompleto, a2.NumeroCompleto, a1.NumeroCompleto);
        (await BuscarAsync("pendientes=true")).Should().Equal(a3.NumeroCompleto, a2.NumeroCompleto);
        (await BuscarAsync("estado=Facturado")).Should().Equal(a1.NumeroCompleto);
        (await BuscarAsync($"clienteId={turia}&pendientes=true")).Should().Equal(a2.NumeroCompleto);
        (await BuscarAsync($"pedidoId={p1.Id}")).Should().Equal(a2.NumeroCompleto, a1.NumeroCompleto);
        (await BuscarAsync("texto=júcar")).Should().Equal(a3.NumeroCompleto);
        (await BuscarAsync("texto=limón")).Should().Equal(a2.NumeroCompleto);
        (await BuscarAsync($"texto={Uri.EscapeDataString(a1.NumeroCompleto)}")).Should().Contain(a1.NumeroCompleto);
        (await BuscarAsync($"desde={Ayudas.Hoy.AddDays(1):yyyy-MM-dd}")).Should().BeEmpty();
        var resumen = (await c.GetFromJsonAsync<ListaDto>("/albaranes-venta?estado=Facturado"))!.Albaranes.Single();
        resumen.Facturas.Single().Numero.Should().Be(factura.NumeroCompleto);
        resumen.Pedidos.Single().Numero.Should().Be(p1.NumeroCompleto);

        (await TextoPdfAsync(c, "/albaranes-venta/lista.pdf?pendientes=true")).Should().Contain("Pomelos Júcar SL").And.Contain("Sin facturar").And.NotContain(factura.NumeroCompleto);
        var csv = await c.GetStringAsync("/albaranes-venta/lista.csv");
        csv.Should().Contain("Fecha;Número;Cliente").And.Contain($";{factura.NumeroCompleto};").And.Contain("Pomelos Júcar SL");

        // Quien solo mira los ve, pero no los cambia ni los factura; y otra empresa no ve nada.
        var email = Ayudas.EmailUnico();
        var invitado = await LeerAsync<InvitadoDto>(await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Lee", Rol = "solo_lectura" }));
        var lee = _fabrica.CreateClient();
        (await lee.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.EnlaceContrasena, NuevaContrasena = "contrasena123" })).IsSuccessStatusCode.Should().BeTrue();
        lee.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<TokenDto>(await lee.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }))).Token);
        lee.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<TokenDto>(await lee.PostAsync($"/empresas/{empresa}/seleccionar", null))).Token);
        (await AlbaranAsync(lee, a2.Id))!.NumeroCompleto.Should().Be(a2.NumeroCompleto);
        foreach (var accion in new[] { $"/albaranes-venta/{a2.Id}/anular", $"/albaranes-venta/{a2.Id}/cerrar", $"/albaranes-venta/{a2.Id}/reabrir", "/albaranes-venta/facturar" })
        {
            (await lee.PostAsJsonAsync(accion, new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden, "{0}", accion);
        }

        (await lee.PutAsJsonAsync($"/albaranes-venta/{a2.Id}", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await otra.GetAsync($"/albaranes-venta/{a2.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await otra.GetFromJsonAsync<ListaDto>("/albaranes-venta"))!.Albaranes.Should().BeEmpty();
    }

    [Fact]
    public async Task El_impreso_va_con_precios_o_sin_ellos_segun_la_ficha_del_cliente_o_lo_que_se_pida()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var normal = await EntregarAsync(c, await PedidoAsync(c, await ClienteAsync(c), [Linea("Naranja", 10m, 1234.5m)]), 10m);
        var conPrecios = await EntregarAsync(c, await PedidoAsync(c, await ClienteAsync(c, "Quiere Precios SL", valorado: true), [Linea("Naranja", 1m, 77.77m, 5m)]), 1m);
        await LeerAsync<AlbaranDto>(await c.PutAsJsonAsync($"/albaranes-venta/{normal.Id}", new { NotasInternas = "Paga mal", Observaciones = "Dejar en recepción", Bultos = 4 }));

        var sin = await TextoPdfAsync(c, $"/albaranes-venta/{normal.Id}/pdf");
        sin.Should().Contain("Frutas del Turia SL").And.Contain("Calle Mayor 3").And.Contain("46001 Valencia").And.Contain("Dejar en recepción").And.Contain("Bultos").And.Contain("Naranja");
        sin.Should().NotContain("1.234,50").And.NotContain("Total").And.NotContain("Paga mal");
        (await TextoPdfAsync(c, $"/albaranes-venta/{normal.Id}/pdf?valorado=true")).Should().Contain("1.234,50").And.Contain("12.345,00").And.Contain("14.937,45");
        (await TextoPdfAsync(c, $"/albaranes-venta/{conPrecios.Id}/pdf")).Should().Contain("77,77").And.Contain("73,88").And.Contain("Total");
        (await TextoPdfAsync(c, $"/albaranes-venta/{conPrecios.Id}/pdf?valorado=false")).Should().NotContain("77,77");
    }

    [Fact]
    public async Task El_relleno_reparte_lo_facturado_entre_los_albaranes_antiguos_y_les_pone_precio_y_estado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var pedido = await PedidoAsync(c, await ClienteAsync(c), [Linea("Naranja", 20m, 2m, 10m, iva: "IVA4")]);
        var a1 = await EntregarAsync(c, pedido, 4m);
        var a2 = await EntregarAsync(c, pedido, 6m);
        var a3 = await EntregarAsync(c, pedido, 5m);
        var linea = pedido.Lineas.Single().Id;
        var (f1, f2) = (Guid.NewGuid(), Guid.NewGuid());

        // Como estaban antes: sin precio ni estado, y lo facturado solo en el pedido. Ocho en una factura; en otra, tres, de los que uno salió con ella.
        await using var db = new NpgsqlConnection(FabricaApiPruebas.Conexion);
        await db.OpenAsync();
        async Task EjecutarAsync(string sql)
        {
            await using var orden = new NpgsqlCommand(sql, db);
            await orden.ExecuteNonQueryAsync();
        }

        var ids = $"'{a1.Id}','{a2.Id}','{a3.Id}'";
        await EjecutarAsync(RlsSql.ConTodasLasEmpresas(RellenoAlbaranes.Tablas, $"""
            UPDATE facturacion.albaran_venta SET estado = '', contable_id = '00000000-0000-0000-0000-000000000000' WHERE id IN ({ids});
            UPDATE facturacion.linea_albaran_venta SET precio_unitario = NULL, descuento = 0, codigo_iva = '', pedido_id = NULL WHERE albaran_venta_id IN ({ids});
            INSERT INTO facturacion.facturacion_pedido_venta (id, pedido_venta_id, orden, factura_id, linea_pedido_id, cantidad, cantidad_servida_con_factura)
            VALUES (gen_random_uuid(), '{pedido.Id}', 1, '{f1}', '{linea}', 8, 0), (gen_random_uuid(), '{pedido.Id}', 2, '{f2}', '{linea}', 3, 1);
            """));

        await EjecutarAsync(RlsSql.ConTodasLasEmpresas(RellenoAlbaranes.Tablas, RellenoAlbaranes.Sentencias));

        var tras = new[] { (await AlbaranAsync(c, a1.Id))!, (await AlbaranAsync(c, a2.Id))!, (await AlbaranAsync(c, a3.Id))! };
        tras.Select(a => (a.Estado, a.Lineas.Single().CantidadFacturada)).Should().Equal(("Facturado", 4m), ("Facturado", 6m), ("PendienteFacturar", 0m));
        tras.Should().OnlyContain(a => a.Lineas[0].PrecioUnitario == 2m && a.Lineas[0].PorcentajeDescuento == 10m && a.Lineas[0].CodigoIva == "IVA4" && a.Pedidos.Count == 1);

        // La segunda empieza donde acabó la primera, y volver a pasarlo no cambia nada.
        await EjecutarAsync(RlsSql.ConTodasLasEmpresas(RellenoAlbaranes.Tablas, RellenoAlbaranes.Sentencias));
        await using var consulta = new NpgsqlCommand($"SELECT factura_id, albaran_venta_id, cantidad FROM facturacion.facturacion_albaran_venta WHERE factura_id IN ('{f1}','{f2}') ORDER BY cantidad, factura_id = '{f2}'", db);
        await using var leer = await consulta.ExecuteReaderAsync();
        var reparto = new List<(Guid, Guid, decimal)>();
        while (await leer.ReadAsync())
        {
            reparto.Add((leer.GetGuid(0), leer.GetGuid(1), leer.GetDecimal(2)));
        }

        reparto.Should().BeEquivalentTo(new[] { (f1, a1.Id, 4m), (f1, a2.Id, 4m), (f2, a2.Id, 2m) });
    }

    [Fact]
    public async Task Dos_facturas_a_la_vez_del_mismo_albaran_solo_dejan_una()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await EntregarAsync(c, await PedidoAsync(c, await ClienteAsync(c), [Linea("Naranja", 10m, 2m)]), 10m);

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { a.Id } })));

        respuestas.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
        respuestas.Count(r => r.StatusCode == HttpStatusCode.Conflict).Should().Be(3);
        (await AlbaranAsync(c, a.Id))!.Facturas.Should().ContainSingle();
    }
}
