using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>AL4: traspasos entre almacenes con documento, que se envían y se reciben cuando llegan, con lo que se pierde o vuelve.</summary>
public sealed class TraspasosTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public TraspasosTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ErrorResp(string Codigo, string Title);
    private sealed record MotivoResp(Guid Id, string Codigo, bool ParaSalidas, bool ParaTraspasos);
    private sealed record LineaResp(Guid Id, string Articulo, decimal Cantidad, string? Ubicacion, string? UbicacionDestino, string? Lote, DateOnly? Caducidad, decimal? CosteUnitario, decimal Importe,
        decimal Recibida, decimal Perdida, decimal Devuelta, decimal EnCamino, decimal? Peso);
    private sealed record RecepcionResp(int Orden, DateOnly Fecha, string? Persona, string? MotivoBaja, string? Usuario, List<LineaRecepcionResp> Lineas);
    private sealed record LineaRecepcionResp(Guid LineaId, decimal Recibida, string? Ubicacion, decimal Perdida, decimal Devuelta);
    private sealed record DocumentoResp(Guid Id, string Tipo, string Estado, string? Numero, string Almacen, string? AlmacenDestino, bool RecepcionAparte, string? Transportista, string? Matricula, int? Bultos,
        decimal? Peso, decimal Importe, List<LineaResp> Lineas, List<RecepcionResp> Recepciones);
    private sealed record ResumenResp(Guid Id, string Tipo, string Estado, string Almacen, string? AlmacenDestino, bool ConDiferencias, DateOnly? Llego);
    private sealed record ListaResp(List<ResumenResp> Documentos);
    private sealed record ExistenciaResp(Guid AlmacenId, string AlmacenNombre, Guid? UbicacionId, decimal Cantidad, string? Lote);
    private sealed record AlmacenResp(Guid Id, string Codigo, string Nombre, string Tipo);
    private sealed record MovimientoResp(string Tipo, string Almacen, decimal Cantidad, string? Motivo, string? Referencia);
    private sealed record MovimientosResp(List<MovimientoResp> Movimientos);
    private sealed record CosteResp(decimal CosteUnitario);
    private sealed record FilaResp(Guid ProductoId, Guid? AlmacenId, decimal Fisico, decimal EnTraspaso, decimal TraspasoEnBorrador, decimal PorPedir, decimal Previsto);

    private sealed record Escena(HttpClient C, Guid General, Guid Tienda, Dictionary<string, Guid> Motivos);

    private async Task<Escena> PrepararAsync()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/empresas/actual/metodo-valoracion", new { MetodoValoracion = "Pmp" })).IsSuccessStatusCode.Should().BeTrue();
        var general = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "GEN", Nombre = "General", Direccion = new { Calle = "Camino Hondo 3", CodigoPostal = "04001", Poblacion = "Almería" }, Responsable = "Eva Ruiz" });
        var tienda = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "TIE", Nombre = "Tienda" });
        return new Escena(c, general, tienda, (await c.GetFromJsonAsync<List<MotivoResp>>("/inventario/motivos"))!.ToDictionary(m => m.Codigo, m => m.Id));
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object cuerpo) => (await LeerAsync<IdResp>(c.PostAsJsonAsync(ruta, cuerpo))).Id;

    private static async Task<T> LeerAsync<T>(Task<HttpResponseMessage> peticion)
    {
        var r = await peticion;
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<ErrorResp> ErrorAsync(Task<HttpResponseMessage> peticion, HttpStatusCode estado = HttpStatusCode.BadRequest)
    {
        var r = await peticion;
        r.StatusCode.Should().Be(estado, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ErrorResp>())!;
    }

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre, string seguimiento = "Ninguno", decimal? peso = null) => CrearAsync(c, "/productos", new
    {
        Referencia = nombre.ToUpperInvariant(), Nombre = nombre, PrecioUnitario = 5m, PrecioCompra = 2m, CodigoIva = "IVA10", Tipo = "Bien", ControlarStock = true, Seguimiento = seguimiento, PesoBruto = peso, PesoNeto = peso,
    });

    private static async Task EntrarAsync(HttpClient c, Guid producto, Guid almacen, decimal cantidad, decimal? coste = null, string? lote = null, DateOnly? caducidad = null, Guid? ubicacion = null) =>
        (await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = producto, AlmacenId = almacen, Cantidad = cantidad, CosteUnitario = coste, Lote = lote, Caducidad = caducidad, UbicacionId = ubicacion }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

    private static Task<HttpResponseMessage> GuardarAsync(HttpClient c, object documento) => c.PostAsJsonAsync("/inventario/documentos", documento);

    private static Task<HttpResponseMessage> RecibirAsync(HttpClient c, Guid id, object recepcion) => c.PostAsJsonAsync($"/inventario/documentos/{id}/recibir", recepcion);

    private static async Task<List<(string Almacen, string? Lote, decimal Cantidad)>> StockAsync(HttpClient c, Guid producto) =>
        (await c.GetFromJsonAsync<List<ExistenciaResp>>($"/inventario/stock/producto/{producto}"))!.Where(e => e.Cantidad != 0m)
            .Select(e => (e.AlmacenNombre, e.Lote, e.Cantidad)).OrderBy(e => e.AlmacenNombre, StringComparer.Ordinal).ThenBy(e => e.Lote, StringComparer.Ordinal).ToList();

    [Fact]
    public async Task Un_traspaso_se_envia_viaja_por_el_almacen_de_transito_y_se_recibe_en_varias_veces()
    {
        var (c, general, tienda, motivos) = await PrepararAsync();
        var (tomate, caja) = (await ArticuloAsync(c, "Tomate", "Lote", 1m), await ArticuloAsync(c, "Caja", peso: 0.5m));
        var estante = await CrearAsync(c, "/inventario/ubicaciones", new { AlmacenId = tienda, Codigo = "E-1" });
        await EntrarAsync(c, tomate, general, 30m, 1.5m, "A", Ayudas.Hoy.AddDays(10));
        await EntrarAsync(c, tomate, general, 50m, 1.5m, "B", Ayudas.Hoy.AddDays(20));
        await EntrarAsync(c, caja, general, 100m, 2m);
        var transportista = await CrearAsync(c, "/transportistas", new { Codigo = "FRI", Nombre = "Fríos del Sur" });

        // Al enviarlo sale del general, primero lo que antes caduca, y se queda en tránsito: sigue siendo de la empresa y vale lo mismo.
        var enviado = await LeerAsync<DocumentoResp>(GuardarAsync(c, new
        {
            Tipo = "Traspaso", AlmacenId = general, AlmacenDestinoId = tienda, RecepcionAparte = true, MotivoId = motivos["REPONER"], TransportistaId = transportista, Matricula = "1234bbb", Bultos = 4,
            Lineas = new object[] { new { ProductoId = tomate, Cantidad = 40m }, new { ProductoId = caja, Cantidad = 20m } }, Registrar = true,
        }));
        (enviado.Estado, enviado.Numero, enviado.Almacen, enviado.AlmacenDestino, enviado.Transportista, enviado.Matricula, enviado.Bultos, enviado.Peso, enviado.Importe)
            .Should().Be(("Enviado", $"TRA{Ayudas.Hoy.Year}/000001", "General", "Tienda", "Fríos del Sur", "1234BBB", 4, 50m, 0m));
        enviado.Lineas.Select(l => (l.Articulo, l.Lote, l.Cantidad, l.EnCamino, l.Peso)).Should().Equal(("Tomate", "A", 30m, 30m, 30m), ("Tomate", "B", 10m, 10m, 10m), ("Caja", null, 20m, 20m, 10m));
        (await StockAsync(c, tomate)).Should().Equal(("En tránsito", "A", 30m), ("En tránsito", "B", 10m), ("General", "B", 40m));
        (await c.GetFromJsonAsync<List<AlmacenResp>>("/inventario/almacenes"))!.Should().ContainSingle(a => a.Tipo == "Transito");
        (await c.GetFromJsonAsync<CosteResp>($"/inventario/coste/{tomate}"))!.CosteUnitario.Should().Be(1.5m);
        (await ErrorAsync(c.PutAsJsonAsync($"/inventario/documentos/{enviado.Id}", new { Tipo = "Traspaso", AlmacenId = general, AlmacenDestinoId = tienda, MotivoId = motivos["REPONER"], Lineas = new[] { new { ProductoId = caja, Cantidad = 1m } } }),
            HttpStatusCode.Conflict)).Title.Should().Contain("registrado");

        // Llega todo el tomate del lote A, a su estante, y la mitad de las cajas.
        var (a, b, cajas) = (enviado.Lineas[0].Id, enviado.Lineas[1].Id, enviado.Lineas[2].Id);
        var parte = await LeerAsync<DocumentoResp>(RecibirAsync(c, enviado.Id, new
        {
            Persona = "Luis", Lineas = new object[] { new { LineaId = a, Cantidad = 30m, UbicacionId = estante }, new { LineaId = b, Cantidad = 0m }, new { LineaId = cajas, Cantidad = 10m } },
        }));
        parte.Estado.Should().Be("Enviado");
        parte.Lineas.Select(l => (l.Recibida, l.EnCamino, l.UbicacionDestino)).Should().Equal((30m, 0m, "E-1"), (0m, 10m, null), (10m, 10m, null));
        parte.Recepciones.Single().Should().Match<RecepcionResp>(r => r.Persona == "Luis" && r.Usuario != null && r.Lineas.Count == 2);

        // Del resto, el tomate llega roto en parte y las cajas vuelven. Lo que se da de baja necesita su motivo.
        object Resto(object? motivo) => new
        {
            MotivoId = motivo, Observaciones = "Volcó un palé",
            Lineas = new object[] { new { LineaId = b, Cantidad = 7m, Falta = "SeDaDeBaja" }, new { LineaId = cajas, Cantidad = 0m, Falta = "VuelveAlOrigen" } },
        };
        (await ErrorAsync(RecibirAsync(c, enviado.Id, Resto(null)))).Codigo.Should().Be("documento_almacen.sin_motivo");
        (await ErrorAsync(RecibirAsync(c, enviado.Id, Resto(motivos["REPONER"])))).Codigo.Should().Be("documento_almacen.sin_motivo");
        var fin = await LeerAsync<DocumentoResp>(RecibirAsync(c, enviado.Id, Resto(motivos["ROTURA"])));
        (fin.Estado, fin.Importe).Should().Be(("Registrado", -4.5m));
        fin.Lineas.Select(l => (l.Recibida, l.Perdida, l.Devuelta, l.EnCamino)).Should().Equal((30m, 0m, 0m, 0m), (7m, 3m, 0m, 0m), (10m, 0m, 10m, 0m));
        (await StockAsync(c, tomate)).Should().Equal(("General", "B", 40m), ("Tienda", "A", 30m), ("Tienda", "B", 7m));
        (await StockAsync(c, caja)).Should().Equal(("General", null, 90m), ("Tienda", null, 10m));
        var movimientos = (await c.GetFromJsonAsync<MovimientosResp>($"/inventario/movimientos?productoId={tomate}"))!.Movimientos.Where(m => m.Referencia == fin.Numero).ToList();
        movimientos.Where(m => m.Tipo == "Salida").Should().Equal(new MovimientoResp("Salida", "En tránsito", -3m, "Rotura o deterioro", fin.Numero));
        movimientos.Sum(m => m.Cantidad).Should().Be(-3m);
        (await ErrorAsync(RecibirAsync(c, enviado.Id, new { }), HttpStatusCode.Conflict)).Title.Should().Be("El traspaso ya está recibido.");

        // Está en la lista de los dos almacenes, y el albarán dice de dónde a dónde va, quién lo lleva y qué ha pasado.
        foreach (var almacen in new[] { general, tienda })
        {
            var fila = (await c.GetFromJsonAsync<ListaResp>($"/inventario/documentos?almacenId={almacen}"))!.Documentos.Single();
            (fila.Almacen, fila.AlmacenDestino, fila.ConDiferencias, fila.Llego).Should().Be(("General", "Tienda", true, Ayudas.Hoy));
        }

        (await c.GetFromJsonAsync<ListaResp>("/inventario/documentos?sinTraspasos=true"))!.Documentos.Should().BeEmpty();
        using (var pdf = PdfDocument.Open(await c.GetByteArrayAsync($"/inventario/documentos/{enviado.Id}/pdf")))
        {
            var texto = string.Join('\n', pdf.GetPages().Select(p => p.Text));
            foreach (var parteTexto in new[] { "ALBARÁN DE TRASPASO", "Camino Hondo 3", "Eva Ruiz", "Tienda", "Fríos del Sur", "1234BBB", "50 kg", "3 de baja (Rotura o deterioro)", "10 de vuelta al origen", "Transportista" })
            {
                texto.Should().Contain(parteTexto);
            }
        }

        // Al anularlo vuelve todo a su sitio, también lo que se dio de baja.
        (await LeerAsync<DocumentoResp>(c.PostAsJsonAsync($"/inventario/documentos/{enviado.Id}/anular", new { Motivo = "Era otra tienda" }))).Estado.Should().Be("Anulado");
        (await StockAsync(c, tomate)).Should().Equal(("General", "A", 30m), ("General", "B", 50m));
        (await StockAsync(c, caja)).Should().Equal(("General", null, 100m));
    }

    [Fact]
    public async Task Un_traspaso_en_el_momento_cambia_de_almacen_o_de_sitio_y_con_sus_numeros_de_serie_se_anula()
    {
        var (c, general, tienda, motivos) = await PrepararAsync();
        var (motor, caja) = (await ArticuloAsync(c, "Motor", "Serie"), await ArticuloAsync(c, "Caja"));
        var (uno, dos) = (await CrearAsync(c, "/inventario/ubicaciones", new { AlmacenId = general, Codigo = "A-1" }), await CrearAsync(c, "/inventario/ubicaciones", new { AlmacenId = general, Codigo = "A-2" }));
        await EntrarAsync(c, motor, general, 1m, 90m, "S1");
        await EntrarAsync(c, motor, general, 1m, 90m, "S2");
        await EntrarAsync(c, caja, general, 10m, ubicacion: uno);
        object Traspaso(Guid destino, bool aparte, params object[] lineas) =>
            new { Tipo = "Traspaso", AlmacenId = general, AlmacenDestinoId = destino, RecepcionAparte = aparte, MotivoId = motivos["TRASPASO"], Lineas = lineas, Registrar = true };

        var hecho = await LeerAsync<DocumentoResp>(GuardarAsync(c, Traspaso(tienda, false, new { ProductoId = motor, Cantidad = 1m, Lote = "S1" })));
        (hecho.Estado, hecho.Lineas.Single().Recibida, hecho.Recepciones.Count).Should().Be(("Registrado", 1m, 0));
        (await StockAsync(c, motor)).Should().Equal(("General", "S2", 1m), ("Tienda", "S1", 1m));
        await LeerAsync<DocumentoResp>(c.PostAsJsonAsync($"/inventario/documentos/{hecho.Id}/anular", new { Motivo = "Error" }));
        (await StockAsync(c, motor)).Should().Equal(("General", "S1", 1m), ("General", "S2", 1m));

        // Uno que viaja también se anula antes de que llegue, y el almacén de tránsito queda vacío.
        var enCamino = await LeerAsync<DocumentoResp>(GuardarAsync(c, Traspaso(tienda, true, new { ProductoId = motor, Cantidad = 2m })));
        enCamino.Lineas.Should().HaveCount(2);
        await LeerAsync<DocumentoResp>(c.PostAsJsonAsync($"/inventario/documentos/{enCamino.Id}/anular", new { Motivo = "No salió" }));
        (await StockAsync(c, motor)).Should().Equal(("General", "S1", 1m), ("General", "S2", 1m));

        // Dentro del almacén hay que decir a qué sitio va, y no puede ser el mismo.
        (await ErrorAsync(GuardarAsync(c, Traspaso(general, true, new { ProductoId = caja, Cantidad = 4m })))).Codigo.Should().Be("documento_almacen.sin_sitio");
        (await ErrorAsync(GuardarAsync(c, Traspaso(general, false, new { ProductoId = caja, Cantidad = 4m, UbicacionId = uno, UbicacionDestinoId = uno })))).Codigo.Should().Be("inventario.mismo_sitio");
        var cambio = await LeerAsync<DocumentoResp>(GuardarAsync(c, Traspaso(general, true, new { ProductoId = caja, Cantidad = 4m, UbicacionId = uno, UbicacionDestinoId = dos })));
        (cambio.Estado, cambio.Lineas.Single().Ubicacion, cambio.Lineas.Single().UbicacionDestino).Should().Be(("Registrado", "A-1", "A-2"));
        (await c.GetFromJsonAsync<List<ExistenciaResp>>($"/inventario/stock/producto/{caja}"))!.Select(e => (e.UbicacionId, e.Cantidad)).Should().BeEquivalentTo([((Guid?)uno, 6m), ((Guid?)dos, 4m)]);
    }

    [Fact]
    public async Task No_se_traspasa_lo_que_no_hay_ni_a_donde_no_puede_entrar_ni_se_recibe_de_mas()
    {
        var (c, general, tienda, motivos) = await PrepararAsync();
        var caja = await ArticuloAsync(c, "Caja");
        await EntrarAsync(c, caja, general, 10m);
        object Traspaso(Guid origen, Guid? destino, decimal cantidad = 5m, string motivo = "TRASPASO", bool registrar = true) => new
        {
            Tipo = "Traspaso", AlmacenId = origen, AlmacenDestinoId = destino, RecepcionAparte = true, MotivoId = motivos[motivo], Lineas = new[] { new { ProductoId = caja, Cantidad = cantidad } }, Registrar = registrar,
        };

        (await ErrorAsync(GuardarAsync(c, Traspaso(general, null)))).Codigo.Should().Be("documento_almacen.sin_destino");
        (await ErrorAsync(GuardarAsync(c, Traspaso(general, tienda, motivo: "MERMA")))).Codigo.Should().Be("documento_almacen.motivo_no_vale");
        (await ErrorAsync(GuardarAsync(c, Traspaso(general, tienda, 11m)))).Codigo.Should().Be("existencia.insuficiente");
        (await ErrorAsync(GuardarAsync(c, new { Tipo = "Traspaso", AlmacenId = general, AlmacenDestinoId = tienda, MotivoId = motivos["TRASPASO"], TransportistaId = Guid.NewGuid(), Lineas = Array.Empty<object>() })))
            .Codigo.Should().Be("documento_almacen.transportista");
        (await StockAsync(c, caja)).Should().Equal(("General", null, 10m));
        (await c.GetFromJsonAsync<List<AlmacenResp>>("/inventario/almacenes"))!.Should().HaveCount(2, "lo que no se envía no crea el almacén de tránsito");

        var enviado = await LeerAsync<DocumentoResp>(GuardarAsync(c, Traspaso(general, tienda)));
        var linea = enviado.Lineas.Single().Id;
        (await ErrorAsync(RecibirAsync(c, enviado.Id, new { Lineas = new[] { new { LineaId = linea, Cantidad = 6m } } }))).Title.Should().Contain("hay 5 en tránsito");
        (await ErrorAsync(RecibirAsync(c, enviado.Id, new { Fecha = Ayudas.Hoy.AddDays(-1) }))).Codigo.Should().Be("documento_almacen.recepcion_antes");
        (await ErrorAsync(RecibirAsync(c, enviado.Id, new { Lineas = new[] { new { LineaId = Guid.NewGuid(), Cantidad = 1m } } }))).Codigo.Should().Be("documento_almacen.linea_no_valida");

        // Del tránsito no se saca ni se traspasa con otro documento.
        var transito = (await c.GetFromJsonAsync<List<AlmacenResp>>("/inventario/almacenes"))!.Single(a => a.Tipo == "Transito").Id;
        (await ErrorAsync(GuardarAsync(c, Traspaso(transito, tienda)))).Codigo.Should().Be("documento_almacen.sale_de_transito");
        (await ErrorAsync(GuardarAsync(c, Traspaso(general, transito)))).Codigo.Should().Be("documento_almacen.va_a_transito");

        // Sin decir líneas llega todo. El almacén de tránsito es siempre el mismo.
        (await LeerAsync<DocumentoResp>(RecibirAsync(c, enviado.Id, new { }))).Estado.Should().Be("Registrado");
        (await StockAsync(c, caja)).Should().Equal(("General", null, 5m), ("Tienda", null, 5m));
        await LeerAsync<DocumentoResp>(GuardarAsync(c, Traspaso(general, tienda, 1m)));
        (await c.GetFromJsonAsync<List<AlmacenResp>>("/inventario/almacenes"))!.Should().HaveCount(3);
        (await c.DeleteAsync($"/inventario/almacenes/{tienda}")).StatusCode.Should().Be(HttpStatusCode.Conflict);
    }

    [Fact]
    public async Task La_reposicion_cuenta_lo_que_viene_de_otro_almacen_y_no_repite_lo_que_ya_se_ha_preparado()
    {
        var (c, general, tienda, motivos) = await PrepararAsync();
        var caja = await ArticuloAsync(c, "Caja");
        await EntrarAsync(c, caja, general, 40m);
        await EntrarAsync(c, caja, tienda, 5m);
        (await c.PutAsJsonAsync($"/inventario/niveles-stock/productos/{caja}", new
        {
            Niveles = new object[] { new { Minimo = 60m }, new { AlmacenId = tienda, Minimo = 10m, Maximo = 30m, Reponer = "Traspaso", AlmacenOrigenId = general } },
        })).IsSuccessStatusCode.Should().BeTrue();
        async Task<(FilaResp? Tienda, FilaResp Empresa)> FilasAsync()
        {
            var filas = (await c.GetFromJsonAsync<List<FilaResp>>("/compras/reposicion"))!;
            return (filas.SingleOrDefault(f => f.AlmacenId == tienda), filas.Single(f => f.AlmacenId is null));
        }

        (await FilasAsync()).Tienda!.PorPedir.Should().Be(25m);
        object Traspaso(bool registrar) => new
        {
            Tipo = "Traspaso", AlmacenId = general, AlmacenDestinoId = tienda, RecepcionAparte = true, MotivoId = motivos["REPONER"], Lineas = new[] { new { ProductoId = caja, Cantidad = 20m } }, Registrar = registrar,
        };
        var borrador = await LeerAsync<DocumentoResp>(GuardarAsync(c, Traspaso(false)));
        var (deTienda, empresa) = await FilasAsync();
        (deTienda!.TraspasoEnBorrador, deTienda.PorPedir, empresa.TraspasoEnBorrador, empresa.PorPedir).Should().Be((20m, 5m, 0m, 15m));

        // Ya en camino, la tienda pasa de su mínimo y a la empresa le falta lo mismo que antes.
        await LeerAsync<DocumentoResp>(c.PostAsync($"/inventario/documentos/{borrador.Id}/registrar", null));
        (deTienda, empresa) = await FilasAsync();
        deTienda.Should().BeNull();
        (empresa.Fisico, empresa.EnTraspaso, empresa.Previsto, empresa.PorPedir).Should().Be((25m, 20m, 45m, 15m));
        await LeerAsync<DocumentoResp>(RecibirAsync(c, borrador.Id, new { }));
        empresa = (await FilasAsync()).Empresa;
        (empresa.Fisico, empresa.EnTraspaso, empresa.Previsto).Should().Be((45m, 0m, 45m));
    }
}
