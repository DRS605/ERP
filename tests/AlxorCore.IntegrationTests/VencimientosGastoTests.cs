using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Vencimientos de los gastos: salen de la forma de pago (la indicada, la de las condiciones del proveedor en la
/// empresa o su habitual) y de sus días de pago del mes; se recalculan al cambiar fecha, proveedor o forma, y
/// alimentan la cartera de pago y la previsión de tesorería.
/// </summary>
public sealed class VencimientosGastoTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public VencimientosGastoTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record VencimientoDto(int Numero, DateOnly Fecha, decimal Importe);
    private sealed record GastoDto(Guid Id, DateOnly Fecha, decimal Total, string Estado, Guid? FormaPagoId, DateOnly? FechaVencimiento, List<VencimientoDto> Vencimientos);
    private sealed record LineaCarteraPago(Guid GastoId, string ProveedorNombre, int Numero, int TotalPlazos, DateOnly Fecha, decimal Importe, decimal Pendiente, int DiasVencido, string Tramo);
    private sealed record CarteraPagosDto(decimal TotalPendiente, decimal TotalVencido, List<LineaCarteraPago> Vencimientos);
    private sealed record TramoDto(string Etiqueta, bool Vencido, decimal Entradas, decimal Salidas);
    private sealed record ProyeccionDto(List<TramoDto> Tramos);

    private static readonly DateOnly Fecha = new(2026, 1, 10);

    private static async Task<Guid> CrearAsync(HttpClient cli, string ruta, object cuerpo)
    {
        var r = await cli.PostAsJsonAsync(ruta, cuerpo);
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private static Task<Guid> FormaAsync(HttpClient cli, string nombre, bool genera, int dias, int plazos = 1, int entre = 0, int? diaFijo = null, bool pagoAutomatico = false) =>
        CrearAsync(cli, "/formas-pago", new
        {
            Nombre = nombre, GeneraVencimiento = genera, DiasVencimiento = dias, RegistrarPagoAutomatico = pagoAutomatico,
            NumeroPlazos = plazos, DiasEntrePlazos = entre, DiaPagoFijo = diaFijo,
        });

    private static Task<Guid> ProveedorAsync(HttpClient cli, string nombre, Guid? forma = null) =>
        CrearAsync(cli, "/proveedores", new { Nombre = nombre, FormaPagoDefectoId = forma });

    private static async Task<GastoDto> GastoAsync(HttpClient cli, Guid? proveedorId, DateOnly fecha, decimal importe = 100m, Guid? forma = null)
    {
        var r = await cli.PostAsJsonAsync("/gastos", new { Concepto = "Compra", BaseImponible = importe, CodigoIva = "IVA0", ProveedorId = proveedorId, ProveedorTexto = proveedorId is null ? "Suelto" : null, Fecha = fecha, FormaPagoId = forma });
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<GastoDto>())!;
    }

    private static IEnumerable<DateOnly> Fechas(GastoDto g) => g.Vencimientos.OrderBy(v => v.Numero).Select(v => v.Fecha);

    [Fact]
    public async Task La_forma_habitual_del_proveedor_da_un_vencimiento_por_plazo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var forma = await FormaAsync(cli, "30/60", true, 30, 2, 30);
        var prov = await ProveedorAsync(cli, "Plazos SL", forma);

        var g = await GastoAsync(cli, prov, Fecha);

        g.FormaPagoId.Should().Be(forma);
        Fechas(g).Should().Equal(new DateOnly(2026, 2, 9), new DateOnly(2026, 3, 11));
        g.Vencimientos.Select(v => v.Importe).Should().Equal(50m, 50m);
        g.FechaVencimiento.Should().Be(new DateOnly(2026, 3, 11));

        // Y se guardan: la consulta los devuelve igual.
        var leido = await cli.GetFromJsonAsync<GastoDto>($"/gastos/{g.Id}");
        Fechas(leido!).Should().Equal(Fechas(g));
    }

    [Fact]
    public async Task Las_condiciones_del_proveedor_en_la_empresa_mandan_sobre_su_ficha()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var habitual = await FormaAsync(cli, "Contado", false, 0);
        var aplazada = await FormaAsync(cli, "60 días día 1", true, 60, diaFijo: 1);
        var prov = await ProveedorAsync(cli, "Condiciones SL", habitual);
        (await cli.PutAsJsonAsync($"/proveedores/{prov}/condiciones", new { FormaPagoId = aplazada, DiasPago = new[] { 25, 10 } })).EnsureSuccessStatusCode();

        var g = await GastoAsync(cli, prov, Fecha);

        // 10/01 + 60 = 11/03 → días de pago 10 y 25 del proveedor (no el día 1 de la forma) → 25/03.
        g.FormaPagoId.Should().Be(aplazada);
        Fechas(g).Should().Equal(new DateOnly(2026, 3, 25));
    }

    [Fact]
    public async Task Sin_forma_de_pago_vence_a_los_dias_de_las_condiciones()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prov = await ProveedorAsync(cli, "Solo dias SL");
        (await cli.PutAsJsonAsync($"/proveedores/{prov}/condiciones", new { DiasVencimiento = 45 })).EnsureSuccessStatusCode();

        var g = await GastoAsync(cli, prov, Fecha);

        g.FormaPagoId.Should().BeNull();
        g.FechaVencimiento.Should().Be(new DateOnly(2026, 2, 24));
    }

    [Fact]
    public async Task Sin_proveedor_ni_forma_vence_al_contado_y_la_forma_indicada_manda()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var forma = await FormaAsync(cli, "Recibo 30", true, 30);

        var suelto = await GastoAsync(cli, null, Fecha);
        suelto.Vencimientos.Should().ContainSingle().Which.Should().Be(new VencimientoDto(1, Fecha, 100m));

        var conForma = await GastoAsync(cli, null, Fecha, forma: forma);
        conForma.FechaVencimiento.Should().Be(new DateOnly(2026, 2, 9));
    }

    [Fact]
    public async Task Una_forma_que_no_existe_se_rechaza()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await cli.PostAsJsonAsync("/gastos", new { Concepto = "Compra", BaseImponible = 10m, CodigoIva = "IVA0", ProveedorTexto = "X", FormaPagoId = Guid.NewGuid() });

        r.StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await r.Content.ReadAsStringAsync()).Should().Contain("La forma de pago no existe");
    }

    [Fact]
    public async Task Una_forma_ya_pagada_vence_al_contado_y_no_queda_en_la_cartera()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tarjeta = await FormaAsync(cli, "Tarjeta", true, 30, pagoAutomatico: true);
        var prov = await ProveedorAsync(cli, "Tarjeta SL", tarjeta);

        var g = await GastoAsync(cli, prov, Fecha);

        g.Vencimientos.Should().ContainSingle().Which.Fecha.Should().Be(Fecha);
        var cartera = await cli.GetFromJsonAsync<CarteraPagosDto>("/informes/cartera-pagos");
        cartera!.Vencimientos.Should().NotContain(v => v.GastoId == g.Id);
    }

    [Fact]
    public async Task Cambiar_la_fecha_o_la_forma_recalcula_y_editar_el_concepto_no()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var treinta = await FormaAsync(cli, "30", true, 30);
        var noventa = await FormaAsync(cli, "90", true, 90);
        var prov = await ProveedorAsync(cli, "Editar SL", treinta);
        var g = await GastoAsync(cli, prov, Fecha);

        // Cambian las condiciones del proveedor, pero editar el concepto no mueve los plazos ya calculados.
        (await cli.PutAsJsonAsync($"/proveedores/{prov}/condiciones", new { DiasPago = new[] { 28 } })).EnsureSuccessStatusCode();
        var concepto = await (await cli.PutAsJsonAsync($"/gastos/{g.Id}", new { Concepto = "Compra revisada" })).Content.ReadFromJsonAsync<GastoDto>();
        Fechas(concepto!).Should().Equal(new DateOnly(2026, 2, 9));

        // Otra fecha: 20/01 + 30 = 19/02 → día 28 → 28/02.
        var fecha = await (await cli.PutAsJsonAsync($"/gastos/{g.Id}", new { Fecha = "2026-01-20" })).Content.ReadFromJsonAsync<GastoDto>();
        Fechas(fecha!).Should().Equal(new DateOnly(2026, 2, 28));

        // Otra forma: 20/01 + 90 = 20/04 → 28/04.
        var forma = await (await cli.PutAsJsonAsync($"/gastos/{g.Id}", new { FormaPagoId = noventa })).Content.ReadFromJsonAsync<GastoDto>();
        forma!.FormaPagoId.Should().Be(noventa);
        Fechas(forma).Should().Equal(new DateOnly(2026, 4, 28));

        var mala = await cli.PutAsJsonAsync($"/gastos/{g.Id}", new { FormaPagoId = Guid.NewGuid() });
        mala.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Pasar_el_gasto_a_otro_proveedor_toma_su_forma_de_pago()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var treinta = await FormaAsync(cli, "30", true, 30);
        var sesenta = await FormaAsync(cli, "60", true, 60);
        var uno = await ProveedorAsync(cli, "Uno SL", treinta);
        var otro = await ProveedorAsync(cli, "Otro SL", sesenta);
        var g = await GastoAsync(cli, uno, Fecha);

        var r = await cli.PutAsJsonAsync($"/gastos/{g.Id}", new { ProveedorId = otro });
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        var movido = (await r.Content.ReadFromJsonAsync<GastoDto>())!;

        movido.FormaPagoId.Should().Be(sesenta);
        movido.FechaVencimiento.Should().Be(new DateOnly(2026, 3, 11));
    }

    [Fact]
    public async Task La_cartera_de_pago_reparte_lo_pagado_entre_los_plazos()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var forma = await FormaAsync(cli, "30/60/90", true, 30, 3, 30);
        var prov = await ProveedorAsync(cli, "Cartera SL", forma);
        var g = await GastoAsync(cli, prov, Fecha, 300m);
        (await cli.PostAsJsonAsync("/pagos", new { GastoId = g.Id, Importe = 150m, Fecha = "2026-02-10", Metodo = "Transferencia" })).EnsureSuccessStatusCode();

        var cartera = await cli.GetFromJsonAsync<CarteraPagosDto>($"/informes/cartera-pagos?proveedorId={prov}");

        cartera!.Vencimientos.Select(v => (v.Numero, v.Fecha, v.Pendiente)).Should().Equal(
            (2, new DateOnly(2026, 3, 11), 50m), (3, new DateOnly(2026, 4, 10), 100m));
        cartera.Vencimientos.Should().OnlyContain(v => v.TotalPlazos == 3 && v.ProveedorNombre == "Cartera SL" && v.DiasVencido > 0);
        cartera.TotalPendiente.Should().Be(150m);
        cartera.TotalVencido.Should().Be(150m);
    }

    [Fact]
    public async Task La_prevision_pone_cada_plazo_en_su_semana_y_no_cuenta_los_anulados()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var hoy = DateOnly.FromDateTime(DateTime.UtcNow);
        var forma = await FormaAsync(cli, "8/22", true, 8, 2, 14);
        var prov = await ProveedorAsync(cli, "Prevision SL", forma);
        await GastoAsync(cli, prov, hoy, 200m);
        var anulado = await GastoAsync(cli, null, hoy, 999m);
        (await cli.PostAsJsonAsync($"/gastos/{anulado.Id}/anular", new { })).EnsureSuccessStatusCode();

        var proy = await cli.GetFromJsonAsync<ProyeccionDto>("/tesoreria/proyeccion?saldoInicial=0&semanas=6");

        // Plazos a 8 y 22 días: semanas 2.ª y 4.ª (índices 1 y 3); el anulado no sale.
        var semanas = proy!.Tramos.Where(t => !t.Vencido).ToList();
        semanas[1].Salidas.Should().Be(100m);
        semanas[3].Salidas.Should().Be(100m);
        proy.Tramos.Sum(t => t.Salidas).Should().Be(200m);
    }
}
