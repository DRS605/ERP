using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AlxorCore.Api.Comun;
using AlxorCore.Documentos.Aplicacion;
using AlxorCore.Facturacion.Aplicacion;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Las facturas que se repiten: lo que lleva cada una, qué periodo cubre, cómo cambian sus precios y lo que pasa cuando no se pueden emitir.</summary>
public sealed class FacturasPeriodicasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private const string Ruta = "/facturas-recurrentes";

    private readonly FabricaApiPruebas _fabrica;

    public FacturasPeriodicasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static async Task<JsonElement> LeerAsync(HttpClient c, string ruta) => await c.GetFromJsonAsync<JsonElement>(ruta);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp)
    {
        resp.IsSuccessStatusCode.Should().BeTrue("{0}", await resp.Content.ReadAsStringAsync());
        return resp.StatusCode == HttpStatusCode.NoContent ? default : await resp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo) => await JsonAsync(await c.PostAsJsonAsync(ruta, cuerpo));

    private static async Task<string> RechazoAsync(HttpResponseMessage resp, HttpStatusCode? estado = null)
    {
        resp.IsSuccessStatusCode.Should().BeFalse();
        if (estado is { } esperado)
        {
            resp.StatusCode.Should().Be(esperado, await resp.Content.ReadAsStringAsync());
        }

        return (await resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString()!;
    }

    private static Guid Id(JsonElement e, string nombre = "id") => e.GetProperty(nombre).GetGuid();

    private static decimal N(JsonElement e, string nombre) => e.GetProperty(nombre).GetDecimal();

    private static int I(JsonElement e, string nombre) => e.GetProperty(nombre).GetInt32();

    private static string? T(JsonElement e, string nombre) => e.GetProperty(nombre).GetString();

    private static JsonElement[] L(JsonElement e, string nombre) => e.GetProperty(nombre).EnumerateArray().ToArray();

    private static async Task<JsonElement> ClienteAsync(HttpClient c, string nombre = "Bar La Plaza SL", string? email = null) => await CrearAsync(c, "/clientes",
        new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Calle = "Mayor 1", CodigoPostal = "30001", Poblacion = "Murcia", Provincia = "Murcia", Email = email });

    private static object[] Cuota(decimal precio = 100m, string texto = "Mantenimiento") => [new { Cantidad = 1m, Descripcion = texto, PrecioUnitario = precio, CodigoIva = "IVA21" }];

    /// <summary>El primer día de hace unos meses, o de este.</summary>
    private static DateOnly DiaUno(int mesesAtras = 0) => new DateOnly(Ayudas.Hoy.Year, Ayudas.Hoy.Month, 1).AddMonths(-mesesAtras);

    private static async Task<JsonElement> VerAsync(HttpClient c, Guid id) => await LeerAsync(c, $"{Ruta}/{id}");

    private static async Task<JsonElement> ProcesarAsync(HttpClient c, params Guid[] ids) => await CrearAsync(c, $"{Ruta}/procesar", new { Ids = ids.Length == 0 ? null : ids });

    /// <summary>Lo que hace el programa solo, sin nadie delante.</summary>
    private static async Task<ResultadoEmisionRecurrente> PasadaAsync(WebApplicationFactory<Program> fabrica, Guid empresa)
    {
        using var ambito = fabrica.Services.CreateScope();
        await ambito.ServiceProvider.FijarEmpresaAsync(empresa);
        return await ambito.ServiceProvider.GetRequiredService<EmitirFacturasRecurrentesVencidas>().SolasAsync(empresa);
    }

    private static async Task<string[]> AvisosAsync(HttpClient c) => (await LeerAsync(c, "/avisos?buzon=recibidos")).EnumerateArray().Select(a => $"{T(a, "asunto")} · {T(a, "mensaje")}").ToArray();

    private static async Task<string> TextoAsync(HttpClient c, string ruta)
    {
        var resp = await c.GetAsync(new Uri(ruta, UriKind.Relative));
        resp.StatusCode.Should().Be(HttpStatusCode.OK, await resp.Content.ReadAsStringAsync());
        using var pdf = PdfDocument.Open(await resp.Content.ReadAsByteArrayAsync());
        return string.Concat(pdf.GetPages().Select(p => p.Text));
    }

    // ------------------------------------------------------------------ Lo que lleva cada factura

    [Fact]
    public async Task Cada_factura_lleva_toda_la_cabecera_el_texto_de_su_periodo_y_solo_sus_cargos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var comercial = Id(await CrearAsync(c, "/comerciales", new { Nombre = "Lola Marín" }));
        var almacen = Id(await CrearAsync(c, "/inventario/almacenes", new { Codigo = "CEN", Nombre = "Central" }));
        var forma = await CrearAsync(c, "/formas-pago", new { Nombre = "Transferencia a 30 días", GeneraVencimiento = true, DiasVencimiento = 30 });
        await CrearAsync(c, "/parametros/cargos-defecto", new { Concepto = "Gastos de gestión", Valor = 5m, CodigoIva = "IVA21", Activo = true });

        var datos = new
        {
            Nombre = "Alquiler de la nave",
            ClienteId = Id(cliente),
            Periodicidad = "Mensual",
            PrimeraEmision = DiaUno(),
            Periodo = "Corriente",
            MaximoFacturas = 12,
            Lineas = new object[]
            {
                new { Cantidad = 1m, Descripcion = "Alquiler, del {desde} al {hasta}: cuota {n} de {total}", PrecioUnitario = 500m, CodigoIva = "IVA21" },
                new { Cantidad = 2m, Descripcion = "Limpieza", PrecioUnitario = 40m, PorcentajeDescuento = 10m, CodigoIva = "IVA21", Servicio = true },
            },
            Cabecera = new
            {
                FormaPagoId = Id(forma),
                ComercialId = comercial,
                AlmacenId = almacen,
                Referencia = "Contrato 14/{año}",
                Observaciones = "Renta de {mes}.",
                NotasInternas = "Pactado con su gerente",
                DescuentoProntoPago = 2m,
            },
            Cargos = new[] { new { Concepto = "Comunidad", Valor = 30m, CodigoIva = "IVA21" } },
        };

        // Antes de guardarla se ve cómo saldrá.
        var prevista = await CrearAsync(c, $"{Ruta}/prever", datos);
        N(prevista.GetProperty("factura"), "total").Should().Be(714.58m); // (500 + 72, menos el 2 % de pronto pago, + 30) + 21 %
        L(prevista, "calendario").Should().HaveCount(12);
        I(prevista, "atrasadas").Should().Be(0);
        var mes = DiaUno();
        var suTexto = $"Alquiler, del {mes:dd/MM/yyyy} al {mes.AddMonths(1).AddDays(-1):dd/MM/yyyy}: cuota 1 de 12";
        L(prevista, "textos")[0].GetString().Should().Be(suTexto);
        (await LeerAsync(c, Ruta)).EnumerateArray().Should().BeEmpty("prever no guarda nada");

        var r = await CrearAsync(c, Ruta, datos);
        (N(r, "total"), T(r, "estado"), T(r, "clienteNombre")).Should().Be((714.58m, "Activa", "Bar La Plaza SL"));
        T(r.GetProperty("cabecera"), "comercialNombre").Should().Be("Lola Marín");
        T(r, "responsableNombre").Should().NotBeNullOrEmpty("la lleva quien la da de alta");

        var hecho = await ProcesarAsync(c);
        I(hecho, "emitidas").Should().Be(1);
        var f = await LeerAsync(c, $"/facturas/{L(hecho, "facturasCreadas").Single().GetGuid()}");
        (N(f, "total"), T(f, "comercialNombre"), T(f, "formaPagoNombre"), T(f, "referencia"), T(f, "notasInternas"), Id(f, "facturaRecurrenteId")).Should()
            .Be((714.58m, "Lola Marín", T(forma, "nombre"), $"Contrato 14/{mes.Year}", "Pactado con su gerente", Id(r)));
        T(f, "observaciones").Should().StartWith("Renta de ").And.NotContain("{");
        L(f, "lineas").Select(l => T(l, "descripcion")).Should().HaveCount(4).And.ContainInOrder(suTexto, "Limpieza").And.Contain("Comunidad").And.Contain(d => d!.StartsWith("Descuento por pronto pago")).And.NotContain("Gastos de gestión");
        (f.GetProperty("periodoDesde").GetString(), f.GetProperty("periodoHasta").GetString()).Should().Be(($"{mes:yyyy-MM-dd}", $"{mes.AddMonths(1).AddDays(-1):yyyy-MM-dd}"));

        // El periodo se imprime y va en la factura electrónica.
        (await TextoAsync(c, $"/facturas/{Id(f)}/pdf")).ToUpperInvariant().Should().Contain("PERIODO FACTURADO").And.Contain($"DE {mes.Year}");
        (await c.GetStringAsync(new Uri($"/facturas/{Id(f)}/facturae.xml", UriKind.Relative))).Should().Contain($"<StartDate>{mes:yyyy-MM-dd}</StartDate>");

        // Se ve lo que ha salido de cada una, y quien la usa no se puede borrar.
        L(await LeerAsync(c, $"/facturas/lista?recurrenteId={Id(r)}"), "facturas").Select(x => Id(x)).Should().Equal(Id(f));
        L(await LeerAsync(c, $"/facturas/lista?recurrenteId={Guid.NewGuid()}"), "facturas").Should().BeEmpty();
        var despues = await VerAsync(c, Id(r));
        (I(despues, "facturasGeneradas"), I(despues, "ultimaCuota")).Should().Be((1, 1));
        L(despues, "sucesos").Select(s => T(s, "tipo")).Should().Equal("Emitida", "Creada");
        (await c.DeleteAsync(new Uri($"/comerciales/{comercial}", UriKind.Relative))).IsSuccessStatusCode.Should().BeFalse();
    }

    [Fact]
    public async Task Lo_que_no_se_dice_lo_pone_la_ficha_del_cliente_el_dia_de_cada_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var antes = Id(await CrearAsync(c, "/comerciales", new { Nombre = "El de antes" }));
        var ahora = Id(await CrearAsync(c, "/comerciales", new { Nombre = "El de ahora" }));
        await JsonAsync(await c.PutAsJsonAsync($"/clientes/{Id(cliente)}", new { ComercialId = antes, ObservacionesDocumentos = "Entregar por detrás" }));

        T((await LeerAsync(c, $"{Ruta}/nueva?clienteId={Id(cliente)}")).GetProperty("propuesta"), "comercialNombre").Should().Be("El de antes");
        var suya = Id(await CrearAsync(c, Ruta, new { Nombre = "La del cliente", ClienteId = Id(cliente), Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Cuota() }));
        var ninguno = Id(await CrearAsync(c, Ruta, new
        {
            Nombre = "Sin comercial", ClienteId = Id(cliente), Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Cuota(), Cabecera = new { ComercialId = Guid.Empty, Observaciones = "" },
        }));
        await JsonAsync(await c.PutAsJsonAsync($"/clientes/{Id(cliente)}", new { ComercialId = ahora }));

        async Task<JsonElement> EmitirAsync(Guid id) => await LeerAsync(c, $"/facturas/{Id(await CrearAsync(c, $"{Ruta}/{id}/emitir", new { }), "facturaId")}");
        var f = await EmitirAsync(suya);
        (T(f, "comercialNombre"), T(f, "observaciones")).Should().Be(("El de ahora", "Entregar por detrás"));
        var sin = await EmitirAsync(ninguno);
        (T(sin, "comercialNombre"), string.IsNullOrEmpty(T(sin, "observaciones"))).Should().Be((null, true));
    }

    // ------------------------------------------------------------------ Las atrasadas

    [Fact]
    public async Task Si_se_juntan_varias_sale_la_ultima_y_las_demas_se_facturan_o_se_descartan()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var datos = new { Nombre = "Cuota", ClienteId = Id(cliente), Periodicidad = "Mensual", PrimeraEmision = DiaUno(3), Periodo = "Corriente", Lineas = Cuota(texto: "Cuota {n}") };
        I(await CrearAsync(c, $"{Ruta}/prever", datos), "atrasadas").Should().Be(3);
        var id = Id(await CrearAsync(c, Ruta, datos));

        var hecho = await CrearAsync(c, $"{Ruta}/{id}/emitir", new { });

        L(hecho, "quedan").Select(q => I(q, "numero")).Should().Equal(1, 2, 3);
        L(hecho, "avisos").Single().GetString().Should().StartWith("3 periodos sin facturar");
        L(await LeerAsync(c, $"/facturas/{Id(hecho, "facturaId")}"), "lineas").Select(l => T(l, "descripcion")).Should().Equal("Cuota 4");
        I(await ProcesarAsync(c), "emitidas").Should().Be(0);

        // Una se factura ahora, con su periodo; las otras no se van a facturar.
        var segunda = await LeerAsync(c, $"/facturas/{Id(await CrearAsync(c, $"{Ruta}/{id}/emitir", new { Numero = 2 }), "facturaId")}");
        (T(L(segunda, "lineas")[0], "descripcion"), T(segunda, "periodoDesde"), T(segunda, "fechaEmision")).Should().Be(("Cuota 2", $"{DiaUno(2):yyyy-MM-dd}", $"{Ayudas.Hoy:yyyy-MM-dd}"));
        (await RechazoAsync(await c.PostAsJsonAsync($"{Ruta}/{id}/emitir", new { Numero = 2 }), HttpStatusCode.NotFound)).Should().Be("recurrente.sin_pendientes");
        I((await LeerAsync(c, Ruta)).EnumerateArray().Single(), "sinFacturar").Should().Be(2);
        L(await CrearAsync(c, $"{Ruta}/{id}/descartar", new { }), "sinFacturar").Should().BeEmpty();

        var r = await VerAsync(c, id);
        (I(r, "facturasGeneradas"), I(r, "ultimaCuota"), T(r, "proximaEmision")).Should().Be((2, 4, $"{DiaUno(-1):yyyy-MM-dd}"));
    }

    [Fact]
    public async Task Se_puede_adelantar_la_proxima_saltarla_o_pararla()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var id = Id(await CrearAsync(c, Ruta, new { Nombre = "Cuota", ClienteId = Id(cliente), Periodicidad = "Mensual", PrimeraEmision = DiaUno(-1), MaximoFacturas = 2, Lineas = Cuota() }));

        T(await CrearAsync(c, $"{Ruta}/{id}/saltar", new { }), "proximaEmision").Should().Be($"{DiaUno(-2):yyyy-MM-dd}");
        Id(await CrearAsync(c, $"{Ruta}/{id}/emitir", new { }), "facturaId").Should().NotBeEmpty();
        T(await CrearAsync(c, $"{Ruta}/{id}/estado", new { Activa = false }), "estado").Should().Be("Pausada");
        (await RechazoAsync(await c.PostAsJsonAsync($"{Ruta}/{id}/emitir", new { }), HttpStatusCode.Conflict)).Should().Be("recurrente.parada");
        T(await CrearAsync(c, $"{Ruta}/{id}/estado", new { Activa = true }), "estado").Should().Be("Activa");
        await CrearAsync(c, $"{Ruta}/{id}/emitir", new { });
        T(await VerAsync(c, id), "estado").Should().Be("Terminada", "eran dos");
        (await RechazoAsync(await c.PostAsJsonAsync($"{Ruta}/{id}/estado", new { Activa = true }), HttpStatusCode.Conflict)).Should().Be("recurrente.terminada");
        L(await LeerAsync(c, $"/facturas/lista?recurrenteId={id}"), "facturas").Should().HaveCount(2);
    }

    [Fact]
    public async Task Dos_a_la_vez_no_sacan_la_misma_factura_dos_veces()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        await CrearAsync(c, Ruta, new { Nombre = "Cuota", ClienteId = Id(cliente), Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Cuota() });

        var hechos = await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => ProcesarAsync(c)));

        hechos.Sum(h => I(h, "emitidas")).Should().Be(1);
        hechos.SelectMany(h => L(h, "omitidas")).Should().BeEmpty("a las demás ya no les toca");
        (await LeerAsync(c, "/facturas")).EnumerateArray().Should().ContainSingle();
    }

    // ------------------------------------------------------------------ Cuando nadie está delante

    [Fact]
    public async Task La_que_no_puede_salir_se_queda_pendiente_se_avisa_una_vez_y_sale_en_cuanto_se_puede()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (mala, buena) = (await ClienteAsync(c, "Moroso SL"), await ClienteAsync(c, "Cumplidor SL"));
        var id = Id(await CrearAsync(c, Ruta, new { Nombre = "Cuota de Moroso", ClienteId = Id(mala), Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Cuota() }));
        await CrearAsync(c, Ruta, new { Nombre = "Cuota de Cumplidor", ClienteId = Id(buena), Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Cuota() });
        var bloqueo = await CrearAsync(c, $"/sujetos/{Id(mala, "sujetoId")}/bloqueos", new { Proceso = "Ventas", Motivo = "Debe tres recibos" });

        var pasada = await PasadaAsync(_fabrica, empresa);

        (pasada.Emitidas, pasada.Omitidas!.Count).Should().Be((1, 1));
        var r = await VerAsync(c, id);
        T(r, "ultimoFallo").Should().Contain("Debe tres recibos");
        (I(r, "facturasGeneradas"), T(r, "proximaEmision")).Should().Be((0, $"{DiaUno():yyyy-MM-dd}"));
        (await AvisosAsync(c)).Should().ContainSingle().Which.Should().StartWith("No se ha podido emitir: Cuota de Moroso").And.Contain("Debe tres recibos");

        // Al insistir no se repite el aviso.
        (await PasadaAsync(_fabrica, empresa)).Emitidas.Should().Be(0);
        (await AvisosAsync(c)).Should().ContainSingle();

        (await c.DeleteAsync(new Uri($"/sujetos/bloqueos/{Id(bloqueo)}", UriKind.Relative))).IsSuccessStatusCode.Should().BeTrue();
        (await PasadaAsync(_fabrica, empresa)).Emitidas.Should().Be(1);
        r = await VerAsync(c, id);
        (I(r, "facturasGeneradas"), r.GetProperty("ultimoFallo").ValueKind).Should().Be((1, JsonValueKind.Null));
        L(r, "sucesos").Select(s => T(s, "tipo")).Should().Equal("Emitida", "NoEmitida", "Creada");
        L(r, "sucesos")[0].GetProperty("quien").ValueKind.Should().Be(JsonValueKind.Null, "la ha emitido el programa solo");
    }

    [Fact]
    public async Task La_que_se_emite_a_mano_no_sale_sola_pero_se_avisa_y_la_revision_de_precios_tambien()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var id = Id(await CrearAsync(c, Ruta, new
        {
            Nombre = "Contrato", ClienteId = Id(cliente), Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Cuota(), EmisionAutomatica = false, Revision = "Avisar", ProximaRevision = Ayudas.Hoy.AddDays(5),
        }));

        (await PasadaAsync(_fabrica, empresa)).Emitidas.Should().Be(0);
        await PasadaAsync(_fabrica, empresa);

        (await AvisosAsync(c)).Select(a => a.Split(':')[0]).Should().BeEquivalentTo("Factura pendiente de emitir", "Revisión de precios pendiente");
        var fila = (await LeerAsync(c, Ruta)).EnumerateArray().Single();
        (fila.GetProperty("tocaEmitir").GetBoolean(), fila.GetProperty("tocaRevisar").GetBoolean(), N(fila, "alMes")).Should().Be((true, true, 100m));

        I(await CrearAsync(c, $"{Ruta}/revisar", new { Ids = new[] { id }, Porcentaje = 3m }), "revisadas").Should().Be(1);
        I(await ProcesarAsync(c, id), "emitidas").Should().Be(1);
        var r = await VerAsync(c, id);
        (N(L(r, "lineas")[0], "precioUnitario"), N(r, "total"), T(r, "proximaRevision"), r.GetProperty("tocaRevisar").GetBoolean()).Should()
            .Be((103m, 124.63m, $"{Ayudas.Hoy.AddDays(5).AddYears(1):yyyy-MM-dd}", false));
    }

    [Fact]
    public async Task Se_manda_por_correo_al_emitirla_y_si_no_se_puede_la_factura_vale_igual()
    {
        var correo = new CorreoCapturado();
        using var fabrica = _fabrica.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IServicioCorreo>(_ => correo)));
        var (c, empresa) = await Ayudas.ConEmpresaAsync(fabrica);
        var (con, sin) = (await ClienteAsync(c, "Con correo SL", "facturas@concorreo.es"), await ClienteAsync(c, "Sin correo SL"));
        foreach (var cliente in new[] { con, sin })
        {
            await CrearAsync(c, Ruta, new { Nombre = $"Cuota de {T(cliente, "nombre")}", ClienteId = Id(cliente), Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Cuota(), EnviarPorCorreo = true });
        }

        var pasada = await PasadaAsync(fabrica, empresa);

        pasada.Emitidas.Should().Be(2);
        correo.Mensajes.Should().ContainSingle().Which.Para.Should().Be("facturas@concorreo.es");
        pasada.Avisos.Should().ContainSingle().Which.Should().StartWith("Cuota de Sin correo SL: La factura ").And.Contain("no se ha podido enviar por correo");
        (await AvisosAsync(c)).Should().ContainSingle().Which.Should().StartWith("Factura sin enviar por correo: Cuota de Sin correo SL");
        var facturas = L(await LeerAsync(c, "/facturas/lista"), "facturas");
        facturas.Single(f => T(f, "clienteNombre") == "Con correo SL").GetProperty("enviadaEn").ValueKind.Should().Be(JsonValueKind.String);
        facturas.Single(f => T(f, "clienteNombre") == "Sin correo SL").GetProperty("enviadaEn").ValueKind.Should().Be(JsonValueKind.Null);

        // Con el servidor de correo caído, igual.
        correo.Falla = true;
        var id = Id(await CrearAsync(c, Ruta, new { Nombre = "Otra", ClienteId = Id(con), Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Cuota(), EnviarPorCorreo = true }));
        var hecha = await CrearAsync(c, $"{Ruta}/{id}/emitir", new { });
        L(hecha, "avisos").Single().GetString().Should().EndWith("no se ha podido enviar por correo: el servidor de correo no la ha admitido.");
        T(L(await VerAsync(c, id), "sucesos")[0], "tipo").Should().Be("Correo");
    }

    // ------------------------------------------------------------------ Cambios

    [Fact]
    public async Task Cambiarla_no_toca_lo_emitido_y_lo_que_no_se_manda_se_queda()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, otro) = (await ClienteAsync(c), await ClienteAsync(c, "Otro SL"));
        var id = Id(await CrearAsync(c, Ruta, new
        {
            Nombre = "Cuota", ClienteId = Id(cliente), Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Cuota(), Periodo = "Corriente",
            Cabecera = new { Referencia = "Contrato 1" }, Cargos = new[] { new { Concepto = "Portes", Valor = 10m, CodigoIva = "IVA21" } }, EnviarPorCorreo = true,
        }));

        // Mientras no haya salido ninguna se puede pasar a otro cliente.
        T(await JsonAsync(await c.PutAsJsonAsync($"{Ruta}/{id}", new { Nombre = "Cuota", ClienteId = Id(otro), Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Cuota() })), "clienteNombre").Should().Be("Otro SL");
        var factura = Id(await CrearAsync(c, $"{Ruta}/{id}/emitir", new { }), "facturaId");
        (await RechazoAsync(await c.PutAsJsonAsync($"{Ruta}/{id}", new { Nombre = "Cuota", ClienteId = Id(cliente), Periodicidad = "Mensual", PrimeraEmision = DiaUno(-1), Lineas = Cuota() }), HttpStatusCode.Conflict))
            .Should().Be("recurrente.otro_cliente");
        (await RechazoAsync(await c.PutAsJsonAsync($"{Ruta}/{id}", new { Nombre = "Cuota", ClienteId = Id(otro), Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Cuota() }), HttpStatusCode.BadRequest))
            .Should().Be("recurrente.fecha_pasada");

        var r = await JsonAsync(await c.PutAsJsonAsync($"{Ruta}/{id}", new { Nombre = "Cuota nueva", ClienteId = Id(otro), Periodicidad = "Trimestral", PrimeraEmision = DiaUno(-1), Lineas = Cuota(200m) }));
        (N(r, "total"), T(r, "periodo"), T(r.GetProperty("cabecera"), "referencia"), r.GetProperty("enviarPorCorreo").GetBoolean(), L(r, "cargos").Length).Should().Be((254.10m, "Corriente", "Contrato 1", true, 1));
        N(await JsonAsync(await c.PutAsJsonAsync($"{Ruta}/{id}", new { Nombre = "Cuota nueva", ClienteId = Id(otro), Periodicidad = "Trimestral", PrimeraEmision = DiaUno(-1), Lineas = Cuota(200m), CargosDeLaEmpresa = true })), "total")
            .Should().Be(242m);
        N(await LeerAsync(c, $"/facturas/{factura}"), "total").Should().Be(133.10m, "lo emitido no cambia");

        // De la que ya han salido facturas no se puede borrar; de la que no, sí.
        (await RechazoAsync(await c.DeleteAsync(new Uri($"{Ruta}/{id}", UriKind.Relative)), HttpStatusCode.Conflict)).Should().Be("recurrente.con_facturas");
        var nueva = Id(await CrearAsync(c, Ruta, new { Nombre = "Por error", ClienteId = Id(otro), Periodicidad = "Anual", PrimeraEmision = DiaUno(-1), Lineas = Cuota() }));
        (await c.DeleteAsync(new Uri($"{Ruta}/{nueva}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await c.GetAsync(new Uri($"{Ruta}/{nueva}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Los_precios_se_revisan_de_varias_a_la_vez_y_se_dice_en_cuales_no()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = Id(await ClienteAsync(c));
        var articulo = Id(await CrearAsync(c, "/productos", new { Nombre = "Agua", PrecioUnitario = 8m, Tipo = "Bien", CodigoIva = "IVA21" }));
        async Task<Guid> NuevaAsync(string nombre, object[] lineas) => Id(await CrearAsync(c, Ruta, new { Nombre = nombre, ClienteId = cliente, Periodicidad = "Mensual", PrimeraEmision = DiaUno(-1), Lineas = lineas }));
        var (a, b) = (await NuevaAsync("A", Cuota(45m)), await NuevaAsync("B", Cuota(1200m)));
        var tarifa = await NuevaAsync("T", [new { ProductoId = articulo, Cantidad = 3m, SegunTarifa = true }]);

        var hecho = await CrearAsync(c, $"{Ruta}/revisar", new { Ids = new[] { a, b, tarifa }, Porcentaje = 2.5m });

        I(hecho, "revisadas").Should().Be(2);
        L(hecho, "sin").Single().GetString().Should().StartWith("T: ");
        var lista = (await LeerAsync(c, Ruta)).EnumerateArray().ToDictionary(x => T(x, "nombre")!, x => N(x, "base"));
        lista.Should().Equal(new Dictionary<string, decimal> { ["A"] = 46.13m, ["B"] = 1230m, ["T"] = 24m });
        (await RechazoAsync(await c.PostAsJsonAsync($"{Ruta}/revisar", new { Ids = new[] { tarifa }, Porcentaje = 2.5m }), HttpStatusCode.BadRequest)).Should().Be("recurrente.no_se_revisa");
        (await RechazoAsync(await c.PostAsJsonAsync($"{Ruta}/revisar", new { Porcentaje = 2.5m }), HttpStatusCode.BadRequest)).Should().Be("recurrente.ninguna");
    }

    [Fact]
    public async Task En_otra_moneda_van_sus_precios_con_el_cambio_del_dia_o_el_acordado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, "/tipos-cambio", new { Divisa = "USD", Fecha = Ayudas.Hoy, PorEuro = 1.25m });
        var cliente = Id(await ClienteAsync(c));
        async Task<Guid> NuevaAsync(string nombre, decimal? cambio) =>
            Id(await CrearAsync(c, Ruta, new { Nombre = nombre, ClienteId = cliente, Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Cuota(), Divisa = "USD", Cambio = cambio }));
        var (delDia, acordado) = (await NuevaAsync("Del día", null), await NuevaAsync("Acordado", 2m));
        (await LeerAsync(c, Ruta)).EnumerateArray().Select(x => (T(x, "divisa"), N(x, "base"), N(x, "alMes"))).Should().AllBeEquivalentTo(("USD", 100m, 80m));

        await ProcesarAsync(c);

        async Task<JsonElement> SuyaAsync(Guid id) => await LeerAsync(c, $"/facturas/{Id(L(await LeerAsync(c, $"/facturas/lista?recurrenteId={id}"), "facturas").Single())}");
        var (f, g) = (await SuyaAsync(delDia), await SuyaAsync(acordado));
        (T(f, "divisa"), N(f, "total"), N(g, "total")).Should().Be(("USD", 96.80m, 60.50m));
        N(await VerAsync(c, delDia), "total").Should().Be(121m, "en la periódica, lo de su moneda");
        (await VerAsync(c, acordado)).GetProperty("cambioAcordado").GetDecimal().Should().Be(2m);
    }

    [Fact]
    public async Task No_se_da_de_alta_la_que_no_se_podria_emitir_ni_la_ve_o_la_cambia_quien_no_debe()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = Id(await ClienteAsync(c));
        async Task<string> NoAsync(object datos) => await RechazoAsync(await c.PostAsJsonAsync(Ruta, datos));
        (await NoAsync(new { Nombre = "X", ClienteId = Guid.NewGuid(), Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Cuota() })).Should().Be("cliente.no_encontrado");
        (await NoAsync(new { Nombre = "X", ClienteId = cliente, Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Cuota(texto: "Cuota de {periodo}") })).Should().Be("recurrente.marca_sin_periodo");
        (await NoAsync(new { Nombre = "X", ClienteId = cliente, Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Cuota(), ResponsableId = Guid.NewGuid() })).Should().Be("recurrente.responsable");
        (await NoAsync(new { Nombre = "X", ClienteId = cliente, Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Cuota(), Divisa = "USD" })).Should().Be("divisa.sin_tasa");
        (await NoAsync(new { Nombre = "X", ClienteId = cliente, Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Array.Empty<object>() })).Should().Be("recurrente.sin_lineas");
        (await LeerAsync(c, Ruta)).EnumerateArray().Should().BeEmpty();

        // La de otra empresa ni se ve ni se toca.
        var id = Id(await CrearAsync(c, Ruta, new { Nombre = "X", ClienteId = cliente, Periodicidad = "Mensual", PrimeraEmision = DiaUno(), Lineas = Cuota() }));
        var (ajeno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        foreach (var accion in new[] { "emitir", "saltar", "descartar" })
        {
            (await ajeno.PostAsJsonAsync($"{Ruta}/{id}/{accion}", new { })).StatusCode.Should().Be(HttpStatusCode.NotFound);
        }

        (await ajeno.DeleteAsync(new Uri($"{Ruta}/{id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        I(await VerAsync(c, id), "facturasGeneradas").Should().Be(0);
    }

    [Fact]
    public async Task Una_factura_normal_tambien_puede_decir_su_periodo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = Id(await ClienteAsync(c));

        var f = await CrearAsync(c, "/facturas", new { ClienteId = cliente, Lineas = Cuota(), PeriodoDesde = DiaUno(1), PeriodoHasta = DiaUno().AddDays(-1) });

        T(await LeerAsync(c, $"/facturas/{Id(f)}"), "periodoDesde").Should().Be($"{DiaUno(1):yyyy-MM-dd}");
        (await RechazoAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = Cuota(), PeriodoDesde = DiaUno(1) }))).Should().Be("factura.periodo_a_medias");
        (await RechazoAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = Cuota(), PeriodoDesde = DiaUno(), PeriodoHasta = DiaUno(1) }))).Should().Be("factura.periodo_al_reves");
        (await LeerAsync(c, "/facturas")).EnumerateArray().Should().ContainSingle("lo rechazado no gasta número");
    }

    private sealed class CorreoCapturado : IServicioCorreo
    {
        public List<MensajeCorreo> Mensajes { get; } = [];

        public bool Falla { get; set; }

        public Task EnviarAsync(MensajeCorreo mensaje, CancellationToken ct = default)
        {
            if (Falla)
            {
                throw new InvalidOperationException("El servidor no contesta.");
            }

            Mensajes.Add(mensaje);
            return Task.CompletedTask;
        }
    }
}
