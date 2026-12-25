using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Npgsql;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>El coste con el que está la mercancía en el almacén, con lo que traen las facturas de compra: otro precio, portes, conceptos de otros acreedores, gastos imputados e impuestos no deducibles.</summary>
public sealed class CosteDeEntradaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CosteDeEntradaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string Title, string? Codigo);
    private sealed record LineaDocDto(Guid Id, string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal CosteUnitario, decimal? CosteEntrada, bool SinPrecio);
    private sealed record AjusteDto(Guid LineaId, string Origen, string Concepto, decimal Importe, Guid FacturaId, string Factura);
    private sealed record DocumentoDto(Guid Id, string NumeroCompleto, string Estado, List<LineaDocDto> Lineas, List<AjusteDto> AjustesDeCoste);
    private sealed record PedidoDto(Guid Id, List<IdDto> Lineas);
    private sealed record AlbaranImputadoDto(Guid Id, string Numero, decimal Peso);
    private sealed record ImputacionDto(string Reparto, List<AlbaranImputadoDto> Albaranes);
    private sealed record LineaDto(Guid Id, string Descripcion, decimal Cantidad, decimal PrecioUnitario, ImputacionDto? Imputa);
    private sealed record GastoDto(Guid Id, string NumeroCompleto, string Estado, decimal Total, List<LineaDto> Lineas);
    private sealed record ClaveDto(string Origen, Guid DocumentoId, DateOnly Fecha, string Concepto, string Destino);
    private sealed record LineaParaDto(string Descripcion, decimal Cantidad, decimal PrecioUnitario, string? CodigoIva, Guid? LineaAlbaranId, Guid? LineaPedidoId, Guid? ConceptoId, bool SinPrecio, List<ClaveDto> Liquida);
    private sealed record PropuestaDto(List<LineaParaDto> Lineas);
    private sealed record InicioDto(List<ClaveDto> Conceptos);
    private sealed record SolicitudDto(Guid Id, Guid DocumentoId);
    private sealed record InvitadoDto(string EnlaceContrasena);
    private sealed record TokenDto(string Token);
    private sealed record ApunteDto(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoDto(List<ApunteDto> Apuntes);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static async Task<string> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        var p = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
        p.Codigo.Should().Be(codigo, "{0}", p.Title);
        return p.Title;
    }

    private static Task<Guid> ProveedorAsync(HttpClient c, string nombre) => CrearAsync(c, "/proveedores", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif() });

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre, decimal? peso = null) =>
        CrearAsync(c, "/productos", new { Nombre = nombre, Tipo = "Bien", ControlarStock = true, PrecioCompra = 1m, PrecioVenta = 2m, CodigoIva = "IVA21", PesoNeto = peso });

    private static async Task<DocumentoDto> AlbaranAsync(HttpClient c, Guid proveedor, object[] lineas, object[]? conceptos = null) =>
        await LeerAsync<DocumentoDto>(await c.PostAsJsonAsync("/compras/albaranes", new { ProveedorId = proveedor, Lineas = lineas, Conceptos = conceptos ?? [] }));

    private static object Linea(Guid articulo, decimal cantidad, decimal? precio) => new { ProductoId = articulo, Cantidad = cantidad, PrecioUnitario = precio, SinPrecio = precio is null };

    private static async Task<DocumentoDto> VerAsync(HttpClient c, Guid albaran) => (await c.GetFromJsonAsync<DocumentoDto>($"/compras/albaranes/{albaran}"))!;

    private static async Task<PropuestaDto> LineasAsync(HttpClient c, object documentos) => await LeerAsync<PropuestaDto>(await c.PostAsJsonAsync("/compras/facturas/lineas", documentos));

    private static object[] Para(IEnumerable<LineaParaDto> lineas, Func<LineaParaDto, decimal>? precio = null) => lineas.Select(l => (object)new
    {
        l.Descripcion, l.Cantidad, PrecioUnitario = precio?.Invoke(l) ?? l.PrecioUnitario, l.CodigoIva, l.LineaAlbaranId, l.LineaPedidoId, l.ConceptoId, l.Liquida,
    }).ToArray();

    private static object Factura(Guid proveedor, string numero, object[] lineas) => new { ProveedorId = proveedor, NumeroFacturaProveedor = numero, Concepto = "Compra", Lineas = lineas };

    private static async Task<GastoDto> FacturarAsync(HttpClient c, Guid proveedor, string numero, params object[] lineas) =>
        await LeerAsync<GastoDto>(await c.PostAsJsonAsync("/compras/facturas", Factura(proveedor, numero, lineas)));

    private static async Task<GastoDto> CorregirAsync(HttpClient c, GastoDto factura, Guid proveedor, string numero, params object[] lineas) =>
        await LeerAsync<GastoDto>(await c.PutAsJsonAsync($"/compras/facturas/{factura.Id}", Factura(proveedor, numero, lineas)));

    private static async Task AnularAsync(HttpClient c, GastoDto factura) => await LeerAsync<object>(await c.PostAsJsonAsync($"/compras/facturas/{factura.Id}/anular", new { Motivo = "Factura equivocada" }));

    /// <summary>Con qué coste está en el almacén lo que entró con un albarán.</summary>
    private static async Task<List<decimal>> CosteEnAlmacenAsync(Guid albaran)
    {
        await using var conexion = new NpgsqlConnection(FabricaApiPruebas.Conexion);
        await conexion.OpenAsync();
        await using var comando = new NpgsqlCommand("SELECT set_config('app.lectura_global', 'on', false); SELECT coste_unitario FROM inventario.movimiento_inventario WHERE origen_id = @id AND anula_movimiento_id IS NULL ORDER BY creado_en", conexion);
        comando.Parameters.AddWithValue("id", albaran);
        await using var lector = await comando.ExecuteReaderAsync();
        await lector.NextResultAsync();
        var costes = new List<decimal>();
        while (await lector.ReadAsync())
        {
            costes.Add(lector.GetDecimal(0));
        }

        return costes;
    }

    private static async Task ComprobarAsync(HttpClient c, Guid albaran, decimal coste, params (string Origen, string Concepto, decimal Importe)[] ajustes)
    {
        var visto = await VerAsync(c, albaran);
        visto.AjustesDeCoste.Select(a => (a.Origen, a.Concepto, a.Importe)).Should().BeEquivalentTo(ajustes);
        visto.Lineas.Single().CosteEntrada.Should().Be(coste);
        (await CosteEnAlmacenAsync(albaran)).Should().Equal([coste], "es el de su entrada");
    }

    [Fact]
    public async Task El_precio_de_la_factura_corrige_el_coste_y_al_corregirla_o_anularla_vuelve_a_cambiar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, film) = (await ProveedorAsync(c, "Plásticos del Sur"), await ArticuloAsync(c, "Film"));
        var albaran = await AlbaranAsync(c, proveedor, [Linea(film, 100m, 1m)]);
        await ComprobarAsync(c, albaran.Id, 1m);

        var lineas = (await LineasAsync(c, new { Albaranes = new[] { albaran.Id } })).Lineas;
        var factura = await FacturarAsync(c, proveedor, "F-1", Para(lineas, _ => 1.1m));
        await ComprobarAsync(c, albaran.Id, 1.1m, ("Precio", "Precio de factura", 10m));
        (await VerAsync(c, albaran.Id)).AjustesDeCoste.Single().Should().Match<AjusteDto>(a => a.FacturaId == factura.Id && a.Factura == factura.NumeroCompleto);

        var suya = factura.Lineas.Single();
        await CorregirAsync(c, factura, proveedor, "F-1", new { suya.Id, suya.Descripcion, suya.Cantidad, PrecioUnitario = 0.95m });
        await ComprobarAsync(c, albaran.Id, 0.95m, ("Precio", "Precio de factura", -5m));

        // Solo se deduce la mitad del impuesto: 9,98 € de los 19,95 € son más coste.
        await CorregirAsync(c, factura, proveedor, "F-1", new { suya.Id, suya.Descripcion, suya.Cantidad, PrecioUnitario = 1m, PorcentajeDeducible = 50m });
        await ComprobarAsync(c, albaran.Id, 1.105m, ("Impuesto", "Impuesto no deducible", 10.5m));

        await AnularAsync(c, factura);
        await ComprobarAsync(c, albaran.Id, 1m);
    }

    [Fact]
    public async Task Los_portes_que_cobra_el_proveedor_se_reparten_en_todo_lo_que_se_pidio_aunque_llegue_despues()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, film) = (await ProveedorAsync(c, "Plásticos del Sur"), await ArticuloAsync(c, "Film"));
        var pedido = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = proveedor, Confirmar = true, Lineas = new[] { Linea(film, 100m, 1m) }, Conceptos = new[] { new { Concepto = "Portes", Valor = 50m, CodigoIva = "IVA21", Calculo = "Importe", Destino = "Aparte", EnCoste = true } },
        }));
        var uno = await AlbaranAsync(c, proveedor, [new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 60m }]);
        await ComprobarAsync(c, uno.Id, 1.5m);

        var lineas = (await LineasAsync(c, new { Albaranes = new[] { uno.Id } })).Lineas;
        lineas.Select(l => l.Descripcion).Should().Equal("Film", "Portes");
        var factura = await FacturarAsync(c, proveedor, "F-1", Para(lineas, l => l.ConceptoId is null ? 1m : 80m));
        await ComprobarAsync(c, uno.Id, 1.8m, ("Concepto", "Portes", 18m));

        // Lo que llega después ya entra con los portes que se han cobrado.
        var dos = await AlbaranAsync(c, proveedor, [new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 20m }]);
        await ComprobarAsync(c, dos.Id, 1.8m, ("Concepto", "Portes", 6m));

        // Si el resto no se va a recibir, los portes son de lo que ha llegado.
        (await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/cerrar-pendiente", new { Motivo = "Sin existencias" })).IsSuccessStatusCode.Should().BeTrue();
        await ComprobarAsync(c, uno.Id, 2m, ("Concepto", "Portes", 30m));
        await ComprobarAsync(c, dos.Id, 2m, ("Concepto", "Portes", 10m));

        await AnularAsync(c, factura);
        await ComprobarAsync(c, uno.Id, 1.5m);
        await ComprobarAsync(c, dos.Id, 1.5m);
    }

    [Fact]
    public async Task Lo_que_cobra_el_transportista_cambia_el_coste_de_la_mercancia_que_trajo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, vega, film) = (await ProveedorAsync(c, "Plásticos del Sur"), await ProveedorAsync(c, "Transportes Vega"), await ArticuloAsync(c, "Film"));
        var albaran = await AlbaranAsync(c, proveedor, [Linea(film, 100m, 1m)], [new { Concepto = "Flete", Valor = 20m, Calculo = "Importe", Destino = "SoloCoste", AcreedorId = vega }]);
        await ComprobarAsync(c, albaran.Id, 1.2m);

        var pendientes = (await c.GetFromJsonAsync<InicioDto>($"/compras/facturas/nueva?proveedorId={vega}"))!.Conceptos;
        var lineas = (await LineasAsync(c, new { ProveedorId = vega, Conceptos = pendientes })).Lineas;
        var factura = await FacturarAsync(c, vega, "V-1", Para(lineas, _ => 35m));
        await ComprobarAsync(c, albaran.Id, 1.35m, ("Acreedor", "Flete", 15m));

        await AnularAsync(c, factura);
        await ComprobarAsync(c, albaran.Id, 1.2m);
    }

    [Fact]
    public async Task Un_gasto_posterior_se_reparte_en_el_coste_de_los_albaranes_que_se_indiquen()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, aduanas, film, caja) = (await ProveedorAsync(c, "Plásticos del Sur"), await ProveedorAsync(c, "Aduanas Bilbao"), await ArticuloAsync(c, "Film", 2m), await ArticuloAsync(c, "Caja"));
        var uno = await AlbaranAsync(c, proveedor, [Linea(film, 100m, 1m)]);
        var dos = await AlbaranAsync(c, proveedor, [Linea(film, 300m, 1m)]);
        var sinPeso = await AlbaranAsync(c, proveedor, [Linea(caja, 10m, 1m)]);
        object Arancel(object imputa, decimal importe = 40m, Guid? id = null) => new { Id = id, Descripcion = "Arancel", Cantidad = 1m, PrecioUnitario = importe, CodigoIva = "NOSUJETO", Imputa = imputa };

        var factura = await FacturarAsync(c, aduanas, "A-1", Arancel(new { Albaranes = new[] { uno.Id, dos.Id }, Reparto = "PorKilos" }));
        factura.Lineas.Single().Imputa!.Albaranes.Select(a => (a.Numero, a.Peso)).Should().Equal((uno.NumeroCompleto, 200m), (dos.NumeroCompleto, 600m));
        await ComprobarAsync(c, uno.Id, 1.1m, ("Imputacion", "Arancel", 10m));
        await ComprobarAsync(c, dos.Id, 1.1m, ("Imputacion", "Arancel", 30m));

        // Al corregirla sin decir nada, sigue imputada a los mismos; diciendo otros, solo a esos; sin ninguno, a nadie.
        var suya = factura.Lineas.Single().Id;
        await CorregirAsync(c, factura, aduanas, "A-1", new { Id = suya, Descripcion = "Arancel", Cantidad = 1m, PrecioUnitario = 80m });
        await ComprobarAsync(c, dos.Id, 1.2m, ("Imputacion", "Arancel", 60m));
        await CorregirAsync(c, factura, aduanas, "A-1", Arancel(new { Albaranes = new[] { uno.Id } }, id: suya));
        await ComprobarAsync(c, uno.Id, 1.4m, ("Imputacion", "Arancel", 40m));
        await ComprobarAsync(c, dos.Id, 1m);
        await CorregirAsync(c, factura, aduanas, "A-1", Arancel(new { Albaranes = Array.Empty<Guid>() }, id: suya));
        await ComprobarAsync(c, uno.Id, 1m);

        Task<HttpResponseMessage> RegistrarAsync(object linea) => c.PostAsJsonAsync("/compras/facturas", Factura(aduanas, "A-2", [linea]));
        (await ProblemaAsync(await RegistrarAsync(Arancel(new { Albaranes = new[] { uno.Id, sinPeso.Id }, Reparto = "PorKilos" })), HttpStatusCode.BadRequest, "gasto.reparto_sin_datos")).Should().Contain("Caja");
        await ProblemaAsync(await RegistrarAsync(Arancel(new { Albaranes = new[] { Guid.NewGuid() } })), HttpStatusCode.BadRequest, "gasto.imputacion_desconocida");
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", Factura(proveedor, "P-1", [new { Descripcion = "Film", Cantidad = 100m, PrecioUnitario = 1m, LineaAlbaranId = uno.Lineas[0].Id, Imputa = new { Albaranes = new[] { dos.Id } } }])),
            HttpStatusCode.BadRequest, "gasto.imputacion_no_valida");
        (await c.PostAsJsonAsync($"/compras/albaranes/{sinPeso.Id}/anular", new { Motivo = "Devuelto entero" })).IsSuccessStatusCode.Should().BeTrue();
        await ProblemaAsync(await RegistrarAsync(Arancel(new { Albaranes = new[] { sinPeso.Id } })), HttpStatusCode.Conflict, "albaran.anulado");
    }

    [Fact]
    public async Task Lo_recibido_sin_precio_toma_el_de_su_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" });
        await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true });
        await c.PutAsJsonAsync("/contabilidad/contabilizar-albaranes", new { Contabilizar = true });
        var (proveedor, film) = (await ProveedorAsync(c, "Plásticos del Sur"), await ArticuloAsync(c, "Film"));
        var albaran = await AlbaranAsync(c, proveedor, [Linea(film, 40m, null)]);
        (albaran.Estado, albaran.Lineas.Single().CosteEntrada).Should().Be(("PendienteValorar", null));

        var lineas = (await LineasAsync(c, new { Albaranes = new[] { albaran.Id } })).Lineas;
        lineas.Single().Should().Match<LineaParaDto>(l => l.SinPrecio && l.PrecioUnitario == 0m && l.Cantidad == 40m);

        // Calcularla no toca el albarán, y si se rechaza tampoco.
        await LeerAsync<object>(await c.PostAsJsonAsync("/compras/facturas/calcular", new { Factura = Factura(proveedor, "F-1", Para(lineas, _ => 2.5m)) }));
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", new { ProveedorId = proveedor, NumeroFacturaProveedor = "F-1", Lineas = Para(lineas, _ => 2.5m), TotalFactura = 1m }), HttpStatusCode.BadRequest, "gasto.total_no_cuadra");
        (await VerAsync(c, albaran.Id)).Estado.Should().Be("PendienteValorar");

        var factura = await FacturarAsync(c, proveedor, "F-1", Para(lineas, _ => 2.5m));
        factura.Total.Should().Be(121m);
        var valorado = await VerAsync(c, albaran.Id);
        (valorado.Estado, valorado.Lineas.Single().PrecioUnitario, valorado.Lineas.Single().SinPrecio).Should().Be(("Facturado", 2.5m, false));
        await ComprobarAsync(c, albaran.Id, 2.5m);
        var diario = (await c.GetFromJsonAsync<List<AsientoDto>>($"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}"))!.SelectMany(a => a.Apuntes).ToList();
        diario.Where(a => a.CuentaCodigo.StartsWith("4009", StringComparison.Ordinal)).Sum(a => a.Debe - a.Haber).Should().Be(0m, "lo que se anotó al saber el precio lo salda la factura");
        diario.Where(a => a.CuentaCodigo.StartsWith('6')).Sum(a => a.Debe - a.Haber).Should().Be(100m);

        // Al anularla, el albarán conserva el precio.
        await AnularAsync(c, factura);
        (await VerAsync(c, albaran.Id)).Estado.Should().Be("PendienteFacturar");
        await ComprobarAsync(c, albaran.Id, 2.5m);
    }

    [Fact]
    public async Task Una_factura_pendiente_de_aprobacion_no_cambia_el_coste_hasta_que_se_aprueba()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (proveedor, film) = (await ProveedorAsync(c, "Plásticos del Sur"), await ArticuloAsync(c, "Film"));
        (await c.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Gasto", UmbralImporte = 50m, Activa = true })).IsSuccessStatusCode.Should().BeTrue();
        var albaran = await AlbaranAsync(c, proveedor, [Linea(film, 100m, 1m)]);
        var lineas = (await LineasAsync(c, new { Albaranes = new[] { albaran.Id } })).Lineas;
        var factura = await FacturarAsync(c, proveedor, "F-1", Para(lineas, _ => 1.25m));
        factura.Estado.Should().Be("PendienteAprobacion");
        await ComprobarAsync(c, albaran.Id, 1m);

        var jefe = await JefeAsync(c, empresa);
        var solicitud = (await c.GetFromJsonAsync<List<SolicitudDto>>("/aprobaciones/solicitudes?estado=Pendiente"))!.Single(s => s.DocumentoId == factura.Id);
        (await jefe.PostAsJsonAsync($"/aprobaciones/solicitudes/{solicitud.Id}/aprobar", new { })).IsSuccessStatusCode.Should().BeTrue();
        await ComprobarAsync(c, albaran.Id, 1.25m, ("Precio", "Precio de factura", 25m));
    }

    private async Task<HttpClient> JefeAsync(HttpClient c, Guid empresa)
    {
        var email = Ayudas.EmailUnico();
        var invitado = await LeerAsync<InvitadoDto>(await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Jefa", Rol = "propietario" }));
        var jefe = _fabrica.CreateClient();
        (await jefe.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.EnlaceContrasena, NuevaContrasena = "contrasena123" })).IsSuccessStatusCode.Should().BeTrue();
        foreach (var hacer in new Func<Task<HttpResponseMessage>>[] { () => jefe.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }), () => jefe.PostAsync($"/empresas/{empresa}/seleccionar", null) })
        {
            jefe.DefaultRequestHeaders.Authorization = new("Bearer", (await LeerAsync<TokenDto>(await hacer())).Token);
        }

        return jefe;
    }
}
