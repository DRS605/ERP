using System.Net;
using System.Net.Http.Json;
using System.Text;
using AlxorCore.Api.Endpoints.Implantacion;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de <b>implantación</b>: exportar la configuración de una empresa como
/// plantilla y clonarla en otra. Es la herramienta base para implantar clientes de forma rápida y
/// repetible. La importación es aditiva e idempotente (no duplica lo ya existente).
/// </summary>
public sealed class ImplantacionEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ImplantacionEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record CentroResp(Guid Id, string Codigo, string Nombre, bool Activo);
    private sealed record RolResp(string Codigo, string Nombre, bool EsSistema, string[] Permisos);
    private sealed record CampoResp(Guid Id, string Entidad, string Clave, string Etiqueta, string Tipo, bool Obligatorio, int Orden, string[] Opciones, bool Activo);
    private sealed record ModuloResp(string Clave, string Nombre, string Grupo, int PlanMinimo, bool Nucleo, bool IncluidoEnPlan, bool Activo, bool Personalizado);

    [Fact]
    public async Task Exporta_la_configuracion_y_la_clona_en_otra_empresa_sin_duplicar()
    {
        // --- Empresa origen: montamos una configuración de referencia ---
        var (origen, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        (await origen.PutAsJsonAsync("/modulos/produccion", new { Activo = true }))
            .IsSuccessStatusCode.Should().BeTrue();
        (await origen.PostAsJsonAsync("/roles", new { Nombre = "Almacén", Permisos = new[] { "inventario.leer" } }))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await origen.PostAsJsonAsync("/personalizacion/campos",
            new { Entidad = "cliente", Clave = (string?)null, Etiqueta = "Nº de socio", Tipo = "Texto", Obligatorio = false, Orden = 0, Opciones = (string?)null }))
            .StatusCode.Should().Be(HttpStatusCode.Created);
        (await origen.PostAsJsonAsync("/centros-coste", new { Codigo = "ADM", Nombre = "Administración", Activo = true }))
            .StatusCode.Should().Be(HttpStatusCode.Created);

        // --- Exportamos la plantilla (JSON) ---
        var exportar = await origen.GetAsync(new Uri("/implantacion/plantilla", UriKind.Relative));
        exportar.StatusCode.Should().Be(HttpStatusCode.OK);
        var plantillaJson = await exportar.Content.ReadAsStringAsync();
        plantillaJson.Should().Contain("produccion").And.Contain("Almacén").And.Contain("ADM");

        // --- Empresa destino (otro tenant): importamos la misma plantilla ---
        var (destino, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var importar = await destino.PostAsync(new Uri("/implantacion/plantilla", UriKind.Relative),
            new StringContent(plantillaJson, Encoding.UTF8, "application/json"));
        importar.StatusCode.Should().Be(HttpStatusCode.OK);

        var resumen = await importar.Content.ReadFromJsonAsync<ResumenImportacion>();
        resumen!.Modulos.Aplicados.Should().BeGreaterThanOrEqualTo(1);
        resumen.Roles.Aplicados.Should().BeGreaterThanOrEqualTo(1);
        resumen.Campos.Aplicados.Should().BeGreaterThanOrEqualTo(1);
        resumen.Centros.Aplicados.Should().BeGreaterThanOrEqualTo(1);

        // --- La configuración aparece en el destino ---
        (await destino.GetFromJsonAsync<List<CentroResp>>("/centros-coste"))!
            .Should().Contain(c => c.Codigo == "ADM");
        (await destino.GetFromJsonAsync<List<RolResp>>("/roles"))!
            .Should().Contain(r => r.Nombre == "Almacén" && !r.EsSistema);
        (await destino.GetFromJsonAsync<List<CampoResp>>("/personalizacion/campos"))!
            .Should().Contain(c => c.Etiqueta == "Nº de socio" && c.Entidad == "cliente");
        (await destino.GetFromJsonAsync<List<ModuloResp>>("/modulos"))!
            .Should().Contain(m => m.Clave == "produccion" && m.Personalizado && m.Activo);

        // --- Reimportar es idempotente: lo ya existente se omite, no se duplica ---
        var reimportar = await destino.PostAsync(new Uri("/implantacion/plantilla", UriKind.Relative),
            new StringContent(plantillaJson, Encoding.UTF8, "application/json"));
        var resumen2 = await reimportar.Content.ReadFromJsonAsync<ResumenImportacion>();
        resumen2!.Roles.Omitidos.Should().BeGreaterThanOrEqualTo(1);
        resumen2.Campos.Omitidos.Should().BeGreaterThanOrEqualTo(1);
        resumen2.Centros.Omitidos.Should().BeGreaterThanOrEqualTo(1);

        (await destino.GetFromJsonAsync<List<CentroResp>>("/centros-coste"))!
            .Count(c => c.Codigo == "ADM").Should().Be(1);
    }

    [Fact]
    public async Task Exportar_exige_permiso_de_ajustes()
    {
        // Un usuario autenticado sin empresa seleccionada no debe poder exportar.
        var cliente = await Ayudas.AutenticadoAsync(_fabrica);
        var r = await cliente.GetAsync(new Uri("/implantacion/plantilla", UriKind.Relative));
        r.StatusCode.Should().BeOneOf(HttpStatusCode.BadRequest, HttpStatusCode.Forbidden);
    }
}
