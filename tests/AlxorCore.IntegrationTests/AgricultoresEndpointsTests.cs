using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración del maestro de <b>agricultores/socios</b>: alta con código autonumerado,
/// condición de socio, validaciones, edición/baja y búsqueda; su parte fiscal (régimen, impuesto del catálogo,
/// retención con clave H), la ficha de proveedor con la que se le compra y las bajas.
/// </summary>
public sealed class AgricultoresEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AgricultoresEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record AgricultorResp(
        Guid Id, string Nombre, string? Codigo, string? NifFiscal, decimal PorcentajeIrpfDefecto,
        string? Iban, bool EsSocio, string? NumeroSocio, DateOnly? FechaAlta, bool Activo);

    private sealed record Pagina(List<AgricultorResp> Elementos, int Total);

    private sealed record FiscalResp(
        Guid Id, string Nombre, bool Activo, string Regimen, string CodigoImpuesto, string? ClaveRetencion, DateOnly? AutofacturacionDesde,
        Guid? ProveedorId, string? ProveedorCodigo, string? ProveedorNombre, DateOnly? FechaBajaSocio, string? Observaciones,
        DateTimeOffset? FechaBaja, Guid? SujetoId, decimal PorcentajeIrpfDefecto);

    private sealed record ProveedorResp(
        Guid Id, string Nombre, string? Codigo, string RegimenIva, string? CodigoIvaDefecto, decimal PorcentajeIrpfDefecto, string? ClaveRetencion,
        Guid? SujetoId, Guid? AgricultorId, string? AgricultorNombre, int? PlazoEntregaDias);

    private sealed record BajaResp(Guid Id, bool Eliminado, bool Activo);

    private sealed record ProblemaResp(string? Title, string? Detail, string? Codigo);

    private static async Task<T> LeerAsync<T>(HttpResponseMessage r, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        r.StatusCode.Should().Be(esperado, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<T>())!;
    }

    private static async Task<ProblemaResp> ProblemaAsync(HttpResponseMessage r, HttpStatusCode esperado)
    {
        r.StatusCode.Should().Be(esperado, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<ProblemaResp>())!;
    }

    [Fact]
    public async Task Crea_un_agricultor_con_codigo_autonumerado_y_lo_lista()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Finca El Olivar", NifFiscal = "12345678Z", PorcentajeIrpfDefecto = 2m });
        crear.StatusCode.Should().Be(HttpStatusCode.Created);
        var creado = await crear.Content.ReadFromJsonAsync<AgricultorResp>();
        creado!.Codigo.Should().NotBeNullOrWhiteSpace();

        var lista = await cli.GetFromJsonAsync<List<AgricultorResp>>("/agricultores");
        lista!.Should().ContainSingle(a => a.Nombre == "Finca El Olivar" && a.PorcentajeIrpfDefecto == 2m && a.Activo);
    }

    [Fact]
    public async Task Da_de_alta_un_socio_con_numero_de_socio()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var crear = await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Socio Pepe", PorcentajeIrpfDefecto = 0m, EsSocio = true, NumeroSocio = "S-0007" });
        var creado = await crear.Content.ReadFromJsonAsync<AgricultorResp>();

        creado!.EsSocio.Should().BeTrue();
        creado.NumeroSocio.Should().Be("S-0007");
    }

    [Fact]
    public async Task Rechaza_un_irpf_fuera_de_rango()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var r = await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Mal IRPF", PorcentajeIrpfDefecto = 150m });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task No_admite_codigo_duplicado()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Uno", Codigo = "500", PorcentajeIrpfDefecto = 0m });

        var dup = await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Otro", Codigo = "500", PorcentajeIrpfDefecto = 0m });

        dup.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Edita_desactiva_y_borra_un_agricultor()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = (await (await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Temporal", PorcentajeIrpfDefecto = 1m })).Content.ReadFromJsonAsync<AgricultorResp>())!.Id;

        var editar = await cli.PutAsJsonAsync($"/agricultores/{id}", new { Nombre = "Definitivo", PorcentajeIrpfDefecto = 2m, EsSocio = true, NumeroSocio = "S-1", Activo = false });
        editar.StatusCode.Should().Be(HttpStatusCode.OK);
        var actualizado = await editar.Content.ReadFromJsonAsync<AgricultorResp>();
        actualizado!.Nombre.Should().Be("Definitivo");
        actualizado.Activo.Should().BeFalse();

        var activos = await cli.GetFromJsonAsync<List<AgricultorResp>>("/agricultores");
        activos!.Should().NotContain(a => a.Id == id);

        var borrar = await LeerAsync<BajaResp>(await cli.DeleteAsync(new Uri($"/agricultores/{id}", UriKind.Relative)));
        borrar.Eliminado.Should().BeTrue();
        (await cli.GetAsync(new Uri($"/agricultores/{id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact]
    public async Task El_alta_propone_el_reagp_a_una_persona_y_el_general_a_una_sociedad()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var persona = await LeerAsync<FiscalResp>(await cli.PostAsJsonAsync("/agricultores",
            new { Nombre = "Vicente Ferrer Soler", NifFiscal = "11111111H", PorcentajeIrpfDefecto = 2m }), HttpStatusCode.Created);
        persona.Regimen.Should().Be("Reagp");
        persona.CodigoImpuesto.Should().Be("REAGP12");
        persona.ClaveRetencion.Should().Be("H01");

        var sociedad = await LeerAsync<FiscalResp>(await cli.PostAsJsonAsync("/agricultores",
            new { Nombre = "Hortofrutícola del Turia SL", NifFiscal = "B12345674" }), HttpStatusCode.Created);
        sociedad.Regimen.Should().Be("General");
        sociedad.CodigoImpuesto.Should().Be("IVA4");
        sociedad.ClaveRetencion.Should().BeNull();

        var forzada = await ProblemaAsync(await cli.PostAsJsonAsync("/agricultores",
            new { Nombre = "Otra SL", NifFiscal = "A12345674", Regimen = "Reagp" }), HttpStatusCode.BadRequest);
        forzada.Codigo.Should().Be("agricultor.reagp_excluido");
    }

    [Fact]
    public async Task El_impuesto_tiene_que_existir_en_la_empresa_y_ser_de_su_regimen()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        (await ProblemaAsync(await cli.PostAsJsonAsync("/agricultores", new { Nombre = "A", Regimen = "Reagp", CodigoImpuesto = "IVA4" }), HttpStatusCode.BadRequest))
            .Codigo.Should().Be("agricultor.impuesto_regimen");
        (await ProblemaAsync(await cli.PostAsJsonAsync("/agricultores", new { Nombre = "B", Regimen = "General", CodigoImpuesto = "REAGP12" }), HttpStatusCode.BadRequest))
            .Codigo.Should().Be("agricultor.impuesto_regimen");
        (await ProblemaAsync(await cli.PostAsJsonAsync("/agricultores", new { Nombre = "C", Regimen = "General", CodigoImpuesto = "IVA77" }), HttpStatusCode.BadRequest))
            .Codigo.Should().Be("agricultor.impuesto_desconocido");

        var ganadero = await LeerAsync<FiscalResp>(await cli.PostAsJsonAsync("/agricultores",
            new { Nombre = "Granja Les Moreres", NifFiscal = "22222222J", CodigoImpuesto = "REAGP105", ClaveRetencion = "H02", PorcentajeIrpfDefecto = 1m }), HttpStatusCode.Created);
        ganadero.CodigoImpuesto.Should().Be("REAGP105");
        ganadero.ClaveRetencion.Should().Be("H02");

        var general = await LeerAsync<FiscalResp>(await cli.PutAsJsonAsync($"/agricultores/{ganadero.Id}",
            new { Regimen = "General", CodigoImpuesto = "IVA10", AutofacturacionDesde = "2026-01-01", Observaciones = "  Factura él mismo desde 2026.  " }));
        general.Regimen.Should().Be("General");
        general.CodigoImpuesto.Should().Be("IVA10");
        general.AutofacturacionDesde.Should().Be(new DateOnly(2026, 1, 1));
        general.Observaciones.Should().Be("Factura él mismo desde 2026.");
        general.ClaveRetencion.Should().Be("H02", "un PUT parcial conserva lo que no trae");

        (await ProblemaAsync(await cli.PutAsJsonAsync($"/agricultores/{ganadero.Id}", new { ClaveRetencion = "G01" }), HttpStatusCode.BadRequest))
            .Codigo.Should().Be("agricultor.clave_retencion");
    }

    [Fact]
    public async Task Se_le_compra_con_una_ficha_de_proveedor_que_lleva_su_parte_fiscal()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var agricultor = await LeerAsync<FiscalResp>(await cli.PostAsJsonAsync("/agricultores",
            new { Nombre = "Joaquín Pérez Lloret", NifFiscal = "33333333P", PorcentajeIrpfDefecto = 2m, Calle = "Partida La Foia 4", CodigoPostal = "46250", Poblacion = "L'Alcúdia", Provincia = "Valencia" }),
            HttpStatusCode.Created);

        // Sin indicar cuál y sin ninguna de su NIF, se le crea una con su parte fiscal.
        var vinculado = await LeerAsync<FiscalResp>(await cli.PostAsync(new Uri($"/agricultores/{agricultor.Id}/proveedor", UriKind.Relative), content: null));
        vinculado.ProveedorId.Should().NotBeNull();
        vinculado.ProveedorNombre.Should().Be("Joaquín Pérez Lloret");
        vinculado.ProveedorCodigo.Should().NotBeNullOrWhiteSpace();

        var proveedor = await cli.GetFromJsonAsync<ProveedorResp>($"/proveedores/{vinculado.ProveedorId}");
        proveedor!.SujetoId.Should().Be(agricultor.SujetoId);
        proveedor.RegimenIva.Should().Be("Agricultura");
        proveedor.CodigoIvaDefecto.Should().Be("REAGP12");
        proveedor.PorcentajeIrpfDefecto.Should().Be(2m);
        proveedor.ClaveRetencion.Should().Be("H01");
        proveedor.AgricultorId.Should().Be(agricultor.Id);
        proveedor.AgricultorNombre.Should().Be("Joaquín Pérez Lloret");

        // También en la lista: la ficha que se abre desde ella sale bloqueada sin volver a leerla.
        var lista = await cli.GetFromJsonAsync<List<ProveedorResp>>("/proveedores");
        lista!.Single(p => p.Id == vinculado.ProveedorId).AgricultorId.Should().Be(agricultor.Id);

        // Lo fiscal se cambia en el agricultor y pasa a su proveedor.
        await LeerAsync<FiscalResp>(await cli.PutAsJsonAsync($"/agricultores/{agricultor.Id}", new { Regimen = "General", CodigoImpuesto = "IVA4", PorcentajeIrpfDefecto = 1m, ClaveRetencion = "H04" }));
        proveedor = await cli.GetFromJsonAsync<ProveedorResp>($"/proveedores/{vinculado.ProveedorId}");
        proveedor!.RegimenIva.Should().Be("General");
        proveedor.CodigoIvaDefecto.Should().Be("IVA4");
        proveedor.PorcentajeIrpfDefecto.Should().Be(1m);
        proveedor.ClaveRetencion.Should().Be("H04");

        // En el proveedor no se puede cambiar; lo demás, sí.
        (await ProblemaAsync(await cli.PutAsJsonAsync($"/proveedores/{proveedor.Id}", new { RegimenIva = "Agricultura", CodigoIvaDefecto = "REAGP12" }), HttpStatusCode.Conflict))
            .Codigo.Should().Be("proveedor.fiscal_de_agricultor");
        (await ProblemaAsync(await cli.PutAsJsonAsync($"/proveedores/{proveedor.Id}", new { PorcentajeIrpfDefecto = 15m }), HttpStatusCode.Conflict))
            .Codigo.Should().Be("proveedor.fiscal_de_agricultor");
        var otroDato = await LeerAsync<ProveedorResp>(await cli.PutAsJsonAsync($"/proveedores/{proveedor.Id}", new { PlazoEntregaDias = 3 }));
        otroDato.PlazoEntregaDias.Should().Be(3);
        otroDato.AgricultorId.Should().Be(agricultor.Id);

        // Mientras se le compra con ella, la ficha de proveedor no se puede eliminar.
        (await ProblemaAsync(await cli.DeleteAsync(new Uri($"/proveedores/{proveedor.Id}", UriKind.Relative)), HttpStatusCode.Conflict))
            .Codigo.Should().Be("proveedor.en_uso");

        // Al soltarla, su parte fiscal vuelve a editarse en el proveedor.
        var suelto = await LeerAsync<FiscalResp>(await cli.DeleteAsync(new Uri($"/agricultores/{agricultor.Id}/proveedor", UriKind.Relative)));
        suelto.ProveedorId.Should().BeNull();
        (await cli.PutAsJsonAsync($"/proveedores/{proveedor.Id}", new { PorcentajeIrpfDefecto = 15m })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await cli.GetFromJsonAsync<ProveedorResp>($"/proveedores/{proveedor.Id}"))!.AgricultorId.Should().BeNull();
    }

    [Fact]
    public async Task Toma_la_ficha_de_proveedor_de_su_nif_y_no_admite_la_de_otro()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var suya = await LeerAsync<ProveedorResp>(await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Amparo Soler Climent", NifFiscal = "44444444A" }), HttpStatusCode.Created);
        var ajena = await LeerAsync<ProveedorResp>(await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Suministros Agrícolas SL", NifFiscal = "B12345674" }), HttpStatusCode.Created);
        var agricultor = await LeerAsync<FiscalResp>(await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Amparo Soler Climent", NifFiscal = "44444444A" }), HttpStatusCode.Created);

        (await ProblemaAsync(await cli.PostAsJsonAsync($"/agricultores/{agricultor.Id}/proveedor", new { ProveedorId = ajena.Id }), HttpStatusCode.BadRequest))
            .Codigo.Should().Be("agricultor.proveedor_otro_nif");

        var vinculado = await LeerAsync<FiscalResp>(await cli.PostAsJsonAsync($"/agricultores/{agricultor.Id}/proveedor", new { }));
        vinculado.ProveedorId.Should().Be(suya.Id, "su NIF ya tenía una ficha de proveedor: no se crea otra");
        (await cli.GetFromJsonAsync<ProveedorResp>($"/proveedores/{suya.Id}"))!.RegimenIva.Should().Be("Agricultura");

        // Con esa ficha ya se compra a este agricultor: otro del mismo NIF no puede usarla.
        var segundo = await LeerAsync<FiscalResp>(await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Amparo Soler Climent", NombreComercial = "Finca El Pla", NifFiscal = "44444444A" }), HttpStatusCode.Created);
        (await ProblemaAsync(await cli.PostAsJsonAsync($"/agricultores/{segundo.Id}/proveedor", new { ProveedorId = suya.Id }), HttpStatusCode.Conflict))
            .Codigo.Should().Be("agricultor.proveedor_de_otro");
    }

    [Fact]
    public async Task Si_su_nif_tiene_varias_fichas_de_proveedor_hay_que_elegir()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var una = await LeerAsync<ProveedorResp>(await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Rafael Boix", NifFiscal = "55555555K" }), HttpStatusCode.Created);
        await LeerAsync<ProveedorResp>(await cli.PostAsJsonAsync("/proveedores", new { Nombre = "Rafael Boix", NombreComercial = "Boix Transporte", NifFiscal = "55555555K" }), HttpStatusCode.Created);
        var agricultor = await LeerAsync<FiscalResp>(await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Rafael Boix", NifFiscal = "55555555K" }), HttpStatusCode.Created);

        var elegir = await ProblemaAsync(await cli.PostAsync(new Uri($"/agricultores/{agricultor.Id}/proveedor", UriKind.Relative), content: null), HttpStatusCode.Conflict);
        elegir.Codigo.Should().Be("agricultor.proveedor_elegir");
        elegir.Title.Should().Contain("2 fichas de proveedor");

        (await LeerAsync<FiscalResp>(await cli.PostAsJsonAsync($"/agricultores/{agricultor.Id}/proveedor", new { ProveedorId = una.Id }))).ProveedorId.Should().Be(una.Id);
    }

    [Fact]
    public async Task Sin_nif_no_se_le_crea_ficha_de_proveedor()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var agricultor = await LeerAsync<FiscalResp>(await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Sin papeles" }), HttpStatusCode.Created);

        (await ProblemaAsync(await cli.PostAsync(new Uri($"/agricultores/{agricultor.Id}/proveedor", UriKind.Relative), content: null), HttpStatusCode.BadRequest))
            .Codigo.Should().Be("agricultor.proveedor_sin_nif");
    }

    [Fact]
    public async Task Baja_reactivacion_y_socio_que_deja_de_serlo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var a = await LeerAsync<FiscalResp>(await cli.PostAsJsonAsync("/agricultores",
            new { Nombre = "Socio Antiguo", EsSocio = true, NumeroSocio = "S-3", FechaAlta = "2010-02-01" }), HttpStatusCode.Created);

        (await ProblemaAsync(await cli.PutAsJsonAsync($"/agricultores/{a.Id}", new { FechaBajaSocio = "2009-12-31" }), HttpStatusCode.BadRequest))
            .Codigo.Should().Be("agricultor.baja_socio_anterior");
        (await LeerAsync<FiscalResp>(await cli.PutAsJsonAsync($"/agricultores/{a.Id}", new { FechaBajaSocio = "2025-12-31" }))).FechaBajaSocio.Should().Be(new DateOnly(2025, 12, 31));

        var baja = await LeerAsync<BajaResp>(await cli.PostAsync(new Uri($"/agricultores/{a.Id}/baja", UriKind.Relative), content: null));
        baja.Activo.Should().BeFalse();
        (await cli.GetFromJsonAsync<List<FiscalResp>>("/agricultores"))!.Should().NotContain(x => x.Id == a.Id);
        var deBaja = (await cli.GetFromJsonAsync<List<FiscalResp>>("/agricultores?incluirInactivos=true"))!.Single(x => x.Id == a.Id);
        deBaja.Activo.Should().BeFalse();
        deBaja.FechaBaja.Should().NotBeNull();

        (await LeerAsync<BajaResp>(await cli.PostAsync(new Uri($"/agricultores/{a.Id}/reactivar", UriKind.Relative), content: null))).Activo.Should().BeTrue();
        var reactivado = await cli.GetFromJsonAsync<FiscalResp>($"/agricultores/{a.Id}");
        reactivado!.Activo.Should().BeTrue();
        reactivado.FechaBaja.Should().BeNull();

        // Editarlo con Activo = true también lo reactiva (antes solo se podía desactivar).
        await LeerAsync<FiscalResp>(await cli.PutAsJsonAsync($"/agricultores/{a.Id}", new { Activo = false }));
        (await LeerAsync<FiscalResp>(await cli.PutAsJsonAsync($"/agricultores/{a.Id}", new { Activo = true }))).Activo.Should().BeTrue();
    }

    [Fact]
    public async Task Busca_por_texto_en_nombre_y_numero_de_socio()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/agricultores", new { Nombre = "Cooperativa Norte", PorcentajeIrpfDefecto = 0m, EsSocio = true, NumeroSocio = "NORTE-9" });

        var porNombre = await cli.GetFromJsonAsync<Pagina>("/agricultores/buscar?texto=Cooperativa");
        porNombre!.Elementos.Should().Contain(a => a.Nombre == "Cooperativa Norte");

        var porSocio = await cli.GetFromJsonAsync<Pagina>("/agricultores/buscar?texto=NORTE-9");
        porSocio!.Elementos.Should().Contain(a => a.NumeroSocio == "NORTE-9");
    }
}
