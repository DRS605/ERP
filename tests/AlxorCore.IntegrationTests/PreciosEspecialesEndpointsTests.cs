using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de los <b>precios especiales</b> de un cliente o de un tipo de cliente: el orden en que se aplican, los
/// que son sobre su tarifa, los de una sola empresa, la copia, la tarifa del cliente en cada empresa y poner una tarifa a varios.
/// </summary>
public sealed class PreciosEspecialesEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public PreciosEspecialesEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record Problema(string Codigo, string Title);

    private sealed record HoyResp(decimal Precio, decimal Descuento, decimal Neto, decimal? SinIva);

    private sealed record LineaResp(Guid Id, string Ambito, Guid? ProductoId, string Nombre, HoyResp? Hoy);

    private sealed record HojaResp(Guid Id, DateOnly? FechaInicio, DateOnly? FechaFin, string? Notas, string Divisa, bool PermiteCambiarPrecio, bool SumaDescuentos, bool Vigente, List<LineaResp> Precios);

    private sealed record EspecialesResp(string Nombre, Guid? TarifaId, string? Tarifa, HojaResp? DelGrupo, HojaResp? DeLaEmpresa, Guid? TipoId, string? Tipo, int PreciosDeSuTipo);

    private sealed record ResueltoResp(Guid ProductoId, decimal Precio, string Origen, decimal PrecioSinDescuento, decimal DescuentoPorcentaje, bool PermiteCambiar, string? TarifaNombre, string? Sobre);

    private sealed record CopiaResp(int Copiados, int YaTenia);

    private sealed record DeArticuloResp(Guid? ClienteId, Guid? TipoClienteId, string Nombre, bool SoloEmpresa, bool Vigente, LineaResp Linea);

    private sealed record ConTarifaResp(Guid Id, string Nombre, bool SoloEnEstaEmpresa, Guid? OtraTarifaId);

    private sealed record CambiadosResp(int Clientes);

    private sealed record HistoricoResp(int Total);

    private sealed record CondicionesResp(Guid? TarifaId, int DiasVencimiento);

    private sealed record OtroResp(string Origen, string Descripcion, string Empresa, int Cantidad);

    private sealed record UsoResp(List<OtroResp> Otros);

    private sealed record SeleccionResp(string Token);

    private static async Task<Guid> Crear(HttpClient cli, string ruta, object datos)
    {
        var r = await cli.PostAsJsonAsync(ruta, datos);
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    private static Task<Guid> Articulo(HttpClient cli, string nombre, decimal precio) => Crear(cli, "/productos", new { Nombre = nombre, PrecioUnitario = precio, CodigoIva = "IVA21" });

    private static async Task<LineaResp> Fijar(HttpClient cli, object datos)
    {
        var r = await cli.PutAsJsonAsync("/precios-especiales/precios", datos);
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<LineaResp>())!;
    }

    private static async Task<ResueltoResp> Resolver(HttpClient cli, Guid producto, Guid cliente, string resto = "") =>
        (await cli.GetFromJsonAsync<ResueltoResp>($"/tarifas/resolver-precio?productoId={producto}&clienteId={cliente}{resto}"))!;

    private static async Task<EspecialesResp> Leer(HttpClient cli, Guid cliente) => (await cli.GetFromJsonAsync<EspecialesResp>($"/precios-especiales?clienteId={cliente}"))!;

    private static async Task<string> Codigo(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<Problema>())!.Codigo;

    private static async Task Seleccionar(HttpClient cli, Guid empresaId)
    {
        var sel = await (await cli.PostAsync($"/empresas/{empresaId}/seleccionar", null)).Content.ReadFromJsonAsync<SeleccionResp>();
        cli.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sel!.Token);
    }

    [Fact]
    public async Task Primero_el_precio_del_cliente_luego_el_de_su_tipo_y_luego_su_tarifa()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await Articulo(cli, "Aceite", 10m);
        var tarifa = await Crear(cli, "/tarifas", new { Nombre = "Mayorista" });
        await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto, Precio = 9m, DescuentoPorcentaje = 10m });
        var tipo = await Crear(cli, "/tipos-tercero", new { Nombre = "Horeca", Ambito = "Cliente" });
        var cliente = await Crear(cli, "/clientes", new { Nombre = "Bar Pepe", TarifaId = tarifa, Tipo = "Horeca" });
        var otro = await Crear(cli, "/clientes", new { Nombre = "Sin nada" });

        var p = await Resolver(cli, producto, cliente);
        (p.Precio, p.Origen).Should().Be((8.1m, "Tarifa"));

        // El tipo: un 5 % más sobre su tarifa. 10 % y 5 % son un 14,5 %.
        await Fijar(cli, new { TipoClienteId = tipo, Precios = new[] { new { Descuento = 5m } } });
        p = await Resolver(cli, producto, cliente);
        (p.PrecioSinDescuento, p.DescuentoPorcentaje, p.Origen, p.Sobre).Should().Be((9m, 14.5m, "TipoCliente", "Mayorista"));
        (await Resolver(cli, producto, otro)).Origen.Should().Be("Catalogo");

        // El cliente: un precio pactado.
        var linea = await Fijar(cli, new { ClienteId = cliente, ProductoId = producto, Precio = 7.5m });
        (await Resolver(cli, producto, cliente)).Precio.Should().Be(7.5m);
        linea.Hoy!.Neto.Should().Be(7.5m);

        var suyos = await Leer(cli, cliente);
        (suyos.Nombre, suyos.Tarifa, suyos.Tipo, suyos.PreciosDeSuTipo).Should().Be(("Bar Pepe", "Mayorista", "Horeca", 1));
        suyos.DelGrupo!.Precios.Should().ContainSingle(l => l.ProductoId == producto);
        suyos.DeLaEmpresa.Should().BeNull();

        // No son una tarifa: no salen en su lista ni se abren como tal, pero sí tienen histórico.
        (await cli.GetFromJsonAsync<List<IdResp>>("/tarifas"))!.Select(t => t.Id).Should().Equal(tarifa);
        (await cli.GetAsync($"/tarifas/{suyos.DelGrupo.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await cli.GetFromJsonAsync<HistoricoResp>($"/tarifas/{suyos.DelGrupo.Id}/historico"))!.Total.Should().Be(1);

        // Desde el artículo se ven los dos.
        var delArticulo = (await cli.GetFromJsonAsync<List<DeArticuloResp>>($"/productos/{producto}/precios-especiales"))!;
        delArticulo.Should().ContainSingle(d => d.ClienteId == cliente && d.Nombre == "Bar Pepe" && d.Linea.Hoy!.Neto == 7.5m);
        delArticulo.Should().ContainSingle(d => d.TipoClienteId == tipo && d.Linea.Ambito == "Todos" && d.Linea.Hoy == null);
        delArticulo.Should().HaveCount(2);

        (await cli.DeleteAsync($"/tarifas/precios/{linea.Id}")).IsSuccessStatusCode.Should().BeTrue();
        (await Resolver(cli, producto, cliente)).Origen.Should().Be("TipoCliente");
    }

    [Fact]
    public async Task Desde_el_articulo_se_ve_tambien_a_quien_le_toca_por_su_familia()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var conservas = await Crear(cli, "/familias", new { Nombre = "Conservas" });
        var pescado = await Crear(cli, "/familias", new { Nombre = "Pescado", PadreId = conservas });
        var otra = await Crear(cli, "/familias", new { Nombre = "Bebidas" });
        var atun = await Crear(cli, "/productos", new { Nombre = "Atún", PrecioUnitario = 3m, CodigoIva = "IVA10", FamiliaId = pescado });
        var cerca = await Crear(cli, "/clientes", new { Nombre = "Cerca" });
        var lejos = await Crear(cli, "/clientes", new { Nombre = "Lejos" });
        var ajeno = await Crear(cli, "/clientes", new { Nombre = "Ajeno" });
        await Fijar(cli, new { ClienteId = cerca, FamiliaId = conservas, Precios = new[] { new { Descuento = 3m } } });
        await Fijar(cli, new { ClienteId = cerca, FamiliaId = pescado, Precios = new[] { new { Descuento = 6m } } });
        await Fijar(cli, new { ClienteId = lejos, FamiliaId = conservas, Precios = new[] { new { Descuento = 4m } } });
        await Fijar(cli, new { ClienteId = ajeno, FamiliaId = otra, Precios = new[] { new { Descuento = 9m } } });

        var filas = (await cli.GetFromJsonAsync<List<DeArticuloResp>>($"/productos/{atun}/precios-especiales"))!;
        filas.Select(f => (f.Nombre, f.Linea.Ambito, f.Linea.Nombre)).Should().Equal(("Cerca", "Familia", "Conservas > Pescado"), ("Lejos", "Familia", "Conservas"));
    }

    [Fact]
    public async Task Las_reglas_y_las_fechas_se_guardan_sin_tocar_los_precios()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = await Articulo(cli, "Vinagre", 10m);
        var tarifa = await Crear(cli, "/tarifas", new { Nombre = "PVP", EsDefecto = true });
        await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto, Precio = 10m, DescuentoPorcentaje = 20m });
        var cliente = await Crear(cli, "/clientes", new { Nombre = "Con acuerdo" });
        await Fijar(cli, new { ClienteId = cliente, Precios = new[] { new { Descuento = 5m } } });
        (await Resolver(cli, producto, cliente)).DescuentoPorcentaje.Should().Be(24m);

        var guardar = await cli.PutAsJsonAsync("/precios-especiales", new { ClienteId = cliente, FechaInicio = "2026-01-01", FechaFin = "2026-06-30", Notas = "Contrato 12", PermiteCambiarPrecio = false, SumaDescuentos = false });
        var hoja = (await guardar.Content.ReadFromJsonAsync<EspecialesResp>())!.DelGrupo!;
        (hoja.Notas, hoja.PermiteCambiarPrecio, hoja.SumaDescuentos, hoja.Precios.Count).Should().Be(("Contrato 12", false, false, 1));

        var p = await Resolver(cli, producto, cliente, "&fecha=2026-06-30");
        (p.DescuentoPorcentaje, p.PermiteCambiar).Should().Be((5m, false));
        (await Resolver(cli, producto, cliente, "&fecha=2026-07-01")).Origen.Should().Be("TarifaDefecto");

        (await Codigo(await cli.PutAsJsonAsync("/precios-especiales", new { ClienteId = cliente, FechaInicio = "2026-02-01", FechaFin = "2026-01-01" }))).Should().Be("tarifa.vigencia_invalida");
        (await Codigo(await cli.PutAsJsonAsync("/precios-especiales", new { Notas = "de nadie" }))).Should().Be("precios_especiales.sin_dueno");
        (await cli.GetAsync($"/precios-especiales?clienteId={Guid.NewGuid()}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Los_de_una_empresa_van_por_delante_y_la_otra_no_los_ve()
    {
        var (cli, empresaA) = await Ayudas.ConEmpresaAsync(_fabrica);
        var grupo = (await cli.GetFromJsonAsync<IdResp>("/grupos/actual"))!.Id;
        var producto = await Articulo(cli, "Miel", 10m);
        var deFicha = await Crear(cli, "/tarifas", new { Nombre = "De ficha" });
        var deA = await Crear(cli, "/tarifas", new { Nombre = "Solo en A" });
        await cli.PutAsJsonAsync($"/tarifas/{deFicha}/precios", new { ProductoId = producto, Precio = 9m });
        await cli.PutAsJsonAsync($"/tarifas/{deA}/precios", new { ProductoId = producto, Precio = 8m });
        var cliente = await Crear(cli, "/clientes", new { Nombre = "De las dos", TarifaId = deFicha });

        // La tarifa que tiene solo en esta empresa sustituye a la de su ficha.
        (await cli.PutAsJsonAsync($"/clientes/{cliente}/condiciones", new { TarifaId = deA, DiasVencimiento = 30 })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await cli.GetFromJsonAsync<CondicionesResp>($"/clientes/{cliente}/condiciones"))!.Should().Be(new CondicionesResp(deA, 30));
        (await Resolver(cli, producto, cliente)).Precio.Should().Be(8m);
        (await Codigo(await cli.PutAsJsonAsync($"/clientes/{cliente}/condiciones", new { TarifaId = Guid.NewGuid() }))).Should().Be("condiciones.tarifa_no_valida");

        await Fijar(cli, new { ClienteId = cliente, ProductoId = producto, Precio = 7m });
        await Fijar(cli, new { ClienteId = cliente, SoloEmpresa = true, ProductoId = producto, Precio = 6m });
        (await Resolver(cli, producto, cliente)).Precio.Should().Be(6m);

        var empresaB = await Crear(cli, "/empresas", new { Nif = Ayudas.GenerarNif(), RazonSocial = "Empresa B SL", GrupoId = grupo });
        await Seleccionar(cli, empresaB);
        (await Resolver(cli, producto, cliente)).Precio.Should().Be(7m);
        var enB = await Leer(cli, cliente);
        (enB.TarifaId, enB.DelGrupo is not null, enB.DeLaEmpresa is null).Should().Be(((Guid?)deFicha, true, true));

        // Al eliminar el cliente desde B se quitan también los que tenía solo en A.
        (await cli.DeleteAsync($"/clientes/{cliente}")).StatusCode.Should().Be(HttpStatusCode.OK);
        await Seleccionar(cli, empresaA);
        (await cli.GetFromJsonAsync<List<DeArticuloResp>>($"/productos/{producto}/precios-especiales"))!.Should().BeEmpty();
        await cli.DeleteAsync($"/tarifas/{deFicha}");
        await cli.DeleteAsync($"/tarifas/{deA}");
        (await cli.DeleteAsync($"/productos/{producto}")).IsSuccessStatusCode.Should().BeTrue("ya no tiene precio en ningún sitio");
    }

    [Fact]
    public async Task Copia_los_precios_de_otro_cliente_y_respeta_los_que_ya_tiene()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await Articulo(cli, "Queso", 10m);
        var b = await Articulo(cli, "Jamón", 20m);
        var origen = await Crear(cli, "/clientes", new { Nombre = "Origen" });
        var destino = await Crear(cli, "/clientes", new { Nombre = "Destino" });
        await Fijar(cli, new { ClienteId = origen, ProductoId = a, Precio = 9m });
        await Fijar(cli, new { ClienteId = origen, ProductoId = b, Precio = 18m });
        await Fijar(cli, new { ClienteId = origen, SoloEmpresa = true, ProductoId = b, Precio = 17m });
        await Fijar(cli, new { ClienteId = destino, ProductoId = a, Precio = 5m });

        var copia = (await (await cli.PostAsJsonAsync("/precios-especiales/copia", new { ClienteId = destino, DeClienteId = origen })).Content.ReadFromJsonAsync<CopiaResp>())!;
        copia.Should().Be(new CopiaResp(2, 1));
        (await Resolver(cli, a, destino)).Precio.Should().Be(5m);
        (await Resolver(cli, b, destino)).Precio.Should().Be(17m);

        (await Codigo(await cli.PostAsJsonAsync("/precios-especiales/copia", new { ClienteId = destino, DeClienteId = destino }))).Should().Be("precios_especiales.mismo_origen");
        var enDolares = await Crear(cli, "/clientes", new { Nombre = "En dólares" });
        await cli.PutAsJsonAsync("/precios-especiales", new { ClienteId = enDolares, Divisa = "USD" });
        (await Codigo(await cli.PostAsJsonAsync("/precios-especiales/copia", new { ClienteId = enDolares, DeClienteId = origen }))).Should().Be("precios_especiales.otra_divisa");
    }

    [Fact]
    public async Task Un_tipo_con_precios_especiales_no_se_elimina()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tipo = await Crear(cli, "/tipos-tercero", new { Nombre = "Catering", Ambito = "Cliente" });
        var linea = await Fijar(cli, new { TipoClienteId = tipo, Precios = new[] { new { Descuento = 5m } } });

        var uso = (await cli.GetFromJsonAsync<UsoResp>($"/tipos-tercero/{tipo}/uso"))!;
        uso.Otros.Should().ContainSingle(o => o.Origen == "precio_especial" && o.Cantidad == 1 && o.Empresa == "todas las empresas");
        (await cli.DeleteAsync($"/tipos-tercero/{tipo}")).StatusCode.Should().Be(HttpStatusCode.Conflict);

        await cli.DeleteAsync($"/tarifas/precios/{linea.Id}");
        (await cli.DeleteAsync($"/tipos-tercero/{tipo}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var soloProveedores = await Crear(cli, "/tipos-tercero", new { Nombre = "Fabricante", Ambito = "Proveedor" });
        (await cli.GetAsync($"/precios-especiales?tipoClienteId={soloProveedores}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Pone_y_quita_una_tarifa_a_varios_clientes_a_la_vez()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tarifa = await Crear(cli, "/tarifas", new { Nombre = "Campaña" });
        var otra = await Crear(cli, "/tarifas", new { Nombre = "Otra" });
        var a = await Crear(cli, "/clientes", new { Nombre = "A", TarifaId = tarifa });
        var b = await Crear(cli, "/clientes", new { Nombre = "B" });
        var c = await Crear(cli, "/clientes", new { Nombre = "C" });

        async Task<int> Poner(Guid id, string ruta, bool soloEmpresa, params Guid[] clientes)
        {
            var r = await cli.PostAsJsonAsync($"/tarifas/{id}/clientes{ruta}", new { ClienteIds = clientes, SoloEmpresa = soloEmpresa });
            r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
            return (await r.Content.ReadFromJsonAsync<CambiadosResp>())!.Clientes;
        }

        (await Poner(tarifa, "", false, a, b)).Should().Be(1, "A ya la tenía");
        (await Poner(tarifa, "", true, c)).Should().Be(1);
        (await Poner(otra, "", true, a)).Should().Be(1);

        var clientes = (await cli.GetFromJsonAsync<List<ConTarifaResp>>($"/tarifas/{tarifa}/clientes"))!;
        clientes.Should().Equal(new ConTarifaResp(a, "A", false, otra), new ConTarifaResp(b, "B", false, null), new ConTarifaResp(c, "C", true, null));
        (await cli.GetFromJsonAsync<Dictionary<Guid, int>>("/tarifas/clientes"))!.Should().BeEquivalentTo(new Dictionary<Guid, int> { [tarifa] = 3, [otra] = 1 });
        (await cli.DeleteAsync($"/tarifas/{otra}")).StatusCode.Should().Be(HttpStatusCode.Conflict, "A la lleva en esta empresa");

        (await Poner(tarifa, "/quitar", false, b, c)).Should().Be(2);
        (await cli.GetFromJsonAsync<List<ConTarifaResp>>($"/tarifas/{tarifa}/clientes"))!.Select(x => x.Id).Should().Equal(a);
        (await Codigo(await cli.PostAsJsonAsync($"/tarifas/{tarifa}/clientes", new { ClienteIds = Array.Empty<Guid>() }))).Should().Be("tarifa.sin_clientes");
        (await cli.PostAsJsonAsync($"/tarifas/{Guid.NewGuid()}/clientes", new { ClienteIds = new[] { a } })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Da_los_precios_de_todo_un_documento_de_una_vez()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await Articulo(cli, "Pan", 1m);
        var b = await Articulo(cli, "Leche", 2m);
        var cliente = await Crear(cli, "/clientes", new { Nombre = "Colegio" });
        await Fijar(cli, new { ClienteId = cliente, ProductoId = a, Precios = new[] { new { Precio = 0.9m, CantidadDesde = 1m }, new { Precio = 0.8m, CantidadDesde = 100m } } });

        var r = await cli.PostAsJsonAsync("/precios-venta", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = a, Cantidad = 5m }, new { ProductoId = a, Cantidad = 100m }, new { ProductoId = b, Cantidad = 1m } } });
        (await r.Content.ReadFromJsonAsync<List<ResueltoResp>>())!.Select(p => (p.Precio, p.Origen)).Should().Equal((0.9m, "Cliente"), (0.8m, "Cliente"), (2m, "Catalogo"));
        (await cli.PostAsJsonAsync("/precios-venta", new { Lineas = new[] { new { ProductoId = Guid.NewGuid() } } })).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
