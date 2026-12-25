using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>La venta en el mostrador: el precio de etiqueta, cobrar de varias maneras, dejar a deber, dar factura y los tickets que se dejan a medias.</summary>
public sealed class PuestoDeVentaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public PuestoDeVentaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static async Task<JsonElement> LeerAsync(HttpClient c, string ruta) => await c.GetFromJsonAsync<JsonElement>(ruta);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp)
    {
        resp.IsSuccessStatusCode.Should().BeTrue("{0}", await resp.Content.ReadAsStringAsync());
        return resp.StatusCode == HttpStatusCode.NoContent ? default : await resp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo) => await JsonAsync(await c.PostAsJsonAsync(ruta, cuerpo));

    private static async Task<string> RechazoAsync(HttpResponseMessage resp, HttpStatusCode estado = HttpStatusCode.BadRequest)
    {
        resp.StatusCode.Should().Be(estado, await resp.Content.ReadAsStringAsync());
        return (await resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString()!;
    }

    private static Guid Id(JsonElement e, string nombre = "id") => e.GetProperty(nombre).GetGuid();

    private static decimal N(JsonElement e, string nombre) => e.GetProperty(nombre).GetDecimal();

    private static string? T(JsonElement e, string nombre) => e.GetProperty(nombre).GetString();

    private static JsonElement[] L(JsonElement e, string? nombre = null) => (nombre is null ? e : e.GetProperty(nombre)).EnumerateArray().ToArray();

    private static async Task<JsonElement> ClienteAsync(HttpClient c, string nombre = "Bar La Plaza SL", string? nif = null, object? mas = null)
    {
        var datos = new Dictionary<string, object?>
        {
            ["Nombre"] = nombre, ["NifFiscal"] = nif ?? "B12345674", ["Calle"] = "Mayor 1", ["CodigoPostal"] = "30001", ["Poblacion"] = "Murcia", ["Provincia"] = "Murcia",
        };
        foreach (var p in mas?.GetType().GetProperties() ?? [])
        {
            datos[p.Name] = p.GetValue(mas);
        }

        return await CrearAsync(c, "/clientes", datos);
    }

    /// <summary>Un artículo que se vende a 12,10 € con IVA.</summary>
    private static async Task<Guid> ArticuloAsync(HttpClient c, string nombre = "Aceite 1 L", decimal precio = 10m, string iva = "IVA21", bool controlar = false) =>
        Id(await CrearAsync(c, "/productos", new { Nombre = nombre, PrecioUnitario = precio, CodigoIva = iva, Tipo = "Bien", ControlarStock = controlar }));

    /// <summary>Un artículo que lleva existencias, con las que haya.</summary>
    private static async Task<Guid> ConExistenciasAsync(HttpClient c, string nombre, decimal cuantas)
    {
        var articulo = await ArticuloAsync(c, nombre, controlar: true);
        var almacen = Id(await CrearAsync(c, "/inventario/almacenes", new { Codigo = "T1", Nombre = "Tienda" }));
        await CrearAsync(c, "/inventario/entrada", new { ProductoId = articulo, AlmacenId = almacen, Cantidad = cuantas });
        return articulo;
    }

    private static object[] Uno(Guid articulo, decimal cantidad = 1m) => [new { ProductoId = articulo, Cantidad = cantidad }];

    private static object[] Libre(decimal precio, string texto = "Encargo", decimal cantidad = 1m) => [new { Descripcion = texto, Cantidad = cantidad, PrecioConIva = precio, CodigoIva = "IVA21" }];

    private static async Task<decimal> PendienteAsync(HttpClient c, Guid id) => N(await LeerAsync(c, $"/facturas/{id}/saldo"), "pendiente");

    private static async Task<JsonElement[]> CobrosAsync(HttpClient c) => L(await LeerAsync(c, $"/informes/cierre-caja?dia={Ayudas.Hoy:yyyy-MM-dd}"), "cobrosPorMetodo");

    [Fact]
    public async Task El_precio_es_el_de_la_etiqueta_y_se_paga_de_varias_maneras_con_su_cambio()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var aceite = await ArticuloAsync(c);
        object[] lineas = [new { ProductoId = aceite, Cantidad = 3m }, new { Descripcion = "Bolsa", Cantidad = 1m, PrecioConIva = 0.10m, CodigoIva = "IVA21" }, new { ProductoId = aceite, Cantidad = 1m, PorcentajeDescuento = 50m }];
        var previsto = await CrearAsync(c, "/tickets/prever", new { Lineas = lineas });
        // 36,30 + 0,10 + 6,05: lo que dice la etiqueta, al céntimo.
        N(previsto, "total").Should().Be(42.45m);
        L(previsto, "lineas").Select(l => (N(l, "precio"), N(l, "importe"))).Should().Equal((12.10m, 36.30m), (0.10m, 0.10m), (12.10m, 6.05m));
        T(previsto, "necesitaFactura").Should().BeNull();
        T(previsto, "serie").Should().Be("T");
        L(await LeerAsync(c, "/tickets/ultimos")).Should().BeEmpty("prever no vende nada");

        object[] cobros = [new { Metodo = "Tarjeta", Importe = 30m }, new { Metodo = "Efectivo", Importe = 12.45m, Entregado = 20m }];
        var ticket = await CrearAsync(c, "/tickets", new { Lineas = lineas, TotalPrevisto = 42.45m, Cobros = cobros });
        (T(ticket, "tipo"), N(ticket, "total"), T(ticket, "formaPagoNombre")).Should().Be(("Simplificada", 42.45m, "Tarjeta y efectivo"));
        (await PendienteAsync(c, Id(ticket))).Should().Be(0m);
        (await CobrosAsync(c)).Select(m => (T(m, "metodo"), N(m, "importe"))).Should().BeEquivalentTo([("Tarjeta", 30m), ("Efectivo", 12.45m)], "lo que entra en la caja, no lo que se entrega");

        var ultima = L(await LeerAsync(c, "/tickets/ultimos")).Single();
        (Id(ultima), T(ultima, "metodos"), N(ultima, "pendiente"), ultima.GetProperty("esFactura").GetBoolean()).Should().Be((Id(ticket), "Tarjeta y efectivo", 0m, false));
        T(ultima, "hora").Should().NotBeNull();

        var pdf = await c.GetByteArrayAsync($"/facturas/{Id(ticket)}/pdf");
        using var documento = PdfDocument.Open(pdf);
        var texto = documento.GetPages().Single().Text;
        texto.Should().Contain("Entregado").And.Contain("20,00").And.Contain("Cambio").And.Contain("7,55").And.Contain("42,45");
        documento.GetPage(1).Width.Should().BeApproximately(204, 25, "va en el rollo de la impresora de tickets");

        var dibujo = await c.GetAsync(new Uri($"/facturas/{Id(ticket)}/rollo.svg", UriKind.Relative));
        dibujo.Content.Headers.ContentType!.MediaType.Should().Be("image/svg+xml");
        (await dibujo.Content.ReadAsStringAsync()).Should().Contain("viewBox=\"0 0 ").And.Contain("pt\"");
    }

    [Theory]
    [InlineData("Verifactu", true)]
    [InlineData("Sii", false)]
    public async Task El_papel_dice_el_impuesto_que_es_y_lleva_el_QR_solo_si_toca(string modalidad, bool conQr)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        if (modalidad == "Verifactu")
        {
            await Ayudas.ActivarVerifactuAsync(c);
        }
        else
        {
            await JsonAsync(await c.PutAsJsonAsync("/empresas/actual/modalidad-facturacion", new { ModalidadFacturacion = modalidad }));
        }

        await CrearAsync(c, "/tipos-iva/canarias", new { });
        var ticket = await CrearAsync(c, "/tickets", new
        {
            Lineas = new[] { new { Descripcion = "Plátanos", Cantidad = 2m, PrecioConIva = 1.07m, CodigoIva = "IGIC7" }, new { Descripcion = "Gofio", Cantidad = 1m, PrecioConIva = 3m, CodigoIva = "IGIC0" } },
            Cobros = new[] { new { Metodo = "Efectivo", Importe = 5.14m } },
        });

        using var documento = PdfDocument.Open(await c.GetByteArrayAsync($"/facturas/{Id(ticket)}/pdf"));
        var texto = documento.GetPages().Single().Text.Replace(" ", string.Empty, StringComparison.Ordinal);
        texto.Should().Contain("IGIC7%de2,00€").And.Contain("CuotaIGIC").And.Contain("IGICincluido").And.NotContain("IVA");
        texto.Contains("QRtributario", StringComparison.Ordinal).Should().Be(conQr);
        texto.Contains("VERI*FACTU", StringComparison.Ordinal).Should().Be(conQr);
    }

    [Fact]
    public async Task Lo_que_no_se_paga_lo_debe_un_cliente_conocido_y_cuenta_en_su_riesgo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        object Parte(Guid? clienteId, decimal importe) => new { Lineas = Libre(100m), ClienteId = clienteId, Cobros = importe > 0m ? new object[] { new { Metodo = "Efectivo", Importe = importe } } : [] };
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", Parte(null, 60m)))).Should().Be("ticket.sin_cobrar");
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", Parte(null, 100.01m)))).Should().Be("ticket.cobro_excedido");
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", new { Lineas = Libre(100m), Cobros = new[] { new { Metodo = "Efectivo", Importe = 100m, Entregado = 50m } } }))).Should().Be("ticket.entregado_corto");
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", new { Lineas = Libre(100m), Cobros = new[] { new { Metodo = " ", Importe = 100m } } }))).Should().Be("ticket.cobro_sin_metodo");

        var cliente = Id(await ClienteAsync(c, mas: new { LimiteRiesgo = 50m }));
        var ticket = await CrearAsync(c, "/tickets", Parte(cliente, 60m));
        // El número es el primero: los rechazados no gastan ninguno.
        T(ticket, "numeroCompleto").Should().EndWith("/000001");
        (await PendienteAsync(c, Id(ticket))).Should().Be(40m);
        N(L(await LeerAsync(c, "/tickets/ultimos")).Single(), "pendiente").Should().Be(40m);

        await JsonAsync(await c.PutAsJsonAsync("/empresas/actual/control-riesgo", new { ControlRiesgo = "Bloqueo" }));
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", Parte(cliente, 60m)), HttpStatusCode.Conflict)).Should().Be("riesgo.superado");
        // Pagándolo todo no debe nada: el límite no cuenta.
        T(await CrearAsync(c, "/tickets", Parte(cliente, 100m)), "numeroCompleto").Should().EndWith("/000002");
        using var forzado = new HttpRequestMessage(HttpMethod.Post, "/tickets") { Content = JsonContent.Create(Parte(cliente, 90m)) };
        forzado.Headers.Add("X-Forzar-Riesgo", "true");
        await JsonAsync(await c.SendAsync(forzado));

        await JsonAsync(await c.PutAsJsonAsync("/empresas/actual/control-riesgo", new { ControlRiesgo = "ForzarContado" }));
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", Parte(cliente, 60m)), HttpStatusCode.Conflict)).Should().Be("ticket.hay_que_cobrarlo");
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", new { Lineas = Libre(100m), ClienteId = cliente, Completa = true, Cobros = Array.Empty<object>() }), HttpStatusCode.Conflict)).Should().Be("ticket.hay_que_cobrarlo");
    }

    [Fact]
    public async Task Se_da_una_factura_completa_al_mismo_precio_y_ya_pagada()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        // Lo que se añade por defecto a las facturas no se le puede sumar a quien paga lo que dice la etiqueta.
        await CrearAsync(c, "/parametros/cargos-defecto", new { Concepto = "Gestión", Valor = 3m, CodigoIva = "IVA21", Activo = true });
        var aceite = await ConExistenciasAsync(c, "Aceite 1 L", 5m);
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", new { Lineas = Uno(aceite), Completa = true }))).Should().Be("ticket.factura_sin_cliente");

        var cliente = Id(await ClienteAsync(c));
        var previsto = await CrearAsync(c, "/tickets/prever", new { Lineas = Uno(aceite, 2m), ClienteId = cliente, Completa = true });
        (N(previsto, "total"), N(L(previsto, "lineas").Single(), "hay")).Should().Be((24.20m, 5m));
        var factura = await CrearAsync(c, "/tickets", new { Lineas = Uno(aceite, 2m), ClienteId = cliente, Completa = true, TotalPrevisto = 24.20m, Cobros = new[] { new { Metodo = "Bizum", Importe = 24.20m } } });
        (T(factura, "tipo"), T(factura, "clienteNif"), N(factura, "total")).Should().Be(("Ordinaria", "B12345674", 24.20m));
        T(factura, "numeroCompleto").Should().NotStartWith("T");
        (await PendienteAsync(c, Id(factura))).Should().Be(0m);
        N(await LeerAsync(c, $"/inventario/disponibilidad/{aceite}"), "disponibleTotal").Should().Be(3m, "sale del almacén una sola vez");
        L(await LeerAsync(c, "/tickets/ultimos")).Single().GetProperty("esFactura").GetBoolean().Should().BeTrue();

        // En una hoja, o en el rollo con todo lo que lleva una factura.
        using var hoja = PdfDocument.Open(await c.GetByteArrayAsync($"/facturas/{Id(factura)}/pdf"));
        hoja.GetPage(1).Width.Should().BeGreaterThan(500);
        using var rollo = PdfDocument.Open(await c.GetByteArrayAsync($"/facturas/{Id(factura)}/pdf?rollo=true"));
        rollo.GetPage(1).Width.Should().BeLessThan(240);
        rollo.GetPage(1).Text.Should().Contain("B12345674").And.Contain("Mayor 1").And.Contain("20,00", "la base va aparte de la cuota").And.Contain("4,20");
    }

    [Fact]
    public async Task Hay_ventas_que_no_pueden_ir_en_un_ticket()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        async Task<string?> PorqueAsync(object cuerpo) => T(await CrearAsync(c, "/tickets/prever", cuerpo), "necesitaFactura");
        (await PorqueAsync(new { Lineas = Libre(3000m) })).Should().BeNull();
        (await PorqueAsync(new { Lineas = Libre(3000.01m) })).Should().Contain("3.000,00 €");
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", new { Lineas = Libre(3000.01m) }))).Should().Be("ticket.importe_excedido");

        var sociedad = Id(await ClienteAsync(c));
        var particular = Id(await ClienteAsync(c, "Ana Ruiz", "12345678Z"));
        (await PorqueAsync(new { Lineas = Libre(400m), ClienteId = sociedad })).Should().BeNull();
        (await PorqueAsync(new { Lineas = Libre(400.01m), ClienteId = sociedad })).Should().Contain("es una empresa");
        (await PorqueAsync(new { Lineas = Libre(400.01m), ClienteId = particular })).Should().BeNull();
        (await PorqueAsync(new { Lineas = Libre(400.01m), ClienteId = sociedad, Completa = true })).Should().BeNull();
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", new { Lineas = Libre(400.01m), ClienteId = sociedad }))).Should().Be("ticket.necesita_factura");

        var fuera = Id(await ClienteAsync(c, "Kunde GmbH", "A28123453", new { Pais = "DE", NifIva = "DE136695976", RegimenIva = "Intracomunitario" }));
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", new { Lineas = Libre(20m), ClienteId = fuera }))).Should().Be("ticket.necesita_factura");
        // El primer ticket que sale es el número uno: ninguno de los rechazados ha gastado número.
        T(await CrearAsync(c, "/tickets", new { Lineas = Libre(20m) }), "numeroCompleto").Should().EndWith("/000001");

        await JsonAsync(await c.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "Ticket", Fecha = Ayudas.Hoy } }));
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", new { Lineas = Libre(20m) }))).Should().Be("ticket.periodo_bloqueado");
    }

    [Fact]
    public async Task Pedirlo_dos_veces_no_lo_repite_y_si_el_total_ha_cambiado_no_se_emite()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var aceite = await ConExistenciasAsync(c, "Aceite 1 L", 10m);
        var id = Guid.NewGuid();
        object Ticket(decimal previsto) => new { Id = id, Lineas = Uno(aceite), TotalPrevisto = previsto, Cobros = new[] { new { Metodo = "Efectivo", Importe = 12.10m } } };
        (await RechazoAsync(await c.PostAsJsonAsync("/tickets", Ticket(11m)), HttpStatusCode.Conflict)).Should().Be("ticket.total_distinto");

        var dos = await Task.WhenAll(CrearAsync(c, "/tickets", Ticket(12.10m)), CrearAsync(c, "/tickets", Ticket(12.10m)));
        dos.Select(t => (Id(t), T(t, "numeroCompleto"))).Distinct().Should().ContainSingle().Which.Item1.Should().Be(id);
        await CrearAsync(c, "/tickets", Ticket(12.10m));
        L(await LeerAsync(c, "/tickets/ultimos")).Should().ContainSingle();
        (await CobrosAsync(c)).Sum(m => N(m, "importe")).Should().Be(12.10m);
        N(await LeerAsync(c, $"/inventario/disponibilidad/{aceite}"), "disponibleTotal").Should().Be(9m);

        // Igual con una factura.
        var cliente = Id(await ClienteAsync(c));
        var otra = new { Id = Guid.NewGuid(), Lineas = Uno(aceite), ClienteId = cliente, Completa = true, Cobros = new[] { new { Metodo = "Efectivo", Importe = 12.10m } } };
        T(await CrearAsync(c, "/tickets", otra), "numeroCompleto").Should().Be(T(await CrearAsync(c, "/tickets", otra), "numeroCompleto"));
    }

    [Fact]
    public async Task Se_ofrecen_los_que_mas_se_venden_con_el_precio_del_cliente_y_lo_que_queda()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var familia = Id(await CrearAsync(c, "/familias", new { Nombre = "Bebidas" }));
        var agua = Id(await CrearAsync(c, "/productos", new { Nombre = "Agua", PrecioUnitario = 1m, CodigoIva = "IVA10", Tipo = "Bien", FamiliaId = familia }));
        var zumo = await ConExistenciasAsync(c, "Zumo", 4m);
        await ArticuloAsync(c, "Vino");
        async Task<string?[]> OfrecidosAsync(string consulta = "") => L(await LeerAsync(c, $"/tickets/articulos{consulta}")).Select(a => T(a, "nombre")).ToArray();
        (await OfrecidosAsync()).Should().Equal("Agua", "Vino", "Zumo");
        await CrearAsync(c, "/tickets", new { Lineas = Uno(zumo) });
        (await OfrecidosAsync()).Should().Equal("Zumo", "Agua", "Vino");
        (await OfrecidosAsync("?texto=vin")).Should().Equal("Vino");
        (await OfrecidosAsync($"?familiaId={familia}")).Should().Equal("Agua");

        var cliente = Id(await ClienteAsync(c));
        await JsonAsync(await c.PutAsJsonAsync("/precios-especiales/precios", new { ClienteId = cliente, ProductoId = zumo, Precio = 8m }));
        var suyo = L(await LeerAsync(c, $"/tickets/articulos?texto=zumo&clienteId={cliente}")).Single();
        (N(suyo, "precio"), N(suyo, "hay")).Should().Be((9.68m, 3m));
        var previsto = await CrearAsync(c, "/tickets/prever", new { Lineas = Uno(zumo, 5m), ClienteId = cliente });
        T(L(previsto, "lineas").Single(), "deDonde").Should().Be("Precio especial del cliente");
        N(L(previsto, "lineas").Single(), "hay").Should().Be(3m);
        L(previsto, "avisos").Should().BeEmpty("ya lo dice la línea");
        var enDos = await CrearAsync(c, "/tickets/prever", new { Lineas = Uno(zumo, 2m).Concat(Uno(zumo, 2m)), ClienteId = cliente });
        L(enDos, "avisos").Single().GetString().Should().Contain("«Zumo»: quedan 3 disponibles y se entregan 4");
        T(L(await CrearAsync(c, "/tickets/prever", new { Lineas = Uno(agua), ClienteId = cliente }), "lineas").Single(), "deDonde").Should().BeNull();
    }

    [Fact]
    public async Task Un_ticket_a_medias_lo_sigue_cualquiera_y_solo_uno()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var aceite = await ArticuloAsync(c);
        object Aparcar(string? nombre) => new
        {
            Nombre = nombre, Total = 24.20m, ConFactura = false,
            Lineas = new object[] { new { ProductoId = aceite, Descripcion = "Aceite 1 L", Cantidad = 2m }, new { Descripcion = "Encargo", Cantidad = 1m, PrecioConIva = 5m, Descuento = 10m, CodigoIva = "IVA21" } },
        };
        var guardado = await CrearAsync(c, "/tickets/aparcados", Aparcar("Mesa 4"));
        await CrearAsync(c, "/tickets/aparcados", Aparcar(null));
        L(await LeerAsync(c, "/tickets/aparcados")).Select(t => T(t, "nombre")).Should().HaveCount(2).And.StartWith("Mesa 4");
        L(await LeerAsync(c, "/tickets/ultimos")).Should().BeEmpty("no es una venta");

        var otro = await EntraAsync(c, empresa, "Luis", "usuario");
        var recuperado = await JsonAsync(await otro.PostAsync(new Uri($"/tickets/aparcados/{Id(guardado)}/recuperar", UriKind.Relative), null));
        L(recuperado, "lineas").Select(l => (N(l, "cantidad"), T(l, "descripcion"))).Should().Equal((2m, "Aceite 1 L"), (1m, "Encargo"));
        (await RechazoAsync(await c.PostAsync(new Uri($"/tickets/aparcados/{Id(guardado)}/recuperar", UriKind.Relative), null), HttpStatusCode.NotFound)).Should().Be("ticket.aparcado_no_encontrado");
        var queda = L(await LeerAsync(otro, "/tickets/aparcados")).Single();
        (await c.DeleteAsync(new Uri($"/tickets/aparcados/{Id(queda)}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        L(await LeerAsync(c, "/tickets/aparcados")).Should().BeEmpty();

        var (ajeno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, "/tickets/aparcados", Aparcar("Mesa 5"));
        L(await LeerAsync(ajeno, "/tickets/aparcados")).Should().BeEmpty("es de otra empresa");

        var lee = await EntraAsync(c, empresa, "Eva", "solo_lectura");
        (await lee.PostAsJsonAsync("/tickets", new { Lineas = Uno(aceite) })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await lee.GetAsync(new Uri("/tickets/aparcados", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Lo_vendido_en_el_mostrador_se_corrige_y_se_anula_como_lo_demas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var aceite = await ArticuloAsync(c);
        var cliente = Id(await ClienteAsync(c));
        async Task<JsonElement> VenderAsync(bool completa) =>
            await CrearAsync(c, "/tickets", new { Lineas = Uno(aceite, 3m), ClienteId = cliente, Completa = completa, Cobros = new[] { new { Metodo = "Efectivo", Importe = 36.30m } } });

        foreach (var completa in new[] { false, true })
        {
            var venta = await VenderAsync(completa);
            var propuesta = await LeerAsync(c, $"/facturas/rectificar/propuesta?ids={Id(venta)}");
            var linea = L(L(propuesta, "facturas").Single(), "lineas").Single();
            var abono = await CrearAsync(c, "/facturas/rectificar",
                new { FacturaIds = new[] { Id(venta) }, Causa = "DevolucionMercancia", Metodo = "Diferencias", Lineas = new[] { new { LineaId = Id(linea), Cantidad = 2m } } });
            N(abono, "total").Should().Be(-12.10m, "se devuelve lo que pagó por una unidad");
            T(abono, "codigoTipo").Should().Be(completa ? "R1" : "R5");
        }

        var cobrada = await VenderAsync(false);
        (await RechazoAsync(await c.PostAsJsonAsync($"/facturas/{Id(cobrada)}/anular", new { Motivo = "Error" }), HttpStatusCode.Conflict)).Should().Be("factura.con_cobros");
        var anulada = await CrearAsync(c, "/tickets", new { Lineas = Uno(aceite, 3m), ClienteId = cliente, Cobros = Array.Empty<object>() });
        await JsonAsync(await c.PostAsJsonAsync($"/facturas/{Id(anulada)}/anular", new { Motivo = "Error" }));
        L(await LeerAsync(c, "/tickets/ultimos")).Single(v => Id(v) == Id(anulada)).GetProperty("anulada").GetBoolean().Should().BeTrue();
    }

    private async Task<HttpClient> EntraAsync(HttpClient jefe, Guid empresa, string nombre, string rol)
    {
        var email = Ayudas.EmailUnico();
        var invitado = await CrearAsync(jefe, "/usuarios/invitar", new { Email = email, Nombre = nombre, Rol = rol });
        var suyo = _fabrica.CreateClient();
        await JsonAsync(await suyo.PostAsJsonAsync("/auth/restablecer", new { Token = T(invitado, "enlaceContrasena"), NuevaContrasena = "contrasena123" }));
        suyo.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await CrearAsync(suyo, "/auth/login", new { Email = email, Contrasena = "contrasena123" }), "token"));
        suyo.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await JsonAsync(await suyo.PostAsync(new Uri($"/empresas/{empresa}/seleccionar", UriKind.Relative), null)), "token"));
        return suyo;
    }
}
