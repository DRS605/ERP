using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// B0-6. El gasto guarda la factura del proveedor (nº y NIF del emisor) y la clave de retención. Con eso
/// el SII de recibidas declara la factura real (antes inventaba «G{año}-{n}» y dejaba el NIF vacío), el
/// libro de IVA soportado la identifica y las retenciones van al modelo que toca (111/190 o 115).
/// </summary>
public sealed class FacturaProveedorEnGastoTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FacturaProveedorEnGastoTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record GastoResp(Guid Id, string Concepto, string Fecha, decimal BaseImponible, decimal PorcentajeIrpf, string Estado,
        string? NumeroFacturaProveedor, string? ProveedorNif, string? ClaveRetencion, string? ProveedorTexto);
    private sealed record ProveedorResp(Guid Id, string Nombre, string? ClaveRetencion, decimal PorcentajeIrpfDefecto);
    private sealed record ProblemaResp(string Title, string? Codigo);
    private sealed record ClaveResp(string Codigo, string Clave, string Subclave, int Modelo, string Nombre);
    private sealed record AsientoIvaResp(string Documento, string Tercero, string? Nif, decimal Base, decimal Cuota);
    private sealed record LibroResp(List<AsientoIvaResp> Asientos);
    private sealed record PerceptorResp(string Clave, string Subclave, string Nombre, string? Nif, decimal Retenciones);
    private sealed record Modelo111Resp(int NumeroPerceptores, decimal Retenciones);
    private sealed record Modelo115Resp(int NumeroPerceptores, decimal BaseRetenciones, decimal Retenciones, List<PerceptorResp> Perceptores);
    private sealed record Modelo190Resp(List<PerceptorResp> Perceptores, decimal TotalRetenciones);
    private sealed record PendienteResp(Guid Id, string OrigenTipo, Guid OrigenId, string Referencia);
    private sealed record LineaPedidoResp(Guid Id, decimal Cantidad);
    private sealed record PedidoResp(Guid Id, string Estado, List<LineaPedidoResp> Lineas);

    private static async Task<Guid> ProveedorAsync(HttpClient c, string nombre, string nif, decimal irpf = 0m, string? clave = null)
    {
        var resp = await c.PostAsJsonAsync("/proveedores", new { Nombre = nombre, NifFiscal = nif, PorcentajeIrpfDefecto = irpf, ClaveRetencion = clave });
        resp.StatusCode.Should().Be(HttpStatusCode.Created, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    private static async Task<GastoResp> GastoAsync(HttpClient c, object cuerpo)
    {
        var resp = await c.PostAsJsonAsync("/gastos", cuerpo);
        resp.StatusCode.Should().Be(HttpStatusCode.Created, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<GastoResp>())!;
    }

    private static async Task<string> SiiRecibidasAsync(HttpClient c, int mes = 3)
    {
        var r = await c.GetAsync($"/informes/sii?tipo=Recibidas&ejercicio=2026&periodo={mes}");
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        return await r.Content.ReadAsStringAsync();
    }

    [Fact]
    public async Task El_sii_de_recibidas_declara_el_numero_y_el_nif_reales_de_la_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prov = await ProveedorAsync(c, "Suministros Turia SL", "B12345674");
        await GastoAsync(c, new { Concepto = "Material", BaseImponible = 200m, CodigoIva = "IVA21", Fecha = "2026-03-10", ProveedorId = prov, NumeroFacturaProveedor = "FV-2026/0457" });

        var xml = await SiiRecibidasAsync(c);

        xml.Should().Contain("<siiLR:NumSerieFacturaEmisor>FV-2026/0457</siiLR:NumSerieFacturaEmisor>");
        xml.Should().Contain("<siiLR:NIF>B12345674</siiLR:NIF>");
        xml.Should().Contain("<siiLR:NombreRazon>Suministros Turia SL</siiLR:NombreRazon>");
        xml.Should().Contain("<siiLR:ImporteTotal>242.00</siiLR:ImporteTotal>");
        xml.Should().NotContain("G2026-");
    }

    [Fact]
    public async Task Una_factura_con_dos_tipos_de_iva_es_un_registro()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await GastoAsync(c, new
        {
            Concepto = "Material", Fecha = "2026-03-14", FechaFactura = "2026-03-12", ProveedorTexto = "Ferretería Sol", ProveedorNif = "b-12345674", NumeroFacturaProveedor = "A-15",
            Lineas = new[] { new { Descripcion = "Herramienta", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IVA21" }, new { Descripcion = "Alimentos", Cantidad = 5m, PrecioUnitario = 10m, CodigoIva = "IVA10" } },
        });

        var xml = await SiiRecibidasAsync(c);

        CuentaApariciones(xml, "<siiLR:RegistroLRFacturasRecibidas>").Should().Be(1);
        CuentaApariciones(xml, "<siiLR:DetalleIVA>").Should().Be(2);
        xml.Should().Contain("<siiLR:ImporteTotal>176.00</siiLR:ImporteTotal>");
        xml.Should().Contain("<siiLR:FechaExpedicionFacturaEmisor>12-03-2026</siiLR:FechaExpedicionFacturaEmisor>").And.Contain("<siiLR:FechaRegContable>14-03-2026</siiLR:FechaRegContable>");
        xml.Should().Contain("<siiLR:CuotaDeducible>26.00</siiLR:CuotaDeducible>");
    }

    [Fact]
    public async Task Sin_numero_o_sin_nif_el_sii_responde_400_y_dice_que_gastos_completar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await GastoAsync(c, new { Concepto = "Luz marzo", BaseImponible = 80m, CodigoIva = "IVA21", Fecha = "2026-03-05", ProveedorTexto = "Eléctrica SA" });

        var r = await c.GetAsync("/informes/sii?tipo=Recibidas&ejercicio=2026&periodo=3");

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problema = (await r.Content.ReadFromJsonAsync<ProblemaResp>())!;
        problema.Codigo.Should().Be("sii.recibidas_incompletas");
        problema.Title.Should().Contain("05/03/2026 Eléctrica SA · Luz marzo (sin nº ni NIF)");
    }

    [Fact]
    public async Task El_nif_de_la_ficha_manda_y_el_gasto_lo_guarda_normalizado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prov = await ProveedorAsync(c, "Suministros Turia SL", "B12345674");

        var conFicha = await GastoAsync(c, new { Concepto = "Material", BaseImponible = 10m, CodigoIva = "IVA21", Fecha = "2026-03-10", ProveedorId = prov, ProveedorNif = "X0000000T" });
        var libre = await GastoAsync(c, new { Concepto = "Taxi", BaseImponible = 10m, CodigoIva = "IVA10", Fecha = "2026-03-10", ProveedorTexto = "Taxi Pepe", ProveedorNif = " 12345678-z " });

        conFicha.ProveedorNif.Should().Be("B12345674");
        libre.ProveedorNif.Should().Be("12345678Z");
    }

    [Fact]
    public async Task El_libro_de_iva_soportado_muestra_el_numero_y_el_nif_de_la_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await GastoAsync(c, new { Concepto = "Material", BaseImponible = 100m, CodigoIva = "IVA21", Fecha = "2026-03-10", ProveedorTexto = "Ferretería Sol", ProveedorNif = "B12345674", NumeroFacturaProveedor = "A-15" });
        await GastoAsync(c, new { Concepto = "Ticket parking", BaseImponible = 5m, CodigoIva = "IVA21", Fecha = "2026-03-11", ProveedorTexto = "Parking" });

        var libro = (await c.GetFromJsonAsync<LibroResp>("/informes/libro-iva?tipo=Soportado&desde=2026-01-01&hasta=2026-12-31"))!;

        libro.Asientos.Should().Contain(a => a.Documento == "A-15" && a.Nif == "B12345674" && a.Tercero == "Ferretería Sol");
        libro.Asientos.Should().Contain(a => a.Documento == "Ticket parking" && a.Nif == null);
    }

    [Fact]
    public async Task Editar_un_gasto_sin_enviar_el_numero_lo_conserva()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var g = await GastoAsync(c, new { Concepto = "Material", BaseImponible = 100m, CodigoIva = "IVA21", Fecha = "2026-03-10", ProveedorTexto = "Ferretería Sol", ProveedorNif = "B12345674", NumeroFacturaProveedor = "A-15" });

        var put = await c.PutAsJsonAsync($"/gastos/{g.Id}", new { Concepto = "Material de oficina" });
        put.StatusCode.Should().Be(HttpStatusCode.OK, await put.Content.ReadAsStringAsync());
        var editado = (await put.Content.ReadFromJsonAsync<GastoResp>())!;

        editado.Concepto.Should().Be("Material de oficina");
        editado.NumeroFacturaProveedor.Should().Be("A-15");
        editado.ProveedorNif.Should().Be("B12345674");
        editado.ProveedorTexto.Should().Be("Ferretería Sol");
        editado.Fecha.Should().Be("2026-03-10");

        var corregido = (await (await c.PutAsJsonAsync($"/gastos/{g.Id}", new { NumeroFacturaProveedor = "A-15B" })).Content.ReadFromJsonAsync<GastoResp>())!;
        corregido.NumeroFacturaProveedor.Should().Be("A-15B");
        corregido.Concepto.Should().Be("Material de oficina");
    }

    [Fact]
    public async Task Un_numero_de_factura_demasiado_largo_da_400()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await c.PostAsJsonAsync("/gastos", new { Concepto = "Material", BaseImponible = 10m, CodigoIva = "IVA21", ProveedorTexto = "X", NumeroFacturaProveedor = new string('9', 61) });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be("gasto.numero_factura_largo");
    }

    [Fact]
    public async Task La_recepcion_de_facturas_lleva_el_numero_al_gasto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var pdf = Convert.ToBase64String("%PDF-1.4\n%%EOF"u8);
        var recibida = (await (await c.PostAsJsonAsync("/recepcion/facturas", new { NombreArchivo = "f.pdf", ContenidoBase64 = pdf, TipoContenido = "application/pdf" })).Content.ReadFromJsonAsync<IdResp>())!;
        (await c.PostAsJsonAsync($"/recepcion/facturas/{recibida.Id}/validar", new { BaseImponible = 300m, FechaFactura = "2026-03-01", ProveedorTexto = "Suministros Ebro SL", NumeroFactura = "P-2026-88", CodigoIva = "IVA21", PorcentajeIrpf = 0m }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PostAsync($"/recepcion/facturas/{recibida.Id}/contabilizar", null)).StatusCode.Should().Be(HttpStatusCode.OK);

        var gasto = (await c.GetFromJsonAsync<List<GastoResp>>("/gastos"))!.Single();

        gasto.NumeroFacturaProveedor.Should().Be("P-2026-88");
        gasto.Concepto.Should().Be("Factura de Suministros Ebro SL");
    }

    [Fact]
    public async Task Facturar_un_pedido_de_compra_guarda_el_numero_y_la_fecha_de_la_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prov = await ProveedorAsync(c, "Suministros Ebro SL", "B12345674");
        var pedido = (await (await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = prov,
            Lineas = new[] { new { Descripcion = "Tornillos", Cantidad = 10m, PrecioUnitario = 2m } },
        })).Content.ReadFromJsonAsync<PedidoResp>())!;
        (await c.PostAsync($"/compras/pedidos/{pedido.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", new { Lineas = pedido.Lineas.Select(l => new { LineaPedidoId = l.Id, l.Cantidad }).ToArray() }))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        var facturar = await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { CodigoIva = "IVA21", PorcentajeIrpf = 0m, NumeroFacturaProveedor = "E-7781", FechaFactura = "2026-03-20" });
        facturar.StatusCode.Should().Be(HttpStatusCode.OK, await facturar.Content.ReadAsStringAsync());

        var gasto = (await c.GetFromJsonAsync<List<GastoResp>>("/gastos"))!.Single();
        gasto.NumeroFacturaProveedor.Should().Be("E-7781");
        gasto.Fecha.Should().Be("2026-03-20");
        gasto.ProveedorNif.Should().Be("B12345674");
        (await SiiRecibidasAsync(c)).Should().Contain("<siiLR:NumSerieFacturaEmisor>E-7781</siiLR:NumSerieFacturaEmisor>");
    }

    [Fact]
    public async Task La_importacion_de_una_factura_de_proveedor_guarda_el_numero_y_el_nif()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var csv = Convert.ToBase64String(Encoding.UTF8.GetBytes("ean;descripcion;cantidad;coste;iva\n8491000000018;Leche;10;1;4\n8491000000025;Galletas;10;1;10\n"));

        var r = await c.PostAsJsonAsync("/importar/factura-proveedor", new
        {
            ContenidoBase64 = csv, Previsualizar = false, ProveedorTexto = "Distribuidora SL", Fecha = "2026-03-15",
            NumeroFactura = "D-900", ProveedorNif = "B12345674", PreciosConIva = false,
        });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());

        var gastos = (await c.GetFromJsonAsync<List<GastoResp>>("/gastos"))!;
        gastos.Should().ContainSingle().Which.Should().Match<GastoResp>(g => g.NumeroFacturaProveedor == "D-900" && g.ProveedorNif == "B12345674" && g.BaseImponible == 20m);
        var xml = await SiiRecibidasAsync(c);
        CuentaApariciones(xml, "<siiLR:RegistroLRFacturasRecibidas>").Should().Be(1);
        CuentaApariciones(xml, "<siiLR:DetalleIVA>").Should().Be(2);

        // La misma factura otra vez se rechaza y el almacén queda como estaba.
        var otraVez = await c.PostAsJsonAsync("/importar/factura-proveedor", new { ContenidoBase64 = csv, Previsualizar = false, ProveedorTexto = "Distribuidora SL", Fecha = "2026-03-15", NumeroFactura = "D-900", ProveedorNif = "B12345674", PreciosConIva = false });
        otraVez.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await otraVez.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be("gasto.factura_duplicada");
        (await c.GetFromJsonAsync<System.Text.Json.JsonElement>("/inventario/movimientos")).GetRawText().Split("\"cantidad\":10").Length.Should().Be(3, "solo las dos entradas de la primera vez");

        // Con el NIF de un proveedor dado de alta, la factura es suya.
        var proveedor = await ProveedorAsync(c, "Distribuidora del Sur SL", "B12345674", 0m, null);
        (await c.PostAsJsonAsync("/importar/factura-proveedor", new { ContenidoBase64 = csv, Previsualizar = false, Fecha = "2026-03-15", NumeroFactura = "D-901", ProveedorNif = "ES-B12345674", PreciosConIva = false })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.GetFromJsonAsync<System.Text.Json.JsonElement>("/gastos")).EnumerateArray().Single(g => g.GetProperty("numeroFacturaProveedor").GetString() == "D-901").GetProperty("proveedorId").GetGuid().Should().Be(proveedor);
    }

    [Fact]
    public async Task La_clave_de_retencion_se_guarda_en_la_ficha_y_una_invalida_da_400()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prov = await ProveedorAsync(c, "Inmuebles Centro SL", "B12345674", 19m, "arr");

        var ficha = (await c.GetFromJsonAsync<ProveedorResp>($"/proveedores/{prov}"))!;
        ficha.ClaveRetencion.Should().Be("ARR");

        // PUT parcial: cambiar el IRPF no borra la clave.
        (await c.PutAsJsonAsync($"/proveedores/{prov}", new { PorcentajeIrpfDefecto = 15m })).EnsureSuccessStatusCode();
        (await c.GetFromJsonAsync<ProveedorResp>($"/proveedores/{prov}"))!.ClaveRetencion.Should().Be("ARR");

        var mal = await c.PutAsJsonAsync($"/proveedores/{prov}", new { ClaveRetencion = "Z99" });
        mal.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await mal.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be("retencion.clave_invalida");

        var alta = await c.PostAsJsonAsync("/proveedores", new { Nombre = "Otro", ClaveRetencion = "X1" });
        alta.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task El_catalogo_de_claves_de_retencion_esta_disponible()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var claves = (await c.GetFromJsonAsync<List<ClaveResp>>("/impuestos/claves-retencion"))!;

        claves.Select(k => k.Codigo).Should().Contain(["G01", "H01", "ARR"]);
        claves.Single(k => k.Codigo == "H01").Should().Match<ClaveResp>(k => k.Clave == "H" && k.Subclave == "01" && k.Modelo == 111);
        claves.Single(k => k.Codigo == "ARR").Modelo.Should().Be(115);
    }

    [Fact]
    public async Task El_alquiler_va_al_115_y_el_agricultor_al_190_con_su_subclave()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var arrendador = await ProveedorAsync(c, "Inmuebles Centro SL", "B12345674", 19m, "ARR");
        var agricultor = await ProveedorAsync(c, "Agrícola Pérez", Ayudas.GenerarNif(), 2m, "H01");

        // El gasto del arrendador hereda la clave de la ficha; el del agricultor la trae explícita.
        var alquiler = await GastoAsync(c, new { Concepto = "Alquiler marzo", BaseImponible = 1000m, CodigoIva = "IVA21", PorcentajeIrpf = 19m, Fecha = "2026-03-01", ProveedorId = arrendador, NumeroFacturaProveedor = "ALQ-3" });
        await GastoAsync(c, new { Concepto = "Fruta", BaseImponible = 2000m, CodigoIva = "IVA10", PorcentajeIrpf = 2m, Fecha = "2026-03-02", ProveedorId = agricultor, NumeroFacturaProveedor = "1", ClaveRetencion = "H01" });
        alquiler.ClaveRetencion.Should().Be("ARR");

        var m115 = (await c.GetFromJsonAsync<Modelo115Resp>("/informes/modelo-115?anio=2026&trimestre=1"))!;
        var m111 = (await c.GetFromJsonAsync<Modelo111Resp>("/informes/modelo-111?anio=2026&trimestre=1"))!;
        var m190 = (await c.GetFromJsonAsync<Modelo190Resp>("/informes/modelo-190?anio=2026"))!;

        m115.Retenciones.Should().Be(190m);
        m115.Perceptores.Should().ContainSingle(p => p.Nombre == "Inmuebles Centro SL");
        m111.Retenciones.Should().Be(40m);
        m111.NumeroPerceptores.Should().Be(1);
        m190.Perceptores.Should().ContainSingle().Which.Should().Match<PerceptorResp>(p => p.Clave == "H" && p.Subclave == "01");

        var fichero = await c.GetAsync("/informes/modelo-190/fichero?anio=2026");
        fichero.StatusCode.Should().Be(HttpStatusCode.OK);
        var registro = Encoding.Latin1.GetString(await fichero.Content.ReadAsByteArrayAsync()).Split("\r\n")[1];
        registro.Substring(77, 3).Should().Be("H01");

        (await c.GetAsync("/informes/modelo-115/csv?anio=2026&trimestre=1")).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Un_gasto_con_un_concepto_largo_llega_a_la_cola_de_contabilizacion()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var concepto = "Reparación " + new string('x', 150);

        var g = await GastoAsync(c, new { Concepto = concepto, BaseImponible = 100m, CodigoIva = "IVA21", Fecha = "2026-03-10", ProveedorTexto = "Taller", NumeroFacturaProveedor = "T-1" });

        var pendientes = (await c.GetFromJsonAsync<List<PendienteResp>>("/contabilidad/pendientes"))!;
        var pendiente = pendientes.Should().ContainSingle(p => p.OrigenId == g.Id).Which;
        pendiente.Referencia.Should().StartWith("Fra. T-1 · Reparación").And.HaveLength(80);
    }

    private static int CuentaApariciones(string texto, string patron)
    {
        var n = 0;
        for (var i = texto.IndexOf(patron, StringComparison.Ordinal); i >= 0; i = texto.IndexOf(patron, i + patron.Length, StringComparison.Ordinal))
        {
            n++;
        }

        return n;
    }
}
