using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// C1: el pedido de compra con toda su cabecera. Se empieza con lo habitual del proveedor, se cambia mientras quede algo por facturar, cada línea lleva su IVA, su almacén
/// y su día, va en la moneda del proveedor y lo que no se va a recibir se cierra.
/// </summary>
public sealed class PedidoCompraCompletoEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public PedidoCompraCompletoEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record LineaDto(Guid Id, Guid? ProductoId, string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal Importe, decimal CantidadRecibida, decimal CantidadFacturada,
        decimal PendienteRecibir, string? Unidad, decimal Descuento, string? CodigoIva, Guid? AlmacenId, string? AlmacenNombre, DateOnly? FechaPrevista, decimal CantidadAnulada, string? MotivoAnulada, bool ConMovimiento);
    private sealed record IvaDto(string CodigoIva, decimal Porcentaje, decimal PorcentajeRecargo, decimal Base, decimal Cuota, decimal Recargo);
    private sealed record TotalesDto(decimal Base, decimal Iva, decimal Recargo, decimal Total, List<IvaDto> Desglose);
    private sealed record PedidoDto(Guid Id, string NumeroCompleto, string Estado, string Situacion, DateOnly Fecha, DateOnly? FechaPrevista, string ProveedorTexto, string? ProveedorNif, string? ProveedorDomicilio,
        string? Referencia, string? AtencionDe, Guid? CompradorId, string? CompradorNombre, Guid? AlmacenId, string? AlmacenNombre, string? DireccionEntrega, string? Incoterm, string Portes, Guid? TransportistaId,
        Guid? FormaPagoId, string? FormaPagoNombre, string? FormaPagoProveedor, string? Idioma, string? Observaciones, string? NotasInternas, string Divisa, decimal Cambio, bool CambioPactado, decimal Total,
        decimal TotalEnEuros, bool PuedeCambiarse, bool ConMovimiento, bool RecibidoCompleto, bool HayQueFacturar, DateTimeOffset? EnviadoEn, string? EnviadoPor, string? EnviadoA, bool CambiadoTrasEnviar,
        List<LineaDto> Lineas, TotalesDto? Totales);
    private sealed record ResumenDto(Guid Id, string NumeroCompleto, DateOnly? FechaPrevista, bool Retrasado, string ProveedorNombre, string? Referencia, string Situacion, int Lineas, decimal Base, decimal PorRecibir,
        decimal PorFacturar, string Divisa, decimal? BaseDivisa, string Enviado);
    private sealed record ListaDto(List<ResumenDto> Pedidos, bool HayMas);
    private sealed record MaestroDto(Guid? Id, string? Nombre);
    private sealed record PropuestaDto(string? Incoterm, string Portes, MaestroDto Transportista, MaestroDto FormaPago, string? Observaciones, string Divisa, int? PlazoEntregaDias, DateOnly? FechaPrevista,
        decimal? PedidoMinimo, string? Idioma, MaestroDto Comprador);
    private sealed record EmpezarDto(PropuestaDto Propuesta, List<ResumenDto> Abiertos, string? Aviso);
    private sealed record LineaPorRecibirDto(Guid LineaPedidoId, decimal Pendiente, Guid? AlmacenId, string? AlmacenNombre, DateOnly? FechaPrevista);
    private sealed record LineaAlbaranDto(Guid LineaPedidoId, decimal Cantidad, Guid? AlmacenId, string? AlmacenNombre);
    private sealed record AlbaranDto(Guid Id, Guid? AlmacenId, string? AlmacenNombre, List<LineaAlbaranDto> Lineas);
    private sealed record ExistenciaDto(Guid AlmacenId, string AlmacenNombre, decimal Cantidad);
    private sealed record PropuestaFacturaDto(decimal Base, decimal Cuota, decimal Total);
    private sealed record DesgloseGastoDto(string CodigoIva, decimal Base, decimal Cuota);
    private sealed record GastoDto(decimal BaseImponible, decimal CuotaIva, decimal Total, string CodigoIva, List<DesgloseGastoDto> Desglose);
    private sealed record PrecioDto(decimal Precio);
    private sealed record ProductoDto(decimal PrecioCompra);
    private sealed record SolicitudDto(Guid Id, Guid DocumentoId, decimal Importe, string Estado);
    private sealed record PrevistoDto(string Clase, DateOnly Fecha, string? Almacen, decimal Cantidad);
    private sealed record PrevisionDto(List<PrevistoDto> Documentos);
    private sealed record ApunteDto(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoDto(Guid Id, List<ApunteDto> Apuntes);
    private sealed record InvitadoDto(string? EnlaceContrasena);
    private sealed record TokenDto(string Token);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<string> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        var problema = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
        problema.Codigo.Should().Be(codigo);
        return problema.Title!;
    }

    private static List<string> Avisos(HttpResponseMessage r) => r.Headers.TryGetValues("X-Avisos", out var v) ? JsonSerializer.Deserialize<List<string>>(Uri.UnescapeDataString(v.Single()))! : [];

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre, decimal coste, string iva = "IVA21") =>
        CrearAsync(c, "/productos", new { Nombre = nombre, PrecioUnitario = coste * 2m, PrecioCompra = coste, CodigoIva = iva, Tipo = "Bien", ControlarStock = true });

    private static Task<HttpResponseMessage> PedirAsync(HttpClient c, object datos) => c.PostAsJsonAsync("/compras/pedidos", datos);

    private static async Task<PedidoDto> PedidoAsync(HttpClient c, object datos) => await LeerAsync<PedidoDto>(await PedirAsync(c, datos));

    private static async Task<PedidoDto> VerAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<PedidoDto>($"/compras/pedidos/{id}"))!;

    private static async Task<List<string>> ListaAsync(HttpClient c, string filtro) =>
        (await c.GetFromJsonAsync<ListaDto>($"/compras/pedidos/lista?{filtro}"))!.Pedidos.ConvertAll(p => p.ProveedorNombre);

    private static Task<HttpResponseMessage> RecibirAsync(HttpClient c, PedidoDto pedido, params (int Linea, decimal Cantidad)[] lineas) =>
        c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/recibir", new { Lineas = lineas.Select(l => new { LineaPedidoId = pedido.Lineas[l.Linea].Id, l.Cantidad }) });

    [Fact]
    public async Task Se_empieza_con_lo_habitual_del_proveedor_y_queda_en_el_pedido()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var forma = await CrearAsync(c, "/formas-pago", new { Nombre = "Transferencia 60 días", GeneraVencimiento = true, DiasVencimiento = 60, MedioPago = "Transferencia" });
        var transportista = await CrearAsync(c, "/transportistas", new { Nombre = "Transportes Turia" });
        var proveedor = await CrearAsync(c, "/proveedores", new
        {
            Nombre = "Cartonajes del Sur SL", NifFiscal = "B12345674", Calle = "Polígono Norte, 4", CodigoPostal = "41007", Poblacion = "Sevilla", Provincia = "Sevilla", FormaPagoDefectoId = forma,
            Incoterm = "DAP", Portes = "Pagados", TransportistaHabitualId = transportista, PlazoEntregaDias = 5, PedidoMinimo = 500m, ObservacionesDocumentos = "Entregar en el muelle 2", Idioma = "fr",
        });

        var empezar = await LeerAsync<EmpezarDto>(await c.GetAsync($"/compras/pedidos/nuevo?proveedorId={proveedor}&fecha=2026-03-02"));
        empezar.Aviso.Should().BeNull();
        empezar.Abiertos.Should().BeEmpty();
        var propuesta = empezar.Propuesta;
        (propuesta.Incoterm, propuesta.Portes, propuesta.Transportista.Nombre, propuesta.FormaPago.Nombre).Should().Be(("DAP", "Pagados", "Transportes Turia", "Transferencia 60 días"));
        (propuesta.Observaciones, propuesta.Divisa, propuesta.PlazoEntregaDias, propuesta.FechaPrevista, propuesta.PedidoMinimo, propuesta.Idioma, propuesta.Comprador.Nombre)
            .Should().Be(("Entregar en el muelle 2", "EUR", 5, new DateOnly(2026, 3, 7), 500m, "fr", "Ana"));

        // Sin decir nada más que la línea, el pedido queda con todo ello y con el NIF y el domicilio de hoy.
        var pedido = await PedidoAsync(c, new { ProveedorId = proveedor, Fecha = "2026-03-02", Referencia = "OF-221", AtencionDe = "Luis", Lineas = new[] { new { Descripcion = "Cajas", Cantidad = 100m, PrecioUnitario = 2m } } });
        (pedido.FechaPrevista, pedido.Incoterm, pedido.Portes, pedido.TransportistaId, pedido.Observaciones).Should().Be((new DateOnly(2026, 3, 7), "DAP", "Pagados", transportista, "Entregar en el muelle 2"));
        (pedido.FormaPagoId, pedido.FormaPagoProveedor, pedido.Idioma, pedido.CompradorNombre, pedido.AtencionDe, pedido.Referencia).Should().Be((null, "Transferencia 60 días", "fr", "Ana", "Luis", "OF-221"));
        pedido.ProveedorNif.Should().Be("B12345674");
        pedido.ProveedorDomicilio.Should().Contain("Polígono Norte, 4").And.Contain("41007 Sevilla");
        pedido.Totales!.Should().BeEquivalentTo(new { Base = 200m, Iva = 42m, Recargo = 0m, Total = 242m });

        // Al confirmarlo avisa de que no llega al mínimo, y otro con la misma referencia, de que puede estar repetido.
        var confirmado = await c.PostAsync($"/compras/pedidos/{pedido.Id}/confirmar", null);
        Avisos(confirmado).Should().ContainSingle().Which.Should().Contain("no alcanza el pedido mínimo de Cartonajes del Sur SL");
        var otro = await PedirAsync(c, new { ProveedorId = proveedor, Fecha = "2026-03-03", Referencia = "of-221", Lineas = new[] { new { Descripcion = "Cajas", Cantidad = 1m, PrecioUnitario = 2m } } });
        Avisos(otro).Should().ContainSingle().Which.Should().Contain("ya tiene la referencia");

        // Y la próxima vez se ve lo que ya se le ha pedido.
        (await LeerAsync<EmpezarDto>(await c.GetAsync($"/compras/pedidos/nuevo?proveedorId={proveedor}"))).Abiertos.Should().ContainSingle().Which.NumeroCompleto.Should().Be(pedido.NumeroCompleto);
        await ProblemaAsync(await c.GetAsync($"/compras/pedidos/nuevo?proveedorId={Guid.NewGuid()}"), HttpStatusCode.NotFound, "proveedor.no_encontrado");
    }

    [Fact]
    public async Task Como_comprador_se_ofrecen_los_usuarios_de_la_empresa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PostAsJsonAsync("/usuarios/invitar", new { Email = Ayudas.EmailUnico(), Nombre = "Zoe Compras", Rol = "usuario" })).EnsureSuccessStatusCode();
        // Otra empresa no los ve, ni ella a los suyos.
        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var compradores = await LeerAsync<List<MaestroDto>>(await c.GetAsync("/compras/pedidos/compradores"));
        compradores.Select(x => x.Nombre).Should().Equal("Ana", "Zoe Compras");
        (await LeerAsync<List<MaestroDto>>(await otra.GetAsync("/compras/pedidos/compradores"))).Should().ContainSingle().Which.Id.Should().NotBe(compradores[0].Id!.Value);

        var pedido = await PedidoAsync(c, new { ProveedorTexto = "Ferretería", CompradorId = compradores[1].Id, Lineas = new[] { new { Descripcion = "Cajas", Cantidad = 1m, PrecioUnitario = 2m } } });
        pedido.CompradorNombre.Should().Be("Zoe Compras");
    }

    [Fact]
    public async Task Cada_linea_con_su_iva_y_el_recargo_si_la_empresa_esta_en_equivalencia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Mayorista SL", NifFiscal = Ayudas.GenerarNif() });
        var (pan, papel) = (await ArticuloAsync(c, "Pan", 1m, "IVA4"), await ArticuloAsync(c, "Papel", 3m));

        var pedido = await PedidoAsync(c, new
        {
            ProveedorId = proveedor,
            Lineas = new object[] { new { ProductoId = pan, Cantidad = 100m }, new { ProductoId = papel, Cantidad = 10m }, new { Descripcion = "Palé", Cantidad = 1m, PrecioUnitario = 20m, CodigoIva = "IVA10" } },
        });
        pedido.Lineas.Select(l => l.CodigoIva).Should().Equal("IVA4", "IVA21", "IVA10");
        pedido.Totales!.Desglose.Select(d => (d.CodigoIva, d.Base, d.Cuota)).Should().Equal(("IVA21", 30m, 6.3m), ("IVA10", 20m, 2m), ("IVA4", 100m, 4m));
        pedido.Totales.Total.Should().Be(162.3m);

        // Un tipo que no existe no espera a la factura para decirse.
        await ProblemaAsync(await PedirAsync(c, new { ProveedorId = proveedor, Lineas = new[] { new { ProductoId = pan, Cantidad = 1m, CodigoIva = "IVA99" } } }), HttpStatusCode.BadRequest, "impuesto.desconocido");

        // Al facturar va cada una con el suyo.
        (await c.PostAsync($"/compras/pedidos/{pedido.Id}/confirmar", null)).EnsureSuccessStatusCode();
        await LeerAsync<PedidoDto>(await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { }));
        var factura = (await c.GetFromJsonAsync<List<GastoDto>>("/gastos"))!.Should().ContainSingle().Subject;
        factura.Desglose.Select(d => (d.CodigoIva, d.Base, d.Cuota)).Should().Equal(("IVA21", 30m, 6.3m), ("IVA10", 20m, 2m), ("IVA4", 100m, 4m));
        (factura.BaseImponible, factura.CuotaIva, factura.Total).Should().Be((150m, 12.3m, 162.3m));
    }

    [Fact]
    public async Task Se_cambia_entero_y_lo_recibido_no_se_toca()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Suministros SL", NifFiscal = Ayudas.GenerarNif() });
        var forma = await CrearAsync(c, "/formas-pago", new { Nombre = "Contado", MedioPago = "Transferencia" });
        var (tornillo, tuerca) = (await ArticuloAsync(c, "Tornillo", 2m), await ArticuloAsync(c, "Tuerca", 1m));
        var pedido = await PedidoAsync(c, new { ProveedorId = proveedor, Fecha = "2026-02-10", Confirmar = true, Lineas = new[] { new { ProductoId = tornillo, Cantidad = 10m }, new { ProductoId = tuerca, Cantidad = 20m } } });
        (pedido.Estado, pedido.Total, pedido.PuedeCambiarse).Should().Be(("Confirmado", 40m, true));

        // Toda la cabecera y las líneas: una cambia, otra se quita y otra se añade.
        var cambiado = await LeerAsync<PedidoDto>(await c.PutAsJsonAsync($"/compras/pedidos/{pedido.Id}", new
        {
            Fecha = "2026-02-11", FechaPrevista = "2026-02-20", DireccionEntrega = "Obra Calle Mayor, 1", FormaPagoId = forma, Portes = "Debidos", Referencia = "P-9", AtencionDe = "Marta",
            Observaciones = "Llamar antes", NotasInternas = "Pactado por teléfono",
            Lineas = new object[] { new { pedido.Lineas[0].Id, Cantidad = 12m, PrecioUnitario = 1.5m, Descuento = 10m }, new { Descripcion = "Portes especiales", Cantidad = 1m, PrecioUnitario = 5m } },
        }));
        (cambiado.Fecha, cambiado.FechaPrevista, cambiado.DireccionEntrega, cambiado.FormaPagoNombre, cambiado.Portes, cambiado.Referencia).Should().Be((new DateOnly(2026, 2, 11), new DateOnly(2026, 2, 20), "Obra Calle Mayor, 1", "Contado", "Debidos", "P-9"));
        (cambiado.Observaciones, cambiado.NotasInternas, cambiado.CompradorId).Should().Be(("Llamar antes", "Pactado por teléfono", null));
        cambiado.Lineas.Select(l => (l.Descripcion, l.Cantidad, l.PrecioUnitario, l.Descuento, l.Importe)).Should().Equal(("Tornillo", 12m, 1.5m, 10m, 16.2m), ("Portes especiales", 1m, 5m, 0m, 5m));
        (await VerAsync(c, pedido.Id)).Should().BeEquivalentTo(cambiado);

        // Con algo recibido: ni el precio ni la fecha ni menos de lo que ha entrado; el resto, sí.
        (await RecibirAsync(c, cambiado, (0, 5m))).StatusCode.Should().Be(HttpStatusCode.Created);
        async Task<HttpResponseMessage> Cambiar(decimal cantidad, decimal? precio = null, string? fecha = null) =>
            await c.PutAsJsonAsync($"/compras/pedidos/{pedido.Id}", new { Fecha = fecha, Lineas = new[] { new { cambiado.Lineas[0].Id, Cantidad = cantidad, PrecioUnitario = precio } } });
        await ProblemaAsync(await Cambiar(12m, 2m), HttpStatusCode.Conflict, "pedido.linea_recibida");
        await ProblemaAsync(await Cambiar(4m), HttpStatusCode.BadRequest, "pedido.menos_que_lo_recibido");
        await ProblemaAsync(await Cambiar(12m, fecha: "2026-02-12"), HttpStatusCode.Conflict, "pedido.fecha_con_recepciones");
        var final = await LeerAsync<PedidoDto>(await Cambiar(5m));
        (final.Situacion, final.RecibidoCompleto, final.Lineas.Count, final.HayQueFacturar).Should().Be(("Recibido", true, 1, true));

        // Facturado, ya no se cambia; y desde otra empresa ni se ve.
        await LeerAsync<PedidoDto>(await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { }));
        await ProblemaAsync(await Cambiar(6m), HttpStatusCode.Conflict, "pedido.cerrado");
        var (ajeno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        foreach (var r in new[] { await ajeno.GetAsync($"/compras/pedidos/{pedido.Id}"), await ajeno.PutAsJsonAsync($"/compras/pedidos/{pedido.Id}", new { }), await ajeno.PostAsync($"/compras/pedidos/{pedido.Id}/cancelar", null) })
        {
            await ProblemaAsync(r, HttpStatusCode.NotFound, "pedido.no_encontrado");
        }
    }

    [Fact]
    public async Task Lo_que_no_llega_se_cierra_y_deja_de_esperarse()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Suministros SL", NifFiscal = Ayudas.GenerarNif() });
        var tornillo = await ArticuloAsync(c, "Tornillo", 2m);
        var pedido = await PedidoAsync(c, new { ProveedorId = proveedor, Confirmar = true, Lineas = new[] { new { ProductoId = tornillo, Cantidad = 10m } } });
        async Task<int> Previstos() => (await c.GetFromJsonAsync<PrevisionDto>($"/inventario/prevision/{tornillo}"))!.Documentos.Count;
        (await Previstos()).Should().Be(1);

        await ProblemaAsync(await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/cerrar-pendiente", new { }), HttpStatusCode.Conflict, "pedido.nada_recibido");
        (await RecibirAsync(c, pedido, (0, 6m))).StatusCode.Should().Be(HttpStatusCode.Created);
        await ProblemaAsync(await c.PostAsync($"/compras/pedidos/{pedido.Id}/cancelar", null), HttpStatusCode.Conflict, "pedido.con_recepciones");

        var cerrado = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/cerrar-pendiente", new { Motivo = "Descatalogado" }));
        (cerrado.Situacion, cerrado.Total, cerrado.Totales!.Total).Should().Be(("Recibido", 12m, 14.52m));
        cerrado.Lineas[0].Should().Match<LineaDto>(l => l.CantidadAnulada == 4m && l.MotivoAnulada == "Descatalogado" && l.PendienteRecibir == 0m);
        (await Previstos()).Should().Be(0);
        (await ListaAsync(c, "pendientes=DeRecibir")).Should().BeEmpty();
        (await ListaAsync(c, "pendientes=DeFacturar")).Should().Equal("Suministros SL");
        await ProblemaAsync(await RecibirAsync(c, pedido, (0, 1m)), HttpStatusCode.BadRequest, "pedido.sobre_recepcion");

        var abierto = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/reabrir", new { }));
        (abierto.Situacion, abierto.Total).Should().Be(("RecibidoParcial", 20m));
        (await Previstos()).Should().Be(1);
    }

    [Fact]
    public async Task Un_pedido_de_varios_almacenes_entra_en_cada_uno_el_dia_que_toca()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Suministros SL", NifFiscal = Ayudas.GenerarNif() });
        var (central, norte) = (await CrearAsync(c, "/inventario/almacenes", new { Codigo = "CEN", Nombre = "Central" }), await CrearAsync(c, "/inventario/almacenes", new { Codigo = "NOR", Nombre = "Norte" }));
        var tornillo = await ArticuloAsync(c, "Tornillo", 2m);
        var (pronto, tarde) = (Ayudas.Hoy.AddDays(3), Ayudas.Hoy.AddDays(12));
        await ProblemaAsync(await PedirAsync(c, new { ProveedorId = proveedor, AlmacenId = Guid.NewGuid(), Lineas = new[] { new { ProductoId = tornillo, Cantidad = 1m } } }), HttpStatusCode.NotFound, "almacen.no_encontrado");

        var pedido = await PedidoAsync(c, new
        {
            ProveedorId = proveedor, AlmacenId = central, FechaPrevista = pronto, Confirmar = true,
            Lineas = new object[] { new { ProductoId = tornillo, Cantidad = 10m }, new { ProductoId = tornillo, Cantidad = 4m, AlmacenId = norte, FechaPrevista = tarde } },
        });
        pedido.Lineas.Select(l => (l.AlmacenNombre, l.FechaPrevista)).Should().Equal((null, null), ("Norte", tarde));
        (await c.GetFromJsonAsync<PrevisionDto>($"/inventario/prevision/{tornillo}"))!.Documentos.Select(d => (d.Fecha, d.Almacen, d.Cantidad)).Should().Equal((pronto, "Central", 10m), (tarde, "Norte", 4m));
        (await c.GetFromJsonAsync<List<LineaPorRecibirDto>>($"/compras/pedidos/{pedido.Id}/por-recibir"))!.Select(l => (l.AlmacenNombre, l.FechaPrevista)).Should().Equal(("Central", pronto), ("Norte", tarde));

        // Se recibe de una vez y cada línea entra en el suyo; el albarán es del primero.
        (await RecibirAsync(c, pedido, (0, 10m), (1, 4m))).StatusCode.Should().Be(HttpStatusCode.Created);
        var albaran = (await c.GetFromJsonAsync<List<AlbaranDto>>($"/compras/pedidos/{pedido.Id}/albaranes"))!.Single();
        albaran.AlmacenNombre.Should().Be("Central");
        albaran.Lineas.Select(l => l.AlmacenNombre).Should().Equal(null, "Norte");
        (await c.GetFromJsonAsync<List<ExistenciaDto>>($"/inventario/stock/producto/{tornillo}"))!.Select(e => (e.AlmacenNombre, e.Cantidad)).Should().BeEquivalentTo(new[] { ("Central", 10m), ("Norte", 4m) });
    }

    [Fact]
    public async Task En_la_moneda_del_proveedor_y_la_empresa_en_euros()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).EnsureSuccessStatusCode();
        await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true });
        (await c.PutAsJsonAsync("/contabilidad/contabilizar-albaranes", new { Contabilizar = true })).EnsureSuccessStatusCode();
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Boston Supplies Inc", Pais = "US", Divisa = "USD", Idioma = "en", RegimenIva = "General" });
        var tornillo = await ArticuloAsync(c, "Tornillo", 8m);

        // Sin cambio en la empresa no se puede.
        object Datos(decimal? precio = null, decimal? cambio = null) => new { ProveedorId = proveedor, Confirmar = true, Cambio = cambio, Lineas = new[] { new { ProductoId = tornillo, Cantidad = 10m, PrecioUnitario = precio } } };
        await ProblemaAsync(await PedirAsync(c, Datos()), HttpStatusCode.BadRequest, "divisa.sin_tasa");
        (await c.PostAsJsonAsync("/tipos-cambio", new { Divisa = "USD", Fecha = Ayudas.Hoy, TasaEur = 0.8m })).EnsureSuccessStatusCode();

        // El coste de la ficha está en euros: 8 € son 10 $.
        (await c.GetFromJsonAsync<PrecioDto>($"/compras/precio?productoId={tornillo}&proveedorId={proveedor}&divisa=USD"))!.Precio.Should().Be(10m);
        var pedido = await PedidoAsync(c, Datos());
        (pedido.Divisa, pedido.Cambio, pedido.CambioPactado, pedido.Total, pedido.TotalEnEuros).Should().Be(("USD", 1.25m, false, 100m, 80m));
        pedido.Totales!.Total.Should().Be(121m);
        (await c.GetFromJsonAsync<ListaDto>("/compras/pedidos/lista"))!.Pedidos.Single().Should().Match<ResumenDto>(p => p.Base == 80m && p.BaseDivisa == 100m && p.PorRecibir == 80m && p.Divisa == "USD");

        // Con el cambio acordado, los precios escritos no cambian y el contravalor sí.
        var pactado = await PedidoAsync(c, Datos(20m, 1.6m));
        (pactado.CambioPactado, pactado.Total, pactado.TotalEnEuros).Should().Be((true, 200m, 125m));

        // A euros: los precios que no se escriben se pasan.
        var enEuros = await LeerAsync<PedidoDto>(await c.PutAsJsonAsync($"/compras/pedidos/{pactado.Id}", new { Divisa = "EUR" }));
        (enEuros.Divisa, enEuros.Lineas[0].PrecioUnitario, enEuros.Total, enEuros.Totales!.Total).Should().Be(("EUR", 12.5m, 125m, 151.25m));

        // La mercancía entra y se contabiliza en euros, y su factura también.
        (await RecibirAsync(c, pedido, (0, 10m))).StatusCode.Should().Be(HttpStatusCode.Created);
        (await c.GetFromJsonAsync<ProductoDto>($"/productos/{tornillo}"))!.PrecioCompra.Should().Be(8m);
        var propuesta = (await c.GetFromJsonAsync<PropuestaFacturaDto>($"/compras/pedidos/{pedido.Id}/propuesta-factura"))!;
        (propuesta.Base, propuesta.Cuota, propuesta.Total).Should().Be((80m, 16.8m, 96.8m));
        await LeerAsync<PedidoDto>(await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { }));
        (await c.GetFromJsonAsync<List<GastoDto>>("/gastos"))!.Should().ContainSingle().Which.BaseImponible.Should().Be(80m);
        var diario = (await c.GetFromJsonAsync<List<AsientoDto>>($"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}"))!.SelectMany(a => a.Apuntes).Where(a => a.CuentaCodigo == "4009").ToList();
        (diario.Sum(a => a.Debe), diario.Sum(a => a.Haber)).Should().Be((80m, 80m));

        await ProblemaAsync(await PedirAsync(c, new { ProveedorId = proveedor, Divisa = "JPY", Lineas = new[] { new { Descripcion = "X", Cantidad = 1m } } }), HttpStatusCode.BadRequest, "divisa.sin_centimos");
    }

    [Fact]
    public async Task Se_anota_que_se_le_ha_mandado_y_si_cambia_despues()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var pedido = await PedidoAsync(c, new { ProveedorTexto = "Ferretería Paco", Lineas = new[] { new { Descripcion = "Llave", Cantidad = 1m, PrecioUnitario = 9m } } });
        var marcar = $"/compras/pedidos/{pedido.Id}/marcar-enviado";
        await ProblemaAsync(await c.PostAsJsonAsync(marcar, new { Via = "Telefono" }), HttpStatusCode.Conflict, "pedido.sin_confirmar");
        (await c.PostAsync($"/compras/pedidos/{pedido.Id}/confirmar", null)).EnsureSuccessStatusCode();
        (await ListaAsync(c, "pendientes=DeEnviar")).Should().ContainSingle();

        var enviado = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync(marcar, new { Via = "WhatsApp", Destinatario = "600 100 200" }));
        (enviado.EnviadoPor, enviado.EnviadoA, enviado.EnviadoEn is null, enviado.CambiadoTrasEnviar).Should().Be(("WhatsApp", "600 100 200", false, false));
        (await ListaAsync(c, "pendientes=DeEnviar")).Should().BeEmpty();

        // Las notas internas no las ve el proveedor; la fecha de entrega, sí.
        (await LeerAsync<PedidoDto>(await c.PutAsJsonAsync($"/compras/pedidos/{pedido.Id}", new { NotasInternas = "Es urgente" }))).CambiadoTrasEnviar.Should().BeFalse();
        (await LeerAsync<PedidoDto>(await c.PutAsJsonAsync($"/compras/pedidos/{pedido.Id}", new { FechaPrevista = Ayudas.Hoy.AddDays(4) }))).CambiadoTrasEnviar.Should().BeTrue();
        (await c.GetFromJsonAsync<ListaDto>("/compras/pedidos/lista?pendientes=DeEnviar"))!.Pedidos.Single().Enviado.Should().Be("Cambiado");
        (await LeerAsync<PedidoDto>(await c.DeleteAsync(marcar))).EnviadoEn.Should().BeNull();
    }

    [Fact]
    public async Task La_lista_se_busca_por_lo_que_falta_y_por_texto()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        async Task<PedidoDto> Nuevo(string proveedor, DateOnly fecha, DateOnly? entrega, bool confirmar = true, string? referencia = null, string articulo = "Material") => await PedidoAsync(c, new
        {
            ProveedorTexto = proveedor, Fecha = fecha, FechaPrevista = entrega, Referencia = referencia, Confirmar = confirmar, Lineas = new[] { new { Descripcion = articulo, Cantidad = 10m, PrecioUnitario = 1m } },
        });
        var hoy = Ayudas.Hoy;
        var retrasado = await Nuevo("Ayer SL", hoy.AddDays(-8), hoy.AddDays(-1), referencia: "100%_A");
        await Nuevo("Mañana SL", hoy.AddDays(-6), hoy.AddDays(1), articulo: "Llave inglesa");
        await Nuevo("Sin fecha SL", hoy.AddDays(-4), null);
        await Nuevo("Borrador SL", hoy.AddDays(-2), hoy.AddDays(-1), confirmar: false);

        (await ListaAsync(c, "")).Should().Equal("Borrador SL", "Sin fecha SL", "Mañana SL", "Ayer SL");
        (await ListaAsync(c, "pendientes=DeRecibir")).Should().Equal("Sin fecha SL", "Mañana SL", "Ayer SL");
        (await ListaAsync(c, "pendientes=Retrasados")).Should().Equal("Ayer SL");
        (await ListaAsync(c, $"entregaHasta={hoy.AddDays(1):yyyy-MM-dd}")).Should().Equal("Mañana SL", "Ayer SL");
        (await ListaAsync(c, "estado=Borrador")).Should().Equal("Borrador SL");
        (await ListaAsync(c, $"desde={hoy.AddDays(-6):yyyy-MM-dd}&hasta={hoy.AddDays(-4):yyyy-MM-dd}")).Should().Equal("Sin fecha SL", "Mañana SL");
        (await ListaAsync(c, "texto=llave")).Should().Equal("Mañana SL");
        (await ListaAsync(c, "texto=100%25_a")).Should().Equal("Ayer SL");
        (await ListaAsync(c, "texto=%25")).Should().Equal("Ayer SL");
        (await ListaAsync(c, $"texto={Uri.EscapeDataString(retrasado.NumeroCompleto)}")).Should().Contain("Ayer SL");
        (await c.GetFromJsonAsync<ListaDto>("/compras/pedidos/lista?texto=ayer"))!.Pedidos.Single().Should().Match<ResumenDto>(p => p.Retrasado && p.PorRecibir == 10m && p.FechaPrevista == hoy.AddDays(-1));
    }

    [Fact]
    public async Task Cambiarlo_vuelve_a_pedir_aprobacion_y_la_anterior_se_anula()
    {
        var (c, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        // La pantalla de reglas lo llama «PedidoCompra».
        (await c.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "PedidoCompra", UmbralImporte = 1000m, Activa = true })).EnsureSuccessStatusCode();
        var pedido = await PedidoAsync(c, new { ProveedorTexto = "Maquinaria SA", Confirmar = true, Lineas = new[] { new { Descripcion = "Torno", Cantidad = 1m, PrecioUnitario = 900m } } });
        pedido.Estado.Should().Be("Confirmado");

        async Task<HttpResponseMessage> Precio(decimal precio) => await c.PutAsJsonAsync($"/compras/pedidos/{pedido.Id}", new { Lineas = new[] { new { pedido.Lineas[0].Id, Cantidad = 1m, PrecioUnitario = precio } } });
        async Task<List<SolicitudDto>> Solicitudes() => (await c.GetFromJsonAsync<List<SolicitudDto>>("/aprobaciones/solicitudes"))!.Where(s => s.DocumentoId == pedido.Id).OrderBy(s => s.Importe).ToList();

        // Sube por encima del umbral: vuelve a aprobación y no se recibe.
        var subido = await Precio(1500m);
        Avisos(subido).Should().Contain(a => a.Contains("pendiente de aprobación")).And.Contain(a => a.StartsWith("Ningún otro usuario"));
        (await LeerAsync<PedidoDto>(subido)).Estado.Should().Be("PendienteAprobacion");
        await ProblemaAsync(await RecibirAsync(c, pedido, (0, 1m)), HttpStatusCode.Conflict, "pedido.no_confirmado");

        // Se cambia antes de resolverla: la solicitud es otra, y la de antes ya no se puede aprobar.
        (await LeerAsync<PedidoDto>(await Precio(1800m))).Estado.Should().Be("PendienteAprobacion");
        (await Solicitudes()).Select(s => (s.Importe, s.Estado)).Should().Equal((1500m, "Anulada"), (1800m, "Pendiente"));
        var jefe = await OtroPropietarioAsync(c, empresaId);
        await ProblemaAsync(await jefe.PostAsync($"/aprobaciones/solicitudes/{(await Solicitudes())[0].Id}/aprobar", null), HttpStatusCode.Conflict, "aprobacion.ya_resuelta");

        // Por debajo ya no hace falta, y cancelarlo también anula la suya.
        (await LeerAsync<PedidoDto>(await Precio(800m))).Estado.Should().Be("Confirmado");
        (await Solicitudes()).Should().OnlyContain(s => s.Estado == "Anulada");
        (await LeerAsync<PedidoDto>(await Precio(2000m))).Estado.Should().Be("PendienteAprobacion");
        (await c.PostAsync($"/compras/pedidos/{pedido.Id}/cancelar", null)).EnsureSuccessStatusCode();
        (await Solicitudes()).Should().HaveCount(3).And.OnlyContain(s => s.Estado == "Anulada");

        // Con algo recibido, ampliarlo por encima del umbral pide otro pedido.
        var otro = await PedidoAsync(c, new { ProveedorTexto = "Maquinaria SA", Confirmar = true, Lineas = new[] { new { Descripcion = "Broca", Cantidad = 10m, PrecioUnitario = 90m } } });
        (await RecibirAsync(c, otro, (0, 1m))).StatusCode.Should().Be(HttpStatusCode.Created);
        await ProblemaAsync(await c.PutAsJsonAsync($"/compras/pedidos/{otro.Id}", new { Lineas = new[] { new { otro.Lineas[0].Id, Cantidad = 20m } } }), HttpStatusCode.Conflict, "pedido.ampliacion_con_aprobacion");
        (await VerAsync(c, otro.Id)).Total.Should().Be(900m);
    }

    private async Task<HttpClient> OtroPropietarioAsync(HttpClient c, Guid empresaId)
    {
        var email = Ayudas.EmailUnico();
        var invitado = await LeerAsync<InvitadoDto>(await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Jefa", Rol = "propietario" }));
        var otro = _fabrica.CreateClient();
        (await otro.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.EnlaceContrasena, NuevaContrasena = "contrasena123" })).EnsureSuccessStatusCode();
        otro.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<TokenDto>(await otro.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }))).Token);
        otro.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<TokenDto>(await otro.PostAsync($"/empresas/{empresaId}/seleccionar", null))).Token);
        return otro;
    }
}
