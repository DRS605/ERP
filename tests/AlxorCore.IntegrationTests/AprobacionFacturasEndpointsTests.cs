using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración del <b>workflow de aprobación de facturas de venta por umbral</b>: una
/// emisión que supera el umbral no emite la factura (queda pendiente de aprobación); el solicitante no
/// puede aprobarla (SoD); al aprobarla otro usuario se emite de verdad y aparece en la lista; al
/// rechazarla no se emite ninguna factura.
/// </summary>
public sealed class AprobacionFacturasEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;
    public AprobacionFacturasEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ClienteResp(Guid Id);
    private sealed record FacturaResp(Guid Id, string NumeroCompleto, decimal Total, string Estado);
    private sealed record FacturaResumen(Guid Id, string NumeroCompleto, decimal Total, string Estado);
    private sealed record SolicitudResp(Guid Id, string TipoDocumento, Guid DocumentoId, decimal Importe, string Estado);
    private sealed record LineaResp(string Descripcion);
    private sealed record ConLineasResp(List<LineaResp> Lineas);
    private sealed record InvitarResp(Guid UsuarioId, bool Creado, string? EnlaceContrasena);
    private sealed record LoginResp(string Token);
    private sealed record SeleccionResp(string Token, Guid EmpresaId);

    private static async Task<Guid> CrearClienteAsync(HttpClient cli)
    {
        var r = await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente Grande SL", NifFiscal = "B12345674" });
        return (await r.Content.ReadFromJsonAsync<ClienteResp>())!.Id;
    }

    private static Task<HttpResponseMessage> EmitirAsync(HttpClient cli, Guid clienteId, decimal cantidad, decimal precio) =>
        cli.PostAsJsonAsync("/facturas", new { ClienteId = clienteId, Lineas = new[] { new { Cantidad = cantidad, Descripcion = "Servicio", PrecioUnitario = precio, CodigoIva = "IVA21" } } });

    private async Task<HttpClient> SegundoPropietarioAsync(HttpClient cli, Guid empresaId)
    {
        var email = $"jefe{Guid.NewGuid():N}@ejemplo.com";
        var invitado = await (await cli.PostAsJsonAsync("/usuarios/invitar", new { Email = email, Nombre = "Jefa", Rol = "propietario" }))
            .Content.ReadFromJsonAsync<InvitarResp>();
        var cli2 = _fabrica.CreateClient();
        await cli2.PostAsJsonAsync("/auth/restablecer", new { Token = invitado!.EnlaceContrasena, NuevaContrasena = "contrasena123" });
        var login2 = await (await cli2.PostAsJsonAsync("/auth/login", new { Email = email, Contrasena = "contrasena123" })).Content.ReadFromJsonAsync<LoginResp>();
        cli2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", login2!.Token);
        var sel2 = await (await cli2.PostAsync(new Uri($"/empresas/{empresaId}/seleccionar", UriKind.Relative), content: null)).Content.ReadFromJsonAsync<SeleccionResp>();
        cli2.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", sel2!.Token);
        return cli2;
    }

    [Fact]
    public async Task Factura_sobre_umbral_no_se_emite_hasta_que_la_aprueba_otro_usuario()
    {
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cli);
        await cli.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Factura", UmbralImporte = 1000m, Activa = true });

        // Bajo umbral → se emite directamente (tiene número).
        var baja = await (await EmitirAsync(cli, clienteId, 1m, 100m)).Content.ReadFromJsonAsync<FacturaResp>();
        baja!.Estado.Should().Be("Emitida");
        baja.NumeroCompleto.Should().EndWith("/000001");

        // Sobre umbral → NO se emite: queda pendiente de aprobación (sin número).
        var alta = await (await EmitirAsync(cli, clienteId, 10m, 500m)).Content.ReadFromJsonAsync<FacturaResp>();
        alta!.Estado.Should().Be("PendienteAprobacion");
        alta.Total.Should().Be(6050m);

        // No se ha emitido ninguna factura nueva (sigue solo la de número 1).
        var antes = await cli.GetFromJsonAsync<List<FacturaResumen>>("/facturas");
        antes!.Count(f => f.Estado == "Emitida").Should().Be(1);

        // Se abrió la solicitud; el solicitante no puede aprobarla (SoD).
        var solicitud = (await cli.GetFromJsonAsync<List<SolicitudResp>>("/aprobaciones/solicitudes?estado=Pendiente"))!
            .Single(s => s.TipoDocumento == "Factura" && s.DocumentoId == alta.Id);
        solicitud.Importe.Should().Be(6050m);
        (await cli.PostAsync(new Uri($"/aprobaciones/solicitudes/{solicitud.Id}/aprobar", UriKind.Relative), content: null))
            .StatusCode.Should().Be(HttpStatusCode.Conflict);

        // Otro propietario aprueba → la factura se emite de verdad y aparece en la lista con número.
        var cli2 = await SegundoPropietarioAsync(cli, empresaId);
        (await cli2.PostAsync(new Uri($"/aprobaciones/solicitudes/{solicitud.Id}/aprobar", UriKind.Relative), content: null))
            .IsSuccessStatusCode.Should().BeTrue();

        var despues = await cli.GetFromJsonAsync<List<FacturaResumen>>("/facturas");
        despues!.Count(f => f.Estado == "Emitida").Should().Be(2);
        despues.Should().Contain(f => f.Total == 6050m && f.NumeroCompleto.EndsWith("/000002"));
    }

    [Fact]
    public async Task Al_aprobarla_se_emite_con_los_precios_del_dia_en_que_se_pidio()
    {
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = (await (await cli.PostAsJsonAsync("/productos", new { Nombre = "Con tarifa", PrecioUnitario = 20m, PrecioCompra = 0m, CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<ClienteResp>())!.Id;
        var tarifa = (await (await cli.PostAsJsonAsync("/tarifas", new { Nombre = "General", EsDefecto = true, PermiteCambiarPrecio = false })).Content.ReadFromJsonAsync<ClienteResp>())!.Id;
        (await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto, Precio = 12m, DescuentoPorcentaje = 5m })).IsSuccessStatusCode.Should().BeTrue();
        await cli.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Factura", UmbralImporte = 1m, Activa = true });
        var pedida = await (await cli.PostAsJsonAsync("/facturas", new { ClienteId = await CrearClienteAsync(cli), Lineas = new[] { new { ProductoId = producto, Cantidad = 10m } } }))
            .Content.ReadFromJsonAsync<FacturaResp>();
        pedida!.Should().Match<FacturaResp>(f => f.Estado == "PendienteAprobacion" && f.Total == 137.94m); // 10 × 12 − 5 % + 21 %

        (await cli.PutAsJsonAsync($"/tarifas/{tarifa}/precios", new { ProductoId = producto, Precio = 99m })).IsSuccessStatusCode.Should().BeTrue();
        var solicitud = (await cli.GetFromJsonAsync<List<SolicitudResp>>("/aprobaciones/solicitudes?estado=Pendiente"))!.Single(s => s.DocumentoId == pedida!.Id);
        var cli2 = await SegundoPropietarioAsync(cli, empresaId);
        (await cli2.PostAsync(new Uri($"/aprobaciones/solicitudes/{solicitud.Id}/aprobar", UriKind.Relative), content: null)).IsSuccessStatusCode.Should().BeTrue();

        (await cli.GetFromJsonAsync<List<FacturaResumen>>("/facturas"))!.Single(f => f.Estado == "Emitida").Total.Should().Be(137.94m);
    }

    [Fact]
    public async Task Al_aprobarla_lleva_los_cargos_con_los_que_se_pidio_aunque_la_empresa_haya_cambiado_los_suyos()
    {
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var producto = (await (await cli.PostAsJsonAsync("/productos", new { Nombre = "Con transporte", Tipo = "Bien", PrecioUnitario = 20m, PrecioCompra = 0m, CodigoIva = "IVA21" })).Content.ReadFromJsonAsync<ClienteResp>())!.Id;
        object Gestion(decimal valor) => new { Concepto = "Gestión", Valor = valor, CodigoIva = "IVA21", Calculo = "Importe" };
        var gestion = (await (await cli.PostAsJsonAsync("/parametros/cargos-defecto", Gestion(2m))).Content.ReadFromJsonAsync<ClienteResp>())!.Id;
        await cli.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Factura", UmbralImporte = 1m, Activa = true });
        var pedida = await (await cli.PostAsJsonAsync("/facturas", new
        {
            ClienteId = await CrearClienteAsync(cli), Lineas = new object[] { new { ProductoId = producto, Cantidad = 10m }, new { Descripcion = "Montaje", Cantidad = 1m, PrecioUnitario = 40m, CodigoIva = "IVA21" } },
            Cargos = new object[] { new { Concepto = "Transporte", Valor = 10m, Destino = "EnElPrecio" }, new { Concepto = "Etiquetado", Valor = 3m, Linea = 1 } },
        })).Content.ReadFromJsonAsync<FacturaResp>();
        pedida!.Total.Should().Be(308.55m, "(10 × 21 + 3 + 40 + 2) + 21 %");

        (await cli.PutAsJsonAsync($"/parametros/cargos-defecto/{gestion}", Gestion(50m))).IsSuccessStatusCode.Should().BeTrue();
        var solicitud = (await cli.GetFromJsonAsync<List<SolicitudResp>>("/aprobaciones/solicitudes?estado=Pendiente"))!.Single(s => s.DocumentoId == pedida!.Id);
        var cli2 = await SegundoPropietarioAsync(cli, empresaId);
        (await cli2.PostAsync(new Uri($"/aprobaciones/solicitudes/{solicitud.Id}/aprobar", UriKind.Relative), content: null)).IsSuccessStatusCode.Should().BeTrue();

        var emitida = (await cli.GetFromJsonAsync<List<FacturaResp>>("/facturas"))!.Single(f => f.Estado == "Emitida");
        emitida.Total.Should().Be(308.55m);
        (await cli.GetFromJsonAsync<ConLineasResp>($"/facturas/{emitida.Id}"))!.Lineas.Select(l => l.Descripcion).Should().Equal(["Con transporte", "Etiquetado", "Montaje", "Gestión"], "cada concepto sigue en su línea");
    }

    [Fact]
    public async Task Rechazar_una_factura_pendiente_no_emite_nada()
    {
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = await CrearClienteAsync(cli);
        await cli.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Factura", UmbralImporte = 500m, Activa = true });

        var alta = await (await EmitirAsync(cli, clienteId, 5m, 400m)).Content.ReadFromJsonAsync<FacturaResp>();
        alta!.Estado.Should().Be("PendienteAprobacion");

        var solicitud = (await cli.GetFromJsonAsync<List<SolicitudResp>>("/aprobaciones/solicitudes?estado=Pendiente"))!
            .Single(s => s.TipoDocumento == "Factura" && s.DocumentoId == alta.Id);

        var cli2 = await SegundoPropietarioAsync(cli, empresaId);
        (await cli2.PostAsJsonAsync($"/aprobaciones/solicitudes/{solicitud.Id}/rechazar", new { Motivo = "No autorizada" }))
            .IsSuccessStatusCode.Should().BeTrue();

        var facturas = await cli.GetFromJsonAsync<List<FacturaResumen>>("/facturas");
        facturas!.Count(f => f.Estado == "Emitida").Should().Be(0);
    }
}
