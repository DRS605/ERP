using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>AL2: la lista y la ficha de lotes, la cuarentena y el bloqueo, y la trazabilidad de principio a fin.</summary>
public sealed class LotesYTrazabilidadTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public LotesYTrazabilidadTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record TerceroResp(Guid Id, Guid SujetoId);
    private sealed record ErrorResp(string Codigo, string Title);
    private sealed record BloqueoResp(string Tipo, string Motivo, DateOnly Desde, DateOnly? Hasta, bool Vigente, string? Usuario, string? LevantadoPorNombre, string? Resultado);
    private sealed record LoteResp(Guid Id, Guid ProductoId, string Articulo, string Codigo, DateOnly? Caducidad, string? Origen, string Situacion, BloqueoResp? Bloqueo, decimal Stock, decimal Reservado,
        decimal CosteUnitario, decimal Valor);
    private sealed record ListaResp(List<LoteResp> Lotes, bool HayMas);
    private sealed record SitioResp(string Almacen, decimal Cantidad, string? Retenido);
    private sealed record ReservaResp(decimal Cantidad, string? Lote);
    private sealed record MovimientoResp(string Tipo, decimal Cantidad, decimal Queda, string? Almacen, string? Motivo, string? Referencia);
    private sealed record FichaResp(LoteResp Lote, List<SitioResp> Existencias, List<ReservaResp> Reservas, List<MovimientoResp> Movimientos, List<BloqueoResp> Bloqueos);
    private sealed record EntradaResp(decimal Cantidad, string? Motivo, string? Documento, string? Proveedor, string? SuAlbaran);
    private sealed record PasoResp(int Nivel, string Articulo, string? Lote, Guid? LoteId, string? Origen, decimal Cantidad, string? Documento);
    private sealed record VentaResp(string Articulo, string? Lote, decimal Cantidad, string? TipoDocumento, string? Documento, Guid? ClienteId, string Cliente);
    private sealed record LlevaResp(string Articulo, string? Lote, decimal Cantidad);
    private sealed record ClienteResp(Guid? ClienteId, string Cliente, string? Telefono, string? Email, List<LlevaResp> Lleva, List<string> Documentos);
    private sealed record QuedaResp(Guid LoteId, string Articulo, string Lote, decimal Stock, string? Bloqueo);
    private sealed record BalanceResp(decimal Entrado, decimal Vendido, decimal Usado, decimal Otros, decimal Queda, decimal SinJustificar);
    private sealed record TrazaResp(string Lote, string? Proveedor, string? ProveedorTelefono, string? Retenido, BalanceResp Balance, List<EntradaResp> Entradas, List<PasoResp> HechoCon, List<PasoResp> UsadoEn,
        List<VentaResp> Ventas, List<ClienteResp> Clientes, List<QuedaResp> Queda, bool Cortada);
    private sealed record CaducidadResp(string Lote, bool Servible, string? Retenido, decimal Valor);
    private sealed record FefoResp(string Lote, bool Servible, string? Retenido);
    private sealed record LineaResp(Guid Id);
    private sealed record PedidoResp(Guid Id, List<LineaResp> Lineas);
    private sealed record AlbaranResp(Guid Id, string NumeroCompleto);
    private sealed record FacturaResp(Guid Id, string NumeroCompleto);
    private sealed record ExistenciaResp(decimal Cantidad, string? Lote);

    private static DateOnly Hoy => Ayudas.Hoy;

    private static async Task<T> LeerAsync<T>(Task<HttpResponseMessage> peticion)
    {
        var r = await peticion;
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<ErrorResp> ErrorAsync(Task<HttpResponseMessage> peticion, HttpStatusCode estado = HttpStatusCode.BadRequest)
    {
        var r = await peticion;
        r.StatusCode.Should().Be(estado, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ErrorResp>())!;
    }

    private static async Task<Guid> ArticuloAsync(HttpClient c, string nombre, string seguimiento = "Lote", decimal coste = 2m) =>
        (await LeerAsync<IdResp>(c.PostAsJsonAsync("/productos", new
        {
            Referencia = nombre, Nombre = nombre, PrecioUnitario = 5m, PrecioCompra = coste, CodigoIva = "IVA10", Tipo = "Bien", ControlarStock = true, Seguimiento = seguimiento,
        }))).Id;

    private static async Task<Guid> AlmacenAsync(HttpClient c, string codigo) =>
        (await LeerAsync<IdResp>(c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = codigo, Nombre = codigo }))).Id;

    private static Task<Guid> ClienteAsync(HttpClient c, string nombre, string nif, string? telefono = null) => TerceroAsync(c, "/clientes", nombre, nif, telefono);

    private static async Task<Guid> TerceroAsync(HttpClient c, string ruta, string nombre, string nif, string? telefono)
    {
        var tercero = await LeerAsync<TerceroResp>(c.PostAsJsonAsync(ruta, new { Nombre = nombre, NifFiscal = nif, Email = "compras@ejemplo.es" }));
        if (telefono is not null)
        {
            await LeerAsync<object>(c.PutAsJsonAsync($"/sujetos/{tercero.SujetoId}/contactabilidad", new { Telefono = telefono }));
        }

        return tercero.Id;
    }

    private static Task EntrarAsync(HttpClient c, Guid articulo, Guid almacen, decimal cantidad, string? lote, DateOnly? caducidad = null) =>
        LeerAsync<object>(c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = articulo, AlmacenId = almacen, Cantidad = cantidad, Lote = lote, Caducidad = caducidad, CosteUnitario = 2m }));

    private static async Task<ListaResp> ListaAsync(HttpClient c, string filtro = "") => (await c.GetFromJsonAsync<ListaResp>($"/inventario/lotes?{filtro}"))!;

    private static async Task<Guid> LoteAsync(HttpClient c, string codigo) => (await ListaAsync(c, $"texto={codigo}&agotados=true")).Lotes.Single(l => l.Codigo == codigo).Id;

    private static Task<HttpResponseMessage> BloquearAsync(HttpClient c, string tipo, string? motivo, DateOnly? hasta, params Guid[] lotes) =>
        c.PostAsJsonAsync("/inventario/lotes/bloquear", new { Lotes = lotes, Tipo = tipo, Motivo = motivo, Hasta = hasta });

    private static async Task<List<(string? Lote, decimal Cantidad)>> StockAsync(HttpClient c, Guid articulo) =>
        (await c.GetFromJsonAsync<List<ExistenciaResp>>($"/inventario/stock/producto/{articulo}"))!.Where(e => e.Cantidad != 0m).OrderBy(e => e.Lote, StringComparer.Ordinal)
            .Select(e => (e.Lote, e.Cantidad)).ToList();

    /// <summary>Un pedido confirmado y entregado con su albarán.</summary>
    private static async Task<(Guid Pedido, AlbaranResp Albaran)> EntregarAsync(HttpClient c, Guid cliente, Guid articulo, decimal cantidad)
    {
        var pedido = await LeerAsync<PedidoResp>(c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = cliente, Lineas = new[] { new { ProductoId = articulo, Descripcion = "Género", Cantidad = cantidad, PrecioUnitario = 5m, CodigoIva = "IVA10" } },
        }));
        (await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null)).EnsureSuccessStatusCode();
        await LeerAsync<object>(c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = cantidad } } }));
        return (pedido.Id, (await c.GetFromJsonAsync<List<AlbaranResp>>($"/pedidos-venta/{pedido.Id}/albaranes"))!.Last());
    }

    [Fact]
    public async Task La_lista_dice_lo_que_hay_de_cada_lote_lo_que_vale_y_si_se_puede_servir()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (central, norte) = (await AlmacenAsync(c, "CENTRAL"), await AlmacenAsync(c, "NORTE"));
        var (zumo, vino) = (await ArticuloAsync(c, "Zumo"), await ArticuloAsync(c, "Vino", coste: 3m));
        await EntrarAsync(c, zumo, central, 10m, "Z-1", Hoy.AddDays(40));
        await EntrarAsync(c, zumo, norte, 5m, "Z-1");
        await EntrarAsync(c, zumo, central, 4m, "Z-2", Hoy.AddDays(-1));
        await EntrarAsync(c, vino, norte, 6m, "V-1");
        await EntrarAsync(c, vino, norte, 1m, "V-2");
        await LeerAsync<object>(c.PostAsJsonAsync("/inventario/salida", new { ProductoId = vino, AlmacenId = norte, Cantidad = 1m, Lote = "V-2" }));

        var lotes = (await ListaAsync(c)).Lotes;
        lotes.OrderBy(l => l.Codigo, StringComparer.Ordinal).Select(l => (l.Codigo, l.Articulo, l.Stock, l.Situacion, l.Valor)).Should()
            .Equal(("V-1", "Vino", 6m, "Servible", 18m), ("Z-1", "Zumo", 15m, "Servible", 30m), ("Z-2", "Zumo", 4m, "Caducado", 8m));

        (await ListaAsync(c, "agotados=true")).Lotes.Should().HaveCount(4);
        (await ListaAsync(c, $"almacenId={central}")).Lotes.Select(l => (l.Codigo, l.Stock)).Should().BeEquivalentTo([("Z-1", 10m), ("Z-2", 4m)], "de cada lote, lo que hay en ese almacén");
        (await ListaAsync(c, $"productoId={vino}")).Lotes.Should().ContainSingle();
        (await ListaAsync(c, "texto=z-1")).Lotes.Single().Codigo.Should().Be("Z-1");
        (await ListaAsync(c, "texto=zum")).Lotes.Select(l => l.Articulo).Distinct().Should().Equal("Zumo");
        (await ListaAsync(c, "texto=%25")).Lotes.Should().BeEmpty("el texto se busca tal cual");
        (await ListaAsync(c, $"caducaHasta={Hoy:yyyy-MM-dd}")).Lotes.Single().Codigo.Should().Be("Z-2");

        await LeerAsync<object>(c.PostAsJsonAsync("/inventario/reservas", new { ProductoId = zumo, AlmacenId = central, Cantidad = 3m, Lote = "Z-1" }));
        var ficha = (await c.GetFromJsonAsync<FichaResp>($"/inventario/lotes/{await LoteAsync(c, "Z-1")}"))!;
        (ficha.Lote.Stock, ficha.Lote.Reservado).Should().Be((15m, 3m));
        ficha.Existencias.Select(e => (e.Almacen, e.Cantidad)).Should().BeEquivalentTo([("CENTRAL", 10m), ("NORTE", 5m)]);
        ficha.Reservas.Single().Cantidad.Should().Be(3m);
        ficha.Movimientos.Select(m => (m.Almacen, m.Cantidad, m.Queda)).Should().Equal(("NORTE", 5m, 15m), ("CENTRAL", 10m, 10m));

        await ErrorAsync(c.GetAsync($"/inventario/lotes/{Guid.NewGuid()}"), HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Un_lote_en_cuarentena_no_se_vende_ni_se_gasta_al_fabricar_hasta_que_se_levanta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var central = await AlmacenAsync(c, "CENTRAL");
        var (zumo, pack) = (await ArticuloAsync(c, "Zumo"), await ArticuloAsync(c, "Pack", "Ninguno"));
        await LeerAsync<object>(c.PutAsJsonAsync($"/productos/{pack}/composicion", new { Tipo = "Fabricacion", Componentes = new[] { new { ComponenteId = zumo, Cantidad = 1m } } }));
        await EntrarAsync(c, zumo, central, 10m, "Z-1", Hoy.AddDays(20));
        await EntrarAsync(c, zumo, central, 10m, "Z-2", Hoy.AddDays(60));
        var (z1, z2) = (await LoteAsync(c, "Z-1"), await LoteAsync(c, "Z-2"));

        (await ErrorAsync(BloquearAsync(c, "Cuarentena", " ", null, z1))).Codigo.Should().Be("lote.bloqueo_motivo");
        (await ErrorAsync(BloquearAsync(c, "Cuarentena", "Análisis", Hoy.AddDays(-1), z1))).Codigo.Should().Be("lote.bloqueo_hasta");
        (await ErrorAsync(BloquearAsync(c, "Cuarentena", "Análisis", null))).Codigo.Should().Be("lote.sin_elegir");
        await ErrorAsync(BloquearAsync(c, "Cuarentena", "Análisis", null, z1, Guid.NewGuid()), HttpStatusCode.NotFound);
        (await ListaAsync(c, "bloqueados=true")).Lotes.Should().BeEmpty("si uno no existe no se bloquea ninguno");

        await LeerAsync<object>(BloquearAsync(c, "Cuarentena", "Pendiente de análisis", Hoy.AddDays(10), z1));
        var bloqueado = (await ListaAsync(c, "bloqueados=true")).Lotes.Single();
        (bloqueado.Codigo, bloqueado.Situacion, bloqueado.Bloqueo!.Motivo).Should().Be(("Z-1", "Cuarentena", "Pendiente de análisis"));
        (await c.GetFromJsonAsync<List<FefoResp>>($"/inventario/fefo/{zumo}"))!.Select(f => (f.Lote, f.Servible)).Should().Equal(("Z-2", true), ("Z-1", false));
        var aviso = (await c.GetFromJsonAsync<List<CaducidadResp>>("/inventario/caducidades?dias=5"))!.Single();
        (aviso.Lote, aviso.Servible, aviso.Valor).Should().Be(("Z-1", false, 20m));
        aviso.Retenido.Should().Contain("cuarentena");

        // Se vende y se fabrica del otro aunque caduque más tarde; pidiendo el bloqueado, no sale.
        var cliente = await ClienteAsync(c, "Frutas Sol SL", "B12345674");
        await LeerAsync<object>(c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = zumo, Descripcion = "Zumo", Cantidad = 4m, PrecioUnitario = 5m, CodigoIva = "IVA10" } } }));
        await LeerAsync<object>(c.PostAsJsonAsync("/inventario/montaje", new { ProductoId = pack, Cantidad = 2m, AlmacenId = central }));
        (await StockAsync(c, zumo)).Should().Equal(("Z-1", 10m), ("Z-2", 4m));
        (await ErrorAsync(c.PostAsJsonAsync("/inventario/montaje", new { ProductoId = pack, Cantidad = 5m, AlmacenId = central }))).Title.Should().Contain("bloqueados o en cuarentena");

        // A mano sí se puede sacar, para tirarlo o devolverlo.
        await LeerAsync<object>(c.PostAsJsonAsync("/inventario/salida", new { ProductoId = zumo, AlmacenId = central, Cantidad = 1m, Lote = "Z-1", Motivo = "Muestra para el laboratorio" }));

        (await ErrorAsync(c.PostAsJsonAsync("/inventario/lotes/desbloquear", new { Lotes = new[] { z1, z2 } }), HttpStatusCode.Conflict)).Codigo.Should().Be("lote.no_bloqueado");
        await LeerAsync<object>(c.PostAsJsonAsync("/inventario/lotes/desbloquear", new { Lotes = new[] { z1 }, Resultado = "Apto" }));
        await LeerAsync<object>(c.PostAsJsonAsync("/inventario/montaje", new { ProductoId = pack, Cantidad = 5m, AlmacenId = central }));
        (await StockAsync(c, zumo)).Should().Equal(("Z-1", 4m), ("Z-2", 4m));

        var ficha = (await c.GetFromJsonAsync<FichaResp>($"/inventario/lotes/{z1}"))!;
        ficha.Lote.Situacion.Should().Be("Servible");
        var b = ficha.Bloqueos.Single();
        (b.Vigente, b.Resultado, b.Hasta).Should().Be((false, "Apto", Hoy.AddDays(10)));
        b.Usuario.Should().NotBeNullOrEmpty();
        b.LevantadoPorNombre.Should().Be(b.Usuario);
    }

    [Fact]
    public async Task La_trazabilidad_va_del_proveedor_al_cliente_pasando_por_lo_que_se_fabrico()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var central = await AlmacenAsync(c, "CENTRAL");
        var (naranja, zumo, caja) = (await ArticuloAsync(c, "Naranja"), await ArticuloAsync(c, "Zumo"), await ArticuloAsync(c, "Caja de zumo"));
        await LeerAsync<object>(c.PutAsJsonAsync($"/productos/{zumo}/composicion", new { Tipo = "Fabricacion", Componentes = new[] { new { ComponenteId = naranja, Cantidad = 2m } } }));
        await LeerAsync<object>(c.PutAsJsonAsync($"/productos/{caja}/composicion", new { Tipo = "Fabricacion", Componentes = new[] { new { ComponenteId = zumo, Cantidad = 6m } } }));

        // La naranja se compra, con el lote del proveedor.
        var proveedor = await TerceroAsync(c, "/proveedores", "Cítricos del Sur SL", "B44123453", "950 111 222");
        var compra = await LeerAsync<PedidoResp>(c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = proveedor, ProveedorTexto = "Cítricos del Sur SL", Lineas = new[] { new { ProductoId = naranja, Descripcion = "Naranja", Cantidad = 100m, PrecioUnitario = 1m, CodigoIva = "IVA10" } },
        }));
        (await c.PostAsync($"/compras/pedidos/{compra.Id}/confirmar", null)).EnsureSuccessStatusCode();
        await LeerAsync<object>(c.PostAsJsonAsync($"/compras/pedidos/{compra.Id}/recibir", new
        {
            AlmacenId = central, Referencia = "AC-778",
            Lineas = new[] { new { LineaPedidoId = compra.Lineas[0].Id, Cantidad = 100m, Lotes = new[] { new { Codigo = "N-1", Cantidad = 100m, LoteProveedor = "CS-55" } } } },
        }));

        // Con ella se hace zumo, y con el zumo, cajas.
        await LeerAsync<object>(c.PostAsJsonAsync("/inventario/montaje", new { ProductoId = zumo, Cantidad = 30m, AlmacenId = central, Lote = "Z-1", Referencia = "OF-1" }));
        await LeerAsync<object>(c.PostAsJsonAsync("/inventario/montaje", new { ProductoId = caja, Cantidad = 3m, AlmacenId = central, Lote = "C-1", Referencia = "OF-2" }));

        // Un cliente se lleva dos cajas con albarán; otro, zumo suelto con factura, y devuelve parte.
        var (sol, mar) = (await ClienteAsync(c, "Frutas Sol SL", "B12345674", "950 333 444"), await ClienteAsync(c, "Bar Mar SL", "B98765431"));
        var (_, albaran) = await EntregarAsync(c, sol, caja, 2m);
        object Zumo(decimal n) => new { ProductoId = zumo, Descripcion = "Zumo", Cantidad = n, PrecioUnitario = 5m, CodigoIva = "IVA10" };
        var factura = await LeerAsync<FacturaResp>(c.PostAsJsonAsync("/facturas", new { ClienteId = mar, Lineas = new[] { Zumo(5m) } }));
        await LeerAsync<object>(c.PostAsJsonAsync($"/facturas/{factura.Id}/rectificar", new { Motivo = "Dos rotos", Lineas = new[] { Zumo(3m) } }));

        var n1 = (await c.GetFromJsonAsync<TrazaResp>($"/inventario/lotes/{await LoteAsync(c, "N-1")}/trazabilidad"))!;
        (n1.Proveedor, n1.ProveedorTelefono).Should().Be(("Cítricos del Sur SL", "950 111 222"));
        var entrada = n1.Entradas.Single();
        (entrada.Cantidad, entrada.Documento, entrada.Proveedor, entrada.SuAlbaran).Should().Be((100m, $"Albarán AC{Ayudas.Hoy.Year}/00001", "Cítricos del Sur SL", "AC-778"));
        n1.HechoCon.Should().BeEmpty();
        n1.UsadoEn.Select(p => (p.Nivel, p.Articulo, p.Lote, p.Cantidad, p.Documento)).Should().Equal((1, "Zumo", "Z-1", 30m, "OF-1"), (2, "Caja de zumo", "C-1", 3m, "OF-2"));
        n1.Ventas.Select(v => (v.Articulo, v.Cantidad, v.TipoDocumento, v.Documento, v.Cliente)).Should().BeEquivalentTo(
        [
            ("Caja de zumo", 2m, "Albaran", albaran.NumeroCompleto, "Frutas Sol SL"),
            ("Zumo", 3m, "Factura", factura.NumeroCompleto, "Bar Mar SL"),
        ]);
        n1.Clientes.Select(x => (x.ClienteId, x.Telefono, x.Email)).Should().Equal((mar, null, "compras@ejemplo.es"), (sol, "950 333 444", "compras@ejemplo.es"));
        n1.Clientes[0].Lleva.Single().Should().Be(new LlevaResp("Zumo", "Z-1", 3m));
        n1.Clientes[0].Documentos.Should().Contain($"Factura {factura.NumeroCompleto}");
        n1.Clientes[1].Documentos.Should().Equal($"Albarán {albaran.NumeroCompleto}");
        n1.Queda.Select(q => (q.Lote, q.Stock)).Should().Equal(("N-1", 40m), ("Z-1", 9m), ("C-1", 1m));
        n1.Balance.Should().Be(new BalanceResp(100m, 0m, 60m, 0m, 40m, 0m));

        // Hacia atrás, desde la caja.
        var c1 = (await c.GetFromJsonAsync<TrazaResp>($"/inventario/lotes/{await LoteAsync(c, "C-1")}/trazabilidad"))!;
        c1.HechoCon.Select(p => (p.Nivel, p.Articulo, p.Lote, p.Cantidad)).Should().Equal((1, "Zumo", "Z-1", 18m), (2, "Naranja", "N-1", 60m));
        c1.HechoCon[1].Origen.Should().Contain("AC-778");
        (c1.Entradas.Single().Documento, c1.Balance).Should().Be(("OF-2", new BalanceResp(3m, 2m, 0m, 0m, 1m, 0m)));

        // Se retira: lo que queda de todo lo que lleva esa naranja, de una vez.
        await LeerAsync<object>(BloquearAsync(c, "Retirada", "Residuos por encima del límite", null, n1.Queda.Select(q => q.LoteId).ToArray()));
        n1 = (await c.GetFromJsonAsync<TrazaResp>($"/inventario/lotes/{await LoteAsync(c, "N-1")}/trazabilidad"))!;
        n1.Queda.Should().OnlyContain(q => q.Bloqueo == "Retirada");
        n1.Retenido.Should().Contain("retirado del mercado");

        var id = await LoteAsync(c, "N-1");
        using (var pdf = PdfDocument.Open(await c.GetByteArrayAsync($"/inventario/lotes/{id}/trazabilidad.pdf")))
        {
            var texto = string.Join(" ", pdf.GetPages().Select(p => p.Text));
            texto.Should().Contain("AC-778").And.Contain("Frutas Sol SL").And.Contain("retirado del mercado");
        }

        var csv = await c.GetStringAsync($"/inventario/lotes/{id}/trazabilidad.csv");
        csv.Split("\r\n", StringSplitOptions.RemoveEmptyEntries).Should().HaveCount(1 + 1 + 2 + 2 + 3);
        csv.Should().Contain($"Albarán {albaran.NumeroCompleto};Frutas Sol SL;950 333 444");
    }

    [Fact]
    public async Task Al_rectificar_una_factura_de_albaran_lo_devuelto_vuelve_a_su_lote()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var central = await AlmacenAsync(c, "CENTRAL");
        var zumo = await ArticuloAsync(c, "Zumo");
        await EntrarAsync(c, zumo, central, 10m, "Z-1", Hoy.AddDays(20));
        var cliente = await ClienteAsync(c, "Frutas Sol SL", "B12345674");
        var (pedido, albaran) = await EntregarAsync(c, cliente, zumo, 6m);
        var factura = await LeerAsync<FacturaResp>(c.PostAsJsonAsync($"/pedidos-venta/{pedido}/facturar", new { }));

        object Linea(decimal n) => new { Motivo = "Devuelve género", Lineas = new[] { new { ProductoId = zumo, Descripcion = "Zumo", Cantidad = n, PrecioUnitario = 5m, CodigoIva = "IVA10" } } };
        var primera = await LeerAsync<FacturaResp>(c.PostAsJsonAsync($"/facturas/{factura.Id}/rectificar", Linea(4m)));
        (await StockAsync(c, zumo)).Should().Equal(("Z-1", 6m));

        await LeerAsync<object>(c.PostAsJsonAsync($"/facturas/{primera.Id}/rectificar", Linea(1m)));
        (await StockAsync(c, zumo)).Should().Equal([("Z-1", 9m)], "la segunda rectificativa sigue siendo de lo que salió con aquel albarán");

        var traza = (await c.GetFromJsonAsync<TrazaResp>($"/inventario/lotes/{await LoteAsync(c, "Z-1")}/trazabilidad"))!;
        var venta = traza.Ventas.Single();
        (venta.Cantidad, venta.Documento).Should().Be((1m, albaran.NumeroCompleto));
    }

    [Fact]
    public async Task Con_permiso_de_leer_se_consulta_pero_no_se_bloquea()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var central = await AlmacenAsync(c, "CENTRAL");
        await EntrarAsync(c, await ArticuloAsync(c, "Zumo"), central, 10m, "Z-1");
        var lote = await LoteAsync(c, "Z-1");

        // Otra empresa no ve los lotes de esta.
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await ListaAsync(otra)).Lotes.Should().BeEmpty();
        await ErrorAsync(otra.GetAsync($"/inventario/lotes/{lote}/trazabilidad"), HttpStatusCode.NotFound);
        await ErrorAsync(BloquearAsync(otra, "Bloqueado", "No es mío", null, lote), HttpStatusCode.NotFound);

        var email = Ayudas.EmailUnico();
        var invitado = await LeerAsync<JsonElement>(c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Lee", Rol = "solo_lectura" }));
        var lector = _fabrica.CreateClient();
        (await lector.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.GetProperty("enlaceContrasena").GetString(), NuevaContrasena = "contrasena123" })).EnsureSuccessStatusCode();
        await EntrarComoAsync(lector, "/auth/login", new { Email = email, Contrasena = "contrasena123" });
        await EntrarComoAsync(lector, $"/empresas/{empresa}/seleccionar", new { });

        (await ListaAsync(lector)).Lotes.Should().ContainSingle();
        (await lector.GetAsync($"/inventario/lotes/{lote}/trazabilidad.pdf")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await BloquearAsync(lector, "Bloqueado", "No puedo", null, lote)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Al_retirar_un_lote_se_avisa_a_quien_lo_recibio_aunque_lo_pagara_otro()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var almacen = await AlmacenAsync(c, "CENTRAL");
        var zumo = await ArticuloAsync(c, "Zumo");
        await EntrarAsync(c, zumo, almacen, 100m, "Z-9");
        var (paga, norte, sur) = (await ClienteAsync(c, "Supermercados Levante SA", "A46103834"), await ClienteAsync(c, "Tienda Norte SL", "B12345674"), await ClienteAsync(c, "Tienda Sur SL", "B98765431"));

        async Task<object> PedidoAsync(Guid cliente, decimal cantidad)
        {
            var p = await LeerAsync<PedidoResp>(c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, FacturarAId = paga, Confirmar = true, Lineas = new[] { new { ProductoId = zumo, Cantidad = cantidad } } }));
            return new { PedidoId = p.Id, LineaPedidoId = p.Lineas[0].Id, Cantidad = cantidad };
        }

        // Una, con lo de una tienda; otra, con lo de las dos y algo que se queda quien paga.
        await LeerAsync<object>(c.PostAsJsonAsync("/facturas", new { ClienteId = paga, Lineas = new[] { await PedidoAsync(norte, 5m) } }));
        await LeerAsync<object>(c.PostAsJsonAsync("/facturas", new { ClienteId = paga, Lineas = new[] { await PedidoAsync(norte, 2m), await PedidoAsync(sur, 3m), new { ProductoId = zumo, Cantidad = 1m } } }));

        var traza = (await c.GetFromJsonAsync<TrazaResp>($"/inventario/lotes/{await LoteAsync(c, "Z-9")}/trazabilidad"))!;
        traza.Ventas.Select(v => (v.ClienteId, v.Cliente, v.Cantidad)).Distinct().Should().BeEquivalentTo(
            [((Guid?)norte, "Tienda Norte SL", 5m), (paga, "Supermercados Levante SA, Tienda Norte SL, Tienda Sur SL (se facturó a Supermercados Levante SA)", 6m)]);
    }

    private static async Task EntrarComoAsync(HttpClient c, string ruta, object datos) =>
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<JsonElement>(c.PostAsJsonAsync(ruta, datos))).GetProperty("token").GetString());
}
