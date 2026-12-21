using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Regularización de existencias: valoración del almacén a una fecha, asiento de variación por la cuenta de cada artículo,
/// anulación y su encaje con el cierre (A3c1). Todo pasa en el ejercicio anterior, para que ninguna fecha sea futura.
/// </summary>
public sealed class ExistenciasContablesEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private static readonly int Anio = DateTime.UtcNow.Year - 1;

    private readonly FabricaApiPruebas _fabrica;

    public ExistenciasContablesEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Title, string? Codigo);
    private sealed record LineaDto(string Cuenta, string Nombre, string CuentaVariacion, string NombreVariacion, decimal Inicial, decimal Calculado, decimal Final, int Articulos);
    private sealed record ArticuloDto(Guid ProductoId, string Nombre, decimal Cantidad, decimal CosteUnitario, decimal Valor, string Cuenta);
    private sealed record PrevisionDto(string Metodo, decimal Inicial, decimal Final, List<LineaDto> Lineas, List<ArticuloDto> Articulos, List<string> Avisos, string? Impedimento);
    private sealed record ResumenDto(Guid Id, DateOnly Fecha, string Metodo, decimal Inicial, decimal Final, string Estado, int AsientoNumero, int? AnulacionNumero);
    private sealed record DetalleDto(ResumenDto Regularizacion, List<LineaDto> Lineas, List<ArticuloDto> Articulos);
    private sealed record ApunteDto(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoDto(string Origen, DateOnly Fecha, int Numero, List<ApunteDto> Apuntes);
    private sealed record CuentaDto(string Codigo, string Nombre);
    private sealed record EpigrafeDto(string Concepto, decimal Importe);
    private sealed record PyGDto(List<EpigrafeDto> Explotacion, decimal ResultadoEjercicio);
    private sealed record BalanceDto(bool Cuadra);
    private sealed record AnualesDto(BalanceDto Balance, PyGDto PerdidasGanancias);
    private sealed record LineaValoracionDto(Guid ProductoId, decimal Cantidad, decimal CosteUnitario, decimal Valor);
    private sealed record ValoracionDto(decimal ValorTotal, List<LineaValoracionDto> Lineas, DateOnly Fecha);
    private sealed record InvitarDto(string? EnlaceContrasena);
    private sealed record TokenDto(string Token);

    private static string Dia(int mes, int dia, int? anio = null) => new DateOnly(anio ?? Anio, mes, dia).ToString("yyyy-MM-dd");

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> IdAsync(HttpResponseMessage r) => (await LeerAsync<IdDto>(r)).Id;

    private static async Task<string?> ErrorAsync(HttpResponseMessage r, HttpStatusCode estado = HttpStatusCode.Conflict)
    {
        r.StatusCode.Should().Be(estado, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo;
    }

    /// <summary>Empresa en modo Completo con un almacén y el método de valoración pedido.</summary>
    private async Task<(HttpClient C, Guid Empresa, Guid Almacen)> EmpresaAsync(string metodo = "Pmp", string modo = "Completo")
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = modo })).IsSuccessStatusCode.Should().BeTrue();
        (await c.PutAsJsonAsync("/empresas/actual/metodo-valoracion", new { MetodoValoracion = metodo })).IsSuccessStatusCode.Should().BeTrue();
        return (c, empresa, await IdAsync(await c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "GEN", Nombre = "General" })));
    }

    private static async Task<Guid> ArticuloAsync(HttpClient c, string nombre, string clase = "Mercaderia", string? familia = null, decimal coste = 0m, params object[] cuentas)
    {
        var id = await IdAsync(await c.PostAsJsonAsync("/productos", new { Nombre = nombre, Clase = clase, PrecioUnitario = 10m, PrecioCompra = coste, CodigoIva = "IVA21", Familia = familia, ControlarStock = true }));
        if (cuentas.Length > 0)
        {
            (await c.PutAsJsonAsync($"/productos/{id}/cuentas", new { Cuentas = cuentas })).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        return id;
    }

    private static async Task MoverAsync(HttpClient c, string que, Guid producto, Guid almacen, decimal cantidad, string fecha, decimal? coste = null) =>
        (await c.PostAsJsonAsync($"/inventario/{que}", new { ProductoId = producto, AlmacenId = almacen, Cantidad = cantidad, Fecha = fecha, CosteUnitario = coste }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

    private static async Task<PrevisionDto> PreverAsync(HttpClient c, string fecha) => (await c.GetFromJsonAsync<PrevisionDto>($"/contabilidad/existencias?fecha={fecha}"))!;

    private static Task<HttpResponseMessage> RegularizarAsync(HttpClient c, string fecha, params object[] ajustes) =>
        c.PostAsJsonAsync("/contabilidad/existencias", new { Fecha = fecha, Ajustes = ajustes });

    private static Task<HttpResponseMessage> AnularAsync(HttpClient c, Guid id) =>
        c.PostAsync(new Uri($"/contabilidad/existencias/regularizaciones/{id}/anular", UriKind.Relative), null);

    private static async Task<Dictionary<string, decimal>> SaldosAsync(HttpClient c, int? anio = null)
    {
        var diario = (await c.GetFromJsonAsync<List<AsientoDto>>($"/contabilidad/diario?ejercicio={anio ?? Anio}"))!;
        diario.Where(a => a.Apuntes.Sum(x => x.Debe) != a.Apuntes.Sum(x => x.Haber)).Should().BeEmpty();
        return diario.SelectMany(a => a.Apuntes).GroupBy(a => a.CuentaCodigo).ToDictionary(g => g.Key, g => g.Sum(a => a.Debe - a.Haber));
    }

    [Fact]
    public async Task Lleva_cada_cuenta_de_existencias_a_lo_que_vale_el_almacen_en_cada_fecha()
    {
        var (c, _, almacen) = await EmpresaAsync();
        var vinos = await IdAsync(await c.PostAsJsonAsync("/familias", new { Nombre = "Vinos" }));
        (await c.PutAsJsonAsync($"/familias/{vinos}/cuentas", new { Cuentas = new[] { new { Uso = "Existencias", Cuenta = "30000001" } } })).StatusCode.Should().Be(HttpStatusCode.OK);
        var vino = await ArticuloAsync(c, "Vino", familia: "Vinos");
        var uva = await ArticuloAsync(c, "Uva", "MateriaPrima");
        await MoverAsync(c, "entrada", vino, almacen, 100m, Dia(1, 10), 2m);
        await MoverAsync(c, "salida", vino, almacen, 40m, Dia(6, 1));
        await MoverAsync(c, "entrada", vino, almacen, 50m, Dia(7, 15), 3m);
        await MoverAsync(c, "entrada", uva, almacen, 10m, Dia(1, 10), 5m);

        var junio = await PreverAsync(c, Dia(6, 30));
        (junio.Metodo, junio.Inicial, junio.Final, junio.Impedimento).Should().Be(("Pmp", 0m, 170m, null));
        junio.Lineas.Should().Equal(
            new LineaDto("30000001", "Mercaderías A", "610", "Variación de existencias de mercaderías", 0m, 120m, 120m, 1),
            new LineaDto("310", "Materias primas A", "611", "Variación de existencias de materias primas", 0m, 50m, 50m, 1));
        junio.Articulos.Should().Contain(new ArticuloDto(vino, "Vino", 60m, 2m, 120m, "30000001"));
        (await SaldosAsync(c)).Should().BeEmpty("mirar la previsión no contabiliza nada");

        var primera = await LeerAsync<DetalleDto>(await RegularizarAsync(c, Dia(6, 30)));
        primera.Regularizacion.Should().Be(primera.Regularizacion with { Metodo = "Pmp", Inicial = 0m, Final = 170m, Estado = "Contabilizada", AnulacionNumero = null });
        primera.Lineas.Should().Equal(junio.Lineas);
        primera.Articulos.Should().Equal(junio.Articulos);
        (await SaldosAsync(c)).Should().Equal(new Dictionary<string, decimal> { ["30000001"] = 120m, ["610"] = -120m, ["310"] = 50m, ["611"] = -50m });
        (await c.GetFromJsonAsync<List<CuentaDto>>("/contabilidad/cuentas"))!.Should().Contain(new CuentaDto("30000001", "Mercaderías A"), "las cuentas que faltan se dan de alta");

        // A 31/12: 60 a 2 y 50 a 3 son 110 a 2,4545 = 270. Se da de baja lo de junio y de alta lo de diciembre.
        var diciembre = await PreverAsync(c, Dia(12, 31));
        diciembre.Lineas.Single(l => l.Cuenta == "30000001").Should().Be(new LineaDto("30000001", "Mercaderías A", "610", "Variación de existencias de mercaderías", 120m, 270m, 270m, 1));
        var segunda = await LeerAsync<DetalleDto>(await RegularizarAsync(c, Dia(12, 31)));
        (await SaldosAsync(c)).Should().Equal(new Dictionary<string, decimal> { ["30000001"] = 270m, ["610"] = -270m, ["310"] = 50m, ["611"] = -50m });

        // Solo se anula la última, a su misma fecha; después se puede repetir.
        (await ErrorAsync(await RegularizarAsync(c, Dia(12, 31)))).Should().Be("existencias.fecha_anterior");
        (await PreverAsync(c, Dia(9, 30))).Impedimento.Should().Contain("regularización posterior");
        (await ErrorAsync(await AnularAsync(c, primera.Regularizacion.Id))).Should().Be("existencias.hay_posterior");
        var anulada = await LeerAsync<DetalleDto>(await AnularAsync(c, segunda.Regularizacion.Id));
        (anulada.Regularizacion.Estado, anulada.Regularizacion.AnulacionNumero).Should().Be(("Anulada", 3));
        (await SaldosAsync(c))["30000001"].Should().Be(120m);
        (await ErrorAsync(await AnularAsync(c, segunda.Regularizacion.Id))).Should().Be("existencias.ya_anulada");
        await LeerAsync<DetalleDto>(await RegularizarAsync(c, Dia(12, 31)));

        var historico = (await c.GetFromJsonAsync<List<ResumenDto>>("/contabilidad/existencias/regularizaciones"))!;
        historico.Select(r => (r.Fecha, r.Estado)).Should().Equal(
            (new DateOnly(Anio, 12, 31), "Contabilizada"), (new DateOnly(Anio, 12, 31), "Anulada"), (new DateOnly(Anio, 6, 30), "Contabilizada"));
        (await LeerAsync<DetalleDto>(await c.GetAsync(new Uri($"/contabilidad/existencias/regularizaciones/{primera.Regularizacion.Id}", UriKind.Relative))))
            .Articulos.Should().Contain(new ArticuloDto(vino, "Vino", 60m, 2m, 120m, "30000001"), "guarda con qué se calculó");
    }

    [Fact]
    public async Task El_saldo_inicial_sale_de_la_apertura_y_el_cierre_no_lo_estropea()
    {
        var (c, _, almacen) = await EmpresaAsync("Fifo");
        (await c.PostAsJsonAsync("/contabilidad/saldos-iniciales", new
        {
            Fecha = Dia(1, 1), Lineas = new[] { new { CuentaCodigo = "300", Debe = 700m, Haber = 0m }, new { CuentaCodigo = "100", Debe = 0m, Haber = 700m } },
        })).IsSuccessStatusCode.Should().BeTrue();
        var aceite = await ArticuloAsync(c, "Aceite");
        await MoverAsync(c, "entrada", aceite, almacen, 100m, Dia(2, 1), 4m);
        await MoverAsync(c, "salida", aceite, almacen, 30m, Dia(3, 1));
        await MoverAsync(c, "entrada", aceite, almacen, 10m, Dia(4, 1), 6m);

        // Quedan 70 a 4 y 10 a 6.
        (await PreverAsync(c, Dia(12, 31))).Lineas.Should().Equal(new LineaDto("300", "Mercaderías A", "610", "Variación de existencias de mercaderías", 700m, 340m, 340m, 1));
        var regularizacion = await LeerAsync<DetalleDto>(await RegularizarAsync(c, Dia(12, 31)));
        var saldos = await SaldosAsync(c);
        (saldos["300"], saldos["610"]).Should().Be((340m, 360m), "hay menos existencias que al empezar: es más gasto");
        var anuales = (await c.GetFromJsonAsync<AnualesDto>($"/contabilidad/cuentas-anuales?ejercicio={Anio}"))!;
        anuales.Balance.Cuadra.Should().BeTrue();
        anuales.PerdidasGanancias.Explotacion.Single(e => e.Concepto.Contains("Aprovisionamientos")).Importe.Should().Be(-360m);

        (await c.PostAsync(new Uri($"/contabilidad/cierre?ejercicio={Anio}", UriKind.Relative), null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await PreverAsync(c, Dia(12, 31))).Should().BeEquivalentTo(new { Inicial = 340m, Final = 340m }, "el asiento de cierre no cuenta");
        (await ErrorAsync(await AnularAsync(c, regularizacion.Regularizacion.Id))).Should().Be("asiento.ejercicio_cerrado");

        // En el ejercicio siguiente parte de la apertura.
        var hoy = await PreverAsync(c, Dia(1, 1, Anio + 1));
        (hoy.Inicial, hoy.Final, hoy.Impedimento).Should().Be((340m, 340m, null));
    }

    [Fact]
    public async Task Lo_que_no_se_lleva_por_almacen_se_pone_a_mano()
    {
        var (c, _, almacen) = await EmpresaAsync("Estandar");
        var queso = await ArticuloAsync(c, "Queso", "ProductoTerminado", coste: 8m);
        await MoverAsync(c, "entrada", queso, almacen, 10m, Dia(5, 1));

        (await ErrorAsync(await RegularizarAsync(c, Dia(6, 30), new { Cuenta = "390", Final = 5m }), HttpStatusCode.BadRequest)).Should().Be("existencias.cuenta_no_valida");
        (await ErrorAsync(await RegularizarAsync(c, Dia(6, 30), new { Cuenta = "300", Final = -5m }), HttpStatusCode.BadRequest)).Should().Be("existencias.final_negativo");
        (await ErrorAsync(await RegularizarAsync(c, Dia(6, 30), new { Cuenta = "300", Final = 5m }, new { Cuenta = " 300 ", Final = 6m }), HttpStatusCode.BadRequest))
            .Should().Be("existencias.cuenta_repetida");

        var r = await LeerAsync<DetalleDto>(await RegularizarAsync(c, Dia(6, 30), new { Cuenta = "321", Final = 250.555m }, new { Cuenta = "350", Final = 75m }));

        r.Lineas.Select(l => (l.Cuenta, l.CuentaVariacion, l.Calculado, l.Final)).Should().Equal(("321", "612", 0m, 250.56m), ("350", "712", 80m, 75m));
        // Lo fabricado va a su epígrafe de la cuenta de resultados, no con las compras.
        var pyg = (await c.GetFromJsonAsync<AnualesDto>($"/contabilidad/cuentas-anuales?ejercicio={Anio}"))!.PerdidasGanancias;
        pyg.Explotacion.Single(e => e.Concepto.Contains("productos terminados")).Importe.Should().Be(75m);
        pyg.ResultadoEjercicio.Should().Be(325.56m);

        // Al agotarse, la cuenta que quedó en libros vuelve a salir para darla de baja.
        await MoverAsync(c, "salida", queso, almacen, 10m, Dia(7, 1));
        (await PreverAsync(c, Dia(12, 31))).Lineas.Select(l => (l.Cuenta, l.CuentaVariacion, l.Inicial, l.Final)).Should()
            .Equal(("321", "612", 250.56m, 0m), ("350", "712", 75m, 0m));
    }

    [Fact]
    public async Task Avisa_de_lo_que_no_se_puede_valorar()
    {
        var (c, _, almacen) = await EmpresaAsync("Estandar");
        await MoverAsync(c, "entrada", await ArticuloAsync(c, "Muestra"), almacen, 3m, Dia(5, 1));
        await MoverAsync(c, "entrada", await ArticuloAsync(c, "Con su cuenta", coste: 2m, cuentas: [new { Uso = "VariacionExistencias", Cuenta = "61000001" }]), almacen, 3m, Dia(5, 1));
        await MoverAsync(c, "entrada", await ArticuloAsync(c, "Sin cuenta", coste: 5m), almacen, 3m, Dia(5, 1));
        var agotado = await ArticuloAsync(c, "Agotado", coste: 9m);
        var cliente = await IdAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente", NifFiscal = Ayudas.GenerarNif() }));
        (await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = agotado, Cantidad = 2m, PrecioUnitario = 10m } } })).IsSuccessStatusCode.Should().BeTrue();

        var hoy = await PreverAsync(c, Dia(DateTime.UtcNow.Month, DateTime.UtcNow.Day, DateTime.UtcNow.Year));

        hoy.Lineas.Should().ContainSingle().Which.Should().Be(new LineaDto("300", "Mercaderías A", "610", "Variación de existencias de mercaderías", 0m, 21m, 21m, 4));
        hoy.Articulos.Single(a => a.Nombre == "Agotado").Should().Be(new ArticuloDto(agotado, "Agotado", -2m, 9m, 0m, "300"));
        hoy.Avisos.Should().Equal(
            "Los artículos de la cuenta 300 tienen distintas cuentas de variación (610, 61000001): se usa la 610, la de más importe.",
            "1 artículo con stock negativo: no se valora (Agotado).",
            "1 artículo sin coste: vale 0 (Muestra).");
    }

    [Fact]
    public async Task No_deja_regularizar_donde_no_toca()
    {
        var (c, _, almacen) = await EmpresaAsync(modo: "Simple");
        (await PreverAsync(c, Dia(6, 30))).Impedimento.Should().Contain("modo Simple");
        (await ErrorAsync(await RegularizarAsync(c, Dia(6, 30)))).Should().Be("existencias.modo_simple");

        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).IsSuccessStatusCode.Should().BeTrue();
        (await PreverAsync(c, Dia(6, 30))).Impedimento.Should().Contain("No hay existencias que regularizar");
        (await ErrorAsync(await RegularizarAsync(c, Dia(6, 30)), HttpStatusCode.BadRequest)).Should().Be("existencias.sin_existencias");

        await MoverAsync(c, "entrada", await ArticuloAsync(c, "Pan"), almacen, 3m, Dia(5, 1), 1m);
        (await ErrorAsync(await RegularizarAsync(c, DateOnly.FromDateTime(DateTime.UtcNow.AddDays(3)).ToString("yyyy-MM-dd")), HttpStatusCode.BadRequest)).Should().Be("existencias.fecha_futura");
        (await c.PutAsJsonAsync("/contabilidad/bloqueo", new { Fecha = Dia(6, 30) })).IsSuccessStatusCode.Should().BeTrue();
        (await ErrorAsync(await RegularizarAsync(c, Dia(6, 30)))).Should().Be("periodo.bloqueado");
        (await PreverAsync(c, Dia(6, 30))).Impedimento.Should().Contain("cerrado hasta el");

        var suya = await LeerAsync<DetalleDto>(await RegularizarAsync(c, Dia(7, 31)));
        (await c.PutAsJsonAsync("/contabilidad/bloqueo", new { Fecha = Dia(7, 31) })).IsSuccessStatusCode.Should().BeTrue();
        (await ErrorAsync(await AnularAsync(c, suya.Regularizacion.Id))).Should().Be("periodo.bloqueado");
        (await ErrorAsync(await AnularAsync(c, Guid.NewGuid()), HttpStatusCode.NotFound)).Should().Be("existencias.no_encontrada");
    }

    [Fact]
    public async Task Cada_empresa_ve_lo_suyo_y_quien_solo_lee_no_contabiliza()
    {
        var (c, empresa, almacen) = await EmpresaAsync();
        await MoverAsync(c, "entrada", await ArticuloAsync(c, "Pan"), almacen, 3m, Dia(5, 1), 1m);
        var suya = await LeerAsync<DetalleDto>(await RegularizarAsync(c, Dia(6, 30)));

        var (otra, _, _) = await EmpresaAsync();
        (await otra.GetFromJsonAsync<List<ResumenDto>>("/contabilidad/existencias/regularizaciones")).Should().BeEmpty();
        (await ErrorAsync(await otra.GetAsync(new Uri($"/contabilidad/existencias/regularizaciones/{suya.Regularizacion.Id}", UriKind.Relative)), HttpStatusCode.NotFound))
            .Should().Be("existencias.no_encontrada");

        var email = $"lee{Guid.NewGuid():N}@ejemplo.com";
        var invitado = await LeerAsync<InvitarDto>(await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Lee", Rol = "solo_lectura" }));
        var lector = _fabrica.CreateClient();
        (await lector.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.EnlaceContrasena, NuevaContrasena = "contrasena123" })).IsSuccessStatusCode.Should().BeTrue();
        var login = await LeerAsync<TokenDto>(await lector.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }));
        lector.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login.Token);
        var token = await LeerAsync<TokenDto>(await lector.PostAsync(new Uri($"/empresas/{empresa}/seleccionar", UriKind.Relative), null));
        lector.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token.Token);
        (await RegularizarAsync(lector, Dia(12, 31))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await AnularAsync(lector, suya.Regularizacion.Id)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await lector.GetAsync(new Uri($"/contabilidad/existencias?fecha={Dia(12, 31)}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task La_valoracion_del_almacen_se_puede_pedir_a_una_fecha()
    {
        var (c, _, almacen) = await EmpresaAsync();
        var otro = await IdAsync(await c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = "TIE", Nombre = "Tienda" }));
        var pan = await ArticuloAsync(c, "Pan", coste: 9m);
        await MoverAsync(c, "entrada", pan, almacen, 100m, Dia(1, 10), 2m);
        await MoverAsync(c, "salida", pan, almacen, 80m, Dia(2, 10));
        await MoverAsync(c, "entrada", pan, almacen, 20m, Dia(3, 10), 4m);
        (await c.PostAsJsonAsync("/inventario/traspaso", new { ProductoId = pan, Cantidad = 5m, AlmacenOrigenId = almacen, AlmacenDestinoId = otro, Fecha = Dia(3, 11) })).StatusCode.Should().Be(HttpStatusCode.OK);

        async Task<LineaValoracionDto?> En(string? fecha) =>
            (await c.GetFromJsonAsync<ValoracionDto>("/inventario/valoracion" + (fecha is null ? "" : $"?fecha={fecha}")))!.Lineas.SingleOrDefault(l => l.ProductoId == pan);

        (await En(Dia(1, 1))).Should().BeNull();
        (await En(Dia(1, 31))).Should().Be(new LineaValoracionDto(pan, 100m, 2m, 200m));
        (await En(Dia(2, 28))).Should().Be(new LineaValoracionDto(pan, 20m, 2m, 40m));
        // (20×2 + 20×4) / 40: el medio de lo que quedaba, no el de todas las compras. El traspaso no cambia nada.
        (await En(Dia(3, 31))).Should().Be(new LineaValoracionDto(pan, 40m, 3m, 120m));
        (await En(null)).Should().Be(new LineaValoracionDto(pan, 40m, 3m, 120m));
    }

    [Fact]
    public async Task Las_cuentas_de_existencias_se_guardan_sin_tipo_y_se_heredan()
    {
        var (c, _, _) = await EmpresaAsync();
        var familia = await IdAsync(await c.PostAsJsonAsync("/familias", new { Nombre = "Quesos" }));
        Task<HttpResponseMessage> Guardar(params object[] cuentas) => c.PutAsJsonAsync($"/familias/{familia}/cuentas", new { Cuentas = cuentas });

        (await ErrorAsync(await Guardar(new { Uso = "Existencias", Cuenta = "600" }), HttpStatusCode.BadRequest)).Should().Be("cuenta_articulo.grupo_no_valido");
        (await ErrorAsync(await Guardar(new { Uso = "VariacionExistencias", Cuenta = "710", TipoTercero = "Mayorista" }), HttpStatusCode.BadRequest)).Should().Be("cuenta_articulo.sin_tipo");
        (await Guardar(new { Uso = "Existencias", Cuenta = "350" }, new { Uso = "VariacionExistencias", Cuenta = "712" })).StatusCode.Should().Be(HttpStatusCode.OK);

        var queso = await ArticuloAsync(c, "Queso", familia: "Quesos");
        var json = await c.GetStringAsync(new Uri($"/productos/{queso}/cuentas", UriKind.Relative));
        json.Should().Contain("\"uso\":\"Existencias\",\"tipoTercero\":null,\"cuenta\":\"350\"").And.Contain("\"uso\":\"VariacionExistencias\"");
    }
}
