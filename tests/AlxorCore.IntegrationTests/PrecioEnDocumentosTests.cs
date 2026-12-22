using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Un solo precio en todos los documentos de venta: presupuesto, pedido, factura, ticket, periódica y portal llevan el que le toca al
/// cliente ese día por esa cantidad, con su descuento aparte, y ninguno deja cambiar a mano el de una tarifa que lo fija.
/// </summary>
public sealed class PrecioEnDocumentosTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public PrecioEnDocumentosTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record LineaResp(string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal PorcentajeDescuento, string CodigoIva, Guid? ProductoId, bool SegunTarifa, decimal Base);

    private sealed record DocumentoResp(Guid Id, decimal Total, List<LineaResp> Lineas, string? Estado);

    private sealed record ProcesoResp(int Emitidas, List<Guid> FacturasCreadas);

    private static async Task<T> Leer<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<string> Codigo(HttpResponseMessage r)
    {
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        using var doc = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
        return doc.RootElement.GetProperty("codigo").GetString()!;
    }

    private static async Task<Guid> Articulo(HttpClient cli, decimal precio, string iva = "IVA21") =>
        (await Leer<IdResp>(await cli.PostAsJsonAsync("/productos", new { Nombre = "Artículo " + Guid.NewGuid().ToString("N")[..6], PrecioUnitario = precio, PrecioCompra = 0m, CodigoIva = iva }))).Id;

    /// <summary>Un cliente con una tarifa: 12 €, desde 10 unidades 10 €, y siempre con un 5 % de descuento.</summary>
    private static async Task<(Guid Cliente, Guid Tarifa, Guid Articulo)> Escena(HttpClient cli, bool permiteCambiar = true, bool conIva = false, decimal precio = 12m)
    {
        var articulo = await Articulo(cli, 20m, "IVA10");
        var tarifa = (await Leer<IdResp>(await cli.PostAsJsonAsync("/tarifas", new { Nombre = "De mayoristas", PermiteCambiarPrecio = permiteCambiar, PreciosConIva = conIva }))).Id;
        await Leer<object>(await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new
        {
            ProductoId = articulo,
            Precios = new[] { new { Precio = precio, CantidadDesde = 0m, Descuento = 5m }, new { Precio = 10m, CantidadDesde = 10m, Descuento = 5m } },
        }));
        var cliente = (await Leer<IdResp>(await cli.PostAsJsonAsync("/clientes", new { Nombre = "Mayorista SL", NifFiscal = Ayudas.GenerarNif(), TarifaId = tarifa }))).Id;
        return (cliente, tarifa, articulo);
    }

    private static object Lineas(Guid articulo) => new object[] { new { ProductoId = articulo, Cantidad = 2m }, new { ProductoId = articulo, Cantidad = 10m } };

    [Theory]
    [InlineData("/presupuestos")]
    [InlineData("/pedidos-venta")]
    [InlineData("/facturas")]
    [InlineData("/tickets")]
    [InlineData("/facturas-recurrentes")]
    public async Task Sin_precio_cada_linea_lleva_el_del_cliente_por_su_cantidad_y_su_descuento(string documento)
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, _, articulo) = await Escena(cli);

        var creado = await Leer<DocumentoResp>(await cli.PostAsJsonAsync(documento, new
        {
            ClienteId = cliente,
            Lineas = Lineas(articulo),
            Nombre = "Cuota",
            Periodicidad = "Mensual",
            PrimeraEmision = DateOnly.FromDateTime(DateTime.UtcNow),
        }));

        creado.Lineas.Select(l => (l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento, l.CodigoIva)).Should().BeEquivalentTo(new[] { (2m, 12m, 5m, "IVA10"), (10m, 10m, 5m, "IVA10") });
        creado.Lineas.Should().OnlyContain(l => l.ProductoId == articulo);
    }

    [Theory]
    [InlineData("/presupuestos")]
    [InlineData("/pedidos-venta")]
    [InlineData("/facturas")]
    [InlineData("/tickets")]
    [InlineData("/facturas-recurrentes")]
    public async Task El_precio_que_fija_la_tarifa_no_se_cambia_a_mano_en_ningun_documento(string documento)
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, _, articulo) = await Escena(cli, permiteCambiar: false);
        async Task<HttpResponseMessage> Crear(object linea) => await cli.PostAsJsonAsync(documento, new
        {
            ClienteId = cliente,
            Lineas = new[] { linea },
            Nombre = "Cuota",
            Periodicidad = "Mensual",
            PrimeraEmision = DateOnly.FromDateTime(DateTime.UtcNow),
        });

        (await Codigo(await Crear(new { ProductoId = articulo, Cantidad = 1m, PrecioUnitario = 11m, PorcentajeDescuento = 5m }))).Should().Be("precio.no_se_puede_cambiar");
        (await Codigo(await Crear(new { ProductoId = articulo, Cantidad = 1m, PorcentajeDescuento = 50m }))).Should().Be("precio.no_se_puede_cambiar");

        // El suyo sí, venga como venga: con su descuento aparte o ya quitado.
        (await Leer<DocumentoResp>(await Crear(new { ProductoId = articulo, Cantidad = 1m, PrecioUnitario = 12m, PorcentajeDescuento = 5m }))).Lineas.Single().Base.Should().Be(11.40m);
        (await Leer<DocumentoResp>(await Crear(new { ProductoId = articulo, Cantidad = 1m, PrecioUnitario = 11.4m }))).Lineas.Single().Base.Should().Be(11.40m);
    }

    [Fact]
    public async Task Lo_que_sale_de_otro_documento_lleva_el_precio_acordado_aunque_la_tarifa_haya_cambiado()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, tarifa, articulo) = await Escena(cli, permiteCambiar: false);
        var linea = new[] { new { ProductoId = articulo, Cantidad = 1m } };
        var presupuesto = await Leer<DocumentoResp>(await cli.PostAsJsonAsync("/presupuestos", new { ClienteId = cliente, Lineas = linea }));
        var pedido = await Leer<DocumentoResp>(await cli.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = linea }));
        await Leer<object>(await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = articulo, Precios = new[] { new { Precio = 15m } } }));

        // El presupuesto se puede seguir cambiando con el precio que se ofreció, pero no con otro.
        object Cambio(decimal precio, decimal descuento) => new { ClienteId = cliente, Lineas = new[] { new { ProductoId = articulo, Cantidad = 3m, PrecioUnitario = precio, PorcentajeDescuento = descuento } } };
        (await Leer<DocumentoResp>(await cli.PutAsJsonAsync($"/presupuestos/{presupuesto.Id}", Cambio(12m, 5m)))).Lineas.Single().Base.Should().Be(34.20m);
        (await Codigo(await cli.PutAsJsonAsync($"/presupuestos/{presupuesto.Id}", Cambio(11m, 5m)))).Should().Be("precio.no_se_puede_cambiar");
        (await Leer<DocumentoResp>(await cli.PostAsJsonAsync($"/presupuestos/{presupuesto.Id}/aceptar", new { }))).Lineas.Single().Base.Should().Be(34.20m);

        await Leer<object>(await cli.PostAsync(new Uri($"/pedidos-venta/{pedido.Id}/confirmar", UriKind.Relative), null));
        (await Leer<DocumentoResp>(await cli.PostAsJsonAsync($"/pedidos-venta/{pedido.Id}/facturar", new { }))).Lineas.Single().Should()
            .Match<LineaResp>(l => l.PrecioUnitario == 12m && l.PorcentajeDescuento == 5m && l.Base == 11.40m);
    }

    [Fact]
    public async Task La_periodica_va_a_precio_fijo_o_segun_la_tarifa_del_dia_en_que_se_emite()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, tarifa, articulo) = await Escena(cli);
        var creada = await Leer<DocumentoResp>(await cli.PostAsJsonAsync("/facturas-recurrentes", new
        {
            Nombre = "Suministro",
            ClienteId = cliente,
            Periodicidad = "Mensual",
            PrimeraEmision = DateOnly.FromDateTime(DateTime.UtcNow),
            Lineas = new object[] { new { ProductoId = articulo, Cantidad = 1m, SegunTarifa = true }, new { ProductoId = articulo, Cantidad = 2m, Descripcion = "A precio fijo" } },
        }));
        await Leer<object>(await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = articulo, Precios = new[] { new { Precio = 15m } } }));

        var proceso = await Leer<ProcesoResp>(await cli.PostAsync(new Uri("/facturas-recurrentes/procesar", UriKind.Relative), null));
        var factura = await Leer<DocumentoResp>(await cli.GetAsync(new Uri($"/facturas/{proceso.FacturasCreadas.Single()}", UriKind.Relative)));
        factura.Lineas.Select(l => (l.Cantidad, l.PrecioUnitario, l.PorcentajeDescuento)).Should().BeEquivalentTo(new[] { (1m, 15m, 0m), (2m, 12m, 5m) });

        // La plantilla enseña el precio que ha llevado la última factura en la línea según tarifa; la otra sigue con el suyo.
        var despues = await Leer<DocumentoResp>(await cli.GetAsync(new Uri($"/facturas-recurrentes/{creada.Id}", UriKind.Relative)));
        despues.Lineas.Select(l => (l.SegunTarifa, l.PrecioUnitario)).Should().BeEquivalentTo(new[] { (true, 15m), (false, 12m) });

        (await Codigo(await cli.PutAsJsonAsync($"/facturas-recurrentes/{creada.Id}", new
        {
            Nombre = "Suministro",
            ClienteId = cliente,
            Periodicidad = "Mensual",
            PrimeraEmision = DateOnly.FromDateTime(DateTime.UtcNow).AddMonths(1),
            Lineas = new[] { new { Descripcion = "Sin artículo", Cantidad = 1m, SegunTarifa = true } },
        }))).Should().Be("recurrente.tarifa_sin_articulo");
    }

    [Fact]
    public async Task Un_precio_con_iva_incluido_da_en_el_ticket_el_de_la_etiqueta_y_en_la_factura_seis_decimales()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var articulo = await Articulo(cli, 5m);
        var tarifa = (await Leer<IdResp>(await cli.PostAsJsonAsync("/tarifas", new { Nombre = "Mostrador", EsDefecto = true, PreciosConIva = true }))).Id;
        await Leer<object>(await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = articulo, Precio = 9.99m }));

        var ticket = await Leer<DocumentoResp>(await cli.PostAsJsonAsync("/tickets", new { Lineas = new[] { new { ProductoId = articulo, Cantidad = 3m } } }));
        ticket.Total.Should().Be(29.97m);

        var cliente = (await Leer<IdResp>(await cli.PostAsJsonAsync("/clientes", new { Nombre = "De mostrador SL", NifFiscal = Ayudas.GenerarNif() }))).Id;
        var factura = await Leer<DocumentoResp>(await cli.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = articulo, Cantidad = 1000m } } }));
        factura.Lineas.Single().PrecioUnitario.Should().Be(8.256198m);
        factura.Total.Should().Be(9990.00m); // con cuatro decimales, 9.990,00 no saldría: 8,2562 × 1000 son 8.256,20
        (await Leer<DocumentoResp>(await cli.GetAsync(new Uri($"/facturas/{factura.Id}", UriKind.Relative)))).Lineas.Single().PrecioUnitario.Should().Be(8.256198m);
    }
}
