using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>La factura de un transportista, una aseguradora… que paga los conceptos adicionales de las ventas y de las compras.</summary>
public sealed class LiquidacionConceptosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public LiquidacionConceptosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string Title, string? Codigo);
    private sealed record FacturaQueLiquidaDto(Guid Id, string Numero);
    private sealed record ConceptoDto(string Origen, Guid DocumentoId, string Documento, DateOnly Fecha, string Concepto, string Destino, string Tercero, decimal Importe, decimal Pendiente, List<FacturaQueLiquidaDto> Facturas);
    private sealed record AcreedorDto(Guid AcreedorId, decimal Total, decimal Pendiente, List<ConceptoDto> Cargos);
    private sealed record InformeDto(decimal Total, decimal Pendiente, List<AcreedorDto> Acreedores);
    private sealed record InicioDto(string Nombre, List<ConceptoDto> Conceptos);
    private sealed record ClaveDto(string Origen, Guid DocumentoId, DateOnly Fecha, string Concepto, string Destino);
    private sealed record LineaParaDto(string Descripcion, decimal Cantidad, decimal PrecioUnitario, string? CodigoIva, bool Suplido, List<ClaveDto> Liquida);
    private sealed record PropuestaDto(Guid? ProveedorId, string Divisa, List<LineaParaDto> Lineas);
    private sealed record LiquidadoDto(Guid DocumentoId, string Documento, string Concepto, decimal Previsto);
    private sealed record LineaDto(Guid Id, string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal Base, bool Suplido, List<LiquidadoDto> Liquida);
    private sealed record GastoDto(Guid Id, string NumeroCompleto, string Estado, decimal BaseImponible, decimal CuotaIva, decimal Total, List<LineaDto> Lineas);
    private sealed record VentaLineaDto(Guid Id);
    private sealed record AlbaranDto(Guid Id, string NumeroCompleto, List<VentaLineaDto> Lineas);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static async Task<string> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        var p = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
        p.Codigo.Should().Be(codigo, "{0}", p.Title);
        return p.Title;
    }

    private static Task<Guid> ProveedorAsync(HttpClient c, string nombre, string? divisa = null) => CrearAsync(c, "/proveedores", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Divisa = divisa });

    private static Task<Guid> ArticuloAsync(HttpClient c) =>
        CrearAsync(c, "/productos", new { Nombre = "Tomate", Tipo = "Bien", ControlarStock = true, PrecioCompra = 1m, PrecioUnitario = 2m, CodigoIva = "IVA4" });

    private static object Cargo(string concepto, decimal valor, Guid acreedor, string destino = "Aparte") => new { Concepto = concepto, Valor = valor, Calculo = "Importe", Destino = destino, AcreedorId = acreedor };

    private static async Task<Guid> VentaAsync(HttpClient c, Guid cliente, Guid articulo, params object[] cargos) =>
        await CrearAsync(c, "/facturas", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = articulo, Cantidad = 10m } }, Cargos = cargos });

    private static async Task<Guid> RecepcionAsync(HttpClient c, Guid proveedor, Guid articulo, decimal flete, Guid acreedor) => await CrearAsync(c, "/compras/albaranes", new
    {
        ProveedorId = proveedor, Lineas = new[] { new { ProductoId = articulo, Cantidad = 100m, PrecioUnitario = 1m } }, Conceptos = new[] { Cargo("Flete", flete, acreedor, "SoloCoste") },
    });

    private static async Task<List<ConceptoDto>> PendientesAsync(HttpClient c, Guid acreedor) => (await c.GetFromJsonAsync<InicioDto>($"/compras/facturas/nueva?proveedorId={acreedor}"))!.Conceptos;

    private static async Task<InformeDto> InformeAsync(HttpClient c, Guid acreedor, string liquidacion = "Todos") =>
        (await c.GetFromJsonAsync<InformeDto>($"/informes/cargos-acreedor?acreedor={acreedor}&liquidacion={liquidacion}"))!;

    private static ClaveDto Clave(ConceptoDto x) => new(x.Origen, x.DocumentoId, x.Fecha, x.Concepto, x.Destino);

    private static async Task<PropuestaDto> LineasAsync(HttpClient c, Guid acreedor, IEnumerable<ConceptoDto> conceptos, bool agrupar = false) =>
        await LeerAsync<PropuestaDto>(await c.PostAsJsonAsync("/compras/facturas/lineas", new { ProveedorId = acreedor, Conceptos = conceptos.Select(Clave), Agrupar = agrupar }));

    private static object[] Para(IEnumerable<LineaParaDto> lineas) => lineas.Select(l => (object)new { l.Descripcion, l.Cantidad, l.PrecioUnitario, l.CodigoIva, l.Suplido, l.Liquida }).ToArray();

    private static Task<HttpResponseMessage> FacturarAsync(HttpClient c, Guid acreedor, string numero, object[] lineas) =>
        c.PostAsJsonAsync("/compras/facturas", new { ProveedorId = acreedor, NumeroFacturaProveedor = numero, Concepto = "Transportes", Lineas = lineas });

    [Fact]
    public async Task La_factura_del_transportista_liquida_los_portes_de_las_ventas_y_de_las_compras_y_al_anularla_vuelven_a_estar_pendientes()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (vega, otro, campo, tomate) = (await ProveedorAsync(c, "Transportes Vega"), await ProveedorAsync(c, "Seguros Mar"), await ProveedorAsync(c, "Semillas del Sur"), await ArticuloAsync(c));
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Frutas Pérez", NifFiscal = Ayudas.GenerarNif() });
        await VentaAsync(c, cliente, tomate, Cargo("Portes", 30m, vega), Cargo("Seguro", 5m, otro));
        var recepcion = await RecepcionAsync(c, campo, tomate, 80m, vega);

        var pendientes = await PendientesAsync(c, vega);
        pendientes.Select(x => (x.Origen, x.Concepto, x.Tercero, x.Pendiente)).Should().BeEquivalentTo([("Factura", "Portes", "Frutas Pérez", 30m), ("Recepcion", "Flete", "Semillas del Sur", 80m)]);

        var propuesta = await LineasAsync(c, vega, pendientes);
        propuesta.Lineas.Should().HaveCount(2).And.OnlyContain(l => l.Liquida.Count == 1 && l.Cantidad == 1m && !l.Suplido);
        propuesta.Lineas.Sum(l => l.PrecioUnitario).Should().Be(110m);

        // El transportista cobra algo más por los portes: el concepto queda liquidado igual.
        var suyas = propuesta.Lineas.Select(l => l.Descripcion.StartsWith("Portes", StringComparison.Ordinal) ? l with { PrecioUnitario = 33m } : l).ToList();
        var factura = await LeerAsync<GastoDto>(await FacturarAsync(c, vega, "V-1", Para(suyas)));
        factura.BaseImponible.Should().Be(113m);
        factura.Lineas.SelectMany(l => l.Liquida).Select(x => (x.Concepto, x.Previsto)).Should().BeEquivalentTo([("Portes", 30m), ("Flete", 80m)]);

        (await PendientesAsync(c, vega)).Should().BeEmpty();
        var informe = await InformeAsync(c, vega);
        (informe.Total, informe.Pendiente).Should().Be((110m, 0m));
        informe.Acreedores.Single().Cargos.Should().OnlyContain(x => x.Facturas.Single().Id == factura.Id && x.Facturas.Single().Numero == factura.NumeroCompleto);
        (await InformeAsync(c, vega, "Pendientes")).Acreedores.Should().BeEmpty();
        (await InformeAsync(c, vega, "Liquidados")).Total.Should().Be(110m);
        (await PendientesAsync(c, otro)).Single().Concepto.Should().Be("Seguro");

        (await ProblemaAsync(await FacturarAsync(c, vega, "V-2", Para(suyas)), HttpStatusCode.Conflict, "gasto.concepto_liquidado")).Should().Contain(factura.NumeroCompleto);

        // Corregirla sin decir lo que liquida lo conserva; quitar su línea lo deja pendiente.
        var flete = factura.Lineas.Single(l => l.Liquida.Single().DocumentoId == recepcion);
        var corregida = await LeerAsync<GastoDto>(await c.PutAsJsonAsync($"/compras/facturas/{factura.Id}", new
        {
            ProveedorId = vega, NumeroFacturaProveedor = "V-1", Concepto = "Transportes", Lineas = new[] { new { flete.Id, flete.Descripcion, flete.Cantidad, PrecioUnitario = 82m } },
        }));
        corregida.Lineas.Single().Liquida.Single().Concepto.Should().Be("Flete");
        (await PendientesAsync(c, vega)).Select(x => (x.Concepto, x.Pendiente)).Should().Equal(("Portes", 30m));

        await LeerAsync<object>(await c.PostAsJsonAsync($"/compras/facturas/{factura.Id}/anular", new { Motivo = "Factura equivocada" }));
        (await PendientesAsync(c, vega)).Sum(x => x.Pendiente).Should().Be(110m);
    }

    [Fact]
    public async Task Lo_que_no_es_suyo_esta_repetido_o_viene_de_un_albaran_se_rechaza()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (vega, otro, campo, tomate) = (await ProveedorAsync(c, "Transportes Vega"), await ProveedorAsync(c, "Seguros Mar"), await ProveedorAsync(c, "Semillas del Sur"), await ArticuloAsync(c));
        await RecepcionAsync(c, campo, tomate, 80m, vega);
        var pendientes = await PendientesAsync(c, vega);
        var linea = (await LineasAsync(c, vega, pendientes)).Lineas.Single();

        await ProblemaAsync(await FacturarAsync(c, otro, "S-1", Para([linea])), HttpStatusCode.BadRequest, "gasto.concepto_desconocido");
        await ProblemaAsync(await FacturarAsync(c, vega, "V-1", Para([linea, linea])), HttpStatusCode.BadRequest, "gasto.concepto_repetido");
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", new { ProveedorTexto = "Transportes de paso", Concepto = "Transportes", Lineas = Para([linea]) }), HttpStatusCode.BadRequest, "gasto.concepto_sin_acreedor");

        var albaran = await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync("/compras/albaranes", new { ProveedorId = vega, Lineas = new[] { new { ProductoId = tomate, Cantidad = 5m, PrecioUnitario = 1m } } }));
        var deAlbaran = new { linea.Descripcion, Cantidad = 5m, PrecioUnitario = 1m, LineaAlbaranId = albaran.Lineas[0].Id, linea.Liquida };
        await ProblemaAsync(await FacturarAsync(c, vega, "V-1", [deAlbaran]), HttpStatusCode.BadRequest, "gasto.concepto_con_origen");
        (await PendientesAsync(c, vega)).Should().HaveCount(1, "ninguna se ha registrado");
    }

    [Fact]
    public async Task Los_iguales_se_agrupan_en_una_linea_y_los_suplidos_van_sin_impuestos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (vega, tomate) = (await ProveedorAsync(c, "Transportes Vega"), await ArticuloAsync(c));
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Frutas Pérez", NifFiscal = Ayudas.GenerarNif() });
        for (var i = 0; i < 3; i++)
        {
            await VentaAsync(c, cliente, tomate, Cargo("Portes", 10m + i, vega), Cargo("Tasas", 4m, vega, "Suplido"));
        }

        var propuesta = await LineasAsync(c, vega, await PendientesAsync(c, vega), agrupar: true);
        propuesta.Lineas.Select(l => (l.Descripcion, l.PrecioUnitario, l.Suplido, l.Liquida.Count)).Should().BeEquivalentTo([("Portes · 3 documentos", 33m, false, 3), ("Tasas · 3 documentos", 12m, true, 3)]);

        var factura = await LeerAsync<GastoDto>(await FacturarAsync(c, vega, "V-1", Para(propuesta.Lineas)));
        (factura.BaseImponible, factura.CuotaIva, factura.Total).Should().Be((33m, 6.93m, 51.93m));
        (await PendientesAsync(c, vega)).Should().BeEmpty();
    }

    [Fact]
    public async Task Lo_liquidado_con_el_albaran_no_vuelve_a_estar_pendiente_al_facturarlo_ni_al_rehacer_la_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (vega, tomate) = (await ProveedorAsync(c, "Transportes Vega"), await ArticuloAsync(c));
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Frutas Pérez", NifFiscal = Ayudas.GenerarNif() });
        var albaran = await CrearAsync(c, "/albaranes-venta", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = tomate, Cantidad = 10m } }, Cargos = new[] { Cargo("Portes", 25m, vega, "EnElPrecio") } });
        var delAlbaran = await PendientesAsync(c, vega);
        delAlbaran.Should().ContainSingle().Which.Origen.Should().Be("Albaran");
        await LeerAsync<GastoDto>(await FacturarAsync(c, vega, "V-1", Para((await LineasAsync(c, vega, delAlbaran)).Lineas)));

        for (var i = 0; i < 2; i++)
        {
            var factura = await CrearAsync(c, "/albaranes-venta/facturar", new { AlbaranIds = new[] { albaran } });
            var suyo = (await InformeAsync(c, vega)).Acreedores.Single().Cargos.Single();
            (suyo.Origen, suyo.Pendiente, suyo.Facturas.Count).Should().Be(("Factura", 0m, 1));
            await LeerAsync<object>(await c.PostAsJsonAsync($"/facturas/{factura}/anular", new { Motivo = "Datos equivocados" }));
            (await PendientesAsync(c, vega)).Should().BeEmpty();
        }
    }
}
