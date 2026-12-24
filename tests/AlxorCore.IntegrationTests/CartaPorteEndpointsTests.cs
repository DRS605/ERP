using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using FluentAssertions;
using UglyToad.PdfPig;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de la carta de porte (documento de control del transporte): alta, transportista, vehículo, remolque y
/// conductor tomados de la ficha del transportista, datos pendientes, corrección parcial, anulación, PDF y uso del
/// transportista.
/// </summary>
public sealed class CartaPorteEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public CartaPorteEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record IdResp(Guid Id);
    private sealed record EmpresaResp(Guid Id);
    private sealed record SeleccionResp(string Token, Guid EmpresaId);
    private sealed record Problema(string? Title, string? Codigo);
    private sealed record LineaResp(string Descripcion, int Bultos, decimal PesoKg, string? Lote, string? Embalaje);
    private sealed record CartaResp(
        Guid Id, string NumeroCompleto, DateOnly FechaExpedicion, string Estado, string? MotivoAnulacion,
        string RemitenteNombre, string? RemitenteNif, string? RemitenteDomicilio,
        Guid? DestinatarioClienteId, string DestinatarioNombre, string? DestinatarioNif, string? DestinatarioDomicilio,
        string Modalidad, Guid? TransportistaId, string? TransportistaNombre, string? TransportistaNif, string? TransportistaDomicilio,
        string? TransportistaAutorizacion, string? Matricula, string? VehiculoDescripcion, bool RequiereRemolque, string? MatriculaRemolque,
        string? RemolqueDescripcion, string? ConductorNombre, string? ConductorDocumento,
        string LugarOrigen, string LugarDestino, DateOnly? FechaCarga, DateOnly? FechaEntrega, string Portes, string? Temperatura,
        string? Observaciones, int TotalBultos, decimal TotalPesoKg, List<string> DatosPendientes, List<LineaResp> Lineas);
    private sealed record ResumenResp(Guid Id, string NumeroCompleto, string Estado, List<string> Destinatarios, string? TransportistaNombre,
        string? Matricula, string? MatriculaRemolque, int TotalBultos, decimal TotalPesoKg, int DatosPendientes);
    private sealed record VehiculoResp(Guid Id, string Matricula, string Tipo);
    private sealed record ConductorResp(Guid Id, string Nombre);
    private sealed record TransportistaResp(Guid Id, string Nombre, string? NifFiscal, List<VehiculoResp> Vehiculos, List<ConductorResp> Conductores);
    private sealed record ClienteResp(Guid Id, Guid? SujetoId);

    // Empresa con NIF y domicilio: el cargador completo del documento de control.
    private async Task<HttpClient> ConEmpresaConDomicilioAsync()
    {
        var c = await Ayudas.AutenticadoAsync(_fabrica);
        var crear = await c.PostAsJsonAsync("/empresas", new
        {
            Nif = Ayudas.GenerarNif(), RazonSocial = "Frutas Map SL", Calle = "Av. del Puerto 10", CodigoPostal = "46021", Poblacion = "Valencia", Provincia = "Valencia",
        });
        crear.StatusCode.Should().Be(HttpStatusCode.Created, await crear.Content.ReadAsStringAsync());
        var empresa = await crear.Content.ReadFromJsonAsync<EmpresaResp>();
        var seleccion = await c.PostAsync(new Uri($"/empresas/{empresa!.Id}/seleccionar", UriKind.Relative), content: null);
        var alcance = await seleccion.Content.ReadFromJsonAsync<SeleccionResp>();
        c.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", alcance!.Token);
        return c;
    }

    // Transportista por carretera con tractora, semirremolque frigorífico, un rígido fuera de uso y dos conductores (uno ya no está).
    private static async Task<TransportistaResp> TransportistaConFlotaAsync(HttpClient c, string nombre = "Transportes Bajo Aragón SL")
    {
        var r = await c.PostAsJsonAsync("/transportistas", new
        {
            Nombre = nombre,
            NifFiscal = Ayudas.GenerarNif(),
            Tipo = "Carretera",
            Calle = "Pol. Ind. La Estación, nave 4",
            CodigoPostal = "44600",
            Poblacion = "Alcañiz",
            Autorizacion = "MDPE-123456",
            Vehiculos = new object[]
            {
                new { Matricula = "4521 kbd", Tipo = "Tractora", MarcaModelo = "Volvo FH 500", Activo = true },
                new { Matricula = "r-1837-bcf", Tipo = "Semirremolque", MarcaModelo = "Schmitz SKO", Refrigerado = true, Activo = true },
                new { Matricula = "1111 aaa", Tipo = "Rigido", Activo = false },
            },
            Conductores = new object[]
            {
                new { Nombre = "Javier Lahoz", Documento = "12345678Z", Activo = true },
                new { Nombre = "Pedro Antiguo", Documento = "X1234567L", Activo = false },
            },
        });
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<TransportistaResp>())!;
    }

    private static Guid Vehiculo(TransportistaResp t, string matricula) => t.Vehiculos.Single(v => v.Matricula == matricula).Id;

    private static Guid Conductor(TransportistaResp t, string nombre) => t.Conductores.Single(x => x.Nombre == nombre).Id;

    private static async Task<CartaResp> CrearAsync(HttpClient c, object comando)
    {
        var r = await c.PostAsJsonAsync("/cartas-porte", comando);
        r.StatusCode.Should().Be(HttpStatusCode.Created, await r.Content.ReadAsStringAsync());
        return (await r.Content.ReadFromJsonAsync<CartaResp>())!;
    }

    private static async Task<string?> CodigoErrorAsync(HttpResponseMessage r) => (await r.Content.ReadFromJsonAsync<Problema>())?.Codigo;

    /// <summary>Texto del PDF sin espacios ni saltos, para comparar sin depender de cómo se parte en glifos.</summary>
    private static async Task<string> TextoPdfAsync(HttpClient c, Guid id)
    {
        var resp = await c.GetAsync(new Uri($"/cartas-porte/{id}/pdf", UriKind.Relative));
        resp.StatusCode.Should().Be(HttpStatusCode.OK);
        resp.Content.Headers.ContentType!.MediaType.Should().Be("application/pdf");
        using var pdf = PdfDocument.Open(await resp.Content.ReadAsByteArrayAsync());
        return new string(string.Concat(pdf.GetPages().Select(p => p.Text)).Where(ch => !char.IsWhiteSpace(ch)).ToArray());
    }

    private static object[] UnaMercancia() => new object[] { new { Descripcion = "Mercancía", Bultos = 1, PesoKg = 1m } };

    [Fact]
    public async Task La_carta_de_porte_lleva_el_lote_de_la_mercancia_expedida()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes",
            new { Nombre = "Mercados del Sur SL", NifFiscal = "B12345674", Poblacion = "Sevilla", Provincia = "Sevilla" }))
            .Content.ReadFromJsonAsync<IdResp>())!.Id;

        var carta = await CrearAsync(cli, new
        {
            DestinatarioClienteId = clienteId,
            LugarOrigen = "Central",
            Lineas = new[] { new { Descripcion = "Palés de naranja", Bultos = 8, PesoKg = 1200m, Lote = "P-NAR-2026-001", Embalaje = "Palé" } },
        });
        carta.Lineas.Single().Lote.Should().Be("P-NAR-2026-001"); // trazabilidad hasta el cliente

        // Persiste: al releer el detalle, el lote y el embalaje siguen ahí.
        var detalle = await cli.GetFromJsonAsync<CartaResp>($"/cartas-porte/{carta.Id}");
        detalle!.Lineas.Single().Lote.Should().Be("P-NAR-2026-001");
        detalle.Lineas.Single().Embalaje.Should().Be("Palé");
    }

    [Fact]
    public async Task Crear_carta_de_porte_para_un_cliente_calcula_totales_y_numera()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var clienteId = (await (await cli.PostAsJsonAsync("/clientes",
            new { Nombre = "Distribuciones Norte SL", NifFiscal = "B12345674", Calle = "Pol. Ind. 4", CodigoPostal = "33211", Poblacion = "Gijón", Provincia = "Asturias" }))
            .Content.ReadFromJsonAsync<IdResp>())!.Id;

        var carta = await CrearAsync(cli, new
        {
            DestinatarioClienteId = clienteId,
            TransportistaNombre = "Transportes Rápidos SA",
            TransportistaNif = "A11111119",
            Matricula = "1234 ABC",
            LugarOrigen = "Almacén central, Oviedo",
            FechaCarga = Ayudas.Hoy,
            Lineas = new[]
            {
                new { Descripcion = "Palés de bebida", Bultos = 10, PesoKg = 250.5m },
                new { Descripcion = "Cajas de vaso", Bultos = 5, PesoKg = 30m },
            },
        });

        carta.DestinatarioNombre.Should().Be("Distribuciones Norte SL");
        carta.DestinatarioDomicilio.Should().Be("Pol. Ind. 4, 33211 Gijón (Asturias)");
        carta.RemitenteNombre.Should().Be("Empresa de Pruebas SL");
        carta.TotalBultos.Should().Be(15);
        carta.TotalPesoKg.Should().Be(280.5m);
        carta.LugarDestino.Should().Contain("Gijón");           // heredado de la dirección del cliente
        carta.NumeroCompleto.Should().EndWith("/00001");
        carta.Estado.Should().Be("Emitida");
        carta.Lineas.Select(l => l.Descripcion).Should().Equal("Palés de bebida", "Cajas de vaso");
        // La empresa de pruebas no tiene domicilio: es lo único que le falta al documento de control.
        carta.DatosPendientes.Should().Equal("domicilio del cargador");

        // Aparece en el listado.
        var lista = await cli.GetFromJsonAsync<List<ResumenResp>>("/cartas-porte");
        lista!.Should().ContainSingle(c => c.Id == carta.Id && c.Matricula == "1234ABC" && c.DatosPendientes == 1 && c.Destinatarios.Single() == "Distribuciones Norte SL");

        // El PDF se genera y avisa de lo que falta.
        (await TextoPdfAsync(cli, carta.Id)).Should().Contain("Cartadeporte").And.Contain("domiciliodelcargador");
    }

    [Fact]
    public async Task La_numeracion_es_correlativa_por_empresa()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        object Comando() => new { DestinatarioNombre = "Cliente libre", LugarOrigen = "A", LugarDestino = "B", Lineas = UnaMercancia() };

        var a = await CrearAsync(cli, Comando());
        var b = await CrearAsync(cli, Comando());

        a.NumeroCompleto.Should().EndWith("/00001");
        b.NumeroCompleto.Should().EndWith("/00002");
    }

    [Fact]
    public async Task Sin_mercancias_no_se_admite()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var r = await cli.PostAsJsonAsync("/cartas-porte", new { DestinatarioNombre = "X", Lineas = Array.Empty<object>() });
        r.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoErrorAsync(r)).Should().Be("cartaporte.sin_lineas");
    }

    [Fact]
    public async Task Transportista_vehiculo_remolque_y_conductor_salen_de_la_ficha_y_el_pdf_es_el_documento_de_control()
    {
        var c = await ConEmpresaConDomicilioAsync();
        var t = await TransportistaConFlotaAsync(c);
        var clienteId = (await (await c.PostAsJsonAsync("/clientes", new
        {
            Nombre = "Mercados del Sur SL", NifFiscal = "B12345674", Calle = "C/ Asunción 20", CodigoPostal = "41011", Poblacion = "Sevilla",
            TransportistaHabitualId = t.Id, Portes = "Debidos",
        })).Content.ReadFromJsonAsync<IdResp>())!.Id;
        var sujeto = (await c.GetFromJsonAsync<ClienteResp>($"/clientes/{clienteId}"))!.SujetoId!.Value;
        var envio = await c.PostAsJsonAsync($"/sujetos/{sujeto}/direcciones",
            new { Uso = "Envio", Nombre = "Mercasevilla", Calle = "Ctra. de la Isla s/n", CodigoPostal = "41014", Poblacion = "Sevilla", Predeterminada = true });
        envio.IsSuccessStatusCode.Should().BeTrue(await envio.Content.ReadAsStringAsync());

        // Sin indicar transportista se propone el habitual del cliente, y de su ficha salen el vehículo, el remolque y el conductor.
        var carta = await CrearAsync(c, new
        {
            DestinatarioClienteId = clienteId,
            VehiculoId = Vehiculo(t, "4521KBD"),
            RemolqueId = Vehiculo(t, "R1837BCF"),
            ConductorId = Conductor(t, "Javier Lahoz"),
            FechaCarga = new DateOnly(2026, 12, 21),
            FechaEntrega = new DateOnly(2026, 12, 22),
            Temperatura = "0 a 4 °C",
            Lineas = new[]
            {
                new { Descripcion = "Naranja Navel calibre 3", Bultos = 26, PesoKg = 18200m, Lote = (string?)"L-2612", Embalaje = "Palé" },
                new { Descripcion = "Limón Verna", Bultos = 4, PesoKg = 2400.5m, Lote = (string?)null, Embalaje = "Palé" },
            },
        });

        carta.RemitenteNombre.Should().Be("Frutas Map SL");
        carta.RemitenteDomicilio.Should().Be("Av. del Puerto 10, 46021 Valencia");
        carta.LugarOrigen.Should().Be("Av. del Puerto 10, 46021 Valencia");
        carta.LugarDestino.Should().Be("Ctra. de la Isla s/n, 41014 Sevilla", "el destino es la dirección de envío del cliente");
        carta.DestinatarioDomicilio.Should().Be("C/ Asunción 20, 41011 Sevilla");
        carta.Portes.Should().Be("Debidos");
        carta.TransportistaId.Should().Be(t.Id);
        carta.TransportistaNombre.Should().Be("Transportes Bajo Aragón SL");
        carta.TransportistaNif.Should().Be(t.NifFiscal);
        carta.TransportistaDomicilio.Should().Be("Pol. Ind. La Estación, nave 4, 44600 Alcañiz (Teruel)");
        carta.TransportistaAutorizacion.Should().Be("MDPE-123456");
        carta.Modalidad.Should().Be("Carretera");
        carta.Matricula.Should().Be("4521KBD");
        carta.VehiculoDescripcion.Should().Be("Cabeza tractora · Volvo FH 500");
        carta.RequiereRemolque.Should().BeTrue();
        carta.MatriculaRemolque.Should().Be("R1837BCF");
        carta.RemolqueDescripcion.Should().Be("Semirremolque · Schmitz SKO · frigorífico");
        carta.ConductorNombre.Should().Be("Javier Lahoz");
        carta.ConductorDocumento.Should().Be("12345678Z");
        carta.TotalPesoKg.Should().Be(20600.5m);
        carta.DatosPendientes.Should().BeEmpty();

        var texto = await TextoPdfAsync(c, carta.Id);
        texto.Should().Contain("Cartadeporte").And.Contain("SinDeCAemitido:estacopianoesválidacomodocumentodecontroldeltransporte");
        texto.Should().Contain("Cargadorcontractual").And.Contain("Transportistaefectivo");
        texto.Should().Contain("TransportesBajoAragónSL").And.Contain(t.NifFiscal!).And.Contain("MDPE-123456");
        texto.Should().Contain("4521KBD").And.Contain("R1837BCF").And.Contain("JavierLahoz").And.Contain("12345678Z");
        texto.Should().Contain("Ctra.delaIslas/n,41014Sevilla");
        texto.Should().Contain("NaranjaNavelcalibre3").And.Contain("L-2612").And.Contain("20.600,5");
        texto.Should().NotContain("Datospendientes");

        // La ficha guarda la carta entera: el mismo cliente y transportista por id, sin sus textos, y el conductor escrito
        // igual que estaba. No se pierde nada de lo que se tomó de los maestros.
        var guardar = await c.PutAsJsonAsync($"/cartas-porte/{carta.Id}", new
        {
            FechaExpedicion = carta.FechaExpedicion, DestinatarioClienteId = clienteId, DestinatarioNombre = (string?)null, DestinatarioNif = (string?)null,
            DestinatarioDomicilio = (string?)null, LugarOrigen = carta.LugarOrigen, LugarDestino = carta.LugarDestino, FechaCarga = carta.FechaCarga,
            FechaEntrega = carta.FechaEntrega, Portes = "Debidos", Modalidad = "Carretera", TransportistaId = t.Id, TransportistaNombre = (string?)null,
            TransportistaNif = (string?)null, TransportistaDomicilio = (string?)null, TransportistaAutorizacion = (string?)null,
            VehiculoId = Vehiculo(t, "4521KBD"), Matricula = (string?)null, RemolqueId = (Guid?)null, MatriculaRemolque = "R1837BCF",
            ConductorId = (Guid?)null, ConductorNombre = "Javier Lahoz", ConductorDocumento = "12345678Z", Temperatura = "0 a 4 °C",
            Observaciones = "Descargar en el muelle 3",
            Lineas = carta.Lineas.Select(l => new { l.Descripcion, l.Lote, l.Embalaje, l.Bultos, l.PesoKg }).ToArray(),
        });
        guardar.StatusCode.Should().Be(HttpStatusCode.OK, await guardar.Content.ReadAsStringAsync());
        var guardada = (await guardar.Content.ReadFromJsonAsync<CartaResp>())!;
        guardada.Observaciones.Should().Be("Descargar en el muelle 3");
        guardada.DestinatarioNombre.Should().Be("Mercados del Sur SL");
        guardada.DestinatarioNif.Should().Be("B12345674");
        guardada.DestinatarioDomicilio.Should().Be("C/ Asunción 20, 41011 Sevilla");
        guardada.TransportistaNombre.Should().Be("Transportes Bajo Aragón SL");
        guardada.TransportistaNif.Should().Be(t.NifFiscal);
        guardada.TransportistaDomicilio.Should().Be("Pol. Ind. La Estación, nave 4, 44600 Alcañiz (Teruel)");
        guardada.TransportistaAutorizacion.Should().Be("MDPE-123456");
        guardada.VehiculoDescripcion.Should().Be("Cabeza tractora · Volvo FH 500");
        guardada.RemolqueDescripcion.Should().Be("Semirremolque · Schmitz SKO · frigorífico");
        guardada.ConductorDocumento.Should().Be("12345678Z");
        guardada.LugarDestino.Should().Be("Ctra. de la Isla s/n, 41014 Sevilla");
        guardada.Lineas.Select(l => l.Descripcion).Should().Equal("Naranja Navel calibre 3", "Limón Verna");
        guardada.DatosPendientes.Should().BeEmpty();
    }

    [Theory]
    [InlineData("vehiculo_ajeno")]
    [InlineData("vehiculo_es_remolque")]
    [InlineData("remolque_no_es_remolque")]
    [InlineData("vehiculo_fuera_de_uso")]
    [InlineData("conductor_inactivo")]
    [InlineData("conductor_ajeno")]
    [InlineData("vehiculo_sin_transportista")]
    [InlineData("transportista_de_baja")]
    public async Task El_vehiculo_el_remolque_y_el_conductor_han_de_ser_del_transportista_y_estar_en_uso(string error)
    {
        var c = await ConEmpresaConDomicilioAsync();
        var t = await TransportistaConFlotaAsync(c);
        var otro = await TransportistaConFlotaAsync(c, "Frío Teruel SL");
        if (error == "transportista_de_baja")
        {
            (await c.PostAsync(new Uri($"/transportistas/{otro.Id}/baja", UriKind.Relative), null)).EnsureSuccessStatusCode();
        }

        var mercancia = UnaMercancia();
        object comando = error switch
        {
            "vehiculo_ajeno" => new { TransportistaId = t.Id, VehiculoId = Vehiculo(otro, "4521KBD"), DestinatarioNombre = "X", Lineas = mercancia },
            "vehiculo_es_remolque" => new { TransportistaId = t.Id, VehiculoId = Vehiculo(t, "R1837BCF"), DestinatarioNombre = "X", Lineas = mercancia },
            "remolque_no_es_remolque" => new { TransportistaId = t.Id, VehiculoId = Vehiculo(t, "4521KBD"), RemolqueId = Vehiculo(t, "4521KBD"), DestinatarioNombre = "X", Lineas = mercancia },
            "vehiculo_fuera_de_uso" => new { TransportistaId = t.Id, VehiculoId = Vehiculo(t, "1111AAA"), DestinatarioNombre = "X", Lineas = mercancia },
            "conductor_inactivo" => new { TransportistaId = t.Id, ConductorId = Conductor(t, "Pedro Antiguo"), DestinatarioNombre = "X", Lineas = mercancia },
            "conductor_ajeno" => new { TransportistaId = t.Id, ConductorId = Conductor(otro, "Javier Lahoz"), DestinatarioNombre = "X", Lineas = mercancia },
            "vehiculo_sin_transportista" => new { VehiculoId = Vehiculo(t, "4521KBD"), DestinatarioNombre = "X", Lineas = mercancia },
            _ => (object)new { TransportistaId = otro.Id, DestinatarioNombre = "X", Lineas = mercancia },
        };

        var r = await c.PostAsJsonAsync("/cartas-porte", comando);

        r.StatusCode.Should().Be(HttpStatusCode.BadRequest, await r.Content.ReadAsStringAsync());
        (await CodigoErrorAsync(r)).Should().Be("cartaporte." + error);
    }

    [Fact]
    public async Task Una_matricula_escrita_de_la_flota_toma_sus_datos_y_si_es_tractora_pide_el_semirremolque()
    {
        var c = await ConEmpresaConDomicilioAsync();
        var t = await TransportistaConFlotaAsync(c);

        var carta = await CrearAsync(c, new { TransportistaId = t.Id, Matricula = "4521-KBD", DestinatarioNombre = "Cliente libre", LugarDestino = "Zaragoza", FechaCarga = Ayudas.Hoy, Lineas = UnaMercancia() });

        carta.VehiculoDescripcion.Should().Be("Cabeza tractora · Volvo FH 500");
        carta.DatosPendientes.Should().Equal("matrícula del semirremolque");

        // Una agencia no necesita matrícula; con medios propios no hace falta el documento de control.
        var agencia = await CrearAsync(c, new { Modalidad = "Agencia", TransportistaNombre = "Paquetería Exprés", TransportistaNif = "A11111119", DestinatarioNombre = "X", LugarDestino = "Y", Lineas = UnaMercancia() });
        agencia.DatosPendientes.Should().BeEmpty();
        var propio = await CrearAsync(c, new { Modalidad = "MediosPropios", DestinatarioNombre = "X", LugarDestino = "Y", Lineas = UnaMercancia() });
        propio.DatosPendientes.Should().BeEmpty();
    }

    [Fact]
    public async Task Se_corrige_por_partes_y_anulada_ya_no_se_puede_tocar()
    {
        var c = await ConEmpresaConDomicilioAsync();
        var carta = await CrearAsync(c, new
        {
            DestinatarioNombre = "Cliente libre", LugarDestino = "Zaragoza", TransportistaNombre = "Autónomo Pérez", TransportistaNif = "12345678Z", Matricula = "1234 ABC",
            Lineas = new[]
            {
                new { Descripcion = "Uva de mesa", Bultos = 10, PesoKg = 100m },
                new { Descripcion = "Granada", Bultos = 2, PesoKg = 40m },
            },
        });

        // Lo que no se envía se conserva (las mercancías, la matrícula, el transportista).
        var r = await c.PutAsJsonAsync($"/cartas-porte/{carta.Id}", new { Temperatura = "-18 °C", Portes = "Pagados", FechaEntrega = carta.FechaExpedicion.AddDays(1) });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var corregida = (await r.Content.ReadFromJsonAsync<CartaResp>())!;
        corregida.NumeroCompleto.Should().Be(carta.NumeroCompleto);
        corregida.Temperatura.Should().Be("-18 °C");
        corregida.Portes.Should().Be("Pagados");
        corregida.Matricula.Should().Be("1234ABC");
        corregida.TransportistaNombre.Should().Be("Autónomo Pérez");
        corregida.Lineas.Select(l => l.Descripcion).Should().Equal("Uva de mesa", "Granada");

        var otraFecha = await c.PutAsJsonAsync($"/cartas-porte/{carta.Id}", new { FechaExpedicion = new DateOnly(carta.FechaExpedicion.Year + 1, 1, 2) });
        (await CodigoErrorAsync(otraFecha)).Should().Be("cartaporte.ejercicio");

        var lineas = await c.PutAsJsonAsync($"/cartas-porte/{carta.Id}", new { Lineas = new[] { new { Descripcion = "Caqui", Bultos = 3, PesoKg = 60m } } });
        (await lineas.Content.ReadFromJsonAsync<CartaResp>())!.Lineas.Should().ContainSingle(l => l.Descripcion == "Caqui");

        var sinMotivo = await c.PostAsJsonAsync($"/cartas-porte/{carta.Id}/anular", new { Motivo = " " });
        (await CodigoErrorAsync(sinMotivo)).Should().Be("cartaporte.motivo_vacio");

        var anular = await c.PostAsJsonAsync($"/cartas-porte/{carta.Id}/anular", new { Motivo = "Camión averiado: sale con otra carta" });
        anular.StatusCode.Should().Be(HttpStatusCode.OK);
        var anulada = (await anular.Content.ReadFromJsonAsync<CartaResp>())!;
        anulada.Estado.Should().Be("Anulada");
        anulada.MotivoAnulacion.Should().Be("Camión averiado: sale con otra carta");

        var tocar = await c.PutAsJsonAsync($"/cartas-porte/{carta.Id}", new { Temperatura = "5 °C" });
        tocar.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await CodigoErrorAsync(tocar)).Should().Be("cartaporte.anulada");
        (await CodigoErrorAsync(await c.PostAsJsonAsync($"/cartas-porte/{carta.Id}/anular", new { Motivo = "otra vez" }))).Should().Be("cartaporte.ya_anulada");

        (await c.GetFromJsonAsync<List<ResumenResp>>("/cartas-porte"))!.Single(x => x.Id == carta.Id).Estado.Should().Be("Anulada");
        (await TextoPdfAsync(c, carta.Id)).Should().Contain("ANULADA").And.Contain("Camiónaveriado");
    }

    [Fact]
    public async Task El_transportista_de_baja_sigue_en_sus_cartas_pero_con_cartas_no_se_puede_eliminar()
    {
        var c = await ConEmpresaConDomicilioAsync();
        var t = await TransportistaConFlotaAsync(c);
        var carta = await CrearAsync(c, new { TransportistaId = t.Id, VehiculoId = Vehiculo(t, "4521KBD"), DestinatarioNombre = "Cliente libre", LugarDestino = "Teruel", Lineas = UnaMercancia() });

        var borrar = await c.DeleteAsync(new Uri($"/transportistas/{t.Id}", UriKind.Relative));
        borrar.StatusCode.Should().Be(HttpStatusCode.Conflict);
        (await borrar.Content.ReadAsStringAsync()).Should().Contain("cartas de porte");

        (await c.PostAsync(new Uri($"/transportistas/{t.Id}/baja", UriKind.Relative), null)).EnsureSuccessStatusCode();

        // Corregir la carta no obliga a cambiar de transportista; elegirlo en una nueva, sí.
        var r = await c.PutAsJsonAsync($"/cartas-porte/{carta.Id}", new { Observaciones = "Descarga por la tarde" });
        r.StatusCode.Should().Be(HttpStatusCode.OK, await r.Content.ReadAsStringAsync());
        var corregida = (await r.Content.ReadFromJsonAsync<CartaResp>())!;
        corregida.TransportistaId.Should().Be(t.Id);
        corregida.VehiculoDescripcion.Should().Be("Cabeza tractora · Volvo FH 500");
        corregida.Observaciones.Should().Be("Descarga por la tarde");

        var nueva = await c.PostAsJsonAsync("/cartas-porte", new { TransportistaId = t.Id, DestinatarioNombre = "X", LugarDestino = "Y", Lineas = UnaMercancia() });
        (await CodigoErrorAsync(nueva)).Should().Be("cartaporte.transportista_de_baja");
    }
}
