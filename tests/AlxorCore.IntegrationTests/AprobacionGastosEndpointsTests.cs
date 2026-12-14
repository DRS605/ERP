using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración del <b>workflow de aprobación de gastos por umbral</b>: un gasto que supera
/// el umbral queda pendiente (sin contabilizar), no lo puede aprobar su propio solicitante (SoD), y al
/// aprobarlo otro usuario pasa a registrado.
/// </summary>
public sealed class AprobacionGastosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AprobacionGastosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record GastoResp(Guid Id, decimal Total, string Estado);
    private sealed record SolicitudResp(Guid Id, string TipoDocumento, Guid DocumentoId, decimal Importe, string Estado);
    private sealed record InvitarResp(Guid UsuarioId, bool Creado, string? EnlaceContrasena);
    private sealed record LoginResp(string Token);
    private sealed record SeleccionResp(string Token, Guid EmpresaId);

    [Fact]
    public async Task Gasto_sobre_umbral_queda_pendiente_y_lo_aprueba_otro_usuario()
    {
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);

        // Regla: los gastos ≥ 1000 € requieren aprobación.
        var regla = await cli.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Gasto", UmbralImporte = 1000m, Activa = true });
        regla.StatusCode.Should().Be(HttpStatusCode.OK);

        // Gasto por debajo del umbral → se registra directamente.
        var bajo = await (await cli.PostAsJsonAsync("/gastos", new { Concepto = "Café", BaseImponible = 100m, CodigoIva = "IVA21" }))
            .Content.ReadFromJsonAsync<GastoResp>();
        bajo!.Estado.Should().Be("Registrado");

        // Gasto por encima del umbral → queda pendiente de aprobación.
        var alto = await (await cli.PostAsJsonAsync("/gastos", new { Concepto = "Obra grande", BaseImponible = 5000m, CodigoIva = "IVA21" }))
            .Content.ReadFromJsonAsync<GastoResp>();
        alto!.Estado.Should().Be("PendienteAprobacion");

        // Se ha abierto una solicitud de aprobación para ese gasto.
        var pendientes = await cli.GetFromJsonAsync<List<SolicitudResp>>("/aprobaciones/solicitudes?estado=Pendiente");
        var solicitud = pendientes!.Single(s => s.TipoDocumento == "Gasto" && s.DocumentoId == alto.Id);
        solicitud.Importe.Should().Be(alto.Total);

        // Segregación de funciones: el solicitante no puede aprobar su propio gasto.
        var autoAprobar = await cli.PostAsync(new Uri($"/aprobaciones/solicitudes/{solicitud.Id}/aprobar", UriKind.Relative), content: null);
        autoAprobar.StatusCode.Should().Be(HttpStatusCode.Conflict); // segregación de funciones

        // Segundo usuario (propietario) invitado a la empresa.
        var email = $"jefe{Guid.NewGuid():N}@ejemplo.com";
        var invitado = await (await cli.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Jefa", Rol = "propietario" }))
            .Content.ReadFromJsonAsync<InvitarResp>();
        invitado!.EnlaceContrasena.Should().NotBeNullOrEmpty();

        var cli2 = _fabrica.CreateClient();
        (await cli2.PostAsJsonAsync("/auth/restablecer", new { Token = invitado.EnlaceContrasena, NuevaContrasena = "contrasena123" }))
            .IsSuccessStatusCode.Should().BeTrue();
        var login2 = await (await cli2.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" }))
            .Content.ReadFromJsonAsync<LoginResp>();
        cli2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login2!.Token);
        var sel2 = await (await cli2.PostAsync(new Uri($"/empresas/{empresaId}/seleccionar", UriKind.Relative), content: null))
            .Content.ReadFromJsonAsync<SeleccionResp>();
        cli2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sel2!.Token);

        // El segundo usuario aprueba: el gasto pasa a registrado.
        var aprobar = await cli2.PostAsync(new Uri($"/aprobaciones/solicitudes/{solicitud.Id}/aprobar", UriKind.Relative), content: null);
        aprobar.IsSuccessStatusCode.Should().BeTrue();

        var gasto = await cli.GetFromJsonAsync<GastoResp>($"/gastos/{alto.Id}");
        gasto!.Estado.Should().Be("Registrado");
    }

    [Fact]
    public async Task Rechazar_un_gasto_pendiente_lo_anula()
    {
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Gasto", UmbralImporte = 500m, Activa = true });

        var alto = await (await cli.PostAsJsonAsync("/gastos", new { Concepto = "Equipo caro", BaseImponible = 2000m, CodigoIva = "IVA21" }))
            .Content.ReadFromJsonAsync<GastoResp>();
        alto!.Estado.Should().Be("PendienteAprobacion");

        var solicitud = (await cli.GetFromJsonAsync<List<SolicitudResp>>("/aprobaciones/solicitudes?estado=Pendiente"))!
            .Single(s => s.DocumentoId == alto.Id);

        // Segundo usuario que rechaza.
        var email = $"jefe{Guid.NewGuid():N}@ejemplo.com";
        var invitado = await (await cli.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Jefa", Rol = "propietario" }))
            .Content.ReadFromJsonAsync<InvitarResp>();
        var cli2 = _fabrica.CreateClient();
        await cli2.PostAsJsonAsync("/auth/restablecer", new { Token = invitado!.EnlaceContrasena, NuevaContrasena = "contrasena123" });
        var login2 = await (await cli2.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" })).Content.ReadFromJsonAsync<LoginResp>();
        cli2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login2!.Token);
        var sel2 = await (await cli2.PostAsync(new Uri($"/empresas/{empresaId}/seleccionar", UriKind.Relative), content: null)).Content.ReadFromJsonAsync<SeleccionResp>();
        cli2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sel2!.Token);

        var rechazar = await cli2.PostAsJsonAsync($"/aprobaciones/solicitudes/{solicitud.Id}/rechazar", new { Motivo = "Fuera de presupuesto" });
        rechazar.IsSuccessStatusCode.Should().BeTrue();

        var gasto = await cli.GetFromJsonAsync<GastoResp>($"/gastos/{alto.Id}");
        gasto!.Estado.Should().Be("Anulado");
    }
}
