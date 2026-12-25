using AlxorCore.Nucleo.Comun;
using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Los conceptos adicionales de una sola línea, además de los de todo el documento: van con ella del presupuesto a la factura, salen debajo de ella y, si se
/// devuelve, vuelve su parte.
/// </summary>
public sealed class ConceptosPorLineaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ConceptosPorLineaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record CargoDto(string Concepto, string Calculo, string Destino, string CodigoIva, decimal Cantidad, decimal Importe, Guid? LineaId);
    private sealed record LineaDto(Guid Id, string Descripcion, decimal Cantidad, decimal? PrecioUnitario, decimal? PrecioSinCargos, decimal Base, string CodigoIva, Guid? CargoDeLineaId, string? CalculoCargo,
        decimal? PorcentajeComision, decimal PorcentajeRecargo, Guid? AlbaranId);
    private sealed record TotalesDto(decimal Base, decimal Iva, decimal Recargo, decimal Total);
    private sealed record DocumentoDto(Guid Id, string NumeroCompleto, decimal BaseImponible, List<LineaDto> Lineas, List<CargoDto>? Cargos, TotalesDto? Totales);
    private sealed record LineaCalculadaDto(decimal? PrecioUnitario, decimal Base);
    private sealed record PrevistoDto(List<LineaCalculadaDto> Lineas, List<CargoDto> Cargos, TotalesDto Totales);
    private sealed record AnadidaDto(string Descripcion, decimal Base, int? DeLinea, bool DeSuDocumento = false);
    private sealed record CargosFijosDto(Guid DocumentoId, List<string> Conceptos, decimal Importe, bool SeCobran);
    private sealed record FacturaPrevistaDto(decimal NetoLineas, decimal Base, List<AnadidaDto> Anadidas, List<CargosFijosDto> CargosFijos);
    private sealed record CargoPedidoDto(string Concepto, int? Linea, decimal Valor);
    private sealed record PeriodicaDto(Guid Id, List<CargoPedidoDto>? Cargos);
    private sealed record PropuestaDto(List<PropuestaFacturaDto> Facturas);
    private sealed record PropuestaFacturaDto(object Peticion, FacturaBloqueDto Factura);
    private sealed record FacturaBloqueDto(decimal Base);
    private sealed record HechaDto(Guid? FacturaId, string? Error);
    private sealed record AbonosDto(List<IdDto> Abonos);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<T> CrearAsync<T>(HttpClient c, string ruta, object cuerpo) => await LeerAsync<T>(await c.PostAsJsonAsync(ruta, cuerpo));

    private static async Task RechazaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        (await r.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo.Should().Be(codigo);
    }

    private static async Task<Guid> ClienteAsync(HttpClient c, object? datos = null) =>
        (await CrearAsync<IdDto>(c, "/clientes", datos ?? new { Nombre = "Frutas del Turia SL", NifFiscal = Ayudas.GenerarNif(), AlbaranValorado = true })).Id;

    /// <summary>De 5 kg, al 10 % de IVA.</summary>
    private static async Task<Guid> ArticuloAsync(HttpClient c, string nombre = "Tomate", decimal precio = 10m) =>
        (await CrearAsync<IdDto>(c, "/productos", new { Nombre = nombre, PrecioUnitario = precio, PrecioCompra = 6m, CodigoIva = "IVA10", Tipo = "Bien", PesoNeto = 5m })).Id;

    private static object De(int? linea, string concepto, decimal valor, string calculo = "Importe", bool abono = false, string destino = "Aparte", string? iva = null) =>
        new { Linea = linea, Concepto = concepto, Valor = valor, Calculo = calculo, EsAbono = abono, Destino = destino, CodigoIva = iva };

    /// <summary>40 de tomate a 10 € y un montaje de 50 €.</summary>
    private static object[] Lineas(Guid articulo) => [new { ProductoId = articulo, Cantidad = 40m }, new { Descripcion = "Montaje", Cantidad = 1m, PrecioUnitario = 50m, CodigoIva = "IVA21" }];

    private static async Task<DocumentoDto> LeerDocumentoAsync(HttpClient c, string ruta) => (await c.GetFromJsonAsync<DocumentoDto>(ruta))!;

    private static async Task<DocumentoDto> EntregarAsync(HttpClient c, DocumentoDto pedido, params decimal[] cantidades) => await LeerDocumentoAsync(c, $"/albaranes-venta/{(await CrearAsync<IdDto>(c, $"/pedidos-venta/{pedido.Id}/entregar", new
    {
        Lineas = pedido.Lineas.Zip(cantidades, (l, n) => new { LineaPedidoId = l.Id, Cantidad = n }).Where(l => l.Cantidad > 0m),
    })).Id}");

    private static Task<DocumentoDto> FacturarAsync(HttpClient c, params Guid[] albaranes) => CrearAsync<DocumentoDto>(c, "/albaranes-venta/facturar", new { AlbaranIds = albaranes });

    private static IEnumerable<(string, decimal)> Ver(DocumentoDto d) => d.Lineas.Select(l => (l.Descripcion, l.Base));

    private static async Task<string> TextoPdfAsync(HttpClient c, string ruta)
    {
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync(ruta));
        return string.Join(" ", pdf.GetPages().Select(p => string.Join(" ", p.GetWords().Select(w => w.Text))));
    }

    [Fact]
    public async Task Del_presupuesto_a_la_factura_cada_uno_va_con_su_linea()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, tomate) = (await ClienteAsync(c), await ArticuloAsync(c));
        object[] cargos =
        [
            De(null, "Portes", 30m, iva: "IVA21"),
            De(2, "Dieta", 20m),
            De(1, "Transporte", 0.2m, "PorKilo", destino: "EnElPrecio"),
            De(1, "Etiquetado", 15m),
            De(1, "Seguro", 1m, "Porcentaje", iva: "IVA21"),
        ];

        var previsto = await CrearAsync<PrevistoDto>(c, "/ventas/cargos/calcular", new { ClienteId = cliente, Lineas = Lineas(tomate), Cargos = cargos });
        var presupuesto = await CrearAsync<DocumentoDto>(c, "/presupuestos", new { ClienteId = cliente, Lineas = Lineas(tomate), Cargos = cargos });

        // El transporte sube solo el tomate: 5 kg a 0,20 son 1 € más. El seguro, el 1 % de sus 440 €. El etiquetado lleva el IVA de su línea.
        presupuesto.Lineas.Select(l => (l.PrecioUnitario, l.PrecioSinCargos, l.Base)).Should().Equal((11m, 10m, 440m), (50m, 50m, 50m));
        var (tomates, montaje) = (presupuesto.Lineas[0].Id, presupuesto.Lineas[1].Id);
        presupuesto.Cargos!.Select(x => (x.Concepto, x.LineaId, x.CodigoIva, x.Importe)).Should().Equal(("Transporte", tomates, "IVA10", 40m), ("Etiquetado", tomates, "IVA10", 15m),
            ("Seguro", tomates, "IVA21", 4.4m), ("Dieta", montaje, "IVA21", 20m), ("Portes", null, "IVA21", 30m));
        presupuesto.BaseImponible.Should().Be(440m + 50m + 15m + 4.4m + 20m + 30m);

        // La vista previa los devuelve en el orden en que se mandan, y suma lo mismo.
        previsto.Cargos.Select(x => (x.Concepto, x.Importe)).Should().Equal(("Portes", 30m), ("Dieta", 20m), ("Transporte", 40m), ("Etiquetado", 15m), ("Seguro", 4.4m));
        previsto.Totales.Base.Should().Be(presupuesto.BaseImponible);

        var pedido = await CrearAsync<DocumentoDto>(c, "/pedidos-venta/desde-presupuesto", new { PresupuestoId = presupuesto.Id });
        pedido = await LeerAsync<DocumentoDto>(await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null));
        pedido.Cargos!.Select(x => (x.Concepto, x.LineaId, x.Importe)).Should().Equal(("Etiquetado", pedido.Lineas[0].Id, 15m), ("Seguro", pedido.Lineas[0].Id, 4.4m), ("Dieta", pedido.Lineas[1].Id, 20m), ("Portes", null, 30m));

        // La primera entrega no lleva el montaje: su dieta tampoco.
        var primera = await FacturarAsync(c, (await EntregarAsync(c, pedido, 10m)).Id);
        Ver(primera).Should().Equal(("Tomate", 110m), ("Etiquetado", 15m), ("Seguro", 1.1m), ("Portes", 30m));
        primera.Lineas.Select(l => (l.CargoDeLineaId, l.CalculoCargo)).Should().Equal((null, null), (primera.Lineas[0].Id, "Importe"), (primera.Lineas[0].Id, "Porcentaje"), (null, "Importe"));
        // En la vista previa se distinguen los que vienen del albarán de los escritos en la factura.
        var resto = await EntregarAsync(c, pedido, 30m, 1m);
        var deAlbaran = await CrearAsync<FacturaPrevistaDto>(c, "/facturas/prever", new
        {
            ClienteId = cliente,
            Lineas = resto.Lineas.Select(l => new { AlbaranId = resto.Id, LineaAlbaranId = l.Id, l.Cantidad }),
            Cargos = new[] { De(1, "Urgencia", 6m) },
        });
        deAlbaran.Anadidas.Should().Equal(new AnadidaDto("Seguro", 3.3m, 1, true), new("Urgencia", 6m, 1), new("Dieta", 20m, 2, true));
        var segunda = await FacturarAsync(c, resto.Id);
        Ver(segunda).Should().Equal([("Tomate", 330m), ("Seguro", 3.3m), ("Montaje", 50m), ("Dieta", 20m)], "el etiquetado y los portes ya se cobraron");

        // Al anularla, lo suyo vuelve a estar por cobrar.
        await LeerAsync<DocumentoDto>(await c.PostAsJsonAsync($"/facturas/{primera.Id}/anular", new { Motivo = "Prueba" }));
        var rehecha = await FacturarAsync(c, primera.Lineas[0].AlbaranId!.Value);
        Ver(rehecha).Should().Equal(Ver(primera));
        var prevista = await CrearAsync<FacturaPrevistaDto>(c, "/facturas/prever", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = tomate, Cantidad = 1m } }, Cargos = new[] { De(1, "Etiquetado", 2m) } });
        prevista.Anadidas.Should().Equal(new AnadidaDto("Etiquetado", 2m, 1));

        // En los impresos, cada uno debajo de su línea; los del documento, al pie. Lo que va dentro del precio no se ve.
        (await TextoPdfAsync(c, $"/presupuestos/{presupuesto.Id}/pdf")).Should().MatchRegex("Tomate 40 11,00 10% 440,00 Etiquetado 10% 15,00 Seguro \\(1%\\) 21% 4,40 Montaje .*Dieta 21% 20,00 Suma de las líneas 529,40 .*Portes 30,00 .*Base imponible 559,40")
            .And.NotContain("Transporte");
        (await TextoPdfAsync(c, $"/pedidos-venta/{pedido.Id}/pdf")).Should().MatchRegex("Tomate .*Etiquetado 10% 15,00 Seguro .*Montaje .*Dieta .*Suma de las líneas 529,40 .*Portes 30,00");
        (await TextoPdfAsync(c, $"/facturas/{segunda.Id}/pdf")).Should().MatchRegex("Tomate.*Seguro.*Montaje.*Dieta");
    }

    [Fact]
    public async Task Una_factura_se_calcula_se_emite_y_se_abona_con_los_de_cada_linea()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tomate = await ArticuloAsync(c);
        var comercial = (await CrearAsync<IdDto>(c, "/comerciales", new { Nombre = "Juan Ruiz", ComisionPorcentaje = 5m })).Id;
        var cliente = await ClienteAsync(c, new { Nombre = "Frutería Sol", NifFiscal = Ayudas.GenerarNif(), ComercialId = comercial, RecargoEquivalencia = true });
        var peticion = new
        {
            ClienteId = cliente,
            Lineas = new object[] { new { ProductoId = tomate, Cantidad = 10m }, new { Descripcion = "Instalación", Cantidad = 2m, PrecioUnitario = 30m, CodigoIva = "IVA21", Servicio = true } },
            Cargos = new[] { De(1, "Manipulado", 0.1m, "PorKilo"), De(1, "Descuento por volumen", 10m, "Porcentaje", abono: true), De(1, "Etiquetado", 8m), De(2, "Desplazamiento", 3m, "PorUnidad"), De(null, "Portes", 12m) },
        };

        var prevista = await CrearAsync<FacturaPrevistaDto>(c, "/facturas/prever", peticion);
        prevista.NetoLineas.Should().Be(160m);
        prevista.Anadidas.Should().Equal(new("Manipulado (por kilo)", 5m, 1), new("Descuento por volumen", -10m, 1), new("Etiquetado", 8m, 1), new("Desplazamiento (por unidad)", 6m, 2), new("Portes", 12m, null));

        var factura = await CrearAsync<DocumentoDto>(c, "/facturas", peticion);
        factura.BaseImponible.Should().Be(prevista.Base).And.Be(181m);
        Ver(factura).Select(l => l.Item1).Should().Equal("Tomate", "Manipulado (por kilo)", "Descuento por volumen", "Etiquetado", "Instalación", "Desplazamiento (por unidad)", "Portes");
        factura.Lineas.Should().OnlyContain(l => l.PorcentajeComision == 5m);
        factura.Lineas.Where(l => l.PorcentajeRecargo == 0m).Select(l => l.Descripcion).Should().Equal(["Instalación", "Desplazamiento (por unidad)"], "el desplazamiento es de un servicio, como su línea");

        // De 10 vuelven 4: su parte del manipulado y del descuento. El etiquetado ya se hizo, y los portes también.
        var devolucion = await CrearAsync<IdDto>(c, "/devoluciones-venta", new { MotivoId = await MotivoAsync(c), Recibida = true, Lineas = new[] { new { Cantidad = 4m, FacturaId = factura.Id, LineaFacturaId = factura.Lineas[0].Id } } });
        var abono = (await CrearAsync<AbonosDto>(c, $"/devoluciones-venta/{devolucion.Id}/abonar", new { })).Abonos.Single();
        var rectificativa = await LeerDocumentoAsync(c, $"/facturas/{abono.Id}");
        Ver(rectificativa).Should().Equal(("Tomate", -40m), ("Manipulado (por kilo)", -2m), ("Descuento por volumen", 10m), ("Descuento por volumen", -6m));
        rectificativa.BaseImponible.Should().Be(-38m);
    }

    private static async Task<Guid> MotivoAsync(HttpClient c) => (await c.GetFromJsonAsync<List<IdDto>>("/motivos-incidencia"))![0].Id;

    [Fact]
    public async Task Una_rectificativa_que_sustituye_a_la_factura_los_mantiene_con_su_linea()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, tomate) = (await ClienteAsync(c), await ArticuloAsync(c));
        var factura = await CrearAsync<DocumentoDto>(c, "/facturas", new { ClienteId = cliente, Lineas = Lineas(tomate), Cargos = new[] { De(1, "Seguro", 1m, "Porcentaje"), De(2, "Dieta", 20m) } });

        var nueva = await CrearAsync<DocumentoDto>(c, "/facturas/rectificar", new
        {
            FacturaIds = new[] { factura.Id }, Metodo = "Sustitucion", Causa = "CambioDePrecio", Lineas = new object[] { new { LineaId = factura.Lineas[0].Id, Cantidad = 40m, PrecioUnitario = 9m }, new { LineaId = factura.Lineas[1].Id, Cantidad = 3m } },
        });

        Ver(nueva).Should().Equal(("Tomate", 360m), ("Seguro", 12m), ("Montaje", 50m), ("Dieta", 20m));
        nueva.Lineas.Select(l => l.CargoDeLineaId).Should().Equal(null, nueva.Lineas[0].Id, null, nueva.Lineas[2].Id);
    }

    [Fact]
    public async Task Al_cambiar_el_documento_se_mantienen_los_de_las_lineas_que_siguen()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (cliente, tomate) = (await ClienteAsync(c), await ArticuloAsync(c));
        var cargos = new[] { De(1, "Etiquetado", 15m), De(2, "Dieta", 20m), De(null, "Portes", 30m) };

        // Un presupuesto escribe todas sus líneas de nuevo: siguen en la de su puesto si es de lo mismo.
        var presupuesto = await CrearAsync<DocumentoDto>(c, "/presupuestos", new { ClienteId = cliente, Lineas = Lineas(tomate), Cargos = cargos });
        presupuesto = await LeerAsync<DocumentoDto>(await c.PutAsJsonAsync($"/presupuestos/{presupuesto.Id}", new { ClienteId = cliente, Lineas = new object[] { new { ProductoId = tomate, Cantidad = 5m }, new { Descripcion = "Transporte", Cantidad = 1m, PrecioUnitario = 9m, CodigoIva = "IVA21" } } }));
        presupuesto.Cargos!.Select(x => (x.Concepto, x.LineaId)).Should().Equal(("Etiquetado", presupuesto.Lineas[0].Id), ("Portes", null));

        // En un pedido y en un albarán, se van con su línea.
        var pedido = await CrearAsync<DocumentoDto>(c, "/pedidos-venta", new { ClienteId = cliente, Lineas = Lineas(tomate), Cargos = cargos });
        pedido = await LeerAsync<DocumentoDto>(await c.PutAsJsonAsync($"/pedidos-venta/{pedido.Id}", new { Lineas = new object[] { new { Id = pedido.Lineas[1].Id, Cantidad = 2m }, new { ProductoId = tomate, Cantidad = 3m } } }));
        pedido.Cargos!.Select(x => (x.Concepto, x.LineaId, x.Importe)).Should().Equal(("Dieta", pedido.Lineas[0].Id, 20m), ("Portes", null, 30m));

        var albaran = await CrearAsync<DocumentoDto>(c, "/albaranes-venta", new { ClienteId = cliente, Lineas = Lineas(tomate), Cargos = cargos });
        albaran = await LeerAsync<DocumentoDto>(await c.PutAsJsonAsync($"/albaranes-venta/{albaran.Id}", new
        {
            Lineas = new object[] { new { Id = albaran.Lineas[0].Id, Cantidad = 20m }, new { Descripcion = "Grúa", Cantidad = 1m, PrecioUnitario = 90m, CodigoIva = "IVA21" } },
            Cargos = new[] { De(2, "Permiso", 25m), De(1, "Etiquetado", 15m), De(null, "Portes", 30m) },
        }));
        albaran.Cargos!.Select(x => (x.Concepto, x.LineaId)).Should().Equal(("Etiquetado", albaran.Lineas[0].Id), ("Permiso", albaran.Lineas[1].Id), ("Portes", null));
        (await LeerDocumentoAsync(c, $"/albaranes-venta/{albaran.Id}")).Totales!.Base.Should().Be(200m + 90m + 25m + 15m + 30m);
        (await TextoPdfAsync(c, $"/albaranes-venta/{albaran.Id}/pdf")).Should().MatchRegex("Tomate 20 10,00 10% 200,00 Etiquetado 10% 15,00 Grúa .*Permiso 21% 25,00 Suma de las líneas 330,00 .*Portes 30,00");

        await RechazaAsync(await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = Lineas(tomate), Cargos = new[] { De(3, "Dieta", 20m) } }), HttpStatusCode.BadRequest, "cargo.linea_inexistente");
        await RechazaAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = Lineas(tomate), Cargos = new[] { De(1, "Tasa", 20m, destino: "Suplido") } }), HttpStatusCode.BadRequest, "cargo.suplido_linea");
        await RechazaAsync(await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, Lineas = Lineas(tomate), Cargos = new[] { De(2, "Manipulado", 1m, "PorKilo") } }), HttpStatusCode.BadRequest, "cargo.falta_medida");
    }

    [Fact]
    public async Task Una_factura_periodica_los_repite_en_cada_una()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        object Datos(string nombre, object[]? cargos) => new
        {
            Nombre = nombre, ClienteId = cliente, Periodicidad = "Mensual", PrimeraEmision = Ayudas.Hoy, Cargos = cargos,
            Lineas = new[] { new { Descripcion = "Alquiler", Cantidad = 1m, PrecioUnitario = 500m, CodigoIva = "IVA21" }, new { Descripcion = "Plaza de garaje", Cantidad = 2m, PrecioUnitario = 60m, CodigoIva = "IVA21" } },
        };

        var periodica = await CrearAsync<PeriodicaDto>(c, "/facturas-recurrentes", Datos("Local 1", [De(null, "Gestión", 5m), De(2, "Descuento", 10m, "Porcentaje", abono: true)]));
        periodica = await LeerAsync<PeriodicaDto>(await c.PutAsJsonAsync($"/facturas-recurrentes/{periodica.Id}", Datos("Local 1 y garaje", null)));
        periodica.Cargos!.Select(x => (x.Concepto, x.Linea)).Should().BeEquivalentTo([("Gestión", (int?)null), ("Descuento", 2)]);

        await LeerAsync<object>(await c.PostAsJsonAsync($"/facturas-recurrentes/{periodica.Id}/emitir", new { }));
        var factura = await LeerDocumentoAsync(c, $"/facturas/{(await c.GetFromJsonAsync<List<IdDto>>("/facturas"))!.Single().Id}");
        Ver(factura).Should().Equal(("Alquiler", 500m), ("Plaza de garaje", 120m), ("Descuento", -12m), ("Gestión", 5m));
        factura.Lineas[2].CargoDeLineaId.Should().Be(factura.Lineas[1].Id);
    }

    [Fact]
    public async Task Si_el_pedido_se_factura_en_varias_cada_una_lleva_los_de_sus_lineas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tomate = await ArticuloAsync(c);
        var cliente = await ClienteAsync(c, new { Nombre = "Mercado SL", NifFiscal = Ayudas.GenerarNif(), AgrupacionFactura = "PorAlbaran" });
        var pedido = await CrearAsync<DocumentoDto>(c, "/pedidos-venta", new { ClienteId = cliente, Lineas = Lineas(tomate), Cargos = new[] { De(1, "Etiquetado", 15m), De(2, "Dieta", 20m), De(null, "Portes", 30m) } });
        pedido = await LeerAsync<DocumentoDto>(await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null));
        await EntregarAsync(c, pedido, 10m);
        await EntregarAsync(c, pedido, 30m, 1m);

        var propuesta = await CrearAsync<PropuestaDto>(c, "/albaranes-venta/facturacion/propuesta", new { });
        propuesta.Facturas.Select(f => f.Factura.Base).Should().Equal(100m + 15m + 30m, 300m + 50m + 20m);
        var hechas = await CrearAsync<List<HechaDto>>(c, "/albaranes-venta/facturacion", propuesta.Facturas.Select(f => f.Peticion));
        Ver(await LeerDocumentoAsync(c, $"/facturas/{hechas[0].FacturaId}")).Should().Equal(("Tomate", 100m), ("Etiquetado", 15m), ("Portes", 30m));
        Ver(await LeerDocumentoAsync(c, $"/facturas/{hechas[1].FacturaId}")).Should().Equal(("Tomate", 300m), ("Montaje", 50m), ("Dieta", 20m));
    }
}
