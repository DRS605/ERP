using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Ficha de proveedor, condiciones de compra y parte fiscal (T5a): pronto pago, portes, incoterm, transportista
/// habitual, plazo de entrega, pedido mínimo y observaciones para pedidos; régimen de IVA, IVA por defecto,
/// criterio de caja y exclusión del 347. Los gastos toman de la ficha el IVA y el IRPF que no se indican, el
/// pedido de compra hereda incoterm, portes, transportista y observaciones, el 347 deja fuera a los marcados y
/// el SII de recibidas lleva la clave de régimen de cada proveedor.
/// </summary>
public sealed class ProveedorCompraFiscalTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ProveedorCompraFiscalTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record ProveedorResp(
        Guid Id, string Nombre, string? Email, decimal PorcentajeIrpfDefecto,
        decimal DescuentoProntoPago, string Portes, string? Incoterm, Guid? TransportistaHabitualId, int? PlazoEntregaDias, decimal? PedidoMinimo,
        string? ObservacionesDocumentos, string? Observaciones, string RegimenIva, string? CodigoIvaDefecto, bool CriterioCaja, bool ExcluirModelo347);

    private sealed record GastoResp(Guid Id, string CodigoIva, decimal PorcentajeIva, decimal CuotaIva, decimal PorcentajeIrpf, decimal RetencionIrpf, decimal Total);

    private sealed record PedidoResp(Guid Id, string? Incoterm, Guid? TransportistaId, string? TransportistaNombre, string Portes, string? Observaciones);

    private sealed record ProblemaResp(string? Title, string? Codigo);

    private sealed record Linea347Resp(string Nombre, decimal ImporteAnual);

    private sealed record Modelo347Resp(List<Linea347Resp> Proveedores, int DocumentosExcluidosFicha);

    private sealed record DeclaracionAnualResp(Modelo347Resp Modelo347);

    private sealed record ErrorFila(int Fila, string Mensaje);

    private sealed record ResultadoImportacion(int Total, int Correctas, int Importadas, bool Previsualizacion, IReadOnlyList<ErrorFila> Errores);

    private static async Task<Guid> CrearAsync(HttpClient c, object cuerpo)
    {
        var r = await c.PostAsJsonAsync("/proveedores", cuerpo);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    private static async Task<GastoResp> GastoAsync(HttpClient c, object cuerpo)
    {
        var r = await c.PostAsJsonAsync("/gastos", cuerpo);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<GastoResp>())!;
    }

    private static async Task<string?> CodigoAsync(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo;

    [Fact]
    public async Task La_ficha_guarda_las_condiciones_de_compra_y_fiscales_y_un_put_parcial_las_conserva()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var transportista = (await (await c.PostAsJsonAsync("/transportistas", new { Nombre = "Transportes Turia" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var id = await CrearAsync(c, new
        {
            Nombre = "Envases del Turia SL",
            NifFiscal = "B12345674",
            DescuentoProntoPago = 2.5m,
            Portes = "Debidos",
            Incoterm = "fca",
            TransportistaHabitualId = transportista,
            PlazoEntregaDias = 7,
            PedidoMinimo = 300m,
            ObservacionesDocumentos = "Entregar en muelle 2",
            Observaciones = "Negociado precio 2027",
            CodigoIvaDefecto = "iva10",
            CriterioCaja = true,
            ExcluirModelo347 = true,
        });

        var leido = (await c.GetFromJsonAsync<ProveedorResp>($"/proveedores/{id}"))!;
        leido.DescuentoProntoPago.Should().Be(2.5m);
        leido.Portes.Should().Be("Debidos");
        leido.Incoterm.Should().Be("FCA");
        leido.TransportistaHabitualId.Should().Be(transportista);
        leido.PlazoEntregaDias.Should().Be(7);
        leido.PedidoMinimo.Should().Be(300m);
        leido.ObservacionesDocumentos.Should().Be("Entregar en muelle 2");
        leido.Observaciones.Should().Be("Negociado precio 2027");
        leido.RegimenIva.Should().Be("General");
        leido.CodigoIvaDefecto.Should().Be("IVA10");
        leido.CriterioCaja.Should().BeTrue();
        leido.ExcluirModelo347.Should().BeTrue();

        (await c.PutAsJsonAsync($"/proveedores/{id}", new { Email = "pedidos@envases.es" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var tras = (await c.GetFromJsonAsync<ProveedorResp>($"/proveedores/{id}"))!;
        tras.Should().BeEquivalentTo(leido with { Email = "pedidos@envases.es" });

        // Una cadena vacía limpia; un pedido mínimo de 0 es «sin mínimo».
        (await c.PutAsJsonAsync($"/proveedores/{id}", new { Incoterm = "", CodigoIvaDefecto = "", PedidoMinimo = 0m, TransportistaHabitualId = (Guid?)null }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var limpio = (await c.GetFromJsonAsync<ProveedorResp>($"/proveedores/{id}"))!;
        limpio.Incoterm.Should().BeNull();
        limpio.CodigoIvaDefecto.Should().BeNull();
        limpio.PedidoMinimo.Should().BeNull();
        limpio.TransportistaHabitualId.Should().BeNull();
    }

    [Theory]
    [InlineData("""{ "Nombre": "X SL", "DescuentoProntoPago": 120 }""", "proveedor.pronto_pago_invalido")]
    [InlineData("""{ "Nombre": "X SL", "Incoterm": "ABC" }""", "proveedor.incoterm_invalido")]
    [InlineData("""{ "Nombre": "X SL", "PlazoEntregaDias": 400 }""", "proveedor.plazo_entrega_invalido")]
    [InlineData("""{ "Nombre": "X SL", "PedidoMinimo": -5 }""", "proveedor.pedido_minimo_invalido")]
    [InlineData("""{ "Nombre": "X SL", "RegimenIva": "Intracomunitario", "Pais": "DE" }""", "proveedor.regimen_intracomunitario")]
    [InlineData("""{ "Nombre": "X SL", "RegimenIva": "Importacion", "Pais": "ES", "CodigoPostal": "46001" }""", "proveedor.regimen_importacion")]
    [InlineData("""{ "Nombre": "X SL", "RegimenIva": "Agricultura", "Pais": "FR" }""", "proveedor.regimen_agricultura")]
    [InlineData("""{ "Nombre": "X SL", "RegimenIva": "Exento", "CriterioCaja": true }""", "proveedor.criterio_caja")]
    [InlineData("""{ "Nombre": "X SL", "CodigoIvaDefecto": "IVA77" }""", "proveedor.iva_desconocido")]
    public async Task Los_datos_incoherentes_se_rechazan_con_su_codigo(string json, string codigo)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var r = await c.PostAsync("/proveedores", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoAsync(r)).Should().Be(codigo);
    }

    [Fact]
    public async Task Un_iva_por_defecto_inexistente_se_rechaza_tambien_al_editar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = await CrearAsync(c, new { Nombre = "Material Eléctrico SL" });

        var r = await c.PutAsJsonAsync($"/proveedores/{id}", new { CodigoIvaDefecto = "IVA77" });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoAsync(r)).Should().Be("proveedor.iva_desconocido");
        (await c.GetFromJsonAsync<ProveedorResp>($"/proveedores/{id}"))!.CodigoIvaDefecto.Should().BeNull();
    }

    [Fact]
    public async Task El_gasto_sin_iva_toma_el_de_la_ficha_o_el_de_su_regimen_y_el_explicito_manda()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var reducido = await CrearAsync(c, new { Nombre = "Transportes Reducido SL", NifFiscal = "B12345674", CodigoIvaDefecto = "IVA10" });
        var aleman = await CrearAsync(c, new { Nombre = "Maschinen GmbH", NifIva = "DE123456789", Pais = "DE", RegimenIva = "Intracomunitario" });
        // Al agricultor del REAGP se le expide el recibo de compensación (T7d3a), que lleva su domicilio.
        var agricultor = await CrearAsync(c, new { Nombre = "Huerta Pérez", NifFiscal = "12345678Z", RegimenIva = "Agricultura", Calle = "Camí Fondo, 2", Poblacion = "Alboraia" });

        var g1 = await GastoAsync(c, new { Concepto = "Portes", BaseImponible = 100m, ProveedorId = reducido });
        g1.CodigoIva.Should().Be("IVA10");
        g1.CuotaIva.Should().Be(10m);

        var g2 = await GastoAsync(c, new { Concepto = "Torno", BaseImponible = 1000m, ProveedorId = aleman });
        g2.CodigoIva.Should().Be("INTRA");
        g2.CuotaIva.Should().Be(0m);

        var g3 = await GastoAsync(c, new { Concepto = "Naranjas", BaseImponible = 1000m, ProveedorId = agricultor });
        g3.CodigoIva.Should().Be("REAGP12");
        g3.CuotaIva.Should().Be(120m);

        var g4 = await GastoAsync(c, new { Concepto = "Portes urgentes", BaseImponible = 100m, ProveedorId = reducido, CodigoIva = "IVA21" });
        g4.CodigoIva.Should().Be("IVA21");
        g4.CuotaIva.Should().Be(21m);
    }

    [Fact]
    public async Task El_gasto_sin_irpf_toma_el_de_la_ficha_y_un_cero_explicito_lo_anula()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var asesor = await CrearAsync(c, new { Nombre = "Asesoría Gómez", NifFiscal = "12345678Z", PorcentajeIrpfDefecto = 15m });

        var conFicha = await GastoAsync(c, new { Concepto = "Honorarios marzo", BaseImponible = 1000m, CodigoIva = "IVA21", ProveedorId = asesor });
        conFicha.PorcentajeIrpf.Should().Be(15m);
        conFicha.RetencionIrpf.Should().Be(150m);
        conFicha.Total.Should().Be(1060m);

        var sinRetencion = await GastoAsync(c, new { Concepto = "Gastos suplidos", BaseImponible = 1000m, CodigoIva = "IVA21", ProveedorId = asesor, PorcentajeIrpf = 0m });
        sinRetencion.PorcentajeIrpf.Should().Be(0m);
        sinRetencion.Total.Should().Be(1210m);
    }

    [Fact]
    public async Task Sin_tipo_activo_de_la_clase_del_regimen_el_gasto_explica_que_falta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var aleman = await CrearAsync(c, new { Nombre = "Teile GmbH", NifIva = "DE123456789", Pais = "DE", RegimenIva = "Intracomunitario" });
        var tipos = (await c.GetFromJsonAsync<List<TipoIvaResp>>("/tipos-iva"))!;
        var intra = tipos.Single(t => t.Codigo == "INTRA");
        (await c.PutAsJsonAsync($"/tipos-iva/{intra.Id}", intra with { Activo = false })).StatusCode.Should().Be(HttpStatusCode.OK);

        var r = await c.PostAsJsonAsync("/gastos", new { Concepto = "Recambios", BaseImponible = 100m, ProveedorId = aleman });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoAsync(r)).Should().Be("gasto.regimen_iva_sin_tipo");
    }

    private sealed record TipoIvaResp(Guid Id, string Codigo, string Nombre, decimal Porcentaje, decimal RecargoEquivalencia, string Clase, string? MencionFactura, bool Activo);

    [Fact]
    public async Task El_pedido_de_compra_hereda_las_condiciones_de_la_ficha_y_lo_indicado_manda()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var transportista = (await (await c.PostAsJsonAsync("/transportistas", new { Nombre = "Logística Norte" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var otro = (await (await c.PostAsJsonAsync("/transportistas", new { Nombre = "Exprés Levante" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var prov = await CrearAsync(c, new
        {
            Nombre = "Cartonajes Norte SL",
            Portes = "Debidos",
            Incoterm = "EXW",
            TransportistaHabitualId = transportista,
            ObservacionesDocumentos = "Palets europeos, máximo 1,8 m",
        });
        var lineas = new[] { new { Descripcion = "Caja 40x30", Cantidad = 100m, PrecioUnitario = 0.8m } };

        var heredado = (await (await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorId = prov, Lineas = lineas })).Content.ReadFromJsonAsync<PedidoResp>())!;
        heredado.Incoterm.Should().Be("EXW");
        heredado.Portes.Should().Be("Debidos");
        heredado.TransportistaId.Should().Be(transportista);
        heredado.TransportistaNombre.Should().Be("Logística Norte");
        heredado.Observaciones.Should().Be("Palets europeos, máximo 1,8 m");

        var propio = (await (await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = prov,
            Lineas = lineas,
            Incoterm = "DAP",
            Portes = "Pagados",
            TransportistaId = otro,
            Observaciones = "Urgente",
        })).Content.ReadFromJsonAsync<PedidoResp>())!;
        propio.Incoterm.Should().Be("DAP");
        propio.Portes.Should().Be("Pagados");
        propio.TransportistaId.Should().Be(otro);
        propio.TransportistaNombre.Should().Be("Exprés Levante");
        propio.Observaciones.Should().Be("Urgente");
    }

    [Fact]
    public async Task El_347_deja_fuera_a_los_proveedores_marcados_y_lo_cuenta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var dentro = await CrearAsync(c, new { Nombre = "Gran Proveedor SL", NifFiscal = "A11111119", CodigoPostal = "46001" });
        var fuera = await CrearAsync(c, new { Nombre = "Excluido SL", NifFiscal = "B22222228", CodigoPostal = "46001", ExcluirModelo347 = true });
        foreach (var proveedor in new[] { dentro, fuera, fuera })
        {
            await GastoAsync(c, new { Concepto = "Compra", BaseImponible = 5000m, CodigoIva = "IVA21", ProveedorId = proveedor, Fecha = "2026-03-10" });
        }

        var m = (await c.GetFromJsonAsync<DeclaracionAnualResp>("/informes/declaracion-anual?anio=2026"))!.Modelo347;

        m.Proveedores.Should().ContainSingle().Which.Nombre.Should().Be("Gran Proveedor SL");
        m.DocumentosExcluidosFicha.Should().Be(2);
    }

    [Fact]
    public async Task El_sii_de_recibidas_lleva_la_clave_de_regimen_de_cada_proveedor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var caja = await CrearAsync(c, new { Nombre = "Taller Caja SL", NifFiscal = "B12345674", CriterioCaja = true });
        var aleman = await CrearAsync(c, new { Nombre = "Werkzeug GmbH", NifIva = "DE123456789", Pais = "DE", RegimenIva = "Intracomunitario" });
        await GastoAsync(c, new { Concepto = "Reparación", BaseImponible = 200m, CodigoIva = "IVA21", ProveedorId = caja, Fecha = "2026-03-10", NumeroFacturaProveedor = "TC-1" });
        await GastoAsync(c, new { Concepto = "Herramienta", BaseImponible = 500m, ProveedorId = aleman, Fecha = "2026-03-12", NumeroFacturaProveedor = "WZ-7" });

        var r = await c.GetAsync("/informes/sii?tipo=Recibidas&ejercicio=2026&periodo=3");

        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var xml = System.Xml.Linq.XDocument.Parse(await r.Content.ReadAsStringAsync());
        var claves = xml.Descendants().Where(e => e.Name.LocalName == "RegistroLRFacturasRecibidas")
            .ToDictionary(
                e => e.Descendants().Single(x => x.Name.LocalName == "NumSerieFacturaEmisor").Value,
                e => e.Descendants().Single(x => x.Name.LocalName == "ClaveRegimenEspecialOTrascendencia").Value);
        claves.Should().Equal(new Dictionary<string, string> { ["TC-1"] = "07", ["WZ-7"] = "09" });
    }

    [Fact]
    public async Task Una_empresa_que_aun_no_ha_abierto_tipos_de_iva_acepta_los_codigos_estandar()
    {
        // El catálogo de la empresa se siembra al listarlo; antes, sus códigos estándar ya valen.
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var id = await CrearAsync(c, new { Nombre = "Ayuntamiento de Valencia", EsAcreedor = true, CodigoIvaDefecto = "NOSUJETO" });
        var otro = await CrearAsync(c, new { Nombre = "Huerta Ruiz", NifFiscal = "11111111H", RegimenIva = "Agricultura", CodigoIvaDefecto = "REAGP105" });

        (await c.GetFromJsonAsync<ProveedorResp>($"/proveedores/{id}"))!.CodigoIvaDefecto.Should().Be("NOSUJETO");
        (await c.GetFromJsonAsync<ProveedorResp>($"/proveedores/{otro}"))!.CodigoIvaDefecto.Should().Be("REAGP105");
        var gasto = await GastoAsync(c, new { Concepto = "Tasa de basuras", Fecha = "2026-03-01", BaseImponible = 120m, ProveedorId = id });
        gasto.CodigoIva.Should().Be("NOSUJETO");
        gasto.CuotaIva.Should().Be(0m);
        var r = await c.PostAsJsonAsync("/proveedores", new { Nombre = "Raro SL", CodigoIvaDefecto = "IVA99" });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoAsync(r)).Should().Be("proveedor.iva_desconocido");
    }

    [Fact]
    public async Task La_importacion_lee_las_condiciones_y_la_parte_fiscal_y_rechaza_lo_incoherente()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var csv = "nombre;nif iva;pais;régimen IVA;iva;pronto pago;portes;incoterm;plazo entrega;pedido mínimo;criterio caja;excluir 347;observaciones\n"
            + "Maschinen GmbH;DE123456789;DE;Intracomunitario;;1,5;debidos;fca;10;500;no;sí;Pedir con 2 semanas\n"
            + "Frutas Local SL;;ES;General;10%;;;;;;sí;;\n"
            + "Huerta Ruiz;;ES;REAGP;;;;;;;;;\n"
            + "Raro SL;;ES;Especial;;;;;;;;;\n"
            + "Mal Intra SL;;ES;Intracomunitario;;;;;;;;;";

        var r = (await (await c.PostAsJsonAsync("/proveedores/importar", new { Contenido = csv, Previsualizar = false })).Content.ReadFromJsonAsync<ResultadoImportacion>())!;

        r.Importadas.Should().Be(3, string.Join(" | ", r.Errores.Select(e => e.Mensaje)));
        r.Errores.Select(e => e.Fila).Should().BeEquivalentTo([5, 6]);
        var lista = (await c.GetFromJsonAsync<List<ProveedorResp>>("/proveedores"))!;
        var aleman = lista.Single(x => x.Nombre == "Maschinen GmbH");
        aleman.RegimenIva.Should().Be("Intracomunitario");
        aleman.DescuentoProntoPago.Should().Be(1.5m);
        aleman.Portes.Should().Be("Debidos");
        aleman.Incoterm.Should().Be("FCA");
        aleman.PlazoEntregaDias.Should().Be(10);
        aleman.PedidoMinimo.Should().Be(500m);
        aleman.ExcluirModelo347.Should().BeTrue();
        aleman.Observaciones.Should().Be("Pedir con 2 semanas");
        var local = lista.Single(x => x.Nombre == "Frutas Local SL");
        local.CodigoIvaDefecto.Should().Be("IVA10");
        local.CriterioCaja.Should().BeTrue();
        lista.Single(x => x.Nombre == "Huerta Ruiz").RegimenIva.Should().Be("Agricultura");
    }
}
