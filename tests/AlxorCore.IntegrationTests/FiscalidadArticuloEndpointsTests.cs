using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Fiscal del artículo (A3a): IVA de venta y de compra del catálogo de la empresa, herencia de la familia, exención del
/// recargo de equivalencia, factura de un pedido de compra repartida por tipos e IGIC (tipos, documentos y declaraciones).
/// </summary>
public sealed class FiscalidadArticuloEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FiscalidadArticuloEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ProblemaResp(string? Title, string? Codigo);
    private sealed record ArticuloResp(Guid Id, string Nombre, string CodigoIva, string? CodigoIvaCompra, bool SinRecargo, decimal PorcentajeIva);
    private sealed record FamiliaResp(Guid Id, string Nombre, string? CodigoIvaDefecto, string? CodigoIvaCompraDefecto, EfectivosResp Efectivos);
    private sealed record EfectivosResp(string? CodigoIva, string? CodigoIvaCompra);
    private sealed record ImpuestoResp(string Codigo, string Nombre, string Tipo, decimal Porcentaje, string Clase);
    private sealed record TipoIvaResp(Guid Id, string Codigo, string Nombre, decimal Porcentaje, decimal RecargoEquivalencia, string Clase, string? MencionFactura, bool Activo);
    private sealed record LineaFacResp(string Descripcion, string CodigoIva, decimal PorcentajeIva, decimal CuotaIva, decimal CuotaRecargo);
    private sealed record FacturaResp(Guid Id, string NumeroCompleto, decimal BaseImponible, decimal CuotaIva, decimal RecargoTotal, decimal Total, List<LineaFacResp> Lineas);
    private sealed record ImpuestoPropuesta(string CodigoIva, string Nombre, decimal Porcentaje, decimal Base, decimal Cuota);
    private sealed record PropuestaResp(string Numero, decimal PorcentajeIrpf, List<ImpuestoPropuesta> Impuestos, decimal Base, decimal Cuota, decimal Retencion, decimal Total);
    private sealed record GastoResp(Guid Id, string Concepto, string CodigoIva, decimal BaseImponible, decimal CuotaIva, decimal RetencionIrpf, decimal Total, string? NumeroFacturaProveedor, List<DesgloseResp>? Desglose);
    private sealed record DesgloseResp(string CodigoIva, decimal Base, decimal Cuota);
    private sealed record PedidoResp(Guid Id, string Estado);
    private sealed record Modelo303Resp(decimal IvaDevengadoBase, decimal IvaDevengadoCuota, decimal IvaDeducibleBase, decimal IvaDeducibleCuota);
    private sealed record IgicResp(decimal DevengadoBase, decimal DevengadoCuota, decimal DeducibleBase, decimal DeducibleCuota, decimal Resultado);
    private sealed record TrimestralResp(Modelo303Resp Modelo303, IgicResp? Igic);
    private sealed record Modelo390Resp(decimal IvaDevengadoBase, decimal IvaDevengadoCuota);
    private sealed record AnualResp(Modelo390Resp Modelo390, IgicResp? Igic);
    private sealed record AsientoIvaResp(string Documento, decimal Base, decimal Cuota);
    private sealed record LibroResp(string Impuesto, List<AsientoIvaResp> Asientos, decimal TotalBase, decimal TotalCuota);

    private static async Task<T> CrearAsync<T>(HttpClient c, string ruta, object cuerpo)
    {
        var r = await c.PostAsJsonAsync(ruta, cuerpo);
        r.IsSuccessStatusCode.Should().BeTrue($"{ruta}: {await r.Content.ReadAsStringAsync()}");
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<string?> CodigoAsync(HttpResponseMessage r)
    {
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo;
    }

    private static Task<ArticuloResp> ArticuloAsync(HttpClient c, string nombre, string? iva = null, string? ivaCompra = null, Guid? familiaId = null, bool sinRecargo = false, decimal precio = 10m) =>
        CrearAsync<ArticuloResp>(c, "/productos", new { Nombre = nombre, Tipo = "Bien", PrecioUnitario = precio, CodigoIva = iva, CodigoIvaCompra = ivaCompra, FamiliaId = familiaId, SinRecargo = sinRecargo });

    [Fact]
    public async Task Un_articulo_nuevo_hereda_el_iva_de_la_familia_mas_cercana_que_lo_tenga()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var fruta = await CrearAsync<FamiliaResp>(c, "/familias", new { Nombre = "Fruta", CodigoIvaDefecto = "iva4", CodigoIvaCompraDefecto = "IVA10" });
        fruta.CodigoIvaDefecto.Should().Be("IVA4");
        var citricos = await CrearAsync<FamiliaResp>(c, "/familias", new { Nombre = "Cítricos", PadreId = fruta.Id });
        (citricos.CodigoIvaDefecto, citricos.Efectivos.CodigoIva, citricos.Efectivos.CodigoIvaCompra).Should().Be((null, "IVA4", "IVA10"));

        var limon = await ArticuloAsync(c, "Limón", familiaId: citricos.Id);
        (limon.CodigoIva, limon.CodigoIvaCompra, limon.PorcentajeIva).Should().Be(("IVA4", "IVA10", 4m));
        (await ArticuloAsync(c, "Caja vacía")).CodigoIva.Should().Be("IVA21");

        // Cambiar la familia no toca los artículos que ya existen, ni un guardado parcial les quita el IVA de compra.
        (await c.PutAsJsonAsync($"/familias/{fruta.Id}", new { CodigoIvaDefecto = "IVA10" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PutAsJsonAsync($"/productos/{limon.Id}", new { Nombre = "Limón primofiori", SinRecargo = true })).StatusCode.Should().Be(HttpStatusCode.OK);
        var tras = (await c.GetFromJsonAsync<ArticuloResp>($"/productos/{limon.Id}"))!;
        (tras.Nombre, tras.CodigoIva, tras.CodigoIvaCompra, tras.SinRecargo).Should().Be(("Limón primofiori", "IVA4", "IVA10", true));

        (await c.PutAsJsonAsync($"/productos/{limon.Id}", new { CodigoIvaCompra = "" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.GetFromJsonAsync<ArticuloResp>($"/productos/{limon.Id}"))!.CodigoIvaCompra.Should().BeNull();
    }

    [Theory]
    [InlineData("IVA77", null, "impuesto.desconocido")]
    [InlineData("IMPORT21", null, "impuesto.solo_compra")]
    [InlineData("IVA21", "EXPORT", "impuesto.solo_venta")]
    [InlineData("IGIC7", null, "impuesto.desconocido")]
    public async Task Un_iva_que_la_empresa_no_tiene_o_que_no_es_de_ese_uso_se_rechaza(string venta, string? compra, string codigo)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        (await CodigoAsync(await c.PostAsJsonAsync("/productos", new { Nombre = "Pera", PrecioUnitario = 1m, CodigoIva = venta, CodigoIvaCompra = compra }))).Should().Be(codigo);
        (await CodigoAsync(await c.PostAsJsonAsync("/familias", new { Nombre = "Fruta", CodigoIvaDefecto = venta, CodigoIvaCompraDefecto = compra }))).Should().Be(codigo);
    }

    [Fact]
    public async Task Un_tipo_propio_de_15_caracteres_sirve_en_articulos_facturas_y_gastos_y_desactivado_solo_lo_conservan_los_que_lo_tienen()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await c.GetAsync(new Uri("/tipos-iva", UriKind.Relative));
        const string codigo = "SUPERREDUCIDO05";
        var tipo = await CrearAsync<TipoIvaResp>(c, "/tipos-iva", new { Codigo = codigo, Nombre = "Superreducido 5%", Porcentaje = 5m, RecargoEquivalencia = 0.62m, Clase = "Ordinario" });

        (await c.GetFromJsonAsync<List<ImpuestoResp>>("/impuestos"))!.Should().ContainSingle(i => i.Codigo == codigo && i.Porcentaje == 5m);
        var pan = await ArticuloAsync(c, "Pan", codigo);
        pan.PorcentajeIva.Should().Be(5m);
        var cliente = await CrearAsync<IdResp>(c, "/clientes", new { Nombre = "Bar Central", NifFiscal = "12345678Z" });
        var factura = await CrearAsync<FacturaResp>(c, "/facturas", new { ClienteId = cliente.Id, Lineas = new[] { new { ProductoId = pan.Id, Cantidad = 1m, Descripcion = "Pan", PrecioUnitario = 100m, CodigoIva = codigo } } });
        factura.CuotaIva.Should().Be(5m);
        (await CrearAsync<GastoResp>(c, "/gastos", new { ProveedorTexto = "Panadería", Concepto = "Pan", Fecha = "2026-03-10", BaseImponible = 100m, CodigoIva = codigo })).CuotaIva.Should().Be(5m);

        (await c.PutAsJsonAsync($"/tipos-iva/{tipo.Id}", new { Activo = false })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.GetFromJsonAsync<List<ImpuestoResp>>("/impuestos"))!.Should().NotContain(i => i.Codigo == codigo);
        (await c.PutAsJsonAsync($"/productos/{pan.Id}", new { PrecioUnitario = 2m })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await CodigoAsync(await c.PostAsJsonAsync("/productos", new { Nombre = "Harina", PrecioUnitario = 1m, CodigoIva = codigo }))).Should().Be("impuesto.inactivo");
    }

    [Fact]
    public async Task Un_articulo_sin_recargo_no_lo_lleva_aunque_el_cliente_este_en_recargo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await CrearAsync<IdResp>(c, "/clientes", new { Nombre = "Droguería Minorista", NifFiscal = "12345678Z", RecargoEquivalencia = true });
        var jabon = await ArticuloAsync(c, "Jabón", "IVA21");
        var estanteria = await ArticuloAsync(c, "Estantería", "IVA21", sinRecargo: true);

        var f = await CrearAsync<FacturaResp>(c, "/facturas", new
        {
            ClienteId = cliente.Id,
            Lineas = new[]
            {
                new { ProductoId = jabon.Id, Cantidad = 1m, Descripcion = "Jabón", PrecioUnitario = 100m, CodigoIva = "IVA21" },
                new { ProductoId = estanteria.Id, Cantidad = 1m, Descripcion = "Estantería", PrecioUnitario = 200m, CodigoIva = "IVA21" },
            },
        });

        f.Lineas.Single(l => l.Descripcion == "Jabón").CuotaRecargo.Should().Be(5.2m);
        f.Lineas.Single(l => l.Descripcion == "Estantería").CuotaRecargo.Should().Be(0m);
        f.Total.Should().Be(368.2m); // 300 + 63 + 5,20
    }

    private async Task<(HttpClient Cliente, Guid PedidoId)> PedidoConDosTiposAsync(object proveedor)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedorId = (await CrearAsync<IdResp>(c, "/proveedores", proveedor)).Id;
        var tomate = await ArticuloAsync(c, "Tomate", "IVA4");
        var abono = await ArticuloAsync(c, "Abono", "IVA21", "IVA10");
        var pedido = await CrearAsync<PedidoResp>(c, "/compras/pedidos", new
        {
            ProveedorId = proveedorId,
            Lineas = new object[]
            {
                new { ProductoId = tomate.Id, Descripcion = "Tomate", Cantidad = 100m, PrecioUnitario = 1m },
                new { ProductoId = abono.Id, Descripcion = "Abono", Cantidad = 10m, PrecioUnitario = 20m },
                new { Descripcion = "Portes", Cantidad = 1m, PrecioUnitario = 50m },
            },
        });
        (await c.PostAsync(new Uri($"/compras/pedidos/{pedido.Id}/confirmar", UriKind.Relative), null)).StatusCode.Should().Be(HttpStatusCode.OK);
        return (c, pedido.Id);
    }

    [Fact]
    public async Task La_factura_de_un_pedido_se_reparte_por_el_iva_de_compra_de_cada_articulo()
    {
        var (c, pedidoId) = await PedidoConDosTiposAsync(new { Nombre = "Suministros Ebro SL", CodigoIvaDefecto = "IVA21", PorcentajeIrpfDefecto = 2m });

        var propuesta = (await c.GetFromJsonAsync<PropuestaResp>($"/compras/pedidos/{pedidoId}/propuesta-factura"))!;
        // El abono se compra al 10 % aunque se venda al 21 %; los portes, sin artículo, van al del proveedor.
        propuesta.Impuestos.Select(i => (i.CodigoIva, i.Base, i.Cuota)).Should().Equal(("IVA21", 50m, 10.5m), ("IVA10", 200m, 20m), ("IVA4", 100m, 4m));
        (propuesta.Base, propuesta.Cuota, propuesta.Retencion, propuesta.Total).Should().Be((350m, 34.5m, 7m, 377.5m));

        var facturar = await c.PostAsJsonAsync($"/compras/pedidos/{pedidoId}/facturar", new { NumeroFacturaProveedor = "E-7781", FechaFactura = "2026-03-20" });
        facturar.StatusCode.Should().Be(HttpStatusCode.OK, await facturar.Content.ReadAsStringAsync());
        (await facturar.Content.ReadFromJsonAsync<PedidoResp>())!.Estado.Should().Be("Facturado");
        var gastos = (await c.GetFromJsonAsync<List<GastoResp>>("/gastos"))!;
        var factura = gastos.Should().ContainSingle().Subject;
        (factura.NumeroFacturaProveedor, factura.BaseImponible, factura.CuotaIva, factura.Total).Should().Be(("E-7781", 350m, 34.5m, propuesta.Total));
        factura.Desglose!.Select(d => (d.CodigoIva, d.Base, d.Cuota)).Should().Equal(("IVA21", 50m, 10.5m), ("IVA10", 200m, 20m), ("IVA4", 100m, 4m));
    }

    [Fact]
    public async Task Con_un_tipo_elegido_o_un_proveedor_de_regimen_especial_todo_va_a_ese_tipo()
    {
        var (c, pedidoId) = await PedidoConDosTiposAsync(new { Nombre = "Cooperativa Agraria", NifFiscal = "B12345674", RegimenIva = "Agricultura", Calle = "Camino Real 3", CodigoPostal = "46001", Poblacion = "Valencia", Provincia = "Valencia" });

        var suya = (await c.GetFromJsonAsync<PropuestaResp>($"/compras/pedidos/{pedidoId}/propuesta-factura"))!;
        suya.Impuestos.Select(i => (i.CodigoIva, i.Base)).Should().Equal(("REAGP12", 350m));
        var elegida = (await c.GetFromJsonAsync<PropuestaResp>($"/compras/pedidos/{pedidoId}/propuesta-factura?codigoIva=REAGP105&porcentajeIrpf=1"))!;
        (elegida.Impuestos.Single().CodigoIva, elegida.Cuota, elegida.Retencion).Should().Be(("REAGP105", 36.75m, 3.5m));

        var facturar = await c.PostAsJsonAsync($"/compras/pedidos/{pedidoId}/facturar", new { CodigoIva = "REAGP105" });
        facturar.StatusCode.Should().Be(HttpStatusCode.OK, await facturar.Content.ReadAsStringAsync());
        (await c.GetFromJsonAsync<List<GastoResp>>("/gastos"))!.Should().ContainSingle(g => g.CodigoIva == "REAGP105" && g.BaseImponible == 350m);
    }

    [Fact]
    public async Task Los_tipos_del_igic_se_anaden_una_vez_y_con_ajuste_general_encabezan_la_lista()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var anadidos = await CrearAsync<List<TipoIvaResp>>(c, "/tipos-iva/canarias", new { });
        anadidos.Select(t => t.Codigo).Should().BeEquivalentTo("IGIC7", "IGIC3", "IGIC5", "IGIC1", "IGIC0", "IGIC95", "IGIC15", "IGIC20");
        (await CrearAsync<List<TipoIvaResp>>(c, "/tipos-iva/canarias", new { })).Should().BeEmpty();

        (await c.PutAsJsonAsync("/parametros/ajustes", new[] { new { Clave = "ventas.iva_defecto", Ambito = "empresa", Valor = "IGIC7" } })).IsSuccessStatusCode.Should().BeTrue();
        var impuestos = (await c.GetFromJsonAsync<List<ImpuestoResp>>("/impuestos"))!;
        impuestos.Take(2).Select(i => (i.Codigo, i.Tipo)).Should().Equal(("IGIC7", "Igic"), ("IGIC20", "Igic"));
        impuestos.Should().Contain(i => i.Codigo == "IVA21" && i.Tipo == "Iva");
        (await ArticuloAsync(c, "Plátano")).CodigoIva.Should().Be("IGIC7");
    }

    [Fact]
    public async Task El_igic_va_en_su_liquidacion_y_no_en_los_modelos_libros_ni_ficheros_de_iva()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync<List<TipoIvaResp>>(c, "/tipos-iva/canarias", new { });
        var cliente = await CrearAsync<IdResp>(c, "/clientes", new { Nombre = "Frutas Teide SL", NifFiscal = "B12345674" });
        Task<FacturaResp> Emitir(params (decimal Base, string Iva)[] lineas) => CrearAsync<FacturaResp>(c, "/facturas", new
        {
            ClienteId = cliente.Id,
            FechaEmision = "2026-02-10",
            Lineas = lineas.Select(l => new { Cantidad = 1m, Descripcion = "Género", PrecioUnitario = l.Base, CodigoIva = l.Iva }).ToArray(),
        });
        var canaria = await Emitir((1000m, "IGIC7"));
        canaria.Total.Should().Be(1070m);
        var mixta = await Emitir((100m, "IVA21"), (200m, "IGIC3"));
        await CrearAsync<GastoResp>(c, "/gastos", new { ProveedorTexto = "Envases Tenerife", Concepto = "Cajas", Fecha = "2026-02-12", BaseImponible = 300m, CodigoIva = "IGIC7", NumeroFacturaProveedor = "T-1" });
        var gestoria = await CrearAsync<IdResp>(c, "/proveedores", new { Nombre = "Gestoría Levante SL", NifFiscal = "B12345617" });
        await CrearAsync<GastoResp>(c, "/gastos", new { ProveedorId = gestoria.Id, Concepto = "Cuota", Fecha = "2026-02-12", BaseImponible = 50m, CodigoIva = "IVA21", NumeroFacturaProveedor = "G-1" });

        var trimestre = (await c.GetFromJsonAsync<TrimestralResp>("/informes/resumen-trimestral?anio=2026&trimestre=1"))!;
        trimestre.Modelo303.Should().Be(new Modelo303Resp(100m, 21m, 50m, 10.5m));
        trimestre.Igic.Should().Be(new IgicResp(1200m, 76m, 300m, 21m, 55m));
        var anual = (await c.GetFromJsonAsync<AnualResp>("/informes/declaracion-anual?anio=2026"))!;
        anual.Modelo390.Should().Be(new Modelo390Resp(100m, 21m));
        anual.Igic!.Resultado.Should().Be(55m);

        const string periodo = "tipo=Repercutido&desde=2026-01-01&hasta=2026-03-31";
        var libroIva = (await c.GetFromJsonAsync<LibroResp>($"/informes/libro-iva?{periodo}"))!;
        libroIva.Asientos.Select(a => (a.Documento, a.Base, a.Cuota)).Should().Equal((mixta.NumeroCompleto, 100m, 21m));
        var libroIgic = (await c.GetFromJsonAsync<LibroResp>($"/informes/libro-iva?impuesto=IGIC&{periodo}"))!;
        (libroIgic.Impuesto, libroIgic.Asientos.Count, libroIgic.TotalBase, libroIgic.TotalCuota).Should().Be(("IGIC", 2, 1200m, 76m));
        var soportado = (await c.GetFromJsonAsync<LibroResp>("/informes/libro-iva?impuesto=IGIC&tipo=Soportado&desde=2026-01-01&hasta=2026-03-31"))!;
        soportado.Asientos.Should().ContainSingle(a => a.Documento == "T-1" && a.Cuota == 21m);

        var csv = await c.GetStringAsync("/informes/igic/csv?anio=2026&trimestre=1");
        csv.Should().Contain("Modelo 420").And.Contain("55,00");
        (await c.GetStringAsync("/informes/igic/csv?anio=2026")).Should().Contain("Modelo 425");
        (await CodigoAsync(await c.GetAsync(new Uri("/informes/igic/csv?anio=2026&trimestre=5", UriKind.Relative)))).Should().Be("trimestre.invalido");

        var sii = await c.GetStringAsync("/informes/sii?tipo=Emitidas&ejercicio=2026&periodo=2");
        sii.Should().StartWith("<?xml version=\"1.0\" encoding=\"utf-8\"?>").And.Contain(mixta.NumeroCompleto).And.NotContain(canaria.NumeroCompleto);
        (await c.GetStringAsync("/informes/sii?tipo=Recibidas&ejercicio=2026&periodo=2")).Should().Contain("G-1").And.NotContain("T-1");

        // Registro de facturación y factura electrónica: 03 = IGIC, 01 = IVA.
        var verifactu = await c.GetStringAsync($"/facturas/{mixta.Id}/verifactu.xml");
        verifactu.Should().Contain("<sf:Impuesto>01</sf:Impuesto>").And.Contain("<sf:Impuesto>03</sf:Impuesto>").And.Contain("<sf:TipoImpositivo>3.00</sf:TipoImpositivo>");
        var facturae = await c.GetStringAsync($"/facturas/{canaria.Id}/facturae.xml");
        facturae.Should().Contain("<TaxTypeCode>03</TaxTypeCode>").And.NotContain("<TaxTypeCode>01</TaxTypeCode>");
        (await c.GetAsync(new Uri($"/facturas/{mixta.Id}/pdf", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
