using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using AlxorCore.Api.Comun;
using FluentAssertions;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Bajas de clientes y proveedores (T6a): dar de baja y reactivar, eliminar solo lo que no se ha usado en ninguna
/// empresa del grupo (soltando su subcuenta sin apuntes), y no hacer documentos nuevos con un tercero de baja.
/// </summary>
public sealed class BajasTercerosTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public BajasTercerosTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record BajaResp(Guid Id, bool Eliminado, bool Activo);

    private sealed record TerceroResp(Guid Id, string Nombre, bool Activo, DateTimeOffset? CreadoEn, DateTimeOffset? ActualizadoEn, DateTimeOffset? FechaBaja);

    private sealed record PaginaResp(List<TerceroResp> Elementos, int Total);

    private sealed record ProblemaResp(string? Title, string? Codigo);

    private sealed record RolResp(string Codigo);

    private sealed record TokenResp(string Token);

    private sealed record SubcuentaResp(string Tipo, Guid TerceroId, string CuentaCodigo, bool Individual);

    private static async Task<Guid> CrearAsync(HttpClient c, string ruta, object cuerpo)
    {
        var r = await c.PostAsJsonAsync(ruta, cuerpo);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    private static async Task<ProblemaResp> ProblemaAsync(HttpResponseMessage r, HttpStatusCode estado)
    {
        r.StatusCode.Should().Be(estado, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ProblemaResp>())!;
    }

    [Fact]
    public async Task Un_cliente_dado_de_baja_sale_de_las_listas_y_vuelve_al_reactivarlo()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = await CrearAsync(c, "/clientes", new { Nombre = "Frutas Baja SL", NifFiscal = "B12345674" });
        var antes = (await c.GetFromJsonAsync<TerceroResp>($"/clientes/{id}"))!;
        antes.CreadoEn.Should().NotBeNull();

        var baja = await c.PostAsync($"/clientes/{id}/baja", null);
        baja.StatusCode.Should().Be(HttpStatusCode.OK);
        (await baja.Content.ReadFromJsonAsync<BajaResp>())!.Should().Be(new BajaResp(id, false, false));

        var ficha = (await c.GetFromJsonAsync<TerceroResp>($"/clientes/{id}"))!;
        ficha.Activo.Should().BeFalse();
        ficha.FechaBaja.Should().NotBeNull();
        ficha.ActualizadoEn.Should().BeOnOrAfter(antes.ActualizadoEn!.Value);
        (await c.GetFromJsonAsync<List<TerceroResp>>("/clientes"))!.Should().NotContain(x => x.Id == id);
        (await c.GetFromJsonAsync<List<TerceroResp>>("/clientes?incluirInactivos=true"))!.Should().ContainSingle(x => x.Id == id && !x.Activo);
        (await c.GetFromJsonAsync<PaginaResp>("/clientes/buscar?texto=Frutas Baja"))!.Total.Should().Be(0);
        (await c.GetFromJsonAsync<PaginaResp>("/clientes/buscar?texto=Frutas Baja&incluirInactivos=true"))!.Elementos
            .Should().ContainSingle(x => x.Id == id && !x.Activo);

        (await c.PostAsync($"/clientes/{id}/reactivar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var reactivado = (await c.GetFromJsonAsync<TerceroResp>($"/clientes/{id}"))!;
        reactivado.Activo.Should().BeTrue();
        reactivado.FechaBaja.Should().BeNull();
        (await c.GetFromJsonAsync<List<TerceroResp>>("/clientes"))!.Should().Contain(x => x.Id == id);
    }

    [Fact]
    public async Task Un_cliente_sin_uso_se_elimina_y_su_subcuenta_sin_apuntes_queda_libre()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await c.PutAsJsonAsync("/contabilidad/modo", new { Modo = "Completo" })).StatusCode.Should().Be(HttpStatusCode.OK);
        var id = await CrearAsync(c, "/clientes", new { Nombre = "Cliente Efímero SL", NifFiscal = "B12345674" });
        (await c.PutAsJsonAsync($"/clientes/{id}/condiciones", new { DiasVencimiento = 30 })).StatusCode.Should().Be(HttpStatusCode.OK);
        var cuenta = (await (await c.PutAsJsonAsync("/contabilidad/subcuenta", new { Tipo = "Cliente", TerceroId = id, Nombre = "Cliente Efímero SL" }))
            .Content.ReadFromJsonAsync<SubcuentaResp>())!.CuentaCodigo;

        var r = await c.DeleteAsync($"/clientes/{id}");
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        (await r.Content.ReadFromJsonAsync<BajaResp>())!.Eliminado.Should().BeTrue();
        (await c.GetAsync($"/clientes/{id}")).StatusCode.Should().Be(HttpStatusCode.NotFound);

        // Su subcuenta se queda en el plan, pero ya no es suya: otro cliente puede pedirla.
        var otro = await CrearAsync(c, "/clientes", new { Nombre = "Cliente Nuevo SL", NifFiscal = "A58818501" });
        var asignada = await c.PutAsJsonAsync("/contabilidad/subcuenta", new { Tipo = "Cliente", TerceroId = otro, Nombre = "Cliente Nuevo SL", CuentaPreferida = cuenta });
        asignada.StatusCode.Should().Be(HttpStatusCode.OK, await asignada.Content.ReadAsStringAsync());
        (await asignada.Content.ReadFromJsonAsync<SubcuentaResp>())!.CuentaCodigo.Should().Be(cuenta);
    }

    [Fact]
    public async Task Un_cliente_con_facturas_no_se_elimina_pero_se_puede_dar_de_baja()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = await CrearAsync(c, "/clientes", new { Nombre = "Cliente Usado SL", NifFiscal = "B12345674" });
        (await c.PostAsJsonAsync("/facturas", new
        {
            ClienteId = id,
            Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA21" } },
        })).StatusCode.Should().Be(HttpStatusCode.Created);

        var problema = await ProblemaAsync(await c.DeleteAsync($"/clientes/{id}"), HttpStatusCode.Conflict);
        problema.Codigo.Should().Be("cliente.en_uso");
        problema.Title.Should().Contain("porque ya tiene facturas").And.Contain("darlo de baja");
        (await c.GetAsync($"/clientes/{id}")).StatusCode.Should().Be(HttpStatusCode.OK);

        (await c.PostAsync($"/clientes/{id}/baja", null)).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task A_un_cliente_de_baja_no_se_le_hacen_documentos_nuevos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = await CrearAsync(c, "/clientes", new { Nombre = "Cliente Cerrado SL", NifFiscal = "B12345674" });
        (await c.PostAsync($"/clientes/{id}/baja", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        var lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA21", PorcentajeDescuento = 0m } };

        foreach (var ruta in new[] { "/facturas", "/pedidos-venta", "/presupuestos" })
        {
            var problema = await ProblemaAsync(await c.PostAsJsonAsync(ruta, new { ClienteId = id, Lineas = lineas }), HttpStatusCode.Conflict);
            problema.Codigo.Should().Be("cliente.de_baja", ruta);
            problema.Title.Should().Contain("«Cliente Cerrado SL» está dado de baja");
        }

        (await c.PostAsync($"/clientes/{id}/reactivar", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.PostAsJsonAsync("/facturas", new { ClienteId = id, Lineas = lineas })).StatusCode.Should().Be(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Un_proveedor_con_gastos_no_se_elimina_y_de_baja_no_admite_gastos_ni_pedidos()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var usado = await CrearAsync(c, "/proveedores", new { Nombre = "Asesoría Usada", NifFiscal = "12345678Z", EsAcreedor = true });
        (await c.PostAsJsonAsync("/gastos", new { Concepto = "Asesoría", BaseImponible = 100m, CodigoIva = "IVA21", ProveedorId = usado }))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        var problema = await ProblemaAsync(await c.DeleteAsync($"/proveedores/{usado}"), HttpStatusCode.Conflict);
        problema.Codigo.Should().Be("proveedor.en_uso");
        problema.Title.Should().Contain("No se puede eliminar el acreedor porque ya tiene facturas de gasto");

        (await c.PostAsync($"/proveedores/{usado}/baja", null)).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.GetFromJsonAsync<List<TerceroResp>>("/proveedores"))!.Should().NotContain(x => x.Id == usado);
        (await c.GetFromJsonAsync<List<TerceroResp>>("/proveedores?clase=acreedor&incluirInactivos=true"))!.Should().ContainSingle(x => x.Id == usado && !x.Activo);
        (await ProblemaAsync(await c.PostAsJsonAsync("/gastos", new { Concepto = "Otra", BaseImponible = 50m, CodigoIva = "IVA21", ProveedorId = usado }), HttpStatusCode.Conflict))
            .Codigo.Should().Be("proveedor.de_baja");
        (await ProblemaAsync(await c.PostAsJsonAsync("/compras/pedidos", new { ProveedorId = usado, Lineas = new[] { new { Descripcion = "Material", Cantidad = 1m, PrecioUnitario = 10m } } }), HttpStatusCode.Conflict))
            .Codigo.Should().Be("proveedor.de_baja");

        var libre = await CrearAsync(c, "/proveedores", new { Nombre = "Proveedor Sin Uso", NifFiscal = "B12345674" });
        var r = await c.DeleteAsync($"/proveedores/{libre}");
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        (await c.GetAsync($"/proveedores/{libre}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task Sin_permiso_de_gestion_no_se_da_de_baja_ni_se_elimina()
    {
        var (c, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await CrearAsync(c, "/clientes", new { Nombre = "Cliente Protegido", NifFiscal = "B12345674" });
        var proveedor = await CrearAsync(c, "/proveedores", new { Nombre = "Proveedor Protegido", NifFiscal = "A58818501" });
        var consulta = await ConRolAsync(c, empresaId, "Solo consulta", "cliente.leer", "compra.leer");

        (await consulta.PostAsync($"/clientes/{cliente}/baja", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await consulta.PostAsync($"/clientes/{cliente}/reactivar", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await consulta.DeleteAsync($"/clientes/{cliente}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await consulta.PostAsync($"/proveedores/{proveedor}/baja", null)).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await consulta.DeleteAsync($"/proveedores/{proveedor}")).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await _fabrica.CreateClient().DeleteAsync($"/clientes/{cliente}")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        (await c.GetFromJsonAsync<TerceroResp>($"/clientes/{cliente}"))!.Activo.Should().BeTrue();
        (await c.GetFromJsonAsync<TerceroResp>($"/proveedores/{proveedor}"))!.Activo.Should().BeTrue();
    }

    private async Task<HttpClient> ConRolAsync(HttpClient owner, Guid empresaId, string nombre, params string[] permisos)
    {
        var rol = await (await owner.PostAsJsonAsync("/roles", new { Nombre = nombre, Permisos = permisos })).Content.ReadFromJsonAsync<RolResp>();
        var email = Ayudas.EmailUnico();
        var cli = _fabrica.CreateClient();
        await cli.PostAsJsonAsync("/auth/registro", new { Email = email, Nombre = "U", Contrasena = "contrasena123" });
        await owner.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "U", Rol = rol!.Codigo });
        var login = await (await cli.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" })).Content.ReadFromJsonAsync<TokenResp>();
        cli.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login!.Token);
        var sel = await (await cli.PostAsync(new Uri($"/empresas/{empresaId}/seleccionar", UriKind.Relative), null)).Content.ReadFromJsonAsync<TokenResp>();
        cli.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sel!.Token);
        return cli;
    }

    /// <summary>
    /// Guardia: toda columna de la base de datos que referencia a un cliente, proveedor, comercial, transportista o artículo está en el mapa de
    /// referencias (o declarada propia del tercero). Si un módulo nuevo añade una, esta prueba obliga a mapearla; si
    /// no, se podría borrar un tercero que ese módulo usa.
    /// </summary>
    [Fact]
    public async Task Toda_columna_que_referencia_a_un_maestro_esta_en_el_mapa()
    {
        using var ambito = _fabrica.Services.CreateScope();
        var db = ambito.ServiceProvider.GetRequiredService<AlxorCore.Organizacion.Infraestructura.Persistencia.OrganizacionDbContext>();
        var patrones = new[] { @"(^|_)cliente(_destino)?_id$", @"(^|_)proveedor(_habitual)?_id$", @"(^|_)acreedor_id$", @"^tercero_id$", @"(^|_)comercial_id$", @"(^|_)transportista(_habitual)?_id$",
            @"(^|_)producto(_padre|_origen|_destino)?_id$", @"^componente_id$", @"(^|_)articulo_id$", @"(^|_)familia_id$",
            @"(^|_)almacen(_origen|_destino)?_id$", @"(^|_)ubicacion(_\w+)?_id$" };
        var columnas = await db.Database.SqlQueryRaw<string>("""
            SELECT table_schema || '.' || table_name || '.' || column_name AS "Value"
            FROM information_schema.columns
            WHERE data_type = 'uuid' AND table_schema NOT IN ('pg_catalog', 'information_schema', 'public')
            """).ToListAsync();

        var mapeadas = ReferenciasRegistros.Mapa.SelectMany(m => m.Value.Select(r => r.Referencia)).Concat(ReferenciasRegistros.Propias).ToHashSet();
        var sinMapear = columnas
            .Where(c => patrones.Any(p => System.Text.RegularExpressions.Regex.IsMatch(c.Split('.')[2], p)))
            .Where(c => !mapeadas.Contains(c))
            .OrderBy(c => c, StringComparer.Ordinal).ToList();
        sinMapear.Should().BeEmpty("cada referencia a un cliente, proveedor, comercial, transportista, artículo, almacén o ubicación debe estar en ReferenciasRegistros.Mapa (impide borrar) o en Propias");

        // Y a la inversa: todo lo mapeado existe (una errata en el mapa haría fallar la función SQL).
        var existentes = columnas.ToHashSet();
        mapeadas.Where(m => !m.Contains('$') && !existentes.Contains(m)).Should().BeEmpty("el mapa no puede citar columnas que no existen");
        var listas = (await db.Database.SqlQueryRaw<string>("""
            SELECT table_schema || '.' || table_name || '.' || column_name AS "Value" FROM information_schema.columns WHERE data_type = 'jsonb'
            """).ToListAsync()).ToHashSet();
        mapeadas.Where(m => m.Contains('$') && !listas.Contains(m.Split('$')[0])).Should().BeEmpty("lo que va dentro de una lista ha de ser de una columna jsonb");
    }
}
