using System.Net;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Las facturas rectificativas del proveedor: por diferencias o por sustitución, con su efecto en lo que se le debe, en el coste de la mercancía, en la contabilidad y en los impuestos.</summary>
public sealed class RectificativasCompraEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public RectificativasCompraEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string Title, string? Codigo);
    private sealed record RectificaLineaDto(Guid FacturaId, Guid? LineaId);
    private sealed record LineaDto(Guid Id, string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal Base, string CodigoIva, decimal PorcentajeDeducible, string? Cuenta, Guid? ProductoId, RectificaLineaDto? Rectifica);
    private sealed record RectificadaDto(Guid? FacturaId, string Numero, DateOnly Fecha, string? Registro, decimal? Total, decimal Cambia, decimal CambiaTotal);
    private sealed record RectificacionDto(string Metodo, string Causa, string Clave, string? Explicacion, List<RectificadaDto> Facturas, DateOnly? Desde, DateOnly? Hasta);
    private sealed record FacturaDto(Guid Id, string NumeroCompleto, string? NumeroFacturaProveedor, string Concepto, string Estado, decimal BaseImponible, decimal CuotaIva, decimal RetencionIrpf, decimal Total, decimal TotalDocumento,
        string Divisa, decimal? Cambio, decimal TotalDivisa, List<LineaDto> Lineas, RectificacionDto? Rectificacion, string? AvisoRiesgo);
    private sealed record CalculadaDto(FacturaDto Factura, List<string> Avisos);
    private sealed record RectificativaDto(Guid Id, string Numero, string? NumeroProveedor, string Metodo, string Causa, string Clave, string Estado, decimal Total);
    private sealed record FichaDto(FacturaDto Factura, List<RectificativaDto> Rectificativas);
    private sealed record EnListaDto(Guid Id, string Situacion, bool Rectificativa, decimal Total);
    private sealed record ListaDto(List<EnListaDto> Facturas);
    private sealed record ConDto(Guid Id, string NumeroCompleto);
    private sealed record PagoDto(decimal Importe, ConDto? CompensadaCon);
    private sealed record PagosDto(decimal Pagado, decimal Pendiente, string Situacion, decimal? PendienteDivisa, List<PagoDto> Pagos);
    private sealed record CompensableDto(Guid Id, string NumeroCompleto, string? NumeroProveedor, string Tipo, decimal Saldo);
    private sealed record CompensablesDto(bool AFavor, decimal Saldo, List<CompensableDto> Facturas);
    private sealed record AFavorDto(Guid GastoId, string ProveedorNombre, decimal Importe, string Divisa, decimal? ImporteDivisa);
    private sealed record CarteraDto(decimal TotalPendiente, decimal TotalAFavor, List<AFavorDto> AFavor);
    private sealed record TramoDto(decimal Entradas, decimal Salidas);
    private sealed record ProyeccionDto(decimal VencidoEntradas, List<TramoDto> Tramos);
    private sealed record SugerenciaDto(string Tipo, Guid DocumentoId, decimal Pendiente);
    private sealed record ApunteBancoDto(decimal Importe, SugerenciaDto? Sugerencia);
    private sealed record ConciliacionDto(List<ApunteBancoDto> Apuntes);
    private sealed record ApunteDto(string Cuenta, decimal Debe, decimal Haber);
    private sealed record AsientoDto(List<ApunteDto> Apuntes);
    private sealed record Modelo303Dto(decimal IvaDeducibleBase, decimal IvaDeducibleCuota, decimal DeduccionesRectificadasBase, decimal DeduccionesRectificadasCuota, decimal ComprasRectificadasBase, decimal ComprasRectificadasCuota,
        decimal Resultado);
    private sealed record ResumenDto(Modelo303Dto Modelo303);
    private sealed record LineaDocDto(Guid Id, decimal? CosteEntrada);
    private sealed record AjusteDto(string Origen, string Concepto, decimal Importe, Guid FacturaId, string Factura);
    private sealed record AlbaranDto(Guid Id, string NumeroCompleto, List<LineaDocDto> Lineas, List<AjusteDto> AjustesDeCoste);
    private sealed record LineaParaDto(string Descripcion, decimal Cantidad, decimal PrecioUnitario, string? CodigoIva, Guid? LineaAlbaranId);
    private sealed record PropuestaDto(List<LineaParaDto> Lineas);
    private sealed record AltaAgricultorDto(Guid ProveedorId);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task BienAsync(HttpResponseMessage r) => r.StatusCode.Should().Be(HttpStatusCode.NoContent, "{0}", await r.Content.ReadAsStringAsync());

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static async Task<string> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        var p = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
        p.Codigo.Should().Be(codigo, "{0}", p.Title);
        return p.Title;
    }

    private static Task<Guid> ProveedorAsync(HttpClient c, string nombre = "Plásticos del Sur", string? divisa = null) =>
        CrearAsync(c, "/proveedores", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Divisa = divisa });

    /// <summary>Una factura de una línea con el IVA general, si no se dice otra cosa.</summary>
    private static async Task<FacturaDto> FacturaAsync(HttpClient c, Guid proveedor, string numero, decimal cantidad, decimal precio, string iva = "IVA21", DateOnly? fecha = null, decimal? cambio = null) =>
        await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/compras/facturas", new
        {
            ProveedorId = proveedor, NumeroFacturaProveedor = numero, Concepto = "Material", Fecha = fecha, FechaFactura = fecha, Cambio = cambio, Lineas = new[] { new { Descripcion = "Film", Cantidad = cantidad, PrecioUnitario = precio, CodigoIva = iva } },
        }));

    private static object Rectificativa(string numero, string metodo, string causa, object[] facturas, object[] lineas, string? clave = null, string? explicacion = null, DateOnly? desde = null, DateOnly? hasta = null, DateOnly? fecha = null) => new
    {
        NumeroFacturaProveedor = numero, Fecha = fecha, FechaFactura = fecha, Lineas = lineas,
        Rectifica = new { Metodo = metodo, Causa = causa, Clave = clave, Explicacion = explicacion, Desde = desde, Hasta = hasta, Facturas = facturas },
    };

    private static object De(FacturaDto factura) => new { FacturaId = factura.Id };

    private static object Linea(FacturaDto factura, decimal cantidad, decimal precio) => new { RectificaLineaId = factura.Lineas[0].Id, Cantidad = cantidad, PrecioUnitario = precio };

    private static async Task<FacturaDto> RegistrarAsync(HttpClient c, object rectificativa) => await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/compras/facturas", rectificativa));

    private static async Task<FichaDto> VerAsync(HttpClient c, Guid factura) => (await c.GetFromJsonAsync<FichaDto>($"/compras/facturas/{factura}"))!;

    private static async Task<PagosDto> PagosAsync(HttpClient c, Guid factura) => (await c.GetFromJsonAsync<PagosDto>($"/compras/facturas/{factura}/pagos"))!;

    private static async Task PagarAsync(HttpClient c, FacturaDto factura) => await LeerAsync<object>(await c.PostAsJsonAsync("/pagos", new { GastoId = factura.Id, Importe = factura.Total, Fecha = Ayudas.Hoy, Metodo = "Transferencia" }));

    private static Task<HttpResponseMessage> AnularAsync(HttpClient c, Guid factura) => c.PostAsJsonAsync($"/compras/facturas/{factura}/anular", new { Motivo = "Registrada por error" });

    private static async Task ConContabilidadAsync(HttpClient c)
    {
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).IsSuccessStatusCode.Should().BeTrue();
        (await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true })).IsSuccessStatusCode.Should().BeTrue();
    }

    private static async Task<Dictionary<string, decimal>> AsientoAsync(HttpClient c, Guid factura) =>
        (await LeerAsync<AsientoDto>(await c.GetAsync($"/compras/facturas/{factura}/asiento"))).Apuntes.GroupBy(a => a.Cuenta[..3]).ToDictionary(g => g.Key, g => g.Sum(a => a.Debe - a.Haber));

    private static async Task<Modelo303Dto> Modelo303Async(HttpClient c, DateOnly dia) =>
        (await c.GetFromJsonAsync<ResumenDto>($"/informes/resumen-trimestral?anio={dia.Year}&trimestre={((dia.Month - 1) / 3) + 1}"))!.Modelo303;

    [Fact]
    public async Task Por_diferencias_descuenta_lo_abonado_de_lo_que_se_debe_y_lo_resta_de_la_cuenta_y_del_IVA()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ConContabilidadAsync(c);
        var proveedor = await ProveedorAsync(c);
        var original = await FacturaAsync(c, proveedor, "F-1", 100m, 1m);

        var comando = Rectificativa("R-1", "Diferencias", "DiferenciaPrecio", [De(original)], [Linea(original, 100m, -0.1m)]);
        var calculada = await LeerAsync<CalculadaDto>(await c.PostAsJsonAsync("/compras/facturas/calcular", new { Factura = comando }));
        (calculada.Factura.BaseImponible, calculada.Factura.CuotaIva, calculada.Factura.Total, calculada.Avisos.Count).Should().Be((-10m, -2.1m, -12.1m, 0));

        var rectificativa = await RegistrarAsync(c, comando);
        (rectificativa.BaseImponible, rectificativa.CuotaIva, rectificativa.Total, rectificativa.TotalDocumento).Should().Be((-10m, -2.1m, -12.1m, -12.1m));
        rectificativa.AvisoRiesgo.Should().Be("Se han descontado 12,10 € del importe pendiente de pago.");
        rectificativa.Lineas.Single().Should().Match<LineaDto>(l => l.Descripcion == "Film" && l.CodigoIva == "IVA21" && l.Rectifica!.FacturaId == original.Id && l.Rectifica.LineaId == original.Lineas[0].Id);
        rectificativa.Rectificacion!.Should().Match<RectificacionDto>(r => r.Metodo == "Diferencias" && r.Clave == "R1");
        rectificativa.Rectificacion!.Facturas.Should().Equal([new RectificadaDto(original.Id, "F-1", Ayudas.Hoy, original.NumeroCompleto, 121m, -10m, -12.1m)]);

        // Lo abonado ya no se debe, y se ve de dónde sale.
        (await PagosAsync(c, original.Id)).Should().Match<PagosDto>(p => p.Pendiente == 108.9m && p.Situacion == "PorPagar" && p.Pagos.Single().CompensadaCon!.Id == rectificativa.Id && p.Pagos.Single().CompensadaCon!.NumeroCompleto == rectificativa.NumeroCompleto);
        (await PagosAsync(c, rectificativa.Id)).Should().Match<PagosDto>(p => p.Pendiente == 0m && p.Situacion == "Pagada" && p.Pagos.Single().Importe == -12.1m && p.Pagos.Single().CompensadaCon!.Id == original.Id);
        var ficha = await VerAsync(c, original.Id);
        ficha.Rectificativas.Should().Equal([new RectificativaDto(rectificativa.Id, rectificativa.NumeroCompleto, "R-1", "Diferencias", "DiferenciaPrecio", "R1", "Registrado", -12.1m)]);
        (await VerAsync(c, rectificativa.Id)).Rectificativas.Should().BeEmpty();

        // En la lista se pueden ver solo ellas o solo las demás.
        (await c.GetFromJsonAsync<ListaDto>("/compras/facturas?rectificativas=true"))!.Facturas.Should().Equal([new EnListaDto(rectificativa.Id, "Pagada", true, -12.1m)]);
        (await c.GetFromJsonAsync<ListaDto>("/compras/facturas?rectificativas=false"))!.Facturas.Select(f => f.Id).Should().Equal([original.Id]);

        // En contabilidad, al revés que la original. En el 303, en las casillas de rectificación de deducciones.
        var (suyo, deLaOriginal) = (await AsientoAsync(c, rectificativa.Id), await AsientoAsync(c, original.Id));
        suyo.Values.Sum().Should().Be(0m);
        suyo["472"].Should().Be(-2.1m);
        suyo["400"].Should().Be(12.1m);
        suyo.Keys.Should().BeEquivalentTo(deLaOriginal.Keys, "va a las mismas cuentas");
        var modelo = await Modelo303Async(c, Ayudas.Hoy);
        (modelo.IvaDeducibleBase, modelo.IvaDeducibleCuota, modelo.DeduccionesRectificadasBase, modelo.DeduccionesRectificadasCuota, modelo.Resultado).Should().Be((100m, 21m, -10m, -2.1m, -18.9m));

        // La rectificada no se toca mientras tenga su rectificativa.
        (await ProblemaAsync(await AnularAsync(c, original.Id), HttpStatusCode.Conflict, "gasto.rectificada")).Should().Contain(rectificativa.NumeroCompleto);
        await ProblemaAsync(await c.PutAsJsonAsync($"/compras/facturas/{original.Id}", new { Lineas = new[] { new { original.Lineas[0].Id, Descripcion = "Film", Cantidad = 90m, PrecioUnitario = 1m, CodigoIva = "IVA21" } } }), HttpStatusCode.Conflict, "gasto.rectificada");

        // Al anularla, se vuelve a deber todo.
        await LeerAsync<object>(await AnularAsync(c, rectificativa.Id));
        (await PagosAsync(c, original.Id)).Should().Match<PagosDto>(p => p.Pendiente == 121m && p.Pagos.Count == 0);
        (await VerAsync(c, original.Id)).Rectificativas.Single().Estado.Should().Be("Anulado");
        (await Modelo303Async(c, Ayudas.Hoy)).DeduccionesRectificadasBase.Should().Be(0m);
        await LeerAsync<object>(await AnularAsync(c, original.Id));
    }

    [Fact]
    public async Task Por_sustitucion_registra_la_diferencia_con_la_factura_que_sustituye()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ConContabilidadAsync(c);
        var proveedor = await ProveedorAsync(c);
        var original = await FacturaAsync(c, proveedor, "F-1", 100m, 1m);

        // El proveedor manda otra factura entera, con el 10 % en vez del 21.
        var sustituta = await RegistrarAsync(c, Rectificativa("R-1", "Sustitucion", "ErrorIva", [De(original)], [new { RectificaLineaId = original.Lineas[0].Id, Cantidad = 100m, PrecioUnitario = 1m, CodigoIva = "IVA10" }]));
        (sustituta.TotalDocumento, sustituta.BaseImponible, sustituta.CuotaIva, sustituta.Total).Should().Be((110m, 0m, -11m, -11m));
        (await PagosAsync(c, original.Id)).Pendiente.Should().Be(110m);
        var asiento = await AsientoAsync(c, sustituta.Id);
        (asiento["472"], asiento["400"], asiento.Values.Sum()).Should().Be((-11m, 11m, 0m));
        (await Modelo303Async(c, Ayudas.Hoy)).Should().Match<Modelo303Dto>(m => m.DeduccionesRectificadasBase == 0m && m.DeduccionesRectificadasCuota == -11m && m.Resultado == -10m);

        // Al SII va con sus importes y, aparte, los que tenía la sustituida.
        var sii = await (await c.GetAsync($"/informes/sii?tipo=Recibidas&ejercicio={Ayudas.Hoy.Year}&periodo={Ayudas.Hoy.Month:00}")).Content.ReadAsStringAsync();
        sii.Should().Contain("<siiLR:TipoRectificativa>S</siiLR:TipoRectificativa>").And.Contain("<siiLR:BaseRectificada>100.00</siiLR:BaseRectificada>").And.Contain("<siiLR:CuotaRectificada>21.00</siiLR:CuotaRectificada>").And.Contain("<siiLR:ImporteTotal>110.00</siiLR:ImporteTotal>");

        // Ya no se rectifica la original, sino la que la sustituye.
        (await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", Rectificativa("R-2", "Diferencias", "DiferenciaPrecio", [De(original)], [Linea(original, 1m, -5m)])), HttpStatusCode.Conflict, "gasto.ya_sustituida")).Should().Contain("R-1");
        var otra = await RegistrarAsync(c, Rectificativa("R-2", "Diferencias", "DiferenciaPrecio", [De(sustituta)], [Linea(sustituta, 1m, -5m)]));
        otra.Total.Should().Be(-5.5m);
        (await PagosAsync(c, original.Id)).Pendiente.Should().Be(104.5m, "lo que abona se descuenta de lo que se debe de la primera");

        // Con una por diferencias, ya no se puede sustituir.
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", Rectificativa("R-3", "Sustitucion", "ErrorIva", [De(sustituta)], [Linea(sustituta, 100m, 1m)])), HttpStatusCode.Conflict, "gasto.ya_rectificada");
    }

    [Fact]
    public async Task Lo_que_se_habia_pagado_queda_a_favor_y_se_compensa_o_lo_devuelve_el_proveedor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c);
        var pagada = await FacturaAsync(c, proveedor, "F-1", 100m, 1m);
        await PagarAsync(c, pagada);
        var abono = await RegistrarAsync(c, Rectificativa("R-1", "Diferencias", "DevolucionMercancia", [De(pagada)], [Linea(pagada, -40m, 1m)]));
        abono.AvisoRiesgo.Should().Be("Saldo de 48,40 € a favor de la empresa: compénsalo con otra factura del proveedor o registra su reembolso.");
        (await PagosAsync(c, abono.Id)).Should().Match<PagosDto>(p => p.Pendiente == -48.4m && p.Situacion == "AFavor");

        // En la cartera, en la previsión y en el extracto del banco.
        var cartera = (await c.GetFromJsonAsync<CarteraDto>("/informes/cartera-pagos"))!;
        (cartera.TotalPendiente, cartera.TotalAFavor).Should().Be((0m, 48.4m));
        cartera.AFavor.Should().Equal([new AFavorDto(abono.Id, "Plásticos del Sur", 48.4m, "EUR", null)]);
        var proyeccion = (await c.GetFromJsonAsync<ProyeccionDto>("/tesoreria/proyeccion"))!;
        (proyeccion.VencidoEntradas + proyeccion.Tramos.Sum(t => t.Entradas), proyeccion.Tramos.Sum(t => t.Salidas)).Should().Be((48.4m, 0m));
        var extracto = string.Join("\n",
            "11" + "2100" + "0418" + "0200051332" + "260101" + "260131" + "2" + "00000000100000" + "978" + "3" + "EMPRESA".PadRight(26) + "   ",
            "22" + "    " + "0418" + "260115" + "260115" + "12" + "345" + "2" + "00000000004840" + "0000000000" + "".PadRight(12) + "ABONO PROVEEDOR".PadRight(16),
            "33" + "2100" + "0418" + "0200051332" + "00000" + "00000000000000" + "00001" + "00000000004840" + "2" + "00000000104840" + "978" + "    ");
        (await LeerAsync<ConciliacionDto>(await c.PostAsJsonAsync("/tesoreria/conciliacion", new { Contenido = extracto }))).Apuntes.Single().Sugerencia.Should().Be(new SugerenciaDto("Reembolso", abono.Id, 48.4m));

        // Se descuenta de otra factura suya, no de la de otro proveedor.
        var otra = await FacturaAsync(c, proveedor, "F-2", 20m, 1m);
        var ajena = await FacturaAsync(c, await ProveedorAsync(c, "Talleres Ruiz"), "T-1", 20m, 1m);
        var compensables = (await c.GetFromJsonAsync<CompensablesDto>($"/compras/facturas/{abono.Id}/compensables"))!;
        (compensables.AFavor, compensables.Saldo).Should().Be((true, 48.4m));
        compensables.Facturas.Should().Equal([new CompensableDto(otra.Id, otra.NumeroCompleto, "F-2", "Factura", 24.2m)]);
        (await c.GetFromJsonAsync<CompensablesDto>($"/compras/facturas/{otra.Id}/compensables"))!.Facturas.Should().Equal([new CompensableDto(abono.Id, abono.NumeroCompleto, "R-1", "Rectificativa", 48.4m)]);
        Task<HttpResponseMessage> Compensar(Guid con, decimal importe) => c.PostAsJsonAsync($"/compras/facturas/{abono.Id}/compensar", new { Facturas = new[] { new { FacturaId = con, Importe = importe } } });
        await ProblemaAsync(await Compensar(ajena.Id, 10m), HttpStatusCode.Conflict, "compensacion.otro_proveedor");
        await ProblemaAsync(await Compensar(otra.Id, 30m), HttpStatusCode.Conflict, "compensacion.excesiva");
        await BienAsync(await Compensar(otra.Id, 24.2m));
        (await PagosAsync(c, otra.Id)).Situacion.Should().Be("Pagada");
        (await PagosAsync(c, abono.Id)).Pendiente.Should().Be(-24.2m);

        // Y lo demás lo devuelve.
        Task<HttpResponseMessage> Reembolsar(decimal importe) => c.PostAsJsonAsync($"/compras/facturas/{abono.Id}/reembolso", new { Importe = importe, Metodo = "Transferencia" });
        await ProblemaAsync(await Reembolsar(24.21m), HttpStatusCode.Conflict, "movimiento.devolucion_excesiva");
        await BienAsync(await Reembolsar(24.2m));
        (await PagosAsync(c, abono.Id)).Should().Match<PagosDto>(p => p.Pendiente == 0m && p.Situacion == "Pagada");
        await ProblemaAsync(await Reembolsar(1m), HttpStatusCode.Conflict, "factura.sin_saldo_a_favor");

        // Con dinero devuelto no se anula.
        (await ProblemaAsync(await AnularAsync(c, abono.Id), HttpStatusCode.Conflict, "gasto.con_pagos")).Should().Contain("reembolsos");
    }

    [Fact]
    public async Task El_abono_de_un_precio_abarata_la_mercancia_y_el_de_una_devolucion_no()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c);
        var film = await CrearAsync(c, "/productos", new { Nombre = "Film", Tipo = "Bien", ControlarStock = true, PrecioCompra = 1m, PrecioVenta = 2m, CodigoIva = "IVA21" });
        var albaran = await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync("/compras/albaranes", new { ProveedorId = proveedor, Lineas = new[] { new { ProductoId = film, Cantidad = 100m, PrecioUnitario = 1m } } }));
        var lineas = (await LeerAsync<PropuestaDto>(await c.PostAsJsonAsync("/compras/facturas/lineas", new { Albaranes = new[] { albaran.Id } }))).Lineas;
        var factura = await RegistrarAsync(c, new { ProveedorId = proveedor, NumeroFacturaProveedor = "F-1", Concepto = "Film", Lineas = lineas });
        async Task<AlbaranDto> Albaran() => (await c.GetFromJsonAsync<AlbaranDto>($"/compras/albaranes/{albaran.Id}"))!;

        await RegistrarAsync(c, Rectificativa("R-1", "Diferencias", "DevolucionMercancia", [De(factura)], [Linea(factura, -10m, 1m)]));
        (await Albaran()).Should().Match<AlbaranDto>(a => a.Lineas[0].CosteEntrada == 1m && a.AjustesDeCoste.Count == 0, "lo que se queda cuesta lo mismo");

        var rebaja = await RegistrarAsync(c, Rectificativa("R-2", "Diferencias", "DiferenciaPrecio", [De(factura)], [Linea(factura, 100m, -0.1m)]));
        var visto = await Albaran();
        visto.Lineas[0].CosteEntrada.Should().Be(0.9m);
        visto.AjustesDeCoste.Should().Equal([new AjusteDto("Precio", "Precio de factura", -10m, rebaja.Id, rebaja.NumeroCompleto)]);

        // Corrige una rectificativa: también le llega.
        var otra = await RegistrarAsync(c, Rectificativa("R-3", "Diferencias", "DiferenciaPrecio", [De(rebaja)], [Linea(rebaja, 100m, 0.05m)]));
        (await Albaran()).Lineas[0].CosteEntrada.Should().Be(0.95m);
        await LeerAsync<object>(await AnularAsync(c, otra.Id));
        await LeerAsync<object>(await AnularAsync(c, rebaja.Id));
        (await Albaran()).Should().Match<AlbaranDto>(a => a.Lineas[0].CosteEntrada == 1m && a.AjustesDeCoste.Count == 0);

        // Un descuento por el volumen de compras, repartido entre los albaranes que se digan.
        await RegistrarAsync(c, Rectificativa("R-4", "Diferencias", "DescuentoPosterior", [De(factura)], [new { Descripcion = "Descuento por volumen", Cantidad = 1m, PrecioUnitario = -20m, CodigoIva = "IVA21", Imputa = new { Albaranes = new[] { albaran.Id }, Reparto = "PorImporte" } }]));
        (await Albaran()).Lineas[0].CosteEntrada.Should().Be(0.8m);
    }

    [Fact]
    public async Task La_que_sustituye_a_otra_deja_la_mercancia_al_precio_nuevo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c);
        var film = await CrearAsync(c, "/productos", new { Nombre = "Film", Tipo = "Bien", ControlarStock = true, PrecioCompra = 1m, PrecioVenta = 2m, CodigoIva = "IVA21" });
        var albaran = await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync("/compras/albaranes", new { ProveedorId = proveedor, Lineas = new[] { new { ProductoId = film, Cantidad = 100m, PrecioUnitario = 1m } } }));
        var lineas = (await LeerAsync<PropuestaDto>(await c.PostAsJsonAsync("/compras/facturas/lineas", new { Albaranes = new[] { albaran.Id } }))).Lineas;
        var factura = await RegistrarAsync(c, new { ProveedorId = proveedor, NumeroFacturaProveedor = "F-1", Concepto = "Film", Lineas = lineas });

        await RegistrarAsync(c, Rectificativa("R-1", "Sustitucion", "DiferenciaPrecio", [De(factura)], [Linea(factura, 100m, 0.8m)]));
        (await c.GetFromJsonAsync<AlbaranDto>($"/compras/albaranes/{albaran.Id}"))!.Lineas[0].CosteEntrada.Should().Be(0.8m);
    }

    [Fact]
    public async Task Se_comprueba_lo_que_dice_la_rectificativa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c);
        var factura = await FacturaAsync(c, proveedor, "F-1", 100m, 1m, fecha: Ayudas.Hoy.AddDays(-5));
        var ajena = await FacturaAsync(c, await ProveedorAsync(c, "Talleres Ruiz"), "T-1", 10m, 1m);
        object[] lineas = [Linea(factura, 1m, -5m)];
        async Task<string> NoVale(HttpStatusCode estado, string codigo, object comando) => await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", comando), estado, codigo);

        await NoVale(HttpStatusCode.BadRequest, "gasto.rectificacion_sin_explicacion", Rectificativa("R-1", "Diferencias", "Otra", [De(factura)], lineas));
        (await NoVale(HttpStatusCode.BadRequest, "gasto.linea_rectificada_sin_precio", Rectificativa("R-1", "Diferencias", "DevolucionMercancia", [De(factura)], [Linea(factura, -3m, 0m)]))).Should().Contain("Film");
        await NoVale(HttpStatusCode.BadRequest, "gasto.sin_rectificadas", new
        {
            ProveedorId = proveedor, NumeroFacturaProveedor = "R-1", Concepto = "Abono", Lineas = new[] { new { Descripcion = "Abono", Cantidad = 1m, PrecioUnitario = -5m, CodigoIva = "IVA21" } }, Rectifica = new { Metodo = "Diferencias", Causa = "DiferenciaPrecio" },
        });
        await NoVale(HttpStatusCode.NotFound, "gasto.rectificada_desconocida", Rectificativa("R-1", "Diferencias", "DiferenciaPrecio", [new { FacturaId = Guid.NewGuid() }], lineas));
        await NoVale(HttpStatusCode.BadRequest, "gasto.rectificada_sin_datos", Rectificativa("R-1", "Diferencias", "DiferenciaPrecio", [new { Numero = "F-0" }], lineas));
        await NoVale(HttpStatusCode.Conflict, "gasto.rectificada_otro_proveedor", Rectificativa("R-1", "Diferencias", "DiferenciaPrecio", [De(factura), De(ajena)], lineas));
        await NoVale(HttpStatusCode.BadRequest, "gasto.linea_rectificada_desconocida", Rectificativa("R-1", "Diferencias", "DiferenciaPrecio", [De(factura)], [Linea(ajena, 1m, -5m)]));
        await NoVale(HttpStatusCode.BadRequest, "gasto.rectificativa_anterior", Rectificativa("R-1", "Diferencias", "DiferenciaPrecio", [De(factura)], lineas, fecha: Ayudas.Hoy.AddDays(-6)));
        (await c.PostAsJsonAsync("/compras/facturas", Rectificativa("R-1", "Sustitucion", "DiferenciaPrecio", [new { Numero = "F-0", Fecha = Ayudas.Hoy }], lineas))).StatusCode.Should().Be(HttpStatusCode.BadRequest, "no se sabe qué sustituye");

        // Una normal no puede quedar en negativo.
        await NoVale(HttpStatusCode.BadRequest, "gasto.base_negativa", new { ProveedorId = proveedor, NumeroFacturaProveedor = "F-9", Concepto = "Abono", Lineas = new[] { new { Descripcion = "Abono", Cantidad = 1m, PrecioUnitario = -5m, CodigoIva = "IVA21" } } });

        // Si abona más de lo que suma la factura, se avisa.
        var calculada = await LeerAsync<CalculadaDto>(await c.PostAsJsonAsync("/compras/facturas/calcular", new { Factura = Rectificativa("R-1", "Diferencias", "DiferenciaPrecio", [De(factura)], [Linea(factura, 1m, -101m)]) }));
        calculada.Avisos.Should().Equal(["La rectificativa abona 1,21 € más de lo que suma la factura F-1."]);
    }

    [Fact]
    public async Task Un_descuento_por_volumen_dice_su_periodo_y_una_factura_sin_registrar_su_numero()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ConContabilidadAsync(c);
        var proveedor = await ProveedorAsync(c);
        object[] lineas = [new { Descripcion = "Descuento anual", Cantidad = 1m, PrecioUnitario = -100m, CodigoIva = "IVA21" }];
        object Con(string numero, object rectifica) => new { ProveedorId = proveedor, NumeroFacturaProveedor = numero, Concepto = "Descuento anual", Lineas = lineas, Rectifica = rectifica };

        var rappel = await RegistrarAsync(c, Con("R-1", new { Metodo = "Diferencias", Causa = "DescuentoPosterior", Desde = new DateOnly(Ayudas.Hoy.Year, 1, 1), Hasta = Ayudas.Hoy }));
        rappel.Rectificacion!.Should().Match<RectificacionDto>(r => r.Facturas.Count == 0 && r.Hasta == Ayudas.Hoy && r.Clave == "R1");
        (await AsientoAsync(c, rappel.Id))["609"].Should().Be(-100m);
        (await PagosAsync(c, rappel.Id)).Pendiente.Should().Be(-121m);

        var externa = await RegistrarAsync(c, Con("R-2", new { Metodo = "Diferencias", Causa = "ErrorDatos", Facturas = new[] { new { Numero = "F-99", Fecha = Ayudas.Hoy.AddYears(-1) } } }));
        externa.Rectificacion!.Should().Match<RectificacionDto>(r => r.Clave == "R4");
        externa.Rectificacion!.Facturas.Should().Equal([new RectificadaDto(null, "F-99", Ayudas.Hoy.AddYears(-1), null, null, -100m, -121m)]);

        // Se corrige como cualquier otra, y sigue siendo rectificativa.
        var corregida = await LeerAsync<FacturaDto>(await c.PutAsJsonAsync($"/compras/facturas/{externa.Id}", new { Lineas = new[] { new { externa.Lineas[0].Id, Descripcion = "Descuento anual", Cantidad = 1m, PrecioUnitario = -50m, CodigoIva = "IVA21" } } }));
        (corregida.Total, corregida.Rectificacion!.Facturas[0].Numero).Should().Be((-60.5m, "F-99"));
    }

    [Fact]
    public async Task En_otra_moneda_va_al_cambio_de_la_factura_que_rectifica()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await ProveedorAsync(c, "Fresh Produce", "USD");
        var original = await FacturaAsync(c, proveedor, "F-1", 100m, 1m, "IVA0", cambio: 1.25m);
        (original.Divisa, original.TotalDivisa, original.Total).Should().Be(("USD", 100m, 80m));

        var rectificativa = await RegistrarAsync(c, Rectificativa("R-1", "Diferencias", "CalidadMercancia", [De(original)], [Linea(original, 100m, -0.1m)]));
        (rectificativa.Divisa, rectificativa.Cambio, rectificativa.TotalDivisa, rectificativa.Total).Should().Be(("USD", 1.25m, -10m, -8m));
        (await PagosAsync(c, original.Id)).Should().Match<PagosDto>(p => p.PendienteDivisa == 90m && p.Pendiente == 72m);
    }

    [Fact]
    public async Task La_rectificativa_de_una_autofactura_la_expide_la_empresa_en_su_propia_serie()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var agricultor = await CrearAsync(c, "/agricultores", new { Nombre = "Explotaciones Vidal", NifFiscal = Ayudas.GenerarNif(), Calle = "Camino Hondo 3", CodigoPostal = "46600", Poblacion = "Alzira", Provincia = "Valencia" });
        (await c.PutAsJsonAsync($"/agricultores/{agricultor}", new { Regimen = "General", CodigoImpuesto = "IVA4", AutofacturacionDesde = Ayudas.Hoy.AddDays(-10) })).IsSuccessStatusCode.Should().BeTrue();
        var proveedor = (await LeerAsync<AltaAgricultorDto>(await c.PostAsJsonAsync($"/agricultores/{agricultor}/proveedor", new { }))).ProveedorId;
        var original = await LeerAsync<FacturaDto>(await c.PostAsJsonAsync("/compras/facturas", new { ProveedorId = proveedor, Concepto = "Naranja", Lineas = new[] { new { Descripcion = "Naranja", Cantidad = 1000m, PrecioUnitario = 0.4m, CodigoIva = "IVA4" } } }));
        original.NumeroFacturaProveedor.Should().StartWith("AF");

        var rectificativa = await RegistrarAsync(c, new { Rectifica = new { Metodo = "Sustitucion", Causa = "DiferenciaCantidad", Facturas = new[] { De(original) } }, Lineas = new[] { Linea(original, 900m, 0.4m) } });
        rectificativa.NumeroFacturaProveedor.Should().StartWith("AFR");
        (rectificativa.TotalDocumento, rectificativa.Total).Should().Be((374.4m, -41.6m));

        using var pdf = PdfDocument.Open(await (await c.GetAsync($"/gastos/{rectificativa.Id}/pdf")).Content.ReadAsByteArrayAsync());
        var texto = pdf.GetPages().First().GetWords().Aggregate(new StringBuilder(), (b, w) => b.Append(w.Text).Append(' ')).ToString();
        texto.Should().Contain("Factura rectificativa").And.Contain("Por sustitución").And.Contain("Diferencia de cantidad").And.Contain(original.NumeroFacturaProveedor).And.Contain("374,40").And.Contain("400,00");
    }

    [Fact]
    public async Task La_correccion_de_una_compra_intracomunitaria_rectifica_lo_autoliquidado_y_el_349_del_trimestre_de_la_original()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Verpackung GmbH", NifIva = "DE136695976", Pais = "DE", RegimenIva = "Intracomunitario" });
        var original = await FacturaAsync(c, proveedor, "F-1", 1m, 1000m, "INTRA");
        await RegistrarAsync(c, Rectificativa("R-1", "Diferencias", "DiferenciaPrecio", [De(original)], [Linea(original, 1m, -100m)]));

        (await Modelo303Async(c, Ayudas.Hoy)).Should().Match<Modelo303Dto>(m => m.ComprasRectificadasBase == -100m && m.ComprasRectificadasCuota == -21m && m.DeduccionesRectificadasBase == -100m && m.DeduccionesRectificadasCuota == -21m && m.Resultado == 0m);
    }
}
