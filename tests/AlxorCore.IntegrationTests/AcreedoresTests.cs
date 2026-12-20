using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Acreedores con tipo (T5b): catálogo de tipos con su propuesta fiscal, tipo guardado en la ficha y
/// descartado si deja de ser acreedor, lista filtrada por clase y tipo, e importación CSV que aplica la
/// propuesta del tipo a las columnas vacías.
/// </summary>
public sealed class AcreedoresTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AcreedoresTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);

    private sealed record TipoResp(string Tipo, string Nombre, string Descripcion, string CuentaGasto, string RegimenIva, string? CodigoIvaDefecto,
        decimal IrpfPersonaFisica, decimal IrpfEntidad, string? ClaveRetencion);

    private sealed record ProveedorResp(Guid Id, string Nombre, bool EsAcreedor, string? TipoAcreedor, decimal PorcentajeIrpfDefecto, string? ClaveRetencion,
        string RegimenIva, string? CodigoIvaDefecto);

    private sealed record ProblemaResp(string? Title, string? Codigo);

    private sealed record ErrorFila(int Fila, string Mensaje);

    private sealed record ResultadoImportacion(int Total, int Correctas, int Importadas, bool Previsualizacion, IReadOnlyList<ErrorFila> Errores);

    private static async Task<Guid> CrearAsync(HttpClient c, object cuerpo)
    {
        var r = await c.PostAsJsonAsync("/proveedores", cuerpo);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    [Fact]
    public async Task El_catalogo_de_tipos_trae_la_cuenta_y_la_propuesta_fiscal_de_cada_uno()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        var tipos = (await c.GetFromJsonAsync<List<TipoResp>>("/proveedores/tipos-acreedor"))!;

        tipos.Select(t => t.Tipo).Should().Equal("Servicios", "Profesional", "Arrendador", "Suministros", "Transportista", "Comisionista", "Aseguradora", "Financiera", "Administracion");
        var profesional = tipos.Single(t => t.Tipo == "Profesional");
        profesional.CuentaGasto.Should().Be("623");
        profesional.IrpfPersonaFisica.Should().Be(15m);
        profesional.IrpfEntidad.Should().Be(0m);
        profesional.ClaveRetencion.Should().Be("G01");
        tipos.Single(t => t.Tipo == "Arrendador").Should().Match<TipoResp>(t => t.IrpfEntidad == 19m && t.ClaveRetencion == "ARR");
        tipos.Single(t => t.Tipo == "Aseguradora").RegimenIva.Should().Be("Exento");
        tipos.Single(t => t.Tipo == "Administracion").CodigoIvaDefecto.Should().Be("NOSUJETO");
    }

    [Fact]
    public async Task La_ficha_guarda_el_tipo_y_lo_descarta_si_deja_de_ser_acreedor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = await CrearAsync(c, new { Nombre = "Gestoría Martínez", NifFiscal = "12345678Z", EsAcreedor = true, TipoAcreedor = "Profesional", PorcentajeIrpfDefecto = 15m, ClaveRetencion = "G01" });

        var ficha = (await c.GetFromJsonAsync<ProveedorResp>($"/proveedores/{id}"))!;
        ficha.EsAcreedor.Should().BeTrue();
        ficha.TipoAcreedor.Should().Be("Profesional");

        // Un PUT parcial que no lo toca lo conserva.
        (await c.PutAsJsonAsync($"/proveedores/{id}", new { Email = "gestoria@ejemplo.es" })).StatusCode.Should().Be(HttpStatusCode.OK);
        (await c.GetFromJsonAsync<ProveedorResp>($"/proveedores/{id}"))!.TipoAcreedor.Should().Be("Profesional");

        // Deja de ser acreedor: el tipo se descarta aunque el PUT no lo mande.
        (await c.PutAsJsonAsync($"/proveedores/{id}", new { EsAcreedor = false })).StatusCode.Should().Be(HttpStatusCode.OK);
        ficha = (await c.GetFromJsonAsync<ProveedorResp>($"/proveedores/{id}"))!;
        ficha.EsAcreedor.Should().BeFalse();
        ficha.TipoAcreedor.Should().BeNull();

        // Un proveedor de la actividad con tipo de acreedor: el tipo no se guarda.
        var otro = await CrearAsync(c, new { Nombre = "Envases SL", NifFiscal = "B12345674", EsAcreedor = false, TipoAcreedor = "Suministros" });
        (await c.GetFromJsonAsync<ProveedorResp>($"/proveedores/{otro}"))!.TipoAcreedor.Should().BeNull();
    }

    [Fact]
    public async Task Un_tipo_que_no_existe_se_rechaza()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = await CrearAsync(c, new { Nombre = "Seguros Levante SA", NifFiscal = "A58818501", EsAcreedor = true, TipoAcreedor = "Aseguradora" });

        var r = await c.PutAsJsonAsync($"/proveedores/{id}", new { TipoAcreedor = 99 });

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be("proveedor.tipo_acreedor_invalido");
        (await c.GetFromJsonAsync<ProveedorResp>($"/proveedores/{id}"))!.TipoAcreedor.Should().Be("Aseguradora");

        var mal = await c.PutAsJsonAsync($"/proveedores/{id}", new { TipoAcreedor = "Fontanero" });
        mal.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task La_lista_filtra_por_clase_y_por_tipo_de_acreedor()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, new { Nombre = "Envases SL", NifFiscal = "B12345674" });
        await CrearAsync(c, new { Nombre = "Iberdrola", EsAcreedor = true, TipoAcreedor = "Suministros" });
        await CrearAsync(c, new { Nombre = "Locales Centro SL", EsAcreedor = true, TipoAcreedor = "Arrendador" });
        await CrearAsync(c, new { Nombre = "Acreedor sin tipo", EsAcreedor = true });

        var acreedores = (await c.GetFromJsonAsync<List<ProveedorResp>>("/proveedores?clase=acreedor"))!;
        acreedores.Select(p => p.Nombre).Should().BeEquivalentTo(["Iberdrola", "Locales Centro SL", "Acreedor sin tipo"]);
        (await c.GetFromJsonAsync<List<ProveedorResp>>("/proveedores?clase=proveedor"))!.Select(p => p.Nombre).Should().Equal("Envases SL");
        (await c.GetFromJsonAsync<List<ProveedorResp>>("/proveedores?clase=acreedor&tipoAcreedor=Arrendador"))!.Select(p => p.Nombre).Should().Equal("Locales Centro SL");
        (await c.GetFromJsonAsync<List<ProveedorResp>>("/proveedores"))!.Should().HaveCount(4);

        var r = await c.GetAsync("/proveedores?clase=cliente");
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await r.Content.ReadFromJsonAsync<ProblemaResp>())!.Codigo.Should().Be("proveedor.clase_invalida");

        // La búsqueda paginada filtra igual, en la base de datos.
        var pagina = (await c.GetFromJsonAsync<PaginaResp>("/proveedores/buscar?clase=acreedor"))!;
        pagina.Total.Should().Be(3);
        (await c.GetFromJsonAsync<PaginaResp>("/proveedores/buscar?clase=acreedor&tipoAcreedor=Suministros"))!.Elementos.Select(p => p.Nombre).Should().Equal("Iberdrola");
        (await c.GetFromJsonAsync<PaginaResp>("/proveedores/buscar?clase=proveedor&texto=env"))!.Elementos.Select(p => p.Nombre).Should().Equal("Envases SL");
        (await c.GetAsync("/proveedores/buscar?clase=otra")).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    private sealed record PaginaResp(List<ProveedorResp> Elementos, int Total);

    [Fact]
    public async Task La_importacion_aplica_la_propuesta_del_tipo_a_las_columnas_vacias()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var csv = "nombre;nif;tipo acreedor;irpf;clave retención;régimen iva;iva;acreedor\n"
            + "Laura Gómez Asesora;12345678Z;profesional;;;;;\n"
            + "Locales Centro SL;B12345674;Alquiler;;;;;\n"
            + "Seguros Levante SA;A58818501;aseguradora;;;;;\n"
            + "Ayuntamiento;;Administración;;;;;\n"
            + "Abogada en su inicio;X1234567L;Profesional;7;G01;;;\n"
            + "Limpiezas Sol SL;;;;;;;sí\n"
            + "Fontanería Raro;;fontanero;;;;;";

        var r = (await (await c.PostAsJsonAsync("/proveedores/importar", new { Contenido = csv, Previsualizar = false })).Content.ReadFromJsonAsync<ResultadoImportacion>())!;

        r.Importadas.Should().Be(6, string.Join(" | ", r.Errores.Select(e => e.Mensaje)));
        r.Errores.Select(e => e.Fila).Should().Equal(8);
        var lista = (await c.GetFromJsonAsync<List<ProveedorResp>>("/proveedores"))!;
        lista.Single(p => p.Nombre == "Laura Gómez Asesora").Should().Match<ProveedorResp>(p =>
            p.EsAcreedor && p.TipoAcreedor == "Profesional" && p.PorcentajeIrpfDefecto == 15m && p.ClaveRetencion == "G01");
        lista.Single(p => p.Nombre == "Locales Centro SL").Should().Match<ProveedorResp>(p =>
            p.TipoAcreedor == "Arrendador" && p.PorcentajeIrpfDefecto == 19m && p.ClaveRetencion == "ARR");
        lista.Single(p => p.Nombre == "Seguros Levante SA").Should().Match<ProveedorResp>(p => p.RegimenIva == "Exento" && p.PorcentajeIrpfDefecto == 0m);
        lista.Single(p => p.Nombre == "Ayuntamiento").CodigoIvaDefecto.Should().Be("NOSUJETO");
        lista.Single(p => p.Nombre == "Abogada en su inicio").PorcentajeIrpfDefecto.Should().Be(7m);
        lista.Single(p => p.Nombre == "Limpiezas Sol SL").Should().Match<ProveedorResp>(p => p.EsAcreedor && p.TipoAcreedor == null);
    }
}
