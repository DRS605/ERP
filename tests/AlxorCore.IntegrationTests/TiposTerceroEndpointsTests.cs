using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración del maestro de <b>tipos de tercero</b>: clasificar clientes y proveedores con
/// una lista gestionada, filtrada por ámbito; el renombrado llega a todo lo que guarda el tipo por su nombre
/// (en todas las empresas del grupo) y un tipo en uso no se elimina ni pierde el ámbito que se usa.
/// </summary>
public sealed class TiposTerceroEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public TiposTerceroEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record TipoResp(Guid Id, string? Codigo, string Nombre, string Ambito, bool Activo, string? Observaciones, int Clientes, int Proveedores);
    private sealed record IdResp(Guid Id);
    private sealed record TerceroResp(Guid Id, string Nombre, string? Tipo);
    private sealed record ReglaResp(Guid Id, string Sentido, string? Familia, string? TipoTercero, string CuentaCodigo);
    private sealed record CargoResp(Guid Id, string Concepto, string Ambito, string? TipoClienteDestino);
    private sealed record TerceroDeTipoResp(Guid Id, string? Codigo, string Nombre, bool Activo, bool EsAcreedor);
    private sealed record OtroResp(string Origen, string Descripcion, string Empresa, int Cantidad);
    private sealed record UsoResp(List<TerceroDeTipoResp> Clientes, List<TerceroDeTipoResp> Proveedores, List<OtroResp> Otros);
    private sealed record TraspasoResp(int Clientes, int Proveedores, Guid? DestinoId, string? Destino);
    private sealed record GrupoResp(Guid Id);
    private sealed record SeleccionResp(string Token);
    private sealed record FacturaResp(Guid Id, decimal BaseImponible);

    private static async Task SeleccionarAsync(HttpClient cli, Guid empresaId)
    {
        var sel = await (await cli.PostAsync(new Uri($"/empresas/{empresaId}/seleccionar", UriKind.Relative), null)).Content.ReadFromJsonAsync<SeleccionResp>();
        cli.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sel!.Token);
    }

    private static async Task<Guid> TipoAsync(HttpClient cli, string nombre, string ambito, string? codigo = null)
    {
        var r = await cli.PostAsJsonAsync("/tipos-tercero", new { Codigo = codigo, Nombre = nombre, Ambito = ambito });
        r.StatusCode.Should().Be(HttpStatusCode.Created);
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    private static async Task<Guid> CrearAsync(HttpClient cli, string ruta, object cuerpo)
    {
        var r = await cli.PostAsJsonAsync(ruta, cuerpo);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    [Fact]
    public async Task Crea_un_tipo_y_lo_lista()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Mayorista", Ambito = "Cliente" });
        crear.StatusCode.Should().Be(HttpStatusCode.Created);

        var tipos = await cli.GetFromJsonAsync<List<TipoResp>>("/tipos-tercero");
        tipos!.Should().ContainSingle(t => t.Nombre == "Mayorista" && t.Ambito == "Cliente" && t.Activo);
    }

    [Fact]
    public async Task No_admite_nombres_duplicados_sin_distinguir_mayusculas()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Minorista", Ambito = "Cliente" });

        var dup = await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "minorista", Ambito = "Ambos" });

        dup.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task El_filtro_por_ambito_incluye_los_de_ambos()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Solo cliente", Ambito = "Cliente" });
        await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Solo proveedor", Ambito = "Proveedor" });
        await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Comun", Ambito = "Ambos" });

        var deCliente = await cli.GetFromJsonAsync<List<TipoResp>>("/tipos-tercero?ambito=Cliente");

        deCliente!.Select(t => t.Nombre).Should().Contain(new[] { "Solo cliente", "Comun" });
        deCliente.Select(t => t.Nombre).Should().NotContain("Solo proveedor");
    }

    [Fact]
    public async Task Edita_y_borra_un_tipo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = (await (await cli.PostAsJsonAsync("/tipos-tercero", new { Nombre = "Temporal", Ambito = "Cliente" })).Content.ReadFromJsonAsync<TipoResp>())!.Id;

        var editar = await cli.PutAsJsonAsync($"/tipos-tercero/{id}", new { Nombre = "Definitivo", Ambito = "Ambos", Activo = false });
        editar.StatusCode.Should().Be(HttpStatusCode.OK);

        var borrar = await cli.DeleteAsync(new Uri($"/tipos-tercero/{id}", UriKind.Relative));
        borrar.StatusCode.Should().Be(HttpStatusCode.NoContent);

        var tipos = await cli.GetFromJsonAsync<List<TipoResp>>("/tipos-tercero");
        tipos!.Should().NotContain(t => t.Id == id);
    }

    [Fact]
    public async Task Guarda_codigo_y_observaciones_y_el_codigo_no_se_repite_en_el_grupo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var r = await cli.PostAsJsonAsync("/tipos-tercero", new { Codigo = "MAY", Nombre = "Mayorista", Ambito = "Cliente", Observaciones = "Compran por palés completos." });
        r.StatusCode.Should().Be(HttpStatusCode.Created);
        var id = (await r.Content.ReadFromJsonAsync<TipoResp>())!.Id;

        var leido = await cli.GetFromJsonAsync<TipoResp>($"/tipos-tercero/{id}");
        leido!.Codigo.Should().Be("MAY");
        leido.Observaciones.Should().Be("Compran por palés completos.");

        var repetido = await cli.PostAsJsonAsync("/tipos-tercero", new { Codigo = "may", Nombre = "Mayoristas de fuera", Ambito = "Cliente" });
        repetido.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await repetido.Content.ReadAsStringAsync()).Should().Contain("tipo_tercero.codigo_duplicado");

        // PUT parcial: desactivar no borra el código ni las observaciones.
        (await cli.PutAsJsonAsync($"/tipos-tercero/{id}", new { Activo = false })).StatusCode.Should().Be(HttpStatusCode.OK);
        var desactivado = await cli.GetFromJsonAsync<TipoResp>($"/tipos-tercero/{id}");
        desactivado!.Activo.Should().BeFalse();
        desactivado.Codigo.Should().Be("MAY");
        desactivado.Observaciones.Should().Be("Compran por palés completos.");
    }

    [Fact]
    public async Task La_lista_dice_cuantos_clientes_y_proveedores_llevan_cada_tipo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await TipoAsync(cli, "Transporte", "Ambos");
        await CrearAsync(cli, "/clientes", new { Nombre = "Logística Norte SL", NifFiscal = "B12345674", Tipo = "Transporte" });
        await CrearAsync(cli, "/clientes", new { Nombre = "Mudanzas Sur SL", NifFiscal = "B12345609", Tipo = "transporte" });
        await CrearAsync(cli, "/proveedores", new { Nombre = "Camiones Este SA", NifFiscal = "A58818501", Tipo = "Transporte" });

        var tipo = (await cli.GetFromJsonAsync<List<TipoResp>>("/tipos-tercero"))!.Single(t => t.Nombre == "Transporte");

        tipo.Clientes.Should().Be(2);
        tipo.Proveedores.Should().Be(1);
    }

    [Fact]
    public async Task Renombrar_un_tipo_lo_lleva_a_clientes_proveedores_reglas_y_cargos_de_todas_las_empresas_del_grupo()
    {
        var (cli, empresaA) = await Ayudas.ConEmpresaAsync(_fabrica);
        var grupo = (await cli.GetFromJsonAsync<GrupoResp>("/grupos/actual"))!.Id;
        var tipo = await TipoAsync(cli, "Hostelería", "Ambos", "HOS");
        var cliente = await CrearAsync(cli, "/clientes", new { Nombre = "Bar La Plaza", NifFiscal = "B12345674", Tipo = "Hostelería" });
        var proveedor = await CrearAsync(cli, "/proveedores", new { Nombre = "Cafés del Turia SL", NifFiscal = "B12345609", Tipo = "Hostelería" });
        (await cli.PostAsJsonAsync("/contabilidad/reglas", new { Sentido = "Venta", TipoTercero = "hostelería", CuentaCodigo = "700" }))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        // Empresa B del mismo grupo: un cargo por defecto para ese tipo de cliente.
        var empresaB = (await (await cli.PostAsJsonAsync("/empresas", new { Nif = Ayudas.GenerarNif(), RazonSocial = "Empresa B SL", GrupoId = grupo }))
            .Content.ReadFromJsonAsync<IdResp>())!.Id;
        await SeleccionarAsync(cli, empresaB);
        (await cli.PostAsJsonAsync("/parametros/cargos-defecto", new { Concepto = "Servicio de terraza", Valor = 10m, CodigoIva = "IVA21", Porcentaje = false, EsAbono = false, Orden = 1, Ambito = "TipoCliente", TipoClienteDestino = "Hostelería" }))
            .IsSuccessStatusCode.Should().BeTrue();

        // Se renombra desde B, solo con el nombre (PUT parcial).
        var renombrar = await cli.PutAsJsonAsync($"/tipos-tercero/{tipo}", new { Nombre = "Horeca" });
        renombrar.StatusCode.Should().Be(HttpStatusCode.OK, await renombrar.Content.ReadAsStringAsync());
        var renombrado = (await renombrar.Content.ReadFromJsonAsync<TipoResp>())!;
        renombrado.Codigo.Should().Be("HOS");
        renombrado.Ambito.Should().Be("Ambos");
        renombrado.Clientes.Should().Be(1);

        (await cli.GetFromJsonAsync<TerceroResp>($"/clientes/{cliente}"))!.Tipo.Should().Be("Horeca");
        (await cli.GetFromJsonAsync<TerceroResp>($"/proveedores/{proveedor}"))!.Tipo.Should().Be("Horeca");
        (await cli.GetFromJsonAsync<List<CargoResp>>("/parametros/cargos-defecto"))!.Single().TipoClienteDestino.Should().Be("Horeca");

        // El cargo sigue alcanzando al cliente tras el renombrado.
        var factura = (await (await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = cliente,
            Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IVA21" } },
        })).Content.ReadFromJsonAsync<FacturaResp>())!;
        factura.BaseImponible.Should().Be(110m);

        await SeleccionarAsync(cli, empresaA);
        (await cli.GetFromJsonAsync<List<ReglaResp>>("/contabilidad/reglas"))!.Single().TipoTercero.Should().Be("Horeca");
        (await cli.GetFromJsonAsync<List<TipoResp>>("/tipos-tercero"))!.Should().ContainSingle(t => t.Nombre == "Horeca")
            .And.NotContain(t => t.Nombre == "Hostelería");
    }

    [Fact]
    public async Task Un_tipo_en_uso_no_se_elimina_y_su_uso_dice_donde_esta()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tipo = await TipoAsync(cli, "Suministros", "Ambos");
        var otro = await TipoAsync(cli, "Servicios generales", "Ambos");
        await CrearAsync(cli, "/clientes", new { Nombre = "Comunidad Residencial", NifFiscal = "H12345674", Tipo = "Suministros" });
        await CrearAsync(cli, "/proveedores", new { Nombre = "Eléctrica del Turia SA", NifFiscal = "A46111118", Tipo = "Suministros", EsAcreedor = true });
        var regla = await CrearAsync(cli, "/contabilidad/reglas", new { Sentido = "Compra", TipoTercero = "Suministros", CuentaCodigo = "628" });

        var uso = (await cli.GetFromJsonAsync<UsoResp>($"/tipos-tercero/{tipo}/uso"))!;
        uso.Clientes.Should().ContainSingle(c => c.Nombre == "Comunidad Residencial");
        uso.Proveedores.Should().ContainSingle(p => p.Nombre == "Eléctrica del Turia SA" && p.EsAcreedor);
        uso.Otros.Should().ContainSingle(o => o.Origen == "regla_compra" && o.Cantidad == 1 && o.Empresa == "Empresa de Pruebas SL");

        var borrar = await cli.DeleteAsync(new Uri($"/tipos-tercero/{tipo}", UriKind.Relative));
        borrar.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await borrar.Content.ReadAsStringAsync()).Should().Contain("1 cliente").And.Contain("1 proveedor").And.Contain("regla de contabilización de compras");

        // Pasando sus terceros a otro tipo y quitando la regla, ya se puede eliminar.
        var traspaso = (await (await cli.PostAsJsonAsync($"/tipos-tercero/{tipo}/traspasar", new { DestinoId = otro })).Content.ReadFromJsonAsync<TraspasoResp>())!;
        traspaso.Should().Be(new TraspasoResp(1, 1, otro, "Servicios generales"));
        (await cli.DeleteAsync(new Uri($"/tipos-tercero/{tipo}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await cli.DeleteAsync(new Uri($"/contabilidad/reglas/{regla}", UriKind.Relative))).IsSuccessStatusCode.Should().BeTrue();
        (await cli.DeleteAsync(new Uri($"/tipos-tercero/{tipo}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NoContent);

        (await cli.GetFromJsonAsync<UsoResp>($"/tipos-tercero/{otro}/uso"))!.Clientes.Should().ContainSingle();
    }

    [Fact]
    public async Task Traspasar_comprueba_que_el_destino_vale_para_quien_se_pasa_y_puede_dejarlos_sin_tipo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tipo = await TipoAsync(cli, "Minorista", "Cliente");
        var deProveedores = await TipoAsync(cli, "Fabricante", "Proveedor");
        var mismo = await cli.PostAsJsonAsync($"/tipos-tercero/{tipo}/traspasar", new { DestinoId = tipo });
        mismo.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        var cliente = await CrearAsync(cli, "/clientes", new { Nombre = "Tienda Centro", NifFiscal = "B12345674", Tipo = "Minorista" });

        var malo = await cli.PostAsJsonAsync($"/tipos-tercero/{tipo}/traspasar", new { DestinoId = deProveedores });
        malo.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await malo.Content.ReadAsStringAsync()).Should().Contain("no es de clientes");

        var sinTipo = (await (await cli.PostAsJsonAsync($"/tipos-tercero/{tipo}/traspasar", new { DestinoId = (Guid?)null })).Content.ReadFromJsonAsync<TraspasoResp>())!;
        sinTipo.Should().Be(new TraspasoResp(1, 0, null, null));
        (await cli.GetFromJsonAsync<TerceroResp>($"/clientes/{cliente}"))!.Tipo.Should().BeNull();
    }

    [Fact]
    public async Task El_ambito_no_puede_dejar_fuera_a_quien_ya_lleva_el_tipo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var tipo = await TipoAsync(cli, "Exportación", "Ambos");
        await CrearAsync(cli, "/clientes", new { Nombre = "Importadora Lisboa", NifFiscal = "B12345674", Tipo = "Exportación" });

        var soloProveedores = await cli.PutAsJsonAsync($"/tipos-tercero/{tipo}", new { Ambito = "Proveedor" });
        soloProveedores.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await soloProveedores.Content.ReadAsStringAsync()).Should().Contain("no puede dejar de ser de clientes");

        // Quitar el lado que nadie usa sí se puede.
        (await cli.PutAsJsonAsync($"/tipos-tercero/{tipo}", new { Ambito = "Cliente" })).StatusCode.Should().Be(HttpStatusCode.OK);
    }

    [Fact]
    public async Task Una_regla_contable_solo_admite_tipos_del_maestro_y_del_lado_de_la_operacion()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await TipoAsync(cli, "Minorista", "Cliente");

        var inexistente = await cli.PostAsJsonAsync("/contabilidad/reglas", new { Sentido = "Venta", TipoTercero = "Mayorista", CuentaCodigo = "700" });
        var otroLado = await cli.PostAsJsonAsync("/contabilidad/reglas", new { Sentido = "Compra", TipoTercero = "Minorista", CuentaCodigo = "600" });
        var buena = await CrearAsync(cli, "/contabilidad/reglas", new { Sentido = "Venta", TipoTercero = "MINORISTA", CuentaCodigo = "700" });

        inexistente.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await inexistente.Content.ReadAsStringAsync()).Should().Contain("regla.tipo_desconocido");
        otroLado.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await cli.GetFromJsonAsync<List<ReglaResp>>("/contabilidad/reglas"))!.Single(r => r.Id == buena).TipoTercero.Should().Be("Minorista");
    }
}
