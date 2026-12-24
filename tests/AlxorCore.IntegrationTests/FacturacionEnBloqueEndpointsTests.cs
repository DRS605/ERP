using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Preparar y emitir de una vez las facturas de todos los albaranes pendientes, como pide la ficha de cada cliente.</summary>
public sealed class FacturacionEnBloqueEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FacturacionEnBloqueEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record InvitadoDto(string EnlaceContrasena);
    private sealed record TokenDto(string Token);
    private sealed record LineaDocumentoDto(Guid Id, string Descripcion, decimal Cantidad);
    private sealed record PedidoDto(Guid Id, string NumeroCompleto, string Estado, List<LineaDocumentoDto> Lineas);
    private sealed record AlbaranDto(Guid Id, string NumeroCompleto, DateOnly Fecha, string Estado);
    private sealed record VencimientoDto(int Numero, DateOnly Fecha, decimal Importe);
    private sealed record PrevistaDto(string? Serie, decimal Base, decimal Iva, decimal Total, string? FormaPago, List<VencimientoDto> Vencimientos, string? AvisoRiesgo);
    private sealed record AlbaranPropuestoDto(Guid Id, string NumeroCompleto, decimal Base, bool Parte);
    private sealed record PropuestaFacturaDto(string Clave, Guid ClienteId, string ClienteNombre, string? Detalle, DateOnly PeriodoDesde, DateOnly PeriodoHasta, bool PeriodoTerminado,
        List<AlbaranPropuestoDto> Albaranes, PrevistaDto? Factura, string? Impedimento, string? CodigoImpedimento, List<string> Avisos, System.Text.Json.JsonElement? Peticion);
    private sealed record FueraDto(Guid Id, string NumeroCompleto, string Motivo, bool Elegido);
    private sealed record PropuestaDto(DateOnly FechaEmision, List<PropuestaFacturaDto> Facturas, List<FueraDto> Fuera, int SinPreparar, List<string> Avisos);
    private sealed record HechaDto(Guid? FacturaId, string? NumeroCompleto, decimal? Total, string? AvisoRiesgo, string? Error, string? CodigoError);
    private sealed record LineaFacturaDto(string Descripcion, decimal Base, string? AlbaranNumero);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, DateOnly FechaEmision, DateOnly FechaOperacion, decimal BaseImponible, decimal Total, string? ComercialNombre, List<LineaFacturaDto> Lineas);
    private sealed record ClienteDto(Guid Id, string AgrupacionFactura, string PeriodicidadFactura);

    private static readonly DateOnly Mes = new DateOnly(Ayudas.Hoy.Year, Ayudas.Hoy.Month, 1).AddMonths(-1);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo.Should().Be(codigo);
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static Task<Guid> ClienteAsync(HttpClient c, string nombre, string agrupacion = "TodoJunto", string periodicidad = "Mensual", decimal? limite = null, Guid? zona = null, string? tipo = null) =>
        CrearAsync(c, "/clientes", new
        {
            Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Calle = "Calle Mayor 3", CodigoPostal = "46001", Poblacion = "Valencia", Provincia = "Valencia",
            AgrupacionFactura = agrupacion, PeriodicidadFactura = periodicidad, LimiteRiesgo = limite, ZonaRepartoId = zona, Tipo = tipo,
        });

    private static async Task<AlbaranDto> AlbaranAsync(HttpClient c, Guid cliente, DateOnly fecha, decimal precio, object? cabecera = null, object[]? lineas = null)
    {
        var cuerpo = new Dictionary<string, object?>
        {
            ["clienteId"] = cliente, ["fecha"] = fecha, ["lineas"] = lineas ?? [new { Descripcion = "Naranja", Cantidad = 1m, PrecioUnitario = precio, CodigoIva = "IVA21" }],
        };
        foreach (var p in cabecera?.GetType().GetProperties() ?? [])
        {
            cuerpo[p.Name] = p.GetValue(cabecera);
        }

        return await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync("/albaranes-venta", cuerpo));
    }

    private static async Task<PropuestaDto> PrepararAsync(HttpClient c, object? filtros = null) =>
        await LeerAsync<PropuestaDto>(await c.PostAsJsonAsync("/albaranes-venta/facturacion/propuesta", filtros ?? new { }));

    private static async Task<List<HechaDto>> EmitirAsync(HttpClient c, IEnumerable<PropuestaFacturaDto> facturas) =>
        await LeerAsync<List<HechaDto>>(await c.PostAsJsonAsync("/albaranes-venta/facturacion", facturas.Select(f => f.Peticion)));

    private static async Task<FacturaDto> FacturaAsync(HttpClient c, Guid? id) => (await c.GetFromJsonAsync<FacturaDto>($"/facturas/{id}"))!;

    private static IEnumerable<string> Numeros(PropuestaFacturaDto f) => f.Albaranes.Select(a => a.NumeroCompleto);

    [Fact]
    public async Task Los_albaranes_elegidos_a_mano_se_reparten_en_facturas_sin_mirar_cada_cuanto_se_le_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c, "Semanal SL", periodicidad: "Semanal");
        var (uno, dos) = (await AlbaranAsync(c, cliente, Mes.AddDays(1), 10m), await AlbaranAsync(c, cliente, Mes.AddDays(20), 20m));
        var otroMes = await AlbaranAsync(c, cliente, Ayudas.Hoy, 40m);
        await AlbaranAsync(c, cliente, Mes.AddDays(1), 80m);

        async Task<PropuestaDto> DeAsync(string? agrupacion, DateOnly? fecha = null, params Guid[] ids) =>
            await PrepararAsync(c, new { ClienteId = cliente, AlbaranIds = ids, Agrupacion = agrupacion, FechaEmision = fecha });
        (await PrepararAsync(c)).Facturas.Select(f => f.Factura!.Base).Should().Equal([90m, 20m, 40m], "por su ficha, una por semana");
        (await DeAsync(null, null, uno.Id, dos.Id)).Facturas.Should().ContainSingle().Which.Factura!.Base.Should().Be(30m);
        (await DeAsync("PorAlbaran", null, uno.Id, dos.Id)).Facturas.Select(f => f.Factura!.Base).Should().Equal(10m, 20m);
        (await DeAsync(null, null, uno.Id, otroMes.Id)).Facturas.Select(f => f.Factura!.Base).Should().Equal([10m, 40m], "una factura no reúne dos meses");

        var antes = await DeAsync(null, Mes.AddDays(10), uno.Id, dos.Id);
        antes.Facturas.Single().Albaranes.Select(a => a.Id).Should().Equal(uno.Id);
        (antes.Fuera.Single().Id, antes.Fuera.Single().Motivo).Should().Be((dos.Id, "Se entregó después de la fecha de las facturas."));
    }

    [Fact]
    public async Task Con_muchos_clientes_se_calculan_por_partes_y_cada_uno_conserva_lo_suyo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var esperadas = new List<(string Cliente, string Albaran, decimal Base)>();
        for (var i = 1; i <= 24; i++)
        {
            // Uno de cada cuatro lleva dos facturas: las partes salen desiguales.
            var nombre = $"Cliente {i:00} SL";
            var cliente = await ClienteAsync(c, nombre, i % 4 == 0 ? "PorAlbaran" : "TodoJunto");
            for (var n = 0; n < (i % 4 == 0 ? 2 : 1); n++)
            {
                esperadas.Add((nombre, (await AlbaranAsync(c, cliente, Mes.AddDays(n), i + n)).NumeroCompleto, i + n));
            }
        }

        var p = await PrepararAsync(c);

        p.Facturas.Select(f => (f.ClienteNombre, Numeros(f).Single(), f.Factura!.Base)).Should().Equal(esperadas);
        var hechas = (await EmitirAsync(c, p.Facturas.Take(25))).Concat(await EmitirAsync(c, p.Facturas.Skip(25))).ToList();
        hechas.Should().HaveCount(30).And.OnlyContain(h => h.Error == null);
        hechas.Select(h => h.Total).Should().Equal(p.Facturas.Select(f => (decimal?)f.Factura!.Total));
    }

    [Fact]
    public async Task Cada_cliente_se_factura_como_dice_su_ficha_y_sale_lo_que_se_ha_ensenado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var juntos = await ClienteAsync(c, "A Todo junto SL");
        (await c.GetFromJsonAsync<ClienteDto>($"/clientes/{juntos}"))!.Should().Be(new ClienteDto(juntos, "TodoJunto", "Mensual"));
        var direccion = await ClienteAsync(c, "B Por tienda SL", "PorDireccion");
        var referencia = await ClienteAsync(c, "C Por referencia SL", "PorReferencia");
        var suelto = await ClienteAsync(c, "D Por albarán SL", "PorAlbaran");
        var quincena = await ClienteAsync(c, "E Quincenal SL", periodicidad: "Quincenal");

        var a1 = await AlbaranAsync(c, juntos, Mes.AddDays(2), 10m);
        var a2 = await AlbaranAsync(c, juntos, Mes.AddDays(19), 20m);
        var antes = await AlbaranAsync(c, juntos, Mes.AddDays(-3), 5m);
        var b1 = await AlbaranAsync(c, direccion, Mes, 1m, new { DireccionEnvio = "Tienda Norte" });
        var b2 = await AlbaranAsync(c, direccion, Mes.AddDays(1), 2m, new { DireccionEnvio = "Tienda Sur" });
        var b3 = await AlbaranAsync(c, direccion, Mes.AddDays(2), 3m, new { DireccionEnvio = "tienda norte" });
        var c1 = await AlbaranAsync(c, referencia, Mes, 1m, new { Referencia = "Obra 7" });
        var c2 = await AlbaranAsync(c, referencia, Mes, 2m);
        var d1 = await AlbaranAsync(c, suelto, Mes, 1m);
        var d2 = await AlbaranAsync(c, suelto, Mes, 2m);
        var e1 = await AlbaranAsync(c, quincena, Mes.AddDays(14), 1m);
        var e2 = await AlbaranAsync(c, quincena, Mes.AddDays(15), 2m);

        var p = await PrepararAsync(c);

        p.FechaEmision.Should().Be(Ayudas.Hoy);
        p.Facturas.Select(f => (f.ClienteNombre, f.Detalle, string.Join(" ", Numeros(f)))).Should().Equal(
            ("A Todo junto SL", null, antes.NumeroCompleto),
            ("A Todo junto SL", null, $"{a1.NumeroCompleto} {a2.NumeroCompleto}"),
            ("B Por tienda SL", "Tienda Norte", $"{b1.NumeroCompleto} {b3.NumeroCompleto}"),
            ("B Por tienda SL", "Tienda Sur", b2.NumeroCompleto),
            ("C Por referencia SL", "Referencia Obra 7", c1.NumeroCompleto),
            ("C Por referencia SL", "Sin referencia", c2.NumeroCompleto),
            ("D Por albarán SL", null, d1.NumeroCompleto),
            ("D Por albarán SL", null, d2.NumeroCompleto),
            ("E Quincenal SL", null, e1.NumeroCompleto),
            ("E Quincenal SL", null, e2.NumeroCompleto));
        p.Facturas.Should().OnlyContain(f => f.PeriodoTerminado && f.Impedimento == null);
        p.Fuera.Should().BeEmpty();
        p.SinPreparar.Should().Be(0);
        p.Avisos.Should().BeEmpty();
        var delMes = p.Facturas[1];
        (delMes.PeriodoDesde, delMes.PeriodoHasta).Should().Be((Mes, Mes.AddMonths(1).AddDays(-1)));
        (delMes.Factura!.Base, delMes.Factura.Iva, delMes.Factura.Total).Should().Be((30m, 6.3m, 36.3m));
        delMes.Factura.Vencimientos.Should().Equal(new VencimientoDto(1, Ayudas.Hoy, 36.3m));

        // Otro criterio para todos, sin cambiar las fichas.
        (await PrepararAsync(c, new { Agrupacion = "PorAlbaran" })).Facturas.Should().HaveCount(12);

        var hechas = await EmitirAsync(c, p.Facturas);
        hechas.Should().HaveCount(10).And.OnlyContain(h => h.Error == null && h.FacturaId != null);
        hechas.Select(h => h.Total).Should().Equal(p.Facturas.Select(f => (decimal?)f.Factura!.Total));
        hechas.Select(h => h.NumeroCompleto).Should().BeInAscendingOrder(StringComparer.Ordinal).And.OnlyHaveUniqueItems();
        var factura = await FacturaAsync(c, hechas[1].FacturaId);
        (factura.FechaEmision, factura.FechaOperacion, factura.Total).Should().Be((Ayudas.Hoy, a2.Fecha, 36.3m));
        factura.Lineas.Select(l => l.AlbaranNumero).Should().Equal(a1.NumeroCompleto, a2.NumeroCompleto);
        (await PrepararAsync(c)).Facturas.Should().BeEmpty("ya está todo facturado");
    }

    [Fact]
    public async Task Por_pedido_separa_un_albaran_con_lineas_de_dos_y_los_portes_van_una_sola_vez()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c, "Frutas del Turia SL", "PorPedido");
        async Task<PedidoDto> PedidoAsync(decimal precio, object[]? cargos = null)
        {
            var id = await CrearAsync(c, "/pedidos-venta", new { ClienteId = cliente, Lineas = new[] { new { Descripcion = "Naranja", Cantidad = 10m, PrecioUnitario = precio, CodigoIva = "IVA21" } }, Cargos = cargos });
            return await LeerAsync<PedidoDto>(await c.PostAsync($"/pedidos-venta/{id}/confirmar", null));
        }

        var p1 = await PedidoAsync(1m, [new { Concepto = "Portes", Valor = 15m, CodigoIva = "IVA21", Porcentaje = false, EsAbono = false }]);
        var p2 = await PedidoAsync(2m);
        object De(PedidoDto p, decimal cantidad) => new { PedidoId = p.Id, LineaPedidoId = p.Lineas[0].Id, Cantidad = cantidad };
        var mezcla = await AlbaranAsync(c, cliente, Mes.AddDays(-2), 0m, lineas: [De(p1, 4m), De(p2, 10m)]);
        var resto = await AlbaranAsync(c, cliente, Mes.AddDays(3), 0m, lineas: [De(p1, 6m)]);

        var p = await PrepararAsync(c);
        p.Facturas.Select(f => (f.Detalle, f.Factura!.Base, Numeros(f).Single(), f.Albaranes[0].Parte)).Should().Equal(
            ($"Pedido {p1.NumeroCompleto}", 4m + 15m, mezcla.NumeroCompleto, true),
            ($"Pedido {p2.NumeroCompleto}", 20m, mezcla.NumeroCompleto, true),
            ($"Pedido {p1.NumeroCompleto}", 6m, resto.NumeroCompleto, false));

        // Aunque se emitan en otro orden, los portes van en la que se dijo.
        var hechas = await EmitirAsync(c, [p.Facturas[2], p.Facturas[1], p.Facturas[0]]);
        hechas.Select(h => (h.Error, h.Total)).Should().Equal((null, 7.26m), (null, 24.2m), (null, 22.99m));
        (await FacturaAsync(c, hechas[2].FacturaId)).Lineas.Should().ContainSingle(l => l.Descripcion == "Portes" && l.Base == 15m);
        (await c.GetFromJsonAsync<PedidoDto>($"/pedidos-venta/{p1.Id}"))!.Estado.Should().Be("Facturado");
    }

    [Fact]
    public async Task Una_que_falla_no_frena_a_las_demas_ni_gasta_numero()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        for (var i = 1; i <= 4; i++)
        {
            await AlbaranAsync(c, await ClienteAsync(c, $"Cliente {i}"), Mes, i);
        }

        var p = await PrepararAsync(c);
        // Al segundo le cambian el precio después de prepararla, y el tercero ya se ha facturado por otro lado.
        var segundo = p.Facturas[1].Albaranes[0].Id;
        var linea = (await c.GetFromJsonAsync<PedidoDto>($"/albaranes-venta/{segundo}"))!.Lineas[0].Id;
        await LeerAsync<object>(await c.PutAsJsonAsync($"/albaranes-venta/{segundo}", new { Precios = new[] { new { LineaId = linea, PrecioUnitario = 50m } } }));
        await LeerAsync<object>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { p.Facturas[2].Albaranes[0].Id } }));

        var hechas = await EmitirAsync(c, p.Facturas);
        hechas.Select(h => h.CodigoError).Should().Equal(null, "factura.total_distinto", "albaranventa.facturado", null);
        hechas[1].Error.Should().Contain("2,42").And.Contain("60,50").And.Contain("Vuelve a prepararla");
        int Numero(HechaDto h) => int.Parse(h.NumeroCompleto!.Split('/')[^1], System.Globalization.CultureInfo.InvariantCulture);
        Numero(hechas[3]).Should().Be(Numero(hechas[0]) + 1, "las que fallan no gastan número");

        var otra = await PrepararAsync(c);
        otra.Facturas.Should().ContainSingle(f => f.Factura!.Base == 50m);
        (await EmitirAsync(c, otra.Facturas)).Should().ContainSingle(h => h.Error == null && h.Total == 60.5m);

        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta/facturacion", Array.Empty<object>()), HttpStatusCode.BadRequest, "facturacion.cuantas");
        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta/facturacion", Enumerable.Repeat(new { AlbaranIds = new[] { segundo } }, 26)), HttpStatusCode.BadRequest, "facturacion.cuantas");
    }

    [Fact]
    public async Task Se_filtra_se_dejan_albaranes_fuera_y_se_dice_lo_que_no_entra()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var ana = await CrearAsync(c, "/comerciales", new { Nombre = "Ana Vega", ComisionPorcentaje = 3m });
        var zona = await CrearAsync(c, "/zonas-reparto", new { Codigo = "N", Nombre = "Norte" });
        var norte = await ClienteAsync(c, "Norte SL", zona: zona);
        var diario = await ClienteAsync(c, "Sur SL", periodicidad: "Diaria");
        var deAna = await AlbaranAsync(c, norte, Mes.AddDays(5), 1m, new { ComercialId = ana });
        var deNadie = await AlbaranAsync(c, norte, Mes.AddDays(6), 2m);
        var sinPrecio = await AlbaranAsync(c, norte, Mes.AddDays(7), 0m, lineas: [new { Descripcion = "Limón", Cantidad = 1m, SinPrecio = true }]);
        var ayer = await AlbaranAsync(c, diario, Ayudas.Hoy.AddDays(-1), 3m);
        var hoy = await AlbaranAsync(c, diario, Ayudas.Hoy, 4m);

        // Cada comercial, en su factura: su comisión sale de ella.
        var p = await PrepararAsync(c);
        p.Facturas.Select(f => (f.ClienteNombre, f.Detalle, Numeros(f).Single())).Should().Equal(
            ("Norte SL", "Ana Vega", deAna.NumeroCompleto), ("Norte SL", "Sin comercial", deNadie.NumeroCompleto),
            ("Sur SL", null, ayer.NumeroCompleto), ("Sur SL", null, hoy.NumeroCompleto));
        p.Fuera.Should().Equal(new FueraDto(sinPrecio.Id, sinPrecio.NumeroCompleto, "Tiene líneas sin precio.", false));

        async Task<string> QuedanAsync(object filtros) => string.Join(" ", (await PrepararAsync(c, filtros)).Facturas.SelectMany(Numeros));
        (await QuedanAsync(new { ZonaId = zona })).Should().Be($"{deAna.NumeroCompleto} {deNadie.NumeroCompleto}");
        (await QuedanAsync(new { ComercialId = ana })).Should().Be(deAna.NumeroCompleto);
        (await QuedanAsync(new { ClienteId = diario })).Should().Be($"{ayer.NumeroCompleto} {hoy.NumeroCompleto}");
        (await QuedanAsync(new { Periodicidad = "Diaria", Hasta = ayer.Fecha })).Should().Be(ayer.NumeroCompleto);
        (await QuedanAsync(new { Desde = Mes.AddDays(6), Hasta = Mes.AddDays(6) })).Should().Be(deNadie.NumeroCompleto);
        (await QuedanAsync(new { FechaEmision = Mes.AddDays(5) })).Should().Be(deAna.NumeroCompleto, "una factura no puede ser anterior a sus entregas");
        (await QuedanAsync(new { AlmacenId = Guid.NewGuid() })).Should().BeEmpty();
        (await QuedanAsync(new { TipoCliente = "Mayorista" })).Should().BeEmpty();

        // Con el mes a medias, se avisa de que puede haber más entregas para la misma factura.
        var aMedias = (await PrepararAsync(c, new { ClienteId = norte, FechaEmision = Mes.AddDays(10) })).Facturas;
        aMedias.Should().HaveCount(2).And.OnlyContain(f => !f.PeriodoTerminado);
        (await PrepararAsync(c, new { ClienteId = norte, Hasta = Mes.AddDays(10) })).Facturas.Should().OnlyContain(f => !f.PeriodoTerminado, "se han dejado fuera las entregas del resto del mes");

        var sinUno = await PrepararAsync(c, new { ClienteId = norte, AlbaranesFuera = new[] { deAna.Id } });
        sinUno.Facturas.Should().ContainSingle(f => Numeros(f).Single() == deNadie.NumeroCompleto && f.Detalle == null);
        sinUno.Fuera.Should().Contain(new FueraDto(deAna.Id, deAna.NumeroCompleto, "Excluido manualmente.", true));

        await ProblemaAsync(await c.PostAsJsonAsync("/albaranes-venta/facturacion/propuesta", new { FechaEmision = Ayudas.Hoy.AddDays(1) }), HttpStatusCode.BadRequest, "facturacion.fecha_futura");
    }

    [Fact]
    public async Task Se_avisa_de_lo_que_se_factura_tarde_de_la_serie_y_de_lo_que_no_se_puede()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tarde = await ClienteAsync(c, "Tarde SL");
        await AlbaranAsync(c, tarde, Mes.AddMonths(-3), 1m);
        var limitado = await ClienteAsync(c, "Limitado SL", limite: 5m);
        await AlbaranAsync(c, limitado, Mes, 100m);
        var bloqueado = await c.GetFromJsonAsync<System.Text.Json.JsonElement>($"/clientes/{await ClienteAsync(c, "Vetado SL")}");
        await AlbaranAsync(c, bloqueado.GetProperty("id").GetGuid(), Mes, 1m);
        await LeerAsync<object>(await c.PostAsJsonAsync($"/sujetos/{bloqueado.GetProperty("sujetoId").GetGuid()}/bloqueos", new { Proceso = "FacturasVenta", Motivo = "Reclama precios" }));

        var p = await PrepararAsync(c);
        p.Facturas.Select(f => f.ClienteNombre).Should().Equal("Limitado SL", "Tarde SL", "Vetado SL");
        p.Facturas[0].Avisos.Should().Contain(a => a.Contains("supera su límite de riesgo"));
        p.Facturas[1].Avisos.Should().Contain($"El plazo para facturar estas entregas terminó el {new DateOnly(Mes.Year, Mes.Month, 15).AddMonths(-2):dd/MM/yyyy}.")
            .And.Contain(a => a.Contains("cuyo plazo de declaración ya ha terminado"), "son de un trimestre cuyo 303 ya se ha presentado");
        p.Facturas[2].Should().Match<PropuestaFacturaDto>(f => f.Factura == null && f.Peticion == null && f.Impedimento!.Contains("Reclama precios"));

        // Si la empresa bloquea al pasar el límite, hace falta pedirlo expresamente, igual que en una factura suelta.
        await LeerAsync<object>(await c.PutAsJsonAsync("/empresas/actual/control-riesgo", new { ControlRiesgo = "Bloqueo" }));
        (await PrepararAsync(c, new { ClienteId = limitado })).Facturas.Should().ContainSingle(f => f.CodigoImpedimento == "riesgo.superado" && f.Factura == null);
        using var forzado = new HttpRequestMessage(HttpMethod.Post, "/albaranes-venta/facturacion/propuesta") { Content = JsonContent.Create(new { ClienteId = limitado }) };
        forzado.Headers.Add("X-Forzar-Riesgo", "true");
        var suya = (await LeerAsync<PropuestaDto>(await c.SendAsync(forzado))).Facturas.Single();
        (await EmitirAsync(c, [suya])).Should().ContainSingle(h => h.CodigoError == "riesgo.superado");
        using var emitir = new HttpRequestMessage(HttpMethod.Post, "/albaranes-venta/facturacion") { Content = JsonContent.Create(new[] { suya.Peticion }) };
        emitir.Headers.Add("X-Forzar-Riesgo", "true");
        (await LeerAsync<List<HechaDto>>(await c.SendAsync(emitir))).Should().ContainSingle(h => h.Error == null && h.AvisoRiesgo != null);

        // Ya hay una factura de hoy: con otra fecha anterior, el número iría por delante de la fecha.
        if (Mes.AddDays(20) is var dia && dia.Year == Ayudas.Hoy.Year)
        {
            (await PrepararAsync(c, new { ClienteId = tarde, FechaEmision = dia })).Avisos.Should().ContainSingle()
                .Which.Should().Contain($"ya tiene facturas del {Ayudas.Hoy:dd/MM/yyyy}");
        }
    }

    [Fact]
    public async Task Varias_facturas_se_imprimen_en_un_solo_pdf_en_su_orden()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        for (var i = 1; i <= 3; i++)
        {
            await AlbaranAsync(c, await ClienteAsync(c, $"Cliente {i}"), Mes, i);
        }

        var hechas = await EmitirAsync(c, (await PrepararAsync(c)).Facturas);
        var r = await c.PostAsJsonAsync("/facturas/impresion", new { Ids = new[] { hechas[2].FacturaId, hechas[0].FacturaId, hechas[1].FacturaId } });
        r.StatusCode.Should().Be(HttpStatusCode.OK);
        r.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        using var pdf = PdfDocument.Open(await r.Content.ReadAsByteArrayAsync());
        pdf.GetPages().Select(p => p.Text).Should().SatisfyRespectively(
            p => p.Should().Contain(hechas[2].NumeroCompleto).And.Contain("Cliente 3"),
            p => p.Should().Contain(hechas[0].NumeroCompleto).And.Contain("Cliente 1"),
            p => p.Should().Contain(hechas[1].NumeroCompleto).And.Contain("Cliente 2"));

        await ProblemaAsync(await c.PostAsJsonAsync("/facturas/impresion", new { Ids = Array.Empty<Guid>() }), HttpStatusCode.BadRequest, "factura.cuantas_imprimir");
        await ProblemaAsync(await c.PostAsJsonAsync("/facturas/impresion", new { Ids = new[] { Guid.NewGuid() } }), HttpStatusCode.NotFound, "factura.no_encontrada");
    }

    [Fact]
    public async Task Quien_solo_consulta_no_factura_en_bloque_y_cada_empresa_ve_lo_suyo()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        await AlbaranAsync(c, await ClienteAsync(c, "Uno SL"), Mes, 1m);
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await PrepararAsync(otra)).Facturas.Should().BeEmpty();
        var ajena = (await PrepararAsync(c)).Facturas.Single();
        (await EmitirAsync(otra, [ajena])).Should().ContainSingle(h => h.CodigoError == "albaranventa.no_encontrado");

        var email = Ayudas.EmailUnico();
        var invitado = await LeerAsync<InvitadoDto>(await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Consulta", Rol = "solo_lectura" }));
        var consulta = _fabrica.CreateClient();
        (await consulta.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.EnlaceContrasena, NuevaContrasena = "contrasena123" })).IsSuccessStatusCode.Should().BeTrue();
        consulta.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<TokenDto>(await consulta.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }))).Token);
        consulta.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<TokenDto>(await consulta.PostAsync($"/empresas/{empresa}/seleccionar", null))).Token);
        (await consulta.PostAsJsonAsync("/albaranes-venta/facturacion/propuesta", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await consulta.PostAsJsonAsync("/albaranes-venta/facturacion", Array.Empty<object>())).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }
}
