using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;
using static AlxorCore.IntegrationTests.AnalisisDePrueba;

namespace AlxorCore.IntegrationTests;

/// <summary>C8: análisis de facturas de compra y gastos, albaranes, pedidos y devoluciones a proveedores.</summary>
public sealed class AnalisisComprasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AnalisisComprasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record Datos(Guid Huerta, Guid Lisboa, Guid Asesoria, Guid Naranja);

    /// <summary>Dos proveedores, un acreedor y un artículo que se guarda por unidades, pesa medio kilo y se compra también en cajas de 20.</summary>
    private static async Task<Datos> PrepararAsync(HttpClient c)
    {
        var huerta = Id(await CrearAsync(c, "/proveedores", new { Nombre = "Huerta del Segura", NifFiscal = Ayudas.GenerarNif(), Provincia = "Murcia" }));
        var lisboa = Id(await CrearAsync(c, "/proveedores", new { Nombre = "Embalagens Lisboa", NifFiscal = "502757191", Pais = "PT" }));
        var asesoria = Id(await CrearAsync(c, "/proveedores", new { Nombre = "Asesoría Ruiz", NifFiscal = Ayudas.GenerarNif(), EsAcreedor = true, TipoAcreedor = "Profesional" }));
        var fruta = Id(await CrearAsync(c, "/familias", new { Nombre = "Fruta" }));
        var citricos = Id(await CrearAsync(c, "/familias", new { Nombre = "Cítricos", PadreId = fruta }));
        var naranja = Id(await CrearAsync(c, "/productos", new
        {
            Referencia = "NAR", Nombre = "Naranja de mesa", PrecioUnitario = 2m, PrecioCompra = 1.2m, CodigoIva = "IVA4", Tipo = "Bien", ControlarStock = true, PesoNeto = 0.5m, FamiliaId = citricos,
            Unidades = new[] { new { Unidad = "caja", Cantidad = 20m } },
        }));
        return new Datos(huerta, lisboa, asesoria, naranja);
    }

    private static object De(Guid articulo, decimal cantidad, decimal precio, string? unidad = null, decimal descuento = 0m) =>
        new { ProductoId = articulo, Cantidad = cantidad, Unidad = unidad, PrecioUnitario = precio, Descuento = descuento, CodigoIva = "IVA4" };

    private static Task<JsonElement> FacturaAsync(HttpClient c, Guid proveedor, string numero, DateOnly fecha, params object[] lineas) => CrearAsync(c, "/compras/facturas", new
    {
        ProveedorId = proveedor, NumeroFacturaProveedor = numero, Concepto = "Compra", Fecha = fecha, FechaFactura = fecha, Lineas = lineas,
    });

    private static object Rectifica(JsonElement factura, string metodo, string causa) =>
        new { Metodo = metodo, Causa = causa, Facturas = new[] { new { FacturaId = Id(factura), Numero = T(factura, "numeroFacturaProveedor"), Fecha = Ayudas.Hoy } } };

    private static string[] Leidas(List<Fila> filas) => filas.Select(f => $"{f.Nombre}: {string.Join(" | ", f.Medidas.Select(m => m?.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture) ?? "-"))}").ToArray();

    [Fact]
    public async Task Las_compras_cuentan_lo_mismo_que_las_facturas_y_los_precios_van_por_unidad_de_almacen()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var d = await PrepararAsync(c);
        var hoy = Ayudas.Hoy;

        // 100 unidades a 1,20; 2 cajas de 20 a 30 € con un 10 % (54 € por 40 unidades: 1,35) y 100 € de asesoría.
        var primera = await FacturaAsync(c, d.Huerta, "F-1", hoy, De(d.Naranja, 100m, 1.2m));
        var segunda = await FacturaAsync(c, d.Lisboa, "L-1", hoy, De(d.Naranja, 2m, 30m, "caja", 10m));
        await FacturaAsync(c, d.Asesoria, "A-1", hoy, new { Descripcion = "Asesoría laboral", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IVA21", Cuenta = "623" });
        var total = new[] { primera, segunda }.Sum(f => f.GetProperty("total").GetDecimal()) + 121m;

        var porProveedor = await ConsultarAsync(c, Consulta("compras", ["proveedor"], ["base", "total", "facturas", "mercancia", "gastos"]));
        porProveedor[0].Medidas.Should().Equal(274m, total, 3m, 174m, 100m);
        porProveedor.Skip(1).Select(f => f.Nombre).Should().Equal("Huerta del Segura", "Asesoría Ruiz", "Embalagens Lisboa");

        Leidas(await ConsultarAsync(c, Consulta("compras", ["articulo", "proveedor"], ["cantidad", "kilos", "precio_medio", "precio_minimo", "precio_maximo"], [new { Dimension = "tipo_linea", Valores = new[] { "Articulo" } }]))).Should()
            .Equal("Total: 140 | 70 | 1.2429 | 1.2 | 1.35", "Naranja de mesa: 140 | 70 | 1.2429 | 1.2 | 1.35", "Huerta del Segura: 100 | 50 | 1.2 | 1.2 | 1.2", "Embalagens Lisboa: 40 | 20 | 1.35 | 1.35 | 1.35");
        Leidas(await ConsultarAsync(c, Consulta("compras", ["familia_principal", "familia"], ["mercancia"]))).Should().Equal("Total: 174", "Fruta: 174", "Cítricos: 174", "Sin familia principal: 0", "Sin familia: 0");
        Leidas(await ConsultarAsync(c, Consulta("compras", ["clase_proveedor", "tipo_acreedor"], ["base"]))).Should().Equal("Total: 274", "Proveedor: 174", "Sin tipo de acreedor: 174", "Acreedor: 100", "Profesional: 100");
        (await ConsultarAsync(c, Consulta("compras", ["mercado"], ["base"]))).Select(f => f.Nombre).Should().Equal("Total", "Nacional", "Unión Europea");
        (await ConsultarAsync(c, Consulta("compras", ["cuenta"], ["base"]))).Select(f => (f.Nombre, f.Medidas[0])).Should().Contain([("Según artículo o proveedor", (decimal?)174m)]);

        // Un descuento posterior baja el precio medio, no las unidades compradas.
        var linea = Id(L(primera, "lineas")[0]);
        var descuento = await CrearAsync(c, "/compras/facturas", new
        {
            NumeroFacturaProveedor = "F-1R", Rectifica = Rectifica(primera, "Diferencias", "DescuentoPosterior"),
            Lineas = new[] { new { RectificaLineaId = linea, Cantidad = 100m, PrecioUnitario = -0.1m, CodigoIva = "IVA4" } },
        });
        Leidas(await ConsultarAsync(c, Consulta("compras", ["proveedor"], ["base", "cantidad", "precio_medio", "rectificativas", "facturas"], [new { Dimension = "proveedor", Valores = new[] { d.Huerta.ToString() } }])))[1].Should()
            .Be("Huerta del Segura: 110 | 100 | 1.1 | 1 | 1");
        (await ConsultarAsync(c, Consulta("compras", ["causa"], ["base", "total"], [new { Dimension = "tipo_documento", Valores = new[] { "Rectificativa" } }])))[1].Should()
            .BeEquivalentTo(new { Nombre = "Descuento o bonificación posterior", Medidas = new decimal?[] { -10m, descuento.GetProperty("total").GetDecimal() } });

        // La que sustituye a otra cuenta por lo que cambia: queda lo que dice la última.
        var sustituta = await CrearAsync(c, "/compras/facturas", new
        {
            NumeroFacturaProveedor = "L-1R", Rectifica = Rectifica(segunda, "Sustitucion", "DiferenciaCantidad"),
            Lineas = new[] { new { RectificaLineaId = Id(L(segunda, "lineas")[0]), Cantidad = 1m, Unidad = "caja", PrecioUnitario = 30m, Descuento = 10m, CodigoIva = "IVA4" } },
        });
        var lisboa = (await ConsultarAsync(c, Consulta("compras", ["proveedor"], ["base", "total", "cantidad", "precio_medio"], [new { Dimension = "proveedor", Valores = new[] { d.Lisboa.ToString() } }])))[1];
        lisboa.Medidas.Should().Equal(27m, segunda.GetProperty("total").GetDecimal() + sustituta.GetProperty("total").GetDecimal(), 20m, 1.35m);

        // Una anulada no es compra.
        await JsonOVacioAsync(await c.PostAsJsonAsync($"/compras/facturas/{Id(sustituta)}/anular", new { Motivo = "Registrada por error" }));
        (await ConsultarAsync(c, Consulta("compras", ["proveedor"], ["base"], [new { Dimension = "proveedor", Valores = new[] { d.Lisboa.ToString() } }])))[1].Medidas.Should().Equal(54m);
    }

    [Fact]
    public async Task La_evolucion_del_precio_compara_el_primero_y_el_ultimo_y_da_el_medio_de_cada_mes()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var d = await PrepararAsync(c);
        await FacturaAsync(c, d.Huerta, "F-1", Enero, De(d.Naranja, 100m, 1m));
        await FacturaAsync(c, d.Huerta, "F-2", Enero.AddDays(1), De(d.Naranja, 100m, 2m));
        await FacturaAsync(c, d.Huerta, "F-3", Ayudas.Hoy, De(d.Naranja, 1m, 25m, "caja"));

        Leidas(await ConsultarAsync(c, new { Datos = "compras", Filas = new[] { "articulo" }, Medidas = new[] { "primer_precio", "ultimo_precio", "variacion_precio" }, Fecha = "factura", Desde = Enero, Hasta = Diciembre }))[1].Should()
            .Be("Naranja de mesa: 1 | 1.25 | 25");

        var porMes = await CrearAsync(c, "/informes/analisis/consulta", new { Datos = "compras", Filas = new[] { "articulo" }, Medidas = new[] { "precio_medio" }, Columna = "mes", Fecha = "factura", Desde = Enero, Hasta = Enero.AddDays(30) });
        L(porMes, "filas")[1].GetRawText().Should().Contain("1.5");
    }

    [Fact]
    public async Task Los_pedidos_albaranes_y_devoluciones_tienen_sus_medidas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var d = await PrepararAsync(c);
        var hoy = Ayudas.Hoy;

        // Diez cajas a 24 € hace veinte días; llegan seis hoy, con diez de retraso, y falta el resto.
        var pedido = await CrearAsync(c, "/compras/pedidos", new { ProveedorId = d.Huerta, Fecha = hoy.AddDays(-20), FechaPrevista = hoy.AddDays(-10), Confirmar = true, Lineas = new[] { De(d.Naranja, 10m, 24m, "caja") } });
        await JsonAsync(await c.PostAsJsonAsync($"/compras/pedidos/{Id(pedido)}/recibir", new { Lineas = new[] { new { LineaPedidoId = Id(L(pedido, "lineas")[0]), Cantidad = 6m } } }));

        object Todo(string datos, string[] filas, string[] medidas) => new { Datos = datos, Filas = filas, Medidas = medidas };
        var cumplimiento = await ConsultarAsync(c, Todo("pedidos_compra", ["estado", "proveedor"], ["importe", "recibido", "pendiente", "cantidad", "cantidad_pendiente", "kilos_pendientes", "cumplimiento", "en_plazo", "dias", "retraso"]));
        Leidas(cumplimiento)[1..].Should().Equal(
            "Pendiente con retraso: 240 | 144 | 96 | 200 | 80 | 40 | 60 | 0 | 20 | 10", "Huerta del Segura: 240 | 144 | 96 | 200 | 80 | 40 | 60 | 0 | 20 | 10");

        // Un albarán con portes que son coste de la mercancía: 2 cajas a 24 € y 6 € de portes.
        var albaran = await CrearAsync(c, "/compras/albaranes", new
        {
            ProveedorId = d.Lisboa, Fecha = hoy, Lineas = new[] { De(d.Naranja, 2m, 24m, "caja") }, Conceptos = new[] { new { Concepto = "Portes", Valor = 6m, Calculo = "Importe", Destino = "SoloCoste", CodigoIva = "IVA21" } },
        });
        Leidas(await ConsultarAsync(c, Consulta("recepciones", ["proveedor"], ["importe", "pendiente", "coste", "cantidad", "kilos", "precio_medio", "coste_medio", "albaranes"]))).Should()
            .Equal("Total: 192 | 192 | 198 | 160 | 80 | 1.2 | 1.2375 | 2", "Huerta del Segura: 144 | 144 | 144 | 120 | 60 | 1.2 | 1.2 | 1", "Embalagens Lisboa: 48 | 48 | 54 | 40 | 20 | 1.2 | 1.35 | 1");

        await CrearAsync(c, "/compras/devoluciones", new
        {
            ProveedorId = d.Lisboa, Fecha = hoy, Causa = "Defectuosa", Compensacion = "Abono", Enviar = true, Lineas = new[] { new { LineaAlbaranId = Id(L(albaran, "lineas")[0]), Cantidad = 1m } },
        });
        Leidas(await ConsultarAsync(c, Consulta("devoluciones_compra", ["causa", "articulo"], ["importe", "cantidad", "kilos", "devoluciones"]))).Should()
            .Equal("Total: 24 | 20 | 10 | 1", "Mercancía defectuosa: 24 | 20 | 10 | 1", "Naranja de mesa: 24 | 20 | 10 | 1");
        Leidas(await ConsultarAsync(c, Consulta("recepciones", ["proveedor"], ["pendiente", "importe_devuelto", "devuelta_pct"])))[2].Should().Be("Embalagens Lisboa: 24 | 24 | 50");
    }

    [Fact]
    public async Task Toda_dimension_y_toda_medida_se_pueden_consultar_en_filas_en_columnas_y_en_un_filtro()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var d = await PrepararAsync(c);
        await FacturaAsync(c, d.Huerta, "F-1", Ayudas.Hoy, De(d.Naranja, 10m, 1m), new { Descripcion = "Portes", Cantidad = 1m, PrecioUnitario = 5m, CodigoIva = "IVA21" });
        await CrearAsync(c, "/compras/pedidos", new { ProveedorId = d.Huerta, Fecha = Ayudas.Hoy, FechaPrevista = Ayudas.Hoy, Confirmar = true, Lineas = new[] { De(d.Naranja, 10m, 1m) } });
        var albaran = await CrearAsync(c, "/compras/albaranes", new { ProveedorId = d.Huerta, Fecha = Ayudas.Hoy, Lineas = new[] { De(d.Naranja, 10m, 1m) } });
        await CrearAsync(c, "/compras/devoluciones", new { ProveedorId = d.Huerta, Fecha = Ayudas.Hoy, Causa = "Calidad", Compensacion = "Abono", Enviar = true, Lineas = new[] { new { LineaAlbaranId = Id(L(albaran, "lineas")[0]), Cantidad = 1m } } });
        await ComprobarTodoAsync(c, "compras", "proveedor");
    }

    private static async Task JsonOVacioAsync(HttpResponseMessage r) => r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
}
