using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Xunit;

namespace AlxorCore.IntegrationTests;

/// <summary>
/// Pruebas de integración de las <b>zonas/rutas de reparto</b>: días, transportista e instrucciones de la
/// ruta, zona en la ficha del cliente y en sus direcciones de envío, lista de clientes de la zona, borrado
/// solo sin uso y transportista propuesto en los documentos de venta.
/// </summary>
public sealed class ZonasRepartoEndpointsTests : IClassFixture<FabricaApiPruebas>
{
    private readonly FabricaApiPruebas _fabrica;

    public ZonasRepartoEndpointsTests(FabricaApiPruebas fabrica) => _fabrica = fabrica;

    private sealed record ZonaResp(
        Guid Id, string Nombre, string? Codigo, List<int> DiasReparto, string DiasTexto, int Orden, Guid? TransportistaId, string? Transportista,
        string? Observaciones, bool Activa, DateOnly? ProximoReparto, int Clientes, int Direcciones);

    private sealed record ClienteResp(Guid Id, string Nombre, Guid? ZonaRepartoId, Guid? SujetoId);

    private sealed record ClienteZonaResp(
        Guid ClienteId, string? Codigo, string Nombre, bool Activo, bool PorFicha, Guid? DireccionId, string? DireccionNombre,
        string Direccion, string Poblacion, string? Contacto, string? Telefono, string? Observaciones);

    private sealed record DireccionResp(Guid Id, string Uso, string? Nombre, Guid? ZonaRepartoId);

    private sealed record ContactabilidadResp(List<DireccionResp> Direcciones);

    private sealed record IdResp(Guid Id);

    private sealed record DocumentoResp(Guid Id, Guid? TransportistaId, string? TransportistaNombre);

    private sealed record ProblemaResp(string? Title, string? Codigo);

    private static async Task<Guid> IdAsync(HttpResponseMessage r)
    {
        r.EnsureSuccessStatusCode();
        return (await r.Content.ReadFromJsonAsync<IdResp>())!.Id;
    }

    private static object EnvioEn(Guid? zona, string nombre = "Nave 3") => new
    {
        Uso = "Envio", Nombre = nombre, Calle = "Pol. Industrial El Pla, nave 3", CodigoPostal = "46800", Poblacion = "Xàtiva", Provincia = "Valencia", Pais = "ES",
        Predeterminada = true, Contacto = "Jefe de almacén", Telefono = "962 000 111", Observaciones = "Descarga de 8:00 a 13:00", ZonaRepartoId = zona,
    };

    [Fact]
    public async Task Crea_una_ruta_con_varios_dias_transportista_e_instrucciones()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var transportista = await IdAsync(await cli.PostAsJsonAsync("/transportistas", new { Nombre = "Transportes del Turia" }));

        var creada = await cli.PostAsJsonAsync("/zonas-reparto", new
        {
            Nombre = "Ruta Huerta Norte", Codigo = "r1", DiasReparto = new[] { 5, 1, 3 }, Orden = 1, TransportistaId = transportista,
            Observaciones = "Salida a las 7:30 desde el muelle 2",
        });

        creada.StatusCode.Should().Be(HttpStatusCode.Created);
        var zona = (await creada.Content.ReadFromJsonAsync<ZonaResp>())!;
        zona.Codigo.Should().Be("R1");
        zona.DiasReparto.Should().Equal(1, 3, 5);
        zona.DiasTexto.Should().Be("lunes, miércoles y viernes");
        zona.Transportista.Should().Be("Transportes del Turia");
        zona.Observaciones.Should().Be("Salida a las 7:30 desde el muelle 2");
        zona.ProximoReparto.Should().NotBeNull();
        new[] { 1, 3, 5 }.Should().Contain(DiaIso(zona.ProximoReparto!.Value));

        var leida = await cli.GetFromJsonAsync<ZonaResp>($"/zonas-reparto/{zona.Id}");
        leida!.Should().BeEquivalentTo(zona);
    }

    [Fact]
    public async Task Lista_ordenada_por_orden_y_acepta_el_dia_unico_antiguo()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);

        await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Zona B", Orden = 2 });
        await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Zona A", Orden = 1, Codigo = "A", DiaReparto = 3 });

        var lista = await cli.GetFromJsonAsync<List<ZonaResp>>("/zonas-reparto");
        lista!.Select(z => z.Nombre).Should().ContainInOrder("Zona A", "Zona B");
        lista!.Single(z => z.Nombre == "Zona A").DiasReparto.Should().Equal(3);
        lista!.Single(z => z.Nombre == "Zona B").DiasReparto.Should().BeEmpty();
    }

    [Fact]
    public async Task No_admite_nombres_duplicados_ni_dias_fuera_de_la_semana()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Centro" });

        (await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "centro" })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Mala", DiasReparto = new[] { 1, 9 } })).StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task El_transportista_de_la_ruta_debe_existir_y_estar_de_alta()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var deBaja = await IdAsync(await cli.PostAsJsonAsync("/transportistas", new { Nombre = "Agencia cerrada" }));
        (await cli.PutAsJsonAsync($"/transportistas/{deBaja}", new { Nombre = "Agencia cerrada", Activo = false })).EnsureSuccessStatusCode();

        (await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Sin transportista real", TransportistaId = Guid.NewGuid() }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);
        (await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Con transportista de baja", TransportistaId = deBaja }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Edita_y_borra_una_zona_que_nadie_usa()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var id = await IdAsync(await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Temporal" }));

        var editar = await cli.PutAsJsonAsync($"/zonas-reparto/{id}", new { Nombre = "Definitiva", DiasReparto = new[] { 2, 4 }, Orden = 3, Activa = true, Observaciones = "Llamar antes" });
        editar.StatusCode.Should().Be(HttpStatusCode.OK);
        var editada = (await editar.Content.ReadFromJsonAsync<ZonaResp>())!;
        editada.DiasTexto.Should().Be("martes y jueves");
        editada.Observaciones.Should().Be("Llamar antes");

        (await cli.DeleteAsync(new Uri($"/zonas-reparto/{id}", UriKind.Relative))).StatusCode.Should().Be(HttpStatusCode.NoContent);
        (await cli.GetFromJsonAsync<List<ZonaResp>>("/zonas-reparto"))!.Should().NotContain(z => z.Id == id);
    }

    [Fact]
    public async Task Una_zona_en_uso_no_se_borra_se_desactiva()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var zona = await IdAsync(await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Reparto Este" }));
        var cliente = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Con zona", ZonaRepartoId = zona })).Content.ReadFromJsonAsync<ClienteResp>())!;
        (await cli.GetFromJsonAsync<ClienteResp>($"/clientes/{cliente.Id}"))!.ZonaRepartoId.Should().Be(zona);

        var borrar = await cli.DeleteAsync(new Uri($"/zonas-reparto/{zona}", UriKind.Relative));

        borrar.StatusCode.Should().Be(HttpStatusCode.Conflict);
        var problema = (await borrar.Content.ReadFromJsonAsync<ProblemaResp>())!;
        problema.Codigo.Should().Be("zona_reparto.en_uso");
        problema.Title.Should().Contain("1 cliente la tiene en su ficha").And.Contain("desactívala");
        (await cli.GetFromJsonAsync<ZonaResp>($"/zonas-reparto/{zona}"))!.Clientes.Should().Be(1);

        (await cli.PutAsJsonAsync($"/zonas-reparto/{zona}", new { Nombre = "Reparto Este", Activa = false })).EnsureSuccessStatusCode();
        (await cli.GetFromJsonAsync<List<ZonaResp>>("/zonas-reparto?soloActivas=true"))!.Should().NotContain(z => z.Id == zona);
        (await cli.GetFromJsonAsync<ClienteResp>($"/clientes/{cliente.Id}"))!.ZonaRepartoId.Should().Be(zona, "lo ya asignado se conserva");
    }

    [Fact]
    public async Task Las_direcciones_de_envio_van_en_una_zona_y_la_zona_lista_sus_clientes()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var zona = await IdAsync(await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Ruta Costera" }));
        var porFicha = (await (await cli.PostAsJsonAsync("/clientes", new
        {
            Nombre = "Bar El Puerto", NifFiscal = "B12345674", ZonaRepartoId = zona, Calle = "Paseo Marítimo 3", CodigoPostal = "46011", Poblacion = "Valencia",
        })).Content.ReadFromJsonAsync<ClienteResp>())!;
        var porDireccion = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Almacenes Xàtiva SL", NifFiscal = "A58818501" }))
            .Content.ReadFromJsonAsync<ClienteResp>())!;

        var guardar = await cli.PutAsJsonAsync($"/sujetos/{porDireccion.SujetoId}/contactabilidad", new { Direcciones = new[] { EnvioEn(zona) } });

        guardar.EnsureSuccessStatusCode();
        (await guardar.Content.ReadFromJsonAsync<ContactabilidadResp>())!.Direcciones.Single().ZonaRepartoId.Should().Be(zona);
        var clientes = await cli.GetFromJsonAsync<List<ClienteZonaResp>>($"/zonas-reparto/{zona}/clientes");
        clientes!.Select(c => c.Nombre).Should().Equal("Almacenes Xàtiva SL", "Bar El Puerto");
        var nave = clientes!.Single(c => !c.PorFicha);
        nave.ClienteId.Should().Be(porDireccion.Id);
        nave.DireccionNombre.Should().Be("Nave 3");
        nave.Poblacion.Should().Be("46800 Xàtiva");
        nave.Contacto.Should().Be("Jefe de almacén");
        nave.Telefono!.Replace(" ", "", StringComparison.Ordinal).Should().Be("962000111");
        nave.Observaciones.Should().Be("Descarga de 8:00 a 13:00");
        var bar = clientes!.Single(c => c.PorFicha);
        bar.ClienteId.Should().Be(porFicha.Id);
        bar.Direccion.Should().Be("Paseo Marítimo 3");
        var uso = await cli.GetFromJsonAsync<ZonaResp>($"/zonas-reparto/{zona}");
        (uso!.Clientes, uso.Direcciones).Should().Be((1, 1));
    }

    [Fact]
    public async Task Rechaza_la_zona_en_una_direccion_que_no_es_de_envio_o_si_la_zona_esta_desactivada()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var zona = await IdAsync(await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Ruta cerrada" }));
        var cliente = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Cliente direcciones", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<ClienteResp>())!;

        var fiscal = await cli.PutAsJsonAsync($"/sujetos/{cliente.SujetoId}/contactabilidad", new
        {
            Direcciones = new[] { new { Uso = "Fiscal", Calle = "C/ Mayor 1", CodigoPostal = "46001", Poblacion = "Valencia", Pais = "ES", ZonaRepartoId = zona } },
        });
        fiscal.StatusCode.Should().Be(HttpStatusCode.BadRequest);

        (await cli.PutAsJsonAsync($"/sujetos/{cliente.SujetoId}/contactabilidad", new { Direcciones = new[] { EnvioEn(Guid.NewGuid()) } }))
            .StatusCode.Should().Be(HttpStatusCode.NotFound);

        (await cli.PutAsJsonAsync($"/zonas-reparto/{zona}", new { Nombre = "Ruta cerrada", Activa = false })).EnsureSuccessStatusCode();
        (await cli.PutAsJsonAsync($"/sujetos/{cliente.SujetoId}/contactabilidad", new { Direcciones = new[] { EnvioEn(zona) } }))
            .StatusCode.Should().Be(HttpStatusCode.BadRequest);
        (await cli.GetFromJsonAsync<ContactabilidadResp>($"/sujetos/{cliente.SujetoId}/contactabilidad"))!.Direcciones.Should().BeEmpty("no se guarda nada");
    }

    [Fact]
    public async Task La_factura_propone_el_transportista_habitual_o_el_de_la_ruta_del_cliente()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var deLaRuta = await IdAsync(await cli.PostAsJsonAsync("/transportistas", new { Nombre = "Transportes de la ruta" }));
        var habitual = await IdAsync(await cli.PostAsJsonAsync("/transportistas", new { Nombre = "Agencia habitual" }));
        var zona = await IdAsync(await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Ruta Interior", TransportistaId = deLaRuta }));
        var conHabitual = await IdAsync(await cli.PostAsJsonAsync("/clientes", new { Nombre = "Con habitual", NifFiscal = "B12345674", ZonaRepartoId = zona, TransportistaHabitualId = habitual }));
        var soloZona = await IdAsync(await cli.PostAsJsonAsync("/clientes", new { Nombre = "Solo zona", NifFiscal = "A58818501", ZonaRepartoId = zona }));

        async Task<DocumentoResp> FacturaAsync(Guid cliente) =>
            (await (await cli.PostAsJsonAsync("/facturas", new
            {
                ClienteId = cliente,
                Lineas = new[] { new { Cantidad = 1m, Descripcion = "Servicio", PrecioUnitario = 100m, CodigoIva = "IVA21" } },
            })).Content.ReadFromJsonAsync<DocumentoResp>())!;

        (await FacturaAsync(conHabitual)).TransportistaNombre.Should().Be("Agencia habitual");
        var deZona = await FacturaAsync(soloZona);
        deZona.TransportistaId.Should().Be(deLaRuta);
        deZona.TransportistaNombre.Should().Be("Transportes de la ruta");

        // Con el habitual de baja, manda la ruta.
        (await cli.PutAsJsonAsync($"/transportistas/{habitual}", new { Nombre = "Agencia habitual", Activo = false })).EnsureSuccessStatusCode();
        (await FacturaAsync(conHabitual)).TransportistaId.Should().Be(deLaRuta);
    }

    [Fact]
    public async Task El_pedido_propone_el_transportista_de_la_ruta_de_su_direccion_de_envio()
    {
        var (cli, _) = await Ayudas.ConEmpresaAsync(_fabrica);
        var transportista = await IdAsync(await cli.PostAsJsonAsync("/transportistas", new { Nombre = "Reparto Xàtiva" }));
        var zona = await IdAsync(await cli.PostAsJsonAsync("/zonas-reparto", new { Nombre = "Ruta Costera", TransportistaId = transportista }));
        var cliente = (await (await cli.PostAsJsonAsync("/clientes", new { Nombre = "Sin zona en la ficha", NifFiscal = "B12345674" })).Content.ReadFromJsonAsync<ClienteResp>())!;
        (await cli.PutAsJsonAsync($"/sujetos/{cliente.SujetoId}/contactabilidad", new { Direcciones = new[] { EnvioEn(zona) } })).EnsureSuccessStatusCode();

        var pedido = (await (await cli.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = cliente.Id,
            Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IVA21" } },
        })).Content.ReadFromJsonAsync<DocumentoResp>())!;

        pedido.TransportistaId.Should().Be(transportista);
        pedido.TransportistaNombre.Should().Be("Reparto Xàtiva");

        // Si la ruta se desactiva, ya no propone nada.
        (await cli.PutAsJsonAsync($"/zonas-reparto/{zona}", new { Nombre = "Ruta Costera", TransportistaId = transportista, Activa = false })).EnsureSuccessStatusCode();
        var otro = (await (await cli.PostAsJsonAsync("/pedidos-venta", new
        {
            ClienteId = cliente.Id,
            Lineas = new[] { new { Descripcion = "Servicio", Cantidad = 1m, PrecioUnitario = 100m, CodigoIva = "IVA21" } },
        })).Content.ReadFromJsonAsync<DocumentoResp>())!;
        otro.TransportistaId.Should().BeNull();
    }

    private static int DiaIso(DateOnly fecha) => fecha.DayOfWeek == DayOfWeek.Sunday ? 7 : (int)fecha.DayOfWeek;
}
