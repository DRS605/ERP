using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using AlxorCore.Documentos.Aplicacion;
using FluentAssertions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// El documento electrónico de control administrativo (DeCA): se emite de una carta de porte, se descarga sin identificarse con la
/// dirección de su código QR y, si algo cambia, conserva lo que decía con su motivo.
/// </summary>
public sealed class DecaEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public DecaEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record EmpresaResp(Guid Id);
    private sealed record SeleccionResp(string Token, Guid EmpresaId);

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage r, HttpStatusCode esperado = HttpStatusCode.OK)
    {
        var texto = await r.Content.ReadAsStringAsync();
        r.StatusCode.Should().Be(esperado, texto);
        using var json = JsonDocument.Parse(texto);
        return json.RootElement.Clone();
    }

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo) => await JsonAsync(await c.PostAsJsonAsync(ruta, cuerpo), HttpStatusCode.Created);

    private static async Task<(string? Codigo, string? Mensaje)> ErrorAsync(HttpResponseMessage r, HttpStatusCode esperado = HttpStatusCode.BadRequest)
    {
        var e = await JsonAsync(r, esperado);
        return (Texto(e, "codigo"), Texto(e, "title"));
    }

    private static Guid Id(JsonElement e) => e.GetProperty("id").GetGuid();

    private static string? Texto(JsonElement e, string campo) => e.GetProperty(campo).GetString();

    private static Task<HttpResponseMessage> EmitirAsync(HttpClient c, JsonElement carta) => c.PostAsync(new Uri($"/cartas-porte/{Id(carta)}/deca", UriKind.Relative), null);

    private static Task<HttpResponseMessage> DireccionAsync(HttpClient c, string? valor) =>
        c.PutAsJsonAsync("/parametros/ajustes", new[] { new { Clave = "transporte.direccion_deca", Ambito = "empresa", Valor = valor } });

    // El texto y los metadatos de un PDF, sin espacios.
    private static async Task<(string Texto, string Creado, string Modificado)> PdfAsync(HttpResponseMessage r)
    {
        r.StatusCode.Should().Be(HttpStatusCode.OK, "{0}", r.Content.Headers.ContentType);
        r.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        using var pdf = PdfDocument.Open(await r.Content.ReadAsByteArrayAsync());
        return (string.Concat(pdf.GetPages().Select(p => p.Text)).Replace(" ", string.Empty, StringComparison.Ordinal), pdf.Information.CreationDate!, pdf.Information.ModifiedDate!);
    }

    private sealed record Caso(HttpClient Api, JsonElement Carta, string Camion, string OtroCamion);

    // Una empresa con domicilio, un transportista con dos camiones y una carta completa que carga hoy.
    private async Task<Caso> PrepararAsync(bool conDireccion = true, Microsoft.AspNetCore.Mvc.Testing.WebApplicationFactory<Program>? fabrica = null, string? email = null)
    {
        var c = await Ayudas.AutenticadoAsync(fabrica ?? _fabrica);
        var empresa = await (await c.PostAsJsonAsync("/empresas", new
        {
            Nif = Ayudas.GenerarNif(), RazonSocial = "Frutas Map SL", Calle = "Av. del Puerto 10", CodigoPostal = "46021", Poblacion = "Valencia", Provincia = "Valencia",
        })).Content.ReadFromJsonAsync<EmpresaResp>();
        var alcance = await (await c.PostAsync(new Uri($"/empresas/{empresa!.Id}/seleccionar", UriKind.Relative), null)).Content.ReadFromJsonAsync<SeleccionResp>();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", alcance!.Token);
        if (conDireccion)
        {
            (await DireccionAsync(c, "https://erp.ejemplo.es/")).IsSuccessStatusCode.Should().BeTrue();
        }

        var transportista = Id(await CrearAsync(c, "/transportistas", new
        {
            Nombre = "Transportes Bajo Aragón SL", NifFiscal = "B44123453", Tipo = "Carretera", Email = email,
            Vehiculos = new[] { new { Matricula = "4521KBD", Tipo = "Rigido", Activo = true }, new { Matricula = "9999BBB", Tipo = "Rigido", Activo = true } },
        }));
        var carta = await CrearAsync(c, "/cartas-porte", new
        {
            DestinatarioNombre = "Mercados del Sur SL", LugarDestino = "Ctra. de la Isla s/n, 41014 Sevilla", TransportistaId = transportista, Matricula = "4521KBD",
            FechaCarga = Ayudas.Hoy, FechaEntrega = Ayudas.Hoy.AddDays(1), AutorizacionEspecial = "ACC-778",
            Lineas = new[] { new { Descripcion = "Naranja Navel calibre 3", Bultos = 26, PesoKg = 18200m } },
        });
        return new Caso(c, carta, "4521KBD", "9999BBB");
    }

    [Fact]
    public async Task Se_emite_y_quien_lee_su_codigo_QR_lo_descarga_sin_identificarse()
    {
        var (c, carta, _, _) = await PrepararAsync(conDireccion: false);
        Texto(carta, "estadoDeca").Should().Be("Pendiente");
        carta.GetProperty("deca").ValueKind.Should().Be(JsonValueKind.Null);

        // Sin la dirección de internet no hay a dónde apuntar el código QR.
        var falta = await ErrorAsync(await EmitirAsync(c, carta));
        falta.Codigo.Should().Be("cartaporte.deca_sin_direccion");
        falta.Mensaje.Should().Contain("Parámetros");
        (await ErrorAsync(await DireccionAsync(c, "http://192.168.1.10"))).Mensaje.Should().Contain("https://");
        (await DireccionAsync(c, "https://erp.ejemplo.es/")).IsSuccessStatusCode.Should().BeTrue();

        var emitida = await JsonAsync(await EmitirAsync(c, carta));
        Texto(emitida, "estadoDeca").Should().Be("Emitido");
        var deca = emitida.GetProperty("deca");
        var url = Texto(deca, "url")!;
        url.Should().StartWith("https://erp.ejemplo.es/deca/");
        deca.GetProperty("version").GetInt32().Should().Be(1);
        Texto(deca, "descargaHasta").Should().Be(Ayudas.Hoy.AddDays(1).AddYears(1).ToString("yyyy-MM-dd"));
        (await ErrorAsync(await EmitirAsync(c, carta))).Codigo.Should().Be("cartaporte.deca_ya_emitido");

        // Quien lee el código no tiene sesión: el PDF baja directamente.
        using var agente = _fabrica.CreateClient();
        var ruta = new Uri(url).AbsolutePath;
        var descarga = await agente.GetAsync(ruta);
        descarga.Content.Headers.ContentDisposition!.DispositionType.Should().Be("attachment");
        descarga.Content.Headers.ContentDisposition.FileName.Should().Be($"DeCA-{Texto(emitida, "numeroCompleto")!.Replace('/', '-')}.pdf");
        descarga.Headers.CacheControl!.NoStore.Should().BeTrue();
        descarga.Headers.GetValues("X-Robots-Tag").Should().Equal("noindex");
        var pdf = await PdfAsync(descarga);
        pdf.Texto.Should().Contain("DeCA").And.Contain("Documentoelectrónicodecontroladministrativo").And.Contain(url).And.NotContain("Firmadelcargador");
        pdf.Texto.Should().Contain("CargadorcontractualFrutasMapSL").And.Contain("Av.delPuerto10,46021Valencia").And.Contain("TransportistaefectivoTransportesBajoAragónSL").And.Contain("B44123453");
        pdf.Texto.Should().Contain("Ctra.delaIslas/n,41014Sevilla").And.Contain("NaranjaNavelcalibre3").And.Contain("18.200").And.Contain("4521KBD").And.Contain("Autorizaciónespecial:ACC-778");
        pdf.Texto.Should().Contain($"Carga:{Ayudas.Hoy:dd/MM/yyyy}");
        pdf.Creado.Should().StartWith("D:20").And.Be(pdf.Modificado, "no se ha modificado");

        using (var cabeza = new HttpRequestMessage(HttpMethod.Head, ruta))
        {
            (await agente.SendAsync(cabeza)).StatusCode.Should().Be(HttpStatusCode.OK);
        }

        // Desde el ERP, el mismo fichero.
        var suyo = await c.GetByteArrayAsync($"/cartas-porte/{Id(carta)}/pdf");
        suyo.Should().Equal(await agente.GetByteArrayAsync(ruta));
        var qr = await c.GetAsync($"/cartas-porte/{Id(carta)}/deca/qr");
        qr.Content.Headers.ContentType!.MediaType.Should().Be("image/png");
        (await JsonAsync(await c.GetAsync("/cartas-porte"))).EnumerateArray().Single().GetProperty("estadoDeca").GetString().Should().Be("Emitido");
    }

    [Fact]
    public async Task Si_algo_cambia_la_misma_direccion_descarga_lo_nuevo_con_lo_antiguo_tachado_y_su_motivo()
    {
        var (c, carta, camion, otro) = await PrepararAsync();
        var emitida = await JsonAsync(await EmitirAsync(c, carta));
        var url = Texto(emitida.GetProperty("deca"), "url")!;

        var ruta = $"/cartas-porte/{Id(carta)}";
        (await ErrorAsync(await c.PutAsJsonAsync(ruta, new { Matricula = otro }))).Should().Be(("cartaporte.deca_motivo", "El DeCA ya está emitido: indica el motivo del cambio (vehículo)."));
        Texto(await JsonAsync(await c.GetAsync(ruta)), "matricula").Should().Be(camion);

        await Task.Delay(1100);
        var cambiada = (await JsonAsync(await c.PutAsJsonAsync(ruta, new { Matricula = otro, MotivoCambio = "Avería del camión" }))).GetProperty("deca");
        Texto(cambiada, "url").Should().Be(url);
        cambiada.GetProperty("version").GetInt32().Should().Be(2);
        var cambio = cambiada.GetProperty("cambios").EnumerateArray().Single();
        (Texto(cambio, "dato"), Texto(cambio, "antes"), Texto(cambio, "ahora"), Texto(cambio, "motivo")).Should().Be(("Vehículo", "4521KBD · Camión rígido", "9999BBB · Camión rígido", "Avería del camión"));

        using var agente = _fabrica.CreateClient();
        var pdf = await PdfAsync(await agente.GetAsync(new Uri(url).AbsolutePath));
        pdf.Texto.Should().Contain("Motivo:Averíadelcamión").And.Contain("4521KBD·Camiónrígido(noválido)→9999BBB·Camiónrígido").And.Contain("Modificado:");
        string.CompareOrdinal(pdf.Modificado, pdf.Creado).Should().BePositive();

        // El que se emitió se conserva como era.
        var primero = await PdfAsync(await c.GetAsync($"{ruta}/deca/1"));
        primero.Texto.Should().Contain("4521KBD").And.NotContain("9999BBB");
        primero.Creado.Should().Be(pdf.Creado);
        await ErrorAsync(await c.GetAsync($"{ruta}/deca/3"), HttpStatusCode.NotFound);

        // Guardar la ficha sin cambios no hace otro fichero.
        (await JsonAsync(await c.PutAsJsonAsync(ruta, new { Matricula = otro }))).GetProperty("deca").GetProperty("version").GetInt32().Should().Be(2);

        // Anulada, quien tenga la dirección ve que ya no vale.
        await JsonAsync(await c.PostAsJsonAsync($"{ruta}/anular", new { Motivo = "Viaje cancelado" }));
        (await PdfAsync(await agente.GetAsync(new Uri(url).AbsolutePath))).Texto.Should().Contain("ANULADO").And.Contain("Viajecancelado").And.Contain("Noamparaningúntransporte");
    }

    [Fact]
    public async Task Solo_se_descarga_con_su_direccion_completa_y_hasta_un_ano_despues_del_transporte()
    {
        var (c, carta, _, _) = await PrepararAsync();
        var ruta = new Uri(Texto((await JsonAsync(await EmitirAsync(c, carta))).GetProperty("deca"), "url")!).AbsolutePath;
        var (empresa, clave) = (ruta.Split('/')[2], ruta.Split('/')[3]);
        var (otra, _, _, _) = await PrepararAsync();
        var suya = await JsonAsync(await otra.GetAsync("/cartas-porte"));
        var deOtra = new Uri(Texto((await JsonAsync(await EmitirAsync(otra, suya[0]))).GetProperty("deca"), "url")!).AbsolutePath.Split('/')[2];

        using var agente = _fabrica.CreateClient();
        foreach (var mala in new[] { $"/deca/{deOtra}/{clave}", $"/deca/{empresa}/{new string('a', 22)}", $"/deca/no-es-una-empresa/{clave}", $"/deca/{empresa}/{new string('x', 400)}" })
        {
            (await ErrorAsync(await agente.GetAsync(mala), HttpStatusCode.NotFound)).Codigo.Should().Be("deca.no_encontrado", mala);
        }

        await ErrorAsync(await otra.GetAsync($"/cartas-porte/{Id(carta)}/deca/1"), HttpStatusCode.NotFound);
        await ErrorAsync(await otra.GetAsync($"/cartas-porte/{Id(carta)}/deca/qr"), HttpStatusCode.NotFound);
        (await agente.GetAsync($"/cartas-porte/{Id(carta)}/deca/1")).StatusCode.Should().Be(HttpStatusCode.Unauthorized);

        async Task EntregadaAsync(DateOnly dia)
        {
            await using var bd = new NpgsqlConnection(FabricaApiPruebas.Conexion);
            await bd.OpenAsync();
            await using var orden = new NpgsqlCommand("UPDATE facturacion.carta_porte SET fecha_entrega = $1 WHERE id = $2", bd) { Parameters = { new() { Value = dia }, new() { Value = Id(carta) } } };
            (await orden.ExecuteNonQueryAsync()).Should().Be(1);
        }

        await EntregadaAsync(Ayudas.Hoy.AddYears(-1));
        (await agente.GetAsync(ruta)).StatusCode.Should().Be(HttpStatusCode.OK);
        await EntregadaAsync(Ayudas.Hoy.AddYears(-1).AddDays(-1));
        (await agente.GetAsync(ruta)).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await c.GetAsync($"/cartas-porte/{Id(carta)}/deca/1")).StatusCode.Should().Be(HttpStatusCode.OK, "la empresa lo sigue teniendo");
    }

    [Fact]
    public async Task Un_envio_al_extranjero_no_lo_necesita_y_el_de_una_agencia_lo_hace_ella()
    {
        var (c, _, _, _) = await PrepararAsync();
        var cliente = Id(await CrearAsync(c, "/clientes", new { Nombre = "Primeurs de Provence", Calle = "Rue de Rivoli 1", CodigoPostal = "75001", Poblacion = "Paris", Pais = "FR" }));
        var lineas = new[] { new { Descripcion = "Naranja", Bultos = 1, PesoKg = 700m } };

        var fuera = await CrearAsync(c, "/cartas-porte", new { DestinatarioClienteId = cliente, FechaCarga = Ayudas.Hoy, Lineas = lineas });
        (Texto(fuera, "exencionDeca"), Texto(fuera, "estadoDeca")).Should().Be(("Internacional", "NoNecesita"));
        fuera.GetProperty("datosPendientes").GetArrayLength().Should().Be(0);
        (await PdfAsync(await c.GetAsync($"/cartas-porte/{Id(fuera)}/pdf"))).Texto.Should().Contain("eldocumentodecontroleslacartaCMR");
        (await ErrorAsync(await EmitirAsync(c, fuera))).Codigo.Should().Be("cartaporte.deca_exento");

        // El mismo cliente, recogiendo en España: sí lo necesita. Y lo que se elige manda.
        var aqui = await CrearAsync(c, "/cartas-porte", new { DestinatarioClienteId = cliente, LugarDestino = "Mercabarna, 08040 Barcelona", FechaCarga = Ayudas.Hoy, Lineas = lineas });
        (Texto(aqui, "exencionDeca"), Texto(aqui, "estadoDeca")).Should().Be(("Ninguna", "Pendiente"));
        Texto(await JsonAsync(await c.PutAsJsonAsync($"/cartas-porte/{Id(aqui)}", new { ExencionDeca = "Paqueteria" })), "estadoDeca").Should().Be("NoNecesita");

        var agencia = await CrearAsync(c, "/cartas-porte", new { DestinatarioNombre = "X", LugarDestino = "Teruel", Modalidad = "Agencia", TransportistaNombre = "Agencia Exprés", FechaCarga = Ayudas.Hoy, Lineas = lineas });
        Texto(agencia, "estadoDeca").Should().Be("NoNecesita");
        var texto = (await PdfAsync(await c.GetAsync($"/cartas-porte/{Id(agencia)}/pdf"))).Texto;
        texto.Should().Contain("Contrataconeltransportistaefectivoyemitesudocumentodecontrol").And.NotContain("Cargadorcontractual").And.NotContain("OrdenFOM");
    }

    [Fact]
    public async Task Se_manda_por_correo_al_transportista_con_su_direccion()
    {
        var correo = new CorreoCapturado();
        using var fabrica = _fabrica.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddScoped<IServicioCorreo>(_ => correo)));
        var (c, carta, _, _) = await PrepararAsync(fabrica: fabrica, email: "trafico@bajoaragon.example");
        var ruta = $"/cartas-porte/{Id(carta)}/deca/enviar";
        (await ErrorAsync(await c.PostAsJsonAsync(ruta, new { }))).Codigo.Should().Be("cartaporte.deca_sin_emitir");
        var url = Texto((await JsonAsync(await EmitirAsync(c, carta))).GetProperty("deca"), "url")!;

        Texto(await JsonAsync(await c.PostAsJsonAsync(ruta, new { })), "enviadoA").Should().Be("trafico@bajoaragon.example");
        correo.Ultimo!.Para.Should().Be("trafico@bajoaragon.example");
        correo.Ultimo.Asunto.Should().StartWith("DeCA ").And.Contain("Sevilla");
        correo.Ultimo.Cuerpo.Should().Contain(url).And.Contain("4521KBD").And.Contain("desde el inicio del transporte");
        correo.Ultimo.NombreAdjunto.Should().StartWith("DeCA-").And.EndWith(".pdf");

        Texto(await JsonAsync(await c.PostAsJsonAsync(ruta, new { Email = "Conductor@Ejemplo.es; oficina@ejemplo.es" })), "enviadoA").Should().Be("Conductor@ejemplo.es, oficina@ejemplo.es");
        (await ErrorAsync(await c.PostAsJsonAsync(ruta, new { Email = "no-es-un-email" }))).Codigo.Should().Be("correo.destinatario_invalido");

        await JsonAsync(await c.PostAsJsonAsync($"/cartas-porte/{Id(carta)}/anular", new { Motivo = "Viaje cancelado" }));
        await JsonAsync(await c.PostAsJsonAsync(ruta, new { }));
        correo.Ultimo.Asunto.Should().Contain("ANULADO");
        correo.Ultimo.Cuerpo.Should().Contain("Viaje cancelado").And.Contain("no es válido para circular");
    }

    [Fact]
    public async Task La_direccion_se_prueba_con_un_PDF_que_no_es_de_nadie()
    {
        using var agente = _fabrica.CreateClient();
        (await PdfAsync(await agente.GetAsync("/deca/prueba"))).Texto.Should().Contain("Ladireccióndedescargafunciona");
    }

    private sealed class CorreoCapturado : IServicioCorreo
    {
        public MensajeCorreo? Ultimo { get; private set; }

        public Task EnviarAsync(MensajeCorreo mensaje, CancellationToken ct = default)
        {
            Ultimo = mensaje;
            return Task.CompletedTask;
        }
    }
}
