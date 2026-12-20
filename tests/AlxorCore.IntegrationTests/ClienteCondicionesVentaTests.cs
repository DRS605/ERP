using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Ficha de cliente, parte comercial (T3a): condiciones de venta por defecto (pronto pago, portes,
/// Incoterm, observaciones para documentos), notas internas y cliente potencial. Pedidos y facturas toman
/// esas condiciones cuando no indican otras, y a un cliente potencial solo se le hacen presupuestos.
/// </summary>
public sealed class ClienteCondicionesVentaTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ClienteCondicionesVentaTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record ClienteResp(
        Guid Id, string Nombre, bool EsPotencial, string? Observaciones, string? ObservacionesDocumentos,
        decimal DescuentoProntoPago, string Portes, string? Incoterm, string? Email);

    private sealed record FacturaResp(
        Guid Id, decimal BaseImponible, decimal Total, decimal DescuentoProntoPago, string? Incoterm, string Portes, string? Observaciones,
        Guid? ComercialId, string? ComercialNombre, Guid? TransportistaId, string? TransportistaNombre);

    private sealed record PedidoResp(
        Guid Id, Guid? ComercialId, string? ComercialNombre, string? Incoterm, Guid? TransportistaId, string? TransportistaNombre,
        string Portes, string? Observaciones);

    private sealed record ProblemaResp(string? Title, string? Codigo);

    private sealed record ErrorFila(int Fila, string Mensaje);

    private sealed record ResultadoImportacion(int Total, int Correctas, int Importadas, bool Previsualizacion, IReadOnlyList<ErrorFila> Errores);

    private static object Linea(decimal precio = 100m) => new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = precio, CodigoIva = "IVA21" };

    private static object LineaPedido => new { Descripcion = "Caja", Cantidad = 2m, PrecioUnitario = 50m, CodigoIva = "IVA21" };

    private static async Task<Guid> CrearAsync(HttpClient c, object cuerpo)
    {
        var r = await c.PostAsJsonAsync("/clientes", cuerpo);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    /// <summary>Cliente con todas las condiciones de venta rellenas, comercial y transportista habituales.</summary>
    private static async Task<(Guid Cliente, Guid Comercial, Guid Transportista)> ClienteConCondicionesAsync(HttpClient c)
    {
        var comercial = (await (await c.PostAsJsonAsync("/comerciales", new { Nombre = "Ana Vega", ComisionPorcentaje = 3m })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var transportista = (await (await c.PostAsJsonAsync("/transportistas", new { Nombre = "Transportes Sur SA" })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var cliente = await CrearAsync(c, new
        {
            Nombre = "Exportadora Levante SL",
            NifFiscal = "B12345674",
            ComercialId = comercial,
            TransportistaHabitualId = transportista,
            DescuentoProntoPago = 2m,
            Portes = "Debidos",
            Incoterm = "fca",
            ObservacionesDocumentos = "Descargar en muelle 3.",
            Observaciones = "Pide siempre el certificado de origen.",
        });
        return (cliente, comercial, transportista);
    }

    [Fact]
    public async Task La_ficha_guarda_y_devuelve_las_condiciones_de_venta_y_las_notas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (id, _, _) = await ClienteConCondicionesAsync(c);

        var leido = (await c.GetFromJsonAsync<ClienteResp>($"/clientes/{id}"))!;
        leido.DescuentoProntoPago.Should().Be(2m);
        leido.Portes.Should().Be("Debidos");
        leido.Incoterm.Should().Be("FCA");
        leido.ObservacionesDocumentos.Should().Be("Descargar en muelle 3.");
        leido.Observaciones.Should().Be("Pide siempre el certificado de origen.");
        leido.EsPotencial.Should().BeFalse();

        // Un PUT parcial que no las menciona las conserva.
        (await c.PutAsJsonAsync($"/clientes/{id}", new { Nombre = "Exportadora Levante SL", Email = "admin@levante.es" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var tras = (await c.GetFromJsonAsync<ClienteResp>($"/clientes/{id}"))!;
        tras.Email.Should().Be("admin@levante.es");
        tras.Incoterm.Should().Be("FCA");
        tras.Portes.Should().Be("Debidos");
        tras.DescuentoProntoPago.Should().Be(2m);
        tras.Observaciones.Should().Be("Pide siempre el certificado de origen.");

        // Y se pueden quitar.
        (await c.PutAsJsonAsync($"/clientes/{id}", new { Incoterm = (string?)null, Portes = "NoAplica", DescuentoProntoPago = 0m, ObservacionesDocumentos = (string?)null }))
            .StatusCode.Should().Be(HttpStatusCode.OK);
        var limpio = (await c.GetFromJsonAsync<ClienteResp>($"/clientes/{id}"))!;
        limpio.Incoterm.Should().BeNull();
        limpio.Portes.Should().Be("NoAplica");
        limpio.DescuentoProntoPago.Should().Be(0m);
        limpio.ObservacionesDocumentos.Should().BeNull();
        limpio.Observaciones.Should().Be("Pide siempre el certificado de origen.");
    }

    [Theory]
    [InlineData("{\"nombre\":\"X\",\"incoterm\":\"DAT\"}", "cliente.incoterm_invalido")]
    [InlineData("{\"nombre\":\"X\",\"descuentoProntoPago\":120}", "cliente.pronto_pago_invalido")]
    public async Task Rechaza_condiciones_no_validas_con_400(string json, string codigo)
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await c.PostAsync("/clientes", new StringContent(json, System.Text.Encoding.UTF8, "application/json"));

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be(codigo);
    }

    [Fact]
    public async Task La_factura_sin_condiciones_toma_las_de_la_ficha()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, comercial, transportista) = await ClienteConCondicionesAsync(c);

        var r = await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = new[] { Linea() } });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        var f = (await r.Content.ReadFromJsonAsync<FacturaResp>())!;

        f.DescuentoProntoPago.Should().Be(2m);
        f.BaseImponible.Should().Be(98m); // 100 − 2 % de pronto pago
        f.Incoterm.Should().Be("FCA");
        f.Portes.Should().Be("Debidos");
        f.Observaciones.Should().Be("Descargar en muelle 3.");
        f.ComercialId.Should().Be(comercial);
        f.ComercialNombre.Should().Be("Ana Vega");
        f.TransportistaId.Should().Be(transportista);
        f.TransportistaNombre.Should().Be("Transportes Sur SA");
    }

    [Fact]
    public async Task Lo_indicado_en_la_factura_manda_sobre_la_ficha()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, _, _) = await ClienteConCondicionesAsync(c);

        var f = (await (await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente,
            Lineas = new[] { Linea() },
            DescuentoProntoPago = 0m,
            Incoterm = "",
            Portes = "Pagados",
            Observaciones = "",
        })).Content.ReadFromJsonAsync<FacturaResp>())!;

        f.DescuentoProntoPago.Should().Be(0m);
        f.BaseImponible.Should().Be(100m);
        f.Incoterm.Should().BeNull();
        f.Portes.Should().Be("Pagados");
        f.Observaciones.Should().BeNull();

        var otra = (await (await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente,
            Lineas = new[] { Linea() },
            DescuentoProntoPago = 5m,
            Incoterm = "DAP",
            Observaciones = "Entrega urgente.",
        })).Content.ReadFromJsonAsync<FacturaResp>())!;
        otra.DescuentoProntoPago.Should().Be(5m);
        otra.Incoterm.Should().Be("DAP");
        otra.Portes.Should().Be("Debidos");
        otra.Observaciones.Should().Be("Entrega urgente.");
    }

    [Fact]
    public async Task El_pedido_toma_la_cabecera_de_la_ficha_y_la_factura_del_pedido_la_respeta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, comercial, transportista) = await ClienteConCondicionesAsync(c);

        var r = await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = new[] { LineaPedido } });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        var p = (await r.Content.ReadFromJsonAsync<PedidoResp>())!;

        p.ComercialId.Should().Be(comercial);
        p.ComercialNombre.Should().Be("Ana Vega");
        p.TransportistaId.Should().Be(transportista);
        p.TransportistaNombre.Should().Be("Transportes Sur SA");
        p.Incoterm.Should().Be("FCA");
        p.Portes.Should().Be("Debidos");
        p.Observaciones.Should().Be("Descargar en muelle 3.");

        // Un pedido con su propia cabecera la conserva; sin Incoterm a propósito, la factura tampoco lo lleva.
        var propio = (await (await c.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = cliente,
            Lineas = new[] { LineaPedido },
            Incoterm = "",
            Portes = "Pagados",
            Observaciones = "Pedido de muestra.",
        })).Content.ReadFromJsonAsync<PedidoResp>())!;
        propio.Incoterm.Should().BeNull();
        propio.Portes.Should().Be("Pagados");
        propio.Observaciones.Should().Be("Pedido de muestra.");

        (await c.PostAsync($"/pedidos-venta/{propio.Id}/confirmar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var facturada = await c.PostAsJsonAsync($"/pedidos-venta/{propio.Id}/facturar", new { });
        facturada.StatusCode.Should().Be(HttpStatusCode.Created, await facturada.Content.ReadAsStringAsync());
        var f = (await facturada.Content.ReadFromJsonAsync<FacturaResp>())!;
        f.Incoterm.Should().BeNull();
        f.Portes.Should().Be("Pagados");
        f.Observaciones.Should().Be("Pedido de muestra.");
        f.DescuentoProntoPago.Should().Be(2m); // condición de pago: la pone la ficha
    }

    [Fact]
    public async Task El_pedido_desde_presupuesto_toma_la_cabecera_de_la_ficha()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, comercial, _) = await ClienteConCondicionesAsync(c);
        var presupuesto = (await (await c.PostAsJsonAsync("/presupuestos", new
        {
            ClienteId = cliente,
            Validez = "2027-12-31",
            Lineas = new[] { new { Descripcion = "Caja", Cantidad = 2m, PrecioUnitario = 50m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;

        var r = await c.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = presupuesto });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        var p = (await r.Content.ReadFromJsonAsync<PedidoResp>())!;

        p.ComercialId.Should().Be(comercial);
        p.Incoterm.Should().Be("FCA");
        p.Portes.Should().Be("Debidos");
        p.Observaciones.Should().Be("Descargar en muelle 3.");
    }

    [Fact]
    public async Task La_importacion_lee_condiciones_notas_y_potencial_y_avisa_de_un_incoterm_erroneo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var csv = "nombre;nif;potencial;incoterm;portes;pronto pago;observaciones\n"
            + "Exportadora Sur SL;B12345674;no;fob;Debidos;1,5;Cliente de feria\n"
            + "Posible SL;B12345609;sí;;;;\n"
            + "Mal Incoterm SL;;;DAT;;;";

        var r = (await (await c.PostAsJsonAsync("/clientes/importar", new { Contenido = csv, Previsualizar = false })).Content.ReadFromJsonAsync<ResultadoImportacion>())!;

        r.Importadas.Should().Be(2);
        r.Errores.Should().ContainSingle(e => e.Fila == 4 && e.Mensaje.Contains("Incoterm"));
        var lista = (await c.GetFromJsonAsync<List<ClienteResp>>("/clientes"))!;
        var sur = lista.Single(x => x.Nombre == "Exportadora Sur SL");
        sur.Incoterm.Should().Be("FOB");
        sur.Portes.Should().Be("Debidos");
        sur.DescuentoProntoPago.Should().Be(1.5m);
        sur.Observaciones.Should().Be("Cliente de feria");
        sur.EsPotencial.Should().BeFalse();
        lista.Single(x => x.Nombre == "Posible SL").EsPotencial.Should().BeTrue();
    }

    [Fact]
    public async Task A_un_cliente_potencial_solo_se_le_hacen_presupuestos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = await CrearAsync(c, new { Nombre = "Posible Cliente SL", NifFiscal = "B12345609", EsPotencial = true });
        (await c.GetFromJsonAsync<ClienteResp>($"/clientes/{id}"))!.EsPotencial.Should().BeTrue();

        var presupuesto = await c.PostAsJsonAsync("/presupuestos", new
        {
            ClienteId = id,
            Validez = "2027-12-31",
            Lineas = new[] { new { Descripcion = "Caja", Cantidad = 1m, PrecioUnitario = 50m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } },
        });
        presupuesto.StatusCode.Should().Be(HttpStatusCode.Created);
        var presupuestoId = (await presupuesto.Content.ReadFromJsonAsync<IdResp>())!.Id;

        async Task Vetado(HttpResponseMessage r)
        {
            r.StatusCode.Should().Be(HttpStatusCode.Conflict, await r.Content.ReadAsStringAsync());
            var problema = (await r.Content.ReadFromJsonAsync<ProblemaResp>())!;
            problema.Codigo.Should().Be("cliente.potencial");
            problema.Title.Should().Contain("Posible Cliente SL");
        }

        await Vetado(await c.PostAsJsonAsync("/facturas", new { ClienteId = id, Lineas = new[] { Linea() } }));
        await Vetado(await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = id, Lineas = new[] { LineaPedido } }));
        await Vetado(await c.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = presupuestoId }));
        await Vetado(await c.PostAsJsonAsync("/tickets", new { ClienteId = id, Lineas = new[] { Linea(2m) } }));
        await Vetado(await c.PostAsJsonAsync("/facturas-recurrentes", new
        {
            Nombre = "Cuota",
            ClienteId = id,
            Periodicidad = "Mensual",
            PrimeraEmision = "2026-01-01",
            Lineas = new[] { Linea() },
        }));

        // Al quitarle la marca ya se le puede vender (el presupuesto sigue vivo y se convierte).
        (await c.PutAsJsonAsync($"/clientes/{id}", new { EsPotencial = false })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PostAsJsonAsync("/pedidos-venta/desde-presupuesto", new { PresupuestoId = presupuestoId })).StatusCode.Should().Be(HttpStatusCode.Created);
        (await c.PostAsJsonAsync("/facturas", new { ClienteId = id, Lineas = new[] { Linea() } })).StatusCode.Should().Be(HttpStatusCode.Created);
    }
}
