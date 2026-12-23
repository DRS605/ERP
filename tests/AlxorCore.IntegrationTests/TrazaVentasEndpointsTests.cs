using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>El número de pedido del cliente y la historia de una venta: del presupuesto a la factura y al revés, en pantalla, en papel y en la factura electrónica.</summary>
public sealed class TrazaVentasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public TrazaVentasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record TokenDto(string Token);
    private sealed record InvitadoDto(string EnlaceContrasena);
    private sealed record LineaDto(Guid Id, string Descripcion, decimal Cantidad, Guid? PedidoId);
    private sealed record PedidoDto(Guid Id, string NumeroCompleto, string? Referencia, List<LineaDto> Lineas);
    private sealed record AlbaranDto(Guid Id, string NumeroCompleto, string? Referencia, List<LineaDto> Lineas);
    private sealed record PresupuestoDto(Guid Id, string NumeroCompleto);
    private sealed record LineaFacturaDto(string Descripcion, string? AlbaranNumero, Guid? PedidoId, string? PedidoNumero, string? SuReferencia);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, string? Referencia, List<LineaFacturaDto> Lineas);
    private sealed record ResumenDto(Guid Id, string? Referencia, List<string> Pedidos, List<string> Albaranes);
    private sealed record PaginaDto(List<ResumenDto> Elementos);
    private sealed record TrazaDto(string Tipo, Guid Id, string Numero, DateOnly Fecha, string Estado, decimal? Base, string? Referencia, List<Guid> Origenes);
    private sealed record RecuperableDto(Guid Id, string? Referencia);
    private sealed record EmpezarDto(List<RecuperableDto> Documentos, string Albaranes);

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

    private static async Task<Guid> ClienteAsync(HttpClient c, string albaranes = "Indiferente") =>
        (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/clientes", new { Nombre = "Frutas del Turia SL", NifFiscal = Ayudas.GenerarNif(), Calle = "Calle Mayor 3", CodigoPostal = "46001",
            Poblacion = "Valencia", Provincia = "Valencia", AgrupacionAlbaran = albaranes }))).Id;

    private static object Linea(string descripcion, decimal cantidad = 10m, decimal precio = 2m) => new { Descripcion = descripcion, Cantidad = cantidad, PrecioUnitario = precio, CodigoIva = "IVA21", PorcentajeDescuento = 0m };

    private static async Task<PedidoDto> PedidoAsync(HttpClient c, Guid cliente, string? referencia, params object[] lineas)
    {
        var pedido = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = lineas, Referencia = referencia }));
        return await LeerAsync<PedidoDto>(await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null));
    }

    private static async Task<AlbaranDto> AlbaranAsync(HttpClient c, Guid cliente, params (PedidoDto Pedido, int Linea, decimal Cantidad)[] lineas) =>
        await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync("/albaranes-venta", new
        {
            ClienteId = cliente, Lineas = lineas.Select(l => new { l.Cantidad, PedidoId = l.Pedido.Id, LineaPedidoId = l.Pedido.Lineas[l.Linea].Id }),
        }));

    private static async Task<FacturaDto> FacturarAsync(HttpClient c, IEnumerable<Guid> albaranes, IEnumerable<LineaDto>? lineas = null) =>
        await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = albaranes, Lineas = lineas?.Select(l => new { LineaAlbaranId = l.Id, l.Cantidad }) }));

    private static async Task<List<(string Tipo, string Numero, string Estado, string De)>> TrazaAsync(HttpClient c, string tipo, Guid id)
    {
        var traza = await LeerAsync<List<TrazaDto>>(await c.GetAsync($"/ventas/traza?tipo={tipo}&id={id}"));
        return traza.ConvertAll(d => (d.Tipo, d.Numero, d.Estado, string.Join(",", d.Origenes.Select(o => traza.Single(x => x.Id == o).Numero))));
    }

    private static async Task<string> TextoPdfAsync(HttpClient c, string ruta)
    {
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync(ruta));
        return string.Join(" ", pdf.GetPages().Select(p => p.Text));
    }

    [Fact]
    public async Task Desde_cualquier_documento_se_ve_toda_la_venta_tambien_la_factura_que_se_anulo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var presupuesto = await LeerAsync<PresupuestoDto>(await c.PostAsJsonAsync("/presupuestos", new { ClienteId = cliente, Lineas = new[] { Linea("Naranja"), Linea("Limón") } }));
        var pedido = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = presupuesto.Id, Referencia = " 4500123 " }));
        pedido.Referencia.Should().Be("4500123");
        await LeerAsync<object>(await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null));
        var uno = await AlbaranAsync(c, cliente, (pedido, 0, 10m));
        var dos = await AlbaranAsync(c, cliente, (pedido, 1, 4m));
        uno.Referencia.Should().Be("4500123", "la pone el pedido");

        var mal = await FacturarAsync(c, [uno.Id, dos.Id]);
        await LeerAsync<object>(await c.PostAsJsonAsync($"/facturas/{mal.Id}/anular", new { Motivo = "Iba en dos facturas" }));
        var primera = await FacturarAsync(c, [uno.Id]);
        var segunda = await FacturarAsync(c, [dos.Id]);
        var abono = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/facturas/{segunda.Id}/rectificar", new { Motivo = "Precio equivocado", Lineas = new[] { Linea("Limón", 4m, 1m) } }));
        var carta = await LeerAsync<PresupuestoDto>(await c.PostAsJsonAsync("/cartas-porte", new
        {
            AlbaranId = uno.Id, Modalidad = "MediosPropios", LugarOrigen = "Sagunto", LugarDestino = "Valencia", Matricula = "1234BCD",
            Lineas = new[] { new { Descripcion = "Naranja", Bultos = 1, PesoKg = 10m } },
        }));

        (string, string, string, string)[] entera =
        [
            ("Presupuesto", presupuesto.NumeroCompleto, "EnPedido", ""),
            ("Pedido", pedido.NumeroCompleto, "ServidoParcial", presupuesto.NumeroCompleto),
            ("Albaran", uno.NumeroCompleto, "Facturado", pedido.NumeroCompleto),
            ("Albaran", dos.NumeroCompleto, "Facturado", pedido.NumeroCompleto),
            ("CartaPorte", carta.NumeroCompleto, "Emitida", uno.NumeroCompleto),
            ("Factura", mal.NumeroCompleto, "Anulada", $"{uno.NumeroCompleto},{dos.NumeroCompleto}"),
            ("Factura", primera.NumeroCompleto, "Emitida", uno.NumeroCompleto),
            ("Factura", segunda.NumeroCompleto, "Rectificada", dos.NumeroCompleto),
            ("Rectificativa", abono.NumeroCompleto, "Emitida", segunda.NumeroCompleto),
        ];
        (await TrazaAsync(c, "Presupuesto", presupuesto.Id)).Should().Equal(entera);
        (await TrazaAsync(c, "Pedido", pedido.Id)).Should().Equal(entera);

        // Desde un albarán o una factura, su camino: no los otros albaranes del mismo pedido.
        (await TrazaAsync(c, "Albaran", dos.Id)).Select(d => d.Numero).Should().Equal(
            presupuesto.NumeroCompleto, pedido.NumeroCompleto, dos.NumeroCompleto, mal.NumeroCompleto, segunda.NumeroCompleto, abono.NumeroCompleto);
        (await TrazaAsync(c, "Factura", primera.Id)).Select(d => (d.Numero, d.De)).Should().Equal((presupuesto.NumeroCompleto, ""), (pedido.NumeroCompleto, presupuesto.NumeroCompleto),
            (uno.NumeroCompleto, pedido.NumeroCompleto), (carta.NumeroCompleto, uno.NumeroCompleto), (primera.NumeroCompleto, uno.NumeroCompleto));
        (await TrazaAsync(c, "Factura", mal.Id)).Select(d => d.Numero).Should().Equal(
            presupuesto.NumeroCompleto, pedido.NumeroCompleto, uno.NumeroCompleto, dos.NumeroCompleto, carta.NumeroCompleto, mal.NumeroCompleto);
        (await TrazaAsync(c, "Factura", abono.Id)).Select(d => d.Numero).Should().Equal(
            presupuesto.NumeroCompleto, pedido.NumeroCompleto, dos.NumeroCompleto, segunda.NumeroCompleto, abono.NumeroCompleto);


        // Desde la carta de porte, la de su albarán; sin albarán, está sola.
        (await TrazaAsync(c, "CartaPorte", carta.Id)).Select(d => d.Numero).Should().Equal(
            presupuesto.NumeroCompleto, pedido.NumeroCompleto, uno.NumeroCompleto, carta.NumeroCompleto, mal.NumeroCompleto, primera.NumeroCompleto);
        var suelta = await LeerAsync<PresupuestoDto>(await c.PostAsJsonAsync("/cartas-porte", new
        {
            DestinatarioNombre = "Vecina", Modalidad = "MediosPropios", LugarOrigen = "Sagunto", LugarDestino = "Valencia",
            Lineas = new[] { new { Descripcion = "Muebles", Bultos = 1, PesoKg = 10m } },
        }));
        (await TrazaAsync(c, "CartaPorte", suelta.Id)).Should().Equal(("CartaPorte", suelta.NumeroCompleto, "Emitida", ""));

        await ProblemaAsync(await c.GetAsync($"/ventas/traza?tipo=Pedido&id={uno.Id}"), HttpStatusCode.NotFound, "traza.sin_documento");
        await ProblemaAsync(await c.GetAsync($"/ventas/traza?tipo=CartaPorte&id={uno.Id}"), HttpStatusCode.NotFound, "traza.sin_documento");
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ProblemaAsync(await otra.GetAsync($"/ventas/traza?tipo=Pedido&id={pedido.Id}"), HttpStatusCode.NotFound, "traza.sin_documento");
    }

    [Fact]
    public async Task Un_albaran_con_dos_pedidos_se_factura_por_pedido_y_cada_factura_dice_el_suyo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c, "UnoPorPedido");
        var p1 = await PedidoAsync(c, cliente, "PO-77", Linea("Naranja"), Linea("Pomelo"));
        var p2 = await PedidoAsync(c, cliente, null, Linea("Limón"));

        var empezar = await LeerAsync<EmpezarDto>(await c.GetAsync($"/albaranes-venta/nuevo?clienteId={cliente}"));
        empezar.Albaranes.Should().Be("UnoPorPedido");
        empezar.Documentos.Select(d => d.Referencia).Should().Equal("PO-77", null);

        // Las líneas van intercaladas a propósito: en papel, lo de cada pedido va junto.
        var albaran = await AlbaranAsync(c, cliente, (p1, 0, 10m), (p2, 0, 10m), (p1, 1, 10m));
        albaran.Referencia.Should().Be("PO-77");
        var papel = await TextoPdfAsync(c, $"/albaranes-venta/{albaran.Id}/pdf");
        papel.Should().Contain($"Pedido {p1.NumeroCompleto} · Su ref.: PO-77").And.Contain($"Pedido {p2.NumeroCompleto}");
        papel.IndexOf("Pomelo", StringComparison.Ordinal).Should().BeLessThan(papel.IndexOf("Limón", StringComparison.Ordinal));

        var f1 = await FacturarAsync(c, [albaran.Id], albaran.Lineas.Where(l => l.PedidoId == p1.Id));
        f1.Referencia.Should().Be("PO-77");
        f1.Lineas.Select(l => (l.Descripcion, l.AlbaranNumero, l.PedidoNumero, l.SuReferencia)).Should().Equal(
            ("Naranja", albaran.NumeroCompleto, p1.NumeroCompleto, "PO-77"), ("Pomelo", albaran.NumeroCompleto, p1.NumeroCompleto, "PO-77"));
        var f2 = await FacturarAsync(c, [albaran.Id]);
        (f2.Referencia, f2.Lineas.Single().PedidoId, f2.Lineas.Single().SuReferencia).Should().Be((null, p2.Id, null), "la referencia del albarán es la del otro pedido");

        (await TextoPdfAsync(c, $"/facturas/{f1.Id}/pdf")).Should().Contain($"Albarán {albaran.NumeroCompleto} del {Ayudas.Hoy:dd/MM/yyyy} · Pedido {p1.NumeroCompleto} · Su ref.: PO-77");
        (await TrazaAsync(c, "Factura", f1.Id)).Should().Equal(("Pedido", p1.NumeroCompleto, "Facturado", ""), ("Albaran", albaran.NumeroCompleto, "Facturado", p1.NumeroCompleto),
            ("Factura", f1.NumeroCompleto, "Emitida", albaran.NumeroCompleto));
        (await TrazaAsync(c, "Pedido", p2.Id)).Select(d => (d.Numero, d.De)).Should().Equal((p2.NumeroCompleto, ""), (albaran.NumeroCompleto, p2.NumeroCompleto), (f2.NumeroCompleto, albaran.NumeroCompleto));
        (await TrazaAsync(c, "Albaran", albaran.Id)).Select(d => (d.Numero, d.De)).Should().Equal((p1.NumeroCompleto, ""), (p2.NumeroCompleto, ""),
            (albaran.NumeroCompleto, $"{p1.NumeroCompleto},{p2.NumeroCompleto}"), (f1.NumeroCompleto, albaran.NumeroCompleto), (f2.NumeroCompleto, albaran.NumeroCompleto));

        // Se encuentra la factura por el número del cliente, por el pedido y por el albarán.
        async Task<List<ResumenDto>> BuscarAsync(string texto) => (await c.GetFromJsonAsync<PaginaDto>($"/facturas/buscar?texto={Uri.EscapeDataString(texto)}"))!.Elementos;
        var hallada = (await BuscarAsync("po-77")).Should().ContainSingle().Subject;
        (hallada.Id, hallada.Referencia, hallada.Pedidos.Single(), hallada.Albaranes.Single()).Should().Be((f1.Id, "PO-77", p1.NumeroCompleto, albaran.NumeroCompleto));
        (await BuscarAsync(p2.NumeroCompleto)).Select(f => f.Id).Should().Contain(f2.Id);
        (await BuscarAsync(albaran.NumeroCompleto)).Should().HaveCount(2);

        var xml = await c.GetStringAsync($"/facturas/{f1.Id}/facturae.xml");
        xml.Should().Contain($"<IssuerTransactionReference>{p1.NumeroCompleto}</IssuerTransactionReference>").And.Contain("<ReceiverTransactionReference>PO-77</ReceiverTransactionReference>")
            .And.Contain($"<DeliveryNoteNumber>{albaran.NumeroCompleto}</DeliveryNoteNumber>").And.Contain($"<DeliveryNoteDate>{Ayudas.Hoy:yyyy-MM-dd}</DeliveryNoteDate>");
    }

    [Fact]
    public async Task Un_pedido_facturado_sin_albaran_y_un_presupuesto_facturado_se_siguen_igual()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        const string Largo = "EXPEDIENTE 2026/000123 LOTE 4";
        var pedido = await PedidoAsync(c, cliente, Largo, Linea("Naranja"));
        var factura = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { }));
        (factura.Referencia, factura.Lineas.Single().PedidoNumero, factura.Lineas.Single().AlbaranNumero).Should().Be((Largo, pedido.NumeroCompleto, null));
        (await TrazaAsync(c, "Factura", factura.Id)).Select(d => (d.Tipo, d.Numero, d.De)).Should().Equal(("Pedido", pedido.NumeroCompleto, ""), ("Factura", factura.NumeroCompleto, pedido.NumeroCompleto));
        (await TextoPdfAsync(c, $"/facturas/{factura.Id}/pdf")).Should().Contain($"Pedido {pedido.NumeroCompleto} · Su ref.: {Largo}");

        // El esquema solo admite veinte caracteres: no se corta, va entera como información de la línea.
        var xml = await c.GetStringAsync($"/facturas/{factura.Id}/facturae.xml");
        xml.Should().NotContain("<ReceiverTransactionReference>").And.NotContain("<DeliveryNotesReferences>").And.Contain($"<AdditionalLineItemInformation>Su pedido: {Largo}</AdditionalLineItemInformation>");

        var presupuesto = await LeerAsync<PresupuestoDto>(await c.PostAsJsonAsync("/presupuestos", new { ClienteId = cliente, Lineas = new[] { Linea("Naranja") } }));
        var directa = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/presupuestos/{presupuesto.Id}/aceptar", new { }));
        (string, string, string)[] camino = [("Presupuesto", presupuesto.NumeroCompleto, ""), ("Factura", directa.NumeroCompleto, presupuesto.NumeroCompleto)];
        (await TrazaAsync(c, "Presupuesto", presupuesto.Id)).Select(d => (d.Tipo, d.Numero, d.De)).Should().Equal(camino);
        (await TrazaAsync(c, "Factura", directa.Id)).Select(d => (d.Tipo, d.Numero, d.De)).Should().Equal(camino);

        // Y el que se entrega sin pasar por un pedido.
        var entregado = await LeerAsync<PresupuestoLineasDto>(await c.PostAsJsonAsync("/presupuestos", new { ClienteId = cliente, Lineas = new[] { Linea("Limón") } }));
        var albaran = await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync("/albaranes-venta", new
        {
            ClienteId = cliente, Referencia = "Obra norte", Lineas = new[] { new { Cantidad = 3m, PresupuestoId = entregado.Id, LineaPresupuestoId = entregado.Lineas[0].Id } },
        }));
        var suya = await FacturarAsync(c, [albaran.Id]);
        suya.Lineas.Single().SuReferencia.Should().Be("Obra norte");
        (await TrazaAsync(c, "Presupuesto", entregado.Id)).Select(d => (d.Tipo, d.De)).Should().Equal(("Presupuesto", ""), ("Albaran", entregado.NumeroCompleto), ("Factura", albaran.NumeroCompleto));
        (await TrazaAsync(c, "Factura", suya.Id)).Select(d => d.Numero).Should().Equal(entregado.NumeroCompleto, albaran.NumeroCompleto, suya.NumeroCompleto);
    }

    private sealed record PresupuestoLineasDto(Guid Id, string NumeroCompleto, List<LineaDto> Lineas);

    [Fact]
    public async Task El_numero_del_cliente_se_cambia_hasta_que_se_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var pedido = await PedidoAsync(c, cliente, null, Linea("Naranja"));
        var albaran = await AlbaranAsync(c, cliente, (pedido, 0, 10m));
        albaran.Referencia.Should().BeNull();
        async Task<HttpResponseMessage> CambiarAsync(string? referencia) => await c.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}/referencia", new { Referencia = referencia });

        await ProblemaAsync(await CambiarAsync(new string('9', 61)), HttpStatusCode.BadRequest, "pedidoventa.referencia_larga");
        await ProblemaAsync(await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = new[] { Linea("Naranja") }, Referencia = new string('9', 61) }), HttpStatusCode.BadRequest, "pedidoventa.referencia_larga");
        await ProblemaAsync(await c.PutAsJsonAsync($"/pedidos-venta/{Guid.NewGuid()}/referencia", new { Referencia = "1" }), HttpStatusCode.NotFound, "pedidoventa.no_encontrado");
        (await LeerAsync<PedidoDto>(await CambiarAsync("PO-88"))).Referencia.Should().Be("PO-88");

        // Lo dice después de servirlo: la factura lo lleva aunque el albarán no.
        var factura = await FacturarAsync(c, [albaran.Id]);
        (factura.Referencia, factura.Lineas.Single().SuReferencia).Should().Be(("PO-88", "PO-88"));
        await ProblemaAsync(await CambiarAsync("PO-89"), HttpStatusCode.Conflict, "pedidoventa.cerrado");
        (await TextoPdfAsync(c, $"/pedidos-venta/{pedido.Id}/pdf")).Should().Contain("Su referencia").And.Contain("PO-88");
    }

    [Fact]
    public async Task Quien_solo_consulta_ve_la_traza_y_no_cambia_el_pedido()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var pedido = await PedidoAsync(c, await ClienteAsync(c), "PO-1", Linea("Naranja"));
        var email = Ayudas.EmailUnico();
        var invitado = await LeerAsync<InvitadoDto>(await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Consulta", Rol = "solo_lectura" }));
        using var lector = _fabrica.CreateClient();
        (await lector.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.EnlaceContrasena, NuevaContrasena = "Lectura1234!" })).EnsureSuccessStatusCode();
        lector.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<TokenDto>(await lector.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "Lectura1234!" }))).Token);
        lector.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<TokenDto>(await lector.PostAsync($"/empresas/{empresa}/seleccionar", null))).Token);

        (await TrazaAsync(lector, "Pedido", pedido.Id)).Should().ContainSingle();
        (await lector.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}/referencia", new { Referencia = "X" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
