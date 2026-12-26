using AlxorCore.Documentos.Aplicacion;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using AlxorCore.Nucleo.Aplicacion;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>C8: pedidos de compra por recibir, albaranes por facturar con el cotejo de la 4009 y devoluciones por compensar, con filtros, grupos, impresos y reclamación de entregas.</summary>
public sealed class ComprasPendientesEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly FabricaApiPruebas _fabrica;

    public ComprasPendientesEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record TotalesDto(int Documentos, int Lineas, decimal Importe, decimal? Kilos, decimal? Cantidad);
    private sealed record GrupoDto<T>(string Nombre, Guid? Id, string? Unidad, TotalesDto Totales, List<T> Lineas);
    private sealed record CifraDto(string Situacion, int Documentos, decimal Importe);
    private sealed record InformeDto<T>(string Agrupacion, CifraDto Total, List<CifraDto> Situaciones, TotalesDto Totales, List<GrupoDto<T>> Grupos, bool HayMas)
    {
        public int De(string situacion) => Situaciones.Single(s => s.Situacion == situacion).Documentos;

        public List<T> Lineas => Grupos.SelectMany(g => g.Lineas).ToList();
    }

    private sealed record LineaDto(Guid PedidoId, string Pedido, DateOnly? FechaPrevista, int DiasDeRetraso, bool Enviado, string Proveedor, Guid LineaId, string? Codigo, string Descripcion, string? Unidad, decimal Pedida,
        decimal Recibida, decimal Facturada, decimal Pendiente, decimal PendienteBase, string? UnidadBase, decimal Importe, decimal? Kilos, DateOnly? Reclamado);
    private sealed record PedidoSuyoDto(Guid Id, string NumeroCompleto);
    private sealed record AlbaranDto(Guid Id, string Numero, int Dias, string? Referencia, List<PedidoSuyoDto> Pedidos, string Situacion, int SinPrecio, DateOnly Plazo, bool? Contabilizado, decimal EnCuenta, decimal Base, decimal Importe);
    private sealed record DevolucionDto(Guid Id, string Numero, DateOnly? FechaSalida, string Situacion, string Causa, string Articulos, decimal Total, decimal Importe);
    private sealed record CotejoDto(string Cuenta, decimal Saldo, decimal Albaranes, decimal PorRegularizar, int SinContabilizar, decimal ImporteSinContabilizar, decimal Diferencia);
    private sealed record PedidoDto(Guid Id, string NumeroCompleto, List<IdDto> Lineas);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static async Task<InformeDto<T>> InformeAsync<T>(HttpClient c, string consulta) => await LeerAsync<InformeDto<T>>(await c.GetAsync($"/informes/compras-pendientes/{consulta}"));

    private static async Task<CotejoDto?> CotejoAsync(HttpClient c)
    {
        var texto = await c.GetStringAsync("/informes/compras-pendientes/cotejo");
        return texto is "" or "null" ? null : JsonSerializer.Deserialize<CotejoDto>(texto, Json);
    }

    private static async Task<string> RechazoAsync(Task<HttpResponseMessage> peticion, HttpStatusCode estado)
    {
        var r = await peticion;
        r.StatusCode.Should().Be(estado, "{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString()!;
    }

    private static Task<Guid> ProveedorAsync(HttpClient c, string nombre, string? email = null, string? idioma = null) =>
        CrearAsync(c, "/proveedores", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), Email = email, Idioma = idioma });

    private static Task<Guid> ArticuloAsync(HttpClient c, string referencia, string nombre, decimal? peso = null) =>
        CrearAsync(c, "/productos", new { Referencia = referencia, Nombre = nombre, PrecioCompra = 2m, PrecioVenta = 3m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true, PesoNeto = peso });

    private static async Task<PedidoDto> PedidoAsync(HttpClient c, Guid proveedor, DateOnly? prevista, params (Guid Articulo, decimal Cantidad)[] lineas) => await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/compras/pedidos", new
    {
        ProveedorId = proveedor, Fecha = Ayudas.Hoy.AddDays(-20), FechaPrevista = prevista, Confirmar = true,
        Lineas = lineas.Select(l => new { ProductoId = l.Articulo, l.Cantidad, PrecioUnitario = 2m, CodigoIva = "IVA21" }),
    }));

    private static async Task<Guid> RecibirAsync(HttpClient c, PedidoDto pedido, decimal cantidad) =>
        await CrearAsync(c, $"/compras/pedidos/{pedido.Id}/recibir", new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = cantidad } } });

    private static string TextoDe(byte[] pdf)
    {
        using var documento = PdfDocument.Open(pdf);
        return string.Join(' ', documento.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
    }

    private sealed class CorreoDePrueba : IServicioCorreo
    {
        public List<MensajeCorreo> Mensajes { get; } = [];

        public Task EnviarAsync(MensajeCorreo mensaje, CancellationToken ct = default)
        {
            Mensajes.Add(mensaje);
            return Task.CompletedTask;
        }
    }

    private async Task<(HttpClient Cliente, CorreoDePrueba Correo)> ConCorreoAsync()
    {
        var (suyo, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var correo = new CorreoDePrueba();
        var c = _fabrica.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IServicioCorreo>(_ => correo))).CreateClient();
        c.DefaultRequestHeaders.Authorization = suyo.DefaultRequestHeaders.Authorization;
        return (c, correo);
    }

    // ------------------------------------------------------------------------- Por recibir

    [Fact]
    public async Task Lo_que_falta_por_recibir_va_por_linea_con_su_fecha_prevista_y_su_retraso()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var hoy = Ayudas.Hoy;
        await CrearAsync(c, "/inventario/almacenes", new { Codigo = "CEN", Nombre = "Central" });
        var (film, caja) = (await ArticuloAsync(c, "FILM", "Film estirable", 2.5m), await ArticuloAsync(c, "CAJA", "Caja de cartón"));
        var (plasticos, cartones) = (await ProveedorAsync(c, "Plásticos Marín SL"), await ProveedorAsync(c, "Cartones Levante SL"));
        var tarde = await PedidoAsync(c, plasticos, hoy.AddDays(-4), (film, 10m), (caja, 5m));
        await PedidoAsync(c, cartones, hoy.AddDays(6), (caja, 100m));
        var sinFecha = await PedidoAsync(c, cartones, null, (film, 1m));
        await RecibirAsync(c, tarde, 4m);
        await LeerAsync<object>(await c.PostAsJsonAsync($"/compras/pedidos/{tarde.Id}/marcar-enviado", new { Via = "Telefono" }));

        var todo = await InformeAsync<LineaDto>(c, "pedidos");
        todo.Agrupacion.Should().Be("Proveedor");
        todo.Grupos.Select(g => (g.Nombre, g.Id, g.Totales.Documentos, g.Totales.Importe)).Should().Equal(("Cartones Levante SL", (Guid?)cartones, 2, 202m), ("Plásticos Marín SL", (Guid?)plasticos, 1, 22m));
        var suya = todo.Lineas.Single(l => l.PedidoId == tarde.Id && l.Codigo == "FILM");
        (suya.Pedida, suya.Recibida, suya.Pendiente, suya.Importe, suya.Kilos, suya.DiasDeRetraso, suya.Enviado).Should().Be((10m, 4m, 6m, 12m, 15m, 4, true));
        (todo.De("ConRetraso"), todo.De("Prevista"), todo.De("SinFecha"), todo.De("SinEnviar"), todo.De("FacturadaSinRecibir"), todo.Total.Documentos).Should().Be((1, 1, 1, 2, 0, 3));

        (await InformeAsync<LineaDto>(c, "pedidos?situacion=SinFecha")).Lineas.Single().PedidoId.Should().Be(sinFecha.Id);
        var porArticulo = await InformeAsync<LineaDto>(c, "pedidos?agrupar=Articulo");
        porArticulo.Grupos.Select(g => (g.Nombre, g.Totales.Cantidad)).Should().Equal(("CAJA · Caja de cartón", 105m), ("FILM · Film estirable", 7m));
        (await InformeAsync<LineaDto>(c, $"pedidos?hasta={hoy:yyyy-MM-dd}&agrupar=Entrega&proveedor={plasticos}")).Grupos.Single().Nombre.Should().Be($"{hoy.AddDays(-4):dd/MM/yyyy}");
        (await InformeAsync<LineaDto>(c, "pedidos?texto=estirable&agrupar=Pedido")).Grupos.Should().HaveCount(2);
        (await InformeAsync<LineaDto>(c, "pedidos?agrupar=Comprador")).Grupos.Single().Nombre.Should().Be("Ana");
        (await RechazoAsync(c.GetAsync("/informes/compras-pendientes/pedidos?agrupar=Causa"), HttpStatusCode.BadRequest)).Should().NotBeEmpty();

        // Facturado entero antes de recibirlo, sigue pendiente y lo dice.
        await LeerAsync<object>(await c.PostAsJsonAsync($"/compras/pedidos/{sinFecha.Id}/facturar", new { CodigoIva = "IVA21" }));
        (await InformeAsync<LineaDto>(c, "pedidos?situacion=FacturadaSinRecibir")).Lineas.Single().Facturada.Should().Be(1m);
        // Cerrado lo pendiente, ya no se espera.
        await LeerAsync<object>(await c.PostAsJsonAsync($"/compras/pedidos/{tarde.Id}/cerrar-pendiente", new { Motivo = "Sin existencias del proveedor" }));
        (await InformeAsync<LineaDto>(c, "pedidos")).De("ConRetraso").Should().Be(0);

        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await InformeAsync<LineaDto>(otra, "pedidos")).Grupos.Should().BeEmpty();
    }

    [Fact]
    public async Task La_entrega_se_reclama_por_correo_con_lo_que_falta_y_queda_anotada()
    {
        var (c, correo) = await ConCorreoAsync();
        await CrearAsync(c, "/inventario/almacenes", new { Codigo = "CEN", Nombre = "Central" });
        var (film, caja) = (await ArticuloAsync(c, "FILM", "Film estirable"), await ArticuloAsync(c, "CAJA", "Caja de cartón"));
        var prevista = Ayudas.Hoy.AddDays(-4);
        var pedido = await PedidoAsync(c, await ProveedorAsync(c, "Plásticos Marín SL", "ventas@marin.es"), prevista, (film, 10m), (caja, 5m));
        await CrearAsync(c, $"/compras/pedidos/{pedido.Id}/recibir", new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 4m }, new { LineaPedidoId = pedido.Lineas[1].Id, Cantidad = 5m } } });
        (await InformeAsync<LineaDto>(c, "pedidos")).Lineas.Single().Reclamado.Should().BeNull();

        var reclamar = $"/compras/pedidos/{pedido.Id}/reclamar";
        (await LeerAsync<JsonElement>(await c.PostAsJsonAsync(reclamar, new { }))).GetProperty("reclamadoEn").GetDateTimeOffset().Should().BeCloseTo(DateTimeOffset.UtcNow, TimeSpan.FromMinutes(5));
        var mensaje = correo.Mensajes.Single();
        (mensaje.Para, mensaje.Asunto).Should().Be(("ventas@marin.es", $"Entrega pendiente del pedido {pedido.NumeroCompleto}"));
        mensaje.Cuerpo.Should().Contain($"Film estirable: 6 ud (fecha prevista: {prevista:dd/MM/yyyy})").And.NotContain("Caja de cartón");
        TextoDe(mensaje.Adjunto!).Should().Contain("Film estirable");
        (await InformeAsync<LineaDto>(c, "pedidos")).Lineas.Single().Reclamado.Should().Be(Ayudas.Hoy);

        // A uno de fuera, en su idioma.
        var frances = await PedidoAsync(c, await ProveedorAsync(c, "Emballages Lyon", "ventes@lyon.fr", "fr"), prevista, (film, 3m));
        await LeerAsync<object>(await c.PostAsJsonAsync($"/compras/pedidos/{frances.Id}/reclamar", new { }));
        correo.Mensajes[1].Asunto.Should().Be($"Livraison en attente de la commande {frances.NumeroCompleto}");
        correo.Mensajes[1].Cuerpo.Should().Contain("date prévue");

        // Con todo recibido no hay nada que reclamar.
        await RecibirAsync(c, pedido, 6m);
        (await RechazoAsync(c.PostAsJsonAsync(reclamar, new { }), HttpStatusCode.Conflict)).Should().Be("pedido.sin_pendiente");
        (await RechazoAsync(c.PostAsJsonAsync($"/compras/pedidos/{Guid.NewGuid()}/reclamar", new { }), HttpStatusCode.NotFound)).Should().Be("pedido.no_encontrado");
        correo.Mensajes.Should().HaveCount(2);
    }

    // ------------------------------------------------------------------------- Por facturar

    [Fact]
    public async Task Los_albaranes_por_facturar_dicen_su_plazo_lo_que_falta_y_de_que_pedido_son()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var hoy = Ayudas.Hoy;
        await CrearAsync(c, "/inventario/almacenes", new { Codigo = "CEN", Nombre = "Central" });
        var film = await ArticuloAsync(c, "FILM", "Film estirable");
        var proveedor = await ProveedorAsync(c, "Plásticos Marín SL");
        // De hace tres meses: fuera de plazo hoy sea el día que sea.
        var viejo = new DateOnly(hoy.Year, hoy.Month, 1).AddMonths(-3);
        async Task<Guid> AlbaranAsync(DateOnly fecha, string referencia, decimal? precio) => await CrearAsync(c, "/compras/albaranes", new
        {
            ProveedorId = proveedor, Fecha = fecha, Referencia = referencia, Lineas = new[] { new { ProductoId = film, Cantidad = 10m, PrecioUnitario = precio ?? 0m, SinPrecio = precio is null } },
        });
        var antiguo = await AlbaranAsync(viejo, "A-1", 3m);
        var sinPrecio = await AlbaranAsync(hoy, "A-2", null);
        var pedido = await PedidoAsync(c, proveedor, hoy, (film, 8m));
        await RecibirAsync(c, pedido, 8m);

        var informe = await InformeAsync<AlbaranDto>(c, "albaranes");
        var suyos = informe.Lineas.ToDictionary(a => a.Id);
        (suyos[antiguo].Situacion, suyos[antiguo].Plazo, suyos[antiguo].Importe, suyos[antiguo].Referencia, suyos[antiguo].Contabilizado).Should().Be(("FueraDePlazo", viejo.AddMonths(1).AddDays(14), 30m, "A-1", null));
        (suyos[sinPrecio].Situacion, suyos[sinPrecio].SinPrecio).Should().Be(("SinPrecio", 1));
        informe.Lineas.Single(a => a.Id != antiguo && a.Id != sinPrecio).Pedidos.Single().NumeroCompleto.Should().Be(pedido.NumeroCompleto);
        (informe.De("FueraDePlazo"), informe.De("PorFacturar"), informe.De("SinPrecio"), informe.Total.Importe).Should().Be((1, 2, 1, 46m));
        informe.Situaciones.Select(s => s.Situacion).Should().NotContain("SinContabilizar", "la empresa no contabiliza los albaranes");
        (await CotejoAsync(c)).Should().BeNull();
        (await InformeAsync<AlbaranDto>(c, "albaranes?texto=A-1")).Lineas.Single().Id.Should().Be(antiguo);
        (await InformeAsync<AlbaranDto>(c, "albaranes?agrupar=Situacion&situacion=FueraDePlazo")).Grupos.Single().Nombre.Should().Be("Fuera de plazo");

        await LeerAsync<object>(await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { CodigoIva = "IVA21" }));
        (await InformeAsync<AlbaranDto>(c, "albaranes")).Lineas.Select(a => a.Id).Should().BeEquivalentTo([antiguo, sinPrecio]);
    }

    [Fact]
    public async Task El_cotejo_compara_la_cuenta_4009_con_los_albaranes_por_facturar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await LeerAsync<object>(await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" }));
        await LeerAsync<object>(await c.PutAsJsonAsync("/contabilidad/contabilizacion-automatica", new { Automatica = true }));
        var film = await CrearAsync(c, "/productos", new { Referencia = "FILM", Nombre = "Film estirable", PrecioCompra = 2m, PrecioVenta = 3m, CodigoIva = "IVA21" });
        var proveedor = await ProveedorAsync(c, "Plásticos Marín SL");
        // Uno recibido antes de empezar a contabilizar los albaranes.
        await RecibirAsync(c, await PedidoAsync(c, proveedor, null, (film, 5m)), 5m);
        await LeerAsync<object>(await c.PutAsJsonAsync("/contabilidad/contabilizar-albaranes", new { Contabilizar = true }));
        var pedido = await PedidoAsync(c, proveedor, null, (film, 100m));
        await RecibirAsync(c, pedido, 60m);

        var cotejo = (await CotejoAsync(c))!;
        (cotejo.Cuenta, cotejo.Saldo, cotejo.Albaranes, cotejo.PorRegularizar, cotejo.Diferencia).Should().Be(("4009", 120m, 120m, 0m, 0m));
        (cotejo.SinContabilizar, cotejo.ImporteSinContabilizar).Should().Be((1, 10m));
        var informe = await InformeAsync<AlbaranDto>(c, "albaranes");
        informe.De("SinContabilizar").Should().Be(1);
        informe.Lineas.Select(a => (a.Contabilizado, a.EnCuenta)).Should().BeEquivalentTo(new[] { ((bool?)true, 120m), ((bool?)false, 0m) });

        // Un asiento manual en la cuenta se ve como diferencia; al facturar, los dos lados bajan a la vez.
        await LeerAsync<object>(await c.PostAsJsonAsync("/contabilidad/asientos", new
        {
            Fecha = Ayudas.Hoy, Concepto = "Ajuste", Lineas = new[] { new { CuentaCodigo = "629", Debe = 7m, Haber = 0m }, new { CuentaCodigo = "4009", Debe = 0m, Haber = 7m } },
        }));
        (await CotejoAsync(c))!.Diferencia.Should().Be(7m);
        await LeerAsync<object>(await c.PostAsJsonAsync($"/compras/pedidos/{pedido.Id}/facturar", new { CodigoIva = "IVA21" }));
        cotejo = (await CotejoAsync(c))!;
        (cotejo.Saldo, cotejo.Albaranes, cotejo.PorRegularizar, cotejo.Diferencia).Should().Be((7m, 0m, 0m, 7m));
    }

    // ------------------------------------------------------------------------- Devoluciones, impresos y permisos

    [Fact]
    public async Task Las_devoluciones_siguen_pendientes_hasta_que_el_proveedor_las_compensa()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, "/inventario/almacenes", new { Codigo = "CEN", Nombre = "Central" });
        var film = await ArticuloAsync(c, "FILM", "Film estirable");
        var proveedor = await ProveedorAsync(c, "Plásticos Marín SL");
        var albaran = await LeerAsync<PedidoDto>(await c.PostAsJsonAsync("/compras/albaranes", new { ProveedorId = proveedor, Lineas = new[] { new { ProductoId = film, Cantidad = 10m, PrecioUnitario = 3m } } }));
        async Task<Guid> DevolverAsync(decimal cantidad, bool enviar, string compensacion) => await CrearAsync(c, "/compras/devoluciones", new
        {
            ProveedorId = proveedor, Causa = "Defectuosa", Compensacion = compensacion, Enviar = enviar, Lineas = new[] { new { LineaAlbaranId = albaran.Lineas[0].Id, Cantidad = cantidad } },
        });
        var preparada = await DevolverAsync(1m, false, "Abono");
        var porReponer = await DevolverAsync(2m, true, "Reposicion");

        var informe = await InformeAsync<DevolucionDto>(c, "devoluciones");
        var suyas = informe.Lineas.ToDictionary(d => d.Id);
        (suyas[preparada].Situacion, suyas[preparada].FechaSalida).Should().Be(("PorEnviar", null));
        (suyas[porReponer].Situacion, suyas[porReponer].FechaSalida, suyas[porReponer].Importe).Should().Be(("PorReponer", (DateOnly?)Ayudas.Hoy, 6m));
        suyas[porReponer].Articulos.Should().Contain("Film estirable");
        (informe.De("PorEnviar"), informe.De("PorReponer"), informe.De("PorAbonar")).Should().Be((1, 1, 0));
        (await InformeAsync<DevolucionDto>(c, "devoluciones?agrupar=Causa")).Grupos.Should().ContainSingle();
    }

    [Fact]
    public async Task Se_imprime_y_se_exporta_lo_que_se_ve()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var hoy = Ayudas.Hoy;
        await CrearAsync(c, "/inventario/almacenes", new { Codigo = "CEN", Nombre = "Central" });
        var film = await ArticuloAsync(c, "FILM", "Film estirable");
        var proveedor = await ProveedorAsync(c, "Plásticos Marín SL");
        var pedidos = new[] { await PedidoAsync(c, proveedor, hoy.AddDays(-2), (film, 10m)), await PedidoAsync(c, proveedor, hoy.AddDays(4), (film, 3m)) };
        await RecibirAsync(c, pedidos[0], 1m);

        var pdf = await c.GetAsync($"/informes/compras-pendientes/pedidos/pdf?proveedor={proveedor}&situacion=ConRetraso");
        pdf.Content.Headers.ContentDisposition!.FileNameStar.Should().Be($"pedidos-compra-pendientes-{hoy:yyyyMMdd}.pdf");
        var texto = TextoDe(await pdf.Content.ReadAsByteArrayAsync());
        texto.Should().Contain("PEDIDOS DE COMPRA PENDIENTES DE RECIBIR").And.Contain("Con retraso").And.Contain("Proveedor: Plásticos Marín SL").And.Contain(pedidos[0].NumeroCompleto).And.NotContain(pedidos[1].NumeroCompleto);
        TextoDe(await c.GetByteArrayAsync("/informes/compras-pendientes/albaranes/pdf?resumen=true")).Should().Contain("ALBARANES DE COMPRA").And.Contain("PENDIENTES DE FACTURAR").And.Contain("Plásticos Marín SL 1 2,00").And.NotContain("Contabilizado");
        TextoDe(await c.GetByteArrayAsync("/informes/compras-pendientes/devoluciones/pdf")).Should().Contain("DEVOLUCIONES");

        var csv = Encoding.UTF8.GetString(await c.GetByteArrayAsync("/informes/compras-pendientes/pedidos/csv")).Split('\n', StringSplitOptions.RemoveEmptyEntries);
        csv[0].Should().Contain("Fecha prevista;Días de retraso");
        csv.Should().HaveCount(3);
        Encoding.UTF8.GetString(await c.GetByteArrayAsync("/informes/compras-pendientes/albaranes/csv")).Should().NotContain("Contabilizado");
        (await c.GetAsync("/informes/compras-pendientes/devoluciones/csv")).StatusCode.Should().Be(HttpStatusCode.OK);
    }
}
