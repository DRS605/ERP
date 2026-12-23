using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// AL1: la ficha del almacén y de sus ubicaciones, el principal de cada empresa, los bloqueos y la cuarentena respetados por
/// ventas, reservas, preparación y recepciones, el alta en serie, las bajas y las etiquetas.
/// </summary>
public sealed class AlmacenesEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AlmacenesEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record ErrorResp(string Codigo, string Title);
    private sealed record DireccionResp(string Calle, string CodigoPostal, string Poblacion, string Provincia, string Pais);
    private sealed record AlmacenResp(Guid Id, string Codigo, string Nombre, bool Activo, bool EsCompartido, string Tipo, Guid? ClienteId, string? Depositario, string? Matricula, bool SirveVentas,
        DireccionResp Direccion, string? Responsable, string? Telefono, string? Email, string? Horario, Guid? UbicacionEntradaId, Guid? CentroCosteId, string? Observaciones,
        bool Bloqueado, string? MotivoBloqueo, DateOnly? BloqueadoDesde, bool EsPrincipal, bool EsPropio, int Ubicaciones, int Articulos);
    private sealed record UbicacionResp(Guid Id, Guid AlmacenId, string Codigo, string Nombre, string Tipo, string? Zona, string? Pasillo, string? Estanteria, string? Altura, string? Hueco,
        int? OrdenPicking, decimal? CargaMaximaKg, decimal? VolumenM3, string? Observaciones, bool Activa, bool Bloqueada, string? MotivoBloqueo);
    private sealed record OcupadaResp(UbicacionResp Ubicacion, int Articulos, decimal Kilos, decimal Metros, bool Sobrecargada);
    private sealed record ContenidoResp(Guid ProductoId, string? Referencia, string Articulo, string? Ubicacion, string? Lote, decimal Cantidad, string? Retenido);
    private sealed record SerieResp(List<string> Nuevas, List<string> Existentes, bool Aplicada);
    private sealed record PorAlmacenResp(Guid AlmacenId, decimal Fisico, decimal Disponible, decimal NoServible);
    private sealed record DisponibilidadResp(decimal FisicoTotal, decimal DisponibleTotal, List<PorAlmacenResp> PorAlmacen);
    private sealed record LineaPlanResp(string? UbicacionCodigo, decimal Cantidad);
    private sealed record PlanResp(decimal Asignado, decimal Falta, decimal Retenido, decimal FueraDeVentas, List<LineaPlanResp> Lineas);
    private sealed record LineaResp(Guid Id);
    private sealed record PedidoResp(Guid Id, List<LineaResp> Lineas);
    private sealed record CosteResp(Guid? CentroCosteId);
    private sealed record BajaResp(bool Eliminado);

    private static async Task<T> LeerAsync<T>(Task<HttpResponseMessage> peticion)
    {
        var r = await peticion;
        r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<ErrorResp> ErrorAsync(Task<HttpResponseMessage> peticion, HttpStatusCode estado = HttpStatusCode.BadRequest)
    {
        var r = await peticion;
        r.StatusCode.Should().Be(estado, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ErrorResp>())!;
    }

    private static Task<HttpResponseMessage> PostAsync(HttpClient c, string ruta, object? cuerpo = null) => c.PostAsJsonAsync(ruta, cuerpo ?? new { });

    private static async Task<Guid> AlmacenAsync(HttpClient c, string codigo, string tipo = "Propio", bool sirveVentas = true) =>
        (await LeerAsync<IdResp>(PostAsync(c, "/inventario/almacenes", new { Codigo = codigo, Nombre = $"Almacén {codigo}", Tipo = tipo, SirveVentas = sirveVentas }))).Id;

    private static async Task<Guid> UbicacionAsync(HttpClient c, Guid almacen, string codigo, string tipo = "Almacenaje", int? orden = null) =>
        (await LeerAsync<IdResp>(PostAsync(c, "/inventario/ubicaciones", new { AlmacenId = almacen, Codigo = codigo, Tipo = tipo, OrdenPicking = orden }))).Id;

    private static async Task<Guid> ArticuloAsync(HttpClient c, string codigo, object? datos = null) =>
        (await LeerAsync<IdResp>(PostAsync(c, "/productos", datos ?? new { Referencia = codigo, Nombre = codigo, PrecioUnitario = 2m, CodigoIva = "IVA10", Tipo = "Bien", ControlarStock = true }))).Id;

    private static Task<HttpResponseMessage> EntrarAsync(HttpClient c, Guid articulo, Guid almacen, decimal cantidad, Guid? ubicacion = null) =>
        PostAsync(c, "/inventario/entrada", new { ProductoId = articulo, AlmacenId = almacen, Cantidad = cantidad, UbicacionId = ubicacion });

    private static Task<AlmacenResp> VerAsync(HttpClient c, Guid id) => c.GetFromJsonAsync<AlmacenResp>($"/inventario/almacenes/{id}")!;

    private static async Task SeleccionarAsync(HttpClient c, Guid empresa) =>
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", (await LeerAsync<JsonElement>(PostAsync(c, $"/empresas/{empresa}/seleccionar"))).GetProperty("token").GetString());

    private static async Task<Guid> HermanaAsync(HttpClient c, string nombre)
    {
        var grupo = (await c.GetFromJsonAsync<IdResp>("/grupos/actual"))!.Id;
        return (await LeerAsync<IdResp>(PostAsync(c, "/empresas", new { Nif = Ayudas.GenerarNif(), RazonSocial = nombre, GrupoId = grupo }))).Id;
    }

    [Fact]
    public async Task La_ficha_guarda_todo_y_al_modificar_solo_cambia_lo_que_se_envia()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = (await LeerAsync<IdResp>(PostAsync(c, "/clientes", new { Nombre = "Frutas del Sur SL", NifFiscal = "B12345674" }))).Id;
        var centro = await Ayudas.CrearCentroAsync(c);

        var creado = await LeerAsync<AlmacenResp>(PostAsync(c, "/inventario/almacenes", new
        {
            Codigo = " DEP ", Nombre = "Depósito en Frutas del Sur", Tipo = "Deposito", ClienteId = cliente, Matricula = "1234BBC", Responsable = "Encargado de turno", Telefono = "950123456",
            Email = "deposito@ejemplo.es", Horario = "L-V 8:00-14:00", CentroCosteId = centro, Observaciones = "Llamar antes de ir",
            Direccion = new { Calle = "Calle Mayor 1", CodigoPostal = "04001", Poblacion = "Almería" },
        }));

        (creado.Codigo, creado.Tipo, creado.Depositario, creado.Matricula, creado.CentroCosteId, creado.EsPropio, creado.Activo).Should()
            .Be(("DEP", "Deposito", "Frutas del Sur SL", null, centro, true, true), "la matrícula es de los móviles");
        creado.Direccion.Should().Be(new DireccionResp("Calle Mayor 1", "04001", "Almería", "Almería", "ES"));

        var cambiado = await LeerAsync<AlmacenResp>(c.PutAsJsonAsync($"/inventario/almacenes/{creado.Id}", new { Nombre = "Depósito Sur" }));
        cambiado.Should().Be(creado with { Nombre = "Depósito Sur" });
        (await VerAsync(c, creado.Id)).Should().Be(cambiado);
        (await c.GetFromJsonAsync<List<AlmacenResp>>("/inventario/almacenes"))!.Should().ContainSingle().Which.Depositario.Should().Be("Frutas del Sur SL");

        (await ErrorAsync(c.PutAsJsonAsync($"/inventario/almacenes/{creado.Id}", new { ClienteId = Guid.NewGuid() }))).Codigo.Should().Be("almacen.depositario");
        (await ErrorAsync(c.PutAsJsonAsync($"/inventario/almacenes/{creado.Id}", new { Direccion = new { CodigoPostal = "99001" } }))).Codigo.Should().Be("direccion.cp_invalido");
        (await ErrorAsync(c.PutAsJsonAsync($"/inventario/almacenes/{creado.Id}", new { CentroCosteId = Guid.NewGuid() }))).Codigo.Should().StartWith("centro");
        (await ErrorAsync(c.PutAsJsonAsync($"/inventario/almacenes/{creado.Id}", new { Tipo = "Inventado" }))).Codigo.Should().Be("peticion.json_invalido");
        (await ErrorAsync(PostAsync(c, "/inventario/almacenes", new { Codigo = "dep", Nombre = "Otro" }), HttpStatusCode.Conflict)).Codigo.Should().Be("almacen.codigo_repetido");
        (await ErrorAsync(c.GetAsync(new Uri($"/inventario/almacenes/{Guid.NewGuid()}", UriKind.Relative)), HttpStatusCode.NotFound)).Codigo.Should().Be("almacen.no_encontrado");
    }

    [Fact]
    public async Task El_codigo_es_unico_en_el_grupo_aunque_el_almacen_de_la_otra_empresa_no_se_vea()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var hermana = await HermanaAsync(c, "Hermana de códigos SL");
        await AlmacenAsync(c, "CEN");

        await SeleccionarAsync(c, hermana);
        (await ErrorAsync(PostAsync(c, "/inventario/almacenes", new { Codigo = "CEN", Nombre = "Central" }), HttpStatusCode.Conflict)).Codigo.Should().Be("almacen.codigo_repetido");

        // El general que se crea solo la primera vez que hace falta no choca con el de la hermana.
        async Task RecibirSinAlmacenAsync()
        {
            var articulo = await ArticuloAsync(c, $"ART-{Guid.NewGuid():N}"[..12]);
            var proveedor = (await LeerAsync<IdResp>(PostAsync(c, "/proveedores", new { Nombre = "Suministros SL" }))).Id;
            var pedido = await LeerAsync<PedidoResp>(PostAsync(c, "/compras/pedidos", new { ProveedorId = proveedor, Lineas = new[] { new { ProductoId = articulo, Descripcion = "Tornillos", Cantidad = 5m, PrecioUnitario = 1m } } }));
            await LeerAsync<object>(PostAsync(c, $"/compras/pedidos/{pedido.Id}/confirmar"));
            await LeerAsync<object>(PostAsync(c, $"/compras/pedidos/{pedido.Id}/recibir", new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 5m } } }));
            (await c.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{articulo}"))!.FisicoTotal.Should().Be(5m);
        }

        await RecibirSinAlmacenAsync();
        await SeleccionarAsync(c, await HermanaAsync(c, "Otra hermana SL"));
        await RecibirSinAlmacenAsync();
        await SeleccionarAsync(c, empresa);
        (await c.GetFromJsonAsync<List<AlmacenResp>>("/inventario/almacenes"))!.Should().ContainSingle(a => a.Codigo == "CEN" && a.EsPrincipal);
    }

    [Fact]
    public async Task El_principal_es_el_que_elige_la_empresa_y_no_se_puede_bloquear_ni_dar_de_baja()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (furgoneta, central, tienda, camino) = (await AlmacenAsync(c, "A-FURGO", "Movil"), await AlmacenAsync(c, "CENTRAL"), await AlmacenAsync(c, "TIENDA"), await AlmacenAsync(c, "A-CAMINO", "Transito"));

        (await VerAsync(c, central)).EsPrincipal.Should().BeTrue("sin elegirlo, un local va antes que una furgoneta");
        (await LeerAsync<AlmacenResp>(c.PutAsJsonAsync($"/inventario/almacenes/{tienda}/principal", new { }))).EsPrincipal.Should().BeTrue();
        (await c.GetFromJsonAsync<List<AlmacenResp>>("/inventario/almacenes"))!.Where(a => a.EsPrincipal).Should().ContainSingle(a => a.Id == tienda);
        (await ErrorAsync(c.PutAsJsonAsync($"/inventario/almacenes/{camino}/principal", new { }))).Codigo.Should().Be("almacen.no_puede_ser_principal");

        (await ErrorAsync(PostAsync(c, $"/inventario/almacenes/{tienda}/bloquear", new { Motivo = "Obras" }), HttpStatusCode.Conflict)).Codigo.Should().Be("almacen.es_principal");
        (await ErrorAsync(PostAsync(c, $"/inventario/almacenes/{tienda}/baja"), HttpStatusCode.Conflict)).Codigo.Should().Be("almacen.es_principal");
        (await ErrorAsync(c.PutAsJsonAsync($"/inventario/almacenes/{tienda}", new { Tipo = "Transito" }), HttpStatusCode.Conflict)).Codigo.Should().Be("almacen.es_principal");

        // Con otro de principal ya se puede.
        await LeerAsync<AlmacenResp>(c.PutAsJsonAsync($"/inventario/almacenes/{furgoneta}/principal", new { }));
        (await LeerAsync<AlmacenResp>(PostAsync(c, $"/inventario/almacenes/{tienda}/baja"))).Activo.Should().BeFalse();
        (await LeerAsync<AlmacenResp>(PostAsync(c, $"/inventario/almacenes/{tienda}/reactivar"))).Activo.Should().BeTrue();
    }

    [Fact]
    public async Task De_un_almacen_bloqueado_no_se_sirve_ni_se_reserva_ni_entra_nada_pero_a_mano_se_saca()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (central, tienda) = (await AlmacenAsync(c, "CENTRAL"), await AlmacenAsync(c, "TIENDA"));
        var zumo = await ArticuloAsync(c, "ZUMO");
        await LeerAsync<object>(EntrarAsync(c, zumo, central, 10m));
        await LeerAsync<object>(EntrarAsync(c, zumo, tienda, 6m));

        (await ErrorAsync(PostAsync(c, $"/inventario/almacenes/{tienda}/bloquear", new { Motivo = " " }))).Codigo.Should().Be("almacen.motivo_vacio");
        var bloqueado = await LeerAsync<AlmacenResp>(PostAsync(c, $"/inventario/almacenes/{tienda}/bloquear", new { Motivo = "Inspección" }));
        (bloqueado.Bloqueado, bloqueado.MotivoBloqueo, bloqueado.BloqueadoDesde).Should().Be((true, "Inspección", Ayudas.Hoy));

        var hay = (await c.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{zumo}"))!;
        (hay.FisicoTotal, hay.DisponibleTotal).Should().Be((16m, 10m));
        hay.PorAlmacen.Single(a => a.AlmacenId == tienda).Should().Be(new PorAlmacenResp(tienda, 6m, 0m, 6m));
        (await c.GetFromJsonAsync<PlanResp>($"/inventario/picking/plan?productoId={zumo}&almacenId={tienda}&cantidad=5"))!.Should().BeEquivalentTo(new { Asignado = 0m, Falta = 5m, Retenido = 6m });

        (await ErrorAsync(EntrarAsync(c, zumo, tienda, 1m))).Should().Be(new ErrorResp("almacen.bloqueado", "El almacén Almacén TIENDA está bloqueado (Inspección): no puede entrar nada en él."));
        (await ErrorAsync(PostAsync(c, "/inventario/traspaso", new { ProductoId = zumo, Cantidad = 1m, AlmacenOrigenId = central, AlmacenDestinoId = tienda }))).Codigo.Should().Be("almacen.bloqueado");
        await ErrorAsync(PostAsync(c, "/inventario/reservas", new { ProductoId = zumo, AlmacenId = tienda, Cantidad = 1m }));

        // La factura y el pedido no se hacen de él.
        var cliente = (await LeerAsync<IdResp>(PostAsync(c, "/clientes", new { Nombre = "Frutas del Sur SL", NifFiscal = "B12345674" }))).Id;
        var lineas = new[] { new { ProductoId = zumo, Descripcion = "Zumo", Cantidad = 12m, PrecioUnitario = 2m, CodigoIva = "IVA10" } };
        (await ErrorAsync(PostAsync(c, "/facturas", new { ClienteId = cliente, AlmacenId = tienda, Lineas = lineas }))).Codigo.Should().Be("almacen.bloqueado");
        (await ErrorAsync(PostAsync(c, "/pedidos-venta", new { ClienteId = cliente, AlmacenId = tienda, Lineas = lineas }))).Codigo.Should().Be("almacen.bloqueado");

        // A mano sí se saca, se traspasa y se recuenta.
        await LeerAsync<object>(PostAsync(c, "/inventario/salida", new { ProductoId = zumo, AlmacenId = tienda, Cantidad = 1m }));
        (await PostAsync(c, "/inventario/traspaso", new { ProductoId = zumo, Cantidad = 2m, AlmacenOrigenId = tienda, AlmacenDestinoId = central })).IsSuccessStatusCode.Should().BeTrue();
        await LeerAsync<object>(PostAsync(c, "/inventario/recuentos", new { AlmacenId = tienda }));

        (await LeerAsync<AlmacenResp>(PostAsync(c, $"/inventario/almacenes/{tienda}/desbloquear"))).MotivoBloqueo.Should().BeNull();
        (await c.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{zumo}"))!.DisponibleTotal.Should().Be(15m);
        await LeerAsync<object>(PostAsync(c, "/facturas", new { ClienteId = cliente, AlmacenId = tienda, Lineas = lineas }));
    }

    [Fact]
    public async Task Un_taller_no_sirve_ventas_pero_gasta_lo_suyo_y_lo_carga_a_su_centro()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await AlmacenAsync(c, "CENTRAL");
        var taller = await AlmacenAsync(c, "TALLER", sirveVentas: false);
        var (delTaller, delArticulo) = (await Ayudas.CrearCentroAsync(c), await Ayudas.CrearCentroAsync(c, "CC02", "Oficina"));
        await LeerAsync<AlmacenResp>(c.PutAsJsonAsync($"/inventario/almacenes/{taller}", new { CentroCosteId = delTaller }));
        var (tornillo, folio) = (await ArticuloAsync(c, "TORNILLO"), await ArticuloAsync(c, "FOLIO", new { Referencia = "FOLIO", Nombre = "Folio", PrecioUnitario = 2m, CodigoIva = "IVA21", Tipo = "Bien", ControlarStock = true }));
        await LeerAsync<object>(c.PutAsJsonAsync($"/productos/{folio}/cuentas", new { CentroCosteId = delArticulo }));
        await LeerAsync<object>(EntrarAsync(c, tornillo, taller, 20m));
        await LeerAsync<object>(EntrarAsync(c, folio, taller, 20m));

        (await c.GetFromJsonAsync<DisponibilidadResp>($"/inventario/disponibilidad/{tornillo}"))!.Should().BeEquivalentTo(new { FisicoTotal = 20m, DisponibleTotal = 0m });
        var cliente = (await LeerAsync<IdResp>(PostAsync(c, "/clientes", new { Nombre = "Frutas del Sur SL", NifFiscal = "B12345674" }))).Id;
        (await ErrorAsync(PostAsync(c, "/facturas", new { ClienteId = cliente, AlmacenId = taller, Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 1m, PrecioUnitario = 2m, CodigoIva = "IVA21" } } })))
            .Codigo.Should().Be("almacen.no_sirve_ventas");

        (await c.GetFromJsonAsync<CosteResp>($"/inventario/coste/{tornillo}?almacenId={taller}"))!.CentroCosteId.Should().Be(delTaller);
        (await LeerAsync<CosteResp>(PostAsync(c, "/inventario/consumo", new { ProductoId = tornillo, AlmacenId = taller, Cantidad = 3m }))).CentroCosteId.Should().Be(delTaller);
        (await LeerAsync<CosteResp>(PostAsync(c, "/inventario/consumo", new { ProductoId = folio, AlmacenId = taller, Cantidad = 3m }))).CentroCosteId.Should().Be(delArticulo, "manda el del artículo");
    }

    [Fact]
    public async Task Lo_que_esta_en_cuarentena_o_en_una_ubicacion_bloqueada_no_se_prepara_y_se_empieza_por_las_de_preparacion()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var central = await AlmacenAsync(c, "CENTRAL");
        var zumo = await ArticuloAsync(c, "ZUMO");
        var (reserva, cuarentena, rota) = (await UbicacionAsync(c, central, "A-01"), await UbicacionAsync(c, central, "C-01", "Cuarentena"), await UbicacionAsync(c, central, "R-01"));
        var (segunda, primera) = (await UbicacionAsync(c, central, "P-01", "Picking", 2), await UbicacionAsync(c, central, "P-02", "Picking", 1));
        foreach (var u in new[] { reserva, cuarentena, rota, segunda, primera })
        {
            await LeerAsync<object>(EntrarAsync(c, zumo, central, 10m, u));
        }

        await LeerAsync<object>(PostAsync(c, "/inventario/ubicaciones/acciones", new { Ubicaciones = new[] { rota }, Accion = "Bloquear", Motivo = "Estante roto" }));

        var plan = (await c.GetFromJsonAsync<PlanResp>($"/inventario/picking/plan?productoId={zumo}&almacenId={central}&cantidad=40"))!;
        plan.Lineas.Should().Equal(new LineaPlanResp("P-02", 10m), new LineaPlanResp("P-01", 10m), new LineaPlanResp("A-01", 10m));
        (plan.Falta, plan.Retenido).Should().Be((10m, 20m));
        (await ErrorAsync(EntrarAsync(c, zumo, central, 1m, rota))).Codigo.Should().Be("ubicacion.bloqueada");
        await LeerAsync<object>(EntrarAsync(c, zumo, central, 1m, cuarentena));

        var contenido = (await c.GetFromJsonAsync<List<ContenidoResp>>($"/inventario/almacenes/{central}/contenido"))!;
        contenido.Where(x => x.Retenido is not null).Select(x => (x.Ubicacion, x.Cantidad, x.Retenido)).Should()
            .Equal(("C-01", 11m, "la ubicación C-01 es de cuarentena"), ("R-01", 10m, "la ubicación R-01 está bloqueada (Estante roto)"));
        (await c.GetFromJsonAsync<List<ContenidoResp>>($"/inventario/almacenes/{central}/contenido?ubicacionId={reserva}"))!.Should().ContainSingle().Which.Articulo.Should().Be("ZUMO");
    }

    [Fact]
    public async Task Con_existencias_o_ya_usado_no_se_elimina_ni_se_da_de_baja_y_sin_usar_si()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await AlmacenAsync(c, "CENTRAL");
        var tienda = await AlmacenAsync(c, "TIENDA");
        var (llena, vacia) = (await UbicacionAsync(c, tienda, "A-01"), await UbicacionAsync(c, tienda, "A-02"));
        await LeerAsync<AlmacenResp>(c.PutAsJsonAsync($"/inventario/almacenes/{tienda}", new { UbicacionEntradaId = vacia }));
        var zumo = await ArticuloAsync(c, "ZUMO");
        await LeerAsync<object>(EntrarAsync(c, zumo, tienda, 5m, llena));

        (await ErrorAsync(PostAsync(c, $"/inventario/almacenes/{tienda}/baja"), HttpStatusCode.Conflict)).Title.Should().Contain("1 artículo");
        (await ErrorAsync(PostAsync(c, "/inventario/ubicaciones/acciones", new { Ubicaciones = new[] { vacia, llena }, Accion = "Desactivar" }), HttpStatusCode.Conflict)).Codigo.Should().Be("ubicacion.con_existencias");
        (await ErrorAsync(PostAsync(c, "/inventario/ubicaciones/acciones", new { Ubicaciones = new[] { vacia, llena }, Accion = "Eliminar" }), HttpStatusCode.Conflict)).Title.Should().Contain("A-01").And.Contain("darla de baja");
        (await c.GetFromJsonAsync<List<UbicacionResp>>($"/inventario/ubicaciones?almacenId={tienda}"))!.Should().HaveCount(2).And.OnlyContain(u => u.Activa, "o todas o ninguna");

        await LeerAsync<object>(PostAsync(c, "/inventario/ubicaciones/acciones", new { Ubicaciones = new[] { vacia }, Accion = "Eliminar" }));
        (await VerAsync(c, tienda)).UbicacionEntradaId.Should().BeNull("la ubicación de entrada ya no está");
        (await ErrorAsync(c.DeleteAsync(new Uri($"/inventario/almacenes/{tienda}", UriKind.Relative)), HttpStatusCode.Conflict)).Title.Should().Contain("darlo de baja");

        await LeerAsync<object>(PostAsync(c, "/inventario/salida", new { ProductoId = zumo, AlmacenId = tienda, UbicacionId = llena, Cantidad = 5m }));
        (await LeerAsync<AlmacenResp>(PostAsync(c, $"/inventario/almacenes/{tienda}/baja"))).Activo.Should().BeFalse();
        (await ErrorAsync(EntrarAsync(c, zumo, tienda, 1m))).Codigo.Should().Be("almacen.inactivo");

        var sinUsar = await AlmacenAsync(c, "SIN-USAR");
        await UbicacionAsync(c, sinUsar, "U-1");
        (await LeerAsync<BajaResp>(c.DeleteAsync(new Uri($"/inventario/almacenes/{sinUsar}", UriKind.Relative)))).Eliminado.Should().BeTrue();
        (await c.GetFromJsonAsync<List<UbicacionResp>>("/inventario/ubicaciones"))!.Should().NotContain(u => u.AlmacenId == sinUsar);
    }

    [Fact]
    public async Task Un_almacen_comun_no_se_deja_de_compartir_ni_se_da_de_baja_con_existencias_de_la_hermana()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var hermana = await HermanaAsync(c, "Hermana Frutas SL");
        await AlmacenAsync(c, "CENTRAL");
        var comun = await AlmacenAsync(c, "COMUN");
        await LeerAsync<AlmacenResp>(c.PutAsJsonAsync($"/inventario/almacenes/{comun}/compartir", new { Compartido = true }));
        var zumo = await ArticuloAsync(c, "ZUMO");

        await SeleccionarAsync(c, hermana);
        await LeerAsync<object>(EntrarAsync(c, zumo, comun, 4m));
        (await VerAsync(c, comun)).Should().BeEquivalentTo(new { EsPropio = false, EsPrincipal = true, Articulos = 1 }, "no tiene otro, y sin elegirlo es el suyo");
        (await ErrorAsync(c.PutAsJsonAsync($"/inventario/almacenes/{comun}/compartir", new { Compartido = false }))).Codigo.Should().Be("almacen.de_otra_empresa");
        await LeerAsync<object>(PostAsync(c, "/inventario/recuentos", new { AlmacenId = comun }));

        await SeleccionarAsync(c, empresa);
        (await VerAsync(c, comun)).Articulos.Should().Be(0, "las existencias de la hermana no son suyas");
        (await ErrorAsync(c.PutAsJsonAsync($"/inventario/almacenes/{comun}/compartir", new { Compartido = false }), HttpStatusCode.Conflict)).Title.Should().Contain("1 artículo de Hermana Frutas SL");
        (await ErrorAsync(PostAsync(c, $"/inventario/almacenes/{comun}/baja"), HttpStatusCode.Conflict)).Title.Should().Contain("Hermana Frutas SL");
    }

    [Fact]
    public async Task Se_da_de_alta_un_pasillo_entero_y_cada_ubicacion_dice_lo_que_tiene()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var central = await AlmacenAsync(c, "CENTRAL");
        await UbicacionAsync(c, central, "A-01-2");
        var serie = new { Patron = new { Pasillos = "A", Estanterias = "01-03", Alturas = "1-2" }, Comunes = new { Tipo = "Picking", CargaMaximaKg = 50m }, OrdenDesde = 10, Previsualizar = true };

        (await LeerAsync<SerieResp>(PostAsync(c, $"/inventario/almacenes/{central}/ubicaciones/serie", serie))).Should()
            .BeEquivalentTo(new SerieResp(["A-01-1", "A-02-1", "A-02-2", "A-03-1", "A-03-2"], ["A-01-2"], false));
        (await c.GetFromJsonAsync<List<UbicacionResp>>($"/inventario/ubicaciones?almacenId={central}"))!.Should().ContainSingle("solo era una muestra");
        (await LeerAsync<SerieResp>(PostAsync(c, $"/inventario/almacenes/{central}/ubicaciones/serie", new { serie.Patron, serie.Comunes, serie.OrdenDesde }))).Aplicada.Should().BeTrue();
        (await ErrorAsync(PostAsync(c, $"/inventario/almacenes/{central}/ubicaciones/serie", new { Patron = new { Pasillos = "C-A" } }))).Codigo.Should().Be("ubicacion.serie_invalida");

        var ubicaciones = (await c.GetFromJsonAsync<List<UbicacionResp>>($"/inventario/ubicaciones?almacenId={central}"))!;
        ubicaciones.Single(u => u.Codigo == "A-02-1").Should().BeEquivalentTo(new { Tipo = "Picking", Pasillo = "A", Estanteria = "02", Altura = "1", OrdenPicking = 12, CargaMaximaKg = 50m });
        var (a, b) = (ubicaciones.Single(u => u.Codigo == "A-02-1").Id, ubicaciones.Single(u => u.Codigo == "A-03-1").Id);

        var saco = await ArticuloAsync(c, "SACO", new { Referencia = "SACO", Nombre = "Saco de abono", PrecioUnitario = 2m, CodigoIva = "IVA10", Tipo = "Bien", ControlarStock = true, PesoBruto = 25.5m, Volumen = 0.03m });
        await LeerAsync<object>(EntrarAsync(c, saco, central, 2m, a));
        await LeerAsync<object>(EntrarAsync(c, saco, central, 1m, b));
        var ocupacion = (await c.GetFromJsonAsync<List<OcupadaResp>>($"/inventario/almacenes/{central}/ubicaciones"))!;
        ocupacion.Single(o => o.Ubicacion.Id == a).Should().BeEquivalentTo(new { Articulos = 1, Kilos = 51m, Metros = 0.06m, Sobrecargada = true });
        ocupacion.Single(o => o.Ubicacion.Id == b).Sobrecargada.Should().BeFalse();

        var cambiada = await LeerAsync<UbicacionResp>(c.PutAsJsonAsync($"/inventario/ubicaciones/{a}", new { CargaMaximaKg = 60m, Nombre = "Abonos" }));
        (cambiada.Codigo, cambiada.Nombre, cambiada.CargaMaximaKg, cambiada.OrdenPicking).Should().Be(("A-02-1", "Abonos", 60m, 12));
        (await ErrorAsync(c.PutAsJsonAsync($"/inventario/ubicaciones/{a}", new { Codigo = "a-03-1" }), HttpStatusCode.Conflict)).Codigo.Should().Be("ubicacion.codigo_repetido");
    }

    [Fact]
    public async Task Lo_que_llega_va_a_la_ubicacion_de_entrada_y_un_pedido_a_un_almacen_bloqueado_no_se_recibe()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await AlmacenAsync(c, "CENTRAL");
        var tienda = await AlmacenAsync(c, "TIENDA");
        var muelle = await UbicacionAsync(c, tienda, "MUELLE", "Recepcion");
        await LeerAsync<AlmacenResp>(c.PutAsJsonAsync($"/inventario/almacenes/{tienda}", new { UbicacionEntradaId = muelle }));
        var zumo = await ArticuloAsync(c, "ZUMO");
        var proveedor = (await LeerAsync<IdResp>(PostAsync(c, "/proveedores", new { Nombre = "Suministros SL" }))).Id;
        await LeerAsync<object>(PostAsync(c, $"/inventario/almacenes/{tienda}/bloquear", new { Motivo = "Obras" }));
        object Pedido(Guid almacen) => new { ProveedorId = proveedor, AlmacenId = almacen, Lineas = new[] { new { ProductoId = zumo, Descripcion = "Zumo", Cantidad = 5m, PrecioUnitario = 1m } } };

        (await ErrorAsync(PostAsync(c, "/compras/pedidos", Pedido(Guid.NewGuid())), HttpStatusCode.NotFound)).Codigo.Should().Be("almacen.no_encontrado");
        var pedido = await LeerAsync<PedidoResp>(PostAsync(c, "/compras/pedidos", Pedido(tienda)));
        await LeerAsync<object>(PostAsync(c, $"/compras/pedidos/{pedido.Id}/confirmar"));
        var recepcion = new { Lineas = new[] { new { LineaPedidoId = pedido.Lineas[0].Id, Cantidad = 5m } } };
        (await ErrorAsync(PostAsync(c, $"/compras/pedidos/{pedido.Id}/recibir", recepcion))).Codigo.Should().Be("almacen.bloqueado");

        await LeerAsync<object>(PostAsync(c, $"/inventario/almacenes/{tienda}/desbloquear"));
        await LeerAsync<object>(PostAsync(c, $"/compras/pedidos/{pedido.Id}/recibir", recepcion));
        (await c.GetFromJsonAsync<List<ContenidoResp>>($"/inventario/almacenes/{tienda}/contenido"))!.Should().ContainSingle().Which.Should().BeEquivalentTo(new { Ubicacion = "MUELLE", Cantidad = 5m });
    }

    [Fact]
    public async Task Las_etiquetas_de_ubicacion_llevan_su_codigo_en_grande_y_en_barras()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        var central = await AlmacenAsync(c, "CENTRAL");
        await UbicacionAsync(c, central, "A-01-1", "Picking");
        var baja = await UbicacionAsync(c, central, "A-01-2");
        await LeerAsync<object>(PostAsync(c, "/inventario/ubicaciones/acciones", new { Ubicaciones = new[] { baja }, Accion = "Desactivar" }));
        async Task<string> TextoAsync(HttpClient quien, object cuerpo)
        {
            var r = await PostAsync(quien, "/inventario/ubicaciones/etiquetas/pdf", cuerpo);
            r.IsSuccessStatusCode.Should().BeTrue(await r.Content.ReadAsStringAsync());
            using var pdf = PdfDocument.Open(await r.Content.ReadAsByteArrayAsync());
            return string.Join("\n", pdf.GetPages().Select(p => string.Join(" ", p.GetWords().Select(w => w.Text))));
        }

        var texto = await TextoAsync(c, new { AlmacenId = central, Copias = 2 });
        texto.Should().Contain("A-01-1").And.Contain("Almacén CENTRAL · Preparación").And.NotContain("A-01-2", "está de baja");
        (await TextoAsync(c, new { AlmacenId = central, Ubicaciones = new[] { baja }, Formato = "rollo-100x50", ConAlmacen = false })).Should().Contain("A-01-2").And.NotContain("CENTRAL");

        var muestra = await LeerAsync<JsonElement>(PostAsync(c, "/inventario/ubicaciones/etiquetas/muestra", new { AlmacenId = central }));
        (muestra.GetProperty("etiquetas").GetInt32(), muestra.GetProperty("hojas").GetInt32(), muestra.GetProperty("avisos").GetArrayLength()).Should().Be((1, 1, 0));
        muestra.GetProperty("muestra").GetString().Should().NotBeNullOrEmpty();
        await UbicacionAsync(c, central, "PASILLO-DE-LOS-CONGELADOS-Y-REFRIGERADOS");
        (await LeerAsync<JsonElement>(PostAsync(c, "/inventario/ubicaciones/etiquetas/muestra", new { AlmacenId = central, Formato = "38x21" }))).GetProperty("avisos")[0].GetString().Should().Contain("PASILLO-DE");
        (await ErrorAsync(PostAsync(c, "/inventario/ubicaciones/etiquetas/pdf", new { AlmacenId = central, Formato = "nada" }))).Codigo.Should().Be("etiquetas.formato_desconocido");

        // Quien solo consulta puede ver e imprimir, pero no cambiar nada.
        var lector = await LectorAsync(c, empresa);
        (await TextoAsync(lector, new { AlmacenId = central })).Should().Contain("A-01-1");
        (await PostAsync(lector, $"/inventario/almacenes/{central}/bloquear", new { Motivo = "No" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await PostAsync(lector, "/inventario/ubicaciones/acciones", new { Ubicaciones = new[] { baja }, Accion = "Activar" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    private async Task<HttpClient> LectorAsync(HttpClient c, Guid empresa)
    {
        var email = Ayudas.EmailUnico();
        var invitado = await LeerAsync<JsonElement>(PostAsync(c, "/usuarios/invitar", new { Email = email, Nombre = "Lee", Rol = "solo_lectura" }));
        var lector = _fabrica.CreateClient();
        await PostAsync(lector, "/auth/restablecer", new { Token = invitado.GetProperty("enlaceContrasena").GetString(), NuevaContrasena = "contrasena123" });
        var sesion = await LeerAsync<JsonElement>(PostAsync(lector, "/auth/login", new { Email = email, Contrasena = "contrasena123" }));
        lector.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sesion.GetProperty("token").GetString());
        await SeleccionarAsync(lector, empresa);
        return lector;
    }
}
