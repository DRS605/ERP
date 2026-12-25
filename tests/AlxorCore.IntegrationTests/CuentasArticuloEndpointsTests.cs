using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Las cuentas contables de artículos y familias en cada empresa, su herencia y el asiento que reparte cada documento por
/// las cuentas de sus artículos (A3b).
/// </summary>
public sealed class CuentasArticuloEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CuentasArticuloEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record CuentaDto(string Uso, string? TipoTercero, string Cuenta);
    private sealed record HeredadaDto(string Uso, string? TipoTercero, string Cuenta, string Origen);
    private sealed record DeFamiliaDto(Guid FamiliaId, string Uso, string? TipoTercero, string Cuenta);
    private sealed record CuentasDto(List<CuentaDto> Cuentas, List<HeredadaDto> Heredadas);
    private sealed record ProblemaDto(string? Title, string? Codigo);
    private sealed record PendienteDto(Guid Id, string OrigenTipo, Guid OrigenId, string Estado, string? CuentaResultado, bool CuentaManual);
    private sealed record ApunteDto(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoDto(Guid Id, string Concepto, List<ApunteDto> Apuntes);
    private sealed record ApuntePropuestoDto(string CuentaCodigo, string CuentaNombre, decimal Debe, decimal Haber, string? Motivo, bool CuentaNueva);
    private sealed record PropuestaDto(Guid DocumentoId, List<ApuntePropuestoDto> Apuntes, decimal TotalDebe, decimal TotalHaber, string? Impedimento);
    private sealed record LineaPedidoDto(Guid Id, string Descripcion, decimal Cantidad);
    private sealed record PedidoDto(Guid Id, List<LineaPedidoDto> Lineas);
    private sealed record FacturaDto(Guid Id, decimal BaseImponible, decimal Total);
    private sealed record CuentaElegibleDto(string Codigo, string Nombre, bool EnPlan);
    private sealed record PlanDto(string Codigo, string Nombre);
    private sealed record TipoDto(Guid Id, string Nombre);
    private sealed record OtroUsoDto(string Origen, string Descripcion, string Empresa, int Cantidad);
    private sealed record UsoDto(List<OtroUsoDto> Otros);
    private sealed record InvitarDto(string? EnlaceContrasena);
    private sealed record TokenDto(string Token);
    private sealed record SolicitudDto(Guid Id, Guid DocumentoId);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> IdAsync(HttpResponseMessage r) => (await LeerAsync<IdDto>(r)).Id;

    private static async Task<string?> ErrorAsync(HttpResponseMessage r)
    {
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo;
    }

    private static Task<HttpResponseMessage> GuardarAsync(HttpClient c, string ruta, params object[] cuentas) =>
        c.PutAsJsonAsync($"{ruta}/cuentas", new { Cuentas = cuentas });

    private static async Task<Guid> FamiliaAsync(HttpClient c, string nombre, Guid? padreId = null, params object[] cuentas)
    {
        var id = await IdAsync(await c.PostAsJsonAsync("/familias", new { Nombre = nombre, PadreId = padreId }));
        if (cuentas.Length > 0)
        {
            await LeerAsync<CuentasDto>(await GuardarAsync(c, $"/familias/{id}", cuentas));
        }

        return id;
    }

    private static async Task<Guid> ArticuloAsync(HttpClient c, string nombre, string? familia, params object[] cuentas)
    {
        var id = await IdAsync(await c.PostAsJsonAsync("/productos", new { Nombre = nombre, PrecioUnitario = 10m, PrecioCompra = 6m, CodigoIva = "IVA21", Familia = familia }));
        if (cuentas.Length > 0)
        {
            await LeerAsync<CuentasDto>(await GuardarAsync(c, $"/productos/{id}", cuentas));
        }

        return id;
    }

    private static async Task ModoCompletoAsync(HttpClient c, bool albaranes = false, bool automatica = false)
    {
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = automatica })).IsSuccessStatusCode.Should().BeTrue();
        (await c.PutAsJsonAsync("/contabilidad/contabilizar-albaranes", new { Contabilizar = albaranes })).IsSuccessStatusCode.Should().BeTrue();
    }

    private static async Task<List<PendienteDto>> PendientesAsync(HttpClient c) => (await c.GetFromJsonAsync<List<PendienteDto>>("/contabilidad/pendientes"))!;

    private static async Task<PropuestaDto> PropuestaAsync(HttpClient c, Guid origenId)
    {
        var doc = (await PendientesAsync(c)).Single(p => p.OrigenId == origenId);
        return (await c.GetFromJsonAsync<PropuestaDto>($"/contabilidad/pendientes/{doc.Id}/propuesta"))!;
    }

    private static async Task<List<ApunteDto>> SaldosAsync(HttpClient c)
    {
        var diario = (await c.GetFromJsonAsync<List<AsientoDto>>($"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}"))!;
        diario.Where(a => a.Apuntes.Sum(x => x.Debe) != a.Apuntes.Sum(x => x.Haber)).Should().BeEmpty();
        return diario.SelectMany(a => a.Apuntes).ToList();
    }

    private static decimal Saldo(List<ApunteDto> apuntes, string cuenta) => apuntes.Where(a => a.CuentaCodigo == cuenta).Sum(a => a.Debe - a.Haber);

    private static Task<Guid> ClienteAsync(HttpClient c, string? tipo = null) =>
        c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Cuentas SL", NifFiscal = Ayudas.GenerarNif(), Tipo = tipo }).ContinueWith(t => IdAsync(t.Result)).Unwrap();

    private static async Task SeleccionarAsync(HttpClient c, Guid empresaId)
    {
        var token = await LeerAsync<TokenDto>(await c.PostAsync(new Uri($"/empresas/{empresaId}/seleccionar", UriKind.Relative), null));
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
    }

    [Fact]
    public async Task El_articulo_hereda_las_cuentas_de_sus_familias_y_las_suyas_van_por_delante()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var bebidas = await FamiliaAsync(c, "Bebidas", null, new { Uso = "Ventas", Cuenta = "700" }, new { Uso = "Compras", Cuenta = "600" }, new { Uso = "DevolucionVentas", Cuenta = "708" });
        var vinos = await FamiliaAsync(c, "Vinos", bebidas, new { Uso = "Ventas", Cuenta = " 70100001 " });
        var vino = await ArticuloAsync(c, "Vino joven", "Vinos", new { Uso = "Compras", Cuenta = "60100001" });

        var cuentas = (await c.GetFromJsonAsync<CuentasDto>($"/productos/{vino}/cuentas"))!;
        cuentas.Cuentas.Should().Equal(new CuentaDto("Compras", null, "60100001"));
        cuentas.Heredadas.Should().Equal(
            new HeredadaDto("Ventas", null, "70100001", "Vinos"),
            new HeredadaDto("DevolucionVentas", null, "708", "Bebidas"),
            new HeredadaDto("Compras", null, "600", "Bebidas"));

        // El árbol de familias las lee todas de una vez: solo las que tiene cada una, no las que hereda.
        var arbol = (await c.GetFromJsonAsync<List<DeFamiliaDto>>("/familias/cuentas"))!;
        arbol.Where(x => x.FamiliaId == bebidas).Select(x => x.Cuenta).Should().Equal("700", "708", "600");
        arbol.Where(x => x.FamiliaId == vinos).Should().Equal(new DeFamiliaDto(vinos, "Ventas", null, "70100001"));

        // Guardar sustituye el juego entero.
        var tras = await LeerAsync<CuentasDto>(await GuardarAsync(c, $"/productos/{vino}", new { Uso = "Ventas", Cuenta = "702" }));
        tras.Cuentas.Should().Equal(new CuentaDto("Ventas", null, "702"));
        (await LeerAsync<CuentasDto>(await GuardarAsync(c, $"/productos/{vino}"))).Cuentas.Should().BeEmpty();
        (await c.GetAsync(new Uri($"/productos/{Guid.NewGuid()}/cuentas", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await c.GetAsync(new Uri($"/familias/{Guid.NewGuid()}/cuentas", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Las_cuentas_se_comprueban_al_guardarlas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await IdAsync(await c.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Exportación", Ambito = "Cliente" }));
        var ruta = $"/productos/{await ArticuloAsync(c, "Aceite", null)}";

        (await ErrorAsync(await GuardarAsync(c, ruta, new { Uso = "Ventas", Cuenta = "7x0" }))).Should().Be("cuenta_articulo.cuenta_invalida");
        (await ErrorAsync(await GuardarAsync(c, ruta, new { Uso = "Ventas", Cuenta = "600" }))).Should().Be("cuenta_articulo.grupo_no_valido");
        (await ErrorAsync(await GuardarAsync(c, ruta, new { Uso = "Compras", Cuenta = "700" }))).Should().Be("cuenta_articulo.grupo_no_valido");
        (await ErrorAsync(await GuardarAsync(c, ruta, new { Uso = "Ventas", Cuenta = "7990001" }))).Should().Be("cuenta_articulo.cuenta_inexistente");
        (await ErrorAsync(await GuardarAsync(c, ruta, new { Uso = "Ventas", Cuenta = "700" }, new { Uso = "Ventas", Cuenta = "701" }))).Should().Be("cuenta_articulo.repetida");
        (await ErrorAsync(await GuardarAsync(c, ruta, new { Uso = "Ventas", TipoTercero = "Marciano", Cuenta = "700" }))).Should().Be("cuenta_articulo.tipo_desconocido");
        (await ErrorAsync(await GuardarAsync(c, ruta, new { Uso = "Compras", TipoTercero = "Exportación", Cuenta = "600" }))).Should().Be("cuenta_articulo.tipo_desconocido", "es un tipo de cliente");
        (await c.GetFromJsonAsync<CuentasDto>($"{ruta}/cuentas"))!.Cuentas.Should().BeEmpty("lo rechazado no guarda nada");

        var bien = await LeerAsync<CuentasDto>(await GuardarAsync(c, ruta, new { Uso = "Ventas", TipoTercero = "exportación", Cuenta = "70100009" }, new { Uso = "Compras", Cuenta = "30000001" }));
        bien.Cuentas.Should().Equal(new CuentaDto("Ventas", "Exportación", "70100009"), new CuentaDto("Compras", null, "30000001"));

        var elegibles = (await c.GetFromJsonAsync<List<CuentaElegibleDto>>("/contabilidad/cuentas-articulo"))!;
        elegibles.Should().OnlyContain(x => "2367".Contains(x.Codigo[0]));
        elegibles.Should().Contain(x => x.Codigo == "701" && x.Nombre == "Ventas de productos terminados" && !x.EnPlan);
        (await c.GetFromJsonAsync<List<CuentaElegibleDto>>("/contabilidad/cuentas-gasto"))!.Should().OnlyContain(x => "62".Contains(x.Codigo[0]));
    }

    [Fact]
    public async Task Cada_empresa_del_grupo_tiene_sus_cuentas()
    {
        var (c, empresaA) = await Ayudas.ConEmpresaAsync(_fabrica);
        var familia = await FamiliaAsync(c, "Conservas", null, new { Uso = "Ventas", Cuenta = "701" });
        var grupo = (await c.GetFromJsonAsync<IdDto>("/grupos/actual"))!.Id;
        var empresaB = await IdAsync(await c.PostAsJsonAsync("/empresas", new { Nif = Ayudas.GenerarNif(), RazonSocial = "Hermana SL", GrupoId = grupo }));
        await SeleccionarAsync(c, empresaB);

        (await c.GetFromJsonAsync<CuentasDto>($"/familias/{familia}/cuentas"))!.Cuentas.Should().BeEmpty("la familia es la misma, pero la cuenta es de la otra empresa");
        (await c.GetFromJsonAsync<List<DeFamiliaDto>>("/familias/cuentas"))!.Should().BeEmpty();
        await LeerAsync<CuentasDto>(await GuardarAsync(c, $"/familias/{familia}", new { Uso = "Ventas", Cuenta = "702" }));
        await SeleccionarAsync(c, empresaA);
        (await c.GetFromJsonAsync<CuentasDto>($"/familias/{familia}/cuentas"))!.Cuentas.Should().Equal(new CuentaDto("Ventas", null, "701"));
    }

    [Fact]
    public async Task Una_factura_con_articulos_de_familias_distintas_reparte_el_ingreso_entre_sus_cuentas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c);
        await FamiliaAsync(c, "Vinos", null, new { Uso = "Ventas", Cuenta = "70100001" });
        await FamiliaAsync(c, "Envases", null, new { Uso = "Ventas", Cuenta = "704" });
        var vino = await ArticuloAsync(c, "Vino", "Vinos");
        var caja = await ArticuloAsync(c, "Caja", "Envases");
        var suelto = await ArticuloAsync(c, "Varios", null);

        var factura = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = await ClienteAsync(c),
            Lineas = new object[]
            {
                new { ProductoId = vino, Cantidad = 10m, PrecioUnitario = 10m },
                new { ProductoId = caja, Cantidad = 5m, PrecioUnitario = 4m },
                new { ProductoId = suelto, Cantidad = 1m, PrecioUnitario = 30m },
            },
        }));

        var propuesta = await PropuestaAsync(c, factura.Id);
        propuesta.Impedimento.Should().BeNull();
        propuesta.TotalDebe.Should().Be(factura.Total).And.Be(propuesta.TotalHaber);
        propuesta.Apuntes.Single(a => a.CuentaCodigo == "70100001").Should().BeEquivalentTo(new { Haber = 100m, Motivo = "Familia «Vinos»", CuentaNueva = true });
        propuesta.Apuntes.Single(a => a.CuentaCodigo == "704").Haber.Should().Be(20m);
        propuesta.Apuntes.Single(a => a.CuentaCodigo == "705").Motivo.Should().Be("Cuenta general de ingresos");

        // Ver la propuesta no guarda nada: ni asientos ni cuentas.
        (await SaldosAsync(c)).Should().BeEmpty();
        (await c.GetFromJsonAsync<List<PlanDto>>("/contabilidad/cuentas"))!.Should().NotContain(x => x.Codigo == "70100001");

        var doc = (await PendientesAsync(c)).Single(p => p.OrigenId == factura.Id);
        (await c.PostAsJsonAsync("/contabilidad/pendientes/contabilizar", new { Ids = new[] { doc.Id } })).StatusCode.Should().Be(HttpStatusCode.OK);
        var saldos = await SaldosAsync(c);
        Saldo(saldos, "70100001").Should().Be(-100m);
        Saldo(saldos, "704").Should().Be(-20m);
        Saldo(saldos, "705").Should().Be(-30m);
        (await c.GetFromJsonAsync<List<PlanDto>>("/contabilidad/cuentas"))!.Single(x => x.Codigo == "70100001").Nombre.Should().Be("Ventas de productos terminados · Vinos");
        (await c.GetAsync(new Uri($"/contabilidad/pendientes/{doc.Id}/propuesta", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task La_propuesta_avisa_de_un_periodo_cerrado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c);
        var gasto = await IdAsync(await c.PostAsJsonAsync("/gastos", new { Concepto = "Gasto de enero", BaseImponible = 100m, CodigoIva = "IVA21", Fecha = $"{Ayudas.Hoy.Year}-01-10" }));
        (await c.PutAsJsonAsync("/contabilidad/bloqueo", new { Fecha = $"{Ayudas.Hoy.Year}-01-31" })).IsSuccessStatusCode.Should().BeTrue();

        var propuesta = await PropuestaAsync(c, gasto);
        propuesta.Impedimento.Should().Contain("cerrado");
        propuesta.Apuntes.Should().NotBeEmpty("se ve igual el asiento que saldría al cambiar la fecha de registro");
    }

    [Fact]
    public async Task La_cuenta_del_tipo_de_cliente_se_usa_se_renombra_con_el_tipo_y_cuenta_como_uso()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c);
        var tipo = await LeerAsync<TipoDto>(await c.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Intracomunitario", Ambito = "Cliente" }));
        var articulo = await ArticuloAsync(c, "Pimentón", null, new { Uso = "Ventas", Cuenta = "700" }, new { Uso = "Ventas", TipoTercero = "Intracomunitario", Cuenta = "70000007" });

        var uso = (await c.GetFromJsonAsync<UsoDto>($"/tipos-tercero/{tipo.Id}/uso"))!;
        uso.Otros.Should().ContainSingle(o => o.Origen == "cuenta_venta" && o.Cantidad == 1 && o.Descripcion == "cuenta de ventas de un artículo o familia");
        (await c.DeleteAsync(new Uri($"/tipos-tercero/{tipo.Id}", UriKind.Relative))).IsSuccessStatusCode.Should().BeFalse("una cuenta lo usa");

        await LeerAsync<TipoDto>(await c.PutAsJsonAsync($"/tipos-tercero/{tipo.Id}", new { Nombre = "Unión Europea", Ambito = "Cliente", Activo = true }));
        (await c.GetFromJsonAsync<CuentasDto>($"/productos/{articulo}/cuentas"))!.Cuentas.Should().Contain(new CuentaDto("Ventas", "Unión Europea", "70000007"));

        var factura = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = await ClienteAsync(c, "Unión Europea"),
            Lineas = new[] { new { ProductoId = articulo, Cantidad = 1m, PrecioUnitario = 50m } },
        }));
        (await PropuestaAsync(c, factura.Id)).Apuntes.Single(a => a.CuentaCodigo == "70000007").Motivo.Should().Be("Artículo «Pimentón», tipo «Unión Europea»");
    }

    [Fact]
    public async Task Una_rectificativa_que_devuelve_mercancia_va_a_la_cuenta_de_devoluciones()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c);
        var articulo = await ArticuloAsync(c, "Miel", null, new { Uso = "Ventas", Cuenta = "701" }, new { Uso = "DevolucionVentas", Cuenta = "708" });
        var factura = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = await ClienteAsync(c),
            Lineas = new[] { new { ProductoId = articulo, Cantidad = 10m, PrecioUnitario = 5m } },
        }));
        var rectificativa = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/facturas/{factura.Id}/rectificar", new
        {
            Motivo = "Devolución de 4 tarros",
            Lineas = new[] { new { ProductoId = articulo, Cantidad = 6m, PrecioUnitario = 5m } },
        }));

        var apuntes = (await PropuestaAsync(c, rectificativa.Id)).Apuntes;
        apuntes.Single(a => a.CuentaCodigo == "708").Should().BeEquivalentTo(new { Debe = 20m, Motivo = "Artículo «Miel», devoluciones" });
        apuntes.Should().NotContain(a => a.CuentaCodigo == "701");
    }

    [Fact]
    public async Task Con_albaranes_contabilizados_la_factura_deja_a_cero_la_4309_y_no_repite_el_ingreso()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c, albaranes: true, automatica: true);
        var vino = await ArticuloAsync(c, "Vino", null, new { Uso = "Ventas", Cuenta = "701" });
        var caja = await ArticuloAsync(c, "Caja", null, new { Uso = "Ventas", Cuenta = "704" });
        var pedido = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = await ClienteAsync(c),
            Lineas = new object[]
            {
                new { ProductoId = vino, Descripcion = "Vino", Cantidad = 3m, PrecioUnitario = 3.333m },
                new { ProductoId = caja, Descripcion = "Caja", Cantidad = 7m, PrecioUnitario = 1.115m },
                new { Descripcion = "Grabado", Cantidad = 1m, PrecioUnitario = 25m, CodigoIva = "IVA21" },
            },
        }));
        await c.PostAsync(new Uri($"/pedidos-venta/{pedido.Id}/confirmar", UriKind.Relative), null);
        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/entregar", new { Lineas = pedido.Lineas.Select(l => new { LineaPedidoId = l.Id, l.Cantidad }) }))
            .IsSuccessStatusCode.Should().BeTrue();

        var trasAlbaran = await SaldosAsync(c);
        Saldo(trasAlbaran, "701").Should().Be(-10m);
        Saldo(trasAlbaran, "704").Should().Be(-7.81m);
        Saldo(trasAlbaran, "705").Should().Be(-25m);
        Saldo(trasAlbaran, "4309").Should().Be(42.81m);

        await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { }));
        var tras = await SaldosAsync(c);
        Saldo(tras, "4309").Should().Be(0m);
        Saldo(tras, "701").Should().Be(-10m);
        Saldo(tras, "704").Should().Be(-7.81m);
        Saldo(tras, "705").Should().Be(-25m, "también lo que no es de un artículo se reconoció al entregarlo");
    }

    [Fact]
    public async Task La_factura_de_un_pedido_ya_recibido_regulariza_la_4009_y_cada_articulo_va_a_su_cuenta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c, albaranes: true, automatica: true);
        var proveedor = await IdAsync(await c.PostAsJsonAsync("/proveedores", new { Nombre = "Vidriera SL", NifFiscal = Ayudas.GenerarNif() }));
        (await c.PutAsJsonAsync($"/proveedores/{proveedor}/condiciones", new { CuentaGasto = "62900050" })).IsSuccessStatusCode.Should().BeTrue();
        var botella = await ArticuloAsync(c, "Botella", null, new { Uso = "Compras", Cuenta = "602" });
        var corcho = await ArticuloAsync(c, "Corcho", null);
        var pedido = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = proveedor,
            Lineas = new[] { new { ProductoId = botella, Descripcion = "Botella", Cantidad = 1000m, PrecioUnitario = 2m }, new { ProductoId = corcho, Descripcion = "Corcho", Cantidad = 1000m, PrecioUnitario = 0.5m } },
        }));
        (await c.PostAsync(new Uri($"/compras/pedidos/{pedido.Id}/confirmar", UriKind.Relative), null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", new { Lineas = pedido.Lineas.Select(l => new { LineaPedidoId = l.Id, l.Cantidad }) }))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        var trasAlbaran = await SaldosAsync(c);
        Saldo(trasAlbaran, "602").Should().Be(2000m);
        Saldo(trasAlbaran, "62900050").Should().Be(500m, "el corcho no tiene cuenta: va a la del proveedor");
        Saldo(trasAlbaran, "4009").Should().Be(-2500m);

        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { CodigoIva = "IVA21", PorcentajeIrpf = 0m })).StatusCode.Should().Be(HttpStatusCode.OK);
        var tras = await SaldosAsync(c);
        Saldo(tras, "4009").Should().Be(0m);
        Saldo(tras, "602").Should().Be(2000m);
        Saldo(tras, "62900050").Should().Be(500m);
        Saldo(tras, "400").Should().Be(-3025m);
    }

    [Fact]
    public async Task Un_gasto_repartido_por_articulos_que_espera_aprobacion_se_contabiliza_repartido_al_aprobarse()
    {
        var (c, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c);
        (await c.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Gasto", UmbralImporte = 1000m, Activa = true })).StatusCode.Should().Be(HttpStatusCode.OK);
        var botella = await ArticuloAsync(c, "Botella", null, new { Uso = "Compras", Cuenta = "602" });
        var gasto = await IdAsync(await c.PostAsJsonAsync("/gastos", new
        {
            Concepto = "Botellas y portes", CodigoIva = "IVA21",
            Lineas = new object[] { new { ProductoId = botella, Cantidad = 1000m, PrecioUnitario = 2m }, new { Descripcion = "Portes", Cantidad = 1m, PrecioUnitario = 100m } },
        }));
        (await PendientesAsync(c)).Should().BeEmpty("sin aprobar no se contabiliza");

        var solicitud = (await c.GetFromJsonAsync<List<SolicitudDto>>("/aprobaciones/solicitudes?estado=Pendiente"))!.Single(x => x.DocumentoId == gasto);
        var email = $"aprueba{Guid.NewGuid():N}@ejemplo.com";
        var invitado = await LeerAsync<InvitarDto>(await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Jefa", Rol = "propietario" }));
        var c2 = _fabrica.CreateClient();
        (await c2.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.EnlaceContrasena, NuevaContrasena = "contrasena123" })).IsSuccessStatusCode.Should().BeTrue();
        var login = await LeerAsync<TokenDto>(await c2.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }));
        c2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        await SeleccionarAsync(c2, empresaId);
        (await c2.PostAsync(new Uri($"/aprobaciones/solicitudes/{solicitud.Id}/aprobar", UriKind.Relative), null)).IsSuccessStatusCode.Should().BeTrue();

        var apuntes = (await PropuestaAsync(c, gasto)).Apuntes;
        apuntes.Single(a => a.CuentaCodigo == "602").Debe.Should().Be(2000m);
        apuntes.Single(a => a.CuentaCodigo == "629").Debe.Should().Be(100m);
    }

    [Fact]
    public async Task El_IGIC_de_la_factura_va_a_la_4777()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ModoCompletoAsync(c);
        (await c.PostAsJsonAsync("/tipos-iva/canarias", new { })).IsSuccessStatusCode.Should().BeTrue();
        var factura = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = await ClienteAsync(c),
            Lineas = new object[]
            {
                new { Descripcion = "Plátano", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IGIC7" },
                new { Descripcion = "Asesoría", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IVA21" },
            },
        }));

        var apuntes = (await PropuestaAsync(c, factura.Id)).Apuntes;
        apuntes.Single(a => a.CuentaCodigo == "4777").Haber.Should().Be(7m);
        apuntes.Single(a => a.CuentaCodigo == "477").Haber.Should().Be(21m);
    }

    [Fact]
    public async Task Una_factura_de_compra_no_admite_lineas_que_no_suman_su_total()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var r = await c.PostAsJsonAsync("/gastos", new { Concepto = "Compra", CodigoIva = "IVA21", TotalFactura = 121m, Lineas = new[] { new { Descripcion = "Cajas", Cantidad = 1m, PrecioUnitario = 60m } } });
        (await ErrorAsync(r)).Should().Be("gasto.total_no_cuadra");
    }
}
