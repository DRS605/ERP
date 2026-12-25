using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// C2: los conceptos adicionales que la empresa añade siempre a sus pedidos de compra (a los de todos los proveedores, a los de un tipo o a los de uno), los que guarda para elegirlos,
/// y lo que por ellos se les debe a otros, junto con lo de las ventas.
/// </summary>
public sealed class ConceptosCompraPorDefectoTests : IClassFixture<FabricaApiPruebas>
{
    private const string Maestro = "/parametros/conceptos-compra";
    private readonly FabricaApiPruebas _fabrica;

    public ConceptosCompraPorDefectoTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record MaestroDto(Guid Id, string Concepto, decimal Valor, string? CodigoIva, string Destino, bool Activo, int Orden, string Ambito, string? TipoProveedorDestino, Guid? ProveedorDestinoId, string? Cuenta,
        Guid? AcreedorId, string? AcreedorNombre, bool EnCoste, Dictionary<string, string> ConceptoEnIdiomas);
    private sealed record DeSiempreDto(string Concepto, decimal Valor, string? CodigoIva, bool PorDefecto, Guid? AcreedorId, bool EnCoste);
    private sealed record ConceptoDto(Guid Id, string Concepto, decimal Valor, string CodigoIva, bool PorDefecto, decimal Importe, bool EnCoste);
    private sealed record LineaDto(Guid Id, decimal PrecioUnitario, decimal CosteUnitario);
    private sealed record PedidoDto(Guid Id, string Divisa, List<LineaDto> Lineas, List<ConceptoDto> Conceptos);
    private sealed record PedidosDto(List<ResumenDto> Pedidos);
    private sealed record ResumenDto(Guid Id);
    private sealed record CargoDto(string Origen, Guid DocumentoId, string Documento, string Concepto, string Destino, Guid? TerceroId, string Tercero, decimal Importe);
    private sealed record AcreedorDto(Guid AcreedorId, string Acreedor, decimal Total, List<CargoDto> Cargos);
    private sealed record InformeDto(decimal Total, List<AcreedorDto> Acreedores);
    private sealed record UsoFueraDto(string Origen, string Descripcion, int Cantidad);
    private sealed record UsoDto(List<UsoFueraDto> Otros);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<string> ProblemaAsync(Task<HttpResponseMessage> peticion, HttpStatusCode estado, string codigo)
    {
        var r = await peticion;
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        var problema = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
        problema.Codigo.Should().Be(codigo);
        return problema.Title!;
    }

    private static List<string> Avisos(HttpResponseMessage r) => r.Headers.TryGetValues("X-Avisos", out var v) ? JsonSerializer.Deserialize<List<string>>(Uri.UnescapeDataString(v.Single()))! : [];

    private static async Task<Guid> IdAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static Task<Guid> ProveedorAsync(HttpClient c, string nombre, string? tipo = null, string? divisa = null, string? idioma = null) =>
        IdAsync(c, "/proveedores", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Tipo = tipo, Divisa = divisa, Idioma = idioma });

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre, decimal? kilos = 5m) =>
        IdAsync(c, "/productos", new { Nombre = nombre, PrecioUnitario = 40m, PrecioCompra = 20m, CodigoIva = "IVA10", Tipo = "Bien", ControlarStock = true, PesoNeto = kilos });

    private static object Dato(string concepto, decimal valor, string ambito = "Global", string? tipo = null, Guid? proveedor = null, string destino = "Aparte", string calculo = "Importe", int orden = 10, string? iva = null, Guid? acreedor = null,
        string? cuenta = null, bool enCoste = false, bool abono = false, object? idiomas = null) => new
        {
            Concepto = concepto, Valor = valor, CodigoIva = iva, EsAbono = abono, Calculo = calculo, Destino = destino, Orden = orden, Ambito = ambito, TipoProveedorDestino = tipo, ProveedorDestinoId = proveedor, AcreedorId = acreedor,
            Cuenta = cuenta, EnCoste = enCoste, ConceptoEnIdiomas = idiomas,
        };

    private static object Pedido(Guid? proveedor, Guid articulo, decimal cantidad = 10m, object[]? conceptos = null, string? texto = null) =>
        new { ProveedorId = proveedor, ProveedorTexto = texto, Lineas = new[] { new { ProductoId = articulo, Cantidad = cantidad, PrecioUnitario = 20m } }, Conceptos = conceptos, Confirmar = true };

    private static async Task<List<string>> NombresAsync(HttpClient c, Guid? proveedor, Guid articulo, string? texto = null) =>
        (await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/compras/pedidos", Pedido(proveedor, articulo, texto: texto)))).Conceptos.ConvertAll(x => x.Concepto);

    [Fact]
    public async Task A_cada_proveedor_los_de_todos_los_de_su_tipo_y_los_suyos_en_su_orden()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await c.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Importador", Ambito = "Proveedor" });
        var (nacional, importador, articulo) = (await ProveedorAsync(c, "Hortofrutícola del Segura SL"), await ProveedorAsync(c, "Frutas Tropicales SL", "Importador"), await ArticuloAsync(c, "Tomate"));

        await IdAsync(c, Maestro, Dato("Descuento de campaña", 2m, calculo: "Porcentaje", abono: true, orden: 40));
        var portes = await IdAsync(c, Maestro, Dato("Portes", 40m, orden: 10, cuenta: "624", enCoste: true));
        await IdAsync(c, Maestro, Dato("Aduana", 60m, "TipoProveedor", tipo: "importador", orden: 20, iva: "IVA0"));
        await IdAsync(c, Maestro, Dato("Selección", 0.5m, "Proveedor", proveedor: nacional, destino: "EnElPrecio", calculo: "PorUnidad", orden: 30));
        await IdAsync(c, Maestro, Dato("Grúa", 25m, "AMano", orden: 50));

        var lista = (await c.GetFromJsonAsync<List<MaestroDto>>(Maestro))!;
        lista.Select(x => x.Concepto).Should().Equal("Portes", "Aduana", "Selección", "Descuento de campaña", "Grúa");
        lista[1].TipoProveedorDestino.Should().Be("Importador", "se escribe como en el maestro");
        lista[0].Should().Match<MaestroDto>(x => x.CodigoIva == null && x.Cuenta == "624" && x.EnCoste && x.Activo);

        (await NombresAsync(c, nacional, articulo)).Should().Equal("Portes", "Selección", "Descuento de campaña");
        (await NombresAsync(c, importador, articulo)).Should().Equal("Portes", "Aduana", "Descuento de campaña");
        (await NombresAsync(c, null, articulo, "Tienda de la esquina")).Should().Equal(["Portes", "Descuento de campaña"], "a uno sin ficha, los de todos");

        // Los que se han dicho son los que quedan: ninguno, si la lista va vacía.
        (await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/compras/pedidos", Pedido(nacional, articulo, conceptos: [])))).Conceptos.Should().BeEmpty();

        // Antes de hacer el pedido se ven los mismos, y los guardados para elegirlos.
        var suyos = (await c.GetFromJsonAsync<List<DeSiempreDto>>($"/compras/conceptos/proveedor/{nacional}"))!;
        suyos.Select(x => (x.Concepto, x.PorDefecto, x.CodigoIva)).Should().Equal(("Portes", true, null), ("Selección", true, null), ("Descuento de campaña", true, null));
        (await c.GetFromJsonAsync<List<DeSiempreDto>>($"/compras/conceptos/proveedor/{Guid.Empty}"))!.Should().HaveCount(2);
        (await c.GetFromJsonAsync<List<DeSiempreDto>>("/compras/conceptos/guardados"))!.Should().ContainSingle().Which.Should().Match<DeSiempreDto>(x => x.Concepto == "Grúa" && !x.PorDefecto);

        // Desactivado o eliminado deja de añadirse; los pedidos hechos no cambian.
        (await LeerAsync<MaestroDto>(await c.PutAsJsonAsync($"{Maestro}/{portes}/activo", new { Activo = false }))).Activo.Should().BeFalse();
        (await c.DeleteAsync($"{Maestro}/{lista[3].Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await NombresAsync(c, nacional, articulo)).Should().Equal("Selección");
    }

    [Fact]
    public async Task Entran_en_el_pedido_con_el_iva_del_proveedor_en_su_moneda_y_en_su_idioma()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await LeerAsync<JsonElement>(await c.PostAsJsonAsync("/tipos-cambio", new { Divisa = "USD", Fecha = Ayudas.Hoy, TasaEur = 0.8m }));
        var (proveedor, articulo) = (await ProveedorAsync(c, "Midwest Seeds Inc", divisa: "USD", idioma: "en"), await ArticuloAsync(c, "Semilla"));
        await IdAsync(c, Maestro, Dato("Embalaje de exportación", 40m, enCoste: true, idiomas: new { en = "Export packaging" }));

        (await c.GetFromJsonAsync<List<DeSiempreDto>>($"/compras/conceptos/proveedor/{proveedor}"))!.Single().Valor.Should().Be(50m, "40 € son 50 dólares");
        (await c.GetFromJsonAsync<List<DeSiempreDto>>($"/compras/conceptos/proveedor/{proveedor}?divisa=EUR"))!.Single().Valor.Should().Be(40m);

        var p = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/compras/pedidos", Pedido(proveedor, articulo)));
        p.Divisa.Should().Be("USD");
        p.Conceptos.Should().ContainSingle().Which.Should().Match<ConceptoDto>(x => x.Importe == 50m && x.PorDefecto && x.EnCoste && x.CodigoIva == "IVA21");
        p.Lineas[0].CosteUnitario.Should().Be(25m);

        using var papel = PdfDocument.Open(await c.GetByteArrayAsync($"/compras/pedidos/{p.Id}/pdf"));
        var texto = string.Join(" ", papel.GetPages().SelectMany(x => x.GetWords()).Select(w => w.Text));
        texto.Should().Contain("Export packaging").And.NotContain("Embalaje");
    }

    [Fact]
    public async Task El_que_no_se_puede_aplicar_no_impide_el_pedido_y_llega_tambien_a_los_de_reposicion()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, sinPeso) = (await ProveedorAsync(c, "Hortofrutícola del Segura SL"), await ArticuloAsync(c, "Pepino", kilos: null));
        (await c.PutAsJsonAsync($"/productos/{sinPeso}/niveles-stock", new { Minimo = 30m })).IsSuccessStatusCode.Should().BeTrue();
        await IdAsync(c, Maestro, Dato("Ecotasa", 0.05m, calculo: "PorKilo", orden: 10));
        await IdAsync(c, Maestro, Dato("Portes", 40m, orden: 20));

        var r = await c.PostAsJsonAsync("/compras/pedidos", Pedido(proveedor, sinPeso));
        (await LeerAsync<PedidoDto>(r)).Conceptos.Select(x => x.Concepto).Should().Equal("Portes");
        Avisos(r).Should().Contain(a => a.Contains("Ecotasa") && a.Contains("No se ha aplicado"));

        await LeerAsync<JsonElement>(await c.PostAsJsonAsync("/compras/reposicion/generar", new { Encargos = new[] { new { ProductoId = sinPeso, ProveedorId = proveedor, Cantidad = 4m } } }));
        var pedidos = (await c.GetFromJsonAsync<PedidosDto>($"/compras/pedidos/lista?proveedorId={proveedor}"))!.Pedidos;
        pedidos.Should().HaveCount(2);
        foreach (var uno in pedidos)
        {
            (await c.GetFromJsonAsync<PedidoDto>($"/compras/pedidos/{uno.Id}"))!.Conceptos.Select(x => x.Concepto).Should().Equal("Portes");
        }
    }

    [Fact]
    public async Task Se_comprueba_a_quien_se_aplica_quien_lo_factura_y_su_impuesto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (vega, baja) = (await ProveedorAsync(c, "Transportes Vega"), await ProveedorAsync(c, "Ya no trabaja con nosotros"));
        Task<HttpResponseMessage> Crear(object datos) => c.PostAsJsonAsync(Maestro, datos);

        await ProblemaAsync(Crear(Dato("Portes", 40m, "TipoProveedor")), HttpStatusCode.BadRequest, "cargo.tipo_proveedor_obligatorio");
        await ProblemaAsync(Crear(Dato("Portes", 40m, "TipoProveedor", tipo: "Ninguno así")), HttpStatusCode.BadRequest, "cargo.tipo_proveedor_desconocido");
        await ProblemaAsync(Crear(Dato("Portes", 40m, "Proveedor")), HttpStatusCode.BadRequest, "cargo.proveedor_obligatorio");
        await ProblemaAsync(Crear(Dato("Portes", 40m, "Proveedor", proveedor: Guid.NewGuid())), HttpStatusCode.BadRequest, "cargo.proveedor_desconocido");
        await ProblemaAsync(Crear(Dato("Portes", 40m, destino: "Suplido")), HttpStatusCode.BadRequest, "cargo.suplido_compra");
        await ProblemaAsync(Crear(Dato("Flete", 40m, destino: "SoloCoste", acreedor: Guid.NewGuid())), HttpStatusCode.BadRequest, "cargo.acreedor_no_existe");
        (await Crear(Dato("Portes", 40m, iva: "IVA99"))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await Crear(Dato("", 40m))).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await ProblemaAsync(c.GetAsync($"{Maestro}/{Guid.NewGuid()}"), HttpStatusCode.NotFound, "cargo.no_encontrado")).Should().Be("El concepto adicional no existe.");
        await ProblemaAsync(c.GetAsync($"/compras/conceptos/proveedor/{Guid.NewGuid()}"), HttpStatusCode.NotFound, "proveedor.no_encontrado");

        // Quien se da de baja no se puede elegir, pero lo que ya es suyo se puede seguir cambiando.
        var flete = await IdAsync(c, Maestro, Dato("Flete", 100m, "Proveedor", proveedor: vega, destino: "SoloCoste", acreedor: baja));
        (await c.PostAsync($"/proveedores/{baja}/baja", null)).IsSuccessStatusCode.Should().BeTrue();
        await ProblemaAsync(Crear(Dato("Seguro", 10m, destino: "SoloCoste", acreedor: baja)), HttpStatusCode.BadRequest, "cargo.acreedor_de_baja");
        var cambiado = await LeerAsync<MaestroDto>(await c.PutAsJsonAsync($"{Maestro}/{flete}", Dato("Flete", 120m, "Proveedor", proveedor: vega, destino: "SoloCoste", acreedor: baja)));
        cambiado.Should().Match<MaestroDto>(x => x.Valor == 120m && x.AcreedorId == baja && x.AcreedorNombre == "Ya no trabaja con nosotros");

        // Mientras lo use un concepto no se elimina, y el de otra empresa no se ve.
        (await c.DeleteAsync($"/proveedores/{vega}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await otra.GetAsync($"{Maestro}/{flete}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await otra.GetFromJsonAsync<List<MaestroDto>>(Maestro))!.Should().BeEmpty();
    }

    [Fact]
    public async Task Un_tipo_de_proveedor_se_renombra_tambien_en_ellos_y_no_se_elimina_si_lo_usan()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tipo = await IdAsync(c, "/tipos-tercero", new { Nombre = "Importador", Ambito = "Proveedor" });
        await IdAsync(c, Maestro, Dato("Aduana", 60m, "TipoProveedor", tipo: "Importador"));

        (await c.GetFromJsonAsync<UsoDto>($"/tipos-tercero/{tipo}/uso"))!.Otros.Should().ContainSingle().Which.Should().Be(new UsoFueraDto("concepto_compra", "concepto adicional por defecto de ese tipo de proveedor", 1));
        (await c.DeleteAsync($"/tipos-tercero/{tipo}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        await LeerAsync<JsonElement>(await c.PutAsJsonAsync($"/tipos-tercero/{tipo}", new { Nombre = "Comercio exterior" }));
        (await c.GetFromJsonAsync<List<MaestroDto>>(Maestro))!.Single().TipoProveedorDestino.Should().Be("Comercio exterior");
    }

    [Fact]
    public async Task Lo_que_factura_otro_sale_por_acreedor_al_recibir_junto_con_lo_de_las_ventas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, vega, articulo) = (await ProveedorAsync(c, "Hortofrutícola del Segura SL"), await ProveedorAsync(c, "Transportes Vega"), await ArticuloAsync(c, "Tomate"));
        await IdAsync(c, Maestro, Dato("Flete", 100m, destino: "SoloCoste", acreedor: vega));
        var p = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/compras/pedidos", Pedido(proveedor, articulo, 3m)));
        Task<InformeDto?> Informe(string mas = "") => c.GetFromJsonAsync<InformeDto>($"/informes/cargos-acreedor{mas}");
        (await Informe())!.Acreedores.Should().BeEmpty("aún no se ha recibido nada");

        // En tres recepciones, 33,33 + 33,34 + 33,33: entre las tres, lo que cuesta.
        var albaranes = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            var recibido = await LeerAsync<JsonElement>(await c.PostAsJsonAsync($"/compras/pedidos/{p.Id}/recibir", new { Lineas = new[] { new { LineaPedidoId = p.Lineas[0].Id, Cantidad = 1m } } }));
            albaranes.Add(recibido.GetProperty("id").GetGuid());
        }

        var cliente = await IdAsync(c, "/clientes", new { Nombre = "Frutas del Turia SL", NifFiscal = Ayudas.GenerarNif() });
        await IdAsync(c, "/facturas", new
        {
            ClienteId = cliente, Lineas = new[] { new { ProductoId = articulo, Cantidad = 1m } }, Cargos = new[] { new { Concepto = "Portes", Valor = 30m, CodigoIva = "IVA21", Calculo = "Importe", Destino = "Aparte", AcreedorId = vega } },
        });

        var suyo = (await Informe())!.Acreedores.Should().ContainSingle().Subject;
        suyo.Total.Should().Be(130m);
        suyo.Cargos.Where(x => x.Origen == "Recepcion").Should().HaveCount(3).And.OnlyContain(x => albaranes.Contains(x.DocumentoId) && x.TerceroId == proveedor && x.Tercero == "Hortofrutícola del Segura SL" && x.Destino == "SoloCoste")
            .And.Subject.Sum(x => x.Importe).Should().Be(100m);
        suyo.Cargos.Single(x => x.Origen == "Factura").Should().Match<CargoDto>(x => x.Concepto == "Portes" && x.TerceroId == cliente);
        (await Informe("?situacion=Compras"))!.Total.Should().Be(100m);
        (await Informe("?situacion=Facturado"))!.Total.Should().Be(30m);
        (await Informe($"?acreedor={proveedor}"))!.Acreedores.Should().BeEmpty();
        (await Informe("?desde=2020-01-01&hasta=2020-01-31"))!.Acreedores.Should().BeEmpty();
        (await c.GetStringAsync("/informes/cargos-acreedor/csv?situacion=Compras")).Should().Contain($"Transportes Vega;{Ayudas.Hoy:dd/MM/yyyy};Recepción;").And.Contain(";Hortofrutícola del Segura SL;Flete;Coste de la compra;33,3");
    }
}
