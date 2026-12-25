using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Lo que un cargo o abono de venta tiene de puertas adentro: en qué cuenta va, a qué proveedor se lo paga la empresa y si cuenta para la comisión. Los que
/// se guardan para elegirlos en un documento, y lo que se debe a cada acreedor.
/// </summary>
public sealed class DetalleDeCargosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public DetalleDeCargosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record CargoDto(string Concepto, decimal Valor, string Destino, bool PorDefecto, string? Cuenta, Guid? AcreedorId, string? AcreedorNombre, bool SinComision);
    private sealed record AcreedorDeCargoDto(Guid Id, string Nombre);
    private sealed record CargoDeLineaDto(string Concepto, string Destino, decimal PorUnidad, AcreedorDeCargoDto? Acreedor);
    private sealed record LineaDto(Guid Id, string Descripcion, decimal Cantidad, decimal? PrecioUnitario, decimal Base, string? CuentaContable, string? AcreedorNombre, bool SinComision, List<CargoDeLineaDto>? Cargos);
    private sealed record DocumentoDto(Guid Id, string NumeroCompleto, decimal BaseImponible, List<LineaDto> Lineas, List<CargoDto>? Cargos);
    private sealed record CargoAcreedorDto(string Concepto, string Destino, Guid DocumentoId, string Origen, string Documento, string Tercero, decimal Importe);
    private sealed record AcreedorDto(Guid AcreedorId, string Acreedor, decimal Total, List<CargoAcreedorDto> Cargos);
    private sealed record InformeDto(decimal Total, List<AcreedorDto> Acreedores);
    private sealed record ComisionesDto(decimal ComisionTotal);
    private sealed record ApunteDto(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoDto(List<ApunteDto> Apuntes);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<ProblemaDto> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        var problema = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
        problema.Codigo.Should().Be(codigo);
        return problema;
    }

    private static async Task<T> CrearAsync<T>(HttpClient c, string ruta, object cuerpo) => await LeerAsync<T>(await c.PostAsJsonAsync(ruta, cuerpo));

    private static async Task<Guid> IdAsync(HttpClient c, string ruta, object cuerpo) => (await CrearAsync<IdDto>(c, ruta, cuerpo)).Id;

    private static Task<Guid> ProveedorAsync(HttpClient c, string nombre) => IdAsync(c, "/proveedores", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif() });

    private static Task<Guid> ArticuloAsync(HttpClient c) =>
        IdAsync(c, "/productos", new { Nombre = "Tomate", PrecioUnitario = 10m, PrecioCompra = 6m, CodigoIva = "IVA10", Tipo = "Bien", PesoNeto = 5m });

    private static object Cargo(string concepto, decimal valor, string destino = "Aparte", Guid? acreedor = null, string? cuenta = null, bool sinComision = false, string calculo = "Importe") =>
        new { Concepto = concepto, Valor = valor, CodigoIva = "IVA21", Calculo = calculo, Destino = destino, AcreedorId = acreedor, Cuenta = cuenta, SinComision = sinComision };

    private static async Task<InformeDto> InformeAsync(HttpClient c, string situacion = "Todo", Guid? acreedor = null) =>
        (await c.GetFromJsonAsync<InformeDto>($"/informes/cargos-acreedor?situacion={situacion}{(acreedor is { } a ? $"&acreedor={a}" : "")}"))!;

    private static IEnumerable<(string, string, decimal)> De(InformeDto informe, Guid acreedor) => informe.Acreedores.Single(a => a.AcreedorId == acreedor).Cargos.Select(x => (x.Concepto, x.Destino, x.Importe));

    [Fact]
    public async Task Del_pedido_a_la_factura_cada_cargo_conserva_lo_suyo_y_llega_al_asiento_a_la_comision_y_al_informe()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" });
        await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true });
        var (vega, seguros, tomate) = (await ProveedorAsync(c, "Transportes Vega"), await ProveedorAsync(c, "Seguros Mar"), await ArticuloAsync(c));
        var comercial = await IdAsync(c, "/comerciales", new { Nombre = "Juan Ruiz", ComisionPorcentaje = 5m });
        var cliente = await IdAsync(c, "/clientes", new { Nombre = "Frutas del Turia SL", NifFiscal = Ayudas.GenerarNif(), ComercialId = comercial, AlbaranValorado = true });

        var pedido = await CrearAsync<DocumentoDto>(c, "/pedidos-venta", new
        {
            ClienteId = cliente, Lineas = new[] { new { ProductoId = tomate, Cantidad = 40m } },
            Cargos = new[]
            {
                Cargo("Transporte", 0.2m, "EnElPrecio", vega, sinComision: true, calculo: "PorKilo"), Cargo("Montaje", 20m, "SoloCoste", vega),
                Cargo("Portes", 30m, acreedor: vega, cuenta: " 759001 ", sinComision: true), Cargo("Seguro", 1m, acreedor: seguros, calculo: "Porcentaje"), Cargo("Gestión", 5m),
            },
        });
        pedido.Cargos!.Select(x => (x.Concepto, x.Cuenta, x.AcreedorNombre, x.SinComision)).Should().Equal(
            ("Transporte", null, "Transportes Vega", true), ("Montaje", null, "Transportes Vega", false), ("Portes", "759001", "Transportes Vega", true), ("Seguro", null, "Seguros Mar", false), ("Gestión", null, null, false));
        (await InformeAsync(c)).Acreedores.Should().BeEmpty("un pedido aún no se debe a nadie");

        await LeerAsync<object>(await c.PostAsync($"/pedidos-venta/{pedido.Id}/confirmar", null));
        var albaran = await IdAsync(c, $"/pedidos-venta/{pedido.Id}/entregar", new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 10m } } });

        // Entregado y sin facturar: su parte de lo que va en el precio y en el coste, y los fijos del pedido enteros.
        var sinFacturar = await InformeAsync(c, "SinFacturar");
        De(sinFacturar, vega).Should().BeEquivalentTo(new[] { ("Transporte", "EnElPrecio", 10m), ("Montaje", "SoloCoste", 5m), ("Portes", "Aparte", 30m) });
        De(sinFacturar, seguros).Should().Equal(("Seguro", "Aparte", 1.1m));
        sinFacturar.Acreedores.SelectMany(a => a.Cargos).Should().OnlyContain(x => x.Origen == "Albaran" && x.DocumentoId == albaran && x.Tercero == "Frutas del Turia SL");
        (await InformeAsync(c, "Facturado")).Acreedores.Should().BeEmpty();

        var factura = await CrearAsync<DocumentoDto>(c, "/albaranes-venta/facturar", new { AlbaranIds = new[] { albaran } });
        factura.Lineas.Select(l => (l.Descripcion, l.Base, l.CuentaContable, l.AcreedorNombre, l.SinComision)).Should().Equal(
            ("Tomate", 110m, null, null, false), ("Portes", 30m, "759001", "Transportes Vega", true), ("Seguro", 1.1m, null, "Seguros Mar", false), ("Gestión", 5m, null, null, false));
        factura.Lineas[0].Cargos!.Select(x => (x.Concepto, x.Destino, x.PorUnidad, x.Acreedor!.Nombre)).Should().BeEquivalentTo([("Transporte", "EnElPrecio", 1m, "Transportes Vega"), ("Montaje", "SoloCoste", 0.5m, "Transportes Vega")]);

        (await InformeAsync(c, "SinFacturar")).Acreedores.Should().BeEmpty("ya está en la factura");
        var facturado = await InformeAsync(c);
        facturado.Total.Should().Be(46.1m);
        facturado.Acreedores.Select(a => (a.Acreedor, a.Total)).Should().Equal(("Seguros Mar", 1.1m), ("Transportes Vega", 45m));
        facturado.Acreedores[1].Cargos.Should().OnlyContain(x => x.Origen == "Factura" && x.DocumentoId == factura.Id && x.Documento == factura.NumeroCompleto);
        (await InformeAsync(c, acreedor: seguros)).Acreedores.Should().ContainSingle();

        // La comisión, el 5 % de 110 − 10 de transporte, 1,10 de seguro y 5 de gestión: sin los portes.
        (await c.GetFromJsonAsync<ComisionesDto>("/informes/comisiones"))!.ComisionTotal.Should().Be(5m + 0.06m + 0.25m);

        var apuntes = (await c.GetFromJsonAsync<List<AsientoDto>>($"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}"))!.SelectMany(a => a.Apuntes).ToList();
        apuntes.Where(a => a.CuentaCodigo == "759001").Sum(a => a.Haber).Should().Be(30m);
        apuntes.Sum(a => a.Debe - a.Haber).Should().Be(0m);

        // El cliente no ve nada de esto.
        foreach (var ruta in (string[])[$"/pedidos-venta/{pedido.Id}/pdf", $"/albaranes-venta/{albaran}/pdf", $"/facturas/{factura.Id}/pdf"])
        {
            using var pdf = PdfDocument.Open(await c.GetByteArrayAsync(ruta));
            string.Join(" ", pdf.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text)).Should().Contain("Tomate").And.NotContain("Vega").And.NotContain("759001");
        }

        (await c.GetStringAsync($"/facturas/{factura.Id}/facturae.xml")).Should().Contain("Portes").And.NotContain("Vega").And.NotContain("759001");

        var csv = await c.GetStringAsync("/informes/cargos-acreedor/csv");
        csv.Should().Contain($"Transportes Vega;{Ayudas.Hoy:dd/MM/yyyy};Factura;{factura.NumeroCompleto};Frutas del Turia SL;Portes;Línea aparte;30");
        using var papel = PdfDocument.Open(await c.GetByteArrayAsync("/informes/cargos-acreedor/pdf"));
        string.Join(" ", papel.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text)).Should().Contain("Total de Transportes Vega 45,00").And.Contain("Total 46,10");
    }

    [Fact]
    public async Task Lo_que_quita_una_rectificativa_se_resta_y_una_factura_anulada_no_cuenta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (vega, tomate) = (await ProveedorAsync(c, "Transportes Vega"), await ArticuloAsync(c));
        var cliente = await IdAsync(c, "/clientes", new { Nombre = "Frutas del Turia SL", NifFiscal = Ayudas.GenerarNif() });
        async Task<DocumentoDto> FacturaAsync() => await CrearAsync<DocumentoDto>(c, "/facturas", new
        {
            ClienteId = cliente, Lineas = new[] { new { ProductoId = tomate, Cantidad = 10m } }, Cargos = new[] { Cargo("Transporte", 10m, "EnElPrecio", vega), Cargo("Portes", 30m, acreedor: vega, cuenta: "759") },
        });

        var (una, otra) = (await FacturaAsync(), await FacturaAsync());
        (await InformeAsync(c)).Total.Should().Be(80m);
        await LeerAsync<object>(await c.PostAsJsonAsync($"/facturas/{otra.Id}/anular", new { Motivo = "Repetida" }));
        (await InformeAsync(c)).Total.Should().Be(40m);

        // Devuelve 4 tomates y no paga los portes.
        var abono = await CrearAsync<DocumentoDto>(c, "/facturas/rectificar", new
        {
            FacturaIds = new[] { una.Id }, Metodo = "Diferencias", Causa = "DevolucionMercancia",
            Lineas = new[] { new { LineaId = una.Lineas[0].Id, Cantidad = 6m }, new { LineaId = una.Lineas[1].Id, Cantidad = 0m } },
        });
        abono.Lineas.Single(l => l.Descripcion == "Portes").Should().BeEquivalentTo(new { Base = -30m, CuentaContable = "759", AcreedorNombre = "Transportes Vega" });
        var informe = await InformeAsync(c);
        informe.Total.Should().Be(6m);
        informe.Acreedores.Single().Cargos.Where(x => x.DocumentoId == abono.Id).Select(x => (x.Concepto, x.Importe)).Should().BeEquivalentTo(new[] { ("Transporte", -4m), ("Portes", -30m) });
    }

    [Fact]
    public async Task La_cuenta_y_el_acreedor_han_de_existir()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await IdAsync(c, "/clientes", new { Nombre = "Frutas del Turia SL", NifFiscal = Ayudas.GenerarNif() });
        Task<HttpResponseMessage> Con(object cargo, string ruta = "/presupuestos") => c.PostAsJsonAsync(ruta, new { ClienteId = cliente, Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IVA21" } }, Cargos = new[] { cargo } });

        (await ProblemaAsync(await Con(Cargo("Portes", 1m, cuenta: "75A")), HttpStatusCode.BadRequest, "cargo.cuenta_invalida")).Title.Should().Contain("«Portes»");
        (await ProblemaAsync(await Con(Cargo("Portes", 1m, cuenta: "999001")), HttpStatusCode.BadRequest, "cargo.cuenta_inexistente")).Title.Should().Contain("999001");
        await ProblemaAsync(await Con(Cargo("Portes", 1m, acreedor: Guid.NewGuid()), "/facturas"), HttpStatusCode.BadRequest, "cargo.acreedor_no_existe");

        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ProblemaAsync(await Con(Cargo("Portes", 1m, acreedor: await ProveedorAsync(otra, "De otra empresa"))), HttpStatusCode.BadRequest, "cargo.acreedor_no_existe");
        (await c.GetAsync("/informes/cargos-acreedor?desde=2026-02-02&hasta=2026-02-01")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Los_guardados_para_elegirlos_no_se_aplican_solos_y_salen_con_su_acreedor_y_su_cuenta()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (vega, baja) = (await ProveedorAsync(c, "Transportes Vega"), await ProveedorAsync(c, "Ya no trabaja con nosotros"));
        object Maestro(string concepto, string ambito, Guid? acreedor = null, string? cuenta = null) =>
            new { Concepto = concepto, Valor = 45m, CodigoIva = "IVA21", Calculo = "Importe", Destino = "Aparte", Orden = 1, Ambito = ambito, AcreedorId = acreedor, Cuenta = cuenta };
        var urgentes = await IdAsync(c, "/parametros/cargos-defecto", Maestro("Portes urgentes", "AMano", vega, "759001"));
        await IdAsync(c, "/parametros/cargos-defecto", Maestro("Gestión", "Global"));

        var guardados = (await c.GetFromJsonAsync<List<CargoDto>>("/ventas/cargos/guardados"))!;
        guardados.Should().ContainSingle().Which.Should().Be(new CargoDto("Portes urgentes", 45m, "Aparte", false, "759001", vega, "Transportes Vega", false));

        var cliente = await IdAsync(c, "/clientes", new { Nombre = "Frutas del Turia SL", NifFiscal = Ayudas.GenerarNif() });
        (await c.GetFromJsonAsync<List<CargoDto>>($"/ventas/cargos/cliente/{cliente}"))!.Select(x => x.Concepto).Should().Equal("Gestión");
        object Factura(object? cargos) => new { ClienteId = cliente, Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IVA21" } }, Cargos = cargos };
        (await CrearAsync<DocumentoDto>(c, "/facturas", Factura(null))).BaseImponible.Should().Be(145m, "solo la gestión, que es de todos");

        // Uno de baja no se puede elegir; pero el que ya lo tenía se puede seguir guardando.
        await LeerAsync<object>(await c.PostAsJsonAsync($"/proveedores/{baja}/baja", new { Motivo = "Cerró" }));
        await ProblemaAsync(await c.PostAsJsonAsync("/parametros/cargos-defecto", Maestro("Otro", "AMano", baja)), HttpStatusCode.BadRequest, "cargo.acreedor_de_baja");
        await LeerAsync<object>(await c.PostAsJsonAsync($"/proveedores/{vega}/baja", new { Motivo = "Vacaciones" }));
        (await c.PutAsJsonAsync($"/parametros/cargos-defecto/{urgentes}", Maestro("Portes en el día", "AMano", vega))).IsSuccessStatusCode.Should().BeTrue();
        (await c.GetFromJsonAsync<List<CargoDto>>("/ventas/cargos/guardados"))!.Single().Should().BeEquivalentTo(new { Concepto = "Portes en el día", Cuenta = (string?)null, AcreedorNombre = "Transportes Vega" });

        (await c.PutAsJsonAsync($"/parametros/cargos-defecto/{urgentes}/activo", new { Activo = false })).IsSuccessStatusCode.Should().BeTrue();
        (await c.GetFromJsonAsync<List<CargoDto>>("/ventas/cargos/guardados"))!.Should().BeEmpty();
    }

    [Fact]
    public async Task Un_proveedor_que_solo_sale_en_un_cargo_no_se_puede_eliminar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await IdAsync(c, "/clientes", new { Nombre = "Frutas del Turia SL", NifFiscal = Ayudas.GenerarNif() });
        var tomate = await ArticuloAsync(c);
        var (enPrecio, enPeriodica, libre) = (await ProveedorAsync(c, "Va en el precio"), await ProveedorAsync(c, "Va en una periódica"), await ProveedorAsync(c, "No va en nada"));

        await IdAsync(c, "/facturas", new { ClienteId = cliente, Lineas = new[] { new { ProductoId = tomate, Cantidad = 10m } }, Cargos = new[] { Cargo("Transporte", 10m, "EnElPrecio", enPrecio) } });
        await IdAsync(c, "/facturas-recurrentes", new
        {
            Nombre = "Cuota", ClienteId = cliente, Periodicidad = "Mensual", PrimeraEmision = $"{Ayudas.Hoy.AddMonths(1):yyyy-MM-dd}",
            Lineas = new[] { new { Descripcion = "Cuota", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IVA21" } }, Cargos = new[] { Cargo("Portes", 5m, acreedor: enPeriodica) },
        });

        (await c.DeleteAsync($"/proveedores/{enPrecio}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await c.DeleteAsync($"/proveedores/{enPeriodica}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await c.DeleteAsync($"/proveedores/{libre}")).IsSuccessStatusCode.Should().BeTrue();
    }
}
