using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>AL3: entradas, salidas, regularizaciones y consumos con documento y varias líneas, sus motivos y la lista de todos los movimientos.</summary>
public sealed class DocumentosAlmacenTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public DocumentosAlmacenTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ErrorResp(string Codigo, string Title);
    private sealed record MotivoResp(Guid Id, string Codigo, string Nombre, string Clase, bool ParaEntradas, bool ParaSalidas, bool ParaRegularizaciones, bool ParaConsumos, bool PideExplicacion, bool Activo);
    private sealed record LineaResp(int Orden, Guid ProductoId, string Articulo, string? Unidad, decimal Cantidad, decimal? Habia, decimal Variacion, Guid? UbicacionId, string? Ubicacion, string? Lote,
        Guid? LoteId, DateOnly? Caducidad, decimal? CosteUnitario, bool CosteEstimado, decimal Importe, string? CentroCoste);
    private sealed record DocumentoResp(Guid Id, string Tipo, string Estado, string? Numero, DateOnly Fecha, string Almacen, string Motivo, string? Clase, string? Proveedor, string? CentroCoste, string? Proyecto,
        decimal Importe, string? CreadoPorNombre, string? RegistradoPorNombre, string? AnuladoPorNombre, string? MotivoAnulacion, List<LineaResp> Lineas);
    private sealed record ResumenResp(Guid Id, string Tipo, string Estado, string? Numero, string Motivo, string Articulos, int Lineas, decimal Importe, string? Usuario, string? Proveedor);
    private sealed record ListaResp(List<ResumenResp> Documentos, bool HayMas);
    private sealed record MovimientoResp(DateOnly Fecha, string Tipo, string Articulo, string Almacen, string? Ubicacion, string? Lote, decimal Cantidad, decimal? CosteUnitario, bool CosteEstimado,
        string? Motivo, string? Referencia, string? Usuario, string? OrigenTipo, Guid? OrigenId, bool Anulado, bool Anula);
    private sealed record MovimientosResp(List<MovimientoResp> Movimientos, bool HayMas);
    private sealed record ExistenciaResp(Guid AlmacenId, Guid? UbicacionId, decimal Cantidad, string? Lote);
    private sealed record CosteResp(decimal CosteUnitario);
    private sealed record LineaPropuestaResp(string Articulo, decimal Cantidad, Guid? UbicacionId, string? Lote, DateOnly? Caducidad);
    private sealed record PropuestaResp(Guid AlmacenId, string Almacen, List<LineaPropuestaResp> Lineas);
    private sealed record PendienteResp(Guid Id, string OrigenTipo, Guid OrigenId, string? Referencia);
    private sealed record ApunteResp(string CuentaCodigo, decimal Debe, decimal Haber);
    private sealed record AsientoResp(List<ApunteResp> Apuntes);
    private sealed record ProyectoResp(decimal CosteMateriales);
    private sealed record ConsumoResp(Guid Id, Guid? DocumentoId, string? CentroCoste, DateOnly? AnuladoEl);
    private sealed record FacturaResp(Guid Id, string NumeroCompleto);
    private sealed record PerfilResp(string Nombre);
    private sealed record LoteResp(Guid Id, string Codigo, string? Origen);
    private sealed record LotesResp(List<LoteResp> Lotes);

    private static DateOnly Hoy => Ayudas.Hoy;

    /// <summary>Una empresa que valora sus existencias al precio medio.</summary>
    private async Task<HttpClient> EmpresaAsync()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/empresas/actual/metodo-valoracion", new { MetodoValoracion = "Pmp" })).IsSuccessStatusCode.Should().BeTrue();
        return c;
    }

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

    private static async Task<Guid> ArticuloAsync(HttpClient c, string nombre, string seguimiento = "Ninguno", decimal coste = 2m, string? familia = null) =>
        (await LeerAsync<IdResp>(c.PostAsJsonAsync("/productos", new
        {
            Referencia = nombre.ToUpperInvariant(), Nombre = nombre, PrecioUnitario = 5m, PrecioCompra = coste, CodigoIva = "IVA10", Tipo = "Bien", ControlarStock = true, Seguimiento = seguimiento, Familia = familia,
        }))).Id;

    private static async Task<Guid> AlmacenAsync(HttpClient c, string codigo = "GEN") =>
        (await LeerAsync<IdResp>(c.PostAsJsonAsync("/inventario/almacenes", new { Codigo = codigo, Nombre = "General" }))).Id;

    private static async Task<Guid> UbicacionAsync(HttpClient c, Guid almacen, string codigo) =>
        (await LeerAsync<IdResp>(c.PostAsJsonAsync("/inventario/ubicaciones", new { AlmacenId = almacen, Codigo = codigo }))).Id;

    private static async Task<Dictionary<string, Guid>> MotivosAsync(HttpClient c) =>
        (await c.GetFromJsonAsync<List<MotivoResp>>("/inventario/motivos"))!.ToDictionary(m => m.Codigo, m => m.Id);

    private static Task<HttpResponseMessage> GuardarAsync(HttpClient c, object documento) => c.PostAsJsonAsync("/inventario/documentos", documento);

    private static Task<HttpResponseMessage> AnularAsync(HttpClient c, Guid id, string motivo = "Error al apuntar") => c.PostAsJsonAsync($"/inventario/documentos/{id}/anular", new { Motivo = motivo });

    private static async Task EntrarAsync(HttpClient c, Guid producto, Guid almacen, decimal cantidad, decimal? coste = null, string? lote = null, DateOnly? caducidad = null, Guid? ubicacion = null) =>
        (await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = producto, AlmacenId = almacen, Cantidad = cantidad, CosteUnitario = coste, Lote = lote, Caducidad = caducidad, UbicacionId = ubicacion }))
            .StatusCode.Should().Be(HttpStatusCode.OK);

    private static async Task<List<(Guid? Ubicacion, string? Lote, decimal Cantidad)>> StockAsync(HttpClient c, Guid producto) =>
        (await c.GetFromJsonAsync<List<ExistenciaResp>>($"/inventario/stock/producto/{producto}"))!.Where(e => e.Cantidad != 0m).OrderBy(e => e.Lote, StringComparer.Ordinal).ThenBy(e => e.Cantidad)
            .Select(e => (e.UbicacionId, e.Lote, e.Cantidad)).ToList();

    private static async Task<decimal> CosteAsync(HttpClient c, Guid producto) => (await c.GetFromJsonAsync<CosteResp>($"/inventario/coste/{producto}"))!.CosteUnitario;

    private static async Task<string> PdfAsync(HttpClient c, string ruta)
    {
        using var pdf = PdfDocument.Open(await c.GetByteArrayAsync(ruta));
        return string.Join('\n', pdf.GetPages().Select(p => p.Text));
    }

    [Fact]
    public async Task Una_entrada_de_varias_lineas_se_prepara_y_se_registra_de_una_vez()
    {
        var c = await EmpresaAsync();
        var usuario = (await c.GetFromJsonAsync<PerfilResp>("/auth/perfil"))!.Nombre;
        var (almacen, motivos) = (await AlmacenAsync(c), await MotivosAsync(c));
        var estante = await UbicacionAsync(c, almacen, "A-01");
        var (cajas, tomate, motor) = (await ArticuloAsync(c, "Cajas", coste: 1m), await ArticuloAsync(c, "Tomate", "Lote"), await ArticuloAsync(c, "Motor", "Serie", 90m));
        await EntrarAsync(c, cajas, almacen, 10m, 1.2m);
        var proveedor = (await LeerAsync<IdResp>(c.PostAsJsonAsync("/proveedores", new { Nombre = "Envases Sur", NifFiscal = "B12345674" }))).Id;
        object Linea(Guid producto, decimal cantidad, string? lote = null, decimal? coste = null, DateOnly? caducidad = null, Guid? ubicacion = null) =>
            new { ProductoId = producto, Cantidad = cantidad, Lote = lote, CosteUnitario = coste, Caducidad = caducidad, UbicacionId = ubicacion };
        object Entrada(bool registrar, params object[] lineas) =>
            new { Tipo = "Entrada", AlmacenId = almacen, MotivoId = motivos["INICIAL"], ProveedorId = proveedor, Referencia = "Papel 7", Lineas = lineas, Registrar = registrar };

        // En borrador no se mueve nada ni se toma número, y se puede cambiar.
        var borrador = await LeerAsync<DocumentoResp>(GuardarAsync(c, Entrada(false, Linea(cajas, 5m))));
        (borrador.Estado, borrador.Numero, borrador.CreadoPorNombre, borrador.Proveedor).Should().Be(("Borrador", null, usuario, "Envases Sur"));
        (await StockAsync(c, cajas)).Should().Equal((null, null, 10m));

        // El mismo número de serie en dos líneas no entra, y no se guarda nada.
        var repetida = await ErrorAsync(c.PutAsJsonAsync($"/inventario/documentos/{borrador.Id}", Entrada(true, Linea(cajas, 5m), Linea(motor, 1m, "S1"), Linea(motor, 1m, "S1"))));
        repetida.Title.Should().StartWith("Línea 3").And.Contain("S1");
        (await StockAsync(c, cajas)).Should().Equal((null, null, 10m));

        var caduca = Hoy.AddDays(30);
        var entrada = await LeerAsync<DocumentoResp>(c.PutAsJsonAsync($"/inventario/documentos/{borrador.Id}",
            Entrada(true, Linea(cajas, 5m), Linea(tomate, 100m, "T1", 0.8m, caduca, estante), Linea(motor, 1m, "S1", 95m), Linea(motor, 1m, "S2", 95m))));

        (entrada.Estado, entrada.Numero, entrada.RegistradoPorNombre).Should().Be(("Registrado", $"ENT{Hoy.Year}/000001", usuario));
        entrada.Lineas.Select(l => (l.Articulo, l.Cantidad, l.Lote, l.Ubicacion, l.CosteUnitario, l.CosteEstimado, l.Importe)).Should().Equal(
            ("Cajas", 5m, null, null, 1.2m, true, 6m), ("Tomate", 100m, "T1", "A-01", 0.8m, false, 80m), ("Motor", 1m, "S1", null, 95m, false, 95m), ("Motor", 1m, "S2", null, 95m, false, 95m));
        entrada.Importe.Should().Be(276m);
        entrada.Lineas[1].Caducidad.Should().Be(caduca);
        entrada.Lineas[1].LoteId.Should().NotBeNull();
        (await StockAsync(c, cajas)).Should().Equal((null, null, 15m));
        (await StockAsync(c, tomate)).Should().Equal((estante, "T1", 100m));
        (await StockAsync(c, motor)).Should().Equal((null, "S1", 1m), (null, "S2", 1m));
        (await CosteAsync(c, cajas)).Should().Be(1.2m, "lo que entra sin precio no cambia lo que vale el artículo");
        (await c.GetFromJsonAsync<LotesResp>("/inventario/lotes?texto=T1"))!.Lotes.Single().Origen.Should().Be($"Existencias iniciales · ENT{Hoy.Year}/000001");

        (await ErrorAsync(c.PutAsJsonAsync($"/inventario/documentos/{entrada.Id}", Entrada(false, Linea(cajas, 1m))), HttpStatusCode.Conflict)).Codigo.Should().Be("documento_almacen.no_es_borrador");
        (await ErrorAsync(c.DeleteAsync($"/inventario/documentos/{entrada.Id}"), HttpStatusCode.Conflict)).Codigo.Should().Be("documento_almacen.no_es_borrador");
        var impreso = await PdfAsync(c, $"/inventario/documentos/{entrada.Id}/pdf");
        impreso.Should().Contain("ENTRADA DE ALMACÉN").And.Contain($"ENT{Hoy.Year}/000001").And.Contain("Envases Sur").And.Contain("Lote T1").And.Contain("276,00").And.Contain("Recibido en almacén");
    }

    [Fact]
    public async Task Una_salida_dice_de_que_lotes_ha_salido_y_lo_que_valia_y_al_anularla_vuelve_a_su_sitio()
    {
        var c = await EmpresaAsync();
        var (almacen, motivos) = (await AlmacenAsync(c), await MotivosAsync(c));
        var estante = await UbicacionAsync(c, almacen, "A-01");
        var (tomate, cajas) = (await ArticuloAsync(c, "Tomate", "Lote"), await ArticuloAsync(c, "Cajas"));
        await EntrarAsync(c, tomate, almacen, 10m, 1m, "T1", Hoy.AddDays(5), estante);
        await EntrarAsync(c, tomate, almacen, 30m, 2m, "T2", Hoy.AddDays(20));
        await EntrarAsync(c, cajas, almacen, 4m, 3m);
        object Salida(params object[] lineas) => new { Tipo = "Salida", AlmacenId = almacen, MotivoId = motivos["ROTURA"], Persona = "Luis", Lineas = lineas, Registrar = true };

        // Si una línea no se puede servir, no sale ninguna, y el número no se gasta.
        var falta = await ErrorAsync(GuardarAsync(c, Salida(new { ProductoId = tomate, Cantidad = 5m }, new { ProductoId = cajas, Cantidad = 9m })));
        falta.Title.Should().StartWith("Línea 2").And.Contain("Cajas");
        (await c.GetFromJsonAsync<ListaResp>("/inventario/documentos"))!.Documentos.Should().BeEmpty();

        // Lo elegido a mano sale de ahí; lo demás, de lo que antes caduca.
        var salida = await LeerAsync<DocumentoResp>(GuardarAsync(c, Salida(new { ProductoId = tomate, Cantidad = 12m }, new { ProductoId = tomate, Cantidad = 3m, Lote = "T2", Exacta = true },
            new { ProductoId = cajas, Cantidad = 1m })));
        (salida.Numero, salida.Clase, salida.Importe).Should().Be(($"SAL{Hoy.Year}/000001", "Rotura", -29.25m));
        salida.Lineas.Select(l => (l.Orden, l.Articulo, l.Cantidad, l.Variacion, l.Lote, l.Ubicacion, l.CosteUnitario)).Should().Equal(
            (1, "Tomate", 10m, -10m, "T1", "A-01", 1.75m), (2, "Tomate", 2m, -2m, "T2", null, 1.75m), (3, "Tomate", 3m, -3m, "T2", null, 1.75m), (4, "Cajas", 1m, -1m, null, null, 3m));
        (await StockAsync(c, tomate)).Should().Equal((null, "T2", 25m));
        var impreso = await PdfAsync(c, $"/inventario/documentos/{salida.Id}/pdf");
        impreso.Should().Contain("JUSTIFICANTE DE BAJA").And.Contain("Luis").And.Contain("Visto bueno").And.Contain("-29,25");

        var anulada = await LeerAsync<DocumentoResp>(AnularAsync(c, salida.Id, "No estaban rotos"));
        (anulada.Estado, anulada.MotivoAnulacion, anulada.AnuladoPorNombre).Should().Be(("Anulado", "No estaban rotos", salida.RegistradoPorNombre));
        (await StockAsync(c, tomate)).Should().Equal((estante, "T1", 10m), (null, "T2", 30m));
        ((await CosteAsync(c, tomate), await CosteAsync(c, cajas))).Should().Be((1.75m, 3m));
        (await ErrorAsync(AnularAsync(c, salida.Id), HttpStatusCode.Conflict)).Codigo.Should().Be("documento_almacen.ya_anulado");
        (await PdfAsync(c, $"/inventario/documentos/{salida.Id}/pdf")).Should().Contain("ANULADO: No estaban rotos");
    }

    [Fact]
    public async Task Una_regularizacion_pone_lo_que_hay_y_vale_la_diferencia()
    {
        var c = await EmpresaAsync();
        var (almacen, motivos) = (await AlmacenAsync(c), await MotivosAsync(c));
        var (cajas, tomate) = (await ArticuloAsync(c, "Cajas"), await ArticuloAsync(c, "Tomate", "Lote"));
        await EntrarAsync(c, cajas, almacen, 10m, 3m);
        await EntrarAsync(c, tomate, almacen, 4m, 2m, "T1");
        object Regularizacion(params object[] lineas) => new { Tipo = "Regularizacion", AlmacenId = almacen, MotivoId = motivos["INVENTARIO"], Lineas = lineas, Registrar = true };

        (await ErrorAsync(GuardarAsync(c, Regularizacion(new { ProductoId = cajas, Cantidad = 10m })))).Codigo.Should().Be("documento_almacen.sin_diferencias");
        (await ErrorAsync(GuardarAsync(c, Regularizacion(new { ProductoId = tomate, Cantidad = 9m })))).Title.Should().StartWith("Línea 1").And.Contain("se gestiona por lotes");

        var hecha = await LeerAsync<DocumentoResp>(GuardarAsync(c, Regularizacion(new { ProductoId = cajas, Cantidad = 8m }, new { ProductoId = tomate, Cantidad = 5m, Lote = "T1" })));
        (hecha.Numero, hecha.Importe).Should().Be(($"REG{Hoy.Year}/000001", -4m));
        hecha.Lineas.Select(l => (l.Articulo, l.Habia, l.Cantidad, l.Variacion, l.Importe)).Should().Equal(("Cajas", 10m, 8m, -2m, -6m), ("Tomate", 4m, 5m, 1m, 2m));
        ((await StockAsync(c, cajas)).Single().Cantidad, (await StockAsync(c, tomate)).Single().Cantidad).Should().Be((8m, 5m));

        await LeerAsync<DocumentoResp>(AnularAsync(c, hecha.Id));
        ((await StockAsync(c, cajas)).Single().Cantidad, (await StockAsync(c, tomate)).Single().Cantidad).Should().Be((10m, 4m));
    }

    [Fact]
    public async Task Un_consumo_de_varios_articulos_va_a_sus_centros_y_a_un_solo_asiento()
    {
        var c = await EmpresaAsync();
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).IsSuccessStatusCode.Should().BeTrue();
        var (almacen, motivos) = (await AlmacenAsync(c), await MotivosAsync(c));
        var (guantes, aceite, cinta) = (await ArticuloAsync(c, "Guantes"), await ArticuloAsync(c, "Aceite"), await ArticuloAsync(c, "Cinta"));
        foreach (var (articulo, coste) in new[] { (guantes, 2m), (aceite, 5m), (cinta, 1m) })
        {
            await EntrarAsync(c, articulo, almacen, 20m, coste);
        }

        // La cinta no tiene cuenta de consumo: su coste se queda en la variación de existencias.
        foreach (var (articulo, cuenta) in new[] { (guantes, "62900001"), (aceite, "602") })
        {
            (await c.PutAsJsonAsync($"/productos/{articulo}/cuentas", new { Cuentas = new[] { new { Uso = "Consumo", Cuenta = cuenta } } })).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var taller = await Ayudas.CrearCentroAsync(c, "TALLER");
        var obra = (await LeerAsync<IdResp>(c.PostAsJsonAsync("/proyectos", new { Nombre = "Nave 2", Presupuesto = 1000m }))).Id;
        object Vale(params object[] lineas) => new
        {
            Tipo = "Consumo", AlmacenId = almacen, MotivoId = motivos["CONSUMO"], CentroCosteId = taller, ProyectoId = obra, Persona = "Marta", Lineas = lineas, Registrar = true,
        };

        var vale = await LeerAsync<DocumentoResp>(GuardarAsync(c, Vale(new { ProductoId = guantes, Cantidad = 3m }, new { ProductoId = aceite, Cantidad = 2m }, new { ProductoId = cinta, Cantidad = 4m })));

        (vale.Numero, vale.Importe).Should().Be(($"CON{Hoy.Year}/000001", -20m));
        vale.Proyecto.Should().EndWith("Nave 2");
        vale.Lineas.Should().OnlyContain(l => l.CentroCoste == vale.CentroCoste && l.CentroCoste != null);
        (await c.GetFromJsonAsync<ProyectoResp>($"/proyectos/{obra}"))!.CosteMateriales.Should().Be(20m);
        var pendiente = (await c.GetFromJsonAsync<List<PendienteResp>>("/contabilidad/pendientes"))!.Should().ContainSingle().Subject;
        (pendiente.OrigenTipo, pendiente.OrigenId, pendiente.Referencia).Should().Be(("Consumo", vale.Id, $"Consumo {vale.Numero}"));
        (await c.PostAsJsonAsync("/contabilidad/pendientes/contabilizar", new { Ids = new[] { pendiente.Id } })).IsSuccessStatusCode.Should().BeTrue();
        (await SaldosAsync(c)).Should().BeEquivalentTo(new Dictionary<string, decimal> { ["62900001"] = 6m, ["602"] = 10m, ["610"] = -16m });

        // Un consumo de un documento se anula desde él, entero.
        var consumos = (await c.GetFromJsonAsync<List<ConsumoResp>>("/inventario/consumos"))!;
        consumos.Should().HaveCount(3).And.OnlyContain(x => x.DocumentoId == vale.Id);
        var suelto = await ErrorAsync(c.PostAsync($"/inventario/consumos/{consumos[0].Id}/anular", null), HttpStatusCode.Conflict);
        (suelto.Codigo, suelto.Title).Should().Be(("consumo.de_documento", $"Este consumo es del documento {vale.Numero}: anúlalo desde él."));

        await LeerAsync<DocumentoResp>(AnularAsync(c, vale.Id));
        (await SaldosAsync(c)).Values.Should().OnlyContain(s => s == 0m);
        (await c.GetFromJsonAsync<ProyectoResp>($"/proyectos/{obra}"))!.CosteMateriales.Should().Be(0m);
        (await StockAsync(c, guantes)).Single().Cantidad.Should().Be(20m);
        (await c.GetFromJsonAsync<List<ConsumoResp>>("/inventario/consumos"))!.Should().OnlyContain(x => x.AnuladoEl == Hoy);

        // Con el proyecto cerrado no se consume nada.
        (await c.PostAsync($"/proyectos/{obra}/cerrar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await GuardarAsync(c, Vale(new { ProductoId = guantes, Cantidad = 3m }))).IsSuccessStatusCode.Should().BeFalse();
        (await StockAsync(c, guantes)).Single().Cantidad.Should().Be(20m);
    }

    private static async Task<Dictionary<string, decimal>> SaldosAsync(HttpClient c) =>
        (await c.GetFromJsonAsync<List<AsientoResp>>($"/contabilidad/diario?ejercicio={Hoy.Year}"))!.SelectMany(a => a.Apuntes).GroupBy(a => a.CuentaCodigo)
            .ToDictionary(g => g.Key, g => g.Sum(a => a.Debe - a.Haber));

    [Fact]
    public async Task Una_entrada_no_se_anula_si_lo_que_entro_ya_no_esta_ni_una_salida_si_la_serie_ha_vuelto()
    {
        var c = await EmpresaAsync();
        var (almacen, motivos) = (await AlmacenAsync(c), await MotivosAsync(c));
        var motor = await ArticuloAsync(c, "Motor", "Serie", 90m);
        object Documento(string tipo, string motivo) => new { Tipo = tipo, AlmacenId = almacen, MotivoId = motivos[motivo], Lineas = new[] { new { ProductoId = motor, Cantidad = 1m, Lote = "S1" } }, Registrar = true };
        var entrada = await LeerAsync<DocumentoResp>(GuardarAsync(c, Documento("Entrada", "INICIAL")));
        var salida = await LeerAsync<DocumentoResp>(GuardarAsync(c, Documento("Salida", "MUESTRA")));

        var noEsta = await ErrorAsync(AnularAsync(c, entrada.Id), HttpStatusCode.Conflict);
        noEsta.Codigo.Should().Be("documento_almacen.ya_no_esta");
        noEsta.Title.Should().StartWith("No se puede anular: parte de la mercancía de entrada ya no está en su ubicación.");

        var otra = await LeerAsync<DocumentoResp>(GuardarAsync(c, Documento("Entrada", "DEVUELTO")));
        otra.Numero.Should().Be($"ENT{Hoy.Year}/000002");
        (await ErrorAsync(AnularAsync(c, salida.Id), HttpStatusCode.Conflict)).Codigo.Should().Be("documento_almacen.serie_en_almacen");

        await LeerAsync<DocumentoResp>(AnularAsync(c, otra.Id));
        await LeerAsync<DocumentoResp>(AnularAsync(c, salida.Id));
        await LeerAsync<DocumentoResp>(AnularAsync(c, entrada.Id));
        (await StockAsync(c, motor)).Should().BeEmpty();
    }

    [Fact]
    public async Task Los_motivos_son_los_habituales_y_los_que_se_creen_y_mandan_en_que_se_puede_hacer()
    {
        var c = await EmpresaAsync();
        var almacen = await AlmacenAsync(c);
        var cajas = await ArticuloAsync(c, "Cajas");
        await EntrarAsync(c, cajas, almacen, 10m);

        // El primero que se crea a mano no deja sin crear los que trae el programa.
        var helada = await LeerAsync<MotivoResp>(c.PostAsJsonAsync("/inventario/motivos", new { Codigo = "helada", Nombre = "Helada", Clase = "Merma", ParaSalidas = true, PideExplicacion = true }));
        (helada.Codigo, helada.ParaSalidas, helada.ParaEntradas, helada.Activo).Should().Be(("HELADA", true, false, true));
        var motivos = await MotivosAsync(c);
        motivos.Should().HaveCount(14).And.ContainKeys("CADUCADO", "OTRO", "HELADA");
        (await ErrorAsync(c.PostAsJsonAsync("/inventario/motivos", new { Codigo = "Otro", Nombre = "X", ParaSalidas = true }), HttpStatusCode.Conflict)).Codigo.Should().Be("motivo_almacen.codigo_duplicado");
        (await ErrorAsync(c.PostAsJsonAsync("/inventario/motivos", new { Codigo = "X", Nombre = "X" }))).Codigo.Should().Be("motivo_almacen.sin_uso");

        object Salida(Guid motivo, string? observaciones = null, string tipo = "Salida", bool registrar = true) =>
            new { Tipo = tipo, AlmacenId = almacen, MotivoId = motivo, Observaciones = observaciones, Lineas = new[] { new { ProductoId = cajas, Cantidad = 1m } }, Registrar = registrar };
        (await ErrorAsync(GuardarAsync(c, Salida(helada.Id)))).Codigo.Should().Be("documento_almacen.sin_explicacion");
        (await ErrorAsync(GuardarAsync(c, Salida(helada.Id, "La noche del 3", "Entrada")))).Title.Should().Be("El motivo «Helada» no se usa en entradas: selecciona otro.");
        (await ErrorAsync(GuardarAsync(c, Salida(Guid.NewGuid())))).Codigo.Should().Be("documento_almacen.sin_motivo");
        await LeerAsync<DocumentoResp>(GuardarAsync(c, Salida(helada.Id, "La noche del 3")));

        // Usado no se elimina: se da de baja, y entonces no vale para documentos nuevos.
        (await ErrorAsync(c.DeleteAsync($"/inventario/motivos/{helada.Id}"), HttpStatusCode.Conflict)).Codigo.Should().Be("motivo_almacen.en_uso");
        await LeerAsync<MotivoResp>(c.PutAsJsonAsync($"/inventario/motivos/{helada.Id}", new { Codigo = "HELADA", Nombre = "Helada", Clase = "Merma", ParaSalidas = true, Activo = false }));
        (await ErrorAsync(GuardarAsync(c, Salida(helada.Id, "Otra")))).Codigo.Should().Be("documento_almacen.motivo_de_baja");
        (await c.DeleteAsync($"/inventario/motivos/{motivos["DONATIVO"]}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await MotivosAsync(c)).Should().HaveCount(13);

        // Un borrador se guarda aunque le falten cosas, y se elimina.
        var borrador = await LeerAsync<DocumentoResp>(GuardarAsync(c, Salida(motivos["OTRO"], registrar: false)));
        (await ErrorAsync(c.PostAsync($"/inventario/documentos/{borrador.Id}/registrar", null))).Codigo.Should().Be("documento_almacen.sin_explicacion");
        (await c.DeleteAsync($"/inventario/documentos/{borrador.Id}")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await c.GetAsync($"/inventario/documentos/{borrador.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Propone_dar_de_baja_lo_caducado_de_cada_almacen()
    {
        var c = await EmpresaAsync();
        var (almacen, frio, motivos) = (await AlmacenAsync(c), await AlmacenAsync(c, "FRIO"), await MotivosAsync(c));
        var estante = await UbicacionAsync(c, almacen, "A-01");
        var tomate = await ArticuloAsync(c, "Tomate", "Lote");
        await EntrarAsync(c, tomate, almacen, 10m, 1m, "VIEJO", Hoy.AddDays(-1), estante);
        await EntrarAsync(c, tomate, almacen, 4m, 1m, "VIEJO", Hoy.AddDays(-1));
        await EntrarAsync(c, tomate, frio, 7m, 1m, "VIEJO", Hoy.AddDays(-1));
        await EntrarAsync(c, tomate, almacen, 20m, 1m, "HOY", Hoy);

        var todo = (await c.GetFromJsonAsync<List<PropuestaResp>>("/inventario/documentos/propuesta"))!;
        todo.Should().HaveCount(2);
        var suyo = (await c.GetFromJsonAsync<List<PropuestaResp>>($"/inventario/documentos/propuesta?almacenId={almacen}"))!.Single();
        suyo.Lineas.Select(l => (l.Lote, l.Cantidad, l.UbicacionId)).Should().BeEquivalentTo([("VIEJO", 4m, (Guid?)null), ("VIEJO", 10m, estante)]);

        // Una salida normal no toca lo caducado; la propuesta, sí.
        (await ErrorAsync(GuardarAsync(c, new { Tipo = "Salida", AlmacenId = frio, MotivoId = motivos["CADUCADO"], Lineas = new[] { new { ProductoId = tomate, Cantidad = 7m } }, Registrar = true })))
            .Title.Should().StartWith("Línea 1");
        var baja = await LeerAsync<DocumentoResp>(GuardarAsync(c, new
        {
            Tipo = "Salida", AlmacenId = almacen, MotivoId = motivos["CADUCADO"], Registrar = true,
            Lineas = suyo.Lineas.Select(l => new { ProductoId = tomate, l.Cantidad, l.UbicacionId, l.Lote, Exacta = true }),
        }));
        baja.Lineas.Should().HaveCount(2).And.OnlyContain(l => l.Lote == "VIEJO" && l.Caducidad == Hoy.AddDays(-1));
        (await StockAsync(c, tomate)).Should().BeEquivalentTo([((Guid?)null, "VIEJO", 7m), ((Guid?)null, "HOY", 20m)]);

        // Con un lote, todo lo que queda de él, esté como esté.
        var lote = (await c.GetFromJsonAsync<LotesResp>("/inventario/lotes?texto=HOY"))!.Lotes.Single().Id;
        (await c.GetFromJsonAsync<List<PropuestaResp>>($"/inventario/documentos/propuesta?loteId={lote}"))!.Single().Lineas.Single().Cantidad.Should().Be(20m);
    }

    [Fact]
    public async Task Todos_los_movimientos_dicen_quien_los_hizo_y_de_que_documento_salen()
    {
        var c = await EmpresaAsync();
        var usuario = (await c.GetFromJsonAsync<PerfilResp>("/auth/perfil"))!.Nombre;
        var (almacen, motivos) = (await AlmacenAsync(c), await MotivosAsync(c));
        var (cajas, cinta) = (await ArticuloAsync(c, "Cajas"), await ArticuloAsync(c, "Cinta"));
        await EntrarAsync(c, cajas, almacen, 10m, 3m);
        await EntrarAsync(c, cinta, almacen, 5m, 1m);
        var cliente = (await LeerAsync<IdResp>(c.PostAsJsonAsync("/clientes", new { Nombre = "Bar Mar SL", NifFiscal = "B44123453" }))).Id;
        var factura = await LeerAsync<FacturaResp>(c.PostAsJsonAsync("/facturas",
            new { ClienteId = cliente, Lineas = new[] { new { ProductoId = cajas, Descripcion = "Cajas", Cantidad = 2m, PrecioUnitario = 5m, CodigoIva = "IVA10" } } }));
        var salida = await LeerAsync<DocumentoResp>(GuardarAsync(c,
            new { Tipo = "Salida", AlmacenId = almacen, MotivoId = motivos["MERMA"], Lineas = new[] { new { ProductoId = cajas, Cantidad = 1m } }, Registrar = true }));
        await LeerAsync<DocumentoResp>(AnularAsync(c, salida.Id));

        var todos = (await c.GetFromJsonAsync<MovimientosResp>("/inventario/movimientos"))!.Movimientos;
        todos.Should().HaveCount(5).And.OnlyContain(m => m.Usuario == usuario && m.Almacen == "General");
        todos.Select(m => (m.Tipo, m.Cantidad, m.OrigenTipo, m.OrigenId, m.Anulado, m.Anula)).Should().Equal(
            ("Salida", 1m, "DocumentoAlmacen", salida.Id, false, true), ("Salida", -1m, "DocumentoAlmacen", salida.Id, true, false),
            ("Venta", -2m, "Factura", factura.Id, false, false), ("Entrada", 5m, null, null, false, false), ("Entrada", 10m, null, null, false, false));
        (todos[1].CosteUnitario, todos[1].CosteEstimado, todos[1].Referencia).Should().Be((3m, true, salida.Numero));

        async Task<int> CuantosAsync(string filtro) => (await c.GetFromJsonAsync<MovimientosResp>($"/inventario/movimientos?{filtro}"))!.Movimientos.Count;
        (await CuantosAsync("texto=cinta")).Should().Be(1);
        (await CuantosAsync("texto=merma")).Should().Be(2);
        (await CuantosAsync("texto=%25")).Should().Be(0);
        (await CuantosAsync($"productoId={cajas}&tipo=Venta")).Should().Be(1);
        (await CuantosAsync($"hasta={Hoy.AddDays(-1):yyyy-MM-dd}")).Should().Be(0);

        var lista = (await c.GetFromJsonAsync<ListaResp>($"/inventario/documentos?tipo=Salida&texto=caj&almacenId={almacen}"))!.Documentos.Single();
        (lista.Numero, lista.Estado, lista.Articulos, lista.Usuario).Should().Be((salida.Numero, "Anulado", "Cajas", usuario));
        (await c.GetFromJsonAsync<ListaResp>("/inventario/documentos?estado=Registrado"))!.Documentos.Should().BeEmpty();
        var csv = Encoding.UTF8.GetString(await c.GetByteArrayAsync("/inventario/movimientos.csv"));
        csv.Should().Contain("Fecha;Movimiento;Código;Artículo").And.Contain($"Venta;CAJAS;Cajas;General;;;-2;").And.Contain("Anulación");
        (await PdfAsync(c, "/inventario/movimientos.pdf")).Should().Contain("Movimientos de almacén").And.Contain(factura.NumeroCompleto);
        (await PdfAsync(c, "/inventario/documentos/lista.pdf")).Should().Contain("Documentos de almacén").And.Contain(salida.Numero);
        Encoding.UTF8.GetString(await c.GetByteArrayAsync("/inventario/documentos/lista.csv")).Should().Contain(salida.Numero);
    }

    [Fact]
    public async Task Quien_solo_lee_ve_los_documentos_pero_no_los_hace_y_cada_empresa_ve_los_suyos()
    {
        var c = await EmpresaAsync();
        var (almacen, motivos) = (await AlmacenAsync(c), await MotivosAsync(c));
        var cajas = await ArticuloAsync(c, "Cajas");
        var documento = await LeerAsync<DocumentoResp>(GuardarAsync(c,
            new { Tipo = "Entrada", AlmacenId = almacen, MotivoId = motivos["INICIAL"], Lineas = new[] { new { ProductoId = cajas, Cantidad = 1m } }, Registrar = true }));

        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await otra.GetAsync($"/inventario/documentos/{documento.Id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await otra.GetFromJsonAsync<ListaResp>("/inventario/documentos"))!.Documentos.Should().BeEmpty();
        (await otra.GetFromJsonAsync<MovimientosResp>("/inventario/movimientos"))!.Movimientos.Should().BeEmpty();
        (await MotivosAsync(otra)).Values.Should().NotIntersectWith(motivos.Values);

        using var anonimo = _fabrica.CreateClient();
        anonimo.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "no");
        (await anonimo.GetAsync("/inventario/documentos")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);
    }
}
