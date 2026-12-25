using System.Net;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>La factura de compra de varios albaranes y pedidos: sus líneas, su corrección, su anulación, sus documentos adjuntos, sus pagos y la lista.</summary>
public sealed class FacturaDeAlbaranesEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public FacturaDeAlbaranesEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record ProblemaDto(string Title, string? Codigo);
    private sealed record LineaDocDto(Guid Id, string Descripcion, decimal Cantidad, decimal CantidadFacturada);
    private sealed record PedidoDto(Guid Id, string NumeroCompleto, string Estado, string Situacion, bool HayQueFacturar, List<LineaDocDto> Lineas);
    private sealed record AlbaranDto(Guid Id, string NumeroCompleto, string Estado, List<LineaDocDto> Lineas);
    private sealed record OrigenDto(Guid? AlbaranId, Guid? LineaAlbaranId, Guid? PedidoId, Guid? LineaPedidoId, Guid? ConceptoId, string Documento);
    private sealed record LineaDto(Guid Id, Guid? ProductoId, string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal Importe, decimal Base, string CodigoIva, OrigenDto? Origen);
    private sealed record VencimientoDto(int Numero, DateOnly Fecha, decimal Importe);
    private sealed record GastoDto(Guid Id, string? NumeroCompleto, string Concepto, DateOnly Fecha, decimal BaseImponible, decimal CuotaIva, decimal Total, string Estado, Guid? ProveedorId, Guid? FormaPagoId, Guid? CentroCosteId,
        string? NotasInternas, string? MotivoAnulacion, string? AnuladoPor, string? AvisoRiesgo, List<LineaDto> Lineas, List<VencimientoDto> Vencimientos);
    private sealed record MaestroDto(Guid? Id, string? Nombre);
    private sealed record DocumentoDto(Guid Id, string NumeroCompleto);
    private sealed record AdjuntoDto(Guid Id, string Nombre, string Tipo, int Tamano, string Usuario);
    private sealed record FacturaDto(GastoDto Factura, MaestroDto FormaPago, List<DocumentoDto> Albaranes, List<DocumentoDto> Pedidos, List<AdjuntoDto> Adjuntos);
    private sealed record LineaPorFacturarDto(Guid Id, string Descripcion, decimal Pendiente, decimal Importe, bool SinPrecio, string? Pedido);
    private sealed record PorFacturarDto(Guid Id, string NumeroCompleto, decimal Importe, List<LineaPorFacturarDto> Lineas);
    private sealed record InicioDto(string Nombre, string Divisa, MaestroDto FormaPago, decimal PorcentajeIrpf, string? Aviso, List<PorFacturarDto> Albaranes, List<PorFacturarDto> Pedidos);
    private sealed record LineaParaDto(Guid? ProductoId, string Descripcion, decimal Cantidad, decimal PrecioUnitario, decimal Descuento, decimal Importe, string? CodigoIva, string? Cuenta, string Documento, Guid? LineaAlbaranId,
        Guid? LineaPedidoId, Guid? ConceptoId, bool Fijo);
    private sealed record PropuestaDto(Guid? ProveedorId, string Divisa, Guid? CentroCosteId, MaestroDto FormaPago, List<LineaParaDto> Lineas);
    private sealed record CalculadaDto(GastoDto Factura, List<string> Avisos);
    private sealed record EnListaDto(Guid Id, string Numero, string Situacion, decimal Total, decimal Pagado, decimal Pendiente, DateOnly? Vencimiento, List<string> Documentos, int Adjuntos);
    private sealed record ListaDto(List<EnListaDto> Facturas, bool HayMas);
    private sealed record PagoVencimientoDto(int Numero, decimal Importe, decimal Pendiente);
    private sealed record PagoHechoDto(Guid Id, decimal Importe);
    private sealed record PagosDto(decimal Total, decimal Pagado, decimal Pendiente, string Situacion, List<PagoVencimientoDto> Vencimientos, List<PagoHechoDto> Pagos);
    private sealed record ApunteDto(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoDto(Guid Id, DateOnly Fecha, string Concepto, string Origen, List<ApunteDto> Apuntes);
    private sealed record ApunteDeDocumentoDto(string Cuenta, string? Nombre, decimal Debe, decimal Haber);
    private sealed record AsientoDeDocumentoDto(string? Estado, int? Numero, DateOnly? Fecha, List<ApunteDeDocumentoDto> Apuntes);
    private sealed record SolicitudDto(Guid Id, Guid DocumentoId, string Estado);
    private sealed record InvitadoDto(string EnlaceContrasena);
    private sealed record TokenDto(string Token);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static async Task<string> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado, string codigo)
    {
        r.StatusCode.Should().Be(estado, await r.Content.ReadAsStringAsync());
        var p = (await r.Content.ReadFromJsonAsync<ProblemaDto>())!;
        p.Codigo.Should().Be(codigo, p.Title);
        return p.Title;
    }

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre, decimal coste, string iva = "IVA21") =>
        CrearAsync(c, "/productos", new { Nombre = nombre, Tipo = "Bien", ControlarStock = true, PrecioCompra = coste, PrecioVenta = coste * 2m, CodigoIva = iva });

    private static async Task<PedidoDto> PedidoAsync(HttpClient c, Guid proveedor, (Guid Producto, decimal Cantidad, decimal Precio)[] lineas, object[]? conceptos = null, Guid? formaPago = null) =>
        await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorId = proveedor, Confirmar = true, Conceptos = conceptos, FormaPagoId = formaPago, Lineas = lineas.Select(l => new { ProductoId = l.Producto, l.Cantidad, PrecioUnitario = l.Precio }).ToArray(),
        }));

    private static async Task<AlbaranDto> AlbaranAsync(HttpClient c, Guid proveedor, params object[] lineas) =>
        await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync("/compras/albaranes", new { ProveedorId = proveedor, Lineas = lineas }));

    private static object DelPedido(PedidoDto pedido, int linea, decimal cantidad) => new { LineaPedidoId = pedido.Lineas[linea].Id, Cantidad = cantidad };

    private static async Task<AlbaranDto> VerAlbaranAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<AlbaranDto>($"/compras/albaranes/{id}"))!;

    private static async Task<PedidoDto> VerPedidoAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<PedidoDto>($"/compras/pedidos/{id}"))!;

    private static async Task<FacturaDto> VerAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<FacturaDto>($"/compras/facturas/{id}"))!;

    private static async Task<PropuestaDto> LineasAsync(HttpClient c, object documentos) => await LeerAsync<PropuestaDto>(await c.PostAsJsonAsync("/compras/facturas/lineas", documentos));

    private static object[] Para(IEnumerable<LineaParaDto> lineas, Func<LineaParaDto, decimal>? precio = null) => lineas.Select(l => (object)new
    {
        l.Descripcion, l.Cantidad, PrecioUnitario = precio?.Invoke(l) ?? l.PrecioUnitario, l.Descuento, l.CodigoIva, l.LineaAlbaranId, l.LineaPedidoId, l.ConceptoId,
    }).ToArray();

    private static object[] Corregidas(IEnumerable<LineaDto> lineas, Func<LineaDto, decimal>? cantidad = null, Func<LineaDto, decimal>? precio = null) =>
        lineas.Select(l => (object)new { l.Id, l.Descripcion, Cantidad = cantidad?.Invoke(l) ?? l.Cantidad, PrecioUnitario = precio?.Invoke(l) ?? l.PrecioUnitario }).ToArray();

    private static async Task ContabilizarAsync(HttpClient c, bool albaranes = false)
    {
        await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" });
        await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true });
        await c.PutAsJsonAsync("/contabilidad/contabilizar-albaranes", new { Contabilizar = albaranes });
    }

    private static async Task<List<AsientoDto>> DiarioAsync(HttpClient c) => (await c.GetFromJsonAsync<List<AsientoDto>>($"/contabilidad/diario?ejercicio={Ayudas.Hoy.Year}"))!;

    private static async Task<decimal> SaldoAsync(HttpClient c, string cuenta) =>
        (await DiarioAsync(c)).SelectMany(a => a.Apuntes).Where(a => DeLaCuenta(a.CuentaCodigo, cuenta)).Sum(a => a.Debe - a.Haber);

    // La 4009 (facturas pendientes de recibir) no es la del proveedor.
    private static bool DeLaCuenta(string codigo, string cuenta) => codigo.StartsWith(cuenta, StringComparison.Ordinal) && (cuenta == "4009" || !codigo.StartsWith("4009", StringComparison.Ordinal));

    [Fact]
    public async Task Reune_varios_albaranes_un_pedido_y_lineas_sueltas_con_los_precios_de_la_factura()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ContabilizarAsync(c, albaranes: true);
        var forma = await CrearAsync(c, "/formas-pago", new { Nombre = "Transferencia a 30 días", GeneraVencimiento = true, DiasVencimiento = 30, MedioPago = "Transferencia" });
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Suministros Ebro SL", NifFiscal = "B12345674" });
        var (harina, saco) = (await ArticuloAsync(c, "Harina", 2m, "IVA4"), await ArticuloAsync(c, "Saco", 0.5m));
        var p1 = await PedidoAsync(c, proveedor, [(harina, 100m, 2m)], [new { Concepto = "Portes", Valor = 30m, CodigoIva = "IVA21" }], forma);
        var p2 = await PedidoAsync(c, proveedor, [(saco, 200m, 0.5m)], formaPago: forma);
        var p3 = await PedidoAsync(c, proveedor, [(harina, 10m, 3m)], formaPago: forma);
        var a1 = await AlbaranAsync(c, proveedor, DelPedido(p1, 0, 60m), DelPedido(p2, 0, 200m));
        var a2 = await AlbaranAsync(c, proveedor, DelPedido(p1, 0, 40m));

        var inicio = (await c.GetFromJsonAsync<InicioDto>($"/compras/facturas/nueva?proveedorId={proveedor}"))!;
        inicio.Aviso.Should().BeNull();
        inicio.Albaranes.Select(a => (a.NumeroCompleto, a.Importe)).Should().Equal((a1.NumeroCompleto, 220m), (a2.NumeroCompleto, 80m));
        inicio.Albaranes[0].Lineas[0].Pedido.Should().Be(p1.NumeroCompleto);
        inicio.Pedidos.Select(p => (p.NumeroCompleto, p.Importe)).Should().Equal([(p3.NumeroCompleto, 30m)], "los otros dos ya se han recibido enteros");

        var propuesta = await LineasAsync(c, new { Albaranes = new[] { a1.Id, a2.Id }, Pedidos = new[] { p3.Id } });
        propuesta.FormaPago.Id.Should().Be(forma);
        propuesta.Lineas.Select(l => (l.Descripcion, l.Cantidad, l.Importe, l.Documento)).Should().Equal(
            ("Harina", 60m, 120m, a1.NumeroCompleto), ("Saco", 200m, 100m, a1.NumeroCompleto), ("Harina", 40m, 80m, a2.NumeroCompleto), ("Harina", 10m, 30m, p3.NumeroCompleto), ("Portes", 1m, 30m, p1.NumeroCompleto));

        // En la factura el saco viene más barato y se cobra además un palé.
        var lineas = Para(propuesta.Lineas, l => l.Descripcion == "Saco" ? 0.4m : l.PrecioUnitario).Append(new { Descripcion = "Palé", Cantidad = 1m, PrecioUnitario = 10m, CodigoIva = "IVA21" }).ToArray();
        var pedida = new { ProveedorId = proveedor, NumeroFacturaProveedor = "E-1", Lineas = lineas, TotalFactura = 239.20m + 145.20m };
        var calculada = await LeerAsync<CalculadaDto>(await c.PostAsJsonAsync("/compras/facturas/calcular", new { Factura = pedida }));
        calculada.Avisos.Should().BeEmpty();
        calculada.Factura.Total.Should().Be(384.40m, "230 al 4 % y 120 al 21 %");
        (await c.GetFromJsonAsync<ListaDto>("/compras/facturas"))!.Facturas.Should().BeEmpty("calcularla no la registra");

        var factura = await LeerAsync<GastoDto>(await c.PostAsJsonAsync("/compras/facturas", pedida));
        (factura.BaseImponible, factura.Total, factura.Concepto, factura.FormaPagoId).Should().Be((350m, 384.40m, "Compra a Suministros Ebro SL", forma));
        factura.Vencimientos.Single().Fecha.Should().Be(factura.Fecha.AddDays(30));
        factura.Lineas.Select(l => l.Origen?.Documento).Should().Equal(a1.NumeroCompleto, a1.NumeroCompleto, a2.NumeroCompleto, p3.NumeroCompleto, p1.NumeroCompleto, null);

        var ficha = await VerAsync(c, factura.Id);
        ficha.Albaranes.Select(a => a.NumeroCompleto).Should().Equal(a1.NumeroCompleto, a2.NumeroCompleto);
        ficha.Pedidos.Select(p => p.NumeroCompleto).Should().Equal(p1.NumeroCompleto, p2.NumeroCompleto, p3.NumeroCompleto);
        ficha.FormaPago.Nombre.Should().Be("Transferencia a 30 días");
        (await VerAlbaranAsync(c, a1.Id)).Estado.Should().Be("Facturado");
        (await VerPedidoAsync(c, p1.Id)).Situacion.Should().Be("Facturado");
        (await VerPedidoAsync(c, p3.Id)).HayQueFacturar.Should().BeFalse();

        // Lo contabilizado al recibir queda saldado aunque la factura venga más barata.
        (await SaldoAsync(c, "4009")).Should().Be(0m);
        (await SaldoAsync(c, "400")).Should().Be(-384.40m);
        (await SaldoAsync(c, "6")).Should().Be(350m);

        await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas/lineas", new { Albaranes = new[] { a1.Id } }), HttpStatusCode.Conflict, "albaran.facturado");
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", pedida with { NumeroFacturaProveedor = "E-2" }), HttpStatusCode.Conflict, "gasto.cantidad_superada");

        // Anulada, todo vuelve a quedar por facturar.
        await ProblemaAsync(await c.PostAsJsonAsync($"/compras/facturas/{factura.Id}/anular", new { }), HttpStatusCode.BadRequest, "gasto.sin_motivo");
        var anulada = await LeerAsync<GastoDto>(await c.PostAsJsonAsync($"/compras/facturas/{factura.Id}/anular", new { Motivo = "Registrada dos veces" }));
        (anulada.Estado, anulada.MotivoAnulacion, anulada.AnuladoPor).Should().Be(("Anulado", "Registrada dos veces", "Ana"));
        (await VerAlbaranAsync(c, a1.Id)).Estado.Should().Be("PendienteFacturar");
        (await SaldoAsync(c, "400")).Should().Be(0m);
        (await LineasAsync(c, new { Albaranes = new[] { a1.Id, a2.Id }, Pedidos = new[] { p3.Id } })).Lineas.Should().HaveCount(5);
    }

    [Fact]
    public async Task Se_factura_una_parte_y_lo_que_no_corresponde_se_rechaza()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ContabilizarAsync(c, albaranes: true);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Suministros Ebro SL", NifFiscal = "B12345674" });
        var otro = await CrearAsync(c, "/proveedores", new { Nombre = "Cajas Turia SL", NifFiscal = "B98765431" });
        var tornillo = await ArticuloAsync(c, "Tornillo", 0.333m);
        var pedido = await PedidoAsync(c, proveedor, [(tornillo, 10m, 0.333m)]);
        var a = await AlbaranAsync(c, proveedor, DelPedido(pedido, 0, 7m));
        object Factura(string numero, Guid? prov, params object[] lineas) => new { ProveedorId = prov, NumeroFacturaProveedor = numero, Lineas = lineas };
        object Recibido(decimal cantidad) => new { LineaAlbaranId = a.Lineas[0].Id, Cantidad = cantidad, PrecioUnitario = 0.333m };

        // Tres facturas de parte del albarán: entre todas saldan lo contabilizado al recibir, sin que baile un céntimo.
        foreach (var (numero, cantidad) in new[] { ("1", 2m), ("2", 2m), ("3", 3m) })
        {
            await LeerAsync<GastoDto>(await c.PostAsJsonAsync("/compras/facturas", Factura(numero, null, Recibido(cantidad))));
        }

        (await SaldoAsync(c, "4009")).Should().Be(0m);
        (await VerPedidoAsync(c, pedido.Id)).Lineas[0].CantidadFacturada.Should().Be(7m);
        (await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", Factura("4", proveedor, Recibido(1m))), HttpStatusCode.Conflict, "gasto.cantidad_superada")).Should().Contain(a.NumeroCompleto);

        // Lo no recibido se factura desde el pedido; si queda algo recibido, antes va eso.
        var b = await AlbaranAsync(c, proveedor, DelPedido(pedido, 0, 1m));
        object DelMismo(decimal cantidad) => new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = cantidad, PrecioUnitario = 0.333m };
        (await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", Factura("4", proveedor, DelMismo(2m))), HttpStatusCode.Conflict, "pedido.recibido_sin_facturar")).Should().Contain(b.NumeroCompleto);
        var quinta = Factura("5", proveedor, DelMismo(2m), new { LineaAlbaranId = b.Lineas[0].Id, Cantidad = 1m, PrecioUnitario = 0.333m });
        await LeerAsync<GastoDto>(await c.PostAsJsonAsync("/compras/facturas", quinta));
        (await VerPedidoAsync(c, pedido.Id)).Situacion.Should().Be("Facturado");

        // De otro proveedor, sin precio, anulado o de un documento que no existe.
        var ajeno = await AlbaranAsync(c, otro, new { ProductoId = tornillo, Cantidad = 5m, PrecioUnitario = 1m }, new { ProductoId = tornillo, Cantidad = 5m, SinPrecio = true });
        object Ajena(int linea) => new { LineaAlbaranId = ajeno.Lineas[linea].Id, Cantidad = 5m, PrecioUnitario = 1m };
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", Factura("6", proveedor, Ajena(0))), HttpStatusCode.Conflict, "gasto.varios_proveedores");
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", Factura("6", otro, Ajena(1))), HttpStatusCode.Conflict, "albaran.sin_valorar");
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", Factura("6", otro, new { LineaAlbaranId = Guid.NewGuid(), Cantidad = 5m, PrecioUnitario = 1m })), HttpStatusCode.BadRequest, "albaran.linea_desconocida");
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", Factura("6", otro, new { LineaPedidoId = Guid.NewGuid(), Cantidad = 5m, PrecioUnitario = 1m })), HttpStatusCode.BadRequest, "pedido.linea_desconocida");
        await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync($"/compras/albaranes/{ajeno.Id}/anular", new { Motivo = "Mercancía equivocada" }));
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", Factura("6", otro, Ajena(0))), HttpStatusCode.Conflict, "albaran.anulado");
        (await c.GetFromJsonAsync<ListaDto>($"/compras/facturas?proveedorId={otro}"))!.Facturas.Should().BeEmpty();
    }

    [Fact]
    public async Task Se_corrige_con_su_numero_su_asiento_en_la_misma_fecha_y_sus_albaranes_al_dia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ContabilizarAsync(c, albaranes: true);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Suministros Ebro SL", NifFiscal = "B12345674" });
        var saco = await ArticuloAsync(c, "Saco", 1m);
        var pedido = await PedidoAsync(c, proveedor, [(saco, 100m, 1m)]);
        var a = await AlbaranAsync(c, proveedor, DelPedido(pedido, 0, 100m));
        var dia = Ayudas.Hoy.AddDays(-1);
        var cabecera = new { ProveedorId = proveedor, NumeroFacturaProveedor = "E-1", Fecha = dia };
        var f = await LeerAsync<GastoDto>(await c.PostAsJsonAsync("/compras/facturas", new
        {
            cabecera.ProveedorId, cabecera.NumeroFacturaProveedor, cabecera.Fecha, Lineas = Para((await LineasAsync(c, new { Albaranes = new[] { a.Id } })).Lineas),
        }));
        f.Total.Should().Be(121m);

        // Menos cantidad y más cara: el albarán queda facturado en parte.
        var corregida = await LeerAsync<GastoDto>(await c.PutAsJsonAsync($"/compras/facturas/{f.Id}", new
        {
            cabecera.ProveedorId, cabecera.NumeroFacturaProveedor, cabecera.Fecha, Lineas = Corregidas(f.Lineas, _ => 80m, _ => 1.1m), NotasInternas = "Faltaban 20 sacos",
        }));
        (corregida.NumeroCompleto, corregida.BaseImponible, corregida.Total, corregida.NotasInternas).Should().Be((f.NumeroCompleto, 88m, 106.48m, "Faltaban 20 sacos"));
        corregida.Lineas.Single().Origen!.AlbaranId.Should().Be(a.Id);
        (await VerAlbaranAsync(c, a.Id)).Estado.Should().Be("FacturadoParcial");
        (await VerPedidoAsync(c, pedido.Id)).Lineas[0].CantidadFacturada.Should().Be(80m);
        (await SaldoAsync(c, "400")).Should().Be(-106.48m);
        (await SaldoAsync(c, "4009")).Should().Be(-20m, "queda lo recibido y no facturado");
        (await DiarioAsync(c)).Where(x => x.Apuntes.Exists(p => DeLaCuenta(p.CuentaCodigo, "400"))).Select(x => x.Fecha)
            .Should().HaveCount(3).And.OnlyContain(x => x == dia, "el asiento anterior se deshace en su mismo día");
        var asiento = (await c.GetFromJsonAsync<AsientoDeDocumentoDto>($"/compras/facturas/{f.Id}/asiento"))!;
        (asiento.Estado, asiento.Fecha, asiento.Apuntes.Single(x => x.Cuenta.StartsWith("400", StringComparison.Ordinal) && x.Haber > 0m).Haber).Should().Be(("Contabilizado", dia, 106.48m));
        asiento.Apuntes.Should().OnlyContain(x => x.Nombre != null);

        // Más de lo que trajo el albarán no cabe, y la factura sigue como estaba.
        await ProblemaAsync(await c.PutAsJsonAsync($"/compras/facturas/{f.Id}", new { cabecera.ProveedorId, cabecera.NumeroFacturaProveedor, cabecera.Fecha, Lineas = Corregidas(corregida.Lineas, _ => 101m) }),
            HttpStatusCode.Conflict, "gasto.cantidad_superada");
        (await VerAsync(c, f.Id)).Factura.Total.Should().Be(106.48m);
        (await VerAlbaranAsync(c, a.Id)).Lineas[0].CantidadFacturada.Should().Be(80m);

        // Con pagos, ni menos total del pagado ni otro proveedor.
        await CrearPagoAsync(c, f.Id, 100m);
        await ProblemaAsync(await c.PutAsJsonAsync($"/compras/facturas/{f.Id}", new { cabecera.ProveedorId, cabecera.NumeroFacturaProveedor, cabecera.Fecha, Lineas = Corregidas(corregida.Lineas, _ => 50m) }),
            HttpStatusCode.Conflict, "gasto.con_pagos");
        var pagos = (await c.GetFromJsonAsync<PagosDto>($"/compras/facturas/{f.Id}/pagos"))!;
        (pagos.Pagado, pagos.Pendiente, pagos.Vencimientos.Single().Pendiente, pagos.Pagos.Single().Importe).Should().Be((100m, 6.48m, 6.48m, 100m));

        // Con el periodo cerrado, las notas sí; los importes no.
        (await c.PutAsJsonAsync("/parametros/bloqueos", new[] { new { Tipo = "FacturaCompra", Fecha = dia } })).IsSuccessStatusCode.Should().BeTrue();
        await LeerAsync<GastoDto>(await c.PutAsJsonAsync($"/compras/facturas/{f.Id}", new
        {
            cabecera.ProveedorId, cabecera.NumeroFacturaProveedor, cabecera.Fecha, Lineas = Corregidas(corregida.Lineas), NotasInternas = "Conforme",
        }));
        (await ProblemaAsync(await c.PutAsJsonAsync($"/compras/facturas/{f.Id}", new { cabecera.ProveedorId, cabecera.NumeroFacturaProveedor, cabecera.Fecha, Lineas = Corregidas(corregida.Lineas, null, _ => 2m) }),
            HttpStatusCode.Conflict, "gasto.periodo_bloqueado")).Should().Contain(f.NumeroCompleto);
    }

    private static async Task CrearPagoAsync(HttpClient c, Guid factura, decimal importe) =>
        (await c.PostAsJsonAsync("/pagos", new { GastoId = factura, Importe = importe, Fecha = Ayudas.Hoy, Metodo = "Transferencia" })).IsSuccessStatusCode.Should().BeTrue();

    [Fact]
    public async Task Lo_facturado_antes_de_recibirse_solo_admite_cambios_de_precio_cuando_llega()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Suministros Ebro SL", NifFiscal = "B12345674" });
        var saco = await ArticuloAsync(c, "Saco", 1m);
        var pedido = await PedidoAsync(c, proveedor, [(saco, 100m, 1m)]);
        var f = await LeerAsync<GastoDto>(await c.PostAsJsonAsync("/compras/facturas", new { NumeroFacturaProveedor = "E-1", Lineas = Para((await LineasAsync(c, new { Pedidos = new[] { pedido.Id } })).Lineas) }));
        f.ProveedorId.Should().Be(proveedor, "es el de su pedido");
        var a = await AlbaranAsync(c, proveedor, DelPedido(pedido, 0, 100m));
        (await VerAlbaranAsync(c, a.Id)).Estado.Should().Be("Facturado");

        (await ProblemaAsync(await c.PutAsJsonAsync($"/compras/facturas/{f.Id}", new { ProveedorId = proveedor, NumeroFacturaProveedor = "E-1", f.Fecha, Lineas = Corregidas(f.Lineas, _ => 90m) }),
            HttpStatusCode.Conflict, "gasto.mercancia_recibida")).Should().Contain(a.NumeroCompleto);
        var corregida = await LeerAsync<GastoDto>(await c.PutAsJsonAsync($"/compras/facturas/{f.Id}", new { ProveedorId = proveedor, NumeroFacturaProveedor = "E-1", f.Fecha, Lineas = Corregidas(f.Lineas, null, _ => 1.5m) }));
        corregida.BaseImponible.Should().Be(150m);
        corregida.Lineas.Single().Origen!.PedidoId.Should().Be(pedido.Id);
        (await VerAlbaranAsync(c, a.Id)).Estado.Should().Be("Facturado");
    }

    [Fact]
    public async Task Al_subir_por_encima_del_limite_vuelve_a_pedir_aprobacion_y_sin_ella_libera_sus_documentos()
    {
        var (c, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ContabilizarAsync(c);
        (await c.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Gasto", UmbralImporte = 200m, Activa = true })).IsSuccessStatusCode.Should().BeTrue();
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Suministros Ebro SL", NifFiscal = "B12345674" });
        var saco = await ArticuloAsync(c, "Saco", 1m);
        var a = await AlbaranAsync(c, proveedor, new { ProductoId = saco, Cantidad = 100m, PrecioUnitario = 1m });
        object Con(object[] lineas) => new { ProveedorId = proveedor, NumeroFacturaProveedor = "E-1", Fecha = Ayudas.Hoy, Lineas = lineas };
        async Task<List<SolicitudDto>> SolicitudesAsync(string estado) => (await c.GetFromJsonAsync<List<SolicitudDto>>($"/aprobaciones/solicitudes?estado={estado}"))!;

        var f = await LeerAsync<GastoDto>(await c.PostAsJsonAsync("/compras/facturas", Con(Para((await LineasAsync(c, new { Albaranes = new[] { a.Id } })).Lineas))));
        f.Estado.Should().Be("Registrado");
        var subida = await LeerAsync<GastoDto>(await c.PutAsJsonAsync($"/compras/facturas/{f.Id}", Con(Corregidas(f.Lineas, null, _ => 3m))));
        (subida.Estado, subida.Total).Should().Be(("PendienteAprobacion", 363m));
        (await SaldoAsync(c, "400")).Should().Be(0m, "sin aprobar no se contabiliza");
        (await SolicitudesAsync("Pendiente")).Single().DocumentoId.Should().Be(f.Id);
        (await c.GetFromJsonAsync<ListaDto>("/compras/facturas?situacion=PendienteAprobacion"))!.Facturas.Single().Id.Should().Be(f.Id);

        // Al bajar de nuevo ya no la necesita: la solicitud queda anulada y se contabiliza.
        var bajada = await LeerAsync<GastoDto>(await c.PutAsJsonAsync($"/compras/facturas/{f.Id}", Con(Corregidas(subida.Lineas, null, _ => 1.5m))));
        (bajada.Estado, bajada.Total).Should().Be(("Registrado", 181.50m));
        (await SolicitudesAsync("Pendiente")).Should().BeEmpty();
        (await SolicitudesAsync("Anulada")).Should().ContainSingle();
        (await SaldoAsync(c, "400")).Should().Be(-181.50m);

        // Pendiente otra vez y anulada: no queda ninguna solicitud y el albarán se puede facturar.
        await LeerAsync<GastoDto>(await c.PutAsJsonAsync($"/compras/facturas/{f.Id}", Con(Corregidas(bajada.Lineas, null, _ => 4m))));
        await LeerAsync<GastoDto>(await c.PostAsJsonAsync($"/compras/facturas/{f.Id}/anular", new { Motivo = "Precio no acordado" }));
        (await SolicitudesAsync("Pendiente")).Should().BeEmpty();
        (await VerAlbaranAsync(c, a.Id)).Estado.Should().Be("PendienteFacturar");
        await ProblemaAsync(await c.PutAsJsonAsync($"/compras/facturas/{f.Id}", Con(Corregidas(bajada.Lineas))), HttpStatusCode.Conflict, "gasto.anulado");

        // Si quien la aprueba la rechaza, tampoco se queda con el albarán.
        var cara = await LeerAsync<GastoDto>(await c.PostAsJsonAsync("/compras/facturas", Con(Para((await LineasAsync(c, new { Albaranes = new[] { a.Id } })).Lineas, _ => 5m))));
        (await VerAlbaranAsync(c, a.Id)).Estado.Should().Be("Facturado");
        var jefe = await OtroPropietarioAsync(c, empresaId);
        var solicitud = (await SolicitudesAsync("Pendiente")).Single();
        (await jefe.PostAsJsonAsync($"/aprobaciones/solicitudes/{solicitud.Id}/rechazar", new { Motivo = "Precio no acordado" })).IsSuccessStatusCode.Should().BeTrue();
        (await VerAsync(c, cara.Id)).Factura.MotivoAnulacion.Should().Be("Rechazada en su aprobación.");
        (await VerAlbaranAsync(c, a.Id)).Estado.Should().Be("PendienteFacturar");
    }

    private async Task<HttpClient> OtroPropietarioAsync(HttpClient c, Guid empresaId)
    {
        var email = Ayudas.EmailUnico();
        var invitado = await LeerAsync<InvitadoDto>(await c.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Jefa", Rol = "propietario" }));
        var otro = _fabrica.CreateClient();
        (await otro.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.EnlaceContrasena, NuevaContrasena = "contrasena123" })).IsSuccessStatusCode.Should().BeTrue();
        foreach (var hacer in new Func<Task<HttpResponseMessage>>[] { () => otro.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }), () => otro.PostAsync($"/empresas/{empresaId}/seleccionar", null) })
        {
            otro.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", (await LeerAsync<TokenDto>(await hacer())).Token);
        }

        return otro;
    }

    [Fact]
    public async Task Los_conceptos_adicionales_de_un_albaran_van_con_lo_que_se_factura_de_el()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Suministros Ebro SL", NifFiscal = "B12345674" });
        var saco = await ArticuloAsync(c, "Saco", 1m);
        var a = await LeerAsync<AlbaranDto>(await c.PostAsJsonAsync("/compras/albaranes", new
        {
            ProveedorId = proveedor, Lineas = new[] { new { ProductoId = saco, Cantidad = 100m, PrecioUnitario = 1m } },
            Conceptos = new object[] { new { Concepto = "Seguro", Calculo = "Porcentaje", Valor = 10m, CodigoIva = "IVA21" }, new { Concepto = "Portes", Valor = 30m, CodigoIva = "IVA21" } },
        }));
        async Task<GastoDto> FacturarAsync(string numero, decimal cantidad, params (string, decimal)[] conceptos)
        {
            var propuesta = await LineasAsync(c, new { Lineas = new[] { new { LineaAlbaranId = a.Lineas[0].Id, Cantidad = cantidad } } });
            propuesta.Lineas.Skip(1).Select(l => (l.Descripcion, l.Importe)).Should().Equal(conceptos);
            return await LeerAsync<GastoDto>(await c.PostAsJsonAsync("/compras/facturas", new { NumeroFacturaProveedor = numero, Fecha = Ayudas.Hoy, Lineas = Para(propuesta.Lineas) }));
        }

        (await LineasAsync(c, new { Albaranes = new[] { a.Id } })).Lineas.Where(l => l.Fijo).Select(l => l.Descripcion).Should().Equal(["Portes"], "se factura una sola vez; el seguro, con cada mercancía");
        async Task<decimal> PendienteAsync() => (await c.GetFromJsonAsync<InicioDto>($"/compras/facturas/nueva?proveedorId={proveedor}"))!.Albaranes.Single().Importe;
        (await PendienteAsync()).Should().Be(140m, "la mercancía con sus conceptos");
        var primera = await FacturarAsync("1", 40m, ("Seguro", 4m), ("Portes", 30m));
        (await PendienteAsync()).Should().Be(66m, "los portes ya están facturados");
        primera.BaseImponible.Should().Be(74m);
        await FacturarAsync("2", 50m, ("Seguro", 5m));
        await ProblemaAsync(await c.PostAsJsonAsync("/compras/facturas", new { NumeroFacturaProveedor = "3", Lineas = Corregidas(primera.Lineas).Take(0).Append(new { ConceptoId = primera.Lineas[2].Origen!.ConceptoId, Cantidad = 1m, PrecioUnitario = 30m }) }),
            HttpStatusCode.Conflict, "pedido.concepto_facturado");

        // Si se corrige la primera, se le puede añadir lo que falta del albarán; al calcularla antes sale lo mismo.
        var falta = (await LineasAsync(c, new { Albaranes = new[] { a.Id } })).Lineas;
        falta.Select(l => (l.Descripcion, l.Cantidad, l.Importe)).Should().Equal(("Saco", 10m, 10m), ("Seguro", 1m, 1m));
        var pedida = new { ProveedorId = proveedor, NumeroFacturaProveedor = "1", Fecha = Ayudas.Hoy, Lineas = Corregidas(primera.Lineas).Concat(Para(falta)).ToArray() };
        (await LeerAsync<CalculadaDto>(await c.PostAsJsonAsync("/compras/facturas/calcular", new { FacturaId = primera.Id, Factura = pedida }))).Factura.Should().BeEquivalentTo(new { BaseImponible = 85m, Total = 102.85m });
        var corregida = await LeerAsync<GastoDto>(await c.PutAsJsonAsync($"/compras/facturas/{primera.Id}", pedida));
        (corregida.BaseImponible, corregida.Lineas.Count).Should().Be((85m, 5));
        (await VerAlbaranAsync(c, a.Id)).Estado.Should().Be("Facturado");
    }

    [Fact]
    public async Task Guarda_los_documentos_originales_y_se_busca_por_su_situacion()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Suministros Ebro SL", NifFiscal = "B12345674" });
        async Task<GastoDto> FacturaAsync(string numero, decimal importe, DateOnly vence) => await LeerAsync<GastoDto>(await c.PostAsJsonAsync("/compras/facturas", new
        {
            ProveedorId = proveedor, NumeroFacturaProveedor = numero, Fecha = Ayudas.Hoy.AddDays(-10), Vencimientos = new[] { new { Fecha = vence, Importe = importe } },
            Lineas = new[] { new { Descripcion = $"Servicio {numero}", Cantidad = 1m, PrecioUnitario = importe, CodigoIva = "IVA0" } },
        }));
        var (vencida, futura, pagada) = (await FacturaAsync("V-1", 100m, Ayudas.Hoy.AddDays(-1)), await FacturaAsync("V-2", 200m, Ayudas.Hoy.AddDays(20)), await FacturaAsync("V-3", 300m, Ayudas.Hoy));
        await CrearPagoAsync(c, pagada.Id, 300m);
        async Task<List<EnListaDto>> ListaAsync(string filtro) => (await c.GetFromJsonAsync<ListaDto>($"/compras/facturas?{filtro}"))!.Facturas;
        (await ListaAsync("situacion=Vencida")).Select(x => (x.Id, x.Situacion, x.Pendiente, x.Vencimiento)).Should().Equal((vencida.Id, "Vencida", 100m, Ayudas.Hoy.AddDays(-1)));
        (await ListaAsync("situacion=PorPagar")).Select(x => x.Id).Should().BeEquivalentTo([vencida.Id, futura.Id]);
        (await ListaAsync("situacion=Pagada")).Single().Pagado.Should().Be(300m);
        (await ListaAsync("texto=servicio v-2")).Single().Id.Should().Be(futura.Id);
        (await ListaAsync($"texto={Uri.EscapeDataString(vencida.NumeroCompleto!)}")).Single().Id.Should().Be(vencida.Id);

        var pdf = Encoding.ASCII.GetBytes("%PDF-1.4\n%%EOF");
        var ruta = $"/compras/facturas/{vencida.Id}/adjuntos";
        var adjunto = (await LeerAsync<List<AdjuntoDto>>(await c.PostAsJsonAsync(ruta, new { Nombre = "factura V-1.pdf", Contenido = Convert.ToBase64String(pdf) }))).Single();
        (adjunto.Nombre, adjunto.Tipo, adjunto.Tamano, adjunto.Usuario).Should().Be(("factura V-1.pdf", "application/pdf", pdf.Length, "Ana"));
        (await LeerAsync<List<AdjuntoDto>>(await c.PostAsJsonAsync(ruta, new { Nombre = "facturae.xml", Contenido = Convert.ToBase64String(Encoding.UTF8.GetBytes("<?xml version=\"1.0\"?><Facturae/>")) })))
            .Select(x => x.Tipo).Should().Equal("application/pdf", "application/xml");
        await ProblemaAsync(await c.PostAsJsonAsync(ruta, new { Nombre = "virus.exe", Contenido = Convert.ToBase64String(Encoding.ASCII.GetBytes("MZ..........")) }), HttpStatusCode.BadRequest, "gasto.adjunto_formato");
        var leido = await c.GetAsync($"{ruta}/{adjunto.Id}");
        (leido.Content.Headers.ContentType!.MediaType, (await leido.Content.ReadAsByteArrayAsync()).Length).Should().Be(("application/pdf", pdf.Length));
        (await VerAsync(c, vencida.Id)).Adjuntos.Should().HaveCount(2);
        (await ListaAsync("sinAdjunto=true")).Select(x => x.Id).Should().BeEquivalentTo([futura.Id, pagada.Id]);
        (await LeerAsync<List<AdjuntoDto>>(await c.DeleteAsync($"{ruta}/{adjunto.Id}"))).Should().ContainSingle();
        await ProblemaAsync(await c.GetAsync($"{ruta}/{adjunto.Id}"), HttpStatusCode.NotFound, "gasto.adjunto_no_encontrado");

        // Con otra empresa seleccionada no se ve ni se toca nada.
        var (ajeno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await ProblemaAsync(await ajeno.GetAsync($"/compras/facturas/{vencida.Id}"), HttpStatusCode.NotFound, "gasto.no_encontrado");
        await ProblemaAsync(await ajeno.PostAsJsonAsync(ruta, new { Nombre = "x.pdf", Contenido = Convert.ToBase64String(pdf) }), HttpStatusCode.NotFound, "gasto.no_encontrado");
        await ProblemaAsync(await ajeno.PutAsJsonAsync($"/compras/facturas/{vencida.Id}", new { Lineas = new[] { new { Descripcion = "x", Cantidad = 1m, PrecioUnitario = 1m } } }), HttpStatusCode.NotFound, "gasto.no_encontrado");
    }
}
