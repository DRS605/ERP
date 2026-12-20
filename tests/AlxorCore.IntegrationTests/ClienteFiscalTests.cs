using System.Net;
using System.Net.Http.Json;
using AlxorCore.Terceros.Infraestructura;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Ficha de cliente, parte fiscal (T3b): régimen de IVA (general, intracomunitario, exportación, exento,
/// inversión del sujeto pasivo) que fija el IVA de las líneas sujetas de sus presupuestos, pedidos y
/// facturas; exclusión del modelo 347; y códigos DIR3 obligatorios y con formato en una Administración pública.
/// </summary>
public sealed class ClienteFiscalTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ClienteFiscalTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record ClienteResp(
        Guid Id, string Nombre, string RegimenIva, bool ExcluirModelo347, bool EsAdministracionPublica,
        string? Dir3OficinaContable, string? Dir3OrganoGestor, string? Dir3UnidadTramitadora, string? Email);

    private sealed record LineaResp(string Descripcion, string CodigoIva, decimal PorcentajeIva, decimal CuotaIva, decimal PorcentajeRecargo);

    private sealed record FacturaResp(Guid Id, decimal BaseImponible, decimal CuotaIva, decimal Total, string? MencionFiscal, List<LineaResp> Lineas);

    private sealed record LineaPedidoResp(string Descripcion, string CodigoIva);

    private sealed record CargoPedidoResp(string Concepto, string CodigoIva);

    private sealed record PedidoResp(Guid Id, List<LineaPedidoResp> Lineas, List<CargoPedidoResp> Cargos);

    private sealed record LineaPresupuestoResp(string Descripcion, string CodigoIva, decimal PorcentajeIva, decimal CuotaIva);

    private sealed record PresupuestoResp(Guid Id, decimal CuotaIva, decimal Total, List<LineaPresupuestoResp> Lineas);

    private sealed record TipoIvaResp(Guid Id, string Codigo, string Nombre, decimal Porcentaje, decimal RecargoEquivalencia, string Clase, string? MencionFactura, bool Activo);

    private sealed record ProblemaResp(string? Title, string? Codigo);

    private sealed record Linea347Resp(string Nombre, decimal ImporteAnual);

    private sealed record Modelo347Resp(List<Linea347Resp> Clientes, int DocumentosExcluidosFicha);

    private sealed record DeclaracionAnualResp(Modelo347Resp Modelo347);

    private sealed record ErrorFila(int Fila, string Mensaje);

    private sealed record ResultadoImportacion(int Total, int Correctas, int Importadas, bool Previsualizacion, IReadOnlyList<ErrorFila> Errores);

    private static async Task<Guid> CrearAsync(HttpClient c, object cuerpo)
    {
        var r = await c.PostAsJsonAsync("/clientes", cuerpo);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    private static Task<Guid> ItalianoAsync(HttpClient c) => CrearAsync(c, new
    {
        Nombre = "Vendite SRL",
        NifFiscal = "X1234567L",
        NifIva = "IT12345678901",
        Calle = "Via Roma 1",
        CodigoPostal = "20121",
        Poblacion = "Milano",
        Pais = "IT",
        RegimenIva = "Intracomunitario",
    });

    [Fact]
    public async Task La_ficha_guarda_el_regimen_y_la_exclusion_del_347_y_un_put_parcial_los_conserva()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = await CrearAsync(c, new { Nombre = "Tienda Canarias SL", NifFiscal = "B12345674", CodigoPostal = "35001", RegimenIva = "Exportacion", ExcluirModelo347 = true });

        var leido = (await c.GetFromJsonAsync<ClienteResp>($"/clientes/{id}"))!;
        leido.RegimenIva.Should().Be("Exportacion");
        leido.ExcluirModelo347.Should().BeTrue();

        (await c.PutAsJsonAsync($"/clientes/{id}", new { Email = "admin@canarias.es" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var tras = (await c.GetFromJsonAsync<ClienteResp>($"/clientes/{id}"))!;
        tras.Email.Should().Be("admin@canarias.es");
        tras.RegimenIva.Should().Be("Exportacion");
        tras.ExcluirModelo347.Should().BeTrue();

        (await c.PutAsJsonAsync($"/clientes/{id}", new { RegimenIva = "General", ExcluirModelo347 = false })).StatusCode.Should().Be(HttpStatusCode.OK);
        var general = (await c.GetFromJsonAsync<ClienteResp>($"/clientes/{id}"))!;
        general.RegimenIva.Should().Be("General");
        general.ExcluirModelo347.Should().BeFalse();
    }

    [Theory]
    [InlineData("{\"nombre\":\"X\",\"regimenIva\":\"Intracomunitario\"}", "cliente.regimen_intracomunitario")]
    [InlineData("{\"nombre\":\"X\",\"nifIva\":\"US123456789\",\"pais\":\"US\",\"regimenIva\":\"Intracomunitario\"}", "cliente.regimen_intracomunitario")]
    [InlineData("{\"nombre\":\"X\",\"codigoPostal\":\"28001\",\"regimenIva\":\"Exportacion\"}", "cliente.regimen_exportacion")]
    [InlineData("{\"nombre\":\"X\",\"esAdministracionPublica\":true,\"dir3OficinaContable\":\"L01280796\"}", "cliente.dir3_incompleto")]
    [InlineData("{\"nombre\":\"X\",\"esAdministracionPublica\":true,\"dir3OficinaContable\":\"L01280796\",\"dir3OrganoGestor\":\"LA0002982\",\"dir3UnidadTramitadora\":\"12345\"}", "cliente.dir3_invalido")]
    public async Task Rechaza_datos_fiscales_incoherentes_con_400(string json, string codigo)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await c.PostAsync("/clientes", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest, await r.Content.ReadAsStringAsync());
        (await r.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be(codigo);
    }

    [Fact]
    public async Task La_factura_a_un_cliente_intracomunitario_va_con_INTRA_y_su_mencion_aunque_las_lineas_digan_otra_cosa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ItalianoAsync(c);

        var r = await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente,
            DescuentoProntoPago = 2m,
            Lineas = new object[]
            {
                new { Cantidad = 1m, Descripcion = "Tomate", PrecioUnitario = 100m, CodigoIva = "IVA10" },
                new { Cantidad = 1m, Descripcion = "Formación", PrecioUnitario = 50m, CodigoIva = "IVA21" },
                new { Cantidad = 1m, Descripcion = "Tasa", PrecioUnitario = 10m, CodigoIva = "NOSUJETO" },
            },
            Cargos = new[] { new { Concepto = "Portes", Valor = 20m, CodigoIva = "IVA21" } },
        });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        var f = (await r.Content.ReadFromJsonAsync<FacturaResp>())!;

        f.CuotaIva.Should().Be(0m);
        f.Total.Should().Be(f.BaseImponible);
        f.Lineas.Single(l => l.Descripcion == "Tomate").CodigoIva.Should().Be("INTRA");
        f.Lineas.Single(l => l.Descripcion == "Formación").CodigoIva.Should().Be("INTRA");
        f.Lineas.Single(l => l.Descripcion == "Portes").CodigoIva.Should().Be("INTRA");
        f.Lineas.Single(l => l.Descripcion.StartsWith("Descuento por pronto pago", StringComparison.Ordinal)).CodigoIva.Should().Be("INTRA");
        f.Lineas.Single(l => l.Descripcion == "Tasa").CodigoIva.Should().Be("NOSUJETO"); // ya iba sin cuota: se queda
        f.MencionFiscal.Should().Contain("art. 25");
    }

    [Theory]
    [InlineData("Exportacion", "EXPORT", "art. 21")]
    [InlineData("Exento", "IVA0", "art. 20")]
    [InlineData("InversionSujetoPasivo", "ISP", "art. 84")]
    public async Task Cada_regimen_pone_su_tipo_de_iva_sin_cuota_ni_recargo(string regimen, string codigo, string mencion)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await CrearAsync(c, new
        {
            Nombre = "Cliente " + regimen,
            NifFiscal = Ayudas.GenerarNif(),
            Pais = regimen == "Exportacion" ? "US" : "ES",
            RegimenIva = regimen,
            RecargoEquivalencia = true,
        });

        var r = await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente,
            Lineas = new[] { new { Cantidad = 2m, Descripcion = "Caja", PrecioUnitario = 50m, CodigoIva = "IVA21" } },
        });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        var f = (await r.Content.ReadFromJsonAsync<FacturaResp>())!;

        f.Lineas.Should().ContainSingle().Which.Should().Match<LineaResp>(l => l.CodigoIva == codigo && l.CuotaIva == 0m && l.PorcentajeRecargo == 0m);
        f.Total.Should().Be(100m);
        f.MencionFiscal.Should().Contain(mencion);
    }

    [Fact]
    public async Task El_regimen_general_respeta_el_iva_de_cada_linea()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await CrearAsync(c, new { Nombre = "Nacional SL", NifFiscal = "B12345674" });

        var f = (await (await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Caja", PrecioUnitario = 100m, CodigoIva = "IVA10" } },
        })).Content.ReadFromJsonAsync<FacturaResp>())!;

        f.Lineas.Single().CodigoIva.Should().Be("IVA10");
        f.CuotaIva.Should().Be(10m);
    }

    [Fact]
    public async Task El_pedido_y_su_factura_llevan_el_iva_del_regimen()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ItalianoAsync(c);

        var r = await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = cliente,
            Lineas = new object[]
            {
                new { Descripcion = "Caja", Cantidad = 2m, PrecioUnitario = 50m, CodigoIva = "IVA21" },
                new { Descripcion = "Exenta", Cantidad = 1m, PrecioUnitario = 5m, CodigoIva = "IVA0" },
            },
            Cargos = new[] { new { Concepto = "Portes", Valor = 10m, CodigoIva = "IVA21" } },
        });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        var p = (await r.Content.ReadFromJsonAsync<PedidoResp>())!;
        p.Lineas.Single(l => l.Descripcion == "Caja").CodigoIva.Should().Be("INTRA");
        p.Lineas.Single(l => l.Descripcion == "Exenta").CodigoIva.Should().Be("IVA0");
        p.Cargos.Single().CodigoIva.Should().Be("INTRA");

        (await c.PostAsync($"/pedidos-venta/{p.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var facturada = await c.PostAsJsonAsync($"/pedidos-venta/{p.Id}/facturar", new { });
        facturada.StatusCode.Should().Be(HttpStatusCode.Created, await facturada.Content.ReadAsStringAsync());
        var f = (await facturada.Content.ReadFromJsonAsync<FacturaResp>())!;
        f.CuotaIva.Should().Be(0m);
        f.MencionFiscal.Should().Contain("art. 25");
    }

    [Fact]
    public async Task El_presupuesto_calcula_el_iva_del_regimen_y_el_catalogo_de_la_empresa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var italiano = await ItalianoAsync(c);
        var nacional = await CrearAsync(c, new { Nombre = "Nacional SL", NifFiscal = "B12345674" });

        var r = await c.PostAsJsonAsync("/presupuestos", new
        {
            ClienteId = italiano,
            Lineas = new[] { new { Descripcion = "Caja", Cantidad = 2m, PrecioUnitario = 50m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        var p = (await r.Content.ReadFromJsonAsync<PresupuestoResp>())!;
        p.Lineas.Single().CodigoIva.Should().Be("INTRA");
        p.CuotaIva.Should().Be(0m);
        p.Total.Should().Be(100m);

        // Al pasárselo a un cliente nacional, las líneas vuelven a su IVA.
        (await c.PutAsJsonAsync($"/presupuestos/{p.Id}", new
        {
            ClienteId = nacional,
            Lineas = new[] { new { Descripcion = "Caja", Cantidad = 2m, PrecioUnitario = 50m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        })).StatusCode.Should().Be(HttpStatusCode.OK);
        var nac = (await c.GetFromJsonAsync<PresupuestoResp>($"/presupuestos/{p.Id}"))!;
        nac.Lineas.Single().CodigoIva.Should().Be("IVA21");
        nac.Total.Should().Be(121m);

        // Antes solo admitía los cuatro tipos fijos: ahora usa el catálogo de la empresa.
        var noSujeto = await c.PostAsJsonAsync("/presupuestos", new
        {
            ClienteId = nacional,
            Lineas = new[] { new { Descripcion = "Tasa", Cantidad = 1m, PrecioUnitario = 10m, CodigoIva = "NOSUJETO", PorcentajeDescuento = 0m } },
        });
        noSujeto.StatusCode.Should().Be(HttpStatusCode.Created, await noSujeto.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Si_la_empresa_no_tiene_tipo_activo_para_el_regimen_no_se_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ItalianoAsync(c);
        var intra = (await c.GetFromJsonAsync<List<TipoIvaResp>>("/tipos-iva"))!.Single(t => t.Codigo == "INTRA");
        (await c.PutAsJsonAsync($"/tipos-iva/{intra.Id}", new
        {
            intra.Codigo, intra.Nombre, intra.Porcentaje, intra.RecargoEquivalencia, intra.Clase, intra.MencionFactura, Activo = false,
        })).StatusCode.Should().Be(HttpStatusCode.OK);

        var r = await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Caja", PrecioUnitario = 100m, CodigoIva = "IVA21" } },
        });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problema = (await r.Content.ReadFromJsonAsync<ProblemaResp>())!;
        problema.Codigo.Should().Be("venta.regimen_iva_sin_tipo");
        problema.Title.Should().Contain("Vendite SRL").And.Contain("Tipos de IVA");
        (await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = cliente,
            Lineas = new[] { new { Descripcion = "Caja", Cantidad = 1m, PrecioUnitario = 50m, CodigoIva = "IVA21" } },
        })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task El_347_deja_fuera_a_los_clientes_marcados_y_lo_cuenta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var dentro = await CrearAsync(c, new { Nombre = "Gran Cliente SL", NifFiscal = "A11111119", CodigoPostal = "46001" });
        var fuera = await CrearAsync(c, new { Nombre = "Excluido SL", NifFiscal = "B22222228", CodigoPostal = "46001", ExcluirModelo347 = true });
        foreach (var cliente in new[] { dentro, fuera, fuera })
        {
            (await c.PostAsJsonAsync("/facturas", new
            {
                ClienteId = cliente,
                FechaEmision = "2026-03-10",
                Lineas = new[] { new { Cantidad = 1m, Descripcion = "Venta", PrecioUnitario = 5000m, CodigoIva = "IVA21" } },
            })).StatusCode.Should().Be(HttpStatusCode.Created);
        }

        var m = (await c.GetFromJsonAsync<DeclaracionAnualResp>("/informes/declaracion-anual?anio=2026"))!.Modelo347;

        m.Clientes.Should().ContainSingle().Which.Nombre.Should().Be("Gran Cliente SL");
        m.DocumentosExcluidosFicha.Should().Be(2);
    }

    [Fact]
    public async Task Una_ficha_antigua_con_los_dir3_incompletos_se_puede_editar_si_no_se_tocan()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = await CrearAsync(c, new
        {
            Nombre = "Ayuntamiento de Prueba",
            NifFiscal = "P2800000H",
            EsAdministracionPublica = true,
            Dir3OficinaContable = "l01280796",
            Dir3OrganoGestor = "LA0002982",
            Dir3UnidadTramitadora = "GE0010034",
        });
        (await c.GetFromJsonAsync<ClienteResp>($"/clientes/{id}"))!.Dir3OficinaContable.Should().Be("L01280796");

        // Simula un dato heredado de antes de la validación: falta el órgano gestor.
        using (var ambito = _fabrica.Services.CreateScope())
        {
            var bd = ambito.ServiceProvider.GetRequiredService<TercerosDbContext>();
            await bd.Database.ExecuteSqlInterpolatedAsync($"UPDATE terceros.cliente SET dir3_organo_gestor = NULL WHERE id = {id}");
        }

        (await c.PutAsJsonAsync($"/clientes/{id}", new { Email = "registro@ayto.es" })).StatusCode.Should().Be(HttpStatusCode.OK);

        var r = await c.PutAsJsonAsync($"/clientes/{id}", new { Dir3UnidadTramitadora = "GE0010035" });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be("cliente.dir3_incompleto");

        (await c.PutAsJsonAsync($"/clientes/{id}", new { Dir3OrganoGestor = "LA0002982", Dir3UnidadTramitadora = "GE0010035" }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var corregido = (await c.GetFromJsonAsync<ClienteResp>($"/clientes/{id}"))!;
        corregido.Dir3OrganoGestor.Should().Be("LA0002982");
        corregido.Dir3UnidadTramitadora.Should().Be("GE0010035");
    }

    [Fact]
    public async Task La_importacion_lee_el_regimen_y_la_exclusion_del_347_y_rechaza_un_regimen_desconocido()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var csv = "nombre;nif iva;pais;régimen IVA;excluir 347\n"
            + "Vendite SRL;IT12345678901;IT;Intracomunitario;no\n"
            + "Export Inc;;US;exportación;sí\n"
            + "Colegio SL;;ES;Exento;\n"
            + "Raro SL;;ES;Especial;";

        var r = (await (await c.PostAsJsonAsync("/clientes/importar", new { Contenido = csv, Previsualizar = false })).Content.ReadFromJsonAsync<ResultadoImportacion>())!;

        r.Importadas.Should().Be(3, string.Join(" | ", r.Errores.Select(e => e.Mensaje)));
        r.Errores.Should().ContainSingle(e => e.Fila == 5 && e.Mensaje.Contains("régimen de IVA"));
        var lista = (await c.GetFromJsonAsync<List<ClienteResp>>("/clientes"))!;
        lista.Single(x => x.Nombre == "Vendite SRL").RegimenIva.Should().Be("Intracomunitario");
        var export = lista.Single(x => x.Nombre == "Export Inc");
        export.RegimenIva.Should().Be("Exportacion");
        export.ExcluirModelo347.Should().BeTrue();
        lista.Single(x => x.Nombre == "Colegio SL").RegimenIva.Should().Be("Exento");
    }
}
