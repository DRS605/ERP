using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AlxorCore.Documentos.Aplicacion;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// V2b1: el presupuesto con toda su cabecera. Se cambia mientras es un borrador, queda anotado cuándo lo tiene el cliente, se hacen versiones nuevas con el mismo número,
/// caduca, se rechaza y se vuelve a abrir, y lo que dice llega al pedido, al albarán o a la factura que sale de él.
/// </summary>
public sealed class PresupuestoCompletoEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public PresupuestoCompletoEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record CabeceraDto(string? Referencia, string? AtencionDe, string? PlazoEntrega, Guid? ComercialId, string? ComercialNombre, Guid? AlmacenId, string? AlmacenNombre, string? DireccionEnvio,
        string? Incoterm, Guid? TransportistaId, string? TransportistaNombre, string Portes, Guid? FormaPagoId, string? FormaPagoNombre, string? Observaciones, string? NotasInternas);
    private sealed record LineaDto(Guid Id, string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal Base);
    private sealed record TotalesDto(decimal Base, decimal Iva, decimal Recargo, decimal Total);
    private sealed record VersionDto(Guid Id, string NumeroCompleto, int Version, string Situacion);
    private sealed record PresupuestoDto(Guid Id, string NumeroCompleto, DateOnly Fecha, DateOnly Validez, string Estado, string Situacion, bool Abierto, int Version, CabeceraDto? Cabecera, string? FormaPagoCliente,
        DateTimeOffset? EnviadoEn, string? EnviadoA, string? MotivoRechazo, Guid? FacturaId, decimal Total, TotalesDto Totales, List<LineaDto> Lineas, List<VersionDto> Versiones);
    private sealed record ResumenDto(Guid Id, string NumeroCompleto, string Situacion, string? Referencia, string? ComercialNombre, decimal Base, decimal Total, string? AcaboEn);
    private sealed record ListaDto(List<ResumenDto> Presupuestos, bool HayMas);
    private sealed record FormaDto(Guid Id, string Nombre);
    private sealed record PropuestaDto(Guid? ComercialId, string? Incoterm, string Portes, string? Observaciones, FormaDto? FormaPago);
    private sealed record ParaPresupuestoDto(PropuestaDto Propuesta, int DiasValidez, List<ResumenDto> Abiertos);
    private sealed record PedidoDto(Guid Id, string NumeroCompleto, string Estado, string? Referencia, string? SolicitadoPor, Guid? ComercialId, Guid? AlmacenId, string? DireccionEnvio, string? Incoterm,
        Guid? TransportistaId, string Portes, Guid? FormaPagoId, string? Observaciones, string? NotasInternas, List<LineaDto> Lineas);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, DateOnly FechaEmision, DateOnly FechaVencimiento, string? Referencia, string? Observaciones, Guid? ComercialId, string? DireccionEnvio,
        string? Incoterm, string? TransportistaNombre, string Portes, string? FormaPagoNombre, decimal BaseImponible, decimal Total);
    private sealed record AlbaranDto(Guid Id, string? Referencia, Guid? ComercialId, Guid? AlmacenId, string? DireccionEnvio, string? Incoterm, string Portes, Guid? FormaPagoId, string? Observaciones);
    private sealed record DocumentoTrazaDto(string Tipo, Guid Id, string Numero, string Estado, string? Referencia);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<string?> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        var problema = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
        problema.Codigo.Should().Be(codigo);
        return problema.Title;
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static List<string> Avisos(HttpResponseMessage r) => r.Headers.TryGetValues("X-Avisos", out var v) ? JsonSerializer.Deserialize<List<string>>(Uri.UnescapeDataString(v.Single()))! : [];

    private static Task<Guid> FormaAsync(HttpClient c, string nombre, int dias) =>
        CrearAsync(c, "/formas-pago", new { Nombre = nombre, GeneraVencimiento = true, DiasVencimiento = dias, RegistrarPagoAutomatico = false, Activo = true });

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre) => CrearAsync(c, "/productos", new { Nombre = nombre, PrecioUnitario = 2m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true });

    private static object[] Montaje(decimal precio = 100m) => [new { Descripcion = "Montaje", Cantidad = 1m, PrecioUnitario = precio, CodigoIva = "IVA21" }];

    private static async Task<PresupuestoDto> HacerAsync(HttpClient c, Guid cliente, object? mas = null, object[]? lineas = null)
    {
        var cuerpo = new Dictionary<string, object?> { ["ClienteId"] = cliente, ["Lineas"] = lineas ?? Montaje() };
        foreach (var p in mas?.GetType().GetProperties() ?? [])
        {
            cuerpo[p.Name] = p.GetValue(mas);
        }

        return await VerAsync(c, await CrearAsync(c, "/presupuestos", cuerpo));
    }

    private static async Task<PresupuestoDto> VerAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<PresupuestoDto>($"/presupuestos/{id}"))!;

    private static async Task<List<string>> ListaAsync(HttpClient c, string consulta = "") =>
        (await c.GetFromJsonAsync<ListaDto>($"/presupuestos/lista{consulta}"))!.Presupuestos.ConvertAll(p => p.NumeroCompleto);

    private static async Task<PresupuestoDto> CambiarAsync(HttpClient c, Guid id, string que, object? cuerpo = null) => await LeerAsync<PresupuestoDto>(await c.PostAsJsonAsync($"/presupuestos/{id}/{que}", cuerpo ?? new { }));

    private sealed record Escenario(Guid Cliente, Guid Giro, Guid Contado, Guid Comercial, Guid Transportista, Guid Central);

    /// <summary>Un cliente que paga a 30 días, con su comercial, su Incoterm y sus portes, y un almacén.</summary>
    private static async Task<Escenario> EscenarioAsync(HttpClient c)
    {
        var (giro, contado) = (await FormaAsync(c, "Giro 30 días", 30), await FormaAsync(c, "Contado", 0));
        var comercial = await CrearAsync(c, "/comerciales", new { Nombre = "Marta Gil", PorcentajeComision = 3m });
        var transportista = await CrearAsync(c, "/transportistas", new { Nombre = "Transportes Rueda" });
        var central = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "CEN", Nombre = "Central" });
        var cliente = await CrearAsync(c, "/clientes", new
        {
            Nombre = "Frutas del Turia SL", NifFiscal = Ayudas.GenerarNif(), FormaPagoDefectoId = giro, ComercialId = comercial, Incoterm = "FCA", ObservacionesDocumentos = "Entregar por la mañana",
        });
        return new Escenario(cliente, giro, contado, comercial, transportista, central);
    }

    private static object CabeceraEntera(Escenario e) => new
    {
        Referencia = "OF-77", AtencionDe = "Pepa Ruiz", PlazoEntrega = "10 días desde el pedido", e.Comercial, ComercialId = e.Comercial, AlmacenId = e.Central, DireccionEnvio = "Muelle 4, Valencia",
        Incoterm = "DAP", TransportistaId = e.Transportista, Portes = "Pagados", FormaPagoId = e.Contado, Observaciones = "Precios con el transporte incluido", NotasInternas = "Se puede bajar un 5 %",
    };

    private static async Task<string> TextoPdfAsync(HttpClient c, string ruta)
    {
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync(ruta));
        return string.Join(" ", pdf.GetPages().Select(p => string.Join(" ", p.GetWords().Select(w => w.Text))));
    }

    [Fact]
    public async Task Empieza_con_lo_habitual_del_cliente_y_lo_que_se_quita_queda_quitado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var e = await EscenarioAsync(c);
        var para = (await c.GetFromJsonAsync<ParaPresupuestoDto>($"/presupuestos/nuevo?clienteId={e.Cliente}"))!;
        (para.Propuesta.ComercialId, para.Propuesta.Incoterm, para.Propuesta.FormaPago, para.DiasValidez, para.Abiertos.Count).Should().Be((e.Comercial, "FCA", new FormaDto(e.Giro, "Giro 30 días"), 30, 0));

        var p = await HacerAsync(c, e.Cliente);
        (p.Cabecera!.ComercialNombre, p.Cabecera.Incoterm, p.Cabecera.Observaciones, p.Cabecera.FormaPagoId, p.FormaPagoCliente).Should().Be(("Marta Gil", "FCA", "Entregar por la mañana", null, "Giro 30 días"));
        (p.Fecha, p.Validez, p.Situacion, p.Version).Should().Be((Ayudas.Hoy, Ayudas.Hoy.AddDays(30), "Borrador", 1));

        // Con la cabecera escrita, lo que falta en ella es que no lo lleva.
        var completo = await HacerAsync(c, e.Cliente, new { Cabecera = CabeceraEntera(e), Validez = Ayudas.Hoy.AddDays(5) });
        completo.Cabecera.Should().Be(new CabeceraDto("OF-77", "Pepa Ruiz", "10 días desde el pedido", e.Comercial, "Marta Gil", e.Central, "Central", "Muelle 4, Valencia", "DAP", e.Transportista,
            "Transportes Rueda", "Pagados", e.Contado, "Contado", "Precios con el transporte incluido", "Se puede bajar un 5 %"));
        completo.Validez.Should().Be(Ayudas.Hoy.AddDays(5));

        var sinCabecera = await LeerAsync<PresupuestoDto>(await c.PutAsJsonAsync($"/presupuestos/{completo.Id}", new { ClienteId = e.Cliente, Lineas = Montaje(120m) }));
        (sinCabecera.Cabecera, sinCabecera.Validez, sinCabecera.Total).Should().Be((completo.Cabecera, completo.Validez, 145.2m), "lo que no se dice no cambia");
        var vacia = await LeerAsync<PresupuestoDto>(await c.PutAsJsonAsync($"/presupuestos/{completo.Id}", new { ClienteId = e.Cliente, Lineas = Montaje(), Cabecera = new { Referencia = "OF-78" } }));
        vacia.Cabecera.Should().Be(new CabeceraDto("OF-78", null, null, null, null, null, null, null, null, null, null, "NoAplica", null, null, null, null));

        (await c.GetFromJsonAsync<ParaPresupuestoDto>($"/presupuestos/nuevo?clienteId={e.Cliente}"))!.Abiertos.Should().HaveCount(2, "los que tiene sin contestar");
        await ProblemaAsync(await c.PutAsJsonAsync($"/presupuestos/{p.Id}", new { ClienteId = e.Cliente, Lineas = Montaje(), Validez = Ayudas.Hoy.AddDays(-1) }), HttpStatusCode.BadRequest, "presupuesto.validez");
        await ProblemaAsync(await c.PutAsJsonAsync($"/presupuestos/{p.Id}", new { ClienteId = e.Cliente, Lineas = Montaje(), Cabecera = new { ComercialId = Guid.NewGuid() } }), HttpStatusCode.BadRequest,
            "presupuesto.comercial");
    }

    private sealed class CorreoCapturado : IServicioCorreo
    {
        public List<MensajeCorreo> Mensajes { get; } = [];

        public Task EnviarAsync(MensajeCorreo mensaje, CancellationToken ct = default)
        {
            Mensajes.Add(mensaje);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task Al_mandarlo_queda_anotado_y_para_cambiarlo_se_hace_otra_version()
    {
        var correo = new CorreoCapturado();
        using var fabrica = _fabrica.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IServicioCorreo>(_ => correo)));
        var (c, _) = await Ayudas.ConEmpresaAsync(fabrica);
        var e = await EscenarioAsync(c);
        var p = await HacerAsync(c, e.Cliente, new { Cabecera = CabeceraEntera(e), DiasValidez = 12, Cargos = new[] { new { Concepto = "Portes", Valor = 30m, CodigoIva = "IVA21" } } });

        (await c.PostAsJsonAsync($"/presupuestos/{p.Id}/enviar", new { Email = "compras@ejemplo.es" })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        correo.Mensajes.Should().ContainSingle().Which.Cuerpo.Should().Contain(p.NumeroCompleto).And.Contain($"{p.Validez:dd/MM/yyyy}");
        p = await VerAsync(c, p.Id);
        (p.Estado, p.EnviadoA, p.EnviadoEn is not null).Should().Be(("Enviado", "compras@ejemplo.es", true));
        (await ProblemaAsync(await c.PutAsJsonAsync($"/presupuestos/{p.Id}", new { ClienteId = e.Cliente, Lineas = Montaje() }), HttpStatusCode.Conflict, "presupuesto.no_editable")).Should().Contain("versión nueva");

        // Lo que se habla con el cliente y los días de más sí se apuntan.
        var seguido = await LeerAsync<PresupuestoDto>(await c.PutAsJsonAsync($"/presupuestos/{p.Id}/seguimiento", new { Validez = p.Validez.AddDays(7), NotasInternas = "Contesta el lunes" }));
        (seguido.Validez, seguido.Cabecera!.NotasInternas, seguido.Cabecera.Referencia, seguido.Estado).Should().Be((p.Validez.AddDays(7), "Contesta el lunes", "OF-77", "Enviado"));

        var respuesta = await c.PostAsJsonAsync($"/presupuestos/{p.Id}/version", new { });
        respuesta.StatusCode.Should().Be(HttpStatusCode.Created);
        var v2 = await VerAsync(c, (await respuesta.Content.ReadFromJsonAsync<IdDto>())!.Id);
        (v2.NumeroCompleto, v2.Version, v2.Estado, v2.Total, v2.Validez).Should().Be(($"{p.NumeroCompleto} v2", 2, "Borrador", p.Total, Ayudas.Hoy.AddDays(19)));
        v2.Cabecera.Should().Be(seguido.Cabecera);
        v2.Versiones.Select(v => (v.NumeroCompleto, v.Version, v.Situacion)).Should().Equal((v2.NumeroCompleto, 2, "Borrador"), (p.NumeroCompleto, 1, "Sustituido"));
        await ProblemaAsync(await c.PostAsJsonAsync($"/presupuestos/{p.Id}/aceptar", new { }), HttpStatusCode.Conflict, "presupuesto.no_borrador");
        await ProblemaAsync(await c.PostAsJsonAsync($"/presupuestos/{p.Id}/version", new { }), HttpStatusCode.Conflict, "presupuesto.sin_version");
        (await TextoPdfAsync(c, $"/presupuestos/{p.Id}/pdf")).Should().Contain("SUSTITUIDO").And.Contain("sustituido por una versión posterior").And.NotContain("Válido hasta");
        (await ListaAsync(c)).Should().Equal([v2.NumeroCompleto], "la anterior ya no cuenta");
        (await ListaAsync(c, "?situacion=Sustituidos")).Should().Equal(p.NumeroCompleto);

        // La versión nueva se cambia, y el número siguiente no cuenta las versiones.
        (await c.PutAsJsonAsync($"/presupuestos/{v2.Id}", new { ClienteId = e.Cliente, Lineas = Montaje(80m) })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await HacerAsync(c, e.Cliente)).NumeroCompleto.Should().EndWith("/000002");

        // Si se borra, la anterior vuelve a valer.
        (await c.DeleteAsync($"/presupuestos/{v2.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        var devuelta = await VerAsync(c, p.Id);
        (devuelta.Estado, devuelta.Versiones.Count).Should().Be(("Enviado", 0));
        await ProblemaAsync(await c.DeleteAsync($"/presupuestos/{p.Id}"), HttpStatusCode.Conflict, "presupuesto.no_borrable");
    }

    [Fact]
    public async Task Se_rechaza_con_su_motivo_y_se_puede_volver_a_abrir()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var e = await EscenarioAsync(c);
        var p = await HacerAsync(c, e.Cliente);
        (await CambiarAsync(c, p.Id, "enviado")).Should().Match<PresupuestoDto>(x => x.Estado == "Enviado" && x.EnviadoA == null && x.EnviadoEn != null);
        await ProblemaAsync(await c.PostAsJsonAsync($"/presupuestos/{p.Id}/enviado", new { }), HttpStatusCode.Conflict, "presupuesto.no_borrador");
        (await CambiarAsync(c, p.Id, "rechazar", new { Motivo = "Caro" })).Should().Match<PresupuestoDto>(x => x.Situacion == "Rechazado" && x.MotivoRechazo == "Caro" && !x.Abierto);
        (await CambiarAsync(c, p.Id, "reabrir")).Should().Match<PresupuestoDto>(x => x.Situacion == "Enviado" && x.MotivoRechazo == null);
        (await CambiarAsync(c, p.Id, "borrador")).Should().Match<PresupuestoDto>(x => x.Situacion == "Borrador" && x.EnviadoEn == null);
        (await c.DeleteAsync($"/presupuestos/{p.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await c.GetAsync($"/presupuestos/{p.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task El_pedido_que_sale_de_el_lleva_su_cabecera_y_si_se_cancela_vuelve_a_estar_enviado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var e = await EscenarioAsync(c);
        var p = await HacerAsync(c, e.Cliente, new { Cabecera = CabeceraEntera(e) });
        await CambiarAsync(c, p.Id, "enviado");

        var pedido = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = p.Id, Confirmar = true }));
        pedido = (await c.GetFromJsonAsync<PedidoDto>($"/pedidos-venta/{pedido.Id}"))!;
        (pedido.Estado, pedido.Referencia, pedido.SolicitadoPor, pedido.ComercialId, pedido.AlmacenId, pedido.DireccionEnvio, pedido.Incoterm).Should()
            .Be(("Confirmado", "OF-77", "Pepa Ruiz", e.Comercial, e.Central, "Muelle 4, Valencia", "DAP"));
        (pedido.TransportistaId, pedido.Portes, pedido.FormaPagoId, pedido.Observaciones, pedido.NotasInternas).Should()
            .Be((e.Transportista, "Pagados", e.Contado, "Precios con el transporte incluido", "Se puede bajar un 5 %"));
        (await VerAsync(c, p.Id)).Situacion.Should().Be("EnPedido");
        (await c.GetFromJsonAsync<ListaDto>("/presupuestos/lista?situacion=Aceptados"))!.Presupuestos.Should().ContainSingle().Which.AcaboEn.Should().Be($"Pedido {pedido.NumeroCompleto}");
        (await ProblemaAsync(await c.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = p.Id }), HttpStatusCode.Conflict, "presupuesto.nada_pendiente")).Should().Contain("no tiene cantidades pendientes");

        (await c.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/cancelar", new { })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await VerAsync(c, p.Id)).Situacion.Should().Be("Enviado");
        await CambiarAsync(c, p.Id, "borrador");
        (await ProblemaAsync(await c.DeleteAsync($"/presupuestos/{p.Id}"), HttpStatusCode.Conflict, "presupuesto.no_borrable")).Should().Contain("ha generado otros documentos");
    }

    [Fact]
    public async Task La_factura_con_la_que_se_acepta_lleva_su_cabecera_y_no_se_pierde_de_la_traza_al_anularla()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var e = await EscenarioAsync(c);
        var p = await HacerAsync(c, e.Cliente, new { Cabecera = CabeceraEntera(e) });
        await CambiarAsync(c, p.Id, "enviado");

        var factura = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/presupuestos/{p.Id}/aceptar", new { }));
        factura = (await c.GetFromJsonAsync<FacturaDto>($"/facturas/{factura.Id}"))!;
        (factura.Referencia, factura.Observaciones, factura.ComercialId, factura.DireccionEnvio, factura.Incoterm, factura.TransportistaNombre, factura.Portes).Should()
            .Be(("OF-77", "Precios con el transporte incluido", e.Comercial, "Muelle 4, Valencia", "DAP", "Transportes Rueda", "Pagados"));
        (factura.FormaPagoNombre, factura.FechaVencimiento, factura.Total).Should().Be(("Contado", factura.FechaEmision, p.Total));
        var aceptado = await VerAsync(c, p.Id);
        (aceptado.Situacion, aceptado.FacturaId).Should().Be(("Facturado", factura.Id));

        (await c.PostAsJsonAsync($"/facturas/{factura.Id}/anular", new { Motivo = "Error" })).IsSuccessStatusCode.Should().BeTrue();
        (await VerAsync(c, p.Id)).Situacion.Should().Be("Enviado");
        foreach (var (tipo, id) in new[] { ("Factura", factura.Id), ("Presupuesto", p.Id) })
        {
            var traza = (await c.GetFromJsonAsync<List<DocumentoTrazaDto>>($"/ventas/traza?tipo={tipo}&id={id}"))!;
            traza.Should().Contain(d => d.Id == p.Id && d.Estado == "Enviado" && d.Referencia == "OF-77").And.Contain(d => d.Id == factura.Id, tipo);
        }
    }

    [Fact]
    public async Task Sin_forma_de_pago_la_factura_vence_como_diga_la_ficha_del_cliente()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var e = await EscenarioAsync(c);
        var p = await HacerAsync(c, e.Cliente);
        var factura = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/presupuestos/{p.Id}/aceptar", new { }));
        (factura.FormaPagoNombre, factura.FechaVencimiento).Should().Be(("Giro 30 días", factura.FechaEmision.AddDays(30)));
    }

    [Fact]
    public async Task Si_no_se_puede_facturar_no_queda_nada_a_medias()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var e = await EscenarioAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja");
        var p = await HacerAsync(c, e.Cliente, lineas: [new { ProductoId = naranja, Cantidad = 5m }]);
        (await c.PostAsJsonAsync($"/productos/{naranja}/baja", new { Motivo = "Fin de campaña" })).IsSuccessStatusCode.Should().BeTrue();

        (await c.PostAsJsonAsync($"/presupuestos/{p.Id}/aceptar", new { })).IsSuccessStatusCode.Should().BeFalse("el artículo ya no se vende");
        (await VerAsync(c, p.Id)).Situacion.Should().Be("Borrador");
        (await c.GetFromJsonAsync<List<IdDto>>("/facturas"))!.Should().BeEmpty();
    }

    [Fact]
    public async Task Al_mismo_tiempo_solo_se_acepta_una_vez()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var e = await EscenarioAsync(c);
        var p = await HacerAsync(c, e.Cliente);
        var intentos = await Task.WhenAll(Enumerable.Range(0, 6).Select(i => i % 2 == 0 ? c.PostAsJsonAsync($"/presupuestos/{p.Id}/aceptar", new { })
            : c.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = p.Id })));
        intentos.Count(r => r.IsSuccessStatusCode).Should().Be(1);
        intentos.Where(r => !r.IsSuccessStatusCode).Should().OnlyContain(r => r.StatusCode == HttpStatusCode.Conflict);
        ((await c.GetFromJsonAsync<List<IdDto>>("/facturas"))!.Count + (await c.GetFromJsonAsync<List<IdDto>>("/pedidos-venta"))!.Count).Should().Be(1);
    }

    [Fact]
    public async Task El_total_lleva_el_recargo_de_equivalencia_igual_que_la_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tienda = await CrearAsync(c, "/clientes", new { Nombre = "Frutería Ana", NifFiscal = Ayudas.GenerarNif(), RecargoEquivalencia = true });
        var p = await HacerAsync(c, tienda, new { Cargos = new[] { new { Concepto = "Portes", Valor = 10m, CodigoIva = "IVA21" } } });
        p.Totales.Should().Be(new TotalesDto(110m, 23.1m, 5.72m, 138.82m));
        p.Total.Should().Be(138.82m);
        (await TextoPdfAsync(c, $"/presupuestos/{p.Id}/pdf")).Should().Contain("Recargo de equivalencia 5,72").And.Contain("138,82");

        var v = await CambiarAsync(c, p.Id, "enviado");
        v.Total.Should().Be(138.82m);
        (await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/presupuestos/{p.Id}/aceptar", new { }))).Total.Should().Be(138.82m);
    }

    [Fact]
    public async Task Caduca_se_busca_por_lo_que_le_pasa_y_se_puede_aceptar_avisando()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var e = await EscenarioAsync(c);
        (await c.PutAsJsonAsync("/parametros/ajustes", new[] { new { Clave = "ventas.dias_validez_presupuesto", Ambito = "empresa", Valor = "45" } })).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await c.PostAsJsonAsync("/series/asignaciones", new { TipoDocumento = "Presupuesto", Ambito = "Empresa", Prefijo = "OF" })).StatusCode.Should().Be(HttpStatusCode.Created);

        var borrador = await HacerAsync(c, e.Cliente, new { Cabecera = new { Referencia = "Verano" } });
        (borrador.NumeroCompleto, borrador.Validez).Should().Be(($"OF{Ayudas.Hoy.Year}/000001", Ayudas.Hoy.AddDays(45)));
        var enviado = await HacerAsync(c, e.Cliente, new { DiasValidez = 3 }, [new { Descripcion = "Poda de cítricos", Cantidad = 1m, PrecioUnitario = 60m, CodigoIva = "IVA21" }]);
        await CambiarAsync(c, enviado.Id, "enviado");
        var viejo = await HacerAsync(c, e.Cliente, new { DiasValidez = 0 });
        await CaducarAsync(viejo.Id);
        var rechazado = await HacerAsync(c, e.Cliente);
        await CambiarAsync(c, rechazado.Id, "rechazar");

        var (b, v, o, r) = (borrador.NumeroCompleto, enviado.NumeroCompleto, viejo.NumeroCompleto, rechazado.NumeroCompleto);
        (await ListaAsync(c)).Should().BeEquivalentTo(b, v, o, r);
        (await ListaAsync(c, "?situacion=Abiertos")).Should().BeEquivalentTo(b, v, o);
        (await ListaAsync(c, "?situacion=Borradores")).Should().Equal(b);
        (await ListaAsync(c, "?situacion=Enviados")).Should().Equal(v);
        (await ListaAsync(c, "?situacion=Caducados")).Should().Equal(o);
        (await ListaAsync(c, "?situacion=Rechazados")).Should().Equal(r);
        (await ListaAsync(c, $"?caducaHasta={Ayudas.Hoy.AddDays(5):yyyy-MM-dd}")).Should().BeEquivalentTo(v, o);
        (await ListaAsync(c, "?texto=verano")).Should().Equal(b);
        (await ListaAsync(c, "?texto=poda")).Should().Equal(v);
        (await ListaAsync(c, $"?texto={Uri.EscapeDataString(r[^6..])}")).Should().Equal(r);
        (await ListaAsync(c, $"?comercialId={e.Comercial}")).Should().BeEquivalentTo([v, o, r], "el primero se hizo sin comercial");
        (await ListaAsync(c, $"?clienteId={Guid.NewGuid()}")).Should().BeEmpty();

        (await VerAsync(c, viejo.Id)).Should().Match<PresupuestoDto>(x => x.Situacion == "Caducado" && x.Estado == "Borrador" && x.Abierto);
        var aceptado = await c.PostAsJsonAsync($"/presupuestos/{viejo.Id}/aceptar", new { });
        aceptado.StatusCode.Should().Be(HttpStatusCode.Created);
        Avisos(aceptado).Should().ContainSingle(a => a.Contains("valía hasta el", StringComparison.Ordinal) && a.Contains(o, StringComparison.Ordinal));
        (await VerAsync(c, viejo.Id)).Situacion.Should().Be("Facturado");
    }

    /// <summary>Como si se hubiera hecho hace una semana y valiera hasta ayer.</summary>
    private static Task CaducarAsync(Guid id) => EnLaBaseAsync("UPDATE facturacion.presupuesto SET validez = @dia WHERE id = @id", ("dia", Ayudas.Hoy.AddDays(-1)), ("id", id));

    private static async Task EnLaBaseAsync(string sql, params (string Nombre, object Valor)[] valores)
    {
        await using var conexion = new NpgsqlConnection(FabricaApiPruebas.Conexion);
        await conexion.OpenAsync();
        await using var orden = new NpgsqlCommand(sql, conexion);
        foreach (var (nombre, valor) in valores)
        {
            orden.Parameters.AddWithValue(nombre, valor);
        }

        (await orden.ExecuteNonQueryAsync()).Should().Be(1);
    }

    [Fact]
    public async Task El_albaran_que_lo_entrega_toma_su_cabecera()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var e = await EscenarioAsync(c);
        var naranja = await ArticuloAsync(c, "Naranja");
        var p = await HacerAsync(c, e.Cliente, new { Cabecera = CabeceraEntera(e) }, [new { ProductoId = naranja, Cantidad = 5m }]);
        await CambiarAsync(c, p.Id, "enviado");

        var recuperable = (await c.GetFromJsonAsync<JsonElement>($"/albaranes-venta/nuevo?clienteId={e.Cliente}")).GetProperty("documentos").EnumerateArray().Single();
        (recuperable.GetProperty("numeroCompleto").GetString(), recuperable.GetProperty("direccionEnvio").GetString(), recuperable.GetProperty("referencia").GetString()).Should()
            .Be((p.NumeroCompleto, "Muelle 4, Valencia", "OF-77"));

        var albaran = await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync("/albaranes-venta", new
        {
            ClienteId = e.Cliente, Lineas = new[] { new { PresupuestoId = p.Id, LineaPresupuestoId = p.Lineas[0].Id, Cantidad = 2m } },
        }));
        (albaran.Referencia, albaran.ComercialId, albaran.AlmacenId, albaran.DireccionEnvio, albaran.Incoterm, albaran.Portes, albaran.FormaPagoId, albaran.Observaciones).Should()
            .Be(("OF-77", e.Comercial, e.Central, "Muelle 4, Valencia", "DAP", "Pagados", e.Contado, "Precios con el transporte incluido"));
        (await VerAsync(c, p.Id)).Situacion.Should().Be("EntregadoParcial");
        (await c.PostAsJsonAsync($"/albaranes-venta/{albaran.Id}/anular", new { Motivo = "Error" })).IsSuccessStatusCode.Should().BeTrue();
        (await VerAsync(c, p.Id)).Situacion.Should().Be("Enviado");
    }

    [Fact]
    public async Task El_cliente_ve_en_su_portal_los_que_se_le_han_mandado()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var e = await EscenarioAsync(c);
        var (borrador, enviado) = (await HacerAsync(c, e.Cliente), await HacerAsync(c, e.Cliente));
        await CambiarAsync(c, enviado.Id, "enviado");
        var acceso = await LeerAsync<JsonElement>(await c.PostAsJsonAsync($"/clientes/{e.Cliente}/portal/acceso", new { DiasValidez = 5 }));
        using var portal = _fabrica.CreateClient();
        portal.DefaultRequestHeaders.Authorization = new("Bearer", acceso.GetProperty("token").GetString());

        var suyos = (await portal.GetFromJsonAsync<JsonElement>("/portal/resumen")).GetProperty("presupuestos").EnumerateArray().Select(x => (x.GetProperty("numeroCompleto").GetString(), x.GetProperty("estado").GetString()));
        suyos.Should().Equal((enviado.NumeroCompleto, "Pendiente"));
        (await portal.GetAsync($"/portal/presupuestos/{enviado.Id}/pdf")).StatusCode.Should().Be(HttpStatusCode.OK);
        (await portal.GetAsync($"/portal/presupuestos/{borrador.Id}/pdf")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task El_impreso_lleva_sus_condiciones_y_donde_firmar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var e = await EscenarioAsync(c);
        var p = await HacerAsync(c, e.Cliente, new { Cabecera = CabeceraEntera(e) });
        var texto = await TextoPdfAsync(c, $"/presupuestos/{p.Id}/pdf");
        foreach (var dato in new[] { "OF-77", "Pepa Ruiz", "10 días desde el pedido", "Contado", "Marta Gil", "Transportes Rueda", "DAP", "Muelle 4", "Precios con el transporte incluido", "Conforme del cliente" })
        {
            texto.Should().Contain(dato);
        }

        texto.Should().NotContain("bajar un 5", "las notas internas no salen de casa");
    }

    [Fact]
    public async Task Los_de_antes_sin_cabecera_siguen_valiendo_con_la_del_cliente()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var e = await EscenarioAsync(c);
        var (uno, otro) = (await HacerAsync(c, e.Cliente), await HacerAsync(c, e.Cliente));
        foreach (var id in new[] { uno.Id, otro.Id })
        {
            await EnLaBaseAsync("UPDATE facturacion.presupuesto SET portes = NULL, comercial_id = NULL, comercial_nombre = NULL, incoterm = NULL, observaciones = NULL, impuestos = '[]' WHERE id = @id", ("id", id));
        }

        var visto = await VerAsync(c, uno.Id);
        (visto.Cabecera!.ComercialNombre, visto.Cabecera.Incoterm, visto.Totales.Total).Should().Be(("Marta Gil", "FCA", 121m));
        (await ListaAsync(c, "?texto=turia")).Should().HaveCount(2);
        (await CambiarAsync(c, uno.Id, "enviado")).Cabecera!.ComercialNombre.Should().Be("Marta Gil", "se queda con ella al tocarlo");
        (await LeerAsync<FacturaDto>(await c.PostAsJsonAsync($"/presupuestos/{otro.Id}/aceptar", new { }))).Should().Match<FacturaDto>(f => f.ComercialId == e.Comercial && f.Incoterm == "FCA");
    }
}
