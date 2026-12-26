using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Npgsql;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>La factura de compra con líneas de principio a fin: impuestos, autoliquidación, suplidos, moneda, registro, duplicados, cierre de periodo y declaraciones.</summary>
public sealed class FacturaCompraLineasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FacturaCompraLineasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string Title, string? Codigo);
    private sealed record LineaDto(Guid Id, Guid? ProductoId, string Descripcion, string CodigoIva, decimal PorcentajeIva, decimal PorcentajeRecargo, string Operacion, decimal PorcentajeDeducible, decimal Base, decimal NoDeducible, bool Suplido, string? Cuenta, bool Servicio = false);
    private sealed record DesgloseDto(string CodigoIva, decimal PorcentajeIva, string Operacion, decimal Base, decimal Cuota, decimal CuotaDeducible, bool Servicio = false);
    private sealed record VencimientoDto(int Numero, DateOnly Fecha, decimal Importe, decimal? ImporteDivisa);
    private sealed record FacturaDto(Guid Id, string? NumeroCompleto, DateOnly Fecha, DateOnly? FechaFactura, decimal BaseImponible, decimal CuotaIva, decimal CuotaAutoliquidada, decimal CuotaRecargo, decimal NoDeducible,
        decimal Suplidos, decimal Total, string Divisa, decimal Cambio, decimal? TotalDivisa, string Estado, string? RegistradoPor, List<LineaDto> Lineas, List<DesgloseDto> Desglose, List<VencimientoDto> Vencimientos);
    private sealed record ApunteDto(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoDto(Guid Id, List<ApunteDto> Apuntes);
    private sealed record M303Dto(decimal IntracomunitariaBase, decimal IntracomunitariaCuota, decimal IntracomunitariaDeducibleCuota, decimal InversionCuota, decimal IvaDeducibleBase, decimal IvaDeducibleCuota, decimal TotalDevengado, decimal Resultado);
    private sealed record TrimestreDto(M303Dto Modelo303);
    private sealed record Operador349Dto(string Clave, decimal BaseImponible);
    private sealed record Rectificacion349Dto(string Clave, decimal BaseRectificada, decimal BaseAnterior);
    private sealed record M349Dto(List<Operador349Dto> Operadores, List<Rectificacion349Dto>? Rectificaciones);
    private sealed record AsientoIvaDto(string? Registro, DateOnly Fecha, DateOnly? FechaExpedicion, string Documento, decimal Base, decimal Cuota, decimal CuotaDeducible, string? Operacion);
    private sealed record LibroDto(List<AsientoIvaDto> Asientos, decimal TotalDeducible);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static async Task<string> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, await r.Content.ReadAsStringAsync());
        var p = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
        p.Codigo.Should().Be(codigo);
        return p.Title;
    }

    private static async Task<FacturaDto> RegistrarAsync(HttpClient c, object datos) => await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/gastos", datos));

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre, string iva = "IVA21") => CrearAsync(c, "/productos", new { Nombre = nombre, Tipo = "Bien", ControlarStock = false, PrecioCompra = 1m, PrecioVenta = 2m, CodigoIva = iva });

    private static async Task ContabilizarAsync(HttpClient c)
    {
        await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" });
        await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true });
    }

    private static async Task<List<ApunteDto>> UltimoAsientoAsync(HttpClient c, int anio) => (await c.GetFromJsonAsync<List<AsientoDto>>($"/contabilidad/diario?ejercicio={anio}"))![^1].Apuntes;

    [Fact]
    public async Task Con_varios_impuestos_se_registra_se_contabiliza_y_se_declara_una_sola_vez()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ContabilizarAsync(c);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Suministros Ebro SL", NifFiscal = "B12345674" });
        var harina = await ArticuloAsync(c, "Harina", "IVA4");

        var f = await RegistrarAsync(c, new
        {
            Concepto = "Compra de febrero", ProveedorId = proveedor, NumeroFacturaProveedor = "E-10", Fecha = "2026-02-12", FechaFactura = "2026-02-10", FechaOperacion = "2026-02-09", NotasInternas = "Pactado con Marta",
            Lineas = new object[]
            {
                new { ProductoId = harina, Cantidad = 100m, PrecioUnitario = 0.5m },
                new { Descripcion = "Gasoil", Cantidad = 50m, PrecioUnitario = 1.6m, Descuento = 50m, CodigoIva = "IVA21", PorcentajeDeducible = 50m, Cuenta = "628" },
                new { Descripcion = "Tasa municipal", Cantidad = 1m, PrecioUnitario = 12m, Suplido = true },
            },
        });

        (f.NumeroCompleto, f.FechaFactura, f.RegistradoPor).Should().Be(("FC2026/00001", new DateOnly(2026, 2, 10), "Ana"));
        f.Lineas.Select(l => (l.Descripcion, l.CodigoIva, l.Base, l.NoDeducible, l.Suplido)).Should().Equal(("Harina", "IVA4", 50m, 0m, false), ("Gasoil", "IVA21", 40m, 4.2m, false), ("Tasa municipal", "NOSUJETO", 12m, 0m, true));
        (f.BaseImponible, f.CuotaIva, f.NoDeducible, f.Suplidos, f.Total).Should().Be((90m, 10.4m, 4.2m, 12m, 112.4m));

        var asiento = await UltimoAsientoAsync(c, 2026);
        asiento.Single(a => a.CuentaCodigo == "628").Debe.Should().Be(44.2m);
        asiento.Single(a => a.CuentaCodigo == "472").Debe.Should().Be(6.2m);
        asiento.Single(a => a.CuentaCodigo == "555").Debe.Should().Be(12m);
        asiento.Sum(a => a.Debe).Should().Be(asiento.Sum(a => a.Haber)).And.Be(112.4m);

        var libro = (await c.GetFromJsonAsync<LibroDto>("/informes/libro-iva?tipo=Soportado&desde=2026-01-01&hasta=2026-03-31"))!;
        libro.Asientos.Select(a => (a.Registro, a.Documento, a.Base, a.Cuota, a.CuotaDeducible)).Should().Equal(("FC2026/00001", "E-10", 40m, 8.4m, 4.2m), ("FC2026/00001", "E-10", 50m, 2m, 2m));
        libro.Asientos.Should().OnlyContain(a => a.FechaExpedicion == new DateOnly(2026, 2, 10));
        var m = (await c.GetFromJsonAsync<TrimestreDto>("/informes/resumen-trimestral?anio=2026&trimestre=1"))!.Modelo303;
        (m.IvaDeducibleBase, m.IvaDeducibleCuota, m.Resultado).Should().Be((70m, 6.2m, -6.2m));

        // Un artículo que está en una factura de compra no se elimina.
        (await c.DeleteAsync($"/productos/{harina}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task La_empresa_autoliquida_lo_intracomunitario_y_la_inversion_del_sujeto_pasivo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ContabilizarAsync(c);
        var frances = await CrearAsync(c, "/proveedores", new { Nombre = "Emballages SARL", Pais = "FR", NifIva = "FR40303265045", RegimenIva = "Intracomunitario" });
        var caja = await ArticuloAsync(c, "Caja", "IVA10");

        var f = await RegistrarAsync(c, new
        {
            Concepto = "Cajas", ProveedorId = frances, NumeroFacturaProveedor = "FR-1", Fecha = "2026-02-12",
            Lineas = new object[] { new { ProductoId = caja, Cantidad = 100m, PrecioUnitario = 2m }, new { Descripcion = "Portes", Cantidad = 1m, PrecioUnitario = 50m } },
        });

        f.Desglose.Select(d => (d.CodigoIva, d.PorcentajeIva, d.Operacion, d.Base, d.Cuota)).Should().Equal(("INTRA", 21m, "Intracomunitaria", 50m, 10.5m), ("INTRA", 10m, "Intracomunitaria", 200m, 20m));
        (f.CuotaIva, f.CuotaAutoliquidada, f.Total).Should().Be((0m, 30.5m, 250m), "el proveedor no cobra IVA");
        var asiento = await UltimoAsientoAsync(c, 2026);
        (asiento.Single(a => a.CuentaCodigo == "472").Debe, asiento.Single(a => a.CuentaCodigo == "477").Haber).Should().Be((30.5m, 30.5m));

        await RegistrarAsync(c, new { Concepto = "Obra", ProveedorTexto = "Reformas SL", ProveedorNif = "B98765431", NumeroFacturaProveedor = "R-1", Fecha = "2026-02-20", Lineas = new[] { new { Descripcion = "Obra", Cantidad = 1m, PrecioUnitario = 1000m, CodigoIva = "ISP", PorcentajeAutoliquidado = 10m } } });
        var m = (await c.GetFromJsonAsync<TrimestreDto>("/informes/resumen-trimestral?anio=2026&trimestre=1"))!.Modelo303;
        (m.IntracomunitariaBase, m.IntracomunitariaCuota, m.IntracomunitariaDeducibleCuota, m.InversionCuota, m.IvaDeducibleCuota, m.TotalDevengado, m.Resultado).Should().Be((250m, 30.5m, 30.5m, 100m, 100m, 130.5m, 0m));

        var sii = await (await c.GetAsync("/informes/sii?tipo=Recibidas&ejercicio=2026&periodo=2")).Content.ReadAsStringAsync();
        sii.Should().Contain("<siiLR:InversionSujetoPasivo>").And.Contain("<siiLR:ClaveRegimenEspecialOTrascendencia>09</siiLR:ClaveRegimenEspecialOTrascendencia>");
    }

    [Fact]
    public async Task El_349_separa_la_mercancia_de_los_servicios_del_proveedor_de_la_Union()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var frances = await CrearAsync(c, "/proveedores", new { Nombre = "Emballages SARL", Pais = "FR", NifIva = "FR40303265045", RegimenIva = "Intracomunitario" });
        var caja = await ArticuloAsync(c, "Caja");
        var montaje = await CrearAsync(c, "/productos", new { Nombre = "Montaje", Tipo = "Servicio", ControlarStock = false, PrecioCompra = 80m, PrecioVenta = 100m, CodigoIva = "IVA21" });
        async Task<List<(string, decimal)>> ClavesAsync(int trimestre) => (await c.GetFromJsonAsync<M349Dto>($"/informes/modelo-349?anio=2026&trimestre={trimestre}"))!.Operadores.Select(o => (o.Clave, o.BaseImponible)).Order().ToList();

        // Los portes que cobra con su mercancía son parte de ella aunque vayan a una cuenta de servicios.
        var mixta = await RegistrarAsync(c, new
        {
            Concepto = "Cajas", ProveedorId = frances, NumeroFacturaProveedor = "FR-1", Fecha = "2026-02-12",
            Lineas = new object[]
            {
                new { ProductoId = caja, Cantidad = 100m, PrecioUnitario = 2m }, new { ProductoId = montaje, Cantidad = 1m, PrecioUnitario = 80m }, new { Descripcion = "Portes", Cantidad = 1m, PrecioUnitario = 50m, Cuenta = "624" },
            },
        });
        mixta.Lineas.Select(l => l.Servicio).Should().Equal(false, true, false);
        mixta.Desglose.Select(d => (d.Base, d.Servicio)).Should().BeEquivalentTo([(250m, false), (80m, true)]);
        // En una factura sin mercancía lo dice la cuenta, y siempre se puede indicar.
        var consultoria = await RegistrarAsync(c, new
        {
            Concepto = "Consultoría", ProveedorId = frances, NumeroFacturaProveedor = "FR-2", Fecha = "2026-02-20",
            Lineas = new object[] { new { Descripcion = "Consultoría", Cantidad = 1m, PrecioUnitario = 300m, Cuenta = "623" }, new { Descripcion = "Licencias", Cantidad = 1m, PrecioUnitario = 40m, Servicio = true } },
        });
        consultoria.Lineas.Select(l => l.Servicio).Should().Equal(true, true);
        (await ClavesAsync(1)).Should().Equal(("A", 250m), ("I", 420m));

        // Solo se separan en el 349: en el libro cada factura es una fila.
        var libro = (await c.GetFromJsonAsync<LibroDto>("/informes/libro-iva?tipo=Soportado&desde=2026-01-01&hasta=2026-03-31"))!;
        libro.Asientos.Select(a => (a.Documento, a.Base, a.Cuota, a.CuotaDeducible)).Should().Equal(("FR-1", 330m, 69.3m, 69.3m), ("FR-2", 340m, 71.4m, 71.4m));

        // Al corregirla se queda como estaba, salvo que se diga otra cosa.
        async Task<FacturaDto> CorregirAsync(bool? portes) => await LeerAsync<FacturaDto>(await c.PutAsJsonAsync($"/compras/facturas/{mixta.Id}", new
        {
            Concepto = "Cajas", ProveedorId = frances, NumeroFacturaProveedor = "FR-1", Fecha = "2026-02-12",
            Lineas = mixta.Lineas.Select((l, i) => new { l.Id, l.ProductoId, l.Descripcion, Cantidad = i == 0 ? 100m : 1m, PrecioUnitario = i switch { 0 => 2m, 1 => 80m, _ => 50m }, Cuenta = i == 2 ? "624" : null, Servicio = i == 2 ? portes : null }),
        }));
        (await CorregirAsync(null)).Lineas.Select(l => l.Servicio).Should().Equal(false, true, false);
        (await CorregirAsync(true)).Lineas.Select(l => l.Servicio).Should().Equal(false, true, true);
        (await ClavesAsync(1)).Should().Equal(("A", 200m), ("I", 470m));

        // La rectificativa va con la clave de la línea que corrige.
        await RegistrarAsync(c, new
        {
            Concepto = "Abono del montaje", ProveedorId = frances, NumeroFacturaProveedor = "FR-A1", Fecha = "2026-05-04", Rectifica = new { Metodo = "Diferencias", Causa = "DiferenciaPrecio", Facturas = new[] { new { FacturaId = mixta.Id } } },
            Lineas = new[] { new { RectificaLineaId = mixta.Lineas[1].Id, Cantidad = 1m, PrecioUnitario = -30m } },
        });
        var segundo = (await c.GetFromJsonAsync<M349Dto>("/informes/modelo-349?anio=2026&trimestre=2"))!;
        segundo.Operadores.Should().BeEmpty();
        segundo.Rectificaciones!.Select(r => (r.Clave, r.BaseRectificada, r.BaseAnterior)).Should().Equal(("I", 440m, 470m));
    }

    [Fact]
    public async Task En_otra_moneda_con_sus_vencimientos_y_la_cuota_que_trae_la_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Pumps Inc", Pais = "US", Divisa = "USD", RegimenIva = "Importacion" });
        await ProblemaAsync(await c.PostAsJsonAsync("/gastos", new { Concepto = "Bombas", ProveedorId = proveedor, Fecha = "2026-02-12", Lineas = new[] { new { Descripcion = "Bomba", Cantidad = 1m, PrecioUnitario = 100m } } }),
            HttpStatusCode.BadRequest, "divisa.sin_tasa");

        var datos = new
        {
            Concepto = "Bombas", ProveedorId = proveedor, NumeroFacturaProveedor = "US-1", Fecha = "2026-02-12", Cambio = 1.25m, TotalFactura = 300m,
            Lineas = new[] { new { Descripcion = "Bomba", Cantidad = 2m, PrecioUnitario = 150m } }, Vencimientos = new[] { new { Fecha = "2026-03-12", Importe = 100m }, new { Fecha = "2026-04-12", Importe = 200m } },
        };
        await ProblemaAsync(await c.PostAsJsonAsync("/gastos", datos with { TotalFactura = 310m }), HttpStatusCode.BadRequest, "gasto.total_no_cuadra");
        var f = await RegistrarAsync(c, datos);
        (f.Divisa, f.Cambio, f.TotalDivisa, f.Total).Should().Be(("USD", 1.25m, 300m, 240m));
        f.Vencimientos.Select(v => (v.Importe, v.ImporteDivisa)).Should().Equal((80m, 100m), (160m, 200m));

        var ajustada = await RegistrarAsync(c, new
        {
            Concepto = "Papel", ProveedorTexto = "Papelería", Fecha = "2026-02-13", Lineas = new[] { new { Descripcion = "Papel", Cantidad = 3m, PrecioUnitario = 3.33m, CodigoIva = "IVA21" } },
            Cuotas = new[] { new { CodigoIva = "IVA21", Cuota = 2.11m } },
        });
        (ajustada.CuotaIva, ajustada.Total).Should().Be((2.11m, 12.1m));
    }

    [Fact]
    public async Task La_misma_factura_no_se_registra_dos_veces_y_la_numeracion_no_pierde_registros()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Suministros SL", NifFiscal = "B12345674" });
        object Datos(string? numero, string fecha = "2026-02-12") => new { Concepto = "Material", BaseImponible = 100m, CodigoIva = "IVA21", ProveedorId = proveedor, NumeroFacturaProveedor = numero, Fecha = fecha };

        var primera = await RegistrarAsync(c, Datos("A 100"));
        (await ProblemaAsync(await c.PostAsJsonAsync("/gastos", Datos("a100")), HttpStatusCode.Conflict, "gasto.factura_duplicada")).Should().Contain("FC2026/00001");
        await ProblemaAsync(await c.PostAsJsonAsync("/gastos", new { Concepto = "Material", BaseImponible = 1m, ProveedorTexto = "Suministros", ProveedorNif = "ES-B12345674", NumeroFacturaProveedor = "A 100", Fecha = "2026-02-13" }),
            HttpStatusCode.Conflict, "gasto.factura_duplicada");
        (await RegistrarAsync(c, Datos(null))).NumeroCompleto.Should().Be("FC2026/00002");
        var ultima = await RegistrarAsync(c, Datos("A 100", "2027-01-04"));
        ultima.NumeroCompleto.Should().Be("FC2027/00001", "otro ejercicio lleva su numeración, y el proveedor puede repetir la suya");

        // Anulada, su número deja de estar ocupado, pero su registro se conserva si hay posteriores.
        (await c.PostAsync($"/gastos/{primera.Id}/anular", null)).EnsureSuccessStatusCode();
        await ProblemaAsync(await c.DeleteAsync($"/gastos/{primera.Id}"), HttpStatusCode.Conflict, "gasto.numero_intermedio");
        (await RegistrarAsync(c, Datos("A 100"))).NumeroCompleto.Should().Be("FC2026/00003");
        (await c.PostAsync($"/gastos/{ultima.Id}/anular", null)).EnsureSuccessStatusCode();
        (await c.DeleteAsync($"/gastos/{ultima.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Con_el_periodo_cerrado_no_se_registra_ni_se_anula()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var f = await RegistrarAsync(c, new { Concepto = "Alquiler", BaseImponible = 100m, ProveedorTexto = "Locales SL", Fecha = "2026-01-15" });
        (await c.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "FacturaCompra", Fecha = "2026-01-31" } })).IsSuccessStatusCode.Should().BeTrue();

        await ProblemaAsync(await c.PostAsJsonAsync("/gastos", new { Concepto = "Alquiler", BaseImponible = 100m, Fecha = "2026-01-20" }), HttpStatusCode.BadRequest, "gasto.periodo_bloqueado");
        await ProblemaAsync(await c.PostAsync($"/gastos/{f.Id}/anular", null), HttpStatusCode.Conflict, "gasto.periodo_bloqueado");
        await ProblemaAsync(await c.PutAsJsonAsync($"/gastos/{f.Id}", new { Concepto = "Alquiler", Fecha = "2026-02-15" }), HttpStatusCode.Conflict, "gasto.periodo_bloqueado");
        (await c.PutAsJsonAsync($"/gastos/{f.Id}", new { Concepto = "Alquiler de enero", Fecha = "2026-01-15" })).StatusCode.Should().Be(HttpStatusCode.OK, "completar sus datos sigue siendo posible");
        (await RegistrarAsync(c, new { Concepto = "Alquiler", BaseImponible = 100m, Fecha = "2026-02-01" })).NumeroCompleto.Should().Be("FC2026/00002");
    }

    [Fact]
    public async Task En_equivalencia_nada_se_deduce_y_el_recargo_es_mas_coste()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ContabilizarAsync(c);
        await using (var conexion = new NpgsqlConnection(FabricaApiPruebas.Conexion))
        {
            await conexion.OpenAsync();
            await using var orden = new NpgsqlCommand("SELECT set_config('app.lectura_global', 'on', false); UPDATE organizacion.empresa SET regimen_iva = 'RecargoEquivalencia' WHERE id = @id", conexion);
            orden.Parameters.AddWithValue("id", empresa);
            (await orden.ExecuteNonQueryAsync()).Should().Be(1);
        }

        var pan = await ArticuloAsync(c, "Pan", "IVA4");
        var f = await RegistrarAsync(c, new { Concepto = "Pan", ProveedorTexto = "Horno SL", Fecha = "2026-02-12", Lineas = new[] { new { ProductoId = pan, Cantidad = 100m, PrecioUnitario = 1m } } });

        f.Lineas.Single().PorcentajeRecargo.Should().Be(0.5m);
        (f.CuotaIva, f.CuotaRecargo, f.NoDeducible, f.Total).Should().Be((4m, 0.5m, 4.5m, 104.5m));
        var asiento = await UltimoAsientoAsync(c, 2026);
        asiento.Should().NotContain(a => a.CuentaCodigo == "472");
        asiento.Where(a => a.Debe > 0m).Sum(a => a.Debe).Should().Be(104.5m);
        (await c.GetFromJsonAsync<TrimestreDto>("/informes/resumen-trimestral?anio=2026&trimestre=1"))!.Modelo303.IvaDeducibleCuota.Should().Be(0m);
    }
}
