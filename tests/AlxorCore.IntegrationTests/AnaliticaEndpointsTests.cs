using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de la <b>analítica por centro de coste</b>: maestro de centros, imputación
/// a gastos y facturas, e informe de resultado por centro.
/// </summary>
public sealed class AnaliticaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AnaliticaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record CentroResp(Guid Id, string Codigo, string Nombre, bool Activo);
    private sealed record IdResp(Guid Id);
    private sealed record FilaResp(Guid? CentroCosteId, string Codigo, string Nombre, decimal Ingresos, decimal Gastos, decimal Resultado);
    private sealed record ResultadoResp(decimal TotalIngresos, decimal TotalGastos, decimal TotalResultado, List<FilaResp> Filas);

    private static async Task<Guid> CrearCentroAsync(HttpClient cli, string codigo, string nombre)
    {
        var r = await cli.PostAsJsonAsync("/centros-coste", new { Codigo = codigo, Nombre = nombre });
        r.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await r.Content.ReadFromJsonAsync<CentroResp>())!.Id;
    }

    [Fact]
    public async Task Crea_lista_y_no_duplica_centros()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        await CrearCentroAsync(cli, "ADM", "Administración");
        var dup = await cli.PostAsJsonAsync("/centros-coste", new { Codigo = "adm", Nombre = "Otra" });
        dup.StatusCode.Should().Be(HttpStatusCode.BadRequest); // código único (normalizado a mayúsculas)

        var centros = await cli.GetFromJsonAsync<List<CentroResp>>("/centros-coste");
        centros.Should().ContainSingle(c => c.Codigo == "ADM");
    }

    [Fact]
    public async Task El_resultado_por_centro_cruza_ingresos_y_gastos()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var centroId = await CrearCentroAsync(cli, "OBRA1", "Obra 1");

        // Cliente + factura (ingreso base 200) imputada al centro.
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cli", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var factura = await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            CentroCosteId = centroId,
            Lineas = new[] { new { Cantidad = 2m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA21" } },
        });
        factura.StatusCode.Should().Be(HttpStatusCode.Created);

        // Gasto (base 50) imputado al centro.
        var gasto = await cli.PostAsJsonAsync("/gastos", new { Concepto = "Material", BaseImponible = 50m, CodigoIva = "IVA21", CentroCosteId = centroId });
        gasto.StatusCode.Should().Be(HttpStatusCode.Created);

        var res = await cli.GetFromJsonAsync<ResultadoResp>("/analitica/resultado-por-centro");

        var fila = res!.Filas.Single(f => f.CentroCosteId == centroId);
        fila.Ingresos.Should().Be(200m);
        fila.Gastos.Should().Be(50m);
        fila.Resultado.Should().Be(150m);
        res.TotalResultado.Should().Be(150m);
    }

    [Fact]
    public async Task Lo_no_imputado_aparece_como_sin_centro()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/gastos", new { Concepto = "Varios", BaseImponible = 30m, CodigoIva = "IVA21" });

        var res = await cli.GetFromJsonAsync<ResultadoResp>("/analitica/resultado-por-centro");

        res!.Filas.Should().Contain(f => f.CentroCosteId == null && f.Gastos == 30m);
    }

    [Fact]
    public async Task Los_centros_estan_aislados_por_empresa()
    {
        var (empresaA, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearCentroAsync(empresaA, "SECRETO", "Secreto A");

        var (empresaB, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var centrosB = await empresaB.GetFromJsonAsync<List<CentroResp>>("/centros-coste");

        centrosB.Should().NotContain(c => c.Codigo == "SECRETO");
    }

    private sealed record ObjetivoResp(Guid Id, int Ejercicio, int Mes, Guid? ComercialId, decimal Importe);
    private sealed record FilaCumpl(int Mes, decimal Objetivo, decimal Real, decimal Desviacion, decimal? Cumplimiento);
    private sealed record CumplResp(int Ejercicio, decimal TotalObjetivo, decimal TotalReal, decimal Desviacion, decimal? Cumplimiento, List<FilaCumpl> Meses);

    [Fact]
    public async Task Objetivo_vs_real_calcula_el_cumplimiento()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        // Objetivo global de 1000 € en marzo de 2026.
        var obj = await (await cli.PutAsJsonAsync("/analitica/objetivos", new { Ejercicio = 2026, Mes = 3, ComercialId = (Guid?)null, Importe = 1000m }))
            .Content.ReadFromJsonAsync<ObjetivoResp>();
        obj!.Importe.Should().Be(1000m);

        // Venta real de 800 € (base) en marzo.
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cli", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = clienteId,
            FechaEmision = "2026-03-10",
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 800m, CodigoIva = "IVA21" } },
        });

        var c = await cli.GetFromJsonAsync<CumplResp>("/analitica/cumplimiento-ventas?ejercicio=2026");
        var marzo = c!.Meses.Single(m => m.Mes == 3);
        marzo.Objetivo.Should().Be(1000m);
        marzo.Real.Should().Be(800m);
        marzo.Desviacion.Should().Be(-200m);
        marzo.Cumplimiento.Should().Be(80m); // 800/1000
        c.TotalObjetivo.Should().Be(1000m);
        c.TotalReal.Should().Be(800m);
    }

    [Fact]
    public async Task Importe_cero_elimina_el_objetivo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PutAsJsonAsync("/analitica/objetivos", new { Ejercicio = 2026, Mes = 5, ComercialId = (Guid?)null, Importe = 500m });
        (await cli.GetFromJsonAsync<List<ObjetivoResp>>("/analitica/objetivos?ejercicio=2026"))!.Should().ContainSingle();

        await cli.PutAsJsonAsync("/analitica/objetivos", new { Ejercicio = 2026, Mes = 5, ComercialId = (Guid?)null, Importe = 0m });
        (await cli.GetFromJsonAsync<List<ObjetivoResp>>("/analitica/objetivos?ejercicio=2026"))!.Should().BeEmpty();
    }

    private sealed record PresupuestoResp(Guid Id, Guid CentroCosteId, int Ejercicio, int Mes, decimal Importe);
    private sealed record FilaPresupResp(Guid? CentroCosteId, string Codigo, decimal Presupuesto, decimal Real, decimal Desviacion, decimal? DesviacionPct);
    private sealed record PresupVsRealResp(int Ejercicio, decimal TotalPresupuesto, decimal TotalReal, decimal TotalDesviacion, List<FilaPresupResp> Filas);

    [Fact]
    public async Task Presupuesto_vs_real_calcula_la_desviacion_por_centro()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var anio = DateTime.UtcNow.Year;
        var centro = await CrearCentroAsync(cli, "MKT", "Marketing");

        // Presupuesto anual 300 (ene 100 + feb 200).
        (await cli.PutAsJsonAsync("/analitica/presupuestos-centro", new { CentroCosteId = centro, Ejercicio = anio, Mes = 1, Importe = 100m }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        (await cli.PutAsJsonAsync("/analitica/presupuestos-centro", new { CentroCosteId = centro, Ejercicio = anio, Mes = 2, Importe = 200m }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        // Gasto real 500 imputado al centro (año en curso).
        (await cli.PostAsJsonAsync("/gastos", new { Concepto = "Campaña", BaseImponible = 500m, CodigoIva = "IVA21", CentroCosteId = centro }))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        var r = await cli.GetFromJsonAsync<PresupVsRealResp>($"/analitica/presupuesto-vs-real?ejercicio={anio}");
        var fila = r!.Filas.Single(f => f.CentroCosteId == centro);
        fila.Presupuesto.Should().Be(300m);
        fila.Real.Should().Be(500m);
        fila.Desviacion.Should().Be(200m);          // 500 − 300 (por encima del presupuesto)
        fila.DesviacionPct.Should().Be(66.7m);      // 200 / 300
        r.TotalDesviacion.Should().Be(200m);
    }

    [Fact]
    public async Task Fijar_un_presupuesto_a_cero_lo_borra()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var anio = DateTime.UtcNow.Year;
        var centro = await CrearCentroAsync(cli, "OBR", "Obras");

        await cli.PutAsJsonAsync("/analitica/presupuestos-centro", new { CentroCosteId = centro, Ejercicio = anio, Mes = 3, Importe = 150m });
        (await cli.GetFromJsonAsync<List<PresupuestoResp>>($"/analitica/presupuestos-centro?ejercicio={anio}"))!.Should().ContainSingle();

        await cli.PutAsJsonAsync("/analitica/presupuestos-centro", new { CentroCosteId = centro, Ejercicio = anio, Mes = 3, Importe = 0m });
        (await cli.GetFromJsonAsync<List<PresupuestoResp>>($"/analitica/presupuestos-centro?ejercicio={anio}"))!.Should().BeEmpty();
    }
}
