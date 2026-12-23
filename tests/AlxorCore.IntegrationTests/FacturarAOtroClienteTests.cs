using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// V2d1: se entrega a un cliente y se factura a otro, su central por ejemplo. Lo dice su ficha y se puede cambiar en cada presupuesto, pedido y albarán. Del que
/// paga son el IVA, la forma de pago y el riesgo; del que recibe, los precios, la dirección y el transporte.
/// </summary>
public sealed class FacturarAOtroClienteTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FacturarAOtroClienteTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record ClienteDto(Guid Id, string Nombre, Guid? FacturarAId, string? FacturarANombre);
    private sealed record FacturadoDto(Guid Id, string Nombre, string? Poblacion, bool Activo);
    private sealed record LineaDocumentoDto(Guid Id, string Descripcion, decimal Cantidad, decimal PrecioUnitario, string CodigoIva);
    private sealed record DocumentoDto(Guid Id, string NumeroCompleto, string ClienteNombre, Guid? FacturarAId, string? FacturarANombre, Guid PagadorId, TotalesDto? Totales, string? FormaPagoCliente,
        List<LineaDocumentoDto> Lineas);
    private sealed record TotalesDto(decimal Base, decimal Total);
    private sealed record LineaFacturaDto(string Descripcion, string CodigoIva, decimal Base, string? AlbaranNumero, Guid? EntregadoAId, string? EntregadoANombre);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, Guid? ClienteId, string ClienteNombre, decimal BaseImponible, decimal Total, string? DireccionEnvio, string? FormaPagoNombre, string? EntregadoA,
        List<LineaFacturaDto> Lineas);
    private sealed record PendienteDto(string NumeroCompleto, Guid ClienteId, string ClienteNombre, decimal Importe, string? EntregadoA);
    private sealed record OtroDto(Guid Id, string Nombre);
    private sealed record PropuestaCabeceraDto(OtroDto? FacturarA, FormaDto? FormaPago);
    private sealed record FormaDto(Guid Id, string Nombre);
    private sealed record RecuperableDto(string Tipo, string NumeroCompleto, OtroDto? Cliente, OtroDto? FacturarA);
    private sealed record EmpezarDto(PropuestaCabeceraDto Propuesta, List<RecuperableDto> Documentos, OtroDto? FacturarA);
    private sealed record AlbaranPropuestoDto(Guid Id, string? EntregadoA);
    private sealed record FacturaPropuestaDto(Guid ClienteId, string ClienteNombre, string? Detalle, List<AlbaranPropuestoDto> Albaranes, string? Impedimento, JsonElement? Peticion);
    private sealed record PropuestaDto(List<FacturaPropuestaDto> Facturas);
    private sealed record EnListaDto(Guid Id, string NumeroCompleto, string ClienteNombre, string? FacturarANombre, List<string>? EntregadoA);
    private sealed record PaginaDto(List<EnListaDto> Elementos);
    private sealed record ListaDto(List<EnListaDto> Facturas);
    private sealed record EnvioDto(string DestinatarioNombre, string? DestinatarioDomicilio, string? LugarDestino);
    private sealed record CartaDto(List<EnvioDto> Envios);
    private sealed record PropuestaCartaDto(CartaDto Carta);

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

    private static Task<Guid> CentralAsync(HttpClient c, object? mas = null) => ClienteAsync(c, "Supermercados Levante SA", null, mas);

    private static Task<Guid> TiendaAsync(HttpClient c, Guid? central, string nombre = "Tienda Ruzafa SL", object? mas = null) => ClienteAsync(c, nombre, central, mas);

    private static async Task<Guid> ClienteAsync(HttpClient c, string nombre, Guid? facturarA, object? mas)
    {
        var datos = new Dictionary<string, object?>
        {
            ["Nombre"] = nombre, ["NifFiscal"] = Ayudas.GenerarNif(), ["Calle"] = $"Calle de {nombre.Split(' ')[1]} 5", ["CodigoPostal"] = "46001", ["Poblacion"] = "Valencia", ["Provincia"] = "Valencia",
            ["Pais"] = "ES", ["FacturarAId"] = facturarA,
        };
        foreach (var p in mas?.GetType().GetProperties() ?? [])
        {
            datos[p.Name] = p.GetValue(mas);
        }

        return await CrearAsync(c, "/clientes", datos);
    }

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre = "Naranja", decimal precio = 2m) => CrearAsync(c, "/productos", new
    {
        Nombre = nombre, PrecioUnitario = precio, PrecioCompra = 1m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true, StockInicial = 100m,
    });

    private static async Task<DocumentoDto> DocumentoAsync(HttpClient c, string ruta, Guid id) => (await c.GetFromJsonAsync<DocumentoDto>($"/{ruta}/{id}"))!;

    private static async Task<DocumentoDto> PedidoAsync(HttpClient c, Guid cliente, Guid articulo, decimal cantidad = 10m, Guid? facturarA = null) =>
        await DocumentoAsync(c, "pedidos-venta", await CrearAsync(c, "/pedidos-venta", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = articulo, Cantidad = cantidad } }, Confirmar = true, FacturarAId = facturarA }));

    private static async Task<DocumentoDto> AlbaranAsync(HttpClient c, Guid cliente, object[] lineas, Guid? facturarA = null) =>
        await DocumentoAsync(c, "albaranes-venta", await CrearAsync(c, "/albaranes-venta", new { ClienteId = cliente, Lineas = lineas, FacturarAId = facturarA }));

    private static object De(DocumentoDto pedido, decimal cantidad) => new { PedidoId = pedido.Id, LineaPedidoId = pedido.Lineas[0].Id, Cantidad = cantidad };

    private static async Task<FacturaDto> FacturaAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<FacturaDto>($"/facturas/{id}"))!;

    private static async Task<FacturaDto> FacturarAsync(HttpClient c, params Guid[] albaranes) =>
        await FacturaAsync(c, (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = albaranes }))).Id);

    private static async Task<string> TextoAsync(HttpClient c, string ruta)
    {
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync(ruta));
        return string.Join(' ', pdf.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
    }

    // ------------------------------------------------------------------------- La ficha

    [Fact]
    public async Task La_ficha_dice_a_quien_se_factura_y_no_admite_cadenas_ni_clientes_que_no_pueden_comprar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (central, otra) = (await CentralAsync(c), await ClienteAsync(c, "Cooperativa Sur SCA", null, null));
        var tienda = await TiendaAsync(c, central);
        (await c.GetFromJsonAsync<ClienteDto>($"/clientes/{tienda}"))!.Should().Match<ClienteDto>(x => x.FacturarAId == central && x.FacturarANombre == "Supermercados Levante SA");
        (await c.GetFromJsonAsync<List<FacturadoDto>>($"/clientes/{central}/facturados"))!.Should().ContainSingle().Which.Should().Be(new FacturadoDto(tienda, "Tienda Ruzafa SL", "Valencia", true));

        // La central no puede facturarse a otro ni nadie a la tienda: no se sabría a quién mirar el riesgo.
        await ProblemaAsync(await c.PutAsJsonAsync($"/clientes/{central}", new { FacturarAId = otra }), HttpStatusCode.BadRequest, "cliente.facturar_a_en_cadena");
        await ProblemaAsync(await c.PutAsJsonAsync($"/clientes/{otra}", new { FacturarAId = tienda }), HttpStatusCode.BadRequest, "cliente.facturar_a_en_cadena");
        await ProblemaAsync(await c.PutAsJsonAsync($"/clientes/{otra}", new { FacturarAId = Guid.NewGuid() }), HttpStatusCode.BadRequest, "cliente.facturar_a");
        var potencial = await ClienteAsync(c, "Mercado Nuevo SL", null, new { EsPotencial = true });
        await ProblemaAsync(await c.PutAsJsonAsync($"/clientes/{otra}", new { FacturarAId = potencial }), HttpStatusCode.BadRequest, "cliente.facturar_a_potencial");

        // Con la central de baja, la tienda la conserva y otra ya no puede elegirla.
        (await c.PostAsJsonAsync($"/clientes/{central}/baja", new { Motivo = "Cierre" })).IsSuccessStatusCode.Should().BeTrue();
        (await LeerAsync<ClienteDto>(await c.PutAsJsonAsync($"/clientes/{tienda}", new { Nombre = "Tienda Ruzafa Centro SL" }))).FacturarAId.Should().Be(central);
        await ProblemaAsync(await c.PutAsJsonAsync($"/clientes/{otra}", new { FacturarAId = central }), HttpStatusCode.BadRequest, "cliente.facturar_a_de_baja");
        var articulo = await ArticuloAsync(c);
        (await ProblemaAsync(await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = tienda, Lineas = new[] { new { ProductoId = articulo, Cantidad = 1m } } }), HttpStatusCode.Conflict, "cliente.pagador_de_baja"))
            .Should().Contain("Supermercados Levante SA").And.Contain("Tienda Ruzafa Centro SL");
        (await PedidoAsync(c, tienda, articulo, facturarA: Guid.Empty)).PagadorId.Should().Be(tienda, "se puede facturar a ella misma");

        (await LeerAsync<ClienteDto>(await c.PutAsJsonAsync($"/clientes/{tienda}", new { FacturarAId = (Guid?)null }))).FacturarAId.Should().BeNull();
    }

    // ------------------------------------------------------------------------- De un documento a otro

    [Fact]
    public async Task Lo_que_pide_la_tienda_se_entrega_en_la_tienda_y_se_factura_a_la_central()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var giro = await CrearAsync(c, "/formas-pago", new { Nombre = "Giro 60 días", DiasPrimerVencimiento = 60, NumeroPlazos = 1, Medio = "Domiciliacion", Uso = "Cobros" });
        var central = await CentralAsync(c, new { FormaPagoDefectoId = giro });
        var tienda = await TiendaAsync(c, central);
        var articulo = await ArticuloAsync(c);

        var empezar = (await c.GetFromJsonAsync<EmpezarDto>($"/pedidos-venta/nuevo?clienteId={tienda}"))!;
        empezar.Propuesta.Should().Be(new PropuestaCabeceraDto(new OtroDto(central, "Supermercados Levante SA"), new FormaDto(giro, "Giro 60 días")));

        // Nadie dice a quién: a quien diga la ficha.
        var pedido = await PedidoAsync(c, tienda, articulo);
        pedido.Should().Match<DocumentoDto>(p => p.ClienteNombre == "Tienda Ruzafa SL" && p.FacturarAId == central && p.FacturarANombre == "Supermercados Levante SA" && p.PagadorId == central && p.FormaPagoCliente == "Giro 60 días");

        // El riesgo es de la central.
        var pendiente = (await c.GetFromJsonAsync<JsonElement>($"/clientes/{central}/riesgo")).GetProperty("pedidos").EnumerateArray().Single();
        (pendiente.GetProperty("numeroCompleto").GetString(), pendiente.GetProperty("entregadoA").GetString()).Should().Be((pedido.NumeroCompleto, "Tienda Ruzafa SL"));
        (await c.GetFromJsonAsync<JsonElement>($"/clientes/{tienda}/riesgo")).GetProperty("pedidos").GetArrayLength().Should().Be(0);

        var albaran = await AlbaranAsync(c, tienda, [De(pedido, 4m)]);
        (albaran.FacturarAId, albaran.FormaPagoCliente).Should().Be((central, "Giro 60 días"));

        // Se ven buscando a cualquiera de los dos.
        foreach (var cliente in new[] { tienda, central })
        {
            (await c.GetStringAsync($"/pedidos-venta/lista?clienteId={cliente}")).Should().Contain(pedido.NumeroCompleto);
            (await c.GetStringAsync($"/albaranes-venta?clienteId={cliente}")).Should().Contain("Supermercados Levante SA").And.Contain("Tienda Ruzafa SL");
        }

        var factura = await FacturarAsync(c, albaran.Id);
        factura.Should().Match<FacturaDto>(f => f.ClienteId == central && f.ClienteNombre == "Supermercados Levante SA" && f.FormaPagoNombre == "Giro 60 días" && f.EntregadoA == "Tienda Ruzafa SL"
            && f.DireccionEnvio == "Calle de Ruzafa 5\n46001 Valencia" && f.BaseImponible == 8m);
        factura.Lineas.Single().Should().Match<LineaFacturaDto>(l => l.EntregadoAId == tienda && l.EntregadoANombre == "Tienda Ruzafa SL" && l.AlbaranNumero == albaran.NumeroCompleto);

        // En la lista de facturas aparece buscando la tienda, y dice a quién se entregó.
        (await c.GetFromJsonAsync<ListaDto>("/facturas/lista?texto=ruzafa"))!.Facturas.Single().Should().Match<EnListaDto>(f => f.Id == factura.Id && f.EntregadoA!.Single() == "Tienda Ruzafa SL");

        // Los impresos dicen las dos cosas.
        (await TextoAsync(c, $"/pedidos-venta/{pedido.Id}/pdf")).ToUpperInvariant().Should().Contain("CLIENTE").And.Contain("SE FACTURA A").And.Contain("SUPERMERCADOS LEVANTE SA").And.Contain("TIENDA RUZAFA SL");
        (await TextoAsync(c, $"/albaranes-venta/{albaran.Id}/pdf")).ToUpperInvariant().Should().Contain("SE FACTURA A").And.Contain("SUPERMERCADOS LEVANTE SA");
        (await TextoAsync(c, $"/facturas/{factura.Id}/pdf")).ToUpperInvariant().Should().Contain("ENTREGADO A").And.Contain("TIENDA RUZAFA SL").And.Contain("CALLE DE RUZAFA 5");

        // Lo que falta se puede facturar sin albarán: también a la central, y es la tienda quien lo recibe.
        var directa = await FacturaAsync(c, (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/facturas", new { ClienteId = central, Lineas = new[] { De(pedido, 6m) } }))).Id);
        directa.Should().Match<FacturaDto>(f => f.ClienteId == central && f.EntregadoA == "Tienda Ruzafa SL" && f.BaseImponible == 12m);
        (await c.GetFromJsonAsync<PropuestaCartaDto>($"/cartas-porte/propuesta?facturaId={directa.Id}"))!.Carta.Envios.Single().Should()
            .Match<EnvioDto>(e => e.DestinatarioNombre == "Tienda Ruzafa SL" && e.LugarDestino!.Contains("Calle de Ruzafa 5"));
    }

    [Fact]
    public async Task Un_presupuesto_aceptado_se_factura_a_quien_dice_el_presupuesto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (central, articulo) = (await CentralAsync(c), await ArticuloAsync(c));
        var tienda = await TiendaAsync(c, null);

        // La ficha no dice nada: se elige en el presupuesto.
        var oferta = await DocumentoAsync(c, "presupuestos", await CrearAsync(c, "/presupuestos", new { ClienteId = tienda, FacturarAId = central, Lineas = new[] { new { ProductoId = articulo, Cantidad = 6m } } }));
        oferta.FacturarANombre.Should().Be("Supermercados Levante SA");
        (await TextoAsync(c, $"/presupuestos/{oferta.Id}/pdf")).ToUpperInvariant().Should().Contain("SE FACTURA A");

        // El pedido que sale de él lo hereda, aunque la ficha de la tienda no lo diga.
        var pedido = await DocumentoAsync(c, "pedidos-venta", await CrearAsync(c, "/pedidos-venta", new { ClienteId = tienda, Lineas = new[] { new { PresupuestoId = oferta.Id, LineaPresupuestoId = oferta.Lineas[0].Id, Cantidad = 2m } } }));
        pedido.FacturarAId.Should().Be(central);

        var factura = await FacturaAsync(c, (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = central, Lineas = new[] { new { PresupuestoId = oferta.Id, LineaPresupuestoId = oferta.Lineas[0].Id, Cantidad = 1m } },
        }))).Id);
        (factura.ClienteId, factura.EntregadoA).Should().Be((central, "Tienda Ruzafa SL"));
        (await ProblemaAsync(await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = tienda, Lineas = new[] { new { PresupuestoId = oferta.Id, LineaPresupuestoId = oferta.Lineas[0].Id, Cantidad = 1m } },
        }), HttpStatusCode.BadRequest, "factura.otro_cliente")).Should().Contain("Supermercados Levante SA");
    }

    // ------------------------------------------------------------------------- El IVA y el riesgo son del que paga

    [Fact]
    public async Task El_iva_es_el_del_que_paga_y_al_cambiarlo_se_pone_de_nuevo_solo_lo_que_no_se_escribio()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var francesa = await ClienteAsync(c, "Groupe Garonne SA", null, new { Pais = "FR", NifFiscal = "FR40303265045", NifIva = "FR40303265045", RegimenIva = "Intracomunitario", Provincia = (string?)null });
        var tienda = await TiendaAsync(c, francesa);
        var articulo = await ArticuloAsync(c);

        // Se entrega en España: no basta con que pague una empresa francesa para no llevar IVA.
        var creado = await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = tienda, Lineas = new object[] { new { ProductoId = articulo, Cantidad = 10m }, new { Descripcion = "Montaje", Cantidad = 1m, PrecioUnitario = 5m } } });
        Avisos(creado).Should().ContainSingle(a => a.Contains("Groupe Garonne SA") && a.Contains("Tienda Ruzafa SL") && a.Contains("lleva IVA"));
        var pedido = await DocumentoAsync(c, "pedidos-venta", (await LeerAsync<IdDto>(creado)).Id);
        pedido.Lineas.Should().OnlyContain(l => l.CodigoIva == "INTRA");
        pedido.Totales.Should().Be(new TotalesDto(25m, 25m));

        // Al facturárselo a la propia tienda, el IVA de cada artículo.
        (await LeerAsync<DocumentoDto>(await c.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}", new { FacturarAId = Guid.Empty }))).Should().Match<DocumentoDto>(p => p.FacturarAId == null && p.Totales == new TotalesDto(25m, 30.25m));
        (await DocumentoAsync(c, "pedidos-venta", pedido.Id)).Lineas.Should().OnlyContain(l => l.CodigoIva == "IVA21");

        // Y al revés desde el albarán: es a la francesa.
        var albaran = await AlbaranAsync(c, tienda, [De(pedido, 10m)], facturarA: francesa);
        albaran.Lineas.Single().CodigoIva.Should().Be("INTRA");
        (await FacturarAsync(c, albaran.Id)).Should().Match<FacturaDto>(f => f.ClienteId == francesa && f.Total == 20m && f.Lineas.All(l => l.CodigoIva == "INTRA"));
    }

    [Fact]
    public async Task El_limite_de_riesgo_que_cuenta_es_el_del_que_paga()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/empresas/actual/control-riesgo", new { ControlRiesgo = "Bloqueo", IncluirPedidosSinServir = true })).IsSuccessStatusCode.Should().BeTrue();
        var central = await CentralAsync(c, new { LimiteRiesgo = 30m });
        var tienda = await TiendaAsync(c, central, mas: new { LimiteRiesgo = 1m });
        var articulo = await ArticuloAsync(c);

        // 24,20 €: pasa del límite de la tienda, pero paga la central.
        var pedido = await PedidoAsync(c, tienda, articulo);
        var no = await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = tienda, Lineas = new[] { new { ProductoId = articulo, Cantidad = 5m } }, Confirmar = true });
        no.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await no.Content.ReadAsStringAsync()).Should().Contain("Supermercados Levante SA, a quien se factura, supera su l");

        // Entregar lo pedido no lo cuenta dos veces.
        var albaran = await AlbaranAsync(c, tienda, [De(pedido, 10m)]);
        (await FacturarAsync(c, albaran.Id)).Total.Should().Be(24.2m);
    }

    // ------------------------------------------------------------------------- Hasta cuándo se puede cambiar

    [Fact]
    public async Task Se_cambia_a_quien_se_factura_mientras_no_se_haya_entregado_o_facturado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (central, tienda, articulo) = (await CentralAsync(c), await TiendaAsync(c, null), await ArticuloAsync(c));
        var pedido = await PedidoAsync(c, tienda, articulo);
        pedido.FacturarAId.Should().BeNull();
        (await LeerAsync<DocumentoDto>(await c.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}", new { FacturarAId = central }))).FacturarAId.Should().Be(central);

        // Otro cambio no lo toca.
        (await LeerAsync<DocumentoDto>(await c.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}", new { Referencia = "OC-9" }))).FacturarAId.Should().Be(central);
        await ProblemaAsync(await c.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}", new { FacturarAId = Guid.NewGuid() }), HttpStatusCode.BadRequest, "pedido_venta.facturar_a");

        var albaran = await AlbaranAsync(c, tienda, [De(pedido, 4m)]);
        await ProblemaAsync(await c.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}", new { FacturarAId = Guid.Empty }), HttpStatusCode.Conflict, "pedidoventa.pagador_con_entregas");

        // Ese albarán sí puede ir a otro mientras no se facture, y lo que queda del pedido sigue siendo de la central.
        (await LeerAsync<DocumentoDto>(await c.PutAsJsonAsync($"/albaranes-venta/{albaran.Id}", new { FacturarAId = Guid.Empty }))).FacturarAId.Should().BeNull();
        (await c.GetFromJsonAsync<JsonElement>($"/clientes/{tienda}/riesgo")).GetProperty("servidoSinFacturar").GetDecimal().Should().Be(9.68m);
        (await c.GetFromJsonAsync<JsonElement>($"/clientes/{central}/riesgo")).GetProperty("pedidoSinServir").GetDecimal().Should().Be(14.52m);
        var factura = await FacturaAsync(c, (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new
        {
            AlbaranIds = new[] { albaran.Id }, Lineas = new[] { new { LineaAlbaranId = albaran.Lineas[0].Id, Cantidad = 1m } },
        }))).Id);
        (factura.ClienteId, factura.EntregadoA).Should().Be((tienda, null));
        await ProblemaAsync(await c.PutAsJsonAsync($"/albaranes-venta/{albaran.Id}", new { FacturarAId = central }), HttpStatusCode.Conflict, "albaranventa.pagador_facturado");
    }

    [Fact]
    public async Task Al_juntar_en_un_albaran_pedidos_de_distinto_pagador_hay_que_elegir()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (central, tienda, articulo) = (await CentralAsync(c), await TiendaAsync(c, null), await ArticuloAsync(c));
        var (uno, otro) = (await PedidoAsync(c, tienda, articulo, facturarA: central), await PedidoAsync(c, tienda, articulo));
        (await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta", new { ClienteId = tienda, Lineas = new[] { De(uno, 1m), De(otro, 1m) } }), HttpStatusCode.BadRequest, "albaranventa.varios_pagadores"))
            .Should().Contain("Supermercados Levante SA").And.Contain("Tienda Ruzafa SL");
        (await AlbaranAsync(c, tienda, [De(uno, 1m), De(otro, 1m)], facturarA: central)).FacturarAId.Should().Be(central);
    }

    // ------------------------------------------------------------------------- Facturar a la central lo de sus tiendas

    [Fact]
    public async Task Lo_entregado_a_varias_tiendas_va_en_una_sola_factura_a_la_central_y_dice_que_es_de_cada_una()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (central, articulo) = (await CentralAsync(c), await ArticuloAsync(c));
        var (ruzafa, patraix) = (await TiendaAsync(c, central), await TiendaAsync(c, central, "Tienda Patraix SL"));
        var a = await AlbaranAsync(c, ruzafa, [new { ProductoId = articulo, Cantidad = 3m }]);
        var b = await AlbaranAsync(c, patraix, [new { ProductoId = articulo, Cantidad = 2m }]);
        var suelto = await AlbaranAsync(c, patraix, [new { ProductoId = articulo, Cantidad = 1m }], facturarA: Guid.Empty);

        var propuesta = await LeerAsync<PropuestaDto>(await c.PostAsJsonAsync("/albaranes-venta/facturacion/propuesta", new { }));
        propuesta.Facturas.Select(f => (f.ClienteNombre, f.Impedimento, string.Join(", ", f.Albaranes.Select(x => x.EntregadoA)))).Should().Equal(
            ("Supermercados Levante SA", null, "Tienda Ruzafa SL, Tienda Patraix SL"), ("Tienda Patraix SL", null, ""));

        // Eligiendo a una tienda salen los suyos, se facturen a quien se facturen.
        (await LeerAsync<PropuestaDto>(await c.PostAsJsonAsync("/albaranes-venta/facturacion/propuesta", new { ClienteId = patraix }))).Facturas.SelectMany(f => f.Albaranes).Select(x => x.Id)
            .Should().BeEquivalentTo([b.Id, suelto.Id]);

        // Juntos y a mano, solo los que se facturan al mismo.
        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { a.Id, suelto.Id } }), HttpStatusCode.BadRequest, "albaranventa.varios_clientes");

        // En bloque se emiten como se proponen.
        var peticion = propuesta.Facturas[1].Peticion!.Value;
        (await LeerAsync<JsonElement>(await c.PostAsJsonAsync("/albaranes-venta/facturacion", new[] { peticion })))[0].GetProperty("facturaId").GetGuid().Should().NotBeEmpty();
        (await DocumentoAsync(c, "albaranes-venta", suelto.Id)).PagadorId.Should().Be(patraix);

        var factura = await FacturarAsync(c, a.Id, b.Id);
        factura.Should().Match<FacturaDto>(f => f.ClienteId == central && f.EntregadoA == null && f.DireccionEnvio == null && f.BaseImponible == 10m);
        factura.Lineas.Select(l => l.EntregadoANombre).Should().Equal("Tienda Ruzafa SL", "Tienda Patraix SL");
        (await TextoAsync(c, $"/facturas/{factura.Id}/pdf")).Should().Contain("Entregado a Tienda Ruzafa SL").And.Contain("Entregado a Tienda Patraix SL");
    }

    [Fact]
    public async Task En_una_factura_nueva_a_la_central_salen_los_documentos_de_sus_tiendas_y_en_la_de_la_tienda_se_dice_a_quien_va()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (central, articulo) = (await CentralAsync(c), await ArticuloAsync(c));
        var tienda = await TiendaAsync(c, central);
        var albaran = await AlbaranAsync(c, tienda, [new { ProductoId = articulo, Cantidad = 3m }]);
        var pedido = await PedidoAsync(c, tienda, articulo);

        var deLaTienda = (await c.GetFromJsonAsync<EmpezarDto>($"/facturas/nueva?clienteId={tienda}"))!;
        deLaTienda.FacturarA.Should().Be(new OtroDto(central, "Supermercados Levante SA"));
        deLaTienda.Documentos.Should().BeEmpty();
        var deLaCentral = (await c.GetFromJsonAsync<EmpezarDto>($"/facturas/nueva?clienteId={central}"))!;
        deLaCentral.FacturarA.Should().BeNull();
        deLaCentral.Documentos.Select(d => (d.Tipo, d.NumeroCompleto, d.Cliente!.Nombre)).Should().Equal(("Albarán", albaran.NumeroCompleto, "Tienda Ruzafa SL"), ("Pedido", pedido.NumeroCompleto, "Tienda Ruzafa SL"));

        object[] lineas = [new { AlbaranId = albaran.Id, LineaAlbaranId = albaran.Lineas[0].Id, Cantidad = 3m }, new { PedidoId = pedido.Id, LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 10m }];
        (await ProblemaAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = tienda, Lineas = lineas }), HttpStatusCode.BadRequest, "factura.otro_cliente")).Should().Contain("Supermercados Levante SA");
        var factura = await FacturaAsync(c, (await LeerAsync<IdDto>(await c.PostAsJsonAsync("/facturas", new { ClienteId = central, Lineas = lineas }))).Id);
        (factura.ClienteId, factura.EntregadoA, factura.BaseImponible).Should().Be((central, "Tienda Ruzafa SL", 26m));

        // Lo de la propia central no sale en la tienda, y se le puede facturar algo suelto a la tienda.
        (await c.PostAsJsonAsync("/facturas", new { ClienteId = tienda, Lineas = new[] { new { Descripcion = "Cartel", Cantidad = 1m, PrecioUnitario = 9m, CodigoIva = "IVA21" } } })).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task La_comision_es_la_del_cliente_que_compra_y_no_la_del_que_paga()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (central, articulo) = (await CentralAsync(c), await ArticuloAsync(c, precio: 10m));
        var comercial = await CrearAsync(c, "/comerciales", new { Nombre = "Marta Gil", ComisionPorcentaje = 5m });
        var tienda = await TiendaAsync(c, central, mas: new { ComercialId = comercial });
        (await c.PutAsJsonAsync($"/comerciales/{comercial}", new { Comisiones = new[] { new { ClienteId = tienda, Porcentaje = 3m }, new { ClienteId = central, Porcentaje = 9m } } })).IsSuccessStatusCode.Should().BeTrue();
        var factura = await FacturarAsync(c, (await AlbaranAsync(c, tienda, [new { ProductoId = articulo, Cantidad = 10m }])).Id);
        (await c.GetFromJsonAsync<JsonElement>($"/facturas/{factura.Id}")).GetProperty("importeComision").GetDecimal().Should().Be(3m);
    }

    [Fact]
    public async Task La_entrega_en_bloque_no_mezcla_en_un_albaran_lo_que_se_factura_a_clientes_distintos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (central, tienda, articulo) = (await CentralAsync(c), await TiendaAsync(c, null), await ArticuloAsync(c));
        var (uno, otro) = (await PedidoAsync(c, tienda, articulo, facturarA: central), await PedidoAsync(c, tienda, articulo));
        var entregas = (await LeerAsync<JsonElement>(await c.PostAsJsonAsync("/albaranes-venta/entregas/propuesta", new { Juntar = true }))).GetProperty("entregas").EnumerateArray().ToList();
        entregas.Select(e => (e.GetProperty("pedidos")[0].GetProperty("id").GetGuid(), e.GetProperty("facturarANombre").GetString())).Should().BeEquivalentTo([(uno.Id, "Supermercados Levante SA"), (otro.Id, (string?)null)]);
    }
}
