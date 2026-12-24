using System.Net;
using System.Net.Http.Json;
using System.Text;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>V5a: presupuestos sin respuesta, líneas de pedido por servir y albaranes por facturar, con filtros, grupos, impresos y acciones sobre varios.</summary>
public sealed class DocumentosPendientesEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public DocumentosPendientesEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdDto(Guid Id);
    private sealed record DocumentoDto(Guid Id, string NumeroCompleto);
    private sealed record ProblemaDto(string? Codigo, string? Title);
    private sealed record TotalesDto(int Documentos, int Lineas, decimal Importe, decimal? Kilos, decimal? Cantidad, decimal? Disponible, decimal? PorRecibir);
    private sealed record GrupoDto<T>(string Nombre, Guid? Id, string? Unidad, TotalesDto Totales, List<T> Lineas);
    private sealed record CifraDto(string Situacion, int Documentos, decimal Importe);
    private sealed record InformeDto<T>(string Agrupacion, CifraDto Total, List<CifraDto> Situaciones, TotalesDto Totales, List<GrupoDto<T>> Grupos, bool HayMas)
    {
        public int De(string situacion) => Situaciones.Single(s => s.Situacion == situacion).Documentos;
    }

    private sealed record LineaDto(Guid PedidoId, string Pedido, string Cliente, string Descripcion, decimal Pedida, decimal Servida, decimal Pendiente, decimal? Disponible, decimal Falta, decimal Importe, decimal? Kilos);
    private sealed record PedidoPendienteDto(LineaDto Linea, string? Zona, int DiasDeRetraso, decimal PorRecibir, bool Servible);
    private sealed record AlbaranPendienteDto(Guid Id, string Numero, DateOnly Fecha, int Dias, string Cliente, string Pagador, string Situacion, int SinPrecio, DateOnly Plazo, decimal Base, decimal Importe);
    private sealed record PresupuestoPendienteDto(Guid Id, string Numero, string Cliente, string Situacion, int? DiasRestantes, int? DiasDesdeEnvio, decimal Importe);
    private sealed record EntregaDto(List<DocumentoDto> Pedidos);
    private sealed record PropuestaDto(List<EntregaDto> Entregas, List<DocumentoDto> Fuera);
    private sealed record PresupuestoDto(Guid Id, DateOnly Validez, CabeceraDto? Cabecera);
    private sealed record CabeceraDto(string? NotasInternas);
    private sealed record LineaPedidoDto(Guid Id);
    private sealed record PedidoDto(Guid Id, string NumeroCompleto, List<LineaPedidoDto> Lineas);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r)
    {
        r.IsSuccessStatusCode.Should().BeTrue("{0}", await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object datos) => (await LeerAsync<IdDto>(await c.PostAsJsonAsync(ruta, datos))).Id;

    private static async Task<InformeDto<T>> InformeAsync<T>(HttpClient c, string consulta) => await LeerAsync<InformeDto<T>>(await c.GetAsync($"/informes/documentos-pendientes/{consulta}"));

    private static Task<Guid> ClienteAsync(HttpClient c, string nombre, Guid? zona = null, bool particular = false) =>
        CrearAsync(c, "/clientes", new { Nombre = nombre, NifFiscal = Ayudas.GenerarNif(), ZonaRepartoId = zona, EsParticular = particular });

    private static Task<Guid> ArticuloAsync(HttpClient c, string nombre, string referencia, decimal? peso = null) =>
        CrearAsync(c, "/productos", new { Referencia = referencia, Nombre = nombre, PrecioUnitario = 2m, CodigoIva = "IVA4", Tipo = "Bien", ControlarStock = true, PesoNeto = peso });

    private static async Task<PedidoDto> PedidoAsync(HttpClient c, Guid cliente, Guid articulo, decimal cantidad, DateOnly? entrega, bool urgente = false)
    {
        var id = await CrearAsync(c, "/pedidos-venta", new
        {
            ClienteId = cliente, FechaEntrega = entrega, Urgente = urgente, Fecha = Ayudas.Hoy.AddDays(-10),
            Lineas = new[] { new { ProductoId = articulo, Cantidad = cantidad, PrecioUnitario = 2m, CodigoIva = "IVA4" } },
        });
        (await c.PostAsync($"/pedidos-venta/{id}/confirmar", null)).IsSuccessStatusCode.Should().BeTrue();
        return await LeerAsync<PedidoDto>(await c.GetAsync($"/pedidos-venta/{id}"));
    }

    private static string TextoDe(byte[] pdf)
    {
        using var documento = PdfDocument.Open(pdf);
        return string.Join(' ', documento.GetPages().SelectMany(p => p.GetWords()).Select(w => w.Text));
    }

    [Fact]
    public async Task Las_lineas_por_servir_reparten_las_existencias_por_orden_de_entrega_y_no_cambian_al_filtrar()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var hoy = Ayudas.Hoy;
        var almacen = await CrearAsync(c, "/inventario/almacenes", new { Codigo = "CEN", Nombre = "Central" });
        var norte = await CrearAsync(c, "/zonas-reparto", new { Codigo = "1", Nombre = "Ruta Norte" });
        var (primero, segundo) = (await ClienteAsync(c, "Bar Avenida", norte), await ClienteAsync(c, "Hotel Mirador"));
        var naranja = await ArticuloAsync(c, "Naranja de mesa", "NAR", peso: 1m);
        await LeerAsync<object>(await c.PostAsJsonAsync("/inventario/entrada", new { ProductoId = naranja, AlmacenId = almacen, Cantidad = 15m }));
        var tarde = await PedidoAsync(c, primero, naranja, 10m, hoy.AddDays(-3));
        var luego = await PedidoAsync(c, segundo, naranja, 8m, hoy.AddDays(5));
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Cítricos del Sur", NifFiscal = Ayudas.GenerarNif() });
        var compra = await CrearAsync(c, "/compras/pedidos", new { ProveedorId = proveedor, Lineas = new[] { new { ProductoId = naranja, Descripcion = "Naranja de mesa", Cantidad = 20m, PrecioUnitario = 1m, CodigoIva = "IVA4" } } });
        (await c.PostAsync($"/compras/pedidos/{compra}/confirmar", null)).IsSuccessStatusCode.Should().BeTrue();

        var todo = await InformeAsync<PedidoPendienteDto>(c, "pedidos");
        todo.Agrupacion.Should().Be("Cliente");
        todo.Grupos.Select(g => (g.Nombre, g.Id, g.Totales.Importe, g.Totales.Kilos)).Should().Equal(("Bar Avenida", (Guid?)primero, 20m, (decimal?)10m), ("Hotel Mirador", (Guid?)segundo, 16m, (decimal?)8m));
        var (suya, otra) = (todo.Grupos[0].Lineas.Single(), todo.Grupos[1].Lineas.Single());
        (suya.Linea.Disponible, suya.Linea.Falta, suya.DiasDeRetraso, suya.Servible, suya.Zona).Should().Be((10m, 0m, 3, true, "Ruta Norte"));
        (otra.Linea.Disponible, otra.Linea.Falta, otra.DiasDeRetraso, otra.Servible, otra.PorRecibir).Should().Be((5m, 3m, 0, false, 20m));
        (todo.De("ConRetraso"), todo.De("Servible"), todo.De("ConFalta"), todo.Total.Documentos).Should().Be((1, 1, 1, 2));

        // Al ver solo el segundo le siguen tocando las que deja el primero.
        var filtrado = await InformeAsync<PedidoPendienteDto>(c, $"pedidos?cliente={segundo}&situacion=ConFalta&agrupar=Articulo");
        var grupo = filtrado.Grupos.Single();
        (grupo.Nombre, grupo.Totales.Cantidad, grupo.Totales.Disponible, grupo.Totales.PorRecibir).Should().Be(("NAR · Naranja de mesa", 8m, 5m, 20m));

        (await InformeAsync<PedidoPendienteDto>(c, $"pedidos?zona={norte}")).Grupos.Single().Nombre.Should().Be("Bar Avenida");
        (await InformeAsync<PedidoPendienteDto>(c, $"pedidos?hasta={hoy:yyyy-MM-dd}&agrupar=Pedido")).Grupos.Single().Nombre.Should().Be($"{tarde.NumeroCompleto} · Bar Avenida");
        (await InformeAsync<PedidoPendienteDto>(c, "pedidos?texto=mirador&agrupar=Semana")).Grupos.Single().Nombre.Should().StartWith("Semana ");
        (await InformeAsync<PedidoPendienteDto>(c, "pedidos?agrupar=Entrega")).Grupos.Select(g => g.Nombre).Should().Equal($"{hoy.AddDays(-3):dd/MM/yyyy}", $"{hoy.AddDays(5):dd/MM/yyyy}");

        // En bloque, solo los elegidos: entra el de dentro de cinco días y no el atrasado.
        var propuesta = await LeerAsync<PropuestaDto>(await c.PostAsJsonAsync("/albaranes-venta/entregas/propuesta", new { Fecha = hoy, Pedidos = new[] { luego.Id } }));
        propuesta.Entregas.Single().Pedidos.Single().Id.Should().Be(luego.Id);

        // Servido en parte, queda el resto.
        await LeerAsync<object>(await c.PostAsJsonAsync($"/pedidos-venta/{luego.Id}/entregar", new { Lineas = new[] { new { LineaPedidoId = luego.Lineas[0].Id, Cantidad = 2m } } }));
        var resto = (await InformeAsync<PedidoPendienteDto>(c, $"pedidos?cliente={segundo}")).Grupos.Single().Lineas.Single().Linea;
        (resto.Pedida, resto.Servida, resto.Pendiente, resto.Importe).Should().Be((8m, 2m, 6m, 12m));
    }

    [Fact]
    public async Task Los_albaranes_por_facturar_dicen_su_plazo_y_los_que_estan_fuera_de_el()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var hoy = Ayudas.Hoy;
        var (empresa, particular) = (await ClienteAsync(c, "Hotel Mirador"), await ClienteAsync(c, "Ana Ruiz", particular: true));
        async Task<Guid> AlbaranAsync(Guid cliente, DateOnly fecha, decimal? precio) => await CrearAsync(c, "/albaranes-venta", new
        {
            ClienteId = cliente, Fecha = fecha, Lineas = new[] { new { Descripcion = "Servicio de reparto", Cantidad = 2m, PrecioUnitario = precio, CodigoIva = "IVA21", SinPrecio = precio is null } },
        });
        // De hace tres meses: fuera de plazo hoy sea el día que sea.
        var viejo = new DateOnly(hoy.Year, hoy.Month, 1).AddMonths(-3);
        var antiguo = await AlbaranAsync(empresa, viejo, 50m);
        var reciente = await AlbaranAsync(empresa, hoy, 30m);
        var sinPrecio = await AlbaranAsync(particular, hoy, null);

        var informe = await InformeAsync<AlbaranPendienteDto>(c, "albaranes");
        var lineas = informe.Grupos.SelectMany(g => g.Lineas).ToDictionary(a => a.Id);
        informe.Grupos.Select(g => g.Nombre).Should().Equal("Ana Ruiz", "Hotel Mirador");
        (lineas[antiguo].Situacion, lineas[antiguo].Plazo, lineas[antiguo].Importe).Should().Be(("FueraDePlazo", viejo.AddMonths(1).AddDays(14), 100m));
        (lineas[reciente].Situacion, lineas[reciente].Dias).Should().Be(("PorFacturar", 0));
        // A un particular, dentro del mismo mes.
        (lineas[sinPrecio].Situacion, lineas[sinPrecio].SinPrecio, lineas[sinPrecio].Plazo).Should().Be(("SinPrecio", 1, new DateOnly(hoy.Year, hoy.Month, 1).AddMonths(1).AddDays(-1)));
        (informe.De("FueraDePlazo"), informe.De("PorFacturar"), informe.De("SinPrecio"), informe.Total.Importe).Should().Be((1, 2, 1, 160m));

        (await InformeAsync<AlbaranPendienteDto>(c, "albaranes?situacion=FueraDePlazo&agrupar=Situacion")).Grupos.Single().Nombre.Should().Be("Fuera de plazo");
        (await InformeAsync<AlbaranPendienteDto>(c, "albaranes?agrupar=Mes")).Grupos.Should().HaveCount(2);

        // Facturado, deja de estar pendiente.
        await LeerAsync<object>(await c.PostAsJsonAsync("/albaranes-venta/facturar", new { AlbaranIds = new[] { antiguo } }));
        (await InformeAsync<AlbaranPendienteDto>(c, "albaranes")).De("FueraDePlazo").Should().Be(0);
    }

    [Fact]
    public async Task Los_presupuestos_se_siguen_por_su_validez_y_se_les_cambia_sin_perder_las_notas()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var hoy = Ayudas.Hoy;
        var cliente = await ClienteAsync(c, "Hotel Mirador");
        async Task<DocumentoDto> PresupuestoAsync(DateOnly fecha, DateOnly validez, decimal cantidad = 1m) => await LeerAsync<DocumentoDto>(await c.PostAsJsonAsync("/presupuestos", new
        {
            ClienteId = cliente, Fecha = fecha, Validez = validez, Cabecera = new { NotasInternas = "Llamar el lunes" },
            Lineas = new[] { new { Descripcion = "Reparto semanal", Cantidad = cantidad, PrecioUnitario = 100m, CodigoIva = "IVA21" } },
        }));
        var caducado = await PresupuestoAsync(hoy.AddDays(-40), hoy.AddDays(-10));
        var proximo = await PresupuestoAsync(hoy.AddDays(-20), hoy.AddDays(3));
        var enviado = await PresupuestoAsync(hoy.AddDays(-5), hoy.AddDays(25));
        var borrador = await PresupuestoAsync(hoy, hoy.AddDays(30));
        await LeerAsync<object>(await c.PostAsync($"/presupuestos/{enviado.Id}/enviado", null));
        var aMedias = await PresupuestoAsync(hoy, hoy.AddDays(30), 4m);
        var lineaOferta = (await LeerAsync<PedidoDto>(await c.GetAsync($"/presupuestos/{aMedias.Id}"))).Lineas[0].Id;
        await LeerAsync<object>(await c.PostAsJsonAsync("/pedidos-venta", new { ClienteId = cliente, Lineas = new[] { new { Cantidad = 1m, PresupuestoId = aMedias.Id, LineaPresupuestoId = lineaOferta } } }));

        var informe = await InformeAsync<PresupuestoPendienteDto>(c, "presupuestos");
        informe.Grupos.Select(g => g.Nombre).Should().Equal("Próximo a caducar", "Enviado", "Sin enviar", "Aceptado en parte", "Caducado");
        var suyos = informe.Grupos.SelectMany(g => g.Lineas).ToDictionary(p => p.Id);
        (suyos[caducado.Id].DiasRestantes, suyos[proximo.Id].DiasRestantes, suyos[enviado.Id].DiasDesdeEnvio, suyos[borrador.Id].DiasDesdeEnvio).Should().Be((-10, 3, 0, null));
        // De uno aceptado en parte cuenta lo que falta por pedir.
        (suyos[aMedias.Id].Situacion, suyos[aMedias.Id].Importe, suyos[aMedias.Id].DiasRestantes).Should().Be(("AceptadoEnParte", 300m, null));

        await LeerAsync<object>(await c.PutAsJsonAsync($"/presupuestos/{caducado.Id}/validez", new { Validez = hoy.AddDays(15) }));
        var cambiado = await LeerAsync<PresupuestoDto>(await c.GetAsync($"/presupuestos/{caducado.Id}"));
        (cambiado.Validez, cambiado.Cabecera?.NotasInternas).Should().Be((hoy.AddDays(15), "Llamar el lunes"));
        (await InformeAsync<PresupuestoPendienteDto>(c, "presupuestos?agrupar=Ninguna")).De("Caducado").Should().Be(0);

        // Varios en un solo PDF, en el orden en que se piden.
        var pdf = await c.PostAsJsonAsync("/presupuestos/impresion", new { Ids = new[] { proximo.Id, enviado.Id } });
        var texto = TextoDe(await pdf.Content.ReadAsByteArrayAsync());
        texto.IndexOf(proximo.NumeroCompleto, StringComparison.Ordinal).Should().BeInRange(0, texto.IndexOf(enviado.NumeroCompleto, StringComparison.Ordinal));
        pdf.Content.Headers.ContentDisposition!.FileName.Should().Contain("presupuestos-2.pdf");
        (await c.PostAsJsonAsync("/pedidos-venta/impresion", new { Ids = Array.Empty<Guid>() })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Se_imprime_y_se_exporta_lo_que_se_ve()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var hoy = Ayudas.Hoy;
        var cliente = await ClienteAsync(c, "Hotel Mirador");
        var articulo = await ArticuloAsync(c, "Naranja de mesa", "NAR");
        var pedidos = new[] { await PedidoAsync(c, cliente, articulo, 10m, hoy.AddDays(-2)), await PedidoAsync(c, cliente, articulo, 3m, null, urgente: true) };

        var pdf = await c.GetAsync("/informes/documentos-pendientes/pedidos/pdf?texto=mirador&situacion=ConFalta");
        pdf.Content.Headers.ContentDisposition!.FileNameStar.Should().Be($"pedidos-pendientes-{hoy:yyyyMMdd}.pdf");
        var texto = TextoDe(await pdf.Content.ReadAsByteArrayAsync());
        texto.Should().ContainAll("PEDIDOS PENDIENTES DE SERVIR", "Por cliente", "Existencias insuficientes", "«mirador»", pedidos[0].NumeroCompleto, "Total de Hotel Mirador", "2 pedidos", "26,00");
        TextoDe(await (await c.GetAsync("/informes/documentos-pendientes/pedidos/pdf?resumen=true")).Content.ReadAsByteArrayAsync()).Should().Contain("Hotel Mirador").And.NotContain(pedidos[0].NumeroCompleto);

        var csv = Encoding.UTF8.GetString(await (await c.GetAsync("/informes/documentos-pendientes/pedidos/csv")).Content.ReadAsByteArrayAsync()).Split("\r\n");
        csv[0].Should().Contain("Pedido;Fecha;Entrega;Días de retraso;Urgente");
        csv[1].Should().StartWith($"{pedidos[1].NumeroCompleto};").And.Contain(";Sí;").And.Contain(";NAR;Naranja de mesa;");
        foreach (var clase in new[] { "presupuestos", "albaranes" })
        {
            (await c.GetAsync($"/informes/documentos-pendientes/{clase}/pdf")).StatusCode.Should().Be(HttpStatusCode.OK);
            (await c.GetAsync($"/informes/documentos-pendientes/{clase}/csv")).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        var mal = await c.GetAsync("/informes/documentos-pendientes/presupuestos?agrupar=Articulo");
        (mal.StatusCode, (await mal.Content.ReadFromJsonAsync<ProblemaDto>())!.Codigo).Should().Be((HttpStatusCode.BadRequest, "informe.agrupacion"));
        (await c.GetAsync("/informes/documentos-pendientes/pedidos?desde=2026-02-01&hasta=2026-01-01")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var (ajeno, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await InformeAsync<PedidoPendienteDto>(ajeno, "pedidos")).Total.Documentos.Should().Be(0);
    }
}
