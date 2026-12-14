using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración del <b>workflow de aprobación de pedidos de compra por umbral</b>: al
/// confirmar un pedido cuyo importe supera el umbral, queda pendiente de aprobación (no se confirma),
/// su propio solicitante no puede aprobarlo (SoD), y al aprobarlo otro usuario pasa a confirmado.
/// </summary>
public sealed class AprobacionPedidosEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AprobacionPedidosEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record PedidoResp(Guid Id, string Estado, decimal Total);
    private sealed record SolicitudResp(Guid Id, string TipoDocumento, Guid DocumentoId, decimal Importe, string Estado);
    private sealed record InvitarResp(Guid UsuarioId, bool Creado, string? EnlaceContrasena);
    private sealed record LoginResp(string Token);
    private sealed record SeleccionResp(string Token, Guid EmpresaId);

    private static Task<HttpResponseMessage> CrearPedidoAsync(HttpClient cli, string proveedor, decimal cantidad, decimal precio) =>
        cli.PostAsJsonAsync("/compras/pedidos", new
        {
            ProveedorTexto = proveedor,
            Lineas = new[] { new { Descripcion = "Material", Cantidad = cantidad, PrecioUnitario = precio } },
        });

    private async Task<HttpClient> SegundoPropietarioAsync(HttpClient cli, Guid empresaId)
    {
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
        return cli2;
    }

    [Fact]
    public async Task Pedido_sobre_umbral_queda_pendiente_y_lo_aprueba_otro_usuario()
    {
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);

        // Regla: los pedidos de compra ≥ 1000 € requieren aprobación.
        var regla = await cli.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Pedido", UmbralImporte = 1000m, Activa = true });
        regla.StatusCode.Should().Be(HttpStatusCode.OK);

        // Pedido por debajo del umbral → se confirma directamente.
        var bajo = (await (await CrearPedidoAsync(cli, "Suministros Ebro SL", 10m, 20m)).Content.ReadFromJsonAsync<PedidoResp>())!;
        bajo.Total.Should().Be(200m);
        var confBajo = (await (await cli.PostAsync(new Uri($"/compras/pedidos/{bajo.Id}/confirmar", UriKind.Relative), content: null))
            .Content.ReadFromJsonAsync<PedidoResp>())!;
        confBajo.Estado.Should().Be("Confirmado");

        // Pedido por encima del umbral → al confirmarlo queda pendiente de aprobación.
        var alto = (await (await CrearPedidoAsync(cli, "Maquinaria Industrial SA", 100m, 50m)).Content.ReadFromJsonAsync<PedidoResp>())!;
        alto.Total.Should().Be(5000m);
        var confAlto = (await (await cli.PostAsync(new Uri($"/compras/pedidos/{alto.Id}/confirmar", UriKind.Relative), content: null))
            .Content.ReadFromJsonAsync<PedidoResp>())!;
        confAlto.Estado.Should().Be("PendienteAprobacion");

        // Se ha abierto una solicitud de aprobación para ese pedido.
        var pendientes = await cli.GetFromJsonAsync<List<SolicitudResp>>("/aprobaciones/solicitudes?estado=Pendiente");
        var solicitud = pendientes!.Single(s => s.TipoDocumento == "Pedido" && s.DocumentoId == alto.Id);
        solicitud.Importe.Should().Be(alto.Total);

        // Segregación de funciones: el solicitante no puede aprobar su propio pedido.
        var autoAprobar = await cli.PostAsync(new Uri($"/aprobaciones/solicitudes/{solicitud.Id}/aprobar", UriKind.Relative), content: null);
        autoAprobar.StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Otro propietario aprueba: el pedido pasa a confirmado y puede seguir su curso.
        var cli2 = await SegundoPropietarioAsync(cli, empresaId);
        var aprobar = await cli2.PostAsync(new Uri($"/aprobaciones/solicitudes/{solicitud.Id}/aprobar", UriKind.Relative), content: null);
        aprobar.IsSuccessStatusCode.Should().BeTrue();

        var pedido = await cli.GetFromJsonAsync<PedidoResp>($"/compras/pedidos/{alto.Id}");
        pedido!.Estado.Should().Be("Confirmado");
    }

    [Fact]
    public async Task Rechazar_un_pedido_pendiente_lo_cancela()
    {
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Pedido", UmbralImporte = 500m, Activa = true });

        var alto = (await (await CrearPedidoAsync(cli, "Maquinaria Industrial SA", 100m, 20m)).Content.ReadFromJsonAsync<PedidoResp>())!;
        alto.Total.Should().Be(2000m);
        var confAlto = (await (await cli.PostAsync(new Uri($"/compras/pedidos/{alto.Id}/confirmar", UriKind.Relative), content: null))
            .Content.ReadFromJsonAsync<PedidoResp>())!;
        confAlto.Estado.Should().Be("PendienteAprobacion");

        var solicitud = (await cli.GetFromJsonAsync<List<SolicitudResp>>("/aprobaciones/solicitudes?estado=Pendiente"))!
            .Single(s => s.TipoDocumento == "Pedido" && s.DocumentoId == alto.Id);

        var cli2 = await SegundoPropietarioAsync(cli, empresaId);
        var rechazar = await cli2.PostAsJsonAsync($"/aprobaciones/solicitudes/{solicitud.Id}/rechazar", new { Motivo = "Fuera de presupuesto" });
        rechazar.IsSuccessStatusCode.Should().BeTrue();

        var pedido = await cli.GetFromJsonAsync<PedidoResp>($"/compras/pedidos/{alto.Id}");
        pedido!.Estado.Should().Be("Cancelado");
    }
}
