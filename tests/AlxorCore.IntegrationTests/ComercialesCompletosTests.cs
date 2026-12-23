using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración del <b>comercial completo</b>: ficha con código, NIF (sujeto), tipo, responsable y acreedor
/// comisionista; comisiones particulares por cliente y familia congeladas en las líneas de la factura; bajas, traspaso
/// de clientes y eliminación con comprobación de uso.
/// </summary>
public sealed class ComercialesCompletosTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ComercialesCompletosTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record ComisionResp(Guid Id, Guid? ClienteId, string? Cliente, Guid? FamiliaId, string? Familia, decimal Porcentaje);

    private sealed record ComercialResp(
        Guid Id, string? Codigo, string Nombre, string? NifFiscal, Guid? SujetoId, string Tipo, string? Email,
        string? Calle, string? CodigoPostal, string? Poblacion, string? Provincia, string Pais,
        decimal ComisionPorcentaje, Guid? ResponsableId, string? Responsable, Guid? ProveedorId, string? Proveedor,
        string? Observaciones, bool Activo, DateTimeOffset? FechaBaja, int NumClientes, List<ComisionResp> Comisiones);

    private sealed record RolResp(string Rol, Guid Id, string? Codigo, string Nombre, bool Activo);

    private sealed record Problema(string? Title, string? Detail, string? Codigo);

    private sealed record LineaResp(string Descripcion, decimal Base, Guid? ProductoId, decimal? PorcentajeComision, decimal ImporteComision);

    private sealed record FacturaResp(Guid Id, Guid? ComercialId, string? ComercialNombre, decimal ImporteComision, bool ComisionPorLinea, List<LineaResp> Lineas);

    private sealed record LineaInforme(Guid? ComercialId, string Comercial, string? Codigo, string? Tipo, int NumFacturas, decimal BaseFacturada, decimal Comision, decimal PorcentajeMedio);

    private sealed record InformeResp(decimal ComisionTotal, List<LineaInforme> Comerciales);

    private sealed record ClienteDeComercialResp(Guid Id, string? Codigo, string Nombre);

    private sealed record PedidoResp(Guid Id, Guid? ComercialId);

    private sealed record ClienteResp(Guid Id, Guid? ComercialId);

    private static async Task<ComercialResp> CrearAsync(HttpClient c, object datos)
    {
        var r = await c.PostAsJsonAsync("/comerciales", datos);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ComercialResp>())!;
    }

    private static async Task<ComercialResp> FichaAsync(HttpClient c, Guid id) => (await c.GetFromJsonAsync<ComercialResp>($"/comerciales/{id}"))!;

    private static async Task<string?> CodigoErrorAsync(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<Problema>())?.Codigo;

    private static async Task<Guid> IdAsync(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    private static object Linea(decimal precio, Guid? productoId = null, decimal cantidad = 1m, string descripcion = "Género") =>
        new { Cantidad = cantidad, Descripcion = descripcion, PrecioUnitario = precio, CodigoIva = "IVA21", ProductoId = productoId };

    private static async Task<FacturaResp> EmitirAsync(HttpClient c, Guid clienteId, params object[] lineas)
    {
        var r = await c.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = lineas });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<FacturaResp>())!;
    }

    [Fact]
    public async Task Alta_completa_con_NIF_crea_el_sujeto_numera_el_codigo_y_editar_conserva_lo_que_no_se_envia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var nif = Ayudas.GenerarNif();

        var ana = await CrearAsync(c, new
        {
            Nombre = "Ana Torres", NifFiscal = nif, Tipo = "Agente", Email = "ana@agentes.es", ComisionPorcentaje = 4.5m,
            Calle = "C/ Mayor 3", CodigoPostal = "46001", Poblacion = "Valencia", Observaciones = "Zona Levante",
        });
        var luis = await CrearAsync(c, new { Nombre = "Luis Pardo" });

        ana.Codigo.Should().NotBeNullOrEmpty();
        long.Parse(luis.Codigo!, System.Globalization.CultureInfo.InvariantCulture).Should().Be(long.Parse(ana.Codigo!, System.Globalization.CultureInfo.InvariantCulture) + 1);
        ana.NifFiscal.Should().Be(nif);
        ana.SujetoId.Should().NotBeNull();
        ana.Tipo.Should().Be("Agente");
        ana.Provincia.Should().StartWith("Valencia", "el código postal completa la provincia");
        luis.Tipo.Should().Be("Vendedor");

        var roles = await c.GetFromJsonAsync<List<RolResp>>($"/sujetos/{ana.SujetoId}/roles");
        roles!.Should().ContainSingle(r => r.Rol == "comercial" && r.Id == ana.Id);

        var repetido = await c.PostAsJsonAsync("/comerciales", new { Nombre = "Otro", Codigo = ana.Codigo });
        repetido.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoErrorAsync(repetido)).Should().Be("comercial.codigo_repetido");

        (await c.PutAsJsonAsync($"/comerciales/{ana.Id}", new { ComisionPorcentaje = 6m })).StatusCode.Should().Be(HttpStatusCode.OK);
        var editada = await FichaAsync(c, ana.Id);
        editada.ComisionPorcentaje.Should().Be(6m);
        editada.Email.Should().Be("ana@agentes.es");
        editada.Tipo.Should().Be("Agente");
        editada.Calle.Should().Be("C/ Mayor 3");
        editada.Observaciones.Should().Be("Zona Levante");
        editada.Codigo.Should().Be(ana.Codigo);
        editada.SujetoId.Should().Be(ana.SujetoId);
    }

    [Fact]
    public async Task Responsable_sin_ciclos_y_el_acreedor_comisionista_debe_ser_acreedor_de_un_agente()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var jefe = await CrearAsync(c, new { Nombre = "Jefa de ventas" });
        var vendedor = await CrearAsync(c, new { Nombre = "Vendedor", ResponsableId = jefe.Id });

        (await FichaAsync(c, vendedor.Id)).Responsable.Should().Be("Jefa de ventas");

        var ciclo = await c.PutAsJsonAsync($"/comerciales/{jefe.Id}", new { ResponsableId = vendedor.Id });
        ciclo.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoErrorAsync(ciclo)).Should().Be("comercial.responsable_ciclo");

        var proveedor = await IdAsync(await c.PostAsJsonAsync("/proveedores", new { Nombre = "Mayorista SL" }));
        var acreedor = await IdAsync(await c.PostAsJsonAsync("/proveedores", new { Nombre = "Agentes Torres SL", EsAcreedor = true }));

        var noAcreedor = await c.PostAsJsonAsync("/comerciales", new { Nombre = "Agente A", Tipo = "Agente", ProveedorId = proveedor });
        (await CodigoErrorAsync(noAcreedor)).Should().Be("comercial.no_es_acreedor");

        var vendedorConAcreedor = await c.PostAsJsonAsync("/comerciales", new { Nombre = "Agente B", Tipo = "Vendedor", ProveedorId = acreedor });
        (await CodigoErrorAsync(vendedorConAcreedor)).Should().Be("comercial.acreedor_sin_agente");

        var agente = await CrearAsync(c, new { Nombre = "Agente C", Tipo = "Agente", ProveedorId = acreedor });
        agente.ProveedorId.Should().Be(acreedor);
        agente.Proveedor.Should().Be("Agentes Torres SL");

        // El acreedor queda en uso por el comercial: no se puede eliminar.
        (await c.DeleteAsync(new Uri($"/proveedores/{acreedor}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task Las_comisiones_particulares_se_congelan_en_cada_linea_y_el_informe_las_usa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var raiz = await IdAsync(await c.PostAsJsonAsync("/familias", new { Nombre = "Fruta" }));
        var sub = await IdAsync(await c.PostAsJsonAsync("/familias", new { Nombre = "Cítricos", PadreId = raiz }));
        var naranja = await IdAsync(await c.PostAsJsonAsync("/productos", new { Nombre = "Naranja", PrecioUnitario = 1m, FamiliaId = sub, CodigoIva = "IVA21" }));
        var caja = await IdAsync(await c.PostAsJsonAsync("/productos", new { Nombre = "Caja", PrecioUnitario = 1m, CodigoIva = "IVA21" }));
        var limon = await IdAsync(await c.PostAsJsonAsync("/productos", new { Nombre = "Limón", PrecioUnitario = 1m, FamiliaId = sub, CodigoIva = "IVA21" }));

        var comercial = await CrearAsync(c, new { Nombre = "Marta Gil", ComisionPorcentaje = 5m });
        var c1 = await IdAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Uno", NifFiscal = Ayudas.GenerarNif(), ComercialId = comercial.Id }));
        var c2 = await IdAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Dos", NifFiscal = Ayudas.GenerarNif(), ComercialId = comercial.Id }));

        var regla = await c.PutAsJsonAsync($"/comerciales/{comercial.Id}", new
        {
            Comisiones = new object[]
            {
                new { FamiliaId = raiz, Porcentaje = 8m },
                new { ClienteId = c2, Porcentaje = 3m },
                new { ClienteId = c2, FamiliaId = raiz, Porcentaje = 10m },
            },
        });
        regla.StatusCode.Should().Be(HttpStatusCode.OK, await regla.Content.ReadAsStringAsync());
        var ficha = await FichaAsync(c, comercial.Id);
        ficha.Comisiones.Should().HaveCount(3);
        ficha.Comisiones.Should().Contain(x => x.ClienteId == c2 && x.Cliente == "Cliente Dos" && x.FamiliaId == raiz && x.Familia != null);

        // Cliente Uno: la naranja (subfamilia de Fruta) va al 8 %; la caja y la línea libre, a la general (5 %).
        var f1 = await EmitirAsync(c, c1, Linea(100m, naranja, descripcion: "Naranja"), Linea(200m, caja, descripcion: "Caja"), Linea(50m, descripcion: "Portes"));
        f1.ComercialId.Should().Be(comercial.Id);
        f1.ComisionPorLinea.Should().BeTrue();
        f1.Lineas.Select(l => l.PorcentajeComision).Should().Equal(8m, 5m, 5m);
        f1.ImporteComision.Should().Be(8m + 10m + 2.5m);

        // Cliente Dos: cliente y familia (10 %) gana a la de familia; la caja, la del cliente (3 %).
        var f2 = await EmitirAsync(c, c2, Linea(100m, naranja, descripcion: "Naranja"), Linea(100m, caja, descripcion: "Caja"));
        f2.Lineas.Select(l => l.PorcentajeComision).Should().Equal(10m, 3m);
        f2.ImporteComision.Should().Be(13m);

        // Cambiar las reglas no toca lo ya facturado.
        (await c.PutAsJsonAsync($"/comerciales/{comercial.Id}", new { ComisionPorcentaje = 1m, Comisiones = Array.Empty<object>() })).StatusCode.Should().Be(HttpStatusCode.OK);
        var f1Despues = (await c.GetFromJsonAsync<FacturaResp>($"/facturas/{f1.Id}"))!;
        f1Despues.Lineas.ToDictionary(l => l.Descripcion, l => l.PorcentajeComision).Should().BeEquivalentTo(
            new Dictionary<string, decimal?> { ["Naranja"] = 8m, ["Caja"] = 5m, ["Portes"] = 5m });
        f1Despues.ImporteComision.Should().Be(20.5m);

        // La rectificativa (sustituye a la original) conserva el % con el que se vendió cada artículo aunque la regla ya no
        // exista; un artículo que no estaba en la original toma la regla de hoy (la general, ahora 1 %).
        var rect = await c.PostAsJsonAsync($"/facturas/{f1.Id}/rectificar", new
        {
            Motivo = "Cambio de cantidades",
            Lineas = new[] { Linea(100m, naranja, cantidad: 2m, descripcion: "Naranja"), Linea(200m, caja, descripcion: "Caja"), Linea(100m, limon, descripcion: "Limón") },
        });
        rect.StatusCode.Should().Be(HttpStatusCode.Created, await rect.Content.ReadAsStringAsync());
        var r = (await rect.Content.ReadFromJsonAsync<FacturaResp>())!;
        r.ComercialId.Should().Be(comercial.Id);
        r.Lineas.ToDictionary(l => l.Descripcion, l => l.PorcentajeComision).Should().BeEquivalentTo(
            new Dictionary<string, decimal?> { ["Naranja"] = 8m, ["Caja"] = 5m, ["Limón"] = 1m });
        r.ImporteComision.Should().Be(16m + 10m + 1m);

        // El informe cuenta la rectificativa en lugar de la original, con los importes congelados.
        var informe = (await c.GetFromJsonAsync<InformeResp>("/informes/comisiones"))!;
        var marta = informe.Comerciales.Single(x => x.ComercialId == comercial.Id);
        marta.NumFacturas.Should().Be(2);
        marta.BaseFacturada.Should().Be(200m + 500m);
        marta.Comision.Should().Be(13m + 27m);
        marta.Codigo.Should().Be(comercial.Codigo);
        marta.Tipo.Should().Be("Vendedor");
        marta.PorcentajeMedio.Should().Be(5.71m);
    }

    [Fact]
    public async Task La_comision_del_articulo_o_de_su_familia_sustituye_a_la_general()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var oferta = await IdAsync(await c.PostAsJsonAsync("/familias", new { Nombre = "Ofertas", ComisionVenta = 1m }));
        var sub = await IdAsync(await c.PostAsJsonAsync("/familias", new { Nombre = "Verano", PadreId = oferta }));
        async Task<Guid> ArticuloAsync(string nombre, Guid? familia, decimal? comision) =>
            await IdAsync(await c.PostAsJsonAsync("/productos", new { Nombre = nombre, PrecioUnitario = 1m, FamiliaId = familia, CodigoIva = "IVA21", ComisionVenta = comision }));
        var deFamilia = await ArticuloAsync("Sandía", sub, null);
        var suya = await ArticuloAsync("Melón", sub, 12.5m);
        var ninguna = await ArticuloAsync("Caja", null, null);

        var comercial = await CrearAsync(c, new { Nombre = "Marta Gil", ComisionPorcentaje = 5m });
        var uno = await IdAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Uno", NifFiscal = Ayudas.GenerarNif(), ComercialId = comercial.Id }));
        var dos = await IdAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Dos", NifFiscal = Ayudas.GenerarNif(), ComercialId = comercial.Id }));
        (await c.PutAsJsonAsync($"/comerciales/{comercial.Id}", new { Comisiones = new[] { new { ClienteId = dos, Porcentaje = 3m } } })).StatusCode.Should().Be(HttpStatusCode.OK);

        object[] Lineas() => [Linea(100m, deFamilia, descripcion: "Sandía"), Linea(100m, suya, descripcion: "Melón"), Linea(100m, ninguna, descripcion: "Caja")];
        (await EmitirAsync(c, uno, Lineas())).Lineas.Select(l => l.PorcentajeComision).Should().Equal(1m, 12.5m, 5m);
        // Lo pactado con el comercial para un cliente va por delante.
        (await EmitirAsync(c, dos, Lineas())).Lineas.Select(l => l.PorcentajeComision).Should().Equal(3m, 3m, 3m);

        // La de la familia se mira al vender: cambiarla vale desde la siguiente factura, y sin ella vuelve la general.
        (await c.PutAsJsonAsync($"/familias/{oferta}", new { ComisionVenta = (decimal?)null })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await EmitirAsync(c, uno, Lineas())).Lineas.Select(l => l.PorcentajeComision).Should().Equal(5m, 12.5m, 5m);

        // Una variante lleva la de su plantilla, y cambia con ella.
        var variante = await IdAsync(await c.PostAsJsonAsync($"/productos/{suya}/variantes", new { Atributos = new[] { new { Nombre = "Calibre", Valor = "1" } } }));
        async Task<decimal?> ComisionAsync(Guid id) => (await c.GetFromJsonAsync<System.Text.Json.JsonElement>($"/productos/{id}")).GetProperty("comisionVenta") is { ValueKind: not System.Text.Json.JsonValueKind.Null } v ? v.GetDecimal() : null;
        (await ComisionAsync(variante)).Should().Be(12.5m);
        (await c.PutAsJsonAsync($"/productos/{suya}", new { ComisionVenta = 2m })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await ComisionAsync(variante)).Should().Be(2m);
        (await CodigoErrorAsync(await c.PutAsJsonAsync($"/productos/{suya}", new { ComisionVenta = 101m }))).Should().Be("producto.comision_no_valida");
    }

    [Fact]
    public async Task Las_reglas_validan_que_existan_el_cliente_y_la_familia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var comercial = await CrearAsync(c, new { Nombre = "Reglas" });

        var sinCliente = await c.PutAsJsonAsync($"/comerciales/{comercial.Id}", new { Comisiones = new[] { new { ClienteId = Guid.NewGuid(), Porcentaje = 2m } } });
        (await CodigoErrorAsync(sinCliente)).Should().Be("comercial.comision_cliente");

        var sinFamilia = await c.PutAsJsonAsync($"/comerciales/{comercial.Id}", new { Comisiones = new[] { new { FamiliaId = Guid.NewGuid(), Porcentaje = 2m } } });
        (await CodigoErrorAsync(sinFamilia)).Should().Be("comercial.comision_familia");

        var sinAmbito = await c.PutAsJsonAsync($"/comerciales/{comercial.Id}", new { Comisiones = new[] { new { Porcentaje = 2m } } });
        (await CodigoErrorAsync(sinAmbito)).Should().Be("comercial.comision_sin_ambito");
    }

    [Fact]
    public async Task Un_comercial_de_baja_no_entra_en_documentos_nuevos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var comercial = await CrearAsync(c, new { Nombre = "Se jubila", ComisionPorcentaje = 5m });
        var cliente = await IdAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente fiel", NifFiscal = Ayudas.GenerarNif(), ComercialId = comercial.Id }));

        (await c.PostAsync(new Uri($"/comerciales/{comercial.Id}/baja", UriKind.Relative), null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var ficha = await FichaAsync(c, comercial.Id);
        ficha.Activo.Should().BeFalse();
        ficha.FechaBaja.Should().NotBeNull();
        (await c.GetFromJsonAsync<List<ComercialResp>>("/comerciales?soloActivos=true"))!.Should().NotContain(x => x.Id == comercial.Id);

        // El comercial habitual del cliente se omite; elegirlo a mano se rechaza.
        var f = await EmitirAsync(c, cliente, Linea(100m));
        f.ComercialId.Should().BeNull();
        f.ImporteComision.Should().Be(0m);
        var explicita = await c.PostAsJsonAsync("/facturas", new { ClienteId = cliente, ComercialId = comercial.Id, Lineas = new[] { Linea(100m) } });
        (await CodigoErrorAsync(explicita)).Should().Be("factura.comercial_de_baja");

        var lineasPedido = new[] { new { Descripcion = "Servicio", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } };
        var pedido = await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = lineasPedido });
        pedido.StatusCode.Should().Be(HttpStatusCode.Created, await pedido.Content.ReadAsStringAsync());
        (await pedido.Content.ReadFromJsonAsync<PedidoResp>())!.ComercialId.Should().BeNull();
        var pedidoExplicito = await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, ComercialId = comercial.Id, Lineas = lineasPedido });
        (await CodigoErrorAsync(pedidoExplicito)).Should().Be("pedido_venta.comercial_de_baja");

        // Reactivado vuelve a ofrecerse.
        (await c.PostAsync(new Uri($"/comerciales/{comercial.Id}/reactivar", UriKind.Relative), null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.GetFromJsonAsync<List<ComercialResp>>("/comerciales?soloActivos=true"))!.Should().Contain(x => x.Id == comercial.Id);
        (await EmitirAsync(c, cliente, Linea(100m))).ComercialId.Should().Be(comercial.Id);
    }

    [Fact]
    public async Task Eliminar_un_comercial_en_uso_se_rechaza_y_traspasar_sus_clientes_lo_libera()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var sale = await CrearAsync(c, new { Nombre = "Sale" });
        var entra = await CrearAsync(c, new { Nombre = "Entra" });
        var deBaja = await CrearAsync(c, new { Nombre = "De baja" });
        await c.PostAsync(new Uri($"/comerciales/{deBaja.Id}/baja", UriKind.Relative), null);
        var a = await IdAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente A", NifFiscal = Ayudas.GenerarNif(), ComercialId = sale.Id }));
        var b = await IdAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente B", NifFiscal = Ayudas.GenerarNif(), ComercialId = sale.Id }));

        (await c.GetFromJsonAsync<List<ComercialResp>>("/comerciales"))!.Single(x => x.Id == sale.Id).NumClientes.Should().Be(2);
        (await c.GetFromJsonAsync<List<ClienteDeComercialResp>>($"/comerciales/{sale.Id}/clientes"))!.Select(x => x.Id).Should().BeEquivalentTo([a, b]);

        var enUso = await c.DeleteAsync(new Uri($"/comerciales/{sale.Id}", UriKind.Relative));
        enUso.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await CodigoErrorAsync(enUso)).Should().Be("comercial.en_uso");

        (await CodigoErrorAsync(await c.PostAsJsonAsync($"/comerciales/{sale.Id}/traspasar-clientes", new { DestinoId = sale.Id }))).Should().Be("comercial.traspaso_mismo");
        (await CodigoErrorAsync(await c.PostAsJsonAsync($"/comerciales/{sale.Id}/traspasar-clientes", new { DestinoId = deBaja.Id }))).Should().Be("comercial.traspaso_de_baja");

        var traspaso = await c.PostAsJsonAsync($"/comerciales/{sale.Id}/traspasar-clientes", new { DestinoId = entra.Id });
        traspaso.StatusCode.Should().Be(HttpStatusCode.OK, await traspaso.Content.ReadAsStringAsync());
        (await c.GetFromJsonAsync<ClienteResp>($"/clientes/{a}"))!.ComercialId.Should().Be(entra.Id);
        (await c.GetFromJsonAsync<ClienteResp>($"/clientes/{b}"))!.ComercialId.Should().Be(entra.Id);
        (await c.GetFromJsonAsync<List<ClienteDeComercialResp>>($"/comerciales/{sale.Id}/clientes"))!.Should().BeEmpty();

        (await c.DeleteAsync(new Uri($"/comerciales/{sale.Id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.GetAsync(new Uri($"/comerciales/{sale.Id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Traspasar_solo_algunos_clientes_y_eliminar_un_cliente_quita_sus_comisiones_particulares()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var origen = await CrearAsync(c, new { Nombre = "Origen" });
        var a = await IdAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente A", NifFiscal = Ayudas.GenerarNif(), ComercialId = origen.Id }));
        var b = await IdAsync(await c.PostAsJsonAsync("/clientes", new { Nombre = "Cliente B", NifFiscal = Ayudas.GenerarNif(), ComercialId = origen.Id }));

        // Sin destino: el cliente indicado se queda sin comercial y el otro sigue con el suyo.
        (await c.PostAsJsonAsync($"/comerciales/{origen.Id}/traspasar-clientes", new { DestinoId = (Guid?)null, ClienteIds = new[] { a } })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.GetFromJsonAsync<ClienteResp>($"/clientes/{a}"))!.ComercialId.Should().BeNull();
        (await c.GetFromJsonAsync<ClienteResp>($"/clientes/{b}"))!.ComercialId.Should().Be(origen.Id);

        (await c.PutAsJsonAsync($"/comerciales/{origen.Id}", new { Comisiones = new[] { new { ClienteId = a, Porcentaje = 2m }, new { ClienteId = b, Porcentaje = 4m } } }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

        // La regla particular no impide eliminar al cliente: se va con él.
        (await c.DeleteAsync(new Uri($"/clientes/{a}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.OK);
        (await FichaAsync(c, origen.Id)).Comisiones.Should().ContainSingle().Which.ClienteId.Should().Be(b);
    }
}
