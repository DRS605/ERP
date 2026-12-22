using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// El pedido de compra toma la unidad, el precio de su tramo, los descuentos y la referencia de las condiciones del proveedor, y
/// al recibirlo quedan anotados la última compra y, si se pactó otro, el precio nuevo.
/// </summary>
public sealed class PreciosPedidoCompraTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public PreciosPedidoCompraTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record LineaResp(Guid Id, Guid? ProductoId, decimal Cantidad, string? Unidad, decimal FactorUnidad, decimal PrecioUnitario, decimal Descuento, decimal Descuento2, decimal Importe,
        string? ReferenciaProveedor);
    private sealed record PedidoResp(Guid Id, string ProveedorTexto, decimal Total, List<LineaResp> Lineas);
    private sealed record PropuestaResp(string? Referencia, string Unidad, decimal Factor, decimal Precio, decimal Descuento, decimal Descuento2, decimal PrecioNeto, string Origen, string? Divisa,
        bool FaltaCambio, decimal TramoDesde, string UnidadPedido, decimal CantidadMinima, decimal Multiplo, int PlazoEntregaDias);
    private sealed record UltimaCompraResp(DateOnly Fecha, decimal Cantidad, decimal Precio, string? Documento);
    private sealed record PrecioResp(DateOnly Desde, decimal CantidadDesde, decimal Precio, decimal Descuento, decimal Descuento2, bool Vigente, string Origen, string? Documento);
    private sealed record ProvResp(Guid ProveedorId, string? ReferenciaProveedor, string UnidadPedido, string UnidadPrecio, List<PrecioResp> Precios, decimal? PrecioCompra, UltimaCompraResp? UltimaCompra);
    private sealed record CambioResp(Guid ProductoId, string Articulo, string Unidad, decimal? Anterior, decimal Nuevo);
    private sealed record CambiosResp(bool Actualizar, List<CambioResp> Cambios);
    private sealed record ProductoResp(decimal PrecioCompra);
    private sealed record HistoricoResp(decimal PrecioVenta, decimal PrecioCompra);
    private sealed record OfertaResp(Guid ProveedorId, string Nombre, bool Habitual, string? Referencia, string Unidad, decimal Cantidad, decimal Precio, bool DeFicha, int PlazoEntregaDias);
    private sealed record NecesidadResp(Guid ProductoId, decimal AComprar, Guid? ProveedorHabitualId, Guid? ProveedorId, string? ProveedorNombre, string UnidadCompra, decimal CantidadCompra,
        decimal PrecioUnidadCompra, decimal PrecioCompra, List<OfertaResp> Ofertas, string? Aviso);
    private sealed record EncargosResp(List<PedidoResp> Pedidos, List<NecesidadResp> SinProveedor, List<string> Errores);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> ProveedorAsync(HttpClient c, string nombre) => (await LeerAsync<IdResp>(await c.PostAsJsonAsync("/proveedores", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif() }))).Id;

    // Papel que se compra en cajas de 5 paquetes, a 4 € el paquete según su ficha.
    private static async Task<Guid> PapelAsync(HttpClient c, Guid? habitual = null) => (await LeerAsync<IdResp>(await c.PostAsJsonAsync("/productos", new
    {
        Nombre = "Papel A4", PrecioUnitario = 6m, PrecioCompra = 4m, CodigoIva = "IVA21", Tipo = "Bien", Unidad = "paquete", UnidadCompra = "caja", FactorCompra = 5m, ProveedorHabitualId = habitual,
    }))).Id;

    private static async Task CondicionesAsync(HttpClient c, Guid articulo, params object[] proveedores) =>
        (await c.PutAsJsonAsync($"/productos/{articulo}/proveedores", new { Proveedores = proveedores })).StatusCode.Should().Be(HttpStatusCode.OK);

    private static async Task<PedidoResp> PedirAsync(HttpClient c, Guid proveedor, object linea, string? fecha = null) =>
        await LeerAsync<PedidoResp>(await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorId = proveedor, Fecha = fecha, Lineas = new[] { linea } }));

    private static async Task RecibirAsync(HttpClient c, PedidoResp pedido, decimal cantidad, bool? actualizar = null, string? fecha = null)
    {
        (await c.PostAsync($"/compras/pedidos/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", new { ActualizarPrecios = actualizar, Fecha = fecha, Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = cantidad } } }))
            .StatusCode.Should().Be(HttpStatusCode.Created);
    }

    private static async Task<ProvResp> CondicionesDeAsync(HttpClient c, Guid articulo, Guid proveedor) =>
        (await c.GetFromJsonAsync<List<ProvResp>>($"/productos/{articulo}/proveedores"))!.Single(p => p.ProveedorId == proveedor);

    private static async Task AjusteAsync(HttpClient c, string clave, string valor) =>
        (await c.PutAsJsonAsync("/parametros/ajustes", new[] { new { Clave = clave, Valor = valor, Ambito = "Empresa" } })).IsSuccessStatusCode.Should().BeTrue();

    [Fact]
    public async Task Sin_precio_la_linea_toma_el_del_tramo_con_sus_descuentos_y_la_referencia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c, "Papelera SL");
        var papel = await PapelAsync(c);
        await CondicionesAsync(c, papel, new
        {
            ProveedorId = proveedor, ReferenciaProveedor = "PA-80", UnidadPedido = "caja", UnidadPrecio = "paquete", PrecioPor = 100m, CantidadMinima = 2m, Multiplo = 2m, PlazoEntregaDias = 4,
            Precios = new object[]
            {
                new { Desde = "2026-01-01", Precio = 360m, Descuento = 10m, Descuento2 = 5m },
                new { Desde = "2026-01-01", CantidadDesde = 20m, Precio = 300m },
            },
        });

        // 360 € cada 100 paquetes son 18 € la caja de 5.
        var pocas = await PedirAsync(c, proveedor, new { ProductoId = papel, Descripcion = "Papel A4", Cantidad = 4m }, "2026-05-01");
        var l = pocas.Lineas.Single();
        (l.Unidad, l.FactorUnidad, l.PrecioUnitario, l.Descuento, l.Descuento2, l.ReferenciaProveedor).Should().Be(("caja", 5m, 18m, 10m, 5m, "PA-80"));
        l.Importe.Should().Be(61.56m); // 4 × 18 × 0,90 × 0,95

        // Con el tramo de 20 cajas, aunque se pida en paquetes.
        var muchas = (await PedirAsync(c, proveedor, new { ProductoId = papel, Descripcion = "Papel A4", Cantidad = 100m, Unidad = "paquete" }, "2026-05-01")).Lineas.Single();
        (muchas.Unidad, muchas.PrecioUnitario, muchas.Descuento).Should().Be(("paquete", 3m, 0m));

        // Lo que se escribe manda; el descuento de la tarifa no se suma a un precio pactado.
        var pactado = (await PedirAsync(c, proveedor, new { ProductoId = papel, Descripcion = "Papel A4", Cantidad = 4m, PrecioUnitario = 15m, ReferenciaProveedor = "" })).Lineas.Single();
        (pactado.PrecioUnitario, pactado.Descuento, pactado.ReferenciaProveedor).Should().Be((15m, 0m, null));

        // Antes de que empiece su tarifa, el precio de la ficha.
        var antes = (await PedirAsync(c, proveedor, new { ProductoId = papel, Descripcion = "Papel A4", Cantidad = 4m }, "2025-12-31")).Lineas.Single();
        (antes.Unidad, antes.PrecioUnitario, antes.Descuento, antes.ReferenciaProveedor).Should().Be(("caja", 20m, 0m, "PA-80"));

        var propuesta = (await c.GetFromJsonAsync<PropuestaResp>($"/compras/precio?productoId={papel}&proveedorId={proveedor}&cantidad=4&fecha=2026-05-01"))!;
        propuesta.Should().Be(new PropuestaResp("PA-80", "caja", 5m, 18m, 10m, 5m, 15.39m, "Proveedor", null, false, 0m, "caja", 2m, 2m, 4));
        (await c.GetAsync($"/compras/precio?productoId={papel}&unidad=saco")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await c.GetAsync($"/compras/precio?productoId={Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Un_precio_en_otra_divisa_se_propone_en_euros_y_sin_cambio_se_usa_el_de_la_ficha()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c, "Paper Inc");
        var papel = await PapelAsync(c);
        await CondicionesAsync(c, papel, new { ProveedorId = proveedor, UnidadPrecio = "caja", Divisa = "USD", Precios = new[] { new { Desde = "2026-01-01", Precio = 20m } } });
        var url = $"/compras/precio?productoId={papel}&proveedorId={proveedor}&cantidad=1&fecha=2026-05-01";

        var sinCambio = (await c.GetFromJsonAsync<PropuestaResp>(url))!;
        (sinCambio.Precio, sinCambio.Origen, sinCambio.Divisa, sinCambio.FaltaCambio).Should().Be((20m, "Ficha", "USD", true)); // 4 € × 5

        (await c.PostAsJsonAsync("/tipos-cambio", new { Divisa = "USD", Fecha = "2026-01-01", TasaEur = 0.90m })).IsSuccessStatusCode.Should().BeTrue();
        var conCambio = (await c.GetFromJsonAsync<PropuestaResp>(url))!;
        (conCambio.Precio, conCambio.Origen, conCambio.FaltaCambio).Should().Be((18m, "Proveedor", false));

        // El pedido va en euros: su precio no se escribe en la tarifa en dólares, pero la compra queda anotada.
        await RecibirAsync(c, await PedirAsync(c, proveedor, new { ProductoId = papel, Descripcion = "Papel A4", Cantidad = 1m, PrecioUnitario = 15m }), 1m);
        var suyas = await CondicionesDeAsync(c, papel, proveedor);
        suyas.Precios.Should().ContainSingle().Which.Precio.Should().Be(20m);
        suyas.UltimaCompra!.Precio.Should().Be(3m);
    }

    [Fact]
    public async Task Al_recibir_a_otro_precio_el_nuevo_queda_como_el_del_proveedor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c, "Papelera SL");
        var papel = await PapelAsync(c, proveedor);
        await CondicionesAsync(c, papel, new { ProveedorId = proveedor, UnidadPrecio = "paquete", PrecioPor = 100m, Precios = new[] { new { Desde = "2026-01-01", Precio = 360m, Descuento = 10m } } });

        var pedido = await PedirAsync(c, proveedor, new { ProductoId = papel, Descripcion = "Papel A4", Cantidad = 10m, Unidad = "caja", PrecioUnitario = 17m, Descuento = 20m }, "2026-05-01");
        var cambios = (await c.GetFromJsonAsync<CambiosResp>($"/compras/pedidos/{pedido.Id}/cambios-precio"))!;
        cambios.Actualizar.Should().BeTrue();
        cambios.Cambios.Should().Equal(new CambioResp(papel, "Papel A4", "caja", 16.2m, 13.6m));

        await RecibirAsync(c, pedido, 6m, fecha: "2026-05-10");
        var suyas = await CondicionesDeAsync(c, papel, proveedor);
        suyas.Precios.Should().HaveCount(2);
        var nuevo = suyas.Precios[0];
        // 17 € la caja de 5 son 340 € cada 100 paquetes, desde el día en que se pidió.
        (nuevo.Desde, nuevo.Precio, nuevo.Descuento, nuevo.Vigente, nuevo.Origen).Should().Be((new DateOnly(2026, 5, 1), 340m, 20m, true, "Albaran"));
        nuevo.Documento.Should().StartWith("Albarán ");
        suyas.UltimaCompra.Should().Be(new UltimaCompraResp(new DateOnly(2026, 5, 10), 30m, 2.72m, nuevo.Documento));

        // La ficha no cambia si la empresa no lo pide, y lo que falta por recibir ya no trae ningún cambio.
        (await c.GetFromJsonAsync<ProductoResp>($"/productos/{papel}"))!.PrecioCompra.Should().Be(4m);
        (await c.GetFromJsonAsync<CambiosResp>($"/compras/pedidos/{pedido.Id}/cambios-precio"))!.Cambios.Should().BeEmpty();
    }

    [Fact]
    public async Task En_la_recepcion_se_puede_no_cambiar_el_precio_y_el_ajuste_decide_si_no_se_dice()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c, "Papelera SL");
        var papel = await PapelAsync(c, proveedor);
        await CondicionesAsync(c, papel, new { ProveedorId = proveedor, Precios = new[] { new { Desde = "2026-01-01", Precio = 3.5m } } });
        object Linea(decimal precio) => new { ProductoId = papel, Descripcion = "Papel A4", Cantidad = 2m, Unidad = "caja", PrecioUnitario = precio };

        await RecibirAsync(c, await PedirAsync(c, proveedor, Linea(15m)), 2m, actualizar: false);
        var suyas = await CondicionesDeAsync(c, papel, proveedor);
        suyas.Precios.Should().ContainSingle();
        suyas.UltimaCompra!.Precio.Should().Be(3m);

        await AjusteAsync(c, "compras.precio_proveedor_al_recibir", "false");
        await RecibirAsync(c, await PedirAsync(c, proveedor, Linea(15m)), 2m);
        (await CondicionesDeAsync(c, papel, proveedor)).Precios.Should().ContainSingle();

        // Con el coste de la ficha activado, pasa a ser el de lo recibido, y queda en su histórico.
        await AjusteAsync(c, "compras.coste_ficha_al_recibir", "true");
        await RecibirAsync(c, await PedirAsync(c, proveedor, Linea(16m)), 2m);
        (await c.GetFromJsonAsync<ProductoResp>($"/productos/{papel}"))!.PrecioCompra.Should().Be(3.2m);
        (await c.GetFromJsonAsync<List<HistoricoResp>>($"/productos/{papel}/precios"))![0].PrecioCompra.Should().Be(3.2m);
    }

    [Fact]
    public async Task Comprar_a_un_proveedor_nuevo_le_crea_condiciones_en_el_articulo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c, "Ocasional SL");
        var papel = await PapelAsync(c);

        // Comprado sin cargo no hay precio que apuntar.
        await RecibirAsync(c, await PedirAsync(c, proveedor, new { ProductoId = papel, Descripcion = "Papel A4", Cantidad = 1m, PrecioUnitario = 18m, Descuento = 100m }), 1m);
        (await c.GetFromJsonAsync<List<ProvResp>>($"/productos/{papel}/proveedores"))!.Should().BeEmpty();

        await RecibirAsync(c, await PedirAsync(c, proveedor, new { ProductoId = papel, Descripcion = "Papel A4", Cantidad = 1m, PrecioUnitario = 18m, ReferenciaProveedor = "OC-1" }), 1m);
        var suyas = await CondicionesDeAsync(c, papel, proveedor);
        (suyas.ReferenciaProveedor, suyas.UnidadPedido, suyas.UnidadPrecio, suyas.PrecioCompra).Should().Be(("OC-1", "caja", "caja", 3.6m));
    }

    private static async Task DemandaAsync(HttpClient c, Guid articulo, decimal cantidad)
    {
        var cliente = (await LeerAsync<IdResp>(await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente SL", NifFiscal = Ayudas.GenerarNif() }))).Id;
        var pedido = (await LeerAsync<IdResp>(await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = cliente, Lineas = new[] { new { ProductoId = articulo, Descripcion = "Papel A4", Cantidad = cantidad, PrecioUnitario = 6m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        }))).Id;
        (await c.PostAsync($"/pedidos-venta/{pedido}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task El_aprovisionamiento_compara_proveedores_y_encarga_al_que_se_elija()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (habitual, barato, rapido) = (await ProveedorAsync(c, "Habitual SL"), await ProveedorAsync(c, "Barato SL"), await ProveedorAsync(c, "Rápido SL"));
        var papel = await PapelAsync(c, habitual);
        await CondicionesAsync(c, papel,
            new { ProveedorId = barato, ReferenciaProveedor = "B-1", UnidadPedido = "caja", CantidadMinima = 10m, PlazoEntregaDias = 9, Precios = new[] { new { Desde = "2026-01-01", Precio = 3m, Descuento = 10m } } },
            new { ProveedorId = rapido, ReferenciaProveedor = "R-1", UnidadPedido = "paquete", CantidadMinima = 0m, PlazoEntregaDias = 1, Precios = new[] { new { Desde = "2026-01-01", Precio = 5m, Descuento = 0m } } });
        await DemandaAsync(c, papel, 12m);

        // El habitual no tiene condiciones: se le pide con las de la ficha, 3 cajas de 5 a 20 €.
        var n = (await c.GetFromJsonAsync<List<NecesidadResp>>("/compras/necesidades-venta"))!.Single();
        (n.ProveedorId, n.UnidadCompra, n.CantidadCompra, n.PrecioUnidadCompra).Should().Be((habitual, "caja", 3m, 20m));
        n.Ofertas.Select(o => (o.Nombre, o.Unidad, o.Cantidad, o.Precio, o.DeFicha)).Should().Equal(
            ("Habitual SL", "caja", 3m, 20m, true), ("Barato SL", "caja", 10m, 13.5m, false), ("Rápido SL", "paquete", 12m, 5m, false));
        (await c.GetFromJsonAsync<List<NecesidadResp>>("/compras/necesidades-venta?criterio=Precio"))!.Single().ProveedorId.Should().Be(barato);
        (await c.GetFromJsonAsync<List<NecesidadResp>>("/compras/necesidades-venta?criterio=Plazo"))!.Single().ProveedorId.Should().Be(rapido);

        (await c.PostAsJsonAsync("/compras/necesidades-venta/generar", new { Encargos = new[] { new { ProductoId = papel, ProveedorId = barato, Cantidad = 0m } } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var hecho = await LeerAsync<EncargosResp>(await c.PostAsJsonAsync("/compras/necesidades-venta/generar", new { Encargos = new[] { new { ProductoId = papel, ProveedorId = barato, Cantidad = 12m } } }));
        hecho.Errores.Should().BeEmpty();
        var linea = hecho.Pedidos.Single().Lineas.Single();
        hecho.Pedidos.Single().ProveedorTexto.Should().Be("Barato SL");
        (linea.Cantidad, linea.Unidad, linea.PrecioUnitario, linea.Descuento, linea.ReferenciaProveedor).Should().Be((12m, "caja", 15m, 10m, "B-1"));
    }

    [Fact]
    public async Task Al_habitual_bloqueado_no_se_le_propone_pedir_y_se_dice_por_que()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (habitual, otro) = (await ProveedorAsync(c, "Bloqueado SL"), await ProveedorAsync(c, "Otro SL"));
        var papel = await PapelAsync(c, habitual);
        await DemandaAsync(c, papel, 5m);
        var sujeto = (await c.GetFromJsonAsync<JsonElement>($"/proveedores/{habitual}")).GetProperty("sujetoId").GetGuid();
        (await c.PostAsJsonAsync($"/sujetos/{sujeto}/bloqueos", new { Proceso = "PedidosCompra", Motivo = "Calidad", Nivel = "Bloqueo" })).IsSuccessStatusCode.Should().BeTrue();

        var n = (await c.GetFromJsonAsync<List<NecesidadResp>>("/compras/necesidades-venta"))!.Single();
        n.ProveedorHabitualId.Should().Be(habitual);
        n.ProveedorId.Should().BeNull();
        n.Aviso.Should().Contain("Calidad");

        // A él no se le puede encargar; a otro sin condiciones, sí, con las de la ficha.
        (await c.PostAsJsonAsync("/compras/necesidades-venta/generar", new { Encargos = new[] { new { ProductoId = papel, ProveedorId = habitual } } })).StatusCode.Should().Be(HttpStatusCode.Conflict);
        var hecho = await LeerAsync<EncargosResp>(await c.PostAsJsonAsync("/compras/necesidades-venta/generar", new { Encargos = new[] { new { ProductoId = papel, ProveedorId = otro } } }));
        var linea = hecho.Pedidos.Single().Lineas.Single();
        (linea.Cantidad, linea.Unidad, linea.PrecioUnitario).Should().Be((1m, "caja", 20m));
    }
}
