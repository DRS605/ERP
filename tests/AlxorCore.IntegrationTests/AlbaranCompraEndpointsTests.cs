using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// C3: el albarán de compra. De uno o varios pedidos o sin pedido, valorado o a falta de precio; al cambiarlo o anularlo se corrigen el almacén, sus pedidos y su
/// asiento; se factura a su precio y, si no se va a facturar, se cierra.
/// </summary>
public sealed class AlbaranCompraEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AlbaranCompraEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record LoteDto(string Codigo, decimal Cantidad, DateOnly? Caducidad);
    private sealed record EnLineaDto(string Concepto, bool Heredado);
    private sealed record LineaDto(Guid Id, Guid? PedidoId, string? PedidoNumero, Guid? LineaPedidoId, Guid? ProductoId, string Descripcion, decimal Cantidad, string? Unidad, decimal PrecioUnitario, decimal PrecioSinConceptos,
        decimal Descuento, decimal Importe, decimal CosteUnitario, string? CodigoIva, bool SinPrecio, decimal CantidadFacturada, decimal PendienteFacturar, decimal? PendientePedido, decimal? PrecioPedido, List<LoteDto> Lotes,
        List<EnLineaDto> Conceptos);
    private sealed record PedidoDeAlbaranDto(Guid Id, string NumeroCompleto);
    private sealed record ConceptoDto(Guid Id, string Concepto, decimal Importe);
    private sealed record TotalesDto(decimal Base, decimal Iva, decimal Total);
    private sealed record AlbaranDto(Guid Id, Guid? PedidoId, string NumeroCompleto, string Estado, DateOnly Fecha, string? Referencia, Guid? ProveedorId, string ProveedorTexto, string? ProveedorNif,
        List<PedidoDeAlbaranDto> Pedidos, Guid? AlmacenId, string? AlmacenNombre, string? Incoterm, string Portes, string? TransportistaNombre, string? FormaPagoNombre, string? FormaPagoProveedor, int? Bultos, decimal? PesoKg, string? NotasInternas,
        string Divisa, decimal Cambio, List<ConceptoDto> Conceptos, decimal NetoLineas, decimal Total, decimal TotalEnEuros, List<Guid> GastoIds, bool PuedeCambiarse, bool PuedeAnularse, bool ConFactura, string? MotivoCierre,
        List<LineaDto> Lineas, TotalesDto? Totales, List<string>? Avisos);
    private sealed record ResumenDto(Guid Id, string NumeroCompleto, string ProveedorNombre, string Estado, List<PedidoDeAlbaranDto> Pedidos, int Lineas, int SinPrecio, decimal Base, decimal PorFacturar);
    private sealed record ListaDto(List<ResumenDto> Albaranes, bool HayMas);
    private sealed record LineaPedidoDto(Guid Id, string Descripcion, decimal CantidadRecibida, decimal CantidadFacturada, decimal PendienteRecibir);
    private sealed record PedidoDto(Guid Id, string NumeroCompleto, string Estado, string Situacion, bool HayQueFacturar, List<LineaPedidoDto> Lineas);
    private sealed record ExistenciaDto(string AlmacenNombre, decimal Cantidad, string? Lote);
    private sealed record MovimientoDto(DateOnly Fecha, string Tipo, string Articulo, decimal Cantidad, decimal? CosteUnitario, bool CosteEstimado, bool Anulado, bool Anula);
    private sealed record MovimientosDto(List<MovimientoDto> Movimientos);
    private sealed record GastoDto(Guid Id, decimal BaseImponible, decimal CuotaIva);
    private sealed record ApunteDto(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoDto(Guid Id, List<ApunteDto> Apuntes);
    private sealed record PorRecibirDto(Guid Id, string NumeroCompleto, List<LineaPorRecibirDto> Lineas);
    private sealed record LineaPorRecibirDto(Guid LineaPedidoId, decimal Pendiente, decimal PrecioUnitario);
    private sealed record MaestroDto(Guid? Id, string? Nombre);
    private sealed record PropuestaDto(string? Incoterm, string Portes, MaestroDto Transportista, MaestroDto FormaPago);
    private sealed record InicioDto(PropuestaDto Propuesta, List<PorRecibirDto> Pedidos, string? Aviso);
    private sealed record PrevistoDto(List<LineaDto> Lineas, List<ConceptoDto> Conceptos, decimal NetoLineas, TotalesDto Totales, string Divisa);
    private sealed record ConceptoAcreedorDto(string Origen, string Documento, string Concepto, decimal Importe);
    private sealed record AcreedorDto(string Acreedor, List<ConceptoAcreedorDto> Cargos);
    private sealed record InformeAcreedorDto(List<AcreedorDto> Acreedores);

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

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre, decimal coste, string seguimiento = "Ninguno") =>
        CrearAsync(c, "/productos", new { Nombre = nombre, PrecioUnitario = coste * 2m, PrecioCompra = coste, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true, Seguimiento = seguimiento });

    private static Task<Guid> AlmacenAsync(HttpClient c, string nombre) => CrearAsync(c, "/inventario/almacenes", new { Codigo = nombre[..3].ToUpperInvariant(), Nombre = nombre });

    private static async Task<PedidoDto> PedidoAsync(HttpClient c, Guid proveedor, (Guid Producto, decimal Cantidad, decimal Precio)[] lineas, object[]? conceptos = null, Guid? centro = null) =>
        await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = proveedor, Confirmar = true, CentroCosteId = centro, Conceptos = conceptos, Lineas = lineas.Select(l => new { ProductoId = l.Producto, Descripcion = "Artículo", l.Cantidad, PrecioUnitario = l.Precio }),
        }));

    private static async Task<PedidoDto> VerPedidoAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<PedidoDto>($"/compras/pedidos/{id}"))!;

    private static Task<HttpResponseMessage> EnviarAsync(HttpClient c, object datos) => c.PostAsJsonAsync("/compras/albaranes", datos);

    private static async Task<AlbaranDto> AlbaranAsync(HttpClient c, object datos) => await LeerAsync<AlbaranDto>(await EnviarAsync(c, datos));

    private static async Task<AlbaranDto> VerAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<AlbaranDto>($"/compras/albaranes/{id}"))!;

    private static async Task<List<string>> ListaAsync(HttpClient c, string filtro) => (await c.GetFromJsonAsync<ListaDto>($"/compras/albaranes?{filtro}"))!.Albaranes.ConvertAll(a => a.NumeroCompleto);

    private static async Task<decimal> StockAsync(HttpClient c, Guid articulo) => (await c.GetFromJsonAsync<List<ExistenciaDto>>($"/inventario/stock/producto/{articulo}"))!.Sum(e => e.Cantidad);

    private static async Task<List<MovimientoDto>> MovimientosAsync(HttpClient c, Guid articulo) => (await c.GetFromJsonAsync<MovimientosDto>($"/inventario/movimientos?productoId={articulo}"))!.Movimientos;

    private static async Task<List<ApunteDto>> SaldosAsync(HttpClient c) => (await c.GetFromJsonAsync<List<AsientoDto>>($"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}"))!.SelectMany(a => a.Apuntes)
        .GroupBy(a => a.CuentaCodigo).Select(g => new ApunteDto(g.Key, g.Sum(a => a.Debe - a.Haber), 0m)).Where(a => a.Debe != 0m).ToList();

    private static async Task<decimal> SaldoAsync(HttpClient c, string cuenta) => (await SaldosAsync(c)).Where(a => a.CuentaCodigo.StartsWith(cuenta, StringComparison.Ordinal)).Sum(a => a.Debe);

    private static async Task ContabilizarAlbaranesAsync(HttpClient c)
    {
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).StatusCode.Should().Be(HttpStatusCode.OK);
        await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true });
        (await c.PutAsJsonAsync("/contabilidad/contabilizar-albaranes", new { Contabilizar = true })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    private static object Editar(AlbaranDto a, params object[] lineas) => new { a.Referencia, a.AlmacenId, a.Portes, Lineas = lineas };

    [Fact]
    public async Task Un_albaran_trae_mercancia_de_dos_pedidos_del_mismo_proveedor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var forma = await CrearAsync(c, "/formas-pago", new { Nombre = "Transferencia 30 días", GeneraVencimiento = true, DiasVencimiento = 30, MedioPago = "Transferencia" });
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Cartonajes del Sur SL", NifFiscal = "B12345674", FormaPagoDefectoId = forma });
        var otro = await CrearAsync(c, "/proveedores", new { Nombre = "Plásticos Ría SL" });
        await AlmacenAsync(c, "Central");
        var (caja, palet) = (await ArticuloAsync(c, "Caja", 2m), await ArticuloAsync(c, "Palé", 10m));
        var primero = await PedidoAsync(c, proveedor, [(caja, 100m, 2m), (palet, 5m, 9m)]);
        var segundo = await PedidoAsync(c, proveedor, [(caja, 50m, 1.8m)]);
        var ajeno = await PedidoAsync(c, otro, [(caja, 1m, 1m)]);

        var inicio = (await c.GetFromJsonAsync<InicioDto>($"/compras/albaranes/nuevo?proveedorId={proveedor}"))!;
        inicio.Pedidos.Select(p => p.NumeroCompleto).Should().Equal(primero.NumeroCompleto, segundo.NumeroCompleto);
        inicio.Pedidos[0].Lineas.Select(l => (l.Pendiente, l.PrecioUnitario)).Should().Equal((100m, 2m), (5m, 9m));
        inicio.Propuesta.FormaPago.Nombre.Should().Be("Transferencia 30 días");

        var r = await EnviarAsync(c, new
        {
            Referencia = "ALB-901", Bultos = 6, PesoKg = 412.5m, NotasInternas = "Un palé llega roto",
            Lineas = new object[]
            {
                new { LineaPedidoId = primero.Lineas[0].Id, Cantidad = 60m }, new { LineaPedidoId = primero.Lineas[1].Id, Cantidad = 5m }, new { LineaPedidoId = segundo.Lineas[0].Id, Cantidad = 50m },
            },
        });

        r.StatusCode.Should().Be(HttpStatusCode.Created);
        var a = await LeerAsync<AlbaranDto>(r);
        r.Headers.Location!.ToString().Should().Be($"/compras/albaranes/{a.Id}");
        (a.Estado, a.ProveedorTexto, a.ProveedorNif, a.PedidoId).Should().Be(("PendienteFacturar", "Cartonajes del Sur SL", "B12345674", (Guid?)null));
        a.Pedidos.Select(p => p.NumeroCompleto).Should().Equal(primero.NumeroCompleto, segundo.NumeroCompleto);
        a.Lineas.Select(l => (l.Cantidad, l.PrecioUnitario, l.PedidoNumero, l.PendientePedido)).Should().Equal((60m, 2m, primero.NumeroCompleto, 40m), (5m, 9m, primero.NumeroCompleto, 0m), (50m, 1.8m, segundo.NumeroCompleto, 0m));
        (a.NetoLineas, a.Totales!.Iva, a.Totales.Total).Should().Be((255m, 53.55m, 308.55m));
        (a.FormaPagoProveedor, a.Bultos, a.PesoKg, a.NotasInternas).Should().Be(("Transferencia 30 días", 6, 412.5m, "Un palé llega roto"));
        (await StockAsync(c, caja)).Should().Be(110m);
        (await VerPedidoAsync(c, primero.Id)).Lineas.Select(l => l.CantidadRecibida).Should().Equal(60m, 5m);
        (await VerPedidoAsync(c, segundo.Id)).Situacion.Should().Be("Recibido");

        // Cada pedido enseña solo lo suyo.
        (await c.GetFromJsonAsync<List<AlbaranDto>>($"/compras/pedidos/{segundo.Id}/albaranes"))!.Single().Lineas.Should().ContainSingle().Which.Cantidad.Should().Be(50m);

        await ProblemaAsync(await EnviarAsync(c, new { Lineas = new[] { new { LineaPedidoId = primero.Lineas[0].Id, Cantidad = 1m }, new { LineaPedidoId = ajeno.Lineas[0].Id, Cantidad = 1m } } }), HttpStatusCode.BadRequest,
            "albaran.varios_proveedores");
        await ProblemaAsync(await EnviarAsync(c, new { Lineas = Array.Empty<object>() }), HttpStatusCode.BadRequest, "albaran.sin_lineas");
        await ProblemaAsync(await EnviarAsync(c, new { Lineas = new[] { new { LineaPedidoId = Guid.NewGuid(), Cantidad = 1m } } }), HttpStatusCode.BadRequest, "pedido.linea_desconocida");
    }

    [Fact]
    public async Task Sin_pedido_lleva_lo_habitual_del_proveedor_su_precio_y_sus_conceptos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var transportista = await CrearAsync(c, "/transportistas", new { Nombre = "Transportes Turia" });
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Films del Norte SL", Incoterm = "DAP", Portes = "Pagados", TransportistaHabitualId = transportista });
        var almacen = await AlmacenAsync(c, "Central");
        var film = await ArticuloAsync(c, "Film", 4m);
        (await c.PostAsJsonAsync("/parametros/conceptos-compra", new { Ambito = "Proveedor", ProveedorDestinoId = proveedor, Concepto = "Portes", Calculo = "Importe", Valor = 30m, Destino = "Aparte", EnCoste = true, Orden = 1 }))
            .IsSuccessStatusCode.Should().BeTrue();

        var previsto = await LeerAsync<PrevistoDto>(await c.PostAsJsonAsync("/compras/albaranes/calcular", new { ProveedorId = proveedor, Lineas = new[] { new { ProductoId = film, Cantidad = 10m } } }));
        var a = await AlbaranAsync(c, new { ProveedorId = proveedor, AlmacenId = almacen, Lineas = new[] { new { ProductoId = film, Cantidad = 10m } } });

        (a.Incoterm, a.Portes, a.TransportistaNombre, a.AlmacenNombre).Should().Be(("DAP", "Pagados", "Transportes Turia", "Central"));
        a.Pedidos.Should().BeEmpty();
        var linea = a.Lineas.Should().ContainSingle().Subject;
        (linea.Descripcion, linea.PrecioUnitario, linea.CosteUnitario, linea.CodigoIva, linea.LineaPedidoId).Should().Be(("Film", 4m, 7m, "IVA21", (Guid?)null));
        a.Conceptos.Should().ContainSingle().Which.Importe.Should().Be(30m);
        (a.NetoLineas, a.Total, a.Totales!.Total).Should().Be((40m, 70m, 84.70m));
        (previsto.NetoLineas, previsto.Totales.Total, previsto.Lineas.Single().CosteUnitario).Should().Be((40m, 84.70m, 7m), "se calcula como se guarda");
        (await MovimientosAsync(c, film)).Single().CosteUnitario.Should().Be(7m);

        // Sin ficha también vale, pero alguien tiene que haberlo enviado.
        (await AlbaranAsync(c, new { ProveedorTexto = "Ferretería de la esquina", AlmacenId = almacen, Lineas = new[] { new { ProductoId = film, Cantidad = 1m, PrecioUnitario = 5m } } })).ProveedorTexto.Should().Be("Ferretería de la esquina");
        await ProblemaAsync(await EnviarAsync(c, new { Lineas = new[] { new { ProductoId = film, Cantidad = 1m } } }), HttpStatusCode.BadRequest, "albaran.proveedor_vacio");
        await ProblemaAsync(await EnviarAsync(c, new { ProveedorId = Guid.NewGuid(), Lineas = new[] { new { ProductoId = film, Cantidad = 1m } } }), HttpStatusCode.BadRequest, "albaran.proveedor_desconocido");
    }

    [Fact]
    public async Task Sin_precio_entra_con_el_coste_estimado_y_al_valorarlo_se_corrige()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ContabilizarAlbaranesAsync(c);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Cooperativa del Valle" });
        await AlmacenAsync(c, "Central");
        var naranja = await ArticuloAsync(c, "Naranja", 0.5m);
        var pedido = await PedidoAsync(c, proveedor, [(naranja, 1000m, 0.5m)]);

        var a = await AlbaranAsync(c, new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 1000m, SinPrecio = true } } });

        (a.Estado, a.Lineas[0].SinPrecio, a.Total).Should().Be(("PendienteValorar", true, 0m));
        (await SaldosAsync(c)).Should().BeEmpty();
        var entrada = (await MovimientosAsync(c, naranja)).Single();
        entrada.CosteEstimado.Should().BeTrue();
        await ProblemaAsync(await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { }), HttpStatusCode.Conflict, "albaran.sin_valorar");

        var valorado = await LeerAsync<AlbaranDto>(await c.PutAsJsonAsync($"/compras/albaranes/{a.Id}", Editar(a, new { a.Lineas[0].Id, Cantidad = 1000m, PrecioUnitario = 0.42m })));

        (valorado.Estado, valorado.Total, valorado.Lineas[0].PrecioPedido).Should().Be(("PendienteFacturar", 420m, 0.5m));
        (await SaldoAsync(c, "4009")).Should().Be(-420m);
        (await StockAsync(c, naranja)).Should().Be(1000m);
        (await MovimientosAsync(c, naranja)).Where(m => !m.Anulado && !m.Anula).Should().ContainSingle().Which.CosteUnitario.Should().Be(0.42m);
    }

    [Fact]
    public async Task Al_corregir_la_cantidad_cambian_el_almacen_el_pedido_y_el_asiento()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ContabilizarAlbaranesAsync(c);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Tornillería Baix SL" });
        var almacen = await AlmacenAsync(c, "Central");
        var (tornillo, tuerca) = (await ArticuloAsync(c, "Tornillo", 0.1m), await ArticuloAsync(c, "Tuerca", 0.2m));
        var pedido = await PedidoAsync(c, proveedor, [(tornillo, 1000m, 0.1m)]);
        var a = await AlbaranAsync(c, new { Fecha = Ayudas.Hoy, Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 1000m } } });
        (await SaldoAsync(c, "4009")).Should().Be(-100m);

        // Eran 900, y venía además una caja de tuercas que no se había pedido.
        var r = await c.PutAsJsonAsync($"/compras/albaranes/{a.Id}", Editar(a, new { a.Lineas[0].Id, Cantidad = 900m }, new { ProductoId = tuerca, Cantidad = 50m, PrecioUnitario = 0.2m }));

        var corregido = await LeerAsync<AlbaranDto>(r);
        corregido.Lineas.Select(l => (l.Cantidad, l.LineaPedidoId is null)).Should().Equal((900m, false), (50m, true));
        (await StockAsync(c, tornillo), await StockAsync(c, tuerca)).Should().Be((900m, 50m));
        (await VerPedidoAsync(c, pedido.Id)).Lineas[0].PendienteRecibir.Should().Be(100m);
        (await SaldoAsync(c, "4009")).Should().Be(-100m, "900 tornillos y 50 tuercas");

        // Si ya ha salido parte, no se puede quitar.
        (await c.PostAsJsonAsync("/inventario/consumo", new { ProductoId = tornillo, AlmacenId = almacen, Cantidad = 500m, SinCentro = true })).IsSuccessStatusCode.Should().BeTrue();
        var no = await c.PutAsJsonAsync($"/compras/albaranes/{a.Id}", Editar(corregido, new { corregido.Lineas[0].Id, Cantidad = 300m }, new { corregido.Lineas[1].Id, Cantidad = 50m }));
        no.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await StockAsync(c, tornillo)).Should().Be(400m);
        (await VerPedidoAsync(c, pedido.Id)).Lineas[0].CantidadRecibida.Should().Be(900m, "no ha cambiado nada");
        (await c.PostAsJsonAsync($"/compras/albaranes/{a.Id}/anular", new { Motivo = "Error" })).StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Los datos y el precio sí: no mueven nada en el almacén.
        var conPrecio = await LeerAsync<AlbaranDto>(await c.PutAsJsonAsync($"/compras/albaranes/{a.Id}",
            new { Referencia = "T-9", a.AlmacenId, Lineas = new object[] { new { corregido.Lineas[0].Id, Cantidad = 900m, PrecioUnitario = 0.11m }, new { corregido.Lineas[1].Id, Cantidad = 50m } } }));
        (conPrecio.Referencia, conPrecio.Total).Should().Be(("T-9", 109m));
        (await StockAsync(c, tornillo)).Should().Be(400m);
        (await SaldoAsync(c, "4009")).Should().Be(-109m);
    }

    [Fact]
    public async Task Se_factura_a_su_precio_y_al_anular_la_factura_vuelve_a_quedar_pendiente()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ContabilizarAlbaranesAsync(c);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Papelera Júcar SL" });
        await AlmacenAsync(c, "Central");
        var papel = await ArticuloAsync(c, "Papel", 3m);
        var pedido = await PedidoAsync(c, proveedor, [(papel, 100m, 3m)]);
        var primero = await AlbaranAsync(c, new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 60m } } });
        var segundo = await AlbaranAsync(c, new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 40m, PrecioUnitario = 2.5m } } });
        (await ListaAsync(c, "porFacturar=true")).Should().Equal(segundo.NumeroCompleto, primero.NumeroCompleto);

        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { NumeroFacturaProveedor = "F-77" })).IsSuccessStatusCode.Should().BeTrue();

        var gasto = (await c.GetFromJsonAsync<List<GastoDto>>("/gastos"))!.Single();
        (gasto.BaseImponible, gasto.CuotaIva).Should().Be((280m, 58.80m));
        var facturado = await VerAsync(c, segundo.Id);
        (facturado.Estado, facturado.GastoIds.Single(), facturado.PuedeCambiarse, facturado.PuedeAnularse).Should().Be(("Facturado", gasto.Id, false, false));
        (await SaldoAsync(c, "4009")).Should().Be(0m);
        (await ListaAsync(c, "porFacturar=true")).Should().BeEmpty();
        await ProblemaAsync(await c.PutAsJsonAsync($"/compras/albaranes/{segundo.Id}", Editar(facturado)), HttpStatusCode.Conflict, "albaran.facturado");
        await ProblemaAsync(await c.PostAsJsonAsync($"/compras/albaranes/{segundo.Id}/anular", new { Motivo = "Error" }), HttpStatusCode.Conflict, "albaran.facturado");

        (await c.PostAsync($"/gastos/{gasto.Id}/anular", null)).IsSuccessStatusCode.Should().BeTrue();

        (await VerAsync(c, primero.Id)).Estado.Should().Be("PendienteFacturar");
        (await ListaAsync(c, "porFacturar=true")).Should().HaveCount(2);
        (await SaldoAsync(c, "4009")).Should().Be(-280m);
        (await VerPedidoAsync(c, pedido.Id)).HayQueFacturar.Should().BeTrue();
    }

    [Fact]
    public async Task Si_la_factura_llego_antes_la_mercancia_entra_ya_facturada()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ContabilizarAlbaranesAsync(c);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Maquinaria Vinalopó SL" });
        await AlmacenAsync(c, "Central");
        var sierra = await ArticuloAsync(c, "Sierra", 200m);
        var pedido = await PedidoAsync(c, proveedor, [(sierra, 4m, 200m)]);
        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { NumeroFacturaProveedor = "M-1" })).IsSuccessStatusCode.Should().BeTrue();
        var antes = await SaldosAsync(c);

        var a = await AlbaranAsync(c, new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 3m } } });

        (a.Estado, a.ConFactura, a.PuedeAnularse).Should().Be(("Facturado", true, true));
        (await SaldosAsync(c)).Should().BeEquivalentTo(antes, "ya lo contabilizó la factura");
        (await StockAsync(c, sierra)).Should().Be(3m);
        (await ListaAsync(c, "porFacturar=true")).Should().BeEmpty();

        // Si esa factura se anula, lo recibido queda por facturar y se contabiliza ahora.
        var gasto = (await c.GetFromJsonAsync<List<GastoDto>>("/gastos"))!.Single();
        (await c.PostAsync($"/gastos/{gasto.Id}/anular", null)).IsSuccessStatusCode.Should().BeTrue();
        (await VerAsync(c, a.Id)).Estado.Should().Be("PendienteFacturar");
        (await SaldoAsync(c, "4009")).Should().Be(-600m);
    }

    [Fact]
    public async Task Anularlo_saca_la_mercancia_del_almacen_y_el_pedido_vuelve_a_esperarla()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ContabilizarAlbaranesAsync(c);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Zumos de la Ribera SL" });
        await AlmacenAsync(c, "Central");
        var zumo = await ArticuloAsync(c, "Zumo", 1m, "Lote");
        var pedido = await PedidoAsync(c, proveedor, [(zumo, 100m, 1m)]);
        var a = await AlbaranAsync(c, new { Referencia = "Z-10", Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 80m, Lotes = new[] { new { Codigo = "L-501", Cantidad = 50m }, new { Codigo = "L-502", Cantidad = 30m } } } } });
        a.Lineas[0].Lotes.Select(l => (l.Codigo, l.Cantidad)).Should().Equal(("L-501", 50m), ("L-502", 30m));
        foreach (var texto in new[] { "l-502", "Z-10", "ribera", "zumo", pedido.NumeroCompleto, a.NumeroCompleto })
        {
            (await ListaAsync(c, $"texto={Uri.EscapeDataString(texto)}")).Should().Equal([a.NumeroCompleto], texto);
        }

        (await ListaAsync(c, "texto=L-9")).Should().BeEmpty();
        await ProblemaAsync(await c.PostAsJsonAsync($"/compras/albaranes/{a.Id}/anular", new { Motivo = " " }), HttpStatusCode.BadRequest, "albaran.sin_motivo");

        var anulado = await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync($"/compras/albaranes/{a.Id}/anular", new { Motivo = "Se registró dos veces" }));

        (anulado.Estado, anulado.MotivoCierre, anulado.PuedeCambiarse, anulado.PuedeAnularse).Should().Be(("Anulado", "Se registró dos veces", false, false));
        (await StockAsync(c, zumo)).Should().Be(0m);
        var suyo = await VerPedidoAsync(c, pedido.Id);
        (suyo.Situacion, suyo.Lineas[0].PendienteRecibir).Should().Be(("Confirmado", 100m));
        (await SaldosAsync(c)).Should().BeEmpty();
        await ProblemaAsync(await c.PostAsJsonAsync($"/compras/albaranes/{a.Id}/anular", new { Motivo = "Otra vez" }), HttpStatusCode.Conflict, "albaran.anulado");

        // Se puede volver a recibir, con otro número.
        var otro = await AlbaranAsync(c, new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 100m, Lotes = new[] { new { Codigo = "L-501" } } } } });
        otro.NumeroCompleto.Should().NotBe(a.NumeroCompleto);
        (await StockAsync(c, zumo)).Should().Be(100m);
        (await ListaAsync(c, "estado=Anulado")).Should().Equal(a.NumeroCompleto);
    }

    [Fact]
    public async Task Lo_que_el_proveedor_no_va_a_cobrar_se_cierra_sin_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ContabilizarAlbaranesAsync(c);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Semillas Segura SL" });
        await AlmacenAsync(c, "Central");
        var semilla = await ArticuloAsync(c, "Semilla", 10m);
        var pedido = await PedidoAsync(c, proveedor, [(semilla, 5m, 10m)]);
        var a = await AlbaranAsync(c, new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 5m } } });

        var cerrado = await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync($"/compras/albaranes/{a.Id}/cerrar", new { Motivo = "Reposición en garantía" }));

        (cerrado.Estado, cerrado.MotivoCierre).Should().Be(("SinFactura", "Reposición en garantía"));
        (await StockAsync(c, semilla)).Should().Be(5m);
        (await SaldoAsync(c, "4009")).Should().Be(0m);
        var suyo = await VerPedidoAsync(c, pedido.Id);
        (suyo.HayQueFacturar, suyo.Situacion).Should().Be((false, "SinFactura"));
        await ProblemaAsync(await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { }), HttpStatusCode.Conflict, "pedido.nada_que_facturar");
        await ProblemaAsync(await c.PutAsJsonAsync($"/compras/albaranes/{a.Id}", Editar(a)), HttpStatusCode.Conflict, "albaran.cerrado");

        (await LeerAsync<AlbaranDto>(await c.PostAsync($"/compras/albaranes/{a.Id}/reabrir", null))).Estado.Should().Be("PendienteFacturar");
        (await SaldoAsync(c, "4009")).Should().Be(-50m);
        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { })).IsSuccessStatusCode.Should().BeTrue();
        (await VerAsync(c, a.Id)).Estado.Should().Be("Facturado");
        await ProblemaAsync(await c.PostAsync($"/compras/albaranes/{a.Id}/reabrir", null), HttpStatusCode.Conflict, "albaran.no_cerrado");
    }

    [Fact]
    public async Task De_mas_solo_se_recibe_lo_que_admite_la_empresa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Áridos del Turia SL" });
        await AlmacenAsync(c, "Central");
        var grava = await ArticuloAsync(c, "Grava", 1m);
        var pedido = await PedidoAsync(c, proveedor, [(grava, 1000m, 1m)]);
        Task<HttpResponseMessage> Recibir(decimal cantidad) => EnviarAsync(c, new { Referencia = "G-5", Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = cantidad } } });
        await ProblemaAsync(await Recibir(1010m), HttpStatusCode.BadRequest, "pedido.sobre_recepcion");

        (await c.PutAsJsonAsync("/parametros/ajustes", new[] { new { Clave = "compras.exceso_recepcion", Ambito = "empresa", Valor = "5" } })).IsSuccessStatusCode.Should().BeTrue();
        await ProblemaAsync(await Recibir(1051m), HttpStatusCode.BadRequest, "pedido.sobre_recepcion");
        var r = await Recibir(1030m);

        Avisos(r).Should().Contain(x => x.Contains("recibidas 1.030 de 1.000 pedidas"));
        var a = await LeerAsync<AlbaranDto>(r);
        a.Total.Should().Be(1030m);
        (await VerPedidoAsync(c, pedido.Id)).Lineas[0].PendienteRecibir.Should().Be(0m);

        // Se factura todo lo recibido.
        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { })).IsSuccessStatusCode.Should().BeTrue();
        (await c.GetFromJsonAsync<List<GastoDto>>("/gastos"))!.Single().BaseImponible.Should().Be(1030m);

        // El mismo número del proveedor otra vez: se avisa.
        var repetido = await EnviarAsync(c, new { ProveedorId = proveedor, Referencia = " g-5 ", Lineas = new[] { new { ProductoId = grava, Cantidad = 1m, PrecioUnitario = 1m } } });
        repetido.StatusCode.Should().Be(HttpStatusCode.Created);
        Avisos(repetido).Should().Contain(x => x.Contains(a.NumeroCompleto) && x.Contains("duplicado"));
    }

    [Fact]
    public async Task Con_el_periodo_cerrado_cambian_el_precio_y_los_datos_pero_no_la_mercancia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Abonos Marina SL" });
        await AlmacenAsync(c, "Central");
        var abono = await ArticuloAsync(c, "Abono", 6m);
        var ayer = Ayudas.Hoy.AddDays(-1);
        var pedido = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorId = proveedor, Fecha = ayer, Confirmar = true, Lineas = new[] { new { ProductoId = abono, Descripcion = "Abono", Cantidad = 20m, PrecioUnitario = 6m } } }));
        var a = await AlbaranAsync(c, new { Fecha = ayer, Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 10m } } });
        (await c.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "AlbaranCompra", Fecha = ayer } })).IsSuccessStatusCode.Should().BeTrue();

        (await LeerAsync<AlbaranDto>(await c.PutAsJsonAsync($"/compras/albaranes/{a.Id}", new { Referencia = "M-3", a.AlmacenId, Lineas = new[] { new { a.Lineas[0].Id, Cantidad = 10m, PrecioUnitario = 5m } } }))).Total.Should().Be(50m);
        await ProblemaAsync(await c.PutAsJsonAsync($"/compras/albaranes/{a.Id}", Editar(a, new { a.Lineas[0].Id, Cantidad = 9m })), HttpStatusCode.Conflict, "albaran.periodo_bloqueado");
        await ProblemaAsync(await c.PostAsJsonAsync($"/compras/albaranes/{a.Id}/anular", new { Motivo = "Error" }), HttpStatusCode.Conflict, "albaran.periodo_bloqueado");
        await ProblemaAsync(await EnviarAsync(c, new { Fecha = ayer, Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 1m } } }), HttpStatusCode.BadRequest, "albaran.periodo_bloqueado");
        (await StockAsync(c, abono)).Should().Be(10m);
        (await VerPedidoAsync(c, pedido.Id)).Lineas[0].CantidadRecibida.Should().Be(10m);
    }

    [Fact]
    public async Task Lo_que_cobra_un_transportista_por_un_albaran_sale_en_los_conceptos_por_acreedor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Hortofrutícola Segura SL" });
        var vega = await CrearAsync(c, "/proveedores", new { Nombre = "Transportes Vega" });
        await AlmacenAsync(c, "Central");
        var tomate = await ArticuloAsync(c, "Tomate", 1m);
        var pedido = await PedidoAsync(c, proveedor, [(tomate, 100m, 1m)], [new { Concepto = "Seguro", Calculo = "Importe", Valor = 10m, Destino = "SoloCoste", CodigoIva = "IVA21", AcreedorId = vega }]);

        var a = await AlbaranAsync(c, new
        {
            Conceptos = new[] { new { Concepto = "Flete", Calculo = "Importe", Valor = 25m, Destino = "SoloCoste", CodigoIva = "IVA21", AcreedorId = vega } },
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 50m } },
        });

        // 1 € del pedido, 0,10 € de su seguro y 0,50 € del flete de esta entrega.
        a.Lineas[0].CosteUnitario.Should().Be(1.6m);
        a.Lineas[0].Conceptos.Select(x => (x.Concepto, x.Heredado)).Should().BeEquivalentTo([("Seguro", true), ("Flete", false)]);
        a.Total.Should().Be(50m, "no los cobra el proveedor");
        var informe = (await c.GetFromJsonAsync<InformeAcreedorDto>("/informes/cargos-acreedor?situacion=Compras"))!;
        informe.Acreedores.Single().Cargos.Select(x => (x.Concepto, x.Documento, x.Importe)).Should().BeEquivalentTo([("Seguro", a.NumeroCompleto, 5m), ("Flete", a.NumeroCompleto, 25m)]);

        (await c.PostAsJsonAsync($"/compras/albaranes/{a.Id}/anular", new { Motivo = "No llegó" })).IsSuccessStatusCode.Should().BeTrue();
        (await c.GetFromJsonAsync<InformeAcreedorDto>("/informes/cargos-acreedor?situacion=Compras"))!.Acreedores.Should().BeEmpty();
    }

    [Fact]
    public async Task Va_en_la_divisa_de_sus_pedidos_y_con_su_cambio()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Midwest Seeds Inc", Pais = "US", Divisa = "USD" });
        await AlmacenAsync(c, "Central");
        var maiz = await ArticuloAsync(c, "Maíz", 2m);
        var pedido = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/compras/pedidos",
            new { ProveedorId = proveedor, Cambio = 1.25m, Confirmar = true, Lineas = new[] { new { ProductoId = maiz, Descripcion = "Maíz", Cantidad = 100m, PrecioUnitario = 2.5m } } }));

        var a = await AlbaranAsync(c, new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 100m } } });

        (a.Divisa, a.Cambio, a.Total, a.TotalEnEuros).Should().Be(("USD", 1.25m, 250m, 200m));
        (await MovimientosAsync(c, maiz)).Single().CosteUnitario.Should().Be(2m);
        var lista = (await c.GetFromJsonAsync<ListaDto>("/compras/albaranes"))!.Albaranes.Single();
        (lista.Base, lista.PorFacturar).Should().Be((200m, 200m));

        var a120 = await LeerAsync<AlbaranDto>(await c.PutAsJsonAsync($"/compras/albaranes/{a.Id}", new { a.AlmacenId, Cambio = 1.2m, Lineas = new[] { new { a.Lineas[0].Id, Cantidad = 100m } } }));
        a120.TotalEnEuros.Should().Be(208.33m);
        (await MovimientosAsync(c, maiz)).Where(m => !m.Anulado && !m.Anula).Single().CosteUnitario.Should().Be(2.0833m);
    }

    [Fact]
    public async Task Los_de_otra_empresa_no_se_ven_ni_se_tocan()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await AlbaranAsync(c, new { ProveedorTexto = "Uno", Lineas = new[] { new { Descripcion = "Material", Cantidad = 1m, PrecioUnitario = 5m, CodigoIva = "IVA21" } } });
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        await ProblemaAsync(await otra.GetAsync($"/compras/albaranes/{a.Id}"), HttpStatusCode.NotFound, "albaran.no_encontrado");
        await ProblemaAsync(await otra.PutAsJsonAsync($"/compras/albaranes/{a.Id}", new { }), HttpStatusCode.NotFound, "albaran.no_encontrado");
        await ProblemaAsync(await otra.PostAsJsonAsync($"/compras/albaranes/{a.Id}/anular", new { Motivo = "x" }), HttpStatusCode.NotFound, "albaran.no_encontrado");
        await ProblemaAsync(await otra.PostAsJsonAsync($"/compras/albaranes/{a.Id}/cerrar", new { Motivo = "x" }), HttpStatusCode.NotFound, "albaran.no_encontrado");
        (await ListaAsync(otra, "")).Should().BeEmpty();
    }
}
