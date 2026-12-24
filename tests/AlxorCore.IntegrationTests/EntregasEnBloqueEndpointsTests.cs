using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Entregar varios pedidos a la vez: el reparto de lo que hay en el almacén, los albaranes que se hacen y la fecha de entrega del pedido.</summary>
public sealed class EntregasEnBloqueEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public EntregasEnBloqueEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record PedidoAEntregarDto(Guid Id, string NumeroCompleto, DateOnly Fecha, DateOnly? FechaEntrega, bool Entera, string? Referencia);
    private sealed record LineaDto(Guid PedidoId, Guid LineaPedidoId, string Descripcion, string? Unidad, decimal Pendiente, decimal? Hay, decimal Cantidad, decimal Base);
    private sealed record EntregaDto(string Clave, Guid ClienteId, string ClienteNombre, string? Destino, string? Almacen, string? Transportista, List<PedidoAEntregarDto> Pedidos, List<LineaDto> Lineas,
        decimal Base, decimal? Kilos, bool SinPeso, List<string> Avisos, JsonElement Peticion);
    private sealed record FueraDto(Guid Id, string NumeroCompleto, string ClienteNombre, string Motivo, bool Elegido);
    private sealed record PropuestaDto(DateOnly Fecha, List<EntregaDto> Entregas, List<FueraDto> Fuera, int MasTarde, int SinPreparar);
    private sealed record HechoDto(Guid? AlbaranId, string? NumeroCompleto, decimal? Base, string? Error, string? CodigoError);
    private sealed record LineaAlbaranDto(string Descripcion, decimal Cantidad);
    private sealed record VinculoDto(Guid Id, string Numero);
    private sealed record AlbaranDto(Guid Id, string NumeroCompleto, DateOnly Fecha, string? Referencia, string? AlmacenNombre, string? Observaciones, List<LineaAlbaranDto> Lineas, List<VinculoDto> Pedidos);
    private sealed record LineaPedidoDto(Guid Id, decimal Cantidad, decimal CantidadServida);
    private sealed record PedidoDto(Guid Id, string NumeroCompleto, string Estado, DateOnly Fecha, DateOnly? FechaEntrega, List<LineaPedidoDto> Lineas);
    private sealed record EnAlmacenDto(Guid AlmacenId, decimal Fisico);
    private sealed record DisponibilidadDto(decimal FisicoTotal, decimal ReservadoTotal, List<EnAlmacenDto> PorAlmacen);
    private sealed record ClienteFichaDto(Guid Id, Guid? SujetoId);
    private sealed record InvitadoDto(string EnlaceContrasena);
    private sealed record TokenDto(string Token);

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

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static Task<Guid> ClienteAsync(HttpClient c, string nombre = "Frutas del Turia SL", Guid? zona = null, Guid? comercial = null, string? tipo = null, string albaranes = "Indiferente") =>
        CrearAsync(c, "/clientes", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), ZonaRepartoId = zona, ComercialId = comercial, Tipo = tipo, AgrupacionAlbaran = albaranes });

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre, decimal? peso = null, string tipo = "Bien", bool controlar = true) => CrearAsync(c, "/productos", new
    {
        Nombre = nombre, PrecioUnitario = 2m, CodigoIva = "IVA4", Tipo = tipo, ControlarStock = controlar, PesoBruto = peso,
    });

    private static Task<Guid> AlmacenAsync(HttpClient c, string nombre) => CrearAsync(c, "/inventario/almacenes", new { Codigo = nombre[..3].ToUpperInvariant(), Nombre = nombre });

    private static async Task EntraAsync(HttpClient c, Guid articulo, Guid almacen, decimal cantidad) =>
        await LeerAsync<object>(await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = articulo, AlmacenId = almacen, Cantidad = cantidad }));

    private static async Task<PedidoDto> PedidoAsync(HttpClient c, Guid cliente, (Guid? Articulo, decimal Cantidad)[] lineas, object? cabecera = null)
    {
        var cuerpo = new Dictionary<string, object?>
        {
            ["clienteId"] = cliente,
            ["lineas"] = lineas.Select(l => new { ProductoId = l.Articulo, Descripcion = l.Articulo is null ? "Paletizado especial" : null, l.Cantidad, PrecioUnitario = 2m, PorcentajeDescuento = 0m, CodigoIva = "IVA4" }),
        };
        foreach (var p in cabecera?.GetType().GetProperties() ?? [])
        {
            cuerpo[p.Name] = p.GetValue(cabecera);
        }

        var pedido = await CrearAsync(c, "/pedidos-venta", cuerpo);
        return await LeerAsync<PedidoDto>(await c.PostAsync($"/pedidos-venta/{pedido}/confirmar", null));
    }

    private static async Task<PropuestaDto> PrepararAsync(HttpClient c, object? datos = null) => await LeerAsync<PropuestaDto>(await c.PostAsJsonAsync("/albaranes-venta/entregas/propuesta", datos ?? new { }));

    private static async Task<List<HechoDto>> HacerAsync(HttpClient c, IEnumerable<EntregaDto> entregas) =>
        await LeerAsync<List<HechoDto>>(await c.PostAsJsonAsync("/albaranes-venta/entregas", entregas.Select(e => e.Peticion)));

    private static async Task<AlbaranDto> AlbaranAsync(HttpClient c, HechoDto h)
    {
        h.Error.Should().BeNull();
        return (await c.GetFromJsonAsync<AlbaranDto>($"/albaranes-venta/{h.AlbaranId}"))!;
    }

    private static async Task<DisponibilidadDto> HayAsync(HttpClient c, Guid articulo) => (await c.GetFromJsonAsync<DisponibilidadDto>($"/inventario/disponibilidad/{articulo}"))!;

    private static DateOnly Hace(int dias) => Ayudas.Hoy.AddDays(-dias);

    [Fact]
    public async Task Cada_cliente_recibe_sus_albaranes_como_los_ha_pedido()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        foreach (var (nombre, quiere) in new[] { ("A quien le da igual", "Indiferente"), ("Juntos SL", "Juntos"), ("Uno por pedido SL", "UnoPorPedido") })
        {
            var cliente = await ClienteAsync(c, nombre, albaranes: quiere);
            await PedidoAsync(c, cliente, [(null, 1m)], new { Referencia = "PO-1" });
            await PedidoAsync(c, cliente, [(null, 2m)], new { Referencia = "PO-2" });
        }

        async Task<Dictionary<string, int>> AlbaranesAsync(bool juntar) =>
            (await PrepararAsync(c, new { Juntar = juntar })).Entregas.GroupBy(e => e.ClienteNombre).ToDictionary(g => g.Key, g => g.Count());
        (await AlbaranesAsync(false)).Should().BeEquivalentTo(new Dictionary<string, int> { ["A quien le da igual"] = 2, ["Juntos SL"] = 1, ["Uno por pedido SL"] = 2 });
        (await AlbaranesAsync(true)).Should().BeEquivalentTo(new Dictionary<string, int> { ["A quien le da igual"] = 1, ["Juntos SL"] = 1, ["Uno por pedido SL"] = 2 });

        var propuesta = await PrepararAsync(c);
        var juntos = propuesta.Entregas.Single(e => e.ClienteNombre == "Juntos SL");
        juntos.Pedidos.Select(p => p.Referencia).Should().Equal("PO-1", "PO-2");
        (await AlbaranAsync(c, (await HacerAsync(c, [juntos])).Single())).Referencia.Should().Be("PO-1, PO-2");
    }

    [Fact]
    public async Task Lo_que_hay_se_reparte_por_orden_de_entrega_y_se_hacen_los_albaranes()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (uno, dos) = (await ClienteAsync(c, "Uno SL"), await ClienteAsync(c, "Dos SL"));
        var naranja = await ArticuloAsync(c, "Naranja", 1.5m);
        var portes = await ArticuloAsync(c, "Porte", tipo: "Servicio", controlar: false);
        var almacen = await AlmacenAsync(c, "Central");
        var acordado = await PedidoAsync(c, uno, [(naranja, 60m), (portes, 1m)], new { Fecha = Hace(9), FechaEntrega = Ayudas.Hoy });
        var viejo = await PedidoAsync(c, dos, [(naranja, 60m)], new { Fecha = Hace(5) });
        await PedidoAsync(c, dos, [(naranja, 5m)], new { Fecha = Hace(9), FechaEntrega = Ayudas.Hoy.AddDays(1) });
        await EntraAsync(c, naranja, almacen, 100m);

        var p = await PrepararAsync(c);
        (p.Fecha, p.MasTarde, p.SinPreparar, p.Fuera.Count).Should().Be((Ayudas.Hoy, 1, 0, 0));
        p.Entregas.Select(e => (e.ClienteNombre, e.Pedidos.Single().NumeroCompleto, e.Pedidos.Single().Entera, e.Almacen, e.Base, e.Kilos, e.SinPeso)).Should().Equal(
            ("Dos SL", viejo.NumeroCompleto, true, "Central", 120m, 90m, false), ("Uno SL", acordado.NumeroCompleto, false, "Central", 82m, 60m, false));
        p.Entregas[1].Pedidos[0].FechaEntrega.Should().Be(Ayudas.Hoy);
        p.Entregas[1].Lineas.Select(l => (l.Descripcion, l.Pendiente, l.Hay, l.Cantidad, l.Base)).Should().Equal(("Naranja", 60m, 40m, 40m, 80m), ("Porte", 1m, null, 1m, 2m));

        var conMenos = await PrepararAsync(c, new { Cantidades = new[] { new { LineaPedidoId = viejo.Lineas[0].Id, Cantidad = 45m } } });
        conMenos.Entregas.Select(e => (e.Lineas[0].Hay, e.Lineas[0].Cantidad)).Should().Equal((60m, 45m), (55m, 55m));
        (await PrepararAsync(c, new { Cantidades = new[] { new { LineaPedidoId = viejo.Lineas[0].Id, Cantidad = 0m } } })).Fuera
            .Should().ContainSingle(f => f.Id == viejo.Id && f.Elegido && f.Motivo == "Todas las cantidades están a cero.");

        var hechos = await HacerAsync(c, p.Entregas);
        hechos.Select(h => h.Base).Should().Equal(120m, 82m);
        string.CompareOrdinal(hechos[0].NumeroCompleto, hechos[1].NumeroCompleto).Should().BeNegative("se numeran en el orden en que se piden");
        var segundo = await AlbaranAsync(c, hechos[1]);
        segundo.Lineas.Select(l => l.Cantidad).Should().Equal(40m, 1m);
        (segundo.Fecha, segundo.AlmacenNombre, segundo.Pedidos.Single().Numero).Should().Be((Ayudas.Hoy, "Central", acordado.NumeroCompleto));
        (await HayAsync(c, naranja)).FisicoTotal.Should().Be(0m);

        var despues = await PrepararAsync(c, new { Hasta = Ayudas.Hoy.AddDays(1) });
        despues.Entregas.Should().BeEmpty();
        despues.MasTarde.Should().Be(0);
        despues.Fuera.Select(f => (f.NumeroCompleto, f.Motivo, f.Elegido)).Should().HaveCount(2).And.Contain((acordado.NumeroCompleto, "Sin stock de «Naranja».", false));
    }

    [Fact]
    public async Task Se_puede_entregar_solo_lo_completo_o_todo_aunque_no_lo_haya()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja");
        var almacen = await AlmacenAsync(c, "Central");
        var grande = await PedidoAsync(c, cliente, [(naranja, 110m)], new { Fecha = Hace(3) });
        var pequeno = await PedidoAsync(c, cliente, [(naranja, 50m)], new { Fecha = Hace(1) });
        await EntraAsync(c, naranja, almacen, 100m);

        var completos = await PrepararAsync(c, new { Entregar = "SoloCompletos" });
        completos.Entregas.Should().ContainSingle(e => e.Pedidos.Single().Id == pequeno.Id && e.Pedidos.Single().Entera);
        completos.Fuera.Should().ContainSingle(f => f.Id == grande.Id && f.Motivo == "Faltan 10 de «Naranja».");

        var todo = await PrepararAsync(c, new { Entregar = "Todo" });
        todo.Entregas.Select(e => (e.Pedidos.Single().Id, e.Lineas.Single().Cantidad, e.Lineas.Single().Hay)).Should().Equal((grande.Id, 110m, 100m), (pequeno.Id, 50m, 0m));
        todo.Entregas.SelectMany(e => e.Avisos).Should().Equal("De «Naranja» faltan 10: el almacén quedará en negativo.", "De «Naranja» faltan 50: el almacén quedará en negativo.");
        (await HacerAsync(c, todo.Entregas)).Should().OnlyContain(h => h.Error == null);
        (await HayAsync(c, naranja)).FisicoTotal.Should().Be(-60m);
    }

    [Fact]
    public async Task Los_pedidos_de_un_cliente_van_en_un_albaran_si_salen_al_mismo_sitio()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja");
        await EntraAsync(c, naranja, await AlmacenAsync(c, "Central"), 100m);
        var tienda1 = await PedidoAsync(c, cliente, [(naranja, 10m)], new { Fecha = Hace(3), DireccionEnvio = "Calle Mayor 1", Observaciones = "Llamar antes" });
        var tienda2 = await PedidoAsync(c, cliente, [(naranja, 20m)], new { Fecha = Hace(2), DireccionEnvio = "Avenida del Puerto 8" });
        var tienda1Otra = await PedidoAsync(c, cliente, [(naranja, 30m)], new { Fecha = Hace(1), DireccionEnvio = " calle mayor 1", Observaciones = "Dejar en el muelle" });

        (await PrepararAsync(c)).Entregas.Should().HaveCount(3);
        var juntos = await PrepararAsync(c, new { Juntar = true });
        juntos.Entregas.Select(e => string.Join('+', e.Pedidos.Select(p => p.NumeroCompleto))).Should().Equal($"{tienda1.NumeroCompleto}+{tienda1Otra.NumeroCompleto}", tienda2.NumeroCompleto);

        var hechos = await HacerAsync(c, juntos.Entregas);
        var a = await AlbaranAsync(c, hechos[0]);
        a.Lineas.Select(l => l.Cantidad).Should().Equal(10m, 30m);
        a.Observaciones.Should().Be("Llamar antes\nDejar en el muelle");
        a.Pedidos.Select(p => p.Numero).Should().BeEquivalentTo(tienda1.NumeroCompleto, tienda1Otra.NumeroCompleto);
    }

    [Fact]
    public async Task Lo_reservado_se_respeta_y_un_pedido_dejado_fuera_conserva_lo_suyo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja");
        await EntraAsync(c, naranja, await AlmacenAsync(c, "Central"), 50m);
        var conReserva = await PedidoAsync(c, cliente, [(naranja, 40m)], new { Fecha = Hace(1) });
        var antiguo = await PedidoAsync(c, cliente, [(naranja, 30m)], new { Fecha = Hace(20) });

        (await PrepararAsync(c)).Entregas.Select(e => (e.Pedidos.Single().Id, e.Lineas.Single().Cantidad)).Should().Equal((antiguo.Id, 10m), (conReserva.Id, 40m));
        var sin = await PrepararAsync(c, new { PedidosFuera = new[] { conReserva.Id } });
        sin.Entregas.Should().ContainSingle(e => e.Pedidos.Single().Id == antiguo.Id && e.Lineas.Single().Cantidad == 10m);
        sin.Fuera.Should().ContainSingle(f => f.Id == conReserva.Id && f.Elegido && f.Motivo == "Excluido manualmente.");

        (await HacerAsync(c, sin.Entregas)).Should().OnlyContain(h => h.Error == null);
        (await HayAsync(c, naranja)).Should().Match<DisponibilidadDto>(d => d.FisicoTotal == 40m && d.ReservadoTotal == 40m);
    }

    [Fact]
    public async Task Si_mientras_se_revisa_se_va_la_mercancia_ese_albaran_no_se_hace_y_los_demas_si()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var (naranja, limon) = (await ArticuloAsync(c, "Naranja"), await ArticuloAsync(c, "Limón"));
        var almacen = await AlmacenAsync(c, "Central");
        var deNaranja = await PedidoAsync(c, cliente, [(naranja, 10m)], new { Fecha = Hace(2) });
        var deLimon = await PedidoAsync(c, cliente, [(limon, 10m)], new { Fecha = Hace(1) });
        await EntraAsync(c, naranja, almacen, 10m);
        await EntraAsync(c, limon, almacen, 10m);
        var p = await PrepararAsync(c);
        await LeerAsync<IdDto>(await c.PostAsJsonAsync("/albaranes-venta", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = naranja, Cantidad = 7m } } }));

        var hechos = await HacerAsync(c, p.Entregas);
        hechos[0].Should().Match<HechoDto>(h => h.AlbaranId == null && h.CodigoError == "albaranventa.no_hay_bastante" && h.Error == "«Naranja»: hay 3 disponibles para esta entrega y se indican 10.");
        hechos[1].Error.Should().BeNull();
        (await c.GetFromJsonAsync<PedidoDto>($"/pedidos-venta/{deNaranja.Id}"))!.Lineas[0].CantidadServida.Should().Be(0m);
        (await c.GetFromJsonAsync<PedidoDto>($"/pedidos-venta/{deLimon.Id}"))!.Lineas[0].CantidadServida.Should().Be(10m);
        (await HayAsync(c, naranja)).FisicoTotal.Should().Be(3m);
    }

    [Fact]
    public async Task Pedir_dos_veces_a_la_vez_los_mismos_albaranes_no_entrega_dos_veces()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var naranja = await ArticuloAsync(c, "Naranja");
        for (var i = 0; i < 4; i++)
        {
            await PedidoAsync(c, await ClienteAsync(c, $"Cliente {i}"), [(naranja, 10m)]);
        }

        await EntraAsync(c, naranja, await AlmacenAsync(c, "Central"), 200m);
        var p = await PrepararAsync(c);
        var veces = await Task.WhenAll(HacerAsync(c, p.Entregas), HacerAsync(c, p.Entregas), HacerAsync(c, p.Entregas));

        var todos = veces.SelectMany(v => v).ToList();
        todos.Count(h => h.Error is null).Should().Be(4);
        todos.Where(h => h.NumeroCompleto is not null).Select(h => h.NumeroCompleto).Should().OnlyHaveUniqueItems();
        (await HayAsync(c, naranja)).FisicoTotal.Should().Be(160m);
    }

    [Fact]
    public async Task Lo_que_ningun_almacen_tiene_entero_se_junta_de_varios()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja");
        var (central, norte) = (await AlmacenAsync(c, "Central"), await AlmacenAsync(c, "Norte"));
        var pedido = await PedidoAsync(c, cliente, [(naranja, 50m)]);
        await EntraAsync(c, naranja, central, 30m);
        await EntraAsync(c, naranja, norte, 40m);

        var p = await PrepararAsync(c);
        p.Entregas.Single().Should().Match<EntregaDto>(e => e.Lineas.Single().Cantidad == 50m && e.Pedidos.Single().Entera && e.Almacen!.Contains(" y ", StringComparison.Ordinal));
        (await AlbaranAsync(c, (await HacerAsync(c, p.Entregas)).Single())).AlmacenNombre.Should().BeNull("sale de dos");
        var hay = await HayAsync(c, naranja);
        hay.FisicoTotal.Should().Be(20m);
        hay.PorAlmacen.Should().OnlyContain(a => a.Fisico >= 0m);
        (await c.GetFromJsonAsync<PedidoDto>($"/pedidos-venta/{pedido.Id}"))!.Lineas[0].CantidadServida.Should().Be(50m);
    }

    [Fact]
    public async Task Un_albaran_no_deja_en_negativo_el_almacen_reservado_si_en_otro_hay()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja");
        var (central, norte) = (await AlmacenAsync(c, "Central"), await AlmacenAsync(c, "Norte"));
        await EntraAsync(c, naranja, central, 30m);
        var pedido = await PedidoAsync(c, cliente, [(naranja, 50m)]);
        await EntraAsync(c, naranja, norte, 40m);

        await LeerAsync<object>(await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 50m } } }));
        (await HayAsync(c, naranja)).PorAlmacen.Where(a => a.Fisico != 0m).Should().ContainSingle(a => a.AlmacenId == norte && a.Fisico == 20m);
    }

    [Fact]
    public async Task Se_puede_elegir_por_almacen_zona_comercial_transportista_tipo_y_cliente()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var zona = await CrearAsync(c, "/zonas-reparto", new { Codigo = "N", Nombre = "Norte" });
        var comercial = await CrearAsync(c, "/comerciales", new { Nombre = "Ana Vega", ComisionPorcentaje = 3m });
        var transportista = await CrearAsync(c, "/transportistas", new { Nombre = "Transportes Sur SA" });
        await LeerAsync<object>(await c.PostAsJsonAsync("/tipos-tercero", new { Ambito = "Cliente", Nombre = "Mayorista" }));
        var (uno, dos) = (await ClienteAsync(c, "Uno SL", zona, comercial, "Mayorista"), await ClienteAsync(c, "Dos SL"));
        var naranja = await ArticuloAsync(c, "Naranja");
        var (central, norte) = (await AlmacenAsync(c, "Central"), await AlmacenAsync(c, "Norte"));
        await EntraAsync(c, naranja, central, 100m);
        await EntraAsync(c, naranja, norte, 5m);
        var deUno = await PedidoAsync(c, uno, [(naranja, 10m)], new { TransportistaId = transportista, AlmacenId = central });
        var deDos = await PedidoAsync(c, dos, [(naranja, 10m)]);

        async Task<IEnumerable<Guid>> SalenAsync(object filtro) => (await PrepararAsync(c, filtro)).Entregas.SelectMany(e => e.Pedidos).Select(p => p.Id);
        (await SalenAsync(new { })).Should().BeEquivalentTo([deUno.Id, deDos.Id]);
        foreach (var filtro in new object[] { new { ZonaId = zona }, new { ComercialId = comercial }, new { TransportistaId = transportista }, new { TipoCliente = "mayorista" }, new { ClienteId = uno } })
        {
            (await SalenAsync(filtro)).Should().Equal([deUno.Id], "{0}", JsonSerializer.Serialize(filtro));
        }

        var delNorte = await PrepararAsync(c, new { AlmacenId = norte });
        delNorte.Entregas.Should().ContainSingle(e => e.Pedidos.Single().Id == deDos.Id && e.Lineas.Single().Cantidad == 5m && e.Almacen == "Norte", "el otro sale del central");
        (await c.PostAsJsonAsync("/albaranes-venta/entregas/propuesta", new { AlmacenId = Guid.NewGuid() })).IsSuccessStatusCode.Should().BeFalse();
    }

    [Fact]
    public async Task De_un_cliente_bloqueado_no_sale_nada_y_un_aviso_se_ve_antes()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (bloqueado, avisado) = (await ClienteAsync(c, "Moroso SL"), await ClienteAsync(c, "Avisado SL"));
        var naranja = await ArticuloAsync(c, "Naranja");
        await PedidoAsync(c, bloqueado, [(naranja, 10m)], new { Fecha = Hace(5) });
        await PedidoAsync(c, avisado, [(naranja, 10m)]);
        await EntraAsync(c, naranja, await AlmacenAsync(c, "Central"), 15m);
        foreach (var (cliente, nivel, motivo) in new[] { (bloqueado, "Bloqueo", "Impagados"), (avisado, "Aviso", "Cobrar al entregar") })
        {
            var sujeto = (await c.GetFromJsonAsync<ClienteFichaDto>($"/clientes/{cliente}"))!.SujetoId;
            await LeerAsync<object>(await c.PostAsJsonAsync($"/sujetos/{sujeto}/bloqueos", new { Proceso = "AlbaranesVenta", Motivo = motivo, Nivel = nivel }));
        }

        var p = await PrepararAsync(c);
        p.Fuera.Should().ContainSingle(f => f.ClienteNombre == "Moroso SL" && f.Motivo.Contains("Impagados") && !f.Elegido);
        p.Entregas.Should().ContainSingle(e => e.ClienteNombre == "Avisado SL" && e.Lineas.Single().Cantidad == 10m && e.Avisos.Single().Contains("Cobrar al entregar"));
        (await HacerAsync(c, p.Entregas)).Single().Error.Should().BeNull();
    }

    [Fact]
    public async Task De_un_kit_salen_unidades_enteras_y_pesa_lo_que_sus_componentes()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (aceite, vino) = (await ArticuloAsync(c, "Aceite", 1m), await ArticuloAsync(c, "Vino", 1.5m));
        var cesta = await ArticuloAsync(c, "Cesta", controlar: false);
        await LeerAsync<object>(await c.PutAsJsonAsync($"/productos/{cesta}/composicion", new { Tipo = "Kit", Componentes = new[] { new { ComponenteId = aceite, Cantidad = 2m }, new { ComponenteId = vino, Cantidad = 1m } } }));
        var almacen = await AlmacenAsync(c, "Central");
        await PedidoAsync(c, await ClienteAsync(c), [(cesta, 10m)]);
        await EntraAsync(c, aceite, almacen, 9m);
        await EntraAsync(c, vino, almacen, 20m);

        var p = await PrepararAsync(c);
        p.Entregas.Single().Lineas.Single().Should().Match<LineaDto>(l => l.Pendiente == 10m && l.Hay == 4m && l.Cantidad == 4m);
        p.Entregas.Single().Should().Match<EntregaDto>(e => e.Kilos == 14m && !e.SinPeso);
        (await HacerAsync(c, p.Entregas)).Single().Error.Should().BeNull();
        ((await HayAsync(c, aceite)).FisicoTotal, (await HayAsync(c, vino)).FisicoTotal).Should().Be((1m, 16m));
    }

    [Fact]
    public async Task La_fecha_de_entrega_se_pone_al_hacer_el_pedido_se_cambia_y_se_imprime()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja");
        var lineas = new[] { new { ProductoId = naranja, Cantidad = 10m, PrecioUnitario = 2m, PorcentajeDescuento = 0m, CodigoIva = "IVA4" } };
        await ProblemaAsync(await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = lineas, FechaEntrega = Hace(1) }), HttpStatusCode.BadRequest, "pedidoventa.fecha_entrega");

        var pedido = await PedidoAsync(c, cliente, [(naranja, 10m)], new { FechaEntrega = Ayudas.Hoy.AddDays(3) });
        pedido.FechaEntrega.Should().Be(Ayudas.Hoy.AddDays(3));
        (await LeerAsync<PedidoDto>(await c.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}/fecha-entrega", new { Fecha = Ayudas.Hoy.AddDays(4) }))).FechaEntrega.Should().Be(Ayudas.Hoy.AddDays(4));
        (await c.GetFromJsonAsync<List<PedidoDto>>("/pedidos-venta"))!.Single().FechaEntrega.Should().Be(Ayudas.Hoy.AddDays(4));
        using (var pdf = PdfDocument.Open(await c.GetByteArrayAsync($"/pedidos-venta/{pedido.Id}/pdf")))
        {
            string.Join(' ', pdf.GetPages().Select(p => p.Text)).Should().Contain($"Entrega{Ayudas.Hoy.AddDays(4):dd/MM/yyyy}");
        }

        await ProblemaAsync(await c.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}/fecha-entrega", new { Fecha = Hace(1) }), HttpStatusCode.BadRequest, "pedidoventa.fecha_entrega");
        (await LeerAsync<PedidoDto>(await c.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}/fecha-entrega", new { Fecha = (DateOnly?)null }))).FechaEntrega.Should().BeNull();
        await LeerAsync<object>(await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 10m } } }));
        await ProblemaAsync(await c.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}/fecha-entrega", new { Fecha = Ayudas.Hoy.AddDays(9) }), HttpStatusCode.Conflict, "pedidoventa.nada_por_entregar");

        var presupuesto = await CrearAsync(c, "/presupuestos", new { ClienteId = cliente, Lineas = lineas });
        (await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = presupuesto, FechaEntrega = Ayudas.Hoy.AddDays(2) }))).FechaEntrega.Should().Be(Ayudas.Hoy.AddDays(2));
    }

    [Fact]
    public async Task Los_albaranes_hechos_se_imprimen_en_un_solo_pdf()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var naranja = await ArticuloAsync(c, "Naranja");
        await EntraAsync(c, naranja, await AlmacenAsync(c, "Central"), 100m);
        for (var i = 1; i <= 3; i++)
        {
            await PedidoAsync(c, await ClienteAsync(c, $"Cliente {i}"), [(naranja, i)]);
        }

        var hechos = await HacerAsync(c, (await PrepararAsync(c)).Entregas);
        var r = await c.PostAsJsonAsync("/albaranes-venta/impresion", new { Ids = new[] { hechos[2].AlbaranId, hechos[0].AlbaranId }, Valorado = true });
        r.StatusCode.Should().Be(HttpStatusCode.OK, "{0}", await r.Content.ReadAsStringAsync());
        using var pdf = PdfDocument.Open(await r.Content.ReadAsByteArrayAsync());
        pdf.GetPages().Select(p => p.Text).Should().SatisfyRespectively(
            p => p.Should().Contain(hechos[2].NumeroCompleto).And.Contain("Cliente 3").And.Contain("Total"),
            p => p.Should().Contain(hechos[0].NumeroCompleto).And.Contain("Cliente 1"));
        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta/impresion", new { Ids = Array.Empty<Guid>() }), HttpStatusCode.BadRequest, "albaranventa.cuantos_imprimir");
        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta/impresion", new { Ids = new[] { Guid.NewGuid() } }), HttpStatusCode.NotFound, "albaranventa.no_encontrado");
        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta/entregas", Array.Empty<object>()), HttpStatusCode.BadRequest, "entregas.cuantas");
    }

    [Fact]
    public async Task Quien_solo_consulta_no_entrega_en_bloque_y_cada_empresa_ve_lo_suyo()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var naranja = await ArticuloAsync(c, "Naranja");
        await EntraAsync(c, naranja, await AlmacenAsync(c, "Central"), 100m);
        await PedidoAsync(c, await ClienteAsync(c), [(naranja, 10m)]);
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await PrepararAsync(otra)).Entregas.Should().BeEmpty();
        (await HacerAsync(otra, (await PrepararAsync(c)).Entregas)).Should().OnlyContain(h => h.AlbaranId == null);
        (await HayAsync(c, naranja)).FisicoTotal.Should().Be(100m);

        var email = Ayudas.EmailUnico();
        var invitado = await LeerAsync<InvitadoDto>(await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Consulta", Rol = "solo_lectura" }));
        var consulta = _fabrica.CreateClient();
        (await consulta.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.EnlaceContrasena, NuevaContrasena = "contrasena123" })).IsSuccessStatusCode.Should().BeTrue();
        consulta.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<TokenDto>(await consulta.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }))).Token);
        consulta.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<TokenDto>(await consulta.PostAsync($"/empresas/{empresa}/seleccionar", null))).Token);
        (await consulta.PostAsJsonAsync("/albaranes-venta/entregas/propuesta", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await consulta.PostAsJsonAsync("/albaranes-venta/entregas", Array.Empty<object>())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
