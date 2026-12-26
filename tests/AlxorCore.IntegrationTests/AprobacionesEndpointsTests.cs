using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>Aprobaciones por niveles: reglas generales y por centro, firmas en su orden, sustitutos, avisos y segregación de funciones.</summary>
public sealed class AprobacionesEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public AprobacionesEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static async Task<JsonElement> LeerAsync(HttpResponseMessage r)
    {
        var texto = await r.Content.ReadAsStringAsync();
        r.IsSuccessStatusCode.Should().BeTrue(texto);
        return JsonDocument.Parse(texto).RootElement;
    }

    private static async Task<JsonElement> VerAsync(HttpClient c, string ruta) => await LeerAsync(await c.GetAsync(new Uri(ruta, UriKind.Relative)));

    private static async Task<JsonElement> MandarAsync(HttpClient c, string ruta, object? cuerpo = null) => await LeerAsync(await c.PostAsJsonAsync(ruta, cuerpo ?? new { }));

    private static async Task<string> RechazoAsync(Task<HttpResponseMessage> peticion, HttpStatusCode estado)
    {
        var r = await peticion;
        var texto = await r.Content.ReadAsStringAsync();
        r.StatusCode.Should().Be(estado, texto);
        return JsonDocument.Parse(texto).RootElement.GetProperty("codigo").GetString()!;
    }

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string Texto(JsonElement e, string campo) => e.GetProperty(campo).GetString()!;

    /// <summary>Otra persona de la misma empresa, con su sesión.</summary>
    private async Task<(HttpClient Cliente, Guid Id)> OtraPersonaAsync(HttpClient cli, Guid empresaId, string nombre, string rol = "propietario")
    {
        var email = Ayudas.EmailUnico();
        var invitado = await MandarAsync(cli, "/usuarios/invitar", new { Email = email, Nombre = nombre, Rol = rol });
        var suyo = _fabrica.CreateClient();
        (await suyo.PostAsJsonAsync("/auth/restablecer", new { Token = Texto(invitado, "enlaceContrasena"), NuevaContrasena = "contrasena123" })).IsSuccessStatusCode.Should().BeTrue();
        foreach (var (ruta, cuerpo) in new[] { ("/auth/login", (object)new { Email = email, Contrasena = "contrasena123" }), ($"/empresas/{empresaId}/seleccionar", new { }) })
        {
            suyo.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", Texto(await MandarAsync(suyo, ruta, cuerpo), "token"));
        }

        return (suyo, invitado.GetProperty("usuarioId").GetGuid());
    }

    private static async Task ReglaAsync(HttpClient c, string tipo, object[] niveles, Guid? centro = null) =>
        await LeerAsync(await c.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = tipo, Activa = true, CentroCosteId = centro, Niveles = niveles }));

    private static async Task<JsonElement> PedidoAsync(HttpClient c, decimal importe, Guid? centro = null) =>
        await MandarAsync(c, "/compras/pedidos", new { ProveedorTexto = "Maquinaria Industrial SA", CentroCosteId = centro, Confirmar = true, Lineas = new[] { new { Descripcion = "Material", Cantidad = 1m, PrecioUnitario = importe } } });

    private static async Task<JsonElement> SolicitudDeAsync(HttpClient c, string tipo, Guid documento) =>
        (await VerAsync(c, $"/aprobaciones/documento?tipo={tipo}&id={documento}")).EnumerateArray().Last();

    [Fact]
    public async Task Configurar_regla_y_consultar_si_requiere()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        await LeerAsync(await cli.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Factura", UmbralImporte = 1000m, Activa = true }));
        var regla = (await VerAsync(cli, "/aprobaciones/reglas")).EnumerateArray().Should().ContainSingle().Which;
        regla.GetProperty("umbralImporte").GetDecimal().Should().Be(1000m);
        Texto(regla, "tipoNombre").Should().Be("Factura de venta");

        (await VerAsync(cli, "/aprobaciones/requiere?tipoDocumento=Factura&importe=999")).GetProperty("requiere").GetBoolean().Should().BeFalse();
        (await VerAsync(cli, "/aprobaciones/requiere?tipoDocumento=Factura&importe=1500")).GetProperty("requiere").GetBoolean().Should().BeTrue();

        // Con el mismo tipo se cambia, no se duplica; y sin decir los niveles solo cambia el importe del primero.
        await ReglaAsync(cli, "Factura", [new { Desde = 1000m, Nombre = "Administración" }, new { Desde = 9000m, Nombre = "Dirección" }]);
        await LeerAsync(await cli.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Factura", UmbralImporte = 2000m, Activa = true }));
        regla = (await VerAsync(cli, "/aprobaciones/reglas")).EnumerateArray().Should().ContainSingle().Which;
        regla.GetProperty("niveles").EnumerateArray().Select(n => (n.GetProperty("desde").GetDecimal(), Texto(n, "nombre"))).Should().Equal((2000m, "Administración"), (9000m, "Dirección"));

        (await RechazoAsync(cli.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Pago", UmbralImporte = 1m, Activa = true }), HttpStatusCode.BadRequest)).Should().Be("aprobacion.tipo_desconocido");
        (await RechazoAsync(cli.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Gasto", Activa = true, Niveles = new[] { new { Desde = 1m, Aprobadores = new[] { Guid.NewGuid() } } } }), HttpStatusCode.BadRequest))
            .Should().Be("aprobacion.aprobador_sin_permiso");

        (await cli.DeleteAsync(new Uri($"/aprobaciones/reglas/{Id(regla)}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await VerAsync(cli, "/aprobaciones/requiere?tipoDocumento=Factura&importe=99999")).GetProperty("requiere").GetBoolean().Should().BeFalse();
    }

    [Fact]
    public async Task Una_solicitud_no_se_puede_abrir_a_mano()
    {
        // Con una solicitud escrita a mano por poco importe se podría aprobar un documento de verdad por otro mayor.
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var r = await cli.PostAsJsonAsync("/aprobaciones/solicitudes", new { TipoDocumento = "Gasto", DocumentoId = Guid.NewGuid(), Referencia = "Gasto", Importe = 1m });
        r.StatusCode.Should().Be(HttpStatusCode.MethodNotAllowed);
    }

    [Fact]
    public async Task Cada_nivel_firma_en_su_orden_y_el_ultimo_confirma_el_pedido()
    {
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (jefa, jefaId) = await OtraPersonaAsync(cli, empresaId, "Jefa de compras");
        var (direccion, direccionId) = await OtraPersonaAsync(cli, empresaId, "Dirección");
        await ReglaAsync(cli, "Pedido", [new { Desde = 1000m, Nombre = "Compras", Aprobadores = new[] { jefaId } }, new { Desde = 5000m, Nombre = "Gerencia", Aprobadores = new[] { direccionId } }]);

        var pedido = await PedidoAsync(cli, 6000m);
        Texto(pedido, "estado").Should().Be("PendienteAprobacion");
        var solicitud = await SolicitudDeAsync(cli, "Pedido", Id(pedido));
        Texto(solicitud, "referencia").Should().EndWith("Maquinaria Industrial SA");
        Texto(solicitud, "solicitanteNombre").Should().Be("Ana");
        solicitud.GetProperty("pasos").EnumerateArray().Select(p => (Texto(p, "nombre"), Texto(p, "estado"), p.GetProperty("aprobadores")[0].GetString())).Should()
            .Equal(("Compras", "Pendiente", "Jefa de compras"), ("Gerencia", "EnEspera", "Dirección"));
        var ruta = $"/aprobaciones/solicitudes/{Id(solicitud)}";

        // Quien la pide no la firma, y el segundo nivel espera al primero.
        (await RechazoAsync(cli.PostAsync(new Uri($"{ruta}/aprobar", UriKind.Relative), null), HttpStatusCode.Conflict)).Should().Be("aprobacion.segregacion");
        (await RechazoAsync(direccion.PostAsync(new Uri($"{ruta}/aprobar", UriKind.Relative), null), HttpStatusCode.Forbidden)).Should().Be("aprobacion.no_designado");
        (await VerAsync(direccion, "/aprobaciones/solicitudes?porFirmar=true")).GetArrayLength().Should().Be(0);
        (await VerAsync(jefa, "/aprobaciones/solicitudes?porFirmar=true")).EnumerateArray().Should().ContainSingle().Which.GetProperty("puedoResolver").GetBoolean().Should().BeTrue();
        var aviso = (await VerAsync(jefa, "/avisos")).ToString();
        aviso.Should().Contain("Pendiente de aprobación").And.Contain($"/aprobaciones/{Id(solicitud)}");
        (await VerAsync(direccion, "/avisos")).ToString().Should().NotContain("Pendiente de aprobación");

        var tras = await MandarAsync(jefa, $"{ruta}/aprobar", new { Comentario = "Precio negociado" });
        Texto(tras, "estado").Should().Be("Pendiente");
        Texto(await VerAsync(cli, $"/compras/pedidos/{Id(pedido)}"), "estado").Should().Be("PendienteAprobacion");
        (await RechazoAsync(jefa.PostAsync(new Uri($"{ruta}/aprobar", UriKind.Relative), null), HttpStatusCode.Conflict)).Should().Be("aprobacion.ya_firmada");
        (await VerAsync(direccion, "/avisos")).ToString().Should().Contain("Firma 2 de 2 (Gerencia)");

        Texto(await MandarAsync(direccion, $"{ruta}/aprobar"), "estado").Should().Be("Aprobada");
        Texto(await VerAsync(cli, $"/compras/pedidos/{Id(pedido)}"), "estado").Should().Be("Confirmado");
        (await VerAsync(cli, "/avisos")).ToString().Should().Contain("Aprobación concedida");
        (await SolicitudDeAsync(cli, "Pedido", Id(pedido))).GetProperty("pasos").EnumerateArray().Select(p => (Texto(p, "estado"), Texto(p, "firma"), p.GetProperty("comentario").GetString())).Should()
            .Equal(("Aprobado", "Jefa de compras", "Precio negociado"), ("Aprobado", "Dirección", null));
        (await RechazoAsync(direccion.PostAsync(new Uri($"{ruta}/reintentar", UriKind.Relative), null), HttpStatusCode.Conflict)).Should().Be("aprobacion.sin_incidencia");
    }

    [Fact]
    public async Task La_regla_del_centro_de_coste_manda_sobre_la_general()
    {
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (jefa, _) = await OtraPersonaAsync(cli, empresaId, "Jefa");
        var centro = await Ayudas.CrearCentroAsync(cli);
        await ReglaAsync(cli, "Pedido", [new { Desde = 100m }]);
        await ReglaAsync(cli, "Pedido", [new { Desde = 5000m }], centro);
        (await VerAsync(cli, "/aprobaciones/reglas")).GetArrayLength().Should().Be(2);

        Texto(await PedidoAsync(cli, 1000m), "estado").Should().Be("PendienteAprobacion");
        Texto(await PedidoAsync(cli, 1000m, centro), "estado").Should().Be("Confirmado");
        var grande = await PedidoAsync(cli, 5000m, centro);
        Texto(grande, "estado").Should().Be("PendienteAprobacion");
        (await RechazoAsync(cli.PutAsJsonAsync("/aprobaciones/reglas", new { TipoDocumento = "Pedido", UmbralImporte = 1m, CentroCosteId = Guid.NewGuid() }), HttpStatusCode.BadRequest)).Should().Be("aprobacion.centro");

        // El rechazo pide el motivo, cancela el pedido y se le dice a quien lo pidió.
        var ruta = $"/aprobaciones/solicitudes/{Id(await SolicitudDeAsync(cli, "Pedido", Id(grande)))}/rechazar";
        (await RechazoAsync(jefa.PostAsJsonAsync(ruta, new { Motivo = " " }), HttpStatusCode.BadRequest)).Should().Be("aprobacion.sin_motivo");
        Texto(await MandarAsync(jefa, ruta, new { Motivo = "Fuera de presupuesto" }), "estado").Should().Be("Rechazada");
        Texto(await VerAsync(cli, $"/compras/pedidos/{Id(grande)}"), "estado").Should().Be("Cancelado");
        (await VerAsync(cli, "/avisos")).ToString().Should().Contain("Aprobación denegada").And.Contain("Fuera de presupuesto");
    }

    [Fact]
    public async Task El_sustituto_firma_mientras_dura_la_sustitucion()
    {
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (jefa, jefaId) = await OtraPersonaAsync(cli, empresaId, "Jefa");
        var (marta, martaId) = await OtraPersonaAsync(cli, empresaId, "Marta");
        await ReglaAsync(cli, "Pedido", [new { Desde = 0m, Aprobadores = new[] { jefaId } }]);
        var solicitud = await SolicitudDeAsync(cli, "Pedido", Id(await PedidoAsync(cli, 100m)));
        var ruta = $"/aprobaciones/solicitudes/{Id(solicitud)}/aprobar";
        (await RechazoAsync(marta.PostAsJsonAsync(ruta, new { }), HttpStatusCode.Forbidden)).Should().Be("aprobacion.no_designado");

        var hoy = Ayudas.Hoy;
        var suya = await MandarAsync(jefa, "/aprobaciones/sustituciones", new { SustitutoId = martaId, Desde = hoy, Hasta = hoy.AddDays(7) });
        Texto(suya, "usuario").Should().Be("Jefa");
        suya.GetProperty("vigente").GetBoolean().Should().BeTrue();
        (await RechazoAsync(cli.PostAsJsonAsync("/aprobaciones/sustituciones", new { UsuarioId = jefaId, SustitutoId = martaId, Desde = hoy.AddDays(7), Hasta = hoy.AddDays(9) }), HttpStatusCode.Conflict))
            .Should().Be("aprobacion.sustitucion_repetida");
        (await VerAsync(marta, $"/aprobaciones/solicitudes/{Id(solicitud)}")).GetProperty("pasos")[0].GetProperty("aprobadores").EnumerateArray().Select(a => a.GetString()).Should()
            .Equal("Jefa", "Marta (sustituye a Jefa)");

        var firma = (await MandarAsync(marta, ruta)).GetProperty("pasos")[0];
        (Texto(firma, "firma"), Texto(firma, "enNombreDe")).Should().Be(("Marta", "Jefa"));

        (await jefa.DeleteAsync(new Uri($"/aprobaciones/sustituciones/{Id(suya)}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await VerAsync(cli, "/aprobaciones/sustituciones")).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task Quien_no_aprueba_solo_ve_las_solicitudes_que_ha_pedido()
    {
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (lectura, _) = await OtraPersonaAsync(cli, empresaId, "Consulta", "solo_lectura");
        await ReglaAsync(cli, "Pedido", [new { Desde = 0m }]);
        var pedido = await PedidoAsync(cli, 100m);
        var solicitud = await SolicitudDeAsync(cli, "Pedido", Id(pedido));

        (await VerAsync(lectura, "/aprobaciones/solicitudes")).GetArrayLength().Should().Be(0);
        (await lectura.GetAsync(new Uri($"/aprobaciones/solicitudes/{Id(solicitud)}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await lectura.PostAsJsonAsync($"/aprobaciones/solicitudes/{Id(solicitud)}/aprobar", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);

        // Las del documento sí: puede ver el pedido.
        (await VerAsync(lectura, $"/aprobaciones/documento?tipo=Pedido&id={Id(pedido)}")).GetArrayLength().Should().Be(1);
        (await VerAsync(cli, "/aprobaciones/solicitudes?mias=true&texto=maquinaria")).GetArrayLength().Should().Be(1);
        (await VerAsync(cli, "/aprobaciones/solicitudes?tipo=Gasto")).GetArrayLength().Should().Be(0);
        (await VerAsync(cli, $"/aprobaciones/solicitudes?desde={Ayudas.Hoy:yyyy-MM-dd}&hasta={Ayudas.Hoy:yyyy-MM-dd}")).GetArrayLength().Should().Be(1);
        (await VerAsync(cli, $"/aprobaciones/solicitudes?hasta={Ayudas.Hoy.AddDays(-1):yyyy-MM-dd}")).GetArrayLength().Should().Be(0);
    }

    [Fact]
    public async Task La_factura_que_no_se_puede_emitir_al_aprobarla_lo_dice_y_se_puede_reintentar_o_descartar()
    {
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (jefa, _) = await OtraPersonaAsync(cli, empresaId, "Jefa");
        await ReglaAsync(cli, "Factura", [new { Desde = 1000m }]);
        var cliente = Id(await MandarAsync(cli, "/clientes", new { Nombre = "Hoteles Mar SL", NifFiscal = "B12345674" }));
        async Task<Guid> PedirAsync(decimal precio)
        {
            var factura = await MandarAsync(cli, "/facturas", new { ClienteId = cliente, Lineas = new[] { new { Cantidad = 2m, Descripcion = "Instalación", PrecioUnitario = precio, CodigoIva = "IVA21", PorcentajeDescuento = 10m } } });
            Texto(factura, "estado").Should().Be("PendienteAprobacion");
            return Id(await SolicitudDeAsync(cli, "Factura", Id(factura)));
        }

        var primera = await PedirAsync(1000m);
        var vista = await VerAsync(jefa, $"/aprobaciones/solicitudes/{primera}/factura");
        Texto(vista, "cliente").Should().Be("Hoteles Mar SL");
        vista.GetProperty("lineas")[0].GetProperty("importe").GetDecimal().Should().Be(1800m);
        vista.GetProperty("prevista").GetProperty("total").GetDecimal().Should().Be(2178m);

        // Al cliente se le da de baja antes de aprobarla.
        (await cli.PostAsJsonAsync($"/clientes/{cliente}/baja", new { Motivo = "Cese" })).IsSuccessStatusCode.Should().BeTrue();
        (await VerAsync(jefa, $"/aprobaciones/solicitudes/{primera}/factura")).GetProperty("impedimento").GetString().Should().NotBeNullOrEmpty();
        var aprobada = await MandarAsync(jefa, $"/aprobaciones/solicitudes/{primera}/aprobar");
        Texto(aprobada, "estado").Should().Be("Aprobada");
        Texto(aprobada, "incidencia").Should().NotBeEmpty();
        Texto(await MandarAsync(jefa, $"/aprobaciones/solicitudes/{primera}/reintentar"), "incidencia").Should().NotBeEmpty();
        (await VerAsync(cli, "/facturas")).GetArrayLength().Should().Be(0);

        (await cli.PostAsJsonAsync($"/clientes/{cliente}/reactivar", new { })).IsSuccessStatusCode.Should().BeTrue();
        (await MandarAsync(jefa, $"/aprobaciones/solicitudes/{primera}/reintentar")).GetProperty("incidencia").ValueKind.Should().Be(JsonValueKind.Null);
        (await VerAsync(cli, "/facturas")).EnumerateArray().Should().ContainSingle().Which.GetProperty("total").GetDecimal().Should().Be(2178m);
        (await VerAsync(jefa, $"/aprobaciones/solicitudes/{primera}/factura")).GetProperty("facturaId").GetGuid().Should().Be(Id((await VerAsync(cli, "/facturas"))[0]));

        var segunda = await PedirAsync(3000m);
        (await cli.PostAsJsonAsync($"/clientes/{cliente}/baja", new { Motivo = "Cese" })).IsSuccessStatusCode.Should().BeTrue();
        await MandarAsync(jefa, $"/aprobaciones/solicitudes/{segunda}/aprobar");
        Texto(await MandarAsync(jefa, $"/aprobaciones/solicitudes/{segunda}/descartar"), "estado").Should().Be("Anulada");
        Texto(await VerAsync(jefa, $"/aprobaciones/solicitudes/{segunda}/factura"), "estado").Should().Be("Descartada");
        (await VerAsync(cli, "/facturas")).GetArrayLength().Should().Be(1);
    }

    [Fact]
    public async Task Cambiar_solo_las_notas_de_una_factura_de_compra_conserva_sus_firmas_y_cambiar_el_importe_las_pide_otra_vez()
    {
        var (cli, empresaId) = await Ayudas.ConEmpresaAsync(_fabrica);
        var (jefa, _) = await OtraPersonaAsync(cli, empresaId, "Jefa");
        await ReglaAsync(cli, "Gasto", [new { Desde = 100m, Nombre = "Compras" }, new { Desde = 100m, Nombre = "Administración" }]);
        object Factura(decimal precio, string? notas) => new
        {
            Concepto = "Reparación", ProveedorTexto = "Taller Ruiz", Fecha = Ayudas.Hoy, NumeroFacturaProveedor = "T-1", NotasInternas = notas,
            Lineas = new[] { new { Descripcion = "Reparación", Cantidad = 1m, PrecioUnitario = precio, CodigoIva = "IVA21" } },
        };
        var gasto = Id(await MandarAsync(cli, "/compras/facturas", Factura(500m, null)));
        await MandarAsync(jefa, $"/aprobaciones/solicitudes/{Id(await SolicitudDeAsync(cli, "Gasto", gasto))}/aprobar");

        await LeerAsync(await cli.PutAsJsonAsync($"/compras/facturas/{gasto}", Factura(500m, "Avisado el taller")));
        (await VerAsync(cli, $"/aprobaciones/documento?tipo=Gasto&id={gasto}")).EnumerateArray().Should().ContainSingle().Which.GetProperty("pasos").EnumerateArray().Select(p => Texto(p, "estado")).Should()
            .Equal("Aprobado", "Pendiente");

        await LeerAsync(await cli.PutAsJsonAsync($"/compras/facturas/{gasto}", Factura(700m, "Avisado el taller")));
        (await VerAsync(cli, $"/aprobaciones/documento?tipo=Gasto&id={gasto}")).EnumerateArray().Select(s => (Texto(s, "estado"), s.GetProperty("importe").GetDecimal())).Should()
            .Equal(("Anulada", 605m), ("Pendiente", 847m));
    }
}
