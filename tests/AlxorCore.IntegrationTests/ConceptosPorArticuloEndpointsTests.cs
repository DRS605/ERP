using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>C9b: los conceptos adicionales por defecto que se limitan a un artículo o a una familia entran en cada una de sus líneas, en ventas y en compras.</summary>
public sealed class ConceptosPorArticuloEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private const string DeVenta = "/parametros/cargos-defecto";
    private const string DeCompra = "/parametros/conceptos-compra";
    private readonly FabricaApiPruebas _fabrica;

    public ConceptosPorArticuloEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record MaestroDto(Guid Id, string Concepto, string? CodigoIva, Guid? ProductoId, string? ProductoNombre, Guid? FamiliaId, string? FamiliaNombre);
    private sealed record DeSiempreDto(string Concepto, decimal Valor, string? CodigoIva, bool PorDefecto);
    private sealed record CargoDto(string Concepto, decimal Importe, string? CodigoIva, bool PorDefecto, Guid? LineaId);
    private sealed record LineaDto(Guid Id, Guid? ProductoId, string Descripcion, decimal Cantidad, decimal? PrecioUnitario, decimal Base, string? CodigoIva, decimal? CosteUnitario);
    private sealed record PedidoDto(Guid Id, List<LineaDto> Lineas, List<CargoDto> Cargos);
    private sealed record DocumentoDto(Guid Id, decimal BaseImponible, List<LineaDto> Lineas);
    private sealed record CompraDto(Guid Id, List<LineaDto> Lineas, List<CargoDto> Conceptos);
    private sealed record AccesoDto(string Token);
    private sealed record ArticuloPortalDto(Guid Id, decimal Precio);
    private sealed record PeriodicaDto(Guid Id, decimal Total, List<CargoDto>? Cargos);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<T> CrearAsync<T>(HttpClient c, string ruta, object datos) => await LeerAsync<T>(await c.PostAsJsonAsync(ruta, datos));

    private static async Task<Guid> IdAsync(HttpClient c, string ruta, object datos) => (await CrearAsync<IdDto>(c, ruta, datos)).Id;

    private static async Task ProblemaAsync(Task<HttpResponseMessage> peticion, HttpStatusCode estado, string codigo)
    {
        var r = await peticion;
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo.Should().Be(codigo);
    }

    private static List<string> Avisos(HttpResponseMessage r) => r.Headers.TryGetValues("X-Avisos", out var v) ? JsonSerializer.Deserialize<List<string>>(Uri.UnescapeDataString(v.Single()))! : [];

    /// <summary>De 5 kg, al 10 %. Se vende a 10 y se compra a 6.</summary>
    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre, Guid? familia = null, decimal precio = 10m, decimal? kilos = 5m) =>
        IdAsync(c, "/productos", new { Nombre = nombre, PrecioUnitario = precio, PrecioCompra = 6m, CodigoIva = "IVA10", Tipo = "Bien", ControlarStock = false, PesoNeto = kilos, FamiliaId = familia });

    private static object Defecto(string concepto, decimal valor, string calculo = "Importe", string destino = "Aparte", Guid? articulo = null, Guid? familia = null, int orden = 10, string? iva = null, string ambito = "Global") =>
        new { Concepto = concepto, Valor = valor, CodigoIva = iva, Calculo = calculo, Destino = destino, Orden = orden, Ambito = ambito, ProductoId = articulo, FamiliaId = familia };

    /// <summary>Un tomate, de una subfamilia de hortalizas, y una caja que no es de ninguna familia.</summary>
    private static async Task<(Guid Hortalizas, Guid Tomate, Guid Caja)> CatalogoAsync(HttpClient c)
    {
        var hortalizas = await IdAsync(c, "/familias", new { Nombre = "Hortalizas" });
        var tomates = await IdAsync(c, "/familias", new { Nombre = "Tomates", PadreId = hortalizas });
        return (hortalizas, await ArticuloAsync(c, "Tomate rama", tomates), await ArticuloAsync(c, "Caja de cartón", precio: 2m, kilos: null));
    }

    [Fact]
    public async Task En_ventas_entran_en_las_lineas_de_su_articulo_y_llegan_a_la_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (hortalizas, tomate, caja) = await CatalogoAsync(c);
        var cliente = await IdAsync(c, "/clientes", new { Nombre = "Frutas del Turia SL", NifFiscal = Ayudas.GenerarNif() });
        await IdAsync(c, DeVenta, Defecto("Ecotasa", 0.05m, "PorKilo", familia: hortalizas, orden: 10));
        await IdAsync(c, DeVenta, Defecto("Manipulado", 0.5m, "PorUnidad", "EnElPrecio", articulo: tomate, orden: 20));
        await IdAsync(c, DeVenta, Defecto("Portes", 10m, orden: 30, iva: "IVA21"));

        var lista = (await c.GetFromJsonAsync<List<MaestroDto>>(DeVenta))!;
        lista.Select(x => (x.Concepto, x.ProductoNombre, x.FamiliaNombre)).Should().Equal(("Ecotasa", null, "Hortalizas"), ("Manipulado", "Tomate rama", null), ("Portes", null, null));

        // Antes de escribir el documento se sabe cuáles son de cada artículo y cuáles de todo el documento.
        var deCadaUno = (await c.GetFromJsonAsync<Dictionary<Guid, List<DeSiempreDto>>>($"/ventas/cargos/cliente/{cliente}/articulos?articulo={tomate}&articulo={caja}"))!;
        deCadaUno.Should().ContainSingle().Which.Value.Select(x => (x.Concepto, x.PorDefecto)).Should().Equal(("Ecotasa", true), ("Manipulado", true));
        (await c.GetFromJsonAsync<List<DeSiempreDto>>($"/ventas/cargos/cliente/{cliente}"))!.Select(x => x.Concepto).Should().Equal("Portes");

        object[] lineas = [new { ProductoId = tomate, Cantidad = 10m, PrecioUnitario = 10m }, new { ProductoId = caja, Cantidad = 10m, PrecioUnitario = 2m }];
        var directa = await CrearAsync<DocumentoDto>(c, "/facturas", new { ClienteId = cliente, Lineas = lineas });
        directa.Lineas.Select(l => (l.Base, l.CodigoIva)).Should().BeEquivalentTo([(105m, "IVA10"), (20m, "IVA10"), (2.5m, "IVA10"), (10m, "IVA21")], "la ecotasa, con el IVA de su línea");
        directa.BaseImponible.Should().Be(137.5m);

        // El pedido lleva el que entra en el precio; el que va aparte se añade al facturar, sin repetir el otro.
        var pedido = await CrearAsync<PedidoDto>(c, "/pedidos-venta", new { ClienteId = cliente, Lineas = lineas });
        pedido.Lineas.Select(l => l.PrecioUnitario).Should().Equal(10.5m, 2m);
        pedido.Cargos.Should().ContainSingle().Which.Should().Match<CargoDto>(x => x.Concepto == "Manipulado" && x.PorDefecto && x.LineaId == pedido.Lineas[0].Id);
        (await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null)).IsSuccessStatusCode.Should().BeTrue();
        var albaran = await CrearAsync<IdDto>(c, $"/pedidos-venta/{pedido.Id}/entregar", new { Lineas = pedido.Lineas.Select(l => new { LineaPedidoId = l.Id, l.Cantidad }) });
        var suya = await CrearAsync<DocumentoDto>(c, "/albaranes-venta/facturar", new { AlbaranIds = new[] { albaran.Id } });
        suya.Lineas.Select(l => l.Base).Should().BeEquivalentTo([105m, 20m, 2.5m, 10m]);

        // La pantalla manda los suyos: ninguno, o los del artículo de una línea sin escribirlos.
        (await CrearAsync<DocumentoDto>(c, "/facturas", new { ClienteId = cliente, Lineas = lineas, OmitirCargosDefecto = true })).BaseImponible.Should().Be(120m);
        var pedidos = await CrearAsync<DocumentoDto>(c, "/facturas", new { ClienteId = cliente, Lineas = lineas, OmitirCargosDefecto = true, Cargos = new[] { new { Linea = 1, DelArticulo = true }, new { Linea = 2, DelArticulo = true } } });
        pedidos.BaseImponible.Should().Be(127.5m, "los de su línea, y no los de todo el documento");
    }

    [Fact]
    public async Task Llegan_al_portal_del_cliente_y_a_la_factura_periodica()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (hortalizas, tomate, caja) = await CatalogoAsync(c);
        var cliente = await IdAsync(c, "/clientes", new { Nombre = "Frutas del Turia SL", NifFiscal = Ayudas.GenerarNif() });
        await IdAsync(c, DeVenta, Defecto("Manipulado", 0.1m, "PorKilo", "EnElPrecio", familia: hortalizas));

        var acceso = await CrearAsync<AccesoDto>(c, $"/clientes/{cliente}/portal/acceso", new { DiasValidez = 30 });
        using var portal = _fabrica.CreateClient();
        portal.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", acceso.Token);
        var catalogo = (await portal.GetFromJsonAsync<List<ArticuloPortalDto>>("/portal/catalogo"))!.ToDictionary(a => a.Id, a => a.Precio);
        (catalogo[tomate], catalogo[caja]).Should().Be((10.5m, 2m));

        object Periodica(object[]? cargos) => new
        {
            Nombre = "Suministro mensual", ClienteId = cliente, Periodicidad = "Mensual", PrimeraEmision = Ayudas.Hoy.AddDays(1 - Ayudas.Hoy.Day).AddMonths(1), Periodo = "Corriente",
            Lineas = new[] { new { ProductoId = tomate, Cantidad = 10m, PrecioUnitario = 10m } }, Cargos = cargos,
        };
        (await CrearAsync<PeriodicaDto>(c, "/facturas-recurrentes", Periodica(null))).Total.Should().Be(115.5m, "los que tenga la empresa cada vez que se emita");
        var conLosSuyos = await CrearAsync<PeriodicaDto>(c, "/facturas-recurrentes", Periodica([new { Linea = 1, DelArticulo = true }]));
        conLosSuyos.Total.Should().Be(115.5m);
        conLosSuyos.Cargos.Should().ContainSingle().Which.Concepto.Should().Be("Manipulado");
        (await CrearAsync<PeriodicaDto>(c, "/facturas-recurrentes", Periodica([]))).Total.Should().Be(110m);
    }

    [Fact]
    public async Task En_compras_entran_en_cada_linea_y_no_se_repiten_al_recibir_un_pedido()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (hortalizas, tomate, caja) = await CatalogoAsync(c);
        var proveedor = await IdAsync(c, "/proveedores", new { Nombre = "Hortofrutícola del Segura SL", NifFiscal = Ayudas.GenerarNif() });
        await IdAsync(c, DeCompra, Defecto("Selección", 0.1m, "PorKilo", "EnElPrecio", familia: hortalizas, orden: 10));
        await IdAsync(c, DeCompra, Defecto("Palés", 0.2m, "PorKilo", articulo: caja, orden: 15));
        await IdAsync(c, DeCompra, Defecto("Portes", 40m, orden: 20));

        var deCadaUno = (await c.GetFromJsonAsync<Dictionary<Guid, List<DeSiempreDto>>>($"/compras/conceptos/proveedor/{proveedor}/articulos?articulo={tomate}&articulo={caja}"))!;
        (deCadaUno[tomate].Single().Concepto, deCadaUno[caja].Single().Concepto).Should().Be(("Selección", "Palés"));
        (await c.GetFromJsonAsync<List<DeSiempreDto>>($"/compras/conceptos/proveedor/{proveedor}"))!.Select(x => x.Concepto).Should().Equal("Portes");

        object[] lineas = [new { ProductoId = caja, Cantidad = 5m, PrecioUnitario = 2m }, new { ProductoId = tomate, Cantidad = 10m, PrecioUnitario = 6m }];
        var r = await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorId = proveedor, Lineas = lineas, Confirmar = true });
        var pedido = await LeerAsync<CompraDto>(r);
        pedido.Conceptos.Select(x => (x.Concepto, x.LineaId, x.Importe, x.PorDefecto)).Should().Equal(("Selección", pedido.Lineas[1].Id, 5m, true), ("Portes", null, 40m, true));
        pedido.Lineas[1].CosteUnitario.Should().Be(6.5m);
        Avisos(r).Should().Contain(a => a.Contains("Palés") && a.Contains("No se ha aplicado"), "la caja no tiene peso");

        // Un albarán con mercancía del pedido y otra que llega sin pedido: solo se añaden los de esta.
        var albaran = await CrearAsync<CompraDto>(c, "/compras/albaranes", new
        {
            ProveedorId = proveedor,
            Lineas = new object[] { new { LineaPedidoId = pedido.Lineas[1].Id, ProductoId = tomate, Cantidad = 4m }, new { ProductoId = tomate, Cantidad = 2m, PrecioUnitario = 6m } },
        });
        albaran.Conceptos.Where(x => x.Concepto == "Selección").Select(x => (x.LineaId, x.Importe)).Should().Equal([(albaran.Lineas[1].Id, 1m)], "el precio del pedido ya lleva el suyo");
        albaran.Lineas.Select(l => l.CosteUnitario).Should().Equal(6.5m, 6.5m);

        var sinNada = await CrearAsync<CompraDto>(c, "/compras/pedidos", new { ProveedorId = proveedor, Lineas = lineas, Conceptos = Array.Empty<object>(), Confirmar = true });
        sinNada.Conceptos.Should().BeEmpty();
        var soloLosSuyos = await CrearAsync<CompraDto>(c, "/compras/pedidos", new { ProveedorId = proveedor, Lineas = lineas, Conceptos = new[] { new { Linea = 2, DelArticulo = true } }, Confirmar = true });
        soloLosSuyos.Conceptos.Should().ContainSingle().Which.Should().Match<CargoDto>(x => x.Concepto == "Selección" && x.LineaId == soloLosSuyos.Lineas[1].Id);
    }

    [Theory]
    [InlineData(DeVenta)]
    [InlineData(DeCompra)]
    public async Task Se_comprueba_a_que_se_limitan_y_lo_que_usan_no_se_elimina(string maestro)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (hortalizas, tomate, _) = await CatalogoAsync(c);
        Task<HttpResponseMessage> Alta(object datos) => c.PostAsJsonAsync(maestro, datos);

        await ProblemaAsync(Alta(Defecto("Ecotasa", 1m, articulo: tomate, familia: hortalizas)), HttpStatusCode.BadRequest, "cargo.articulo_y_familia");
        await ProblemaAsync(Alta(Defecto("Ecotasa", 1m, articulo: tomate, ambito: "AMano")), HttpStatusCode.BadRequest, "cargo.articulo_a_peticion");
        await ProblemaAsync(Alta(Defecto("Tasa", 1m, destino: "Suplido", familia: hortalizas)), HttpStatusCode.BadRequest, "cargo.suplido_linea");
        await ProblemaAsync(Alta(Defecto("Ecotasa", 1m, articulo: Guid.NewGuid())), HttpStatusCode.BadRequest, "cargo.articulo_no_existe");
        await ProblemaAsync(Alta(Defecto("Ecotasa", 1m, familia: Guid.NewGuid())), HttpStatusCode.BadRequest, "cargo.familia_no_existe");

        var pepino = await ArticuloAsync(c, "Pepino");
        var id = await IdAsync(c, maestro, Defecto("Ecotasa", 1m, articulo: pepino));
        (await c.DeleteAsync($"/productos/{pepino}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await c.PutAsJsonAsync($"{maestro}/{id}", Defecto("Ecotasa", 1m, familia: hortalizas))).IsSuccessStatusCode.Should().BeTrue();
        (await c.GetFromJsonAsync<List<MaestroDto>>(maestro))!.Single().Should().Match<MaestroDto>(x => x.ProductoId == null && x.FamiliaId == hortalizas && x.FamiliaNombre == "Hortalizas");
        (await c.DeleteAsync($"/productos/{pepino}")).IsSuccessStatusCode.Should().BeTrue();
    }
}
