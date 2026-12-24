using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AlxorCore.Documentos.Aplicacion;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// V2a: el pedido de venta con toda su cabecera. Se cambia mientras quede algo por facturar, lo reservado le sigue, la forma de pago llega hasta la factura, lo que
/// no se va a entregar se da por servido y la lista se busca por lo que le falta a cada uno.
/// </summary>
public sealed class PedidoVentaCompletoEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public PedidoVentaCompletoEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record CargoLineaDto(string Concepto, string Destino, decimal PorUnidad);
    private sealed record LineaDto(Guid Id, Guid? ProductoId, string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal PrecioSinCargos, decimal PorcentajeDescuento, string CodigoIva, decimal Base,
        decimal CantidadServida, decimal CantidadFacturada, decimal CantidadAnulada, string? MotivoAnulada, decimal PendienteServir, decimal? Reservado, bool ConMovimiento, List<CargoLineaDto> Cargos);
    private sealed record TotalesDto(decimal Base, decimal Iva, decimal Recargo, decimal Total);
    private sealed record CargaDto(decimal? Kilos, decimal Bultos, decimal? Pales, int SinPeso);
    private sealed record PedidoDto(Guid Id, string NumeroCompleto, string Estado, string Situacion, DateOnly Fecha, DateOnly? FechaEntrega, string? Referencia, Guid? ComercialId, Guid? AlmacenId, string? AlmacenNombre,
        string? DireccionEnvio, string? Incoterm, string Portes, Guid? FormaPagoId, string? FormaPagoNombre, string? FormaPagoCliente, string? SolicitadoPor, string? Via, bool Urgente, string? Observaciones,
        string? NotasInternas, decimal Total, bool ServidoCompleto, bool PuedeCambiarse, bool ConMovimiento, bool HayQueFacturar, List<LineaDto> Lineas, TotalesDto? Totales, CargaDto? Carga, string? AvisoRiesgo);
    private sealed record ResumenDto(Guid Id, string NumeroCompleto, string Situacion, bool Urgente, string? Via, string? FormaPagoNombre, decimal Base, decimal PorServir, decimal PorFacturar);
    private sealed record ListaDto(List<ResumenDto> Pedidos, bool HayMas);
    private sealed record FormaDto(Guid Id, string Nombre);
    private sealed record PropuestaDto(Guid? ComercialId, string? Incoterm, string Portes, string? Observaciones, FormaDto? FormaPago, DateOnly? ProximoReparto);
    private sealed record ParaPedidoDto(PropuestaDto Propuesta, List<ResumenDto> Abiertos);
    private sealed record AlbaranDto(Guid Id, string NumeroCompleto, Guid? FormaPagoId, string? FormaPagoNombre, string? FormaPagoCliente);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, DateOnly FechaEmision, DateOnly FechaVencimiento, string? FormaPagoNombre, decimal Total);
    private sealed record DisponibilidadDto(decimal FisicoTotal, decimal ReservadoTotal, decimal DisponibleTotal);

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

    private static Task<Guid> ClienteAsync(HttpClient c, string nombre = "Frutas del Turia SL", Guid? forma = null, decimal limite = 0m) =>
        CrearAsync(c, "/clientes", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), FormaPagoDefectoId = forma, LimiteRiesgo = limite });

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre, decimal? peso = null) => CrearAsync(c, "/productos", new
    {
        Nombre = nombre, PrecioUnitario = 2m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true, PesoNeto = peso,
    });

    private static Task<Guid> AlmacenAsync(HttpClient c, string nombre) => CrearAsync(c, "/inventario/almacenes", new { Codigo = nombre[..3].ToUpperInvariant(), Nombre = nombre });

    private static async Task EntraAsync(HttpClient c, Guid articulo, Guid almacen, decimal cantidad) =>
        await LeerAsync<object>(await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = articulo, AlmacenId = almacen, Cantidad = cantidad }));

    private static Task<Guid> FormaAsync(HttpClient c, string nombre, int dias, bool activo = true) =>
        CrearAsync(c, "/formas-pago", new { Nombre = nombre, GeneraVencimiento = true, DiasVencimiento = dias, RegistrarPagoAutomatico = false, Activo = activo });

    private static object Linea(Guid? articulo, decimal cantidad, decimal? precio = null, Guid? id = null, string? descripcion = null) =>
        new { Id = id, ProductoId = articulo, Descripcion = descripcion, Cantidad = cantidad, PrecioUnitario = precio, CodigoIva = articulo is null ? "IVA21" : null };

    private static async Task<PedidoDto> PedidoAsync(HttpClient c, Guid cliente, object[] lineas, object? cabecera = null, bool confirmar = true)
    {
        var cuerpo = new Dictionary<string, object?> { ["ClienteId"] = cliente, ["Lineas"] = lineas, ["Confirmar"] = confirmar };
        foreach (var p in cabecera?.GetType().GetProperties() ?? [])
        {
            cuerpo[p.Name] = p.GetValue(cabecera);
        }

        var id = await CrearAsync(c, "/pedidos-venta", cuerpo);
        return await VerAsync(c, id);
    }

    private static async Task<PedidoDto> VerAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<PedidoDto>($"/pedidos-venta/{id}"))!;

    private static async Task<decimal> ReservadoAsync(HttpClient c, Guid articulo) => (await c.GetFromJsonAsync<DisponibilidadDto>($"/inventario/disponibilidad/{articulo}"))!.ReservadoTotal;

    private static async Task<AlbaranDto> EntregarAsync(HttpClient c, PedidoDto p, params (int Linea, decimal Cantidad)[] cantidades) => await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync("/albaranes-venta", new
    {
        ClienteId = await ClienteDeAsync(c, p.Id), FormaPagoId = p.FormaPagoId,
        Lineas = cantidades.Select(x => new { PedidoId = p.Id, LineaPedidoId = p.Lineas[x.Linea].Id, x.Cantidad }),
    }));

    private sealed record ConClienteDto(Guid ClienteId);

    private static async Task<Guid> ClienteDeAsync(HttpClient c, Guid pedido) => (await c.GetFromJsonAsync<ConClienteDto>($"/pedidos-venta/{pedido}"))!.ClienteId;

    [Fact]
    public async Task Se_hace_con_toda_su_cabecera_y_confirmado_de_una_vez()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (giro, contado) = (await FormaAsync(c, "Giro 30 días", 30), await FormaAsync(c, "Contado", 0));
        var cliente = await ClienteAsync(c, forma: giro);
        var naranja = await ArticuloAsync(c, "Naranja", 1.5m);
        var central = await AlmacenAsync(c, "Central");
        await EntraAsync(c, naranja, central, 50m);

        var para = (await c.GetFromJsonAsync<ParaPedidoDto>($"/pedidos-venta/nuevo?clienteId={cliente}"))!;
        (para.Propuesta.FormaPago, para.Abiertos.Count).Should().Be((new FormaDto(giro, "Giro 30 días"), 0));

        var p = await PedidoAsync(c, cliente, [Linea(naranja, 20m), Linea(null, 1m, 40m, descripcion: "Montaje")], new
        {
            Fecha = Ayudas.Hoy, FechaEntrega = Ayudas.Hoy.AddDays(3), Referencia = "PO-77", AlmacenId = central, FormaPagoId = contado, SolicitadoPor = "Pepa Ruiz", Via = "WhatsApp", Urgente = true,
            NotasInternas = "Cobrar antes de cargar", Observaciones = "Llamar antes",
        });
        (p.Estado, p.Situacion, p.FormaPagoNombre, p.FormaPagoCliente, p.SolicitadoPor, p.Via, p.Urgente, p.NotasInternas).Should()
            .Be(("Confirmado", "Confirmado", "Contado", "Giro 30 días", "Pepa Ruiz", "WhatsApp", true, "Cobrar antes de cargar"));
        p.Totales.Should().Be(new TotalesDto(80m, 16.8m, 0m, 96.8m), "con sus impuestos");
        p.Carga.Should().Be(new CargaDto(30m, 20m, null, 0));
        p.Lineas.Select(l => l.Reservado).Should().Equal(20m, null);
        (await ReservadoAsync(c, naranja)).Should().Be(20m, "confirmado queda reservado");

        var abiertos = (await c.GetFromJsonAsync<ParaPedidoDto>($"/pedidos-venta/nuevo?clienteId={cliente}"))!.Abiertos;
        abiertos.Should().ContainSingle().Which.NumeroCompleto.Should().Be(p.NumeroCompleto);
        await ProblemaAsync(await c.GetAsync($"/pedidos-venta/nuevo?clienteId={Guid.NewGuid()}"), HttpStatusCode.NotFound, "cliente.no_encontrado");

        // El mismo número del cliente en otro pedido: casi siempre es que se ha apuntado dos veces.
        var otro = await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Referencia = "po-77", Lineas = new[] { Linea(naranja, 1m) } });
        JsonSerializer.Deserialize<List<string>>(Uri.UnescapeDataString(otro.Headers.GetValues("X-Avisos").Single())).Should().ContainSingle(a => a.Contains(p.NumeroCompleto) && a.Contains("no esté duplicado"));
    }

    [Fact]
    public async Task Se_cambia_entero_y_lo_reservado_le_sigue()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var (naranja, limon) = (await ArticuloAsync(c, "Naranja"), await ArticuloAsync(c, "Limón"));
        var (central, tienda) = (await AlmacenAsync(c, "Central"), await AlmacenAsync(c, "Tienda"));
        await EntraAsync(c, naranja, central, 50m);
        await EntraAsync(c, naranja, tienda, 50m);
        await EntraAsync(c, limon, central, 50m);
        var p = await PedidoAsync(c, cliente, [Linea(naranja, 10m, 3m), Linea(limon, 5m)], new { AlmacenId = central, Referencia = "PO-1" });

        async Task<PedidoDto> CambiarAsync(object d) => await LeerAsync<PedidoDto>(await c.PutAsJsonAsync($"/pedidos-venta/{p.Id}", d));
        var forma = await FormaAsync(c, "Transferencia 15 días", 15);
        var cambiado = await CambiarAsync(new
        {
            p.Fecha, FechaEntrega = Ayudas.Hoy.AddDays(5), Referencia = "PO-2", AlmacenId = central, FormaPagoId = forma, SolicitadoPor = "Luis", Via = "Email", DireccionEnvio = "Muelle 3", Incoterm = "cif", Portes = "Pagados",
            Lineas = new[] { Linea(naranja, 25m, 3m, p.Lineas[0].Id), Linea(null, 1m, 40m, descripcion: "Montaje") },
        });
        (cambiado.Referencia, cambiado.FormaPagoNombre, cambiado.Via, cambiado.Incoterm, cambiado.Portes, cambiado.Estado).Should().Be(("PO-2", "Transferencia 15 días", "Email", "CIF", "Pagados", "Confirmado"));
        cambiado.Lineas.Select(l => (l.Descripcion, l.Cantidad, l.Reservado)).Should().Equal(("Naranja", 25m, 25m), ("Montaje", 1m, null));
        cambiado.Lineas[0].Id.Should().Be(p.Lineas[0].Id);
        cambiado.Totales!.Base.Should().Be(115m);
        (await ReservadoAsync(c, limon)).Should().Be(0m, "lo que se quita suelta lo suyo");

        // Lo que no se dice queda vacío: es el pedido entero. Sin líneas, siguen las que tiene.
        var otroAlmacen = await CambiarAsync(new { p.Fecha, AlmacenId = tienda });
        (otroAlmacen.Referencia, otroAlmacen.FormaPagoId, otroAlmacen.AlmacenNombre, otroAlmacen.Lineas.Count).Should().Be((null, null, "Tienda", 2));
        (await ReservadoAsync(c, naranja)).Should().Be(25m, "ahora se guarda en la tienda, sin contarse dos veces");

        await ProblemaAsync(await c.PutAsJsonAsync($"/pedidos-venta/{p.Id}", new { p.Fecha, FechaEntrega = p.Fecha.AddDays(-1) }), HttpStatusCode.BadRequest, "pedidoventa.fecha_entrega");
        await ProblemaAsync(await c.PutAsJsonAsync($"/pedidos-venta/{p.Id}", new { p.Fecha, FormaPagoId = Guid.NewGuid() }), HttpStatusCode.BadRequest, "forma_pago.no_encontrada");
        await ProblemaAsync(await c.PutAsJsonAsync($"/pedidos-venta/{Guid.NewGuid()}", new { p.Fecha }), HttpStatusCode.NotFound, "pedidoventa.no_encontrado");
    }

    [Fact]
    public async Task Un_borrador_se_cambia_y_se_confirma_a_la_vez_y_si_el_riesgo_lo_para_no_se_guarda_nada()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/empresas/actual/control-riesgo", new { ControlRiesgo = "Bloqueo", IncluirPedidosSinServir = true })).IsSuccessStatusCode.Should().BeTrue();
        var cliente = await ClienteAsync(c, limite: 100m);
        var naranja = await ArticuloAsync(c, "Naranja");
        var p = await PedidoAsync(c, cliente, [Linea(naranja, 10m, 2m)], confirmar: false);
        p.Estado.Should().Be("Borrador");

        object Con(decimal cantidad, bool confirmar) => new { p.Fecha, Lineas = new[] { Linea(naranja, cantidad, 2m, p.Lineas[0].Id) }, Confirmar = confirmar };
        await ProblemaAsync(await c.PutAsJsonAsync($"/pedidos-venta/{p.Id}", Con(100m, true)), HttpStatusCode.Conflict, "riesgo.superado");
        var sigue = await VerAsync(c, p.Id);
        (sigue.Estado, sigue.Lineas[0].Cantidad).Should().Be(("Borrador", 10m), "o se guarda y se confirma, o nada");

        (await LeerAsync<PedidoDto>(await c.PutAsJsonAsync($"/pedidos-venta/{p.Id}", Con(20m, true)))).Estado.Should().Be("Confirmado");

        // Pedir más pasa otra vez por el riesgo; pedir menos, no.
        await ProblemaAsync(await c.PutAsJsonAsync($"/pedidos-venta/{p.Id}", Con(60m, false)), HttpStatusCode.Conflict, "riesgo.superado");
        (await LeerAsync<PedidoDto>(await c.PutAsJsonAsync($"/pedidos-venta/{p.Id}", Con(5m, false)))).Lineas[0].Cantidad.Should().Be(5m);

        // Y al hacerlo ya confirmado, tampoco se queda a medias.
        await ProblemaAsync(await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = new[] { Linea(naranja, 100m, 2m) }, Confirmar = true }), HttpStatusCode.Conflict, "riesgo.superado");
        (await c.GetFromJsonAsync<ListaDto>("/pedidos-venta/lista"))!.Pedidos.Should().ContainSingle();
    }

    [Fact]
    public async Task Dos_personas_que_lo_confirman_a_la_vez_no_reservan_dos_veces()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja");
        await EntraAsync(c, naranja, await AlmacenAsync(c, "Central"), 100m);
        var p = await PedidoAsync(c, cliente, [Linea(naranja, 10m)], confirmar: false);

        var hechas = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => c.PostAsync($"/pedidos-venta/{p.Id}/confirmar", null)));
        hechas.Count(r => r.StatusCode == HttpStatusCode.OK).Should().Be(1);
        (await ReservadoAsync(c, naranja)).Should().Be(10m);
    }

    [Fact]
    public async Task La_forma_de_pago_del_pedido_llega_a_su_albaran_y_a_su_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (giro, contado, sesenta) = (await FormaAsync(c, "Giro 30 días", 30), await FormaAsync(c, "Contado", 0), await FormaAsync(c, "Giro 60 días", 60));
        var cliente = await ClienteAsync(c, forma: giro);
        object[] lineas = [Linea(null, 10m, 5m, descripcion: "Montaje")];

        // Factura directa del pedido.
        var directo = await PedidoAsync(c, cliente, lineas, new { FormaPagoId = sesenta });
        var suya = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/pedidos-venta/{directo.Id}/facturar", new { }));
        (suya.FormaPagoNombre, suya.FechaVencimiento).Should().Be(("Giro 60 días", suya.FechaEmision.AddDays(60)));

        // Por albaranes: heredan la del pedido y pueden cambiarla.
        var p = await PedidoAsync(c, cliente, lineas, new { FormaPagoId = contado });
        var conSuya = await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync($"/pedidos-venta/{p.Id}/entregar", new { Lineas = new[] { new { LineaPedidoId = p.Lineas[0].Id, Cantidad = 4m } } }));
        var albaran = (await c.GetFromJsonAsync<AlbaranDto>($"/albaranes-venta/{(await c.GetFromJsonAsync<List<IdDto>>($"/pedidos-venta/{p.Id}/albaranes"))!.Single().Id}"))!;
        (albaran.FormaPagoNombre, albaran.FormaPagoCliente).Should().Be(("Contado", "Giro 30 días"));
        conSuya.Should().NotBeNull();

        // Juntar en una factura lo que se paga de dos maneras: hay que decir cómo.
        var deLaFicha = await EntregarAsync(c, await PedidoAsync(c, cliente, lineas), (0, 10m));
        deLaFicha.FormaPagoId.Should().BeNull();
        var juntos = new[] { albaran.Id, deLaFicha.Id };
        (await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = juntos }), HttpStatusCode.BadRequest, "albaranventa.formas_pago")).Should().Contain("«Contado»").And.Contain("«Giro 30 días»");
        (await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = juntos, FormaPagoId = sesenta }))).FormaPagoNombre.Should().Be("Giro 60 días");
    }

    [Fact]
    public async Task Lo_que_ya_no_se_entrega_se_da_por_servido_y_deja_de_contar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja");
        await EntraAsync(c, naranja, await AlmacenAsync(c, "Central"), 100m);
        var p = await PedidoAsync(c, cliente, [Linea(naranja, 10m, 2m)]);
        await ProblemaAsync(await c.PostAsJsonAsync($"/pedidos-venta/{p.Id}/dar-por-servido", new { }), HttpStatusCode.Conflict, "pedidoventa.nada_servido");
        await EntregarAsync(c, p, (0, 6m));
        (await ReservadoAsync(c, naranja)).Should().Be(4m);
        (await VerAsync(c, p.Id)).Situacion.Should().Be("ServidoParcial");

        await ProblemaAsync(await c.PutAsJsonAsync($"/pedidos-venta/{p.Id}", new { p.Fecha, Lineas = new[] { Linea(naranja, 5m, 2m, p.Lineas[0].Id) } }), HttpStatusCode.BadRequest, "pedidoventa.menos_que_lo_servido");
        await ProblemaAsync(await c.PutAsJsonAsync($"/pedidos-venta/{p.Id}", new { p.Fecha, Lineas = new[] { Linea(naranja, 10m, 1m, p.Lineas[0].Id) } }), HttpStatusCode.Conflict, "pedidoventa.linea_servida");

        var cerrado = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync($"/pedidos-venta/{p.Id}/dar-por-servido", new { Motivo = "No queda" }));
        (cerrado.Situacion, cerrado.ServidoCompleto, cerrado.Total).Should().Be(("Servido", true, 12m));
        (cerrado.Lineas[0].CantidadAnulada, cerrado.Lineas[0].MotivoAnulada, cerrado.Lineas[0].PendienteServir).Should().Be((4m, "No queda", 0m));
        (await ReservadoAsync(c, naranja)).Should().Be(0m, "ya no se le guarda");

        var abierto = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync($"/pedidos-venta/{p.Id}/reabrir", new { }));
        (abierto.Situacion, abierto.Lineas[0].PendienteServir, abierto.Lineas[0].Reservado).Should().Be(("ServidoParcial", 4m, 4m));

        await LeerAsync<PedidoDto>(await c.PostAsJsonAsync($"/pedidos-venta/{p.Id}/dar-por-servido", new { Lineas = new[] { p.Lineas[0].Id } }));
        (await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/pedidos-venta/{p.Id}/facturar", new { }))).Total.Should().Be(14.52m);
        (await VerAsync(c, p.Id)).Estado.Should().Be("Facturado");
        await ProblemaAsync(await c.PutAsJsonAsync($"/pedidos-venta/{p.Id}", new { p.Fecha }), HttpStatusCode.Conflict, "pedidoventa.cerrado");
    }

    [Fact]
    public async Task Los_cargos_se_reparten_al_cambiarlo_hasta_que_sale_algo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var (naranja, limon) = (await ArticuloAsync(c, "Naranja", 1m), await ArticuloAsync(c, "Limón", 1m));
        object Portes(decimal valor) => new { Concepto = "Portes", Valor = valor, CodigoIva = "IVA21", Calculo = "Importe", Destino = "EnElPrecio", Reparto = "PorKilos" };
        var p = await PedidoAsync(c, cliente, [Linea(naranja, 10m, 2m)], new { Cargos = new[] { Portes(10m) } });
        (p.Lineas[0].PrecioUnitario, p.Lineas[0].PrecioSinCargos).Should().Be((3m, 2m));

        var doble = await LeerAsync<PedidoDto>(await c.PutAsJsonAsync($"/pedidos-venta/{p.Id}", new { p.Fecha, Lineas = new[] { Linea(naranja, 10m, 2m, p.Lineas[0].Id), Linea(limon, 10m, 4m) } }));
        doble.Lineas.Select(l => (l.PrecioUnitario, l.PrecioSinCargos)).Should().Equal((2.5m, 2m), (4.5m, 4m));

        await EntregarAsync(c, doble, (0, 1m));
        await ProblemaAsync(await c.PutAsJsonAsync($"/pedidos-venta/{p.Id}", new { p.Fecha, Cargos = new[] { Portes(20m) } }), HttpStatusCode.Conflict, "pedidoventa.cargos_entregados");
        var tercera = await LeerAsync<PedidoDto>(await c.PutAsJsonAsync($"/pedidos-venta/{p.Id}", new { p.Fecha, Lineas = doble.Lineas.Select(l => Linea(l.ProductoId, l.Cantidad, l.PrecioSinCargos, l.Id)).Append(Linea(limon, 5m, 4m)) }));
        tercera.Lineas.Select(l => l.PrecioUnitario).Should().Equal([2.5m, 4.5m, 4m], "lo que salió lleva los suyos: no se reparten de nuevo");
    }

    [Fact]
    public async Task La_lista_busca_por_lo_que_le_falta_a_cada_pedido()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (turia, sol) = (await ClienteAsync(c), await ClienteAsync(c, "Bar Sol SL"));
        var naranja = await ArticuloAsync(c, "Naranja navelina");
        var central = await AlmacenAsync(c, "Central");
        var ayer = Ayudas.Hoy.AddDays(-1).Year == Ayudas.Hoy.Year ? Ayudas.Hoy.AddDays(-1) : Ayudas.Hoy;
        var borrador = await PedidoAsync(c, turia, [Linea(naranja, 1m)], new { Via = "Telefono" }, confirmar: false);
        var urgente = await PedidoAsync(c, turia, [Linea(naranja, 10m, 2m)], new { Urgente = true, AlmacenId = central, FechaEntrega = Ayudas.Hoy.AddDays(9), SolicitadoPor = "Marisa Gil" });
        var aMedias = await PedidoAsync(c, sol, [Linea(null, 10m, 5m, descripcion: "Montaje")], new { Fecha = ayer, Referencia = "PO-55" });
        await EntregarAsync(c, aMedias, (0, 4m));
        var cancelado = await PedidoAsync(c, sol, [Linea(naranja, 1m)]);
        await LeerAsync<PedidoDto>(await c.PostAsync($"/pedidos-venta/{cancelado.Id}/cancelar", null));

        async Task<List<string>> BuscaAsync(string filtro) => (await c.GetFromJsonAsync<ListaDto>($"/pedidos-venta/lista?{filtro}"))!.Pedidos.ConvertAll(p => p.NumeroCompleto);
        (await BuscaAsync(string.Empty)).Should().BeEquivalentTo([borrador.NumeroCompleto, urgente.NumeroCompleto, aMedias.NumeroCompleto, cancelado.NumeroCompleto]);
        (await BuscaAsync("pendientes=DeServir")).Should().BeEquivalentTo([urgente.NumeroCompleto, aMedias.NumeroCompleto]);
        (await BuscaAsync("estado=Cancelado")).Should().Equal(cancelado.NumeroCompleto);
        (await BuscaAsync("urgentes=true")).Should().Equal(urgente.NumeroCompleto);
        (await BuscaAsync($"almacenId={central}")).Should().Equal(urgente.NumeroCompleto);
        (await BuscaAsync("via=Telefono")).Should().Equal(borrador.NumeroCompleto);
        (await BuscaAsync("pendientes=DeFacturar")).Should().Equal(aMedias.NumeroCompleto);
        (await BuscaAsync("texto=marisa")).Should().Equal(urgente.NumeroCompleto);
        (await BuscaAsync("texto=PO-55")).Should().Equal(aMedias.NumeroCompleto);
        (await BuscaAsync("texto=navelina&estado=Confirmado")).Should().Equal(urgente.NumeroCompleto);
        (await BuscaAsync($"entregaHasta={Ayudas.Hoy:yyyy-MM-dd}&pendientes=DeServir")).Should().Equal(aMedias.NumeroCompleto);

        var fila = (await c.GetFromJsonAsync<ListaDto>("/pedidos-venta/lista?texto=PO-55"))!.Pedidos.Single();
        (fila.Situacion, fila.Base, fila.PorServir, fila.PorFacturar).Should().Be(("ServidoParcial", 50m, 30m, 20m));
    }

    [Fact]
    public async Task El_impreso_dice_los_impuestos_como_se_paga_y_lo_que_ya_no_se_entrega()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var p = await PedidoAsync(c, await ClienteAsync(c), [Linea(null, 10m, 5m, descripcion: "Montaje de cubiertas")], new { FormaPagoId = await FormaAsync(c, "Giro 60 días", 60), SolicitadoPor = "Marisa Gil", NotasInternas = "No fiarse" });
        await EntregarAsync(c, p, (0, 4m));
        await LeerAsync<PedidoDto>(await c.PostAsJsonAsync($"/pedidos-venta/{p.Id}/dar-por-servido", new { }));
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync($"/pedidos-venta/{p.Id}/pdf"));
        var texto = pdf.GetPages().Aggregate(new StringBuilder(), (s, pagina) => s.AppendJoin(' ', pagina.GetWords().Select(w => w.Text)).Append(' ')).ToString();
        texto.Should().Contain("Giro 60 días").And.Contain("Marisa Gil").And.Contain("Cantidad pedida: 10. Cantidad cancelada: 6.").And.Contain("Base imponible").And.Contain("24,20");
        texto.Should().NotContain("No fiarse", "las notas internas no salen");
    }

    private sealed class CorreoCapturado : IServicioCorreo
    {
        public List<string> Asuntos { get; } = [];

        public Task EnviarAsync(MensajeCorreo mensaje, CancellationToken ct = default)
        {
            Asuntos.Add(mensaje.Asunto);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task El_correo_de_cada_documento_dice_su_numero()
    {
        var correo = new CorreoCapturado();
        using var fabrica = _fabrica.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IServicioCorreo>(_ => correo)));
        var (c, _) = await Ayudas.ConEmpresaAsync(fabrica);
        var cliente = await ClienteAsync(c);
        object[] lineas = [Linea(null, 2m, 5m, descripcion: "Montaje")];
        var presupuesto = await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync("/presupuestos", new { ClienteId = cliente, DiasValidez = 10, Lineas = lineas }));
        var pedido = await PedidoAsync(c, cliente, lineas);
        var albaran = await EntregarAsync(c, pedido, (0, 2m));
        var factura = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { }));
        foreach (var ruta in new[] { $"/presupuestos/{presupuesto.Id}", $"/pedidos-venta/{pedido.Id}", $"/albaranes-venta/{albaran.Id}", $"/facturas/{factura.Id}" })
        {
            (await c.PostAsJsonAsync($"{ruta}/enviar", new { Email = "compras@ejemplo.es" })).IsSuccessStatusCode.Should().BeTrue(ruta);
        }

        correo.Asuntos.Should().Equal($"Presupuesto {presupuesto.NumeroCompleto}", $"Pedido {pedido.NumeroCompleto}", $"Albarán {albaran.NumeroCompleto}", $"Factura {factura.NumeroCompleto}");
    }

    [Fact]
    public async Task Lo_que_pide_el_cliente_por_el_portal_se_sabe_por_donde_ha_llegado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja");
        var acceso = await LeerAsync<JsonElement>(await c.PostAsJsonAsync($"/clientes/{cliente}/portal/acceso", new { DiasValidez = 5 }));
        using var portal = _fabrica.CreateClient();
        portal.DefaultRequestHeaders.Authorization = new("Bearer", acceso.GetProperty("token").GetString());
        await LeerAsync<object>(await portal.PostAsJsonAsync("/portal/pedidos", new { Lineas = new[] { new { ProductoId = naranja, Cantidad = 3m } } }));
        (await c.GetFromJsonAsync<ListaDto>("/pedidos-venta/lista?via=Portal"))!.Pedidos.Should().ContainSingle().Which.Via.Should().Be("Portal");
    }
}
