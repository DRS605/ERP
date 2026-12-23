using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// V2b2: un pedido recupera líneas de uno o varios presupuestos, cada presupuesto sabe lo que le queda por pedir o entregar, y lo que el cliente ya no quiere se da
/// por cerrado.
/// </summary>
public sealed class PresupuestoPorPartesEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public PresupuestoPorPartesEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record CargoDto(string Concepto, decimal Importe);
    private sealed record LineaOfertaDto(Guid Id, string Descripcion, decimal Cantidad, decimal CantidadServida, decimal CantidadPedida, decimal CantidadCerrada, string? MotivoCerrada, decimal Pendiente);
    private sealed record OfertaDto(Guid Id, string NumeroCompleto, string Situacion, bool ConPendiente, List<LineaOfertaDto> Lineas);
    private sealed record VinculoDto(Guid Id, string Numero);
    private sealed record LineaPedidoDto(Guid Id, string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal PorcentajeDescuento, string CodigoIva, Guid? PresupuestoId, Guid? LineaPresupuestoId,
        decimal CantidadPresupuesto);
    private sealed record PedidoDto(Guid Id, string NumeroCompleto, string Estado, string? Referencia, string? SolicitadoPor, Guid? ComercialId, string? DireccionEnvio, string? Incoterm, string Portes,
        string? Observaciones, decimal Total, List<CargoDto> Cargos, List<LineaPedidoDto> Lineas, List<VinculoDto> Presupuestos);
    private sealed record LineaRecuperableDto(Guid Id, string Descripcion, decimal CantidadServida, decimal PendienteServir, decimal PrecioUnitario);
    private sealed record RecuperableDto(Guid Id, string Tipo, string NumeroCompleto, string? AtencionDe, List<CargoDto> Cargos, List<LineaRecuperableDto> Lineas);
    private sealed record NuevoDto(List<RecuperableDto> Documentos);
    private sealed record ResumenDto(Guid Id, string Situacion, string? AcaboEn, bool FaltaAlgo);
    private sealed record ListaDto(List<ResumenDto> Presupuestos);
    private sealed record LineaAlbaranDto(Guid Id, decimal Cantidad);
    private sealed record AlbaranDto(Guid Id, List<LineaAlbaranDto> Lineas);
    private sealed record TrazaDto(string Tipo, Guid Id, List<Guid> Origenes);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<string?> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        var problema = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
        problema.Codigo.Should().Be(codigo);
        return problema.Title;
    }

    private static List<string> Avisos(HttpResponseMessage r) => r.Headers.TryGetValues("X-Avisos", out var v) ? JsonSerializer.Deserialize<List<string>>(Uri.UnescapeDataString(v.Single()))! : [];

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static Task<Guid> ClienteAsync(HttpClient c, string nombre = "Frutas del Turia SL") =>
        CrearAsync(c, "/clientes", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Incoterm = "FCA", ObservacionesDocumentos = "Entregar por la mañana" });

    private static object Linea(string descripcion, decimal cantidad, decimal precio, decimal descuento = 0m) =>
        new { Descripcion = descripcion, Cantidad = cantidad, PrecioUnitario = precio, CodigoIva = "IVA21", PorcentajeDescuento = descuento };

    /// <summary>10 armarios al 10 % de descuento y 5 mesas, con el montaje (50 €) y un 2 % de gestión aparte.</summary>
    private static async Task<OfertaDto> OfertaAsync(HttpClient c, Guid cliente, string referencia = "OF-1", bool conCargos = true)
    {
        var id = await CrearAsync(c, "/presupuestos", new
        {
            ClienteId = cliente,
            Lineas = new[] { Linea("Armario", 10m, 100m, 10m), Linea("Mesa", 5m, 40m) },
            Cargos = conCargos ? new object[] { new { Concepto = "Montaje", Valor = 50m, CodigoIva = "IVA21" }, new { Concepto = "Gestión", Calculo = "Porcentaje", Valor = 2m, CodigoIva = "IVA21" } } : [],
            Cabecera = new { Referencia = referencia, AtencionDe = "Pepa Ruiz", DireccionEnvio = "Muelle 4, Valencia", Incoterm = "DAP", Portes = "Pagados" },
        });
        (await c.PostAsJsonAsync($"/presupuestos/{id}/enviado", new { })).EnsureSuccessStatusCode();
        return await VerAsync(c, id);
    }

    private static async Task<OfertaDto> VerAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<OfertaDto>($"/presupuestos/{id}"))!;

    private static async Task<PedidoDto> PedidoAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<PedidoDto>($"/pedidos-venta/{id}"))!;

    private static object De(OfertaDto p, int linea, decimal cantidad) => new { Cantidad = cantidad, PresupuestoId = p.Id, LineaPresupuestoId = p.Lineas[linea].Id };

    private static Task<HttpResponseMessage> PedirAsync(HttpClient c, Guid cliente, params object[] lineas) => c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = lineas, Confirmar = true });

    private static async Task<List<RecuperableDto>> RecuperablesAsync(HttpClient c, Guid cliente, string de = "pedidos-venta") =>
        (await c.GetFromJsonAsync<NuevoDto>($"/{de}/nuevo?clienteId={cliente}"))!.Documentos.FindAll(d => d.Tipo == "Presupuesto");

    [Fact]
    public async Task Se_pide_en_dos_veces_con_sus_precios_y_los_cargos_fijos_van_solo_en_el_primer_pedido()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var p = await OfertaAsync(c, cliente);

        var primero = await LeerAsync<PedidoDto>(await PedirAsync(c, cliente, De(p, 0, 6m)));
        primero = await PedidoAsync(c, primero.Id);
        var linea = primero.Lineas.Single();
        (linea.Descripcion, linea.Cantidad, linea.PrecioUnitario, linea.PorcentajeDescuento, linea.CodigoIva, linea.PresupuestoId, linea.LineaPresupuestoId).Should()
            .Be(("Armario", 6m, 100m, 10m, "IVA21", p.Id, p.Lineas[0].Id));
        (primero.Referencia, primero.SolicitadoPor, primero.DireccionEnvio, primero.Incoterm, primero.Portes).Should().Be(("OF-1", "Pepa Ruiz", "Muelle 4, Valencia", "DAP", "Pagados"));
        primero.Cargos.Select(x => (x.Concepto, x.Importe)).Should().Equal(("Montaje", 50m), ("Gestión", 10.8m));
        primero.Presupuestos.Should().ContainSingle().Which.Should().Be(new VinculoDto(p.Id, p.NumeroCompleto));

        var medio = await VerAsync(c, p.Id);
        (medio.Situacion, medio.ConPendiente).Should().Be(("PedidoParcial", true));
        medio.Lineas.Select(l => (l.CantidadPedida, l.Pendiente)).Should().Equal((6m, 4m), (0m, 5m));
        var queda = (await RecuperablesAsync(c, cliente)).Single();
        (queda.NumeroCompleto, queda.AtencionDe).Should().Be((p.NumeroCompleto, "Pepa Ruiz"));
        queda.Lineas.Select(l => (l.Descripcion, l.CantidadServida, l.PendienteServir)).Should().Equal(("Armario", 6m, 4m), ("Mesa", 0m, 5m));
        queda.Cargos.Select(x => x.Concepto).Should().Equal(["Gestión"], "el montaje ya se cobra con el primer pedido");
        (await RecuperablesAsync(c, cliente, "albaranes-venta")).Single().Lineas.Select(l => l.PendienteServir).Should().Equal([4m, 5m], "lo pedido se entrega desde el pedido");

        // Lo que falta, de una vez.
        var resto = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = p.Id }));
        resto.Lineas.Select(l => (l.Descripcion, l.Cantidad)).Should().Equal(("Armario", 4m), ("Mesa", 5m));
        resto.Cargos.Select(x => (x.Concepto, x.Importe)).Should().Equal(("Gestión", 11.2m));
        (await VerAsync(c, p.Id)).Situacion.Should().Be("EnPedido");
        (await c.GetFromJsonAsync<ListaDto>("/presupuestos/lista"))!.Presupuestos.Single().Should().Be(new ResumenDto(p.Id, "EnPedido", $"Pedidos {primero.NumeroCompleto}, {resto.NumeroCompleto}", false));
        (await RecuperablesAsync(c, cliente)).Should().BeEmpty();
        await ProblemaAsync(await PedirAsync(c, cliente, De(p, 0, 1m)), HttpStatusCode.Conflict, "presupuesto.nada_pendiente");

        // La traza los enlaza a los dos.
        var traza = (await c.GetFromJsonAsync<List<TrazaDto>>($"/ventas/traza?tipo=Presupuesto&id={p.Id}"))!;
        traza.Where(d => d.Tipo == "PedidoVenta" || d.Tipo == "Pedido").Should().HaveCount(2).And.OnlyContain(d => d.Origenes.Contains(p.Id));

        // Al cancelar el primero, lo suyo vuelve a estar por pedir, y el montaje también.
        (await c.PostAsJsonAsync($"/pedidos-venta/{primero.Id}/cancelar", new { })).EnsureSuccessStatusCode();
        medio = await VerAsync(c, p.Id);
        (medio.Situacion, medio.Lineas[0].Pendiente).Should().Be(("PedidoParcial", 6m));
        (await RecuperablesAsync(c, cliente)).Single().Cargos.Select(x => x.Concepto).Should().Equal("Montaje", "Gestión");
        (await c.GetFromJsonAsync<ListaDto>("/presupuestos/lista"))!.Presupuestos.Single().Should().Match<ResumenDto>(x => x.FaltaAlgo && x.AcaboEn == $"Pedido {resto.NumeroCompleto}");
    }

    [Fact]
    public async Task Un_pedido_recupera_de_varios_presupuestos_y_lleva_ademas_lo_suyo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var (a, b) = (await OfertaAsync(c, cliente, "OF-1"), await OfertaAsync(c, cliente, "OF-2", conCargos: false));

        // De más de lo ofrecido se puede: al precio ofrecido, pero del presupuesto solo sale lo que había.
        var pedido = await LeerAsync<PedidoDto>(await PedirAsync(c, cliente, De(a, 1, 7m), De(b, 0, 1m), Linea("Transporte especial", 1m, 30m)));
        pedido = await PedidoAsync(c, pedido.Id);
        pedido.Lineas.Select(l => (l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PresupuestoId)).Should().Equal(("Mesa", 7m, 40m, a.Id), ("Armario", 1m, 100m, b.Id), ("Transporte especial", 1m, 30m, null));
        pedido.Lineas.Select(l => l.CantidadPresupuesto).Should().Equal(5m, 1m, 0m);
        pedido.Referencia.Should().Be("OF-1, OF-2");
        pedido.Presupuestos.Select(x => x.Id).Should().BeEquivalentTo([a.Id, b.Id]);
        (await VerAsync(c, a.Id)).Lineas[1].Should().Match<LineaOfertaDto>(l => l.CantidadPedida == 5m && l.Pendiente == 0m);

        // Se cambia: una mesa menos de lo que se ofreció, otro armario y una línea más del primero; lo que se quita, vuelve.
        object Suya(int i, decimal cantidad) => new { pedido.Lineas[i].Id, Cantidad = cantidad };
        var cambiado = await LeerAsync<PedidoDto>(await c.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}", new { Lineas = new[] { Suya(0, 4m), Suya(2, 1m), De(a, 0, 2m) } }));
        cambiado.Lineas.Select(l => (l.Descripcion, l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento)).Should().Equal(("Mesa", 4m, 40m, 0m), ("Transporte especial", 1m, 30m, 0m), ("Armario", 2m, 100m, 10m));
        (await VerAsync(c, a.Id)).Lineas.Select(l => l.CantidadPedida).Should().Equal(2m, 4m);
        (await VerAsync(c, b.Id)).Should().Match<OfertaDto>(x => x.Situacion == "Enviado" && x.Lineas[0].Pendiente == 10m);

        // Otro cliente no puede llevarse lo que se ofreció a este, ni pedir una línea que no es del presupuesto que dice.
        var otro = await ClienteAsync(c, "Otro SL");
        await ProblemaAsync(await PedirAsync(c, otro, De(a, 0, 1m)), HttpStatusCode.BadRequest, "pedidoventa.otro_cliente");
        await ProblemaAsync(await PedirAsync(c, cliente, new { Cantidad = 1m, PresupuestoId = a.Id, LineaPresupuestoId = b.Lineas[0].Id }), HttpStatusCode.BadRequest, "presupuesto.linea_desconocida");
        await ProblemaAsync(await PedirAsync(c, cliente, new { Cantidad = 1m, PresupuestoId = Guid.NewGuid(), LineaPresupuestoId = b.Lineas[0].Id }), HttpStatusCode.NotFound, "presupuesto.no_encontrado");
        (await VerAsync(c, a.Id)).Lineas[0].CantidadPedida.Should().Be(2m, "lo que falla no deja rastro");
    }

    [Fact]
    public async Task Si_se_recupera_al_cambiar_un_pedido_pasan_los_cargos_de_su_presupuesto_salvo_que_ya_se_haya_entregado_algo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var (a, b) = (await OfertaAsync(c, cliente, "OF-1"), await OfertaAsync(c, cliente, "OF-2"));
        var pedido = await LeerAsync<PedidoDto>(await PedirAsync(c, cliente, Linea("Silla", 10m, 10m)));

        object Suya(PedidoDto p, int i) => new { p.Lineas[i].Id, p.Lineas[i].Cantidad };
        pedido = await LeerAsync<PedidoDto>(await c.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}", new { Lineas = new[] { Suya(pedido, 0), De(a, 1, 5m) } }));
        pedido.Cargos.Select(x => (x.Concepto, x.Importe)).Should().Equal(("Montaje", 50m), ("Gestión", 6m));

        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 4m } } })).EnsureSuccessStatusCode();
        var respuesta = await c.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}", new { Lineas = new[] { Suya(pedido, 0), Suya(pedido, 1), De(b, 1, 5m) } });
        Avisos(respuesta).Should().BeEmpty("los del segundo presupuesto son los mismos que ya lleva");
        pedido = await LeerAsync<PedidoDto>(respuesta);
        pedido.Lineas.Should().HaveCount(3);
        (await RecuperablesAsync(c, cliente)).Should().HaveCount(2).And.OnlyContain(d => d.Cargos.Count == 1, "el montaje de los dos se cobra con el pedido");
    }

    [Fact]
    public async Task Lo_que_sale_de_un_pedido_cancelado_solo_vuelve_al_presupuesto_al_anular_su_albaran()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var p = await OfertaAsync(c, cliente);
        var pedido = await LeerAsync<PedidoDto>(await PedirAsync(c, cliente, De(p, 0, 8m)));
        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 3m } } })).EnsureSuccessStatusCode();

        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/cancelar", new { })).EnsureSuccessStatusCode();
        (await VerAsync(c, p.Id)).Should().Match<OfertaDto>(x => x.Situacion == "PedidoParcial" && x.Lineas[0].CantidadPedida == 3m && x.Lineas[0].Pendiente == 7m);

        var albaran = (await c.GetFromJsonAsync<List<AlbaranDto>>($"/pedidos-venta/{pedido.Id}/albaranes"))!.Single();
        (await c.PostAsJsonAsync($"/albaranes-venta/{albaran.Id}/anular", new { Motivo = "Devuelto" })).EnsureSuccessStatusCode();
        (await VerAsync(c, p.Id)).Should().Match<OfertaDto>(x => x.Situacion == "Enviado" && x.Lineas[0].Pendiente == 10m);
        (await RecuperablesAsync(c, cliente)).Single().Cargos.Should().HaveCount(2);
    }

    [Fact]
    public async Task Lo_que_se_facturo_de_un_pedido_cancelado_vuelve_al_presupuesto_al_anular_la_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var p = await OfertaAsync(c, cliente);
        var pedido = await LeerAsync<PedidoDto>(await PedirAsync(c, cliente, De(p, 0, 8m), De(p, 1, 5m)));
        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 3m } } })).EnsureSuccessStatusCode();
        var factura = await LeerAsync<IdDto>(await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { }));
        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/cancelar", new { })).EnsureSuccessStatusCode();
        (await VerAsync(c, p.Id)).Lineas.Select(l => l.CantidadPedida).Should().Equal(3m, 0m);

        (await c.PostAsJsonAsync($"/facturas/{factura.Id}/anular", new { Motivo = "Error" })).EnsureSuccessStatusCode();
        (await VerAsync(c, p.Id)).Lineas[0].CantidadPedida.Should().Be(3m, "su albarán sigue en pie");
        var albaran = (await c.GetFromJsonAsync<List<AlbaranDto>>($"/pedidos-venta/{pedido.Id}/albaranes"))!.Single();
        (await c.PostAsJsonAsync($"/albaranes-venta/{albaran.Id}/anular", new { Motivo = "Devuelto" })).EnsureSuccessStatusCode();
        (await VerAsync(c, p.Id)).Situacion.Should().Be("Enviado");
    }

    [Fact]
    public async Task Lo_que_falta_se_da_por_cerrado_y_se_vuelve_a_abrir()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var p = await OfertaAsync(c, cliente);
        await ProblemaAsync(await c.PostAsJsonAsync($"/presupuestos/{p.Id}/cerrar", new { }), HttpStatusCode.Conflict, "presupuesto.nada_pedido");
        await LeerAsync<PedidoDto>(await PedirAsync(c, cliente, De(p, 0, 6m)));

        // Lo que queda también se puede entregar sin pedido, pero no lo que ya está en uno.
        var entrega = await c.PostAsJsonAsync("/albaranes-venta", new { ClienteId = cliente, Lineas = new[] { De(p, 0, 5m) } });
        (await ProblemaAsync(entrega, HttpStatusCode.BadRequest, "presupuesto.entrega_excede")).Should().Contain("quedan 4 por entregar");
        (await c.PostAsJsonAsync("/albaranes-venta", new { ClienteId = cliente, Lineas = new[] { De(p, 0, 1m) } })).StatusCode.Should().Be(HttpStatusCode.Created);

        var mesas = await LeerAsync<OfertaDto>(await c.PostAsJsonAsync($"/presupuestos/{p.Id}/cerrar", new { Lineas = new[] { p.Lineas[1].Id }, Motivo = "Ya tiene mesas" }));
        mesas.Lineas.Select(l => (l.CantidadPedida, l.CantidadServida, l.CantidadCerrada, l.MotivoCerrada, l.Pendiente)).Should().Equal((6m, 1m, 0m, null, 3m), (0m, 0m, 5m, "Ya tiene mesas", 0m));
        (await RecuperablesAsync(c, cliente)).Single().Lineas.Select(l => l.Descripcion).Should().Equal("Armario");
        async Task<int> EnParteAsync() => (await c.GetFromJsonAsync<ListaDto>("/presupuestos/lista?situacion=AceptadosEnParte"))!.Presupuestos.Count;
        (await EnParteAsync()).Should().Be(1);
        (await LeerAsync<OfertaDto>(await c.PostAsJsonAsync($"/presupuestos/{p.Id}/cerrar", new { }))).Should().Match<OfertaDto>(x => x.Situacion == "EnPedido" && !x.ConPendiente);
        await ProblemaAsync(await c.PostAsJsonAsync($"/presupuestos/{p.Id}/cerrar", new { }), HttpStatusCode.Conflict, "presupuesto.nada_pendiente");
        (await EnParteAsync()).Should().Be(0);

        (await LeerAsync<OfertaDto>(await c.PostAsJsonAsync($"/presupuestos/{p.Id}/reabrir", new { }))).Lineas.Select(l => l.Pendiente).Should().Equal(3m, 5m);
    }

    [Fact]
    public async Task Sin_presupuesto_el_pedido_lleva_lo_de_la_ficha_y_lo_que_se_quita_queda_quitado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var comercial = await CrearAsync(c, "/comerciales", new { Nombre = "Marta Gil" });
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Frutas del Turia SL", NifFiscal = Ayudas.GenerarNif(), ComercialId = comercial, Incoterm = "FCA", ObservacionesDocumentos = "Entregar por la mañana" });

        var suyo = await PedidoAsync(c, (await LeerAsync<PedidoDto>(await PedirAsync(c, cliente, Linea("Silla", 1m, 10m)))).Id);
        (suyo.ComercialId, suyo.Incoterm, suyo.Observaciones, suyo.Presupuestos.Count).Should().Be((comercial, "FCA", "Entregar por la mañana", 0));
        var sin = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = new[] { Linea("Silla", 1m, 10m) }, ComercialId = Guid.Empty, Incoterm = "", Observaciones = "" }));
        (sin.ComercialId, sin.Incoterm, sin.Observaciones).Should().Be((null, null, null));

        // También de un presupuesto: lo que se quita al pedir no vuelve a aparecer.
        var p = await OfertaAsync(c, cliente);
        var quitado = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = new[] { De(p, 0, 1m) }, Referencia = "", Incoterm = "", SolicitadoPor = "", Cargos = Array.Empty<object>() }));
        (quitado.Referencia, quitado.Incoterm, quitado.SolicitadoPor, quitado.DireccionEnvio, quitado.Cargos.Count).Should().Be((null, null, null, "Muelle 4, Valencia", 0));
        (await RecuperablesAsync(c, cliente)).Single().Cargos.Select(x => x.Concepto).Should().Equal(["Montaje", "Gestión"], "el montaje no se ha cobrado con ese pedido");
    }

    [Fact]
    public async Task Dos_pedidos_a_la_vez_no_se_llevan_lo_mismo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var p = await OfertaAsync(c, cliente);
        var respuestas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => c.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = p.Id })));
        respuestas.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
        respuestas.Where(r => r.StatusCode != HttpStatusCode.Created).Should().OnlyContain(r => r.StatusCode == HttpStatusCode.Conflict);
        (await VerAsync(c, p.Id)).Lineas.Select(l => l.CantidadPedida).Should().Equal(10m, 5m);
    }
}
