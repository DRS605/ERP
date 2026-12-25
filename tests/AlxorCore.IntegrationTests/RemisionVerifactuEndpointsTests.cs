using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using System.Xml.Linq;
using AlxorCore.Facturacion.Aplicacion;
using AlxorCore.Facturacion.Dominio;
using AlxorCore.Nucleo.Tiempo;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// V5c: los registros de facturación se remiten a la AEAT (Orden HAC/1177/2024) en orden y sin perder ninguno, se anota la respuesta de cada uno, lo rechazado se corrige con otro registro y
/// la facturación no se detiene si no se puede conectar. La AEAT es simulada, pero comprueba los mensajes con su esquema.
/// </summary>
public sealed class RemisionVerifactuEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private static readonly XNamespace Sf = XmlRegistro.Informacion;

    private readonly FabricaApiPruebas _fabrica;

    public RemisionVerifactuEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private static async Task<JsonElement> JsonAsync(HttpResponseMessage resp)
    {
        resp.IsSuccessStatusCode.Should().BeTrue("{0}", await resp.Content.ReadAsStringAsync());
        return resp.StatusCode == HttpStatusCode.NoContent ? default : await resp.Content.ReadFromJsonAsync<JsonElement>();
    }

    private static async Task<JsonElement> CrearAsync(HttpClient c, string ruta, object cuerpo) => await JsonAsync(await c.PostAsJsonAsync(ruta, cuerpo));

    private static async Task<JsonElement> LeerAsync(HttpClient c, string ruta) => await JsonAsync(await c.GetAsync(ruta));

    private static async Task<(int Estado, string? Codigo)> FalloAsync(Task<HttpResponseMessage> peticion)
    {
        var resp = await peticion;
        return ((int)resp.StatusCode, resp.IsSuccessStatusCode ? null : (await resp.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("codigo").GetString());
    }

    private static Guid Id(JsonElement e, string nombre = "id") => e.GetProperty(nombre).GetGuid();

    private static int N(JsonElement e, string nombre) => e.GetProperty(nombre).GetInt32();

    private static string? T(JsonElement e, string nombre) => e.GetProperty(nombre).GetString();

    private static bool S(JsonElement e, string nombre) => e.GetProperty(nombre).GetBoolean();

    private static JsonElement[] L(JsonElement e, string? nombre = null) => (nombre is null ? e : e.GetProperty(nombre)).EnumerateArray().ToArray();

    private static async Task<Guid> ClienteAsync(HttpClient c, string nombre = "Frutas del Sur SL", string nif = "B12345674") => Id(await CrearAsync(c, "/clientes",
        new { Nombre = nombre, NifFiscal = nif, Calle = "Mayor 1", CodigoPostal = "30001", Poblacion = "Murcia", Provincia = "Murcia" }));

    private static Task<JsonElement> FacturaAsync(HttpClient c, Guid cliente, decimal precio = 100m, string iva = "IVA21") => CrearAsync(c, "/facturas",
        new { ClienteId = cliente, Lineas = new[] { new { Cantidad = 1m, Descripcion = "Naranjas", PrecioUnitario = precio, CodigoIva = iva } } });

    private static Task<JsonElement> RemitirAsync(HttpClient c) => CrearAsync(c, "/verifactu/envios", new { });

    private static async Task<JsonElement[]> RegistrosAsync(HttpClient c, string filtro = "") => L(await LeerAsync(c, $"/verifactu/registros{filtro}"), "registros");

    private static async Task<string> NifAsync(HttpClient c) => T(await LeerAsync(c, "/empresas/actual"), "nif")!;

    /// <summary>Una empresa que remite sus registros y uno de sus clientes.</summary>
    private async Task<(HttpClient C, Guid EmpresaId, string Nif, Guid Cliente)> ActivaAsync(string entorno = "Produccion")
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        await Ayudas.ActivarVerifactuAsync(c, entorno);
        return (c, empresa, await NifAsync(c), await ClienteAsync(c));
    }

    private static string? Dato(XElement registro, string nombre) => registro.Descendants(Sf + nombre).FirstOrDefault()?.Value;

    private static async Task SqlAsync(string sentencia, params (string Nombre, object Valor)[] datos)
    {
        await using var conexion = new NpgsqlConnection(FabricaApiPruebas.Conexion);
        await conexion.OpenAsync();
        await using var orden = new NpgsqlCommand(sentencia, conexion);
        foreach (var (nombre, valor) in datos)
        {
            orden.Parameters.AddWithValue(nombre, valor);
        }

        await orden.ExecuteNonQueryAsync();
    }

    [Fact]
    public async Task Para_activarlo_hace_falta_un_certificado_que_se_guarda_cifrado_y_no_se_devuelve()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        Task<HttpResponseMessage> ActivarAsync() => c.PutAsJsonAsync("/empresas/actual/modalidad-facturacion", new { ModalidadFacturacion = "Verifactu" });
        (await FalloAsync(ActivarAsync())).Should().Be((409, "verifactu.sin_certificado"));

        (await FalloAsync(c.PostAsJsonAsync("/verifactu/certificado", new { Fichero = CertificadosDePrueba.Pfx(), Clave = "otra" }))).Should().Be((400, "verifactu.certificado_ilegible"));
        (await FalloAsync(c.PostAsJsonAsync("/verifactu/certificado", new { Fichero = "esto no es base 64", CertificadosDePrueba.Clave }))).Should().Be((400, "verifactu.certificado_fichero"));
        (await FalloAsync(c.PostAsJsonAsync("/verifactu/certificado", new { Fichero = CertificadosDePrueba.Pfx("B12345674", dias: -1), CertificadosDePrueba.Clave }))).Should().Be((400, "verifactu.certificado_caducado"));

        var nif = await NifAsync(c);
        var suyo = CertificadosDePrueba.Pfx(nif, dias: 20);
        var situacion = await CrearAsync(c, "/verifactu/certificado", new { Fichero = suyo, CertificadosDePrueba.Clave });
        var certificado = situacion.GetProperty("certificado");
        (T(certificado, "nif"), S(certificado, "deOtro"), S(certificado, "deSello"), S(certificado, "caducado"), S(certificado, "porCaducar")).Should().Be((nif, false, false, false, true));
        T(certificado, "titular").Should().Contain("ANA PRUEBA");
        situacion.ToString().Should().NotContain(suyo[..40]).And.NotContain("cifrado").And.NotContain(CertificadosDePrueba.Clave);
        situacion.GetProperty("responsableId").ValueKind.Should().Be(JsonValueKind.String, "quien lo carga es el responsable mientras no se nombre otro");

        await using (var conexion = new NpgsqlConnection(FabricaApiPruebas.Conexion))
        {
            await conexion.OpenAsync();
            await using var leer = new NpgsqlCommand("SELECT certificado_cifrado FROM facturacion.configuracion_verifactu WHERE empresa_id = @e", conexion);
            leer.Parameters.AddWithValue("e", empresa);
            var guardado = (byte[])(await leer.ExecuteScalarAsync())!;
            var legible = () => new System.Security.Cryptography.X509Certificates.X509Certificate2(guardado);
            legible.Should().Throw<System.Security.Cryptography.CryptographicException>("en la base de datos está cifrado");
        }

        (await ActivarAsync()).StatusCode.Should().Be(HttpStatusCode.OK);
        (await FalloAsync(c.DeleteAsync(new Uri("/verifactu/certificado", UriKind.Relative)))).Should().Be((409, "verifactu.certificado_en_uso"));
        T(await LeerAsync(c, "/verifactu"), "modalidad").Should().Be("Verifactu");

        await JsonAsync(await c.PutAsJsonAsync("/empresas/actual/modalidad-facturacion", new { ModalidadFacturacion = "NoVerifactu" }));
        (await JsonAsync(await c.DeleteAsync(new Uri("/verifactu/certificado", UriKind.Relative)))).GetProperty("certificado").ValueKind.Should().Be(JsonValueKind.Null, "sin haber remitido nada con efectos se puede dejar");
    }

    [Fact]
    public async Task Las_facturas_y_sus_anulaciones_se_remiten_en_orden_y_queda_su_respuesta()
    {
        var (c, _, nif, cliente) = await ActivaAsync();
        var primera = await FacturaAsync(c, cliente);
        var ticket = await CrearAsync(c, "/tickets", new { Lineas = new[] { new { Descripcion = "Café", Cantidad = 1m, PrecioConIva = 2m, CodigoIva = "IVA21" } } });
        await CrearAsync(c, $"/facturas/{Id(primera)}/anular", new { Motivo = "Duplicada" });

        var antes = await LeerAsync(c, "/verifactu");
        (N(antes, "pendientes"), N(antes, "registros"), T(antes, "entorno")).Should().Be((3, 3, "Produccion"));
        (await c.GetAsync("/verifactu/aviso")).StatusCode.Should().Be(HttpStatusCode.NoContent, "esperar un minuto no es una incidencia");

        var r = await RemitirAsync(c);
        (N(r, "registros"), N(r, "aceptados"), N(r, "rechazados"), N(r, "pendientes")).Should().Be((3, 3, 0, 0));

        var envio = _fabrica.Aeat.Envios(nif).Should().ContainSingle().Subject;
        envio.Entorno.Should().Be(EntornoAeat.Produccion);
        envio.Cabecera.Element(Sf + "RemisionVoluntaria").Should().BeNull("va a su hora");
        envio.Registros.Select(x => x.Name.LocalName).Should().Equal("RegistroAlta", "RegistroAlta", "RegistroAnulacion");
        Dato(envio.Registros[2], "SinRegistroPrevio").Should().BeNull("su alta va delante");
        envio.Registros[2].Descendants(Sf + "RegistroAnterior").Single().Element(Sf + "NumSerieFactura")!.Value.Should().Be(T(ticket, "numeroCompleto"));

        var registros = await RegistrosAsync(c);
        registros.Select(x => (N(x, "orden"), T(x, "clase"), T(x, "estado"), S(x, "ultimo"))).Should().Equal((3, "Anulacion", "Aceptado", true), (2, "Alta", "Aceptado", true), (1, "Alta", "Aceptado", false));
        (T(registros[1], "tipoFactura"), registros[1].GetProperty("importe").GetDecimal()).Should().Be(("F2", 2m));
        var detalle = await LeerAsync(c, $"/verifactu/registros/{Id(registros[2])}");
        T(detalle, "csv").Should().Be($"A-{nif}-0001");
        (S(detalle, "huellaCorrecta"), S(detalle, "corregible"), T(detalle.GetProperty("declarado"), "destinatario")).Should().Be((true, false, "Frutas del Sur SL"), "después de ese hay una anulación");

        var envios = L(await LeerAsync(c, "/verifactu/envios"), "envios");
        (T(envios.Single(), "estado"), N(envios[0], "registros"), T(envios[0], "csv")).Should().Be(("Correcto", 3, $"A-{nif}-0001"));
        (await RegistrosAsync(c, $"?envioId={Id(envios[0])}")).Should().HaveCount(3);
        (await c.GetStringAsync($"/verifactu/envios/{Id(envios[0])}/respuesta")).Should().Contain("RespuestaRegFactuSistemaFacturacion");

        var enLista = L(await LeerAsync(c, "/facturas/lista"), "facturas").Single(f => Id(f) == Id(primera)).GetProperty("registro");
        (T(enLista, "estado"), T(enLista, "clase")).Should().Be(("Aceptado", "Anulacion"));
        T(await LeerAsync(c, "/verifactu"), "enProduccionDesde").Should().Be($"{Ayudas.Hoy:yyyy-MM-dd}");

        var nada = await RemitirAsync(c);
        (nada.GetProperty("envioId").ValueKind, N(nada, "registros")).Should().Be((JsonValueKind.Null, 0));
        var cadena = await CrearAsync(c, "/verifactu/cadena", new { });
        (N(cadena, "registros"), N(cadena, "incorrectos")).Should().Be((3, 0));
    }

    [Fact]
    public async Task Lo_rechazado_avisa_al_responsable_y_se_corrige_con_otro_registro()
    {
        var (c, _, nif, cliente) = await ActivaAsync();
        var exenta = await FacturaAsync(c, cliente, iva: "IVA0");
        var numero = T(exenta, "numeroCompleto")!;
        _fabrica.Aeat.Contestara(nif, numero, "Incorrecto", 1237, "El valor del campo CalificacionOperacion no es correcto.");
        var r = await RemitirAsync(c);
        (N(r, "aceptados"), N(r, "rechazados")).Should().Be((0, 1));

        var malo = (await RegistrosAsync(c, "?situacion=PorCorregir")).Single();
        (T(malo, "estado"), N(malo, "codigoError"), S(malo, "requiereAtencion")).Should().Be(("Rechazado", 1237, true));
        N(await LeerAsync(c, "/verifactu/aviso"), "porCorregir").Should().Be(1);
        L(await LeerAsync(c, "/avisos")).Should().Contain(a => T(a, "asunto") == "Registros de facturación por corregir" && T(a, "mensaje")!.Contains(numero) && T(a, "refRuta") == "/verifactu");

        var ruta = $"/verifactu/registros/{Id(malo)}/subsanar";
        var desglose = L((await LeerAsync(c, $"/verifactu/registros/{Id(malo)}")).GetProperty("declarado"), "desglose").Single();
        (T(desglose, "claveRegimen"), T(desglose, "calificacion")).Should().Be(("01", "E1"));
        (await FalloAsync(c.PostAsJsonAsync(ruta, new { Claves = new[] { new { Parte = 0, ClaveRegimen = "99", Calificacion = "N1" } } }))).Should().Be((400, "verifactu.clave"));
        (await FalloAsync(c.PostAsJsonAsync(ruta, new { Claves = new[] { new { Parte = 3, ClaveRegimen = "01", Calificacion = "N1" } } }))).Should().Be((400, "verifactu.parte"));

        var nuevo = Id(await CrearAsync(c, ruta, new { Descripcion = "Venta de fruta", Claves = new[] { new { Parte = 0, ClaveRegimen = "01", Calificacion = "N1" } } }));
        (await FalloAsync(c.PostAsJsonAsync(ruta, new { }))).Should().Be((409, "verifactu.ya_corregido"));
        (await FalloAsync(c.PostAsJsonAsync($"/verifactu/registros/{nuevo}/subsanar", new { }))).Should().Be((409, "verifactu.sin_respuesta"));

        N(await RemitirAsync(c), "aceptados").Should().Be(1);
        var enviado = _fabrica.Aeat.Envios(nif)[^1].Registros.Single();
        (Dato(enviado, "Subsanacion"), Dato(enviado, "RechazoPrevio"), Dato(enviado, "DescripcionOperacion"), Dato(enviado, "CalificacionOperacion"), Dato(enviado, "NumSerieFactura"))
            .Should().Be(("S", "X", "Venta de fruta", "N1", numero));

        var suyos = L(await LeerAsync(c, $"/verifactu/facturas/{Id(exenta)}"));
        suyos.Select(x => (T(x, "estado"), S(x, "correccion"), S(x, "requiereAtencion"))).Should().Equal(("Aceptado", true, false), ("Rechazado", false, false));
        (await c.GetAsync("/verifactu/aviso")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        N(await CrearAsync(c, "/verifactu/cadena", new { }), "incorrectos").Should().Be(0);
    }

    [Fact]
    public async Task Lo_que_cobra_el_impuesto_no_se_cambia_sin_rectificar_la_factura()
    {
        var (c, _, nif, cliente) = await ActivaAsync();
        var f = await FacturaAsync(c, cliente);
        _fabrica.Aeat.Contestara(nif, T(f, "numeroCompleto")!, "AceptadoConErrores", 2001, "El NIF del bloque Destinatarios no está identificado en el censo de la AEAT.");
        N(await RemitirAsync(c), "conErrores").Should().Be(1);

        var malo = (await RegistrosAsync(c)).Single();
        var ruta = $"/verifactu/registros/{Id(malo)}/subsanar";
        (await FalloAsync(c.PostAsJsonAsync(ruta, new { Claves = new[] { new { Parte = 0, ClaveRegimen = "01", Calificacion = "E1" } } }))).Should().Be((400, "verifactu.requiere_rectificativa"));

        await CrearAsync(c, ruta, new { NoCensado = true });
        N(await RemitirAsync(c), "aceptados").Should().Be(1);
        var enviado = _fabrica.Aeat.Envios(nif)[^1].Registros.Single();
        (Dato(enviado, "Subsanacion"), Dato(enviado, "RechazoPrevio"), Dato(enviado, "IDType"), Dato(enviado, "CodigoPais"), Dato(enviado, "ID")).Should().Be(("S", null, "07", "ES", "B12345674"));
        S((await LeerAsync(c, $"/verifactu/registros/{Id((await RegistrosAsync(c))[0])}")).GetProperty("declarado"), "noCensado").Should().BeTrue();
    }

    [Fact]
    public async Task Unos_errores_sin_importancia_se_dan_por_revisados()
    {
        var (c, _, nif, cliente) = await ActivaAsync();
        var f = await FacturaAsync(c, cliente);
        _fabrica.Aeat.Contestara(nif, T(f, "numeroCompleto")!, "AceptadoConErrores", 2005, "El campo ImporteTotal tiene un valor incorrecto.");
        await RemitirAsync(c);

        var id = Id((await RegistrosAsync(c)).Single());
        await CrearAsync(c, $"/verifactu/registros/{id}/revisado", new { });
        var suyo = (await RegistrosAsync(c)).Single();
        (S(suyo, "requiereAtencion"), T(suyo, "revisadoPor"), T(suyo, "estado")).Should().Be((false, "Ana", "AceptadoConErrores"));
        (await c.GetAsync("/verifactu/aviso")).StatusCode.Should().Be(HttpStatusCode.NoContent);
    }

    [Fact]
    public async Task Una_anulacion_rechazada_se_repite()
    {
        var (c, _, nif, cliente) = await ActivaAsync();
        var f = await FacturaAsync(c, cliente);
        await RemitirAsync(c);
        await CrearAsync(c, $"/facturas/{Id(f)}/anular", new { Motivo = "Duplicada" });
        _fabrica.Aeat.Contestara(nif, T(f, "numeroCompleto")!, "Incorrecto", 1100, "Valor o tipo incorrecto del campo.");
        await RemitirAsync(c);

        var malo = (await RegistrosAsync(c, "?situacion=Rechazado")).Single();
        await CrearAsync(c, $"/verifactu/registros/{Id(malo)}/subsanar", new { });
        N(await RemitirAsync(c), "aceptados").Should().Be(1);
        var enviado = _fabrica.Aeat.Envios(nif)[^1].Registros.Single();
        (enviado.Name.LocalName, Dato(enviado, "RechazoPrevio"), Dato(enviado, "SinRegistroPrevio")).Should().Be(("RegistroAnulacion", "S", null));
        (await FalloAsync(c.PostAsJsonAsync($"/verifactu/registros/{Id((await RegistrosAsync(c))[0])}/subsanar", new { }))).Should().Be((409, "verifactu.anulacion_aceptada"));
    }

    [Fact]
    public async Task Sin_conexion_se_sigue_facturando_y_al_volver_se_remite_todo_con_la_marca_de_incidencia()
    {
        var (c, _, nif, cliente) = await ActivaAsync();
        await FacturaAsync(c, cliente);
        _fabrica.Aeat.NoContestara(nif, 3);
        for (var i = 0; i < 3; i++)
        {
            var intento = await RemitirAsync(c);
            (T(intento, "motivo"), N(intento, "pendientes")).Should().Be(("No se puede conectar con la AEAT.", 1));
        }

        await FacturaAsync(c, cliente, 50m);
        var aviso = await LeerAsync(c, "/verifactu/aviso");
        (N(aviso, "pendientes"), T(aviso, "incidencia")).Should().Be((2, "No se puede conectar con la AEAT."));
        L(await LeerAsync(c, "/avisos")).Count(a => T(a, "asunto") == "Remisión a la AEAT detenida").Should().Be(1, "se avisa una vez, al tercer intento");
        var situacion = await LeerAsync(c, "/verifactu");
        situacion.GetProperty("proximoEnvio").GetDateTimeOffset().Should().BeAfter(DateTimeOffset.UtcNow.AddMinutes(1), "cada vez espera más");

        N(await RemitirAsync(c), "aceptados").Should().Be(2);
        _fabrica.Aeat.Envios(nif).Single().Cabecera.Element(Sf + "RemisionVoluntaria")!.Element(Sf + "Incidencia")!.Value.Should().Be("S");
        (await c.GetAsync("/verifactu/aviso")).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await LeerAsync(c, "/verifactu")).GetProperty("incidenciaDesde").ValueKind.Should().Be(JsonValueKind.Null);
        L(await LeerAsync(c, "/verifactu/envios"), "envios").Select(e => T(e, "estado")).Should().Equal("Correcto", "SinRespuesta", "SinRespuesta", "SinRespuesta");
    }

    [Fact]
    public async Task Si_se_pierde_la_respuesta_se_repite_el_envio_y_vale_lo_que_ya_tenia_la_AEAT()
    {
        var (c, _, nif, cliente) = await ActivaAsync();
        var f = await FacturaAsync(c, cliente);
        _fabrica.Aeat.PerderaLaRespuesta(nif);
        N(await RemitirAsync(c), "aceptados").Should().Be(0);

        N(await RemitirAsync(c), "aceptados").Should().Be(1, "la AEAT dice que está duplicado, y el que tiene es este");
        _fabrica.Aeat.Envios(nif).Should().HaveCount(2);
        var suyo = L(await LeerAsync(c, $"/verifactu/facturas/{Id(f)}")).Single();
        (T(suyo, "estado"), N(suyo, "intentos"), suyo.GetProperty("codigoError").ValueKind).Should().Be(("Aceptado", 2, JsonValueKind.Null));
    }

    [Fact]
    public async Task Si_el_programa_se_paro_a_mitad_de_un_envio_lo_repite()
    {
        var (c, empresa, nif, cliente) = await ActivaAsync();
        await FacturaAsync(c, cliente);
        await RemitirAsync(c);

        // Como quedaría si el programa se hubiera parado después de enviar y antes de anotar la respuesta.
        const string Volver = "UPDATE facturacion.registro_facturacion SET estado = 'EnCurso', contestado_en = NULL WHERE empresa_id = @e; UPDATE facturacion.envio_verifactu SET estado = 'EnCurso', iniciado_en = now() - @hace WHERE empresa_id = @e";
        await SqlAsync(Volver, ("e", empresa), ("hace", TimeSpan.FromMinutes(1)));
        T(await RemitirAsync(c), "motivo").Should().Be("Hay otro envío en curso.");
        await SqlAsync(Volver, ("e", empresa), ("hace", TimeSpan.FromMinutes(10)));
        N(await RemitirAsync(c), "aceptados").Should().Be(1);
        _fabrica.Aeat.Envios(nif).Should().HaveCount(2);
        T((await RegistrosAsync(c)).Single(), "estado").Should().Be("Aceptado");
    }

    [Fact]
    public async Task Un_envio_devuelto_por_el_formato_se_parte_hasta_dar_con_el_registro_que_falla()
    {
        var (c, _, nif, cliente) = await ActivaAsync();
        foreach (var precio in new[] { 10m, 20m, 30m })
        {
            await FacturaAsync(c, cliente, precio);
        }

        _fabrica.Aeat.Devolvera(nif, 4102, "El XML no cumple el esquema. Falta informar campo obligatorio.");
        _fabrica.Aeat.Devolvera(nif, 4102, "El XML no cumple el esquema. Falta informar campo obligatorio.");
        // La espera entre dos envíos se da por pasada: aquí se prueba el reparto.
        async Task<JsonElement> OtroAsync(HttpClient x)
        {
            await SqlAsync("UPDATE facturacion.configuracion_verifactu SET proximo_envio = NULL WHERE empresa_id = (SELECT id FROM organizacion.empresa WHERE nif = @n)", ("n", nif));
            return await RemitirAsync(x);
        }

        (N(await RemitirAsync(c), "registros"), N(await OtroAsync(c), "registros")).Should().Be((3, 1));
        N(await OtroAsync(c), "aceptados").Should().Be(2);
        (await RegistrosAsync(c)).Select(r => T(r, "estado")).Should().Equal("Aceptado", "Aceptado", "Rechazado");
        L(await LeerAsync(c, "/verifactu/envios"), "envios").Select(e => T(e, "estado")).Should().Equal("Correcto", "Devuelto", "Devuelto");
    }

    [Fact]
    public async Task Si_el_certificado_no_vale_no_se_da_por_rechazada_ninguna_factura()
    {
        var (c, _, nif, cliente) = await ActivaAsync();
        await FacturaAsync(c, cliente);
        _fabrica.Aeat.Devolvera(nif, 4112, "El titular del certificado debe ser Obligado Emisión, Colaborador Social, Apoderado o Sucesor.");
        T(await RemitirAsync(c), "motivo").Should().StartWith("El titular del certificado");
        T((await RegistrosAsync(c)).Single(), "estado").Should().Be("Pendiente");

        await JsonAsync(await c.PutAsJsonAsync("/verifactu/configuracion", new { Entorno = "Produccion", RepresentanteNif = "12345678z", RepresentanteNombre = "Gestoría Ruiz" }));
        N(await RemitirAsync(c), "aceptados").Should().Be(1);
        var representante = _fabrica.Aeat.Envios(nif).Single().Cabecera.Element(Sf + "Representante")!;
        (Dato(representante, "NombreRazon"), Dato(representante, "NIF")).Should().Be(("Gestoría Ruiz", "12345678Z"));
        (await FalloAsync(c.PutAsJsonAsync("/verifactu/configuracion", new { Entorno = "Produccion", RepresentanteNif = "12345678A", RepresentanteNombre = "X" }))).Should().Be((400, "verifactu.representante_nif"));
        (await FalloAsync(c.PutAsJsonAsync("/verifactu/configuracion", new { Entorno = "Produccion", RepresentanteNif = "12345678Z" }))).Should().Be((400, "verifactu.representante"));
        (await FalloAsync(c.PutAsJsonAsync("/verifactu/configuracion", new { Entorno = "Produccion", ResponsableId = Guid.NewGuid() }))).Should().Be((400, "verifactu.responsable"));
    }

    [Fact]
    public async Task Se_respeta_la_espera_que_pide_la_AEAT()
    {
        var (c, _, nif, cliente) = await ActivaAsync();
        _fabrica.Aeat.PediraEspera(nif, 120);
        await FacturaAsync(c, cliente);
        N(await RemitirAsync(c), "aceptados").Should().Be(1);

        await FacturaAsync(c, cliente);
        var r = await RemitirAsync(c);
        (N(r, "registros"), N(r, "pendientes")).Should().Be((0, 1));
        T(r, "motivo").Should().StartWith("El siguiente envío es a las ");
    }

    [Fact]
    public async Task Dos_remisiones_a_la_vez_no_envian_dos_veces_lo_mismo()
    {
        var (c, _, nif, cliente) = await ActivaAsync();
        for (var i = 1; i <= 4; i++)
        {
            await FacturaAsync(c, cliente, i * 10m);
        }

        var todas = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => RemitirAsync(c)));
        todas.Sum(r => N(r, "aceptados")).Should().Be(4);
        _fabrica.Aeat.Envios(nif).SelectMany(e => e.Registros).Select(r => Dato(r, "NumSerieFactura")).Should().OnlyHaveUniqueItems().And.HaveCount(4);
    }

    [Fact]
    public async Task Las_pruebas_no_tienen_efectos_y_no_pasan_a_produccion()
    {
        var (c, _, nif, cliente) = await ActivaAsync("Pruebas");
        var prueba = await FacturaAsync(c, cliente);
        N(await RemitirAsync(c), "aceptados").Should().Be(1);
        _fabrica.Aeat.Envios(nif).Single().Entorno.Should().Be(EntornoAeat.Pruebas);
        using (var papel = PdfDocument.Open(await c.GetByteArrayAsync($"/facturas/{Id(prueba)}/pdf")))
        {
            papel.GetPage(1).Text.Replace(" ", string.Empty, StringComparison.Ordinal).Should().Contain("VERI*FACTU·PRUEBAS").And.Contain("sinefectosfiscales").And.NotContain("Facturaverificable");
        }

        var otra = await FacturaAsync(c, cliente);
        await JsonAsync(await c.PutAsJsonAsync("/verifactu/configuracion", new { Entorno = "Produccion" }));
        T((await RegistrosAsync(c))[0], "estado").Should().Be("NoRemitido", "la que esperaba se expidió para el servicio de pruebas");
        (N(await RemitirAsync(c), "registros"), S(await LeerAsync(c, $"/facturas/{Id(otra)}"), "registroDePruebas")).Should().Be((0, true));

        // Lo expedido en pruebas no consta en la AEAT: anularlo ahora lo dice.
        await CrearAsync(c, $"/facturas/{Id(prueba)}/anular", new { Motivo = "Era una prueba" });
        await JsonAsync(await c.PutAsJsonAsync("/verifactu/configuracion", new { Entorno = "Pruebas" }));
        await JsonAsync(await c.PutAsJsonAsync("/verifactu/configuracion", new { Entorno = "Produccion" }));
        await FacturaAsync(c, cliente);
        N(await RemitirAsync(c), "aceptados").Should().Be(1);
        (await FalloAsync(c.PutAsJsonAsync("/verifactu/configuracion", new { Entorno = "Pruebas" }))).Should().Be((409, "verifactu.produccion"));
    }

    [Fact]
    public async Task Una_vez_en_produccion_se_remite_hasta_fin_de_ano_y_se_comunica_que_se_deja()
    {
        var (c, _, nif, cliente) = await ActivaAsync();
        await FacturaAsync(c, cliente);
        await RemitirAsync(c);
        Task<HttpResponseMessage> PasarAsync(string modalidad) => c.PutAsJsonAsync("/empresas/actual/modalidad-facturacion", new { ModalidadFacturacion = modalidad });
        (await FalloAsync(PasarAsync("NoVerifactu"))).Should().Be((409, "verifactu.permanencia"));

        var situacion = await JsonAsync(await c.PutAsJsonAsync("/verifactu/configuracion", new { Entorno = "Produccion", FinRemision = true }));
        T(situacion, "finRemision").Should().Be($"{Ayudas.Hoy.Year}-12-31");
        await FacturaAsync(c, cliente);
        await RemitirAsync(c);
        _fabrica.Aeat.Envios(nif)[^1].Cabecera.Element(Sf + "RemisionVoluntaria")!.Element(Sf + "FechaFinVeriFactu")!.Value.Should().Be($"31-12-{Ayudas.Hoy.Year}");
        (await FalloAsync(PasarAsync("NoVerifactu"))).Should().Be((409, "verifactu.permanencia"), "hasta ese día se sigue remitiendo");
        (await PasarAsync("Sii")).StatusCode.Should().Be(HttpStatusCode.OK, "quien se acoge al SII queda fuera del Reglamento");
    }

    [Fact]
    public async Task Las_facturas_anteriores_no_se_remiten_y_al_anularlas_se_dice_que_no_constan()
    {
        var (c, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var cliente = await ClienteAsync(c);
        var antigua = await FacturaAsync(c, cliente);
        await Ayudas.ActivarVerifactuAsync(c);
        N(await RemitirAsync(c), "registros").Should().Be(0);
        (await FalloAsync(c.PostAsJsonAsync($"/verifactu/registros/{Id((await RegistrosAsync(c)).Single())}/subsanar", new { }))).Should().Be((409, "verifactu.no_remitido"));

        await CrearAsync(c, $"/facturas/{Id(antigua)}/anular", new { Motivo = "Duplicada" });
        N(await RemitirAsync(c), "aceptados").Should().Be(1);
        Dato(_fabrica.Aeat.Envios(await NifAsync(c)).Single().Registros.Single(), "SinRegistroPrevio").Should().Be("S");
    }

    [Fact]
    public async Task Un_registro_cambiado_en_la_base_de_datos_se_detecta()
    {
        var (c, empresa, _, cliente) = await ActivaAsync();
        await FacturaAsync(c, cliente);
        var tocada = await FacturaAsync(c, cliente, 250m);
        await FacturaAsync(c, cliente);
        await SqlAsync("UPDATE facturacion.registro_facturacion SET importe_total = 10 WHERE empresa_id = @e AND orden = 2", ("e", empresa));

        var cadena = await CrearAsync(c, "/verifactu/cadena", new { });
        (N(cadena, "registros"), N(cadena, "incorrectos")).Should().Be((3, 1));
        var fallo = L(cadena, "fallos").Single();
        (N(fallo, "orden"), T(fallo, "numero"), T(fallo, "motivo")).Should().Be((2, T(tocada, "numeroCompleto"), "La huella no corresponde a sus datos."));
    }

    [Fact]
    public async Task Solo_lo_ve_su_empresa_y_solo_remite_quien_factura()
    {
        var (jefe, empresa, _, cliente) = await ActivaAsync();
        await FacturaAsync(jefe, cliente);
        var registro = Id((await RegistrosAsync(jefe)).Single());

        var (otra, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        (await RegistrosAsync(otra)).Should().BeEmpty();
        (await otra.GetAsync($"/verifactu/registros/{registro}")).StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await LeerAsync(otra, "/verifactu")).GetProperty("certificado").ValueKind.Should().Be(JsonValueKind.Null);

        var email = Ayudas.EmailUnico();
        var invitado = await CrearAsync(jefe, "/usuarios/invitar", new { Email = email, Nombre = "Luis", Rol = "solo_lectura" });
        var mira = _fabrica.CreateClient();
        await JsonAsync(await mira.PostAsJsonAsync("/auth/restablecer", new { Token = T(invitado, "enlaceContrasena"), NuevaContrasena = "contrasena123" }));
        mira.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await CrearAsync(mira, "/auth/login", new { Email = email, Contrasena = "contrasena123" }), "token"));
        mira.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", T(await JsonAsync(await mira.PostAsync(new Uri($"/empresas/{empresa}/seleccionar", UriKind.Relative), null)), "token"));
        (await RegistrosAsync(mira)).Should().ContainSingle();
        (await mira.PostAsJsonAsync("/verifactu/envios", new { })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await mira.PostAsJsonAsync("/verifactu/certificado", new { Fichero = CertificadosDePrueba.Pfx(), CertificadosDePrueba.Clave })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
        (await mira.PutAsJsonAsync("/verifactu/configuracion", new { Entorno = "Pruebas" })).StatusCode.Should().Be(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task El_proceso_automatico_remite_lo_de_cada_empresa()
    {
        var (una, idUna, nifUna, clienteUna) = await ActivaAsync();
        var (otra, idOtra, nifOtra, clienteOtra) = await ActivaAsync();
        await FacturaAsync(una, clienteUna);
        await FacturaAsync(otra, clienteOtra);
        await FacturaAsync(otra, clienteOtra);

        // Lo mismo que hace el servicio en segundo plano en cada pasada.
        IReadOnlyList<Guid> pendientes;
        using (var ambito = _fabrica.Services.CreateScope())
        {
            pendientes = await ambito.ServiceProvider.GetRequiredService<IRepositorioVerifactu>().EmpresasPorRemitirAsync(DateTimeOffset.UtcNow);
        }

        pendientes.Should().Contain([idUna, idOtra]);
        foreach (var empresa in new[] { idUna, idOtra })
        {
            using var ambito = _fabrica.Services.CreateScope();
            await AlxorCore.Api.Comun.EmpresaDeProceso.FijarEmpresaAsync(ambito.ServiceProvider, empresa);
            (await ambito.ServiceProvider.GetRequiredService<RemitirRegistros>().EjecutarAsync(empresa)).EsFallo.Should().BeFalse();
        }

        (_fabrica.Aeat.Envios(nifUna).Single().Registros.Count, _fabrica.Aeat.Envios(nifOtra).Single().Registros.Count).Should().Be((1, 2));
        using (var ambito = _fabrica.Services.CreateScope())
        {
            (await ambito.ServiceProvider.GetRequiredService<IRepositorioVerifactu>().EmpresasPorRemitirAsync(DateTimeOffset.UtcNow)).Should().NotContain([idUna, idOtra]);
        }
    }

    [Fact]
    public async Task Avisa_de_que_el_certificado_caduca()
    {
        var (c, empresa, _, _) = await ActivaAsync();
        await CrearAsync(c, "/verifactu/certificado", new { Fichero = CertificadosDePrueba.Pfx("B12345674", dias: 5), CertificadosDePrueba.Clave });
        var hasta = (await LeerAsync(c, "/verifactu/aviso")).GetProperty("certificadoHasta").GetDateTimeOffset();
        hasta.Should().BeCloseTo(DateTimeOffset.UtcNow.AddDays(5), TimeSpan.FromHours(1));

        for (var i = 0; i < 2; i++)
        {
            using var ambito = _fabrica.Services.CreateScope();
            (await ambito.ServiceProvider.GetRequiredService<IRepositorioVerifactu>().EmpresasConCertificadoAsync(DateTimeOffset.UtcNow.AddDays(30))).Should().Contain(empresa);
            await AlxorCore.Api.Comun.EmpresaDeProceso.FijarEmpresaAsync(ambito.ServiceProvider, empresa);
            await ambito.ServiceProvider.GetRequiredService<RemitirRegistros>().AvisarDeCaducidadAsync(empresa);
        }

        L(await LeerAsync(c, "/avisos")).Where(a => T(a, "asunto") == "Certificado electrónico").Should().ContainSingle("se avisa una vez")
            .Which.GetProperty("mensaje").GetString().Should().Contain($"{ZonaHoraria.Peninsula.Dia(hasta):dd/MM/yyyy}");
    }

    [Fact]
    public async Task Una_serie_que_la_AEAT_no_admite_impide_activarlo()
    {
        var (c, empresa) = await Ayudas.ConEmpresaAsync(_fabrica);
        await CrearAsync(c, "/series", new { TipoDocumento = "Factura", Prefijo = "ANO", Descripcion = "De otro programa" });
        await SqlAsync("UPDATE organizacion.serie_numeracion SET prefijo = 'AÑO' WHERE empresa_id = @e AND prefijo = 'ANO'", ("e", empresa));
        await CrearAsync(c, "/verifactu/certificado", new { Fichero = CertificadosDePrueba.Pfx(), CertificadosDePrueba.Clave });
        (await FalloAsync(c.PutAsJsonAsync("/empresas/actual/modalidad-facturacion", new { ModalidadFacturacion = "Verifactu" }))).Should().Be((409, "verifactu.serie"));
    }
}
