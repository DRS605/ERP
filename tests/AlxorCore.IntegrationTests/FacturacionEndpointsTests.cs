using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Pruebas de integración del módulo Facturación (flujo estrella y numeración correlativa).</summary>
public sealed class FacturacionEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FacturacionEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ClienteResp(Guid Id);
    private sealed record LineaResp(string Descripcion, decimal Base, decimal CuotaIva, decimal PrecioUnitario, string? UnidadPrecio, decimal? PrecioEnUnidadPrecio, decimal FactorPrecio);
    private sealed record FacturaResp(Guid Id, string NumeroCompleto, decimal BaseImponible, decimal CuotaIva, decimal RetencionIrpf, decimal Total, string Estado, List<LineaResp> Lineas, string? MencionFiscal);
    private sealed record FacturaResumen(Guid Id, string NumeroCompleto, decimal Total);

    private static async Task<Guid> CrearClienteAsync(HttpClient cliente, decimal irpf = 0m)
    {
        var crear = await cliente.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Facturación SL", NifFiscal = "B12345674", PorcentajeIrpfDefecto = irpf });
        var dto = await crear.Content.ReadFromJsonAsync<ClienteResp>();
        return dto!.Id;
    }

    [Fact]
    public async Task Emitir_factura_calcula_totales_y_asigna_numero()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cliente);

        var comando = new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Cantidad = 2m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA21" } },
        };

        var emitir = await cliente.PostAsJsonAsync("/facturas", comando);
        emitir.StatusCode.Should().Be(HttpStatusCode.Created);
        var factura = await emitir.Content.ReadFromJsonAsync<FacturaResp>();

        factura!.BaseImponible.Should().Be(200m);
        factura.CuotaIva.Should().Be(42m);
        factura.Total.Should().Be(242m);
        factura.NumeroCompleto.Should().EndWith("/000001");
        factura.Lineas.Should().ContainSingle();
    }

    [Fact]
    public async Task Emitir_factura_con_precio_por_unidad_pactada()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cliente);

        // 3 palés a 1,10 €/kg con 300 kg por palé → precio unitario 330 €/palé; base 990.
        var comando = new
        {
            ClienteId = clienteId,
            Lineas = new[]
            {
                new { Cantidad = 3m, Descripcion = "Tomate rama", CodigoIva = "IVA10", UnidadPrecio = "kg", PrecioEnUnidadPrecio = 1.10m, FactorPrecio = 300m },
            },
        };

        var factura = await (await cliente.PostAsJsonAsync("/facturas", comando)).Content.ReadFromJsonAsync<FacturaResp>();
        factura!.BaseImponible.Should().Be(990m);
        var l = factura.Lineas.Single();
        l.PrecioUnitario.Should().Be(330m);
        l.UnidadPrecio.Should().Be("kg");
        l.PrecioEnUnidadPrecio.Should().Be(1.10m);
        l.FactorPrecio.Should().Be(300m);
    }

    [Fact]
    public async Task Emitir_factura_con_cargos_porte_y_comision_y_un_abono()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cliente);

        // Línea 100 € + porte fijo 10 € + comisión 3% sobre el neto (100 → 3 €) = base 113.
        var comando = new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Mercancía", PrecioUnitario = 100m, CodigoIva = "IVA21" } },
            Cargos = new[]
            {
                new { Concepto = "Portes", Valor = 10m, CodigoIva = "IVA21", Porcentaje = false, EsAbono = false },
                new { Concepto = "Comisión", Valor = 3m, CodigoIva = "IVA21", Porcentaje = true, EsAbono = false },
            },
        };

        var factura = await (await cliente.PostAsJsonAsync("/facturas", comando)).Content.ReadFromJsonAsync<FacturaResp>();
        factura!.BaseImponible.Should().Be(113m);
        factura.CuotaIva.Should().Be(23.73m);     // 113 × 21%
        factura.Total.Should().Be(136.73m);
        factura.Lineas.Should().HaveCount(3);      // producto + 2 cargos

        // Un abono (descuento global) del 10% sobre 100 resta 10 → base 90.
        var conAbono = new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Mercancía", PrecioUnitario = 100m, CodigoIva = "IVA21" } },
            Cargos = new[] { new { Concepto = "Dto. comercial", Valor = 10m, CodigoIva = "IVA21", Porcentaje = true, EsAbono = true } },
        };
        var fa2 = await (await cliente.PostAsJsonAsync("/facturas", conAbono)).Content.ReadFromJsonAsync<FacturaResp>();
        fa2!.BaseImponible.Should().Be(90m);
    }

    [Fact]
    public async Task La_numeracion_es_correlativa_dentro_de_la_empresa()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cliente);
        var comando = new { ClienteId = clienteId, Lineas = new[] { new { Cantidad = 1m, Descripcion = "X", PrecioUnitario = 10m, CodigoIva = "IVA21" } } };

        var primera = await (await cliente.PostAsJsonAsync("/facturas", comando)).Content.ReadFromJsonAsync<FacturaResp>();
        var segunda = await (await cliente.PostAsJsonAsync("/facturas", comando)).Content.ReadFromJsonAsync<FacturaResp>();

        primera!.NumeroCompleto.Should().EndWith("/000001");
        segunda!.NumeroCompleto.Should().EndWith("/000002");
    }

    [Fact]
    public async Task Emitir_con_irpf_del_cliente_aplica_retencion()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cliente, irpf: 15m);
        var comando = new { ClienteId = clienteId, Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 1000m, CodigoIva = "IVA21" } } };

        var factura = await (await cliente.PostAsJsonAsync("/facturas", comando)).Content.ReadFromJsonAsync<FacturaResp>();

        factura!.RetencionIrpf.Should().Be(150m);
        factura.Total.Should().Be(1060m);
    }

    private sealed record FacturaAnulResp(Guid Id, string Estado, string? MotivoAnulacion);

    [Fact]
    public async Task Anular_factura_no_la_borra_la_marca_anulada_con_motivo()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cliente);
        var comando = new { ClienteId = clienteId, Lineas = new[] { new { Cantidad = 1m, Descripcion = "X", PrecioUnitario = 100m, CodigoIva = "IVA21" } } };
        var f = await (await cliente.PostAsJsonAsync("/facturas", comando)).Content.ReadFromJsonAsync<FacturaResp>();

        var anular = await cliente.PostAsJsonAsync($"/facturas/{f!.Id}/anular", new { Motivo = "Emitida por error" });
        anular.StatusCode.Should().Be(System.Net.HttpStatusCode.OK);

        // La factura sigue existiendo (no se borra), ahora Anulada con su motivo.
        var obtenida = await cliente.GetFromJsonAsync<FacturaAnulResp>($"/facturas/{f.Id}");
        obtenida!.Estado.Should().Be("Anulada");
        obtenida.MotivoAnulacion.Should().Be("Emitida por error");

        // No se puede anular dos veces.
        (await cliente.PostAsJsonAsync($"/facturas/{f.Id}/anular", new { Motivo = "otra vez" })).StatusCode.Should().Be(System.Net.HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Listar_y_obtener_factura()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cliente);
        var comando = new { ClienteId = clienteId, Lineas = new[] { new { Cantidad = 1m, Descripcion = "X", PrecioUnitario = 10m, CodigoIva = "IVA21" } } };
        var emitida = await (await cliente.PostAsJsonAsync("/facturas", comando)).Content.ReadFromJsonAsync<FacturaResp>();

        var lista = await cliente.GetFromJsonAsync<List<FacturaResumen>>("/facturas");
        lista.Should().ContainSingle(f => f.Id == emitida!.Id);

        var obtenida = await cliente.GetFromJsonAsync<FacturaResp>($"/facturas/{emitida!.Id}");
        obtenida!.Lineas.Should().ContainSingle();
    }

    [Fact]
    public async Task Emitir_con_cliente_inexistente_devuelve_404()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var comando = new { ClienteId = Guid.NewGuid(), Lineas = new[] { new { Cantidad = 1m, Descripcion = "X", PrecioUnitario = 10m, CodigoIva = "IVA21" } } };

        var emitir = await cliente.PostAsJsonAsync("/facturas", comando);
        emitir.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Las_facturas_estan_aisladas_por_empresa()
    {
        var (empresaA, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteA = await CrearClienteAsync(empresaA);
        await empresaA.PostAsJsonAsync("/facturas", new { ClienteId = clienteA, Lineas = new[] { new { Cantidad = 1m, Descripcion = "X", PrecioUnitario = 10m, CodigoIva = "IVA21" } } });

        var (empresaB, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var listaB = await empresaB.GetFromJsonAsync<List<FacturaResumen>>("/facturas");

        listaB.Should().BeEmpty();
    }

    [Fact]
    public async Task Emitir_factura_con_varias_lineas_suma_los_importes()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cliente);

        var comando = new
        {
            ClienteId = clienteId,
            Lineas = new[]
            {
                new { Cantidad = 2m, Descripcion = "Servicio A", PrecioUnitario = 100m, CodigoIva = "IVA21" },
                new { Cantidad = 1m, Descripcion = "Producto B", PrecioUnitario = 50m, CodigoIva = "IVA10" },
            },
        };

        var factura = await (await cliente.PostAsJsonAsync("/facturas", comando)).Content.ReadFromJsonAsync<FacturaResp>();

        factura!.Lineas.Should().HaveCount(2);
        factura.BaseImponible.Should().Be(250m);          // 200 + 50
        factura.CuotaIva.Should().Be(47m);                // 42 (21% de 200) + 5 (10% de 50)
        factura.Total.Should().Be(297m);                  // 250 + 47
    }

    [Fact]
    public async Task Emitir_con_inversion_del_sujeto_pasivo_no_repercute_iva_y_estampa_la_mencion()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cliente);

        // Sembramos el catálogo de tipos de IVA de la empresa (incluye ISP con su mención legal).
        await cliente.GetAsync(new Uri("/tipos-iva", UriKind.Relative));

        var comando = new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Ejecución de obra", PrecioUnitario = 1000m, CodigoIva = "ISP" } },
        };

        var emitir = await cliente.PostAsJsonAsync("/facturas", comando);
        emitir.StatusCode.Should().Be(HttpStatusCode.Created);
        var factura = await emitir.Content.ReadFromJsonAsync<FacturaResp>();

        // Clase sin repercusión: base íntegra, cuota 0, total = base.
        factura!.BaseImponible.Should().Be(1000m);
        factura.CuotaIva.Should().Be(0m);
        factura.Total.Should().Be(1000m);
        factura.Lineas.Single().CuotaIva.Should().Be(0m);

        // La mención legal obligatoria queda estampada en la factura.
        factura.MencionFiscal.Should().Contain("Inversión del sujeto pasivo");
    }

    [Fact]
    public async Task Emitir_con_operacion_exenta_no_repercute_iva()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cliente);
        await cliente.GetAsync(new Uri("/tipos-iva", UriKind.Relative)); // siembra IVA0 (Exento)

        var comando = new
        {
            ClienteId = clienteId,
            Lineas = new[] { new { Cantidad = 2m, Descripcion = "Formación exenta", PrecioUnitario = 300m, CodigoIva = "IVA0" } },
        };

        var factura = await (await cliente.PostAsJsonAsync("/facturas", comando)).Content.ReadFromJsonAsync<FacturaResp>();

        factura!.BaseImponible.Should().Be(600m);
        factura.CuotaIva.Should().Be(0m);
        factura.Total.Should().Be(600m);
    }

    private sealed record FacturaRecargoResp(decimal BaseImponible, decimal CuotaIva, bool RecargoEquivalencia, decimal RecargoTotal, decimal Total);

    [Fact]
    public async Task Emitir_factura_con_recargo_de_equivalencia()
    {
        var (cliente, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cliente);

        var comando = new
        {
            ClienteId = clienteId,
            RecargoEquivalencia = true,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Género", PrecioUnitario = 1000m, CodigoIva = "IVA21" } },
        };

        var factura = await (await cliente.PostAsJsonAsync("/facturas", comando)).Content.ReadFromJsonAsync<FacturaRecargoResp>();

        factura!.BaseImponible.Should().Be(1000m);
        factura.CuotaIva.Should().Be(210m);
        factura.RecargoEquivalencia.Should().BeTrue();
        factura.RecargoTotal.Should().Be(52m);   // 5,2 % de 1000
        factura.Total.Should().Be(1262m);         // 1000 + 210 + 52
    }
}
