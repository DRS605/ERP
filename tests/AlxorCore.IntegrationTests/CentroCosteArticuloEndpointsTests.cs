using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// El centro de coste por defecto de artículos y familias, y lo que hace en facturas, tickets, rectificativas, compras,
/// consumos e informes (A3c2b).
/// </summary>
public sealed class CentroCosteArticuloEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CentroCosteArticuloEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Title, string? Codigo);
    private sealed record CuentaDto(string Uso, string? TipoTercero, string Cuenta);
    private sealed record CentroDto(Guid Id, string Texto, bool Activo, string? Origen);
    private sealed record CuentasDto(List<CuentaDto> Cuentas, Guid? CentroCosteId, CentroDto? CentroCoste, CentroDto? CentroHeredado);
    private sealed record ParteDto(Guid? CentroCosteId, string? CentroCoste, decimal Base);
    private sealed record DocumentoDto(Guid Id, decimal BaseImponible, Guid? CentroCosteId, List<ParteDto> CentrosCoste);
    private sealed record LineaDto(Guid Id);
    private sealed record PedidoDto(Guid Id, List<LineaDto> Lineas);
    private sealed record FilaDto(Guid? CentroCosteId, decimal Ingresos, decimal Gastos, decimal Consumos, decimal Resultado);
    private sealed record ResultadoDto(decimal TotalIngresos, decimal TotalGastos, decimal TotalResultado, List<FilaDto> Filas);
    private sealed record FilaPresupuestoDto(Guid? CentroCosteId, decimal Presupuesto, decimal Real, decimal Desviacion, decimal Consumos);
    private sealed record PresupuestoDto(decimal TotalReal, List<FilaPresupuestoDto> Filas);
    private sealed record CosteDto(decimal CosteUnitario, Guid? CentroCosteId);
    private sealed record ConsumoDto(Guid MovimientoId, decimal Importe, Guid? CentroCosteId);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> IdAsync(HttpResponseMessage r) => (await LeerAsync<IdDto>(r)).Id;

    private static async Task CentroNoValidoAsync(HttpResponseMessage r)
    {
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest, await r.Content.ReadAsStringAsync());
        (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo.Should().Be("centro_coste.no_valido");
    }

    private static Task<CuentasDto> PonerAsync(HttpClient c, string ruta, Guid? centro) => GuardarAsync(c, ruta, new { CentroCosteId = centro });

    private static async Task<CuentasDto> GuardarAsync(HttpClient c, string ruta, object cuerpo) => await LeerAsync<CuentasDto>(await c.PutAsJsonAsync($"{ruta}/cuentas", cuerpo));

    private static async Task<CuentasDto> CuentasAsync(HttpClient c, string ruta) => (await c.GetFromJsonAsync<CuentasDto>($"{ruta}/cuentas"))!;

    private static async Task<Guid> ArticuloAsync(HttpClient c, string nombre, Guid? centro = null, string? familia = null, bool conStock = false)
    {
        var id = await IdAsync(await c.PostAsJsonAsync("/productos",
            new { Nombre = nombre, Clase = "Otros", PrecioUnitario = 10m, PrecioCompra = 6m, CodigoIva = "IVA21", Familia = familia, ControlarStock = conStock }));
        if (centro is not null)
        {
            await PonerAsync(c, $"/productos/{id}", centro);
        }

        return id;
    }

    private static async Task DesactivarAsync(HttpClient c, Guid centro, string codigo) =>
        (await c.PutAsJsonAsync($"/centros-coste/{centro}", new { Codigo = codigo, Nombre = "Taller", Activo = false })).IsSuccessStatusCode.Should().BeTrue();

    private static async Task<Guid> ClienteAsync(HttpClient c) => await IdAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente", NifFiscal = "B12345674" }));

    private static object LineaDe(Guid? articulo, decimal cantidad, decimal precio) =>
        new { ProductoId = articulo, Descripcion = "Línea", Cantidad = cantidad, PrecioUnitario = precio, CodigoIva = "IVA21" };

    private static async Task<ResultadoDto> ResultadoAsync(HttpClient c) => (await c.GetFromJsonAsync<ResultadoDto>("/analitica/resultado-por-centro"))!;

    private static (decimal Ingresos, decimal Gastos, decimal Consumos, decimal Resultado) De(ResultadoDto r, Guid? centro) =>
        r.Filas.Where(f => f.CentroCosteId == centro).Select(f => (f.Ingresos, f.Gastos, f.Consumos, f.Resultado)).SingleOrDefault();

    private static async Task<DocumentoDto> DocumentoAsync(HttpClient c, string ruta) => (await c.GetFromJsonAsync<DocumentoDto>(ruta))!;

    [Fact]
    public async Task El_centro_se_hereda_de_la_plantilla_y_de_las_familias_y_uno_inactivo_no_cuenta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var oficina = await Ayudas.CrearCentroAsync(c, "ADM", "Oficina");
        var taller = await Ayudas.CrearCentroAsync(c, "TAL", "Taller");
        var raiz = await IdAsync(await c.PostAsJsonAsync("/familias", new { Nombre = "Suministros" }));
        var hija = await IdAsync(await c.PostAsJsonAsync("/familias", new { Nombre = "Papelería", PadreId = raiz }));
        var articulo = await ArticuloAsync(c, "Camiseta", familia: "Papelería");
        var variante = await IdAsync(await c.PostAsJsonAsync($"/productos/{articulo}/variantes", new { Atributos = new[] { new { Nombre = "Talla", Valor = "M" } } }));

        (await CuentasAsync(c, $"/productos/{variante}")).CentroHeredado.Should().BeNull();
        (await PonerAsync(c, $"/familias/{raiz}", oficina)).CentroCoste.Should().Be(new CentroDto(oficina, "ADM · Oficina", true, null));
        (await CuentasAsync(c, $"/familias/{hija}")).CentroHeredado.Should().Be(new CentroDto(oficina, "ADM · Oficina", true, "Suministros"));
        (await CuentasAsync(c, $"/productos/{variante}")).CentroHeredado!.Origen.Should().Be("Suministros");

        await PonerAsync(c, $"/familias/{hija}", taller);
        (await CuentasAsync(c, $"/productos/{variante}")).CentroHeredado!.Texto.Should().Be("TAL · Taller");
        await PonerAsync(c, $"/productos/{articulo}", oficina);
        (await CuentasAsync(c, $"/productos/{variante}")).CentroHeredado.Should().Be(new CentroDto(oficina, "ADM · Oficina", true, "Camiseta"));
        (await c.GetFromJsonAsync<CosteDto>($"/inventario/coste/{variante}"))!.CentroCosteId.Should().Be(oficina);

        // Quitado el del artículo vuelve el de su familia; y con ese inactivo, el de más arriba.
        (await PonerAsync(c, $"/productos/{articulo}", null)).CentroCosteId.Should().BeNull();
        (await c.GetFromJsonAsync<CosteDto>($"/inventario/coste/{variante}"))!.CentroCosteId.Should().Be(taller);
        await DesactivarAsync(c, taller, "TAL");
        (await CuentasAsync(c, $"/productos/{variante}")).CentroHeredado!.Id.Should().Be(oficina);
        (await c.GetFromJsonAsync<CosteDto>($"/inventario/coste/{variante}"))!.CentroCosteId.Should().Be(oficina);
        (await CuentasAsync(c, $"/familias/{hija}")).CentroCoste!.Activo.Should().BeFalse("la ficha lo enseña para poder cambiarlo");
    }

    [Fact]
    public async Task Cuentas_y_centro_se_guardan_juntos_sin_borrar_lo_que_no_se_envia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var oficina = await Ayudas.CrearCentroAsync(c, "ADM", "Oficina");
        var ruta = $"/productos/{await ArticuloAsync(c, "Papel")}";
        await GuardarAsync(c, ruta, new { Cuentas = new[] { new { Uso = "Ventas", Cuenta = "705" } }, CentroCosteId = oficina });

        (await GuardarAsync(c, ruta, new { Cuentas = new[] { new { Uso = "Compras", Cuenta = "602" } } })).CentroCosteId.Should().Be(oficina);
        (await PonerAsync(c, ruta, null)).Cuentas.Should().Equal(new CuentaDto("Compras", null, "602"));

        await CentroNoValidoAsync(await c.PutAsJsonAsync($"{ruta}/cuentas", new { CentroCosteId = Guid.NewGuid() }));
        await PonerAsync(c, ruta, oficina);
        await DesactivarAsync(c, oficina, "ADM");
        (await GuardarAsync(c, ruta, new { Cuentas = Array.Empty<object>() })).CentroCosteId.Should().Be(oficina, "el que ya tenía no impide guardar lo demás");
        await CentroNoValidoAsync(await c.PutAsJsonAsync($"/productos/{await ArticuloAsync(c, "Tinta")}/cuentas", new { CentroCosteId = oficina }));

        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await otra.GetAsync(new Uri($"{ruta}/cuentas", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Una_factura_se_reparte_entre_los_centros_de_sus_articulos_salvo_que_lleve_uno()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var oficina = await Ayudas.CrearCentroAsync(c, "ADM", "Oficina");
        var taller = await Ayudas.CrearCentroAsync(c, "TAL", "Taller");
        var (papel, tinta, suelto) = (await ArticuloAsync(c, "Papel", oficina), await ArticuloAsync(c, "Tinta", taller), await ArticuloAsync(c, "Suelto"));
        var cliente = await ClienteAsync(c);

        // 300 + 100 + 100, con un 10 % de descuento de documento: 270 · 90 · 90.
        object[] lineas = [LineaDe(papel, 3m, 100m), LineaDe(tinta, 1m, 100m), LineaDe(suelto, 1m, 100m)];
        var repartida = await IdAsync(await c.PostAsJsonAsync("/facturas",
            new { ClienteId = cliente, Lineas = lineas, Cargos = new[] { new { Concepto = "Descuento", Valor = 10m, Porcentaje = true, EsAbono = true } } }));
        var f = await DocumentoAsync(c, $"/facturas/{repartida}");
        (f.BaseImponible, f.CentroCosteId).Should().Be((450m, null));
        f.CentrosCoste.Should().BeEquivalentTo([new ParteDto(oficina, "ADM · Oficina", 270m), new ParteDto(taller, "TAL · Taller", 90m), new ParteDto(null, null, 90m)]);

        var entera = await IdAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = lineas, CentroCosteId = taller }));
        (await DocumentoAsync(c, $"/facturas/{entera}")).CentrosCoste.Should().Equal(new ParteDto(taller, "TAL · Taller", 500m));

        var ticket = await IdAsync(await c.PostAsJsonAsync("/tickets", new { Lineas = new[] { LineaDe(papel, 1m, 100m) } }));
        (await DocumentoAsync(c, $"/facturas/{ticket}")).CentrosCoste.Should().Equal(new ParteDto(oficina, "ADM · Oficina", 100m));
        var servicio = await IdAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = new[] { LineaDe(null, 1m, 7m) } }));
        (await DocumentoAsync(c, $"/facturas/{servicio}")).CentrosCoste.Should().BeEmpty();

        var r = await ResultadoAsync(c);
        (De(r, oficina).Ingresos, De(r, taller).Ingresos, De(r, null).Ingresos, r.TotalIngresos).Should().Be((370m, 590m, 97m, 1057m));

        // Lo emitido no cambia si el artículo cambia después de centro.
        await PonerAsync(c, $"/productos/{papel}", taller);
        (await ResultadoAsync(c)).Filas.Should().BeEquivalentTo(r.Filas);
    }

    [Fact]
    public async Task La_rectificativa_ocupa_el_lugar_de_la_original_en_sus_centros()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var oficina = await Ayudas.CrearCentroAsync(c, "ADM", "Oficina");
        var taller = await Ayudas.CrearCentroAsync(c, "TAL", "Taller");
        var papel = await ArticuloAsync(c, "Papel", oficina);
        var cliente = await ClienteAsync(c);
        var entera = await IdAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = new[] { LineaDe(papel, 10m, 10m) }, CentroCosteId = taller }));
        var repartida = await IdAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = new[] { LineaDe(papel, 10m, 10m) } }));
        await DesactivarAsync(c, taller, "TAL");

        async Task<DocumentoDto> RectificarAsync(Guid factura) => await DocumentoAsync(c,
            $"/facturas/{await IdAsync(await c.PostAsJsonAsync($"/facturas/{factura}/rectificar", new { Motivo = "Cantidad", Lineas = new[] { LineaDe(papel, 4m, 10m) } }))}");

        (await RectificarAsync(entera)).CentroCosteId.Should().Be(taller, "aunque se haya desactivado después");
        (await RectificarAsync(repartida)).CentrosCoste.Should().Equal(new ParteDto(oficina, "ADM · Oficina", 40m));
        var r = await ResultadoAsync(c);
        (De(r, oficina).Ingresos, De(r, taller).Ingresos, r.TotalIngresos).Should().Be((40m, 40m, 80m));
    }

    [Fact]
    public async Task La_factura_de_un_pedido_de_compra_lleva_su_centro_o_se_reparte()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var oficina = await Ayudas.CrearCentroAsync(c, "ADM", "Oficina");
        var taller = await Ayudas.CrearCentroAsync(c, "TAL", "Taller");
        var (papel, tinta) = (await ArticuloAsync(c, "Papel", oficina), await ArticuloAsync(c, "Tinta", taller));

        async Task<DocumentoDto> ComprarAsync(Guid? centro, bool desactivar = false)
        {
            var pedido = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/compras/pedidos",
                new { ProveedorTexto = "Papeles SA", CentroCosteId = centro, Lineas = new[] { LineaDe(papel, 2m, 30m), LineaDe(tinta, 1m, 40m) } }));
            (await c.PostAsync(new Uri($"/compras/pedidos/{pedido.Id}/confirmar", UriKind.Relative), null)).IsSuccessStatusCode.Should().BeTrue();
            if (desactivar)
            {
                await DesactivarAsync(c, centro!.Value, "TAL");
            }

            var antes = (await c.GetFromJsonAsync<List<IdDto>>("/gastos"))!.Select(g => g.Id).ToHashSet();
            await LeerAsync<PedidoDto>(await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { NumeroFacturaProveedor = $"F-{antes.Count}" }));
            return await DocumentoAsync(c, $"/gastos/{(await c.GetFromJsonAsync<List<IdDto>>("/gastos"))!.Single(g => !antes.Contains(g.Id)).Id}");
        }

        (await ComprarAsync(null)).CentrosCoste.Should().BeEquivalentTo([new ParteDto(oficina, "ADM · Oficina", 60m), new ParteDto(taller, "TAL · Taller", 40m)]);
        (await ComprarAsync(taller, desactivar: true)).CentrosCoste.Should().Equal(new ParteDto(taller, "TAL · Taller", 100m));
        var r = await ResultadoAsync(c);
        (De(r, oficina).Gastos, De(r, taller).Gastos, r.TotalGastos).Should().Be((60m, 140m, 200m));
    }

    [Fact]
    public async Task Un_consumo_pasa_el_coste_del_centro_del_articulo_al_que_lo_consume()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var oficina = await Ayudas.CrearCentroAsync(c, "ADM", "Oficina");
        var taller = await Ayudas.CrearCentroAsync(c, "TAL", "Taller");
        (await c.PutAsJsonAsync("/empresas/actual/metodo-valoracion", new { MetodoValoracion = "Pmp" })).IsSuccessStatusCode.Should().BeTrue();
        var papel = await ArticuloAsync(c, "Papel", oficina, conStock: true);
        var suelto = await ArticuloAsync(c, "Suelto", conStock: true);
        var almacen = await IdAsync(await c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "GEN", Nombre = "General" }));
        foreach (var articulo in new[] { papel, suelto })
        {
            (await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = articulo, AlmacenId = almacen, Cantidad = 100m, CosteUnitario = 2m })).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        async Task<ConsumoDto> ConsumirAsync(Guid articulo, decimal cantidad, Guid? centro = null, bool sinCentro = false) => await LeerAsync<ConsumoDto>(
            await c.PostAsJsonAsync("/inventario/consumo", new { ProductoId = articulo, AlmacenId = almacen, Cantidad = cantidad, CentroCosteId = centro, SinCentro = sinCentro }));

        (await ConsumirAsync(papel, 5m)).CentroCosteId.Should().Be(oficina, "sin decir otro, va al del artículo");
        (await ResultadoAsync(c)).Filas.Should().BeEmpty("la oficina ya cargó con el papel al comprarlo");

        var delTaller = await ConsumirAsync(papel, 10m, taller);
        (await ConsumirAsync(papel, 1m, sinCentro: true)).CentroCosteId.Should().BeNull();
        await ConsumirAsync(suelto, 3m, taller);
        var r = await ResultadoAsync(c);
        (De(r, oficina).Consumos, De(r, taller).Consumos, De(r, null).Consumos).Should().Be((-22m, 26m, -4m));
        (De(r, taller).Resultado, r.TotalResultado).Should().Be((-26m, 0m));

        var anio = DateTime.UtcNow.Year;
        await LeerAsync<object>(await c.PutAsJsonAsync("/analitica/presupuestos-centro", new { CentroCosteId = taller, Ejercicio = anio, Mes = 1, Importe = 100m }));
        await LeerAsync<IdDto>(await c.PostAsJsonAsync("/gastos", new { Concepto = "Luz", BaseImponible = 50m, CodigoIva = "IVA21", CentroCosteId = taller }));
        var p = (await c.GetFromJsonAsync<PresupuestoDto>($"/analitica/presupuesto-vs-real?ejercicio={anio}"))!;
        p.Filas.Single(f => f.CentroCosteId == taller).Should().Be(new FilaPresupuestoDto(taller, 100m, 76m, -24m, 26m));
        p.TotalReal.Should().Be(50m, "un consumo no aumenta el gasto de la empresa");

        (await c.PostAsync(new Uri($"/inventario/consumos/{delTaller.MovimientoId}/anular", UriKind.Relative), null)).IsSuccessStatusCode.Should().BeTrue();
        r = await ResultadoAsync(c);
        (De(r, oficina).Consumos, De(r, taller).Consumos, De(r, null).Consumos).Should().Be((-2m, 6m, -4m));
    }

    [Fact]
    public async Task Ningun_documento_admite_un_centro_que_no_existe_o_inactivo_salvo_el_que_ya_traia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var taller = await Ayudas.CrearCentroAsync(c, "TAL", "Taller");
        var cliente = await ClienteAsync(c);
        object[] lineas = [LineaDe(null, 1m, 100m)];
        var venta = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = lineas, CentroCosteId = taller }));
        var compra = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorTexto = "Papeles SA", Lineas = lineas, CentroCosteId = taller }));
        (await c.PostAsync(new Uri($"/pedidos-venta/{venta.Id}/confirmar", UriKind.Relative), null)).IsSuccessStatusCode.Should().BeTrue();
        (await c.PostAsync(new Uri($"/compras/pedidos/{compra.Id}/confirmar", UriKind.Relative), null)).IsSuccessStatusCode.Should().BeTrue();
        await DesactivarAsync(c, taller, "TAL");

        foreach (var centro in new[] { taller, Guid.NewGuid() })
        {
            await CentroNoValidoAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = lineas, CentroCosteId = centro }));
            await CentroNoValidoAsync(await c.PostAsJsonAsync("/gastos", new { Concepto = "Luz", BaseImponible = 50m, CodigoIva = "IVA21", CentroCosteId = centro }));
            await CentroNoValidoAsync(await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = lineas, CentroCosteId = centro }));
            await CentroNoValidoAsync(await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorTexto = "Papeles SA", Lineas = lineas, CentroCosteId = centro }));
        }

        object Parcial(PedidoDto p, Guid centro) => new { CentroCosteId = centro, Lineas = new[] { new { LineaPedidoId = p.Lineas[0].Id, Cantidad = 1m } } };
        await CentroNoValidoAsync(await c.PostAsJsonAsync($"/pedidos-venta/{venta.Id}/entregar", Parcial(venta, Guid.NewGuid())));
        await CentroNoValidoAsync(await c.PostAsJsonAsync($"/compras/pedidos/{compra.Id}/recibir", Parcial(compra, Guid.NewGuid())));

        // El pedido se hizo con el centro abierto: se sirve, se recibe y se factura con él.
        (await c.PostAsJsonAsync($"/pedidos-venta/{venta.Id}/entregar", Parcial(venta, taller))).IsSuccessStatusCode.Should().BeTrue();
        (await c.PostAsJsonAsync($"/compras/pedidos/{compra.Id}/recibir", Parcial(compra, taller))).IsSuccessStatusCode.Should().BeTrue();
        var factura = await IdAsync(await c.PostAsJsonAsync($"/pedidos-venta/{venta.Id}/facturar", new { }));
        (await DocumentoAsync(c, $"/facturas/{factura}")).CentroCosteId.Should().Be(taller);
    }
}
