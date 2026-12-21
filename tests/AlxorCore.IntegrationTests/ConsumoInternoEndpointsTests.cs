using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Consumo interno: se valora con el método de la empresa, se contabiliza por la cuenta de consumo del artículo o de su
/// familia y se puede anular (A3c2a).
/// </summary>
public sealed class ConsumoInternoEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private static readonly string Hoy = DateOnly.FromDateTime(DateTime.UtcNow).ToString("yyyy-MM-dd");

    private readonly FabricaApiPruebas _fabrica;

    public ConsumoInternoEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Title, string? Codigo);
    private sealed record RegistradoDto(Guid MovimientoId, decimal Cantidad, decimal CosteUnitario, decimal Importe);
    private sealed record ConsumoDto(Guid Id, DateOnly Fecha, string Articulo, string? Unidad, string Almacen, decimal Cantidad, decimal CosteUnitario, decimal Importe,
        string? CentroCoste, string? Proyecto, string? Motivo, DateOnly? AnuladoEl);
    private sealed record CosteDto(string Metodo, decimal CosteUnitario, decimal Importe);
    private sealed record DestinoDto(Guid Id, string Nombre);
    private sealed record DestinosDto(List<DestinoDto> Centros, List<DestinoDto> Proyectos);
    private sealed record PendienteDto(Guid Id, string OrigenTipo, Guid OrigenId, string Estado, string Sentido);
    private sealed record PendientesContabilizadosDto(int Contabilizados);
    private sealed record ApunteDto(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoDto(string Origen, List<ApunteDto> Apuntes);
    private sealed record ProyectoDto(decimal CosteMateriales);
    private sealed record ExistenciaDto(decimal Cantidad);
    private sealed record InvitarDto(string? EnlaceContrasena);
    private sealed record TokenDto(string Token);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> IdAsync(HttpResponseMessage r) => (await LeerAsync<IdDto>(r)).Id;

    private static async Task<string?> ErrorAsync(HttpResponseMessage r, HttpStatusCode estado)
    {
        r.StatusCode.Should().Be(estado, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo;
    }

    private static async Task<(Guid Almacen, Guid Articulo)> ConStockAsync(HttpClient c, string metodo, string? familia = null)
    {
        (await c.PutAsJsonAsync("/empresas/actual/metodo-valoracion", new { MetodoValoracion = metodo })).IsSuccessStatusCode.Should().BeTrue();
        var almacen = await IdAsync(await c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "GEN", Nombre = "General" }));
        var articulo = await IdAsync(await c.PostAsJsonAsync("/productos",
            new { Nombre = "Guantes", Clase = "Otros", PrecioUnitario = 10m, PrecioCompra = 9m, CodigoIva = "IVA21", Familia = familia, ControlarStock = true }));
        foreach (var (cantidad, coste) in new[] { (10m, 2m), (30m, 3m) })
        {
            (await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = articulo, AlmacenId = almacen, Cantidad = cantidad, CosteUnitario = coste })).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        return (almacen, articulo);
    }

    private static Task<HttpResponseMessage> ConsumirAsync(HttpClient c, Guid articulo, Guid almacen, decimal cantidad, Guid? centro = null, Guid? proyecto = null, string? motivo = null, decimal? coste = null) =>
        c.PostAsJsonAsync("/inventario/consumo", new { ProductoId = articulo, AlmacenId = almacen, Cantidad = cantidad, CentroCosteId = centro, ProyectoId = proyecto, Motivo = motivo, CosteUnitario = coste });

    private static Task<HttpResponseMessage> AnularAsync(HttpClient c, Guid id) => c.PostAsync(new Uri($"/inventario/consumos/{id}/anular", UriKind.Relative), null);

    private static async Task<List<ConsumoDto>> ConsumosAsync(HttpClient c, string filtro = "") => (await c.GetFromJsonAsync<List<ConsumoDto>>($"/inventario/consumos{filtro}"))!;

    private static async Task<Dictionary<string, decimal>> SaldosAsync(HttpClient c)
    {
        var diario = (await c.GetFromJsonAsync<List<AsientoDto>>($"/contabilidad/diario?ejercicio={DateTime.UtcNow.Year}"))!;
        return diario.SelectMany(a => a.Apuntes).GroupBy(a => a.CuentaCodigo).ToDictionary(g => g.Key, g => g.Sum(a => a.Debe - a.Haber));
    }

    private static async Task<Guid> CentroAsync(HttpClient c, string codigo, bool activo = true)
    {
        var id = await IdAsync(await c.PostAsJsonAsync("/centros-coste", new { Codigo = codigo, Nombre = "Taller" }));
        if (!activo)
        {
            (await c.PutAsJsonAsync($"/centros-coste/{id}", new { Codigo = codigo, Nombre = "Taller", Activo = false })).IsSuccessStatusCode.Should().BeTrue();
        }

        return id;
    }

    [Theory]
    [InlineData("Pmp", 2.75, 55)]
    [InlineData("Fifo", 2.5, 50)] // 10 a 2 y 10 a 3
    [InlineData("UltimaCompra", 3, 60)]
    [InlineData("Estandar", 9, 180)]
    public async Task Sin_coste_se_valora_con_el_metodo_de_la_empresa(string metodo, decimal coste, decimal importe)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (almacen, articulo) = await ConStockAsync(c, metodo);

        (await c.GetFromJsonAsync<CosteDto>($"/inventario/coste/{articulo}?cantidad=20")).Should().Be(new CosteDto(metodo, coste, importe));
        var consumo = await LeerAsync<RegistradoDto>(await ConsumirAsync(c, articulo, almacen, 20m));

        (consumo.Cantidad, consumo.CosteUnitario, consumo.Importe).Should().Be((20m, coste, importe));
        (await LeerAsync<RegistradoDto>(await ConsumirAsync(c, articulo, almacen, 1m, coste: 0m))).Importe.Should().Be(0m, "un coste indicado manda, aunque sea cero");
    }

    [Fact]
    public async Task El_listado_dice_que_se_consumio_donde_y_para_que_y_se_filtra()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (almacen, articulo) = await ConStockAsync(c, "Pmp");
        var taller = await CentroAsync(c, "CC01");
        var obra = await IdAsync(await c.PostAsJsonAsync("/proyectos", new { Nombre = "Nave 2", Presupuesto = 1000m }));
        await LeerAsync<RegistradoDto>(await ConsumirAsync(c, articulo, almacen, 4m, taller, obra, "Reparación"));
        await LeerAsync<RegistradoDto>(await ConsumirAsync(c, articulo, almacen, 1m));

        var suyo = (await ConsumosAsync(c, $"?centroCosteId={taller}")).Should().ContainSingle().Subject;
        (suyo.Articulo, suyo.Almacen, suyo.Cantidad, suyo.CosteUnitario, suyo.Importe, suyo.CentroCoste, suyo.Proyecto, suyo.Motivo, suyo.AnuladoEl)
            .Should().Be(("Guantes", "General", 4m, 2.75m, 11m, "CC01 · Taller", $"{DateTime.UtcNow.Year}/1 · Nave 2", "Reparación", null));
        suyo.Unidad.Should().NotBeNullOrEmpty();

        (await ConsumosAsync(c)).Should().HaveCount(2);
        (await ConsumosAsync(c, "?sinCentro=true")).Should().ContainSingle().Which.Cantidad.Should().Be(1m);
        (await ConsumosAsync(c, $"?proyectoId={obra}&desde={Hoy}&hasta={Hoy}")).Should().ContainSingle();
        (await ConsumosAsync(c, "?hasta=2020-01-01")).Should().BeEmpty();
        (await ConsumosAsync(c, $"?almacenId={Guid.NewGuid()}")).Should().BeEmpty();
    }

    [Fact]
    public async Task Con_cuenta_de_consumo_se_contabiliza_y_al_anularlo_se_deshace_todo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).IsSuccessStatusCode.Should().BeTrue();
        var familia = await IdAsync(await c.PostAsJsonAsync("/familias", new { Nombre = "Material de taller" }));
        var (almacen, articulo) = await ConStockAsync(c, "Pmp", "Material de taller");
        var obra = await IdAsync(await c.PostAsJsonAsync("/proyectos", new { Nombre = "Nave 2", Presupuesto = 1000m }));

        // Sin cuenta de consumo no hay nada que contabilizar.
        await LeerAsync<RegistradoDto>(await ConsumirAsync(c, articulo, almacen, 1m));
        (await c.GetFromJsonAsync<List<PendienteDto>>("/contabilidad/pendientes")).Should().BeEmpty();

        (await c.PutAsJsonAsync($"/familias/{familia}/cuentas", new { Cuentas = new[] { new { Uso = "Consumo", Cuenta = "62900001" } } })).StatusCode.Should().Be(HttpStatusCode.OK);
        var consumo = await LeerAsync<RegistradoDto>(await ConsumirAsync(c, articulo, almacen, 4m, proyecto: obra));
        var pendiente = (await c.GetFromJsonAsync<List<PendienteDto>>("/contabilidad/pendientes"))!.Should().ContainSingle().Subject;
        (pendiente.OrigenTipo, pendiente.OrigenId, pendiente.Sentido).Should().Be(("Consumo", consumo.MovimientoId, "Interno"));
        (await LeerAsync<PendientesContabilizadosDto>(await c.PostAsJsonAsync("/contabilidad/pendientes/contabilizar", new { Ids = new[] { pendiente.Id } }))).Contabilizados.Should().Be(1);
        (await SaldosAsync(c)).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["62900001"] = 11m, ["612"] = -11m });
        (await c.GetFromJsonAsync<ProyectoDto>($"/proyectos/{obra}"))!.CosteMateriales.Should().Be(11m);

        // Al anularlo vuelve al almacén, sale del proyecto y se hace el asiento contrario.
        (await LeerAsync<RegistradoDto>(await AnularAsync(c, consumo.MovimientoId))).Cantidad.Should().Be(39m);
        (await SaldosAsync(c)).Values.Should().OnlyContain(s => s == 0m);
        (await c.GetFromJsonAsync<ProyectoDto>($"/proyectos/{obra}"))!.CosteMateriales.Should().Be(0m);
        (await c.GetFromJsonAsync<CosteDto>($"/inventario/coste/{articulo}"))!.CosteUnitario.Should().Be(2.75m, "vuelve al coste al que salió");
        (await ConsumosAsync(c)).Single(x => x.Id == consumo.MovimientoId).AnuladoEl.Should().Be(DateOnly.Parse(Hoy, null));
        (await ErrorAsync(await AnularAsync(c, consumo.MovimientoId), HttpStatusCode.Conflict)).Should().Be("consumo.ya_anulado");
    }

    [Fact]
    public async Task Un_consumo_pendiente_de_contabilizar_que_se_anula_sale_de_la_bandeja()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).IsSuccessStatusCode.Should().BeTrue();
        var (almacen, articulo) = await ConStockAsync(c, "Pmp");
        (await c.PutAsJsonAsync($"/productos/{articulo}/cuentas", new { Cuentas = new[] { new { Uso = "Consumo", Cuenta = "602" } } })).StatusCode.Should().Be(HttpStatusCode.OK);
        var consumo = await LeerAsync<RegistradoDto>(await ConsumirAsync(c, articulo, almacen, 4m));
        (await c.GetFromJsonAsync<List<PendienteDto>>("/contabilidad/pendientes")).Should().ContainSingle();

        await LeerAsync<RegistradoDto>(await AnularAsync(c, consumo.MovimientoId));

        (await c.GetFromJsonAsync<List<PendienteDto>>("/contabilidad/pendientes")).Should().BeEmpty();
        (await SaldosAsync(c)).Should().BeEmpty();
    }

    [Fact]
    public async Task Rechaza_lo_que_no_vale_sin_mover_nada()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (almacen, articulo) = await ConStockAsync(c, "Pmp");
        var cerrado = await CentroAsync(c, "CC09", activo: false);
        var obra = await IdAsync(await c.PostAsJsonAsync("/proyectos", new { Nombre = "Nave 2", Presupuesto = 1000m }));
        var enObra = await LeerAsync<RegistradoDto>(await ConsumirAsync(c, articulo, almacen, 1m, proyecto: obra));
        (await c.PostAsync(new Uri($"/proyectos/{obra}/cerrar", UriKind.Relative), null)).StatusCode.Should().Be(HttpStatusCode.OK);

        const HttpStatusCode Mal = HttpStatusCode.BadRequest;
        (await ErrorAsync(await ConsumirAsync(c, articulo, almacen, 0m), Mal)).Should().Be("inventario.cantidad_invalida");
        (await ErrorAsync(await ConsumirAsync(c, articulo, almacen, 1m, coste: -1m), Mal)).Should().Be("consumo.coste_invalido");
        (await ErrorAsync(await ConsumirAsync(c, articulo, almacen, 1m, Guid.NewGuid()), Mal)).Should().Be("consumo.centro_no_valido");
        (await ErrorAsync(await ConsumirAsync(c, articulo, almacen, 1m, cerrado), Mal)).Should().Be("consumo.centro_no_valido");
        (await ErrorAsync(await ConsumirAsync(c, articulo, almacen, 1m, motivo: new string('x', 201)), Mal)).Should().Be("consumo.texto_largo");
        (await ErrorAsync(await ConsumirAsync(c, articulo, almacen, 99m), Mal)).Should().Be("existencia.insuficiente");
        (await ErrorAsync(await AnularAsync(c, enObra.MovimientoId), HttpStatusCode.Conflict)).Should().Be("consumo.proyecto_cerrado");
        (await ErrorAsync(await AnularAsync(c, Guid.NewGuid()), HttpStatusCode.NotFound)).Should().Be("consumo.no_encontrado");

        (await c.GetFromJsonAsync<List<ExistenciaDto>>($"/inventario/stock/producto/{articulo}"))!.Sum(e => e.Cantidad).Should().Be(39m);
    }

    [Fact]
    public async Task Quien_solo_lee_ve_los_consumos_y_sus_destinos_pero_no_consume_ni_anula()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (almacen, articulo) = await ConStockAsync(c, "Pmp");
        var taller = await CentroAsync(c, "CC01");
        await CentroAsync(c, "CC09", activo: false);
        var obra = await IdAsync(await c.PostAsJsonAsync("/proyectos", new { Nombre = "Nave 2", Presupuesto = 1000m }));
        var consumo = await LeerAsync<RegistradoDto>(await ConsumirAsync(c, articulo, almacen, 1m));

        var email = $"lector.{Guid.NewGuid():N}@prueba.es";
        var invitado = await LeerAsync<InvitarDto>(await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Lee", Rol = "solo_lectura" }));
        var lector = _fabrica.CreateClient();
        (await lector.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.EnlaceContrasena, NuevaContrasena = "contrasena123" })).IsSuccessStatusCode.Should().BeTrue();
        var login = await LeerAsync<TokenDto>(await lector.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }));
        lector.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        var token = await LeerAsync<TokenDto>(await lector.PostAsync(new Uri($"/empresas/{empresa}/seleccionar", UriKind.Relative), null));
        lector.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);

        (await ConsumosAsync(lector)).Should().ContainSingle();
        var destinos = (await lector.GetFromJsonAsync<DestinosDto>("/inventario/consumos/destinos"))!;
        destinos.Centros.Should().Equal(new DestinoDto(taller, "CC01 · Taller"));
        destinos.Proyectos.Should().Equal(new DestinoDto(obra, $"{DateTime.UtcNow.Year}/1 · Nave 2"));
        (await ConsumirAsync(lector, articulo, almacen, 1m)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await AnularAsync(lector, consumo.MovimientoId)).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await ConsumosAsync(otra)).Should().BeEmpty();
        (await AnularAsync(otra, consumo.MovimientoId)).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }
}
