using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// V2c2: la factura que se escribe a mano, con líneas nuevas y las que se recuperan de los albaranes, los pedidos y los presupuestos del cliente, con toda su
/// cabecera, sus vencimientos y la cuenta en la que se cobra, y cómo quedaría antes de emitirla.
/// </summary>
public sealed class NuevaFacturaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private const string Sabadell = "ES2000810200280001234567";
    private const string Caixa = "ES9121000418450200051332";

    private readonly FabricaApiPruebas _fabrica;

    public NuevaFacturaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record LineaDocumentoDto(Guid Id, string Descripcion, decimal Cantidad, decimal CantidadServida, decimal CantidadFacturada);
    private sealed record DocumentoDto(Guid Id, string NumeroCompleto, string Estado, List<LineaDocumentoDto> Lineas);
    private sealed record OfertaDto(Guid Id, string NumeroCompleto, string Situacion, bool ConPendiente, List<LineaDocumentoDto> Lineas);
    private sealed record PlazoDto(int Numero, DateOnly Fecha, decimal Importe);
    private sealed record CuentaDto(Guid? CuentaId, string Iban);
    private sealed record LineaFacturaDto(string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal PorcentajeDescuento, string CodigoIva, decimal Base, Guid? AlbaranId, string? AlbaranNumero,
        Guid? PedidoId, string? PedidoNumero, Guid? PresupuestoId, string? PresupuestoNumero, string? SuReferencia);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, string Estado, DateOnly FechaEmision, DateOnly FechaOperacion, decimal BaseImponible, decimal Total, string? Referencia, string? Observaciones,
        string? NotasInternas, string? FormaPagoNombre, string? ComercialNombre, string? AlmacenNombre, string? DireccionEnvio, string? Incoterm, string? TransportistaNombre, string Portes, CuentaDto? CuentaCobro,
        List<PlazoDto> Vencimientos, List<LineaFacturaDto> Lineas, List<BaseDeCentroDto> CentrosCoste);
    private sealed record BaseDeCentroDto(Guid? CentroCosteId, decimal Base);
    private sealed record LineaPrevistaDto(decimal? PrecioUnitario, decimal Base);
    private sealed record CargosPrevistosDto(List<LineaPrevistaDto> Lineas);
    private sealed record AnadidaDto(string Descripcion, decimal Base);
    private sealed record ImpuestoDto(decimal PorcentajeIva, decimal Base, decimal CuotaIva);
    private sealed record CargosFijosDto(Guid DocumentoId, string Tipo, string Numero, List<string> Conceptos, decimal Importe, bool SeCobran);
    private sealed record PrevistaDto(string? Serie, DateOnly FechaEmision, DateOnly FechaOperacion, decimal NetoLineas, decimal Base, decimal Iva, decimal Total, List<ImpuestoDto> Impuestos, List<AnadidaDto> Anadidas,
        string? FormaPago, List<PlazoDto> Vencimientos, CuentaDto? CuentaCobro, string? Impedimento, bool NecesitaAprobacion, List<string> Avisos, List<CargosFijosDto> CargosFijos);
    private sealed record LineaRecuperableDto(Guid Id, string Descripcion, decimal PendienteServir, decimal PrecioUnitario, string? PedidoNumero, string? SuReferencia, bool SinPrecio);
    private sealed record RecuperableDto(Guid Id, string Tipo, string NumeroCompleto, string? Impedimento, List<LineaRecuperableDto> Lineas);
    private sealed record PropuestaDto(string? Incoterm, string? Observaciones);
    private sealed record EmpezarDto(PropuestaDto Propuesta, List<RecuperableDto> Documentos, string Facturas, decimal PorcentajeIrpf, decimal DescuentoProntoPago, bool RecargoEquivalencia);
    private sealed record DisponibilidadDto(decimal FisicoTotal, decimal ReservadoTotal);
    private sealed record TrazaDto(string Tipo, Guid Id, List<Guid> Origenes);
    private sealed record SolicitudDto(Guid Id, string TipoDocumento, Guid DocumentoId);
    private sealed record InvitadoDto(string EnlaceContrasena);
    private sealed record TokenDto(string Token);
    private sealed record EnListaDto(Guid Id, string Situacion, List<string> Pedidos, List<string> Albaranes, List<string> Presupuestos);
    private sealed record ListaDto(List<EnListaDto> Facturas);

    // ------------------------------------------------------------------------- Ayudas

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

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static Task<Guid> ClienteAsync(HttpClient c, string nombre = "Frutas del Turia SL", decimal? limite = null) =>
        CrearAsync(c, "/clientes", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), LimiteRiesgo = limite });

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre, decimal stock = 100m, decimal precio = 2m) => CrearAsync(c, "/productos", new
    {
        Nombre = nombre, PrecioUnitario = precio, PrecioCompra = 1m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true, StockInicial = stock,
    });

    private static Dictionary<string, object?> Con(object? cabecera, params (string Clave, object? Valor)[] mas)
    {
        var cuerpo = mas.ToDictionary(m => m.Clave, m => m.Valor);
        if (cabecera is Dictionary<string, object?> escrita)
        {
            return escrita.Concat(cuerpo).ToDictionary(x => x.Key, x => x.Value);
        }

        foreach (var p in cabecera?.GetType().GetProperties() ?? [])
        {
            cuerpo[p.Name] = p.GetValue(cabecera);
        }

        return cuerpo;
    }

    private static async Task<DocumentoDto> PedidoAsync(HttpClient c, Guid cliente, object[] lineas, object? cabecera = null) =>
        await PedidoAsync(c, await CrearAsync(c, "/pedidos-venta", Con(cabecera, ("ClienteId", cliente), ("Lineas", lineas), ("Confirmar", true))));

    private static async Task<DocumentoDto> PedidoAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<DocumentoDto>($"/pedidos-venta/{id}"))!;

    private static async Task<DocumentoDto> AlbaranAsync(HttpClient c, Guid cliente, object[] lineas, object? cabecera = null) =>
        await AlbaranAsync(c, await CrearAsync(c, "/albaranes-venta", Con(cabecera, ("ClienteId", cliente), ("Lineas", lineas))));

    private static async Task<DocumentoDto> AlbaranAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<DocumentoDto>($"/albaranes-venta/{id}"))!;

    private static async Task<OfertaDto> OfertaAsync(HttpClient c, Guid cliente, object[] lineas, object? cabecera = null) =>
        await OfertaAsync(c, await CrearAsync(c, "/presupuestos", Con(cabecera, ("ClienteId", cliente), ("Lineas", lineas))));

    private static async Task<OfertaDto> OfertaAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<OfertaDto>($"/presupuestos/{id}"))!;

    private static object DeAlbaran(DocumentoDto a, int linea, decimal cantidad) => new { Cantidad = cantidad, AlbaranId = a.Id, LineaAlbaranId = a.Lineas[linea].Id };

    private static object DePedido(DocumentoDto p, int linea, decimal cantidad, decimal? precio = null) => new { Cantidad = cantidad, PedidoId = p.Id, LineaPedidoId = p.Lineas[linea].Id, PrecioUnitario = precio };

    private static object DeOferta(OfertaDto p, int linea, decimal cantidad) => new { Cantidad = cantidad, PresupuestoId = p.Id, LineaPresupuestoId = p.Lineas[linea].Id };

    private static object Suelta(string descripcion, decimal cantidad, decimal precio) => new { Descripcion = descripcion, Cantidad = cantidad, PrecioUnitario = precio, CodigoIva = "IVA21" };

    private static Task<HttpResponseMessage> EmitirAsync(HttpClient c, Guid cliente, object[] lineas, object? cabecera = null) => c.PostAsJsonAsync("/facturas", Con(cabecera, ("ClienteId", cliente), ("Lineas", lineas)));

    private static async Task<FacturaDto> FacturarAsync(HttpClient c, Guid cliente, object[] lineas, object? cabecera = null)
    {
        var emitida = await LeerAsync<IdDto>(await EmitirAsync(c, cliente, lineas, cabecera));
        return (await c.GetFromJsonAsync<FacturaDto>($"/facturas/{emitida.Id}"))!;
    }

    private static Task<HttpResponseMessage> PreverAsync(HttpClient c, Guid cliente, object[] lineas, object? cabecera = null) => c.PostAsJsonAsync("/facturas/prever", Con(cabecera, ("ClienteId", cliente), ("Lineas", lineas)));

    private static async Task<DisponibilidadDto> HayAsync(HttpClient c, Guid articulo) => (await c.GetFromJsonAsync<DisponibilidadDto>($"/inventario/disponibilidad/{articulo}"))!;

    private static async Task<EmpezarDto> EmpezarAsync(HttpClient c, Guid cliente) => (await c.GetFromJsonAsync<EmpezarDto>($"/facturas/nueva?clienteId={cliente}"))!;

    // ------------------------------------------------------------------------- De varios documentos

    [Fact]
    public async Task Junta_lo_entregado_lo_pedido_lo_ofrecido_y_lo_nuevo_y_al_anularla_todo_vuelve_a_estar_como_antes()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var (naranja, limon, cesta) = (await ArticuloAsync(c, "Naranja"), await ArticuloAsync(c, "Limón", precio: 3m), await ArticuloAsync(c, "Cesta", precio: 10m));

        // Del pedido se han entregado 4 naranjas; quedan 6 y los 5 limones.
        var pedido = await PedidoAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 10m, PrecioUnitario = 1.8m }, new { ProductoId = limon, Cantidad = 5m }], new { Referencia = "OC-77" });
        var albaran = await AlbaranAsync(c, cliente, [new { PedidoId = pedido.Id, LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 4m }]);
        var oferta = await OfertaAsync(c, cliente, [new { ProductoId = cesta, Cantidad = 8m, PrecioUnitario = 9m, PorcentajeDescuento = 10m }]);
        (await HayAsync(c, naranja)).Should().Be(new DisponibilidadDto(96m, 6m));

        var empezar = await EmpezarAsync(c, cliente);
        empezar.Documentos.Select(d => (d.Tipo, d.NumeroCompleto, d.Lineas.Sum(l => l.PendienteServir))).Should().Equal(
            ("Albarán", albaran.NumeroCompleto, 4m), ("Pedido", pedido.NumeroCompleto, 11m), ("Presupuesto", oferta.NumeroCompleto, 8m));
        empezar.Documentos[0].Lineas.Single().Should().Match<LineaRecuperableDto>(l => l.PedidoNumero == pedido.NumeroCompleto && l.SuReferencia == "OC-77" && l.PrecioUnitario == 1.8m);

        object[] lineas = [DeAlbaran(albaran, 0, 4m), DePedido(pedido, 0, 2m), DePedido(pedido, 1, 5m, 2.5m), DeOferta(oferta, 0, 3m), Suelta("Transporte urgente", 1m, 20m)];

        // 7,20 entregado + 3,60 + 12,50 pedido + 24,30 ofrecido + 20 de lo nuevo.
        var vista = await PreverAsync(c, cliente, lineas);
        var prevista = await LeerAsync<PrevistaDto>(vista);
        prevista.Should().Match<PrevistaDto>(p => p.NetoLineas == 67.6m && p.Base == 67.6m && p.Iva == 14.2m && p.Total == 81.8m && p.Impedimento == null && !p.NecesitaAprobacion && p.Anadidas.Count == 0);
        (await HayAsync(c, naranja)).Should().Be(new DisponibilidadDto(96m, 6m), "calcular no mueve nada");

        var f = await FacturarAsync(c, cliente, lineas, new { TotalPrevisto = prevista.Total });
        (f.BaseImponible, f.Total, f.FechaOperacion).Should().Be((67.6m, 81.8m, Ayudas.Hoy));
        f.Lineas.Select(l => (l.Descripcion, l.PrecioUnitario, l.PorcentajeDescuento, l.AlbaranNumero, l.PedidoNumero, l.PresupuestoNumero)).Should().Equal(
            ("Naranja", 1.8m, 0m, albaran.NumeroCompleto, pedido.NumeroCompleto, null), ("Naranja", 1.8m, 0m, null, pedido.NumeroCompleto, null), ("Limón", 2.5m, 0m, null, pedido.NumeroCompleto, null),
            ("Cesta", 9m, 10m, null, null, oferta.NumeroCompleto), ("Transporte urgente", 20m, 0m, null, null, null));
        f.Lineas.Take(3).Should().OnlyContain(l => l.SuReferencia == "OC-77");

        // Lo entregado no vuelve a salir; lo pedido sale de lo que tenía reservado.
        (await HayAsync(c, naranja)).Should().Be(new DisponibilidadDto(94m, 4m));
        (await HayAsync(c, limon)).Should().Be(new DisponibilidadDto(95m, 0m));
        (await HayAsync(c, cesta)).FisicoTotal.Should().Be(97m);
        (await PedidoAsync(c, pedido.Id)).Lineas.Select(l => (l.CantidadServida, l.CantidadFacturada)).Should().Equal((6m, 6m), (5m, 5m));
        (await AlbaranAsync(c, albaran.Id)).Estado.Should().Be("Facturado");
        (await OfertaAsync(c, oferta.Id)).Should().Match<OfertaDto>(o => o.ConPendiente && o.Lineas[0].CantidadServida == 3m);
        (await EmpezarAsync(c, cliente)).Documentos.Select(d => (d.Tipo, d.Lineas.Sum(l => l.PendienteServir))).Should().Equal(("Pedido", 4m), ("Presupuesto", 5m));

        var traza = (await c.GetFromJsonAsync<List<TrazaDto>>($"/ventas/traza?tipo=Factura&id={f.Id}"))!;
        traza.Single(d => d.Id == f.Id).Origenes.Should().BeEquivalentTo([albaran.Id, pedido.Id, oferta.Id], "del pedido se ha facturado también lo que no pasó por un albarán");
        (await c.GetFromJsonAsync<List<TrazaDto>>($"/ventas/traza?tipo=Presupuesto&id={oferta.Id}"))!.Select(d => d.Id).Should().BeEquivalentTo([oferta.Id, f.Id]);
        (await c.GetFromJsonAsync<ListaDto>($"/facturas/lista?texto={Uri.EscapeDataString(oferta.NumeroCompleto)}"))!.Facturas.Should().ContainSingle()
            .Which.Presupuestos.Should().Equal(oferta.NumeroCompleto);

        await LeerAsync<object>(await c.PostAsJsonAsync($"/facturas/{f.Id}/anular", new { Motivo = "Se ha hecho por error" }));
        (await HayAsync(c, naranja)).Should().Be(new DisponibilidadDto(96m, 6m));
        (await HayAsync(c, limon)).Should().Be(new DisponibilidadDto(100m, 5m));
        (await HayAsync(c, cesta)).FisicoTotal.Should().Be(100m);
        (await PedidoAsync(c, pedido.Id)).Lineas.Select(l => (l.CantidadServida, l.CantidadFacturada)).Should().Equal((4m, 0m), (0m, 0m));
        (await AlbaranAsync(c, albaran.Id)).Estado.Should().Be("PendienteFacturar");
        (await OfertaAsync(c, oferta.Id)).Lineas[0].CantidadServida.Should().Be(0m);
        (await EmpezarAsync(c, cliente)).Documentos.Select(d => (d.Tipo, d.Lineas.Sum(l => l.PendienteServir))).Should().Equal(("Albarán", 4m), ("Pedido", 11m), ("Presupuesto", 8m));
    }

    [Fact]
    public async Task Lo_que_no_se_puede_facturar_se_dice_y_no_gasta_numero()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, otro) = (await ClienteAsync(c), await ClienteAsync(c, "Otro Cliente SA"));
        var naranja = await ArticuloAsync(c, "Naranja");
        var pedido = await PedidoAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 10m }]);
        var borrador = await PedidoAsync(c, await CrearAsync(c, "/pedidos-venta", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = naranja, Cantidad = 1m } } }));
        var albaran = await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 4m }]);
        var sinPrecio = await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 1m, SinPrecio = true }]);
        var oferta = await OfertaAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 3m, PrecioUnitario = 2m }]);

        (await ProblemaAsync(await EmitirAsync(c, otro, [DeAlbaran(albaran, 0, 1m)]), HttpStatusCode.BadRequest, "factura.otro_cliente")).Should().Contain(albaran.NumeroCompleto).And.Contain("Frutas del Turia SL");
        await ProblemaAsync(await EmitirAsync(c, otro, [DePedido(pedido, 0, 1m)]), HttpStatusCode.BadRequest, "factura.otro_cliente");
        await ProblemaAsync(await EmitirAsync(c, otro, [DeOferta(oferta, 0, 1m)]), HttpStatusCode.BadRequest, "factura.otro_cliente");

        // Cuenta lo que suman las líneas que salen de la misma.
        (await ProblemaAsync(await EmitirAsync(c, cliente, [DeAlbaran(albaran, 0, 3m), DeAlbaran(albaran, 0, 2m)]), HttpStatusCode.BadRequest, "albaranventa.cantidad_factura")).Should().Contain("quedan 4 pendientes de facturar");
        (await ProblemaAsync(await EmitirAsync(c, cliente, [DePedido(pedido, 0, 11m)]), HttpStatusCode.BadRequest, "pedidoventa.cantidad_factura")).Should().Contain("quedan 10 por entregar");
        (await ProblemaAsync(await EmitirAsync(c, cliente, [DeOferta(oferta, 0, 4m)]), HttpStatusCode.BadRequest, "presupuesto.cantidad_factura")).Should().Contain("quedan 3 en el presupuesto");
        await ProblemaAsync(await EmitirAsync(c, cliente, [DeAlbaran(albaran, 0, 0m)]), HttpStatusCode.BadRequest, "factura.cantidad_recuperada");
        await ProblemaAsync(await EmitirAsync(c, cliente, [new { Cantidad = 1m, AlbaranId = albaran.Id, LineaAlbaranId = albaran.Lineas[0].Id, PedidoId = pedido.Id, LineaPedidoId = pedido.Lineas[0].Id }]),
            HttpStatusCode.BadRequest, "factura.linea_de_varios");

        await ProblemaAsync(await EmitirAsync(c, cliente, [DePedido(borrador, 0, 1m)]), HttpStatusCode.Conflict, "pedidoventa.no_confirmado");
        await ProblemaAsync(await EmitirAsync(c, cliente, [DeAlbaran(sinPrecio, 0, 1m)]), HttpStatusCode.Conflict, "albaranventa.sin_valorar");
        var documentos = (await EmpezarAsync(c, cliente)).Documentos;
        documentos.Single(d => d.Id == sinPrecio.Id).Should().Match<RecuperableDto>(d => d.Impedimento!.Contains("sin precio") && d.Lineas[0].SinPrecio);
        documentos.Single(d => d.Id == albaran.Id).Should().Match<RecuperableDto>(d => d.Impedimento == null && !d.Lineas[0].SinPrecio);
        await ProblemaAsync(await EmitirAsync(c, cliente, [DeAlbaran(albaran, 0, 1m)], new { FechaEmision = Ayudas.Hoy.AddDays(-1) }), HttpStatusCode.BadRequest, "albaranventa.fecha_factura");
        await ProblemaAsync(await EmitirAsync(c, cliente, [DeAlbaran(new DocumentoDto(Guid.NewGuid(), "", "", albaran.Lineas), 0, 1m)]), HttpStatusCode.NotFound, "albaranventa.no_encontrado");
        await ProblemaAsync(await EmitirAsync(c, cliente, [DeAlbaran(albaran, 0, 1m)], new { TotalPrevisto = 99m }), HttpStatusCode.Conflict, "factura.total_distinto");

        (await AlbaranAsync(c, albaran.Id)).Estado.Should().Be("PendienteFacturar");
        (await FacturarAsync(c, cliente, [DeAlbaran(albaran, 0, 4m)])).NumeroCompleto.Should().EndWith("/000001");
        await ProblemaAsync(await EmitirAsync(c, cliente, [DeAlbaran(albaran, 0, 1m)]), HttpStatusCode.Conflict, "albaranventa.facturado");
    }

    [Fact]
    public async Task Los_cargos_de_cada_documento_van_sobre_lo_suyo_y_los_de_importe_fijo_se_pueden_dejar_para_otra()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja", precio: 10m);
        object[] cargos = [new { Concepto = "Montaje", Valor = 50m, CodigoIva = "IVA21" }, new { Concepto = "Gestión", Calculo = "Porcentaje", Valor = 2m, CodigoIva = "IVA21" }];
        var pedido = await PedidoAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 10m }], new { Cargos = cargos });
        var oferta = await OfertaAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 10m, PrecioUnitario = 9m }], new { Cargos = new[] { new { Concepto = "Diseño", Valor = 30m, CodigoIva = "IVA21" } } });

        // Con lo de varios, cada cargo dice de quién es. Los del pedido, sobre los 40 € suyos, no sobre toda la factura.
        object[] lineas = [DePedido(pedido, 0, 4m), DeOferta(oferta, 0, 2m), Suelta("Palé", 1m, 100m)];
        var p = await LeerAsync<PrevistaDto>(await PreverAsync(c, cliente, lineas));
        p.Anadidas.Select(a => (a.Descripcion, a.Base)).Should().BeEquivalentTo(
            [($"Montaje (pedido {pedido.NumeroCompleto})", 50m), ($"Gestión (pedido {pedido.NumeroCompleto})", 0.8m), ($"Diseño (presupuesto {oferta.NumeroCompleto})", 30m)]);
        (p.NetoLineas, p.Base).Should().Be((158m, 238.8m));
        p.CargosFijos.Select(x => (x.Tipo, x.Numero, x.Importe, x.SeCobran, string.Join("+", x.Conceptos))).Should().BeEquivalentTo(
            [("pedido", pedido.NumeroCompleto, 50m, true, "Montaje"), ("presupuesto", oferta.NumeroCompleto, 30m, true, "Diseño")]);

        var sinMontaje = new { SinCargosFijosDe = new[] { pedido.Id } };
        (await LeerAsync<PrevistaDto>(await PreverAsync(c, cliente, lineas, sinMontaje))).CargosFijos.Should().ContainSingle(x => !x.SeCobran).Which.DocumentoId.Should().Be(pedido.Id);
        var primera = await FacturarAsync(c, cliente, lineas, sinMontaje);
        primera.BaseImponible.Should().Be(188.8m);

        // El montaje sigue pendiente; el diseño ya se ha cobrado.
        var segunda = await FacturarAsync(c, cliente, [DePedido(pedido, 0, 6m)]);
        segunda.Lineas.Select(l => (l.Descripcion, l.Base)).Should().BeEquivalentTo([("Naranja", 60m), ("Montaje", 50m), ("Gestión", 1.2m)]);
        (await LeerAsync<PrevistaDto>(await PreverAsync(c, cliente, [DeOferta(oferta, 0, 8m)]))).Should().Match<PrevistaDto>(x => x.Base == 72m && x.CargosFijos.Count == 0);

        // Si se anula la que lo cobró, el diseño vuelve a estar por cobrar.
        await LeerAsync<object>(await c.PostAsJsonAsync($"/facturas/{primera.Id}/anular", new { Motivo = "Se repite" }));
        (await LeerAsync<PrevistaDto>(await PreverAsync(c, cliente, [DeOferta(oferta, 0, 10m)]))).Base.Should().Be(120m);
    }

    [Fact]
    public async Task Un_cargo_dentro_del_precio_no_cambia_lo_que_ya_se_entrego()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja", precio: 10m);
        var albaran = await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 5m }]);
        var recargo = new { Cargos = new[] { new { Concepto = "Recargo de energía", Valor = 10m, Calculo = "Porcentaje", Destino = "EnElPrecio", CodigoIva = "IVA21" } } };

        var f = await FacturarAsync(c, cliente, [DeAlbaran(albaran, 0, 5m), new { ProductoId = naranja, Cantidad = 1m }], recargo);
        f.Lineas.Select(l => (l.PrecioUnitario, l.Base)).Should().Equal((10m, 50m), (11m, 11m));

        // Mientras se escribe se ve igual.
        var previsto = await LeerAsync<CargosPrevistosDto>(await c.PostAsJsonAsync("/ventas/cargos/calcular", new
        {
            ClienteId = cliente, recargo.Cargos, Lineas = new object[] { new { ProductoId = naranja, Cantidad = 5m, PrecioUnitario = 10m, PrecioFijo = true }, new { ProductoId = naranja, Cantidad = 1m } },
        }));
        previsto.Lineas.Select(l => (l.PrecioUnitario, l.Base)).Should().Equal((10m, 50m), (11m, 11m));

        // Si no hay otra cosa a la que ponérselo, se dice.
        var otro = await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 5m }]);
        await ProblemaAsync(await EmitirAsync(c, cliente, [DeAlbaran(otro, 0, 5m)], recargo), HttpStatusCode.BadRequest, "cargo.sin_mercancia");
    }

    // ------------------------------------------------------------------------- La cabecera

    [Fact]
    public async Task La_cabecera_la_ponen_los_documentos_si_coinciden_y_lo_que_se_dice_manda()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (ana, luis) = (await CrearAsync(c, "/comerciales", new { Nombre = "Ana Vega" }), await CrearAsync(c, "/comerciales", new { Nombre = "Luis Mora" }));
        var transportista = await CrearAsync(c, "/transportistas", new { Nombre = "Transportes Sur SA" });
        var (recibo, transferencia) = (await CrearAsync(c, "/formas-pago", new { Nombre = "Recibo 30 días", Medio = "Domiciliacion", GeneraVencimiento = true, DiasVencimiento = 30 }),
            await CrearAsync(c, "/formas-pago", new { Nombre = "Transferencia 60 días", Medio = "Transferencia", GeneraVencimiento = true, DiasVencimiento = 60 }));
        var almacen = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "NAV", Nombre = "Nave 2" });
        var cliente = await ClienteAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja");

        var comun = new { ComercialId = ana, TransportistaId = transportista, FormaPagoId = recibo, AlmacenId = almacen, DireccionEnvio = "Muelle 4, Valencia", Incoterm = "DAP", Portes = "Pagados", Observaciones = "Llamar antes", Referencia = "OC-1" };
        var ayer = Ayudas.Hoy.AddDays(-1);
        var a1 = await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 1m }], Con(comun, ("Fecha", ayer.AddDays(-3))));
        var a2 = await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 2m }], Con(comun, ("Fecha", ayer)));

        // Solo lleva lo entregado: la operación es del día de la última entrega.
        var f = await FacturarAsync(c, cliente, [DeAlbaran(a1, 0, 1m), DeAlbaran(a2, 0, 2m)]);
        f.Should().Match<FacturaDto>(x => x.ComercialNombre == "Ana Vega" && x.TransportistaNombre == "Transportes Sur SA" && x.FormaPagoNombre == "Recibo 30 días" && x.AlmacenNombre == "Nave 2"
            && x.DireccionEnvio == "Muelle 4, Valencia" && x.Incoterm == "DAP" && x.Portes == "Pagados" && x.Observaciones == "Llamar antes" && x.Referencia == "OC-1" && x.FechaOperacion == ayer);

        // Uno lo lleva Luis y se cobra de otra manera: hay que decir cómo, y lo que no coincide queda como diga la ficha del cliente.
        var a3 = await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 1m }], new { ComercialId = ana, FormaPagoId = recibo });
        var pedido = await PedidoAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 3m }], new { ComercialId = luis, FormaPagoId = transferencia });
        object[] lineas = [DeAlbaran(a3, 0, 1m), DePedido(pedido, 0, 3m)];
        (await ProblemaAsync(await EmitirAsync(c, cliente, lineas), HttpStatusCode.BadRequest, "factura.formas_pago")).Should()
            .Be($"El albarán {a3.NumeroCompleto} se cobra con «Recibo 30 días» y el pedido {pedido.NumeroCompleto}, con «Transferencia 60 días»: selecciona la forma de cobro de la factura.");
        var elegida = await FacturarAsync(c, cliente, lineas, new { FormaPagoId = transferencia, Referencia = "Todo junto", Observaciones = "", NotasInternas = "Avisar a Pepa" });
        elegida.Should().Match<FacturaDto>(x => x.FormaPagoNombre == "Transferencia 60 días" && x.ComercialNombre == null && x.Referencia == "Todo junto" && x.Observaciones == null && x.NotasInternas == "Avisar a Pepa"
            && x.FechaOperacion == Ayudas.Hoy);
        elegida.Vencimientos.Should().Equal(new PlazoDto(1, Ayudas.Hoy.AddDays(60), 9.68m));
    }

    [Fact]
    public async Task El_centro_de_coste_es_el_de_sus_documentos_salvo_que_se_diga_que_ninguno()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, naranja, centro) = (await ClienteAsync(c), await ArticuloAsync(c, "Naranja"), await Ayudas.CrearCentroAsync(c));
        var albaran = await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 5m }], new { CentroCosteId = centro });

        (await FacturarAsync(c, cliente, [DeAlbaran(albaran, 0, 2m)])).CentrosCoste.Should().Equal(new BaseDeCentroDto(centro, 4m));
        (await FacturarAsync(c, cliente, [DeAlbaran(albaran, 0, 3m)], new { CentroCosteId = Guid.Empty })).CentrosCoste.Should().BeEmpty("se reparte según los artículos, y este no tiene centro");
    }

    [Fact]
    public async Task Los_vencimientos_y_la_cuenta_se_pueden_elegir_al_hacerla()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        await CrearAsync(c, "/tesoreria/cuentas-bancarias", new { Alias = "Sabadell", Iban = Sabadell, Predeterminada = true });
        var caixa = await CrearAsync(c, "/tesoreria/cuentas-bancarias", new { Alias = "Caixa", Iban = Caixa });
        object[] lineas = [Suelta("Instalación", 1m, 100m)];
        var (hoy, enUnMes) = (Ayudas.Hoy, Ayudas.Hoy.AddDays(30));

        // Sin decir nada, una vez y en la predeterminada.
        (await LeerAsync<PrevistaDto>(await PreverAsync(c, cliente, lineas))).Should().Match<PrevistaDto>(p => p.Vencimientos.Count == 1 && p.CuentaCobro!.Iban == Sabadell);

        object Con3(decimal ultimo) => new { Vencimientos = new[] { new { Fecha = hoy, Importe = 21m }, new { Fecha = enUnMes, Importe = 50m }, new { Fecha = enUnMes.AddDays(30), Importe = ultimo } }, CuentaCobro = new { CuentaId = caixa } };
        var p = await LeerAsync<PrevistaDto>(await PreverAsync(c, cliente, lineas, Con3(50m)));
        p.Vencimientos.Select(v => (v.Numero, v.Fecha, v.Importe)).Should().Equal((1, hoy, 21m), (2, enUnMes, 50m), (3, enUnMes.AddDays(30), 50m));
        p.CuentaCobro!.Iban.Should().Be(Caixa);

        // Han de sumar la factura y no ser de antes; si no, no se emite ni gasta número.
        var noSuma = await EmitirAsync(c, cliente, lineas, Con3(40m));
        noSuma.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await EmitirAsync(c, cliente, lineas, new { Vencimientos = new[] { new { Fecha = hoy.AddDays(-1), Importe = 121m } } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        await ProblemaAsync(await EmitirAsync(c, cliente, lineas, new { CuentaCobro = new { CuentaId = Guid.NewGuid() } }), HttpStatusCode.BadRequest, "factura.cuenta_cobro");

        var f = await FacturarAsync(c, cliente, lineas, Con3(50m));
        f.NumeroCompleto.Should().EndWith("/000001");
        f.Vencimientos.Should().HaveCount(3);
        f.CuentaCobro.Should().Be(new CuentaDto(caixa, Caixa));
        (await FacturarAsync(c, cliente, lineas, new { SinCuentaCobro = true })).CuentaCobro.Should().BeNull();
    }

    // ------------------------------------------------------------------------- Lo que se comprueba

    [Fact]
    public async Task Lo_ya_pedido_y_entregado_no_cuenta_dos_veces_en_el_riesgo_y_si_se_pasa_se_ve_lo_que_suma()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/empresas/actual/control-riesgo", new { ControlRiesgo = "Bloqueo", IncluirPedidosSinServir = true })).IsSuccessStatusCode.Should().BeTrue();
        var cliente = await ClienteAsync(c, limite: 1000m);
        var naranja = await ArticuloAsync(c, "Naranja", 5000m, 1m);
        var pedido = await PedidoAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 800m }], new { Cargos = new[] { new { Concepto = "Montaje", Valor = 10m, CodigoIva = "IVA21" } } });
        var albaran = await AlbaranAsync(c, cliente, [new { PedidoId = pedido.Id, LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 300m }]);

        // 980,10 € que ya contaban y 12,10 € nuevos: caben. Con 24,20 €, no.
        object[] suyas = [DeAlbaran(albaran, 0, 300m), DePedido(pedido, 0, 500m)];
        (await LeerAsync<PrevistaDto>(await PreverAsync(c, cliente, [.. suyas, Suelta("Palé", 1m, 10m)]))).Should().Match<PrevistaDto>(p => p.Impedimento == null && p.Total == 992.2m);
        object[] deMas = [.. suyas, Suelta("Palé", 2m, 10m)];
        (await LeerAsync<PrevistaDto>(await PreverAsync(c, cliente, deMas))).Should().Match<PrevistaDto>(p => p.Impedimento != null && p.Total == 1004.3m && p.Vencimientos.Count == 1);
        await ProblemaAsync(await EmitirAsync(c, cliente, deMas), HttpStatusCode.Conflict, "riesgo.superado");

        using var forzada = new HttpRequestMessage(HttpMethod.Post, "/facturas") { Content = JsonContent.Create(Con(null, ("ClienteId", cliente), ("Lineas", deMas))) };
        forzada.Headers.Add("X-Forzar-Riesgo", "true");
        await LeerAsync<object>(await c.SendAsync(forzada));
    }

    [Fact]
    public async Task A_un_cliente_de_baja_solo_se_le_factura_lo_que_ya_habia_pedido()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja");
        var comercial = await CrearAsync(c, "/comerciales", new { Nombre = "Ana Vega" });
        var albaran = await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 2m }], new { ComercialId = comercial });
        var oferta = await OfertaAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 3m, PrecioUnitario = 2m }]);
        foreach (var ruta in new[] { $"/clientes/{cliente}/baja", $"/productos/{naranja}/baja", $"/comerciales/{comercial}/baja" })
        {
            (await c.PostAsJsonAsync(ruta, new { Motivo = "Ya no trabaja" })).IsSuccessStatusCode.Should().BeTrue(ruta);
        }

        (await EmitirAsync(c, cliente, [DeOferta(oferta, 0, 1m)])).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await EmitirAsync(c, cliente, [DeAlbaran(albaran, 0, 2m), Suelta("Palé", 1m, 5m)])).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // El comercial que ya llevaba el albarán vale; otro de baja, no.
        (await FacturarAsync(c, cliente, [DeAlbaran(albaran, 0, 2m)], new { ComercialId = comercial })).ComercialNombre.Should().Be("Ana Vega");
        var activo = await ClienteAsync(c, "Otro Cliente SA");
        await ProblemaAsync(await EmitirAsync(c, activo, [Suelta("Palé", 1m, 5m)], new { ComercialId = comercial }), HttpStatusCode.BadRequest, "factura.comercial_de_baja");
    }

    [Fact]
    public async Task Los_avisos_de_calcularla_van_con_ella_y_no_como_mensajes()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var oferta = await OfertaAsync(c, cliente, [Suelta("Armario", 3m, 100m)], new { Fecha = Ayudas.Hoy.AddDays(-40), Validez = Ayudas.Hoy.AddDays(-10) });

        var vista = await PreverAsync(c, cliente, [DeOferta(oferta, 0, 1m)]);
        Avisos(vista).Should().BeEmpty();
        (await LeerAsync<PrevistaDto>(vista)).Avisos.Should().ContainSingle().Which.Should().StartWith($"El presupuesto {oferta.NumeroCompleto} valía hasta el");
        Avisos(await EmitirAsync(c, cliente, [DeOferta(oferta, 0, 1m)])).Should().ContainSingle(a => a.Contains("se factura con sus precios"));
    }

    // ------------------------------------------------------------------------- La aprobación por importe

    private async Task<HttpClient> OtroJefeAsync(HttpClient c, Guid empresaId)
    {
        var email = $"jefe{Guid.NewGuid():N}@ejemplo.com";
        var invitado = await LeerAsync<InvitadoDto>(await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Jefa", Rol = "propietario" }));
        var c2 = _fabrica.CreateClient();
        await c2.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.EnlaceContrasena, NuevaContrasena = "contrasena123" });
        c2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<TokenDto>(await c2.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }))).Token);
        c2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<TokenDto>(await c2.PostAsync($"/empresas/{empresaId}/seleccionar", null))).Token);
        return c2;
    }

    private static async Task<HttpResponseMessage> AprobarAsync(HttpClient quien, Guid documento)
    {
        var solicitud = (await quien.GetFromJsonAsync<List<SolicitudDto>>("/aprobaciones/solicitudes?estado=Pendiente"))!.Single(s => s.DocumentoId == documento);
        return await quien.PostAsync($"/aprobaciones/solicitudes/{solicitud.Id}/aprobar", null);
    }

    [Fact]
    public async Task La_que_espera_a_que_la_aprueben_factura_los_documentos_al_aprobarla_y_si_ya_no_puede_se_avisa()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var jefe = await OtroJefeAsync(c, empresa);
        var cliente = await ClienteAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja", 5000m, 1m);
        await LeerAsync<object>(await c.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Factura", UmbralImporte = 500m, Activa = true }));
        var albaran = await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 1000m }]);
        object[] lineas = [DeAlbaran(albaran, 0, 1000m), Suelta("Palé", 1m, 100m)];
        var cabecera = new { NotasInternas = "Urgente", Vencimientos = new[] { new { Fecha = Ayudas.Hoy.AddDays(15), Importe = 1331m } } };

        (await LeerAsync<PrevistaDto>(await PreverAsync(c, cliente, lineas, cabecera))).NecesitaAprobacion.Should().BeTrue();
        var pendiente = await LeerAsync<FacturaDto>(await EmitirAsync(c, cliente, lineas, cabecera));
        pendiente.Estado.Should().Be("PendienteAprobacion");
        (await AlbaranAsync(c, albaran.Id)).Estado.Should().Be("PendienteFacturar", "todavía no se ha emitido");

        var aprobada = await AprobarAsync(jefe, pendiente.Id);
        Avisos(aprobada).Should().BeEmpty();
        var f = (await c.GetFromJsonAsync<ListaDto>("/facturas/lista"))!.Facturas.Should().ContainSingle(x => x.Albaranes.Contains(albaran.NumeroCompleto)).Which;
        (await c.GetFromJsonAsync<FacturaDto>($"/facturas/{f.Id}"))!.Should().Match<FacturaDto>(x => x.Total == 1331m && x.NotasInternas == "Urgente" && x.Vencimientos.Single().Fecha == Ayudas.Hoy.AddDays(15));
        (await AlbaranAsync(c, albaran.Id)).Estado.Should().Be("Facturado");

        // Mientras esperaba, otro facturó el albarán.
        var otro = await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 1000m }]);
        var segunda = await LeerAsync<FacturaDto>(await EmitirAsync(c, cliente, [DeAlbaran(otro, 0, 1000m)]));
        await LeerAsync<object>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { otro.Id } }));
        Avisos(await AprobarAsync(jefe, segunda.Id)).Should().ContainSingle().Which.Should().Contain("no ha podido seguir adelante").And.Contain(otro.NumeroCompleto);
    }
}
