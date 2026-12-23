using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>El albarán que se escribe directamente o que recupera líneas de varios pedidos y presupuestos, y lo que se corrige después en él.</summary>
public sealed class AlbaranDirectoEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AlbaranDirectoEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record VinculoDto(Guid Id, string Numero, string Estado);
    private sealed record LoteDto(string Lote, decimal Cantidad);
    private sealed record LineaDto(Guid Id, Guid? ProductoId, string Descripcion, decimal Cantidad, decimal? PrecioUnitario, decimal PorcentajeDescuento, string CodigoIva, decimal Base,
        decimal? CosteUnitario, Guid? PedidoId, Guid? LineaPedidoId, Guid? PresupuestoId, string? Lote, List<LoteDto> Lotes);
    private sealed record AlbaranDto(Guid Id, Guid? PedidoId, string NumeroCompleto, DateOnly Fecha, string Estado, Guid? AlmacenId, string? AlmacenNombre, Guid? ComercialId, string? ComercialNombre,
        Guid? TransportistaId, string? TransportistaNombre, string? Incoterm, string Portes, string? DireccionEnvio, string? Observaciones, decimal Base, List<LineaDto> Lineas,
        List<VinculoDto> Pedidos, List<VinculoDto> Presupuestos, string? AvisoRiesgo);
    private sealed record LineaDocumentoDto(Guid Id, string Descripcion, decimal Cantidad, decimal CantidadServida);
    private sealed record PedidoDto(Guid Id, string NumeroCompleto, string Estado, List<LineaDocumentoDto> Lineas);
    private sealed record PresupuestoDto(Guid Id, string NumeroCompleto, string Estado, List<LineaDocumentoDto> Lineas);
    private sealed record PresupuestoResumenDto(Guid Id, string Estado, string Situacion, bool FaltaAlgo);
    private sealed record FacturaDto(Guid Id, decimal BaseImponible);
    private sealed record HuecoDto(string? Lote, decimal Cantidad, decimal Apartado);
    private sealed record EnAlmacenDto(Guid AlmacenId, decimal Fisico, List<HuecoDto> Huecos);
    private sealed record DisponibilidadDto(decimal FisicoTotal, decimal ReservadoTotal, List<EnAlmacenDto> PorAlmacen);
    private sealed record LineaRecuperableDto(Guid Id, string Descripcion, decimal PendienteServir, decimal PrecioUnitario, decimal PorcentajeDescuento);
    private sealed record RecuperableDto(Guid Id, string Tipo, string NumeroCompleto, Guid? AlmacenId, List<LineaRecuperableDto> Lineas);
    private sealed record PropuestaDto(string? ComercialNombre, string? TransportistaNombre, string? Incoterm, string Portes, string? Observaciones);
    private sealed record EmpezarDto(PropuestaDto Propuesta, List<RecuperableDto> Documentos);
    private sealed record CartaDto(Guid Id);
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

    private static Task<Guid> ClienteAsync(HttpClient c, string nombre = "Frutas del Turia SL") => CrearAsync(c, "/clientes", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif() });

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre, decimal stock = 0m, decimal precio = 2m) => CrearAsync(c, "/productos", new
    {
        Nombre = nombre, PrecioUnitario = precio, PrecioCompra = 1.2m, CodigoIva = "IVA4", Tipo = "Bien", ControlarStock = true, StockInicial = stock,
    });

    private static Task<Guid> AlmacenAsync(HttpClient c, string codigo) => CrearAsync(c, "/inventario/almacenes", new { Codigo = codigo, Nombre = $"Almacén {codigo}" });

    private static async Task EntraAsync(HttpClient c, Guid articulo, Guid almacen, decimal cantidad, string? lote = null, int caducaEn = 60) =>
        await LeerAsync<object>(await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = articulo, AlmacenId = almacen, Cantidad = cantidad, Lote = lote, Caducidad = lote is null ? (DateOnly?)null : Ayudas.Hoy.AddDays(caducaEn) }));

    private static object DePedido(Guid articulo, decimal cantidad, decimal precio, decimal descuento = 0m) =>
        new { ProductoId = articulo, Cantidad = cantidad, PrecioUnitario = precio, PorcentajeDescuento = descuento, CodigoIva = "IVA4" };

    private static async Task<PedidoDto> PedidoAsync(HttpClient c, Guid cliente, object[] lineas, object? cabecera = null)
    {
        var cuerpo = new Dictionary<string, object?> { ["clienteId"] = cliente, ["lineas"] = lineas };
        foreach (var p in cabecera?.GetType().GetProperties() ?? [])
        {
            cuerpo[p.Name] = p.GetValue(cabecera);
        }

        var pedido = await CrearAsync(c, "/pedidos-venta", cuerpo);
        return await LeerAsync<PedidoDto>(await c.PostAsync($"/pedidos-venta/{pedido}/confirmar", null));
    }

    private static Task<HttpResponseMessage> AlbaranAsync(HttpClient c, Guid cliente, object[] lineas, object? cabecera = null)
    {
        var cuerpo = new Dictionary<string, object?> { ["clienteId"] = cliente, ["lineas"] = lineas };
        foreach (var p in cabecera?.GetType().GetProperties() ?? [])
        {
            cuerpo[p.Name] = p.GetValue(cabecera);
        }

        return c.PostAsJsonAsync("/albaranes-venta", cuerpo);
    }

    private static object Recuperar(PedidoDto p, int linea, decimal cantidad, string? lote = null) =>
        new { PedidoId = p.Id, LineaPedidoId = p.Lineas[linea].Id, Cantidad = cantidad, Lote = lote };

    /// <summary>Cambia las líneas y deja la cabecera como está.</summary>
    private static Task<HttpResponseMessage> CambiarAsync(HttpClient c, AlbaranDto a, object[] lineas, Guid? almacen = null, DateOnly? fecha = null) =>
        c.PutAsJsonAsync($"/albaranes-venta/{a.Id}", new { a.ComercialId, a.TransportistaId, a.Incoterm, a.Portes, a.DireccionEnvio, a.Observaciones, Lineas = lineas, AlmacenId = almacen, Fecha = fecha });

    private static object Sigue(LineaDto l, decimal? cantidad = null, string? lote = null) => new { l.Id, Cantidad = cantidad ?? l.Cantidad, Lote = lote ?? l.Lote };

    private static async Task<DisponibilidadDto> HayAsync(HttpClient c, Guid articulo) => (await c.GetFromJsonAsync<DisponibilidadDto>($"/inventario/disponibilidad/{articulo}"))!;

    private static async Task<decimal> DelLoteAsync(HttpClient c, Guid articulo, string lote) =>
        (await HayAsync(c, articulo)).PorAlmacen.SelectMany(a => a.Huecos).Where(h => h.Lote == lote).Sum(h => h.Cantidad);

    private static async Task<PedidoDto> PedidoAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<PedidoDto>($"/pedidos-venta/{id}"))!;

    [Fact]
    public async Task Un_albaran_directo_toma_los_precios_del_articulo_y_lo_habitual_del_cliente_y_saca_la_mercancia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var comercial = await CrearAsync(c, "/comerciales", new { Nombre = "Ana Vega", ComisionPorcentaje = 3m });
        var transportista = await CrearAsync(c, "/transportistas", new { Nombre = "Transportes Sur SA" });
        var cliente = await CrearAsync(c, "/clientes", new
        {
            Nombre = "Frutas del Turia SL", NifFiscal = Ayudas.GenerarNif(), ComercialId = comercial, TransportistaHabitualId = transportista, Incoterm = "CPT", ObservacionesDocumentos = "Descargar por el muelle 2",
        });
        var naranja = await ArticuloAsync(c, "Naranja", 20m);
        (await c.GetFromJsonAsync<EmpezarDto>($"/albaranes-venta/nuevo?clienteId={cliente}"))!.Should().BeEquivalentTo(
            new EmpezarDto(new PropuestaDto("Ana Vega", "Transportes Sur SA", "CPT", "NoAplica", "Descargar por el muelle 2"), []));

        var creado = await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 6m }, new { ProductoId = naranja, Cantidad = 1m, PrecioUnitario = 1.5m },
            new { Descripcion = "Palé prestado", Cantidad = 1m, SinPrecio = true }]);
        creado.StatusCode.Should().Be(HttpStatusCode.Created, "{0}", await creado.Content.ReadAsStringAsync());
        var a = await LeerAsync<AlbaranDto>(creado);
        creado.Headers.Location!.ToString().Should().Be($"/albaranes-venta/{a.Id}");

        a.Lineas.Select(l => (l.Descripcion, l.PrecioUnitario, l.CodigoIva, l.CosteUnitario)).Should().Equal(("Naranja", 2m, "IVA4", 1.2m), ("Naranja", 1.5m, "IVA4", 1.2m), ("Palé prestado", null, "IVA21", null));
        a.Should().Match<AlbaranDto>(x => x.PedidoId == null && x.Pedidos.Count == 0 && x.Estado == "PendienteValorar" && x.Base == 13.5m && x.Fecha == Ayudas.Hoy);
        (a.ComercialNombre, a.TransportistaNombre, a.Incoterm, a.Observaciones).Should().Be(("Ana Vega", "Transportes Sur SA", "CPT", "Descargar por el muelle 2"));
        a.AlmacenNombre.Should().NotBeNull("dice de qué almacén ha salido");
        (await HayAsync(c, naranja)).FisicoTotal.Should().Be(13m);

        // Lo que se dice manda sobre lo habitual, también para no poner nada.
        var sinNada = await LeerAsync<AlbaranDto>(await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 1m }],
            new { ComercialId = Guid.Empty, TransportistaId = Guid.Empty, Incoterm = "", Observaciones = "", Portes = "Debidos" }));
        (sinNada.ComercialId, sinNada.TransportistaId, sinNada.Incoterm, sinNada.Observaciones, sinNada.Portes).Should().Be((null, null, null, null, "Debidos"));

        // Se factura como cualquier otro, y sus líneas también se pueden escribir enteras.
        await LeerAsync<AlbaranDto>(await CambiarAsync(c, a, [Sigue(a.Lineas[0]), Sigue(a.Lineas[1]), new { a.Lineas[2].Id, Cantidad = 1m, PrecioUnitario = 5m }]));
        (await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { a.Id, sinNada.Id } }))).BaseImponible.Should().Be(20.5m);
        (await HayAsync(c, naranja)).FisicoTotal.Should().Be(12m, "la factura no vuelve a sacar lo entregado");
    }

    [Fact]
    public async Task Un_albaran_recupera_lineas_de_varios_pedidos_y_de_un_presupuesto_y_anularlo_las_devuelve()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var (naranja, limon) = (await ArticuloAsync(c, "Naranja", 50m), await ArticuloAsync(c, "Limón", 50m, 3m));
        var p1 = await PedidoAsync(c, cliente, [DePedido(naranja, 10m, 1.9m, 5m), DePedido(limon, 4m, 2.8m)], new { DireccionEnvio = "Muelle 4" });
        var p2 = await PedidoAsync(c, cliente, [DePedido(naranja, 6m, 1.7m)], new { DireccionEnvio = "Nave 7", Observaciones = "Llamar antes" });
        var presupuesto = await LeerAsync<PresupuestoDto>(await c.PostAsJsonAsync("/presupuestos", new { ClienteId = cliente, DiasValidez = 30, Lineas = new[] { DePedido(limon, 8m, 2.5m) } }));
        await PedidoAsync(c, await ClienteAsync(c, "Otro SL"), [DePedido(naranja, 1m, 1m)]);

        async Task<List<RecuperableDto>> RecuperableAsync() => (await c.GetFromJsonAsync<EmpezarDto>($"/albaranes-venta/nuevo?clienteId={cliente}"))!.Documentos;
        var recuperable = await RecuperableAsync();
        recuperable.Select(r => (r.Tipo, r.NumeroCompleto)).Should().BeEquivalentTo([("Pedido", p1.NumeroCompleto), ("Pedido", p2.NumeroCompleto), ("Presupuesto", presupuesto.NumeroCompleto)]);
        recuperable[0].Lineas.Select(l => (l.Descripcion, l.PendienteServir, l.PrecioUnitario, l.PorcentajeDescuento)).Should().Equal(("Naranja", 10m, 1.9m, 5m), ("Limón", 4m, 2.8m, 0m));
        recuperable[0].AlmacenId.Should().NotBeNull("es donde lo tiene reservado");

        var a = await LeerAsync<AlbaranDto>(await AlbaranAsync(c, cliente,
        [
            Recuperar(p1, 0, 7m), Recuperar(p2, 0, 6m), new { PresupuestoId = presupuesto.Id, LineaPresupuestoId = presupuesto.Lineas[0].Id, Cantidad = 5m }, new { ProductoId = limon, Cantidad = 1m },
        ]));

        a.Lineas.Select(l => (l.PrecioUnitario, l.PorcentajeDescuento, l.PedidoId, l.PresupuestoId)).Should().Equal(
            (1.9m, 5m, p1.Id, null), (1.7m, 0m, p2.Id, null), (2.5m, 0m, null, presupuesto.Id), (3m, 0m, null, null));
        a.PedidoId.Should().BeNull();
        a.Pedidos.Select(p => p.Numero).Should().Equal(p1.NumeroCompleto, p2.NumeroCompleto);
        a.Presupuestos.Should().Equal(new VinculoDto(presupuesto.Id, presupuesto.NumeroCompleto, "Aceptado"));
        (a.DireccionEnvio, a.Observaciones).Should().Be(("Muelle 4", "Llamar antes"), "de cada pedido, lo primero que se diga");
        var naranjas = await HayAsync(c, naranja);
        (naranjas.FisicoTotal, naranjas.ReservadoTotal).Should().Be((37m, 4m), "salen 13 de lo reservado: quedan 3 de este cliente y 1 del otro");
        (await HayAsync(c, limon)).Should().Match<DisponibilidadDto>(d => d.FisicoTotal == 44m && d.ReservadoTotal == 4m);
        (await PedidoAsync(c, p2.Id)).Estado.Should().Be("Servido");
        (await RecuperableAsync()).SelectMany(r => r.Lineas).Select(l => l.PendienteServir).Should().BeEquivalentTo([3m, 4m, 3m]);
        (await c.GetFromJsonAsync<List<PresupuestoResumenDto>>("/presupuestos"))!.Single().Should().Match<PresupuestoResumenDto>(p => p.Estado == "Aceptado" && p.Situacion == "EntregadoParcial" && p.FaltaAlgo);

        // Lo entregado de un presupuesto no se puede además pedir ni facturar entero: un pedido se lleva solo lo que falta, y una vez.
        Task<HttpResponseMessage> PedirloAsync() => c.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = presupuesto.Id });
        var resto = await LeerAsync<PedidoDto>(await PedirloAsync());
        resto.Lineas.Select(l => l.Cantidad).Should().Equal(3m);
        await ProblemaAsync(await PedirloAsync(), HttpStatusCode.Conflict, "presupuesto.nada_pendiente");
        await LeerAsync<PedidoDto>(await c.PostAsync($"/pedidos-venta/{resto.Id}/cancelar", null));
        await ProblemaAsync(await c.PostAsync($"/presupuestos/{presupuesto.Id}/aceptar", null), HttpStatusCode.Conflict, "presupuesto.no_borrador");

        await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync($"/albaranes-venta/{a.Id}/anular", new { Motivo = "Error" }));
        (await HayAsync(c, naranja)).Should().Match<DisponibilidadDto>(d => d.FisicoTotal == 50m && d.ReservadoTotal == 17m);
        (await HayAsync(c, limon)).FisicoTotal.Should().Be(50m);
        (await RecuperableAsync()).SelectMany(r => r.Lineas).Select(l => l.PendienteServir).Should().BeEquivalentTo([10m, 4m, 6m, 8m]);
        (await c.GetFromJsonAsync<PresupuestoDto>($"/presupuestos/{presupuesto.Id}"))!.Estado.Should().Be("Borrador");
    }

    [Fact]
    public async Task No_se_entrega_de_mas_ni_lo_de_otro_cliente_ni_lo_que_no_se_vende()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, otro) = (await ClienteAsync(c), await ClienteAsync(c, "Otro SL"));
        var naranja = await ArticuloAsync(c, "Naranja", 50m);
        var pedido = await PedidoAsync(c, cliente, [DePedido(naranja, 10m, 2m)]);
        var presupuesto = await LeerAsync<PresupuestoDto>(await c.PostAsJsonAsync("/presupuestos", new { ClienteId = cliente, DiasValidez = 30, Lineas = new[] { DePedido(naranja, 8m, 2.5m) } }));
        object DePresupuesto(decimal cantidad) => new { PresupuestoId = presupuesto.Id, LineaPresupuestoId = presupuesto.Lineas[0].Id, Cantidad = cantidad };

        await ProblemaAsync(await AlbaranAsync(c, cliente, []), HttpStatusCode.BadRequest, "albaranventa.sin_lineas");
        await ProblemaAsync(await AlbaranAsync(c, cliente, [Recuperar(pedido, 0, 6m), Recuperar(pedido, 0, 5m)]), HttpStatusCode.BadRequest, "pedidoventa.sobre_entrega");
        await ProblemaAsync(await AlbaranAsync(c, cliente, [DePresupuesto(9m)]), HttpStatusCode.BadRequest, "presupuesto.entrega_excede");
        (await ProblemaAsync(await AlbaranAsync(c, otro, [Recuperar(pedido, 0, 1m)]), HttpStatusCode.BadRequest, "albaranventa.otro_cliente")).Should().Contain(pedido.NumeroCompleto);
        await ProblemaAsync(await AlbaranAsync(c, otro, [DePresupuesto(1m)]), HttpStatusCode.BadRequest, "albaranventa.otro_cliente");
        await ProblemaAsync(await AlbaranAsync(c, cliente, [new { PedidoId = Guid.NewGuid(), LineaPedidoId = Guid.NewGuid(), Cantidad = 1m }]), HttpStatusCode.NotFound, "pedidoventa.no_encontrado");
        await ProblemaAsync(await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 0m }]), HttpStatusCode.BadRequest, "albaranventa.cantidad");
        await ProblemaAsync(await AlbaranAsync(c, Guid.NewGuid(), [new { ProductoId = naranja, Cantidad = 1m }]), HttpStatusCode.NotFound, "cliente.no_encontrado");
        await ProblemaAsync(await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 1m }], new { ComercialId = Guid.NewGuid() }), HttpStatusCode.BadRequest, "albaranventa.comercial");
        await ProblemaAsync(await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 1m }], new { FechaSalida = Ayudas.Hoy, FechaLlegada = Ayudas.Hoy.AddDays(-1) }), HttpStatusCode.BadRequest, "albaranventa.fechas");

        // Con los albaranes bloqueados no se le entrega nada, tampoco lo que pidió; y a un cliente potencial, solo cuando deje de serlo.
        var sujeto = (await c.GetFromJsonAsync<Dictionary<string, object?>>($"/clientes/{cliente}"))!["sujetoId"]!.ToString();
        await LeerAsync<object>(await c.PostAsJsonAsync($"/sujetos/{sujeto}/bloqueos", new { Proceso = "AlbaranesVenta", Motivo = "Impago" }));
        await ProblemaAsync(await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 1m }]), HttpStatusCode.Conflict, "cliente.bloqueado");
        await ProblemaAsync(await AlbaranAsync(c, cliente, [Recuperar(pedido, 0, 1m)]), HttpStatusCode.Conflict, "cliente.bloqueado");

        (await HayAsync(c, naranja)).Should().Match<DisponibilidadDto>(d => d.FisicoTotal == 50m && d.ReservadoTotal == 10m, "nada de eso ha movido el almacén");
        (await PedidoAsync(c, pedido.Id)).Lineas[0].CantidadServida.Should().Be(0m);
    }

    [Fact]
    public async Task Se_elige_el_lote_que_sale_y_cambiarlo_devuelve_el_otro()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, central) = (await ClienteAsync(c), await AlmacenAsync(c, "CEN"));
        var queso = await ArticuloAsync(c, "Queso");
        await EntraAsync(c, queso, central, 10m, "Q-1", 30);
        await EntraAsync(c, queso, central, 10m, "Q-2", 90);
        var pedido = await PedidoAsync(c, cliente, [DePedido(queso, 8m, 9m)]);

        // Sin elegir saldría el que antes caduca. Una línea del pedido puede ir en dos, cada una con su lote.
        var a = await LeerAsync<AlbaranDto>(await AlbaranAsync(c, cliente, [Recuperar(pedido, 0, 5m, "Q-2"), Recuperar(pedido, 0, 3m)]));
        a.Lineas.Select(l => (l.Lote, Lotes: string.Join("+", l.Lotes.Select(x => $"{x.Lote}:{x.Cantidad:0}")))).Should().Equal(("Q-2", "Q-2:5"), (null, "Q-1:3"));
        (await DelLoteAsync(c, queso, "Q-1"), await DelLoteAsync(c, queso, "Q-2")).Should().Be((7m, 5m));
        (await HayAsync(c, queso)).ReservadoTotal.Should().Be(0m);

        (await ProblemaAsync(await AlbaranAsync(c, cliente, [new { ProductoId = queso, Cantidad = 6m, Lote = "Q-2" }]), HttpStatusCode.BadRequest, "albaranventa.lote")).Should().Contain("5");
        await ProblemaAsync(await AlbaranAsync(c, cliente, [new { ProductoId = queso, Cantidad = 1m, Lote = "NO-HAY" }]), HttpStatusCode.BadRequest, "albaranventa.lote");

        // Se entregó otro: vuelve el que salió y sale el bueno; lo demás no se toca.
        var otro = await LeerAsync<AlbaranDto>(await CambiarAsync(c, a, [new { a.Lineas[0].Id, Cantidad = 5m, Lote = "Q-1" }, Sigue(a.Lineas[1])]));
        otro.Lineas.Select(l => string.Join("+", l.Lotes.Select(x => $"{x.Lote}:{x.Cantidad:0}"))).Should().Equal("Q-1:5", "Q-1:3");
        (await DelLoteAsync(c, queso, "Q-1"), await DelLoteAsync(c, queso, "Q-2")).Should().Be((2m, 10m));
        await ProblemaAsync(await CambiarAsync(c, otro, [new { a.Lineas[0].Id, Cantidad = 5m, Lote = "Q-1" }, Sigue(a.Lineas[1], 6m)]), HttpStatusCode.BadRequest, "pedidoventa.sobre_entrega");
        await ProblemaAsync(await CambiarAsync(c, otro, [new { a.Lineas[0].Id, Cantidad = 5m, Lote = "Q-1" }, Sigue(a.Lineas[1]), new { ProductoId = queso, Cantidad = 3m, Lote = "Q-1" }]),
            HttpStatusCode.BadRequest, "albaranventa.lote");
        (await DelLoteAsync(c, queso, "Q-1")).Should().Be(2m);

        await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync($"/albaranes-venta/{a.Id}/anular", new { Motivo = "Error" }));
        (await DelLoteAsync(c, queso, "Q-1"), await DelLoteAsync(c, queso, "Q-2")).Should().Be((10m, 10m));
        (await HayAsync(c, queso)).ReservadoTotal.Should().Be(8m);
    }

    [Fact]
    public async Task Cambiar_las_lineas_mueve_solo_la_diferencia_y_deja_a_los_pedidos_lo_que_les_falta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var (naranja, limon) = (await ArticuloAsync(c, "Naranja", 50m), await ArticuloAsync(c, "Limón", 50m, 3m));
        var pedido = await PedidoAsync(c, cliente, [DePedido(naranja, 10m, 1.9m), DePedido(limon, 4m, 2.8m)]);
        var a = await LeerAsync<AlbaranDto>(await AlbaranAsync(c, cliente, [Recuperar(pedido, 0, 10m), Recuperar(pedido, 1, 2m)]));

        // Se entregaron 7 naranjas y los 4 limones, y además 3 naranjas que no iban en el pedido.
        var b = await LeerAsync<AlbaranDto>(await CambiarAsync(c, a, [Sigue(a.Lineas[0], 7m), Sigue(a.Lineas[1], 4m), new { ProductoId = naranja, Cantidad = 3m, PrecioUnitario = 1.5m }]));
        b.Lineas.Select(l => (l.Descripcion, l.Cantidad, l.PrecioUnitario)).Should().Equal(("Naranja", 7m, 1.9m), ("Limón", 4m, 2.8m), ("Naranja", 3m, 1.5m));
        b.Lineas[0].Id.Should().Be(a.Lineas[0].Id);
        b.PedidoId.Should().BeNull("ya no es todo de un pedido");
        (await HayAsync(c, naranja)).Should().Match<DisponibilidadDto>(d => d.FisicoTotal == 40m && d.ReservadoTotal == 3m, "en total han salido las mismas, y tres vuelven a estar reservadas");
        (await HayAsync(c, limon)).Should().Match<DisponibilidadDto>(d => d.FisicoTotal == 46m && d.ReservadoTotal == 0m);
        (await PedidoAsync(c, pedido.Id)).Lineas.Select(l => l.CantidadServida).Should().Equal(7m, 4m);

        // Quitar una línea la devuelve entera.
        var d = await LeerAsync<AlbaranDto>(await CambiarAsync(c, b, [Sigue(b.Lineas[0])]));
        d.PedidoId.Should().Be(pedido.Id);
        (await HayAsync(c, naranja)).Should().Match<DisponibilidadDto>(x => x.FisicoTotal == 43m && x.ReservadoTotal == 3m);
        (await HayAsync(c, limon)).Should().Match<DisponibilidadDto>(x => x.FisicoTotal == 50m && x.ReservadoTotal == 4m);
        await ProblemaAsync(await CambiarAsync(c, d, []), HttpStatusCode.BadRequest, "albaranventa.sin_lineas");
        await ProblemaAsync(await CambiarAsync(c, d, [new { b.Lineas[1].Id, Cantidad = 1m }]), HttpStatusCode.BadRequest, "albaranventa.linea_desconocida");

        // Con carta de porte emitida, la mercancía no cambia; la cabecera y los precios, sí.
        var carta = await LeerAsync<CartaDto>(await c.PostAsJsonAsync("/cartas-porte", new { AlbaranId = a.Id, TransportistaNombre = "Autónomo Pérez" }));
        await ProblemaAsync(await CambiarAsync(c, d, [Sigue(d.Lineas[0], 6m)]), HttpStatusCode.Conflict, "albaranventa.con_carta");
        (await LeerAsync<AlbaranDto>(await CambiarAsync(c, d, [new { d.Lineas[0].Id, Cantidad = 7m, PrecioUnitario = 2m }]))).Base.Should().Be(14m);
        await LeerAsync<object>(await c.PostAsJsonAsync($"/cartas-porte/{carta.Id}/anular", new { Motivo = "No sale" }));

        // Lo facturado no se deja en menos.
        await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { a.Id }, Lineas = new[] { new { LineaAlbaranId = d.Lineas[0].Id, Cantidad = 5m } } }));
        await ProblemaAsync(await CambiarAsync(c, d, [Sigue(d.Lineas[0], 4m)]), HttpStatusCode.Conflict, "albaranventa.linea_facturada");
        (await LeerAsync<AlbaranDto>(await CambiarAsync(c, d, [Sigue(d.Lineas[0], 6m)]))).Estado.Should().Be("FacturadoParcial");
        (await HayAsync(c, naranja)).FisicoTotal.Should().Be(44m);
    }

    [Fact]
    public async Task Sale_del_almacen_que_lo_tiene_y_se_puede_cambiar_el_almacen_y_el_dia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var (central, tienda) = (await AlmacenAsync(c, "CEN"), await AlmacenAsync(c, "TIE"));
        var naranja = await ArticuloAsync(c, "Naranja");
        await EntraAsync(c, naranja, tienda, 10m);
        async Task<decimal> EnAsync(Guid almacen) => (await HayAsync(c, naranja)).PorAlmacen.Where(x => x.AlmacenId == almacen).Sum(x => x.Fisico);

        var a = await LeerAsync<AlbaranDto>(await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 6m }]));
        a.AlmacenId.Should().Be(tienda, "es el único que lo tiene");
        await EntraAsync(c, naranja, central, 10m);

        var b = await LeerAsync<AlbaranDto>(await CambiarAsync(c, a, [Sigue(a.Lineas[0])], central, Ayudas.Hoy == new DateOnly(Ayudas.Hoy.Year, 1, 1) ? null : Ayudas.Hoy.AddDays(-1)));
        (b.AlmacenId, b.AlmacenNombre).Should().Be((central, "Almacén CEN"));
        (await EnAsync(central), await EnAsync(tienda)).Should().Be((4m, 10m));
        await ProblemaAsync(await CambiarAsync(c, b, [Sigue(b.Lineas[0])], Guid.NewGuid()), HttpStatusCode.BadRequest, "almacen.no_encontrado");
        await ProblemaAsync(await CambiarAsync(c, b, [Sigue(b.Lineas[0])], null, Ayudas.Hoy.AddYears(-1)), HttpStatusCode.BadRequest, "albaranventa.otro_anio");
    }

    [Fact]
    public async Task Lo_que_no_sale_de_un_pedido_cuenta_en_el_limite_de_riesgo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await LeerAsync<object>(await c.PutAsJsonAsync("/empresas/actual/control-riesgo", new { ControlRiesgo = "Bloqueo" }));
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Límite Justo SL", NifFiscal = Ayudas.GenerarNif(), LimiteRiesgo = 1000m });
        var naranja = await ArticuloAsync(c, "Naranja", 5000m, 1m);
        var pedido = await PedidoAsync(c, cliente, [DePedido(naranja, 900m, 1m)]);

        // 936 del pedido, que ya contaba, más 52 de lo que se añade.
        var a = await LeerAsync<AlbaranDto>(await AlbaranAsync(c, cliente, [Recuperar(pedido, 0, 900m), new { ProductoId = naranja, Cantidad = 50m }]));
        a.AvisoRiesgo.Should().BeNull();
        (await ProblemaAsync(await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 50m }]), HttpStatusCode.Conflict, "riesgo.superado")).Should().Contain("albarán");
        await ProblemaAsync(await CambiarAsync(c, a, [Sigue(a.Lineas[0]), Sigue(a.Lineas[1], 100m)]), HttpStatusCode.Conflict, "riesgo.superado");
        (await HayAsync(c, naranja)).FisicoTotal.Should().Be(4050m);

        using var forzar = new HttpRequestMessage(HttpMethod.Post, "/albaranes-venta") { Content = JsonContent.Create(new { ClienteId = cliente, Lineas = new[] { new { ProductoId = naranja, Cantidad = 50m } } }) };
        forzar.Headers.Add("X-Forzar-Riesgo", "true");
        (await LeerAsync<AlbaranDto>(await c.SendAsync(forzar))).AvisoRiesgo.Should().Contain("forzar");

        // Entregar menos no hay que forzarlo.
        await LeerAsync<AlbaranDto>(await CambiarAsync(c, a, [Sigue(a.Lineas[0]), Sigue(a.Lineas[1], 40m)]));
    }

    [Fact]
    public async Task Un_kit_se_entrega_con_sus_componentes_y_su_lote_no_se_elige()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var (aceite, vino, pack) = (await ArticuloAsync(c, "Aceite", 10m), await ArticuloAsync(c, "Vino", 4m), await CrearAsync(c, "/productos", new { Nombre = "Pack", PrecioUnitario = 36m, CodigoIva = "IVA21", Tipo = "Bien" }));
        (await c.PutAsJsonAsync($"/productos/{pack}/composicion", new { Tipo = "Kit", Componentes = new[] { new { ComponenteId = aceite, Cantidad = 2m }, new { ComponenteId = vino, Cantidad = 1m } } })).IsSuccessStatusCode.Should().BeTrue();

        await ProblemaAsync(await AlbaranAsync(c, cliente, [new { ProductoId = pack, Cantidad = 1m, Lote = "X" }]), HttpStatusCode.BadRequest, "albaranventa.lote_kit");
        var a = await LeerAsync<AlbaranDto>(await AlbaranAsync(c, cliente, [new { ProductoId = pack, Cantidad = 3m }]));
        ((await HayAsync(c, aceite)).FisicoTotal, (await HayAsync(c, vino)).FisicoTotal).Should().Be((4m, 1m));

        await LeerAsync<AlbaranDto>(await CambiarAsync(c, a, [Sigue(a.Lineas[0], 2m)]));
        ((await HayAsync(c, aceite)).FisicoTotal, (await HayAsync(c, vino)).FisicoTotal).Should().Be((6m, 2m));
    }

    [Fact]
    public async Task Cambiar_un_albaran_no_cuenta_como_que_falte_lo_que_devolvio_una_rectificativa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var (naranja, limon) = (await ArticuloAsync(c, "Naranja", 50m), await ArticuloAsync(c, "Limón", 50m));
        var a = await LeerAsync<AlbaranDto>(await AlbaranAsync(c, cliente, [new { ProductoId = naranja, Cantidad = 10m }, new { ProductoId = limon, Cantidad = 8m }]));

        // Se factura solo la naranja, y se rectifica porque el cliente devuelve 4.
        var factura = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new
        {
            AlbaranIds = new[] { a.Id }, Lineas = new[] { new { LineaAlbaranId = a.Lineas[0].Id, Cantidad = 10m } },
        }));
        await LeerAsync<object>(await c.PostAsJsonAsync($"/facturas/{factura.Id}/rectificar", new
        {
            Motivo = "Devuelve parte", Lineas = new[] { new { Descripcion = "Naranja", Cantidad = 6m, PrecioUnitario = 2m, CodigoIva = "IVA4", ProductoId = naranja } },
        }));
        (await HayAsync(c, naranja)).FisicoTotal.Should().Be(44m);

        // Lo que aún no se ha facturado se cambia, y la naranja se queda como está.
        await LeerAsync<AlbaranDto>(await CambiarAsync(c, a, [Sigue(a.Lineas[0]), Sigue(a.Lineas[1], 5m)]));
        (await HayAsync(c, naranja)).FisicoTotal.Should().Be(44m, "las 4 devueltas ni vuelven a salir ni vuelven a entrar");
        (await HayAsync(c, limon)).FisicoTotal.Should().Be(45m);
    }

    [Fact]
    public async Task Lo_que_hay_en_el_almacen_sale_y_vuelve_aunque_el_articulo_no_controle_stock_y_lo_que_nunca_entro_no_queda_en_negativo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var (cajas, montaje, almacen) = (await CrearAsync(c, "/productos", new { Nombre = "Cajas de cartón", PrecioUnitario = 1m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = false }),
            await CrearAsync(c, "/productos", new { Nombre = "Montaje", PrecioUnitario = 30m, CodigoIva = "IVA21", Tipo = "Servicio" }), await AlmacenAsync(c, "A1"));
        await EntraAsync(c, cajas, almacen, 10m);
        var pedido = await PedidoAsync(c, cliente, [DePedido(cajas, 4m, 1m), DePedido(montaje, 1m, 30m)]);

        var a = await LeerAsync<AlbaranDto>(await AlbaranAsync(c, cliente, [Recuperar(pedido, 0, 4m), Recuperar(pedido, 1, 1m), new { ProductoId = cajas, Cantidad = 2m }, new { ProductoId = montaje, Cantidad = 1m }]));
        (await HayAsync(c, cajas)).Should().BeEquivalentTo(new { FisicoTotal = 4m, ReservadoTotal = 0m });
        (await HayAsync(c, montaje)).FisicoTotal.Should().Be(0m);

        // De seis cajas a cinco: vuelve una.
        a = await LeerAsync<AlbaranDto>(await CambiarAsync(c, a, [Sigue(a.Lineas[0]), Sigue(a.Lineas[1]), Sigue(a.Lineas[2], 1m)]));
        (await HayAsync(c, cajas)).FisicoTotal.Should().Be(5m);

        await LeerAsync<object>(await c.PostAsJsonAsync($"/albaranes-venta/{a.Id}/anular", new { Motivo = "Era para otro cliente" }));
        (await HayAsync(c, cajas)).Should().BeEquivalentTo(new { FisicoTotal = 10m, ReservadoTotal = 4m });
        (await HayAsync(c, montaje)).FisicoTotal.Should().Be(0m);
    }

    [Fact]
    public async Task Dos_albaranes_a_la_vez_no_entregan_dos_veces_lo_mismo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja", 50m);
        var pedido = await PedidoAsync(c, cliente, [DePedido(naranja, 10m, 2m)]);

        var respuestas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => AlbaranAsync(c, cliente, [Recuperar(pedido, 0, 10m)])));

        respuestas.Count(r => r.StatusCode == HttpStatusCode.Created).Should().Be(1);
        foreach (var r in respuestas.Where(r => r.StatusCode != HttpStatusCode.Created))
        {
            await ProblemaAsync(r, HttpStatusCode.BadRequest, "pedidoventa.sobre_entrega");
        }

        (await PedidoAsync(c, pedido.Id)).Lineas[0].CantidadServida.Should().Be(10m);
        (await HayAsync(c, naranja)).FisicoTotal.Should().Be(40m);
    }

    [Fact]
    public async Task Quien_solo_lee_no_entrega_y_otra_empresa_no_ve_ni_el_cliente_ni_sus_pedidos()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja", 50m);
        var pedido = await PedidoAsync(c, cliente, [DePedido(naranja, 10m, 2m)]);

        var email = Ayudas.EmailUnico();
        var invitado = await LeerAsync<InvitadoDto>(await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Lee", Rol = "solo_lectura" }));
        var lee = _fabrica.CreateClient();
        (await lee.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.EnlaceContrasena, NuevaContrasena = "contrasena123" })).IsSuccessStatusCode.Should().BeTrue();
        lee.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<TokenDto>(await lee.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }))).Token);
        lee.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<TokenDto>(await lee.PostAsync($"/empresas/{empresa}/seleccionar", null))).Token);
        (await lee.GetFromJsonAsync<EmpezarDto>($"/albaranes-venta/nuevo?clienteId={cliente}"))!.Documentos.Should().ContainSingle();
        (await AlbaranAsync(lee, cliente, [Recuperar(pedido, 0, 1m)])).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ProblemaAsync(await otra.GetAsync($"/albaranes-venta/nuevo?clienteId={cliente}"), HttpStatusCode.NotFound, "cliente.no_encontrado");
        var suCliente = await ClienteAsync(otra, "Otro SL");
        await ProblemaAsync(await AlbaranAsync(otra, suCliente, [Recuperar(pedido, 0, 1m)]), HttpStatusCode.NotFound, "pedidoventa.no_encontrado");
    }
}
