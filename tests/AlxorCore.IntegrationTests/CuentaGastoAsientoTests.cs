using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// La cuenta de gasto del proveedor en la empresa (sus condiciones, T6c2b) es la del asiento de sus gastos y albaranes
/// de compra; si aún no está en el plan, se da de alta al contabilizar (subcuenta de la que cuelga o cuenta del PGC).
/// Solo se admiten cuentas que existen o pueden existir, y el contable la ve y la cambia en los pendientes.
/// </summary>
public sealed class CuentaGastoAsientoTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CuentaGastoAsientoTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ApunteDto(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoDto(Guid Id, string Concepto, string Origen, List<ApunteDto> Apuntes);
    private sealed record PendienteDto(Guid Id, string Sentido, string OrigenTipo, Guid OrigenId, string Referencia, string Estado, string? CuentaResultado);
    private sealed record LoteDto(int Contabilizados, List<ErrorLoteDto> Errores);
    private sealed record ErrorLoteDto(Guid Id, string Referencia, string Codigo, string Mensaje);
    private sealed record CuentaDto(string Codigo, string Nombre);
    private sealed record CuentaGastoDto(string Codigo, string Nombre, bool EnPlan);
    private sealed record LineaPedidoDto(Guid Id, decimal Cantidad);
    private sealed record PedidoDto(Guid Id, List<LineaPedidoDto> Lineas);
    private sealed record ProblemaDto(string? Title, string? Codigo);
    private sealed record InvitarDto(string? EnlaceContrasena);
    private sealed record TokenDto(string Token);
    private sealed record SolicitudDto(Guid Id, string TipoDocumento, Guid DocumentoId);

    private static async Task<Guid> IdAsync(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdDto>())!.Id;
    }

    private static async Task ModoCompletoAsync(HttpClient c, bool automatica = false)
    {
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).StatusCode.Should().Be(HttpStatusCode.OK);
        if (automatica)
        {
            (await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true })).IsSuccessStatusCode.Should().BeTrue();
        }
    }

    private static async Task<Guid> ProveedorAsync(HttpClient c, string nombre, string? cuentaGasto)
    {
        var id = await IdAsync(await c.PostAsJsonAsync("/proveedores", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif() }));
        if (cuentaGasto is not null)
        {
            var r = await c.PutAsJsonAsync($"/proveedores/{id}/condiciones", new { CuentaGasto = cuentaGasto });
            r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        }

        return id;
    }

    private static Task<Guid> GastoAsync(HttpClient c, Guid proveedorId, string concepto, decimal baseImponible = 100m) =>
        c.PostAsJsonAsync("/gastos", new { Concepto = concepto, ProveedorId = proveedorId, BaseImponible = baseImponible, CodigoIva = "IVA21", Fecha = "2026-12-01" })
            .ContinueWith(t => IdAsync(t.Result)).Unwrap();

    private static async Task<List<PendienteDto>> PendientesAsync(HttpClient c) =>
        (await c.GetFromJsonAsync<List<PendienteDto>>("/contabilidad/pendientes"))!;

    private static async Task<List<AsientoDto>> DiarioAsync(HttpClient c, int ejercicio = 2026) =>
        (await c.GetFromJsonAsync<List<AsientoDto>>($"/contabilidad/diario?ejercicio={ejercicio}"))!;

    private static async Task<List<CuentaDto>> PlanAsync(HttpClient c) =>
        (await c.GetFromJsonAsync<List<CuentaDto>>("/contabilidad/cuentas"))!;

    private static async Task ContabilizarAsync(HttpClient c, params Guid[] ids)
    {
        var r = await c.PostAsJsonAsync("/contabilidad/pendientes/contabilizar", new { Ids = ids });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var lote = (await r.Content.ReadFromJsonAsync<LoteDto>())!;
        lote.Errores.Should().BeEmpty();
        lote.Contabilizados.Should().Be(ids.Length);
    }

    private static AsientoDto AsientoDe(List<AsientoDto> diario, string concepto) => diario.Single(a => a.Concepto.Contains(concepto, StringComparison.Ordinal));

    [Fact]
    public async Task El_gasto_se_contabiliza_en_la_cuenta_de_gasto_del_proveedor_y_la_da_de_alta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c);
        // 625 no está en el plan básico: es del PGC y se crea al contabilizar, con su subcuenta.
        var seguros = await ProveedorAsync(c, "Mutua Agraria", "62500001");
        // 629 sí está en el plan básico: se crea la subcuenta que cuelga de ella.
        var servicios = await ProveedorAsync(c, "Asesoría Norte", "62900077");
        var g1 = await GastoAsync(c, seguros, "Póliza nave");
        var g2 = await GastoAsync(c, servicios, "Asesoría diciembre");

        var pendientes = await PendientesAsync(c);
        var p1 = pendientes.Single(p => p.OrigenId == g1);
        var p2 = pendientes.Single(p => p.OrigenId == g2);
        p1.CuentaResultado.Should().Be("62500001");
        p2.CuentaResultado.Should().Be("62900077");
        await ContabilizarAsync(c, p1.Id, p2.Id);

        var diario = await DiarioAsync(c);
        var a1 = AsientoDe(diario, "Póliza nave");
        a1.Apuntes.Should().ContainSingle(x => x.CuentaCodigo == "62500001" && x.Debe == 100m);
        a1.Apuntes.Should().Contain(x => x.CuentaCodigo == "472" && x.Debe == 21m);
        a1.Apuntes.Sum(x => x.Debe).Should().Be(a1.Apuntes.Sum(x => x.Haber));
        AsientoDe(diario, "Asesoría diciembre").Apuntes.Should().ContainSingle(x => x.CuentaCodigo == "62900077" && x.Debe == 100m);

        var plan = await PlanAsync(c);
        plan.Single(x => x.Codigo == "625").Nombre.Should().Be("Primas de seguros");
        plan.Single(x => x.Codigo == "62500001").Nombre.Should().Be("Primas de seguros · Mutua Agraria");
        plan.Single(x => x.Codigo == "62900077").Nombre.Should().EndWith(" · Asesoría Norte");

        // La lista de cuentas de gasto ya las tiene en el plan.
        var lista = (await c.GetFromJsonAsync<List<CuentaGastoDto>>("/contabilidad/cuentas-gasto"))!;
        lista.Single(x => x.Codigo == "62500001").EnPlan.Should().BeTrue();
        lista.Single(x => x.Codigo == "625").EnPlan.Should().BeTrue();
        lista.Should().OnlyContain(x => x.Codigo.StartsWith('6') || x.Codigo.StartsWith('2'));
        lista.Select(x => x.Codigo).Should().BeInAscendingOrder(StringComparer.Ordinal);
    }

    [Fact]
    public async Task Sin_cuenta_de_gasto_en_las_condiciones_manda_la_regla()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c, automatica: true);
        var prov = await ProveedorAsync(c, "Ferretería Sur", null);
        await GastoAsync(c, prov, "Tornillería");

        var asiento = AsientoDe(await DiarioAsync(c), "Tornillería");
        asiento.Apuntes.Should().Contain(x => x.Debe == 100m && (x.CuentaCodigo == "600" || x.CuentaCodigo == "629"));
    }

    [Fact]
    public async Task Con_contabilizacion_automatica_el_asiento_sale_ya_con_la_cuenta_del_proveedor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c, automatica: true);
        var prov = await ProveedorAsync(c, "Gestoría Levante", "623");
        await GastoAsync(c, prov, "Honorarios");

        AsientoDe(await DiarioAsync(c), "Honorarios").Apuntes.Should().ContainSingle(x => x.CuentaCodigo == "623" && x.Debe == 100m);
    }

    [Fact]
    public async Task Las_condiciones_solo_admiten_cuentas_que_existen_o_pueden_darse_de_alta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var prov = await ProveedorAsync(c, "Proveedor Cuentas", null);

        var r = await c.PutAsJsonAsync($"/proveedores/{prov}/condiciones", new { CuentaGasto = "6050001" });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var problema = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
        problema.Codigo.Should().Be("condiciones.cuenta_gasto_fuera_del_plan");
        problema.Title.Should().Contain("6050001");

        r = await c.PutAsJsonAsync($"/proveedores/{prov}/condiciones", new { CuentaGasto = "6290000000001" });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo.Should().Be("condiciones.cuenta_gasto_invalida");

        foreach (var valida in new[] { "629000000001", "21300001", "625", "699" })
        {
            (await c.PutAsJsonAsync($"/proveedores/{prov}/condiciones", new { CuentaGasto = valida })).StatusCode.Should().Be(HttpStatusCode.OK, valida);
        }
    }

    [Fact]
    public async Task El_contable_cambia_la_cuenta_de_un_pendiente_antes_de_contabilizarlo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c);
        var prov = await ProveedorAsync(c, "Ayuntamiento", "62900001");
        var gasto = await GastoAsync(c, prov, "IBI almacén");
        var p = (await PendientesAsync(c)).Single(x => x.OrigenId == gasto);

        var r = await c.PutAsJsonAsync($"/contabilidad/pendientes/{p.Id}/cuenta", new { Cuenta = " 631 " });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        (await r.Content.ReadFromJsonAsync<PendienteDto>())!.CuentaResultado.Should().Be("631");

        r = await c.PutAsJsonAsync($"/contabilidad/pendientes/{p.Id}/cuenta", new { Cuenta = "6050001" });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo.Should().Be("pendiente.cuenta_inexistente");
        r = await c.PutAsJsonAsync($"/contabilidad/pendientes/{p.Id}/cuenta", new { Cuenta = "63a" });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo.Should().Be("pendiente.cuenta_invalida");
        (await c.PutAsJsonAsync($"/contabilidad/pendientes/{Guid.NewGuid()}/cuenta", new { Cuenta = "631" })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await PendientesAsync(c)).Single(x => x.Id == p.Id).CuentaResultado.Should().Be("631", "un cambio rechazado no toca la cuenta");

        await ContabilizarAsync(c, p.Id);
        var asiento = AsientoDe(await DiarioAsync(c), "IBI almacén");
        asiento.Apuntes.Should().ContainSingle(x => x.CuentaCodigo == "631" && x.Debe == 100m);
        asiento.Apuntes.Should().NotContain(x => x.CuentaCodigo == "62900001");
        (await PlanAsync(c)).Single(x => x.Codigo == "631").Nombre.Should().Be("Otros tributos");

        r = await c.PutAsJsonAsync($"/contabilidad/pendientes/{p.Id}/cuenta", new { Cuenta = "629" });
        r.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo.Should().Be("pendiente.ya_contabilizado");
    }

    [Fact]
    public async Task Quitar_la_cuenta_del_pendiente_vuelve_a_la_de_las_reglas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c);
        var prov = await ProveedorAsync(c, "Seguros Vega", "625");
        var gasto = await GastoAsync(c, prov, "Seguro furgoneta");
        var p = (await PendientesAsync(c)).Single(x => x.OrigenId == gasto);

        var r = await c.PutAsJsonAsync($"/contabilidad/pendientes/{p.Id}/cuenta", new { Cuenta = (string?)null });
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        (await r.Content.ReadFromJsonAsync<PendienteDto>())!.CuentaResultado.Should().BeNull();
        await ContabilizarAsync(c, p.Id);

        AsientoDe(await DiarioAsync(c), "Seguro furgoneta").Apuntes.Should().NotContain(x => x.CuentaCodigo.StartsWith("625", StringComparison.Ordinal));
    }

    [Fact]
    public async Task El_albaran_de_compra_reconoce_el_gasto_en_la_cuenta_del_proveedor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c, automatica: true);
        (await c.PutAsJsonAsync("/contabilidad/contabilizar-albaranes", new { Contabilizar = true })).StatusCode.Should().Be(HttpStatusCode.OK);
        var prov = await ProveedorAsync(c, "Envases Albarán SL", "60100003");
        var prod = await IdAsync(await c.PostAsJsonAsync("/productos", new { Nombre = "Cajas", PrecioUnitario = 2m, PrecioCompra = 2m, CodigoIva = "IVA21" }));
        var r = await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = prov, Lineas = new[] { new { ProductoId = prod, Descripcion = "Cajas", Cantidad = 100m, PrecioUnitario = 2m } },
        });
        var pedido = (await r.Content.ReadFromJsonAsync<PedidoDto>())!;
        (await c.PostAsync(new Uri($"/compras/pedidos/{pedido.Id}/confirmar", UriKind.Relative), null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", new
        {
            Lineas = new[] { new { LineaPedidoId = pedido.Lineas.Single().Id, Cantidad = 100m } },
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        var diario = await DiarioAsync(c, Ayudas.Hoy.Year);
        var albaran = diario.Single();
        albaran.Apuntes.Should().Contain(x => x.CuentaCodigo == "60100003" && x.Debe == 200m);
        albaran.Apuntes.Should().Contain(x => x.CuentaCodigo == "4009" && x.Haber == 200m);
        (await PlanAsync(c)).Should().Contain(x => x.Codigo == "601" && x.Nombre == "Compras de materias primas");
    }

    [Fact]
    public async Task Un_gasto_aprobado_despues_tambien_lleva_la_cuenta_del_proveedor()
    {
        var (c, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c);
        (await c.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Gasto", UmbralImporte = 1000m, Activa = true })).StatusCode.Should().Be(HttpStatusCode.OK);
        var prov = await ProveedorAsync(c, "Obras Segura SL", "62200004");
        var gasto = await GastoAsync(c, prov, "Reparación cubierta", 5000m);
        (await PendientesAsync(c)).Should().NotContain(x => x.OrigenId == gasto, "sin aprobar no se contabiliza");

        // Lo aprueba otro usuario de la empresa.
        var email = $"aprueba{Guid.NewGuid():N}@ejemplo.com";
        var invitado = (await (await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Jefa", Rol = "propietario" })).Content.ReadFromJsonAsync<InvitarDto>())!;
        var c2 = _fabrica.CreateClient();
        (await c2.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.EnlaceContrasena, NuevaContrasena = "contrasena123" })).IsSuccessStatusCode.Should().BeTrue();
        var login = (await (await c2.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" })).Content.ReadFromJsonAsync<TokenDto>())!;
        c2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        var sel = (await (await c2.PostAsync(new Uri($"/empresas/{empresaId}/seleccionar", UriKind.Relative), null)).Content.ReadFromJsonAsync<TokenDto>())!;
        c2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sel.Token);
        var solicitud = (await c.GetFromJsonAsync<List<SolicitudDto>>("/aprobaciones/solicitudes?estado=Pendiente"))!.Single(s => s.DocumentoId == gasto);
        (await c2.PostAsync(new Uri($"/aprobaciones/solicitudes/{solicitud.Id}/aprobar", UriKind.Relative), null)).IsSuccessStatusCode.Should().BeTrue();

        (await PendientesAsync(c)).Single(x => x.OrigenId == gasto).CuentaResultado.Should().Be("62200004");
    }
}
